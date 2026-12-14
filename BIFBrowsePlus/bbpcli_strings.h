// bbpcli_strings.h
// bbpcli のメッセージ文言(日本語 / 英語)。OS の表示言語が日本語なら日本語、それ以外は英語。
// 文言を直す・言語を足すときは、このファイルだけを触る。
// 注意: bbpcli.cpp と同じ文字コード(UTF-8)で保存し、コンパイラに /utf-8 を指定すること。
#pragma once
#include <windows.h>
#include <string>

namespace Loc
{
    inline bool IsJapanese()
    {
        static const bool ja = PRIMARYLANGID(GetUserDefaultUILanguage()) == LANG_JAPANESE;
        return ja;
    }
    inline const wchar_t* T(const wchar_t* ja, const wchar_t* en) { return IsJapanese() ? ja : en; }
}

namespace Str
{
    inline const wchar_t* Usage()
    {
        return Loc::T(L"使い方: bbpclic32/64.exe, bbpclim32/64.exe <target.exe> [引数...]",
                      L"Usage: bbpclic32/64.exe, bbpclim32/64.exe <target.exe> [arguments...]");
    }

    inline std::wstring HookDllMissing(const wchar_t* dllName)
    {
        return Loc::IsJapanese() ? std::wstring(dllName) + L" が見つかりません。"
                                 : L"Cannot find " + std::wstring(dllName) + L".";
    }

    // swprintf_s の書式(%lu にエラー番号が入る)
    inline const wchar_t* ElevationRequiredFmt()
    {
        return Loc::T(L"対象アプリは管理者権限を要求します。\n"
                      L"bbpcli を管理者として実行してください。(エラー %lu)",
                      L"The target app requires administrator rights.\n"
                      L"Run bbpcli as administrator. (error %lu)");
    }
    inline const wchar_t* LaunchFailedFmt()
    {
        return Loc::T(L"起動に失敗しました (エラー %lu)", L"Failed to start the app (error %lu).");
    }

    inline const wchar_t* ArchMismatch()
    {
        return Loc::T(L"ビット数(32/64)が一致しません。対応するビルドのランチャー/DLLを使ってください。",
                      L"The bitness (32/64) does not match. Use the launcher and DLL of the matching build.");
    }
    inline const wchar_t* InjectFailed()
    {
        return Loc::T(L"DLLの注入に失敗しました。フックなしで起動しました。",
                      L"Failed to inject the DLL. The app was started without the hook.");
    }
}
