// BrowseHookGuard.h
// Classic(BrowseHookc)と Modern(BrowseHookm)の両方が同じプロセスに入らないようにする。
// どちらの DLL も DllMain の DLL_PROCESS_ATTACH 冒頭で BBP_ClaimHookSlot() を呼び、
// false なら DllMain から FALSE を返す(= LoadLibrary が失敗し、DLL はアンロードされる)。
//
// - 名前付きミューテックスはプロセスごと(PID入り)。DLL はプロセス内で動くので
//   権限や整合性レベルの問題は起きない。
// - ハンドルは意図的に閉じない(プロセス終了まで「このプロセスはフック済み」の印になる)。
// - DllMain はローダロック中なので、CRT を使わず kernel32 だけで組み立てる。
#pragma once
#include <windows.h>

inline bool BBP_ClaimHookSlot()
{
    static const wchar_t kPrefix[] = L"Local\\BIFBrowsePlus.Hook.";
    wchar_t name[64];
    int n = 0;
    for (; kPrefix[n]; ++n) name[n] = kPrefix[n];

    wchar_t digits[11];
    int d = 0;
    DWORD pid = GetCurrentProcessId();
    do { digits[d++] = static_cast<wchar_t>(L'0' + pid % 10); pid /= 10; } while (pid);
    while (d) name[n++] = digits[--d];
    name[n] = L'\0';

    HANDLE h = CreateMutexW(nullptr, FALSE, name);
    if (!h) return false;
    if (GetLastError() == ERROR_ALREADY_EXISTS) { CloseHandle(h); return false; }
    return true;
}
