using Hilt.Core.Model;

namespace Hilt.Core.Processing;

public static class Curves
{
    /// <summary>Maps 0..1 → 0..1 using the chosen response curve.</summary>
    public static float Apply(CurveKind kind, float x, float exponent, float[]? custom)
    {
        x = Math.Clamp(x, 0f, 1f);
        return kind switch
        {
            CurveKind.Linear => x,
            CurveKind.Exponential => MathF.Pow(x, Math.Max(0.1f, exponent)),
            // Dynamic: precise near center, linear toward the edge (smoothstep-ish blend).
            CurveKind.Dynamic => x * x * (3f - 2f * x) * 0.5f + x * 0.5f,
            // Aggressive: fast off center (good for quick turns).
            CurveKind.Aggressive => MathF.Sqrt(x),
            // Precise: very slow first 50%, then ramps (sniper style).
            CurveKind.Precise => x < 0.5f ? x * 0.5f : 0.25f + (x - 0.5f) * 1.5f,
            CurveKind.Custom => Piecewise(x, custom),
            _ => x,
        };
    }

    /// <summary>8 (or any N) evenly spaced points at x = 1/N..1, implicit (0,0).</summary>
    public static float Piecewise(float x, float[]? pts)
    {
        if (pts is null || pts.Length == 0) return x;
        int n = pts.Length;
        float pos = x * n;
        int i = (int)MathF.Floor(pos);
        if (i >= n) return Math.Clamp(pts[n - 1], 0f, 1f);
        float y0 = i == 0 ? 0f : pts[i - 1];
        float y1 = pts[i];
        return Math.Clamp(y0 + (y1 - y0) * (pos - i), 0f, 1f);
    }
}
