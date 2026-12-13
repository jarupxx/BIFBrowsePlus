using Microsoft.Win32;
using System.Runtime.InteropServices;

namespace BbpcliHelper;

internal static class Program
{
    [STAThread]
    private static void Main()
    {
        ApplicationConfiguration.Initialize();
        Application.Run(new MainForm());
    }
}

internal sealed class MainForm : Form
{
    // ダイアログの種類 × ビット数で使い分ける: bbpclic32/64(Classic)、bbpclim32/64(Modern)
    // 以前の bbpcli32/64 も「すでに bbpcli 経由」の判定には含める
    private static readonly HashSet<string> BbpcliNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "bbpclic32.exe", "bbpclic64.exe", "bbpclim32.exe", "bbpclim64.exe",
        "bbpcli32.exe", "bbpcli64.exe"
    };
    private const string Suffix = " (bbpcli)";

    private const string DefaultExt = ".png;.jpg;.jpeg;.bmp;.gif;.webp";

    [DllImport("user32.dll")]
    private static extern uint GetDpiForSystem();

    [DllImport("shell32.dll")]
    private static extern void SHChangeNotify(int wEventId, uint uFlags, IntPtr dwItem1, IntPtr dwItem2);

    private readonly double _scale;
    private readonly Label _drop;
    private readonly RadioButton _rbClassic;
    private readonly RadioButton _rbModern;
    private readonly RadioButton _rbRewrite;
    private readonly RadioButton _rbSendTo;
    private readonly RadioButton _rbOpenWith;
    private readonly Label _lblExt;
    private readonly TextBox _txtExt;
    private readonly RadioButton _rbDesktop;
    private readonly CheckBox _chkSuffix;
    private readonly TextBox _log;
    private bool _loading = true;

    private static readonly string SettingsPath =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "BIFBrowsePlus", "Helper.cfg");

    /// <summary>96dpi 基準の座標をシステム DPI 倍にする。</summary>
    private int S(int v) => (int)Math.Round(v * _scale);

    public MainForm()
    {
        uint dpi;
        try { dpi = GetDpiForSystem(); } catch { dpi = 96; }
        _scale = (dpi == 0 ? 96 : dpi) / 96.0;

        AutoScaleMode = AutoScaleMode.None; // 自動スケーリングは使わず、座標を自前で DPI 倍する
        Font = new Font("Meiryo", 9f); // 子コントロールは自動で継承する(pt 指定なのでフォントは DPI に追従)
        Text = "bbpcli ヘルパー";
        // ウィンドウ(タイトルバー・タスクバー)のアイコン。exe のアイコンとは別に、フォームへ明示的に設定する
        using (var iconStream = typeof(MainForm).Assembly.GetManifestResourceStream("BbpcliHelper.ico"))
            if (iconStream is not null) Icon = new Icon(iconStream);
        FormBorderStyle = FormBorderStyle.Sizable;
        StartPosition = FormStartPosition.Manual;

        StartPosition = FormStartPosition.Manual;

        var area = Screen.FromPoint(Cursor.Position).WorkingArea;
        int x = area.Left + (int)(area.Width * 0.65);
        int y = area.Top + (int)(area.Height * 0.40);
        Location = new Point(x, y);

        Location = new Point(x, y);
        ClientSize = new Size(S(360), S(488));
        MinimumSize = new Size(S(300), S(300));
        TopMost = true;
        AllowDrop = true;

        _drop = new Label
        {
            Left = S(8),
            Top = S(8),
            Width = S(344),
            Height = S(110),
            Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right,
            Text = "ここに .lnk または .exe ファイルを\nドラッグ&ドロップ",
            TextAlign = ContentAlignment.MiddleCenter,
            BorderStyle = BorderStyle.FixedSingle
        };

        // ダイアログの種類(Classic / Modern)。設定のグループとは別のグループにして、独立して選べるようにする
        var groupDialog = new GroupBox
        {
            Text = "ダイアログの種類",
            Left = S(8),
            Top = S(126),
            Width = S(344),
            Height = S(74),
            Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right
        };
        _rbClassic = new RadioButton { Text = "Classic（従来のダイアログ）", Left = S(12), Top = S(20), Width = S(320), Height = S(22) };
        _rbModern = new RadioButton { Text = "Modern（新しいダイアログ）", Left = S(12), Top = S(44), Width = S(320), Height = S(22) };
        groupDialog.Controls.AddRange(new Control[] { _rbClassic, _rbModern });

        var groupSettings = new GroupBox
        {
            Text = "設定",
            Left = S(8),
            Top = S(208),
            Width = S(344),
            Height = S(176),
            Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right
        };
        _rbSendTo = new RadioButton { Text = "「送る」に登録する", Left = S(12), Top = S(20), Width = S(320), Height = S(22) };
        _rbOpenWith = new RadioButton { Text = "「プログラムから開く」に登録する", Left = S(12), Top = S(44), Width = S(320), Height = S(22) };
        _lblExt = new Label { Text = "拡張子(; 区切り):", Left = S(32), Top = S(70), Width = S(110), Height = S(22), TextAlign = ContentAlignment.MiddleLeft };
        _txtExt = new TextBox { Left = S(144), Top = S(70), Width = S(186), Height = S(22), Text = DefaultExt, ImeMode = ImeMode.Disable };
        _rbRewrite = new RadioButton { Text = "元のショートカットを書き換える", Left = S(12), Top = S(96), Width = S(320), Height = S(22) };
        _rbDesktop = new RadioButton { Text = "デスクトップにショートカットを作成する", Left = S(12), Top = S(120), Width = S(320), Height = S(22) };
        _chkSuffix = new CheckBox { Text = "ショートカットに (bbpcli) を追加する", Left = S(12), Top = S(148), Width = S(320), Height = S(22) };
        groupSettings.Controls.AddRange(new Control[] { _rbSendTo, _rbOpenWith, _lblExt, _txtExt, _rbRewrite, _rbDesktop, _chkSuffix });

        _log = new TextBox
        {
            Left = S(8),
            Top = S(392),
            Width = S(344),
            Height = S(88),
            Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right,
            Multiline = true,
            ReadOnly = true,
            ScrollBars = ScrollBars.Vertical
        };

        Controls.AddRange(new Control[] { _drop, groupDialog, groupSettings, _log });

        foreach (Control c in new Control[] { this, _drop, groupDialog, groupSettings, _log })
        {
            c.AllowDrop = true;
            c.DragEnter += OnDragEnter;
            c.DragDrop += OnDragDrop;
        }

        LoadSettings();
        UpdateSuffixEnabled();
        _loading = false;

        foreach (var rb in new[] { _rbRewrite, _rbSendTo, _rbOpenWith, _rbDesktop })
            rb.CheckedChanged += (_, _) => { UpdateSuffixEnabled(); SaveSettings(); };
        _rbClassic.CheckedChanged += (_, _) => SaveSettings();   // Modern 側は排他なので Classic の変化だけで足りる
        _chkSuffix.CheckedChanged += (_, _) => SaveSettings();
        _txtExt.TextChanged += (_, _) => SaveSettings();
    }

    // ---- 設定 ----

    // 元のリンクを書き換える場合はファイル名を変えないので、接尾辞の設定は無効にする
    private void UpdateSuffixEnabled()
    {
        _chkSuffix.Enabled = !_rbRewrite.Checked;
        _txtExt.Enabled = _rbOpenWith.Checked;
        _lblExt.Enabled = _rbOpenWith.Checked;
    }

    private void LoadSettings()
    {
        string mode = "desktop", ext = DefaultExt;
        bool suffix = true, modern = false;
        try
        {
            if (File.Exists(SettingsPath))
            {
                var lines = File.ReadAllLines(SettingsPath);
                if (lines.Contains("rewrite")) mode = "rewrite";
                else if (lines.Contains("sendto")) mode = "sendto";
                else if (lines.Contains("openwith")) mode = "openwith";
                suffix = !lines.Contains("nosuffix");
                modern = lines.Contains("modern");
                var e = lines.FirstOrDefault(l => l.StartsWith("ext="));
                if (e is not null) ext = e[4..];
            }
        }
        catch { }
        _rbClassic.Checked = !modern;
        _rbModern.Checked = modern;
        _rbRewrite.Checked = mode == "rewrite";
        _rbSendTo.Checked = mode == "sendto";
        _rbOpenWith.Checked = mode == "openwith";
        _rbDesktop.Checked = mode == "desktop";
        _chkSuffix.Checked = suffix;
        _txtExt.Text = ext;
    }

    private void SaveSettings()
    {
        if (_loading) return;
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(SettingsPath)!);
            File.WriteAllLines(SettingsPath, new[]
            {
                _rbRewrite.Checked ? "rewrite" : _rbSendTo.Checked ? "sendto" : _rbOpenWith.Checked ? "openwith" : "desktop",
                _chkSuffix.Checked ? "suffix" : "nosuffix",
                _rbModern.Checked ? "modern" : "classic",
                "ext=" + _txtExt.Text
            });
        }
        catch (Exception ex) { Log($"× 設定を保存できません: {ex.Message}"); }
    }

    // ---- D&D ----

    private void OnDragEnter(object? sender, DragEventArgs e) =>
        e.Effect = e.Data?.GetDataPresent(DataFormats.FileDrop) == true ? DragDropEffects.Copy : DragDropEffects.None;

    private void OnDragDrop(object? sender, DragEventArgs e)
    {
        if (e.Data?.GetData(DataFormats.FileDrop) is not string[] files) return;
        foreach (var f in files)
        {
            try { Log(Process(f)); }
            catch (Exception ex) { Log($"× {Path.GetFileName(f)}: {ex.Message}"); }
        }
    }

    // ---- 本体 ----

    private string Process(string file)
    {
        string ext = Path.GetExtension(file).ToLowerInvariant();
        string target, args, workDir, icon, name;
        int style = 1;
        bool isLnk = ext == ".lnk";

        if (isLnk)
        {
            (target, args, workDir, icon, style) = ReadShortcut(file);
            name = Path.GetFileNameWithoutExtension(file);

            if (BbpcliNames.Contains(Path.GetFileName(target)))
                throw new InvalidOperationException("すでに bbpcli 経由のショートカットです");
        }
        else if (ext == ".exe")
        {
            if (_rbRewrite.Checked)
            {
                MessageBox.Show(this, "ショートカットではありません。\r\n.exe は「元のショートカットを書き換える」の対象外です。",
                    Text, MessageBoxButtons.OK, MessageBoxIcon.Warning);
                throw new InvalidOperationException("ショートカットではありません");
            }

            target = file;
            args = "";
            workDir = Path.GetDirectoryName(file) ?? "";
            icon = file + ",0";
            name = Path.GetFileNameWithoutExtension(file);
        }
        else
        {
            throw new InvalidOperationException(".lnk か .exe を指定してください");
        }

        if (!File.Exists(target)) throw new FileNotFoundException($"リンク先が見つかりません: {target}");
        if (!target.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException($"リンク先が実行ファイルではありません: {target}");

        var arch = PeInfo.Detect(target);
        string bbpcli = arch switch
        {
            PeArch.X86 => ResolveBbpcli(BbpcliFileName(false)),
            PeArch.X64 or PeArch.AnyCpu => ResolveBbpcli(BbpcliFileName(true)),
            PeArch.Arm64 => throw new InvalidOperationException("ARM64 は未対応です"),
            _ => throw new InvalidOperationException("32/64ビットを判定できませんでした")
        };

        // bbpclic32.exe / bbpclim64.exe など アプリパス 引数
        string cmdArgs = string.IsNullOrWhiteSpace(args) ? $"\"{target}\"" : $"\"{target}\" {args}";
        string desc = $"bbpcli 経由で起動: {target}";
        string linkName = name + (_chkSuffix.Checked ? Suffix : "");
        string result;

        if (isLnk && _rbRewrite.Checked)
        {
            SaveShortcut(file, bbpcli, cmdArgs, workDir, icon, style, desc);
            result = "元のリンクを書き換え";
        }
        else if (_rbSendTo.Checked)
        {
            // 「送る」はショートカットの引数の末尾に、送られたファイルのパスを付けて起動する。
            // 同名は再登録とみなして上書きする。
            string sendTo = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.SendTo), linkName + ".lnk");
            SaveShortcut(sendTo, bbpcli, cmdArgs, workDir, icon, 1, desc);
            result = $"「送る」に {Path.GetFileName(sendTo)} を登録";
        }
        else if (_rbOpenWith.Checked)
        {
            // 「プログラムから開く」はコマンド末尾の "%1" に、選ばれたファイルのパスが入る
            var exts = ParseExtensions(_txtExt.Text);
            RegisterOpenWith(name, linkName, bbpcli, cmdArgs, icon, exts);
            result = $"「プログラムから開く」に登録 ({string.Join(' ', exts)})";
        }
        else
        {
            string desktop = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
            string lnkPath = UniquePath(Path.Combine(desktop, linkName + ".lnk"));
            SaveShortcut(lnkPath, bbpcli, cmdArgs, workDir, icon, style, desc);
            result = $"デスクトップに {Path.GetFileName(lnkPath)}";
        }

        return $"○ {name}: {PeInfo.Describe(arch)} → {result}";
    }

    private static List<string> ParseExtensions(string text)
    {
        var invalid = Path.GetInvalidFileNameChars();
        var list = new List<string>();
        foreach (var raw in text.Split(new[] { ';', ',', ' ', '\t', '、' }, StringSplitOptions.RemoveEmptyEntries))
        {
            string e = raw.Trim();
            if (!e.StartsWith('.')) e = "." + e;
            if (e.Length < 2 || e.IndexOfAny(invalid) >= 0) throw new InvalidOperationException($"拡張子が不正です: {raw}");
            if (!list.Contains(e, StringComparer.OrdinalIgnoreCase)) list.Add(e.ToLowerInvariant());
        }
        if (list.Count == 0) throw new InvalidOperationException("拡張子を入力してください");
        return list;
    }

    /// <summary>HKCU に ProgID を作り、各拡張子の OpenWithProgids に登録する(管理者権限不要)。</summary>
    private static void RegisterOpenWith(string name, string display, string bbpcli, string cmdArgs, string icon, List<string> exts)
    {
        string safe = new string(name.Select(c => char.IsLetterOrDigit(c) || c == '-' || c == '_' ? c : '_').ToArray());
        string progId = "BbpcliApp." + safe;
        string root = @"Software\Classes\" + progId;

        using (var k = Registry.CurrentUser.CreateSubKey(root)) k.SetValue("", display);
        using (var k = Registry.CurrentUser.CreateSubKey(root + @"\DefaultIcon")) k.SetValue("", icon);
        using (var k = Registry.CurrentUser.CreateSubKey(root + @"\shell\open"))
        {
            k.SetValue("FriendlyAppName", display);
            k.SetValue("Icon", icon); // 「プログラムから開く」のアイコンに使われるかは未確認(実機で試す)
        }
        using (var k = Registry.CurrentUser.CreateSubKey(root + @"\shell\open\command"))
            k.SetValue("", $"\"{bbpcli}\" {cmdArgs} \"%1\"");

        foreach (var ext in exts)
        {
            using var k = Registry.CurrentUser.CreateSubKey($@"Software\Classes\{ext}\OpenWithProgids");
            k.SetValue(progId, "", RegistryValueKind.String);
        }

        SHChangeNotify(0x08000000 /* SHCNE_ASSOCCHANGED */, 0, IntPtr.Zero, IntPtr.Zero);
    }

    /// <summary>ダイアログの種類とビット数から、使う bbpcli を決める(bbpclic32 / bbpclic64 / bbpclim32 / bbpclim64)。</summary>
    private string BbpcliFileName(bool x64) =>
        (_rbModern.Checked ? "bbpclim" : "bbpclic") + (x64 ? "64" : "32") + ".exe";

    private static string ResolveBbpcli(string name)
    {
        string p = Path.Combine(AppContext.BaseDirectory, name);
        if (!File.Exists(p)) throw new FileNotFoundException($"{name} がヘルパーと同じフォルダーにありません");
        return p;
    }

    private static (string target, string args, string workDir, string icon, int style) ReadShortcut(string lnkFile)
    {
        var t = Type.GetTypeFromProgID("WScript.Shell") ?? throw new InvalidOperationException("WScript.Shell が使えません");
        dynamic sh = Activator.CreateInstance(t)!;
        dynamic lnk = null!;
        try
        {
            lnk = sh.CreateShortcut(lnkFile);
            string target = Environment.ExpandEnvironmentVariables((string)lnk.TargetPath ?? "");
            string args = (string)lnk.Arguments ?? "";
            string wd = Environment.ExpandEnvironmentVariables((string)lnk.WorkingDirectory ?? "");
            string icon = (string)lnk.IconLocation ?? "";
            int style = (int)lnk.WindowStyle;

            if (string.IsNullOrEmpty(target))
                throw new InvalidOperationException("リンク先を取得できません(ストアアプリや特殊フォルダーは非対応)");

            // IconLocation が空・",N" 形式なら元のリンク先のアイコンを使う
            if (string.IsNullOrWhiteSpace(icon)) icon = target + ",0";
            else if (icon.StartsWith(",")) icon = target + icon;
            if (string.IsNullOrEmpty(wd)) wd = Path.GetDirectoryName(target) ?? "";
            return (target, args, wd, icon, style);
        }
        finally
        {
            if (lnk is not null) Marshal.FinalReleaseComObject(lnk);
            Marshal.FinalReleaseComObject(sh);
        }
    }

    /// <summary>新規作成・既存 .lnk の上書きの両方に使う。</summary>
    private static void SaveShortcut(string path, string exe, string args, string workDir, string icon, int style, string desc)
    {
        var t = Type.GetTypeFromProgID("WScript.Shell") ?? throw new InvalidOperationException("WScript.Shell が使えません");
        dynamic sh = Activator.CreateInstance(t)!;
        dynamic lnk = null!;
        try
        {
            lnk = sh.CreateShortcut(path);
            lnk.TargetPath = exe;
            lnk.Arguments = args;
            lnk.WorkingDirectory = workDir;
            lnk.IconLocation = icon;
            lnk.WindowStyle = style;
            lnk.Description = desc;
            lnk.Save();
        }
        finally
        {
            if (lnk is not null) Marshal.FinalReleaseComObject(lnk);
            Marshal.FinalReleaseComObject(sh);
        }
    }

    private static string UniquePath(string path)
    {
        if (!File.Exists(path)) return path;
        string dir = Path.GetDirectoryName(path)!;
        string stem = Path.GetFileNameWithoutExtension(path);
        for (int i = 2; ; i++)
        {
            string p = Path.Combine(dir, $"{stem} ({i}).lnk");
            if (!File.Exists(p)) return p;
        }
    }

    private void Log(string line) => _log.AppendText(line + "\r\n");
}
