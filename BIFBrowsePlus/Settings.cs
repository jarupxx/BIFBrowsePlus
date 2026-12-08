using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;

namespace BIFBrowsePlus;

internal sealed class Settings
{
    /// <summary>埋め込み署名(有効性は問わない)があるアプリを除外する。</summary>
    public bool ExcludeSigned { get; set; } = true;

    /// <summary>除外するアプリ名(ファイル名・大文字小文字無視)。</summary>
    public List<string> ExcludeNames { get; set; } =
    [
        "EasyAntiCheat.exe", "EasyAntiCheat_EOS.exe", "BEService.exe", "BEDaemon.exe"
    ];

    /// <summary>除外するパス。ワイルドカード(* ?)と環境変数が使える。
    /// ワイルドカードなしの場合は「そのフォルダー配下すべて(またはそのファイル)」。</summary>
    public List<string> ExcludePaths { get; set; } = [];

    /// <summary>Error / Info / Debug。Debug では除外した理由も記録する。</summary>
    public LogLevel LogLevel { get; set; } = LogLevel.Info;

    /// <summary>プロセス起動の検知から注入までの待ち時間(ms)。0〜5000。</summary>
    public int InjectDelayMs { get; set; } = 150;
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
            (s.ExcludeNames ?? []).Where(n => !string.IsNullOrWhiteSpace(n)).Select(n => n.Trim()),
            StringComparer.OrdinalIgnoreCase);

        foreach (var raw in s.ExcludePaths ?? [])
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
    public static readonly string FilePath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
        "BIFBrowsePlus", "settings.json");

    static readonly JsonSerializerOptions Json = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping,   // 日本語を \uXXXX にしない
        Converters = { new JsonStringEnumConverter() }
    };

    volatile CompiledSettings _current;
    readonly FileSystemWatcher _watcher;
    readonly System.Threading.Timer _debounce;

    public CompiledSettings Current => _current;

    public SettingsStore()
    {
        var dir = Path.GetDirectoryName(FilePath)!;
        Directory.CreateDirectory(dir);

        if (!File.Exists(FilePath))
        {
            try { File.WriteAllText(FilePath, JsonSerializer.Serialize(new Settings(), Json)); }
            catch (Exception ex) { Log.Write(LogLevel.Error, $"設定ファイルの作成に失敗: {ex.Message}"); }
        }

        _current = TryLoad() ?? new CompiledSettings(new Settings());
        Log.Level = _current.Raw.LogLevel;

        _debounce = new System.Threading.Timer(_ => Reload(), null, Timeout.Infinite, Timeout.Infinite);
        _watcher = new FileSystemWatcher(dir, Path.GetFileName(FilePath))
        {
            NotifyFilter = NotifyFilters.LastWrite | NotifyFilters.FileName | NotifyFilters.Size
        };
        _watcher.Changed += (_, _) => Schedule();
        _watcher.Created += (_, _) => Schedule();
        _watcher.Renamed += (_, _) => Schedule();   // 一時ファイル経由で保存するエディター対策
        _watcher.EnableRaisingEvents = true;
    }

    readonly object _writeGate = new();

    /// <summary>除外リストへ追加して settings.json に保存し、即時反映する。
    /// すでに登録済みなら false。読み込み/書き込みに失敗した場合は例外
    /// (JSON が壊れているときは上書きしない)。保存時にコメントは失われる。</summary>
    public bool AddExclusion(ExclusionKind kind, string value)
    {
        value = value.Trim();
        if (value.Length == 0) throw new ArgumentException("値が空です。", nameof(value));

        lock (_writeGate)
        {
            Settings s;
            if (File.Exists(FilePath))
            {
                using var fs = new FileStream(FilePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
                s = JsonSerializer.Deserialize<Settings>(fs, Json) ?? new Settings();
            }
            else s = new Settings();

            var list = kind == ExclusionKind.Name
                ? (s.ExcludeNames ??= [])
                : (s.ExcludePaths ??= []);
            if (list.Any(x => string.Equals(x?.Trim(), value, StringComparison.OrdinalIgnoreCase)))
                return false;
            list.Add(value);

            // 一時ファイルに書いてから置き換える(書きかけを監視側に読ませない)
            var tmp = FilePath + ".tmp";
            File.WriteAllText(tmp, JsonSerializer.Serialize(s, Json));
            File.Move(tmp, FilePath, overwrite: true);
        }
        Reload();
        return true;
    }

    void Schedule() => _debounce.Change(400, Timeout.Infinite);

    void Reload()
    {
        var c = TryLoad();
        if (c is null) return;                       // 失敗時は直前の設定を維持
        _current = c;
        Log.Level = c.Raw.LogLevel;
        Log.Write(LogLevel.Info, "設定を再読み込みしました");
    }

    static CompiledSettings? TryLoad()
    {
        try
        {
            using var fs = new FileStream(FilePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
            var s = JsonSerializer.Deserialize<Settings>(fs, Json) ?? new Settings();
            s.InjectDelayMs = Math.Clamp(s.InjectDelayMs, 0, 5000);
            return new CompiledSettings(s);
        }
        catch (Exception ex)
        {
            Log.Write(LogLevel.Error, $"settings.json の読み込みに失敗(直前の設定を維持): {ex.Message}");
            return null;
        }
    }

    public void Dispose()
    {
        _watcher.Dispose();
        _debounce.Dispose();
    }
}
