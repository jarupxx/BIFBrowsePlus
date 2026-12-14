using System.Diagnostics;
using System.Management;

namespace BIFBrowsePlus;

/// <summary>新規プロセスの起動を通知する。WMI(Win32_ProcessStartTrace)を使い、
/// 購読に失敗したら 250ms 間隔のポーリングに切り替える。</summary>
internal sealed class ProcessWatcher : IDisposable
{
    public event Action<uint>? ProcessStarted;

    ManagementEventWatcher? _wmi;
    CancellationTokenSource? _pollCts;
    volatile bool _disposed;

    public void Start()
    {
        try
        {
            var query = new WqlEventQuery("SELECT * FROM Win32_ProcessStartTrace");
            _wmi = new ManagementEventWatcher(new ManagementScope(@"\\.\root\CIMV2"), query);
            _wmi.EventArrived += (_, e) =>
            {
                try { ProcessStarted?.Invoke(Convert.ToUInt32(e.NewEvent["ProcessID"])); }
                catch (Exception ex) { Log.Write(LogLevel.Error, Str.LogStartEventFailed(ex.Message)); }
            };
            _wmi.Stopped += (_, _) =>
            {
                if (_disposed) return;
                Log.Write(LogLevel.Error, Str.LogWmiStopped);
                StartPolling();
            };
            _wmi.Start();
            Log.Write(LogLevel.Info, Str.LogWatchStartedWmi);
        }
        catch (Exception ex)
        {
            Log.Write(LogLevel.Error, Str.LogWmiSubscribeFailed(ex.Message));
            _wmi?.Dispose();
            _wmi = null;
            StartPolling();
        }
    }

    void StartPolling()
    {
        if (_disposed || _pollCts is not null) return;
        _pollCts = new CancellationTokenSource();
        var token = _pollCts.Token;
        Log.Write(LogLevel.Info, Str.LogWatchStartedPolling);

        _ = Task.Run(async () =>
        {
            try
            {
                var known = SnapshotIds();
                using var timer = new PeriodicTimer(TimeSpan.FromMilliseconds(250));
                while (await timer.WaitForNextTickAsync(token))
                {
                    var now = SnapshotIds();
                    foreach (int id in now)
                        if (!known.Contains(id)) ProcessStarted?.Invoke((uint)id);
                    known = now;
                }
            }
            catch (OperationCanceledException) { }
            catch (Exception ex) { Log.Write(LogLevel.Error, Str.LogPollingFailed(ex.Message)); }
        });
    }

    static HashSet<int> SnapshotIds()
    {
        var ps = Process.GetProcesses();
        try { return ps.Select(p => p.Id).ToHashSet(); }
        finally { foreach (var p in ps) p.Dispose(); }
    }

    public void Dispose()
    {
        _disposed = true;
        _pollCts?.Cancel();
        try { _wmi?.Stop(); } catch { }
        _wmi?.Dispose();
    }
}
