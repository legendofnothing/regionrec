using System.Text;

namespace RegionRec;

static class CommandLine
{
    // splits on spaces, keeps "quoted parts" together
    public static List<string> Split(string text)
    {
        var result = new List<string>();
        var current = new StringBuilder();
        bool quoted = false, any = false;
        foreach (char c in text)
        {
            if (c == '"') { quoted = !quoted; any = true; }
            else if (char.IsWhiteSpace(c) && !quoted)
            {
                if (any) result.Add(current.ToString());
                current.Clear();
                any = false;
            }
            else { current.Append(c); any = true; }
        }
        if (any) result.Add(current.ToString());
        return result;
    }

    public static string Describe(string? ffmpeg, IReadOnlyList<string> args)
    {
        var text = new StringBuilder(ffmpeg ?? "ffmpeg.exe (will be downloaded)");
        for (int i = 0; i < args.Count; i++)
        {
            bool value = i > 0 && args[i - 1].StartsWith('-') && !args[i].StartsWith('-');
            text.Append(value ? " " : Environment.NewLine);
            text.Append(args[i].Contains(' ') ? $"\"{args[i]}\"" : args[i]);
        }
        return text.ToString();
    }
}
