using System.Diagnostics;

namespace BIFBrowsePlus.Tray;

internal readonly record struct InjectResult(bool Success, int Code, int Attempts)
{
    public string Description => Injector.Describe(Code);
}

internal sealed class Injector
{
    // BIFInject.cpp の終了コードと対応
    const int RC_ACCESS = 11, RC_ARCH = 12, RC_MEM = 13, RC_THREAD = 14, RC_LOAD = 15, RC_GONE = 16, RC_TIMEOUT = 17;
    const int Spawn_Failed = -1, Helper_Timeout = -3;

    const int MaxAttempts = 3;
    const int RetryDelayMs = 300;

    readonly string _dir = AppContext.BaseDirectory;

    public static readonly string[] RequiredFiles =
        ["BIFInject32.exe", "BIFInject64.exe", "BrowseHookx86.dll", "BrowseHookx64.dll"];

    public IEnumerable<string> MissingFiles() =>
        RequiredFiles.Where(f => !File.Exists(Path.Combine(_dir, f)));

    public async Task<InjectResult> InjectAsync(uint pid, int bits)
    {
        string helper = Path.Combine(_dir, bits == 64 ? "BIFInject64.exe" : "BIFInject32.exe");
        string dll = Path.Combine(_dir, bits == 64 ? "BrowseHookx64.dll" : "BrowseHookx86.dll");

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
            Log.Write(LogLevel.Error, $"ヘルパー起動に失敗: {ex.Message}");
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
        _ => $"helper exit code {code}"
    };
}
