# BIFBrowsePlus

[English](README.md) | [日本語](README.ja.md)

A tray utility for Windows that adds an editable path box to folder selection dialogs, so you can type or paste a folder path directly.

<div align="center">
  <img
    src="https://github.com/jarupxx/BIFBrowsePlus/blob/main/BIFBrowsePlus/Documents/BIFBrowsePlus_banner.png"
    alt="BIFBrowsePlusの説明 画像生成：Gemini（AI）"
    width="800"
  />
  <p>画像生成：Gemini（AI）</p>
</div>

## 概要

古いWindowsアプリで使用されているフォルダー選択ダイアログを拡張し、テキスト入力欄を追加するユーティリティです。

フォルダーのパスを直接入力できるほか、従来のダイアログ（Classic）と新しいダイアログ（Modern）を選択できます。

フォルダーをツリーから探すだけでなく、パスを直接指定することで、フォルダー選択をより手軽にします。

### 利用方法

利用環境や目的に応じて、2つの方法を選択できます。

- **BIFBrowsePlusCommandBuilder**：拡張したいアプリの実行ファイル（`.exe`）やショートカット（`.lnk`）をドラッグ＆ドロップするだけで、そのアプリにBIFBrowsePlusの機能を適用して起動できます。まずは困っているアプリひとつで試したい場合に便利です。
- **BIFBrowsePlus（常駐版）**：Windowsへのログオン時に起動し、対象となるアプリのフォルダー選択ダイアログを拡張します。複数のアプリで日常的に利用したい場合に適しています。

また、コマンドライン版（bbpcli）も用意しています。ショートカットやスクリプトなどから利用できます。

## ドキュメント

詳しい仕様や使い方については、以下のドキュメントを参照してください。

- [仕様書（BIFBrowsePlus / BIFBrowsePlusCommandBuilder）](BIFBrowsePlus/Documents/BIFBrowsePlus_BIFBrowsePlusCommandBuilder_仕様書.md)
  ソフトウェアの構成、動作方式、DLLインジェクションやAPIフックの仕組み、セキュリティに関する仕様などを説明しています。

- [説明書（BIFBrowsePlus / BIFBrowsePlusCommandBuilder）](BIFBrowsePlus/Documents/BIFBrowsePlus_BIFBrowsePlusCommandBuilder_説明書.md)
  インストール、設定、各機能の使い方、コマンドライン版の実行方法などを説明しています。

## 主な機能

- フォルダーパスの直接入力：フォルダー選択ダイアログにテキスト入力欄を追加します。
- アプリの除外設定：アプリ名やパスを指定して、機能を適用するアプリを制限できます。
- テーマ設定：ライト・ダーク・システムの配色を選択できます。
- 自動起動：Windowsへのログオン時に自動起動できます。
- ショートカットの登録：既存のショートカットを書き換えたり、デスクトップにショートカットを作成したりできます。

また、「送る」に登録することで、ファイルを指定したアプリに渡す際にもBIFBrowsePlusの機能を利用できます。

## 動作環境と制限

- Windows 10 / 11
- **BIFBrowsePlus（常駐版）**：管理者権限が必要です。
- **bbpcli / BIFBrowsePlusCommandBuilder**：管理者権限は不要です。

## ウイルス対策ソフトによる検出について

BIFBrowsePlusは、フォルダー選択ダイアログを拡張するため、対象アプリのプロセスに介入してWindows APIの動作を変更します。

このような動作が、一部のウイルス対策ソフトによってマルウェアに類似した挙動として検出される場合があります。

- **DLLインジェクション**：対象アプリのプロセスにDLLを読み込ませます。
- **APIフック**：MinHookを使用して、Windows API（`SHBrowseForFolder`）の動作を変更します。
- **管理者権限**：常駐版は起動時に管理者権限を要求します。
- **自動起動**：常駐版は、設定画面からタスクスケジューラへの登録を任意に行えます。

これらはBIFBrowsePlusの機能を実現するためのものであり、悪意のある動作を目的としたものではありません。

ソースコードはGitHubで公開しており、処理内容を確認したり、ご自身でビルドしたりできます。

**ご利用にあたって**

- ダウンロードは、このリポジトリの [Releases](https://github.com/jarupxx/BIFBrowsePlus/releases) ページから行ってください。
- ウイルス対策ソフトが検出した場合は、検出名や対象ファイルを確認してください。
- 安全性を確認できない場合や、不安がある場合は使用を控えてください。

なお、ソースコードの公開は、配布バイナリの安全性を保証するものではありません。ご自身で内容を確認したうえでご利用ください。

## ネットワーク通信とプライバシー

BIFBrowsePlusおよび同梱ツール（BIFBrowsePlusCommandBuilderを含む）は、外部サーバーへのネットワーク通信を行いません。また、アップデートの自動確認機能もありません。

利用者のパスワードや個人情報を取得する機能、および利用状況や動作状況などのデータを収集して外部に送信する機能はありません。

ログ出力は初期設定では無効になっています。有効にした場合は、動作状況の確認を目的として、アプリケーション名や起動時刻などの情報をローカルに記録します。記録したログを外部に送信する機能はありません。

詳しくは[仕様書](BIFBrowsePlus/Documents/BIFBrowsePlus_BIFBrowsePlusCommandBuilder_仕様書.md)を参照してください。

## ライセンス

BIFBrowsePlus 本体のライセンスは MIT License です（同梱の `LICENSE.txt` を参照）。

### サードパーティ製ライブラリ

- **MinHook**（x64/x86 API Hooking Library）
  - Copyright (C) 2009-2017 Tsuda Kageyu. All rights reserved.
  - License: BSD 2-Clause License（同梱の `MinHook-LICENSE.txt` を参照）
