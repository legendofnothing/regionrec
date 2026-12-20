using Microsoft.Win32;

namespace RegionRec;

// Windows stores this one, not settings.json
static class Startup
{
    const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    const string ApprovedKey = @"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run"; // on/off from Task Manager
    public const string TrayArgument = "--tray";

    public static string Name = "RegionRec";

    static string Command => $"\"{Environment.ProcessPath}\" {TrayArgument}";

    public static bool IsOn
    {
        get
        {
            using var run = Registry.CurrentUser.OpenSubKey(RunKey);
            if (run?.GetValue(Name) == null) return false;
            using var approved = Registry.CurrentUser.OpenSubKey(ApprovedKey);
            return approved?.GetValue(Name) is not byte[] { Length: > 0 } state || (state[0] & 1) == 0; // odd = off
        }
    }

    public static void Set(bool on)
    {
        if (on && Command.Length > 260) throw new IOException("The app's folder path is too long for Windows to start it at login.");
        using var run = Registry.CurrentUser.CreateSubKey(RunKey);
        if (on) run.SetValue(Name, Command); else run.DeleteValue(Name, false);
        using var approved = Registry.CurrentUser.OpenSubKey(ApprovedKey, true);
        approved?.DeleteValue(Name, false);
    }

    // app got moved, update the path
    public static void FollowMove()
    {
        using var run = Registry.CurrentUser.OpenSubKey(RunKey, true);
        if (run?.GetValue(Name) is string old && !File.Exists(old.Split('"', StringSplitOptions.RemoveEmptyEntries).FirstOrDefault() ?? ""))
            run.SetValue(Name, Command);
    }
}
