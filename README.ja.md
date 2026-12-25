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
- **bbpcli / BbpcliHelper**：管理者権限は不要です。

## ウイルス対策ソフトによる検出について

BIFBrowsePlus は、一部のウイルス対策ソフトで検出されることがあります。
次の動作がマルウェアの手法と似ているためと考えられます。

- 他のアプリのプロセスに DLL を注入する
- MinHook で Windows API（`SHBrowseForFolder`）をフックする
- 常駐版は管理者権限で動作し、タスクスケジューラによる自動起動を設定できる

いずれもフォルダー選択ダイアログを拡張するための動作です。
ソースコードは公開しているので、内容の確認や自分でのビルドができます。
不安がある場合は使用を控えてください。
ダウンロードは、このリポジトリの [Releases ページ](https://github.com/jarupxx/BIFBrowsePlus/releases)からのみ行ってください。

## ライセンス

BIFBrowsePlus 本体のライセンスは MIT License です（同梱の `LICENSE.txt` を参照）。

### サードパーティ製ライブラリ

- **MinHook**（x64/x86 API Hooking Library）
  - Copyright (C) 2009-2017 Tsuda Kageyu. All rights reserved.
  - License: BSD 2-Clause License（同梱の `MinHook-LICENSE.txt` を参照）
