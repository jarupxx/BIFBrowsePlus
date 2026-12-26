// BIFInject.cpp
// 使い方: BIFInject32.exe|BIFInject64.exe <pid> <フックdllパス>
// 実行中のプロセスへ DLL を注入する常駐側ヘルパー。対象と同じビット数でビルドして使う。
//   x86 ビルド → BIFInject32.exe / x64 ビルド → BIFInject64.exe
// 終了コード: 0=成功, 以下は失敗(Injector.cs と対応)
#include <windows.h>
#include <shellapi.h>
#include <string>
#pragma comment(lib, "shell32.lib")
#pragma comment(linker, "/SUBSYSTEM:WINDOWS")

enum : int {
    RC_OK = 0,
    RC_ARGS = 10,     // 引数不正
    RC_ACCESS = 11,   // OpenProcess が拒否された(再試行しない)
    RC_ARCH = 12,     // ビット数不一致
    RC_MEM = 13,      // リモートメモリの確保/書き込み失敗
    RC_THREAD = 14,   // CreateRemoteThread 失敗(再試行可)
    RC_LOAD = 15,     // LoadLibraryW が失敗(再試行可)
    RC_GONE = 16,     // プロセスが既に終了/存在しない
    RC_TIMEOUT = 17   // リモートスレッドが完了しない
};

// 注入を許可するのは、この exe と同じフォルダーにある同じビット数のフック DLL だけ
static bool IsAllowedDll(const std::wstring& dll)
{
    std::wstring dir(32768, L'\0');
    DWORD n = GetModuleFileNameW(nullptr, &dir[0], static_cast<DWORD>(dir.size()));
    if (n == 0 || n >= dir.size()) return false;
    dir.resize(n);
    size_t sep = dir.find_last_of(L'\\');
    if (sep == std::wstring::npos) return false;
    dir.resize(sep + 1);

#ifdef _WIN64
    const wchar_t* names[] = { L"BrowseHookc64.dll", L"BrowseHookm64.dll" };
#else
    const wchar_t* names[] = { L"BrowseHookc32.dll", L"BrowseHookm32.dll" };
#endif
    for (const wchar_t* name : names) {
        std::wstring allowed = dir + name;
        if (CompareStringOrdinal(allowed.c_str(), -1, dll.c_str(), -1, TRUE) == CSTR_EQUAL)
            return true;
    }
    return false;
}

static USHORT EffectiveMachine(HANDLE h)
{
    USHORT proc = IMAGE_FILE_MACHINE_UNKNOWN, host = IMAGE_FILE_MACHINE_UNKNOWN;
    if (!IsWow64Process2(h, &proc, &host)) return IMAGE_FILE_MACHINE_UNKNOWN;
    return proc != IMAGE_FILE_MACHINE_UNKNOWN ? proc : host;
}

static int InjectInto(HANDLE hProc, const std::wstring& dll)
{
    DWORD ec = 0;
    if (!GetExitCodeProcess(hProc, &ec) || ec != STILL_ACTIVE) return RC_GONE;

    USHORT t = EffectiveMachine(hProc);
    USHORT m = EffectiveMachine(GetCurrentProcess());
    if (t == IMAGE_FILE_MACHINE_UNKNOWN || t != m) return RC_ARCH;

    HMODULE hK32 = GetModuleHandleW(L"kernel32.dll");
    FARPROC fn = hK32 ? GetProcAddress(hK32, "LoadLibraryW") : nullptr;
    if (!fn) return RC_THREAD;
    auto pLoadLibraryW = reinterpret_cast<LPTHREAD_START_ROUTINE>(fn);

    SIZE_T bytes = (dll.size() + 1) * sizeof(wchar_t);
    LPVOID remote = VirtualAllocEx(hProc, nullptr, bytes, MEM_COMMIT | MEM_RESERVE, PAGE_READWRITE);

    if (!remote) return RC_MEM;
    if (!WriteProcessMemory(hProc, remote, dll.c_str(), bytes, nullptr)) {
        VirtualFreeEx(hProc, remote, 0, MEM_RELEASE);
        return RC_MEM;
    }

    HANDLE th = CreateRemoteThread(hProc, nullptr, 0, pLoadLibraryW, remote, 0, nullptr);
    if (!th) {
        VirtualFreeEx(hProc, remote, 0, MEM_RELEASE);
        return RC_THREAD;
    }

    if (WaitForSingleObject(th, 10000) != WAIT_OBJECT_0) {
        // スレッドが読み取り中の可能性があるため、リモートメモリは解放しない
        CloseHandle(th);
        return RC_TIMEOUT;
    }
    DWORD code = 0;
    GetExitCodeThread(th, &code);      // LoadLibraryW の戻り値(下位32bit)。0なら失敗
    CloseHandle(th);
    VirtualFreeEx(hProc, remote, 0, MEM_RELEASE);
    return code != 0 ? RC_OK : RC_LOAD;
}

int WINAPI wWinMain(
    _In_ HINSTANCE,
    _In_opt_ HINSTANCE,
    _In_ PWSTR,
    _In_ int)
{
    int argc = 0;
    LPWSTR* argv = CommandLineToArgvW(GetCommandLineW(), &argc);
    if (!argv) return RC_ARGS;
    if (argc != 3) { LocalFree(argv); return RC_ARGS; }

    wchar_t* end = nullptr;
    DWORD pid = wcstoul(argv[1], &end, 10);
    bool badPid = (pid == 0 || *end != L'\0');
    std::wstring dll = argv[2];
    LocalFree(argv);
    if (badPid || !IsAllowedDll(dll)) return RC_ARGS;

    HANDLE hProc = OpenProcess(PROCESS_CREATE_THREAD | PROCESS_QUERY_INFORMATION |
                               PROCESS_VM_OPERATION | PROCESS_VM_WRITE | PROCESS_VM_READ,
                               FALSE, pid);
    if (!hProc)
        return GetLastError() == ERROR_ACCESS_DENIED ? RC_ACCESS : RC_GONE;

    int rc = InjectInto(hProc, dll);
    CloseHandle(hProc);
    return rc;
}
