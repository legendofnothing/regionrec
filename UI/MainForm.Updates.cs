namespace RegionRec;

partial class MainForm
{
    readonly ToolStripButton sideRestart = new("Restart to update") { TextAlign = ContentAlignment.MiddleLeft, Visible = false, ForeColor = Theme.Group };
    readonly ToolStripMenuItem trayRestart = new("Restart to update") { Visible = false };
    // first check soon after start, then a few times a day for apps left in the tray
    readonly System.Windows.Forms.Timer updateTimer = new() { Interval = 15_000 };

    void BuildUpdates()
    {
        side.Items.Add(sideRestart);
        sideRestart.Click += (_, _) => RestartToUpdate();
        trayRestart.Click += (_, _) => RestartToUpdate();
        updateTimer.Tick += (_, _) =>
        {
            updateTimer.Interval = 6 * 3600_000;
            if (Updater.Installed == null) _ = CheckForUpdates(false);
        };
        ScheduleUpdates();
    }

    void ScheduleUpdates()
    {
#if DEBUG
        updateTimer.Enabled = false; // would replace the dev build with the release
#else
        updateTimer.Enabled = settings.CheckForUpdates;
#endif
    }

    // automatic checks stay quiet unless something got installed
    async Task CheckForUpdates(bool manual)
    {
        if (manual) ShowWindow();
        var result = await Updater.Run(text => { if (manual) OnUi(() => ShowStatus(text)); });
        if (IsDisposed) return;
        if (result.Updated)
        {
            sideRestart.Visible = trayRestart.Visible = true;
            ShowStatus(result.Message);
            if (!Visible) tray.ShowBalloonTip(5000, "RegionRec", result.Message, ToolTipIcon.Info);
        }
        else if (manual) ShowStatus(result.Message);
    }

    void RestartToUpdate()
    {
        if (recorder.IsRecording || compressor.Busy)
        {
            ShowWindow();
            ShowStatus("Finish the recording or compression first, then restart to update.");
            return;
        }
        if (settingsForm != null) { settingsForm.Activate(); return; }
        try { Updater.Restart(!Visible); }
        catch (Exception e) when (e is System.ComponentModel.Win32Exception or IOException)
        {
            ShowWindow();
            ShowStatus($"Could not restart: {e.Message}");
            return;
        }
        Exit();
    }
}
