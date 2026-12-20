using System.ComponentModel;
using System.Diagnostics;
using System.Text;
using Microsoft.VisualBasic.FileIO;

namespace RegionRec;

// ffmpeg can't pause, so each pause makes a new part and they get joined at the end
sealed class Recorder
{
    enum Request { None, Pause, Stop, Abort }

    readonly Lock gate = new(); // guards request, paused, parts
    readonly Queue<string> errors = new();
    readonly ManualResetEventSlim done = new(true);
    readonly List<string> parts = [];
    Process? process;
    Request request;
    volatile bool running, paused;

    Settings settings = new();
    Rectangle area;
    string ffmpeg = "", part = "";
    Queue<Attempt> plan = new();
    Attempt current = new(Encoder.X264, false);
    string? firstError;
    bool directFailed;
    TimeSpan earlier;       // finished parts
    long earlierBytes;
    long micros, bytes;     // current part

    public string FilePath { get; private set; } = "";
    public bool IsRecording => running; // also true when paused
    public bool IsPaused => paused;
    public bool Aborted { get; private set; }
    public string? AudioProblem { get; private set; }
    public TimeSpan Length => earlier + TimeSpan.FromMicroseconds(Math.Max(0, micros));
    public Encoder Used => current.Encoder;

    // raised on worker threads
    public event Action<TimeSpan, long>? Progress;
    public event Action? PausedChanged;
    // null = ok
    public event Action<string?>? Finished;

    public void Start(Settings s, Rectangle area, SourceWindow window)
    {
        if (running) throw new InvalidOperationException("Already recording.");
        ffmpeg = s.FindFfmpeg()
            ?? throw new InvalidOperationException("ffmpeg.exe was not found. Set its path in Settings.");

        Directory.CreateDirectory(s.OutputFolder);
        FilePath = FileNames.Unique(s.OutputFolder, FileNames.Build(s.NamePattern, DateTime.Now, area.Size, window));
        settings = s.Copy();
        this.area = area;
        plan = new(Encoders.Plan(s.Encoder, ffmpeg, RecordingCommand.IsScaled(s, area)));
        current = plan.Dequeue();
        firstError = AudioProblem = null;
        directFailed = Aborted = paused = false;
        request = Request.None;
        parts.Clear();
        part = FilePath;
        earlier = TimeSpan.Zero;
        earlierBytes = 0;
        running = true; // ffmpeg can fail right away
        done.Reset();
        try { Launch(); }
        catch { running = false; done.Set(); throw; }
    }

    public void Pause()
    {
        lock (gate)
        {
            if (!running || paused || request != Request.None || micros <= 0) return; // nothing recorded yet
            request = Request.Pause;
        }
        SendQuit();
    }

    public void Resume()
    {
        string? error = null;
        lock (gate)
        {
            if (!paused) return;
            paused = false;
            request = Request.None;
            part = $"{FilePath}.part{parts.Count + 1}";
            try { Launch(); }
            catch (Exception e) when (IsExpected(e)) { error = e.Message; }
        }
        PausedChanged?.Invoke();
        if (error != null) Task.Run(() => Complete(error));
    }

    public void Stop() => End(Request.Stop);

    public void Abort() => End(Request.Abort);

    // for Windows shutdown
    public bool StopAndWait(TimeSpan limit)
    {
        Stop();
        return done.Wait(limit);
    }

    void End(Request how)
    {
        bool wasPaused;
        lock (gate)
        {
            if (!running || request is Request.Stop or Request.Abort) return;
            request = how;
            wasPaused = paused;
            paused = false;
        }
        if (wasPaused) Task.Run(() => Complete(null));
        else SendQuit();
    }

    void Launch()
    {
        micros = bytes = 0;
        lock (errors) errors.Clear();
        var audio = settings.RecordsAudio ? new AudioMixer(settings.RecordSystemSound, settings.RecordMicrophone) : null;
        var p = new Process
        {
            StartInfo = new ProcessStartInfo(ffmpeg)
            {
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardInput = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true
            }
        };
        try
        {
            foreach (var a in RecordingCommand.Build(settings, area, part, current, audio?.PipePath)) p.StartInfo.ArgumentList.Add(a);
            p.OutputDataReceived += (_, e) => ParseProgress(e.Data);
            p.ErrorDataReceived += (_, e) =>
            {
                if (string.IsNullOrWhiteSpace(e.Data)) return;
                lock (errors)
                {
                    errors.Enqueue(e.Data);
                    if (errors.Count > 8) errors.Dequeue();
                }
            };
            p.Start();
        }
        catch { audio?.Dispose(); p.Dispose(); throw; }
        Native.TieToThisProcess(p);
        process = p;
        p.BeginOutputReadLine();
        p.BeginErrorReadLine();
        _ = WaitForExit(p, audio);
        if (request != Request.None) SendQuit(); // asked while switching encoders
    }

    void SendQuit()
    {
        try { process!.StandardInput.Write('q'); process.StandardInput.Flush(); }
        catch (Exception e) when (e is IOException or InvalidOperationException) { }
    }

    async Task WaitForExit(Process p, AudioMixer? audio)
    {
        await p.WaitForExitAsync().ConfigureAwait(false);
        bool asked = request != Request.None;
        string? error = null;
        if (p.ExitCode != 0 || !asked)
            lock (errors)
                error = errors.Count > 0 ? string.Join(Environment.NewLine, errors)
                                         : $"ffmpeg stopped unexpectedly (exit code {p.ExitCode}).";
        p.Dispose();
        audio?.Dispose();

        if (error != null && micros <= 0 && parts.Count == 0) // no frames, encoder probably doesn't work
        {
            firstError ??= error; // first error is the useful one
            directFailed |= current.Direct;
            if (!asked && plan.Count > 0)
            {
                try
                {
                    File.Delete(part);
                    current = plan.Dequeue();
                    Launch();
                    return;
                }
                catch (Exception e) when (IsExpected(e)) { }
            }
            error = firstError;
        }
        else if (directFailed && !current.Direct && current.Encoder is (Encoder.NvencH264 or Encoder.NvencHevc))
            Encoders.DirectFailed(ffmpeg); // skip direct next time
        if (micros > 0) AudioProblem ??= audio?.Problem;

        bool nowPaused = false;
        lock (gate)
        {
            error = KeepPart(error != null) ?? error;
            if (error == null && request == Request.Pause) paused = nowPaused = true;
        }
        if (nowPaused) PausedChanged?.Invoke();
        else Complete(error);
    }

    string? KeepPart(bool crashed)
    {
        try
        {
            if (micros <= 0) File.Delete(part);
            else if (!crashed || parts.Count == 0 || IsReadable(part)) // a broken part would ruin the join
            {
                var kept = $"{FilePath}.part{parts.Count + 1}";
                if (part != kept) Move(part, kept);
                parts.Add(kept);
                earlier += TimeSpan.FromMicroseconds(micros);
                earlierBytes += new FileInfo(kept).Length;
            }
            micros = bytes = 0;
            return null;
        }
        catch (Exception e) when (IsExpected(e)) { return e.Message; }
    }

    void Complete(string? error)
    {
        try
        {
            if (parts.Count == 1) Move(parts[0], FilePath);
            else if (parts.Count > 1) Join();
            else error ??= "The recording was stopped before anything was recorded.";

            if (request == Request.Abort)
            {
                if (File.Exists(FilePath)) FileSystem.DeleteFile(FilePath, UIOption.OnlyErrorDialogs, RecycleOption.SendToRecycleBin);
                Aborted = true;
                error = null;
            }
        }
        catch (Exception e) when (IsExpected(e)) { error = e.Message + KeepPartsPlayable(); }
        running = false;
        done.Set();
        Finished?.Invoke(error);
    }

    bool IsReadable(string file)
    {
        using var p = Process.Start(new ProcessStartInfo(ffmpeg, ["-v", "quiet", "-nostdin", "-i", file, "-t", "0", "-f", "null", "-"])
            { UseShellExecute = false, CreateNoWindow = true })!;
        return p.WaitForExit(5000) && p.ExitCode == 0;
    }

    void Join()
    {
        var list = FilePath + ".parts.txt";
        try
        {
            File.WriteAllLines(list, parts.Select(f => $"file '{f.Replace("'", @"'\''")}'"), new UTF8Encoding(false));
            var info = new ProcessStartInfo(ffmpeg) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardError = true };
            foreach (var a in RecordingCommand.BuildJoin(list, FilePath, current.Encoder)) info.ArgumentList.Add(a);
            using var p = Process.Start(info)!;
            Native.TieToThisProcess(p);
            var problems = p.StandardError.ReadToEnd();
            p.WaitForExit();
            if (p.ExitCode != 0) throw new IOException("The parts could not be joined. " + problems.Trim());
            foreach (var f in parts) File.Delete(f);
        }
        finally { File.Delete(list); }
    }

    // join failed, keep the parts as normal files
    string KeepPartsPlayable()
    {
        try
        {
            File.Delete(FilePath);
            for (int i = 0; i < parts.Count; i++)
                if (File.Exists(parts[i]))
                    File.Move(parts[i], FileNames.Unique(Path.GetDirectoryName(FilePath)!, $"{Path.GetFileNameWithoutExtension(FilePath)} (part {i + 1})"));
            return Environment.NewLine + "The parts were kept as separate files.";
        }
        catch (Exception e) when (IsExpected(e)) { return Environment.NewLine + $"The parts are next to {FilePath}."; }
    }

    // antivirus can lock new files
    static void Move(string from, string to)
    {
        for (int tries = 0; ; tries++)
        {
            try { File.Move(from, to); return; }
            catch (Exception e) when (tries < 10 && e is (IOException or UnauthorizedAccessException)) { Thread.Sleep(100); }
        }
    }

    static bool IsExpected(Exception e) => e is IOException or UnauthorizedAccessException or InvalidOperationException
        or Win32Exception or OperationCanceledException;

    void ParseProgress(string? line)
    {
        if (line == null) return;
        int eq = line.IndexOf('=');
        if (eq < 0) return;
        var value = line.AsSpan(eq + 1);
        switch (line.AsSpan(0, eq))
        {
            case "out_time_us": if (long.TryParse(value, out long us)) micros = us; break;
            case "total_size": if (long.TryParse(value, out long size)) bytes = size; break;
            case "progress": Progress?.Invoke(Length, earlierBytes + bytes); break;
        }
    }
}
