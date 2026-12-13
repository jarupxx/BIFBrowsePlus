using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;

namespace BIFBrowsePlus;

/// <summary>bbpsettings.json の各キーの検証ルール。値が正しければ null、不正なら理由を返す。</summary>
internal static class ConfigSchema
{
    public const string ExcludeSigned = "excludeSigned";
    public const string ExcludeNames = "excludeNames";
    public const string ExcludePaths = "excludePaths";
    public const string LogLevelKey = "logLevel";
    public const string InjectDelayMs = "injectDelayMs";
    public const string ColorMode = "colorMode";
    public const string BackupStableHours = "backupStableHours";
    public const string BackupKeep = "backupKeep";
    public const string DialogMode = "dialogMode";

    public static readonly string[] Keys =
        [ExcludeSigned, ExcludeNames, ExcludePaths, LogLevelKey, InjectDelayMs, ColorMode,
         BackupStableHours, BackupKeep, DialogMode];

    public static string? Check(string key, JsonNode? v)
    {
        switch (key)
        {
            case ExcludeSigned:
                return v is JsonValue b && b.TryGetValue<bool>(out _)
                    ? null : "true / false で指定してください";

            case ExcludeNames:
            case ExcludePaths:
                return v is JsonArray a && a.All(x => x is JsonValue s && s.TryGetValue<string>(out _))
                    ? null : "文字列の配列で指定してください";

            case LogLevelKey:
                return v is JsonValue l && l.TryGetValue<string>(out var name) && name is not null
                       && Enum.GetNames<LogLevel>().Contains(name, StringComparer.OrdinalIgnoreCase)
                    ? null : "Error / Info / Debug のいずれかで指定してください";

            case ColorMode:
                return v is JsonValue c && c.TryGetValue<string>(out var mode) && mode is not null
                       && Enum.GetNames<ColorModeSetting>().Contains(mode, StringComparer.OrdinalIgnoreCase)
                    ? null : "System / Light / Dark のいずれかで指定してください";

            case DialogMode:
                return v is JsonValue d && d.TryGetValue<string>(out var dialog) && dialog is not null
                       && Enum.GetNames<HookMode>().Contains(dialog, StringComparer.OrdinalIgnoreCase)
                    ? null : "Classic / Modern のいずれかで指定してください";

            case BackupStableHours:
                return v is JsonValue h && h.TryGetValue<double>(out double hv) && hv >= 0 && hv <= 8760
                    ? null : "0〜8760 の数値で指定してください";

            case BackupKeep:
                return v is JsonValue k && k.TryGetValue<int>(out int kv) && kv is >= 1 and <= 50
                    ? null : "1〜50 の整数で指定してください";

            case InjectDelayMs:
                return v is JsonValue n && n.TryGetValue<int>(out int ms) && ms is >= 0 and <= 5000
                    ? null : "0〜5000 の整数で指定してください";

            default:
                return null;      // 未知のキーはそのまま残す
        }
    }
}

/// <summary>設定ファイル(bbpsettings.json)の保存場所と、既定値(ひな形)の管理。
///
/// 保存場所(利用者への確認はしない):
///   ポータブル  : 実行ファイルと同じフォルダー
///   ユーザー別  : %AppData%\BIFBrowsePlus
///   1. 実行フォルダーに bbpsettings.json があれば、ポータブル
///   2. 無くて、ユーザー別の場所にあれば、ユーザー別
///   3. どちらにも無い初回起動では、実行フォルダーにマーカーファイル(BIFBrowsePlus.portable)があれば
///      ポータブル、無ければユーザー別で作る
///
/// 既定値(リセットの戻し先を含む)は、ひな形ファイル(bbpsettings.json.default)だけが持つ。
///   ・起動時にひな形を読み込み、ConfigSchema で全キーを検証する。無い・読めない・キーが不足・
///     値が不正のいずれかなら、アプリは起動しない(ひな形の異常には関与しない)。
///   ・検証済みの値は Defaults としてメモリに保持し、以降はファイルを読み直さない。
///   ・設定ファイルの不足キーの補完と不正値の置き換えは RepairUserConfig()、
///     リセットは TryResetToTemplate() が、Defaults を使って行う。</summary>
internal static class ConfigStore
{
    public const string FileName = "bbpsettings.json";
    public const string TemplateName = "bbpsettings.json.default";
    public const string MarkerName = "BIFBrowsePlus.portable";
    const string AppName = "BIFBrowsePlus";

    /// <summary>bbpsettings.json への書き込みを直列化する(RepairUserConfig / リセット / 除外の追加)。</summary>
    public static readonly object WriteGate = new();

    public static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping,   // 日本語を \uXXXX にしない
        Converters = { new JsonStringEnumConverter() }
    };

    static readonly JsonDocumentOptions DocOptions = new()
    {
        CommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true
    };

    static readonly string BaseDir = AppContext.BaseDirectory;
    static string UserDir => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), AppName);

    static Dictionary<string, JsonNode>? _defaults;

    public static bool IsPortable { get; private set; }
    public static string SettingsDirectory { get; private set; } = "";
    public static string FilePath => Path.Combine(SettingsDirectory, FileName);
    public static string TemplatePath => Path.Combine(BaseDir, TemplateName);

    /// <summary>検証済みのひな形の値(キーは ConfigSchema.Keys)。</summary>
    public static IReadOnlyDictionary<string, JsonNode> Defaults =>
        _defaults ?? throw new InvalidOperationException("ConfigStore.Initialize() が呼ばれていません。");

    // ------------------------------------------------------------------ 初期化

    /// <summary>ひな形の検証と、設定ファイルの場所の決定を行う。false なら起動してはならない
    /// (error に利用者向けの説明が入る)。SettingsStore を作る前に呼ぶこと。</summary>
    public static bool Initialize(out string error)
    {
        if (!LoadTemplate(out error)) return false;

        string portableFile = Path.Combine(BaseDir, FileName);
        string userFile = Path.Combine(UserDir, FileName);
        IsPortable = File.Exists(portableFile) ? true
                   : File.Exists(userFile) ? false
                   : File.Exists(Path.Combine(BaseDir, MarkerName));
        SettingsDirectory = IsPortable ? BaseDir : UserDir;

        // 初回起動: ひな形をそのまま複製する(ひな形のコメントも引き継がれる)
        try
        {
            Directory.CreateDirectory(SettingsDirectory);
            if (!File.Exists(FilePath)) File.Copy(TemplatePath, FilePath);
        }
        catch (Exception ex)
        {
            Log.Write(LogLevel.Error, $"設定ファイルを作成できません: {ex.Message}");
        }
        return true;
    }

    static bool LoadTemplate(out string error)
    {
        error = "";
        if (!File.Exists(TemplatePath))
        {
            error = $"ひな形ファイルが見つかりません。\n{TemplatePath}";
            return false;
        }

        JsonObject obj;
        try { obj = ParseObject(ReadAllTextShared(TemplatePath)); }
        catch (Exception ex)
        {
            error = $"ひな形ファイル ({TemplateName}) を読み込めません。\n{ex.Message}";
            return false;
        }

        var problems = new List<string>();
        var defaults = new Dictionary<string, JsonNode>();
        foreach (var key in ConfigSchema.Keys)
        {
            if (!obj.TryGetPropertyValue(key, out var v))
            {
                problems.Add($"{key}: キーがありません");
                continue;
            }
            var reason = ConfigSchema.Check(key, v);
            if (reason is not null) problems.Add($"{key}: {reason}");
            else defaults[key] = v!.DeepClone();
        }
        if (problems.Count > 0)
        {
            error = $"ひな形ファイル ({TemplateName}) に問題があります。\n\n" + string.Join("\n", problems);
            return false;
        }

        _defaults = defaults;
        return true;
    }

    // ------------------------------------------------------------------ 検証・修復

    public sealed class RepairResult
    {
        public bool Changed;
        public bool WriteFailed;
        /// <summary>設定ファイル自体が読めなかった場合の理由(ひな形から作り直した)。</summary>
        public string? BrokenReason;
        /// <summary>読めなかったファイルの退避先。退避できなかった場合は null。</summary>
        public string? BackupPath;
        public readonly List<(string Key, string Reason)> Added = [];      // 不足していたキー
        public readonly List<(string Key, string Reason)> Replaced = [];   // 不正だったキー

        /// <summary>利用者に知らせる内容。知らせることが無ければ null(キーの補完だけの場合など)。</summary>
        public string? ToMessage()
        {
            if (BrokenReason is not null)
            {
                string where = BackupPath is not null
                    ? $"元のファイルは次の名前で残してあります。\n{BackupPath}"
                    : "※ 元のファイルを退避できなかったため、設定ファイルはそのままにしています。";
                string note = WriteFailed && BackupPath is not null ? "\n※ 新しい設定ファイルには書き込めませんでした。" : "";
                return "設定ファイルを読み込めなかったため、ひな形の内容を使います。\n\n" +
                       BrokenReason + "\n\n" + where + note +
                       "\n※ 今回の起動中は、ひな形の値で動作します。";
            }
            if (Replaced.Count > 0)
            {
                string keys = string.Join(", ", Replaced.Select(r => r.Key));
                string note = WriteFailed ? "\n※ 設定ファイルには書き込めませんでした。今回の起動中だけ、ひな形の値を使います。" : "";
                return "設定の一部が不正だったため、ひな形の値に戻しました。\n\n対象: " + keys + note;
            }
            return null;
        }
    }

    /// <summary>obj の不足キーを Defaults で補い、不正な値を Defaults に置き換える。変更したら true。</summary>
    public static bool Sanitize(JsonObject obj,
        List<(string Key, string Reason)> added, List<(string Key, string Reason)> replaced)
    {
        bool changed = false;
        foreach (var key in ConfigSchema.Keys)
        {
            if (!obj.TryGetPropertyValue(key, out var v))
            {
                obj[key] = Defaults[key].DeepClone();
                added.Add((key, "キーがありません"));
                changed = true;
                continue;
            }
            var reason = ConfigSchema.Check(key, v);
            if (reason is null) continue;
            obj[key] = Defaults[key].DeepClone();
            replaced.Add((key, reason));
            changed = true;
        }
        return changed;
    }

    /// <summary>起動時に設定ファイルを検証し、不足キーの補完と不正値の置き換えをファイルへ反映する。
    /// ファイルが壊れていて読めない場合は、退避してからひな形の内容で作り直す(コメントは失われる)。</summary>
    public static RepairResult RepairUserConfig()
    {
        var r = new RepairResult();
        lock (WriteGate)
        {
            JsonObject? obj = null;
            if (File.Exists(FilePath))
            {
                try { obj = ParseObject(ReadAllTextShared(FilePath)); }
                catch (Exception ex)
                {
                    r.BrokenReason = ex.Message;
                    r.BackupPath = TryBackupBroken();
                }
            }

            if (obj is null) { obj = DefaultsObject(); r.Changed = true; }     // 無い / 壊れている
            else r.Changed = Sanitize(obj, r.Added, r.Replaced);

            if (r.Changed)
            {
                if (r.BrokenReason is not null && r.BackupPath is null)
                    r.WriteFailed = true;                  // 退避できないなら、元のファイルを上書きしない
                else
                {
                    try { WriteText(obj.ToJsonString(JsonOptions)); }
                    catch (Exception ex)
                    {
                        r.WriteFailed = true;
                        Log.Write(LogLevel.Error, $"設定ファイルの修復を書き込めません: {ex.Message}");
                    }
                }
            }
        }

        foreach (var (k, why) in r.Added) Log.Write(LogLevel.Info, $"設定 {k} を補いました ({why})");
        foreach (var (k, why) in r.Replaced) Log.Write(LogLevel.Error, $"設定 {k} が不正 ({why}) のため、ひな形の値にしました");
        if (r.BrokenReason is not null)
            Log.Write(LogLevel.Error, $"設定ファイルを読めません ({r.BrokenReason})。退避先: {r.BackupPath ?? "(退避できず)"}");
        return r;
    }

    /// <summary>設定を Defaults(ひな形の値)に戻す。直前の内容は backup フォルダーに「復元前の設定」として残す。</summary>
    public static bool TryResetToTemplate(out string error)
    {
        lock (WriteGate)
        {
            try
            {
                BackupService.SnapshotCurrentAsPreRestore();      // 元に戻せるよう、リセット前の設定を backup フォルダーへ残す
                WriteText(DefaultsObject().ToJsonString(JsonOptions));
                error = "";
                return true;
            }
            catch (Exception ex)
            {
                error = ex.Message;
                Log.Write(LogLevel.Error, $"設定のリセットに失敗: {ex.Message}");
                return false;
            }
        }
    }

    // ------------------------------------------------------------------ 補助

    public static JsonObject DefaultsObject()
    {
        var o = new JsonObject();
        foreach (var key in ConfigSchema.Keys) o[key] = Defaults[key].DeepClone();
        return o;
    }

    public static Settings DefaultSettings() =>
        DefaultsObject().Deserialize<Settings>(JsonOptions)!;

    public static JsonObject ParseObject(string text) =>
        JsonNode.Parse(text, null, DocOptions) as JsonObject
        ?? throw new JsonException("JSON のルートがオブジェクトではありません。");

    public static string ReadAllTextShared(string path)
    {
        using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        using var sr = new StreamReader(fs);
        return sr.ReadToEnd();
    }

    /// <summary>一時ファイルに書いてから置き換える(書きかけを監視側に読ませない)。</summary>
    public static void WriteText(string text)
    {
        var tmp = FilePath + ".tmp";
        File.WriteAllText(tmp, text);
        File.Move(tmp, FilePath, overwrite: true);
    }

    internal static string? TryBackupBroken()
    {
        try
        {
            var dest = $"{FilePath}.broken-{DateTime.Now:yyyyMMdd-HHmmss}";
            File.Move(FilePath, dest);
            return dest;
        }
        catch (Exception ex)
        {
            Log.Write(LogLevel.Error, $"壊れた設定ファイルを退避できません: {ex.Message}");
            return null;
        }
    }
}
