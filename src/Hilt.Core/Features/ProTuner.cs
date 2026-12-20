using Hilt.Core.Model;
using Hilt.Core.Processing;

namespace Hilt.Core.Features;

// =====================================================================================================================
// 1) Auto-calibrate: measure the real stick and set centre, deadzone and per-axis reach from the measurement.
// =====================================================================================================================

/// <summary>
/// Two-step stick measurement. Step 1: hands off (rest noise and centre offset). Step 2: roll the stick around the
/// edge (reach in every direction, per-axis reach, circularity). Then <see cref="Result"/> turns it into settings.
/// </summary>
public sealed class Calibrator
{
    public enum Step { Rest, Rotate, Done }
    public const double RestSeconds = 3.0;
    public const int Bins = 72; // 5° each

    public Step Phase { get; private set; } = Step.Rest;
    private readonly List<Vec2> _rest = new();
    private readonly float[] _reach = new float[Bins];
    private float _maxX, _minX, _maxY, _minY;
    private double _restStart = -1;
    private double _turns; private float _lastAngle = float.NaN;

    /// <summary>0..1 for the current step.</summary>
    public double Progress => Phase switch
    {
        Step.Rest => _restStart < 0 ? 0 : Math.Clamp(_restElapsed / RestSeconds, 0, 1),
        Step.Rotate => Math.Clamp(Math.Min(Coverage, _turns / 2.0), 0, 1),
        _ => 1,
    };
    private double _restElapsed;

    /// <summary>Share of 5° directions where the stick has been pushed to the edge.</summary>
    public double Coverage => _reach.Count(r => r > 0.5f) / (double)Bins;
    public double Turns => _turns;
    public IReadOnlyList<float> Reach => _reach;
    public bool MovedDuringRest { get; private set; }

    public void Reset()
    {
        Phase = Step.Rest; _rest.Clear(); Array.Clear(_reach); _maxX = _minX = _maxY = _minY = 0;
        _restStart = -1; _restElapsed = 0; _turns = 0; _lastAngle = float.NaN; MovedDuringRest = false;
    }

    public void Feed(Vec2 raw, double now)
    {
        switch (Phase)
        {
            case Step.Rest:
                // Someone touching the stick restarts the rest timer.
                if (raw.Length > 0.25f) { _rest.Clear(); _restStart = now; _restElapsed = 0; MovedDuringRest = true; return; }
                if (_restStart < 0) _restStart = now;
                _rest.Add(raw);
                _restElapsed = now - _restStart;
                if (_restElapsed >= RestSeconds && _rest.Count >= 30) Phase = Step.Rotate;
                break;
            case Step.Rotate:
                var c = RestCenter;
                var v = new Vec2(raw.X - c.X, raw.Y - c.Y);
                float m = v.Length;
                if (m > 0.5f)
                {
                    float a = MathF.Atan2(v.Y, v.X);
                    int bin = (int)((a + MathF.PI) / (2 * MathF.PI) * Bins) % Bins;
                    _reach[bin] = Math.Max(_reach[bin], m);
                    if (!float.IsNaN(_lastAngle))
                    {
                        float d = a - _lastAngle;
                        if (d > MathF.PI) d -= 2 * MathF.PI; if (d < -MathF.PI) d += 2 * MathF.PI;
                        _turns += Math.Abs(d) / (2 * Math.PI);
                    }
                    _lastAngle = a;
                }
                _maxX = Math.Max(_maxX, v.X); _minX = Math.Min(_minX, v.X);
                _maxY = Math.Max(_maxY, v.Y); _minY = Math.Min(_minY, v.Y);
                if (Coverage >= 0.95 && _turns >= 2) Phase = Step.Done;
                break;
        }
    }

    /// <summary>Lets the user finish early once there's enough data.</summary>
    public bool CanFinish => Phase == Step.Rotate && Coverage >= 0.8;
    public void Finish() { if (CanFinish) Phase = Step.Done; }

    public Vec2 RestCenter => _rest.Count == 0 ? default : new Vec2(_rest.Average(v => v.X), _rest.Average(v => v.Y));

    /// <summary>Largest distance of any resting sample from the resting centre: the stick's own noise.</summary>
    public float RestNoise
    {
        get
        {
            if (_rest.Count == 0) return 0;
            var c = RestCenter;
            return _rest.Max(v => new Vec2(v.X - c.X, v.Y - c.Y).Length);
        }
    }

    public sealed record CalResult(Vec2 Center, float Noise, float InnerDeadzone, float RangeScale, float GainX, float GainY,
                                   float CircularityError, float WorstReach, List<string> Notes);

    public CalResult Result()
    {
        var notes = new List<string>();
        var center = RestCenter; float noise = RestNoise;
        // Deadzone: just above what the stick does on its own, with a 25% margin plus a hair for wear.
        float inner = Math.Clamp(noise * 1.25f + 0.012f, 0.015f, 0.25f);
        var filled = _reach.Where(r => r > 0.5f).ToArray();
        float circ = filled.Length == 0 ? float.NaN : filled.Average(r => MathF.Abs(r - 1f)) * 100f;
        // Reach: use the 10th percentile, so a single lucky spike doesn't decide it. Only scale UP (sticks that fall
        // short of the edge); a stick that over-reaches is already clipped by the gate.
        float p10 = filled.Length == 0 ? 1f : filled.OrderBy(r => r).ElementAt(Math.Max(0, (int)(filled.Length * 0.1) - 1));
        float range = Math.Clamp(1f / Math.Max(0.6f, p10), 1f, 1.25f);
        // Per-axis: compare the reach left/right vs up/down.
        float rx = (Math.Abs(_minX) + _maxX) / 2f, ry = (Math.Abs(_minY) + _maxY) / 2f;
        float gx = 1f, gy = 1f;
        if (rx > 0.5f && ry > 0.5f)
        {
            float avg = (rx + ry) / 2f;
            gx = Math.Clamp(avg / rx, 0.9f, 1.1f); gy = Math.Clamp(avg / ry, 0.9f, 1.1f);
        }
        if (center.Length > 0.03f) notes.Add($"Your stick rests off-centre by {center.Length * 100:0.0}% — corrected.");
        if (noise > 0.08f) notes.Add("This stick is noisy at rest (worn or drifting). The deadzone covers it, but consider a stick replacement or TMR sticks.");
        if (p10 < 0.95f) notes.Add($"Your stick only reaches {p10 * 100:0}% in some directions — range boosted so you get full turn speed.");
        if (Math.Abs(gx - gy) > 0.02f) notes.Add($"One axis reaches further than the other ({rx * 100:0}% vs {ry * 100:0}%) — evened out.");
        if (!float.IsNaN(circ) && circ > 10) notes.Add($"Circularity error {circ:0}% is high: diagonals may feel faster or slower. Spartan's circle gate evens it out.");
        if (notes.Count == 0) notes.Add("Stick is in great shape.");
        return new CalResult(center, noise, inner, range, gx, gy, circ, p10, notes);
    }

    public static void Apply(CalResult r, StickSettings s)
    {
        s.CenterOffset = r.Center; s.InnerDeadzone = r.InnerDeadzone; s.RangeScale = r.RangeScale;
        s.GainX = r.GainX; s.GainY = r.GainY;
        s.OuterDeadzone = Math.Min(s.OuterDeadzone, 0.03f);
    }
}

// =====================================================================================================================
// 2) Curve presets for the editor.
// =====================================================================================================================

public static class CurvePresets
{
    public static readonly string[] Names = { "Linear", "Dynamic", "Fine aim", "Precise (sniper)", "Fast turn", "S-curve" };

    public static float[] Get(string name)
    {
        Func<float, float> f = name switch
        {
            "Dynamic" => x => Curves.Apply(CurveKind.Dynamic, x, 2, null),
            "Fine aim" => x => MathF.Pow(x, 1.6f),
            "Precise (sniper)" => x => Curves.Apply(CurveKind.Precise, x, 2, null),
            "Fast turn" => x => MathF.Pow(x, 0.75f),
            "S-curve" => x => x * x * (3 - 2 * x),
            _ => x => x,
        };
        return Enumerable.Range(1, 8).Select(i => (float)Math.Round(Math.Clamp(f(i / 8f), 0f, 1f), 3)).ToArray();
    }

    /// <summary>Keeps a curve usable: monotonic (never goes backwards), 0..1, last point full output.</summary>
    public static float[] Sanitize(float[] pts)
    {
        var o = new float[8];
        float prev = 0;
        for (int i = 0; i < 8; i++)
        {
            float v = i < pts.Length ? pts[i] : (i + 1) / 8f;
            v = Math.Clamp(v, prev, 1f);
            o[i] = v; prev = v;
        }
        o[7] = 1f;
        return o;
    }
}

// =====================================================================================================================
// 3) A/B blind tuner: alternate two setups through drills, compare the scores honestly.
// =====================================================================================================================

public sealed class ABTest
{
    public int Rounds { get; }
    /// <summary>Which setup each round uses (false = A, true = B). Balanced and shuffled so neither gets the warm-up.</summary>
    public IReadOnlyList<bool> Order { get; }
    public List<double> ScoresA { get; } = new();
    public List<double> ScoresB { get; } = new();
    public int Round => ScoresA.Count + ScoresB.Count;
    public bool Done => Round >= Rounds;
    public bool CurrentIsB => !Done && Order[Round];

    public ABTest(int rounds = 6, int? seed = null)
    {
        Rounds = Math.Max(2, rounds + rounds % 2);
        var rng = seed is int s ? new Random(s) : new Random();
        // Pairs in random order (AB or BA), so each setup gets the same number of early and late rounds on average.
        var o = new List<bool>();
        for (int i = 0; i < Rounds / 2; i++) { bool bFirst = rng.Next(2) == 1; o.Add(bFirst); o.Add(!bFirst); }
        Order = o;
    }

    public void Record(double score) { if (Done) return; if (CurrentIsB) ScoresB.Add(score); else ScoresA.Add(score); }

    public sealed record Verdict(double MeanA, double MeanB, double Diff, bool Confident, string Winner, string Text);

    public Verdict Result()
    {
        double ma = ScoresA.Count == 0 ? 0 : ScoresA.Average(), mb = ScoresB.Count == 0 ? 0 : ScoresB.Average();
        double diff = mb - ma;
        // Welch's t: is the gap bigger than the round-to-round noise?
        double va = Var(ScoresA), vb = Var(ScoresB);
        double se = Math.Sqrt((ScoresA.Count > 0 ? va / ScoresA.Count : 0) + (ScoresB.Count > 0 ? vb / ScoresB.Count : 0));
        double t = se < 1e-9 ? (Math.Abs(diff) > 0 ? 99 : 0) : Math.Abs(diff) / se;
        bool confident = ScoresA.Count >= 2 && ScoresB.Count >= 2 && t >= 2.0 && Math.Abs(diff) >= 2;
        string winner = Math.Abs(diff) < 1 ? "tie" : diff > 0 ? "B" : "A";
        string text = winner == "tie"
            ? $"Too close to call: A {ma:0}, B {mb:0}. Keep whichever feels better."
            : confident
                ? $"Setup {winner} wins: {Math.Max(ma, mb):0} vs {Math.Min(ma, mb):0} (+{Math.Abs(diff):0} points, consistent across rounds)."
                : $"Setup {winner} scored higher ({Math.Max(ma, mb):0} vs {Math.Min(ma, mb):0}) but rounds varied a lot — run it again to be sure.";
        return new Verdict(ma, mb, diff, confident, winner, text);
    }

    private static double Var(List<double> x)
    {
        if (x.Count < 2) return 0;
        double m = x.Average();
        return x.Sum(v => (v - m) * (v - m)) / (x.Count - 1);
    }
}

// =====================================================================================================================
// 4) Warzone settings matcher: in-game values that pair with this Hilt profile, so the two don't fight.
// =====================================================================================================================

public static class WarzoneMatch
{
    public enum Level { Set, Check, Conflict }
    public sealed record Item(string Setting, string Value, string Why, Level Level = Level.Set);

    public static List<Item> For(Profile p, AppSettings? app = null)
    {
        var r = p.RightStick; var l = p.LeftStick; var list = new List<Item>();
        bool hiltShapesRight = r.Curve != CurveKind.Linear || p.AimSlowdown.UseAdsCurve;

        list.Add(new("Aiming input device", "Controller", "Spartan sends a controller to the game."));
        list.Add(new("Right stick min", "0",
            r.AntiDeadzone > 0 ? $"Spartan's anti-deadzone ({r.AntiDeadzone:0.00}) is on — with the game at 0 it double-lifts. Set Spartan's anti-deadzone to 0, or set the game's min to match." :
            $"Spartan already removes your stick's noise with a {r.InnerDeadzone * 100:0.0}% deadzone; a game deadzone on top just wastes precision.",
            r.AntiDeadzone > 0 ? Level.Conflict : Level.Set));
        list.Add(new("Left stick min", "0", $"Spartan handles it ({l.InnerDeadzone * 100:0.0}%)."));
        list.Add(new("Right stick max", "99", "Full deflection always reaches full turn speed."));
        list.Add(new("Left stick max", "75", "Reaches full sprint a little earlier."));
        list.Add(new("Aim response curve", hiltShapesRight ? "Linear" : "Dynamic",
            hiltShapesRight ? "Spartan is shaping your curve — Linear in game so the two curves don't stack." :
                              "Spartan is linear, so let the game's Dynamic curve give fine aim near centre."));
        if (p.AimSlowdown.Enabled && p.AimSlowdown.Scale < 0.999f)
            list.Add(new("ADS sensitivity multiplier", "1.00", $"Spartan already slows aiming to {p.AimSlowdown.Scale * 100:0}% — 1.00 in game so it isn't slowed twice."));
        else
            list.Add(new("ADS sensitivity multiplier", "0.90", "Spartan's aim slowdown is off, so let the game slow ADS a little."));
        list.Add(new("ADS transition timing", "Instant", "Sensitivity changes the moment you aim, matching Spartan's blend."));
        bool lb = p.AimOnBumpers || (app?.AimOnBumpers ?? false);
        list.Add(new("Trigger flip", lb ? "On" : "Off", lb ? "You aim with LB and fire with RB." : "You aim with LT and fire with RT."));
        list.Add(new("Left / right trigger deadzone", "0 / 0",
            p.RightTrigger.Instant || p.LeftTrigger.Instant ? "Spartan's instant triggers already fire at the click point." : "Spartan handles trigger deadzones."));
        bool gyroToStick = p.Gyro.Output is GyroOutput.RightStick or GyroOutput.LeftStick;
        list.Add(new("Motion sensor (gyro)", "Off", gyroToStick ? "Spartan mixes gyro into the right stick — the game must not add its own." : "Not used."));
        list.Add(new("Target / ADS aim assist", "On / On", "Default aim assist works best with a clean, linear-feeling stick."));
        list.Add(new("Aim assist type", "Default", "Precision and Focusing change how assist behaves; Default is the most consistent."));
        list.Add(new("Vibration", p.HapticShots.Enabled ? "Off" : "Your choice",
            p.HapticShots.Enabled ? "Spartan's shot haptics are on; game vibration on top is noisy." : "Turn it off if it shakes your aim."));
        list.Add(new("Trigger effect", "Off", "Adaptive-trigger resistance slows your trigger pulls."));
        list.Add(new("Display mode", "Fullscreen Borderless", "Lets Spartan's overlay and mini widget show over the game."));

        // Sanity checks on the Hilt side that show up as "feels off" in game.
        if (r.InnerDeadzone > 0.12f) list.Add(new("Spartan right-stick deadzone", $"{r.InnerDeadzone * 100:0}% — high", "Small aim corrections get lost. Run Auto-calibrate; it picks the lowest safe value.", Level.Check));
        if (r.Sensitivity < 0.9f) list.Add(new("Spartan right-stick sensitivity", $"{r.Sensitivity:0.00} — capped", "Below 1.00 your stick never reaches the game's full turn speed. Lower the in-game sensitivity instead.", Level.Check));
        if (r.RcFilterHz is > 0 and < 20 || r.AntiShake > 1.5f) list.Add(new("Spartan smoothing", "heavy", "Strong smoothing adds input delay. Keep anti-shake low and RC filter off or above 20 Hz.", Level.Check));
        if (r.RampTime > 0.25f) list.Add(new("Spartan ramp-up", $"{r.RampTime:0.00}s — slow", "Turning builds up slowly; fine for snipers, sluggish for close range.", Level.Check));
        return list;
    }

    public static string Checklist(Profile p, AppSettings? app = null) =>
        $"Warzone settings for Spartan profile \"{p.Name}\"\n" +
        string.Join("\n", For(p, app).Where(i => i.Level != Level.Check).Select(i => $"- {i.Setting}: {i.Value}"));
}
