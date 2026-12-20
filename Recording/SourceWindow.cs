using System.Runtime.InteropServices;
using System.Text;

namespace RegionRec;

sealed record SourceWindow(string Process, string Title)
{
    public static readonly SourceWindow None = new("", "");

    [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] static extern IntPtr WindowFromPoint(Point p);
    [DllImport("user32.dll")] static extern IntPtr GetAncestor(IntPtr hWnd, uint flags);
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr hWnd, out int pid);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetWindowTextW(IntPtr hWnd, StringBuilder text, int max);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr FindWindowExW(IntPtr parent, IntPtr after, string cls, string? title);

    public static SourceWindow OnScreen(Screen screen, IntPtr active)
    {
        if (active != default && Screen.FromHandle(active).DeviceName == screen.DeviceName && From(active) is { } w) return w;
        return InMiddleOf(screen.Bounds);
    }

    public static IntPtr Active => GetForegroundWindow();

    public static SourceWindow InMiddleOf(Rectangle area) =>
        From(GetAncestor(WindowFromPoint(new Point(area.X + area.Width / 2, area.Y + area.Height / 2)), 2)) ?? None;

    // null = our own window or already closed
    static SourceWindow? From(IntPtr window)
    {
        if (window == default) return null;
        // Store apps run inside another process
        var inner = FindWindowExW(window, default, "Windows.UI.Core.CoreWindow", null);
        GetWindowThreadProcessId(inner != default ? inner : window, out int pid);
        if (pid == 0 || pid == Environment.ProcessId) return null;
        var title = new StringBuilder(256);
        GetWindowTextW(window, title, title.Capacity);
        try
        {
            using var p = System.Diagnostics.Process.GetProcessById(pid);
            return new(p.ProcessName, title.ToString());
        }
        catch (Exception e) when (e is ArgumentException or InvalidOperationException) { return null; }
    }
}
