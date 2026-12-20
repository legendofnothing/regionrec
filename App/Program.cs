namespace RegionRec;

static class Program
{
    [STAThread]
    static void Main(string[] args)
    {
        bool tray = args.Contains(Startup.TrayArgument);
        // already running, just show that one
        using var show = new EventWaitHandle(false, EventResetMode.AutoReset, "RegionRec.Show", out bool first);
        if (!first) { if (!tray) show.Set(); return; }

        ApplicationConfiguration.Initialize();
        Application.SetColorMode(SystemColorMode.Dark); // dark dropdowns, scrollbars etc
        var form = new MainForm(tray);
        ThreadPool.RegisterWaitForSingleObject(show, (_, _) => form.ShowFromOtherInstance(), null, Timeout.Infinite, false);
        try { Startup.FollowMove(); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or System.Security.SecurityException) { }
        Application.Run(form);
    }
}
