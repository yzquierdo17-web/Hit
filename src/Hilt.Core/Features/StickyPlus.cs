using Hilt.Core.Model;

namespace Hilt.Core.Features;

// =====================================================================================================================
// Sticky 2: per-weapon tuning, auto-learn after every match, thumb-rest alert, zero-deadzone test, strafe drill.
// All of it changes only how YOUR stick reaches the game (or trains you) — nothing aims or fires for you.
// =====================================================================================================================

/// <summary>Close / mid / long-range versions of the Sticky ADS curve, built from one base curve.</summary>
public static class StickyWeapons
{
    public static List<WeaponPreset> From(float[] baseCurve, float baseScale) => new()
    {
        // SMG: fights inside 15 m where overshoot is worst — tame the middle harder, keep full top for fast strafes.
        new() { Name = "SMG / close", AdsScale = Math.Clamp(baseScale + 0.03f, 0.75f, 1f), AdsCurve = Shift(baseCurve, 0f, -0.04f), FireVerticalScale = 0.95f },
        // AR: the base curve.
        new() { Name = "AR / mid", AdsScale = baseScale, AdsCurve = (float[])baseCurve.Clone(), FireVerticalScale = 0.92f },
        // Long range AR / LMG: beaming at 40 m+. A little slower and finer than AR, plus "steady fire" (15% finer
        // up/down while firing) so your own pull-down against recoil is smoother.
        new() { Name = "Long range", AdsScale = Math.Clamp(baseScale - 0.06f, 0.75f, 1f), AdsCurve = Shift(baseCurve, -0.02f, -0.01f), FireVerticalScale = 0.85f },
        // Sniper / marksman: finer first half for small corrections at long range.
        new() { Name = "Sniper / long", AdsScale = Math.Clamp(baseScale - 0.12f, 0.75f, 1f), AdsCurve = Shift(baseCurve, -0.03f, -0.02f), FireVerticalScale = 1f },
    };

    /// <summary>Moves the low (points 0–2) and middle (3–6) of a curve, keeping it rising and ending at 1.</summary>
    public static float[] Shift(float[] c, float low, float mid)
    {
        var r = (float[])c.Clone();
        for (int i = 0; i < 3; i++) r[i] += low;
        for (int i = 3; i < 7; i++) r[i] += mid;
        return Sticky.Monotonic(r);
    }
}

/// <summary>After each real match, moves Sticky a small step toward what your history says — never a big jump.</summary>
public static class StickyLearn
{
    public const float MaxDeadzoneStep = 0.004f, MaxScaleStep = 0.02f, MaxCurveStep = 0.03f;

    public sealed record Step(Profile Next, List<string> Changes);

    public static Step Learn(Profile current, IEnumerable<MatchReport> history)
    {
        var next = Hilt.Core.Profiles.ProfileStore.Deserialize(Hilt.Core.Profiles.ProfileStore.Serialize(current))!;
        var target = Sticky.FromHistory(history, current.Name == Sticky.Name2 ? Sticky.Preset2() : Sticky.Preset()).Profile;
        var changes = new List<string>();
        if (target == null) return new(next, changes);

        float Toward(float now, float want, float max) => now + Math.Clamp(want - now, -max, max);

        float dz0 = next.RightStick.InnerDeadzone;
        next.RightStick.InnerDeadzone = (float)Math.Round(Toward(dz0, target.RightStick.InnerDeadzone, MaxDeadzoneStep), 4);
        if (Math.Abs(next.RightStick.InnerDeadzone - dz0) >= 0.001f) changes.Add($"deadzone {dz0:0.000} → {next.RightStick.InnerDeadzone:0.000}");

        var a = next.AimSlowdown; var t = target.AimSlowdown;
        float s0 = a.Scale;
        a.Scale = (float)Math.Round(Toward(a.Scale, t.Scale, MaxScaleStep), 3);
        if (Math.Abs(a.Scale - s0) >= 0.005f) changes.Add($"aiming speed {s0:0.00} → {a.Scale:0.00}");

        if (a.AdsCurve is { Length: 8 } && t.AdsCurve is { Length: 8 })
        {
            var c = new float[8]; float moved = 0;
            for (int i = 0; i < 8; i++) { c[i] = Toward(a.AdsCurve[i], t.AdsCurve[i], MaxCurveStep); moved = Math.Max(moved, Math.Abs(c[i] - a.AdsCurve[i])); }
            a.AdsCurve = Sticky.Monotonic(c);
            if (moved >= 0.005f) changes.Add("ADS curve nudged toward your style");
        }
        a.Blend = Toward(a.Blend, t.Blend, 0.01f);
        // Keep the per-weapon versions in step with the learned base.
        if (next.Weapons.Any(w => w.AdsCurve != null))
        {
            var keep = next.Weapons.ToDictionary(w => w.Name, w => w.FireVerticalScale);
            next.Weapons = StickyWeapons.From(a.AdsCurve!, a.Scale);
            foreach (var w in next.Weapons) if (keep.TryGetValue(w.Name, out var fv) && fv != null) w.FireVerticalScale = fv;
        }
        return new(next, changes);
    }
}

/// <summary>Thumb-rest alert settings: a tiny rumble when your right thumb stops moving while you aim.</summary>
public sealed class ThumbRestSettings
{
    public bool Enabled { get; set; }
    /// <summary>How long the stick must rest while aiming before the nudge.</summary>
    public float Seconds { get; set; } = 1.0f;
    public float Strength { get; set; } = 0.25f;
}

/// <summary>Detects "aiming but thumb resting". One nudge per aim, so holding an angle never buzzes repeatedly.</summary>
public sealed class ThumbRest
{
    private double _restSince = -1; private bool _alerted; private bool _wasAiming;
    public int Alerts { get; private set; }

    /// <returns>true when a nudge should be sent now.</returns>
    public bool Step(ThumbRestSettings s, bool aiming, Vec2 rawRight, float deadzone, double now)
    {
        if (!s.Enabled || !aiming) { _restSince = -1; _alerted = false; _wasAiming = false; return false; }
        if (!_wasAiming) { _wasAiming = true; _alerted = false; _restSince = -1; }
        bool resting = rawRight.Length < deadzone + 0.025f;
        if (!resting) { _restSince = -1; return false; }
        if (_restSince < 0) _restSince = now;
        if (!_alerted && now - _restSince >= s.Seconds) { _alerted = true; Alerts++; return true; }
        return false;
    }
}

/// <summary>
/// Finds the smallest safe deadzone for a stick: measures the stick's noise at rest AND where it settles after you
/// flick it and let go (worn sticks don't come back to dead centre). Deadzone = the worse of the two + a hair.
/// </summary>
public sealed class ZeroDeadzoneTest
{
    public enum Step { Rest, Flicks, Done }
    public const double RestSeconds = 4.0;
    public const int FlicksNeeded = 8;
    public Step Phase { get; private set; } = Step.Rest;
    private readonly List<Vec2> _rest = new();
    private readonly List<float> _settle = new();
    private double _restStart = -1, _releasedAt = -1; private bool _pushed; private readonly List<Vec2> _settleSamples = new();
    public int Flicks => _settle.Count;
    public double Progress => Phase switch
    {
        Step.Rest => _restStart < 0 ? 0 : Math.Clamp((_lastT - _restStart) / RestSeconds, 0, 1),
        Step.Flicks => Math.Clamp(Flicks / (double)FlicksNeeded, 0, 1),
        _ => 1,
    };
    private double _lastT;

    public void Feed(Vec2 raw, double now)
    {
        _lastT = now;
        switch (Phase)
        {
            case Step.Rest:
                if (raw.Length > 0.2f) { _rest.Clear(); _restStart = now; return; }
                if (_restStart < 0) _restStart = now;
                _rest.Add(raw);
                if (now - _restStart >= RestSeconds && _rest.Count >= 40) Phase = Step.Flicks;
                break;
            case Step.Flicks:
                float m = raw.Length;
                if (m > 0.85f) { _pushed = true; _releasedAt = -1; _settleSamples.Clear(); return; }
                if (_pushed && m < 0.3f && _releasedAt < 0) _releasedAt = now;
                // Sample 0.25–0.45 s after release: the stick has stopped bouncing but your thumb is off it.
                if (_releasedAt >= 0)
                {
                    double since = now - _releasedAt;
                    if (since >= 0.25 && since <= 0.45) _settleSamples.Add(raw);
                    if (since > 0.45)
                    {
                        if (_settleSamples.Count >= 3)
                        {
                            var c = Center;
                            _settle.Add(_settleSamples.Max(v => new Vec2(v.X - c.X, v.Y - c.Y).Length));
                        }
                        _pushed = false; _releasedAt = -1; _settleSamples.Clear();
                        if (Flicks >= FlicksNeeded) Phase = Step.Done;
                    }
                }
                break;
        }
    }

    public Vec2 Center => _rest.Count == 0 ? default : new Vec2(_rest.Average(v => v.X), _rest.Average(v => v.Y));
    public float RestNoise { get { var c = Center; return _rest.Count == 0 ? 0 : _rest.Max(v => new Vec2(v.X - c.X, v.Y - c.Y).Length); } }
    /// <summary>90th-percentile settle error after flicks.</summary>
    public float SettleError => _settle.Count == 0 ? 0 : _settle.OrderBy(x => x).ElementAt(Math.Max(0, (int)Math.Ceiling(_settle.Count * 0.9) - 1));

    public sealed record ZResult(float Deadzone, float RestNoise, float SettleError, Vec2 Center, string Verdict);

    public ZResult Result()
    {
        float worst = Math.Max(RestNoise, SettleError);
        float dz = (float)Math.Round(Math.Clamp(worst + 0.004f, 0.005f, 0.08f), 3);
        string verdict = dz <= 0.02f ? "Excellent stick — near-zero deadzone is safe."
                       : dz <= 0.04f ? "Good stick — small deadzone."
                       : "This stick doesn't return to centre well (wear or drift). Deadzone set to stop drift; consider cleaning or replacing the stick module.";
        return new(dz, RestNoise, SettleError, Center, verdict);
    }
}

/// <summary>
/// Strafe drill: an enemy ADAD-strafing at realistic speeds with sudden reversals, short stops and the odd slide.
/// Scores time on target, overshoots after reversals, and how fast you re-acquire after a direction change.
/// </summary>
public sealed class StrafeDrill
{
    public double Duration { get; set; } = 30;
    public double X { get; private set; }  // target, px from centre
    public double Y { get; private set; }
    public double CrossX { get; private set; }
    public double CrossY { get; private set; }
    public double Radius { get; set; } = 26;
    public double Elapsed { get; private set; }
    public bool Running { get; private set; }
    public int Overshoots { get; private set; }
    public int Reversals { get; private set; }
    private double _onTime, _aimTime, _vx = 220, _nextFlip, _pauseUntil, _slideUntil;
    private double _reacqStart = -1; private readonly List<double> _reacq = new();
    private int _errSign; private bool _sinceFlipOvershot;
    private readonly Random _rng;
    private double _halfW = 300;

    public StrafeDrill(int seed = 7) { _rng = new Random(seed); }

    public void Start(double halfWidth)
    {
        _halfW = Math.Max(150, halfWidth);
        X = 0; Y = 0; CrossX = -60; CrossY = 0; Elapsed = 0; _onTime = _aimTime = 0; Overshoots = Reversals = 0; _reacq.Clear();
        _vx = 220; _nextFlip = 0.6; _pauseUntil = _slideUntil = 0; _reacqStart = -1; _errSign = 0; Running = true;
    }

    /// <param name="stick">processed right stick (what the game would get)</param>
    /// <param name="aiming">aim button held (only aiming time counts, like a real fight)</param>
    public void Step(double dt, Vec2 stick, bool aiming, double speed)
    {
        if (!Running) return;
        Elapsed += dt;
        // ----- enemy movement: ADAD with random rhythm, short stops and slides -----
        if (Elapsed >= _nextFlip)
        {
            double r = _rng.NextDouble();
            if (r < 0.15) _pauseUntil = Elapsed + 0.18 + _rng.NextDouble() * 0.2;          // stop-and-shoot
            else if (r < 0.25) _slideUntil = Elapsed + 0.45;                                  // slide (drops lower, faster)
            _vx = -Math.Sign(_vx == 0 ? 1 : _vx) * (170 + _rng.NextDouble() * 160);
            _nextFlip = Elapsed + 0.35 + _rng.NextDouble() * 0.6;
            Reversals++; _reacqStart = Elapsed; _sinceFlipOvershot = false;
        }
        double v = Elapsed < _pauseUntil ? 0 : _vx * (Elapsed < _slideUntil ? 1.5 : 1);
        X = Math.Clamp(X + v * dt, -_halfW + 40, _halfW - 40);
        if (Math.Abs(X) >= _halfW - 40.5) _vx = -_vx;
        double wantY = Elapsed < _slideUntil ? 38 : 0;
        Y += (wantY - Y) * Math.Min(1, dt * 12);
        // ----- crosshair -----
        CrossX = Math.Clamp(CrossX + stick.X * speed * dt, -_halfW, _halfW);
        CrossY = Math.Clamp(CrossY - stick.Y * speed * dt, -200, 200);
        double ex = CrossX - X, d = Math.Sqrt(ex * ex + (CrossY - Y) * (CrossY - Y));
        if (aiming)
        {
            _aimTime += dt;
            if (d <= Radius)
            {
                _onTime += dt;
                if (_reacqStart >= 0) { _reacq.Add(Elapsed - _reacqStart); _reacqStart = -1; }
            }
            // Overshoot: after you got back on, the crosshair flies out the OTHER side by more than the radius.
            int sign = Math.Abs(ex) <= Radius ? 0 : Math.Sign(ex);
            if (sign != 0 && _errSign != 0 && sign != _errSign && !_sinceFlipOvershot) { Overshoots++; _sinceFlipOvershot = true; }
            if (sign != 0) _errSign = sign;
        }
        if (Elapsed >= Duration) Running = false;
    }

    public bool OnTarget => Math.Sqrt((CrossX - X) * (CrossX - X) + (CrossY - Y) * (CrossY - Y)) <= Radius;
    public double OnTargetPercent => _aimTime <= 0 ? 0 : _onTime / _aimTime * 100;
    public double AimPercent => Elapsed <= 0 ? 0 : _aimTime / Elapsed * 100;
    public double AvgReacquire => _reacq.Count == 0 ? 0 : _reacq.Average();
    public string Summary => $"Strafe: {OnTargetPercent:0}% on target while aiming · {Overshoots} overshoots in {Reversals} reversals · re-acquire {AvgReacquire:0.00}s";

    /// <summary>What to change, in words, from this run.</summary>
    public string Advice()
    {
        if (AimPercent < 50) return "Hold your aim button (LB) during the drill — that's when Sticky's aiming curve is active.";
        double overRate = Reversals == 0 ? 0 : Overshoots / (double)Reversals;
        if (overRate > 0.35) return "You overshoot on direction changes — switch to the \"SMG / close\" weapon tune or lower aiming speed a step.";
        if (AvgReacquire > 0.45) return "Slow to catch reversals — raise aiming speed a step or try the \"AR / mid\" tune.";
        if (OnTargetPercent >= 65) return "Locked on. This tune suits you.";
        return "Keep your thumb moving with the target — small constant corrections keep aim assist engaged.";
    }
}
