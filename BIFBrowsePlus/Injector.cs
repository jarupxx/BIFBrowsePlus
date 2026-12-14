using System.Diagnostics;

namespace BIFBrowsePlus;

internal readonly record struct InjectResult(bool Success, int Code, int Attempts)
{
    public string Description => Injector.Describe(Code);
}

internal enum HookMode { Classic, Modern }

internal sealed class Injector
{
    // BIFInject.cpp の終了コードと対応
    const int RC_ACCESS = 11, RC_ARCH = 12, RC_MEM = 13, RC_THREAD = 14, RC_LOAD = 15, RC_GONE = 16, RC_TIMEOUT = 17;
    const int Spawn_Failed = -1, Helper_Timeout = -3;
    // 対象に既にフックDLL(Classic/Modern どちらか)が入っているため、注入しなかった。成功扱い。
    const int Already_Hooked = -4;

    const int MaxAttempts = 3;
    const int RetryDelayMs = 300;

    readonly string _dir = AppContext.BaseDirectory;

    // 設定の Classic/Modern。変更は「その後に注入するプロセス」から反映される
    // (注入済みのプロセスは、そのプロセスが終了するまで元のモードのまま)。
    volatile HookMode _mode = HookMode.Classic;
    public HookMode Mode { get => _mode; set => _mode = value; }

    // 配布物の全体(インストーラー等の確認用)。実行時の確認は MissingFiles() が現在のモード分だけ見る
    public static readonly string[] RequiredFiles =
    [
        "BIFInject32.exe", "BIFInject64.exe",
        "BrowseHookc32.dll", "BrowseHookc64.dll",
        "BrowseHookm32.dll", "BrowseHookm64.dll",
    ];

    // BrowseHook{c|m}{32|64}.dll
    static string HookDll(HookMode mode, int bits) =>
        $"BrowseHook{(mode == HookMode.Modern ? 'm' : 'c')}{(bits == 64 ? 64 : 32)}.dll";

    public IEnumerable<string> MissingFiles()
    {
        var mode = Mode;
        return new[] { "BIFInject32.exe", "BIFInject64.exe", HookDll(mode, 32), HookDll(mode, 64) }
            .Where(f => !File.Exists(Path.Combine(_dir, f)));
    }

    // フックDLLは DllMain で Local\BIFBrowsePlus.Hook.<pid> という名前付きミューテックスを作り、
    // プロセスの終了まで保持する(BrowseHookGuard.h)。存在すれば Classic/Modern どちらかが入っている。
    // → 常駐側を再起動して「注入済み」の記録が消えていても、二重に注入しようとして失敗・再試行しない。
    static bool IsAlreadyHooked(uint pid)
    {
        try
        {
            if (Mutex.TryOpenExisting($@"Local\BIFBrowsePlus.Hook.{pid}", out var m))
            {
                m.Dispose();
                return true;
            }
        }
        catch (Exception) { }   // 開けない場合は判断できないので、注入側(RC_ACCESS など)に任せる
        return false;
    }

    public async Task<InjectResult> InjectAsync(uint pid, int bits)
    {
        // 注入の途中で設定が変わっても1回の注入内ではぶれないよう、最初に1度だけ読む
        var mode = Mode;
        string helper = Path.Combine(_dir, bits == 64 ? "BIFInject64.exe" : "BIFInject32.exe");
        string dll = Path.Combine(_dir, HookDll(mode, bits));

        if (IsAlreadyHooked(pid))
            return new InjectResult(true, Already_Hooked, 0);

        int code = Spawn_Failed;
        int attempts = 0;
        while (attempts < MaxAttempts)
        {
            attempts++;
            code = await RunAsync(helper, pid, dll);
            if (code == 0 || !IsRetryable(code)) break;
            await Task.Delay(RetryDelayMs);
        }
        return new InjectResult(code == 0, code, attempts);
    }

    // 起動直後でローダー初期化が終わっていない場合などに起きる一時的な失敗だけ再試行する
    static bool IsRetryable(int code) => code is RC_THREAD or RC_LOAD or RC_MEM;

    static async Task<int> RunAsync(string exe, uint pid, string dll)
    {
        try
        {
            var psi = new ProcessStartInfo(exe) { UseShellExecute = false, CreateNoWindow = true };
            psi.ArgumentList.Add(pid.ToString());
            psi.ArgumentList.Add(dll);
            using var p = Process.Start(psi);
            if (p is null) return Spawn_Failed;

            using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(20));
            try
            {
                await p.WaitForExitAsync(cts.Token);
                return p.ExitCode;
            }
            catch (OperationCanceledException)
            {
                try { p.Kill(); } catch { }
                return Helper_Timeout;
            }
        }
        catch (Exception ex)
        {
            Log.Write(LogLevel.Error, Str.LogHelperStartFailed(ex.Message));
            return Spawn_Failed;
        }
    }

    public static string Describe(int code) => code switch
    {
        0 => "success",
        RC_ACCESS => "access denied",
        RC_ARCH => "architecture mismatch",
        RC_MEM => "remote memory allocation/write failed",
        RC_THREAD => "CreateRemoteThread failed",
        RC_LOAD => "LoadLibrary failed in target",
        RC_GONE => "process gone",
        RC_TIMEOUT => "remote thread timeout",
        Spawn_Failed => "helper could not be started",
        Helper_Timeout => "helper timeout",
        Already_Hooked => "already hooked (Classic or Modern); skipped",
        _ => $"helper exit code {code}"
    };
}
