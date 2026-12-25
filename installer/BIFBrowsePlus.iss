; BIFBrowsePlus インストーラー（Inno Setup 6.3 以上。7.x でもコンパイルできる書き方にしてある）
; ビルド: installer\build.ps1（dotnet publish のあと、このスクリプトを ISCC でコンパイルします）
; 個別に実行する場合: ISCC /DMyAppVersion=0.2.1.1 /DPublishDir=publish BIFBrowsePlus.iss
;
; 方針
;  ・既定は、現在のユーザーだけに入れます（管理者権限は不要。%LOCALAPPDATA%\Programs\BIFBrowsePlus）。
;    全ユーザー向け（Program Files）は、画面の選択、または /ALLUSERS で選べます。
;  ・設定とログは、アプリが %AppData%\BIFBrowsePlus に保存します。インストール先には置きません。
;    更新でも、アンインストールでも、設定は消しません。
;  ・更新やアンインストールの前に、起動中のBIFBrowsePlusを「BIFBrowsePlus.exe --exit」で正常に終了させます。
;    強制終了をすると、MS-IMEのスペース・句読点・キー割り当てが元に戻らないことがあるためです。

#define MyAppName "BIFBrowsePlus"
#define MyAppExe "BIFBrowsePlus.exe"
#define MyHelperName "BbpcliHelper"
#define MyHelperExe "BbpcliHelper.exe"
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
PrivilegesRequired=lowest
PrivilegesRequiredOverridesAllowed=commandline dialog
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
; BbpcliHelper.exe / .dll / .runtimeconfig.json / .deps.json と bbpcli32/64.exe は、publish フォルダーに入っているので、この1行でまとめて入ります。Documents\ の仕様書・説明書も同様です。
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
Filename: "{app}\{#MyAppExe}"; Description: "{cm:LaunchProgram,{#MyAppName}}"; Flags: nowait postinstall skipifsilent runasoriginaluser
; サイレントの更新では、更新前に起動していた場合だけ、起動し直す
Filename: "{app}\{#MyAppExe}"; Flags: nowait skipifnotsilent runasoriginaluser; Check: WasRunning

[UninstallRun]
; 終了 → 自動起動の解除、の順。管理者権限で登録された自動起動は解除できないため、利用者が自分で解除する
Filename: "{app}\{#MyAppExe}"; Parameters: "--exit"; RunOnceId: "ExitApp"; Flags: runhidden waituntilterminated
Filename: "{app}\{#MyAppExe}"; Parameters: "--remove-autostart"; RunOnceId: "RemoveAutoStart"; Flags: runhidden waituntilterminated

[Code]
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
