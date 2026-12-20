namespace RegionRec;

sealed class KeyPrompt : Form
{
    readonly Label keys = new() { AutoSize = false, TextAlign = ContentAlignment.MiddleCenter, Bounds = new Rectangle(12, 40, 336, 50), BackColor = Theme.Panel };
    readonly Label note = new() { AutoSize = false, TextAlign = ContentAlignment.MiddleCenter, Bounds = new Rectangle(12, 94, 336, 36), ForeColor = Theme.Faint };
    readonly Button confirm = Theme.Button("Use these keys"), none = Theme.Button("No key"), cancel = Theme.Button("Cancel");

    public Keys Picked { get; private set; }

    public KeyPrompt(string action, Keys current)
    {
        Text = action;
        BackColor = Theme.Back;
        ForeColor = Theme.Text;
        Font = new Font("Segoe UI", 9f);
        AutoScaleMode = AutoScaleMode.Dpi;
        AutoScaleDimensions = new SizeF(96, 96);
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = MinimizeBox = ShowInTaskbar = false;
        StartPosition = FormStartPosition.CenterParent;
        ClientSize = new Size(360, 180);
        KeyPreview = true;

        keys.Font = new Font("Segoe UI", 14f);
        confirm.Bounds = new Rectangle(12, 140, 140, 28);
        none.Bounds = new Rectangle(160, 140, 90, 28);
        cancel.Bounds = new Rectangle(258, 140, 90, 28);
        confirm.Enabled = false;
        confirm.Click += (_, _) => DialogResult = DialogResult.OK;
        none.Click += (_, _) => { Picked = Keys.None; DialogResult = DialogResult.OK; };
        cancel.Click += (_, _) => DialogResult = DialogResult.Cancel;
        Controls.AddRange([
            new Label { Text = "Press the keys you want to use", AutoSize = false, TextAlign = ContentAlignment.MiddleCenter, Bounds = new Rectangle(12, 10, 336, 24) },
            keys, note, confirm, none, cancel]);
        ShowPicked();
        note.Text = $"Currently {HotkeyButton.Describe(current)}";
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        Native.DarkTitleBar(Handle);
    }

    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        var key = keyData & Keys.KeyCode;
        switch (keyData)
        {
            case Keys.Alt | Keys.F4: return base.ProcessCmdKey(ref msg, keyData);
            case Keys.Escape: DialogResult = DialogResult.Cancel; return true;
            case Keys.Enter: if (confirm.Enabled) DialogResult = DialogResult.OK; return true;
        }
        if (key is Keys.ControlKey or Keys.ShiftKey or Keys.Menu) ShowHeld(keyData & Keys.Modifiers);
        else if (key is Keys.None or Keys.LWin or Keys.RWin or Keys.ProcessKey) { }
        else if (IsUsable(keyData)) Pick(keyData);
        else
        {
            ShowPicked();
            note.Text = $"{HotkeyButton.Describe(keyData)} is used for typing. Add Ctrl or Alt, or use an F-key.";
        }
        return true;
    }

    protected override void OnKeyUp(KeyEventArgs e)
    {
        if (e.KeyCode == Keys.PrintScreen) Pick(e.KeyData); // only sent on release
        else if (e.KeyCode is Keys.ControlKey or Keys.ShiftKey or Keys.Menu)
        {
            if (e.Modifiers == Keys.None) ShowPicked(); else ShowHeld(e.Modifiers);
        }
        e.Handled = true; // Alt would open the window menu
        base.OnKeyUp(e);
    }

    void Pick(Keys k)
    {
        Picked = k;
        confirm.Enabled = true;
        ShowPicked();
        bool free = Native.TestHotkey(Handle, k);
        note.Text = free ? "Press other keys to change it, or confirm."
                         : "Another program already uses these keys, so they may not work.";
    }

    void ShowPicked() => keys.Text = Picked == Keys.None ? "Listening..." : HotkeyButton.Describe(Picked);

    void ShowHeld(Keys held)
    {
        var parts = new List<string>();
        if ((held & Keys.Control) != 0) parts.Add("Ctrl");
        if ((held & Keys.Alt) != 0) parts.Add("Alt");
        if ((held & Keys.Shift) != 0) parts.Add("Shift");
        keys.Text = string.Join("+", parts) + "+...";
    }

    // plain keys would stop working in other apps
    static bool IsUsable(Keys k) => (k & (Keys.Control | Keys.Alt)) != 0
        || (k & Keys.KeyCode) is >= Keys.F1 and <= Keys.F24 or Keys.Pause or Keys.Scroll;
}
