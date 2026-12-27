using Hilt.Core.Model;

namespace Hilt.Core.Features;

// =====================================================================================================================
// Recoil trainer: practise pulling down against a kick pattern yourself. Hilt never moves your aim in game.
// =====================================================================================================================

/// <summary>A practice kick pattern. Speeds are in screen px/s at the trainer's scale.</summary>
public sealed record RecoilPattern(string Name, double KickUp, double Growth, double SideAmp, double SideHz, double SideBias, double Shake)
{
    /// <summary>Practice patterns modelled on how each weapon class behaves (not copies of specific in-game guns).</summary>
    public static readonly RecoilPattern[] All =
    {
        new("Assault rifle", 190, 40, 45, 0.9, 10, 12),
        new("SMG", 150, 10, 85, 2.4, 0, 22),
        new("LMG", 230, 60, 35, 0.6, 25, 10),
        new("Battle rifle", 260, 30, 55, 1.2, -15, 16),
        new("Marksman (tap fire)", 330, 0, 20, 0.5, 0, 6),
    };

    /// <summary>Kick velocity (px/s) after <paramref name="t"/> seconds of continuous fire. +Y is up the screen.</summary>
    public (double X, double Y) Velocity(double t, double noise = 0) =>
        (SideBias + SideAmp * Math.Sin(2 * Math.PI * SideHz * t) + Shake * noise, KickUp + Growth * Math.Min(t, 3));
}

/// <summary>
/// The recoil drill's maths: target fixed at (0,0); firing pushes the crosshair; your right stick pulls it back.
/// Score = share of firing time the crosshair stayed on target.
/// </summary>
public sealed class RecoilDrill
{
    public RecoilPattern Pattern { get; set; } = RecoilPattern.All[0];
    public double Radius { get; set; } = 26;
    public double X { get; private set; }
    public double Y { get; private set; }          // screen-space: + is UP
    public double FiringTime { get; private set; }
    public double OnTargetTime { get; private set; }
    public double DistSum { get; private set; }
    public int Samples { get; private set; }
    public double SprayTime { get; private set; }
    private readonly Random _rng = new(5);

    /// <summary>Signed vertical miss while firing (+ = above target = recoil winning, − = below = pulling too hard).</summary>
    public double YSum { get; private set; }
    public double YSqSum { get; private set; }
    public void Reset() { X = Y = 0; FiringTime = OnTargetTime = DistSum = 0; Samples = 0; SprayTime = 0; YSum = YSqSum = 0; }
    public double AvgY => Samples > 0 ? YSum / Samples : 0;
    /// <summary>How much your vertical aim wobbles around its own average while spraying.</summary>
    public double YShake => Samples > 1 ? Math.Sqrt(Math.Max(0, YSqSum / Samples - AvgY * AvgY)) : 0;

    public void Step(double dt, bool firing, Vec2 stick, double speed)
    {
        X += stick.X * speed * dt; Y += stick.Y * speed * dt;
        if (firing)
        {
            var (vx, vy) = Pattern.Velocity(SprayTime, _rng.NextDouble() * 2 - 1);
            X += vx * dt; Y += vy * dt;
            SprayTime += dt; FiringTime += dt;
            double d = Math.Sqrt(X * X + Y * Y);
            DistSum += d; Samples++; YSum += Y; YSqSum += Y * Y;
            if (d <= Radius) OnTargetTime += dt;
        }
        else
        {
            SprayTime = 0;
            // Between sprays the gun settles back toward the target, like in game.
            X -= X * Math.Min(1, dt * 3); Y -= Y * Math.Min(1, dt * 3);
        }
    }

    public double Score => FiringTime > 0 ? OnTargetTime / FiringTime * 100 : 0;
    public double AvgMiss => Samples > 0 ? DistSum / Samples : 0;
}

// =====================================================================================================================
// Deeper aim analysis from the trainer: steadiness, overshoot, acquisition speed → concrete setting changes.
// =====================================================================================================================

public sealed class AimAnalyzer
{
    private Vec2 _p1, _p2; private bool _have1, _have2;
    private double _jerkSum; private int _jerkN;
    private readonly List<double> _overshoots = new();
    private readonly List<double> _acquire = new();
    private bool _watching; private double _watchUntil, _dirX, _dirY, _tx, _ty, _maxPast;
    private double _lagSum; private int _lagN;

    public void Reset() { _have1 = _have2 = false; _jerkSum = 0; _jerkN = 0; _overshoots.Clear(); _acquire.Clear(); _watching = false; _lagSum = 0; _lagN = 0; }

    /// <summary>Feed the processed right stick every frame while a drill runs.</summary>
    public void Stick(Vec2 v)
    {
        if (_have2 && v.Length > 0.05f)
        {
            // Second difference = the "shake" on top of the intended movement.
            float ax = v.X - 2 * _p1.X + _p2.X, ay = v.Y - 2 * _p1.Y + _p2.Y;
            _jerkSum += Math.Sqrt(ax * ax + ay * ay); _jerkN++;
        }
        _p2 = _p1; _have2 = _have1; _p1 = v; _have1 = true;
    }

    /// <summary>Tracking drill: how far the crosshair trails the target (px).</summary>
    public void TrackingError(double px) { _lagSum += px; _lagN++; }

    /// <summary>Flick drill: call when the crosshair first enters a target; then feed positions with <see cref="FlickFollow"/>.</summary>
    public void FlickEnter(double now, double crossX, double crossY, double targetX, double targetY, double fromX, double fromY, double secondsToReach)
    {
        _acquire.Add(secondsToReach);
        double dx = targetX - fromX, dy = targetY - fromY, len = Math.Sqrt(dx * dx + dy * dy);
        if (len < 40) return;
        _dirX = dx / len; _dirY = dy / len; _tx = targetX; _ty = targetY;
        _maxPast = Math.Max(0, (crossX - _tx) * _dirX + (crossY - _ty) * _dirY);
        _watching = true; _watchUntil = now + 0.35;
    }

    public void FlickFollow(double now, double crossX, double crossY)
    {
        if (!_watching) return;
        _maxPast = Math.Max(_maxPast, (crossX - _tx) * _dirX + (crossY - _ty) * _dirY);
        if (now >= _watchUntil) { _overshoots.Add(_maxPast); _watching = false; }
    }

    public double Shake => _jerkN > 20 ? _jerkSum / _jerkN * 100 : double.NaN;          // % of full stick per frame²
    public double Overshoot => _overshoots.Count >= 3 ? _overshoots.Average() : double.NaN; // px past the target
    public double Acquire => _acquire.Count >= 3 ? _acquire.Average() : double.NaN;         // seconds
    public double Trail => _lagN > 30 ? _lagSum / _lagN : double.NaN;                       // px behind while tracking

    public sealed record Suggestion(string Finding, string Change, Action<Profile> Apply);

    public List<Suggestion> Suggest(Profile p)
    {
        var o = new List<Suggestion>();
        var r = p.RightStick;
        if (!double.IsNaN(Overshoot) && Overshoot > 28)
            o.Add(new($"You overshoot targets by {Overshoot:0} px on average.",
                "Finer curve near the centre so you slow down as you arrive.",
                pr => SteeperCurve(pr.RightStick, 1)));
        if (!double.IsNaN(Acquire) && Acquire > 1.0 && (double.IsNaN(Overshoot) || Overshoot < 15))
            o.Add(new($"Flicks take {Acquire:0.00}s and you rarely overshoot — you can afford more speed.",
                "Slightly faster curve.", pr => SteeperCurve(pr.RightStick, -1)));
        if (!double.IsNaN(Shake) && Shake > 2.2)
            o.Add(new($"Your thumb shakes a lot on small corrections (shake score {Shake:0.0}).",
                "Light anti-shake and a 'Fine aim' curve.",
                pr => { if (pr.RightStick.AntiShake == 0 || pr.RightStick.AntiShake > 2) pr.RightStick.AntiShake = 2f; }));
        if (!double.IsNaN(Trail) && Trail > 45)
            o.Add(new($"While tracking you trail the target by {Trail:0} px — you can't keep up.",
                "Raise right-stick speed a step (or lower the in-game ADS multiplier less).",
                pr => { pr.RightStick.Sensitivity = Math.Min(1.15f, pr.RightStick.Sensitivity + 0.05f); }));
        if (r.InnerDeadzone > 0.1f)
            o.Add(new($"Your right-stick deadzone is {r.InnerDeadzone * 100:0}%.", "Run Auto-calibrate in Pro Tuner — most sticks need far less.", _ => { }));
        return o;
    }

    /// <summary>dir +1 = finer near centre, -1 = faster near centre.</summary>
    public static void SteeperCurve(StickSettings s, int dir)
    {
        switch (s.Curve)
        {
            case CurveKind.Linear:
                if (dir > 0) { s.Curve = CurveKind.Exponential; s.Exponent = 1.25f; }
                else { s.Curve = CurveKind.Exponential; s.Exponent = 0.85f; }
                break;
            case CurveKind.Exponential:
                s.Exponent = Math.Clamp(s.Exponent + 0.15f * dir, 0.6f, 2.4f);
                break;
            case CurveKind.Custom:
                var pts = s.CustomCurve.ToArray();
                for (int i = 0; i < 6; i++) pts[i] *= dir > 0 ? 0.92f : 1.08f;
                s.CustomCurve = CurvePresets.Sanitize(pts);
                break;
            default:
                s.Curve = CurveKind.Custom;
                s.CustomCurve = CurvePresets.Get(dir > 0 ? "Fine aim" : "Fast turn");
                break;
        }
    }
}

// =====================================================================================================================
// Latency budget: where the delay between your thumb and the game comes from, and what can be cut.
// =====================================================================================================================

public static class LatencyBudget
{
    public sealed record Part(string Name, double Ms, bool Fixable, string Note);

    public static List<Part> For(Profile p, double inputHz, double engineMs, double loopHz)
    {
        var r = p.RightStick; var o = new List<Part>();
        o.Add(new("Controller report rate", inputHz > 0 ? 1000 / inputHz / 2 : 4, false,
            inputHz > 0 ? $"{inputHz:0} Hz — average wait for the next report. Wired/2.4 GHz dongle is fastest." : "Not measured (no controller)."));
        o.Add(new("Spartan processing", Math.Max(engineMs, loopHz > 0 ? 1000 / loopHz / 2 : 0.5), false, "Read → process → send to the virtual controller."));
        if (r.RcFilterHz > 0) o.Add(new("Right stick RC filter", 1000 / (2 * Math.PI * r.RcFilterHz), true, $"{r.RcFilterHz:0} Hz smoothing."));
        if (r.AntiShake > 0) o.Add(new("Right stick anti-shake (slow moves)", Math.Min(120, 1000 / (2 * Math.PI * r.AntiShake)), true, "Only on slow movements; fast flicks stay sharp."));
        if (p.LeftStick.RcFilterHz > 0) o.Add(new("Left stick RC filter", 1000 / (2 * Math.PI * p.LeftStick.RcFilterHz), true, ""));
        if (r.RampTime > 0) o.Add(new("Right stick ramp-up (to full speed)", r.RampTime * 1000, true, "Not delay, but turning feels late."));
        if (p.AimSlowdown.Enabled && p.AimSlowdown.Blend > 0.05f) o.Add(new("Aim slowdown blend", p.AimSlowdown.Blend * 1000, true, "Fade-in when you start aiming."));
        if (p.RightTrigger.Deadzone > 0.05f || p.LeftTrigger.Deadzone > 0.05f) o.Add(new("Trigger travel before it registers", 6, true, "Trigger deadzone above 5%."));
        return o;
    }

    public static double Total(IEnumerable<Part> parts) => parts.Sum(x => x.Ms);

    /// <summary>Cuts every fixable delay to the minimum that still keeps a steady aim. Returns what changed.</summary>
    public static List<string> Optimize(Profile p)
    {
        var o = new List<string>(); var r = p.RightStick;
        if (r.RcFilterHz > 0) { o.Add($"Right stick RC filter {r.RcFilterHz:0} Hz → off"); r.RcFilterHz = 0; }
        if (p.LeftStick.RcFilterHz > 0) { o.Add($"Left stick RC filter → off"); p.LeftStick.RcFilterHz = 0; }
        if (r.AntiShake is > 0 and < 2.5f) { o.Add($"Anti-shake {r.AntiShake:0.0} → 2.5 (lighter, still steady)"); r.AntiShake = 2.5f; }
        if (r.RampTime > 0.12f) { o.Add($"Ramp-up {r.RampTime:0.00}s → 0.10s"); r.RampTime = 0.10f; }
        if (p.AimSlowdown.Enabled && p.AimSlowdown.Blend > 0.05f) { o.Add($"Aim blend {p.AimSlowdown.Blend:0.00}s → 0.05s"); p.AimSlowdown.Blend = 0.05f; }
        if (p.RightTrigger.Deadzone > 0.05f) { o.Add("Fire trigger deadzone → 2%"); p.RightTrigger.Deadzone = 0.02f; }
        if (p.LeftTrigger.Deadzone > 0.05f) { o.Add("Aim trigger deadzone → 2%"); p.LeftTrigger.Deadzone = 0.02f; }
        if (o.Count == 0) o.Add("Already as fast as it gets — nothing to cut.");
        return o;
    }
}

// =====================================================================================================================
// Session coach: last match vs your best matches, and which settings differed.
// =====================================================================================================================

public static class SessionCoach
{
    public static List<string> Compare(MatchReport last, IReadOnlyList<MatchReport> history)
    {
        var o = new List<string>();
        var pool = history.Where(r => r != last && r.Minutes >= 5 && r.Started < last.Started).ToList();
        if (pool.Count < 3) { o.Add("Play a few more matches (5+ minutes each) and Spartan will compare each one with your best."); return o; }
        var best = pool.OrderByDescending(r => r.TrackingPercent).Take(Math.Max(3, pool.Count / 5)).ToList();
        double bestTrack = best.Average(r => r.TrackingPercent);
        double d = last.TrackingPercent - bestTrack;
        o.Add(Math.Abs(d) < 3 ? $"Tracking {last.TrackingPercent:0}% — right at your best level ({bestTrack:0}%)."
            : d > 0 ? $"Tracking {last.TrackingPercent:0}% — {d:0} above your best average. New personal level!"
            : $"Tracking {last.TrackingPercent:0}% — {-d:0} below your best average ({bestTrack:0}%).");

        double bestAds = best.Average(r => r.AvgAdsSeconds);
        if (bestAds > 0 && last.AvgAdsSeconds > 0 && Math.Abs(last.AvgAdsSeconds - bestAds) / bestAds > 0.3)
            o.Add(last.AvgAdsSeconds > bestAds ? $"You stayed in ADS longer ({last.AvgAdsSeconds:0.0}s vs {bestAds:0.0}s) — slower fights or long range."
                                               : $"Shorter ADS ({last.AvgAdsSeconds:0.0}s vs {bestAds:0.0}s) — more close-range, snap fights.");
        double bestAim = best.Average(r => r.AimPercent);
        if (Math.Abs(last.AimPercent - bestAim) > 12)
            o.Add($"Time aiming {last.AimPercent:0}% vs {bestAim:0}% in your best matches.");

        // Settings that differ from what your best matches used.
        var known = best.Where(r => r.RightDeadzone >= 0).ToList();
        if (known.Count >= 2 && last.RightDeadzone >= 0 && d < -3)
        {
            double bdz = known.Average(r => r.RightDeadzone), bsens = known.Average(r => r.RightSensitivity), bads = known.Average(r => r.AdsScale);
            if (Math.Abs(last.RightDeadzone - bdz) > 0.01) o.Add($"Right deadzone was {last.RightDeadzone * 100:0.0}% — your best matches used about {bdz * 100:0.0}%.");
            if (Math.Abs(last.RightSensitivity - bsens) > 0.04) o.Add($"Right stick speed was {last.RightSensitivity:0.00} — best matches used about {bsens:0.00}.");
            if (Math.Abs(last.AdsScale - bads) > 0.05) o.Add($"Aim slowdown was {last.AdsScale * 100:0}% — best matches used about {bads * 100:0}%.");
            var curves = known.GroupBy(r => r.RightCurve).OrderByDescending(g => g.Count()).First().Key;
            if (curves != last.RightCurve && curves.Length > 0) o.Add($"Curve was {last.RightCurve} — most of your best matches used {curves}.");
            var prof = best.GroupBy(r => r.Profile).OrderByDescending(g => g.Count()).First().Key;
            if (prof != last.Profile) o.Add($"Profile was \"{last.Profile}\" — most best matches were on \"{prof}\".");
        }
        else if (d < -8) o.Add("Settings matched your best matches, so this one was probably the lobby or a warm-up, not your setup.");
        return o;
    }
}

/// <summary>
/// Recoil coach: reads a recoil drill and tunes "steady fire" (how fine your up/down stick is while firing) for the
/// active weapon tune. It never pulls down for you — it only changes how precisely YOUR pull-down reaches the game.
/// </summary>
public static class RecoilCoach
{
    public sealed record Advice(float SteadyFire, string Verdict, string Detail);

    public static Advice Suggest(RecoilDrill d, float current)
    {
        current = current <= 0 ? 1f : current;
        if (d.FiringTime < 2) return new(current, "Not enough spraying yet", "Hold LB (aim) and RB (fire) for full sprays — at least 2 seconds in total — then check again.");
        double r = d.Radius, y = d.AvgY, shake = d.YShake;
        float next = current; string verdict, detail;
        if (y > r * 0.45)
        {
            next = current + 0.05f;
            verdict = "Recoil is winning — you're not pulling down enough";
            detail = "Steady fire is eased off so the same thumb pull brings the gun down further. Also pull down a little earlier in the spray — the kick is strongest in the first half-second.";
        }
        else if (y < -r * 0.45)
        {
            next = current - 0.05f;
            verdict = "You pull down too hard — the crosshair drops under the target";
            detail = "Steady fire is made finer so your pull-down is softer and easier to match to the kick.";
        }
        else if (shake > r * 0.55)
        {
            next = current - 0.03f;
            verdict = "Your pull-down is centred but shaky";
            detail = "Steady fire is made a little finer so small thumb wobbles move the crosshair less. Try a slow, constant pull instead of small pulses.";
        }
        else
        {
            verdict = "Recoil under control";
            detail = "Your pull-down matches the kick. Keep this setting.";
        }
        next = (float)Math.Round(Math.Clamp(next, 0.7f, 1f), 2);
        return new(next, verdict, detail + $"  (vertical miss {y:+0;-0} px, shake {shake:0} px · steady fire {current:0.00} → {next:0.00})");
    }
}
