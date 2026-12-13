namespace BIFBrowsePlus;

/// <summary>起動検知 → 判定 → (待機) → 注入 の流れを担当する。
/// Paused 中に起動したプロセスには注入しない。注入済みのフックは残る。</summary>
internal sealed class InjectionService
{
    readonly SettingsStore _settings;
    readonly InjectionPolicy _policy = new();
    readonly Injector _injector = new();
    readonly SemaphoreSlim _gate = new(4);      // 同時に走らせるヘルパーの上限
    volatile bool _paused;

    public InjectionService(SettingsStore settings)
    {
        _settings = settings;
        ApplyMode();
    }

    /// <summary>設定のダイアログの種類を Injector へ反映する。設定の再読み込みを知らせる仕組みは無いので、
    /// 使う直前に読む。変更後に起動したプロセスから新しい種類になる(注入済みのフックはそのまま)。</summary>
    HookMode ApplyMode()
    {
        var mode = _settings.Current.Raw.DialogMode;
        _injector.Mode = mode;
        return mode;
    }

    public bool Paused
    {
        get => _paused;
        set => _paused = value;
    }

    public IEnumerable<string> MissingFiles()
    {
        ApplyMode();                              // 現在の種類に必要な DLL を調べる
        return _injector.MissingFiles();
    }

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
                var mode = ApplyMode();                   // 待機中に設定が変わっていても、最新の種類で注入する
                var r = await _injector.InjectAsync(pid, d.Bits);
                if (r.Success)
                    Log.Write(LogLevel.Info, $"injected pid={pid} x{d.Bits} {mode} {d.Path} (attempts={r.Attempts})");
                else
                    Log.Write(LogLevel.Info, $"inject failed pid={pid} x{d.Bits} {mode} {d.Path}: {r.Description} (attempts={r.Attempts})");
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
