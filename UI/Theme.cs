namespace RegionRec;

static class Theme
{
    public static readonly Color Back = Color.FromArgb(39, 39, 39);
    public static readonly Color Panel = Color.FromArgb(46, 46, 46);
    public static readonly Color Hover = Color.FromArgb(64, 64, 64);
    public static readonly Color Line = Color.FromArgb(28, 28, 28);
    public static readonly Color Text = Color.FromArgb(231, 233, 234);
    public static readonly Color Faint = Color.FromArgb(160, 160, 160);
    public static readonly Color Accent = Color.FromArgb(70, 140, 230);
    public static readonly Color Group = Color.FromArgb(125, 180, 250);
    public static readonly Color Record = Color.FromArgb(200, 50, 50);
    public static readonly Color Paused = Color.FromArgb(220, 160, 40);

    public static readonly ToolStripRenderer Menu = new MenuRenderer();

    public static Button Button(string text)
    {
        var b = new Button { Text = text, FlatStyle = FlatStyle.Flat, BackColor = Panel, ForeColor = Text };
        b.FlatAppearance.BorderSize = 0;
        b.FlatAppearance.MouseOverBackColor = Hover;
        return b;
    }

    public static Icon MakeIcon(bool recording)
    {
        using var bmp = new Bitmap(32, 32);
        using (var g = Graphics.FromImage(bmp))
        {
            g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            var color = recording ? Color.FromArgb(235, 60, 60) : Accent;
            using var pen = new Pen(color, 4);
            using var brush = new SolidBrush(color);
            g.DrawEllipse(pen, 3, 3, 26, 26);
            g.FillEllipse(brush, 10, 10, 12, 12);
        }
        return Icon.FromHandle(bmp.GetHicon());
    }

    class Colors : ProfessionalColorTable
    {
        public override Color ToolStripDropDownBackground => Back;
        public override Color ImageMarginGradientBegin => Back;
        public override Color ImageMarginGradientMiddle => Back;
        public override Color ImageMarginGradientEnd => Back;
        public override Color MenuBorder => Hover;
        public override Color MenuItemBorder => Hover;
        public override Color MenuItemSelected => Hover;
        public override Color MenuItemSelectedGradientBegin => Hover;
        public override Color MenuItemSelectedGradientEnd => Hover;
        public override Color ButtonSelectedHighlight => Hover;
        public override Color ButtonSelectedGradientBegin => Hover;
        public override Color ButtonSelectedGradientMiddle => Hover;
        public override Color ButtonSelectedGradientEnd => Hover;
        public override Color ButtonPressedGradientBegin => Hover;
        public override Color ButtonPressedGradientMiddle => Hover;
        public override Color ButtonPressedGradientEnd => Hover;
        public override Color ButtonSelectedBorder => Hover;
        public override Color SeparatorDark => Line;
        public override Color SeparatorLight => Panel;
        public override Color ToolStripGradientBegin => Back;
        public override Color ToolStripGradientMiddle => Back;
        public override Color ToolStripGradientEnd => Back;
        public override Color ToolStripBorder => Back;
    }

    class MenuRenderer : ToolStripProfessionalRenderer
    {
        public MenuRenderer() : base(new Colors()) => RoundedEdges = false;

        protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e)
        {
            e.TextColor = e.Item.Enabled ? Theme.Text : Faint;
            base.OnRenderItemText(e);
        }
    }
}
