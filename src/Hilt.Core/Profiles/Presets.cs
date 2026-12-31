using Hilt.Core.Model;

namespace Hilt.Core.Profiles;

/// <summary>Ready-made profiles. Everything is editable in the app.</summary>
public static class Presets
{
    public const ushort VK_RETURN = 0x0D, VK_ESCAPE = 0x1B, VK_TAB = 0x09, VK_SPACE = 0x20, VK_LWIN = 0x5B,
        VK_SNAPSHOT = 0x2C, VK_MENU = 0x12, VK_CONTROL = 0x11, VK_SHIFT = 0x10, VK_BACK = 0x08,
        VK_VOLUME_MUTE = 0xAD, VK_VOLUME_DOWN = 0xAE, VK_VOLUME_UP = 0xAF, VK_MEDIA_PLAY_PAUSE = 0xB3,
        VK_G = 0x47, VK_F12 = 0x7B;

    public static IEnumerable<Profile> All() => new[] { Default(), Hilt.Core.Features.Sticky.Preset(), Hilt.Core.Features.Sticky.Preset2(), Hilt.Core.Features.Sticky.Preset4(), AimAssist.CompetitivePreset(), CallOfDuty(), AimAssist.WarzonePreset(), DevicePresets.CodGyroAimAssist(), DeltaForce(), GyroAim(), Racing(), Desktop(), DevicePresets.GameSirG7SE(), DevicePresets.DualSense() };

    public static Profile Default() => new()
    {
        Name = "Default",
        Notes = "Plain Xbox controller. Back buttons and top shoulder buttons are free to assign.",
        Map =
        {
            // Home held = Hilt overlay, so the Home button still works as Guide on a tap.
            [Btn.Guide] = new ButtonMap { Tap = ActionBinding.Pad(Btn.Guide), Hold = new ActionBinding { Kind = ActionKind.Overlay }, HoldTime = 0.6f },
        },
    };

    public static Profile CallOfDuty()
    {
        var p = new Profile
        {
            Name = "Call of Duty (BO6 / MW4 / Warzone)",
            Games = { "cod.exe", "BlackOps6.exe", "cod24-cod.exe", "ModernWarfare*.exe" },
            Notes = "Set in-game stick deadzone min to 0 and response curve to Dynamic — Spartan stays Linear so curves don't stack. Back L = Jump, Back R = Crouch/Slide, " +
                    "Top L = Tactical sprint (L3), Top R = Melee (R3). Hair-trigger fire, fast ADS. Hold Back R for 0.4s = Ping (D-pad up). Slide-cancel macro included (assign it to any button).",
            LeftStick = { InnerDeadzone = 0.03f, Shape = DeadzoneShape.ScaledRadial, Curve = CurveKind.Linear, SnapbackGuard = true },
            RightStick = { InnerDeadzone = 0.03f, Shape = DeadzoneShape.ScaledRadial, Curve = CurveKind.Linear },
            RightTrigger = { Instant = true, Threshold = 0.06f },
            LeftTrigger = { Deadzone = 0.02f, MaxAt = 0.55f, Threshold = 0.1f },
            Gyro = { Output = GyroOutput.Off, Activation = GyroActivation.WhileHeld, ActivationButton = Btn.LTDigital, StickFullScaleDps = 220f },
        };
        p.Map[Btn.P1] = new ButtonMap { Tap = ActionBinding.Pad(Btn.A) };
        p.Map[Btn.P2] = new ButtonMap { Tap = ActionBinding.Pad(Btn.B), Hold = ActionBinding.Pad(Btn.DUp), HoldTime = 0.4f };
        p.Map[Btn.M1] = new ButtonMap { Tap = ActionBinding.Pad(Btn.LS) };
        p.Map[Btn.M2] = new ButtonMap { Tap = ActionBinding.Pad(Btn.RS) };
        p.Map[Btn.Guide] = new ButtonMap { Tap = ActionBinding.Pad(Btn.Guide), Hold = new ActionBinding { Kind = ActionKind.Overlay }, HoldTime = 0.6f };
        p.Macros.Add(new Macro
        {
            Name = "Slide cancel",
            Mode = MacroMode.Once,
            Steps =
            {
                new MacroStep { Kind = MacroStepKind.Tap, Button = Btn.B, Ms = 40 },
                new MacroStep { Kind = MacroStepKind.Wait, Ms = 90 },
                new MacroStep { Kind = MacroStepKind.Tap, Button = Btn.B, Ms = 30 },
                new MacroStep { Kind = MacroStepKind.Wait, Ms = 25 },
                new MacroStep { Kind = MacroStepKind.Tap, Button = Btn.A, Ms = 30 },
            },
        });
        return p;
    }

    public static Profile DeltaForce() => new()
    {
        Name = "Delta Force",
        Games = { "DeltaForce*.exe", "DeltaForceClient-Win64-Shipping.exe" },
        Notes = "Back L = Jump, Back R = Crouch, Top L = Lean left (LB layer), Top R = Lean right.",
        RightStick = { InnerDeadzone = 0.035f, Curve = CurveKind.Exponential, Exponent = 1.6f, AntiShake = 1f },
        RightTrigger = { Instant = true, Threshold = 0.07f },
        LeftTrigger = { MaxAt = 0.6f },
        Map =
        {
            [Btn.P1] = new ButtonMap { Tap = ActionBinding.Pad(Btn.A) },
            [Btn.P2] = new ButtonMap { Tap = ActionBinding.Pad(Btn.B) },
            [Btn.M1] = new ButtonMap { Tap = ActionBinding.Key(0x51) }, // Q lean
            [Btn.M2] = new ButtonMap { Tap = ActionBinding.Key(0x45) }, // E lean
        },
    };

    public static Profile GyroAim() => new()
    {
        Name = "Gyro Aim (mouse)",
        Notes = "Needs the controller in Switch mode (native gyro) or DS4 mode. Gyro moves the mouse while you hold LT. " +
                "Back L toggles gyro on/off; hold Back R while the controller sits still to recalibrate. Works in games that accept mouse and controller together.",
        Gyro = { Output = GyroOutput.Mouse, Activation = GyroActivation.WhileHeld, ActivationButton = Btn.LTDigital, MouseSensitivity = 14f, Space = GyroSpace.Player },
        LeftTrigger = { Threshold = 0.08f },
        Map =
        {
            [Btn.P2] = new ButtonMap { Tap = new ActionBinding { Kind = ActionKind.GyroCalibrate } },
            [Btn.P1] = new ButtonMap { Tap = new ActionBinding { Kind = ActionKind.GyroToggle } },
        },
    };

    public static Profile Racing() => new()
    {
        Name = "Racing",
        Games = { "ForzaHorizon5.exe", "ForzaHorizon6.exe", "ForzaMotorsport.exe", "acc.exe", "AC2-Win64-Shipping.exe" },
        Notes = "Flip the trigger switches to Hall (analog) mode. Smooth steering and progressive throttle/brake.",
        LeftStick = { InnerDeadzone = 0.02f, Shape = DeadzoneShape.Axial, Curve = CurveKind.Exponential, Exponent = 1.4f, AntiShake = 2f },
        RightTrigger = { Deadzone = 0.03f, MaxAt = 0.97f, Curve = CurveKind.Exponential, Exponent = 1.3f },
        LeftTrigger = { Deadzone = 0.03f, MaxAt = 0.9f, Curve = CurveKind.Linear },
        Map =
        {
            [Btn.P1] = new ButtonMap { Tap = ActionBinding.Pad(Btn.LB) }, // shift down
            [Btn.P2] = new ButtonMap { Tap = ActionBinding.Pad(Btn.RB) }, // shift up
        },
    };

    public static Profile Desktop() => new()
    {
        Name = "Desktop mouse",
        Output = VirtualPadType.None,
        Notes = "Use Windows with the controller: right stick = mouse, RT = left click, LT = right click, " +
                "left stick = arrow keys, A = Enter, B = Esc, Back R = Alt+Tab, Top R = volume up, Top L = volume down.",
        RightStick = { Output = StickOutput.Mouse, MouseSpeed = 1400f, Curve = CurveKind.Exponential, Exponent = 1.8f },
        LeftStick = { Output = StickOutput.Arrows },
        Map =
        {
            [Btn.RTDigital] = new ButtonMap { Tap = new ActionBinding { Kind = ActionKind.MouseButton, MouseButton = 1 } },
            [Btn.LTDigital] = new ButtonMap { Tap = new ActionBinding { Kind = ActionKind.MouseButton, MouseButton = 2 } },
            [Btn.A] = new ButtonMap { Tap = ActionBinding.Key(VK_RETURN) },
            [Btn.B] = new ButtonMap { Tap = ActionBinding.Key(VK_ESCAPE) },
            [Btn.Y] = new ButtonMap { Tap = ActionBinding.Key(VK_LWIN) },
            [Btn.X] = new ButtonMap { Tap = ActionBinding.Key(VK_SPACE) },
            [Btn.RB] = new ButtonMap { Tap = new ActionBinding { Kind = ActionKind.MouseWheel, Wheel = -1 }, TurboHz = 12 },
            [Btn.LB] = new ButtonMap { Tap = new ActionBinding { Kind = ActionKind.MouseWheel, Wheel = 1 }, TurboHz = 12 },
            [Btn.P2] = new ButtonMap { Tap = ActionBinding.Key(VK_MENU, VK_TAB) },
            [Btn.P1] = new ButtonMap { Tap = ActionBinding.Key(VK_LWIN, VK_G) },
            [Btn.M2] = new ButtonMap { Tap = ActionBinding.Key(VK_VOLUME_UP), TurboHz = 10 },
            [Btn.M1] = new ButtonMap { Tap = ActionBinding.Key(VK_VOLUME_DOWN), TurboHz = 10 },
            [Btn.Start] = new ButtonMap { Tap = ActionBinding.Key(VK_MEDIA_PLAY_PAUSE) },
            [Btn.DUp] = new ButtonMap { Tap = ActionBinding.Key(0x26) },
            [Btn.DDown] = new ButtonMap { Tap = ActionBinding.Key(0x28) },
            [Btn.DLeft] = new ButtonMap { Tap = ActionBinding.Key(0x25) },
            [Btn.DRight] = new ButtonMap { Tap = ActionBinding.Key(0x27) },
        },
    };
}
