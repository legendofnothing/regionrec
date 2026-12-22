namespace RegionRec;

sealed class ControlsTab : SettingsTab
{
    readonly HotkeyButton regionKey, fullKey, screenshotKey, stopKey, pauseKey, abortKey;
    readonly CheckBox sameKey, atLogin, updates;
    readonly bool wasAtLogin = Startup.IsOn;

    public ControlsTab(Settings s) : base("Controls")
    {
        regionKey = new HotkeyButton("Record region", s.RegionKey);
        fullKey = new HotkeyButton("Record full screen", s.FullScreenKey);
        screenshotKey = new HotkeyButton("Screenshot region", s.ScreenshotKey);
        stopKey = new HotkeyButton("Stop recording", s.StopKey);
        pauseKey = new HotkeyButton("Pause or resume", s.PauseKey);
        abortKey = new HotkeyButton("Abort recording", s.AbortKey);
        sameKey = Check("Stop recording with the same key as start", s.StopWithStartKey);
        atLogin = Check("Start RegionRec when I log in", wasAtLogin);
        updates = Check("Check for updates and install them", s.CheckForUpdates);

        Row("Record region", regionKey);
        Row("Record full screen", fullKey);
        Row("Screenshot region", screenshotKey);
        Row("", sameKey);
        Row("Stop recording", stopKey);
        Row("Pause or resume", pauseKey);
        Row("Abort recording", abortKey);
        Row("", Note("Click a key to change it. Pause and abort only work while recording."));
        Row("", atLogin);
        Row("", Note("It starts hidden in the tray, so your keys work right away."));
        Row("", updates);
        Row("", Note("New versions come from this app's GitHub releases. They are used the next time RegionRec starts."));

        foreach (var c in new[] { sameKey, updates }) c.CheckedChanged += (_, _) => OnChanged();
    }

    // stored by Windows
    public bool LoginChanged => atLogin.Checked != wasAtLogin;

    public void SaveLogin()
    {
        if (LoginChanged) Startup.Set(atLogin.Checked);
    }

    public bool HasDuplicateKeys
    {
        get
        {
            var used = new List<Keys> { regionKey.Hotkey, fullKey.Hotkey, screenshotKey.Hotkey, pauseKey.Hotkey, abortKey.Hotkey };
            if (!sameKey.Checked) used.Add(stopKey.Hotkey);
            used.RemoveAll(k => k == Keys.None);
            return used.Distinct().Count() < used.Count;
        }
    }

    public override void Apply(Settings s)
    {
        s.RegionKey = regionKey.Hotkey;
        s.FullScreenKey = fullKey.Hotkey;
        s.ScreenshotKey = screenshotKey.Hotkey;
        s.StopKey = stopKey.Hotkey;
        s.PauseKey = pauseKey.Hotkey;
        s.AbortKey = abortKey.Hotkey;
        s.StopWithStartKey = sameKey.Checked;
        s.CheckForUpdates = updates.Checked;
    }

    public override void RefreshView() => stopKey.Enabled = !sameKey.Checked;
}
