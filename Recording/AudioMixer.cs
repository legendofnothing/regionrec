using System.IO.Pipes;
using System.Runtime.InteropServices;

namespace RegionRec;

// ffmpeg can't record system sound, so feed it through a pipe
sealed class AudioMixer : IDisposable
{
    const long Delay = 600_000; // 60 ms, lets late packets arrive

    readonly bool system, microphone;
    readonly NamedPipeServerStream pipe;
    readonly CancellationTokenSource stop = new();
    readonly Thread thread;

    public string PipePath { get; }

    public string? Problem { get; private set; }

    public AudioMixer(bool system, bool microphone)
    {
        this.system = system;
        this.microphone = microphone;
        // random name, one connection, this user only
        var name = "RegionRec-" + Guid.NewGuid().ToString("N");
        PipePath = @"\\.\pipe\" + name;
        pipe = new NamedPipeServerStream(name, PipeDirection.Out, 1, PipeTransmissionMode.Byte,
            PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly | PipeOptions.FirstPipeInstance, 0, 1 << 16);
        thread = new Thread(Run) { IsBackground = true, Name = "Audio", Priority = ThreadPriority.AboveNormal };
        thread.Start();
    }

    void Run()
    {
        var sources = new List<AudioSource>();
        try
        {
            if (system) sources.Add(new AudioSource(false));
            if (microphone) sources.Add(new AudioSource(true));
            foreach (var s in sources) s.Poll(AudioSource.Now); // open early so the start isn't cut off

            pipe.WaitForConnectionAsync(stop.Token).GetAwaiter().GetResult();
            long start = AudioSource.Now, sent = 0; // connects right after the first frame
            var buffer = new float[AudioSource.Rate / 10 * AudioSource.Channels];
            while (!stop.IsCancellationRequested)
            {
                Thread.Sleep(10);
                foreach (var s in sources) s.Poll(start);
                long due = (long)((AudioSource.Now - start - Delay) * (AudioSource.Rate / 10_000_000.0));
                while (sent < due)
                {
                    int frames = (int)Math.Min(due - sent, buffer.Length / AudioSource.Channels);
                    var part = buffer.AsSpan(0, frames * AudioSource.Channels);
                    part.Clear();
                    foreach (var s in sources) s.MixInto(part);
                    foreach (ref var sample in part) sample = Math.Clamp(sample, -1f, 1f);
                    pipe.Write(MemoryMarshal.AsBytes(part));
                    sent += frames;
                }
            }
        }
        catch (Exception e) when (e is IOException or OperationCanceledException or ObjectDisposedException) { } // ffmpeg is done
        catch (Exception e) when (e is COMException or InvalidCastException) { Problem = "Windows sound could not be used: " + e.Message; }
        finally
        {
            var missing = new List<string>();
            if (system && !(sources.Count > 0 && sources[0].Opened)) missing.Add("system sound");
            if (microphone && !(sources.Count > 0 && sources[^1].Opened)) missing.Add("the microphone");
            if (missing.Count > 0) Problem ??= $"Could not record {string.Join(" or ", missing)}. Check the device and its privacy setting in Windows.";
            foreach (var s in sources) s.Dispose();
        }
    }

    public void Dispose()
    {
        stop.Cancel();
        thread.Join(2000);
        pipe.Dispose();
    }
}
