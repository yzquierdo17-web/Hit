using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace Hilt.App;

/// <summary>Plain-English explanations shown when you hover a setting (and in search results).</summary>
public static class Help
{
    private static readonly Dictionary<string, string> Text = new(StringComparer.OrdinalIgnoreCase)
    {
        // Sticks
        ["Inner deadzone"] = "How far the stick moves before anything happens. Raise it only if your aim drifts by itself; lower = finer aim. 0.03–0.06 is typical.",
        ["Outer deadzone"] = "How close to the edge counts as 100%. Raise it if you can't reach full turn speed.",
        ["Anti-deadzone"] = "Skips the game's own deadzone so tiny movements register. Set it to match the game's deadzone (Warzone: leave at 0 and use In-game Right Stick Min).",
        ["Stick anti-deadzone"] = "Skips the game's own deadzone so tiny movements register.",
        ["Response curve"] = "How stick distance turns into speed. Linear = 1:1. Dynamic/exponential = slower near the centre for precision, fast at the edge.",
        ["Curve"] = "How input turns into output. Linear = 1:1; curved = finer control near the centre.",
        ["Exponent"] = "How strong the curve is. Above 1 = slower near the centre (more precise), below 1 = faster.",
        ["Sensitivity"] = "Multiplies the output. 1.00 = unchanged.",
        ["Anti-shake"] = "Smooths tiny hand tremors. Too much feels floaty — keep it low.",
        ["RC filter (Hz)"] = "Smoothing strength. Higher Hz = less smoothing, more responsive.",
        ["Snap-back guard"] = "Ignores the bounce when you let go of the stick quickly, so your aim doesn't jump the opposite way.",
        ["Ramp-up time (s)"] = "How long it takes to reach full turn speed when you hold the stick at the edge. 0 = instant.",
        ["Ramp start speed"] = "Turn speed at the start of a ramp-up, as a share of full speed.",
        ["Deadzone shape"] = "Radial = smooth in every direction (best for aiming). Axial = each axis separately (cleaner straight lines).",
        ["Outer gate"] = "Shape of the stick's outer limit. Circle for most controllers.",
        ["Swap sticks"] = "Use the left stick to aim and the right to move.",
        ["Invert X"] = "Flip left/right.",
        ["Invert Y"] = "Flip up/down.",
        ["Vertical scale"] = "Vertical speed compared with horizontal. Below 1 makes up/down slower, which helps control recoil.",
        ["Fine-aim curve"] = "Extra precision for very small stick movements while aiming.",
        ["In-game Left Stick Min"] = "Match this to Warzone's Left Stick Min setting so Spartan can cancel it out.",
        ["In-game Right Stick Min"] = "Match this to Warzone's Right Stick Min setting so Spartan can cancel it out.",
        // Aim
        ["Enable aim slowdown"] = "Slows the right stick while you aim down sights, for steadier tracking. Your aim button is LB.",
        ["Speed while held"] = "Right-stick speed while aiming down sights. 0.6–0.8 is a good start.",
        ["Blend time (s)"] = "How smoothly the slowdown fades in when you start aiming. 0 = instant.",
        ["Also slow gyro/mouse aim"] = "Apply the aim slowdown to gyro and mouse aiming too.",
        ["Speed in sniper mode"] = "Right-stick speed while sniper (precision) mode is on.",
        ["I aim with LB and fire with RB"] = "Your layout: LB counts as aiming and RB as firing everywhere in Spartan (aim slowdown, haptics, reports).",
        ["I aim with LB and fire with RB (all profiles)"] = "Your layout: LB counts as aiming and RB as firing in every profile.",
        // Triggers
        ["Click point"] = "How far you press before the trigger counts as fully pressed.",
        ["Instant (0 or 100% at the click point)"] = "Turns the trigger into a hair-trigger button: nothing, then fully pressed.",
        ["Rapid trigger (re-fire without full release)"] = "Lets you re-fire by easing off slightly instead of fully letting go.",
        ["Rapid distance"] = "How far you need to ease off for rapid trigger to re-fire.",
        ["Haptic shot feedback"] = "A short buzz each time you fire (RB), so you feel every shot.",
        ["Strength"] = "How strong the effect is.",
        ["Pulse length (ms)"] = "Length of each buzz.",
        ["Pulses per second while held"] = "Repeat buzzes while you hold fire, like automatic recoil.",
        // Gyro
        ["Gyro output"] = "Where motion aiming goes: added to the right stick (works in any game) or as a mouse.",
        ["Add to stick (don't replace)"] = "Gyro adds to your thumb's aim instead of replacing it.",
        ["Stick: full at (°/s)"] = "How fast you must turn the controller to get full stick output.",
        ["Deadzone (°/s)"] = "Ignores very slow motion so the view doesn't wobble while you hold still.",
        ["Smooth below (°/s)"] = "Smooths only slow movements (steadier aim) while keeping fast flicks sharp.",
        ["Tightening (°/s)"] = "Reduces tiny motion further for a rock-steady hold. Keep low.",
        ["Acceleration ×"] = "Fast turns go further. 1 = no acceleration.",
        ["Accel from (°/s)"] = "Turn speed where acceleration starts.",
        ["Accel full at (°/s)"] = "Turn speed where acceleration is at full strength.",
        ["Mouse: px per degree"] = "Mouse movement per degree of controller turn.",
        ["Auto-calibrate when resting"] = "Re-centres the gyro whenever the controller is set down, so it never drifts.",
        ["Enable flick stick"] = "Point the right stick and your view snaps to that direction; then rotate it to turn. Best with gyro aiming.",
        ["Flick time (s)"] = "How long a flick takes. Shorter = snappier.",
        ["Pixels per 360°"] = "Mouse distance for one full turn in the game. Needed for flick stick in mouse mode.",
        // Buttons
        ["Toggle (press once = held, again = released)"] = "Press once to hold, press again to release.",
        ["Turbo (presses/sec)"] = "Repeats the button while held. 0 = off.",
        ["Different action when held"] = "Do something else if you hold the button instead of tapping.",
        ["Different action on double-tap"] = "Do something else if you tap twice quickly.",
        ["Hold time (s)"] = "How long a press must last to count as a hold.",
        ["Double-tap window (s)"] = "How quickly the second tap must come.",
        ["D-pad: no diagonals"] = "Only one D-pad direction at a time — fewer accidental presses.",
        ["Nintendo layout (swap A/B, X/Y)"] = "Match Nintendo button positions.",
        // Rumble / light
        ["Pass game vibration to the controller"] = "Feel the game's rumble on your controller.",
        ["Heavy motor"] = "Strength of the big (left) rumble motor.",
        ["Light motor"] = "Strength of the small (right) rumble motor.",
        ["Buzz on profile/layer change"] = "A short buzz confirms when you switch profile or layer.",
        ["Set light colour from Spartan"] = "Let Spartan control the controller's light (DS4 / DualSense / Switch modes).",
        // App
        ["Send to games (virtual controller + keys)"] = "Master switch: when off, games get nothing from Spartan.",
        ["Virtual controller"] = "What games see: Xbox 360 (best for Warzone) or DualShock 4 (PlayStation button icons).",
        ["Switch profile automatically by game"] = "Spartan picks the matching profile when a game comes to the front.",
        ["Start with Windows"] = "Launch Spartan when you sign in.",
        ["Start minimised to tray"] = "Start hidden in the tray, next to the clock.",
        ["Keyboard shortcuts (work while a game is in front)"] = "Ctrl+Alt + PgUp/PgDn (profiles), G (gyro), P (sniper), T (turbo), O (send to games), H (show/hide), E (end session), W (weapon), M (mini widget).",
        ["1 ms timer (steadier 1000 Hz, restart to apply)"] = "Keeps Spartan's engine at a steady 1000 Hz. Leave on.",
        ["Watch for stick drift in the background"] = "Warns you when a stick starts drifting so you can raise the deadzone.",
        ["Record match reports"] = "Saves stats after each session for the Reports page.",
        ["Low battery warning"] = "Warns you when the controller battery gets low.",
        ["Show overlay when profile changes"] = "Shows a small notice over the game when you switch profile.",
        ["Enable stream overlay"] = "A browser-source overlay for OBS showing your inputs.",
        ["Enable phone remote"] = "Control Spartan from your phone on the same Wi-Fi (PIN protected).",
        ["Back up automatically (daily, and after you Apply changes)"] = "Keeps copies of your profiles so a bad change is easy to undo.",
        ["Check automatically every day"] = "Check GitHub for a newer Spartan once a day.",
        ["Extra footstep boost (dB)"] = "Makes footstep frequencies louder (needs Equalizer APO).",
        ["Extra bass cut (dB)"] = "Cuts explosion rumble so footsteps stand out.",
        ["Background checks (warn if Warzone could break)"] = "Every few seconds Spartan checks that games can't see your real controller and that no other controller app has started.",
        ["Fix hiding automatically when Spartan starts"] = "If a Windows or driver update un-hid your real controller, Spartan fixes it at startup (Windows asks permission once).",
        ["Mini status widget"] = "A small always-on-top bar with connection, profile, battery and engine speed. Ctrl+Alt+M shows/hides it.",
    };

    public static string? For(string label) => Text.TryGetValue(label.Trim(), out var t) ? t : null;
}

/// <summary>
/// Every setting registers itself here as pages are built, so the sidebar search can find it, jump to its page and
/// highlight it.
/// </summary>
public static class SettingsIndex
{
    public sealed record Entry(string Label, string Page, string? Help);
    private static readonly List<Entry> Entries = new();
    /// <summary>Page currently being built (set by MainWindow), or null when not indexing.</summary>
    public static string? BuildingPage { get; set; }
    public static bool Indexing { get; set; }
    public static bool Built { get; set; }

    public static void Add(string label, FrameworkElement el)
    {
        el.Uid = "setting:" + label;
        if (!Indexing || BuildingPage == null || string.IsNullOrWhiteSpace(label)) return;
        if (!Entries.Any(e => e.Page == BuildingPage && e.Label.Equals(label, StringComparison.OrdinalIgnoreCase)))
            Entries.Add(new Entry(label, BuildingPage, Help.For(label)));
    }

    public static void AddPage(string page) { if (!Entries.Any(e => e.Page == page && e.Label == page)) Entries.Add(new Entry(page, page, null)); }

    /// <summary>Words in any order, matched against the label, its help and the page name. Page names and label starts rank first.</summary>
    public static List<Entry> Search(string q, int max = 12)
    {
        var words = q.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (words.Length == 0) return new();
        int Score(Entry e)
        {
            string hay = $"{e.Label} {e.Page} {e.Help}";
            if (!words.All(w => hay.Contains(w, StringComparison.OrdinalIgnoreCase))) return -1;
            int s = 0;
            if (e.Label == e.Page) s += 50;
            if (e.Label.StartsWith(q, StringComparison.OrdinalIgnoreCase)) s += 40;
            s += words.Count(w => e.Label.Contains(w, StringComparison.OrdinalIgnoreCase)) * 10;
            return s - e.Label.Length / 10;
        }
        return Entries.Select(e => (e, s: Score(e))).Where(x => x.s >= 0).OrderByDescending(x => x.s).Take(max).Select(x => x.e).ToList();
    }

    public static int Count => Entries.Count;

    /// <summary>Finds the registered element for a label inside a page and scrolls/flashes it.</summary>
    public static bool Reveal(DependencyObject root, string label)
    {
        var target = Find(root, "setting:" + label);
        if (target == null) return false;
        target.BringIntoView(new Rect(0, -60, target.ActualWidth, target.ActualHeight + 120));
        Flash(target);
        return true;
    }

    private static FrameworkElement? Find(DependencyObject node, string uid)
    {
        if (node is FrameworkElement fe && fe.Uid == uid) return fe;
        foreach (var child in LogicalTreeHelper.GetChildren(node))
            if (child is DependencyObject d && Find(d, uid) is { } hit) return hit;
        return null;
    }

    private static void Flash(FrameworkElement el)
    {
        var hl = new SolidColorBrush(Color.FromArgb(0x55, 0x8B, 0x5C, 0xF6));
        Brush? old = el switch { Panel p => p.Background, Control c => c.Background, _ => null };
        void Set(Brush? b) { if (el is Panel p) p.Background = b; else if (el is Control c) c.Background = b; }
        Set(hl);
        var anim = new System.Windows.Media.Animation.ColorAnimation(Color.FromArgb(0x55, 0x8B, 0x5C, 0xF6), Color.FromArgb(0, 0x8B, 0x5C, 0xF6), new Duration(TimeSpan.FromSeconds(2.2)))
        { BeginTime = TimeSpan.FromSeconds(0.6) };
        anim.Completed += (_, _) => Set(old);
        hl.BeginAnimation(SolidColorBrush.ColorProperty, anim);
    }
}
