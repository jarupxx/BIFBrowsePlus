using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32.SafeHandles;

namespace BIFBrowsePlus.Tray;

internal sealed class KernelHandle : SafeHandleZeroOrMinusOneIsInvalid
{
    public KernelHandle() : base(true) { }
    protected override bool ReleaseHandle() => Native.CloseHandle(handle);
}

internal static class Native
{
    public const uint PROCESS_QUERY_LIMITED_INFORMATION = 0x1000;
    public const uint TOKEN_QUERY = 0x0008;
    public const uint STILL_ACTIVE = 259;

    public const int TokenUser = 1;
    public const int TokenIntegrityLevel = 25;
    public const int TokenIsAppContainer = 29;
    public const int ProcessProtectionInformation = 61;   // NtQueryInformationProcess

    public const ushort IMAGE_FILE_MACHINE_I386 = 0x014C;
    public const ushort IMAGE_FILE_MACHINE_AMD64 = 0x8664;

    public const int ERROR_INSUFFICIENT_BUFFER = 122;

    [DllImport("kernel32.dll", SetLastError = true)]
    public static extern KernelHandle OpenProcess(uint access, [MarshalAs(UnmanagedType.Bool)] bool inherit, uint pid);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool CloseHandle(IntPtr h);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool QueryFullProcessImageNameW(KernelHandle h, uint flags, StringBuilder name, ref uint size);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool ProcessIdToSessionId(uint pid, out uint session);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool IsWow64Process2(KernelHandle h, out ushort processMachine, out ushort nativeMachine);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool GetExitCodeProcess(KernelHandle h, out uint code);

    [DllImport("advapi32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool OpenProcessToken(KernelHandle h, uint access, out KernelHandle token);

    [DllImport("advapi32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool GetTokenInformation(KernelHandle token, int cls, IntPtr buf, int len, out int ret);

    [DllImport("ntdll.dll")]
    public static extern int NtQueryInformationProcess(KernelHandle h, int cls, out byte info, int len, out int ret);
}

internal static class TokenUtil
{
    /// <summary>GetTokenInformation を2段階で呼び、read でバッファから値を取り出す。</summary>
    public static bool TryQuery<T>(KernelHandle token, int cls, Func<IntPtr, T> read, out T value)
    {
        value = default!;
        int size = 256;
        for (int i = 0; i < 2; i++)
        {
            IntPtr buf = Marshal.AllocHGlobal(size);
            try
            {
                if (Native.GetTokenInformation(token, cls, buf, size, out int need))
                {
                    value = read(buf);
                    return true;
                }
                if (Marshal.GetLastPInvokeError() != Native.ERROR_INSUFFICIENT_BUFFER) return false;
                size = need;
            }
            finally { Marshal.FreeHGlobal(buf); }
        }
        return false;
    }
}
