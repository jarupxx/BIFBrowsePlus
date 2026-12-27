using System.Diagnostics;
using System.Security.Principal;

namespace BIFBrowsePlus;

/// <summary>設定画面。カテゴリー一覧(左) + 選択カテゴリーの編集パネル(右)の2ペイン構成。
/// 除外アプリ名 / 除外パス / 自動起動 / 上級者向け設定 / バックアップ / バージョン情報 など。</summary>
internal sealed class SettingsForm : Form
{
    const string RepoUrl = "https://github.com/jarupxx/BIFBrowsePlus";
    const string ReleasesUrl = RepoUrl + "/releases";
    const string AppTitle = "BIFBrowsePlus";

    // Categories の並びと一致させる
    const int CatDialog = 0, CatNames = 1, CatPaths = 2, CatDisplay = 3, CatAutoStart = 4, CatAdvanced = 5, CatBackup = 6, CatAbout = 7;
    const int ListNames = 0, ListPaths = 1;     // _lists の添字(カテゴリー番号とは別)

    readonly record struct Category(string Label, string Desc);

    static readonly Category[] Categories =
    [
        new(Str.CatDialogLabel, Str.CatDialogDesc),
        new(Str.CatNamesLabel, Str.CatNamesDesc),
        new(Str.CatPathsLabel, Str.CatPathsDesc),
        new(Str.CatThemeLabel, Str.CatThemeDesc),
        new(Str.CatAutoStartLabel, Str.CatAutoStartDesc),
        new(Str.CatAdvancedLabel, Str.CatAdvancedDesc),
        new(Str.CatBackupLabel, Str.CatBackupDesc),
        new(Str.CatAboutLabel, Str.CatAboutDesc),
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
    readonly Button _btnEdit = new() { Text = Str.BtnEdit };
    readonly Button _btnDelete = new() { Text = Str.BtnDelete };
    readonly Button _btnUp = new() { Text = Str.BtnUp };
    readonly Button _btnDown = new() { Text = Str.BtnDown };
    readonly TextBox _input = new();
    readonly Button _btnAddOk = new() { Text = Str.BtnAddToList };

    readonly Panel _dialogPanel = new();
    readonly RadioButton _rbClassic = new() { Text = "Classic" };
    readonly RadioButton _rbModern = new() { Text = "Modern" };

    static readonly string[] ColorModeLabels = [Str.ColorSystem, Str.ColorLight, Str.ColorDark];   // ColorModeSetting の順
    readonly Panel _displayPanel = new();
    readonly ComboBox _cmbColorMode = new() { DropDownStyle = ComboBoxStyle.DropDownList };

    static readonly double[] BackupHoursChoices = [1, 6, 12, 24, 48, 72];
    static readonly int[] BackupKeepChoices = [3, 5, 10, 20, 50];
    static readonly string[] RestoreScopeLabels = [Str.ScopeAll, Str.ScopeExclusionsOnly, Str.ScopeExceptExclusions];   // BackupService.RestoreScope の順

    // コンボの並び順(記録の多い順)。LogLevelValues と ラベルは同じ順
    static readonly LogLevel[] LogLevelValues = [LogLevel.Debug, LogLevel.Info, LogLevel.Error];
    static readonly string[] LogLevelLabels = [Str.LogLevelDebug, Str.LogLevelInfo, Str.LogLevelError];

    readonly Panel _advancedPanel = new();
    readonly CheckBox _chkLogEnabled = new() { Text = Str.ChkLogEnabled };
    readonly ComboBox _cmbLogLevel = new() { DropDownStyle = ComboBoxStyle.DropDownList };

    readonly Panel _backupPanel = new();
    readonly ComboBox _cmbBackupHours = new() { DropDownStyle = ComboBoxStyle.DropDownList };
    readonly ComboBox _cmbBackupKeep = new() { DropDownStyle = ComboBoxStyle.DropDownList };
    readonly ComboBox _cmbRestoreDate = new() { DropDownStyle = ComboBoxStyle.DropDownList };
    readonly ComboBox _cmbRestoreScope = new() { DropDownStyle = ComboBoxStyle.DropDownList };
    readonly List<double> _backupHoursValues = [];
    readonly List<int> _backupKeepValues = [];
    List<BackupService.BackupEntry> _backupChoices = [];
    readonly Label _lblBackupLatest = new();
    readonly Button _btnRestore = new() { Text = Str.BtnRestore, Enabled = false };
    readonly Button _btnReset = new() { Text = Str.BtnResetTemplate };
    readonly Font _italicFont;

    readonly Panel _startupPanel = new();
    readonly RadioButton _rbAutoOff = new() { Text = Str.RbAutoOff };
    readonly RadioButton _rbAutoOn = new() { Text = Str.RbAutoOn };
    readonly Label _lblAutoStatus = new();
    bool _autoLoaded;                        // 自動起動パネルを開いて、状態を調べたか
    bool _loadedRegistered;
    bool _loadedPathMismatch;

    readonly Panel _aboutPanel = new();
    readonly Label _lblAboutInfo = new();

    readonly Button _btnSave = new() { Text = Str.BtnSave };
    readonly Button _btnApply = new() { Text = Str.BtnApply };
    readonly Button _btnCancel = new() { Text = Str.BtnCancel };

    public SettingsForm(SettingsStore store)
    {
        _store = store;
        var cur = store.Current.Raw;
        _lists = [new List<string>(cur.ExcludeNames), new List<string>(cur.ExcludePaths)];

        // 自動スケーリングに頼らず、座標を自分で DPI 倍する(96dpi を基準とした値を S() / R() で変換する)
        AutoScaleMode = AutoScaleMode.None;
        _scale = DeviceDpi / 96f;
        Text = AppTitle + Str.SettingsTitleSuffix;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        MinimizeBox = false;
        StartPosition = FormStartPosition.CenterScreen;
        ClientSize = new Size(S(720), S(470));
        _boldFont = new Font(Font, FontStyle.Bold);
        _italicFont = new Font(Font, FontStyle.Italic);

        BuildLayout();
        _cmbColorMode.SelectedIndex = (int)cur.ColorMode;
        LoadDialogMode(cur.DialogMode);
        LoadBackupSettings();
        LoadLogSettings(cur);

        foreach (var c in Categories) _catList.Items.Add(c.Label);
        _catList.SelectedIndexChanged += (_, _) => RenderCategory(_catList.SelectedIndex);
        _catList.SelectedIndex = 0;
    }

    void BuildLayout()
    {
        const int W = 720, H = 470, LW = 170, SP = 8;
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
        int vw = Loc.IsJapanese ? 28 : 44;                 // 英語は「Value:」が長いので、ラベルを広げる
        var valLabel = new Label { Text = Str.ValueLabel, Bounds = R(0, inputY + 4, vw, 20) };
        _input.Bounds = R(vw + 2, inputY, RW - btnW - SP - (vw + 6), 24);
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
            Text = Str.NoteDialog,
            Bounds = R(0, 62, RW, 72)
        };
        _dialogPanel.Controls.AddRange([_rbClassic, _rbModern, dialogNote]);
        Controls.Add(_dialogPanel);

        // ---- 表示パネル ----
        _displayPanel.Bounds = R(RX, panelTop, RW, panelH);
        int cw = Loc.IsJapanese ? 48 : 64;                 // 英語は「Theme:」が長いので、ラベルを広げる
        var lblColor = new Label { Text = Str.ColorLabel, Bounds = R(0, 4, cw, 20) };
        _cmbColorMode.Bounds = R(cw + 4, 0, 220, 24);
        _cmbColorMode.Items.AddRange(ColorModeLabels);
        var displayNote = new Label
        {
            Text = Str.NoteDisplay,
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
            Text = Str.HintAutoStart,
            Bounds = R(22, 50, RW - 22, 40)
        };
        _lblAutoStatus.Font = _boldFont;
        _lblAutoStatus.Bounds = R(0, 110, RW, 56);
        var autoNote = new Label
        {
            Text = Str.NoteAutoStart,
            Bounds = R(0, 180, RW, 48)
        };
        _startupPanel.Controls.AddRange([_rbAutoOff, _rbAutoOn, hintOn, _lblAutoStatus, autoNote]);
        Controls.Add(_startupPanel);

        // ---- 上級者向け設定パネル ----
        _advancedPanel.Bounds = R(RX, panelTop, RW, panelH);
        _chkLogEnabled.Bounds = R(0, 0, RW, 24);
        int llw = Loc.IsJapanese ? 80 : 72;
        var lblLevel = new Label { Text = Str.LogLevelLabel, Bounds = R(22, 36, llw, 20) };
        _cmbLogLevel.Bounds = R(22 + llw + 4, 32, 220, 24);
        _cmbLogLevel.Items.AddRange(LogLevelLabels);
        var linkAdvancedLogDir = MakeLink(Str.LinkLogDir, 0, 68, () => OpenFolder(Log.LogDirectory));
        var logNote = new Label { Text = Str.NoteLog, Bounds = R(0, 104, RW, 72) };
        _chkLogEnabled.CheckedChanged += (_, _) => _cmbLogLevel.Enabled = _chkLogEnabled.Checked;
        _advancedPanel.Controls.AddRange([_chkLogEnabled, lblLevel, _cmbLogLevel, linkAdvancedLogDir, logNote]);
        Controls.Add(_advancedPanel);

        // ---- バックアップパネル ----
        int comboW = (int)(RW * 0.42), restoreW = (int)(RW * 0.7);
        _backupPanel.Bounds = R(RX, panelTop, RW, panelH);
        var hdrAuto = new Label { Text = Str.HdrAutoBackup, Font = _boldFont, Bounds = R(0, 0, RW, 20) };
        var lblHours = new Label { Text = Str.LblStableTiming, Bounds = R(0, 32, RW - comboW - SP, 20) };
        _cmbBackupHours.Bounds = R(RW - comboW, 28, comboW, 24);
        var lblKeep = new Label { Text = Str.LblBackupKeep, Bounds = R(0, 60, RW - comboW - SP, 20) };
        _cmbBackupKeep.Bounds = R(RW - comboW, 56, comboW, 24);
        var linkBackupFolder = MakeLink(Str.LinkBackupFolder, 0, 92, OpenBackupFolder);
        var linkBackupNow = MakeLink(Str.LinkBackupNow, 210, 92, BackupNowClicked);
        _lblBackupLatest.Font = _italicFont;
        _lblBackupLatest.Bounds = R(0, 116, RW, 40);
        var separator = new Label { BorderStyle = BorderStyle.Fixed3D, Bounds = R(0, 160, RW, 2) };
        var hdrRestore = new Label { Text = Str.HdrRestore, Font = _boldFont, Bounds = R(0, 168, RW, 20) };
        _cmbRestoreDate.Bounds = R(0, 192, restoreW, 24);
        _cmbRestoreScope.Bounds = R(0, 220, restoreW, 24);
        _cmbRestoreScope.Items.Add(Str.SelectRestoreOption);
        _cmbRestoreScope.Items.AddRange(RestoreScopeLabels);
        _cmbRestoreScope.SelectedIndex = 0;
        _btnRestore.Bounds = R(0, 250, restoreW, 26);
        _cmbRestoreDate.SelectedIndexChanged += (_, _) => UpdateRestoreButton();
        _cmbRestoreScope.SelectedIndexChanged += (_, _) => UpdateRestoreButton();
        _btnRestore.Click += (_, _) => RestoreSelectedBackup();
        var resetSeparator = new Label { BorderStyle = BorderStyle.Fixed3D, Bounds = R(0, 290, RW, 2) };
        _btnReset.Bounds = R(0, 302, restoreW, 26);
        _btnReset.Click += (_, _) => ResetToTemplate();
        _backupPanel.Controls.AddRange([resetSeparator, _btnReset]);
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
        var linkSettingsDir = MakeLink(Str.LinkSettingsDir, 0, 212,
            () => OpenFolder(ConfigStore.SettingsDirectory));
        var linkLogDir = MakeLink(Str.LinkLogDir, 170, 212,
            () => OpenFolder(Log.LogDirectory));
        var linkRepo = MakeLink(Str.AboutDistribution + RepoUrl, 0, 236, () => OpenUrl(RepoUrl));
        var linkReleases = MakeLink(Str.LinkReleases, 0, 258, () => OpenUrl(ReleasesUrl));
        var linkCopy = MakeLink(Str.LinkCopy, 0, 280, CopyAboutInfo);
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
        _advancedPanel.Visible = index == CatAdvanced;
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

    // ================================================================ ログ

    void LoadLogSettings(Settings cur)
    {
        _chkLogEnabled.Checked = cur.LogEnabled;
        _cmbLogLevel.SelectedIndex = Math.Max(0, Array.IndexOf(LogLevelValues, cur.LogLevel));
        _cmbLogLevel.Enabled = cur.LogEnabled;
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
        _btnAddOk.Text = Str.BtnAddToList;
    }

    void StartEdit()
    {
        int i = _itemList.SelectedIndex;
        if (i < 0) return;
        _editingIndex = i;
        _input.Text = CurrentList[i];
        _btnAddOk.Text = Str.BtnUpdate;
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
            MessageBox.Show(this, Str.NameNoFolder,
                            AppTitle, MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }

        var list = CurrentList;
        int dup = list.FindIndex(x => string.Equals(x.Trim(), v, StringComparison.OrdinalIgnoreCase));

        if (_editingIndex >= 0)
        {
            if (dup >= 0 && dup != _editingIndex)
            {
                MessageBox.Show(this, Str.AlreadyInList, AppTitle, MessageBoxButtons.OK, MessageBoxIcon.Information);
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
                true => Str.AutoStatusRegistered,
                false => Str.AutoStatusNotSet,
                _ => Str.AutoStatusUnknown
            };
            if (st.PathMismatch)
                text += Str.AutoStatusMismatch;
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
                Str.UnprotectedLocationWarning(dir),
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
            MessageBox.Show(this, Str.AutoStartChangeFailed(error),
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
            _cmbBackupHours.Items.Add(v == 0 ? Str.HoursEveryCheck : Str.HoursAfter(v));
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
        _cmbRestoreDate.Items.Add(Str.SelectDate);
        foreach (var entry in _backupChoices) _cmbRestoreDate.Items.Add(BackupService.Describe(entry));
        _cmbRestoreDate.SelectedIndex = 0;
        _cmbRestoreScope.SelectedIndex = 0;

        var latest = _backupChoices.FirstOrDefault(b => b.Kind == BackupService.BackupKind.Latest);
        var stable = _backupChoices.FirstOrDefault(b => b.Kind == BackupService.BackupKind.Stable);
        _lblBackupLatest.Text =
            Str.LatestBackup + (latest is not null ? latest.SavedUtc.ToLocalTime().ToString(Str.DateTimeFormat) : Str.None) + "\r\n" +
            Str.LatestStable + (stable is not null
                ? $"#{stable.Seq}({stable.SavedUtc.ToLocalTime().ToString(Str.DateTimeFormat)})"
                : Str.None);
        UpdateRestoreButton();
    }

    void UpdateRestoreButton() =>
        _btnRestore.Enabled = _cmbRestoreDate.SelectedIndex > 0 && _cmbRestoreScope.SelectedIndex > 0;

    void OpenBackupFolder()
    {
        string dir = BackupService.BackupDirectory;
        if (!Directory.Exists(dir))
        {
            MessageBox.Show(this, Str.BackupFolderMissing, AppTitle, MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }
        OpenFolder(dir);
    }

    void BackupNowClicked()
    {
        bool ok = BackupService.BackupNow(out string message);
        RefreshBackupPanel();
        MessageBox.Show(this, message, Str.BackupTitle, MessageBoxButtons.OK,
                        ok ? MessageBoxIcon.Information : MessageBoxIcon.Warning);
    }

    void RestoreSelectedBackup()
    {
        int dateIdx = _cmbRestoreDate.SelectedIndex - 1;
        int scopeIdx = _cmbRestoreScope.SelectedIndex - 1;
        if (dateIdx < 0 || dateIdx >= _backupChoices.Count || scopeIdx < 0) return;
        var entry = _backupChoices[dateIdx];
        var scope = (BackupService.RestoreScope)scopeIdx;

        string confirm = Str.ConfirmRestore(BackupService.Describe(entry), RestoreScopeLabels[scopeIdx]);
        if (MessageBox.Show(this, confirm, Str.RestoreTitle, MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes)
            return;

        if (!BackupService.RestoreFrom(entry, scope, out string error))
        {
            MessageBox.Show(this, Str.RestoreFailed(error), Str.RestoreTitle,
                            MessageBoxButtons.OK, MessageBoxIcon.Error);
            return;
        }

        ReloadFromStore();                       // 復元した内容を、この画面へ反映する
        RenderCategory(_catList.SelectedIndex);
        MessageBox.Show(this, Str.RestoreDone, Str.RestoreTitle,
                        MessageBoxButtons.OK, MessageBoxIcon.Information);
    }

    /// <summary>設定を bbpsettings.json.default の値に戻す(直前の内容は backup フォルダーに残す)。</summary>
    void ResetToTemplate()
    {
        var answer = MessageBox.Show(this, Str.ConfirmReset, Str.ResetTitle,
            MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2);
        if (answer != DialogResult.Yes) return;

        if (!ConfigStore.TryResetToTemplate(out string error))
        {
            MessageBox.Show(this, Str.ResetFailed(error), Str.ResetTitle,
                            MessageBoxButtons.OK, MessageBoxIcon.Error);
            return;
        }

        _store.Reload();
        ReloadFromStore();                       // 戻した内容を、この画面へ反映する
        RenderCategory(_catList.SelectedIndex);
        MessageBox.Show(this, Str.ResetDone, Str.ResetTitle,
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
        LoadLogSettings(cur);
    }

    // ================================================================ 保存

    bool SaveAll()
    {
        try
        {
            _store.SaveUiSettings(_lists[ListNames], _lists[ListPaths], (ColorModeSetting)_cmbColorMode.SelectedIndex,
                                  _backupHoursValues[Math.Max(0, _cmbBackupHours.SelectedIndex)],
                                  _backupKeepValues[Math.Max(0, _cmbBackupKeep.SelectedIndex)],
                                  SelectedDialogMode,
                                  _chkLogEnabled.Checked,
                                  LogLevelValues[Math.Max(0, _cmbLogLevel.SelectedIndex)]);
        }
        catch (Exception ex)
        {
            Log.Write(LogLevel.Error, Str.LogSettingsSaveFailed(ex.Message));
            MessageBox.Show(this, Str.SettingsSaveFailedBox(ex.Message),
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
        if (string.IsNullOrEmpty(v)) return Str.Unknown;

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
        return Str.AboutVersion + GetVersionText() + "\r\n" +
               Str.AboutLicense + "\r\n" +
               Str.AboutPrivilege + (admin ? Str.AboutAdmin : Str.AboutUser) + "\r\n" +
               (copyright.Length > 0 ? copyright + "\r\n" : "") +
               Str.AboutDistribution + RepoUrl + "\r\n\r\n" +
               Str.AboutConfigPath + ConfigStore.FilePath + "\r\n" +
               Str.AboutStorage + (ConfigStore.IsPortable ? Str.AboutPortable : Str.AboutPerUser) + "\r\n" +
               Str.AboutLogPath + Log.LogDirectory;
    }

    void CopyAboutInfo()
    {
        try { Clipboard.SetText(AppTitle + "\r\n" + BuildAboutText()); }
        catch (Exception ex)
        {
            MessageBox.Show(this, Str.CopyFailed(ex.Message), AppTitle,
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
            MessageBox.Show(this, Str.OpenFolderFailed(dir, ex.Message), AppTitle,
                            MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    void OpenUrl(string url)
    {
        try { Process.Start(new ProcessStartInfo { FileName = url, UseShellExecute = true }); }
        catch (Exception ex)
        {
            MessageBox.Show(this, Str.OpenUrlFailed(url, ex.Message), AppTitle,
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
