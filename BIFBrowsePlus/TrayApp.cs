using System.Diagnostics;
using System.Security.Principal;

namespace BIFBrowsePlus;

internal sealed class TrayApp : ApplicationContext
{
    readonly NotifyIcon _icon;
    readonly Icon _iconActive;
    readonly Icon _iconPaused;
    readonly ToolStripMenuItem _toggle;
    readonly SettingsStore _settings;
    readonly InjectionService _service;
    readonly ProcessWatcher _watcher;
    readonly ActiveWindowTracker _tracker;
    SettingsForm? _configForm;
    readonly Control _ui = new();                  // 別スレッドからの要求を UI スレッドへ戻すための足場
    EventWaitHandle? _exitEvent;
    RegisteredWaitHandle? _exitWait;
    bool _exiting;

    public TrayApp()
    {
        Log.Init();
        _iconActive = LoadIcon("tray-active.ico", SystemIcons.Application);
        _iconPaused = LoadIcon("tray-paused.ico", SystemIcons.Warning);
        _settings = new SettingsStore();
        BackupService.StartMonitor(_settings);
        Theme.Apply(_settings.Current.Raw.ColorMode);      // メニューなどのウィンドウを作る前に行う
        _service = new InjectionService(_settings);

        var status = new ToolStripMenuItem("BIFBrowsePlus") { Enabled = false };
        _toggle = new ToolStripMenuItem(Str.MenuPause, null, (_, _) => TogglePause());
        var config = new ToolStripMenuItem(Str.MenuSettings, null, (_, _) => ShowConfig());
        var register = new ToolStripMenuItem(Str.MenuRegisterExclusion, null, (_, _) => RegisterExclusion());
        var reset = new ToolStripMenuItem(Str.MenuResetSettings, null, (_, _) => ResetSettings());
        var openSettings = new ToolStripMenuItem(Str.MenuOpenSettings, null, (_, _) => OpenSettings());
        var exit = new ToolStripMenuItem(Str.MenuExit, null, (_, _) => ExitApp());

        var menu = new ContextMenuStrip();
        menu.Items.AddRange([status, new ToolStripSeparator(), _toggle, config, register, openSettings, reset,
                             new ToolStripSeparator(), exit]);

        menu.Font = Control.DefaultFont;                       // メニューは既定フォントを自動では引き継がない
        Theme.ApplyToMenu(menu);

        _icon = new NotifyIcon
        {
            Icon = _iconActive,
            ContextMenuStrip = menu,
            Visible = true
        };
        _icon.DoubleClick += (_, _) => TogglePause();
        UpdateUi();

        Log.Write(LogLevel.Info, Str.LogStarted(Environment.ProcessId));
        StartupChecks();

        _tracker = new ActiveWindowTracker();
        _tracker.Start();

        _watcher = new ProcessWatcher();
        _watcher.ProcessStarted += _service.OnProcessStarted;
        _watcher.Start();

        ListenForExitRequest();

        // 実行ファイルを移動していた場合に、自動起動の登録を現在の場所へ更新する(起動を遅らせないよう別スレッドで)
        Task.Run(AutoStart.VerifyRegisteredPath);
    }

    void StartupChecks()
    {
        var missing = _service.MissingFiles().ToList();
        if (missing.Count > 0)
        {
            var msg = Str.MissingFiles(string.Join(", ", missing));
            Log.Write(LogLevel.Error, msg);
            _icon.ShowBalloonTip(8000, "BIFBrowsePlus", msg, ToolTipIcon.Error);
        }

        var interactive = InteractiveUser.Get();
        var me = WindowsIdentity.GetCurrent().User;
        if (interactive is not null && me is not null && !interactive.Equals(me))
        {
            string msg = Str.ElevatedOtherAccount;
            Log.Write(LogLevel.Error, msg);
            _icon.ShowBalloonTip(8000, "BIFBrowsePlus", msg, ToolTipIcon.Warning);
        }
    }

    void TogglePause()
    {
        _service.Paused = !_service.Paused;
        Log.Write(LogLevel.Info, _service.Paused ? Str.LogPaused : Str.LogResumed);
        UpdateUi();
    }

    void UpdateUi()
    {
        bool paused = _service.Paused;
        _toggle.Text = paused ? Str.MenuResume : Str.MenuPause;
        _icon.Icon = paused ? _iconPaused : _iconActive;
        _icon.Text = paused ? Str.TrayTipPaused : Str.TrayTipActive;   // 63文字以内
    }

    /// <summary>exe に埋め込んだ .ico を読み込む。トレイの表示サイズ(DPI 対応)に合う画像を選ぶ。
    /// 失敗した場合は fallback(システム共有アイコン)を返す。</summary>
    static Icon LoadIcon(string resourceName, Icon fallback)
    {
        try
        {
            using var stream = typeof(TrayApp).Assembly.GetManifestResourceStream(resourceName);
            if (stream is null)
            {
                Log.Write(LogLevel.Error, Str.LogIconNotFound(resourceName));
                return fallback;
            }
            return new Icon(stream, SystemInformation.SmallIconSize);
        }
        catch (Exception ex)
        {
            Log.Write(LogLevel.Error, Str.LogIconLoadFailed(resourceName, ex.Message));
            return fallback;
        }
    }

    /// <summary>`BIFBrowsePlus.exe --exit` からの終了要求を待ち受ける(「終了」メニューと同じ ExitApp を実行する)。</summary>
    void ListenForExitRequest()
    {
        try
        {
            _ = _ui.Handle;                        // UI スレッドであるこのスレッドで、ハンドルを作っておく
            _exitEvent = new EventWaitHandle(false, EventResetMode.ManualReset, AdminCommands.ExitEventName);
            _exitWait = ThreadPool.RegisterWaitForSingleObject(_exitEvent,
                (_, _) =>
                {
                    try { _ui.BeginInvoke((Action)ExitApp); }
                    catch (Exception ex) when (ex is ObjectDisposedException or InvalidOperationException) { }
                },
                null, Timeout.Infinite, executeOnlyOnce: true);
        }
        catch (Exception ex)
        {
            Log.Write(LogLevel.Error, Str.LogExitListenFailed(ex.Message));
        }
    }

    void ShowConfig()
    {
        if (_configForm is { IsDisposed: false })
        {
            _configForm.Activate();
            return;
        }
        _configForm = new SettingsForm(_settings);
        _configForm.FormClosed += (_, _) => _configForm = null;
        _configForm.Show();
        _configForm.Activate();
    }

    /// <summary>直前にアクティブだったアプリを、除外(アプリ名またはパス)へ登録する。</summary>
    void RegisterExclusion()
    {
        var target = _tracker.Current;
        if (target is null)
        {
            MessageBox.Show(Str.NoAppToRegister,
                            "BIFBrowsePlus", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }

        using var dialog = new ExclusionDialog(target, _settings);
        if (dialog.ShowDialog() != DialogResult.OK) return;

        string msg = dialog.Added
            ? Str.ExclusionRegistered(dialog.Registered)
            : Str.ExclusionAlready(dialog.Registered);
        _icon.ShowBalloonTip(5000, "BIFBrowsePlus", msg, ToolTipIcon.Info);
    }

    /// <summary>設定を bbpsettings.json.default の値に戻す(直前の内容は backup フォルダーに残す)。</summary>
    void ResetSettings()
    {
        var answer = MessageBox.Show(
            Str.ConfirmReset,
            "BIFBrowsePlus", MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2);
        if (answer != DialogResult.Yes) return;

        if (ConfigStore.TryResetToTemplate(out string error))
        {
            _settings.Reload();
            _icon.ShowBalloonTip(5000, "BIFBrowsePlus", Str.ResetDone, ToolTipIcon.Info);
        }
        else
        {
            _icon.ShowBalloonTip(8000, "BIFBrowsePlus", Str.ResetFailed(error), ToolTipIcon.Error);
        }
    }

    static void OpenSettings()
    {
        try { Process.Start("notepad.exe", $"\"{SettingsStore.FilePath}\""); }
        catch (Exception ex) { Log.Write(LogLevel.Error, Str.LogOpenSettingsFailed(ex.Message)); }
    }

    static void OpenLogs()
    {
        try
        {
            Directory.CreateDirectory(Log.LogDirectory);
            Process.Start(new ProcessStartInfo(Log.LogDirectory) { UseShellExecute = true });
        }
        catch (Exception ex) { Log.Write(LogLevel.Error, Str.LogOpenLogsFailed(ex.Message)); }
    }

    void ExitApp()
    {
        if (_exiting) return;                      // メニューと --exit が重なっても、1 回だけ実行する
        _exiting = true;

        // 注入済みのプロセスのフックは残る(アンロードしない)
        Log.Write(LogLevel.Info, Str.LogExiting);
        _configForm?.Close();
        _watcher.Dispose();
        _tracker.Dispose();
        _settings.Dispose();
        _icon.Visible = false;
        _icon.Dispose();
        _exitWait?.Unregister(null);
        _exitEvent?.Dispose();
        _ui.Dispose();
        // フォールバック時は SystemIcons の共有インスタンスなので破棄しない
        if (!ReferenceEquals(_iconActive, SystemIcons.Application)) _iconActive.Dispose();
        if (!ReferenceEquals(_iconPaused, SystemIcons.Warning)) _iconPaused.Dispose();
        ExitThread();
    }
}
