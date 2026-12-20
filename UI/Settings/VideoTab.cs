namespace RegionRec;

sealed class VideoTab : SettingsTab
{
    readonly Func<Settings> current;
    readonly ComboBox encoder, rate, preset, fps, height;
    readonly TrackBar quality;
    readonly Label qualityText, installText, extraLabel, commandLabel;
    readonly NumericUpDown bitrate;
    readonly CheckBox cursor, copy, advanced;
    readonly TextBox folder, ffmpeg, extra, command;
    readonly Button install;
    bool wasInstalling = FfmpegInstaller.Running;

    public event Action? WrongPathCleared;

    public VideoTab(Settings s, Func<Settings> current, Action installFfmpeg) : base("Video")
    {
        this.current = current;

        encoder = Combo(EncoderNames(s.FindFfmpeg()), (int)s.Encoder);
        rate = Combo(["Constant quality", "Target bitrate"], (int)s.RateControl);
        quality = new TrackBar
        {
            Minimum = Settings.MinQuality, Maximum = Settings.MaxQuality, TickFrequency = 4, Value = s.Quality,
            Dock = DockStyle.Fill, Height = 34, AutoSize = false
        };
        qualityText = Note("");
        bitrate = new NumericUpDown
        {
            Minimum = Settings.MinBitrate, Maximum = Settings.MaxBitrate, Increment = 500, Value = s.BitrateKbps,
            Width = 100, BackColor = Theme.Panel, ForeColor = Theme.Text, BorderStyle = BorderStyle.FixedSingle
        };
        preset = Combo(["Fast", "Balanced", "Best compression"], (int)s.Preset);
        fps = Combo([.. Settings.FrameRates.Select(r => $"{r} fps")], Array.IndexOf(Settings.FrameRates, s.Fps));
        height = Combo([.. Settings.Heights.Select(h => h == 0 ? "Same as captured" : $"Up to {h}p")], Array.IndexOf(Settings.Heights, s.MaxHeight));
        cursor = Check("Show mouse cursor", s.DrawCursor);
        copy = Check("Copy the file when done, ready to paste in chat", s.CopyWhenDone);
        folder = PathBox(s.OutputFolder, "", box =>
        {
            using var d = new FolderBrowserDialog { SelectedPath = box.Text };
            if (d.ShowDialog(this) == DialogResult.OK) box.Text = d.SelectedPath;
        });
        ffmpeg = PathBox(s.FfmpegPath, "Found automatically", box =>
        {
            using var d = new OpenFileDialog { Filter = "ffmpeg.exe|ffmpeg.exe" };
            if (d.ShowDialog(this) == DialogResult.OK) box.Text = d.FileName;
        });
        installText = Note("");
        install = Theme.Button("Install FFmpeg automatically");
        install.Size = new Size(200, 28);
        advanced = Check("Show advanced options", s.ShowAdvanced);
        extra = Input(s.ExtraArguments, "for example  -bf 2 -maxrate 8M -bufsize 16M");
        command = CodeBox("", 230, readOnly: true);

        Row("Encoder", encoder);
        Row("Rate control", rate);
        Row("Quality", quality);
        Row("", qualityText);
        Row("Bitrate (kbps)", bitrate);
        Row("Preset", preset);
        Row("Frame rate", fps);
        Row("Resolution", height);
        Row("", cursor);
        Row("", copy);
        Row("Save to", folder.Parent!);
        Row("FFmpeg", ffmpeg.Parent!);
        Row("", installText);
        Row("", install);
        Row("", advanced);
        extraLabel = Row("Extra parameters", extra);
        commandLabel = Row("FFmpeg command", command);

        foreach (var c in new[] { encoder, rate, preset, fps, height }) c.SelectedIndexChanged += (_, _) => OnChanged();
        foreach (var c in new[] { folder, ffmpeg, extra }) c.TextChanged += (_, _) => OnChanged();
        foreach (var c in new[] { cursor, copy, advanced }) c.CheckedChanged += (_, _) => OnChanged();
        quality.ValueChanged += (_, _) => OnChanged();
        bitrate.ValueChanged += (_, _) => OnChanged();
        install.Click += (_, _) => installFfmpeg();
        FfmpegInstaller.Changed += InstallChanged;
    }

    public bool FolderIsValid => folder.Text.Trim() == "" || Path.IsPathFullyQualified(folder.Text.Trim());

    public override void Apply(Settings s)
    {
        s.Encoder = (Encoder)encoder.SelectedIndex;
        s.RateControl = (RateControl)rate.SelectedIndex;
        s.Quality = quality.Value;
        s.BitrateKbps = (int)bitrate.Value;
        s.Preset = (EncoderPreset)preset.SelectedIndex;
        s.Fps = Settings.FrameRates[fps.SelectedIndex];
        s.MaxHeight = Settings.Heights[height.SelectedIndex];
        s.DrawCursor = cursor.Checked;
        s.CopyWhenDone = copy.Checked;
        if (folder.Text.Trim() != "") s.OutputFolder = folder.Text.Trim();
        s.FfmpegPath = ffmpeg.Text.Trim();
        s.ShowAdvanced = advanced.Checked;
        s.ExtraArguments = extra.Text.Trim();
    }

    public override void RefreshView()
    {
        quality.Enabled = rate.SelectedIndex == (int)RateControl.Quality;
        bitrate.Enabled = !quality.Enabled;
        qualityText.Text = $"{quality.Value}: " + quality.Value switch
        {
            <= 20 => "near lossless, large files",
            <= 25 => "high quality",
            <= 30 => "good quality, small files",
            _ => "smallest files, visible loss"
        };

        var now = current();
        bool missing = now.FindFfmpeg() == null;
        install.Visible = missing;
        install.Enabled = !FfmpegInstaller.Running;
        installText.Visible = missing || FfmpegInstaller.Running;
        installText.Text = FfmpegInstaller.Running || FfmpegInstaller.Failed ? FfmpegInstaller.Message
            : now.FfmpegPath != "" ? "There is no file at this path." : "FFmpeg was not found. Recording needs it.";

        extra.Visible = extraLabel.Visible = command.Visible = commandLabel.Visible = advanced.Checked;
        if (advanced.Checked) command.Text = DescribeCommand(now);
    }

    static string DescribeCommand(Settings s)
    {
        try
        {
            return CommandLine.Describe(s.FindFfmpeg(),
                RecordingCommand.Build(s, Screen.PrimaryScreen!.Bounds, Path.Combine(s.OutputFolder, "<name>.mp4")));
        }
        catch (InvalidOperationException e) { return e.Message; }
    }

    static string[] EncoderNames(string? ffmpeg)
    {
        string Option(Encoder e, string note = "") =>
            Encoders.Name(e) + (Encoders.Works(ffmpeg, e) == false ? " (not available on this PC)" : note);
        const string hevc = " (smaller, some apps can't play it)";
        bool tested = Encoders.Works(ffmpeg, Encoder.NvencH264) != null && Encoders.Works(ffmpeg, Encoder.AmfH264) != null;
        return
        [
            tested ? $"Automatic ({Encoders.Name(Encoders.Plan(Encoder.Auto, ffmpeg, false)[0].Encoder)} on this PC)" : "Automatic",
            Option(Encoder.NvencH264), Option(Encoder.NvencHevc, hevc),
            Option(Encoder.AmfH264), Option(Encoder.AmfHevc, hevc),
            "x264 (uses the CPU, works on any PC)"
        ];
    }

    // any thread
    void InstallChanged()
    {
        if (!IsHandleCreated || IsDisposed) return;
        BeginInvoke(() =>
        {
            bool finished = wasInstalling && !FfmpegInstaller.Running;
            wasInstalling = FfmpegInstaller.Running;
            if (finished && File.Exists(Path.Combine(AppContext.BaseDirectory, "ffmpeg.exe")) && !File.Exists(ffmpeg.Text.Trim()))
            {
                ffmpeg.Text = "";
                WrongPathCleared?.Invoke();
            }
            RefreshView();
        });
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) FfmpegInstaller.Changed -= InstallChanged;
        base.Dispose(disposing);
    }
}
