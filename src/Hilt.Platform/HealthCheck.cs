using System.Diagnostics;
using Hilt.Core.Model;

namespace Hilt.Platform;

/// <summary>
/// One-tap check of everything a game needs to get Hilt's controller: drivers, the real controller being read,
/// the virtual pad really receiving what Hilt sends, hiding, engine speed and conflicting controller apps.
/// </summary>
public static class HealthCheck
{
    public enum Level { Ok, Warn, Fail }
    public sealed record Item(Level Level, string Title, string Detail);

    // Process-name fragments of other controller tools that create virtual pads, hide devices or remap input.
    private static readonly string[] Conflicts =
    {
        "ds4windows", "rewasd", "x360ce", "inputmapper", "joytokey", "antimicro", "dsx", "dualsensex", "steamcontroller",
        "controlleroptimizer", "controller-optimizer", "controller optimizer", "controllerpro", "controller-pro", "controller pro",
        "apexinput", "apexpad", "gamesir", "stickbench", "stick bench", "g7-stick", "dualsense-", "dualsensecalibrator", "padforge", "betterjoy",
    };

    public static List<string> ConflictingApps()
    {
        var self = Environment.ProcessId;
        var found = new SortedSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var p in Process.GetProcesses())
        {
            try
            {
                if (p.Id == self) continue;
                var n = p.ProcessName.ToLowerInvariant();
                if (n.StartsWith("hilt")) continue;
                if (Conflicts.Any(c => n.Contains(c))) found.Add(p.ProcessName);
            }
            catch { }
            finally { p.Dispose(); }
        }
        return found.ToList();
    }

    public static List<Item> Run(HiltRuntime rt)
    {
        var s = rt.Snapshot; var list = new List<Item>();

        list.Add(s.OutputOn
            ? new(Level.Ok, "Virtual controller is on", s.Status)
            : new(Level.Fail, "Virtual controller is off", s.Status.Length > 0 ? s.Status : "Install ViGEmBus (Setup → Drivers) and make sure \"Send to games\" is on."));

        list.Add(s.Connected
            ? new(Level.Ok, "Saber is being read", $"{s.Device?.Name} · {s.Device?.Mode} · via {rt.Source.Backend}")
            : new(Level.Fail, "No controller found", "Plug in the cable or the R10 dongle. If it's plugged in, replug it and restart Spartan."));

        list.Add(s.LoopHz >= 900
            ? new(Level.Ok, $"Engine at {s.LoopHz:0} Hz", "Full speed.")
            : new(Level.Warn, $"Engine at {s.LoopHz:0} Hz", "Below 1000 Hz. Spartan switches to precise timing automatically after 2 seconds; if it stays low, close heavy background apps."));

        // Output loopback: read Hilt's own virtual pad back from Windows and compare with what Hilt sent.
        int vslot = rt.Source.VirtualKnown ? rt.Source.VirtualSlot : -1;
        if (s.OutputOn && rt.Active.Output == VirtualPadType.Xbox360 && vslot >= 0)
        {
            if (XInputDirect.Get(vslot, out var st))
            {
                var o = s.Output;
                float lx = st.Pad.LX / 32767f, ly = st.Pad.LY / 32767f;
                bool match = Math.Abs(lx - o.LeftStick.X) < 0.05f && Math.Abs(ly - o.LeftStick.Y) < 0.05f;
                list.Add(match
                    ? new(Level.Ok, $"Windows receives Spartan's output (controller slot {vslot + 1})", "What Spartan sends is exactly what games can read.")
                    : new(Level.Warn, "Output check inconclusive", "Hold the left stick still and run the check again."));
            }
            else list.Add(new(Level.Fail, "Spartan's virtual controller isn't visible to Windows", "Reinstall ViGEmBus, reboot, and check HidHide isn't hiding \"Virtual Gamepad\" devices."));
        }

        try
        {
            var hh = HidHide.Check();
            list.Add(hh.Good ? new(Level.Ok, "Games see only Spartan's controller", hh.Summary)
                : !hh.Installed ? new(Level.Fail, "HidHide isn't installed", "Games will see two controllers and Warzone stops after the first move. Setup → Get HidHide, reboot.")
                : hh.Unknown ? new(Level.Warn, "Can't confirm hiding without admin", "Press \"Fix: hide the real controller from games\" on the Dashboard to make sure.")
                : new(Level.Fail, "Games can still see your real controller", hh.Summary + " — press \"Fix: hide the real controller from games\"."));
        }
        catch (Exception e) { list.Add(new(Level.Warn, "HidHide check failed", e.Message)); }

        if (rt.Settings.RemoteEnabled)
        {
            try
            {
                list.Add(Firewall.Allowed()
                    ? (Firewall.OnPublicNetwork()
                        ? new(Level.Warn, "Phone app: your network is set to Public", "Windows blocks phones on Public networks. Settings → Network & internet → your Wi-Fi/Ethernet → set Network profile to Private.")
                        : new(Level.Ok, "Phone app can reach this PC", "Windows Firewall allows Spartan on your home network."))
                    : new(Level.Warn, "Windows Firewall may block the phone app", "Setup → Phone app → \"Allow through Windows Firewall\"."));
            }
            catch { }
        }

        var apps = ConflictingApps();
        list.Add(apps.Count == 0
            ? new(Level.Ok, "No other controller apps running", "Nothing else is creating virtual controllers or remapping input.")
            : new(Level.Fail, "Other controller apps are running", "Close these (also in the tray by the clock): " + string.Join(", ", apps) +
                                                                       ". They can add extra controllers that make Warzone stop responding."));

        list.Add(rt.Settings.AimOnBumpers
            ? new(Level.Ok, "Layout: aim LB · fire RB", "All profiles follow this. In Warzone keep Trigger Flip on.")
            : new(Level.Ok, "Layout: aim LT · fire RT", "All profiles follow this."));
        return list;
    }
}
