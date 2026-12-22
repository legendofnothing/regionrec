namespace RegionRec;

partial class MainForm
{
    // returns the keys already taken
    string RegisterHotkeys()
    {
        var taken = new List<string>();
        void Register(int id, Keys k)
        {
            if (k == Keys.None) return;
            if (!Native.RegisterHotkey(Handle, id, k)) taken.Add(HotkeyButton.Describe(k));
        }
        Register(HotkeyRegion, settings.RegionKey);
        Register(HotkeyFull, settings.FullScreenKey);
        Register(HotkeyScreenshot, settings.ScreenshotKey);
        if (!settings.StopWithStartKey) Register(HotkeyStop, settings.StopKey);
        return string.Join(" and ", taken);
    }

    // only while recording
    string RegisterRecordingKeys()
    {
        var taken = new List<string>();
        foreach (var (id, k) in new[] { (HotkeyPause, settings.PauseKey), (HotkeyAbort, settings.AbortKey) })
            if (k != Keys.None && !Native.RegisterHotkey(Handle, id, k)) taken.Add(HotkeyButton.Describe(k));
        return string.Join(" and ", taken);
    }

    void UnregisterRecordingKeys()
    {
        foreach (int id in new[] { HotkeyPause, HotkeyAbort }) Native.UnregisterHotKey(Handle, id);
    }

    void UnregisterHotkeys()
    {
        foreach (int id in new[] { HotkeyRegion, HotkeyFull, HotkeyStop, HotkeyScreenshot }) Native.UnregisterHotKey(Handle, id);
        UnregisterRecordingKeys();
    }

    void HotkeyPressed(int id)
    {
        if (id == HotkeyScreenshot) ScreenshotRegion(); // works while recording too
        else if (recorder.IsRecording)
        {
            if (id == HotkeyPause) PauseOrResume();
            else if (id == HotkeyAbort) AbortRecording();
            else if (id == HotkeyStop || settings.StopWithStartKey) StopRecording();
        }
        else if (id == HotkeyRegion) RecordRegion();
        else if (id == HotkeyFull) RecordFullScreen();
    }

    void ShowHotkeys()
    {
        static string With(string text, Keys k) => k == Keys.None ? text : $"{text}  ({HotkeyButton.Describe(k)})";
        foreach (var i in regionItems) i.Text = With("Record region", settings.RegionKey);
        foreach (var i in fullItems) i.Text = With("Record full screen", settings.FullScreenKey);
        foreach (var i in screenshotItems) i.Text = With("Screenshot region", settings.ScreenshotKey);
        foreach (var i in stopItems) i.Text = With("Stop recording", settings.StopWithStartKey ? Keys.None : settings.StopKey);
        foreach (var i in pauseItems) i.Text = With(recorder.IsPaused ? "Resume recording" : "Pause recording", settings.PauseKey);
        foreach (var i in abortItems) i.Text = With("Abort recording", settings.AbortKey);
        side.Width = side.Items.Cast<ToolStripItem>().Max(i => i.GetPreferredSize(Size.Empty).Width) + side.Padding.Horizontal + 8;
    }
}
