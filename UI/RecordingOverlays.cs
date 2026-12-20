namespace RegionRec;

// doesn't show up in recordings
class HiddenFromCapture : Form
{
    public HiddenFromCapture()
    {
        AutoScaleMode = AutoScaleMode.None;
        FormBorderStyle = FormBorderStyle.None;
        StartPosition = FormStartPosition.Manual;
        ShowInTaskbar = false;
        TopMost = true;
    }

    protected override bool ShowWithoutActivation => true;

    protected override CreateParams CreateParams
    {
        get
        {
            var p = base.CreateParams;
            p.ExStyle |= 0x08000000 | 0x80 | 0x8; // NOACTIVATE | TOOLWINDOW | TOPMOST
            return p;
        }
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        Native.SetWindowDisplayAffinity(Handle, Native.WDA_EXCLUDEFROMCAPTURE);
    }
}

sealed class RegionBorder : HiddenFromCapture
{
    public RegionBorder(Rectangle area)
    {
        const int t = 2;
        var outer = Rectangle.Inflate(area, t, t);
        BackColor = Theme.Record;
        Bounds = outer;
        var frame = new Region(new Rectangle(Point.Empty, outer.Size));
        frame.Exclude(new Rectangle(t, t, area.Width, area.Height));
        Region = frame;
    }

    public void SetPaused(bool on) => BackColor = on ? Theme.Paused : Theme.Record;
}

sealed class RecordBar : HiddenFromCapture
{
    readonly Label status = new() { Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleCenter, Text = "Starting..." };
    readonly Button pause, stop, abort;
    string recorded = "";
    bool paused;

    public RecordBar(Rectangle area, bool fullScreen, Action onPause, Action onStop, Action onAbort)
    {
        var screen = Screen.FromRectangle(area).WorkingArea;
        BackColor = Theme.Back;
        ForeColor = Theme.Text;
        Font = new Font("Segoe UI", 12f, GraphicsUnit.Pixel);
        Size = new Size(340, 30);

        int x = fullScreen ? screen.Right - Width - 8 : area.Left;
        int y = fullScreen ? screen.Bottom - Height - 8 : area.Bottom + 6;
        if (y + Height > screen.Bottom) y = area.Top - Height - 6;
        if (y < screen.Top) y = screen.Bottom - Height - 8; // no room outside, still not recorded
        Location = new Point(Math.Clamp(x, screen.Left, screen.Right - Width), y);

        Controls.Add(status);
        pause = AddButton("Pause", Theme.Hover, onPause);
        stop = AddButton("Stop", Theme.Accent, onStop);
        abort = AddButton("Abort", Theme.Record, onAbort);
        pause.Enabled = false; // until the first frame
    }

    Button AddButton(string text, Color color, Action click)
    {
        var b = Theme.Button(text);
        b.Dock = DockStyle.Right;
        b.Width = 64;
        b.BackColor = color;
        b.Click += (_, _) => click();
        Controls.Add(b);
        return b;
    }

    public void Update(TimeSpan time, long bytes)
    {
        recorded = $"{(int)time.TotalMinutes:00}:{time.Seconds:00}   {bytes / 1048576.0:0.0} MB";
        if (!stop.Enabled) return;
        status.Text = paused ? "Paused  " + recorded : recorded;
        if (time > TimeSpan.Zero) pause.Enabled = true;
    }

    public void SetPaused(bool on)
    {
        paused = on;
        if (!stop.Enabled) return;
        pause.Text = on ? "Resume" : "Pause";
        pause.Enabled = on; // back on with the next frame
        status.Text = on ? "Paused  " + recorded : recorded;
    }

    public void Finishing(string text)
    {
        pause.Enabled = stop.Enabled = abort.Enabled = false;
        status.Text = text;
    }
}
