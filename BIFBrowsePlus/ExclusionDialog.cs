namespace BIFBrowsePlus;

/// <summary>直前のアプリを ExcludeNames(アプリ名)または ExcludePaths(パス)へ登録するダイアログ。
/// 「登録」を押すと bbpsettings.json へ保存する。</summary>
internal sealed class ExclusionDialog : Form
{
    readonly SettingsStore _store;
    readonly RadioButton _rbName = new() { Text = "アプリ名", Checked = true, AutoSize = true, Anchor = AnchorStyles.Left };
    readonly RadioButton _rbPath = new() { Text = "パス", AutoSize = true, Anchor = AnchorStyles.Left };
    readonly TextBox _name = new() { Dock = DockStyle.Fill };
    readonly TextBox _path = new() { Dock = DockStyle.Fill };

    /// <summary>登録した値(表示用)。</summary>
    public string Registered { get; private set; } = "";
    /// <summary>true: 新規に追加 / false: すでに登録済みだった。</summary>
    public bool Added { get; private set; }

    public ExclusionDialog(ActiveWindowInfo target, SettingsStore store)
    {
        _store = store;

        Text = "除外に登録";
        AutoScaleMode = AutoScaleMode.None;           // 座標は S() で DPI 倍する(96dpi 基準)
        float scale = DeviceDpi / 96f;
        int S(int v) => (int)Math.Round(v * scale);
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        MinimizeBox = false;
        ShowInTaskbar = false;
        TopMost = true;
        StartPosition = FormStartPosition.CenterScreen;
        ClientSize = new Size(S(560), S(236));

        var title = new TextBox { Dock = DockStyle.Fill, ReadOnly = true, Text = target.Title };
        _name.Text = target.ExeName;
        _path.Text = target.ExePath;
        // 入力欄を触ったら対応するラジオボタンを選択する
        _name.Enter += (_, _) => _rbName.Checked = true;
        _path.Enter += (_, _) => _rbPath.Checked = true;

        var hint = new Label
        {
            Dock = DockStyle.Fill,
            Text = "パスは * ? と環境変数が使えます。ワイルドカードなしのフォルダーは配下すべてが対象です。\n" +
                   "反映は、これから起動するプロセスからです(注入済みのフックは残ります)。",
            ForeColor = Color.Gray
        };

        var ok = new Button { Text = "登録(&R)", Size = new Size(S(110), S(32)) };
        var cancel = new Button { Text = "キャンセル(&C)", Size = new Size(S(110), S(32)), DialogResult = DialogResult.Cancel };
        ok.Click += (_, _) => Register();
        AcceptButton = ok;
        CancelButton = cancel;

        var buttons = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill,
            FlowDirection = FlowDirection.RightToLeft
        };
        buttons.Controls.Add(cancel);
        buttons.Controls.Add(ok);

        var grid = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            Padding = new Padding(S(16), S(12), S(16), S(8)),
            ColumnCount = 2,
            RowCount = 5
        };
        grid.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, S(110)));
        grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        grid.RowStyles.Add(new RowStyle(SizeType.Absolute, S(34)));
        grid.RowStyles.Add(new RowStyle(SizeType.Absolute, S(34)));
        grid.RowStyles.Add(new RowStyle(SizeType.Absolute, S(34)));
        grid.RowStyles.Add(new RowStyle(SizeType.Absolute, S(52)));
        grid.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

        grid.Controls.Add(new Label { Text = "タイトル(参考):", AutoSize = true, Anchor = AnchorStyles.Left }, 0, 0);
        grid.Controls.Add(title, 1, 0);
        grid.Controls.Add(_rbName, 0, 1);
        grid.Controls.Add(_name, 1, 1);
        grid.Controls.Add(_rbPath, 0, 2);
        grid.Controls.Add(_path, 1, 2);
        grid.Controls.Add(hint, 0, 3);
        grid.SetColumnSpan(hint, 2);
        grid.Controls.Add(buttons, 0, 4);
        grid.SetColumnSpan(buttons, 2);

        Controls.Add(grid);
    }

    void Register()
    {
        var kind = _rbName.Checked ? ExclusionKind.Name : ExclusionKind.Path;
        string value = (kind == ExclusionKind.Name ? _name.Text : _path.Text).Trim();

        if (value.Length == 0)
        {
            MessageBox.Show(this, "登録する値が空です。", Text, MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }
        if (kind == ExclusionKind.Name && (value.Contains('\\') || value.Contains('/')))
        {
            MessageBox.Show(this, "アプリ名にはファイル名だけを指定してください。フォルダーを含める場合は「パス」を選んでください。",
                            Text, MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }

        try
        {
            Added = _store.AddExclusion(kind, value);
            Registered = value;
            Log.Write(LogLevel.Info, Added
                ? $"除外に登録: {kind} = {value}"
                : $"除外は登録済み: {kind} = {value}");
            DialogResult = DialogResult.OK;
        }
        catch (Exception ex)
        {
            Log.Write(LogLevel.Error, $"除外の登録に失敗: {ex.Message}");
            MessageBox.Show(this, "bbpsettings.json に保存できませんでした。\n" + ex.Message,
                            Text, MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }
}
