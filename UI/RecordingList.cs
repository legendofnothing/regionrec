using System.Runtime.InteropServices;

namespace RegionRec;

// Windows draws group titles dark blue even in dark mode
sealed unsafe class RecordingList : ListView
{
    [DllImport("user32.dll")]
    static extern IntPtr SendMessageW(IntPtr hWnd, int msg, IntPtr wParam, int* rect);

    public RecordingList() => DoubleBuffered = true;

    protected override void WndProc(ref Message m)
    {
        // NMLVCUSTOMDRAW, 64-bit offsets
        if (m.Msg == 0x204E)
        {
            var p = (byte*)m.LParam;
            const int customDraw = -12, prePaint = 1, isGroup = 1, skipDefault = 4;
            if (*(int*)(p + 16) == customDraw && *(int*)(p + 24) == prePaint && *(int*)(p + 92) == isGroup)
            {
                DrawGroup(*(IntPtr*)(p + 32), (int)*(long*)(p + 56));
                m.Result = skipDefault;
                return;
            }
        }
        base.WndProc(ref m);
    }

    void DrawGroup(IntPtr hdc, int id)
    {
        int* r = stackalloc int[4];
        r[1] = 1; // LVGGR_HEADER
        if (SendMessageW(Handle, 0x1062, id, r) == 0) return; // LVM_GETGROUPRECT
        var area = Rectangle.FromLTRB(r[0], r[1], r[2], r[3]);

        // title belongs to the item below it
        var group = Groups.Cast<ListViewGroup>().Where(g => g.Items.Count > 0 && g.Items[0].Bounds.Top >= area.Bottom - 4)
            .MinBy(g => g.Items[0].Bounds.Top);
        if (group == null) return;

        using var g = Graphics.FromHdc(hdc);
        using var back = new SolidBrush(BackColor);
        g.FillRectangle(back, area);
        var text = $"{group.Header} ({group.Items.Count})";
        int width = TextRenderer.MeasureText(g, text, Font).Width, middle = area.Top + area.Height / 2;
        TextRenderer.DrawText(g, text, Font, new Rectangle(area.Left + 4, area.Top, width, area.Height), Theme.Group, TextFormatFlags.VerticalCenter);
        using var pen = new Pen(Theme.Hover);
        g.DrawLine(pen, area.Left + width + 8, middle, area.Right - 8, middle);
    }
}
