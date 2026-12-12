// BrowseHookc.cpp
// SHBrowseForFolderA/W をフックし、ulFlags に BIF_EDITBOX を追加する DLL
// 依存: MinHook (https://github.com/TsudaKageyu/minhook)
#include <windows.h>
#include <shlobj.h>
#include "MinHook.h"
#include "BrowseHookGuard.h"

typedef PIDLIST_ABSOLUTE (WINAPI *PFN_SHBrowseA)(LPBROWSEINFOA);
typedef PIDLIST_ABSOLUTE (WINAPI *PFN_SHBrowseW)(LPBROWSEINFOW);

static PFN_SHBrowseA g_origA = nullptr;
static PFN_SHBrowseW g_origW = nullptr;

// 呼び出し元の構造体は書き換えず、コピーにフラグを足して渡す。
// iImage は出力パラメーターなので、戻り値と一緒に呼び出し元へ書き戻す。
static PIDLIST_ABSOLUTE WINAPI HookA(LPBROWSEINFOA bi)
{
    if (!bi) return g_origA(bi);
    BROWSEINFOA copy = *bi;
    copy.ulFlags |= BIF_EDITBOX;          // 0x0010
    PIDLIST_ABSOLUTE r = g_origA(&copy);
    bi->iImage = copy.iImage;
    return r;
}

static PIDLIST_ABSOLUTE WINAPI HookW(LPBROWSEINFOW bi)
{
    if (!bi) return g_origW(bi);
    BROWSEINFOW copy = *bi;
    copy.ulFlags |= BIF_EDITBOX;
    PIDLIST_ABSOLUTE r = g_origW(&copy);
    bi->iImage = copy.iImage;
    return r;
}

static void InstallHooks()
{
    LoadLibraryW(L"shell32.dll");
    if (MH_Initialize() != MH_OK) return;
    MH_CreateHookApi(L"shell32", "SHBrowseForFolderA", (LPVOID)HookA, (LPVOID*)&g_origA);
    MH_CreateHookApi(L"shell32", "SHBrowseForFolderW", (LPVOID)HookW, (LPVOID*)&g_origW);
    MH_EnableHook(MH_ALL_HOOKS);
}

// ローダロック外(DllMain 復帰後)で実行される
static DWORD WINAPI InitThread(LPVOID)
{
    InstallHooks();
    return 0;
}

BOOL WINAPI DllMain(HINSTANCE hInst, DWORD reason, LPVOID reserved)
{
    if (reason == DLL_PROCESS_ATTACH) {
        if (!BBP_ClaimHookSlot()) return FALSE;   // 既に Classic/Modern のどちらかが入っている
        DisableThreadLibraryCalls(hInst);
        // ローダロック中なので重い処理は避け、スレッドを作るだけにする
        HANDLE h = CreateThread(nullptr, 0, InitThread, nullptr, 0, nullptr);
        if (h) CloseHandle(h);
    } else if (reason == DLL_PROCESS_DETACH && !reserved) {
        // reserved != nullptr はプロセス終了時。その場合は何もしない
        MH_Uninitialize();
    }
    return TRUE;
}
