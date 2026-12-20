using System.ComponentModel;
using System.Diagnostics;

namespace RegionRec;

// only replaces the original if the result is smaller. UI thread only
sealed class Compressor
{
    public record Job(string Path, TimeSpan Length, Settings Settings);
    // After = Before if the original was kept
    public record Result(string Path, long Before, long After, string? Error, bool Cancelled);

    const string TempSuffix = ".compressing"; // not .mp4 so the list skips it

    readonly Queue<Job> jobs = new();
    Process? process;
    bool cancelled;

    public bool Busy { get; private set; }

    public event Action<int>? Progress;
    public event Action<Result>? Finished;

    public static string NormalArguments(Settings s) =>
        $"-c:v libx264 -preset {s.CompressSpeed.ToString().ToLowerInvariant()} -crf {s.CompressQuality} -pix_fmt yuv420p";

    public static List<string> BuildArguments(Settings s, string input, string output)
    {
        bool own = s.CompressAdvanced && s.CompressArguments.Trim() != "";
        return
        [
            "-hide_banner", "-loglevel", "error", "-nostats", "-progress", "pipe:1", "-y", "-i", input,
            "-c:a", "copy", // don't re-encode sound
            .. CommandLine.Split(own ? s.CompressArguments : NormalArguments(s)),
            "-movflags", "+faststart", "-f", "mp4", output
        ];
    }

    // leftovers from a crash
    public static void CleanUp(string folder)
    {
        try { foreach (var f in Directory.GetFiles(folder, "*.mp4" + TempSuffix)) File.Delete(f); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }

    public void Add(Job job)
    {
        jobs.Enqueue(job);
        if (!Busy) _ = Work();
    }

    public void Cancel()
    {
        if (!Busy) return;
        cancelled = true;
        try { process?.Kill(); }
        catch (Exception e) when (e is InvalidOperationException or Win32Exception) { }
    }

    async Task Work()
    {
        Busy = true;
        cancelled = false;
        while (jobs.TryDequeue(out var job))
        {
            var result = await Compress(job);
            if (jobs.Count == 0) Busy = false;
            Finished?.Invoke(result);
        }
    }

    async Task<Result> Compress(Job job)
    {
        var temp = job.Path + TempSuffix;
        long before = 0;
        try
        {
            before = new FileInfo(job.Path).Length;
            string? error = cancelled ? null : await RunFfmpeg(job, temp);
            if (cancelled) return new(job.Path, before, before, null, true);
            if (error != null) return new(job.Path, before, before, error, false);

            long after = new FileInfo(temp).Length;
            if (after == 0 || after >= before) return new(job.Path, before, before, null, false);
            File.SetLastWriteTime(temp, File.GetLastWriteTime(job.Path)); // keep the date
            if (job.Settings.CompressKeepOriginal)
            {
                var original = FileNames.Unique(Path.GetDirectoryName(job.Path)!, Path.GetFileNameWithoutExtension(job.Path) + " (original)");
                File.Move(job.Path, original);
            }
            File.Move(temp, job.Path, true);
            return new(job.Path, before, after, null, false);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or Win32Exception or InvalidOperationException)
        {
            return new(job.Path, before, before, e.Message, false);
        }
        finally
        {
            try { File.Delete(temp); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        }
    }

    // null = ok
    async Task<string?> RunFfmpeg(Job job, string output)
    {
        var info = new ProcessStartInfo(job.Settings.FindFfmpeg() ?? throw new InvalidOperationException("ffmpeg.exe was not found."))
        {
            UseShellExecute = false, CreateNoWindow = true,
            RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true
        };
        foreach (var a in BuildArguments(job.Settings, job.Path, output)) info.ArgumentList.Add(a);

        using var p = new Process { StartInfo = info };
        int shown = -1;
        p.OutputDataReceived += (_, e) =>
        {
            if (e.Data == null || !e.Data.StartsWith("out_time_us=", StringComparison.Ordinal) || !long.TryParse(e.Data.AsSpan(12), out long micros)) return;
            int percent = job.Length > TimeSpan.Zero ? (int)Math.Clamp(micros / job.Length.TotalMicroseconds * 100, 0, 100) : 0;
            if (percent == shown) return;
            shown = percent;
            Progress?.Invoke(percent);
        };
        p.Start();
        process = p;
        try
        {
            Native.TieToThisProcess(p);
            try { p.PriorityClass = ProcessPriorityClass.BelowNormal; } // games go first
            catch (Exception e) when (e is InvalidOperationException or Win32Exception) { }
            p.BeginOutputReadLine();
            var errors = p.StandardError.ReadToEndAsync();
            await p.WaitForExitAsync();
            var text = (await errors).Trim();
            if (p.ExitCode == 0) return null;
            var lines = text.Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
            return lines.Length > 0 ? string.Join("\n", lines.Take(3)) : $"ffmpeg stopped unexpectedly (exit code {p.ExitCode}).";
        }
        finally { process = null; }
    }
}
