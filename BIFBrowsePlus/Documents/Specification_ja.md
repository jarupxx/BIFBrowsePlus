# BIFBrowsePlus / BIFBrowsePlus Command Builder / bbpcli 仕様書

**バージョン：** 0.2.3

**ライセンス：** MIT License

**配布先：** <https://github.com/jarupxx/BIFBrowsePlus>

## 1. 概要

フォルダー選択ダイアログ（SHBrowseForFolder）を使いやすくするツール。対象プロセスへフック DLL を注入し、SHBrowseForFolderA/W をフックする。フックの動作は「ダイアログの種類」で選ぶ。

- **Classic（従来のダイアログ）**: `ulFlags` に BIF\_EDITBOX を加え、従来のダイアログにパスを直接入力できる編集欄を追加する。
- **Modern（新しいダイアログ）**: IFileOpenDialog（FOS\_PICKFOLDERS）に置き換えて、新しい形式のフォルダー選択ダイアログを表示する。

種類ごとに専用のフック DLL とランチャーがある（3 章）。注入の方法は 2 通り。

- **BIFBrowsePlus.exe（常駐）**: 新しく起動したプロセスを監視し、条件に合うものへ自動で注入する。種類は設定で選ぶ。
- **bbpcli（ランチャー）**: 対象アプリを中断状態で起動し、注入してから再開する。常駐させずに 1 本だけ使う用途。種類は、使うランチャー（bbpclic / bbpclim）で決まる。

BIFBrowsePlusおよび同梱ツールはローカル環境で動作し、外部サーバーとの通信やテレメトリーを行わない。ログ出力は初期設定では無効で、利用者が有効にした場合のみローカルに記録する（10章）。

## 2. 動作環境

- Windows 10 1709 以降（IsWow64Process2 を使用）。
- 常駐アプリは管理者権限が必要（起動時に確認し、無ければ警告して終了）。.NET 10 同梱の自己完結・単一ファイル（win-x64。ARM64 Windows ではエミュレーション実行）。
- 注入対象は x86 と x64 のプロセス。ARM64 ネイティブは対象外。

## 3. 構成ファイル

| ファイル | 役割 |
| --- | --- |
| BIFBrowsePlus.exe | 常駐アプリ（C# / .NET 10 WinForms） |
| BIFInject32.exe / BIFInject64.exe | 実行中のプロセスへ DLL を注入するヘルパー。対象と同じビット数のものを使う |
| BrowseHookc32.dll / BrowseHookc64.dll | フック DLL（Classic。MinHook 使用） |
| BrowseHookm32.dll / BrowseHookm64.dll | フック DLL（Modern。MinHook 使用） |
| bbpclic32.exe / bbpclic64.exe | ランチャー（Classic）。対象と同じビット数のものを使う |
| bbpclim32.exe / bbpclim64.exe | ランチャー（Modern）。対象と同じビット数のものを使う |
| bbpsettings.json.default | 既定値のひな形（必須） |
| bbpsettings.json | 利用者の設定（無ければ自動作成） |
| BIFBrowsePlus.portable | ポータブル指定のマーカー（空ファイル。任意） |

BIFInject32/64.exe と、現在のダイアログの種類の DLL 2 つ（計 4 ファイル）が exe の隣に無い場合、常駐アプリは起動時にバルーンで通知する。

## 4. フック DLL

DLL は種類 × ビット数の 4 つ。共通の動作を 4.1、種類ごとの動作を 4.2 と 4.3 に書く。

### 4.1 共通

- `DLL_PROCESS_ATTACH` の最初に、名前付きミューテックス `Local\BIFBrowsePlus.Hook.<pid>` を作る。すでに存在すれば DllMain が FALSE を返し、ロードを失敗させる。同じプロセスに Classic と Modern の両方が入らないようにするための処理。ハンドルは閉じず、プロセスの終了まで「フック済み」の印にする。常駐アプリは、このミューテックスの有無で注入済みかを判定する（5.4）。同じ DLL がもう一度ロードされた場合は、LoadLibrary が既存のモジュールを返すだけで、DllMain は再実行されない。
- ミューテックスの後は、スレッドを 1 本作るだけにする（ローダーロック回避）。そのスレッドで MinHook を初期化し、shell32 の SHBrowseForFolderA / W をフックして有効にする。
- 注入後のアンロードはしない。

### 4.2 Classic（BrowseHookc32 / BrowseHookc64）

- フック関数は、呼び出し元の BROWSEINFO を書き換えず、コピーの `ulFlags` に BIF\_EDITBOX（0x0010）を加えて元の関数を呼ぶ。出力パラメーター `iImage` は呼び出し元へ書き戻す。引数が NULL ならそのまま元の関数へ渡す。
- `DLL_PROCESS_DETACH` で MinHook を終了する（プロセス終了時は何もしない）。

### 4.3 Modern（BrowseHookm32 / BrowseHookm64）

SHBrowseForFolderA/W の呼び出しを、IFileOpenDialog によるフォルダー選択に置き換える。

- ダイアログのオプションは `FOS_PICKFOLDERS | FOS_FILEMUSTEXIST | FOS_NOCHANGEDIR`。`BIF_RETURNONLYFSDIRS` が指定されていれば `FOS_FORCEFILESYSTEM` を加える。
- `lpszTitle` は、ウィンドウのタイトルではなく、ダイアログ内の説明テキストとして表示する。
- このフック専用のクライアント GUID を設定し、最後に開いたフォルダーや位置・サイズの保存先を、アプリ本来のファイルダイアログと分ける。
- BFFCALLBACK は、非表示のプロキシウィンドウを HWND として渡して再現する。BFFM\_INITIALIZED と BFFM\_SELCHANGED を通知し、BFFM\_SETSELECTION（A/W）、BFFM\_ENABLEOK、BFFM\_SETOKTEXT を受け付ける。BFFM\_SETEXPANDED は開くフォルダーの指定として扱い、BFFM\_SETSTATUSTEXT は無視する。
- 戻り値は、選ばれたフォルダーの PIDL。`pszDisplayName` と `iImage` も書き戻す。キャンセルは NULL を返す。
- 次の場合は、置き換えずに元の SHBrowseForFolder を呼ぶ（BIF\_EDITBOX は加えない）。
  - `BIF_BROWSEFORCOMPUTER`、`BIF_BROWSEFORPRINTER`、`BIF_BROWSEINCLUDEFILES`、`BIF_BROWSEINCLUDEURLS`、`BIF_SHAREABLE` のいずれかが指定されている。
  - `pidlRoot` にデスクトップ以外が指定されている。
  - IFileOpenDialog を生成できない。
- 再入（A から W への内部呼び出しや、コールバック内からの再呼び出し）は、スレッドごとのフラグで素通しにする。
- COM は呼び出しスレッドで初期化し（すでに別のスレッドモデルで初期化済みならそのまま使い）、終了時に対で解除する。

## 5. 常駐アプリ

### 5.1 起動順序

1. 多重起動の防止（ミューテックス `Local\BIFBrowsePlus`）。
2. 管理者権限の確認。
3. WinForms の初期化（High DPI は SystemAware、既定フォントは Meiryo 9pt）。
4. ひな形の検証と、設定ファイルの場所の決定。異常があれば起動しない。
5. ログの保存先を確定。
6. 設定ファイルが読めなければ、バックアップから復元。
7. 設定の不足キーの補完と、不正値の置き換え。
8. トレイアプリの開始（設定読み込み、バックアップ監視、テーマ、プロセス監視、自動起動の登録先確認）。
9. 終了時に、最新のバックアップを更新。

### 5.2 プロセス監視

WMI の `Win32_ProcessStartTrace` を購読する。購読に失敗した場合や監視が停止した場合は、250 ms 間隔でプロセス一覧を比べるポーリングに切り替える。

### 5.3 注入の判定

判定は待機の前に行う（除外されるプロセスを待たせない）。

**第 1 段階（常に有効）**: 次のいずれかなら注入しない。

- PID が 0 または 4、自分自身、プロセスを開けない、すでに終了している。
- 別のセッション、実行ファイルのパスを取得できない。
- 自分のフォルダー配下、Windows フォルダー配下。
- アーキテクチャが x86・x64 以外、保護プロセス。
- トークンを取得できない、AppContainer、整合性レベルが Medium〜High 以外（Low 以下と System）。
- 対話ユーザー（同一セッションの explorer.exe のトークンのユーザー）と別のユーザー。

**第 2 段階（利用者設定）**: 次に該当したら注入しない。

- `excludeNames` に一致するファイル名（大文字小文字を区別しない）。
- `excludePaths` に一致するパス。
- `excludeSigned` が true で、実行ファイルに埋め込み署名（PKCS\_SIGNED\_DATA）がある。署名の有効性は検証せず、カタログ署名は検出できない。

### 5.4 注入処理

1. `injectDelayMs` だけ待つ（一時停止になったら中止）。同時に動かすヘルパーは 4 つまで。
2. 対象にすでにフック DLL（Classic・Modern のどちらでも）が入っていないか確認する。ミューテックス `Local\BIFBrowsePlus.Hook.<pid>` を開けたら、入っているので注入せず、成功として扱う。常駐アプリを再起動した後や、設定を変えた後でも、二重に注入しないための確認。
3. 設定の `dialogMode` と、対象のビット数から、注入する DLL を決める（注入の直前の設定を使う）。

   | dialogMode | 32 ビット | 64 ビット |
   | --- | --- | --- |
   | Classic | BrowseHookc32.dll | BrowseHookc64.dll |
   | Modern | BrowseHookm32.dll | BrowseHookm64.dll |

4. 対象と同じビット数の BIFInject32/64.exe を、`<pid> <DLL のフルパス>` で起動する。
5. ヘルパーは、対象プロセスのメモリへ DLL パスを書き込み、`CreateRemoteThread` で `LoadLibraryW` を実行する。完了待ちは最大 10 秒。
6. 終了コードで成否を判定する。

| コード | 意味 | 再試行 |
| --- | --- | --- |
| 0 | 成功 | - |
| 10 | 引数が不正 | しない |
| 11 | OpenProcess が拒否された | しない |
| 12 | ビット数が一致しない | しない |
| 13 | リモートメモリの確保・書き込みに失敗 | する |
| 14 | CreateRemoteThread に失敗 | する |
| 15 | LoadLibraryW が失敗（DLL が無い場合や、別の種類のフックがすでに入っている場合を含む） | する |
| 16 | プロセスがすでに無い | しない |
| 17 | リモートスレッドが完了しない | しない |

再試行は最大 3 回（間隔 300 ms）。ヘルパー自体が 20 秒で終わらなければ強制終了する。BIFInject は DLL のパスを受け取るだけで、Classic と Modern の区別は持たない。

### 5.5 一時停止

一時停止中に起動したプロセスには注入しない。注入済みのフックは残る（終了時も同じ）。

### 5.6 ダイアログの種類の切り替え

- 設定画面の「ダイアログの種類」で、Classic（従来のダイアログ）と Modern（新しいダイアログ）を選ぶ。保存すると `dialogMode` に書き込まれる。
- 変更は、保存した後に起動したプロセスから反映される。すでに注入済みのプロセスは、そのアプリを終了するまで元の種類のまま。フックの解除（アンロード）はしない。
- 同じプロセスに両方の種類は入らない（4.1 のミューテックス、5.4 の手順 2）。
- 既存の設定ファイルに `dialogMode` が無い場合は、ひな形の値（Classic）で補う。

## 6. bbpcli

`bbpclic32.exe|bbpclic64.exe|bbpclim32.exe|bbpclim64.exe <target.exe> [引数...]`

名前の `c` は Classic、`m` は Modern を表す。どちらも動作は同じで、注入する DLL だけが違う。

| ランチャー | 注入する DLL |
| --- | --- |
| bbpclic32.exe | BrowseHookc32.dll |
| bbpclic64.exe | BrowseHookc64.dll |
| bbpclim32.exe | BrowseHookm32.dll |
| bbpclim64.exe | BrowseHookm64.dll |

1. 自分と同じフォルダーの、上の表の DLL を探す。
2. 対象 exe のフルパスを解決する。引用符があれば閉じ引用符まで、無ければ空白位置で区切りを伸ばしながら実在するファイルを探す（`.exe` は省略可）。解決できたら、そのフォルダーを作業ディレクトリにする。
3. 対象を `CREATE_SUSPENDED` で起動し、ビット数が一致するか確認する。
4. DLL を注入し、対象を再開する。注入に失敗しても、フックなしで対象は起動する（警告を表示）。

| 終了コード | 意味 |
| --- | --- |
| 0 | 正常（注入失敗の警告を出した場合も 0） |
| 1 | 引数なし（使い方を表示） |
| 2 | フック DLL が見つからない |
| 3 | 対象の起動に失敗（管理者権限を要求するアプリは、bbpcli も管理者で実行する） |
| 4 | ビット数が一致しない（対象を終了させる） |

常駐アプリの除外ルール（署名・パス・名前など）は適用されない。

## 7. 設定ファイル

### 7.1 保存場所

1. 実行フォルダーに bbpsettings.json があれば、そこ（ポータブル）。
2. 無くて `%AppData%\BIFBrowsePlus\bbpsettings.json` があれば、そこ（ユーザー別）。
3. どちらも無い初回起動では、実行フォルダーに `BIFBrowsePlus.portable` があればポータブル、無ければユーザー別に、ひな形を複製して作る。

ログ、バックアップも同じ方式で決まる。

### 7.2 項目

| キー | 型 | 既定値 | 内容 |
| --- | --- | --- | --- |
| excludeSigned | 真偽 | true | 埋め込み署名のあるアプリを除外 |
| excludeNames | 文字列の配列 | EasyAntiCheat.exe, EasyAntiCheat\_EOS.exe, BEService.exe, BEDaemon.exe | 除外するファイル名 |
| excludePaths | 文字列の配列 | なし | 除外するパス |
| logLevel | 文字列 | Info | Error / Info / Debug |
| injectDelayMs | 整数 | 150 | 起動検知から注入までの待ち（0〜5000 ms） |
| colorMode | 文字列 | System | System / Light / Dark（反映は再起動後） |
| dialogMode | 文字列 | Classic | Classic / Modern。フォルダー選択ダイアログの種類（反映は変更後に起動したアプリから） |
| backupStableHours | 数値 | 24 | 安定版バックアップの作成までの時間（0〜8760。0 は確認のたび） |
| backupKeep | 整数 | 5 | 安定版バックアップの保持数（1〜50） |

JSON のコメントと末尾カンマを許す。キー名は camelCase。未知のキーは残す。

### 7.3 ひな形と検証

- 既定値は bbpsettings.json.default だけが持つ。起動時に全キーを検証し、無い・読めない・キー不足・不正値のどれかなら起動しない。検証済みの値はメモリに保持し、再読み込みしない。
- 設定ファイルの不足キーはひな形の値で補い（通知なし）、不正な値は置き換えて警告する。
- 設定ファイルの構文が壊れていれば `bbpsettings.json.broken-日時` へ退避し、バックアップかひな形の内容で作り直す。
- 「設定をひな形に戻す」は、直前の設定をバックアップに残してから、ひな形の値で書き直す。

### 7.4 除外パスの照合

環境変数を展開し、`/` を `\` に直す。`*` は任意の文字列（`\` を含む）、`?` は任意の 1 文字。ワイルドカードが無ければ、そのファイル、またはそのフォルダー配下すべて。大文字小文字は区別しない。

### 7.5 変更の反映

bbpsettings.json を監視し（400 ms のデバウンス）、変更を自動で再読み込みする。読み込みに失敗したら直前の設定を維持する。画面からの保存や除外の登録は、一時ファイルに書いてから置き換える。保存時に JSON のコメントは失われる。

## 8. バックアップ

保存先は設定ファイルと同じ場所の `backup` フォルダー。

| 種類 | 作成 |
| --- | --- |
| 最新の設定 | 終了時と「今すぐバックアップ」で上書き（1 件） |
| 安定版 #n | 設定を変更してから `backupStableHours` 時間動作し続けたら作成（10 分ごとに確認）。直近の安定版と同じ内容なら作らない。`backupKeep` 世代を超えた分は古いものから削除 |
| 復元前の設定 #n | 復元とリセットの直前の設定 |

読める設定だけが対象。起動時に設定が読めなければ、最新 → 安定版（新しい順）の順で、読めるものから自動復元する。復元範囲は、すべて / 除外リストのみ / それ以外のみ。

## 9. 自動起動

タスクスケジューラのタスク `BIFBrowsePlus` を COM で登録する。トリガーは現在のユーザーのログオン（60 秒遅延）、実行は最上位の特権、バッテリー駆動でも起動、実行時間の制限なし、多重起動は無視。起動時に登録先が現在の実行ファイルと違えば更新する。Program Files と Windows 以外に置かれている場合は、登録前に確認する（管理者権限での自動起動なので、実行ファイルを差し替えられる危険があるため）。

遅延の60 秒はログオン時に集中する自動起動アプリへの注入を減らすための緩和策。

## 10. ログ

`yyyy-MM-dd.log`（1 日 1 ファイル、7 日保持）。1 行は `HH:mm:ss.fff [Level] メッセージ`。保存先は、ポータブルなら `<実行フォルダー>\logs`、ユーザー別なら `%LocalAppData%\BIFBrowsePlus\logs`。Debug では、除外した理由も記録する。

アプリケーション名や起動時刻などの情報を記録する。

## 11. 制限事項とセキュリティ

- 対象は SHBrowseForFolder を使うダイアログのみ。IFileDialog による新しいフォルダー選択には効果がない。Classic は、すでに BIF\_EDITBOX を指定しているアプリにも効果がない。
- Modern は、ファイル・プリンター・コンピューターの選択や、ルートの指定、ダイアログの生成失敗のときは、元のダイアログをそのまま表示する（BIF\_EDITBOX も加えない）。
- 常駐アプリは、起動後に始まったプロセスだけが対象。すでに動いているアプリには、再起動か bbpcli が必要。
- ダイアログの種類を変えても、注入済みのアプリは元の種類のまま。反映には、そのアプリの再起動が必要。
- 他プロセスへの DLL 注入を行うため、セキュリティソフトに検出されたり（下記）、アンチチートと衝突したりする場合がある。既定で署名付きアプリとアンチチート関連を除外している。オンラインゲームでの使用は勧めない。
- 管理者権限で動くため、実行ファイル一式は管理者だけが書き換えられる場所に置くことを勧める。

### ウイルス対策ソフトによる検出

一部のウイルス対策ソフトで検出される。次の動作が、不正なプログラムの手法と似ているためと考えられる（各社の判定理由は未確認）。

- 他プロセスへの DLL 注入（`CreateRemoteThread` と `LoadLibraryW`。5.4）
- MinHook による API フック（4 章）
- 中断状態でプロセスを起動し、注入してから再開する（bbpcli。6 章）
- 新規プロセスの監視（5.2）、管理者権限での動作、タスクスケジューラによる自動起動（9 章）

VirusTotal での確認例（2026 年 12 月。SHA-256 `18d04bdda86c1fc80fa7c627714a388adcfae68c646b11f70909418656f7ce8d`）。結果はファイルやビルド、定義ファイルの更新で変わる。

| 分類 | 検出名の例（ベンダー） |
| --- | --- |
| Trojan | `Trojan:Win32/Wacatac.B!ml`（Microsoft）、`Gen:Trojan.Heur.RP.fy0@b8rdIxli`（BitDefender） |
| アドウェア | `ADWARE/HPDefender.Gen7`（Avira） |
| PUA・汎用判定 | `PUA.Gen.2`（Symantec）、`Generic Reputation PUA`（Sophos）、`Generic.ml`（Palo Alto Networks） |

### グループポリシー・セキュリティ制限

bbpcli は、指定されたアプリを自分で起動し、そのプロセスにフックDLLを注入する。
アプリの実行がグループポリシー(AppLocker、ソフトウェアの制限のポリシーなど)や
セキュリティ製品によって禁止されている場合、その制限は bbpcli 経由でも適用される。

- 禁止されているプログラムを bbpcli 経由で実行すると、起動に失敗します
  (エラー 1260: ERROR_ACCESS_DISABLED_BY_POLICY)。
- bbpcli は OS の制限を迂回する機能を持たず、迂回はできません。
- 管理者に実行の許可を依頼してください。

## 12. ネットワーク通信とプライバシー

BIFBrowsePlusおよび同梱ツールは、ローカル環境で動作し、外部サーバーとの通信を必要としません。
### ネットワーク通信

BIFBrowsePlus、コマンドライン版、および同梱のコマンドライン作成支援ツール（BIFBrowsePlus Command Builder）は、外部サーバーへのネットワーク通信を行いません。

また、アップデートの自動確認機能もありません。

### 個人情報とテレメトリー

利用者のパスワードや個人情報を取得する機能はありません。

また、利用状況や動作状況などの情報を外部に送信するテレメトリー機能もありません。

### ログ出力

ログ出力は初期設定では無効になっています。

利用者が設定画面でログ出力を有効にした場合に限り、動作状況の確認を目的として、アプリケーション名や起動時刻などの情報を記録します。

ログはローカル環境に保存されます。外部に送信する機能はありません。

## 13. ビルド

- 常駐アプリ: .NET 10 SDK（net10.0-windows10.0.22000.0、WinForms、System.Management 10.0.0）。自己完結・単一ファイルで publish する。
- ネイティブ（C++）: BrowseHookc.cpp（Classic）、BrowseHookm.cpp（Modern。ole32・shell32・shlwapi・uuid もリンクする）、BIFInject.cpp、bbpcli.cpp を x86 と x64 でビルドし、`native\bin` に置く。publish 時に exe の隣へコピーされる。フック DLL は BrowseHookGuard.h を共用する（4.1 のミューテックス）。ランチャーは Classic と Modern の 4 種類（bbpclic32 / bbpclic64 / bbpclim32 / bbpclim64）を作る。
- バージョン情報（.rc）: bbpcli.rc、BIFInject.rc、BrowseHook.rc は、共通の BBPVersion.h を読む。バージョンを上げるときは BBPVersion.h だけを書き換える。構成ごとに、リソースのプリプロセッサ定義で切り替える（`BBP_MODERN`: Modern の構成にだけ定義。`BBP_X64`: x64 の構成にだけ定義）。
- 配布: https://github.com/jarupxx/BIFBrowsePlus（MIT License、Copyright © jarupxx 2026）。

## 14. 管理用コマンド（インストーラー向け）

インストーラーやアンインストーラーから呼ぶためのコマンド。常駐は開始せず、処理が終わったら終了する。管理者権限が必要。画面表示とログ出力はせず、結果は終了コードで返す。

| コマンド | 動作 |
| --- | --- |
| `BIFBrowsePlus.exe --exit` | 起動中の BIFBrowsePlus を、メニューの「終了」と同じ手順で終了させる |
| `BIFBrowsePlus.exe --remove-autostart` | 自動起動の登録（タスクスケジューラのタスク `BIFBrowsePlus`）を削除する |

2 つを同時に指定した場合は、`--exit` → `--remove-autostart` の順に実行する。これ以外の引数は不正として扱い、常駐も起動しない（打ち間違いで常駐が起動することを防ぐ）。

| 終了コード | 意味 |
| --- | --- |
| 0 | 成功（終了する対象や自動起動の登録が無かった場合も含む） |
| 1 | 失敗（15 秒以内に終了しなかった、登録を削除できなかった） |
| 2 | 管理者権限が必要 |
| 3 | 引数が不正 |

### `--exit` の動作

1. 同名のプロセスを探す（自分自身を除く）。無ければ成功（0）。
2. 名前付きイベント `Global\BIFBrowsePlus.Exit` を Set する。常駐が起動直後でイベントがまだ無い場合は、最大 3 秒待つ。イベントは Global のため、別のセッションで動く常駐にも届く。
3. 常駐側は、イベントを受けて UI スレッドで「終了」メニューと同じ処理を実行する。重なって呼ばれても 1 回だけ実行する。終了後、`Program` が最新のバックアップを更新する。
4. すべてのプロセスが終了するまで最大 15 秒待つ。終了しなければ強制終了はせず、1 を返す。

対象アプリへ注入済みのフックは、`--exit` でも残る（5.5 と同じ）。

### `--remove-autostart` の動作

タスクスケジューラのタスクを削除する。登録が無ければ成功（0）。管理用コマンドではログを書かないため、アンインストール後にログフォルダーが残らない。

### インストーラーでの使い方

- アンインストール: `--exit` → `--remove-autostart` → ファイルの削除、の順に実行する。
- 更新（上書きインストール）: `--exit` → ファイルの置き換え → 起動、の順に実行する。
- 設定・バックアップ・ログ（`%AppData%\BIFBrowsePlus`、`%LocalAppData%\BIFBrowsePlus`）は、コマンドでは削除しない。消すかどうかはインストーラー側で決める。
- BIFBrowsePlus.exe は GUI アプリのため、バッチファイルから終了コードを受け取るときは `start /wait` を付ける。

```
start /wait BIFBrowsePlus.exe --exit
if errorlevel 1 (
    echo 終了できませんでした
    exit /b 1
)

start /wait BIFBrowsePlus.exe --remove-autostart
if errorlevel 1 (
    echo 自動起動の登録を削除できませんでした
    exit /b 1
)
```

## 15. BIFBrowsePlus Command Builder（ショートカット作成ツール）

ドラッグ＆ドロップした .lnk または .exe を、bbpcli 経由で起動するように登録する GUI ツール。対象の実行ファイルのビット数と、選んだダイアログの種類から、使うランチャー（bbpclic32 / bbpclic64 / bbpclim32 / bbpclim64）を決める。ランチャーは、このツールと同じフォルダーから探す。

画面は、ドロップ欄、「ダイアログの種類」、「設定」、ログ欄の順に並ぶ。

- **ダイアログの種類**: Classic（従来のダイアログ）/ Modern（新しいダイアログ）。選んだ種類のランチャーを使う。
- **設定（登録の方法）**: 次のいずれかを選ぶ。
  - 「送る」に登録する
  - 「プログラムから開く」に登録する（HKCU。管理者権限は不要。拡張子は `;` 区切りで指定し、既定は `.png;.jpg;.jpeg;.bmp;.gif;.webp`）
  - 元のショートカットを書き換える（すでに bbpcli 経由のショートカットなら、ランチャーだけを選んだ種類に切り替える。15.2）
  - デスクトップにショートカットを作成する
- **登録の削除**: 設定グループの枠内（枠の中のコントロール上を含む）で右クリックし、メニューの「登録の削除…」を選ぶ。「送る」と「プログラムから開く」の登録を一覧にして、選んだものを削除する（15.1）。枠の見出しは「設定（右クリックで登録の削除）」とする。拡張子の入力欄は、標準の編集メニュー（切り取り・コピーなど）を表示する。
- 「ショートカットに (bbpcli) を追加する」を選ぶと、名前の末尾に ` (bbpcli)` を付ける（元のショートカットを書き換える場合は無効）。
- すでに bbpcli 経由になっているショートカット（bbpclic / bbpclim、以前の bbpcli32 / bbpcli64）は、新しく登録しない。「元のショートカットを書き換える」のときだけ、種類を切り替える（15.2）。
- 種類を変えて登録し直すと、「送る」は同名のショートカットが新しい種類のものに置き換わる。デスクトップには、別名（`名前 (2).lnk` など）で作られる。
- 設定は `%AppData%\BIFBrowsePlus\Helper.cfg` に保存する。ダイアログの種類は `modern` / `classic` の 1 行で、記載が無ければ Classic になる。

### 15.1 「プログラムから開く」の登録と削除

「プログラムから開く」に登録すると、HKCU（現在のユーザーのみ。管理者権限は不要）に次のキーと値を作る。

| 場所 | 内容 |
| --- | --- |
| `HKCU\Software\Classes\BbpcliApp.<名前>` | ProgID。`<名前>` は対象のファイル名（拡張子なし）で、英数字・`-`・`_` 以外は `_` にする。下に `DefaultIcon` と `shell\open\command`（`"<ランチャー>" <引数> "%1"`）がある |
| `HKCU\Software\Classes\<拡張子>\OpenWithProgids` | 登録した拡張子ごとに、値 `BbpcliApp.<名前>`（文字列、空）を 1 つ追加する |

登録は、設定グループの右クリックメニュー「登録の削除…」で削除できる。ランチャーや対象の exe のファイルを消しただけでは、「プログラムから開く」の一覧に項目が残る。

**メニューによる解除**

1. メニューを選ぶと、次の登録を調べて一覧にする。登録が無ければ、ログに知らせて終わる。
   - 「プログラムから開く」: `BbpcliApp.` で始まる ProgID。表示は「名前 \[登録されている拡張子\]」。
   - 「送る」: SendTo フォルダーの .lnk のうち、リンク先が bbpcli（bbpclic / bbpclim、以前の bbpcli32 / bbpcli64）のもの。
2. 解除するものにチェックを付ける（既定はすべて未選択。「すべて選択」もある）。「解除」を押すと確認が出る。この画面は、BIFBrowsePlus Command Builder の左側（上端をそろえる）に最前面で表示する。左に収まらなければ右側に表示する。
3. 「プログラムから開く」は、全拡張子の `OpenWithProgids` から値を消し、ProgID のキーを削除する。エクスプローラーが記録した `FileExts\<拡張子>\OpenWithProgids` の同名の値も、あれば消す（消せなくても失敗にはしない）。「送る」は、そのショートカットのファイルを削除する。
4. 「プログラムから開く」を解除したときは、関連付けの変更を通知する（`SHCNE_ASSOCCHANGED`）。結果はログ欄に 1 件ずつ出る。

デスクトップに作ったショートカットと、書き換えた元のショートカットは、この解除の対象外（ファイルを直接削除する）。

**手動で解除する場合**（BIFBrowsePlus Command Builder を使えないときの手順）。

1. 登録した ProgID と拡張子を調べる。拡張子ごとに、`BbpcliApp.` で始まる値を探す。

   ```
   reg query "HKCU\Software\Classes\.png\OpenWithProgids"
   ```

2. 各拡張子の `OpenWithProgids` から、その値を削除する。

   ```
   reg delete "HKCU\Software\Classes\.png\OpenWithProgids" /v "BbpcliApp.<名前>" /f
   ```

3. ProgID のキーを削除する。

   ```
   reg delete "HKCU\Software\Classes\BbpcliApp.<名前>" /f
   ```

4. 「プログラムから開く」の一覧に残る場合は、エクスプローラーを再起動する（手動の解除では、変更の通知を送らない）。

利用者が一覧から一度選ぶと、エクスプローラーが `HKCU\Software\Microsoft\Windows\CurrentVersion\Explorer\FileExts\<拡張子>\OpenWithProgids` にも同じ名前の値を残すことがある。残っていれば、これも削除する。

`BbpcliApp.` で始まるものをすべて削除する場合は、PowerShell で次のようにする。

```powershell
# 拡張子側の値(OpenWithProgids)を削除する
Get-ChildItem 'HKCU:\Software\Classes' | Where-Object { $_.PSChildName -like '.*' } | ForEach-Object {
    $p = Join-Path $_.PSPath 'OpenWithProgids'
    if (Test-Path $p) {
        (Get-Item $p).Property | Where-Object { $_ -like 'BbpcliApp.*' } |
            ForEach-Object { Remove-ItemProperty -Path $p -Name $_ }
    }
}
# ProgID のキーを削除する
Get-ChildItem 'HKCU:\Software\Classes' | Where-Object { $_.PSChildName -like 'BbpcliApp.*' } |
    Remove-Item -Recurse
```

同じ対象を拡張子の指定を変えて登録し直した場合、以前の拡張子の値も残る。すべての拡張子から削除すること。

### 15.2 元のショートカットを書き換える（ダイアログの種類の切り替え）

「元のショートカットを書き換える」を選んでいるときの動作。

- ドロップしたのが .exe なら、「ショートカットではありません」と表示し、何も出力しない。
- ドロップしたのが、まだ bbpcli 経由でないショートカットなら、選んでいる種類（Classic / Modern）のランチャーを使うように書き換える。
- すでに bbpcli 経由のショートカットなら、ランチャーだけを選んだ種類のものに差し替える。ビット数は変えない（bbpclic64 は bbpclim64 になる）。引数、作業フォルダー、アイコン、ウィンドウの状態は変えない。
  - 新しいランチャーは、元のランチャーと同じフォルダーを先に探し、無ければ BIFBrowsePlus Command Builder と同じフォルダーから探す。どちらにも無ければエラーにする。
  - すでに選んだ種類なら、何も変えずに「変更なし」とログに出す。
  - 以前の名前（bbpcli32 / bbpcli64）は Classic として扱う。Classic を選んでいても、新しい名前（bbpclic32 / bbpclic64）に更新する。
- 「元のショートカットを書き換える」以外を選んでいるときは、すでに bbpcli 経由のショートカットはエラーにする（メッセージで、切り替えには書き換えを選ぶよう案内する）。

