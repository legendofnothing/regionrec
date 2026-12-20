using System.Globalization;

namespace RegionRec;

static class RecordingCommand
{
    // NVENC minimum is about 145x49
    public static readonly Size MinSize = new(160, 64);

    public static bool IsScaled(Settings s, Rectangle area) => s.MaxHeight > 0 && (area.Height & ~1) > s.MaxHeight;

    public static List<string> Build(Settings s, Rectangle area, string path) =>
        Build(s, area, path, Encoders.Plan(s.Encoder, s.FindFfmpeg(), IsScaled(s, area))[0], s.RecordsAudio ? "<sound from RegionRec>" : null);

    public static List<string> Build(Settings s, Rectangle area, string path, Attempt attempt, string? sound = null)
    {
        var screen = Screen.FromRectangle(area);
        int output = Native.FindOutputIndex(screen.DeviceName);
        if (output < 0) throw new InvalidOperationException($"{screen.DeviceName} is not on the main graphics card.");

        area.Intersect(screen.Bounds);
        int w = area.Width & ~1, h = area.Height & ~1; // has to be even
        if (w < MinSize.Width || h < MinSize.Height)
            throw new InvalidOperationException($"The area must be at least {MinSize.Width} x {MinSize.Height}.");

        int outW = w, outH = h;
        if (s.MaxHeight > 0 && h > s.MaxHeight)
        {
            outH = s.MaxHeight & ~1;
            outW = Math.Max(MinSize.Width, (int)Math.Round(w * (double)outH / h / 2) * 2);
        }

        var source = $"ddagrab=output_idx={output}:framerate={s.Fps}:draw_mouse={(s.DrawCursor ? 1 : 0)}" +
                     $":video_size={w}x{h}:offset_x={area.X - screen.Bounds.X}:offset_y={area.Y - screen.Bounds.Y}";

        var encoder = attempt.Encoder;
        bool amd = encoder is Encoder.AmfH264 or Encoder.AmfHevc;
        // NVENC outputs BT.601, so label it that. FFmpeg 9 gets it wrong
        bool onGpu = attempt.Direct && outW == w && outH == h;
        source += onGpu
            ? ",setparams=colorspace=smpte170m:range=tv:color_primaries=bt709:color_trc=bt709"
            : $",hwdownload,format=bgra,scale={outW}:{outH}:flags=bicubic:out_color_matrix=bt709:out_range=tv,format={(amd ? "nv12" : "yuv420p")}";

        var a = new List<string>
        {
            "-hide_banner", "-loglevel", "error", "-nostats", "-progress", "pipe:1", "-stats_period", "0.5",
            "-f", "lavfi", "-i", source
        };
        void Add(params string[] args) => a.AddRange(args);
        string N(int n) => n.ToString(CultureInfo.InvariantCulture);

        if (sound != null) // keep after the video input, for sync
            Add("-probesize", "32", "-analyzeduration", "0",
                "-f", "f32le", "-ar", N(AudioSource.Rate), "-ac", N(AudioSource.Channels), "-i", sound,
                "-map", "0:v", "-map", "1:a", "-c:a", "aac", "-b:a", $"{s.AudioBitrate}k");
        Add("-c:v", Encoders.FfmpegName(encoder));
        if (encoder == Encoder.X264)
        {
            Add("-preset", s.Preset switch
            {
                EncoderPreset.Fast => "veryfast",
                EncoderPreset.Best => "medium",
                _ => "faster"
            });
            if (s.RateControl == RateControl.Quality) Add("-crf", N(s.Quality));
        }
        else if (amd)
        {
            Add("-usage", "transcoding", "-quality", s.Preset switch
            {
                EncoderPreset.Fast => "speed",
                EncoderPreset.Best => "quality",
                _ => "balanced"
            });
            // most compatible
            if (s.RateControl == RateControl.Quality) Add("-rc", "cqp", "-qp_i", N(s.Quality), "-qp_p", N(s.Quality));
            else Add("-rc", "vbr_peak");
        }
        else
        {
            Add("-preset", s.Preset switch
                {
                    EncoderPreset.Fast => "p3",
                    EncoderPreset.Best => "p7",
                    _ => "p5"
                },
                "-tune", "hq", "-rc", "vbr", "-spatial-aq", "1", "-temporal-aq", "1", "-rc-lookahead", "20");
            if (encoder == Encoder.NvencH264) Add("-bf", "3");
            if (s.RateControl == RateControl.Quality) Add("-cq", N(s.Quality), "-b:v", "0");
        }
        if (encoder is Encoder.NvencHevc or Encoder.AmfHevc) Add("-tag:v", "hvc1"); // for Apple players
        if (s.RateControl == RateControl.Bitrate)
            Add("-b:v", $"{s.BitrateKbps}k", "-maxrate", $"{s.BitrateKbps * 3 / 2}k", "-bufsize", $"{s.BitrateKbps * 2}k");

        if (!onGpu) Add("-colorspace", "bt709", "-color_primaries", "bt709", "-color_trc", "bt709", "-color_range", "tv");

        // fewer keyframes = smaller, faststart = plays before fully downloaded
        Add("-g", N(s.Fps * 5), "-movflags", "+faststart");
        a.AddRange(CommandLine.Split(s.ExtraArguments));
        Add("-f", "mp4", "-n", path); // parts don't end in .mp4
        return a;
    }

    public static List<string> BuildJoin(string list, string path, Encoder encoder)
    {
        List<string> a = ["-hide_banner", "-loglevel", "error", "-nostdin", "-y", "-f", "concat", "-safe", "0", "-i", list, "-map", "0", "-c", "copy"];
        if (encoder is Encoder.NvencHevc or Encoder.AmfHevc) a.AddRange(["-tag:v", "hvc1"]);
        a.AddRange(["-movflags", "+faststart", "-f", "mp4", path]);
        return a;
    }
}
