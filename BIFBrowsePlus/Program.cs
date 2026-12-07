using System.Security.Principal;

namespace BIFBrowsePlus.Tray;

internal static class Program
{
    [STAThread]
    static int Main()
    {
        using var mutex = new Mutex(true, @"Local\BIFBrowsePlus.Tray", out bool created);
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
            Application.ThreadException += (_, e) => Log.Write(LogLevel.Error, $"UI スレッドの例外: {e.Exception}");
            AppDomain.CurrentDomain.UnhandledException += (_, e) => Log.Write(LogLevel.Error, $"未処理の例外: {e.ExceptionObject}");

            Application.Run(new TrayApp());
            return 0;
        }
        finally
        {
            mutex.ReleaseMutex();
        }
    }
}
