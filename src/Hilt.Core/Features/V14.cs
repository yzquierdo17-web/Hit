using System.Globalization;
using System.IO.Compression;
using System.Text;
using System.Text.Json;
using Hilt.Core.Engine;
using Hilt.Core.Model;
using Hilt.Core.Profiles;

namespace Hilt.Core.Features;

// =====================================================================================================
// Stick drift watch
// =====================================================================================================

/// <summary>
/// Learns where each stick rests over time (only while you're not touching it) and warns when the
/// resting position creeps towards the deadzone — before you can feel drift in game.
/// </summary>
public sealed class DriftWatch
{
    private Vec2 _restL, _restR; private int _nL, _nR;
    private double _stillSince = -1; private Vec2 _lastL, _lastR;
    public Vec2 RestLeft => _restL;
    public Vec2 RestRight => _restR;
    public bool HasData => _nL > 200 && _nR > 200;

    public void Add(in PadState raw, double now)
    {
        bool idle = raw.Buttons == Btn.None && raw.LeftTrigger < 0.05f && raw.RightTrigger < 0.05f &&
                    raw.LeftStick.Length < 0.15f && raw.RightStick.Length < 0.15f &&
                    Dist(raw.LeftStick, _lastL) < 0.01f && Dist(raw.RightStick, _lastR) < 0.01f;
        _lastL = raw.LeftStick; _lastR = raw.RightStick;
        if (!idle) { _stillSince = -1; return; }
        if (_stillSince < 0) _stillSince = now;
        if (now - _stillSince < 2.0) return; // only count settled, untouched sticks
        _restL = Ema(_restL, raw.LeftStick, ref _nL);
        _restR = Ema(_restR, raw.RightStick, ref _nR);
    }

    private static float Dist(Vec2 a, Vec2 b) => new Vec2(a.X - b.X, a.Y - b.Y).Length;
    private static Vec2 Ema(Vec2 avg, Vec2 v, ref int n)
    {
        n++;
        float k = n < 500 ? 1f / n : 0.002f;
        return new Vec2(avg.X + (v.X - avg.X) * k, avg.Y + (v.Y - avg.Y) * k);
    }

    /// <summary>Warnings when a stick's resting offset reaches 80% of its inner deadzone (after calibration is subtracted).</summary>
    public List<string> Check(Profile p)
    {
        var res = new List<string>();
        if (!HasData) return res;
        void One(string name, Vec2 rest, StickSettings s)
        {
            float off = new Vec2(rest.X - s.CenterOffset.X, rest.Y - s.CenterOffset.Y).Length;
            if (off >= Math.Max(0.008f, s.InnerDeadzone * 0.8f))
                res.Add($"{name} stick is resting {off:0.000} off centre (deadzone {s.InnerDeadzone:0.000}). Run Tester → Apply calibration, or raise the deadzone a little.");
        }
        One("Left", _restL, p.LeftStick); One("Right", _restR, p.RightStick);
        return res;
    }
}

// =====================================================================================================
// Match reports
// =====================================================================================================

public sealed class MatchReport
{
    public DateTime Started { get; set; }
    public double Minutes { get; set; }
    public string Game { get; set; } = "";
    public string Profile { get; set; } = "";
    public double AimPercent { get; set; }           // share of time aiming down sights
    public double TrackingPercent { get; set; }      // share of aiming time with right-stick tracking input
    public int AdsCount { get; set; }
    public int Shots { get; set; }                   // RT presses
    public double AvgAdsSeconds { get; set; }
    public double RightStickActivity { get; set; }   // average right-stick deflection while aiming
    public float SmallestMovement { get; set; }
    // Settings in use during the session (v2.0), so the coach can tell what changed between good and bad games.
    public float RightDeadzone { get; set; } = -1;
    public float RightSensitivity { get; set; } = -1;
    public string RightCurve { get; set; } = "";
    public float AdsScale { get; set; } = -1;
    public bool AdsCurve { get; set; }
    public string Summary => $"{Minutes:0} min · tracking {TrackingPercent:0}% · aiming {AimPercent:0}% · {AdsCount} ADS · {Shots} shots";
}

/// <summary>
/// Builds a report for each play session: starts when a game with a profile is in front,
/// ends after it's been gone for two minutes (or when you press "End session").
/// </summary>
public sealed class SessionTracker
{
    private bool _active; private double _start, _lastSeen, _lastT;
    private string _game = "", _profile = "";
    private double _frames, _aimFrames, _trackFrames, _aimTime, _rsSum;
    private int _ads, _shots; private bool _prevAim, _prevRt; private float _smallest = 1;
    private DateTime _startedAt;
    public bool Active => _active;
    public double ElapsedMinutes(double now) => _active ? (now - _start) / 60 : 0;
    public event Action<MatchReport>? Finished;
    public double GoneTimeout { get; set; } = 120;

    /// <summary>Call every frame. gameInFront = a game that has a Hilt profile is the foreground window.</summary>
    public void Add(double now, bool gameInFront, string? game, string profile, in PadState raw, in OutputPad output)
        => Add(now, gameInFront, game, profile, raw.LeftTrigger > 0.1f, raw.RightTrigger > 0.3f, output);

    public void Add(double now, bool gameInFront, string? game, string profile, bool aiming, bool firing, in OutputPad output)
    {
        if (gameInFront)
        {
            if (!_active) Begin(now, game ?? "", profile);
            _lastSeen = now;
            double dt = _lastT > 0 ? Math.Clamp(now - _lastT, 0, 0.1) : 0; _lastT = now;
            bool aim = aiming, rt = firing;
            _frames++;
            if (aim)
            {
                _aimFrames++; _aimTime += dt;
                float m = output.RightStick.Length; _rsSum += m;
                if (m > 0.0005f) { _trackFrames++; if (m < _smallest) _smallest = m; }
            }
            if (aim && !_prevAim) _ads++;
            if (rt && !_prevRt) _shots++;
            _prevAim = aim; _prevRt = rt;
        }
        else if (_active && now - _lastSeen > GoneTimeout) End();
    }

    private void Begin(double now, string game, string profile)
    {
        _active = true; _start = now; _lastSeen = now; _lastT = 0; _game = game; _profile = profile; _startedAt = DateTime.Now;
        _frames = _aimFrames = _trackFrames = _aimTime = _rsSum = 0; _ads = _shots = 0; _smallest = 1; _prevAim = _prevRt = false;
    }

    /// <summary>Close the current session now. Sessions under a minute are dropped.</summary>
    public MatchReport? End()
    {
        if (!_active) return null;
        _active = false;
        double minutes = (_lastSeen - _start) / 60;
        if (minutes < 1 || _frames < 100) return null;
        var r = new MatchReport
        {
            Started = _startedAt, Minutes = Math.Round(minutes, 1), Game = _game, Profile = _profile,
            AimPercent = Math.Round(100 * _aimFrames / _frames, 1),
            TrackingPercent = _aimFrames > 0 ? Math.Round(100 * _trackFrames / _aimFrames, 1) : 0,
            AdsCount = _ads, Shots = _shots,
            AvgAdsSeconds = _ads > 0 ? Math.Round(_aimTime / _ads, 2) : 0,
            RightStickActivity = _aimFrames > 0 ? Math.Round(_rsSum / _aimFrames, 3) : 0,
            SmallestMovement = _smallest,
        };
        Finished?.Invoke(r);
        return r;
    }
}

public static class ReportStore
{
    public static string FilePath => Path.Combine(Path.GetDirectoryName(AppSettings.FilePath)!, "match-reports.jsonl");

    public static void Append(MatchReport r, string? path = null)
    {
        path ??= FilePath;
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.AppendAllText(path, JsonSerializer.Serialize(r) + "\n");
    }

    public static List<MatchReport> Load(string? path = null)
    {
        path ??= FilePath;
        var list = new List<MatchReport>();
        if (!File.Exists(path)) return list;
        foreach (var line in File.ReadLines(path))
        {
            try { if (line.Trim().Length > 0 && JsonSerializer.Deserialize<MatchReport>(line) is { } r) list.Add(r); } catch { }
        }
        return list;
    }

    /// <summary>Plain-language coaching from the last few reports.</summary>
    public static List<string> Coach(IReadOnlyList<MatchReport> reports)
    {
        var tips = new List<string>();
        if (reports.Count == 0) return tips;
        var recent = reports.TakeLast(5).ToList();
        double track = recent.Average(r => r.TrackingPercent);
        if (track < 55) tips.Add($"Tracking while aiming is {track:0}%. Keep making small right-stick corrections on targets — rotational aim assist needs it.");
        else if (track >= 75) tips.Add($"Tracking while aiming is {track:0}% — aim assist is getting what it needs.");
        if (recent.Average(r => r.AvgAdsSeconds) < 0.35) tips.Add("Your ADS bursts are very short. Hold ADS through the fight so aim assist can settle on the target.");
        if (reports.Count >= 6)
        {
            double before = reports.SkipLast(3).TakeLast(5).Average(r => r.TrackingPercent), now = reports.TakeLast(3).Average(r => r.TrackingPercent);
            if (now - before >= 5) tips.Add($"Tracking is up {now - before:0} points on your last 3 sessions. Nice.");
            else if (before - now >= 5) tips.Add($"Tracking is down {before - now:0} points lately — did a sensitivity or profile change make aim feel slower?");
        }
        return tips;
    }
}

// =====================================================================================================
// Audio (Equalizer APO)
// =====================================================================================================

public sealed class EqBand
{
    public string Type { get; set; } = "PK";   // PK peak, LSC low shelf, HSC high shelf, HP high-pass, LP low-pass
    public double Freq { get; set; }
    public double Gain { get; set; }
    public double Q { get; set; } = 1.0;
}

public sealed class EqPreset
{
    public string Name { get; set; } = "";
    public string Description { get; set; } = "";
    public List<EqBand> Bands { get; set; } = new();
    /// <summary>Extra footstep boost added on top (dB), from the Audio tab slider.</summary>
    public double FootstepBoost { get; set; }
    public double BassCut { get; set; }

    /// <summary>Equalizer APO config text. Preamp is set so the loudest boost can't clip.</summary>
    public string ToApoConfig()
    {
        var all = new List<EqBand>(Bands);
        if (FootstepBoost != 0) all.Add(new EqBand { Type = "PK", Freq = 3200, Gain = FootstepBoost, Q = 1.1 });
        if (BassCut != 0) all.Add(new EqBand { Type = "LSC", Freq = 180, Gain = -Math.Abs(BassCut), Q = 0.7 });
        double maxBoost = all.Where(b => b.Type is "PK" or "LSC" or "HSC").Select(b => b.Gain).DefaultIfEmpty(0).Max();
        var sb = new StringBuilder();
        sb.AppendLine($"# Hilt audio preset: {Name}");
        sb.AppendLine(string.Create(CultureInfo.InvariantCulture, $"Preamp: {-Math.Max(0, maxBoost) - 0.5:0.0} dB"));
        int i = 1;
        foreach (var b in all)
        {
            var f = b.Freq.ToString("0", CultureInfo.InvariantCulture);
            var g = b.Gain.ToString("0.0", CultureInfo.InvariantCulture);
            var q = b.Q.ToString("0.00", CultureInfo.InvariantCulture);
            sb.AppendLine(b.Type switch
            {
                "HP" or "LP" => $"Filter {i}: ON {b.Type} Fc {f} Hz",
                "LSC" or "HSC" => $"Filter {i}: ON {b.Type} Fc {f} Hz Gain {g} dB",
                _ => $"Filter {i}: ON PK Fc {f} Hz Gain {g} dB Q {q}",
            });
            i++;
        }
        return sb.ToString();
    }
}

public static class AudioPresets
{
    public static List<EqPreset> All() => new()
    {
        new EqPreset { Name = "Off (flat)", Description = "No EQ." },
        new EqPreset
        {
            Name = "Warzone footsteps", Description = "Cuts explosion and vehicle rumble, lifts footsteps and reload clicks, keeps direction cues sharp.",
            Bands =
            {
                new() { Type = "HP", Freq = 45 },
                new() { Type = "LSC", Freq = 160, Gain = -6, Q = 0.7 },
                new() { Type = "PK", Freq = 320, Gain = -2.5, Q = 1.0 },
                new() { Type = "PK", Freq = 1800, Gain = 2.0, Q = 1.2 },
                new() { Type = "PK", Freq = 3300, Gain = 5.0, Q = 1.0 },
                new() { Type = "PK", Freq = 5200, Gain = 3.0, Q = 1.4 },
                new() { Type = "HSC", Freq = 9000, Gain = -1.5, Q = 0.7 },
            },
        },
        new EqPreset
        {
            Name = "Delta Force footsteps", Description = "Similar to Warzone, with more low-mid cut for Delta Force's heavy ambience.",
            Bands =
            {
                new() { Type = "HP", Freq = 50 },
                new() { Type = "LSC", Freq = 200, Gain = -7, Q = 0.7 },
                new() { Type = "PK", Freq = 450, Gain = -2, Q = 1.0 },
                new() { Type = "PK", Freq = 2500, Gain = 3.5, Q = 1.1 },
                new() { Type = "PK", Freq = 4000, Gain = 4.5, Q = 1.2 },
            },
        },
        new EqPreset
        {
            Name = "Salnotes Zero (IEM) + footsteps", Description = "Tames the 7Hz Salnotes Zero's upper treble a touch and adds a gentler footstep lift.",
            Bands =
            {
                new() { Type = "LSC", Freq = 150, Gain = -4, Q = 0.7 },
                new() { Type = "PK", Freq = 3000, Gain = 3.0, Q = 1.0 },
                new() { Type = "PK", Freq = 7000, Gain = -2.0, Q = 2.0 },
            },
        },
        new EqPreset
        {
            Name = "Music / movies", Description = "Mild V-shape for everything outside games.",
            Bands = { new() { Type = "LSC", Freq = 110, Gain = 3, Q = 0.7 }, new() { Type = "HSC", Freq = 8000, Gain = 2, Q = 0.7 } },
        },
    };
}

// =====================================================================================================
// Updates, backups
// =====================================================================================================

public static class Versions
{
    /// <summary>"v1.4.0" / "1.4" / "1.4.0.0" → comparable Version.</summary>
    public static Version Parse(string s)
    {
        s = s.Trim().TrimStart('v', 'V');
        var core = new string(s.TakeWhile(c => char.IsDigit(c) || c == '.').ToArray()).Trim('.');
        var parts = core.Split('.', StringSplitOptions.RemoveEmptyEntries).Select(p => int.TryParse(p, out var n) ? n : 0).ToList();
        while (parts.Count < 3) parts.Add(0);
        return new Version(parts[0], parts[1], parts[2]);
    }

    public static bool IsNewer(string latestTag, Version current) => Parse(latestTag) > new Version(current.Major, current.Minor, Math.Max(0, current.Build));

    public sealed record Release(string Tag, string Notes, string? ZipUrl, string? InstallerUrl, string PageUrl);

    /// <summary>Reads GitHub's /releases/latest JSON.</summary>
    public static Release ParseRelease(string json)
    {
        using var d = JsonDocument.Parse(json);
        var r = d.RootElement;
        string? zip = null, setup = null;
        foreach (var a in r.GetProperty("assets").EnumerateArray())
        {
            var name = a.GetProperty("name").GetString() ?? "";
            var url = a.GetProperty("browser_download_url").GetString();
            if (name.EndsWith(".zip", StringComparison.OrdinalIgnoreCase) && name.Contains("win", StringComparison.OrdinalIgnoreCase)) zip = url;
            if (name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) && name.Contains("setup", StringComparison.OrdinalIgnoreCase)) setup = url;
        }
        return new Release(r.GetProperty("tag_name").GetString() ?? "", r.TryGetProperty("body", out var b) ? b.GetString() ?? "" : "",
            zip, setup, r.TryGetProperty("html_url", out var h) ? h.GetString() ?? "" : "");
    }
}

public static class Backups
{
    /// <summary>Zips every profile plus settings into folder\Hilt-backup-yyyyMMdd-HHmmss.zip, keeping the newest `keep`.</summary>
    public static string Create(string profilesFolder, string settingsFile, string folder, int keep = 20)
    {
        Directory.CreateDirectory(folder);
        var file = Path.Combine(folder, $"Hilt-backup-{DateTime.Now:yyyyMMdd-HHmmss}.zip");
        using (var zip = ZipFile.Open(file, ZipArchiveMode.Create))
        {
            foreach (var f in Directory.GetFiles(profilesFolder, "*.json")) zip.CreateEntryFromFile(f, "profiles/" + Path.GetFileName(f));
            if (File.Exists(settingsFile)) zip.CreateEntryFromFile(settingsFile, "settings.json");
        }
        foreach (var old in Directory.GetFiles(folder, "Hilt-backup-*.zip").OrderByDescending(f => f).Skip(keep)) { try { File.Delete(old); } catch { } }
        return file;
    }

    /// <summary>Restores profiles from a backup zip (existing profiles with the same name are overwritten). Returns count.</summary>
    public static int Restore(string zipFile, string profilesFolder)
    {
        int n = 0;
        using var zip = ZipFile.OpenRead(zipFile);
        foreach (var e in zip.Entries.Where(e => e.FullName.StartsWith("profiles/") && e.Name.EndsWith(".json")))
        {
            using var s = e.Open(); using var r = new StreamReader(s);
            var json = r.ReadToEnd();
            if (ProfileStore.Deserialize(json) is null) continue; // skip anything that isn't a profile
            File.WriteAllText(Path.Combine(profilesFolder, Path.GetFileName(e.Name)), json);
            n++;
        }
        return n;
    }

    /// <summary>One JSON object holding every profile, for the GitHub Gist backup.</summary>
    public static string Bundle(IEnumerable<Profile> profiles) =>
        JsonSerializer.Serialize(profiles.ToDictionary(p => p.Name, p => JsonDocument.Parse(ProfileStore.Serialize(p)).RootElement), new JsonSerializerOptions { WriteIndented = true });
}
