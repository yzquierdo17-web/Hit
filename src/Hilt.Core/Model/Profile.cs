using System.Text.Json.Serialization;

namespace Hilt.Core.Model;

public enum DeadzoneShape { Radial, Axial, ScaledRadial, Cross }
public enum CurveKind { Linear, Exponential, Dynamic, Aggressive, Precise, Custom }
public enum Gate { Circle, Square }

public sealed class StickSettings
{
    public float InnerDeadzone { get; set; } = 0.04f;
    public float OuterDeadzone { get; set; } = 0.02f;
    /// <summary>Lifts small outputs past the game's own built-in deadzone (e.g. CoD ~0.1).</summary>
    public float AntiDeadzone { get; set; } = 0f;
    public DeadzoneShape Shape { get; set; } = DeadzoneShape.ScaledRadial;
    public CurveKind Curve { get; set; } = CurveKind.Linear;
    public float Exponent { get; set; } = 2.0f;
    /// <summary>8-point custom curve: output at input 1/8 .. 8/8.</summary>
    public float[] CustomCurve { get; set; } = { 0.125f, 0.25f, 0.375f, 0.5f, 0.625f, 0.75f, 0.875f, 1f };
    public float Sensitivity { get; set; } = 1f;
    public Gate Gate { get; set; } = Gate.Circle;
    public bool InvertX { get; set; }
    public bool InvertY { get; set; }
    /// <summary>Anti-shake: One-Euro filter min cutoff in Hz (0 = off). Removes jitter, keeps fast flicks sharp.</summary>
    public float AntiShake { get; set; } = 0f;
    /// <summary>RC filter: one-pole low-pass cutoff in Hz (0 = off). Smooths tension/snap-back ringing.</summary>
    public float RcFilterHz { get; set; } = 0f;
    /// <summary>Stops the stick "bouncing" past center when it's released quickly.</summary>
    public bool SnapbackGuard { get; set; } = true;
    /// <summary>Lock to 8 directions (for menus or retro games).</summary>
    public bool EightWay { get; set; }
    /// <summary>Swap this stick's output to the other side.</summary>
    public bool Swap { get; set; }
    /// <summary>Output the stick as WASD (left) or mouse (right) instead of a stick.</summary>
    public StickOutput Output { get; set; } = StickOutput.Stick;
    public float MouseSpeed { get; set; } = 1200f; // px/s at full deflection
    /// <summary>Calibration: measured center offset and range, set by the calibration wizard.</summary>
    public Vec2 CenterOffset { get; set; }
    public float RangeScale { get; set; } = 1f;
    /// <summary>Per-axis correction (set by the calibration wizard): sticks often reach further on one axis.</summary>
    public float GainX { get; set; } = 1f;
    public float GainY { get; set; } = 1f;
    /// <summary>Ramp-up: seconds for output to build to full speed after leaving centre (0 = off).</summary>
    public float RampTime { get; set; }
    /// <summary>Speed at the start of a ramp (fraction of full).</summary>
    public float RampStart { get; set; } = 0.45f;
}

/// <summary>Sniper / long-range mode: slower right stick with a finer curve, toggled from the quick menu or a button.</summary>
public sealed class PrecisionSettings
{
    public float Scale { get; set; } = 0.6f;
    /// <summary>Extra curve on top (1 = none). Higher = finer near centre.</summary>
    public float Exponent { get; set; } = 1.3f;
    public bool AffectsGyro { get; set; } = true;
}

/// <summary>Per-weapon aim feel: right-stick speed and fine-aim curve, switched from the quick menu, a button or Ctrl+Alt+W.</summary>
public sealed class WeaponSwapSettings
{
    public bool Enabled { get; set; }
    /// <summary>Warzone's swap-weapon button (Y on Xbox layout).</summary>
    public Btn Button { get; set; } = Btn.Y;
    /// <summary>Index into Weapons for your primary and secondary.</summary>
    public int Primary { get; set; }
    public int Secondary { get; set; } = 1;
    /// <summary>Holding the button longer than this isn't a swap (CoD: hold = other actions).</summary>
    public float MaxTapSeconds { get; set; } = 0.35f;
}

public sealed class WeaponPreset
{
    public string Name { get; set; } = "AR";
    public float Scale { get; set; } = 1f;
    public float Exponent { get; set; } = 1f;
    /// <summary>Optional: aiming (ADS) curve for this weapon type, replacing the profile's while it's selected.</summary>
    public float[]? AdsCurve { get; set; }
    /// <summary>Optional: aiming speed for this weapon type.</summary>
    public float? AdsScale { get; set; }
    /// <summary>Optional "steady fire": vertical right-stick output while aiming AND firing (1 = unchanged, 0.85 = 15% finer up/down
    /// so your own pull-down is smoother). It only scales your stick — it never moves the aim by itself.</summary>
    public float? FireVerticalScale { get; set; }
    public static List<WeaponPreset> Defaults() => new()
    {
        new() { Name = "AR", Scale = 1.00f, Exponent = 1.00f },
        new() { Name = "SMG", Scale = 1.10f, Exponent = 0.95f },
        new() { Name = "LMG", Scale = 0.90f, Exponent = 1.10f },
        new() { Name = "Marksman", Scale = 0.75f, Exponent = 1.20f },
        new() { Name = "Sniper", Scale = 0.60f, Exponent = 1.35f },
        new() { Name = "Shotgun", Scale = 1.15f, Exponent = 0.90f },
    };
}

/// <summary>Short rumble pulses when you fire, so you feel each shot even with in-game vibration off.</summary>
public sealed class HapticShotSettings
{
    public bool Enabled { get; set; }
    public float Strength { get; set; } = 0.35f;
    /// <summary>Pulses per second while RT is held (0 = one pulse per pull). Roughly your weapon's fire rate / 60.</summary>
    public float RepeatHz { get; set; } = 10f;
    public int PulseMs { get; set; } = 28;
}

/// <summary>Slows the aim stick while a button is held (usually LT = aiming down sights).</summary>
public sealed class AimSlowdownSettings
{
    public bool Enabled { get; set; }
    public Btn Button { get; set; } = Btn.LTDigital;
    public float Scale { get; set; } = 0.75f;
    public bool AffectsGyro { get; set; }
    /// <summary>Seconds to blend in/out so the crosshair doesn't jerk when you start aiming.</summary>
    public float Blend { get; set; } = 0.08f;
    /// <summary>Use a different right-stick curve while aiming down sights (fades in with Blend).</summary>
    public bool UseAdsCurve { get; set; }
    /// <summary>8-point curve used while aiming: output at input 1/8 .. 8/8.</summary>
    public float[] AdsCurve { get; set; } = { 0.08f, 0.18f, 0.3f, 0.43f, 0.57f, 0.71f, 0.85f, 1f };
}

public enum StickOutput { Stick, Wasd, Arrows, Mouse, DPad, Off }

public sealed class TriggerSettings
{
    public float Deadzone { get; set; } = 0.02f;
    /// <summary>Output hits 100% at this press amount (hair trigger when low).</summary>
    public float MaxAt { get; set; } = 0.98f;
    public CurveKind Curve { get; set; } = CurveKind.Linear;
    public float Exponent { get; set; } = 1.5f;
    /// <summary>Instant mode: anything over Threshold becomes 100% (best for FPS when the switch is in analog mode).</summary>
    public bool Instant { get; set; }
    public float Threshold { get; set; } = 0.08f;
    /// <summary>Rapid trigger: re-fires as soon as you lift by RapidDistance, without fully releasing.</summary>
    public bool Rapid { get; set; }
    public float RapidDistance { get; set; } = 0.06f;
}

public enum GyroOutput { Off, RightStick, LeftStick, Mouse }
public enum GyroActivation { Always, WhileHeld, Toggle, DisableWhileHeld }
public enum GyroSpace { Local, Player, World }

public sealed class GyroSettings
{
    public GyroOutput Output { get; set; } = GyroOutput.Off;
    public GyroActivation Activation { get; set; } = GyroActivation.WhileHeld;
    /// <summary>Button that controls activation (default: LT, i.e. gyro while aiming).</summary>
    public Btn ActivationButton { get; set; } = Btn.LTDigital;
    public GyroSpace Space { get; set; } = GyroSpace.Player;
    /// <summary>Degrees/second of rotation that maps to a full stick (stick mode).</summary>
    public float StickFullScaleDps { get; set; } = 180f;
    /// <summary>Mouse: pixels per degree of rotation.</summary>
    public float MouseSensitivity { get; set; } = 12f;
    public float VerticalScale { get; set; } = 1f;
    public bool InvertX { get; set; }
    public bool InvertY { get; set; }
    /// <summary>Rotation below this (dps) is reduced smoothly — kills hand tremor.</summary>
    public float Tightening { get; set; } = 3f;
    public float Deadzone { get; set; } = 0.5f;
    /// <summary>Acceleration: speeds above LowSpeed get scaled up to AccelMultiplier at HighSpeed.</summary>
    public float AccelMultiplier { get; set; } = 1f;
    public float LowSpeed { get; set; } = 20f;
    public float HighSpeed { get; set; } = 160f;
    /// <summary>Small extra smoothing only for slow motion (dps threshold).</summary>
    public float SmoothBelow { get; set; } = 6f;
    /// <summary>Adds gyro on top of the stick instead of replacing it.</summary>
    public bool MixWithStick { get; set; } = true;
    /// <summary>Anti-deadzone for gyro-to-stick so tiny motion still moves in-game.</summary>
    public float StickAntiDeadzone { get; set; } = 0.12f;
    /// <summary>Gyro gesture buttons (GyroUp/Down/Left/Right) fire above this speed.</summary>
    public float GestureThresholdDps { get; set; } = 250f;
    /// <summary>Largest share of the stick gyro may supply (0.1–1). Below 1, gyro handles the fine corrections and your
    /// thumb keeps driving bigger moves — which is what keeps rotational aim assist doing the heavy lifting.</summary>
    public float MaxStickContribution { get; set; } = 1f;
    public bool AutoCalibrate { get; set; } = true;
    public Vec3 Bias { get; set; }
}

public sealed class FlickStickSettings
{
    public bool Enabled { get; set; }
    /// <summary>How much the game turns per full mouse... expressed as pixels for a 360 turn when output is mouse.</summary>
    public float PixelsPer360 { get; set; } = 6000f;
    public float FlickTime { get; set; } = 0.1f;
    public float Threshold { get; set; } = 0.9f;
}

public enum ActionKind { None, Button, Key, MouseButton, MouseWheel, Macro, Layer, LayerToggle, ProfileNext, ProfilePrev, GyroToggle, GyroCalibrate, TurboToggle, Overlay, PrecisionToggle, PrecisionHold, WeaponNext, WeaponPrev, Voice }

/// <summary>What a source button does. Hold/double-tap/long-press variants are supported.</summary>
public sealed class ActionBinding
{
    public ActionKind Kind { get; set; } = ActionKind.Button;
    public Btn Buttons { get; set; }            // Button: one or more pad buttons (combos)
    public float LeftTrigger { get; set; }       // Button: can also press triggers (0..1)
    public float RightTrigger { get; set; }
    public ushort[] Keys { get; set; } = Array.Empty<ushort>(); // Key: Windows virtual-key codes (combo)
    public int MouseButton { get; set; }         // 1=L 2=R 3=M 4=X1 5=X2
    public int Wheel { get; set; }               // +/- notches per press
    public string? Macro { get; set; }           // Macro name
    public int Layer { get; set; }               // Layer index (1..3)
    public static ActionBinding Pad(Btn b) => new() { Kind = ActionKind.Button, Buttons = b };
    public static ActionBinding Key(params ushort[] k) => new() { Kind = ActionKind.Key, Keys = k };
    [JsonIgnore] public bool IsNone => Kind == ActionKind.None;
}

public sealed class ButtonMap
{
    public ActionBinding Tap { get; set; } = new() { Kind = ActionKind.None };
    /// <summary>Optional: fires when held longer than HoldTime instead of Tap.</summary>
    public ActionBinding? Hold { get; set; }
    /// <summary>Optional: fires on double-tap.</summary>
    public ActionBinding? DoubleTap { get; set; }
    public float HoldTime { get; set; } = 0.3f;
    public float DoubleTapWindow { get; set; } = 0.25f;
    /// <summary>Turbo: repeat at this rate while held (0 = off).</summary>
    public float TurboHz { get; set; }
    /// <summary>Toggle: first press holds, second press releases.</summary>
    public bool Toggle { get; set; }
}

public sealed class Layer
{
    public string Name { get; set; } = "Shift";
    /// <summary>Only buttons listed here change in this layer; everything else falls through to base.</summary>
    public Dictionary<Btn, ButtonMap> Map { get; set; } = new();
}

public enum MacroStepKind { Press, Release, Tap, Wait, Key, KeyUp, KeyDown, Stick }
public sealed class MacroStep
{
    public MacroStepKind Kind { get; set; }
    public Btn Button { get; set; }
    public ushort Key { get; set; }
    public int Ms { get; set; } = 30;
    public bool RightStick { get; set; }
    public float X { get; set; }
    public float Y { get; set; }
}
public enum MacroMode { Once, WhileHeld, Toggle }
public sealed class Macro
{
    public string Name { get; set; } = "Macro";
    public MacroMode Mode { get; set; } = MacroMode.Once;
    public List<MacroStep> Steps { get; set; } = new();
}

public sealed class RumbleSettings
{
    /// <summary>Pass the game's vibration through to the controller.</summary>
    public bool Passthrough { get; set; } = true;
    public float Strength { get; set; } = 1f;
    public float LowFreqScale { get; set; } = 1f;
    public float HighFreqScale { get; set; } = 1f;
    /// <summary>Extra: buzz briefly when you switch profile/layer.</summary>
    public bool Feedback { get; set; } = true;
}

public sealed class LightSettings
{
    /// <summary>Only works in modes where Windows can set the LED (DS4 mode). Otherwise use the Leadjoy app.</summary>
    public bool Enabled { get; set; }
    public byte R { get; set; } = 140;
    public byte G { get; set; } = 60;
    public byte B { get; set; } = 255;
    public bool BatteryColor { get; set; }
}

public enum VirtualPadType { Xbox360, DualShock4, None }

public sealed class Profile
{
    public string Name { get; set; } = "Default";
    /// <summary>Process names (e.g. "cod.exe") that switch to this profile automatically.</summary>
    public List<string> Games { get; set; } = new();
    public VirtualPadType Output { get; set; } = VirtualPadType.Xbox360;
    public StickSettings LeftStick { get; set; } = new();
    public StickSettings RightStick { get; set; } = new();
    public TriggerSettings LeftTrigger { get; set; } = new();
    public TriggerSettings RightTrigger { get; set; } = new();
    public GyroSettings Gyro { get; set; } = new();
    public FlickStickSettings FlickStick { get; set; } = new();
    public AimSlowdownSettings AimSlowdown { get; set; } = new();
    public PrecisionSettings Precision { get; set; } = new();
    /// <summary>Rumble nudge when your thumb rests while aiming (training aid).</summary>
    public Hilt.Core.Features.ThumbRestSettings ThumbRest { get; set; } = new();
    /// <summary>True when the in-game aim response curve is set to Linear because Spartan's own curve does the shaping
    /// (so a custom right-stick curve here is the ONLY curve, not stacked on the game's Dynamic curve).</summary>
    public bool GameCurveLinear { get; set; }
    public List<WeaponPreset> Weapons { get; set; } = WeaponPreset.Defaults();
    public HapticShotSettings HapticShots { get; set; } = new();
    /// <summary>Follow the in-game weapon swap: each tap of the swap button flips between two weapon presets.</summary>
    public WeaponSwapSettings WeaponSwap { get; set; } = new();
    /// <summary>You aim with LB and fire with RB (Trigger Flip in game). Hilt's aim features follow the bumpers instead of the triggers.</summary>
    public bool AimOnBumpers { get; set; }

    public bool IsAiming(in PadState raw) => AimOnBumpers ? raw.Has(Btn.LB) : raw.LeftTrigger > 0.1f;
    public bool IsFiring(in PadState raw) => AimOnBumpers ? raw.Has(Btn.RB) : raw.RightTrigger > 0.3f;

    /// <summary>Switch every aim-related setting between trigger and bumper layouts.</summary>
    public void SetAimOnBumpers(bool on)
    {
        AimOnBumpers = on;
        Btn from = on ? Btn.LTDigital : Btn.LB, to = on ? Btn.LB : Btn.LTDigital;
        if (AimSlowdown.Button == from) AimSlowdown.Button = to;
        if (Gyro.ActivationButton == from) Gyro.ActivationButton = to;
    }
    /// <summary>Name of the Audio tab preset to switch to with this profile (null = leave audio alone).</summary>
    public string? AudioPreset { get; set; }
    public Dictionary<Btn, ButtonMap> Map { get; set; } = new();
    public List<Layer> Layers { get; set; } = new();
    public List<Macro> Macros { get; set; } = new();
    public RumbleSettings Rumble { get; set; } = new();
    public LightSettings Light { get; set; } = new();
    /// <summary>Restrict D-pad to 4 directions (stops accidental diagonals).</summary>
    public bool DPadNoDiagonals { get; set; }
    /// <summary>Swap A/B and X/Y (Nintendo layout).</summary>
    public bool NintendoLayout { get; set; }
    public string Notes { get; set; } = "";
}
