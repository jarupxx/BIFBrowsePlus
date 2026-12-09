namespace BIFBrowsePlus;

internal enum LogLevel { Error = 0, Info = 1, Debug = 2 }

internal static class Log
{
    static readonly object Gate = new();
    public static LogLevel Level = LogLevel.Info;

    /// <summary>false なら、何も書き込まない(インストーラーから呼ばれる管理用コマンド用)。</summary>
    public static bool Enabled = true;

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
            Directory.CreateDirectory(LogDirectory);
            foreach (var f in Directory.EnumerateFiles(LogDirectory, "*.log"))
                if (File.GetLastWriteTime(f) < DateTime.Now.AddDays(-keepDays))
                    File.Delete(f);
        }
        catch { /* ログ初期化の失敗で本体を止めない */ }
    }

    public static void Write(LogLevel level, string message)
    {
        if (!Enabled || level > Level) return;
        try
        {
            var now = DateTime.Now;
            var file = Path.Combine(LogDirectory, now.ToString("yyyy-MM-dd") + ".log");
            var line = $"{now:HH:mm:ss.fff} [{level}] {message}{Environment.NewLine}";
            lock (Gate)
            {
                Directory.CreateDirectory(LogDirectory);
                File.AppendAllText(file, line);
            }
        }
        catch { /* 同上 */ }
    }
}
