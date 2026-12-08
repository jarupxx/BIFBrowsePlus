using System.Diagnostics;
using System.Security.Principal;

namespace BIFBrowsePlus;

/// <summary>設定画面。カテゴリー一覧(左) + 選択カテゴリーの編集パネル(右)の2ペイン構成。
/// 除外アプリ名 / 除外パス / 自動起動 / バージョン情報。</summary>
internal sealed class SettingsForm : Form
{
    const string RepoUrl = "https://github.com/jarupxx/BIFBrowsePlus";
    const string ReleasesUrl = RepoUrl + "/releases";
    const string AppTitle = "BIFBrowsePlus";

    const int CatNames = 0, CatPaths = 1, CatDisplay = 2, CatAutoStart = 3, CatAbout = 4;

    readonly record struct Category(string Label, string Desc);

    static readonly Category[] Categories =
    [
        new("除外アプリ名",
            "ここに載せたアプリには、フックを注入しません。\r\n" +
            "実行ファイル名(大文字小文字は区別しません)を1行1件で入力してください。\r\n" +
            "例: EasyAntiCheat.exe"),
        new("除外パス",
            "ここに載せたパスのアプリには、フックを注入しません。\r\n" +
            "* ? と環境変数が使えます。ワイルドカードなしの場合は、そのフォルダー配下すべて(またはそのファイル)です。\r\n" +
            "例: D:\\Games\\*   /   %ProgramFiles%\\Foo"),
        new("表示",
            "ウィンドウとトレイメニューの配色を選びます。\r\n" +
            "「Windowsの設定に従う」を選ぶと、Windowsのアプリのモード(ライト/ダーク)に合わせます。"),
        new("自動起動",
            "Windowsへのログオン時に、BIFBrowsePlus をタスクスケジューラで自動起動します。\r\n" +
            "このアプリは管理者権限で動作するため、管理者権限(最上位の特権)で登録します。"),
        new("バージョン情報",
            "BIFBrowsePlus のバージョンと、設定・ログの保存場所です。\r\n" +
            "問い合わせの際は、この内容をお知らせください。"),
    ];

    readonly SettingsStore _store;
    readonly List<string>[] _lists;          // [CatNames] / [CatPaths] の作業用リスト
    int _editingIndex = -1;                  // -1 = 新規追加モード
    readonly Font _boldFont;

    // ---- コントロール ----
    readonly ListBox _catList = new() { IntegralHeight = false };
    readonly Label _descLabel = new() { AutoSize = false };

    readonly Panel _listPanel = new();
    readonly ListBox _itemList = new() { IntegralHeight = false };
    readonly Button _btnEdit = new() { Text = "編集" };
    readonly Button _btnDelete = new() { Text = "削除" };
    readonly Button _btnUp = new() { Text = "↑ 上へ" };
    readonly Button _btnDown = new() { Text = "↓ 下へ" };
    readonly TextBox _input = new();
    readonly Button _btnAddOk = new() { Text = "リストへ追加" };

    static readonly string[] ColorModeLabels = ["Windowsの設定に従う", "ライト", "ダーク"];   // ColorModeSetting の順
    readonly Panel _displayPanel = new();
    readonly ComboBox _cmbColorMode = new() { DropDownStyle = ComboBoxStyle.DropDownList };

    readonly Panel _startupPanel = new();
    readonly RadioButton _rbAutoOff = new() { Text = "自動起動しない" };
    readonly RadioButton _rbAutoOn = new() { Text = "タスクスケジューラに登録する(管理者権限で実行)" };
    readonly Label _lblAutoStatus = new();
    bool _autoLoaded;                        // 自動起動パネルを開いて、状態を調べたか
    bool _loadedRegistered;
    bool _loadedPathMismatch;

    readonly Panel _aboutPanel = new();
    readonly Label _lblAboutInfo = new();

    readonly Button _btnSave = new() { Text = "保存して閉じる" };
    readonly Button _btnApply = new() { Text = "適用" };
    readonly Button _btnCancel = new() { Text = "キャンセル" };

    public SettingsForm(SettingsStore store)
    {
        _store = store;
        var cur = store.Current.Raw;
        _lists = [new List<string>(cur.ExcludeNames), new List<string>(cur.ExcludePaths)];

        AutoScaleMode = AutoScaleMode.Dpi;
        AutoScaleDimensions = new SizeF(96F, 96F);
        Text = AppTitle + " 設定";
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        MinimizeBox = false;
        StartPosition = FormStartPosition.CenterScreen;
        ClientSize = new Size(720, 430);
        _boldFont = new Font(Font, FontStyle.Bold);

        BuildLayout();
        _cmbColorMode.SelectedIndex = (int)cur.ColorMode;

        foreach (var c in Categories) _catList.Items.Add(c.Label);
        _catList.SelectedIndexChanged += (_, _) => RenderCategory(_catList.SelectedIndex);
        _catList.SelectedIndex = 0;
    }

    void BuildLayout()
    {
        const int W = 720, H = 430, LW = 170, SP = 8;
        int RX = LW + SP, RW = W - RX - SP;
        int panelTop = SP + 60, panelH = H - panelTop - 48;

        // 左: カテゴリー一覧
        _catList.Bounds = new Rectangle(SP, SP, LW - SP * 2, H - SP * 2 - 40);
        Controls.Add(_catList);

        // 右上: 説明文
        _descLabel.Bounds = new Rectangle(RX, SP, RW, 56);
        Controls.Add(_descLabel);

        // ---- リスト編集パネル ----
        const int btnW = 76;
        _listPanel.Bounds = new Rectangle(RX, panelTop, RW, panelH);
        _itemList.Bounds = new Rectangle(0, 0, RW - btnW - SP, panelH - 32);
        int bx = RW - btnW;
        _btnEdit.Bounds = new Rectangle(bx, 0, btnW, 24);
        _btnDelete.Bounds = new Rectangle(bx, 28, btnW, 24);
        _btnUp.Bounds = new Rectangle(bx, 60, btnW, 24);
        _btnDown.Bounds = new Rectangle(bx, 88, btnW, 24);
        int inputY = panelH - 28;
        var valLabel = new Label { Text = "値:", Bounds = new Rectangle(0, inputY + 4, 28, 20) };
        _input.Bounds = new Rectangle(30, inputY, RW - btnW - SP - 34, 24);
        _btnAddOk.Bounds = new Rectangle(bx, inputY, btnW, 24);
        _listPanel.Controls.AddRange([_itemList, _btnEdit, _btnDelete, _btnUp, _btnDown, valLabel, _input, _btnAddOk]);
        Controls.Add(_listPanel);

        _itemList.DoubleClick += (_, _) => StartEdit();
        _btnEdit.Click += (_, _) => StartEdit();
        _btnDelete.Click += (_, _) => DeleteItem();
        _btnUp.Click += (_, _) => MoveItem(-1);
        _btnDown.Click += (_, _) => MoveItem(1);
        _btnAddOk.Click += (_, _) => CommitItem();
        // 入力欄でEnterを押したら、「保存して閉じる」ではなく追加/更新にする
        _input.Enter += (_, _) => AcceptButton = _btnAddOk;
        _input.Leave += (_, _) => AcceptButton = _btnSave;

        // ---- 表示パネル ----
        _displayPanel.Bounds = new Rectangle(RX, panelTop, RW, panelH);
        var lblColor = new Label { Text = "配色:", Bounds = new Rectangle(0, 4, 48, 20) };
        _cmbColorMode.Bounds = new Rectangle(52, 0, 220, 24);
        _cmbColorMode.Items.AddRange(ColorModeLabels);
        var displayNote = new Label
        {
            Text = "※ 反映は、BIFBrowsePlus を再起動した後です。\r\n" +
                   "※ 変更は「保存して閉じる」または「適用」を押すと保存されます。",
            Bounds = new Rectangle(0, 40, RW, 48)
        };
        _displayPanel.Controls.AddRange([lblColor, _cmbColorMode, displayNote]);
        Controls.Add(_displayPanel);

        // ---- 自動起動パネル ----
        _startupPanel.Bounds = new Rectangle(RX, panelTop, RW, panelH);
        _rbAutoOff.Bounds = new Rectangle(0, 0, RW, 24);
        _rbAutoOn.Bounds = new Rectangle(0, 26, RW, 24);
        var hintOn = new Label
        {
            Text = "ログオンの10秒後に起動します。\r\n組織の設定によっては、登録できない場合があります。",
            Bounds = new Rectangle(22, 50, RW - 22, 40)
        };
        _lblAutoStatus.Font = _boldFont;
        _lblAutoStatus.Bounds = new Rectangle(0, 110, RW, 56);
        var autoNote = new Label
        {
            Text = "※ 実行ファイルを移動すると、次回の起動時に登録内容を自動で更新します。\r\n" +
                   "※ 変更は「保存して閉じる」または「適用」を押すと反映されます。",
            Bounds = new Rectangle(0, 180, RW, 48)
        };
        _startupPanel.Controls.AddRange([_rbAutoOff, _rbAutoOn, hintOn, _lblAutoStatus, autoNote]);
        Controls.Add(_startupPanel);

        // ---- バージョン情報パネル ----
        _aboutPanel.Bounds = new Rectangle(RX, panelTop, RW, panelH);
        var name = new Label
        {
            Text = AppTitle,
            Bounds = new Rectangle(0, 0, RW, 28),
            Font = new Font(Font.FontFamily, Font.Size + 3, FontStyle.Bold)
        };
        // 設定ファイル・ログの場所は長いので、折り返しても欠けないよう高さを確保する
        _lblAboutInfo.Bounds = new Rectangle(0, 32, RW, 176);
        _lblAboutInfo.UseMnemonic = false;
        var linkSettingsDir = MakeLink("設定フォルダーを表示📂", 0, 212,
            () => OpenFolder(ConfigStore.SettingsDirectory));
        var linkLogDir = MakeLink("ログフォルダーを表示📂", 170, 212,
            () => OpenFolder(Log.LogDirectory));
        var linkRepo = MakeLink("配布先: " + RepoUrl, 0, 236, () => OpenUrl(RepoUrl));
        var linkReleases = MakeLink("最新版を確認する(GitHub Releases)", 0, 258, () => OpenUrl(ReleasesUrl));
        var linkCopy = MakeLink("この内容をコピーする", 0, 280, CopyAboutInfo);
        _aboutPanel.Controls.AddRange([name, _lblAboutInfo, linkSettingsDir, linkLogDir, linkRepo, linkReleases, linkCopy]);
        Controls.Add(_aboutPanel);

        // ---- 下部ボタン ----
        int btnY = H - 36;
        _btnSave.Bounds = new Rectangle(RX, btnY, 120, 28);
        _btnApply.Bounds = new Rectangle(RX + 124, btnY, 80, 28);
        _btnCancel.Bounds = new Rectangle(W - SP - 80, btnY, 80, 28);
        _btnSave.Click += (_, _) => { if (SaveAll()) Close(); };
        _btnApply.Click += (_, _) => SaveAll();
        _btnCancel.Click += (_, _) => Close();
        AcceptButton = _btnSave;
        CancelButton = _btnCancel;
        Controls.AddRange([_btnSave, _btnApply, _btnCancel]);
    }

    static LinkLabel MakeLink(string text, int x, int y, Action onClick)
    {
        var l = new LinkLabel { Text = text, Location = new Point(x, y), AutoSize = true };
        l.LinkClicked += (_, _) => onClick();
        Theme.StyleLink(l);
        return l;
    }

    // ================================================================ カテゴリー切り替え

    void RenderCategory(int index)
    {
        if (index < 0) return;
        _descLabel.Text = Categories[index].Desc;
        _listPanel.Visible = index is CatNames or CatPaths;
        _displayPanel.Visible = index == CatDisplay;
        _startupPanel.Visible = index == CatAutoStart;
        _aboutPanel.Visible = index == CatAbout;

        if (index is CatNames or CatPaths)
        {
            ResetEditMode();
            RefreshList(-1);
        }
        else if (index == CatAutoStart)
        {
            if (!_autoLoaded) LoadAutoStartState();       // タスクスケジューラへの問い合わせがあるので、初めて開いたときだけ
        }
        else if (index == CatAbout)
        {
            _lblAboutInfo.Text = BuildAboutText();
        }
    }

    // ================================================================ 除外リストの編集

    List<string> CurrentList => _lists[_catList.SelectedIndex];

    void RefreshList(int select)
    {
        _itemList.BeginUpdate();
        _itemList.Items.Clear();
        foreach (var s in CurrentList) _itemList.Items.Add(s);
        _itemList.EndUpdate();
        if (select >= 0 && select < _itemList.Items.Count) _itemList.SelectedIndex = select;
    }

    void ResetEditMode()
    {
        _editingIndex = -1;
        _input.Text = "";
        _btnAddOk.Text = "リストへ追加";
    }

    void StartEdit()
    {
        int i = _itemList.SelectedIndex;
        if (i < 0) return;
        _editingIndex = i;
        _input.Text = CurrentList[i];
        _btnAddOk.Text = "更新";
        _input.Focus();
        _input.SelectAll();
    }

    void DeleteItem()
    {
        int i = _itemList.SelectedIndex;
        if (i < 0) return;
        CurrentList.RemoveAt(i);
        ResetEditMode();
        RefreshList(Math.Min(i, CurrentList.Count - 1));
    }

    void MoveItem(int delta)
    {
        int i = _itemList.SelectedIndex, j = i + delta;
        if (i < 0 || j < 0 || j >= CurrentList.Count) return;
        (CurrentList[i], CurrentList[j]) = (CurrentList[j], CurrentList[i]);
        ResetEditMode();
        RefreshList(j);
    }

    void CommitItem()
    {
        string v = _input.Text.Trim();
        if (v.Length == 0) return;

        if (_catList.SelectedIndex == CatNames && (v.Contains('\\') || v.Contains('/')))
        {
            MessageBox.Show(this, "アプリ名にはファイル名だけを指定してください。\r\nフォルダーを含める場合は「除外パス」に追加してください。",
                            AppTitle, MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }

        var list = CurrentList;
        int dup = list.FindIndex(x => string.Equals(x.Trim(), v, StringComparison.OrdinalIgnoreCase));

        if (_editingIndex >= 0)
        {
            if (dup >= 0 && dup != _editingIndex)
            {
                MessageBox.Show(this, "すでにリストにあります。", AppTitle, MessageBoxButtons.OK, MessageBoxIcon.Information);
                RefreshList(dup);
                return;
            }
            list[_editingIndex] = v;
            int sel = _editingIndex;
            ResetEditMode();
            RefreshList(sel);
        }
        else
        {
            if (dup >= 0)                 // 重複は追加せず、既存の項目を選ぶ
            {
                _input.Text = "";
                RefreshList(dup);
                return;
            }
            list.Add(v);
            _input.Text = "";
            RefreshList(list.Count - 1);
        }
    }

    // ================================================================ 自動起動

    void LoadAutoStartState()
    {
        var previous = Cursor;
        Cursor = Cursors.WaitCursor;
        try
        {
            var st = AutoStart.Detect();
            _autoLoaded = true;
            _loadedRegistered = st.Registered == true;
            _loadedPathMismatch = st.PathMismatch;

            _rbAutoOn.Checked = _loadedRegistered;
            _rbAutoOff.Checked = !_loadedRegistered;

            string text = st.Registered switch
            {
                true => "現在の状態: タスクスケジューラに登録されています。",
                false => "現在の状態: 自動起動は設定されていません。",
                _ => "現在の状態: タスクスケジューラの状態を確認できませんでした。"
            };
            if (st.PathMismatch)
                text += "\r\n登録されている場所が現在の実行ファイルと異なります。保存すると、現在の場所に更新します。";
            _lblAutoStatus.Text = text;
        }
        finally { Cursor = previous; }
    }

    void ApplyAutoStartSelection()
    {
        if (!_autoLoaded) return;                                   // パネルを開いていない
        bool want = _rbAutoOn.Checked;
        if (want == _loadedRegistered && !(want && _loadedPathMismatch)) return;

        // 管理者権限で自動起動する実行ファイルが、ユーザー権限で書き換えられる場所にあると、
        // 差し替えによって管理者権限を得られてしまう。登録する前に確認する
        if (want && !AutoStart.IsProtectedInstallLocation())
        {
            string dir = Path.GetDirectoryName(Environment.ProcessPath) ?? "";
            var answer = MessageBox.Show(this,
                "この実行ファイルの場所は、通常のユーザー権限で書き換えられる可能性があります。\n" +
                "管理者権限で自動起動する場合、実行ファイルを差し替えられると、管理者権限で実行されるおそれがあります。\n\n" +
                $"場所: {dir}\n\n" +
                "Program Filesなど、管理者だけが書き換えられる場所に置くことを勧めます。\n" +
                "このまま登録しますか?",
                AppTitle, MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2);
            if (answer != DialogResult.Yes)
            {
                LoadAutoStartState();                               // 選択を、実際の登録状態に戻す
                return;
            }
        }

        var previous = Cursor;
        Cursor = Cursors.WaitCursor;
        bool ok;
        string error;
        try { ok = want ? AutoStart.TryEnable(out error) : AutoStart.TryDisable(out error); }
        finally { Cursor = previous; }

        if (!ok)
            MessageBox.Show(this, "自動起動の設定を変更できませんでした。\n\n" + error,
                            AppTitle, MessageBoxButtons.OK, MessageBoxIcon.Warning);
        LoadAutoStartState();                                       // 実際の登録状態を読み直して反映する
    }

    // ================================================================ 保存

    bool SaveAll()
    {
        try
        {
            _store.SaveUiSettings(_lists[CatNames], _lists[CatPaths], (ColorModeSetting)_cmbColorMode.SelectedIndex);
        }
        catch (Exception ex)
        {
            Log.Write(LogLevel.Error, $"設定の保存に失敗: {ex.Message}");
            MessageBox.Show(this, "settings.json に保存できませんでした。\n\n" + ex.Message,
                            AppTitle, MessageBoxButtons.OK, MessageBoxIcon.Error);
            return false;
        }
        ApplyAutoStartSelection();
        return true;
    }

    // ================================================================ バージョン情報

    static string GetVersionText()
    {
        var asm = typeof(SettingsForm).Assembly;
        string? v = asm.GetCustomAttributes(typeof(System.Reflection.AssemblyInformationalVersionAttribute), false)
                       .OfType<System.Reflection.AssemblyInformationalVersionAttribute>()
                       .FirstOrDefault()?.InformationalVersion;
        if (string.IsNullOrEmpty(v)) v = asm.GetName().Version?.ToString();
        if (string.IsNullOrEmpty(v)) return "不明";

        // ビルド情報(+コミットハッシュ)は、先頭7文字だけ添える
        int plus = v.IndexOf('+');
        if (plus >= 0)
        {
            string hash = v[(plus + 1)..];
            v = v[..plus] + (hash.Length >= 7 ? " (" + hash[..7] + ")" : "");
        }
        return v;
    }

    static string GetCopyrightText() =>
        typeof(SettingsForm).Assembly.GetCustomAttributes(typeof(System.Reflection.AssemblyCopyrightAttribute), false)
            .OfType<System.Reflection.AssemblyCopyrightAttribute>().FirstOrDefault()?.Copyright ?? "";

    static string BuildAboutText()
    {
        using var id = WindowsIdentity.GetCurrent();
        bool admin = new WindowsPrincipal(id).IsInRole(WindowsBuiltInRole.Administrator);
        string copyright = GetCopyrightText();
        return "バージョン: " + GetVersionText() + "\r\n" +
               "ライセンス: MIT License\r\n" +
               "実行権限: " + (admin ? "管理者" : "通常のユーザー") + "\r\n" +
               (copyright.Length > 0 ? copyright + "\r\n" : "") +
               "配布先: " + RepoUrl + "\r\n\r\n" +
               "設定ファイルの場所: " + ConfigStore.FilePath + "\r\n" +
               "保存方法: " + (ConfigStore.IsPortable ? "ポータブル(実行ファイルと同じフォルダー)" : "ユーザー別(%AppData%)") + "\r\n" +
               "ログの場所: " + Log.LogDirectory;
    }

    void CopyAboutInfo()
    {
        try { Clipboard.SetText(AppTitle + "\r\n" + BuildAboutText()); }
        catch (Exception ex)
        {
            MessageBox.Show(this, "コピーできませんでした。\n\n" + ex.Message, AppTitle,
                            MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    void OpenFolder(string dir)
    {
        try
        {
            Directory.CreateDirectory(dir);        // ログフォルダーは、まだ無いことがある
            Process.Start(new ProcessStartInfo(dir) { UseShellExecute = true });
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, "フォルダーを開けませんでした。\n\n" + dir + "\n" + ex.Message, AppTitle,
                            MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    void OpenUrl(string url)
    {
        try { Process.Start(new ProcessStartInfo { FileName = url, UseShellExecute = true }); }
        catch (Exception ex)
        {
            MessageBox.Show(this, "ページを開けませんでした。\n\n" + url + "\n" + ex.Message, AppTitle,
                            MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) _boldFont.Dispose();
        base.Dispose(disposing);
    }
}
