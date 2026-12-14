namespace BIFBrowsePlus;

/// <summary>配色(ライト/ダーク)。WinForms 標準のカラーモード(.NET 9 以降)を使う。
/// フォームのタイトルバーと標準コントロールは自動でダークになる。
/// トレイメニュー(ToolStrip)だけは、ダーク用のレンダラーを自分で当てる。</summary>
internal static class Theme
{
    /// <summary>UI のフォント。変えるときはここだけ直す。</summary>
    const string UiFontName = "Meiryo";
    const float UiFontSize = 9f;

    /// <summary>UI のフォントを作る。日本語環境で Meiryo があれば Meiryo、それ以外は Windows 標準のメッセージフォントにする。</summary>
    public static Font CreateUiFont()
    {
        bool installed = Loc.IsJapanese && FontFamily.Families.Any(f => f.Name.Equals(UiFontName, StringComparison.OrdinalIgnoreCase));
        return installed ? new Font(UiFontName, UiFontSize) : (Font)SystemFonts.MessageBoxFont!.Clone();
    }

    /// <summary>実際にダークで表示されているか(「システム」の結果を含む)。</summary>
    public static bool IsDark { get; private set; }

    /// <summary>最初のウィンドウ(トレイメニューなど)を作る前に1回だけ呼ぶ。</summary>
    public static void Apply(ColorModeSetting mode)
    {
        try
        {
            Application.SetColorMode(mode switch
            {
                ColorModeSetting.Light => SystemColorMode.Classic,
                ColorModeSetting.Dark => SystemColorMode.Dark,
                _ => SystemColorMode.System
            });
            IsDark = Application.IsDarkModeEnabled;
        }
        catch (Exception ex)
        {
            Log.Write(LogLevel.Error, Str.LogColorApplyFailed(ex.Message));
            IsDark = false;
        }
        Log.Write(LogLevel.Info, Str.LogColorMode(mode, IsDark));
    }

    /// <summary>ダーク表示のとき、メニューにダーク用の配色を当てる。</summary>
    public static void ApplyToMenu(ContextMenuStrip menu)
    {
        if (!IsDark) return;
        menu.Renderer = new ToolStripProfessionalRenderer(new DarkColorTable()) { RoundedEdges = false };
        menu.BackColor = DarkColorTable.Background;
        menu.ForeColor = Color.White;
    }

    /// <summary>リンクの色(既定の青はダークの背景で読みにくいため)。</summary>
    public static void StyleLink(LinkLabel link)
    {
        if (!IsDark) return;
        var c = Color.FromArgb(102, 178, 255);
        link.LinkColor = c;
        link.ActiveLinkColor = c;
        link.VisitedLinkColor = c;
    }

    sealed class DarkColorTable : ProfessionalColorTable
    {
        public static readonly Color Background = Color.FromArgb(43, 43, 43);
        static readonly Color Hot = Color.FromArgb(72, 72, 72);
        static readonly Color Line = Color.FromArgb(85, 85, 85);

        public override Color ToolStripDropDownBackground => Background;
        public override Color ImageMarginGradientBegin => Background;
        public override Color ImageMarginGradientMiddle => Background;
        public override Color ImageMarginGradientEnd => Background;
        public override Color MenuBorder => Line;
        public override Color MenuItemBorder => Hot;
        public override Color MenuItemSelected => Hot;
        public override Color MenuItemSelectedGradientBegin => Hot;
        public override Color MenuItemSelectedGradientEnd => Hot;
        public override Color MenuItemPressedGradientBegin => Hot;
        public override Color MenuItemPressedGradientMiddle => Hot;
        public override Color MenuItemPressedGradientEnd => Hot;
        public override Color SeparatorDark => Line;
        public override Color SeparatorLight => Line;
    }
}
