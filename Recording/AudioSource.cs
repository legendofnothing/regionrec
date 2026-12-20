using System.Diagnostics;
using System.Runtime.InteropServices;

namespace RegionRec;

// silence sends no data, so place packets by their time
sealed class AudioSource(bool microphone) : IDisposable
{
    public const int Rate = 48000, Channels = 2;
    const int Capacity = Rate * 10; // 10 s

    readonly float[] ring = new float[Capacity * Channels];
    long next = long.MinValue;
    long read;

    Wasapi.IMMDeviceEnumerator? enumerator;
    Wasapi.IAudioClient? client;
    Wasapi.IAudioCaptureClient? capture;
    string? deviceId;
    long retryAt, checkAt;

    public bool Opened { get; private set; }

    // 100 ns, same as the packets
    public static long Now => (long)(Stopwatch.GetTimestamp() * (10_000_000.0 / Stopwatch.Frequency));

    public unsafe void Poll(long start)
    {
        FollowDefaultDevice();
        if (capture == null) return;
        while (true)
        {
            int hr = capture.GetNextPacketSize(out uint waiting);
            if (hr >= 0 && waiting == 0) return;
            IntPtr data = 0; uint frames = 0, flags = 0; ulong time = 0;
            if (hr >= 0) hr = capture.GetBuffer(out data, out frames, out flags, out _, out time);
            if (hr < 0) { Close(); return; } // device changed, reopens soon
            if (frames == 0) return;

            long when = (flags & Wasapi.TimestampError) != 0 ? Now - frames * 10_000_000L / Rate : (long)time;
            long position = (long)((when - start) * (Rate / 10_000_000.0));
            // small gap = jitter, big gap = silence
            if (next == long.MinValue || Math.Abs(position - next) > Rate / 20) next = position;
            if ((flags & Wasapi.Silent) == 0) Store(new ReadOnlySpan<float>((void*)data, (int)frames * Channels));
            next += frames;
            capture.ReleaseBuffer(frames);
        }
    }

    void Store(ReadOnlySpan<float> samples)
    {
        for (int i = 0; i < samples.Length / Channels; i++)
        {
            long at = next + i;
            if (at < read || at >= read + Capacity) continue;
            int slot = (int)(at % Capacity) * Channels;
            ring[slot] = samples[i * Channels];
            ring[slot + 1] = samples[i * Channels + 1];
        }
    }

    public void MixInto(Span<float> buffer)
    {
        for (int i = 0; i < buffer.Length / Channels; i++, read++)
        {
            int slot = (int)(read % Capacity) * Channels;
            buffer[i * Channels] += ring[slot];
            buffer[i * Channels + 1] += ring[slot + 1];
            ring[slot] = ring[slot + 1] = 0;
        }
    }

    // follows the default device
    void FollowDefaultDevice()
    {
        long now = Now;
        if (client == null ? now < retryAt : now < checkAt) return;
        checkAt = now + 10_000_000;     // 1 s
        retryAt = now + 5_000_000;      // 0.5 s
        enumerator ??= Wasapi.CreateEnumerator();
        if (enumerator.GetDefaultAudioEndpoint(microphone ? Wasapi.Capture : Wasapi.Render, 0, out var device) < 0 || device == null) return;
        try
        {
            if (device.GetId(out var id) < 0 || (client != null && id == deviceId)) return;
            Close();
            if (Open(device)) deviceId = id; else Close();
        }
        finally { Marshal.ReleaseComObject(device); }
    }

    bool Open(Wasapi.IMMDevice device)
    {
        if (device.Activate(Wasapi.AudioClientId, 23, 0, out var activated) < 0) return false; // CLSCTX_ALL
        client = (Wasapi.IAudioClient)activated!;
        uint flags = Wasapi.ConvertFormat | (microphone ? 0 : Wasapi.Loopback);
        if (client.Initialize(0, flags, 5_000_000, 0, Wasapi.WaveFormat.Float(Rate, Channels), 0) < 0) return false;
        if (client.GetService(Wasapi.CaptureClientId, out var service) < 0) return false;
        capture = (Wasapi.IAudioCaptureClient)service!;
        if (client.Start() < 0) return false;
        next = long.MinValue;
        return Opened = true;
    }

    void Close()
    {
        client?.Stop();
        if (capture != null) Marshal.ReleaseComObject(capture);
        if (client != null) Marshal.ReleaseComObject(client);
        capture = null;
        client = null;
        deviceId = null;
    }

    public void Dispose()
    {
        Close();
        if (enumerator != null) Marshal.ReleaseComObject(enumerator);
        enumerator = null;
    }
}
