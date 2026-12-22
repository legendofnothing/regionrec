using System.Diagnostics;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace RegionRec;

// installs the latest GitHub release over this exe; it runs from the next start
static class Updater
{
    public static string Api = "https://api.github.com/repos/legendofnothing/regionrec/releases/latest";
    public const string UpdatedArgument = "--updated";

#if PORTABLE
    const string AssetName = "RegionRec_portable.exe";
#else
    const string AssetName = "RegionRec.exe";
#endif

    // the path it started from, even after it gets renamed
    static readonly string Exe = Environment.ProcessPath!;
    static string Folder => Path.GetDirectoryName(Exe)!;

    public static readonly Version Current = Normalize(typeof(Updater).Assembly.GetName().Version ?? new Version());

    public static bool Busy { get; private set; }
    public static Version? Installed { get; private set; } // waiting for a restart

    public record Result(bool Updated, string Message);

    public static async Task<Result> Run(Action<string> status)
    {
        if (Busy) return new(false, "Already checking for updates.");
        Busy = true;
        try
        {
            using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(20), MaxResponseContentBufferSize = 8 << 20 };
            http.DefaultRequestHeaders.UserAgent.ParseAdd("RegionRec");
            status("Checking for updates...");
            var (latest, url, hash) = await Locate(http).ConfigureAwait(false);
            if (latest <= (Installed ?? Current)) return new(false, $"RegionRec is up to date ({Show(Installed ?? Current)}).");

            // named by checksum so only the same file resumes
            var part = Path.Combine(Folder, $"RegionRec-{hash[..16]}.exe.part");
            await FfmpegInstaller.Download(http, url, part, "GitHub", $"RegionRec {Show(latest)}", status).ConfigureAwait(false);
            status("Checking the update...");
            try { await Swap(part, hash).ConfigureAwait(false); }
            catch (InvalidDataException) { File.Delete(part); throw; }
            foreach (var f in Directory.GetFiles(Folder, "RegionRec-*.exe.part")) File.Delete(f);
            Installed = latest;
            return new(true, $"RegionRec {Show(latest)} is installed. Restart to use it.");
        }
        catch (Exception e) when (e is HttpRequestException or IOException or InvalidDataException
            or OperationCanceledException or UnauthorizedAccessException or JsonException or KeyNotFoundException or InvalidOperationException)
        {
            var reason = e switch
            {
                OperationCanceledException => "GitHub did not respond.",
                UnauthorizedAccessException => $"RegionRec can't write to its folder ({Folder}). Download the new version from GitHub instead.",
                _ => e.Message
            };
            return new(false, $"Could not update: {reason}");
        }
        finally { Busy = false; }
    }

    static async Task<(Version Latest, string Url, string Hash)> Locate(HttpClient http)
    {
        using var json = JsonDocument.Parse(await http.GetStringAsync(Api).ConfigureAwait(false));
        var root = json.RootElement;
        var tag = root.GetProperty("tag_name").GetString() ?? "";
        if (!Version.TryParse(tag.TrimStart('v', 'V'), out var latest)) throw new InvalidDataException($"the latest release ({tag}) has no version number");
        var asset = root.GetProperty("assets").EnumerateArray().FirstOrDefault(a => a.GetProperty("name").GetString() == AssetName);
        if (asset.ValueKind == JsonValueKind.Undefined) throw new InvalidDataException($"release {tag} has no {AssetName}");
        var url = asset.GetProperty("browser_download_url").GetString() ?? "";
        var hash = asset.TryGetProperty("digest", out var d) ? (d.GetString() ?? "").Replace("sha256:", "") : "";
        // https only, loopback is for tests
        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri) || !(uri.IsLoopback || (uri.Scheme == Uri.UriSchemeHttps && uri.Host == "github.com")))
            throw new InvalidDataException("unexpected download address");
        if (!Regex.IsMatch(hash, "^[0-9a-fA-F]{64}$")) throw new InvalidDataException($"release {tag} has no checksum for {AssetName}");
        return (Normalize(latest), url, hash.ToLowerInvariant());
    }

    // a running exe can be renamed but not overwritten
    static async Task Swap(string part, string hash)
    {
        // checked in memory so the file can't change after the check
        var bytes = await File.ReadAllBytesAsync(part).ConfigureAwait(false);
        if (!Convert.ToHexString(SHA256.HashData(bytes)).Equals(hash, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("the download was damaged (checksum mismatch)");
        if (bytes.Length < 2 || bytes[0] != 'M' || bytes[1] != 'Z') throw new InvalidDataException("the download is not a program");

        // unique name, an earlier .old may still be running
        var old = $"{Exe}.{Guid.NewGuid():N}.old";
        File.Move(Exe, old);
        try { await File.WriteAllBytesAsync(Exe, bytes).ConfigureAwait(false); }
        catch
        {
            File.Delete(Exe);
            File.Move(old, Exe);
            throw;
        }
    }

    // old copies from earlier updates, once nothing runs them
    public static void CleanUp()
    {
        try
        {
            foreach (var f in Directory.GetFiles(Folder, Path.GetFileName(Exe) + ".*.old"))
            {
                try { File.Delete(f); }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException) { } // still running
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }

    public static void Restart(bool hidden)
    {
        var start = new ProcessStartInfo(Exe) { UseShellExecute = false };
        start.ArgumentList.Add(UpdatedArgument);
        if (hidden) start.ArgumentList.Add(Startup.TrayArgument);
        Process.Start(start)?.Dispose();
    }

    static Version Normalize(Version v) => new(v.Major, v.Minor, Math.Max(v.Build, 0));

    static string Show(Version v) => v.ToString(3);
}
