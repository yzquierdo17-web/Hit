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
            var read = p.StandardOutput.ReadToEndAsync();
            // Never hang the caller (the background check runs this every 30 s): give up after 5 s.
            if (!read.Wait(5000)) { try { p.Kill(); } catch { } return ""; }
            p.WaitForExit(1000); return read.Result;
        }
        catch { return ""; }
    }

    /// <summary>
    /// HidHide keeps its settings in the registry, readable without admin rights. Used when the CLI can't be read
    /// so Hilt can still tell whether the real controller is hidden.
    /// </summary>
    private static (bool Found, bool Active, List<string> Hidden, List<string> Apps) ReadRegistry()
    {
        if (!OperatingSystem.IsWindows()) return (false, false, new(), new());
        try
        {
            using var k = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Services\HidHide\Parameters");
            if (k == null) return (false, false, new(), new());
            var hidden = (k.GetValue("BlacklistedInstanceIds") as string[])?.Where(x => x.Length > 0).ToList() ?? new();
            var apps = (k.GetValue("WhitelistedImagePaths") as string[])?.Where(x => x.Length > 0).ToList() ?? new();
            var activeRaw = k.GetValue("Active");
            if (activeRaw == null && hidden.Count == 0 && apps.Count == 0) return (false, false, new(), new());
            bool active = activeRaw is int i ? i != 0 : activeRaw?.ToString() == "1";
            return (true, active, hidden, apps);
        }
        catch { return (false, false, new(), new()); }
    }

    /// <summary>HidHide stores app paths as NT device paths (\Device\HarddiskVolume3\...): compare without the drive part.</summary>
    public static bool SamePath(string hidHidePath, string exe)
    {
        if (hidHidePath.Equals(exe, StringComparison.OrdinalIgnoreCase)) return true;
        string tail = exe.Length > 2 && exe[1] == ':' ? exe[2..] : exe;
        return tail.Length > 3 && hidHidePath.EndsWith(tail, StringComparison.OrdinalIgnoreCase);
    }

    private static List<string> Quoted(string text) =>
        System.Text.RegularExpressions.Regex.Matches(text, "\"([^\"]+)\"").Select(m => m.Groups[1].Value).ToList();

    public sealed record Status(bool Installed, bool CloakOn, bool HiltAllowed, List<string> Hidden, List<XusbDevices.Device> Xusb, bool Unknown = false)
    {
        public List<XusbDevices.Device> RealVisible => Xusb.Where(d => !d.IsVirtual && !Hidden.Any(h => h.Equals(d.InstanceId, StringComparison.OrdinalIgnoreCase))).ToList();
        public List<XusbDevices.Device> VirtualHidden => Xusb.Where(d => d.IsVirtual && Hidden.Any(h => h.Equals(d.InstanceId, StringComparison.OrdinalIgnoreCase))).ToList();
        public string Summary =>
            !Installed ? "HidHide not installed" :
            Unknown ? $"HidHide settings can't be read without admin · {Xusb.Count(d => !d.IsVirtual)} real controller(s) found ({Kinds}) — press Fix to hide them" :
            $"cloaking {(CloakOn ? "ON" : "OFF")} · Spartan allowed {(HiltAllowed ? "yes" : "NO")} · real controllers visible to games: {(CloakOn ? RealVisible.Count : Xusb.Count(d => !d.IsVirtual))} · Spartan's virtual pad hidden by mistake: {VirtualHidden.Count}";
        private string Kinds => string.Join(", ", Xusb.Where(d => !d.IsVirtual).Select(d => d.Kind).Distinct());
        public bool Good => Installed && !Unknown && CloakOn && HiltAllowed && RealVisible.Count == 0 && VirtualHidden.Count == 0;
    }

    public static Status Check()
    {
        var xusb = XusbDevices.Enumerate();
        if (!Installed) return new Status(false, false, false, new(), xusb);
        var cloakText = Out("--cloak-state"); var appText = Out("--app-list"); var devText = Out("--dev-list");
        if (cloakText.Trim().Length == 0 && appText.Trim().Length == 0 && devText.Trim().Length == 0)
        {
            var reg = ReadRegistry();
            if (!reg.Found) return new Status(true, false, false, new(), xusb, Unknown: true);
            var self = Environment.ProcessPath ?? "";
            return new Status(true, reg.Active, reg.Apps.Any(a => SamePath(a, self)), reg.Hidden, xusb);
        }
        bool cloak = cloakText.Contains("true", StringComparison.OrdinalIgnoreCase);
        var exe = Environment.ProcessPath ?? "";
        bool allowed = Quoted(appText).Any(a => SamePath(a, exe));
        return new Status(true, cloak, allowed, Quoted(devText), xusb);
    }

    /// <summary>
    /// One-click fix: allow Hilt, hide every REAL controller (X-input, DualSense, DS4, Switch), unhide Hilt's virtual
    /// pads if they were hidden by mistake, turn cloaking on. Games then see only Hilt's controller.
    /// </summary>
    public static string HideRealXInputControllers(bool hiltPadRunning = true)
    {
        var cli = CliPath();
        if (cli == null) return "HidHide is not installed.";
        var devs = XusbDevices.Enumerate();
        if (!devs.Any(d => !d.IsVirtual)) return "No real controller found — is it plugged in or paired?";
        if (hiltPadRunning && !devs.Any(d => d.IsVirtual))
            return "Stopped: couldn't tell Spartan's virtual controller apart from the real one, so nothing was hidden. Use the HidHide app instead (Devices tab → tick only your real controller).";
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
        if (st.Unknown) return $"✔ Sent to HidHide: hid {devs.Count(d => !d.IsVirtual)} real controller(s), kept Spartan's visible, cloaking on. Restart Warzone.";
        return st.Good ? "✔ Done: games now see only Spartan's controller. Restart Warzone." : "Partly done: " + st.Summary;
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
/// Finds game controllers Windows exposes to games: X-input (XUSB) pads plus PlayStation / Switch / GameSir HID
/// pads (DualSense, DualShock 4, Saber in DS4 or Switch mode). Real ones get hidden from games; Hilt's own ViGEm
/// virtual pads (which sit under a ROOT\ / ViGEm bus somewhere up the device tree) are kept visible.
/// </summary>
public static class XusbDevices
{
    private static readonly Guid XusbInterface = new("EC87F1E3-C13B-4100-B5F7-8B84D54260CB");
    private static readonly Guid HidInterface = new("4D1E55B2-F16F-11CF-88CB-001111000030");
    /// <summary>Sony, Nintendo, GameSir: pads games can read directly over HID (not just through X-input).</summary>
    private static readonly HashSet<ushort> HidPadVendors = new() { 0x054C, 0x057E, 0x3537 };
    private static readonly System.Text.RegularExpressions.Regex VidRx = new(@"VID[_&](?:0002)?([0-9A-F]{4})", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
    private static readonly System.Text.RegularExpressions.Regex PidRx = new(@"PID[_&]([0-9A-F]{4})", System.Text.RegularExpressions.RegexOptions.IgnoreCase);

    public sealed record Device(string InstanceId, string ParentId, bool IsVirtual, string Kind = "X-input");

    /// <summary>Pulls the vendor id out of an instance id (USB "VID_054C" or Bluetooth "VID&0002054C").</summary>
    public static ushort VendorOf(string instanceId)
    {
        var m = VidRx.Match(instanceId);
        return m.Success ? Convert.ToUInt16(m.Groups[1].Value, 16) : (ushort)0;
    }

    public static string KindOf(string instanceId)
    {
        ushort vid = VendorOf(instanceId);
        var pm = PidRx.Match(instanceId);
        ushort pid = pm.Success ? Convert.ToUInt16(pm.Groups[1].Value, 16) : (ushort)0;
        return vid switch
        {
            0x054C when pid is 0x0CE6 or 0x0DF2 => "DualSense",
            0x054C => "PlayStation",
            0x057E => "Switch",
            0x3537 => "GameSir",
            _ => "HID",
        };
    }

    public static List<Device> Enumerate()
    {
        var list = new List<Device>();
        foreach (var (id, parents) in Interfaces(XusbInterface))
            list.Add(new Device(id, parents.FirstOrDefault() ?? "", IsVirtual(id, parents), "X-input"));
        foreach (var (id, parents) in Interfaces(HidInterface))
        {
            if (!HidPadVendors.Contains(VendorOf(id))) continue;
            if (list.Any(d => d.InstanceId.Equals(id, StringComparison.OrdinalIgnoreCase))) continue;
            list.Add(new Device(id, parents.FirstOrDefault() ?? "", IsVirtual(id, parents), KindOf(id)));
        }
        return list;
    }

    /// <summary>Virtual if the device or any ancestor is a root-enumerated / ViGEm node.</summary>
    public static bool IsVirtual(string id, IReadOnlyList<string> ancestors) =>
        id.Contains("ViGEm", StringComparison.OrdinalIgnoreCase) ||
        ancestors.Any(a => a.StartsWith(@"ROOT\", StringComparison.OrdinalIgnoreCase) || a.Contains("ViGEm", StringComparison.OrdinalIgnoreCase));

    private static List<(string Id, List<string> Ancestors)> Interfaces(Guid iface)
    {
        var result = new List<(string, List<string>)>();
        var g = iface;
        var set = Win32.SetupDiGetClassDevs(ref g, IntPtr.Zero, IntPtr.Zero, Win32.DIGCF_PRESENT | Win32.DIGCF_DEVICEINTERFACE);
        if (set == IntPtr.Zero || set == new IntPtr(-1)) return result;
        try
        {
            for (int i = 0; i < 256; i++)
            {
                var d = new Win32.SP_DEVINFO_DATA { cbSize = System.Runtime.InteropServices.Marshal.SizeOf<Win32.SP_DEVINFO_DATA>() };
                if (!Win32.SetupDiEnumDeviceInfo(set, i, ref d)) break;
                var buf = new char[512];
                if (!Win32.SetupDiGetDeviceInstanceId(set, ref d, buf, buf.Length, out _)) continue;
                var id = new string(buf).TrimEnd('\0');
                var anc = new List<string>();
                uint node = d.DevInst;
                for (int up = 0; up < 6; up++)
                {
                    if (Win32.CM_Get_Parent(out uint p, node, 0) != 0) break;
                    var pb = new char[512];
                    if (Win32.CM_Get_Device_ID(p, pb, pb.Length, 0) != 0) break;
                    var pid = new string(pb).TrimEnd('\0');
                    anc.Add(pid);
                    if (pid.StartsWith(@"ROOT\", StringComparison.OrdinalIgnoreCase) || pid.StartsWith("HTREE", StringComparison.OrdinalIgnoreCase)) break;
                    node = p;
                }
                result.Add((id, anc));
            }
        }
        finally { Win32.SetupDiDestroyDeviceInfoList(set); }
        return result;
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
