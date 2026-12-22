using System.Globalization;
using System.Text.RegularExpressions;

namespace RegionRec;

static partial class FileNames
{
    public const string Default = "%pn_%y-%mo-%d_%h-%mi-%s";

    // some calendars would change the year
    static readonly CultureInfo Plain = CultureInfo.InvariantCulture;

    public static readonly (string Code, string Meaning)[] Codes =
    [
        ("%pn", "Program name"), ("%t", "Window title"),
        ("%y", "Year"), ("%mo", "Month"), ("%d", "Day"),
        ("%h", "Hour"), ("%mi", "Minute"), ("%s", "Second"), ("%ms", "Millisecond"),
        ("%ra{10}", "Random letters and digits"), ("%width", "Width"), ("%height", "Height")
    ];

    [GeneratedRegex(@"%(pn|mo|mi|ms|ra(?:\{(\d{1,2})\})?|width|height|y|d|h|s|t)")]
    private static partial Regex Code();

    public static string Build(string pattern, DateTime time, Size size, SourceWindow window)
    {
        var name = Clean(Code().Replace(pattern, m => m.Groups[1].Value switch
        {
            "pn" => window.Process,
            "t" => window.Title.Length > 60 ? window.Title[..60] : window.Title,
            "y" => time.ToString("yyyy", Plain),
            "mo" => time.ToString("MM", Plain),
            "d" => time.ToString("dd", Plain),
            "h" => time.ToString("HH", Plain),
            "mi" => time.ToString("mm", Plain),
            "s" => time.ToString("ss", Plain),
            "ms" => time.ToString("fff", Plain),
            "width" => size.Width.ToString(),
            "height" => size.Height.ToString(),
            _ => Random(m.Groups[2].Success ? int.Parse(m.Groups[2].Value, Plain) : 1)
        }));
        return name != "" ? name : time.ToString("yyyy-MM-dd_HH-mm-ss", Plain);
    }

    public static string Unique(string folder, string name, string extension = ".mp4")
    {
        var path = Path.Combine(folder, name + extension);
        for (int i = 2; File.Exists(path); i++) path = Path.Combine(folder, $"{name} ({i}){extension}");
        return path;
    }

    static string Random(int length) =>
        System.Security.Cryptography.RandomNumberGenerator.GetString("ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789", length);

    static string Clean(string name)
    {
        var invalid = Path.GetInvalidFileNameChars();
        // hidden characters can fake a name
        var text = string.Concat(name.Where(c => char.GetUnicodeCategory(c) != UnicodeCategory.Format).Select(c => invalid.Contains(c) ? '_' : c));
        if (text.Length > 150) text = text[..150];
        text = text.TrimStart('_', '-', ' ').TrimEnd('.', ' ', '_', '-');
        return DeviceName().IsMatch(text) ? "_" + text : text;
    }

    // reserved by Windows
    [GeneratedRegex(@"^(con|prn|aux|nul|com\d|lpt\d)(\..*)?$", RegexOptions.IgnoreCase)]
    private static partial Regex DeviceName();
}
