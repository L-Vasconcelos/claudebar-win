namespace ClaudeBarWin.Tray;

/// <summary>Pinta o menu do botão direito com as cores do painel (escuro ou claro, conforme a barra).</summary>
internal static class MenuTheme
{
    public static void Apply(ContextMenuStrip menu, Palette p)
    {
        menu.Renderer = new ToolStripProfessionalRenderer(new Colors(p)) { RoundedEdges = false };
        menu.BackColor = p.Background;
        menu.ForeColor = p.Text;
        foreach (ToolStripItem item in menu.Items)
        {
            item.ForeColor = p.Text;
            item.BackColor = p.Background;
        }
    }

    private sealed class Colors(Palette p) : ProfessionalColorTable
    {
        private Color Hover => Blend(p.Background, p.Light ? Color.Black : Color.White, p.Light ? 0.06 : 0.08);

        public override Color ToolStripDropDownBackground => p.Background;
        public override Color ImageMarginGradientBegin => p.Background;
        public override Color ImageMarginGradientMiddle => p.Background;
        public override Color ImageMarginGradientEnd => p.Background;
        public override Color MenuBorder => p.Border;
        public override Color MenuItemBorder => Hover;
        public override Color MenuItemSelected => Hover;
        public override Color MenuItemSelectedGradientBegin => Hover;
        public override Color MenuItemSelectedGradientEnd => Hover;
        public override Color SeparatorDark => p.Divider;
        public override Color SeparatorLight => p.Divider;
        public override Color CheckBackground => p.Background;
        public override Color CheckSelectedBackground => Hover;
        public override Color CheckPressedBackground => Hover;
        public override Color ButtonSelectedBorder => Hover;

        private static Color Blend(Color a, Color b, double t) => Color.FromArgb(
            (int)(a.R + (b.R - a.R) * t), (int)(a.G + (b.G - a.G) * t), (int)(a.B + (b.B - a.B) * t));
    }
}
