using Hilt.Core.Model;

namespace Hilt.Core.Profiles;

/// <summary>
/// Helps the game's own aim assist work as well as it can. In current Call of Duty, rotational aim assist only
/// reaches full strength while the right stick is giving tracking input — so every small right-stick movement
/// needs to reach the game, unfiltered and without extra delay. Hilt never adds aim help of its own.
/// </summary>
public static class AimAssist
{
    public sealed record Check(bool Ok, string Text);

    /// <summary>Settings that weaken in-game aim assist or add delay, explained in plain words.</summary>
    public static List<Check> Review(Profile p, bool gameUsesDynamicCurve = true)
    {
        if (p.GameCurveLinear) gameUsesDynamicCurve = false;
        var r = p.RightStick; var l = p.LeftStick; var list = new List<Check>();
        list.Add(r.InnerDeadzone <= 0.06f
            ? new(true, $"Right stick deadzone {r.InnerDeadzone:0.00} — small aim corrections reach the game.")
            : new(false, $"Right stick deadzone {r.InnerDeadzone:0.00} is large: small tracking movements are dropped, so rotational aim assist kicks in less. Try ≤ 0.05 (TMR sticks rarely need more)."));
        list.Add(r.Curve == CurveKind.Linear || !gameUsesDynamicCurve
            ? new(true, r.Curve == CurveKind.Linear ? "Right stick curve is Linear in Spartan — the game's Dynamic curve is the only curve applied."
                                                    : "Spartan's curve is the only curve — keep the in-game Aim response curve on Linear.")
            : new(false, $"Right stick curve is {r.Curve} in Spartan AND Dynamic in game — two curves stack and make small movements too slow. Set Spartan to Linear."));
        list.Add(r.AntiShake <= 1.5f && (r.RcFilterHz == 0 || r.RcFilterHz >= 40)
            ? new(true, "No heavy smoothing on the right stick — no added aim delay.")
            : new(false, "Right stick smoothing (anti-shake/RC filter) is heavy and adds delay to aim. Keep anti-shake ≤ 1.5 and RC filter off or ≥ 40 Hz."));
        list.Add(r.RampTime <= 0.05f
            ? new(true, "No ramp-up on the right stick.")
            : new(false, "Ramp-up on the right stick delays your first tracking input — turn it off for CoD."));
        list.Add(p.Gyro.Output != GyroOutput.Mouse
            ? new(true, p.Gyro.Output == GyroOutput.Off ? "Gyro off." : "Gyro feeds the right stick, so the game still sees a controller and keeps aim assist.")
            : new(false, "Gyro is set to Mouse — mouse input switches CoD to mouse aiming and turns aim assist OFF. Use Right stick instead."));
        list.Add(p.Gyro.Output == GyroOutput.Off || p.Gyro.MixWithStick
            ? new(true, "Gyro adds to the stick instead of replacing it.")
            : new(false, "Gyro replaces the stick while active — turn on \"Add to stick\" so your thumb's tracking still counts."));
        list.Add(!p.FlickStick.Enabled
            ? new(true, "Flick stick off.")
            : new(false, "Flick stick uses the mouse, which turns CoD aim assist off. Turn it off for CoD."));
        list.Add(r.Output == StickOutput.Stick
            ? new(true, "Right stick outputs as a stick.")
            : new(false, "Right stick isn't output as a stick — the game can't apply aim assist to it."));
        list.Add(!p.AimSlowdown.Enabled || p.AimSlowdown.Scale >= 0.6f
            ? new(true, "Aim slowdown is mild or off.")
            : new(false, "Aim slowdown below 0.6 can make tracking input too small while aiming. Use 0.7–0.9, or lower the in-game ADS multiplier instead."));
        list.Add(l.InnerDeadzone <= 0.08f
            ? new(true, "Left stick deadzone small — strafing responds immediately.")
            : new(false, "Left stick deadzone is large; strafes start late."));
        return list;
    }

    /// <summary>0–100: share of aim-assist checks this profile passes (shown as the score ring).</summary>
    public static int Score(Profile p) { var r = Review(p); return (int)Math.Round(100.0 * r.Count(c => c.Ok) / r.Count); }

    /// <summary>In-game settings that go with the competitive profile (current Warzone / Black Ops 7 menus).</summary>
    public static readonly (string Setting, string Value)[] InGame =
    {
        ("Aiming input device", "Controller"),
        ("Horizontal / vertical sensitivity", "1.60 / 1.60 (1.50 if fast, 1.70 if slow)"),
        ("ADS multiplier / ADS Focus", "1.00 / 0.90"),
        ("Custom sensitivity per zoom", "On — low zoom 0.85"),
        ("Aim response curve", "Dynamic"),
        ("ADS transition timing", "Instant"),
        ("Target aim assist / ADS aim assist", "On / On"),
        ("Motion sensor", "Off"),
        ("Left stick min / max", "0 / 70–80"),
        ("Right stick min / max", "0 / 99 (raise min one step only if it drifts)"),
        ("Left / right trigger deadzone", "0 / 0"),
        ("Vibration / trigger effect", "Off / Off"),
        ("Button layout", "Default (paddles do jump and crouch)"),
        ("Trigger flip", "Off if you aim on LT/RT · On if you aim with LB and fire with RB (then turn on \"I aim with LB\" in Spartan)"),
        ("Sprint assist", "On, delay 0, sideways + backward On"),
        ("Mantle / crouch assist", "Off / Off"),
        ("Slide/dive behavior", "Hybrid"),
        ("Field of view", "110 or lower · ADS FOV Affected · Weapon FOV Wide"),
        ("Motion blur", "World Off · Weapon Off"),
    };

    /// <summary>
    /// Sets the stick side of a profile up for in-game aim assist. gameRightMin is the in-game "Right Stick Min"
    /// deadzone (0–0.3); if you keep it above 0, Hilt lifts output just past it so nothing is lost.
    /// </summary>
    public static void Tune(Profile p, float gameRightMin = 0f, float gameLeftMin = 0f)
    {
        var r = p.RightStick;
        r.InnerDeadzone = Math.Min(r.InnerDeadzone, 0.03f);
        r.OuterDeadzone = 0.02f;
        if (!p.GameCurveLinear) r.Curve = CurveKind.Linear;
        r.Shape = DeadzoneShape.ScaledRadial;
        r.AntiShake = Math.Min(r.AntiShake, 0.8f);
        r.RcFilterHz = 0;
        r.RampTime = 0;
        r.SnapbackGuard = true;
        r.Output = StickOutput.Stick;
        r.AntiDeadzone = gameRightMin > 0 ? gameRightMin + 0.01f : 0f;
        p.LeftStick.AntiDeadzone = gameLeftMin > 0 ? gameLeftMin + 0.01f : 0f;
        p.LeftStick.InnerDeadzone = Math.Min(p.LeftStick.InnerDeadzone, 0.04f);
        p.FlickStick.Enabled = false;
        if (p.Gyro.Output == GyroOutput.Mouse) p.Gyro.Output = GyroOutput.RightStick;
        p.Gyro.MixWithStick = true;
        if (p.AimSlowdown.Scale < 0.6f) p.AimSlowdown.Scale = 0.75f;
    }

    /// <summary>
    /// Maximum aim assist and tracking on the Saber Plus: every tiny right-stick movement reaches the game instantly
    /// (rotational aim assist needs right-stick tracking input), no stacked curves, no smoothing delay,
    /// hair-trigger fire, fastest ADS, jump/crouch on the back so your thumb never leaves the right stick.
    /// </summary>
    public static Profile CompetitivePreset()
    {
        var p = WarzonePreset();
        p.Name = "Competitive — Max aim assist";
        p.Notes = "Built for maximum aim assist and tracking. Keep your right thumb moving while aiming — rotational aim assist is " +
                  "strongest when the right stick is tracking. Jump/crouch are on the back buttons so your thumb never leaves the stick. " +
                  "Match the in-game settings on the Aim page.";
        p.RightStick = new StickSettings
        {
            InnerDeadzone = 0.02f, OuterDeadzone = 0.01f, Shape = DeadzoneShape.ScaledRadial, Curve = CurveKind.Linear,
            AntiShake = 0f, RcFilterHz = 0f, SnapbackGuard = true, RampTime = 0f, Sensitivity = 1f,
        };
        p.LeftStick = new StickSettings
        {
            InnerDeadzone = 0.03f, OuterDeadzone = 0.02f, Shape = DeadzoneShape.ScaledRadial, Curve = CurveKind.Linear, SnapbackGuard = true,
        };
        p.RightTrigger = new TriggerSettings { Instant = true, Threshold = 0.04f, Deadzone = 0.01f };
        p.LeftTrigger = new TriggerSettings { Deadzone = 0.01f, MaxAt = 0.4f, Threshold = 0.06f };
        p.AimSlowdown = new AimSlowdownSettings { Enabled = false, Scale = 0.9f };
        p.Rumble.Passthrough = false;
        return p;
    }

    /// <summary>Warzone on the Saber Plus. Pair with the in-game settings listed in Notes.</summary>
    public static Profile WarzonePreset()
    {
        var p = new Profile
        {
            Name = "Warzone (Saber Plus)",
            Notes = "IN GAME: Sensitivity 1.60/1.60 · ADS multiplier 1.00 · ADS Focus 0.90 · Aim response curve Dynamic · ADS transition Instant · " +
                    "Target aim assist ON · ADS aim assist ON · Motion sensor OFF · Deadzones: Left min 0 / max 70–80, Right min 0 / max 99, triggers 0 · " +
                    "Vibration OFF · Trigger effect OFF · Button layout Default (paddles do jump/crouch) · Sprint assist ON, delay 0, sideways + backward ON (Tactical Sprint now comes from the Sprinter perk) · " +
                    "Mantle + crouch assist OFF · Slide/Dive Hybrid.  HILT: Back L = Jump, Back R = Crouch/Slide (hold = Ping), Top L = Sprint (L3), Top R = Melee (R3), " +
                    "hair-trigger fire, fast ADS. Hold Home for the quick menu.",
            Output = VirtualPadType.Xbox360,
            LeftStick = { InnerDeadzone = 0.04f, Shape = DeadzoneShape.ScaledRadial, Curve = CurveKind.Linear, SnapbackGuard = true },
            RightStick = { InnerDeadzone = 0.03f, Shape = DeadzoneShape.ScaledRadial, Curve = CurveKind.Linear, SnapbackGuard = true },
            RightTrigger = { Instant = true, Threshold = 0.05f },
            LeftTrigger = { Deadzone = 0.02f, MaxAt = 0.5f, Threshold = 0.08f },
            Gyro = { Output = GyroOutput.Off, MixWithStick = true },
            AimSlowdown = { Enabled = false, Scale = 0.85f },
            Rumble = { Passthrough = false },
        };
        p.Map[Btn.P1] = new ButtonMap { Tap = ActionBinding.Pad(Btn.A) };
        p.Map[Btn.P2] = new ButtonMap { Tap = ActionBinding.Pad(Btn.B), Hold = ActionBinding.Pad(Btn.DUp), HoldTime = 0.4f };
        p.Map[Btn.M1] = new ButtonMap { Tap = ActionBinding.Pad(Btn.LS) };
        p.Map[Btn.M2] = new ButtonMap { Tap = ActionBinding.Pad(Btn.RS) };
        p.Map[Btn.Guide] = new ButtonMap { Tap = ActionBinding.Pad(Btn.Guide), Hold = new ActionBinding { Kind = ActionKind.Overlay }, HoldTime = 0.6f };
        return p;
    }
}
