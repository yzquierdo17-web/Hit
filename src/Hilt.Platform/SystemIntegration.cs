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
        private bool IsHidden(XusbDevices.Device d) => d.AllIds.Any(id => Hidden.Any(h => h.Equals(id, StringComparison.OrdinalIgnoreCase)));
        public List<XusbDevices.Device> RealVisible => Xusb.Where(d => !d.IsVirtual && !IsHidden(d)).ToList();
        public List<XusbDevices.Device> VirtualHidden => Xusb.Where(d => d.IsVirtual && IsHidden(d)).ToList();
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
        bool? cloakCli = ParseCloak(cloakText);
        if (cloakCli == null)   // CLI gave nothing usable (old/new output format, or needs admin): read HidHide's registry
        {
            var reg = ReadRegistry();
            if (!reg.Found) return new Status(true, false, false, new(), xusb, Unknown: true);
            var self = Environment.ProcessPath ?? "";
            return new Status(true, reg.Active, reg.Apps.Any(a => SamePath(a, self)), reg.Hidden, xusb);
        }
        var exe = Environment.ProcessPath ?? "";
        bool allowed = AppListed(appText, exe);
        return new Status(true, cloakCli.Value, allowed, DeviceIds(devText), xusb);
    }

    /// <summary>Reads HidHideCLI --cloak-state in any version's format ("true", "--cloak-on", "enabled"...). Null = unreadable.</summary>
    public static bool? ParseCloak(string text)
    {
        var t = text.Trim().ToLowerInvariant();
        if (t.Length == 0) return null;
        if (t.Contains("true") || t.Contains("cloak-on") || t.Contains("enabled") || t == "on" || t.EndsWith(" on")) return true;
        if (t.Contains("false") || t.Contains("cloak-off") || t.Contains("disabled") || t == "off" || t.EndsWith(" off")) return false;
        return null;
    }

    /// <summary>True if the app list (quoted, JSON-escaped or plain lines) contains this exe.</summary>
    public static bool AppListed(string appText, string exe)
    {
        var text = appText.Replace(@"\\", @"\");
        if (Quoted(text).Any(a => SamePath(a, exe))) return true;
        string tail = exe.Length > 2 && exe[1] == ':' ? exe[2..] : exe;
        return tail.Length > 3 && text.Contains(tail, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>Device instance ids in HidHideCLI --dev-list output, whatever its format.</summary>
    public static List<string> DeviceIds(string devText) =>
        System.Text.RegularExpressions.Regex.Matches(devText.Replace(@"\\", @"\"), @"(?:HID|USB|BTHENUM|BTHLEDEVICE|BTHLE|SWD)\\[^\s""',\]\}]+", System.Text.RegularExpressions.RegexOptions.IgnoreCase)
            .Select(m => m.Value).Distinct(StringComparer.OrdinalIgnoreCase).ToList();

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
        // HidHide hides the HID side of an X-input pad (HID\VID_..&IG_00), so hide that as well as the X-input node.
        lines.AddRange(devs.Where(d => !d.IsVirtual).SelectMany(d => d.AllIds).Select(id => $"\"{cli}\" --dev-hide \"{id}\""));
        lines.AddRange(devs.Where(d => d.IsVirtual).SelectMany(d => d.AllIds).Select(id => $"\"{cli}\" --dev-unhide \"{id}\""));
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

    public sealed record Device(string InstanceId, string ParentId, bool IsVirtual, string Kind = "X-input", List<string>? HidChildren = null)
    {
        /// <summary>The device plus the HID devices under it — HidHide lists and hides the HID ones.</summary>
        public IEnumerable<string> AllIds => new[] { InstanceId }.Concat(HidChildren ?? new());
    }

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
        var hids = Interfaces(HidInterface);
        foreach (var (id, parents) in Interfaces(XusbInterface))
            list.Add(new Device(id, parents.FirstOrDefault() ?? "", IsVirtual(id, parents), "X-input", HidChildrenOf(id, hids)));
        foreach (var (id, parents) in hids)
        {
            if (list.Any(d => d.HidChildren?.Contains(id, StringComparer.OrdinalIgnoreCase) == true)) continue;
            if (!HidPadVendors.Contains(VendorOf(id))) continue;
            if (list.Any(d => d.InstanceId.Equals(id, StringComparison.OrdinalIgnoreCase))) continue;
            list.Add(new Device(id, parents.FirstOrDefault() ?? "", IsVirtual(id, parents), KindOf(id)));
        }
        return list;
    }

    /// <summary>HID devices that belong to an X-input pad: the ones under it in the device tree. (Not matched by
    /// VID/PID: Spartan's virtual pad and an Xbox-mode Saber can share them.)</summary>
    public static List<string> HidChildrenOf(string xusbId, IEnumerable<(string Id, List<string> Ancestors)> hids) =>
        hids.Where(h => h.Ancestors.Any(a => a.Equals(xusbId, StringComparison.OrdinalIgnoreCase)))
            .Select(h => h.Id).Distinct(StringComparer.OrdinalIgnoreCase).ToList();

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

/// <summary>Windows mouse settings that matter for games: acceleration ("Enhance pointer precision") and pointer speed.</summary>
public static class WindowsMouseSettings
{
    [System.Runtime.InteropServices.DllImport("user32.dll", SetLastError = true)]
    private static extern bool SystemParametersInfo(uint action, uint uiParam, int[] pvParam, uint winIni);
    [System.Runtime.InteropServices.DllImport("user32.dll", SetLastError = true)]
    private static extern bool SystemParametersInfo(uint action, uint uiParam, ref int pvParam, uint winIni);
    [System.Runtime.InteropServices.DllImport("user32.dll", EntryPoint = "SystemParametersInfoW", SetLastError = true)]
    private static extern bool SystemParametersInfoSet(uint action, uint uiParam, IntPtr pvParam, uint winIni);
    private const uint SPI_GETMOUSE = 0x0003, SPI_SETMOUSE = 0x0004, SPI_GETMOUSESPEED = 0x0070, SPI_SETMOUSESPEED = 0x0071;
    private const uint SPIF_UPDATEINIFILE = 0x01, SPIF_SENDCHANGE = 0x02;

    public static Hilt.Core.Features.MouseSens.WindowsMouse Read()
    {
        try
        {
            var m = new int[3];
            int speed = 0;
            if (!SystemParametersInfo(SPI_GETMOUSE, 0, m, 0) || !SystemParametersInfo(SPI_GETMOUSESPEED, 0, ref speed, 0))
                return new(false, false, 0);
            return new(true, m[2] != 0, speed);
        }
        catch { return new(false, false, 0); }
    }

    /// <summary>Turns acceleration off and sets pointer speed to the 1:1 middle notch (10). Only your user's settings.</summary>
    public static bool FixForGaming()
    {
        try
        {
            bool a = SystemParametersInfo(SPI_SETMOUSE, 0, new[] { 0, 0, 0 }, SPIF_UPDATEINIFILE | SPIF_SENDCHANGE);
            bool b = SystemParametersInfoSet(SPI_SETMOUSESPEED, 0, (IntPtr)10, SPIF_UPDATEINIFILE | SPIF_SENDCHANGE);
            return a && b;
        }
        catch { return false; }
    }
}

/// <summary>Windows Firewall: lets the phone app reach Spartan on your home network.</summary>
public static class Firewall
{
    public const string RuleName = "Spartan Controller Pro (phone remote)";

    /// <summary>True if our allow rule exists for this exe. (A dismissed Windows prompt leaves a BLOCK rule instead.)</summary>
    public static bool Allowed()
    {
        try
        {
            var psi = new ProcessStartInfo("netsh", $"advfirewall firewall show rule name=\"{RuleName}\" verbose") { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true };
            using var p = Process.Start(psi)!;
            var read = p.StandardOutput.ReadToEndAsync();
            if (!read.Wait(5000)) { try { p.Kill(); } catch { } return false; }
            return read.Result.Contains(Environment.ProcessPath ?? "?", StringComparison.OrdinalIgnoreCase);
        }
        catch { return false; }
    }

    /// <summary>One Windows prompt: removes old block rules for Spartan, then allows it on Private networks
    /// (home Wi-Fi) for TCP and UDP. Only Spartan's own program is allowed, nothing else.</summary>
    public static string Allow()
    {
        var exe = Environment.ProcessPath ?? "";
        var lines = new[]
        {
            "@echo off",
            $"netsh advfirewall firewall delete rule name=all program=\"{exe}\"",
            $"netsh advfirewall firewall add rule name=\"{RuleName}\" dir=in action=allow program=\"{exe}\" enable=yes profile=private,domain",
        };
        var script = Path.Combine(Path.GetTempPath(), "spartan-firewall.cmd");
        File.WriteAllLines(script, lines);
        try
        {
            using var p = Process.Start(new ProcessStartInfo("cmd.exe", $"/c \"{script}\"") { UseShellExecute = true, Verb = "runas", WindowStyle = ProcessWindowStyle.Hidden });
            p?.WaitForExit(20000);
        }
        catch { return "Cancelled — Windows needs your permission to change the firewall."; }
        return Allowed() ? "✔ Windows Firewall now lets your phone reach Spartan (home/private networks)." : "Couldn't confirm the firewall rule — try again.";
    }

    /// <summary>"Public" networks block the phone even with the rule; home Wi-Fi should be set to Private.</summary>
    public static bool OnPublicNetwork()
    {
        try
        {
            var psi = new ProcessStartInfo("powershell", "-NoProfile -Command \"(Get-NetConnectionProfile | Where-Object {$_.IPv4Connectivity -ne 'Disconnected'}).NetworkCategory\"") { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true };
            using var p = Process.Start(psi)!;
            var read = p.StandardOutput.ReadToEndAsync();
            if (!read.Wait(6000)) { try { p.Kill(); } catch { } return false; }
            var t = read.Result;
            return t.Contains("Public", StringComparison.OrdinalIgnoreCase) && !t.Contains("Private", StringComparison.OrdinalIgnoreCase);
        }
        catch { return false; }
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
