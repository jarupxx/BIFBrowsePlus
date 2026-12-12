// BrowseHookm.cpp
// SHBrowseForFolderA/W をフックし、IFileOpenDialog (FOS_PICKFOLDERS) で処理する DLL
//
// ビルド: x86 → BrowseHookm32.dll / x64 → BrowseHookm64.dll
//   リンク: ole32.lib shell32.lib shlwapi.lib uuid.lib + MinHook (libMinHook.x86/x64)
//   C++17 以上。MinHook 以外のフックライブラリを使う場合は InstallHooks() だけ差し替える。
//
// 互換の方針:
//   - BFFCALLBACK は「非表示のプロキシウィンドウ」を HWND として渡して再現する。
//       BFFM_INITIALIZED / BFFM_SELCHANGED を送り、
//       BFFM_SETSELECTION(A/W) / BFFM_ENABLEOK / BFFM_SETOKTEXT を受ける。
//       BFFM_SETEXPANDED は開くフォルダーの指定(SetDefaultFolder+SetFolder)として扱う。
//       (BFFM_SETSTATUSTEXT は無視)
//   - 初期フォルダー/選択/説明文/クライアントGUID/CLSCTX の扱いは、
//     .NET の FolderBrowserDialog.cs(Vista スタイル実装)を参考にしている。
//   - 再現できない指定(ファイル/プリンター/コンピューター選択、pidlRoot 指定など)と
//     ダイアログ生成失敗時は、元の SHBrowseForFolder に任せる。

#include <windows.h>
#include <shlobj.h>
#include <shobjidl.h>
#include <shlwapi.h>
#include <string>
#include <MinHook.h>
#include "BrowseHookGuard.h"

#pragma comment(lib, "ole32.lib")
#pragma comment(lib, "shell32.lib")
#pragma comment(lib, "shlwapi.lib")
#pragma comment(lib, "uuid.lib")

static HMODULE g_hMod = nullptr;

// --- 動作設定 -----------------------------------------------------------
// BROWSEINFO の lpszTitle は「ツリーの上に出す説明文」。.NET の FolderBrowserDialog と同様、
// 既定ではタイトルではなくダイアログ内の説明テキスト(IFileDialogCustomize::AddText)にする。
static constexpr bool kDescriptionAsTitle = false;
// IFileDialog::SetClientGuid で、このフック用に最終フォルダー/位置/サイズの保存先を分ける。
// (アプリ本来のファイルダイアログの履歴と混ざらない)。不要なら false。
static constexpr bool kUseClientGuid = true;
static const GUID kClientGuid =
    { 0x7b1e5c0a, 0x3d52, 0x4f6b, { 0x9a, 0x0c, 0x5e, 0x2d, 0x8f, 0x4b, 0x6a, 0x91 } };

static std::wstring AnsiToWide(LPCSTR s)
{
    if (!s) return std::wstring();
    int n = MultiByteToWideChar(CP_ACP, 0, s, -1, nullptr, 0);
    if (n <= 1) return std::wstring();
    std::wstring w(n - 1, L'\0');
    MultiByteToWideChar(CP_ACP, 0, s, -1, &w[0], n);
    return w;
}

using SHBrowseW_t = PIDLIST_ABSOLUTE(WINAPI*)(LPBROWSEINFOW);
using SHBrowseA_t = PIDLIST_ABSOLUTE(WINAPI*)(LPBROWSEINFOA);
static SHBrowseW_t g_origW = nullptr;
static SHBrowseA_t g_origA = nullptr;

// 再入防止(A→W の内部呼び出し、コールバック内からの再呼び出し対策)
static thread_local bool g_busy = false;
struct BusyGuard {
    BusyGuard()  { g_busy = true; }
    ~BusyGuard() { g_busy = false; }
};

// ---------------------------------------------------------------------------
// ダイアログ状態 / プロキシウィンドウ
// ---------------------------------------------------------------------------
struct DialogState {
    IFileOpenDialog* dlg = nullptr;
    HWND             proxy = nullptr;
    BFFCALLBACK      cb = nullptr;
    LPARAM           cbData = 0;
    bool             okEnabled = true;
    bool             inNotify = false;

    // BFFM_SETSELECTION: isPath=true なら lp はパス文字列、false なら PIDL
    void SetSelection(bool isPath, LPARAM lp, bool ansi)
    {
        if (!dlg || !lp) return;
        std::wstring path;
        IShellItem* item = nullptr;
        if (isPath) {
            path = ansi ? AnsiToWide(reinterpret_cast<LPCSTR>(lp))
                        : std::wstring(reinterpret_cast<PCWSTR>(lp));
            if (path.empty()) return;
            SHCreateItemFromParsingName(path.c_str(), nullptr, IID_PPV_ARGS(&item));
        } else {
            SHCreateItemFromIDList(reinterpret_cast<PCIDLIST_ABSOLUTE>(lp), IID_PPV_ARGS(&item));
        }
        if (!item) {
            // 存在しないパスなどは、.NET の実装と同様にファイル名欄へそのまま入れる
            if (!path.empty()) dlg->SetFileName(path.c_str());
            return;
        }

        // 従来ダイアログの「その階層を表示して選択状態にする」挙動に寄せる:
        // 親フォルダーを開き、フォルダー名をファイル名欄に入れる。
        IShellItem* parent = nullptr;
        if (SUCCEEDED(item->GetParent(&parent)) && parent) {
            dlg->SetFolder(parent);
            PWSTR leaf = nullptr;
            if (SUCCEEDED(item->GetDisplayName(SIGDN_PARENTRELATIVEPARSING, &leaf)) && leaf) {
                dlg->SetFileName(leaf);
                CoTaskMemFree(leaf);
            }
            parent->Release();
        } else {
            dlg->SetFolder(item);   // ドライブのルートなど親が無い場合
        }
        item->Release();
    }

    // BFFM_SETEXPANDED(wParam=TRUE: パス / FALSE: PIDL)。
    // .NET は初期フォルダーをこれで渡し、続けて BFFM_SETSELECTION で選択を指定する。
    // → 開くフォルダーの指定として SetDefaultFolder + SetFolder に対応させる。
    void SetExpanded(bool isPath, LPARAM lp)
    {
        if (!dlg || !lp) return;
        IShellItem* item = nullptr;
        if (isPath) SHCreateItemFromParsingName(reinterpret_cast<PCWSTR>(lp), nullptr, IID_PPV_ARGS(&item));
        else        SHCreateItemFromIDList(reinterpret_cast<PCIDLIST_ABSOLUTE>(lp), IID_PPV_ARGS(&item));
        if (!item) return;
        dlg->SetDefaultFolder(item);
        dlg->SetFolder(item);
        item->Release();
    }

    // BFFM_SELCHANGED をアプリへ通知
    void Notify(IFileDialog* pfd)
    {
        if (!cb || inNotify) return;
        inNotify = true;
        IShellItem* item = nullptr;
        if (FAILED(pfd->GetCurrentSelection(&item)) || !item) {
            item = nullptr;
            if (FAILED(pfd->GetFolder(&item))) item = nullptr;
        }
        if (item) {
            PIDLIST_ABSOLUTE pidl = nullptr;
            if (SUCCEEDED(SHGetIDListFromObject(item, &pidl)) && pidl) {
                cb(proxy, BFFM_SELCHANGED, reinterpret_cast<LPARAM>(pidl), cbData);
                ILFree(pidl);
            }
            item->Release();
        }
        inNotify = false;
    }
};

static const wchar_t kProxyClass[] = L"BrowseHookProxyWnd";

static LRESULT CALLBACK ProxyProc(HWND h, UINT m, WPARAM w, LPARAM l)
{
    if (m == WM_NCCREATE) {
        auto* cs = reinterpret_cast<CREATESTRUCTW*>(l);
        SetWindowLongPtrW(h, GWLP_USERDATA, reinterpret_cast<LONG_PTR>(cs->lpCreateParams));
        return TRUE;
    }
    auto* st = reinterpret_cast<DialogState*>(GetWindowLongPtrW(h, GWLP_USERDATA));
    if (st) {
        switch (m) {
        case BFFM_SETSELECTIONW:
            st->SetSelection(w != 0, l, false);
            return 0;
        case BFFM_SETSELECTIONA:
            st->SetSelection(w != 0, l, true);
            return 0;
        case BFFM_ENABLEOK:
            st->okEnabled = (l != 0);
            return 0;
        case BFFM_SETOKTEXT:
            if (st->dlg && l) st->dlg->SetOkButtonLabel(reinterpret_cast<LPCWSTR>(l));
            return 0;
        case BFFM_SETEXPANDED:
            st->SetExpanded(w != 0, l);
            return 0;
        case BFFM_SETSTATUSTEXTA:
        case BFFM_SETSTATUSTEXTW:
            return 0;   // 再現しない
        }
    }
    return DefWindowProcW(h, m, w, l);
}

static HWND CreateProxy(DialogState* st)
{
    static bool registered = false;
    if (!registered) {
        WNDCLASSW wc = {};
        wc.lpfnWndProc   = ProxyProc;
        wc.hInstance     = g_hMod;
        wc.lpszClassName = kProxyClass;
        if (RegisterClassW(&wc) || GetLastError() == ERROR_CLASS_ALREADY_EXISTS)
            registered = true;
    }
    return CreateWindowExW(0, kProxyClass, L"", 0, 0, 0, 0, 0,
                           HWND_MESSAGE, nullptr, g_hMod, st);
}

// ---------------------------------------------------------------------------
// IFileDialogEvents(スタック上で使うので参照カウントは形だけ)
// ---------------------------------------------------------------------------
class DlgEvents : public IFileDialogEvents {
public:
    explicit DlgEvents(DialogState* s) : st_(s) {}

    STDMETHODIMP QueryInterface(REFIID riid, void** ppv) override
    {
        if (riid == IID_IUnknown || riid == IID_IFileDialogEvents) {
            *ppv = static_cast<IFileDialogEvents*>(this);
            return S_OK;
        }
        *ppv = nullptr;
        return E_NOINTERFACE;
    }
    STDMETHODIMP_(ULONG) AddRef()  override { return 2; }
    STDMETHODIMP_(ULONG) Release() override { return 1; }

    // BFFM_ENABLEOK(FALSE) を OK 阻止で近似
    STDMETHODIMP OnFileOk(IFileDialog*) override { return st_->okEnabled ? S_OK : S_FALSE; }
    STDMETHODIMP OnFolderChanging(IFileDialog*, IShellItem*) override { return S_OK; }
    STDMETHODIMP OnFolderChange(IFileDialog* d) override { st_->Notify(d); return S_OK; }
    STDMETHODIMP OnSelectionChange(IFileDialog* d) override { st_->Notify(d); return S_OK; }
    STDMETHODIMP OnShareViolation(IFileDialog*, IShellItem*, FDE_SHAREVIOLATION_RESPONSE*) override { return S_OK; }
    STDMETHODIMP OnTypeChange(IFileDialog*) override { return S_OK; }
    STDMETHODIMP OnOverwrite(IFileDialog*, IShellItem*, FDE_OVERWRITE_RESPONSE*) override { return S_OK; }

private:
    DialogState* st_;
};

// ---------------------------------------------------------------------------
// 共通処理
// ---------------------------------------------------------------------------
// IFileOpenDialog で再現できる呼び出しか
static bool CanHandle(UINT flags, PCIDLIST_ABSOLUTE root)
{
    constexpr UINT kUnsupported =
        BIF_BROWSEFORCOMPUTER | BIF_BROWSEFORPRINTER | BIF_BROWSEINCLUDEFILES |
        BIF_BROWSEINCLUDEURLS | BIF_SHAREABLE;
    if (flags & kUnsupported) return false;
    if (root && !ILIsEmpty(root)) return false;   // デスクトップ以外のルート指定
    return true;
}

// true: こちらで処理した(*pidlOut が nullptr ならキャンセル)
// false: 失敗。呼び出し側で元の関数へフォールバックする
static bool RunDialog(HWND owner, PCWSTR title, UINT flags,
                      BFFCALLBACK cb, LPARAM cbData,
                      PIDLIST_ABSOLUTE* pidlOut, std::wstring* nameOut, int* iconOut)
{
    *pidlOut = nullptr;

    HRESULT hrInit = CoInitializeEx(nullptr, COINIT_APARTMENTTHREADED);
    const bool needUninit = SUCCEEDED(hrInit);                 // S_OK / S_FALSE は対で解除
    if (FAILED(hrInit) && hrInit != RPC_E_CHANGED_MODE) return false;

    bool handled = false;
    IFileOpenDialog* dlg = nullptr;
    // .NET の FolderBrowserDialog と同じ CLSCTX(Server Core 等で生成に失敗したら呼び出し側でフォールバック)
    HRESULT hr = CoCreateInstance(CLSID_FileOpenDialog, nullptr,
                                  CLSCTX_INPROC_SERVER | CLSCTX_LOCAL_SERVER | CLSCTX_REMOTE_SERVER,
                                  IID_PPV_ARGS(&dlg));
    if (SUCCEEDED(hr)) {
        DialogState st;
        st.dlg    = dlg;
        st.cb     = cb;
        st.cbData = cbData;

        // SetClientGuid は生成直後(他の設定より前)に呼ぶ必要がある
        if (kUseClientGuid) dlg->SetClientGuid(kClientGuid);

        DWORD opts = 0;
        dlg->GetOptions(&opts);
        opts |= FOS_PICKFOLDERS | FOS_FILEMUSTEXIST | FOS_NOCHANGEDIR;
        if (flags & BIF_RETURNONLYFSDIRS) opts |= FOS_FORCEFILESYSTEM;
        dlg->SetOptions(opts);

        if (title && *title) {
            if (kDescriptionAsTitle) {
                dlg->SetTitle(title);
            } else {
                IFileDialogCustomize* custom = nullptr;
                if (SUCCEEDED(dlg->QueryInterface(IID_PPV_ARGS(&custom))) && custom) {
                    custom->AddText(0, title);
                    custom->Release();
                }
            }
        }

        DWORD cookie = 0;
        DlgEvents events(&st);
        const bool advised = SUCCEEDED(dlg->Advise(&events, &cookie));

        // コールバックの BFFM_INITIALIZED(ここで BFFM_SETSELECTION などが来る)
        if (cb) {
            st.proxy = CreateProxy(&st);
            if (st.proxy) cb(st.proxy, BFFM_INITIALIZED, 0, cbData);
        }

        hr = dlg->Show(owner);
        if (SUCCEEDED(hr)) {
            IShellItem* item = nullptr;
            if (SUCCEEDED(dlg->GetResult(&item)) && item) {
                PIDLIST_ABSOLUTE pidl = nullptr;
                if (SUCCEEDED(SHGetIDListFromObject(item, &pidl)) && pidl) {
                    PWSTR name = nullptr;
                    if (SUCCEEDED(item->GetDisplayName(SIGDN_NORMALDISPLAY, &name)) && name) {
                        *nameOut = name;
                        CoTaskMemFree(name);
                    }
                    SHFILEINFOW sfi = {};
                    if (SHGetFileInfoW(reinterpret_cast<LPCWSTR>(pidl), 0, &sfi, sizeof(sfi),
                                       SHGFI_PIDL | SHGFI_SYSICONINDEX))
                        *iconOut = sfi.iIcon;
                    *pidlOut = pidl;
                    handled = true;
                }
                item->Release();
            }
        } else if (hr == HRESULT_FROM_WIN32(ERROR_CANCELLED)) {
            handled = true;     // キャンセル(*pidlOut == nullptr)
        }

        if (advised) dlg->Unadvise(cookie);
        if (st.proxy) DestroyWindow(st.proxy);
        dlg->Release();
    }

    if (needUninit) CoUninitialize();
    return handled;
}

// ---------------------------------------------------------------------------
// フック本体
// ---------------------------------------------------------------------------
static PIDLIST_ABSOLUTE WINAPI HookedBrowseW(LPBROWSEINFOW bi)
{
    if (g_busy || !bi || !CanHandle(bi->ulFlags, bi->pidlRoot)) return g_origW(bi);

    BusyGuard guard;   // フォールバック中も有効(内部呼び出しを素通しにする)
    PIDLIST_ABSOLUTE pidl = nullptr;
    std::wstring name;
    int icon = 0;
    if (!RunDialog(bi->hwndOwner, bi->lpszTitle, bi->ulFlags, bi->lpfn, bi->lParam,
                   &pidl, &name, &icon))
        return g_origW(bi);

    if (pidl) {
        if (bi->pszDisplayName)
            wcsncpy_s(bi->pszDisplayName, MAX_PATH, name.c_str(), _TRUNCATE);
        bi->iImage = icon;
    }
    return pidl;
}

static PIDLIST_ABSOLUTE WINAPI HookedBrowseA(LPBROWSEINFOA bi)
{
    if (g_busy || !bi || !CanHandle(bi->ulFlags, bi->pidlRoot)) return g_origA(bi);

    BusyGuard guard;
    std::wstring title = AnsiToWide(bi->lpszTitle);

    PIDLIST_ABSOLUTE pidl = nullptr;
    std::wstring name;
    int icon = 0;
    if (!RunDialog(bi->hwndOwner, title.empty() ? nullptr : title.c_str(), bi->ulFlags,
                   bi->lpfn, bi->lParam, &pidl, &name, &icon))
        return g_origA(bi);

    if (pidl) {
        if (bi->pszDisplayName) {
            WideCharToMultiByte(CP_ACP, 0, name.c_str(), -1, bi->pszDisplayName,
                                MAX_PATH, nullptr, nullptr);
            bi->pszDisplayName[MAX_PATH - 1] = '\0';
        }
        bi->iImage = icon;
    }
    return pidl;
}

// ---------------------------------------------------------------------------
// 設置 / DllMain
// ---------------------------------------------------------------------------
static bool InstallHooks()
{
    if (MH_Initialize() != MH_OK) return false;

    HMODULE hShell = LoadLibraryW(L"shell32.dll");
    if (!hShell) return false;

    bool ok = false;
    if (auto pW = GetProcAddress(hShell, "SHBrowseForFolderW"))
        ok |= (MH_CreateHook(pW, &HookedBrowseW, reinterpret_cast<void**>(&g_origW)) == MH_OK) &&
              (MH_EnableHook(pW) == MH_OK);
    if (auto pA = GetProcAddress(hShell, "SHBrowseForFolderA"))
        ok |= (MH_CreateHook(pA, &HookedBrowseA, reinterpret_cast<void**>(&g_origA)) == MH_OK) &&
              (MH_EnableHook(pA) == MH_OK);
    return ok;
}

// DllMain(loader lock 中)でフックを張らず、別スレッドで設置する
static DWORD WINAPI InitThread(LPVOID)
{
    InstallHooks();
    return 0;
}

BOOL APIENTRY DllMain(HMODULE hModule, DWORD reason, LPVOID)
{
    if (reason == DLL_PROCESS_ATTACH) {
        if (!BBP_ClaimHookSlot()) return FALSE;   // 既に Classic/Modern のどちらかが入っている
        g_hMod = hModule;
        DisableThreadLibraryCalls(hModule);
        if (HANDLE t = CreateThread(nullptr, 0, InitThread, nullptr, 0, nullptr))
            CloseHandle(t);
    }
    return TRUE;
}
