namespace BIFBrowsePlusCommandBuilder;

/// <summary>表示言語。OS の表示言語が日本語なら日本語、それ以外は英語。</summary>
internal static class Loc
{
    public static readonly bool IsJapanese =
        System.Globalization.CultureInfo.CurrentUICulture.TwoLetterISOLanguageName
            .Equals("ja", StringComparison.OrdinalIgnoreCase);

    /// <summary>日本語と英語の組を渡し、表示言語に合う方を返す。</summary>
    public static string T(string ja, string en) => IsJapanese ? ja : en;
}

/// <summary>画面・ログ・メッセージの文言。言語を足すときや文言を直すときは、このファイルだけを触る。</summary>
internal static class Str
{
    private static string T(string ja, string en) => Loc.T(ja, en);

    // ---- 呼び名 ----
    public static string SendToName => T("「送る」", "\"Send to\"");
    public static string OpenWithName => T("「プログラムから開く」", "\"Open with\"");

    // ---- メイン画面 ----
    public static string Title => T("BIFBrowsePlus Command Builder", "BIFBrowsePlus Command Builder");
    public static string DropHint => T("ここに .lnk または .exe ファイルを\nドラッグ＆ドロップ", "Drag and drop a .lnk or .exe file\nhere");
    public static string GroupDialog => T("ダイアログの種類", "Dialog type");
    public static string RbClassic => T("Classic（従来のダイアログ）", "Classic (The traditional folder dialog)");
    public static string RbModern => T("Modern（新しいダイアログ）", "Modern (The modern folder dialog)");
    public static string GroupSettings => T("設定（右クリックで登録の解除）", "Settings (right-click to remove registrations)");
    public static string RbSendTo => T("「送る」に登録する", "Add to \"Send to\"");
    public static string RbOpenWith => T("「プログラムから開く」に登録する", "Add to \"Open with\"");
    public static string LblExt => T("拡張子(; 区切り):", "Extensions (;-separated):");
    public static string RbRewrite => T("元のショートカットを書き換える", "Rewrite the original shortcut");
    public static string RbDesktop => T("デスクトップにショートカットを作成する", "Create a shortcut on the desktop");
    public static string ChkSuffix => T("ショートカットに (bbpcli) を追加する", "Append (bbpcli) to the shortcut name");
    public static string MenuRemoveRegistrations => T("登録の解除…", "Remove registrations…");

    // ---- 設定 ----
    public static string SaveSettingsFailed(string msg) =>
        T($"× 設定を保存できません: {msg}", $"× Could not save settings: {msg}");

    // ---- ショートカットの処理 ----
    public static string AlreadyViaBbpcli =>
        T("すでに bbpcli 経由のショートカットです(種類を切り替えるには「元のショートカットを書き換える」を選んでください)",
          "This shortcut already goes through bbpcli (to switch the type, choose \"Rewrite the original shortcut\")");
    public static string NotShortcutMessage =>
        T("ショートカットではありません。\r\n.exe は「元のショートカットを書き換える」の対象外です。",
          "This is not a shortcut.\r\n.exe files cannot be used with \"Rewrite the original shortcut\".");
    public static string NotShortcut => T("ショートカットではありません", "This is not a shortcut");
    public static string SpecifyLnkOrExe => T(".lnk か .exe を指定してください", "Please specify a .lnk or .exe file");
    public static string TargetNotFound(string target) =>
        T($"リンク先が見つかりません: {target}", $"Target not found: {target}");
    public static string TargetNotExe(string target) =>
        T($"リンク先が実行ファイルではありません: {target}", $"The target is not an executable: {target}");
    public static string Arm64Unsupported => T("ARM64 は未対応です", "ARM64 is not supported");
    public static string BitnessUnknown => T("32/64ビットを判定できませんでした", "Could not determine whether it is 32-bit or 64-bit");
    public static string LaunchDesc(string target) =>
        T($"bbpcli 経由で起動: {target}", $"Launch via bbpcli: {target}");

    public static string ResultRewrote => T("元のリンクを書き換え", "Rewrote the original shortcut");
    public static string ResultSendTo(string file) =>
        T($"「送る」に {file} を登録", $"Added {file} to \"Send to\"");
    public static string ResultOpenWith(string exts) =>
        T($"「プログラムから開く」に登録 ({exts})", $"Added to \"Open with\" ({exts})");
    public static string ResultDesktop(string file) =>
        T($"デスクトップに {file}", $"Created {file} on the desktop");

    public static string InvalidExtension(string raw) => T($"拡張子が不正です: {raw}", $"Invalid extension: {raw}");
    public static string EnterExtension => T("拡張子を入力してください", "Please enter at least one extension");
    public static string BuilderMissing(string name) =>
        T($"{name} が BIFBrowsePlus Command Builder と同じフォルダーにありません", $"{name} was not found in the same folder as the BIFBrowsePlus Command Builder");
    public static string WScriptUnavailable => T("WScript.Shell が使えません", "WScript.Shell is not available");
    public static string ShortcutTargetUnavailable =>
        T("リンク先を取得できません(ストアアプリや特殊フォルダーは非対応)",
          "Could not get the shortcut target (Store apps and special folders are not supported)");

    // ---- ランチャーの切り替え ----
    public static string ClassicOldName => T("Classic(旧名)", "Classic (old name)");
    public static string AlreadyKind(string name, string kind) =>
        T($"－ {name}: すでに {kind} です(変更なし)", $"－ {name}: Already {kind} (no change)");
    public static string Switched(string name, string oldKind, string newKind, string newName) =>
        T($"○ {name}: {oldKind} → {newKind} に切り替え ({newName})", $"○ {name}: Switched {oldKind} → {newKind} ({newName})");

    // ---- 実行ファイルの種類(PeInfo.Describe) ----
    public static string ArchX86 => T("32ビット (x86)", "32-bit (x86)");
    public static string ArchX64 => T("64ビット (x64)", "64-bit (x64)");
    public static string ArchArm64 => "ARM64";
    public static string ArchAnyCpu => T("AnyCPU (64ビットOSでは64ビット動作)", "AnyCPU (runs as 64-bit on 64-bit Windows)");
    public static string ArchUnknown => T("不明", "Unknown");

    // ---- 登録の解除 ----
    public static string CheckRegistrationsFailed(string msg) =>
        T($"× 登録を調べられません: {msg}", $"× Could not check registrations: {msg}");
    public static string NoRegistrations =>
        T("－ 解除できる登録はありません(「送る」「プログラムから開く」とも)",
          "－ No registrations to remove (neither \"Send to\" nor \"Open with\")");
    public static string Removed(string display) => T($"○ 解除: {display}", $"○ Removed: {display}");

    public static string DialogTitle => T("登録の解除", "Remove registrations");
    public static string DialogLabel => T("解除する登録にチェックを付けてください。", "Check the registrations you want to remove.");
    public static string BtnCancel => T("キャンセル", "Cancel");
    public static string BtnRemove => T("解除", "Remove");
    public static string BtnSelectAll => T("すべて選択", "Select all");
    public static string ConfirmRemove(int n) =>
        T($"選択した {n} 件の登録を解除します。よろしいですか?", $"Remove the {n} selected registration(s)?");
}
