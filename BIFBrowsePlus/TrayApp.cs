using System.Diagnostics;
using System.Security.Principal;

namespace BIFBrowsePlus.Tray;

internal sealed class TrayApp : ApplicationContext
{
    readonly NotifyIcon _icon;
    readonly ToolStripMenuItem _toggle;
    readonly SettingsStore _settings;
    readonly InjectionService _service;
    readonly ProcessWatcher _watcher;

    public TrayApp()
    {
        Log.Init();
        _settings = new SettingsStore();
        _service = new InjectionService(_settings);

        var status = new ToolStripMenuItem("BIFBrowsePlus") { Enabled = false };
        _toggle = new ToolStripMenuItem("一時停止", null, (_, _) => TogglePause());
        var openSettings = new ToolStripMenuItem("設定ファイルを開く", null, (_, _) => OpenSettings());
        var openLogs = new ToolStripMenuItem("ログフォルダーを開く", null, (_, _) => OpenLogs());
        var exit = new ToolStripMenuItem("終了", null, (_, _) => ExitApp());

        var menu = new ContextMenuStrip();
        menu.Items.AddRange([status, new ToolStripSeparator(), _toggle, openSettings, openLogs,
                             new ToolStripSeparator(), exit]);

        _icon = new NotifyIcon
        {
            Icon = SystemIcons.Application,
            ContextMenuStrip = menu,
            Visible = true
        };
        _icon.DoubleClick += (_, _) => TogglePause();
        UpdateUi();

        Log.Write(LogLevel.Info, $"起動しました (pid={Environment.ProcessId})");
        StartupChecks();

        _watcher = new ProcessWatcher();
        _watcher.ProcessStarted += _service.OnProcessStarted;
        _watcher.Start();
    }

    void StartupChecks()
    {
        var missing = _service.MissingFiles().ToList();
        if (missing.Count > 0)
        {
            var msg = "必要なファイルがありません: " + string.Join(", ", missing);
            Log.Write(LogLevel.Error, msg);
            _icon.ShowBalloonTip(8000, "BIFBrowsePlus", msg, ToolTipIcon.Error);
        }

        var interactive = InteractiveUser.Get();
        var me = WindowsIdentity.GetCurrent().User;
        if (interactive is not null && me is not null && !interactive.Equals(me))
        {
            const string msg = "ログオン中のユーザーと別のアカウントで昇格して実行されています。対象アプリには注入されません。";
            Log.Write(LogLevel.Error, msg);
            _icon.ShowBalloonTip(8000, "BIFBrowsePlus", msg, ToolTipIcon.Warning);
        }
    }

    void TogglePause()
    {
        _service.Paused = !_service.Paused;
        Log.Write(LogLevel.Info, _service.Paused ? "一時停止" : "再開");
        UpdateUi();
    }

    void UpdateUi()
    {
        bool paused = _service.Paused;
        _toggle.Text = paused ? "再開" : "一時停止";
        _icon.Icon = paused ? SystemIcons.Warning : SystemIcons.Application;
        _icon.Text = paused ? "BIFBrowsePlus - 一時停止中" : "BIFBrowsePlus - 有効";   // 63文字以内
    }

    static void OpenSettings()
    {
        try { Process.Start("notepad.exe", $"\"{SettingsStore.FilePath}\""); }
        catch (Exception ex) { Log.Write(LogLevel.Error, $"設定ファイルを開けません: {ex.Message}"); }
    }

    static void OpenLogs()
    {
        try
        {
            Directory.CreateDirectory(Log.LogDirectory);
            Process.Start(new ProcessStartInfo(Log.LogDirectory) { UseShellExecute = true });
        }
        catch (Exception ex) { Log.Write(LogLevel.Error, $"ログフォルダーを開けません: {ex.Message}"); }
    }

    void ExitApp()
    {
        // 注入済みのプロセスのフックは残る(アンロードしない)
        Log.Write(LogLevel.Info, "終了します");
        _watcher.Dispose();
        _settings.Dispose();
        _icon.Visible = false;
        _icon.Dispose();
        ExitThread();
    }
}
