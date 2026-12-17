using System.Diagnostics;
using Microsoft.Win32;

namespace Hilt.Platform;

/// <summary>
/// HidHide hides the real Saber Plus from games (so they only see Hilt's virtual pad = no double input),
/// while letting Hilt itself still read it. Free tool from Nefarius: https://github.com/nefarius/HidHide
/// </summary>
public static class HidHide
{
    public static string? CliPath()
    {
        var pf = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
        foreach (var p in new[] { Path.Combine(pf, "Nefarius Software Solutions", "HidHide", "x64", "HidHideCLI.exe"),
                                  Path.Combine(pf, "Nefarius Software Solutions", "HidHide", "HidHideCLI.exe") })
            if (File.Exists(p)) return p;
        return null;
    }

    public static bool Installed => CliPath() != null;

    /// <summary>Converts \\?\HID#VID_057E&amp;PID_2009#7&amp;...#{guid} into the instance path HidHide wants.</summary>
    public static string? InstancePath(string devicePath)
    {
        if (string.IsNullOrEmpty(devicePath) || !devicePath.StartsWith(@"\\?\", StringComparison.Ordinal)) return null;
        var s = devicePath[4..];
        int g = s.LastIndexOf("#{", StringComparison.Ordinal);
        if (g > 0) s = s[..g];
        return s.Replace('#', '\\').ToUpperInvariant();
    }

    /// <summary>Allow-list Hilt, hide the controller, and switch cloaking on. Returns a log of what ran.</summary>
    public static string HideController(string devicePath)
    {
        var cli = CliPath();
        if (cli == null) return "HidHide is not installed.";
        var inst = InstancePath(devicePath);
        if (inst == null) return "In X-input mode the controller has to be hidden from the HidHide app: open \"HidHide Configuration Client\" → Applications tab → add Hilt.exe → Devices tab → tick the Saber Plus / R10 entry (NOT \"Virtual Gamepad Emulation\") → tick \"Enable device hiding\".";
        var exe = Environment.ProcessPath ?? "";
        return Run(cli, $"--app-reg \"{exe}\"") + Run(cli, $"--dev-hide \"{inst}\"") + Run(cli, "--cloak-on");
    }

    public static string Unhide(string devicePath)
    {
        var cli = CliPath(); var inst = InstancePath(devicePath);
        if (cli == null || inst == null) return "Nothing to do.";
        return Run(cli, $"--dev-unhide \"{inst}\"");
    }

    private static string Run(string exe, string args)
    {
        try
        {
            var psi = new ProcessStartInfo(exe, args) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true };
            using var p = Process.Start(psi)!;
            var o = p.StandardOutput.ReadToEnd() + p.StandardError.ReadToEnd();
            p.WaitForExit(5000);
            return $"> HidHideCLI {args}\n{o}\n";
        }
        catch (Exception e) { return $"> {args} failed: {e.Message}\n"; }
    }
}

public static class Startup
{
    private const string Key = @"Software\Microsoft\Windows\CurrentVersion\Run";
    public static void Set(bool on)
    {
        if (!OperatingSystem.IsWindows()) return;
        using var k = Registry.CurrentUser.OpenSubKey(Key, writable: true);
        if (k == null) return;
        if (on) k.SetValue("Hilt", $"\"{Environment.ProcessPath}\" --minimized");
        else k.DeleteValue("Hilt", false);
    }
}
