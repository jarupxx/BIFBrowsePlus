using System.Text;

namespace BIFBrowsePlus;

/// <summary>登録ダイアログに表示する、直前にアクティブだったアプリの情報。</summary>
internal sealed record ActiveWindowInfo(IntPtr Hwnd, uint Pid, string Title, string ExeName, string ExePath);

/// <summary>フォアグラウンドウィンドウの変化を追跡し、「直前にアクティブだった他アプリ」を覚えておく。
/// トレイのメニューを開くとフォアグラウンドはタスクバー側に移るため、メニュー操作時点の
/// アクティブウィンドウではなく、移る前のものを保持する。UI スレッドで Start すること。</summary>
internal sealed class ActiveWindowTracker : IDisposable
{
    // タスクバー/通知領域まわり(これらがアクティブになっても対象アプリとはみなさない)
    static readonly HashSet<string> IgnoredClasses = new(StringComparer.Ordinal)
    {
        "Shell_TrayWnd", "Shell_SecondaryTrayWnd", "NotifyIconOverflowWindow",
        "TopLevelWindowForOverflowXamlIsland", "XamlExplorerHostIslandWindow",
        "ForegroundStaging", "MultitaskingViewFrame", "Progman", "WorkerW"
    };

    readonly Native.WinEventProc _proc;      // GC に回収されないよう保持する
    IntPtr _hook;
    volatile ActiveWindowInfo? _last;

    public ActiveWindowTracker() => _proc = OnEvent;

    public void Start()
    {
        _hook = Native.SetWinEventHook(
            Native.EVENT_SYSTEM_FOREGROUND, Native.EVENT_SYSTEM_FOREGROUND, IntPtr.Zero, _proc, 0, 0,
            Native.WINEVENT_OUTOFCONTEXT | Native.WINEVENT_SKIPOWNPROCESS);   // 自プロセスのウィンドウは無視
        if (_hook == IntPtr.Zero)
            Log.Write(LogLevel.Error, Str.LogForegroundHookFailed);
        Capture(Native.GetForegroundWindow());
    }

    /// <summary>直前のアクティブなアプリ。タイトルはウィンドウが残っていれば現在の値に更新する。</summary>
    public ActiveWindowInfo? Current
    {
        get
        {
            var l = _last;
            if (l is null) return null;
            return Native.IsWindow(l.Hwnd) ? l with { Title = GetTitle(l.Hwnd) } : l;
        }
    }

    void OnEvent(IntPtr hook, uint eventType, IntPtr hwnd, int idObject, int idChild, uint threadId, uint timeMs)
    {
        if (idObject != Native.OBJID_WINDOW || hwnd == IntPtr.Zero) return;
        Capture(hwnd);
    }

    void Capture(IntPtr hwnd)
    {
        try
        {
            var info = Query(hwnd);
            if (info is not null) _last = info;
        }
        catch (Exception ex)
        {
            Log.Write(LogLevel.Debug, Str.LogForegroundQueryFailed(ex.Message));
        }
    }

    static ActiveWindowInfo? Query(IntPtr hwnd)
    {
        if (hwnd == IntPtr.Zero) return null;
        Native.GetWindowThreadProcessId(hwnd, out uint pid);
        if (pid == 0 || pid == (uint)Environment.ProcessId) return null;
        if (IgnoredClasses.Contains(GetClass(hwnd))) return null;

        using var h = Native.OpenProcess(Native.PROCESS_QUERY_LIMITED_INFORMATION, false, pid);
        if (h.IsInvalid) return null;

        var sb = new StringBuilder(1024);
        uint n = (uint)sb.Capacity;
        if (!Native.QueryFullProcessImageNameW(h, 0, sb, ref n)) return null;

        string path = sb.ToString();
        return new ActiveWindowInfo(hwnd, pid, GetTitle(hwnd), Path.GetFileName(path), path);
    }

    static string GetTitle(IntPtr hwnd)
    {
        var sb = new StringBuilder(1024);
        int n = Native.GetWindowTextW(hwnd, sb, sb.Capacity);
        return n > 0 ? sb.ToString() : "";
    }

    static string GetClass(IntPtr hwnd)
    {
        var sb = new StringBuilder(256);
        int n = Native.GetClassNameW(hwnd, sb, sb.Capacity);
        return n > 0 ? sb.ToString() : "";
    }

    public void Dispose()
    {
        if (_hook != IntPtr.Zero)
        {
            Native.UnhookWinEvent(_hook);
            _hook = IntPtr.Zero;
        }
    }
}
