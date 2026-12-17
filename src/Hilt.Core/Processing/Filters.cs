namespace Hilt.Core.Processing;

/// <summary>One-pole low-pass ("RC filter"), time-step aware so it behaves the same at 125 Hz or 1000 Hz.</summary>
public sealed class RcFilter
{
    private float _y; private bool _init;
    public float CutoffHz { get; set; }
    public RcFilter(float cutoffHz = 0) => CutoffHz = cutoffHz;
    public float Step(float x, float dt)
    {
        if (CutoffHz <= 0 || dt <= 0) { _y = x; _init = true; return x; }
        if (!_init) { _y = x; _init = true; return x; }
        float rc = 1f / (2f * MathF.PI * CutoffHz);
        float a = dt / (rc + dt);
        _y += a * (x - _y);
        return _y;
    }
    public void Reset() => _init = false;
}

/// <summary>One-Euro filter: heavy smoothing when slow (kills jitter), almost none when fast (keeps flicks crisp).</summary>
public sealed class OneEuroFilter
{
    private float _x, _dx; private bool _init;
    public float MinCutoff { get; set; }
    public float Beta { get; set; } = 0.4f;
    public float DCutoff { get; set; } = 1f;
    public OneEuroFilter(float minCutoff = 0) => MinCutoff = minCutoff;

    private static float Alpha(float cutoff, float dt)
    {
        float tau = 1f / (2f * MathF.PI * cutoff);
        return 1f / (1f + tau / dt);
    }

    public float Step(float x, float dt)
    {
        if (MinCutoff <= 0 || dt <= 0) { _x = x; _init = true; return x; }
        if (!_init) { _x = x; _dx = 0; _init = true; return x; }
        float dx = (x - _x) / dt;
        _dx += Alpha(DCutoff, dt) * (dx - _dx);
        float cutoff = MinCutoff + Beta * MathF.Abs(_dx);
        _x += Alpha(cutoff, dt) * (x - _x);
        return _x;
    }
    public void Reset() => _init = false;
}
