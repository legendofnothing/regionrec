namespace RegionRec;

static class Program
{
    [STAThread]
    static void Main(string[] args)
    {
        bool tray = args.Contains(Startup.TrayArgument);
        // already running, just show that one
        var show = new EventWaitHandle(false, EventResetMode.AutoReset, "RegionRec.Show", out bool first);
        // after an update the old copy is still closing
        for (int i = 0; !first && args.Contains(Updater.UpdatedArgument) && i < 50; i++)
        {
            show.Dispose();
            Thread.Sleep(200);
            show = new EventWaitHandle(false, EventResetMode.AutoReset, "RegionRec.Show", out first);
        }
        using var _ = show;
        if (!first) { if (!tray) show.Set(); return; }
        Updater.CleanUp();

        ApplicationConfiguration.Initialize();
        Application.SetColorMode(SystemColorMode.Dark); // dark dropdowns, scrollbars etc
        var form = new MainForm(tray);
        ThreadPool.RegisterWaitForSingleObject(show, (_, _) => form.ShowFromOtherInstance(), null, Timeout.Infinite, false);
        try { Startup.FollowMove(); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or System.Security.SecurityException) { }
        Application.Run(form);
    }
}
