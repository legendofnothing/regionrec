namespace RegionRec;

sealed class CompressionTab : SettingsTab
{
    static readonly (string Name, int Quality, CompressSpeed Speed)[] Presets =
    [
        ("Light: closest to the original", 23, CompressSpeed.Medium),
        ("Balanced: about half the size or less", 26, CompressSpeed.Slow),
        ("Smallest: about a quarter, visible quality loss", 30, CompressSpeed.Slow)
    ];

    readonly Func<Settings> current;
    readonly CheckBox compress, keep, advanced;
    readonly ComboBox preset, speed;
    readonly TrackBar level;
    readonly TextBox arguments, command;
    readonly Control[] normalRows, advancedRows;
    bool syncing;

    public CompressionTab(Settings s, Func<Settings> current) : base("File compression")
    {
        this.current = current;

        compress = Check("Compress recordings after they finish", s.Compress);
        preset = Combo([.. Presets.Select(p => p.Name), "Custom"], 0);
        level = new TrackBar
        {
            Minimum = Settings.MinCompressQuality, Maximum = Settings.MaxCompressQuality, TickFrequency = 2, Value = s.CompressQuality,
            Dock = DockStyle.Fill, AutoSize = false, Height = 28, Margin = new Padding(3, 3, 3, 0)
        };
        speed = Combo(["Fast", "Medium", "Slow (smaller files)", "Very slow (slightly smaller still)"], (int)s.CompressSpeed);
        arguments = CodeBox(s.CompressArguments, 56, readOnly: false);
        command = CodeBox("", 170, readOnly: true);
        keep = Check("Keep the original file too", s.CompressKeepOriginal);
        advanced = Check("Advanced: use my own FFmpeg parameters", s.CompressAdvanced);
        var about = Note("Adds another FFmpeg pass after you stop recording, to make the file smaller. It takes extra time and costs some quality. "
            + "If the result isn't smaller, the original is kept.", 455);
        about.Margin = new Padding(3, 3, 3, 8);
        var ends = LevelEnds();

        Wide(about);
        Wide(compress);
        normalRows = [Row("Preset", preset), preset, Row("Compression level", level), level, Row("", ends), ends, Row("Speed", speed), speed];
        advancedRows = [Row("Parameters", arguments), arguments, Row("FFmpeg command", command), command];
        Row("", keep);
        Row("", advanced);
        ShowMatchingPreset();

        preset.SelectedIndexChanged += (_, _) => PresetPicked();
        level.ValueChanged += (_, _) => ShowMatchingPreset();
        speed.SelectedIndexChanged += (_, _) => ShowMatchingPreset();
        compress.CheckedChanged += (_, _) => OnChanged();
        keep.CheckedChanged += (_, _) => OnChanged();
        arguments.TextChanged += (_, _) => OnChanged();
        advanced.CheckedChanged += (_, _) =>
        {
            // start from the normal settings
            if (advanced.Checked && arguments.Text.Trim() == "") arguments.Text = Compressor.NormalArguments(this.current());
            OnChanged();
        };
    }

    // padding lines up with the slider ticks
    static Panel LevelEnds()
    {
        var panel = new Panel
        {
            Dock = DockStyle.Fill, Height = 16, Margin = new Padding(3, 0, 3, 4), Padding = new Padding(10, 0, 10, 0),
            ForeColor = Theme.Faint, Font = new Font("Segoe UI", 7.5f)
        };
        panel.Controls.Add(new Label { Text = "Minimal", AutoSize = true, Dock = DockStyle.Left });
        panel.Controls.Add(new Label { Text = "Maximum", AutoSize = true, Dock = DockStyle.Right });
        return panel;
    }

    public override void Apply(Settings s)
    {
        s.Compress = compress.Checked;
        s.CompressQuality = level.Value;
        s.CompressSpeed = (CompressSpeed)speed.SelectedIndex;
        s.CompressKeepOriginal = keep.Checked;
        s.CompressAdvanced = advanced.Checked;
        s.CompressArguments = arguments.Text.Trim();
    }

    public override void RefreshView()
    {
        foreach (var c in normalRows) c.Visible = !advanced.Checked;
        foreach (var c in advancedRows) c.Visible = advanced.Checked;
        // greyed out text is unreadable in dark mode
        foreach (var c in normalRows.Concat(advancedRows))
            if (c is not (Label or Panel)) c.Enabled = compress.Checked;
        var now = current();
        command.Text = CommandLine.Describe(now.FindFfmpeg(), Compressor.BuildArguments(now, "<name>.mp4", "<name>.mp4.compressing"));
    }

    void PresetPicked()
    {
        if (syncing || preset.SelectedIndex >= Presets.Length) return;
        syncing = true;
        level.Value = Presets[preset.SelectedIndex].Quality;
        speed.SelectedIndex = (int)Presets[preset.SelectedIndex].Speed;
        syncing = false;
    }

    // or Custom
    void ShowMatchingPreset()
    {
        if (syncing) return;
        syncing = true;
        int match = Array.FindIndex(Presets, p => p.Quality == level.Value && (int)p.Speed == speed.SelectedIndex);
        preset.SelectedIndex = match >= 0 ? match : Presets.Length;
        syncing = false;
    }
}
