using System.IO.Compression;
using System.Net;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace RegionRec;

// tries each source, resumes, checks the SHA-256
static class FfmpegInstaller
{
    // no Pattern = direct zip, otherwise a GitHub release
    public record Source(string Name, string Url, string? Pattern = null);

    // 2nd is gyan.dev's own mirror, same file so it can resume
    public static Source[] Sources =
    [
        new("gyan.dev", "https://www.gyan.dev/ffmpeg/builds/ffmpeg-release-essentials.zip"),
        new("GitHub (gyan.dev mirror)", "https://api.github.com/repos/GyanD/codexffmpeg/releases/latest", @"^ffmpeg-([\d.]+)-essentials_build\.zip$"),
        new("GitHub (BtbN)", "https://api.github.com/repos/BtbN/FFmpeg-Builds/releases/latest", @"^ffmpeg-n([\d.]+)-latest-win64-gpl-\1\.zip$")
    ];

    const long MaxDownload = 500L << 20, MaxExe = 1L << 30;

    public static TimeSpan ReconnectDelay = TimeSpan.FromSeconds(2);

    public static bool Running { get; private set; }
    public static bool Failed { get; private set; }
    public static string Message { get; private set; } = "";
    public static event Action? Changed;

    public static async Task<bool> Run()
    {
        if (Running) return false;
        Running = true;
        Report("Looking for FFmpeg...");
        string? error = null;
        try { await Install(AppContext.BaseDirectory, Report); }
        catch (Exception e) when (IsExpected(e)) { error = e.Message; }
        Running = false;
        Failed = error != null;
        Report(error ?? "FFmpeg installed. Ready to record.");
        return error == null;
    }

    static void Report(string message)
    {
        Message = message;
        Changed?.Invoke();
    }

    static bool IsExpected(Exception e) => e is HttpRequestException or IOException or InvalidDataException
        or OperationCanceledException or UnauthorizedAccessException or JsonException;

    public static long UnfinishedBytes(string folder) =>
        Parts(folder).Select(f => new FileInfo(f).Length).DefaultIfEmpty().Max();

    static string[] Parts(string folder) => Directory.GetFiles(folder, "ffmpeg-*.zip.part");

    public static async Task Install(string folder, Action<string> status)
    {
        using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(20), MaxResponseContentBufferSize = 8 << 20 };
        http.DefaultRequestHeaders.UserAgent.ParseAdd("RegionRec");
        var problems = new List<string>();
        foreach (var source in Sources)
        {
            try
            {
                status($"Connecting to {source.Name}...");
                var (url, hash) = await Locate(http, source).ConfigureAwait(false);
                // named by checksum so only the same file resumes
                var part = Path.Combine(folder, $"ffmpeg-{hash[..16]}.zip.part");
                await Download(http, url, part, source.Name, "FFmpeg", status).ConfigureAwait(false);
                status("Checking and installing FFmpeg...");
                try { await Unpack(part, hash, folder).ConfigureAwait(false); }
                catch (InvalidDataException) { File.Delete(part); throw; }
                foreach (var f in Parts(folder)) File.Delete(f);
                return;
            }
            catch (Exception e) when (IsExpected(e))
            {
                problems.Add($"{source.Name}: {(e is OperationCanceledException ? "no response" : e.Message)}");
            }
        }
        long kept = UnfinishedBytes(folder) / 1048576;
        throw new IOException("FFmpeg could not be installed."
            + (kept > 0 ? $" {kept} MB is kept, so trying again continues from there." : "")
            + "\n" + string.Join("\n", problems));
    }

    public static async Task<(string Url, string Hash)> Locate(HttpClient http, Source source)
    {
        string url = source.Url, hash;
        if (source.Pattern == null)
            hash = (await http.GetStringAsync(url + ".sha256").ConfigureAwait(false)).Trim().Split(' ')[0];
        else
        {
            using var json = JsonDocument.Parse(await http.GetStringAsync(url).ConfigureAwait(false));
            if (!json.RootElement.TryGetProperty("assets", out var assets)) throw new InvalidDataException("no files listed");
            var best = assets.EnumerateArray()
                .Select(a => (Asset: a, Match: Regex.Match(a.GetProperty("name").GetString()!, source.Pattern)))
                .Where(x => x.Match.Success)
                .OrderByDescending(x => Version.TryParse(x.Match.Groups[1].Value, out var v) ? v : new Version())
                .Select(x => x.Asset).FirstOrDefault();
            if (best.ValueKind == JsonValueKind.Undefined) throw new InvalidDataException("no suitable file listed");
            url = best.GetProperty("browser_download_url").GetString()!;
            hash = best.TryGetProperty("digest", out var d) ? (d.GetString() ?? "").Replace("sha256:", "") : "";
        }
        if (!IsTrusted(source, url)) throw new InvalidDataException("unexpected download address");
        if (!Regex.IsMatch(hash, "^[0-9a-fA-F]{64}$")) throw new InvalidDataException("no checksum published");
        return (url, hash.ToLowerInvariant());
    }

    // https only, loopback is for tests
    static bool IsTrusted(Source source, string url)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri)) return false;
        var host = source.Pattern == null ? new Uri(source.Url).Host : "github.com";
        return uri.IsLoopback || (uri.Scheme == Uri.UriSchemeHttps && uri.Host == host);
    }

    // keep reconnecting while it makes progress
    // what = shown in the status, like "FFmpeg"
    public static async Task Download(HttpClient http, string url, string part, string name, string what, Action<string> status)
    {
        while (true)
        {
            long before = Size(part);
            try { await Continue(http, url, part, name, what, status).ConfigureAwait(false); return; }
            catch (Exception e) when (e is HttpRequestException or IOException or OperationCanceledException)
            {
                if (Size(part) <= before) throw;
                status($"Connection to {name} lost, reconnecting...");
                await Task.Delay(ReconnectDelay).ConfigureAwait(false);
            }
        }
    }

    static long Size(string file) => File.Exists(file) ? new FileInfo(file).Length : 0;

    static async Task Continue(HttpClient http, string url, string part, string name, string what, Action<string> status)
    {
        long done = Size(part);
        using var request = new HttpRequestMessage(HttpMethod.Get, url);
        if (done > 0) request.Headers.Range = new RangeHeaderValue(done, null);
        using var response = await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead).ConfigureAwait(false);
        if (done > 0 && response.StatusCode == HttpStatusCode.RequestedRangeNotSatisfiable) return; // already complete
        response.EnsureSuccessStatusCode();
        bool append = response.StatusCode == HttpStatusCode.PartialContent && response.Content.Headers.ContentRange?.From == done;
        if (!append) done = 0; // no resume support, start over

        long total = done + (response.Content.Headers.ContentLength ?? 0);
        if (total > MaxDownload) throw new InvalidDataException("the download is far larger than expected");
        int shown = -1;
        await using var from = await response.Content.ReadAsStreamAsync().ConfigureAwait(false);
        await using var to = new FileStream(part, append ? FileMode.Append : FileMode.Create, FileAccess.Write, FileShare.Read);
        var buffer = new byte[1 << 17];
        while (true)
        {
            using var stalled = new CancellationTokenSource(TimeSpan.FromSeconds(20));
            int n = await from.ReadAsync(buffer, stalled.Token).ConfigureAwait(false);
            if (n == 0) return;
            await to.WriteAsync(buffer.AsMemory(0, n)).ConfigureAwait(false);
            done += n;
            if (done > MaxDownload) throw new InvalidDataException("the download is far larger than expected");
            int percent = total > 0 ? (int)(done * 100 / total) : 0;
            if (percent == shown) continue;
            shown = percent;
            status($"Downloading {what} from {name}: {percent}% of {total / 1048576} MB");
        }
    }

    static async Task Unpack(string zip, string hash, string folder)
    {
        var exe = Path.Combine(folder, "ffmpeg.exe.part");
        try
        {
            // keep it open so it can't be swapped after the check
            await using var file = new FileStream(zip, FileMode.Open, FileAccess.Read, FileShare.Read);
            var actual = Convert.ToHexString(await SHA256.HashDataAsync(file).ConfigureAwait(false));
            if (!actual.Equals(hash, StringComparison.OrdinalIgnoreCase)) throw new InvalidDataException("the download was damaged (checksum mismatch)");

            file.Position = 0;
            using (var archive = new ZipArchive(file, ZipArchiveMode.Read, leaveOpen: true))
            {
                var entry = archive.Entries.FirstOrDefault(e => e.Name.Equals("ffmpeg.exe", StringComparison.OrdinalIgnoreCase))
                    ?? throw new InvalidDataException("the download does not contain ffmpeg.exe");
                if (entry.Length > MaxExe) throw new InvalidDataException("ffmpeg.exe is far larger than expected");
                entry.ExtractToFile(exe, true); // ignore the path in the zip
            }
            File.Move(exe, Path.Combine(folder, "ffmpeg.exe"), true);
        }
        finally { File.Delete(exe); }
    }
}