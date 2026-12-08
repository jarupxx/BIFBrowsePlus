using System.Security.Principal;

namespace BIFBrowsePlus;

internal static class Program
{
    [STAThread]
    static int Main()
    {
        using var mutex = new Mutex(true, @"Local\BIFBrowsePlus", out bool created);
        if (!created) return 0;                              // 多重起動の防止

        try
        {
            using var id = WindowsIdentity.GetCurrent();
            if (!new WindowsPrincipal(id).IsInRole(WindowsBuiltInRole.Administrator))
            {
                MessageBox.Show("管理者として実行してください。", "BIFBrowsePlus",
                                MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return 1;
            }

            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.SetHighDpiMode(HighDpiMode.SystemAware);
            Application.SetDefaultFont(Theme.CreateUiFont());      // すべての画面の既定フォント(最初のウィンドウより前に設定)
            Application.ThreadException += (_, e) => Log.Write(LogLevel.Error, $"UI スレッドの例外: {e.Exception}");
            AppDomain.CurrentDomain.UnhandledException += (_, e) => Log.Write(LogLevel.Error, $"未処理の例外: {e.ExceptionObject}");

            // 設定ファイルの場所を決め、ひな形を検証する(SettingsStore を作る前に行う)。
            // ひな形に問題があれば起動しない
            if (!ConfigStore.Initialize(out string initError))
            {
                MessageBox.Show(initError, "BIFBrowsePlus", MessageBoxButtons.OK, MessageBoxIcon.Error);
                return 1;
            }
            Log.Configure(ConfigStore.IsPortable);
            Log.Write(LogLevel.Info,
                $"設定ファイル: {ConfigStore.FilePath} ({(ConfigStore.IsPortable ? "ポータブル" : "ユーザー別")})");

            // 設定ファイルが読めない場合は、バックアップから復元する(不足キーの補完より前に行う)
            var startup = BackupService.OnStartup();
            if (startup.Recovered)
                MessageBox.Show("設定ファイルを読み込めなかったため、バックアップから復元しました。\n\n" +
                                "復元元: " + startup.From +
                                (startup.BrokenCopy is not null ? "\n元のファイル: " + startup.BrokenCopy : ""),
                                "BIFBrowsePlus", MessageBoxButtons.OK, MessageBoxIcon.Warning);

            // 設定ファイルの不足キーの補完と不正値の置き換え
            var repair = ConfigStore.RepairUserConfig();
            if (repair.ToMessage() is { } repairMessage)
                MessageBox.Show(repairMessage, "BIFBrowsePlus", MessageBoxButtons.OK, MessageBoxIcon.Warning);

            Application.Run(new TrayApp());
            BackupService.OnExit();                          // 終了時に、最新のバックアップを更新する
            return 0;
        }
        finally
        {
            mutex.ReleaseMutex();
        }
    }
}
