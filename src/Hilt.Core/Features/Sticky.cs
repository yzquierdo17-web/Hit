using Hilt.Core.Model;
using Hilt.Core.Profiles;

namespace Hilt.Core.Features;

/// <summary>
/// "Spartan Sticky": a profile built to keep Call of Duty's own aim assist locked on as much as possible, for a
/// player who aims on LB and fires on RB, fights close-to-mid range and tends to overshoot up close.
///
/// How it gets "sticky" without adding any aim help of its own:
///  • Rotational aim assist only works at full strength while the right stick is tracking, so every tiny
///    right-stick movement reaches the game: very small deadzone, no smoothing, no ramp, no stacked curves.
///  • Overshooting throws the crosshair out of the assist "bubble". While aiming, a gentle ADS curve keeps the
///    first part of the stick full-strength (so micro-tracking still registers) but tames the middle of the
///    stick, where up-close overshoot happens. Full deflection stays 100% so fast strafes can still be tracked.
///  • Strafing feeds rotational assist too, so the left stick reacts instantly.
/// Everything here is ordinary stick tuning — no automatic aim, no jitter, no recoil scripts.
/// </summary>
public static class Sticky
{
    public const string Name = "Spartan Sticky";

    /// <summary>
    /// Spartan Curve — the right-stick curve (output at stick 1/8 … 8/8), built for aim assist:
    ///  • 0–25%: almost linear (0.10, 0.20) — micro-tracking always reaches the game, so rotational aim assist stays
    ///    switched on and small corrections aren't swallowed by a slow start (the weak spot of Dynamic/Standard).
    ///  • 25–65%: a little under linear (0.30, 0.41, 0.53) — the "precision band" where up-close overshoot happens,
    ///    so the crosshair settles on the target instead of flying past it.
    ///  • 65–100%: climbs steeply (0.67, 0.83, 1.00) — full turn speed is still there for strafing targets and 180s.
    /// It replaces the game's Dynamic curve (set Aim response curve to Linear in game), so there's exactly one curve.
    /// </summary>
    public static readonly float[] SpartanCurve = { 0.10f, 0.20f, 0.30f, 0.41f, 0.53f, 0.67f, 0.83f, 1f };

    /// <summary>ADS curve (output at stick 1/8 … 8/8): full-strength micro range, tamed middle, full top.</summary>
    public static readonly float[] BaseAdsCurve = { 0.12f, 0.23f, 0.33f, 0.44f, 0.56f, 0.70f, 0.85f, 1f };

    public static Profile Preset()
    {
        var p = AimAssist.CompetitivePreset();
        p.Name = Name;
        p.Notes =
            "Made for how you play: aim on LB, fire on RB, close-to-mid fights, and a habit of overshooting up close. " +
            "Keep your right thumb moving a little on the target — that's what keeps rotational aim assist switched on. " +
            "Strafe while you shoot. Press \"Tune to my matches\" on the Aim page after a few matches and Spartan " +
            "adjusts this profile to your own numbers.  IN GAME: " +
            string.Join(" · ", InGame.Select(x => $"{x.Setting} {x.Value}"));
        p.RightStick.InnerDeadzone = 0.02f;
        p.RightStick.OuterDeadzone = 0.01f;
        // Spartan Curve: the ONLY right-stick curve (set the in-game curve to Linear so they don't stack).
        p.RightStick.Curve = CurveKind.Custom;
        p.RightStick.CustomCurve = (float[])SpartanCurve.Clone();
        p.GameCurveLinear = true;
        p.RightStick.AntiShake = 0f;
        p.RightStick.RcFilterHz = 0f;
        p.RightStick.RampTime = 0f;
        p.RightStick.SnapbackGuard = true;
        p.LeftStick.InnerDeadzone = 0.03f;
        p.LeftStick.OuterDeadzone = 0.03f;          // full strafe speed a little early
        p.AimSlowdown = new AimSlowdownSettings
        {
            Enabled = true, Button = Btn.LTDigital,  // follows the app's LB/LT layout when installed
            Scale = 0.92f, Blend = 0.04f, AffectsGyro = false,
            UseAdsCurve = true, AdsCurve = (float[])BaseAdsCurve.Clone(),
        };
        p.Precision = new PrecisionSettings { Scale = 0.7f, Exponent = 1.25f, AffectsGyro = true };
        p.Weapons = StickyWeapons.From(p.AimSlowdown.AdsCurve, p.AimSlowdown.Scale);
        p.ThumbRest = new ThumbRestSettings { Enabled = true };
        MovementTune(p.LeftStick);
        AddTuneSwitch(p);
        // Tap Y (swap weapon in game) and the tune swaps with it: primary = AR / mid, secondary = SMG / close.
        p.WeaponSwap = new WeaponSwapSettings { Enabled = true, Button = Btn.Y, Primary = 1, Secondary = 0, MaxTapSeconds = 0.35f };
        return p;
    }

    /// <summary>
    /// Snappier strafing and slide cancels: movement starts faster from small pushes (fast-rise curve), full speed
    /// arrives a little before the edge, diagonals are full speed (square gate), and stick bounce on release can't
    /// flick you the other way. Game left stick min should be 0.
    /// </summary>
    public static readonly float[] MovementCurve = { 0.22f, 0.40f, 0.55f, 0.68f, 0.79f, 0.88f, 0.95f, 1f };

    public static void MovementTune(StickSettings l)
    {
        l.InnerDeadzone = 0.03f;
        l.OuterDeadzone = 0.08f;
        l.AntiDeadzone = 0f;
        l.Shape = DeadzoneShape.ScaledRadial;
        l.Curve = CurveKind.Custom;
        l.CustomCurve = (float[])MovementCurve.Clone();
        l.Gate = Gate.Square;
        l.SnapbackGuard = true;
        l.AntiShake = 0f; l.RcFilterHz = 0f; l.RampTime = 0f;
    }

    public static bool HasMovementTune(StickSettings l) => l.Curve == CurveKind.Custom && l.Gate == Gate.Square && l.CustomCurve is { Length: 8 } c && c[0] >= 0.2f;

    /// <summary>Double-tap Home = next weapon tune (keeps tap = Home, hold = quick menu).</summary>
    public static void AddTuneSwitch(Profile p)
    {
        p.Map.TryGetValue(Btn.Guide, out var m);
        m ??= new ButtonMap { Tap = ActionBinding.Pad(Btn.Guide), Hold = new ActionBinding { Kind = ActionKind.Overlay }, HoldTime = 0.6f };
        m.DoubleTap = new ActionBinding { Kind = ActionKind.WeaponNext };
        m.DoubleTapWindow = 0.3f;
        p.Map[Btn.Guide] = m;
    }

    public const string Name2 = "Spartan Sticky 2";
    public static bool IsSticky(string name) => name == Name || name == Name2 || name == Name4;
    /// <summary>The base preset for a Sticky profile name (for learning and "Tune to my matches").</summary>
    public static Profile BaseFor(string name) => name == Name4 ? Preset4() : name == Name2 ? Preset2() : Preset();

    /// <summary>
    /// Spartan Sticky 2 = Spartan Sticky + gyro aiming, tuned so aim assist stays ON:
    ///  • Gyro feeds the RIGHT STICK (never mouse — mouse input switches CoD to mouse aiming and kills aim assist).
    ///  • Gyro is ADDED to your thumb, not replacing it, so thumb tracking still drives rotational aim assist and
    ///    gyro does the fine corrections on top. Gyro output is stick input, so the game's assist treats it as tracking.
    ///  • Only while aiming (LB): hip-fire, sprinting and looting stay stick-only, no accidental drift.
    ///  • Low sensitivity for precision (240°/s = full stick): your wrist makes micro-corrections; big turns stay on
    ///    the stick. Light acceleration so a quick wrist flick still catches a fast strafe.
    ///  • Tremor removal that keeps micro-movements, vertical 85% (wrists move more up/down — also steadies sprays),
    ///    small anti-deadzone so tiny wrist motion reaches the game with in-game deadzone at 0.
    /// Needs a controller with a gyro that Spartan can read: DualSense / DualShock 4 (or Saber in Switch mode).
    /// </summary>
    public static Profile Preset2()
    {
        var p = Preset();
        p.Name = Name2;
        p.Notes = "Spartan Sticky plus gyro: tilt the controller for fine corrections while you aim (LB); your thumb still does the big moves and keeps aim assist on. " +
                  "Gyro feeds the right stick, so CoD still sees a controller with full aim assist. Works with a DualSense or DualShock 4 (Saber only in Switch mode). " +
                  "Put the controller flat and still for 3 seconds after connecting so the gyro calibrates.  " + p.Notes;
        p.Gyro = new GyroSettings
        {
            Output = GyroOutput.RightStick, MixWithStick = true,
            Activation = GyroActivation.WhileHeld, ActivationButton = Btn.LTDigital,   // follows the LB aim layout
            Space = GyroSpace.Player,
            StickFullScaleDps = 240f, StickAntiDeadzone = 0.05f,
            Tightening = 2.0f, Deadzone = 0.4f, SmoothBelow = 5f,
            AccelMultiplier = 1.3f, LowSpeed = 30f, HighSpeed = 160f,
            VerticalScale = 0.85f, AutoCalibrate = true,
        };
        return p;
    }

    public const string Name4 = "Spartan Sticky 4";

    /// <summary>
    /// Spartan Sticky 4 — gyro built around MAXIMUM aim assist, for Modern Warfare 4 and Warzone:
    ///  • Your thumb stays in charge of tracking, so rotational aim assist keeps doing the heavy lifting. Gyro is capped
    ///    at 30% of the stick: it can only make fine corrections, never a big swing that drags the crosshair out of the
    ///    assist "bubble".
    ///  • Gyro output is right-stick input (never mouse), so the game sees a controller and treats the corrections as
    ///    tracking — that keeps the assist engaged, it doesn't fight it.
    ///  • Very fine (300°/s = full stick) and no acceleration: the same wrist movement always moves the same amount,
    ///    so corrections are predictable inside the slowdown zone.
    ///  • Stronger tremor removal + extra smoothing for slow movement so the crosshair holds dead still on a target.
    ///  • 80% vertical (steadier sprays) and only while aiming (LB).
    /// In game: Target Aim Assist ON, ADS Aim Assist ON, the game's own Motion Sensor OFF (Spartan does the gyro).
    /// </summary>
    public static Profile Preset4()
    {
        var p = Preset();
        p.Name = Name4;
        p.Notes = "Gyro tuned for the strongest aim assist in MW4 and Warzone: your thumb does the tracking (that's what aim assist locks onto), the gyro only adds small, capped corrections while you aim (LB). " +
                  "In game: Target Aim Assist ON, ADS Aim Assist ON, Motion Sensor (gyro) OFF — Spartan does the gyro. Works with a DualSense or DualShock 4. " +
                  "Lay the controller flat for 3 seconds after connecting so the gyro calibrates.  " + p.Notes;
        p.Gyro = new GyroSettings
        {
            Output = GyroOutput.RightStick, MixWithStick = true,
            Activation = GyroActivation.WhileHeld, ActivationButton = Btn.LTDigital,
            Space = GyroSpace.Player,
            StickFullScaleDps = 300f, StickAntiDeadzone = 0.04f, MaxStickContribution = 0.30f,
            Tightening = 2.5f, Deadzone = 0.5f, SmoothBelow = 7f,
            AccelMultiplier = 1f, LowSpeed = 30f, HighSpeed = 160f,
            VerticalScale = 0.8f, AutoCalibrate = true,
        };
        return p;
    }

    /// <summary>In-game settings that go with Spartan Sticky (Warzone / Black Ops menus).</summary>
    public static readonly (string Setting, string Value)[] InGame =
    {
        ("Target / ADS aim assist", "On / On (MW4 and Warzone: both switches On)"),
        ("Aim assist type (games that have it)", "Precision — strongest slowdown when your crosshair is on the target"),
        ("Motion sensor / gyro (in game)", "Off — Spartan does the gyro"),
        ("Aim response curve", "Linear (Spartan Curve does the shaping — Dynamic would stack a second curve)"),
        ("Sensitivity", "1.50 / 1.50 (up close you overshoot less than at 1.60)"),
        ("ADS multiplier / ADS Focus", "0.95 / 0.90"),
        ("Right stick min / max", "0 / 99"),
        ("Left stick min / max", "0 / 75"),
        ("Trigger flip", "On (you aim LB, fire RB)"),
        ("ADS transition", "Instant"),
        ("Vibration / trigger effect", "Off / Off"),
    };

    public sealed record Trait(string Title, string Detail);
    public sealed record Result(Profile Profile, List<Trait> Traits, int Matches);

    /// <summary>
    /// Reads your recorded matches and tunes Spartan Sticky to them. With no history it returns the base preset.
    /// Only real matches (3+ minutes) count; the last 15 are used so the profile follows how you play now.
    /// </summary>
    public static Result FromHistory(IEnumerable<MatchReport> reports, Profile? baseProfile = null)
    {
        var p = baseProfile ?? Preset();
        var games = reports.Where(r => r.Minutes >= 3 && r.AdsCount > 0).OrderBy(r => r.Started).TakeLast(15).ToList();
        var traits = new List<Trait>();
        var a = p.AimSlowdown;
        var curve = (float[])BaseAdsCurve.Clone();
        float scale = 0.92f, dz = 0.02f;

        if (games.Count == 0)
        {
            traits.Add(new("No matches recorded yet", "Using the base Sticky setup made for an aggressive LB/RB close-range player. Play 3 or more matches with Spartan running, then press \"Tune to my matches\" again."));
            return new(p, traits, 0);
        }

        double track = games.Average(g => g.TrackingPercent);
        double activity = games.Average(g => g.RightStickActivity);
        double adsSec = games.Average(g => g.AvgAdsSeconds);
        double aimPct = games.Average(g => g.AimPercent);
        var small = games.Where(g => g.SmallestMovement > 0).Select(g => (double)g.SmallestMovement).DefaultIfEmpty(0).Average();

        // 1) Thumb resting while aiming = rotational aim assist mostly off.
        if (track < 50)
        {
            traits.Add(new($"Your thumb rests while aiming (tracking {track:0}%)", "Aim assist is strongest while the right stick moves. Small movements now reach the game a little stronger so the assist stays switched on. Keep your thumb nudging toward the target."));
            curve[0] = 0.14f; curve[1] = 0.25f; dz = 0.015f;
        }
        else if (track >= 70)
            traits.Add(new($"You track a lot (tracking {track:0}%)", "Good: you keep the assist switched on. Nothing to change here."));
        else
            traits.Add(new($"Tracking {track:0}% of aiming time", "Decent. Aim for 70%+ by keeping the right thumb moving on targets."));

        // 2) Big right-stick inputs while aiming = overshooting.
        if (activity > 0.45)
        {
            traits.Add(new("You push the stick hard while aiming", "That throws the crosshair past targets up close. The middle of the stick is tamed more while aiming; full push is still 100% for fast strafes."));
            scale = 0.88f;
            curve[3] = 0.40f; curve[4] = 0.52f; curve[5] = 0.66f; curve[6] = 0.82f;
        }
        else if (activity < 0.2)
        {
            traits.Add(new("You make small, careful aim movements", "The ADS curve is kept closer to normal so you don't feel slowed down."));
            scale = 0.95f;
            curve[3] = 0.47f; curve[4] = 0.59f; curve[5] = 0.72f; curve[6] = 0.86f;
        }

        // 3) How you fight.
        if (adsSec > 0 && adsSec < 0.9)
        {
            traits.Add(new($"Quick-scope fighter (ADS {adsSec:0.0} s on average)", "You aim in and out fast, so the ADS curve blends in almost instantly (0.02 s)."));
            a.Blend = 0.02f;
        }
        else if (adsSec > 2.0)
        {
            traits.Add(new($"You hold angles (ADS {adsSec:0.0} s on average)", "Finer control for long range: the first part of the ADS curve is a touch slower. For snipers, use Sniper mode from the Home-button menu."));
            curve[0] = Math.Min(curve[0], 0.10f); curve[1] = Math.Min(curve[1], 0.21f);
            a.Blend = 0.06f;
        }
        if (aimPct < 25)
            traits.Add(new($"Lots of hip-fire (aiming {aimPct:0}% of the time)", "Hip-fire uses the normal Linear stick, untouched, so close-range hip-fire stays fast."));

        // 4) Deadzone: as small as your stick allows.
        if (small > 0 && small < dz + 0.005) dz = Math.Max(0.01f, (float)small - 0.003f);
        traits.Add(new($"Right stick deadzone {dz:0.000}", "As small as your stick allows, so the tiniest tracking input counts. If the crosshair ever drifts on its own, raise it one step on the Sticks page."));

        // 5) Learn from your own best games: the deadzone that gave the best tracking wins.
        var byDz = games.Where(g => g.RightDeadzone >= 0).GroupBy(g => Math.Round(g.RightDeadzone, 2)).Where(g => g.Count() >= 2)
                        .Select(g => (Dz: (float)g.Key, Track: g.Average(x => x.TrackingPercent))).OrderByDescending(x => x.Track).ToList();
        if (byDz.Count >= 2 && byDz[0].Track - byDz[^1].Track >= 5)
        {
            dz = Math.Clamp(byDz[0].Dz, 0.01f, 0.06f);
            traits.Add(new($"Your best games used deadzone {dz:0.00}", $"You tracked {byDz[0].Track:0}% with it vs {byDz[^1].Track:0}% with {byDz[^1].Dz:0.00}, so Spartan uses yours."));
        }

        p.RightStick.InnerDeadzone = Math.Clamp(dz, 0.01f, 0.06f);
        a.Enabled = true; a.UseAdsCurve = true;
        a.Scale = Math.Clamp(scale, 0.75f, 1f);
        a.AdsCurve = Monotonic(curve);
        p.Weapons = StickyWeapons.From(a.AdsCurve, a.Scale);
        return new(p, traits, games.Count);
    }

    /// <summary>Keeps a curve rising, inside 0–1, ending at exactly 1.</summary>
    public static float[] Monotonic(float[] c)
    {
        var r = new float[8];
        float prev = 0;
        for (int i = 0; i < 8; i++) { r[i] = Math.Clamp(Math.Max(c[i], prev + 0.01f), 0.01f, 1f); prev = r[i]; }
        r[7] = 1f;
        return r;
    }
}
