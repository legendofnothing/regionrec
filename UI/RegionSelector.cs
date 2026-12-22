using System.Drawing.Drawing2D;
using System.Drawing.Imaging;

namespace RegionRec;

sealed class RegionSelector : Form
{
    readonly Rectangle desktop = SystemInformation.VirtualScreen;
    readonly Bitmap bright, dim;
    readonly Font font = new("Segoe UI", 10f);
    Point start;
    bool dragging;
    Rectangle selection;
    Rectangle monitor;      // where the drag started
    readonly Size minSize;

    public Rectangle Selected => new(selection.X + desktop.X, selection.Y + desktop.Y, selection.Width, selection.Height);

    // the screen as it was when this opened
    public Bitmap Snapshot() => bright.Clone(selection, PixelFormat.Format32bppArgb);

    public RegionSelector() : this(RecordingCommand.MinSize) { }

    public RegionSelector(Size minSize)
    {
        this.minSize = minSize;
        bright = new Bitmap(desktop.Width, desktop.Height, PixelFormat.Format32bppPArgb);
        using (var g = Graphics.FromImage(bright)) g.CopyFromScreen(desktop.Location, Point.Empty, desktop.Size);
        dim = new Bitmap(bright);
        using (var g = Graphics.FromImage(dim))
        using (var shade = new SolidBrush(Color.FromArgb(120, 0, 0, 0)))
            g.FillRectangle(shade, 0, 0, dim.Width, dim.Height);

        AutoScaleMode = AutoScaleMode.None;
        FormBorderStyle = FormBorderStyle.None;
        StartPosition = FormStartPosition.Manual;
        Bounds = desktop;
        TopMost = true;
        ShowInTaskbar = false;
        KeyPreview = true;
        Cursor = Cursors.Cross;
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint
               | ControlStyles.OptimizedDoubleBuffer | ControlStyles.Opaque, true);
    }

    bool TooSmall => selection.Width < minSize.Width || selection.Height < minSize.Height;

    protected override void OnShown(EventArgs e)
    {
        base.OnShown(e);
        Bounds = desktop; // undo DPI resize
        Native.SetForegroundWindow(Handle);
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (e.KeyCode == Keys.Escape) DialogResult = DialogResult.Cancel;
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        if (e.Button == MouseButtons.Right) { DialogResult = DialogResult.Cancel; return; }
        if (e.Button != MouseButtons.Left) return;
        start = e.Location;
        monitor = Screen.FromPoint(new Point(e.X + desktop.X, e.Y + desktop.Y)).Bounds;
        monitor.Offset(-desktop.X, -desktop.Y);
        dragging = true;
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        if (!dragging) return;
        int x = Math.Clamp(e.X, monitor.Left, monitor.Right), y = Math.Clamp(e.Y, monitor.Top, monitor.Bottom);
        var old = selection;
        selection = Rectangle.FromLTRB(Math.Min(start.X, x), Math.Min(start.Y, y), Math.Max(start.X, x), Math.Max(start.Y, y));
        Invalidate(WithLabel(old));
        Invalidate(WithLabel(selection));
        Update();
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        if (e.Button != MouseButtons.Left || !dragging) return;
        dragging = false;
        if (!TooSmall) { DialogResult = DialogResult.OK; return; }
        selection = Rectangle.Empty; // just a click
        Invalidate();
    }

    static Rectangle WithLabel(Rectangle r) => Rectangle.FromLTRB(r.Left - 2, r.Top - 30, Math.Max(r.Right, r.Left + 260) + 2, r.Bottom + 2);

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.CompositingMode = CompositingMode.SourceCopy;
        g.DrawImage(dim, e.ClipRectangle, e.ClipRectangle, GraphicsUnit.Pixel);
        if (selection.Width < 1 || selection.Height < 1) return;

        var visible = Rectangle.Intersect(selection, e.ClipRectangle);
        if (!visible.IsEmpty) g.DrawImage(bright, visible, visible, GraphicsUnit.Pixel);
        g.CompositingMode = CompositingMode.SourceOver;
        using var pen = new Pen(TooSmall ? Color.IndianRed : Theme.Accent);
        g.DrawRectangle(pen, selection.X - 1, selection.Y - 1, selection.Width + 1, selection.Height + 1);

        var text = $"{selection.Width} x {selection.Height}" + (TooSmall ? "  (too small)" : "");
        var size = TextRenderer.MeasureText(text, font);
        int top = selection.Top - size.Height - 4;
        if (top < monitor.Top) top = selection.Top + 4;
        var box = new Rectangle(selection.Left, top, size.Width + 4, size.Height);
        using var back = new SolidBrush(Theme.Back);
        g.FillRectangle(back, box);
        TextRenderer.DrawText(g, text, font, box, Theme.Text);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) { bright.Dispose(); dim.Dispose(); font.Dispose(); }
        base.Dispose(disposing);
    }
}
