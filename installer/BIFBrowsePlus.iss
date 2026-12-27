; BIFBrowsePlus インストーラー（Inno Setup 6.3 以上。7.x でもコンパイルできる書き方にしてある）
; ビルド: installer\build.ps1（dotnet publish のあと、このスクリプトを ISCC でコンパイルします）
; 個別に実行する場合: ISCC /DMyAppVersion=0.2.1.1 /DPublishDir=publish BIFBrowsePlus.iss
;
; 方針
;  ・全ユーザー向けに Program Files へ入れます（管理者権限が必要）。本体は管理者権限で動くため、
;    ユーザーが書き換えられる場所には入れません（exe や DLL の差し替えによる権限昇格を防ぐ）。
;  ・以前のユーザー単位版が残っている場合は、中止して、アンインストールを案内します。
;  ・設定とログは、アプリが %AppData%\BIFBrowsePlus に保存します。インストール先には置きません。
;    更新でも、アンインストールでも、設定は消しません。
;  ・更新やアンインストールの前に、起動中のBIFBrowsePlusを「BIFBrowsePlus.exe --exit」で正常に終了させます。
;    強制終了をすると、MS-IMEのスペース・句読点・キー割り当てが元に戻らないことがあるためです。

#define MyAppName "BIFBrowsePlus"
#define MyAppExe "BIFBrowsePlus.exe"
#define MyHelperName "BIFBrowsePlusCommandBuilder"
#define MyHelperExe "BIFBrowsePlusCommandBuilder.exe"
#define MyAppUrl "https://github.com/jarupxx/BIFBrowsePlus"
#ifndef MyAppVersion
  #define MyAppVersion "0.0.0"
#endif
#ifndef PublishDir
  #define PublishDir "..\BIFBrowsePlus\bin\Release\net10.0-windows10.0.22000.0\win-x64\publish"
#endif

[Setup]
; AppId は、バージョンが変わっても変えないこと（変えると、別のアプリとして扱われます）
AppId={{76F2C3FF-C2AE-4B58-BCF9-5C1E5CB9C117}
AppName={#MyAppName}
AppVersion={#MyAppVersion}
AppPublisher=jarupxx
AppPublisherURL={#MyAppUrl}
AppSupportURL={#MyAppUrl}/issues
AppUpdatesURL={#MyAppUrl}/releases
AppCopyright=Copyright (C) jarupxx 2026
DefaultDirName={autopf}\{#MyAppName}
DisableProgramGroupPage=yes
PrivilegesRequired=admin
DisableDirPage=yes
UsePreviousAppDir=yes
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
MinVersion=10.0
UninstallDisplayIcon={app}\{#MyAppExe}
Compression=lzma2
SolidCompression=yes
WizardStyle=modern
OutputDir=Output
OutputBaseFilename=BIFBrowsePlus-{#MyAppVersion}-x64-setup
SetupMutex=BIFBrowsePlus_Setup
; 起動中のアプリは、PrepareToInstall で --exit を使って終了させます（Restart Manager による強制終了はしません）
CloseApplications=no
RestartApplications=no

[Languages]
Name: "japanese"; MessagesFile: "compiler:Languages\Japanese.isl"

[Files]
; 設定ファイル（bbpsettings.json / Helper.cfg）と BIFBrowsePlus.portable は、含めません。
; 含めると、ポータブル動作になったり、利用者の設定を上書きしたりします。
; BIFBrowsePlusCommandBuilder.exe / .dll / .runtimeconfig.json / .deps.json と bbpcli32/64.exe は、publish フォルダーに入っているので、この1行でまとめて入ります。Documents\ の仕様書・説明書も同様です。
Source: "{#PublishDir}\*"; DestDir: "{app}"; Excludes: "*.pdb,BIFBrowsePlus.portable,bbpsettings.json,Helper.cfg"; Flags: ignoreversion recursesubdirs createallsubdirs

[InstallDelete]
; 以前のバージョンで同梱していて、いまは無いファイルを残さない
Type: filesandordirs; Name: "{app}\Resources"

[Icons]
Name: "{autoprograms}\{#MyAppName}"; Filename: "{app}\{#MyAppExe}"
; bbpcli 支援ツール（常駐しない。.lnk / 実行ファイルを入れると、bbpcli 経由で起動できるようにする）
Name: "{autoprograms}\{#MyHelperName}"; Filename: "{app}\{#MyHelperExe}"

[Run]
; 対話式のインストールの最後に、起動するかを選べる
Filename: "{app}\{#MyAppExe}"; Description: "{cm:LaunchProgram,{#MyAppName}}"; Flags: shellexec nowait postinstall skipifsilent runasoriginaluser
; サイレントの更新では、更新前に起動していた場合だけ、起動し直す
Filename: "{app}\{#MyAppExe}"; Flags: shellexec nowait skipifnotsilent runasoriginaluser; Check: WasRunning

[UninstallRun]
; 終了 → 自動起動の解除、の順（アンインストーラーは管理者権限で動く）
Filename: "{app}\{#MyAppExe}"; Parameters: "--exit"; RunOnceId: "ExitApp"; Flags: runhidden waituntilterminated
Filename: "{app}\{#MyAppExe}"; Parameters: "--remove-autostart"; RunOnceId: "RemoveAutoStart"; Flags: runhidden waituntilterminated

[Code]
const
  // 以前のユーザー単位インストールの登録先（AppId に対応）
  OldUserKey = 'Software\Microsoft\Windows\CurrentVersion\Uninstall\{76F2C3FF-C2AE-4B58-BCF9-5C1E5CB9C117}_is1';

var
  WasRunningBeforeInstall: Boolean;

function WasRunning: Boolean;
begin
  Result := WasRunningBeforeInstall;
end;

function HasDesktopRuntime10InKey(const RootKey: Integer): Boolean;
var
  Names: TArrayOfString;
  I: Integer;
begin
  Result := False;
  if RegGetValueNames(RootKey, 'SOFTWARE\dotnet\Setup\InstalledVersions\x64\sharedfx\Microsoft.WindowsDesktop.App', Names) then
  begin
    for I := 0 to GetArrayLength(Names) - 1 do
    begin
      if Copy(Names[I], 1, 3) = '10.' then
      begin
        Result := True;
        Exit;
      end;
    end;
  end;
end;

// .NET 10 デスクトップ ランタイム（x64）が入っているか。見つからなくても、インストールは止めない
// （wingetでは依存パッケージとして入る。ほかの方法で入れた場合の登録先は、これと異なることがある）
function IsDesktopRuntime10Installed: Boolean;
begin
  Result :=
    HasDesktopRuntime10InKey(HKLM64) or
    HasDesktopRuntime10InKey(HKLM32) or
    HasDesktopRuntime10InKey(HKCU64) or
    HasDesktopRuntime10InKey(HKCU32);
end;

function InitializeSetup: Boolean;
begin
  Result := True;
  // 旧版のアンインストーラーは、ユーザーが書き換えられる場所にあるため、ここ(管理者権限)からは実行しない
  if RegKeyExists(HKCU, OldUserKey) then
  begin
    Log('ユーザー単位の旧版が見つかりました');
    SuppressibleMsgBox(
      '以前のバージョンが、現在のユーザー用にインストールされています。' + #13#10 +
      '新しいバージョンは Program Files にインストールするため、旧バージョンをそのまま更新することはできません。' + #13#10#13#10 +
      '以下の手順で移行してください。' + #13#10 +
      '1. トレイアイコンから常駐を終了する' + #13#10 +
      '2. 旧バージョンをアンインストールする' + #13#10 +
      '3. このセットアップをもう一度実行する' + #13#10 +
      '設定ファイルは削除されず、そのまま引き継がれます。' + #13#10 +
      '※ BIFBrowsePlus Command Builder のショートカットは、旧インストール先を参照しているため、作り直しが必要です。',
      mbError, MB_OK, IDOK);
    Result := False;
    Exit;
  end;
  if not IsDesktopRuntime10Installed then
  begin
    Log('.NET 10 デスクトップ ランタイム（x64）が見つかりません');
    if not WizardSilent then
    begin
      Result := MsgBox(
        '.NET 10 デスクトップ ランタイム（x64）が見つかりません。' + #13#10 +
        'BIFBrowsePlusの実行には、これが必要です。' + #13#10 + #13#10 +
        'https://dotnet.microsoft.com/ja-jp/download/dotnet/10.0' + #13#10 + #13#10 +
        'このままインストールを続けますか？',
        mbConfirmation, MB_YESNO) = IDYES;
    end;
  end;
end;

// ファイルをコピーする前に、起動中のBIFBrowsePlusを正常に終了させる
function PrepareToInstall(var NeedsRestart: Boolean): String;
var
  Exe: String;
  ResultCode: Integer;
begin
  Result := '';
  WasRunningBeforeInstall := CheckForMutexes('BIFBrowsePlus');
  Exe := ExpandConstant('{app}\{#MyAppExe}');
  if WasRunningBeforeInstall and FileExists(Exe) then
  begin
    if not Exec(Exe, '--exit', '', SW_HIDE, ewWaitUntilTerminated, ResultCode) then
    begin
      Log('--exit を実行できませんでした: ' + SysErrorMessage(ResultCode));
      Result := 'BIFBrowsePlusを終了できませんでした。トレイアイコンの「常駐の終了」で終了してから、もう一度実行してください。';
    end
    else if ResultCode <> 0 then
    begin
      Log('--exit の終了コード: ' + IntToStr(ResultCode));
      Result := 'BIFBrowsePlusを終了できませんでした。トレイアイコンの「常駐の終了」で終了してから、もう一度実行してください。';
    end;
  end;
end;
