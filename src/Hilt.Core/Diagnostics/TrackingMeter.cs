using Hilt.Core.Engine;
using Hilt.Core.Model;

namespace Hilt.Core.Diagnostics;

/// <summary>
/// How much of the time you spend aiming (LT held) your right stick is actually sending tracking input —
/// the thing rotational aim assist needs. Also tracks the smallest movement that reached the game.
/// </summary>
public sealed class TrackingMeter
{
    private readonly Queue<(double t, bool aiming, bool tracking)> _w = new();
    public double WindowSeconds { get; set; } = 30;
    public float SmallestSent { get; private set; } = 1f;
    public bool TrackingNow { get; private set; }
    public bool AimingNow { get; private set; }

    public void Add(double now, in PadState raw, in OutputPad output) => Add(now, raw.LeftTrigger > 0.1f, output);

    public void Add(double now, bool aiming, in OutputPad output)
    {
        AimingNow = aiming;
        float m = output.RightStick.Length;
        TrackingNow = m > 0.0005f;
        if (TrackingNow && m < SmallestSent) SmallestSent = m;
        _w.Enqueue((now, AimingNow, TrackingNow));
        if (AimingNow) { _aim++; if (TrackingNow) _track++; }
        while (_w.Count > 0 && now - _w.Peek().t > WindowSeconds)
        {
            var o = _w.Dequeue();
            if (o.aiming) { _aim--; if (o.tracking) _track--; }
        }
    }
    private volatile int _aim, _track;

    /// <summary>Percent of aiming time with right-stick tracking input (NaN if you haven't aimed yet).</summary>
    public double TrackingWhileAimingPercent
    {
        get { int aim = _aim, track = _track; return aim < 30 ? double.NaN : 100.0 * track / aim; }
    }

    /// <summary>Call on the thread that calls Add.</summary>
    public void Reset() { _w.Clear(); _aim = _track = 0; SmallestSent = 1f; }
}
