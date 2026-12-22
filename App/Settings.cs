using System.Text.Json;
using System.Text.Json.Serialization;

namespace RegionRec;

enum Encoder { Auto, NvencH264, NvencHevc, AmfH264, AmfHevc, X264 } // same order as the dropdown
enum RateControl { Quality, Bitrate }
enum EncoderPreset { Fast, Balanced, Best }
enum CompressSpeed { Fast, Medium, Slow, VerySlow } // x264 preset names
enum SortBy { Name, Date, Size } // same order as the columns

sealed class Settings
{
    public static readonly int[] FrameRates = [24, 30, 60, 120];
    public static readonly int[] Heights = [0, 1080, 720, 480];
    public static readonly int[] AudioBitrates = [96, 128, 160, 192];
    public const int MinQuality = 16, MaxQuality = 40, MinBitrate = 500, MaxBitrate = 100000, MinCompressQuality = 18, MaxCompressQuality = 36;
    public static readonly string DefaultFolder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyVideos), "RegionRec");

    public Encoder Encoder { get; set; } = Encoder.Auto;
    public RateControl RateControl { get; set; } = RateControl.Quality;
    public int Quality { get; set; } = 28;          // lower = better
    public int BitrateKbps { get; set; } = 6000;
    public EncoderPreset Preset { get; set; } = EncoderPreset.Balanced;
    public int Fps { get; set; } = 60;
    public int MaxHeight { get; set; }             // 0 = native
    public bool DrawCursor { get; set; } = true;
    public bool CopyWhenDone { get; set; } = true;
    public string OutputFolder { get; set; } = DefaultFolder;
    public bool RecordSystemSound { get; set; }
    public bool RecordMicrophone { get; set; }
    public int AudioBitrate { get; set; } = 160;    // kbps
    [JsonIgnore] public bool RecordsAudio => RecordSystemSound || RecordMicrophone;
    public bool Compress { get; set; }
    public int CompressQuality { get; set; } = 26;  // lower = better
    public CompressSpeed CompressSpeed { get; set; } = CompressSpeed.Slow;
    public bool CompressKeepOriginal { get; set; }
    public bool CompressAdvanced { get; set; }
    public string CompressArguments { get; set; } = "";
    public string NamePattern { get; set; } = FileNames.Default;
    public string FfmpegPath { get; set; } = "";    // empty = auto
    public Keys RegionKey { get; set; } = Keys.Control | Keys.Alt | Keys.R;
    public Keys FullScreenKey { get; set; } = Keys.Control | Keys.Alt | Keys.F;
    public Keys ScreenshotKey { get; set; } = Keys.Control | Keys.Alt | Keys.C;
    public bool StopWithStartKey { get; set; } = true;
    public Keys StopKey { get; set; } = Keys.Control | Keys.Alt | Keys.S;
    public Keys PauseKey { get; set; } = Keys.Control | Keys.Alt | Keys.P;
    public Keys AbortKey { get; set; } = Keys.Control | Keys.Alt | Keys.X;
    public SortBy SortBy { get; set; } = SortBy.Date;
    public bool SortDescending { get; set; } = true;
    public bool Thumbnails { get; set; }
    public bool CheckForUpdates { get; set; } = true;
    public bool ShowAdvanced { get; set; }
    public string ExtraArguments { get; set; } = "";

    public Settings Copy() => (Settings)MemberwiseClone();

    // ShowAdvanced is just a view toggle, ignore it
    public bool SameAs(Settings other)
    {
        var o = other.Copy();
        o.ShowAdvanced = ShowAdvanced;
        return JsonSerializer.Serialize(this, Json) == JsonSerializer.Serialize(o, Json);
    }

    static readonly JsonSerializerOptions Json = new()
    {
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter() }
    };

    // next to the exe so it stays portable
    static string FilePath => Path.Combine(AppContext.BaseDirectory, "settings.json");

    public static Settings Load()
    {
        Settings s;
        try { s = JsonSerializer.Deserialize<Settings>(File.ReadAllText(FilePath), Json) ?? new(); }
        catch (Exception e) when (e is IOException or JsonException or UnauthorizedAccessException) { s = new(); }
        s.Repair();
        return s;
    }

    // in case the file got edited or broken
    void Repair()
    {
        static T Known<T>(T value, T otherwise) where T : struct, Enum => Enum.IsDefined(value) ? value : otherwise;
        Encoder = Known(Encoder, Encoder.Auto);
        RateControl = Known(RateControl, RateControl.Quality);
        Preset = Known(Preset, EncoderPreset.Balanced);
        CompressSpeed = Known(CompressSpeed, CompressSpeed.Slow);
        SortBy = Known(SortBy, SortBy.Date);
        Quality = Math.Clamp(Quality, MinQuality, MaxQuality);
        BitrateKbps = Math.Clamp(BitrateKbps, MinBitrate, MaxBitrate);
        CompressQuality = Math.Clamp(CompressQuality, MinCompressQuality, MaxCompressQuality);
        if (!FrameRates.Contains(Fps)) Fps = 60;
        if (!Heights.Contains(MaxHeight)) MaxHeight = 0;
        if (!AudioBitrates.Contains(AudioBitrate)) AudioBitrate = 160;
        if (!Path.IsPathFullyQualified(OutputFolder ?? "")) OutputFolder = DefaultFolder;
        if (string.IsNullOrWhiteSpace(NamePattern)) NamePattern = FileNames.Default;
        FfmpegPath ??= "";
        ExtraArguments ??= "";
        CompressArguments ??= "";
    }

    // swap in a new file so a crash can't leave half of one
    public void Save()
    {
        var temp = FilePath + ".tmp";
        File.WriteAllText(temp, JsonSerializer.Serialize(this, Json));
        File.Move(temp, FilePath, true);
    }

    public string? FindFfmpeg()
    {
        // full paths only, so a random ffmpeg.exe in the current folder can't run
        if (FfmpegPath != "") return Path.IsPathFullyQualified(FfmpegPath) && File.Exists(FfmpegPath) ? FfmpegPath : null;
        return (Environment.GetEnvironmentVariable("PATH") ?? "")
            .Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(f => f.Trim('"'))
            .Where(Path.IsPathFullyQualified)
            .Prepend(AppContext.BaseDirectory)
            .Select(f => Path.Combine(f, "ffmpeg.exe"))
            .FirstOrDefault(File.Exists);
    }
}