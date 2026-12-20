using System.Collections.Concurrent;
using System.ComponentModel;
using System.Diagnostics;

namespace RegionRec;

// Direct = frames stay on the GPU
sealed record Attempt(Encoder Encoder, bool Direct);

static class Encoders
{
    static readonly Encoder[] Hardware = [Encoder.NvencH264, Encoder.NvencHevc, Encoder.AmfH264, Encoder.AmfHevc];
    static readonly Encoder[] Automatic = [Encoder.NvencH264, Encoder.AmfH264, Encoder.X264]; // H.264 plays everywhere

    static readonly ConcurrentDictionary<(string Ffmpeg, Encoder Encoder), bool> tested = new();
    static readonly ConcurrentDictionary<string, bool> directFails = new();

    public static string FfmpegName(Encoder e) => e switch
    {
        Encoder.NvencH264 => "h264_nvenc",
        Encoder.NvencHevc => "hevc_nvenc",
        Encoder.AmfH264 => "h264_amf",
        Encoder.AmfHevc => "hevc_amf",
        _ => "libx264"
    };

    public static string Name(Encoder e) => e switch
    {
        Encoder.Auto => "Automatic",
        Encoder.NvencH264 => "NVIDIA H.264",
        Encoder.NvencHevc => "NVIDIA HEVC",
        Encoder.AmfH264 => "AMD H.264",
        Encoder.AmfHevc => "AMD HEVC",
        _ => "x264 (CPU)"
    };

    // null = not tested yet
    public static bool? Works(string? ffmpeg, Encoder e) =>
        e is Encoder.X264 or Encoder.Auto ? true : ffmpeg != null && tested.TryGetValue((ffmpeg, e), out bool ok) ? ok : null;

    // x264 always last, it works on anything
    public static List<Attempt> Plan(Encoder chosen, string? ffmpeg, bool scaled)
    {
        IEnumerable<Encoder> order = chosen switch
        {
            Encoder.Auto => Automatic,
            Encoder.X264 => [Encoder.X264],
            _ => Automatic.Prepend(chosen).Distinct()
        };
        var plan = new List<Attempt>();
        foreach (var e in order.Where(e => Works(ffmpeg, e) != false))
        {
            // some laptops use another GPU for the screen, direct fails there
            bool direct = e is Encoder.NvencH264 or Encoder.NvencHevc && !scaled && !(ffmpeg != null && directFails.ContainsKey(ffmpeg));
            if (direct) plan.Add(new(e, true));
            plan.Add(new(e, false));
        }
        return plan;
    }

    public static void DirectFailed(string ffmpeg) => directFails[ffmpeg] = true;

    public static Task Test(string? ffmpeg) => ffmpeg == null ? Task.CompletedTask : Task.WhenAll(Hardware
        .Where(e => !tested.ContainsKey((ffmpeg, e)))
        .Select(async e => { if (await Encodes(ffmpeg, FfmpegName(e)) is { } ok) tested[(ffmpeg, e)] = ok; }));

    static async Task<bool?> Encodes(string ffmpeg, string encoder)
    {
        try
        {
            using var p = new Process
            {
                StartInfo = new ProcessStartInfo(ffmpeg,
                    $"-v quiet -nostdin -f lavfi -i color=s=640x360:r=30 -frames:v 3 -pix_fmt yuv420p -c:v {encoder} -f null -")
                { UseShellExecute = false, CreateNoWindow = true }
            };
            p.Start();
            Native.TieToThisProcess(p);
            using var limit = new CancellationTokenSource(TimeSpan.FromSeconds(10));
            try { await p.WaitForExitAsync(limit.Token).ConfigureAwait(false); }
            catch (OperationCanceledException) { p.Kill(); return false; } // hangs = broken
            return p.ExitCode == 0;
        }
        catch (Exception e) when (e is Win32Exception or InvalidOperationException) { return null; }
    }
}
