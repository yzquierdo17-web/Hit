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

    private static string Out(string args)
    {
        var cli = CliPath(); if (cli == null) return "";
        try
        {
            var psi = new ProcessStartInfo(cli, args) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true };
            using var p = Process.Start(psi)!;
            var o = p.StandardOutput.ReadToEnd(); p.WaitForExit(5000); return o;
        }
        catch { return ""; }
    }

    private static List<string> Quoted(string text) =>
        System.Text.RegularExpressions.Regex.Matches(text, "\"([^\"]+)\"").Select(m => m.Groups[1].Value).ToList();

    public sealed record Status(bool Installed, bool CloakOn, bool HiltAllowed, List<string> Hidden, List<XusbDevices.Device> Xusb, bool Unknown = false)
    {
        public List<XusbDevices.Device> RealVisible => Xusb.Where(d => !d.IsVirtual && !Hidden.Any(h => h.Equals(d.InstanceId, StringComparison.OrdinalIgnoreCase))).ToList();
        public List<XusbDevices.Device> VirtualHidden => Xusb.Where(d => d.IsVirtual && Hidden.Any(h => h.Equals(d.InstanceId, StringComparison.OrdinalIgnoreCase))).ToList();
        public string Summary =>
            !Installed ? "HidHide not installed" :
            Unknown ? $"HidHide settings can't be read without admin · {Xusb.Count(d => !d.IsVirtual)} real X-input controller(s) found — press Fix to hide them" :
            $"cloaking {(CloakOn ? "ON" : "OFF")} · Hilt allowed {(HiltAllowed ? "yes" : "NO")} · real X-input controllers visible to games: {(CloakOn ? RealVisible.Count : Xusb.Count(d => !d.IsVirtual))} · Hilt's virtual pad hidden by mistake: {VirtualHidden.Count}";
        public bool Good => Installed && !Unknown && CloakOn && HiltAllowed && RealVisible.Count == 0 && VirtualHidden.Count == 0;
    }

    public static Status Check()
    {
        var xusb = XusbDevices.Enumerate();
        if (!Installed) return new Status(false, false, false, new(), xusb);
        var cloakText = Out("--cloak-state"); var appText = Out("--app-list"); var devText = Out("--dev-list");
        if (cloakText.Trim().Length == 0 && appText.Trim().Length == 0 && devText.Trim().Length == 0)
            return new Status(true, false, false, new(), xusb, Unknown: true);
        bool cloak = cloakText.Contains("true", StringComparison.OrdinalIgnoreCase);
        var exe = Environment.ProcessPath ?? "";
        bool allowed = Quoted(appText).Any(a => a.Equals(exe, StringComparison.OrdinalIgnoreCase));
        return new Status(true, cloak, allowed, Quoted(devText), xusb);
    }

    /// <summary>
    /// One-click fix for X-input mode: allow Hilt, hide every REAL X-input controller, unhide Hilt's virtual
    /// pads if they were hidden by mistake, turn cloaking on. Games then see only Hilt's controller.
    /// </summary>
    public static string HideRealXInputControllers(bool hiltPadRunning = true)
    {
        var cli = CliPath();
        if (cli == null) return "HidHide is not installed.";
        var devs = XusbDevices.Enumerate();
        if (!devs.Any(d => !d.IsVirtual)) return "No real X-input controller found — is the Saber plugged in and in X-input mode?";
        if (hiltPadRunning && !devs.Any(d => d.IsVirtual))
            return "Stopped: couldn't tell Hilt's virtual controller apart from the real one, so nothing was hidden. Use the HidHide app instead (Devices tab → tick the Saber/R10 only).";
        // HidHide changes need admin: run every command in one elevated script (one Windows prompt).
        var lines = new List<string> { "@echo off", $"\"{cli}\" --app-reg \"{Environment.ProcessPath}\"" };
        lines.AddRange(devs.Where(d => !d.IsVirtual).Select(d => $"\"{cli}\" --dev-hide \"{d.InstanceId}\""));
        lines.AddRange(devs.Where(d => d.IsVirtual).Select(d => $"\"{cli}\" --dev-unhide \"{d.InstanceId}\""));
        lines.Add($"\"{cli}\" --cloak-on");
        var script = Path.Combine(Path.GetTempPath(), "hilt-hidhide.cmd");
        File.WriteAllLines(script, lines);
        try
        {
            using var p = Process.Start(new ProcessStartInfo("cmd.exe", $"/c \"{script}\"") { UseShellExecute = true, Verb = "runas", WindowStyle = ProcessWindowStyle.Hidden });
            p?.WaitForExit(20000);
        }
        catch { return "Cancelled — Windows needs your permission to change HidHide's settings."; }
        var st = Check();
        if (st.Unknown) return $"✔ Sent to HidHide: hid {devs.Count(d => !d.IsVirtual)} real controller(s), kept Hilt's visible, cloaking on. Restart Warzone.";
        return st.Good ? "✔ Done: games now see only Hilt's controller. Restart Warzone." : "Partly done: " + st.Summary;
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

/// <summary>
/// Finds X-input (XUSB) controllers. Real ones (your Saber over cable/dongle) vs Hilt's own ViGEm virtual pads,
/// so the real ones can be hidden from games in X-input mode.
/// </summary>
public static class XusbDevices
{
    private static readonly Guid XusbInterface = new("EC87F1E3-C13B-4100-B5F7-8B84D54260CB");

    public sealed record Device(string InstanceId, string ParentId, bool IsVirtual);

    public static List<Device> Enumerate()
    {
        var list = new List<Device>();
        var g = XusbInterface;
        var set = Win32.SetupDiGetClassDevs(ref g, IntPtr.Zero, IntPtr.Zero, Win32.DIGCF_PRESENT | Win32.DIGCF_DEVICEINTERFACE);
        if (set == IntPtr.Zero || set == new IntPtr(-1)) return list;
        try
        {
            for (int i = 0; ; i++)
            {
                var d = new Win32.SP_DEVINFO_DATA { cbSize = System.Runtime.InteropServices.Marshal.SizeOf<Win32.SP_DEVINFO_DATA>() };
                if (!Win32.SetupDiEnumDeviceInfo(set, i, ref d)) break;
                var buf = new char[512];
                if (!Win32.SetupDiGetDeviceInstanceId(set, ref d, buf, buf.Length, out _)) continue;
                var id = new string(buf).TrimEnd('\0');
                string parent = "";
                if (Win32.CM_Get_Parent(out uint p, d.DevInst, 0) == 0)
                {
                    var pb = new char[512];
                    if (Win32.CM_Get_Device_ID(p, pb, pb.Length, 0) == 0) parent = new string(pb).TrimEnd('\0');
                }
                bool virt = parent.StartsWith(@"ROOT\", StringComparison.OrdinalIgnoreCase) || parent.Contains("ViGEm", StringComparison.OrdinalIgnoreCase)
                            || id.Contains("ViGEm", StringComparison.OrdinalIgnoreCase);
                list.Add(new Device(id, parent, virt));
            }
        }
        finally { Win32.SetupDiDestroyDeviceInfoList(set); }
        return list;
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
