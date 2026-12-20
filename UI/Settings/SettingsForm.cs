using System.Security;

namespace RegionRec;

sealed class SettingsForm : Form
{
    readonly Settings settings;
    readonly Settings opened; // to check for changes
    readonly VideoTab video;
    readonly ControlsTab controls;
    readonly SettingsTab[] pages;
    readonly FlowLayoutPanel tabs = new() { AutoSize = true, Margin = new Padding(12, 8, 0, 0) };

    public SettingsForm(Settings settings, Action installFfmpeg)
    {
        this.settings = settings;
        Text = "RegionRec settings";
        BackColor = Theme.Back;
        ForeColor = Theme.Text;
        Font = new Font("Segoe UI", 9f);
        AutoScaleMode = AutoScaleMode.Dpi;
        AutoScaleDimensions = new SizeF(96, 96);
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = MinimizeBox = false;
        StartPosition = FormStartPosition.CenterScreen;
        AutoSize = true;
        AutoSizeMode = AutoSizeMode.GrowAndShrink;

        video = new VideoTab(settings, Current, installFfmpeg);
        var compression = new CompressionTab(settings, Current);
        controls = new ControlsTab(settings);
        pages = [video, new AudioTab(settings), new FileNameTab(settings), compression, controls];
        Controls.Add(BuildLayout());
        ShowTab(video);

        opened = Current();
        foreach (var page in pages) page.RefreshView();
        video.Changed += compression.RefreshView; // shows the FFmpeg path
        video.WrongPathCleared += () => opened.FfmpegPath = ""; // already saved by the installer
    }

    Settings Current()
    {
        var s = settings.Copy();
        foreach (var page in pages) page.Apply(s);
        return s;
    }

    TableLayoutPanel BuildLayout()
    {
        foreach (var page in pages)
        {
            var tab = Theme.Button(page.Title);
            tab.Size = new Size(page.Title.Length switch { > 10 => 120, > 5 => 84, _ => 68 }, 28);
            tab.Margin = Padding.Empty;
            tab.Click += (_, _) => ShowTab(page);
            tabs.Controls.Add(tab);
        }

        var save = Theme.Button("Save");
        var cancel = Theme.Button("Cancel");
        save.Size = cancel.Size = new Size(80, 28);
        save.Click += (_, _) => { if (TrySave()) DialogResult = DialogResult.OK; };
        cancel.BackColor = Theme.Record;
        cancel.DialogResult = DialogResult.Cancel;
        AcceptButton = save;
        CancelButton = cancel;
        var buttons = new FlowLayoutPanel { AutoSize = true, Anchor = AnchorStyles.Right, Margin = new Padding(0, 4, 12, 8) };
        buttons.Controls.AddRange([save, cancel]);

        var root = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, AutoSize = true };
        foreach (Control part in (Control[])[tabs, .. pages, buttons])
        {
            root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            root.Controls.Add(part, 0, root.RowCount++);
        }
        return root;
    }

    void ShowTab(SettingsTab shown)
    {
        SuspendLayout();
        for (int i = 0; i < pages.Length; i++)
        {
            pages[i].Visible = pages[i] == shown;
            tabs.Controls[i].BackColor = pages[i] == shown ? Theme.Accent : Theme.Panel;
        }
        ResumeLayout();
    }

    bool TrySave()
    {
        if (!video.FolderIsValid)
        {
            ShowTab(video);
            Warn("\"Save to\" needs a full folder path, such as C:\\Videos.");
            return false;
        }
        if (controls.HasDuplicateKeys)
        {
            ShowTab(controls);
            Warn("Two actions use the same keys. Pick different ones.");
            return false;
        }

        foreach (var page in pages) page.Apply(settings);
        try { settings.Save(); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Warn("Settings apply until you exit, but could not be saved:\n" + e.Message);
        }
        try { controls.SaveLogin(); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or SecurityException)
        {
            Warn("Starting at login could not be changed:\n" + e.Message);
        }
        return true;
    }

    void Warn(string text) => MessageBox.Show(this, text, Text, MessageBoxButtons.OK, MessageBoxIcon.Warning);

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        bool ask = DialogResult != DialogResult.OK && !IsDisposed
            && e.CloseReason is not (CloseReason.WindowsShutDown or CloseReason.TaskManagerClosing)
            && (!Current().SameAs(opened) || controls.LoginChanged);
        if (ask)
        {
            switch (MessageBox.Show(this, "You have unsaved settings. Apply them?", "Unsaved settings", MessageBoxButtons.YesNoCancel, MessageBoxIcon.Question))
            {
                case DialogResult.Yes when TrySave(): DialogResult = DialogResult.OK; break;
                case DialogResult.No: break;
                default: e.Cancel = true; break;
            }
        }
        base.OnFormClosing(e);
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        Native.DarkTitleBar(Handle);
    }
}
