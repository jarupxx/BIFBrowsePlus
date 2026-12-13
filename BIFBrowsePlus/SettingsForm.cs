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

    // Categories の並びと一致させる
    const int CatDialog = 0, CatNames = 1, CatPaths = 2, CatDisplay = 3, CatAutoStart = 4, CatBackup = 5, CatAbout = 6;
    const int ListNames = 0, ListPaths = 1;     // _lists の添字(カテゴリー番号とは別)

    readonly record struct Category(string Label, string Desc);

    static readonly Category[] Categories =
    [
        new("ダイアログの種類",
            "フォルダー選択に使用するダイアログを選びます。\r\n" +
            "Classic：従来のダイアログ\r\n" +
            "Modern：新しいダイアログ"),
        new("除外アプリ名",
            "登録したアプリには、入力欄が追加されなくなります。\r\n" +
            "実行ファイル名で指定します。大文字と小文字は区別しません。\r\n" +
            "例: EasyAntiCheat.exe"),
        new("除外パス",
            "指定したフォルダーとその配下、またはファイルを除外します。\r\n" +
            "ワイルドカード（`*`、`?`）や環境変数も使用できます。\r\n" +
            "例: %ProgramFiles%\\Foo：Fooフォルダーと配下を除外"),
        new("テーマ",
            "ウィンドウとトレイメニューの配色を選びます。\r\n" +
            "「システム」を選ぶと、Windowsのアプリのテーマ（ライト/ダーク）に合わせます。"),
        new("自動起動",
            "Windowsへのログオン時に、BIFBrowsePlusを自動で起動するかどうかを設定します。\r\n" +
            "自動起動は、管理者権限（最上位の特権）で登録されます。"),
        new("バックアップ",
            "設定ファイルのバックアップと復元を行います。\r\n" +
            "バックアップは、設定ファイルと同じ場所の backup フォルダーに保存されます。\r\n" +
            "バックアップには、保存済みの設定が含まれます。"),
        new("バージョン情報",
            "BIFBrowsePlusのバージョンと、設定・ログの保存場所を表示します。\r\n" +
            "問い合わせの際は、バージョン情報をお知らせください。"),
    ];

    readonly SettingsStore _store;
    float _scale = 1f;                       // 画面の DPI / 96

    int S(int v) => (int)Math.Round(v * _scale);
    Rectangle R(int x, int y, int w, int h) => new(S(x), S(y), S(w), S(h));
    readonly List<string>[] _lists;          // [ListNames] / [ListPaths] の作業用リスト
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

    readonly Panel _dialogPanel = new();
    readonly RadioButton _rbClassic = new() { Text = "Classic" };
    readonly RadioButton _rbModern = new() { Text = "Modern" };

    static readonly string[] ColorModeLabels = ["システム", "ライト", "ダーク"];   // ColorModeSetting の順
    readonly Panel _displayPanel = new();
    readonly ComboBox _cmbColorMode = new() { DropDownStyle = ComboBoxStyle.DropDownList };

    static readonly double[] BackupHoursChoices = [1, 6, 12, 24, 48, 72];
    static readonly int[] BackupKeepChoices = [3, 5, 10, 20, 50];
    static readonly string[] RestoreScopeLabels = ["すべての設定", "除外リストのみ", "それ以外の設定のみ"];   // BackupService.RestoreScope の順

    readonly Panel _backupPanel = new();
    readonly ComboBox _cmbBackupHours = new() { DropDownStyle = ComboBoxStyle.DropDownList };
    readonly ComboBox _cmbBackupKeep = new() { DropDownStyle = ComboBoxStyle.DropDownList };
    readonly ComboBox _cmbRestoreDate = new() { DropDownStyle = ComboBoxStyle.DropDownList };
    readonly ComboBox _cmbRestoreScope = new() { DropDownStyle = ComboBoxStyle.DropDownList };
    readonly List<double> _backupHoursValues = [];
    readonly List<int> _backupKeepValues = [];
    List<BackupService.BackupEntry> _backupChoices = [];
    readonly Label _lblBackupLatest = new();
    readonly Button _btnRestore = new() { Text = "復元する", Enabled = false };
    readonly Font _italicFont;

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

        // 自動スケーリングに頼らず、座標を自分で DPI 倍する(96dpi を基準とした値を S() / R() で変換する)
        AutoScaleMode = AutoScaleMode.None;
        _scale = DeviceDpi / 96f;
        Text = AppTitle + " 設定";
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        MinimizeBox = false;
        StartPosition = FormStartPosition.CenterScreen;
        ClientSize = new Size(S(720), S(430));
        _boldFont = new Font(Font, FontStyle.Bold);
        _italicFont = new Font(Font, FontStyle.Italic);

        BuildLayout();
        _cmbColorMode.SelectedIndex = (int)cur.ColorMode;
        LoadDialogMode(cur.DialogMode);
        LoadBackupSettings();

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
        _catList.Bounds = R(SP, SP, LW - SP * 2, H - SP * 2 - 40);
        Controls.Add(_catList);

        // 右上: 説明文
        _descLabel.Bounds = R(RX, SP, RW, 56);
        Controls.Add(_descLabel);

        // ---- リスト編集パネル ----
        const int btnW = 88;
        _listPanel.Bounds = R(RX, panelTop, RW, panelH);
        _itemList.Bounds = R(0, 0, RW - btnW - SP, panelH - 32);
        int bx = RW - btnW;
        _btnEdit.Bounds = R(bx, 0, btnW, 24);
        _btnDelete.Bounds = R(bx, 28, btnW, 24);
        _btnUp.Bounds = R(bx, 60, btnW, 24);
        _btnDown.Bounds = R(bx, 88, btnW, 24);
        int inputY = panelH - 28;
        var valLabel = new Label { Text = "値:", Bounds = R(0, inputY + 4, 28, 20) };
        _input.Bounds = R(30, inputY, RW - btnW - SP - 34, 24);
        _btnAddOk.Bounds = R(bx, inputY, btnW, 24);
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

        // ---- ダイアログの種類パネル ----
        _dialogPanel.Bounds = R(RX, panelTop, RW, panelH);
        _rbClassic.Bounds = R(0, 0, RW, 24);
        _rbModern.Bounds = R(0, 26, RW, 24);
        var dialogNote = new Label
        {
            Text = "※ 変更後に起動したアプリから反映されます。\r\n" +
                   "※ すでに起動しているアプリは、そのアプリを再起動するまで変わりません。\r\n" +
                   "※ 変更は「保存して閉じる」または「適用」を押すと保存されます。",
            Bounds = R(0, 62, RW, 72)
        };
        _dialogPanel.Controls.AddRange([_rbClassic, _rbModern, dialogNote]);
        Controls.Add(_dialogPanel);

        // ---- 表示パネル ----
        _displayPanel.Bounds = R(RX, panelTop, RW, panelH);
        var lblColor = new Label { Text = "配色:", Bounds = R(0, 4, 48, 20) };
        _cmbColorMode.Bounds = R(52, 0, 220, 24);
        _cmbColorMode.Items.AddRange(ColorModeLabels);
        var displayNote = new Label
        {
            Text = "※ 変更を反映するには、BIFBrowsePlusを再起動してください。\r\n" +
                   "※ 変更は「保存して閉じる」または「適用」を押すと保存されます。",
            Bounds = R(0, 40, RW, 48)
        };
        _displayPanel.Controls.AddRange([lblColor, _cmbColorMode, displayNote]);
        Controls.Add(_displayPanel);

        // ---- 自動起動パネル ----
        _startupPanel.Bounds = R(RX, panelTop, RW, panelH);
        _rbAutoOff.Bounds = R(0, 0, RW, 24);
        _rbAutoOn.Bounds = R(0, 26, RW, 24);
        var hintOn = new Label
        {
            Text = "ログオンの10秒後に起動します。\r\n組織の設定によっては、登録できない場合があります。",
            Bounds = R(22, 50, RW - 22, 40)
        };
        _lblAutoStatus.Font = _boldFont;
        _lblAutoStatus.Bounds = R(0, 110, RW, 56);
        var autoNote = new Label
        {
            Text = "※ 実行ファイルを移動すると、次回の起動時に登録内容を自動で更新します。\r\n" +
                   "※ 変更は「保存して閉じる」または「適用」を押すと反映されます。",
            Bounds = R(0, 180, RW, 48)
        };
        _startupPanel.Controls.AddRange([_rbAutoOff, _rbAutoOn, hintOn, _lblAutoStatus, autoNote]);
        Controls.Add(_startupPanel);

        // ---- バックアップパネル ----
        int comboW = (int)(RW * 0.42), restoreW = (int)(RW * 0.7);
        _backupPanel.Bounds = R(RX, panelTop, RW, panelH);
        var hdrAuto = new Label { Text = "自動バックアップ", Font = _boldFont, Bounds = R(0, 0, RW, 20) };
        var lblHours = new Label { Text = "安定版の作成タイミング", Bounds = R(0, 32, RW - comboW - SP, 20) };
        _cmbBackupHours.Bounds = R(RW - comboW, 28, comboW, 24);
        var lblKeep = new Label { Text = "バックアップの最大数", Bounds = R(0, 60, RW - comboW - SP, 20) };
        _cmbBackupKeep.Bounds = R(RW - comboW, 56, comboW, 24);
        var linkBackupFolder = MakeLink("バックアップフォルダーを表示📂", 0, 92, OpenBackupFolder);
        var linkBackupNow = MakeLink("今すぐバックアップ💾", 210, 92, BackupNowClicked);
        _lblBackupLatest.Font = _italicFont;
        _lblBackupLatest.Bounds = R(0, 116, RW, 40);
        var separator = new Label { BorderStyle = BorderStyle.Fixed3D, Bounds = R(0, 160, RW, 2) };
        var hdrRestore = new Label { Text = "バックアップの復元", Font = _boldFont, Bounds = R(0, 168, RW, 20) };
        _cmbRestoreDate.Bounds = R(0, 192, restoreW, 24);
        _cmbRestoreScope.Bounds = R(0, 220, restoreW, 24);
        _cmbRestoreScope.Items.Add("復元オプションを選択");
        _cmbRestoreScope.Items.AddRange(RestoreScopeLabels);
        _cmbRestoreScope.SelectedIndex = 0;
        _btnRestore.Bounds = R(0, 250, restoreW, 26);
        _cmbRestoreDate.SelectedIndexChanged += (_, _) => UpdateRestoreButton();
        _cmbRestoreScope.SelectedIndexChanged += (_, _) => UpdateRestoreButton();
        _btnRestore.Click += (_, _) => RestoreSelectedBackup();
        _backupPanel.Controls.AddRange([hdrAuto, lblHours, _cmbBackupHours, lblKeep, _cmbBackupKeep,
            linkBackupFolder, linkBackupNow, _lblBackupLatest, separator,
            hdrRestore, _cmbRestoreDate, _cmbRestoreScope, _btnRestore]);
        Controls.Add(_backupPanel);

        // ---- バージョン情報パネル ----
        _aboutPanel.Bounds = R(RX, panelTop, RW, panelH);
        var name = new Label
        {
            Text = AppTitle,
            Bounds = R(0, 0, RW, 28),
            Font = new Font(Font.FontFamily, Font.Size + 3, FontStyle.Bold)
        };
        // 設定ファイル・ログの場所は長いので、折り返しても欠けないよう高さを確保する
        _lblAboutInfo.Bounds = R(0, 32, RW, 176);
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
        _btnSave.Bounds = R(RX, btnY, 120, 28);
        _btnApply.Bounds = R(RX + 124, btnY, 80, 28);
        _btnCancel.Bounds = R(W - SP - 80, btnY, 80, 28);
        _btnSave.Click += (_, _) => { if (SaveAll()) Close(); };
        _btnApply.Click += (_, _) => SaveAll();
        _btnCancel.Click += (_, _) => Close();
        AcceptButton = _btnSave;
        CancelButton = _btnCancel;
        Controls.AddRange([_btnSave, _btnApply, _btnCancel]);
    }

    LinkLabel MakeLink(string text, int x, int y, Action onClick)
    {
        var l = new LinkLabel { Text = text, Location = new Point(S(x), S(y)), AutoSize = true };
        l.LinkClicked += (_, _) => onClick();
        Theme.StyleLink(l);
        return l;
    }

    // ================================================================ カテゴリー切り替え

    void RenderCategory(int index)
    {
        if (index < 0) return;
        _descLabel.Text = Categories[index].Desc;
        _dialogPanel.Visible = index == CatDialog;
        _listPanel.Visible = index is CatNames or CatPaths;
        _displayPanel.Visible = index == CatDisplay;
        _startupPanel.Visible = index == CatAutoStart;
        _backupPanel.Visible = index == CatBackup;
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
        else if (index == CatBackup)
        {
            RefreshBackupPanel();
        }
        else if (index == CatAbout)
        {
            _lblAboutInfo.Text = BuildAboutText();
        }
    }

    // ================================================================ ダイアログの種類

    HookMode SelectedDialogMode => _rbModern.Checked ? HookMode.Modern : HookMode.Classic;

    void LoadDialogMode(HookMode mode)
    {
        _rbClassic.Checked = mode == HookMode.Classic;
        _rbModern.Checked = mode == HookMode.Modern;
    }

    // ================================================================ 除外リストの編集

    List<string> CurrentList => _lists[_catList.SelectedIndex == CatNames ? ListNames : ListPaths];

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

    // ================================================================ バックアップ

    /// <summary>設定の値を、コンボボックスへ読み込む(一覧にない値は選択肢として追加する)。</summary>
    void LoadBackupSettings()
    {
        var cur = _store.Current.Raw;

        double hours = cur.BackupStableHours;
        var hoursList = new List<double>(BackupHoursChoices);
        if (!hoursList.Contains(hours)) { hoursList.Add(hours); hoursList.Sort(); }
        _backupHoursValues.Clear();
        _cmbBackupHours.Items.Clear();
        foreach (double v in hoursList)
        {
            _backupHoursValues.Add(v);
            _cmbBackupHours.Items.Add(v == 0 ? "確認のたびに作成" : $"変更後 {v:0.##}時間動作したら");
        }
        _cmbBackupHours.SelectedIndex = _backupHoursValues.IndexOf(hours);

        int keep = Math.Clamp(cur.BackupKeep, 1, 50);
        var keepList = new List<int>(BackupKeepChoices);
        if (!keepList.Contains(keep)) { keepList.Add(keep); keepList.Sort(); }
        _backupKeepValues.Clear();
        _cmbBackupKeep.Items.Clear();
        foreach (int v in keepList)
        {
            _backupKeepValues.Add(v);
            _cmbBackupKeep.Items.Add(v.ToString());
        }
        _cmbBackupKeep.SelectedIndex = _backupKeepValues.IndexOf(keep);
    }

    /// <summary>最新のバックアップの表示と、復元できる一覧を更新する。</summary>
    void RefreshBackupPanel()
    {
        _backupChoices = BackupService.GetBackups();

        _cmbRestoreDate.Items.Clear();
        _cmbRestoreDate.Items.Add("日付を選択");
        foreach (var entry in _backupChoices) _cmbRestoreDate.Items.Add(BackupService.Describe(entry));
        _cmbRestoreDate.SelectedIndex = 0;
        _cmbRestoreScope.SelectedIndex = 0;

        var latest = _backupChoices.FirstOrDefault(b => b.Kind == BackupService.BackupKind.Latest);
        var stable = _backupChoices.FirstOrDefault(b => b.Kind == BackupService.BackupKind.Stable);
        _lblBackupLatest.Text =
            "最新のバックアップ: " + (latest is not null ? latest.SavedUtc.ToLocalTime().ToString("yyyy年M月d日 HH:mm") : "なし") + "\r\n" +
            "最新の安定版: " + (stable is not null
                ? $"#{stable.Seq}({stable.SavedUtc.ToLocalTime():yyyy年M月d日 HH:mm})"
                : "なし");
        UpdateRestoreButton();
    }

    void UpdateRestoreButton() =>
        _btnRestore.Enabled = _cmbRestoreDate.SelectedIndex > 0 && _cmbRestoreScope.SelectedIndex > 0;

    void OpenBackupFolder()
    {
        string dir = BackupService.BackupDirectory;
        if (!Directory.Exists(dir))
        {
            MessageBox.Show(this, "バックアップフォルダーがありません。", AppTitle, MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }
        OpenFolder(dir);
    }

    void BackupNowClicked()
    {
        bool ok = BackupService.BackupNow(out string message);
        RefreshBackupPanel();
        MessageBox.Show(this, message, "バックアップ", MessageBoxButtons.OK,
                        ok ? MessageBoxIcon.Information : MessageBoxIcon.Warning);
    }

    void RestoreSelectedBackup()
    {
        int dateIdx = _cmbRestoreDate.SelectedIndex - 1;
        int scopeIdx = _cmbRestoreScope.SelectedIndex - 1;
        if (dateIdx < 0 || dateIdx >= _backupChoices.Count || scopeIdx < 0) return;
        var entry = _backupChoices[dateIdx];
        var scope = (BackupService.RestoreScope)scopeIdx;

        string confirm = $"「{BackupService.Describe(entry)}」から復元します。\n復元する範囲: {RestoreScopeLabels[scopeIdx]}\n\n" +
                         "現在の設定は「復元前の設定」として残します。\nこの画面で保存していない変更は失われます。\n\n復元しますか?";
        if (MessageBox.Show(this, confirm, "バックアップの復元", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes)
            return;

        if (!BackupService.RestoreFrom(entry, scope, out string error))
        {
            MessageBox.Show(this, "復元できませんでした。\n\n" + error, "バックアップの復元",
                            MessageBoxButtons.OK, MessageBoxIcon.Error);
            return;
        }

        ReloadFromStore();                       // 復元した内容を、この画面へ反映する
        RenderCategory(_catList.SelectedIndex);
        MessageBox.Show(this, "復元しました。\n配色の変更は、再起動後に反映されます。\nダイアログの種類は、これ以降に起動したアプリから反映されます。", "バックアップの復元",
                        MessageBoxButtons.OK, MessageBoxIcon.Information);
    }

    /// <summary>設定ファイルの現在の内容(復元後など)で、この画面の編集中の値を置き換える。</summary>
    void ReloadFromStore()
    {
        var cur = _store.Current.Raw;
        _lists[ListNames].Clear();
        _lists[ListNames].AddRange(cur.ExcludeNames);
        _lists[ListPaths].Clear();
        _lists[ListPaths].AddRange(cur.ExcludePaths);
        ResetEditMode();
        _cmbColorMode.SelectedIndex = (int)cur.ColorMode;
        LoadDialogMode(cur.DialogMode);
        LoadBackupSettings();
    }

    // ================================================================ 保存

    bool SaveAll()
    {
        try
        {
            _store.SaveUiSettings(_lists[ListNames], _lists[ListPaths], (ColorModeSetting)_cmbColorMode.SelectedIndex,
                                  _backupHoursValues[Math.Max(0, _cmbBackupHours.SelectedIndex)],
                                  _backupKeepValues[Math.Max(0, _cmbBackupKeep.SelectedIndex)],
                                  SelectedDialogMode);
        }
        catch (Exception ex)
        {
            Log.Write(LogLevel.Error, $"設定の保存に失敗: {ex.Message}");
            MessageBox.Show(this, "bbpsettings.json に保存できませんでした。\n\n" + ex.Message,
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
        if (disposing)
        {
            _boldFont.Dispose();
            _italicFont.Dispose();
        }
        base.Dispose(disposing);
    }
}
