namespace RegionRec;

sealed class AudioTab : SettingsTab
{
    readonly CheckBox system, microphone;
    readonly ComboBox bitrate;

    public AudioTab(Settings s) : base("Audio")
    {
        system = Check("Record system sound (what you hear)", s.RecordSystemSound);
        microphone = Check("Record microphone", s.RecordMicrophone);
        bitrate = Combo([.. Settings.AudioBitrates.Select(b => $"{b} kbps")], Array.IndexOf(Settings.AudioBitrates, s.AudioBitrate));

        Row("Sound", system);
        Row("", microphone);
        Row("Sound quality", bitrate);
        Row("", Note("Uses the default devices chosen in Windows. With both ticked, they are mixed together."));

        system.CheckedChanged += (_, _) => OnChanged();
        microphone.CheckedChanged += (_, _) => OnChanged();
        bitrate.SelectedIndexChanged += (_, _) => OnChanged();
    }

    public override void Apply(Settings s)
    {
        s.RecordSystemSound = system.Checked;
        s.RecordMicrophone = microphone.Checked;
        s.AudioBitrate = Settings.AudioBitrates[bitrate.SelectedIndex];
    }

    public override void RefreshView() => bitrate.Enabled = system.Checked || microphone.Checked;
}
