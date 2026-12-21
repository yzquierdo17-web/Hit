namespace Hilt.Core.Model;

/// <summary>Every physical input on the Saber Plus, plus outputs on an Xbox 360 pad.</summary>
[Flags]
public enum Btn : ulong
{
    None = 0,
    A = 1 << 0, B = 1 << 1, X = 1 << 2, Y = 1 << 3,
    LB = 1 << 4, RB = 1 << 5,
    LS = 1 << 6, RS = 1 << 7,
    Back = 1 << 8, Start = 1 << 9, Guide = 1 << 10,
    DUp = 1 << 11, DDown = 1 << 12, DLeft = 1 << 13, DRight = 1 << 14,
    // Saber Plus extras. These are not part of XInput, so they arrive either through SDL
    // (paddles in some modes) or as keyboard keys you assign in the Leadjoy app (see docs/SETUP.md).
    P1 = 1 << 15, P2 = 1 << 16, P3 = 1 << 17, P4 = 1 << 18, // P1/P2 = back buttons, P3/P4 = spare
    M1 = 1 << 19, M2 = 1 << 20,                              // extra top shoulder buttons
    C = 1 << 21, Touch = 1 << 22, Misc = 1 << 23,
    // Virtual "buttons" created by Hilt
    LTDigital = 1 << 24, RTDigital = 1 << 25,
    GyroUp = 1 << 26, GyroDown = 1 << 27, GyroLeft = 1 << 28, GyroRight = 1 << 29,
    // DualSense / DS4 touchpad gestures (v2.2): a swipe is a short press of a virtual button; left/right half = touchpad click side.
    SwipeLeft = 1UL << 30, SwipeRight = 1UL << 31, SwipeUp = 1UL << 32, SwipeDown = 1UL << 33,
    TouchLeft = 1UL << 34, TouchRight = 1UL << 35,
}

public static class Buttons
{
    public static readonly Btn[] Physical =
    {
        Btn.A, Btn.B, Btn.X, Btn.Y, Btn.LB, Btn.RB, Btn.LS, Btn.RS, Btn.Back, Btn.Start, Btn.Guide,
        Btn.DUp, Btn.DDown, Btn.DLeft, Btn.DRight, Btn.P1, Btn.P2, Btn.P3, Btn.P4, Btn.M1, Btn.M2, Btn.C,
        Btn.Touch, Btn.Misc, Btn.LTDigital, Btn.RTDigital, Btn.GyroUp, Btn.GyroDown, Btn.GyroLeft, Btn.GyroRight,
        Btn.SwipeLeft, Btn.SwipeRight, Btn.SwipeUp, Btn.SwipeDown, Btn.TouchLeft, Btn.TouchRight,
    };

    /// <summary>Buttons an Xbox 360 virtual pad can actually output.</summary>
    public const Btn XboxMask = Btn.A | Btn.B | Btn.X | Btn.Y | Btn.LB | Btn.RB | Btn.LS | Btn.RS |
                                Btn.Back | Btn.Start | Btn.Guide | Btn.DUp | Btn.DDown | Btn.DLeft | Btn.DRight;

    public static string Label(Btn b) => b switch
    {
        Btn.P1 => "Back L (P1)", Btn.P2 => "Back R (P2)", Btn.P3 => "Paddle 3", Btn.P4 => "Paddle 4",
        Btn.M1 => "Top L (M1)", Btn.M2 => "Top R (M2)", Btn.LTDigital => "LT click", Btn.RTDigital => "RT click",
        Btn.DUp => "D-pad Up", Btn.DDown => "D-pad Down", Btn.DLeft => "D-pad Left", Btn.DRight => "D-pad Right",
        Btn.LS => "L3", Btn.RS => "R3", Btn.Back => "View/Back", Btn.Start => "Menu/Start", Btn.Guide => "Home",
        Btn.C => "C / Mic button", Btn.Touch => "Touchpad click",
        Btn.SwipeLeft => "Touchpad swipe left", Btn.SwipeRight => "Touchpad swipe right", Btn.SwipeUp => "Touchpad swipe up", Btn.SwipeDown => "Touchpad swipe down",
        Btn.TouchLeft => "Touchpad click left half", Btn.TouchRight => "Touchpad click right half",
        _ => b.ToString(),
    };
}

public struct Vec2
{
    public float X, Y;
    public Vec2(float x, float y) { X = x; Y = y; }
    public readonly float Length => MathF.Sqrt(X * X + Y * Y);
    public static Vec2 operator *(Vec2 v, float s) => new(v.X * s, v.Y * s);
    public static Vec2 operator +(Vec2 a, Vec2 b) => new(a.X + b.X, a.Y + b.Y);
    public override readonly string ToString() => $"({X:0.000},{Y:0.000})";
}

public struct Vec3
{
    public float X, Y, Z;
    public Vec3(float x, float y, float z) { X = x; Y = y; Z = z; }
    public readonly float Length => MathF.Sqrt(X * X + Y * Y + Z * Z);
    public static Vec3 operator -(Vec3 a, Vec3 b) => new(a.X - b.X, a.Y - b.Y, a.Z - b.Z);
    public static Vec3 operator +(Vec3 a, Vec3 b) => new(a.X + b.X, a.Y + b.Y, a.Z + b.Z);
    public static Vec3 operator *(Vec3 a, float s) => new(a.X * s, a.Y * s, a.Z * s);
    public readonly Vec3 Normalized() { var l = Length; return l > 1e-6f ? this * (1f / l) : default; }
    public static float Dot(Vec3 a, Vec3 b) => a.X * b.X + a.Y * b.Y + a.Z * b.Z;
}

/// <summary>Raw or processed controller state. Sticks: -1..1 (+Y = up). Triggers: 0..1.</summary>
public struct PadState
{
    public Btn Buttons;
    public Vec2 LeftStick, RightStick;
    public float LeftTrigger, RightTrigger;
    /// <summary>Angular velocity in degrees/second: X = pitch, Y = yaw, Z = roll.</summary>
    public Vec3 Gyro;
    /// <summary>Acceleration in g.</summary>
    public Vec3 Accel;
    public bool HasMotion;
    /// <summary>Timestamp in seconds (monotonic).</summary>
    public double Time;

    public readonly bool Has(Btn b) => (Buttons & b) != 0;
    public void Set(Btn b, bool on) { if (on) Buttons |= b; else Buttons &= ~b; }
}
