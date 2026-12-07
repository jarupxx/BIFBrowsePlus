namespace BIFBrowsePlus.Tray;

internal enum LogLevel { Error = 0, Info = 1, Debug = 2 }

internal static class Log
{
    static readonly object Gate = new();
    public static LogLevel Level = LogLevel.Info;

    public static readonly string LogDirectory = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "BIFBrowsePlus", "logs");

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
        if (level > Level) return;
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
