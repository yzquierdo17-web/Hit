using Hilt.Core.Model;

namespace Hilt.Core.Processing;

/// <summary>
/// Gyro aiming in the style of JoyShockMapper/Steam Input: bias calibration, player space,
/// tightening, acceleration, soft smoothing, and output as stick deflection or mouse pixels.
/// </summary>
public sealed class GyroProcessor
{
    // --- calibration ---
    private Vec3 _calibSum; private int _calibCount; private bool _calibrating;
    private double _stillSince = -1; private Vec3 _stillSum; private int _stillCount;
    private Vec3 _gravity = new(0, 1, 0); // smoothed accel direction
    private readonly Queue<Vec2> _smooth = new();
    private float _mouseRemX, _mouseRemY;

    public Vec3 Bias { get; set; }
    public bool IsCalibrating => _calibrating;
    public event Action<Vec3>? Calibrated;

    public void BeginCalibration() { _calibrating = true; _calibSum = default; _calibCount = 0; }
    public void EndCalibration()
    {
        _calibrating = false;
        if (_calibCount > 10) { Bias = _calibSum * (1f / _calibCount); Calibrated?.Invoke(Bias); }
    }

    /// <summary>Feed raw motion every frame (even when gyro output is off) so calibration stays fresh.</summary>
    public void Observe(in PadState raw, GyroSettings s, double now)
    {
        if (!raw.HasMotion) return;
        if (_calibrating) { _calibSum += raw.Gyro; _calibCount++; }

        // Gravity estimate (low-pass on accelerometer)
        if (raw.Accel.Length > 0.3f)
            _gravity = (_gravity * 0.98f + raw.Accel.Normalized() * 0.02f).Normalized();

        // Auto-calibration: when the controller has been perfectly still for 1.5 s, re-learn the bias.
        if (!s.AutoCalibrate) return;
        var g = raw.Gyro - Bias;
        bool still = g.Length < 2.5f && MathF.Abs(raw.Accel.Length - 1f) < 0.05f;
        if (!still) { _stillSince = -1; return; }
        if (_stillSince < 0) { _stillSince = now; _stillSum = default; _stillCount = 0; }
        _stillSum += raw.Gyro; _stillCount++;
        if (now - _stillSince > 1.5 && _stillCount > 50)
        {
            Bias = Bias * 0.5f + _stillSum * (0.5f / _stillCount);
            _stillSince = now; _stillSum = default; _stillCount = 0;
        }
    }

    /// <summary>Converts the current motion into yaw/pitch speed in degrees/second after all shaping.</summary>
    public Vec2 TurnRate(in PadState raw, GyroSettings s)
    {
        var g = raw.Gyro - Bias;
        float yaw, pitch = g.X;
        switch (s.Space)
        {
            case GyroSpace.Player:
            {
                // Player space: yaw = rotation around gravity, works whether you hold it flat or upright.
                float worldYaw = -Vec3.Dot(g, _gravity);
                float localYaw = -g.Y, localRoll = -g.Z;
                float combined = MathF.Sqrt(localYaw * localYaw + localRoll * localRoll);
                yaw = MathF.CopySign(Math.Min(MathF.Abs(worldYaw) * 1.41f, combined), worldYaw);
                break;
            }
            case GyroSpace.World:
                yaw = -Vec3.Dot(g, _gravity);
                break;
            default:
                yaw = -g.Y;
                break;
        }
        var v = new Vec2(yaw, pitch * s.VerticalScale);
        if (s.InvertX) v.X = -v.X;
        if (s.InvertY) v.Y = -v.Y;

        float speed = v.Length;
        if (speed < s.Deadzone) return default;

        // Tightening: scale down tiny movements (hand shake) continuously.
        if (s.Tightening > 0 && speed < s.Tightening) v *= speed / s.Tightening;

        // Acceleration
        if (s.AccelMultiplier != 1f && s.HighSpeed > s.LowSpeed)
        {
            float t = Math.Clamp((speed - s.LowSpeed) / (s.HighSpeed - s.LowSpeed), 0f, 1f);
            v *= 1f + (s.AccelMultiplier - 1f) * t;
        }

        // Soft-tiered smoothing: average the last few samples only for slow movement.
        if (s.SmoothBelow > 0)
        {
            _smooth.Enqueue(v); while (_smooth.Count > 8) _smooth.Dequeue();
            if (speed < s.SmoothBelow * 2)
            {
                Vec2 avg = default; foreach (var p in _smooth) avg += p; avg *= 1f / _smooth.Count;
                float w = Math.Clamp((speed - s.SmoothBelow) / s.SmoothBelow, 0f, 1f);
                v = avg * (1 - w) + v * w;
            }
        }
        return v;
    }

    /// <summary>Gyro → stick deflection (-1..1), with anti-deadzone so the game sees small motion.</summary>
    public static Vec2 ToStick(Vec2 rate, GyroSettings s)
    {
        var d = new Vec2(rate.X / s.StickFullScaleDps, rate.Y / s.StickFullScaleDps);
        float m = d.Length;
        if (m < 1e-5f) return default;
        float t = Math.Min(1f, s.StickAntiDeadzone + (1f - s.StickAntiDeadzone) * Math.Min(m, 1f));
        return d * (t / m);
    }

    /// <summary>Gyro → mouse pixels for this frame (keeps sub-pixel remainder so slow motion isn't lost).</summary>
    public (int dx, int dy) ToMouse(Vec2 rate, GyroSettings s, float dt)
    {
        float fx = rate.X * dt * s.MouseSensitivity + _mouseRemX;
        float fy = -rate.Y * dt * s.MouseSensitivity + _mouseRemY;
        int ix = (int)MathF.Truncate(fx), iy = (int)MathF.Truncate(fy);
        _mouseRemX = fx - ix; _mouseRemY = fy - iy;
        return (ix, iy);
    }

    /// <summary>Gyro gestures as virtual buttons (flick the controller up/down/left/right).</summary>
    public static Btn Gestures(Vec2 rate, GyroSettings s)
    {
        Btn b = Btn.None; float th = s.GestureThresholdDps;
        if (rate.Y > th) b |= Btn.GyroUp;
        if (rate.Y < -th) b |= Btn.GyroDown;
        if (rate.X < -th) b |= Btn.GyroLeft;
        if (rate.X > th) b |= Btn.GyroRight;
        return b;
    }
}
