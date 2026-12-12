// bbpcli.cpp
// 使い方: bbpclic32.exe <target.exe> [args...]   (他に bbpclic64 / bbpclim32 / bbpclim64)
// 同じフォルダーの対応する BrowseHook DLL を対象プロセスへ注入する。
//   bbpclic32.exe -> BrowseHookc32.dll  (Classic: 従来のダイアログ)
//   bbpclic64.exe -> BrowseHookc64.dll
//   bbpclim32.exe -> BrowseHookm32.dll  (Modern: 新しいダイアログ)
//   bbpclim64.exe -> BrowseHookm64.dll
// Modern 版は BBP_MODERN を定義してビルドする(vcxproj)。
// 注意: ランチャーと対象アプリのビット数(32/64)を合わせること。
// 動作要件: Windows 10 1709 以降 (IsWow64Process2 を使用)
#include <windows.h>
#include <shlwapi.h>
#include <stdio.h>
#include <string>
#pragma comment(lib, "shlwapi.lib")

#if defined(BBP_MODERN)
  #ifdef _WIN64
  static constexpr const wchar_t* kHookDllName = L"BrowseHookm64.dll";
  #else
  static constexpr const wchar_t* kHookDllName = L"BrowseHookm32.dll";
  #endif
  static constexpr const wchar_t* kAppName = L"bbpclim";
#else
  #ifdef _WIN64
  static constexpr const wchar_t* kHookDllName = L"BrowseHookc64.dll";
  #else
  static constexpr const wchar_t* kHookDllName = L"BrowseHookc32.dll";
  #endif
  static constexpr const wchar_t* kAppName = L"bbpclic";
#endif

static bool IsBlank(wchar_t c) { return c == L' ' || c == L'\t'; }

// コマンドライン先頭(このexe自身)を読み飛ばして残りを返す
static std::wstring SkipFirstToken(const wchar_t* cmd)
{
    const wchar_t* p = cmd;
    while (IsBlank(*p)) ++p;
    if (*p == L'"') { ++p; while (*p && *p != L'"') ++p; if (*p) ++p; }
    else            { while (*p && !IsBlank(*p)) ++p; }
    while (IsBlank(*p)) ++p;
    return p;
}

// ランチャーと対象のアーキテクチャ(IMAGE_FILE_MACHINE_*)を比較する。
// ARM64 上のネイティブ/エミュレーション混在も判定できる。
static USHORT EffectiveMachine(HANDLE h)
{
    USHORT proc = IMAGE_FILE_MACHINE_UNKNOWN, host = IMAGE_FILE_MACHINE_UNKNOWN;
    if (!IsWow64Process2(h, &proc, &host)) return IMAGE_FILE_MACHINE_UNKNOWN;
    // proc が UNKNOWN なら WOW64 ではなくホストのネイティブ実行
    return proc != IMAGE_FILE_MACHINE_UNKNOWN ? proc : host;
}

static bool SameArch(HANDLE hTarget)
{
    USHORT t = EffectiveMachine(hTarget);
    USHORT m = EffectiveMachine(GetCurrentProcess());
    return t != IMAGE_FILE_MACHINE_UNKNOWN && t == m;
}

static bool FindExe(const std::wstring& name, wchar_t (&full)[MAX_PATH])
{
    DWORD n = SearchPathW(nullptr, name.c_str(), L".exe", MAX_PATH, full, nullptr);
    if (n == 0 || n >= MAX_PATH) return false;
    DWORD attr = GetFileAttributesW(full);
    return attr != INVALID_FILE_ATTRIBUTES && !(attr & FILE_ATTRIBUTE_DIRECTORY);
}

// 対象exeのフルパスを解決する。
// 引用符あり: 閉じ引用符まで。なし: CreateProcess と同様に、空白位置で
// 区切りを順に伸ばしながら実在するファイルを探す(C:\Program Files\a.exe 対策)。
static bool ResolveTarget(const std::wstring& args, wchar_t (&full)[MAX_PATH])
{
    if (args[0] == L'"') {
        size_t e = args.find(L'"', 1);
        return FindExe(args.substr(1, e == std::wstring::npos ? e : e - 1), full);
    }
    for (size_t i = 1; i <= args.size(); ++i) {
        if ((i == args.size() || IsBlank(args[i])) && FindExe(args.substr(0, i), full))
            return true;
    }
    return false;
}

static bool Inject(HANDLE hProc, const std::wstring& dll)
{
    SIZE_T bytes = (dll.size() + 1) * sizeof(wchar_t);
    LPVOID remote = VirtualAllocEx(hProc, nullptr, bytes, MEM_COMMIT | MEM_RESERVE, PAGE_READWRITE);
    if (!remote) return false;
    if (!WriteProcessMemory(hProc, remote, dll.c_str(), bytes, nullptr)) {
        VirtualFreeEx(hProc, remote, 0, MEM_RELEASE);
        return false;
    }
    HMODULE hK32 = GetModuleHandleW(L"kernel32.dll");
    FARPROC fn = hK32 ? GetProcAddress(hK32, "LoadLibraryW") : nullptr;
    if (!fn) return false;
    auto pLoadLibraryW = reinterpret_cast<LPTHREAD_START_ROUTINE>(fn);
    HANDLE th = CreateRemoteThread(hProc, nullptr, 0, pLoadLibraryW, remote, 0, nullptr);
    if (!th) {
        VirtualFreeEx(hProc, remote, 0, MEM_RELEASE);
        return false;
    }
    WaitForSingleObject(th, 10000);
    DWORD code = 0;
    // LoadLibraryW の戻り値(HMODULE)の下位32bit。0なら失敗とみなす
    // (64bit でベースアドレス下位32bitが0になる確率は事実上無視できる)
    GetExitCodeThread(th, &code);
    CloseHandle(th);
    VirtualFreeEx(hProc, remote, 0, MEM_RELEASE);
    return code != 0;
}

int wmain()
{
    std::wstring args = SkipFirstToken(GetCommandLineW());
    if (args.empty()) {
        MessageBoxW(nullptr, L"使い方: bbpclic32/64.exe, bbpclim32/64.exe <target.exe> [引数...]",
                    kAppName, MB_ICONINFORMATION);
        return 1;
    }

    // DLLパス(ランチャーと同じフォルダー)
    wchar_t self[MAX_PATH];
    GetModuleFileNameW(nullptr, self, MAX_PATH);
    PathRemoveFileSpecW(self);
    std::wstring dll = std::wstring(self) + L"\\" + kHookDllName;
    if (!PathFileExistsW(dll.c_str())) {
        std::wstring msg = std::wstring(kHookDllName) + L" が見つかりません。";
        MessageBoxW(nullptr, msg.c_str(), kAppName, MB_ICONERROR);
        return 2;
    }

    // 対象exeを解決。成功すれば lpApplicationName に渡して曖昧さをなくし、
    // 作業ディレクトリもそのフォルダーにする。失敗時は CreateProcess に任せ、
    // 作業ディレクトリは親から継承する。
    wchar_t full[MAX_PATH] = {};
    wchar_t workDir[MAX_PATH] = {};
    bool resolved = ResolveTarget(args, full);
    if (resolved) {
        wcsncpy_s(workDir, full, _TRUNCATE);
        PathRemoveFileSpecW(workDir);
    }

    STARTUPINFOW si = { sizeof(si) };
    PROCESS_INFORMATION pi = {};
    std::wstring cmd = args;            // CreateProcessWは書き換え可能なバッファが必要
    if (!CreateProcessW(resolved ? full : nullptr, &cmd[0], nullptr, nullptr, FALSE,
                        CREATE_SUSPENDED, nullptr, resolved ? workDir : nullptr, &si, &pi)) {
        DWORD err = GetLastError();
        wchar_t msg[256];
        if (err == ERROR_ELEVATION_REQUIRED)
            swprintf_s(msg, L"対象アプリは管理者権限を要求します。\n"
                            L"bbpcli を管理者として実行してください。(エラー %lu)", err);
        else
            swprintf_s(msg, L"起動に失敗しました (エラー %lu)", err);
        MessageBoxW(nullptr, msg, kAppName, MB_ICONERROR);
        return 3;
    }

    if (!SameArch(pi.hProcess)) {
        TerminateProcess(pi.hProcess, 1);
        CloseHandle(pi.hThread);
        CloseHandle(pi.hProcess);
        MessageBoxW(nullptr, L"ビット数(32/64)が一致しません。対応するビルドのランチャー/DLLを使ってください。",
                    kAppName, MB_ICONERROR);
        return 4;
    }

    bool injected = Inject(pi.hProcess, dll);

    // 警告表示中に対象を止めたままにしないよう、先に再開する
    ResumeThread(pi.hThread);
    CloseHandle(pi.hThread);
    CloseHandle(pi.hProcess);

    if (!injected) {
        MessageBoxW(nullptr, L"DLLの注入に失敗しました。フックなしで起動しました。",
                    kAppName, MB_ICONWARNING);
    }
    return 0;
}
