using System.Globalization;
using System.Text;
using System.Text.Json;
using Hilt.Core.Model;

namespace Hilt.Core.Features;

// =====================================================================================================================
// The settings an AI is allowed to change — and only within these limits. Anything not listed here can't be touched.
// =====================================================================================================================

public sealed record TunableSetting(string Id, string Label, string Help, float Min, float Max,
                                   Func<Profile, float> Get, Action<Profile, float> Set, bool IsBool = false, string Unit = "")
{
    public string Format(float v) => IsBool ? (v >= 0.5f ? "on" : "off")
        : Unit == "%" ? (v * 100).ToString("0.#", CultureInfo.InvariantCulture) + "%"
        : Unit == "s" ? v.ToString("0.00", CultureInfo.InvariantCulture) + " s"
        : v.ToString("0.###", CultureInfo.InvariantCulture) + Unit;
}

public static class SettingCatalog
{
    private static float B(bool b) => b ? 1f : 0f;
    private static bool On(float v) => v >= 0.5f;

    public static readonly IReadOnlyList<TunableSetting> All = new List<TunableSetting>
    {
        new("right.deadzone", "Right stick deadzone", "How far the aim stick moves before anything happens.", 0.005f, 0.25f, p => p.RightStick.InnerDeadzone, (p, v) => p.RightStick.InnerDeadzone = v, Unit: "%"),
        new("right.outerDeadzone", "Right stick outer deadzone", "How close to the edge counts as full speed.", 0f, 0.2f, p => p.RightStick.OuterDeadzone, (p, v) => p.RightStick.OuterDeadzone = v, Unit: "%"),
        new("right.antiDeadzone", "Right stick anti-deadzone", "Cancels the game's own deadzone (keep 0 with in-game stick min 0).", 0f, 0.3f, p => p.RightStick.AntiDeadzone, (p, v) => p.RightStick.AntiDeadzone = v, Unit: "%"),
        new("right.sensitivity", "Right stick speed", "Multiplies aim speed. 1.00 = unchanged.", 0.85f, 1.25f, p => p.RightStick.Sensitivity, (p, v) => p.RightStick.Sensitivity = v),
        new("right.curve", "Right stick curve", "0 Linear, 1 Exponential, 2 Dynamic, 3 Precise, 4 Custom.", 0, 4, p => (float)CurveIndex(p.RightStick.Curve), (p, v) => p.RightStick.Curve = CurveOf((int)MathF.Round(v))),
        new("right.exponent", "Right stick curve strength", "Above 1 = finer near the centre, below 1 = faster.", 0.6f, 2.6f, p => p.RightStick.Exponent, (p, v) => p.RightStick.Exponent = v),
        new("right.antiShake", "Right stick anti-shake", "Smooths slow movements only. 0 = off; 2–4 = light.", 0f, 6f, p => p.RightStick.AntiShake, (p, v) => p.RightStick.AntiShake = v),
        new("right.rcFilter", "Right stick RC filter", "Smoothing in Hz. 0 = off (fastest).", 0f, 60f, p => p.RightStick.RcFilterHz, (p, v) => p.RightStick.RcFilterHz = v, Unit: " Hz"),
        new("right.rampTime", "Right stick ramp-up", "Seconds to reach full turn speed at the edge. 0 = instant.", 0f, 0.6f, p => p.RightStick.RampTime, (p, v) => p.RightStick.RampTime = v, Unit: "s"),
        new("left.deadzone", "Left stick deadzone", "Movement stick deadzone.", 0.005f, 0.25f, p => p.LeftStick.InnerDeadzone, (p, v) => p.LeftStick.InnerDeadzone = v, Unit: "%"),
        new("left.outerDeadzone", "Left stick outer deadzone", "Bigger = reach full sprint earlier.", 0f, 0.3f, p => p.LeftStick.OuterDeadzone, (p, v) => p.LeftStick.OuterDeadzone = v, Unit: "%"),
        new("aim.slowdown", "Aim slowdown", "Slow the right stick while aiming (LB).", 0, 1, p => B(p.AimSlowdown.Enabled), (p, v) => p.AimSlowdown.Enabled = On(v), IsBool: true),
        new("aim.scale", "Speed while aiming", "Right stick speed while aiming down sights.", 0.4f, 1f, p => p.AimSlowdown.Scale, (p, v) => p.AimSlowdown.Scale = v, Unit: "%"),
        new("aim.blend", "Aim blend", "How smoothly the aim slowdown fades in.", 0f, 0.25f, p => p.AimSlowdown.Blend, (p, v) => p.AimSlowdown.Blend = v, Unit: "s"),
        new("aim.curveOn", "Aiming curve", "Use the separate aiming curve while LB is held.", 0, 1, p => B(p.AimSlowdown.UseAdsCurve), (p, v) => p.AimSlowdown.UseAdsCurve = On(v), IsBool: true),
        new("aim.curveFineness", "Aiming curve fineness", "0 = linear, 1 = very fine near the centre (rebuilds the aiming curve).", 0f, 1f,
            p => Math.Clamp((p.AimSlowdown.AdsCurve[2] - 0.375f) / (0.1f - 0.375f), 0, 1),
            (p, v) => p.AimSlowdown.AdsCurve = Enumerable.Range(1, 8).Select(i => (float)Math.Round(MathF.Pow(i / 8f, 1f + v * 1.4f), 3)).ToArray()),
        new("fire.instant", "Hair-trigger fire", "Fire trigger acts like a button at its click point.", 0, 1, p => B(p.RightTrigger.Instant), (p, v) => p.RightTrigger.Instant = On(v), IsBool: true),
        new("fire.deadzone", "Fire trigger deadzone", "Trigger travel before it registers.", 0f, 0.2f, p => p.RightTrigger.Deadzone, (p, v) => p.RightTrigger.Deadzone = v, Unit: "%"),
        new("aimTrigger.deadzone", "Aim trigger deadzone", "Left trigger travel before it registers.", 0f, 0.2f, p => p.LeftTrigger.Deadzone, (p, v) => p.LeftTrigger.Deadzone = v, Unit: "%"),
        new("haptics.shots", "Shot haptics", "A short buzz for every shot.", 0, 1, p => B(p.HapticShots.Enabled), (p, v) => p.HapticShots.Enabled = On(v), IsBool: true),
        new("gyro.fullScale", "Gyro speed (°/s for full stick)", "Lower = faster gyro aiming.", 60f, 600f, p => p.Gyro.StickFullScaleDps, (p, v) => p.Gyro.StickFullScaleDps = v),
        new("gyro.smoothBelow", "Gyro smoothing", "Smooths slow gyro motion below this speed.", 0f, 20f, p => p.Gyro.SmoothBelow, (p, v) => p.Gyro.SmoothBelow = v),
    };

    public static TunableSetting? Find(string id) => All.FirstOrDefault(s => s.Id.Equals(id, StringComparison.OrdinalIgnoreCase));

    private static int CurveIndex(CurveKind k) => k switch { CurveKind.Linear => 0, CurveKind.Exponential => 1, CurveKind.Dynamic => 2, CurveKind.Precise => 3, CurveKind.Custom => 4, _ => 0 };
    private static CurveKind CurveOf(int i) => i switch { 1 => CurveKind.Exponential, 2 => CurveKind.Dynamic, 3 => CurveKind.Precise, 4 => CurveKind.Custom, _ => CurveKind.Linear };

    /// <summary>Current values as compact text for the AI.</summary>
    public static string Describe(Profile p) =>
        string.Join("\n", All.Select(s => $"{s.Id} = {s.Get(p).ToString("0.###", CultureInfo.InvariantCulture)}   ({s.Label}; {s.Min}..{s.Max}; {s.Help})"));
}

public sealed record AiChange(string Id, string Label, float From, float To, string Why)
{
    public string FromText => SettingCatalog.Find(Id)?.Format(From) ?? From.ToString(CultureInfo.InvariantCulture);
    public string ToText => SettingCatalog.Find(Id)?.Format(To) ?? To.ToString(CultureInfo.InvariantCulture);
}

public sealed record AiPlan(string Reply, List<AiChange> Changes, List<string> Tips, string Source)
{
    /// <summary>Applies the chosen changes to a profile (always clamped to the catalogue's limits).</summary>
    public void Apply(Profile p, IEnumerable<AiChange>? only = null)
    {
        foreach (var c in only ?? Changes)
            if (SettingCatalog.Find(c.Id) is { } s) s.Set(p, Math.Clamp(c.To, s.Min, s.Max));
    }
}

/// <summary>Builds a plan safely: unknown ids dropped, values clamped, no-op changes removed.</summary>
public sealed class PlanBuilder
{
    private readonly Profile _p;
    private readonly Profile _work;
    private readonly Dictionary<string, AiChange> _changes = new();
    public PlanBuilder(Profile p) { _p = p; _work = ProfileClone(p); }
    public static Profile ProfileClone(Profile p) => JsonSerializer.Deserialize<Profile>(JsonSerializer.Serialize(p))!;
    public float Value(string id) => SettingCatalog.Find(id)!.Get(_work);

    public bool Set(string id, float value, string why)
    {
        var s = SettingCatalog.Find(id); if (s == null || float.IsNaN(value)) return false;
        float v = Math.Clamp(s.IsBool ? (value >= 0.5f ? 1 : 0) : value, s.Min, s.Max);
        float orig = s.Get(_p);
        s.Set(_work, v);
        if (MathF.Abs(v - orig) < 1e-4f) { _changes.Remove(id); return false; }
        _changes[id] = new AiChange(id, s.Label, orig, v, why);
        return true;
    }

    public List<AiChange> Changes => _changes.Values.ToList();
}

// =====================================================================================================================
// Built-in (offline) tuner: understands common complaints and uses measured data when there is some.
// =====================================================================================================================

public static class OfflineTuner
{
    public sealed record Intent(string Name, string[] Words);

    /// <summary>One-press quick fixes for the in-game quick menu.</summary>
    public static readonly string[] QuickFixes = { "Aim feels floaty / slow", "I overshoot targets", "Can't track at range", "Aim feels shaky", "Input feels laggy", "Stick drifts" };

    private static readonly Intent[] Intents =
    {
        new("slow", new[] { "floaty", "slow", "sluggish", "heavy", "can't turn", "cant turn", "turn faster", "too slow", "lazy", "mud", "keep up" }),
        new("overshoot", new[] { "overshoot", "over shoot", "too fast", "twitchy", "jumpy", "fly past", "flying past", "overflick", "go past", "past the target", "touchy" }),
        new("range", new[] { "range", "long range", "far", "distance", "sniper", "snipe", "small targets", "can't track", "cant track", "tracking at" }),
        new("shaky", new[] { "shaky", "shake", "jitter", "jittery", "wobbly", "unsteady", "trembling", "not smooth" }),
        new("lag", new[] { "lag", "laggy", "delay", "input lag", "latency", "late", "behind", "unresponsive", "response" }),
        new("drift", new[] { "drift", "drifts", "moves by itself", "moving on its own", "moves on its own", "creep", "deadzone" }),
        new("close", new[] { "close range", "up close", "cqb", "smg", "shotgun", "close quarters" }),
        new("fire", new[] { "fire late", "shoot late", "trigger", "hair trigger", "fire faster" }),
        new("aimassist", new[] { "aim assist", "aimassist", "sticky", "rotational", "assist" }),
        new("sprint", new[] { "sprint", "movement", "move faster", "strafe" }),
        new("recoil", new[] { "recoil", "kick", "spray", "pull down" }),
    };

    public static List<string> Detect(string text)
    {
        var t = " " + text.ToLowerInvariant() + " ";
        return Intents.Where(i => i.Words.Any(w => t.Contains(w))).Select(i => i.Name).Distinct().ToList();
    }

    public static AiPlan Plan(string text, Profile p, AimAnalyzer? measured = null)
    {
        var b = new PlanBuilder(p); var tips = new List<string>(); var said = new List<string>();
        var intents = Detect(text);
        bool close = intents.Contains("close");
        foreach (var i in intents)
        {
            switch (i)
            {
                case "slow":
                    said.Add("speeding up your aim");
                    if (b.Value("right.rampTime") > 0.12f) b.Set("right.rampTime", 0.08f, "Turning reaches full speed sooner.");
                    if (b.Value("right.rcFilter") is > 0 and < 25) b.Set("right.rcFilter", 0, "Smoothing was adding delay.");
                    if (b.Value("right.curve") == 1 && b.Value("right.exponent") > 1.2f) b.Set("right.exponent", b.Value("right.exponent") - 0.2f, "Less slowdown near the centre.");
                    else b.Set("right.sensitivity", b.Value("right.sensitivity") + 0.05f, "A little more turn speed.");
                    if (b.Value("aim.slowdown") >= 0.5f && b.Value("aim.scale") < 0.7f) b.Set("aim.scale", b.Value("aim.scale") + 0.08f, "Less slowdown while aiming.");
                    break;
                case "overshoot":
                    said.Add("adding control as you arrive on target");
                    if (b.Value("right.curve") == 0) { b.Set("right.curve", 1, "Curved response: fine near the centre, fast at the edge."); b.Set("right.exponent", 1.25f, "Gentle curve."); }
                    else if (b.Value("right.curve") == 1) b.Set("right.exponent", b.Value("right.exponent") + 0.15f, "Finer small movements.");
                    if (close) { b.Set("aim.curveOn", 1, "Aiming curve for close fights."); b.Set("aim.curveFineness", 0.35f, "Light fineness so you still snap."); }
                    else if (b.Value("aim.slowdown") >= 0.5f) b.Set("aim.scale", b.Value("aim.scale") - 0.05f, "Slightly slower while aiming.");
                    break;
                case "range":
                    said.Add("making long-range tracking finer");
                    b.Set("aim.slowdown", 1, "Slow down while aiming.");
                    b.Set("aim.curveOn", 1, "Separate aiming curve.");
                    b.Set("aim.curveFineness", Math.Max(0.55f, b.Value("aim.curveFineness")), "Fine control for small corrections at range.");
                    break;
                case "shaky":
                    said.Add("steadying small movements");
                    if (b.Value("right.antiShake") == 0 || b.Value("right.antiShake") > 3) b.Set("right.antiShake", 2.5f, "Light smoothing on slow movements only.");
                    if (b.Value("right.deadzone") < 0.03f) b.Set("right.deadzone", 0.035f, "Ignores tiny unintended thumb movement.");
                    break;
                case "lag":
                    said.Add("cutting the delay Spartan adds");
                    if (b.Value("right.rcFilter") > 0) b.Set("right.rcFilter", 0, "RC filter off — it delays every movement.");
                    if (b.Value("right.antiShake") is > 0 and < 2.5f) b.Set("right.antiShake", 2.5f, "Lighter anti-shake.");
                    if (b.Value("right.rampTime") > 0.1f) b.Set("right.rampTime", 0.08f, "Faster ramp-up.");
                    if (b.Value("aim.blend") > 0.05f) b.Set("aim.blend", 0.04f, "Aim slowdown kicks in sooner.");
                    if (b.Value("fire.deadzone") > 0.04f) b.Set("fire.deadzone", 0.02f, "Fire registers sooner.");
                    tips.Add("Play wired or on the 2.4 GHz dongle, and keep the game at a high, steady FPS — that's where most delay comes from.");
                    break;
                case "drift":
                    said.Add("dealing with drift");
                    if (b.Value("right.deadzone") < 0.06f) b.Set("right.deadzone", b.Value("right.deadzone") + 0.02f, "Covers the drift for now.");
                    tips.Add("Run Pro Tuner → Auto-calibrate: it measures the drift and sets the smallest deadzone that hides it. Check Controller health to see if it's getting worse.");
                    break;
                case "fire":
                    said.Add("making fire react sooner");
                    b.Set("fire.deadzone", 0.02f, "Less travel before a shot.");
                    tips.Add("You fire with RB, which is already instant. If you mean the trigger, turn on hair-trigger fire.");
                    break;
                case "aimassist":
                    said.Add("keeping aim assist working well");
                    if (b.Value("right.deadzone") > 0.06f) b.Set("right.deadzone", 0.04f, "Aim assist only helps while the stick is moving — a big deadzone hides small movement.");
                    if (b.Value("right.antiDeadzone") > 0) b.Set("right.antiDeadzone", 0, "Avoid double deadzone handling with in-game stick min 0.");
                    tips.Add("In Warzone: Aim Assist Default, Right Stick Min 0, and keep your thumb moving while you track — Pro Tuner → Warzone matcher lists the rest.");
                    break;
                case "sprint":
                    said.Add("making movement reach full speed sooner");
                    b.Set("left.outerDeadzone", Math.Max(0.1f, b.Value("left.outerDeadzone")), "Reach full sprint before the stick's edge.");
                    break;
                case "recoil":
                    tips.Add("Recoil control is your own skill — the Trainer's Recoil drill practises the pull-down. Spartan won't move your aim for you (that gets accounts banned).");
                    break;
            }
        }
        // Measured data refines the answer.
        if (measured != null)
        {
            if (!double.IsNaN(measured.Overshoot) && measured.Overshoot > 28 && !intents.Contains("overshoot") && !intents.Contains("slow"))
            { b.Set("right.exponent", Math.Max(1.2f, b.Value("right.exponent") + 0.1f), $"Your drills show {measured.Overshoot:0} px overshoot."); if (b.Value("right.curve") == 0) b.Set("right.curve", 1, "Curve needed for the finer exponent."); }
            if (!double.IsNaN(measured.Shake) && measured.Shake > 2.2 && !intents.Contains("shaky"))
                b.Set("right.antiShake", 2.5f, $"Your drills show a shaky thumb (score {measured.Shake:0.0}).");
        }
        var changes = b.Changes;
        string reply = intents.Count == 0
            ? "I couldn't tell what feels off. Try words like floaty, overshoot, shaky, laggy, drift, can't track at range, or close range."
            : changes.Count == 0 ? "Your settings already match that — nothing to change." + (tips.Count > 0 ? "" : " Try a Trainer drill so I can measure it.")
            : "OK — " + string.Join(", ", said) + ". Here's what I'd change:";
        return new AiPlan(reply, changes, tips, "Built-in");
    }

    /// <summary>One suggestion after a match, from the stats (or null when nothing stands out).</summary>
    public static AiPlan? AfterMatch(MatchReport last, IReadOnlyList<MatchReport> history, Profile p)
    {
        var lines = SessionCoach.Compare(last, history);
        var b = new PlanBuilder(p);
        string? why = null;
        var pool = history.Where(r => r != last && r.Minutes >= 5).ToList();
        if (pool.Count < 3 || last.Minutes < 3) return null;
        double best = pool.OrderByDescending(r => r.TrackingPercent).Take(Math.Max(3, pool.Count / 5)).Average(r => r.TrackingPercent);
        if (last.TrackingPercent < best - 8)
        {
            if (last.RightDeadzone > 0 && pool.Where(r => r.RightDeadzone > 0).ToList() is { Count: >= 2 } k && last.RightDeadzone > k.Average(r => r.RightDeadzone) + 0.01)
            { b.Set("right.deadzone", (float)k.Average(r => r.RightDeadzone), "Your best matches used a smaller deadzone."); why = "Tracking dropped and your deadzone is bigger than in your best matches."; }
            else if (last.AvgAdsSeconds > 1.6 && b.Value("aim.curveFineness") < 0.5f)
            { b.Set("aim.curveOn", 1, "Finer control during long ADS fights."); b.Set("aim.curveFineness", 0.5f, "Fine aiming curve."); why = "Tracking dropped in long-range fights."; }
        }
        if (why == null) return null;
        return new AiPlan(why + " " + (lines.FirstOrDefault() ?? ""), b.Changes, new(), "Built-in (after match)");
    }
}

// =====================================================================================================================
// Explain my settings — plain English, no AI needed.
// =====================================================================================================================

public static class SettingsExplainer
{
    public static List<string> Explain(Profile p, AppSettings? app = null)
    {
        var o = new List<string>(); var r = p.RightStick; var l = p.LeftStick;
        o.Add($"Profile \"{p.Name}\" sends games a virtual {(p.Output == VirtualPadType.DualShock4 ? "DualShock 4" : "Xbox controller")}.");
        bool lb = p.AimOnBumpers || (app?.AimOnBumpers ?? false);
        o.Add(lb ? "You aim with LB and fire with RB (Warzone: Trigger Flip on)." : "You aim with LT and fire with RT.");
        o.Add($"Aim stick: ignores movement under {r.InnerDeadzone * 100:0.#}%" + (r.CenterOffset.Length > 0.005f || r.RangeScale > 1.001f ? ", calibrated for your stick's centre and reach" : "") + ".");
        o.Add(r.Curve switch
        {
            CurveKind.Linear => "Aim curve is linear: half the stick = half the speed.",
            CurveKind.Custom => "Aim curve is your own custom curve from the Pro Tuner.",
            CurveKind.Exponential => $"Aim curve is exponential ({r.Exponent:0.00}): {(r.Exponent > 1 ? "fine near the centre, fast at the edge" : "quick off the centre")}.",
            _ => $"Aim curve: {r.Curve}.",
        });
        if (Math.Abs(r.Sensitivity - 1) > 0.01f) o.Add($"Aim speed is {(r.Sensitivity > 1 ? "boosted" : "reduced")} to {r.Sensitivity:0.00}×.");
        if (r.RampTime > 0) o.Add($"Turning ramps up to full speed over {r.RampTime:0.00}s when you hold the stick at the edge.");
        if (r.AntiShake > 0 || r.RcFilterHz > 0) o.Add("Smoothing is on for the aim stick" + (r.RcFilterHz > 0 ? $" (RC filter {r.RcFilterHz:0} Hz — adds delay)" : " (only on slow movements)") + ".");
        else o.Add("No smoothing on the aim stick — the fastest response.");
        if (p.AimSlowdown.Enabled)
            o.Add($"While aiming, the stick slows to {p.AimSlowdown.Scale * 100:0}%" + (p.AimSlowdown.UseAdsCurve ? " and switches to your aiming curve" : "") + $", fading in over {p.AimSlowdown.Blend:0.00}s.");
        o.Add($"Movement stick deadzone {l.InnerDeadzone * 100:0.#}%" + (l.OuterDeadzone >= 0.08f ? ", full sprint before the edge." : "."));
        if (p.RightTrigger.Instant) o.Add("Fire trigger is a hair-trigger.");
        if (p.HapticShots.Enabled) o.Add("You feel a buzz for every shot.");
        if (p.Gyro.Output != GyroOutput.Off) o.Add($"Gyro aiming is on ({p.Gyro.Output}), {(p.Gyro.MixWithStick ? "added on top of the stick" : "replacing the stick")}.");
        if (p.WeaponSwap.Enabled) o.Add("Weapon presets follow your swaps (tap Y).");
        if (p.Weapons.Count > 0) o.Add($"{p.Weapons.Count} per-weapon presets adjust speed and curve by gun class.");
        return o;
    }
}

// =====================================================================================================================
// Claude: prompt building and safe parsing of its answer.
// =====================================================================================================================

public static class ClaudePrompt
{
    public const string System =
        "You are the tuning assistant inside Spartan Controller Pro, a Windows controller configurator used mainly for Call of Duty: Warzone. " +
        "The player aims with LB and fires with RB. You may ONLY change the settings listed, each within its min..max. " +
        "Never suggest anti-recoil scripts, jitter/aim-assist exploits, macros that aim or shoot, or anything that breaks game rules; " +
        "if asked, say you can't and offer legit help (practice, the Trainer's recoil drill, settings). " +
        "Prefer few, small, well-explained changes. Reply ONLY with JSON: " +
        "{\"reply\": \"short friendly answer\", \"changes\": [{\"id\": \"setting.id\", \"value\": number, \"why\": \"short reason\"}], \"tips\": [\"optional tip\"], " +
        "\"ingame\": [{\"setting\": \"Warzone setting name\", \"value\": \"value\"}]}. Use 1/0 for on/off. \"ingame\" only when reading a settings screenshot.";

    public static string User(string question, Profile p, AimAnalyzer? a, IReadOnlyList<MatchReport>? reports)
    {
        var sb = new StringBuilder();
        sb.AppendLine("Player says: " + question);
        sb.AppendLine().AppendLine("Current settings (id = value (label; min..max; meaning)):").AppendLine(SettingCatalog.Describe(p));
        if (a != null && (!double.IsNaN(a.Shake) || !double.IsNaN(a.Overshoot)))
            sb.AppendLine().AppendLine($"Measured in drills: shake {a.Shake:0.0}, overshoot {a.Overshoot:0} px, time to target {a.Acquire:0.00} s, tracking trail {a.Trail:0} px.");
        if (reports is { Count: > 0 })
        {
            sb.AppendLine().AppendLine("Recent matches (tracking % while aiming, minutes, avg ADS s):");
            foreach (var r in reports.TakeLast(8)) sb.AppendLine($"- {r.Started:MMM d}: {r.TrackingPercent:0}% , {r.Minutes:0} min, ADS {r.AvgAdsSeconds:0.0}s, profile {r.Profile}");
        }
        return sb.ToString();
    }

    /// <summary>Turns Claude's text into a plan. Unknown settings are dropped and values clamped, whatever it says.</summary>
    public static (AiPlan Plan, List<(string Setting, string Value)> InGame) Parse(string text, Profile p)
    {
        var ingame = new List<(string, string)>();
        int a = text.IndexOf('{'), z = text.LastIndexOf('}');
        if (a < 0 || z <= a) return (new AiPlan(text.Trim(), new(), new(), "Claude"), ingame);
        try
        {
            using var doc = JsonDocument.Parse(text[a..(z + 1)]);
            var root = doc.RootElement;
            string reply = root.TryGetProperty("reply", out var rp) ? rp.GetString() ?? "" : "";
            var b = new PlanBuilder(p);
            if (root.TryGetProperty("changes", out var ch) && ch.ValueKind == JsonValueKind.Array)
                foreach (var c in ch.EnumerateArray())
                {
                    string id = c.TryGetProperty("id", out var i) ? i.GetString() ?? "" : "";
                    float v = c.TryGetProperty("value", out var vv) ? vv.ValueKind switch
                    {
                        JsonValueKind.Number => vv.GetSingle(), JsonValueKind.True => 1, JsonValueKind.False => 0,
                        JsonValueKind.String => float.TryParse(vv.GetString(), NumberStyles.Float, CultureInfo.InvariantCulture, out var f) ? f : float.NaN,
                        _ => float.NaN,
                    } : float.NaN;
                    string why = c.TryGetProperty("why", out var w) ? w.GetString() ?? "" : "";
                    b.Set(id, v, why);
                }
            var tips = root.TryGetProperty("tips", out var t) && t.ValueKind == JsonValueKind.Array ? t.EnumerateArray().Select(x => x.GetString() ?? "").Where(x => x.Length > 0).ToList() : new List<string>();
            if (root.TryGetProperty("ingame", out var ig) && ig.ValueKind == JsonValueKind.Array)
                foreach (var g in ig.EnumerateArray())
                    ingame.Add((g.TryGetProperty("setting", out var s) ? s.GetString() ?? "" : "", g.TryGetProperty("value", out var v2) ? v2.ToString() : ""));
            return (new AiPlan(reply, b.Changes, tips, "Claude"), ingame);
        }
        catch { return (new AiPlan(text.Trim(), new(), new(), "Claude"), ingame); }
    }
}
