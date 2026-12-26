namespace BIFBrowsePlus;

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
    static string T(string ja, string en) => Loc.T(ja, en);

    // ================================================================ トレイ(TrayApp)
    public static string MenuPause => T("一時停止", "Pause");
    public static string MenuResume => T("再開", "Resume");
    public static string MenuSettings => T("設定を表示(&C)", "&Settings");
    public static string MenuRegisterExclusion => T("除外アプリに登録", "Add to excluded apps");
    public static string MenuOpenSettings => T("設定ファイルを開く", "Open settings file");
    public static string MenuExit => T("常駐の終了(&X)", "E&xit");
    public static string TrayTipActive => T("BIFBrowsePlus - 有効", "BIFBrowsePlus - Active");        // 63文字以内
    public static string TrayTipPaused => T("BIFBrowsePlus - 一時停止中", "BIFBrowsePlus - Paused");  // 63文字以内

    public static string MissingFiles(string files) =>
        T("必要なファイルがありません: " + files, "Required files are missing: " + files);
    public static string ElevatedOtherAccount =>
        T("ログオン中のユーザーと別のアカウントで昇格して実行されています。対象アプリには注入されません。",
          "Running elevated under a different account than the signed-in user. The hook will not be injected into target apps.");
    public static string NoAppToRegister =>
        T("登録できるアプリがありません。\n対象のアプリをアクティブにしてから、もう一度メニューを開いてください。",
          "There is no app to register.\nActivate the target app, then open the menu again.");
    public static string ExclusionRegistered(string v) => T($"除外に登録しました: {v}", $"Added to exclusions: {v}");
    public static string ExclusionAlready(string v) => T($"すでに登録されています: {v}", $"Already registered: {v}");
    public static string LogStarted(int pid) => T($"起動しました (pid={pid})", $"Started (pid={pid})");
    public static string LogPaused => T("一時停止", "Paused");
    public static string LogResumed => T("再開", "Resumed");
    public static string LogExiting => T("終了します", "Exiting");
    public static string LogIconNotFound(string name) => T($"アイコンリソースが見つかりません: {name}", $"Icon resource not found: {name}");
    public static string LogIconLoadFailed(string name, string msg) => T($"アイコンの読み込みに失敗 ({name}): {msg}", $"Could not load icon ({name}): {msg}");
    public static string LogExitListenFailed(string msg) => T($"終了要求の待ち受けを開始できません: {msg}", $"Could not start listening for the exit request: {msg}");
    public static string LogOpenSettingsFailed(string msg) => T($"設定ファイルを開けません: {msg}", $"Could not open the settings file: {msg}");
    public static string LogOpenLogsFailed(string msg) => T($"ログフォルダーを開けません: {msg}", $"Could not open the log folder: {msg}");

    // ================================================================ 起動(Program)
    public static string RunAsAdmin => T("管理者として実行してください。", "Please run as administrator.");
    public static string LogUiThreadException(object e) => T($"UI スレッドの例外: {e}", $"UI thread exception: {e}");
    public static string LogUnhandledException(object e) => T($"未処理の例外: {e}", $"Unhandled exception: {e}");
    public static string LogConfigFile(string path, bool portable)
    {
        string kind = portable ? T("ポータブル", "portable") : T("ユーザー別", "per-user");
        return T($"設定ファイル: {path} ({kind})", $"Settings file: {path} ({kind})");
    }
    public static string RecoveredFromBackup(string? from, string? broken) =>
        T("設定ファイルを読み込めなかったため、バックアップから復元しました。\n\n復元元: " + from
              + (broken is not null ? "\n元のファイル: " + broken : ""),
          "The settings file could not be read, so it was restored from a backup.\n\nRestored from: " + from
              + (broken is not null ? "\nOriginal file: " + broken : ""));

    // ================================================================ 除外に登録(ExclusionDialog)
    public static string ExcTitle => T("除外に登録", "Add to exclusions");
    public static string ExcAppName => T("アプリ名", "App name");
    public static string ExcPath => T("パス", "Path");
    public static string ExcTitleLabel => T("タイトル(参考):", "Window title:");
    public static string ExcHint =>
        T("パスは * ? と環境変数が使えます。ワイルドカードなしのフォルダーは配下すべてが対象です。\n" +
          "反映は、これから起動するプロセスからです(注入済みのフックは残ります)。",
          "Paths accept * ? and environment variables. A folder without wildcards covers everything under it.\n" +
          "Applies to processes started from now on (hooks already injected remain).");
    public static string ExcRegisterButton => T("登録(&R)", "&Register");
    public static string ExcCancelButton => T("キャンセル(&C)", "&Cancel");
    public static string ExcValueEmpty => T("登録する値が空です。", "The value to register is empty.");
    public static string ExcNameNoFolder =>
        T("アプリ名にはファイル名だけを指定してください。フォルダーを含める場合は「パス」を選んでください。",
          "For an app name, specify only the file name. To include a folder, choose \"Path\".");
    public static string ExcSaveFailed(string msg) =>
        T("bbpsettings.json に保存できませんでした。\n" + msg, "Could not save to bbpsettings.json.\n" + msg);
    public static string LogExclusionAdded(ExclusionKind kind, string value) => T($"除外に登録: {kind} = {value}", $"Added to exclusions: {kind} = {value}");
    public static string LogExclusionExists(ExclusionKind kind, string value) => T($"除外は登録済み: {kind} = {value}", $"Already in exclusions: {kind} = {value}");
    public static string LogExclusionFailed(string msg) => T($"除外の登録に失敗: {msg}", $"Could not add to exclusions: {msg}");

    // ================================================================ 監視・注入
    public static string LogForegroundHookFailed => T("フォアグラウンド監視を開始できませんでした", "Could not start foreground window monitoring");
    public static string LogForegroundQueryFailed(string msg) => T($"フォアグラウンド情報の取得に失敗: {msg}", $"Could not get foreground window info: {msg}");
    public static string LogStartEventFailed(string msg) => T($"起動イベントの処理に失敗: {msg}", $"Could not handle the process start event: {msg}");
    public static string LogWmiStopped => T("WMI 監視が停止しました", "WMI monitoring stopped");
    public static string LogWatchStartedWmi => T("プロセス監視を開始しました (WMI)", "Process monitoring started (WMI)");
    public static string LogWmiSubscribeFailed(string msg) => T($"WMI 購読に失敗: {msg}", $"WMI subscription failed: {msg}");
    public static string LogWatchStartedPolling => T("プロセス監視を開始しました (ポーリング 250ms)", "Process monitoring started (polling every 250 ms)");
    public static string LogPollingFailed(string msg) => T($"ポーリング監視が失敗: {msg}", $"Polling monitor failed: {msg}");
    public static string LogHelperStartFailed(string msg) => T($"ヘルパー起動に失敗: {msg}", $"Could not start the helper: {msg}");

    // ================================================================ 自動起動(AutoStart)
    public static string TaskSchedulerUnavailable => T("タスクスケジューラを利用できません。", "Task Scheduler is not available.");
    public static string ExePathUnavailable => T("実行ファイルの場所を取得できません。", "Could not get the executable's location.");
    public static string TaskDescription => T("BIFBrowsePlus を、ログオン時に管理者権限で起動します。", "Starts BIFBrowsePlus with administrator rights at sign-in.");
    public static string LogAutoStartDetectFailed(string msg) => T($"自動起動の状態を確認できません: {msg}", $"Could not check the auto-start state: {msg}");
    public static string LogAutoStartRegistered(string exe) => T($"自動起動を登録しました: {exe}", $"Registered auto-start: {exe}");
    public static string LogAutoStartRegisterFailed(string msg) => T($"自動起動の登録に失敗: {msg}", $"Could not register auto-start: {msg}");
    public static string LogAutoStartRemoved => T("自動起動の登録を削除しました", "Removed the auto-start registration");
    public static string LogAutoStartRemoveFailed(string msg) => T($"自動起動の削除に失敗: {msg}", $"Could not remove auto-start: {msg}");
    public static string LogAutoStartPathMismatch(string? path) =>
        T($"自動起動の登録先が現在の場所と異なります ({path})。更新します", $"The registered auto-start path differs from the current location ({path}). Updating");
    public static string LogAutoStartVerifyFailed(string msg) => T($"自動起動の登録先の確認に失敗: {msg}", $"Could not verify the auto-start path: {msg}");

    // ================================================================ 配色(Theme)
    public static string LogColorApplyFailed(string msg) => T($"配色の適用に失敗: {msg}", $"Could not apply the color mode: {msg}");
    public static string LogColorMode(ColorModeSetting mode, bool dark) => T($"配色: {mode} (ダーク表示={dark})", $"Color mode: {mode} (dark={dark})");

    // ================================================================ 設定(Settings / ConfigStore)
    public static string ValueEmpty => T("値が空です。", "The value is empty.");
    public static string LogSettingMissing(string key) => T($"設定 {key} がありません。ひな形の値を使います", $"Setting {key} is missing. Using the template value");
    public static string LogSettingInvalid(string key, string why) => T($"設定 {key} が不正です ({why})。ひな形の値を使います", $"Setting {key} is invalid ({why}). Using the template value");
    public static string LogSettingsReloaded => T("設定を再読み込みしました", "Settings reloaded");
    public static string LogSettingsLoadFailed(string msg) =>
        T($"bbpsettings.json の読み込みに失敗(直前の設定を維持): {msg}", $"Could not load bbpsettings.json (keeping the previous settings): {msg}");

    public static string SchemaBool => T("true / false で指定してください", "Specify true or false");
    public static string SchemaStringArray => T("文字列の配列で指定してください", "Specify an array of strings");
    public static string SchemaLogLevel => T("Error / Info / Debug のいずれかで指定してください", "Specify one of Error / Info / Debug");
    public static string SchemaColorMode => T("System / Light / Dark のいずれかで指定してください", "Specify one of System / Light / Dark");
    public static string SchemaDialogMode => T("Classic / Modern のいずれかで指定してください", "Specify Classic or Modern");
    public static string SchemaBackupHours => T("0〜8760 の数値で指定してください", "Specify a number from 0 to 8760");
    public static string SchemaBackupKeep => T("1〜50 の整数で指定してください", "Specify an integer from 1 to 50");
    public static string SchemaInjectDelay => T("0〜5000 の整数で指定してください", "Specify an integer from 0 to 5000");
    public static string KeyMissing => T("キーがありません", "Key is missing");

    public static string ConfigNotInitialized => T("ConfigStore.Initialize() が呼ばれていません。", "ConfigStore.Initialize() has not been called.");
    public static string LogConfigCreateFailed(string msg) => T($"設定ファイルを作成できません: {msg}", $"Could not create the settings file: {msg}");
    public static string TemplateMissing(string path) => T($"ひな形ファイルが見つかりません。\n{path}", $"Template file not found.\n{path}");
    public static string TemplateUnreadable(string name, string msg) => T($"ひな形ファイル ({name}) を読み込めません。\n{msg}", $"Could not read the template file ({name}).\n{msg}");
    public static string TemplateProblems(string name, string problems) =>
        T($"ひな形ファイル ({name}) に問題があります。\n\n" + problems, $"The template file ({name}) has problems.\n\n" + problems);

    public static string OriginalKeptAs(string path) => T($"元のファイルは次の名前で残してあります。\n{path}", $"The original file was kept as:\n{path}");
    public static string OriginalNotMoved => T("※ 元のファイルを退避できなかったため、設定ファイルはそのままにしています。", "* The original file could not be moved aside, so the settings file was left as is.");
    public static string NewConfigWriteFailed => T("\n※ 新しい設定ファイルには書き込めませんでした。", "\n* The new settings file could not be written.");
    public static string ConfigUnreadableHead => T("設定ファイルを読み込めなかったため、ひな形の内容を使います。", "The settings file could not be read, so the template values will be used.");
    public static string RunningWithTemplate => T("\n※ 今回の起動中は、ひな形の値で動作します。", "\n* For this session, the template values are used.");
    public static string ReplacedWriteFailed => T("\n※ 設定ファイルには書き込めませんでした。今回の起動中だけ、ひな形の値を使います。", "\n* The settings file could not be written. The template values are used for this session only.");
    public static string ReplacedHead => T("設定の一部が不正だったため、ひな形の値に戻しました。\n\n対象: ", "Some settings were invalid and were reset to the template values.\n\nAffected: ");

    public static string LogConfigRepairWriteFailed(string msg) => T($"設定ファイルの修復を書き込めません: {msg}", $"Could not write the repaired settings file: {msg}");
    public static string LogSettingAdded(string key, string why) => T($"設定 {key} を補いました ({why})", $"Added setting {key} ({why})");
    public static string LogSettingReplaced(string key, string why) => T($"設定 {key} が不正 ({why}) のため、ひな形の値にしました", $"Setting {key} is invalid ({why}); replaced with the template value");
    public static string LogConfigUnreadable(string? reason, string? backupPath) =>
        T($"設定ファイルを読めません ({reason})。退避先: {backupPath ?? "(退避できず)"}",
          $"Could not read the settings file ({reason}). Moved to: {backupPath ?? "(could not be moved)"}");
    public static string LogResetFailed(string msg) => T($"設定のリセットに失敗: {msg}", $"Could not reset settings: {msg}");
    public static string JsonRootNotObject => T("JSON のルートがオブジェクトではありません。", "The JSON root is not an object.");
    public static string LogBrokenMoveFailed(string msg) => T($"壊れた設定ファイルを退避できません: {msg}", $"Could not move the broken settings file aside: {msg}");

    // ================================================================ バックアップ(BackupService)
    public static string LogRestoredOnStartup(string desc) => T($"設定ファイルをバックアップから復元しました: {desc}", $"Restored the settings file from a backup: {desc}");
    public static string LogStartupRestoreFailed(string msg) => T($"起動時のバックアップ復元に失敗: {msg}", $"Could not restore from a backup at startup: {msg}");
    public static string LogExitBackupFailed(string msg) => T($"終了時のバックアップに失敗: {msg}", $"Could not create the backup at exit: {msg}");
    public static string BackupUnreadable => T("設定ファイルを読み込めないため、バックアップを作成できませんでした。", "The settings file could not be read, so no backup was created.");
    public static string BackupCreated => T("最新のバックアップを作成しました。\r\n(保存済みの設定が対象です)", "The latest backup was created.\r\n(It contains the saved settings.)");
    public static string LogBackupFailed(string msg) => T($"バックアップの作成に失敗: {msg}", $"Could not create the backup: {msg}");
    public static string BackupCreateFailed(string msg) => T("バックアップを作成できませんでした。\r\n\r\n" + msg, "The backup could not be created.\r\n\r\n" + msg);
    public static string LogStableCreated(object seq) => T($"安定版バックアップを作成しました (#{seq})", $"Created a stable backup (#{seq})");
    public static string LogStableFailed(string msg) => T($"安定版バックアップの作成に失敗: {msg}", $"Could not create a stable backup: {msg}");
    public static string LogBackupListFailed(string msg) => T($"バックアップ一覧を取得できません: {msg}", $"Could not get the backup list: {msg}");
    public static string LogRestoreFailed(string msg) => T($"バックアップの復元に失敗: {msg}", $"Could not restore from the backup: {msg}");
    public static string LogRestored(string desc, object scope) => T($"バックアップから復元しました: {desc} ({scope})", $"Restored from a backup: {desc} ({scope})");
    public static string BackupLatest(string date) => T($"最新の設定　{date}", $"Latest settings - {date}");
    public static string BackupStable(object seq, string date) => T($"安定版 #{seq}　{date}", $"Stable #{seq} - {date}");
    public static string BackupPreRestore(object seq, string date) => T($"復元前の設定 #{seq}　{date}", $"Before restore #{seq} - {date}");
    public static string LogOldBackupDeleteFailed(string msg) => T($"古いバックアップを削除できません: {msg}", $"Could not delete an old backup: {msg}");

    // ================================================================ 設定画面(SettingsForm)
    public static string SettingsTitleSuffix => T(" 設定", " Settings");

    public static string CatDialogLabel => T("ダイアログの種類", "Dialog type");
    public static string CatDialogDesc =>
        T("フォルダー選択に使用するダイアログを選びます。\r\nClassic：従来のダイアログ\r\nModern：新しいダイアログ",
          "Choose the dialog used for folder selection.\r\nClassic: The traditional folder dialog\r\nModern: The modern folder dialog");
    public static string CatNamesLabel => T("除外アプリ名", "Excluded app names");
    public static string CatNamesDesc =>
        T("登録したアプリには、入力欄が追加されなくなります。\r\n実行ファイル名で指定します。大文字と小文字は区別しません。\r\n例: EasyAntiCheat.exe",
          "Apps listed here will no longer get the input box added.\r\nSpecify the executable file name (case-insensitive).\r\nExample: EasyAntiCheat.exe");
    public static string CatPathsLabel => T("除外パス", "Excluded paths");
    public static string CatPathsDesc =>
        T("指定したフォルダーとその配下、またはファイルを除外します。\r\nワイルドカード（`*`、`?`）や環境変数も使用できます。\r\n例: %ProgramFiles%\\Foo：Fooフォルダーと配下を除外",
          "Excludes the specified folder and everything under it, or the specified file.\r\nWildcards (`*`, `?`) and environment variables are supported.\r\nExample: %ProgramFiles%\\Foo: excludes the Foo folder and everything under it");
    public static string CatThemeLabel => T("テーマ", "Theme");
    public static string CatThemeDesc =>
        T("ウィンドウとトレイメニューの配色を選びます。\r\n「システム」を選ぶと、Windowsのアプリのテーマ（ライト/ダーク）に合わせます。",
          "Choose the color scheme of windows and the tray menu.\r\nSelecting \"System\" follows the Windows app theme (light/dark).");
    public static string CatAutoStartLabel => T("自動起動", "Auto-start");
    public static string CatAutoStartDesc =>
        T("Windowsへのログオン時に、BIFBrowsePlusを自動で起動するかどうかを設定します。\r\n自動起動は、管理者権限（最上位の特権）で登録されます。",
          "Choose whether BIFBrowsePlus starts automatically when you sign in to Windows.\r\nAuto-start is registered with administrator rights (highest privileges).");
    public static string CatAdvancedLabel => T("上級者向け設定", "Advanced");
    public static string CatAdvancedDesc =>
        T("動作に詳しい方向けの設定です。\r\n通常は変更不要です。",
          "Settings for users familiar with how the app works.\r\nYou normally do not need to change them.");
    public static string CatBackupLabel => T("バックアップ", "Backup");
    public static string CatBackupDesc =>
        T("設定ファイルのバックアップと復元を行います。\r\nバックアップは、設定ファイルと同じ場所の backup フォルダーに保存されます。\r\nバックアップには、保存済みの設定が含まれます。",
          "Back up and restore the settings file.\r\nBackups are stored in the \"backup\" folder next to the settings file.\r\nBackups contain the saved settings.");
    public static string CatAboutLabel => T("バージョン情報", "About");
    public static string CatAboutDesc =>
        T("BIFBrowsePlusのバージョンと、設定・ログの保存場所を表示します。\r\n問い合わせの際は、バージョン情報をお知らせください。",
          "Shows the BIFBrowsePlus version and where settings and logs are stored.\r\nPlease include the version information when contacting support.");

    public static string BtnEdit => T("編集", "Edit");
    public static string BtnDelete => T("削除", "Delete");
    public static string BtnUp => T("↑ 上へ", "↑ Up");
    public static string BtnDown => T("↓ 下へ", "↓ Down");
    public static string BtnAddToList => T("リストへ追加", "Add to list");
    public static string BtnUpdate => T("更新", "Update");
    public static string ValueLabel => T("値:", "Value:");
    public static string ColorSystem => T("システム", "System");
    public static string ColorLight => T("ライト", "Light");
    public static string ColorDark => T("ダーク", "Dark");
    public static string ColorLabel => T("配色:", "Theme:");
    public static string ScopeAll => T("すべての設定", "All settings");
    public static string ScopeExclusionsOnly => T("除外リストのみ", "Exclusion lists only");
    public static string ScopeExceptExclusions => T("それ以外の設定のみ", "Everything except the exclusion lists");
    public static string BtnRestore => T("復元する", "Restore");
    public static string RbAutoOff => T("自動起動しない", "Do not start automatically");
    public static string RbAutoOn => T("タスクスケジューラに登録する(管理者権限で実行)", "Register in Task Scheduler (runs as administrator)");
    public static string BtnSave => T("保存して閉じる", "Save and close");
    public static string BtnApply => T("適用", "Apply");
    public static string BtnCancel => T("キャンセル", "Cancel");

    public static string NoteDialog =>
        T("※ 変更後に起動したアプリから反映されます。\r\n※ すでに起動しているアプリは、そのアプリを再起動するまで変わりません。\r\n※ 変更は「保存して閉じる」または「適用」を押すと保存されます。",
          "* Changes apply to apps started after saving.\r\n* Apps that are already running keep the old setting until you restart them.\r\n* Changes are saved when you press \"Save and close\" or \"Apply\".");
    public static string NoteDisplay =>
        T("※ 変更を反映するには、BIFBrowsePlusを再起動してください。\r\n※ 変更は「保存して閉じる」または「適用」を押すと保存されます。",
          "* Restart BIFBrowsePlus to apply the change.\r\n* Changes are saved when you press \"Save and close\" or \"Apply\".");
    public static string HintAutoStart =>
        T("ログオンの10秒後に起動します。\r\n組織の設定によっては、登録できない場合があります。",
          "Starts 10 seconds after sign-in.\r\nRegistration may not be possible depending on your organization's policy.");
    public static string NoteAutoStart =>
        T("※ 実行ファイルを移動すると、次回の起動時に登録内容を自動で更新します。\r\n※ 変更は「保存して閉じる」または「適用」を押すと反映されます。",
          "* If you move the executable, the registration is updated at the next startup.\r\n* Changes take effect when you press \"Save and close\" or \"Apply\".");

    public static string HdrAutoBackup => T("自動バックアップ", "Automatic backup");
    public static string LblStableTiming => T("安定版の作成タイミング", "When to create a stable backup");
    public static string LblBackupKeep => T("バックアップの最大数", "Maximum number of backups");
    public static string LinkBackupFolder => T("バックアップフォルダーを表示📂", "Open backup folder📂");
    public static string LinkBackupNow => T("今すぐバックアップ💾", "Back up now💾");
    public static string HdrRestore => T("バックアップの復元", "Restore from backup");
    public static string SelectRestoreOption => T("復元オプションを選択", "Select restore option");
    public static string SelectDate => T("日付を選択", "Select a date");
    public static string HoursEveryCheck => T("確認のたびに作成", "Every time it checks");
    public static string HoursAfter(double v) => T($"変更後 {v:0.##}時間動作したら", $"After {v:0.##} h of use");
    public static string DateTimeFormat => T("yyyy年M月d日 HH:mm", "yyyy-MM-dd HH:mm");
    public static string LatestBackup => T("最新のバックアップ: ", "Latest backup: ");
    public static string LatestStable => T("最新の安定版: ", "Latest stable: ");
    public static string None => T("なし", "None");

    public static string ChkLogEnabled => T("ログを出力する", "Write a log");
    public static string LogLevelLabel => T("ログレベル:", "Log level:");
    public static string LogLevelDebug => T("デバッグ(すべて記録)", "Debug (record everything)");
    public static string LogLevelInfo => T("情報以上", "Info and above");
    public static string LogLevelError => T("エラーのみ", "Errors only");
    public static string NoteLog =>
        T("※ ログは1日ごとに1ファイル作成し、直近7日分を保存します。\r\n※ 「デバッグ」では、除外した理由も記録します。\r\n※ 変更は「保存して閉じる」または「適用」を押すと反映されます。",
          "* One log file is created per day, and the last 7 days are kept.\r\n* \"Debug\" also records why apps were excluded.\r\n* Changes take effect when you press \"Save and close\" or \"Apply\".");

    public static string BtnResetTemplate => T("設定をひな形に戻す…", "Reset settings to template…");
    public static string ConfirmReset =>
        T("設定をひな形の内容に戻します。除外リストも初期状態になります。\n現在の内容は、backup フォルダーに「復元前の設定」として残ります。\nこの画面で保存していない変更は失われます。\n\nよろしいですか?",
          "Settings will be reset to the template. The exclusion lists will also return to their initial state.\nThe current settings are kept in the backup folder as \"Before restore\".\nUnsaved changes on this screen will be lost.\n\nContinue?");
    public static string ResetTitle => T("設定をひな形に戻す", "Reset settings to template");
    public static string ResetDone =>
        T("設定をひな形の内容に戻しました。\n配色の変更は、再起動後に反映されます。\nダイアログの種類は、これ以降に起動したアプリから反映されます。",
          "Settings were reset to the template.\nColor changes take effect after a restart.\nThe dialog type applies to apps started from now on.");
    public static string ResetFailed(string error) => T("設定を戻せませんでした。\n\n" + error, "Could not reset settings.\n\n" + error);

    public static string LinkSettingsDir => T("設定フォルダーを表示📂", "Open settings folder📂");
    public static string LinkLogDir => T("ログフォルダーを表示📂", "Open log folder📂");
    public static string LinkReleases => T("最新版を確認する(GitHub Releases)", "Check for the latest version (GitHub Releases)");
    public static string LinkCopy => T("この内容をコピーする", "Copy this information");

    public static string NameNoFolder =>
        T("アプリ名にはファイル名だけを指定してください。\r\nフォルダーを含める場合は「除外パス」に追加してください。",
          "For an app name, specify only the file name.\r\nTo include a folder, add it to \"Excluded paths\".");
    public static string AlreadyInList => T("すでにリストにあります。", "It is already in the list.");

    public static string AutoStatusRegistered => T("現在の状態: タスクスケジューラに登録されています。", "Current status: registered in Task Scheduler.");
    public static string AutoStatusNotSet => T("現在の状態: 自動起動は設定されていません。", "Current status: auto-start is not set.");
    public static string AutoStatusUnknown => T("現在の状態: タスクスケジューラの状態を確認できませんでした。", "Current status: could not check Task Scheduler.");
    public static string AutoStatusMismatch =>
        T("\r\n登録されている場所が現在の実行ファイルと異なります。保存すると、現在の場所に更新します。",
          "\r\nThe registered path differs from the current executable. Saving will update it.");
    public static string UnprotectedLocationWarning(string dir) =>
        T("この実行ファイルの場所は、通常のユーザー権限で書き換えられる可能性があります。\n" +
          "管理者権限で自動起動する場合、実行ファイルを差し替えられると、管理者権限で実行されるおそれがあります。\n\n" +
          $"場所: {dir}\n\n" +
          "Program Filesなど、管理者だけが書き換えられる場所に置くことを勧めます。\n" +
          "このまま登録しますか?",
          "This location can possibly be modified with normal user rights.\n" +
          "If the executable is auto-started with administrator rights and someone replaces it, it could run with administrator rights.\n\n" +
          $"Location: {dir}\n\n" +
          "We recommend placing it where only administrators can modify it, such as Program Files.\n" +
          "Register it anyway?");
    public static string AutoStartChangeFailed(string error) => T("自動起動の設定を変更できませんでした。\n\n" + error, "Could not change the auto-start setting.\n\n" + error);

    public static string BackupFolderMissing => T("バックアップフォルダーがありません。", "The backup folder does not exist.");
    public static string BackupTitle => T("バックアップ", "Backup");
    public static string RestoreTitle => T("バックアップの復元", "Restore from backup");
    public static string ConfirmRestore(string desc, string scope) =>
        T($"「{desc}」から復元します。\n復元する範囲: {scope}\n\n" +
          "現在の設定は「復元前の設定」として残します。\nこの画面で保存していない変更は失われます。\n\n復元しますか?",
          $"Restore from \"{desc}\".\nScope: {scope}\n\n" +
          "The current settings are kept as \"Before restore\".\nUnsaved changes on this screen will be lost.\n\nRestore?");
    public static string RestoreFailed(string error) => T("復元できませんでした。\n\n" + error, "Could not restore.\n\n" + error);
    public static string RestoreDone =>
        T("復元しました。\n配色の変更は、再起動後に反映されます。\nダイアログの種類は、これ以降に起動したアプリから反映されます。",
          "Restored.\nColor changes take effect after a restart.\nThe dialog type applies to apps started from now on.");

    public static string LogSettingsSaveFailed(string msg) => T($"設定の保存に失敗: {msg}", $"Could not save settings: {msg}");
    public static string SettingsSaveFailedBox(string msg) => T("bbpsettings.json に保存できませんでした。\n\n" + msg, "Could not save to bbpsettings.json.\n\n" + msg);

    public static string Unknown => T("不明", "Unknown");
    public static string AboutVersion => T("バージョン: ", "Version: ");
    public static string AboutLicense => T("ライセンス: MIT License", "License: MIT License");
    public static string AboutPrivilege => T("実行権限: ", "Run level: ");
    public static string AboutAdmin => T("管理者", "Administrator");
    public static string AboutUser => T("通常のユーザー", "Standard user");
    public static string AboutDistribution => T("配布先: ", "Download: ");
    public static string AboutConfigPath => T("設定ファイルの場所: ", "Settings file: ");
    public static string AboutStorage => T("保存方法: ", "Storage mode: ");
    public static string AboutPortable => T("ポータブル(実行ファイルと同じフォルダー)", "Portable (same folder as the executable)");
    public static string AboutPerUser => T("ユーザー別(%AppData%)", "Per-user (%AppData%)");
    public static string AboutLogPath => T("ログの場所: ", "Log folder: ");
    public static string CopyFailed(string msg) => T("コピーできませんでした。\n\n" + msg, "Could not copy.\n\n" + msg);
    public static string OpenFolderFailed(string dir, string msg) => T("フォルダーを開けませんでした。\n\n" + dir + "\n" + msg, "Could not open the folder.\n\n" + dir + "\n" + msg);
    public static string OpenUrlFailed(string url, string msg) => T("ページを開けませんでした。\n\n" + url + "\n" + msg, "Could not open the page.\n\n" + url + "\n" + msg);
}
