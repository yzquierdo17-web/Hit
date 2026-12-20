using Hilt.Core.Model;

namespace Hilt.Core.Processing;

/// <summary>Full stick pipeline: calibration → filters → deadzones → curve → anti-deadzone → gate → sensitivity.</summary>
public sealed class StickProcessor
{
    private readonly OneEuroFilter _ex = new(), _ey = new();
    private readonly RcFilter _rx = new(), _ry = new();
    private Vec2 _prevRaw; private double _snapUntil;

    public Vec2 Process(Vec2 raw, StickSettings s, float dt, double now)
    {
        // Calibration
        var v = new Vec2((raw.X - s.CenterOffset.X) * s.RangeScale * s.GainX, (raw.Y - s.CenterOffset.Y) * s.RangeScale * s.GainY);

        // Snap-back guard: a release that travels from >0.6 to center within ~1 frame
        // makes cheap and even TMR sticks overshoot the other way. Hold center briefly.
        if (s.SnapbackGuard)
        {
            if (_prevRaw.Length > 0.6f && v.Length < 0.25f) { _snapRef = _prevRaw; _snapUntil = now + 0.035; }
            _prevRaw = v;
            if (now < _snapUntil && Dot(_snapRef, v) < 0) v = default;
        }

        // Filters
        _ex.MinCutoff = _ey.MinCutoff = s.AntiShake;
        _rx.CutoffHz = _ry.CutoffHz = s.RcFilterHz;
        v.X = _rx.Step(_ex.Step(v.X, dt), dt);
        v.Y = _ry.Step(_ey.Step(v.Y, dt), dt);

        v = ApplyDeadzone(v, s);

        // Ramp-up: speed builds from RampStart to full over RampTime after leaving centre.
        if (v.Length < 1e-4f || _rampSince < 0) _rampSince = now;
        if (s.RampTime > 0)
        {
            float t = (float)Math.Clamp((now - _rampSince) / s.RampTime, 0, 1);
            v *= s.RampStart + (1f - s.RampStart) * t;
        }
        if (s.EightWay) v = EightWay(v);
        v = ApplyGate(v, s.Gate);

        v *= s.Sensitivity;
        v.X = Math.Clamp(v.X, -1f, 1f); v.Y = Math.Clamp(v.Y, -1f, 1f);
        if (s.InvertX) v.X = -v.X;
        if (s.InvertY) v.Y = -v.Y;
        return v;
    }

    private Vec2 _snapRef;
    private double _rampSince = -1;
    private static float Dot(Vec2 a, Vec2 b) => a.X * b.X + a.Y * b.Y;

    public static Vec2 ApplyDeadzone(Vec2 v, StickSettings s)
    {
        float inner = Math.Clamp(s.InnerDeadzone, 0f, 0.9f);
        float outer = Math.Clamp(s.OuterDeadzone, 0f, 0.5f);
        float span = Math.Max(0.05f, 1f - outer - inner);

        float Remap(float m)
        {
            if (m <= inner) return 0f;
            float t = Math.Clamp((m - inner) / span, 0f, 1f);
            t = Curves.Apply(s.Curve, t, s.Exponent, s.CustomCurve);
            if (t > 0 && s.AntiDeadzone > 0) t = s.AntiDeadzone + (1f - s.AntiDeadzone) * t;
            return t;
        }

        switch (s.Shape)
        {
            case DeadzoneShape.Axial:
                return new Vec2(MathF.Sign(v.X) * Remap(MathF.Abs(v.X)), MathF.Sign(v.Y) * Remap(MathF.Abs(v.Y)));
            case DeadzoneShape.Cross:
            {
                // Radial deadzone + small axial snap so pure horizontal/vertical stays straight.
                var r = Radial(v, Remap);
                if (MathF.Abs(r.X) < 0.06f && MathF.Abs(r.Y) > 0.3f) r.X = 0;
                if (MathF.Abs(r.Y) < 0.06f && MathF.Abs(r.X) > 0.3f) r.Y = 0;
                return r;
            }
            case DeadzoneShape.Radial:
            {
                // Plain radial: no rescale — output just "starts" at inner (classic behaviour).
                float m = v.Length;
                if (m <= inner) return default;
                float t = Curves.Apply(s.Curve, Math.Clamp(m / (1f - outer), 0f, 1f), s.Exponent, s.CustomCurve);
                if (s.AntiDeadzone > 0) t = s.AntiDeadzone + (1f - s.AntiDeadzone) * t;
                return v * (t / m);
            }
            default:
                return Radial(v, Remap);
        }
    }

    private static Vec2 Radial(Vec2 v, Func<float, float> remap)
    {
        float m = v.Length;
        if (m < 1e-6f) return default;
        float t = remap(m);
        return v * (t / m);
    }

    public static Vec2 ApplyGate(Vec2 v, Gate g)
    {
        if (g == Gate.Circle)
        {
            float m = v.Length;
            return m > 1f ? v * (1f / m) : v;
        }
        // Circle → square: lets diagonals reach full X and Y like old console games expect.
        float x = v.X, y = v.Y;
        float m2 = MathF.Sqrt(x * x + y * y);
        float mx = Math.Max(MathF.Abs(x), MathF.Abs(y));
        if (mx < 1e-6f) return default;
        float scale = Math.Min(m2, 1f) / mx;
        return new Vec2(Math.Clamp(x * scale, -1f, 1f), Math.Clamp(y * scale, -1f, 1f));
    }

    public static Vec2 EightWay(Vec2 v)
    {
        float m = v.Length;
        if (m < 1e-4f) return v;
        float a = MathF.Atan2(v.Y, v.X);
        float snap = MathF.Round(a / (MathF.PI / 4)) * (MathF.PI / 4);
        return new Vec2(MathF.Cos(snap) * m, MathF.Sin(snap) * m);
    }

    public void Reset() { _ex.Reset(); _ey.Reset(); _rx.Reset(); _ry.Reset(); _snapUntil = 0; _rampSince = -1; }
}
