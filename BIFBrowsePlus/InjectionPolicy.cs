using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Security.Principal;
using System.Text;
using System.Text.RegularExpressions;

namespace BIFBrowsePlus;

internal readonly record struct Decision(bool Inject, string Reason, int Bits = 0, string Path = "");

/// <summary>対話ユーザー(=ログオン中ユーザー)のSID。管理者として別アカウントで昇格した場合に
/// 自分自身のSIDと異なるため、同一セッションの explorer.exe から取得する。</summary>
internal static class InteractiveUser
{
    static SecurityIdentifier? _cached;

    public static SecurityIdentifier? Get()
    {
        if (_cached is { } c) return c;

        int own = Process.GetCurrentProcess().SessionId;
        foreach (var p in Process.GetProcessesByName("explorer"))
        {
            using (p)
            {
                if (p.SessionId != own) continue;
                using var h = Native.OpenProcess(Native.PROCESS_QUERY_LIMITED_INFORMATION, false, (uint)p.Id);
                if (h.IsInvalid) continue;
                if (!Native.OpenProcessToken(h, Native.TOKEN_QUERY, out var t)) { t.Dispose(); continue; }
                using (t)
                {
                    if (TokenUtil.TryQuery(t, Native.TokenUser,
                            buf => new SecurityIdentifier(Marshal.ReadIntPtr(buf)), out var sid))
                        return _cached = sid;
                }
            }
        }
        return WindowsIdentity.GetCurrent().User;     // 取得できない場合のフォールバック(キャッシュしない)
    }
}

internal sealed class InjectionPolicy
{
    readonly uint _ownSession = (uint)Process.GetCurrentProcess().SessionId;
    readonly string _windowsDir = WithSep(Environment.GetFolderPath(Environment.SpecialFolder.Windows));
    readonly string _ownDir = WithSep(AppContext.BaseDirectory);

    // ドライブ直下か Program Files 直下の WindowsApps。別ドライブへ導入したアプリも対象にする。
    // 途中の階層にある同名フォルダーは対象にしない
    static readonly Regex WindowsAppsPath = new(
        @"^[A-Z]:\\(Program Files\\)?WindowsApps\\",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.Compiled);

    // Program Files の場所を変更した環境向け。ProgramW6432 は、32ビットで動いていても 64ビット側を指す
    static readonly string SystemWindowsApps = Path.Combine(
        Environment.GetEnvironmentVariable("ProgramW6432")
            ?? Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
        "WindowsApps") + "\\";

    internal static bool IsInWindowsApps(string path) =>
        path.StartsWith(SystemWindowsApps, StringComparison.OrdinalIgnoreCase) || WindowsAppsPath.IsMatch(path);

    static string WithSep(string p) => p.EndsWith('\\') ? p : p + "\\";
    static Decision Skip(string reason, string path = "") => new(false, reason, 0, path);

    public Decision Evaluate(uint pid, CompiledSettings cfg)
    {
        // ---- 第1段階: 常時有効の安全上の除外 ----
        if (pid == 0 || pid == 4) return Skip("system process");
        if (pid == (uint)Environment.ProcessId) return Skip("self");

        using var h = Native.OpenProcess(Native.PROCESS_QUERY_LIMITED_INFORMATION, false, pid);
        if (h.IsInvalid) return Skip($"open failed (error {Marshal.GetLastPInvokeError()})");

        if (!Native.GetExitCodeProcess(h, out uint exit) || exit != Native.STILL_ACTIVE)
            return Skip("already exited");

        if (!Native.ProcessIdToSessionId(pid, out uint session) || session != _ownSession)
            return Skip("other session");

        var path = GetImagePath(h);
        if (path is null) return Skip("image path unavailable");

        if (path.StartsWith(_ownDir, StringComparison.OrdinalIgnoreCase))
            return Skip("own component", path);
        if (path.StartsWith(_windowsDir, StringComparison.OrdinalIgnoreCase))
            return Skip("system directory", path);

        if (!Native.IsWow64Process2(h, out ushort proc, out ushort host))
            return Skip("architecture query failed", path);
        ushort machine = proc != 0 ? proc : host;
        int bits = machine switch
        {
            Native.IMAGE_FILE_MACHINE_I386 => 32,
            Native.IMAGE_FILE_MACHINE_AMD64 => 64,
            _ => 0
        };
        if (bits == 0) return Skip($"unsupported architecture (0x{machine:X4})", path);

        if (IsProtected(h)) return Skip("protected process", path);

        if (!Native.OpenProcessToken(h, Native.TOKEN_QUERY, out var token))
        {
            token.Dispose();
            return Skip("token inaccessible", path);
        }
        using (token)
        {
            if (!TokenUtil.TryQuery(token, Native.TokenIsAppContainer,
                    buf => (uint)Marshal.ReadInt32(buf), out uint appContainer))
                return Skip("token query failed", path);
            if (appContainer != 0) return Skip("AppContainer", path);

            // 整合性レベル: Medium(0x2000)〜High(0x3000) のみ対象。Low 以下と System は除外
            if (!TokenUtil.TryQuery(token, Native.TokenIntegrityLevel, buf =>
                {
                    IntPtr sid = Marshal.ReadIntPtr(buf);
                    int n = Marshal.ReadByte(sid, 1);                  // SubAuthorityCount
                    return (uint)Marshal.ReadInt32(sid, 8 + 4 * (n - 1));   // 最後の SubAuthority = RID
                }, out uint rid))
                return Skip("token query failed", path);
            if (rid < 0x2000 || rid > 0x3000) return Skip($"integrity level 0x{rid:X}", path);

            var interactive = InteractiveUser.Get();
            if (interactive is not null)
            {
                if (!TokenUtil.TryQuery(token, Native.TokenUser,
                        buf => new SecurityIdentifier(Marshal.ReadIntPtr(buf)), out var user))
                    return Skip("token query failed", path);
                if (!user.Equals(interactive)) return Skip("other user", path);
            }
        }

        // ---- 第2段階: 利用者設定 ----
        var name = Path.GetFileName(path);
        if (cfg.Names.Contains(name)) return Skip("excluded name", path);
        if (cfg.MatchesPath(path)) return Skip("excluded path", path);
        if (cfg.Raw.ExcludeWindowsApps && IsInWindowsApps(path))
            return Skip("WindowsApps", path);
        if (cfg.Raw.ExcludeSigned && PeSignature.HasEmbeddedSignature(path))
            return Skip("signed (embedded)", path);

        return new Decision(true, "ok", bits, path);
    }

    static string? GetImagePath(KernelHandle h)
    {
        var sb = new StringBuilder(1024);
        uint n = (uint)sb.Capacity;
        return Native.QueryFullProcessImageNameW(h, 0, sb, ref n) ? sb.ToString() : null;
    }

    /// <summary>PS_PROTECTION が 0 以外なら保護プロセス。取得に失敗した場合も安全側で保護扱い。</summary>
    static bool IsProtected(KernelHandle h)
    {
        int status = Native.NtQueryInformationProcess(h, Native.ProcessProtectionInformation, out byte level, 1, out _);
        return status != 0 || level != 0;
    }
}
