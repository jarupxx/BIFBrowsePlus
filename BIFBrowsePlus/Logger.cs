namespace BIFBrowsePlus;

internal enum LogLevel { Error = 0, Info = 1, Debug = 2 }

internal static class Log
{
    static readonly object Gate = new();
    /// <summary>false なら、何も書き込まない(インストーラーから呼ばれる管理用コマンド用)。</summary>
    public static bool Enabled = true;

    // 設定(logEnabled / logLevel)。Apply で反映する
    static bool _output;
    static LogLevel _level = LogLevel.Info;

    /// <summary>設定を読み込む前のログ。最初の Apply で、設定に応じて書き出すか捨てる。null なら反映済み。</summary>
    static List<(DateTime Time, LogLevel Level, string Message)>? _pending = [];

    static readonly string UserLogDirectory = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "BIFBrowsePlus", "logs");

    /// <summary>ログの保存先。設定ファイルと同じ方式で決まる(Configure を呼ぶまではユーザー別)。</summary>
    public static string LogDirectory { get; private set; } = UserLogDirectory;

    /// <summary>ポータブルなら実行フォルダー\logs、そうでなければ %LocalAppData%\BIFBrowsePlus\logs。
    /// 起動時に ConfigStore.Initialize の後で1回だけ呼ぶ。</summary>
    public static void Configure(bool portable) =>
        LogDirectory = portable ? Path.Combine(AppContext.BaseDirectory, "logs") : UserLogDirectory;

    public static void Init(int keepDays = 7)
    {
        try
        {
            if (!Directory.Exists(LogDirectory)) return;
            foreach (var f in Directory.EnumerateFiles(LogDirectory, "*.log"))
                if (File.GetLastWriteTime(f) < DateTime.Now.AddDays(-keepDays))
                    File.Delete(f);
        }
        catch { /* ログ初期化の失敗で本体を止めない */ }
    }

    /// <summary>ログ出力のオン/オフとレベルを反映する(設定の読み込み・再読み込みのたびに呼ぶ)。</summary>
    public static void Apply(bool output, LogLevel level)
    {
        lock (Gate)
        {
            _output = output;
            _level = level;
            if (_pending is null) return;
            var pending = _pending;
            _pending = null;
            foreach (var e in pending) Append(e.Time, e.Level, e.Message);
        }
    }

    public static void Write(LogLevel level, string message)
    {
        if (!Enabled) return;
        lock (Gate)
        {
            if (_pending is not null) _pending.Add((DateTime.Now, level, message));
            else Append(DateTime.Now, level, message);
        }
    }

    /// <summary>Gate を持った状態で呼ぶこと。</summary>
    static void Append(DateTime time, LogLevel level, string message)
    {
        if (!_output || level > _level) return;
        try
        {
            var file = Path.Combine(LogDirectory, time.ToString("yyyy-MM-dd") + ".log");
            var line = $"{time:HH:mm:ss.fff} [{level}] {message}{Environment.NewLine}";
            Directory.CreateDirectory(LogDirectory);
            File.AppendAllText(file, line);
        }
        catch { /* 同上 */ }
    }
}
