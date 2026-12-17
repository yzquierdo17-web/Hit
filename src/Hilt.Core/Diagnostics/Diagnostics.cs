using Hilt.Core.Model;

namespace Hilt.Core.Diagnostics;

/// <summary>Measures real input rate (Hz), jitter and dropped-sample spikes.</summary>
public sealed class PollingMeter
{
    private readonly Queue<double> _t = new();
    private double _lastChange = -1;
    public double Hz { get; private set; }
    public double JitterMs { get; private set; }
    public double WorstGapMs { get; private set; }

    /// <summary>Call only when a NEW report arrives (state changed or a timestamped packet).</summary>
    public void Sample(double now)
    {
        _t.Enqueue(now);
        while (_t.Count > 2 && now - _t.Peek() > 1.0) _t.Dequeue();
        if (_t.Count >= 3)
        {
            var arr = _t.ToArray();
            double span = arr[^1] - arr[0];
            Hz = span > 0 ? (arr.Length - 1) / span : 0;
            double mean = span / (arr.Length - 1), var = 0, worst = 0;
            for (int i = 1; i < arr.Length; i++) { double d = arr[i] - arr[i - 1]; var += (d - mean) * (d - mean); worst = Math.Max(worst, d); }
            JitterMs = Math.Sqrt(var / (arr.Length - 1)) * 1000;
            WorstGapMs = worst * 1000;
        }
        _lastChange = now;
    }
    public bool Stale(double now) => _lastChange < 0 || now - _lastChange > 2.0;
}

/// <summary>
/// Stick tester: circularity (how round the outer gate is), center drift, and the maximum range reached.
/// Spin the stick slowly around the edge a few times for a good reading.
/// </summary>
public sealed class StickAnalyzer
{
    private const int Bins = 72; // 5° each
    private readonly float[] _maxAt = new float[Bins];
    private readonly List<Vec2> _rest = new();
    public Vec2 MinSeen { get; private set; } = new(1, 1);
    public Vec2 MaxSeen { get; private set; } = new(-1, -1);
    public int Samples { get; private set; }

    public void Reset() { Array.Clear(_maxAt); _rest.Clear(); MinSeen = new(1, 1); MaxSeen = new(-1, -1); Samples = 0; }

    public void Add(Vec2 raw)
    {
        Samples++;
        MinSeen = new(Math.Min(MinSeen.X, raw.X), Math.Min(MinSeen.Y, raw.Y));
        MaxSeen = new(Math.Max(MaxSeen.X, raw.X), Math.Max(MaxSeen.Y, raw.Y));
        float m = raw.Length;
        if (m < 0.2f) { _rest.Add(raw); if (_rest.Count > 4000) _rest.RemoveAt(0); return; }
        int bin = (int)(((MathF.Atan2(raw.Y, raw.X) + MathF.PI) / (2 * MathF.PI)) * Bins) % Bins;
        _maxAt[bin] = Math.Max(_maxAt[bin], m);
    }

    /// <summary>Average deviation from a perfect circle of radius 1, in percent (lower is better; ~3-8% is typical).</summary>
    public float CircularityErrorPercent()
    {
        var filled = _maxAt.Where(v => v > 0.5f).ToArray();
        if (filled.Length < Bins / 2) return float.NaN;
        return filled.Average(v => MathF.Abs(v - 1f)) * 100f;
    }

    public float Coverage => _maxAt.Count(v => v > 0.5f) / (float)Bins;
    public IReadOnlyList<float> Outline => _maxAt;

    /// <summary>Average resting position. Anything over ~0.02 means you should calibrate or raise the inner deadzone.</summary>
    public Vec2 RestCenter()
    {
        if (_rest.Count == 0) return default;
        var near = _rest.Where(v => v.Length < 0.12f).ToList();
        if (near.Count == 0) return default;
        return new Vec2(near.Average(v => v.X), near.Average(v => v.Y));
    }

    /// <summary>Recommended inner deadzone: drift distance + noise margin.</summary>
    public float SuggestedDeadzone()
    {
        var c = RestCenter();
        var near = _rest.Where(v => v.Length < 0.12f).ToList();
        if (near.Count < 20) return 0.04f;
        float noise = near.Max(v => new Vec2(v.X - c.X, v.Y - c.Y).Length);
        return Math.Clamp(c.Length + noise + 0.01f, 0.01f, 0.2f);
    }

    /// <summary>Turns the test result into calibration values for StickSettings.</summary>
    public (Vec2 center, float rangeScale) Calibration()
    {
        var c = RestCenter();
        var filled = _maxAt.Where(v => v > 0.5f).ToArray();
        float avg = filled.Length > 0 ? filled.Average() : 1f;
        float scale = Math.Clamp(1f / Math.Max(0.5f, avg - c.Length * 0.5f), 0.85f, 1.25f);
        return (c, scale);
    }
}

/// <summary>Trigger tester: tracks the lowest/highest values seen to suggest deadzone and max.</summary>
public sealed class TriggerAnalyzer
{
    public float Min { get; private set; } = 1f;
    public float Max { get; private set; }
    public float RestNoise { get; private set; }
    public void Add(float v) { Min = Math.Min(Min, v); Max = Math.Max(Max, v); if (v < 0.1f) RestNoise = Math.Max(RestNoise, v); }
    public void Reset() { Min = 1f; Max = 0f; RestNoise = 0f; }
    public float SuggestedDeadzone => Math.Clamp(RestNoise + 0.01f, 0.0f, 0.2f);
    public float SuggestedMaxAt => Max > 0.5f ? Math.Clamp(Max - 0.01f, 0.5f, 1f) : 0.98f;
}

/// <summary>Button press counter + timing (for checking switches and double-clicking microswitches).</summary>
public sealed class ButtonTester
{
    private Btn _prev;
    public readonly Dictionary<Btn, int> Presses = new();
    public readonly Dictionary<Btn, double> LastDown = new();
    /// <summary>Presses that came less than 15 ms after a release = likely switch bounce/double-click fault.</summary>
    public readonly Dictionary<Btn, int> Bounces = new();
    private readonly Dictionary<Btn, double> _lastUp = new();

    public void Add(Btn now, double t)
    {
        foreach (var b in Buttons.Physical)
        {
            bool was = (_prev & b) != 0, isOn = (now & b) != 0;
            if (isOn && !was)
            {
                Presses[b] = Presses.GetValueOrDefault(b) + 1; LastDown[b] = t;
                if (_lastUp.TryGetValue(b, out var up) && t - up < 0.015) Bounces[b] = Bounces.GetValueOrDefault(b) + 1;
            }
            if (!isOn && was) _lastUp[b] = t;
        }
        _prev = now;
    }
    public void Reset() { Presses.Clear(); LastDown.Clear(); Bounces.Clear(); _lastUp.Clear(); _prev = Btn.None; }
}
