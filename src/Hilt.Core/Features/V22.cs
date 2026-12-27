using Hilt.Core.Model;

namespace Hilt.Core.Features;

// =====================================================================================================================
// Controller identity: one key per kind of controller, so each gets its own profile (and therefore calibration).
// =====================================================================================================================

public static class ControllerKey
{
    public static string For(DeviceInfo? d)
    {
        if (d == null) return "";
        if (d.Path.StartsWith("xinput:")) return "xinput";
        return $"{d.Vendor:X4}:{d.Product:X4}";
    }

    /// <summary>Friendly kind used to suggest a profile and name copies.</summary>
    public static string Kind(DeviceInfo? d) => d == null ? "" : d.Mode switch
    {
        SaberMode.DualSense when d.Vendor == 0x054C => "DualSense",
        SaberMode.DS4 when d.Vendor == 0x054C => "DualShock 4",
        _ when d.LooksLikeSaber => "Saber Plus",
        SaberMode.Switch => d.Vendor == 0x057E ? "Switch Pro" : "Saber Plus (Switch mode)",
        SaberMode.XInput => "X-input controller",
        _ => d.Name,
    };

    /// <summary>Best existing profile to start from for a controller kind.</summary>
    public static string SuggestProfile(DeviceInfo? d, IEnumerable<string> profiles)
    {
        var names = profiles.ToList();
        string? Has(params string[] c) => c.FirstOrDefault(x => names.Contains(x));
        return Kind(d) switch
        {
            "DualSense" or "DualShock 4" => Has(Sticky.Name2, Sticky.Name, "DualSense", "CoD + Gyro (aim-assist friendly)", "Competitive — Max aim assist"),
            "Saber Plus" or "Saber Plus (Switch mode)" or "X-input controller" => Has(Sticky.Name, "Competitive — Max aim assist", "Warzone (Saber Plus)"),
            _ => null,
        } ?? names.FirstOrDefault() ?? "Default";
    }
}

// =====================================================================================================================
// Touchpad gestures: swipes become short presses of virtual buttons; a click reports which half was pressed.
// =====================================================================================================================

public sealed class TouchGestures
{
    public float MinDistance { get; set; } = 0.22f;   // share of the touchpad width/height
    public double MaxSeconds { get; set; } = 0.6;
    public double PulseSeconds { get; set; } = 0.08;
    private bool _down; private float _x0, _y0, _x, _y; private double _t0;
    private Btn _pulse; private double _pulseUntil;

    /// <summary>x,y in 0..1 (top-left origin, as SDL reports). Returns the gesture buttons for this frame.</summary>
    public Btn Feed(bool fingerDown, float x, float y, bool click, double now)
    {
        if (fingerDown && !_down) { _down = true; _x0 = _x = x; _y0 = _y = y; _t0 = now; }
        else if (fingerDown) { _x = x; _y = y; }
        else if (_down)
        {
            _down = false;
            float dx = _x - _x0, dy = _y - _y0;
            // A click is a press, not a swipe — ignore movement that ended in a click.
            if (now - _t0 <= MaxSeconds && Math.Max(Math.Abs(dx), Math.Abs(dy)) >= MinDistance)
            {
                _pulse = Math.Abs(dx) >= Math.Abs(dy) ? (dx > 0 ? Btn.SwipeRight : Btn.SwipeLeft) : (dy > 0 ? Btn.SwipeDown : Btn.SwipeUp);
                _pulseUntil = now + PulseSeconds;
            }
        }
        Btn o = now < _pulseUntil ? _pulse : Btn.None;
        if (click) o |= (_down ? _x : x) < 0.5f ? Btn.TouchLeft : Btn.TouchRight;
        return o;
    }
}

// =====================================================================================================================
// Controller health: drift, worn (double-firing) buttons, trigger range and stick reach, tracked over time.
// =====================================================================================================================

public sealed class HealthRecord
{
    public string Key { get; set; } = "";
    public string Name { get; set; } = "";
    public DateTime Day { get; set; }
    public double Minutes { get; set; }
    public Dictionary<string, int> Presses { get; set; } = new();
    public Dictionary<string, int> Chatter { get; set; } = new();
    public float LeftTriggerMax { get; set; }
    public float RightTriggerMax { get; set; }
    public float[] LeftReach { get; set; } = new float[8];
    public float[] RightReach { get; set; } = new float[8];
    public float LeftRestX { get; set; }
    public float LeftRestY { get; set; }
    public float RightRestX { get; set; }
    public float RightRestY { get; set; }
    public int RestSamples { get; set; }
}

/// <summary>Watches raw input while you play. Cheap enough for the 1000 Hz engine thread.</summary>
public sealed class HealthMonitor
{
    /// <summary>A re-press faster than this after a release is a switch bouncing, not your thumb.</summary>
    public const double ChatterSeconds = 0.025;
    private readonly Dictionary<Btn, double> _released = new();
    private Btn _prev;
    private double _lastT = -1, _restSince = -1;
    private double _sumLX, _sumLY, _sumRX, _sumRY;
    public HealthRecord Current { get; private set; } = new();

    public void Start(string key, string name, DateTime day)
    {
        Current = new HealthRecord { Key = key, Name = name, Day = day.Date };
        _released.Clear(); _prev = Btn.None; _lastT = -1; _restSince = -1; _sumLX = _sumLY = _sumRX = _sumRY = 0;
    }

    public void Feed(in PadState raw, double now)
    {
        var r = Current;
        if (_lastT >= 0) r.Minutes += Math.Clamp(now - _lastT, 0, 0.1) / 60.0;
        _lastT = now;
        var b = raw.Buttons & ~(Btn.LTDigital | Btn.RTDigital | Btn.GyroUp | Btn.GyroDown | Btn.GyroLeft | Btn.GyroRight |
                                Btn.SwipeLeft | Btn.SwipeRight | Btn.SwipeUp | Btn.SwipeDown | Btn.TouchLeft | Btn.TouchRight);
        var changed = b ^ _prev;
        if (changed != Btn.None)
            foreach (var bit in Buttons.Physical)
            {
                if ((changed & bit) == 0) continue;
                string n = bit.ToString();
                if ((b & bit) != 0)
                {
                    r.Presses[n] = r.Presses.GetValueOrDefault(n) + 1;
                    if (_released.TryGetValue(bit, out var t) && now - t < ChatterSeconds) r.Chatter[n] = r.Chatter.GetValueOrDefault(n) + 1;
                }
                else _released[bit] = now;
            }
        _prev = b;
        r.LeftTriggerMax = Math.Max(r.LeftTriggerMax, raw.LeftTrigger);
        r.RightTriggerMax = Math.Max(r.RightTriggerMax, raw.RightTrigger);
        Reach(r.LeftReach, raw.LeftStick); Reach(r.RightReach, raw.RightStick);
        // Resting position: both sticks near centre, nothing pressed, for half a second.
        bool rest = raw.LeftStick.Length < 0.2f && raw.RightStick.Length < 0.2f && b == Btn.None;
        if (!rest) _restSince = -1;
        else
        {
            if (_restSince < 0) _restSince = now;
            if (now - _restSince > 0.5)
            {
                _sumLX += raw.LeftStick.X; _sumLY += raw.LeftStick.Y; _sumRX += raw.RightStick.X; _sumRY += raw.RightStick.Y;
                r.RestSamples++;
                r.LeftRestX = (float)(_sumLX / r.RestSamples); r.LeftRestY = (float)(_sumLY / r.RestSamples);
                r.RightRestX = (float)(_sumRX / r.RestSamples); r.RightRestY = (float)(_sumRY / r.RestSamples);
            }
        }
    }

    private static void Reach(float[] sectors, Vec2 v)
    {
        float m = v.Length; if (m < 0.5f) return;
        int i = (int)((MathF.Atan2(v.Y, v.X) + MathF.PI) / (2 * MathF.PI) * 8) % 8;
        sectors[i] = Math.Max(sectors[i], Math.Min(m, 1.2f));
    }
}

public static class HealthStore
{
    public static string FilePath => Path.Combine(Path.GetDirectoryName(AppSettings.FilePath)!, "controller-health.jsonl");
    private static readonly System.Text.Json.JsonSerializerOptions J = new() { WriteIndented = false };

    public static List<HealthRecord> Load(string? path = null)
    {
        path ??= FilePath;
        if (!File.Exists(path)) return new();
        var o = new List<HealthRecord>();
        foreach (var line in File.ReadAllLines(path))
            try { if (System.Text.Json.JsonSerializer.Deserialize<HealthRecord>(line, J) is { } r) o.Add(r); } catch { }
        return o;
    }

    /// <summary>Merges a session into that controller's record for the day (one line per controller per day).</summary>
    public static void Save(HealthRecord s, string? path = null)
    {
        if (s.Minutes < 0.2 || string.IsNullOrEmpty(s.Key)) return;
        path ??= FilePath;
        var all = Load(path);
        var day = all.FirstOrDefault(r => r.Key == s.Key && r.Day == s.Day);
        if (day == null) all.Add(s);
        else
        {
            double w0 = day.RestSamples, w1 = s.RestSamples, w = Math.Max(1, w0 + w1);
            day.LeftRestX = (float)((day.LeftRestX * w0 + s.LeftRestX * w1) / w); day.LeftRestY = (float)((day.LeftRestY * w0 + s.LeftRestY * w1) / w);
            day.RightRestX = (float)((day.RightRestX * w0 + s.RightRestX * w1) / w); day.RightRestY = (float)((day.RightRestY * w0 + s.RightRestY * w1) / w);
            day.RestSamples += s.RestSamples; day.Minutes += s.Minutes; day.Name = s.Name;
            foreach (var kv in s.Presses) day.Presses[kv.Key] = day.Presses.GetValueOrDefault(kv.Key) + kv.Value;
            foreach (var kv in s.Chatter) day.Chatter[kv.Key] = day.Chatter.GetValueOrDefault(kv.Key) + kv.Value;
            day.LeftTriggerMax = Math.Max(day.LeftTriggerMax, s.LeftTriggerMax); day.RightTriggerMax = Math.Max(day.RightTriggerMax, s.RightTriggerMax);
            for (int i = 0; i < 8; i++) { day.LeftReach[i] = Math.Max(day.LeftReach[i], s.LeftReach[i]); day.RightReach[i] = Math.Max(day.RightReach[i], s.RightReach[i]); }
        }
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllLines(path, all.OrderBy(r => r.Day).TakeLast(400).Select(r => System.Text.Json.JsonSerializer.Serialize(r, J)));
    }
}

public static class HealthReport
{
    public enum Level { Good, Watch, Bad }
    public sealed record Finding(Level Level, string Part, string Text);

    public static List<Finding> For(IReadOnlyList<HealthRecord> days)
    {
        var o = new List<Finding>();
        var used = days.Where(d => d.Minutes >= 1).OrderBy(d => d.Day).ToList();
        if (used.Count == 0) { o.Add(new(Level.Good, "Data", "Play for a few minutes and the health report fills in.")); return o; }
        var recent = used.TakeLast(7).ToList();

        // Drift: resting offset now vs the earliest days.
        foreach (var (side, x, y) in new[] { ("Left stick", (Func<HealthRecord, float>)(d => d.LeftRestX), (Func<HealthRecord, float>)(d => d.LeftRestY)),
                                             ("Right stick", d => d.RightRestX, d => d.RightRestY) })
        {
            var withRest = used.Where(d => d.RestSamples > 200).ToList();
            if (withRest.Count == 0) continue;
            var now = withRest.Last(); float off = MathF.Sqrt(x(now) * x(now) + y(now) * y(now));
            var first = withRest.First(); float off0 = MathF.Sqrt(x(first) * x(first) + y(first) * y(first));
            if (off > 0.08f) o.Add(new(Level.Bad, side, $"Rests {off * 100:0.0}% off-centre — that's drift. Re-run Auto-calibrate; if it keeps growing, the stick module needs replacing."));
            else if (off > 0.04f || (withRest.Count >= 3 && off - off0 > 0.025f)) o.Add(new(Level.Watch, side, $"Rest offset {off * 100:0.0}%{(withRest.Count >= 3 ? $" (was {off0 * 100:0.0}%)" : "")} — slowly drifting. Calibration covers it for now."));
            else o.Add(new(Level.Good, side, $"Centred ({off * 100:0.0}% at rest)."));
        }

        // Stick reach: only judged on sticks you really push to the edge.
        foreach (var (side, reach) in new[] { ("Left stick", recent.Select(d => d.LeftReach)), ("Right stick", recent.Select(d => d.RightReach)) })
        {
            var best = new float[8];
            foreach (var arr in reach) for (int i = 0; i < 8; i++) best[i] = Math.Max(best[i], arr[i]);
            int pushed = best.Count(v => v > 0.5f);
            if (pushed < 6) continue;
            float worst = best.Where(v => v > 0.5f).Min();
            if (worst < 0.9f) o.Add(new(Level.Watch, side + " reach", $"Only reaches {worst * 100:0}% in some directions — Auto-calibrate boosts the range."));
        }

        // Triggers: only if used.
        foreach (var (name, max) in new[] { ("Left trigger", recent.Max(d => d.LeftTriggerMax)), ("Right trigger", recent.Max(d => d.RightTriggerMax)) })
            if (max > 0.3f && max < 0.95f) o.Add(new(Level.Watch, name, $"Never goes past {max * 100:0}% — worn or blocked. Lower its click point so it still fully registers."));

        // Buttons that double-fire.
        var presses = new Dictionary<string, int>(); var chatter = new Dictionary<string, int>();
        foreach (var d in recent) { foreach (var kv in d.Presses) presses[kv.Key] = presses.GetValueOrDefault(kv.Key) + kv.Value; foreach (var kv in d.Chatter) chatter[kv.Key] = chatter.GetValueOrDefault(kv.Key) + kv.Value; }
        foreach (var kv in chatter.OrderByDescending(k => k.Value))
        {
            int p = Math.Max(1, presses.GetValueOrDefault(kv.Key));
            double rate = kv.Value / (double)p;
            string label = Enum.TryParse<Btn>(kv.Key, out var bt) ? Buttons.Label(bt) : kv.Key;
            if (kv.Value >= 5 && rate > 0.03) o.Add(new(Level.Bad, label, $"Double-fires ({kv.Value} of {p} presses) — the switch is wearing out. Clean or replace it."));
            else if (kv.Value >= 3 && rate > 0.01) o.Add(new(Level.Watch, label, $"Occasionally double-fires ({kv.Value} of {p} presses)."));
        }
        if (!o.Any(f => f.Level != Level.Good && !f.Part.Contains("stick"))) o.Add(new(Level.Good, "Buttons & triggers", "No double-firing or short trigger travel."));
        return o;
    }
}
