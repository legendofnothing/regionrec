namespace RegionRec;

partial class MainForm
{
    void OfferFfmpeg()
    {
        if (settings.FindFfmpeg() != null) return;
        long unfinished = FfmpegInstaller.UnfinishedBytes(AppContext.BaseDirectory) / 1048576;
        selecting = true; // mute hotkeys
        var answer = MessageBox.Show(this,
            "RegionRec needs FFmpeg to record, and it was not found on this PC.\n\n" +
            (unfinished > 0 ? $"Continue the unfinished download? ({unfinished} MB already done)"
                            : "Download and install it now? (about 115 MB from gyan.dev, or from GitHub if that site is down)"),
            "FFmpeg is missing", MessageBoxButtons.YesNo, MessageBoxIcon.Question);
        selecting = false;
        if (answer == DialogResult.Yes) _ = InstallFfmpeg();
    }

    async Task InstallFfmpeg()
    {
        bool installed = await FfmpegInstaller.Run();
        if (installed) _ = Encoders.Test(Path.Combine(AppContext.BaseDirectory, "ffmpeg.exe"));
        if (!installed || settings.FindFfmpeg() != null) return;
        settings.FfmpegPath = ""; // old path is gone
        try { settings.Save(); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }

    bool FfmpegReady()
    {
        if (settings.FindFfmpeg() != null) return true;
        selecting = true;
        ShowWindow();
        MessageBox.Show(this,
            FfmpegInstaller.Running ? "FFmpeg is still being installed. Try again in a moment."
                                    : "FFmpeg is not set up. Open Settings to install it or choose your own ffmpeg.exe.",
            "Can't record yet", MessageBoxButtons.OK, MessageBoxIcon.Error);
        selecting = false;
        return false;
    }

    void RecordRegion()
    {
        if (recorder.IsRecording || selecting || !FfmpegReady()) return;
        selecting = true;
        bool wasVisible = Visible && WindowState != FormWindowState.Minimized;
        try
        {
            if (wasVisible) { Hide(); Application.DoEvents(); Thread.Sleep(60); } // let the desktop repaint
            using var selector = new RegionSelector();
            if (selector.ShowDialog() == DialogResult.OK) Begin(selector.Selected, false, SourceWindow.InMiddleOf(selector.Selected));
            else if (wasVisible) ShowWindow();
        }
        finally { selecting = false; }
    }

    void RecordFullScreen()
    {
        if (recorder.IsRecording || selecting || !FfmpegReady()) return;
        var active = SourceWindow.Active; // before Hide changes it
        Hide();
        var screen = Screen.FromPoint(Cursor.Position); // where the mouse is
        Begin(screen.Bounds, true, SourceWindow.OnScreen(screen, active));
    }

    void Begin(Rectangle area, bool fullScreen, SourceWindow window)
    {
        area.Width &= ~1;
        area.Height &= ~1;
        try { recorder.Start(settings, area, window); }
        catch (Exception e)
        {
            ShowWindow();
            MessageBox.Show(this, e.Message, "Could not start recording", MessageBoxButtons.OK, MessageBoxIcon.Error);
            return;
        }
        if (!fullScreen) { border = new RegionBorder(area); border.Show(); }
        bar = new RecordBar(area, fullScreen, PauseOrResume, StopRecording, AbortRecording);
        bar.Show();
        var taken = RegisterRecordingKeys();
        if (taken != "") ShowStatus($"Another program already uses {taken}. Use the buttons, or change it in Settings > Controls.");
        UpdateState();
    }

    void StopRecording()
    {
        bar?.Finishing("Saving...");
        recorder.Stop();
    }

    void AbortRecording()
    {
        bar?.Finishing("Discarding...");
        recorder.Abort();
    }

    void PauseOrResume()
    {
        if (recorder.IsPaused) recorder.Resume(); else recorder.Pause();
    }

    void PausedChanged()
    {
        if (!recorder.IsRecording) return;
        border?.SetPaused(recorder.IsPaused);
        bar?.SetPaused(recorder.IsPaused);
        UpdateState();
        ShowHotkeys();
    }

    void RecordingFinished(string? error)
    {
        border?.Dispose(); border = null;
        bar?.Dispose(); bar = null;
        UnregisterRecordingKeys();
        UpdateState();
        ShowHotkeys();
        RefreshList();
        if (exiting) { Exit(); return; }

        if (error != null)
        {
            ShowWindow();
            MessageBox.Show(this, error, "Recording failed", MessageBoxButtons.OK, MessageBoxIcon.Error);
            return;
        }
        if (recorder.Aborted)
        {
            ShowStatus("Recording discarded. It is in the Recycle Bin.");
            tray.ShowBalloonTip(3000, "Recording discarded", "It is in the Recycle Bin.", ToolTipIcon.None);
            return;
        }
        if (recorder.AudioProblem != null)
        {
            ShowStatus(recorder.AudioProblem);
            tray.ShowBalloonTip(5000, "Recorded without some sound", recorder.AudioProblem, ToolTipIcon.Warning);
        }
        if (settings.Encoder != Encoder.Auto && recorder.Used != settings.Encoder)
            ShowStatus($"{Encoders.Name(settings.Encoder)} does not work on this PC, so {Encoders.Name(recorder.Used)} was used.");
        if (settings.Compress)
        {
            if (!compressor.Busy) compressed = 0;
            compressor.Add(new(recorder.FilePath, recorder.Length, settings.Copy()));
            UpdateState();
            tray.ShowBalloonTip(3000, "Recording saved", "Compressing it now. You will be told when it is ready.", ToolTipIcon.None);
            return;
        }
        Announce("Recording saved", recorder.FilePath, "");
    }

    void CompressionFinished(Compressor.Result r)
    {
        compressed = 0;
        UpdateState();
        RefreshList();
        if (exiting) { Exit(); return; }

        static string Mb(long bytes) => $"{bytes / 1048576.0:0.0} MB";
        var name = Path.GetFileName(r.Path);
        if (r.Error != null) ShowStatus($"{name} could not be compressed, so the original was kept.\n{r.Error}");
        else if (r.Cancelled) ShowStatus($"{name}: compression cancelled, the original was kept.");
        else if (r.After < r.Before) ShowStatus($"{name}: {Mb(r.Before)} compressed to {Mb(r.After)} ({r.After * 100 / r.Before}%).");
        else ShowStatus($"{name}: compressing did not make it smaller, so the original was kept.");

        Announce(r.Error != null ? "Could not compress, original kept" : r.After < r.Before ? "Recording compressed" : "Recording ready", r.Path,
            r.After < r.Before ? $"{Mb(r.Before)} to " : "");
    }

    void Announce(string title, string path, string before)
    {
        if (!File.Exists(path)) return; // deleted
        if (settings.CopyWhenDone) CopyFile(path);
        var size = new FileInfo(path).Length / 1048576.0;
        tray.ShowBalloonTip(3000, title,
            $"{before}{size:0.0} MB" + (settings.CopyWhenDone ? ", copied. Paste it in your chat." : ""), ToolTipIcon.None);
    }

    void ShowStatus(string text)
    {
        status.Text = text;
        status.Height = status.GetPreferredSize(new Size(ClientSize.Width, 0)).Height + 8;
        status.Visible = true;
    }
}
