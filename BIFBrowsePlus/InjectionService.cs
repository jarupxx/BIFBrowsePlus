namespace BIFBrowsePlus.Tray;

/// <summary>起動検知 → 判定 → (待機) → 注入 の流れを担当する。
/// Paused 中に起動したプロセスには注入しない。注入済みのフックは残る。</summary>
internal sealed class InjectionService
{
    readonly SettingsStore _settings;
    readonly InjectionPolicy _policy = new();
    readonly Injector _injector = new();
    readonly SemaphoreSlim _gate = new(4);      // 同時に走らせるヘルパーの上限
    volatile bool _paused;

    public InjectionService(SettingsStore settings) => _settings = settings;

    public bool Paused
    {
        get => _paused;
        set => _paused = value;
    }

    public IEnumerable<string> MissingFiles() => _injector.MissingFiles();

    public void OnProcessStarted(uint pid)
    {
        if (_paused) return;
        _ = Task.Run(() => HandleAsync(pid));
    }

    async Task HandleAsync(uint pid)
    {
        try
        {
            var cfg = _settings.Current;

            // 判定は待機の前に行う。除外されるプロセス(大半)は待たせない
            var d = _policy.Evaluate(pid, cfg);
            if (!d.Inject)
            {
                Log.Write(LogLevel.Debug, $"skip pid={pid} {NameOf(d.Path)}: {d.Reason}");
                return;
            }

            // 起動直後のローダー初期化を少し待つ
            if (cfg.Raw.InjectDelayMs > 0) await Task.Delay(cfg.Raw.InjectDelayMs);
            if (_paused) return;

            await _gate.WaitAsync();
            try
            {
                var r = await _injector.InjectAsync(pid, d.Bits);
                if (r.Success)
                    Log.Write(LogLevel.Info, $"injected pid={pid} x{d.Bits} {d.Path} (attempts={r.Attempts})");
                else
                    Log.Write(LogLevel.Info, $"inject failed pid={pid} x{d.Bits} {d.Path}: {r.Description} (attempts={r.Attempts})");
            }
            finally { _gate.Release(); }
        }
        catch (Exception ex)
        {
            Log.Write(LogLevel.Error, $"pid={pid} の処理で例外: {ex.Message}");
        }
    }

    static string NameOf(string path) => string.IsNullOrEmpty(path) ? "-" : Path.GetFileName(path);
}
