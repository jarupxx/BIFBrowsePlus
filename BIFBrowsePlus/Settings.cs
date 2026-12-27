using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace BIFBrowsePlus;

/// <summary>設定値。既定値はここには持たない(ひな形 bbpsettings.json.default だけが持つ)。
/// required により、ConfigStore を通さずに作ることはできない。</summary>
internal enum ColorModeSetting { System, Light, Dark }

internal sealed class Settings
{
    /// <summary>埋め込み署名(有効性は問わない)があるアプリを除外する。</summary>
    public required bool ExcludeSigned { get; set; }

    /// <summary>WindowsApps フォルダーにあるアプリを除外する(設定ファイルの直接編集でのみ変更)。</summary>
    public required bool ExcludeWindowsApps { get; set; }

    /// <summary>除外するアプリ名(ファイル名・大文字小文字無視)。</summary>
    public required List<string> ExcludeNames { get; set; }

    /// <summary>除外するパス。ワイルドカード(* ?)と環境変数が使える。
    /// ワイルドカードなしの場合は「そのフォルダー配下すべて(またはそのファイル)」。</summary>
    public required List<string> ExcludePaths { get; set; }

    /// <summary>ログを出力する。</summary>
    public required bool LogEnabled { get; set; }

    /// <summary>Error / Info / Debug。Debug では除外した理由も記録する。</summary>
    public required LogLevel LogLevel { get; set; }

    /// <summary>プロセス起動の検知から注入までの待ち時間(ms)。0〜5000。</summary>
    public required int InjectDelayMs { get; set; }

    /// <summary>配色。System=Windowsのアプリのモードに従う / Light / Dark。反映は再起動後。</summary>
    public required ColorModeSetting ColorMode { get; set; }

    /// <summary>フォルダー選択ダイアログの種類。Classic=従来のダイアログ / Modern=新しいダイアログ。
    /// 変更後に起動したアプリから反映される(すでに注入済みのフックは、そのアプリが終了するまで残る)。</summary>
    public required HookMode DialogMode { get; set; }

    /// <summary>設定を変更してから、この時間(時間単位)動作し続けたら安定版バックアップを作る。0 なら確認のたびに作る。</summary>
    public required double BackupStableHours { get; set; }

    /// <summary>保持する安定版バックアップの世代数(1〜50)。</summary>
    public required int BackupKeep { get; set; }
}

internal sealed class CompiledSettings
{
    public Settings Raw { get; }
    public HashSet<string> Names { get; }
    readonly List<Regex> _paths = [];

    public CompiledSettings(Settings s)
    {
        Raw = s;
        Names = new HashSet<string>(
            s.ExcludeNames.Where(n => !string.IsNullOrWhiteSpace(n)).Select(n => n.Trim()),
            StringComparer.OrdinalIgnoreCase);

        foreach (var raw in s.ExcludePaths)
        {
            if (string.IsNullOrWhiteSpace(raw)) continue;
            var p = Environment.ExpandEnvironmentVariables(raw.Trim()).Replace('/', '\\');
            string pattern = (p.Contains('*') || p.Contains('?'))
                ? "^" + Regex.Escape(p).Replace(@"\*", ".*").Replace(@"\?", ".") + "$"
                : "^" + Regex.Escape(p.TrimEnd('\\')) + @"(\\.*)?$";
            _paths.Add(new Regex(pattern, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant));
        }
    }

    public bool MatchesPath(string path)
    {
        foreach (var r in _paths)
            if (r.IsMatch(path)) return true;
        return false;
    }
}

internal enum ExclusionKind { Name, Path }

internal sealed class SettingsStore : IDisposable
{
    public static string FilePath => ConfigStore.FilePath;

    volatile CompiledSettings _current;
    readonly FileSystemWatcher _watcher;
    readonly System.Threading.Timer _debounce;

    public CompiledSettings Current => _current;

    public SettingsStore()
    {
        var dir = ConfigStore.SettingsDirectory;
        Directory.CreateDirectory(dir);

        _current = TryLoad() ?? new CompiledSettings(ConfigStore.DefaultSettings());
        Log.Apply(_current.Raw.LogEnabled, _current.Raw.LogLevel);

        _debounce = new System.Threading.Timer(_ => Reload(), null, Timeout.Infinite, Timeout.Infinite);
        _watcher = new FileSystemWatcher(dir, ConfigStore.FileName)
        {
            NotifyFilter = NotifyFilters.LastWrite | NotifyFilters.FileName | NotifyFilters.Size
        };
        _watcher.Changed += (_, _) => Schedule();
        _watcher.Created += (_, _) => Schedule();
        _watcher.Renamed += (_, _) => Schedule();   // 一時ファイル経由で保存するエディター対策
        _watcher.EnableRaisingEvents = true;
    }

    /// <summary>除外リストへ追加して bbpsettings.json に保存し、即時反映する。
    /// すでに登録済みなら false。読み込み/書き込みに失敗した場合は例外
    /// (JSON が壊れているときは上書きしない)。保存時にコメントは失われる。</summary>
    public bool AddExclusion(ExclusionKind kind, string value)
    {
        value = value.Trim();
        if (value.Length == 0) throw new ArgumentException(Str.ValueEmpty, nameof(value));

        lock (ConfigStore.WriteGate)
        {
            // 壊れたファイルは ParseObject が例外を投げるので、上書きしない
            var obj = File.Exists(FilePath)
                ? ConfigStore.ParseObject(ConfigStore.ReadAllTextShared(FilePath))
                : ConfigStore.DefaultsObject();
            ConfigStore.Sanitize(obj, [], []);       // 不足・不正なキーはひな形の値で補う

            string key = kind == ExclusionKind.Name ? ConfigSchema.ExcludeNames : ConfigSchema.ExcludePaths;
            var list = (JsonArray)obj[key]!;
            if (list.Any(x => string.Equals(x!.GetValue<string>().Trim(), value, StringComparison.OrdinalIgnoreCase)))
                return false;
            list.Add(value);

            ConfigStore.WriteText(obj.ToJsonString(ConfigStore.JsonOptions));
        }
        Reload();
        return true;
    }

    /// <summary>設定画面の内容(除外アプリ名・除外パス・配色・バックアップ・ダイアログの種類・ログ)をまとめて保存する(他のキーは保持する)。
    /// 空白・重複(大文字小文字無視)は取り除く。保存時にコメントは失われる。</summary>
    public void SaveUiSettings(IEnumerable<string> names, IEnumerable<string> paths, ColorModeSetting colorMode,
                               double backupStableHours, int backupKeep, HookMode dialogMode,
                               bool logEnabled, LogLevel logLevel)
    {
        lock (ConfigStore.WriteGate)
        {
            var obj = File.Exists(FilePath)
                ? ConfigStore.ParseObject(ConfigStore.ReadAllTextShared(FilePath))
                : ConfigStore.DefaultsObject();
            ConfigStore.Sanitize(obj, [], []);

            obj[ConfigSchema.ExcludeNames] = ToJsonArray(names);
            obj[ConfigSchema.ExcludePaths] = ToJsonArray(paths);
            obj[ConfigSchema.ColorMode] = colorMode.ToString();
            obj[ConfigSchema.BackupStableHours] = backupStableHours;
            obj[ConfigSchema.BackupKeep] = backupKeep;
            obj[ConfigSchema.DialogMode] = dialogMode.ToString();
            obj[ConfigSchema.LogEnabled] = logEnabled;
            obj[ConfigSchema.LogLevelKey] = logLevel.ToString();
            ConfigStore.WriteText(obj.ToJsonString(ConfigStore.JsonOptions));
        }
        Reload();
    }

    static JsonArray ToJsonArray(IEnumerable<string> src)
    {
        var a = new JsonArray();
        foreach (var s in src.Select(x => x.Trim()).Where(x => x.Length > 0)
                             .Distinct(StringComparer.OrdinalIgnoreCase))
            a.Add(s);
        return a;
    }

    void Schedule() => _debounce.Change(400, Timeout.Infinite);

    internal void Reload()
    {
        var c = TryLoad();
        if (c is null) return;                       // 失敗時は直前の設定を維持
        _current = c;
        Log.Apply(c.Raw.LogEnabled, c.Raw.LogLevel);
        Log.Write(LogLevel.Info, Str.LogSettingsReloaded);
    }

    /// <summary>読み込み結果は必ず検証済み。不足・不正なキーはひな形の値で補う(ファイルは書き換えない)。</summary>
    static CompiledSettings? TryLoad()
    {
        try
        {
            var obj = ConfigStore.ParseObject(ConfigStore.ReadAllTextShared(FilePath));

            var added = new List<(string Key, string Reason)>();
            var replaced = new List<(string Key, string Reason)>();
            ConfigStore.Sanitize(obj, added, replaced);
            foreach (var (k, why) in added)
                Log.Write(LogLevel.Info, Str.LogSettingMissing(k));
            foreach (var (k, why) in replaced)
                Log.Write(LogLevel.Error, Str.LogSettingInvalid(k, why));

            return new CompiledSettings(obj.Deserialize<Settings>(ConfigStore.JsonOptions)!);
        }
        catch (Exception ex)
        {
            Log.Write(LogLevel.Error, Str.LogSettingsLoadFailed(ex.Message));
            return null;
        }
    }

    public void Dispose()
    {
        _watcher.Dispose();
        _debounce.Dispose();
    }
}
