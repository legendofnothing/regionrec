using System.Collections.Specialized;
using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;

namespace RegionRec;

sealed partial class MainForm : Form
{
    const int HotkeyRegion = 1, HotkeyFull = 2, HotkeyStop = 3, HotkeyPause = 4, HotkeyAbort = 5, HotkeyScreenshot = 6;

    readonly Settings settings = Settings.Load();
    readonly Recorder recorder = new();
    readonly Compressor compressor = new();
    readonly Icon idleIcon = Theme.MakeIcon(false), recordIcon = Theme.MakeIcon(true);
    readonly NotifyIcon tray = new();
    readonly RecordingList list = new();
    readonly ToolStrip side;
    readonly List<ToolStripItem> regionItems = [], fullItems = [], screenshotItems = [], stopItems = [], pauseItems = [], abortItems = [], cancelItems = [];

    RegionBorder? border;
    RecordBar? bar;
    SettingsForm? settingsForm;
    readonly Label status = new() { Dock = DockStyle.Bottom, Height = 24, TextAlign = ContentAlignment.MiddleLeft, Padding = new Padding(6, 0, 0, 0), Visible = false };
    bool selecting, exiting, exitAfterSettings;
    int compressed; // percent

    bool startHidden;

    public MainForm(bool startHidden = false)
    {
        this.startHidden = startHidden;
        Text = "RegionRec";
        Icon = idleIcon;
        BackColor = Theme.Back;
        ForeColor = Theme.Text;
        Font = new Font("Segoe UI", 9f);
        AutoScaleMode = AutoScaleMode.Dpi;
        AutoScaleDimensions = new SizeF(96, 96);
        ClientSize = new Size(700, 360);
        MinimumSize = new Size(480, 240);
        StartPosition = FormStartPosition.CenterScreen;

        side = new ToolStrip
        {
            Dock = DockStyle.Left, LayoutStyle = ToolStripLayoutStyle.VerticalStackWithOverflow,
            GripStyle = ToolStripGripStyle.Hidden, Renderer = Theme.Menu, BackColor = Theme.Back,
            Font = Font, Padding = new Padding(4, 8, 4, 4), AutoSize = false, Width = 225
        };
        FillMenu(side.Items, text => new ToolStripButton(text) { TextAlign = ContentAlignment.MiddleLeft });

        var menu = new ContextMenuStrip { Renderer = Theme.Menu, ShowImageMargin = false };
        FillMenu(menu.Items, text => new ToolStripMenuItem(text));
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add(trayRestart);
        menu.Items.Add("Check for updates", null, (_, _) => _ = CheckForUpdates(true));
        menu.Items.Add("Open main window", null, (_, _) => ShowWindow());
        menu.Items.Add("Exit", null, (_, _) => Exit());

        tray.Icon = idleIcon;
        tray.Text = "RegionRec";
        tray.ContextMenuStrip = menu;
        tray.Visible = true;
        tray.MouseClick += (_, e) =>
        {
            if (e.Button != MouseButtons.Left) return;
            if (recorder.IsRecording) StopRecording(); else ShowWindow();
        };

        BuildList();
        BuildUpdates();
        Controls.Add(list);
        Controls.Add(side);
        Controls.Add(status);
        UpdateState();
        ShowHotkeys();

        FfmpegInstaller.Changed += () => OnUi(() => ShowStatus(FfmpegInstaller.Message));
        recorder.Progress += (time, bytes) => OnUi(() => bar?.Update(time, bytes));
        recorder.PausedChanged += () => OnUi(PausedChanged);
        recorder.Finished += error => OnUi(() => RecordingFinished(error));
        compressor.Progress += percent => OnUi(() => { if (compressor.Busy) { compressed = percent; UpdateState(); } });
        compressor.Finished += r => OnUi(() => CompressionFinished(r));
        Compressor.CleanUp(settings.OutputFolder);
        _ = Encoders.Test(settings.FindFfmpeg());
    }

    void FillMenu(ToolStripItemCollection items, Func<string, ToolStripItem> make)
    {
        ToolStripItem Add(string text, Action click)
        {
            var item = make(text);
            item.Click += (_, _) => click();
            items.Add(item);
            return item;
        }
        regionItems.Add(Add("Record region", RecordRegion));
        fullItems.Add(Add("Record full screen", RecordFullScreen));
        screenshotItems.Add(Add("Screenshot region", ScreenshotRegion));
        stopItems.Add(Add("Stop recording", StopRecording));
        pauseItems.Add(Add("Pause recording", PauseOrResume));
        abortItems.Add(Add("Abort recording", AbortRecording));
        cancelItems.Add(Add("Cancel compression", compressor.Cancel));
        items.Add(new ToolStripSeparator());
        Add("Settings...", OpenSettings);
        Add("Recordings folder...", OpenFolder);
    }

    void UpdateState()
    {
        bool on = recorder.IsRecording;
        foreach (var i in regionItems.Concat(fullItems)) i.Enabled = !on;
        foreach (var i in stopItems.Concat(pauseItems).Concat(abortItems)) i.Enabled = on;
        tray.Icon = Icon = on ? recordIcon : idleIcon;
        foreach (var i in cancelItems) i.Visible = compressor.Busy;
        tray.Text = on ? $"RegionRec: {(recorder.IsPaused ? "paused" : "recording")}, click to stop"
            : compressor.Busy ? $"RegionRec: compressing {compressed}%" : "RegionRec";
        if (compressor.Busy) ShowStatus($"Compressing: {compressed}%");
    }

    void CopyFile(string path)
    {
        try { Clipboard.SetFileDropList(new StringCollection { path }); }
        catch (ExternalException) { } // clipboard in use
    }

    static readonly string Explorer = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe");

    void Open(string path)
    {
        try { Process.Start(new ProcessStartInfo(path) { UseShellExecute = true })?.Dispose(); }
        catch (Win32Exception e) { CannotOpen($"{path}\n\n{new Win32Exception(e.NativeErrorCode).Message}"); }
    }

    void OpenFolder()
    {
        try { Directory.CreateDirectory(settings.OutputFolder); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { CannotOpen(e.Message); return; }
        Open(settings.OutputFolder);
    }

    void CannotOpen(string reason) => MessageBox.Show(this, reason, Text, MessageBoxButtons.OK, MessageBoxIcon.Warning);

    void OpenSettings()
    {
        if (settingsForm != null) { settingsForm.Activate(); return; } // tray can still open it
        bool saved;
        using (settingsForm = new SettingsForm(settings, () => _ = InstallFfmpeg()) { Icon = idleIcon })
        {
            settingsForm.FormClosing += (_, e) => { if (e.Cancel) exitAfterSettings = false; };
            UnregisterHotkeys(); // so the key prompt gets them
            saved = settingsForm.ShowDialog(this) == DialogResult.OK;
        }
        settingsForm = null;
        if (exitAfterSettings) { Exit(); return; }
        var taken = RegisterHotkeys();
        if (recorder.IsRecording) RegisterRecordingKeys();
        if (!saved) return;
        _ = Encoders.Test(settings.FindFfmpeg());
        ShowHotkeys();
        RefreshList();
        ScheduleUpdates();
        if (taken != "") MessageBox.Show(this, $"Another program already uses {taken}. Pick different keys in Settings > Controls.",
            Text, MessageBoxButtons.OK, MessageBoxIcon.Warning);
    }

    public void ShowWindow()
    {
        Show();
        if (WindowState == FormWindowState.Minimized) WindowState = FormWindowState.Normal;
        Activate();
    }

    void Exit()
    {
        if (settingsForm != null) // might have unsaved changes
        {
            exitAfterSettings = true;
            settingsForm.Close();
            return;
        }
        exiting = true;
        // both call this again when done
        if (recorder.IsRecording) StopRecording();
        else if (compressor.Busy) compressor.Cancel();
        else Close();
    }

    void OnUi(Action action)
    {
        if (IsHandleCreated && !IsDisposed) BeginInvoke(action);
    }

    public void ShowFromOtherInstance() => OnUi(ShowWindow);

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        Native.DarkTitleBar(Handle);
        var taken = RegisterHotkeys();
        if (taken != "") tray.ShowBalloonTip(3000, "RegionRec", $"Another program already uses {taken}. Change it in Settings > Controls.", ToolTipIcon.Warning);
    }

    // start hidden in the tray
    protected override void SetVisibleCore(bool value)
    {
        if (startHidden)
        {
            startHidden = false;
            CreateHandle(); // hotkeys need it
            value = false;
        }
        base.SetVisibleCore(value);
    }

    protected override void OnShown(EventArgs e)
    {
        base.OnShown(e);
        BeginInvoke(OfferFfmpeg);
    }

    protected override void OnHandleDestroyed(EventArgs e)
    {
        UnregisterHotkeys();
        base.OnHandleDestroyed(e);
    }

    protected override void OnVisibleChanged(EventArgs e)
    {
        base.OnVisibleChanged(e);
        if (Visible) RefreshList();
    }

    protected override void WndProc(ref Message m)
    {
        if (m.Msg == 0x312) // WM_HOTKEY
        {
            int id = (int)m.WParam;
            BeginInvoke(() => HotkeyPressed(id));
            return;
        }
        base.WndProc(ref m);
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        if (e.CloseReason == CloseReason.UserClosing && !exiting) { e.Cancel = true; Hide(); } // stay in the tray
        else recorder.StopAndWait(TimeSpan.FromSeconds(4)); // Windows is shutting down, save the recording
        base.OnFormClosing(e);
    }

    protected override void OnFormClosed(FormClosedEventArgs e)
    {
        tray.Dispose();
        base.OnFormClosed(e);
    }
}
