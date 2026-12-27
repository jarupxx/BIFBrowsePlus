using Microsoft.Win32;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
[assembly: DefaultDllImportSearchPaths(
    DllImportSearchPath.System32)]

namespace BIFBrowsePlusCommandBuilder;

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
    // 以前の bbpcli32/64(種類の文字なし)も「すでに bbpcli 経由」の判定には含める
    private static readonly Regex BbpcliNameRe =
        new(@"^bbpcli(?<kind>[cm]?)(?<bits>32|64)\.exe$", RegexOptions.IgnoreCase | RegexOptions.Compiled);

    // 「プログラムから開く」に作る ProgID の接頭辞(HKCU\Software\Classes\BbpcliApp.<名前>)
    private const string ProgIdPrefix = "BbpcliApp.";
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
        Font = new Font(Loc.IsJapanese ? "Meiryo" : "Segoe UI", 9f); // 子コントロールは自動で継承する(pt 指定なのでフォントは DPI に追従)
        Text = Str.Title;
        // ウィンドウ(タイトルバー・タスクバー)のアイコン。exe のアイコンとは別に、フォームへ明示的に設定する
        using (var iconStream = typeof(MainForm).Assembly.GetManifestResourceStream("BIFBrowsePlusCommandBuilder.ico"))
            if (iconStream is not null) Icon = new Icon(iconStream);
        FormBorderStyle = FormBorderStyle.Sizable;
        StartPosition = FormStartPosition.Manual;

        var area = Screen.FromPoint(Cursor.Position).WorkingArea;
        int x = area.Left + (int)(area.Width * 0.65 / _scale);
        int y = area.Top + (int)(area.Height * 0.34 / _scale);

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
            Text = Str.DropHint,
            TextAlign = ContentAlignment.MiddleCenter,
            BorderStyle = BorderStyle.FixedSingle
        };

        // ダイアログの種類(Classic / Modern)。設定のグループとは別のグループにして、独立して選べるようにする
        var groupDialog = new GroupBox
        {
            Text = Str.GroupDialog,
            Left = S(8),
            Top = S(126),
            Width = S(344),
            Height = S(74),
            Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right
        };
        _rbClassic = new RadioButton { Text = Str.RbClassic, Left = S(12), Top = S(20), Width = S(320), Height = S(22) };
        _rbModern = new RadioButton { Text = Str.RbModern, Left = S(12), Top = S(44), Width = S(320), Height = S(22) };
        groupDialog.Controls.AddRange(new Control[] { _rbClassic, _rbModern });

        var groupSettings = new GroupBox
        {
            Text = Str.GroupSettings,
            Left = S(8),
            Top = S(208),
            Width = S(344),
            Height = S(176),
            Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right
        };
        _rbSendTo = new RadioButton { Text = Str.RbSendTo, Left = S(12), Top = S(20), Width = S(320), Height = S(22) };
        _rbOpenWith = new RadioButton { Text = Str.RbOpenWith, Left = S(12), Top = S(44), Width = S(320), Height = S(22) };
        int extLabelW = Loc.IsJapanese ? 110 : 144;   // 英語は文字が長いので、ラベルを広げて入力欄を狭める
        _lblExt = new Label { Text = Str.LblExt, Left = S(32), Top = S(70), Width = S(extLabelW), Height = S(22), TextAlign = ContentAlignment.MiddleLeft };
        _txtExt = new TextBox { Left = S(32 + extLabelW + 2), Top = S(70), Width = S(330 - (32 + extLabelW + 2)), Height = S(22), Text = DefaultExt, ImeMode = ImeMode.Disable };
        _rbRewrite = new RadioButton { Text = Str.RbRewrite, Left = S(12), Top = S(96), Width = S(320), Height = S(22) };
        _rbDesktop = new RadioButton { Text = Str.RbDesktop, Left = S(12), Top = S(120), Width = S(320), Height = S(22) };
        _chkSuffix = new CheckBox { Text = Str.ChkSuffix, Left = S(12), Top = S(148), Width = S(320), Height = S(22) };
        groupSettings.Controls.AddRange(new Control[] { _rbSendTo, _rbOpenWith, _lblExt, _txtExt, _rbRewrite, _rbDesktop, _chkSuffix });

        // 設定の枠内で右クリック → 「登録の解除…」。枠と、その中のコントロールに同じメニューを付ける
        // (テキストボックスは、切り取り・コピーなどの標準メニューを残す)
        var settingsMenu = new ContextMenuStrip();
        settingsMenu.Items.Add(Str.MenuRemoveRegistrations).Click += (_, _) => DeleteRegistrations();
        groupSettings.ContextMenuStrip = settingsMenu;
        foreach (Control c in groupSettings.Controls)
            if (c is not TextBox) c.ContextMenuStrip = settingsMenu;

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
        catch (Exception ex) { Log(Str.SaveSettingsFailed(ex.Message)); }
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

            var launcher = BbpcliNameRe.Match(Path.GetFileName(target));
            if (launcher.Success)
            {
                // 元のショートカットを書き換える場合は、ランチャーだけを選んだ種類のものに切り替える
                if (_rbRewrite.Checked) return SwitchLauncher(file, name, target, launcher);
                throw new InvalidOperationException(
                    Str.AlreadyViaBbpcli);
            }
        }
        else if (ext == ".exe")
        {
            if (_rbRewrite.Checked)
            {
                MessageBox.Show(this, Str.NotShortcutMessage,
                    Text, MessageBoxButtons.OK, MessageBoxIcon.Warning);
                throw new InvalidOperationException(Str.NotShortcut);
            }

            target = file;
            args = "";
            workDir = Path.GetDirectoryName(file) ?? "";
            icon = file + ",0";
            name = Path.GetFileNameWithoutExtension(file);
        }
        else
        {
            throw new InvalidOperationException(Str.SpecifyLnkOrExe);
        }

        if (!File.Exists(target)) throw new FileNotFoundException(Str.TargetNotFound(target));
        if (!target.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException(Str.TargetNotExe(target));

        var arch = PeInfo.Detect(target);
        string bbpcli = arch switch
        {
            PeArch.X86 => ResolveBbpcli(BbpcliFileName(false)),
            PeArch.X64 or PeArch.AnyCpu => ResolveBbpcli(BbpcliFileName(true)),
            PeArch.Arm64 => throw new InvalidOperationException(Str.Arm64Unsupported),
            _ => throw new InvalidOperationException(Str.BitnessUnknown)
        };

        // bbpclic32.exe / bbpclim64.exe など アプリパス 引数
        string cmdArgs = string.IsNullOrWhiteSpace(args) ? $"\"{target}\"" : $"\"{target}\" {args}";
        string desc = Str.LaunchDesc(target);
        string linkName = name + (_chkSuffix.Checked ? Suffix : "");
        string result;

        if (isLnk && _rbRewrite.Checked)
        {
            SaveShortcut(file, bbpcli, cmdArgs, workDir, icon, style, desc);
            result = Str.ResultRewrote;
        }
        else if (_rbSendTo.Checked)
        {
            // 「送る」はショートカットの引数の末尾に、送られたファイルのパスを付けて起動する。
            // 同名は再登録とみなして上書きする。
            string sendTo = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.SendTo), linkName + ".lnk");
            SaveShortcut(sendTo, bbpcli, cmdArgs, workDir, icon, 1, desc);
            result = Str.ResultSendTo(Path.GetFileName(sendTo));
        }
        else if (_rbOpenWith.Checked)
        {
            // 「プログラムから開く」はコマンド末尾の "%1" に、選ばれたファイルのパスが入る
            var exts = ParseExtensions(_txtExt.Text);
            RegisterOpenWith(name, linkName, bbpcli, cmdArgs, icon, exts);
            result = Str.ResultOpenWith(string.Join(' ', exts));
        }
        else
        {
            string desktop = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
            string lnkPath = UniquePath(Path.Combine(desktop, linkName + ".lnk"));
            SaveShortcut(lnkPath, bbpcli, cmdArgs, workDir, icon, style, desc);
            result = Str.ResultDesktop(Path.GetFileName(lnkPath));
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
            if (e.Length < 2 || e.IndexOfAny(invalid) >= 0) throw new InvalidOperationException(Str.InvalidExtension(raw));
            if (!list.Contains(e, StringComparer.OrdinalIgnoreCase)) list.Add(e.ToLowerInvariant());
        }
        if (list.Count == 0) throw new InvalidOperationException(Str.EnterExtension);
        return list;
    }

    /// <summary>HKCU に ProgID を作り、各拡張子の OpenWithProgids に登録する(管理者権限不要)。</summary>
    private static void RegisterOpenWith(string name, string display, string bbpcli, string cmdArgs, string icon, List<string> exts)
    {
        string safe = new string(name.Select(c => char.IsLetterOrDigit(c) || c == '-' || c == '_' ? c : '_').ToArray());
        string progId = ProgIdPrefix + safe;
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
        if (!File.Exists(p)) throw new FileNotFoundException(Str.BuilderMissing(name));
        return p;
    }

    private static (string target, string args, string workDir, string icon, int style) ReadShortcut(string lnkFile)
    {
        var t = Type.GetTypeFromProgID("WScript.Shell") ?? throw new InvalidOperationException(Str.WScriptUnavailable);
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
                throw new InvalidOperationException(Str.ShortcutTargetUnavailable);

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
        var t = Type.GetTypeFromProgID("WScript.Shell") ?? throw new InvalidOperationException(Str.WScriptUnavailable);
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

    /// <summary>すでに bbpcli 経由のショートカットの、ランチャー(bbpclic / bbpclim)だけを、選んだ種類のものに差し替える。
    /// 引数・作業フォルダー・アイコンなどは変えない。以前の名前(bbpcli32/64)は Classic として扱う。</summary>
    private string SwitchLauncher(string lnkFile, string name, string currentExe, Match m)
    {
        string bits = m.Groups["bits"].Value;
        string oldKind = m.Groups["kind"].Value.ToLowerInvariant() switch
        {
            "m" => "Modern",
            "c" => "Classic",
            _ => Str.ClassicOldName
        };
        string newKind = _rbModern.Checked ? "Modern" : "Classic";
        string newName = (_rbModern.Checked ? "bbpclim" : "bbpclic") + bits + ".exe";

        if (string.Equals(Path.GetFileName(currentExe), newName, StringComparison.OrdinalIgnoreCase))
            return Str.AlreadyKind(name, newKind);

        // 元のランチャーと同じフォルダーを優先し、無ければ BIFBrowsePlus Command Builder と同じフォルダーから探す
        string candidate = Path.Combine(Path.GetDirectoryName(currentExe) ?? "", newName);
        string newExe = File.Exists(candidate) ? candidate : ResolveBbpcli(newName);

        SetShortcutTarget(lnkFile, newExe);
        return Str.Switched(name, oldKind, newKind, newName);
    }

    /// <summary>既存の .lnk のリンク先だけを変える(引数・作業フォルダー・アイコンはそのまま)。</summary>
    private static void SetShortcutTarget(string path, string exe)
    {
        var t = Type.GetTypeFromProgID("WScript.Shell") ?? throw new InvalidOperationException(Str.WScriptUnavailable);
        dynamic sh = Activator.CreateInstance(t)!;
        dynamic lnk = null!;
        try
        {
            lnk = sh.CreateShortcut(path);
            lnk.TargetPath = exe;
            lnk.Save();
        }
        finally
        {
            if (lnk is not null) Marshal.FinalReleaseComObject(lnk);
            Marshal.FinalReleaseComObject(sh);
        }
    }

    // ---- 登録の解除 ----

    /// <summary>「送る」と「プログラムから開く」に登録したものを一覧にし、選んだものを解除する。</summary>
    private void DeleteRegistrations()
    {
        List<Registration> items;
        try { items = FindRegistrations(); }
        catch (Exception ex) { Log(Str.CheckRegistrationsFailed(ex.Message)); return; }

        if (items.Count == 0)
        {
            Log(Str.NoRegistrations);
            return;
        }

        using var dlg = new RegistrationsDialog(items, S, Font);
        if (dlg.ShowDialog(this) != DialogResult.OK) return;

        bool openWithRemoved = false;
        foreach (var r in dlg.Selected.ToList())
        {
            try
            {
                RemoveRegistration(r);
                openWithRemoved |= !r.IsSendTo;
                Log(Str.Removed(r.Display));
            }
            catch (Exception ex) { Log($"× {r.Display}: {ex.Message}"); }
        }
        if (openWithRemoved)
            SHChangeNotify(0x08000000 /* SHCNE_ASSOCCHANGED */, 0, IntPtr.Zero, IntPtr.Zero);
    }

    private static List<Registration> FindRegistrations()
    {
        var list = new List<Registration>();

        // 「プログラムから開く」: HKCU\Software\Classes\BbpcliApp.<名前> と、各拡張子の OpenWithProgids の値
        using (var classes = Registry.CurrentUser.OpenSubKey(@"Software\Classes"))
        {
            if (classes is not null)
            {
                var names = classes.GetSubKeyNames();
                foreach (var progId in names.Where(n => n.StartsWith(ProgIdPrefix, StringComparison.OrdinalIgnoreCase)))
                {
                    string title;
                    using (var k = classes.OpenSubKey(progId)) title = k?.GetValue("") as string ?? progId;
                    var exts = names.Where(n => n.StartsWith('.') && HasOpenWithProgId(classes, n, progId)).ToList();
                    list.Add(new Registration
                    {
                        IsSendTo = false,
                        Key = progId,
                        Display = $"{Str.OpenWithName} {title}  [{string.Join(' ', exts)}]"
                    });
                }
            }
        }

        // 「送る」: SendTo フォルダーの .lnk のうち、リンク先が bbpcli のもの
        string sendTo = Environment.GetFolderPath(Environment.SpecialFolder.SendTo);
        if (Directory.Exists(sendTo))
        {
            foreach (var f in Directory.EnumerateFiles(sendTo, "*.lnk"))
            {
                try
                {
                    var (target, _, _, _, _) = ReadShortcut(f);
                    if (BbpcliNameRe.IsMatch(Path.GetFileName(target)))
                        list.Add(new Registration
                        {
                            IsSendTo = true,
                            Key = f,
                            Display = $"{Str.SendToName} {Path.GetFileNameWithoutExtension(f)}"
                        });
                }
                catch { }     // 読めないショートカットは対象外
            }
        }
        return list;
    }

    private static bool HasOpenWithProgId(RegistryKey classes, string ext, string progId)
    {
        using var k = classes.OpenSubKey(ext + @"\OpenWithProgids");
        return k is not null && k.GetValueNames().Contains(progId, StringComparer.OrdinalIgnoreCase);
    }

    private static void RemoveRegistration(Registration r)
    {
        if (r.IsSendTo) File.Delete(r.Key);
        else RemoveOpenWith(r.Key);
    }

    /// <summary>各拡張子の OpenWithProgids から値を消し、ProgID のキーを消す。</summary>
    private static void RemoveOpenWith(string progId)
    {
        using (var classes = Registry.CurrentUser.OpenSubKey(@"Software\Classes", writable: true))
        {
            if (classes is not null)
            {
                foreach (var ext in classes.GetSubKeyNames().Where(n => n.StartsWith('.')))
                {
                    using var k = classes.OpenSubKey(ext + @"\OpenWithProgids", writable: true);
                    k?.DeleteValue(progId, throwOnMissingValue: false);
                }
                classes.DeleteSubKeyTree(progId, throwOnMissingSubKey: false);
            }
        }

        // 利用者が一覧から選んだときに、エクスプローラーが記録する値(あれば)も消す
        try
        {
            using var fileExts = Registry.CurrentUser.OpenSubKey(
                @"Software\Microsoft\Windows\CurrentVersion\Explorer\FileExts", writable: true);
            if (fileExts is null) return;
            foreach (var ext in fileExts.GetSubKeyNames())
            {
                using var k = fileExts.OpenSubKey(ext + @"\OpenWithProgids", writable: true);
                k?.DeleteValue(progId, throwOnMissingValue: false);
            }
        }
        catch { }     // こちらは補助。消せなくても全体は失敗にしない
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

/// <summary>解除の候補になる登録(「送る」のショートカット、または「プログラムから開く」の ProgID)。</summary>
internal sealed class Registration
{
    public required bool IsSendTo { get; init; }
    /// <summary>「送る」はショートカットのパス、「プログラムから開く」は ProgID。</summary>
    public required string Key { get; init; }
    public required string Display { get; init; }
    public override string ToString() => Display;
}

/// <summary>登録の一覧を出し、解除するものにチェックを付けてもらうダイアログ。</summary>
internal sealed class RegistrationsDialog : Form
{
    private readonly CheckedListBox _list;
    private readonly Button _btnDelete;
    private readonly int _gap;

    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    public IEnumerable<Registration> Selected => _list.CheckedItems.Cast<Registration>();

    public RegistrationsDialog(IReadOnlyList<Registration> items, Func<int, int> S, Font font)
    {
        AutoScaleMode = AutoScaleMode.None;
        Font = font;
        Text = Str.DialogTitle;
        FormBorderStyle = FormBorderStyle.Sizable;
        MinimizeBox = false;
        MaximizeBox = false;
        ShowInTaskbar = false;
        // メイン画面は TopMost なので、こちらも TopMost にして裏に回らないようにする。
        // 位置は OnLoad で、メイン画面の左側に決める。
        TopMost = true;
        StartPosition = FormStartPosition.Manual;
        _gap = S(8);
        ClientSize = new Size(S(440), S(260));
        MinimumSize = new Size(S(360), S(200));

        var label = new Label
        {
            Text = Str.DialogLabel,
            Dock = DockStyle.Top,
            Height = S(28),
            TextAlign = ContentAlignment.MiddleLeft,
            Padding = new Padding(S(8), 0, 0, 0)
        };
        _list = new CheckedListBox { Dock = DockStyle.Fill, CheckOnClick = true, HorizontalScrollbar = true, IntegralHeight = false };
        foreach (var r in items) _list.Items.Add(r);

        var close = new Button { Text = Str.BtnCancel, Width = S(90), Height = S(30), DialogResult = DialogResult.Cancel };
        _btnDelete = new Button { Text = Str.BtnRemove, Width = S(90), Height = S(30), Enabled = false };
        var all = new Button { Text = Str.BtnSelectAll, Width = S(100), Height = S(30) };
        var panel = new FlowLayoutPanel
        {
            Dock = DockStyle.Bottom,
            Height = S(44),
            FlowDirection = FlowDirection.RightToLeft,    // 先に入れたものが右端
            Padding = new Padding(S(8), S(6), S(8), S(6))
        };
        panel.Controls.AddRange(new Control[] { close, _btnDelete, all });

        // Dock の順序: Fill を先に、Bottom・Top を後に追加する
        Controls.Add(_list);
        Controls.Add(panel);
        Controls.Add(label);
        CancelButton = close;

        _list.ItemCheck += (_, e) =>
        {
            int n = _list.CheckedItems.Count;
            if (e.NewValue == CheckState.Checked && e.CurrentValue != CheckState.Checked) n++;
            else if (e.NewValue != CheckState.Checked && e.CurrentValue == CheckState.Checked) n--;
            _btnDelete.Enabled = n > 0;
        };
        all.Click += (_, _) =>
        {
            for (int i = 0; i < _list.Items.Count; i++) _list.SetItemChecked(i, true);
        };
        _btnDelete.Click += (_, _) =>
        {
            int n = _list.CheckedItems.Count;
            if (MessageBox.Show(this, Str.ConfirmRemove(n), Text,
                    MessageBoxButtons.YesNo, MessageBoxIcon.Question) == DialogResult.Yes)
                DialogResult = DialogResult.OK;
        };
    }

    /// <summary>メイン画面の左側(上端をそろえる)に置く。左に収まらなければ右側、どちらも無理なら画面の左端。</summary>
    protected override void OnLoad(EventArgs e)
    {
        base.OnLoad(e);
        if (Owner is null) return;

        var area = Screen.FromControl(Owner).WorkingArea;
        int x = Owner.Left - Width - _gap;
        if (x < area.Left)
        {
            int right = Owner.Right + _gap;
            x = right + Width <= area.Right ? right : area.Left;
        }
        int y = Math.Max(area.Top, Math.Min(Owner.Top, area.Bottom - Height));
        Location = new Point(x, y);
    }
}
