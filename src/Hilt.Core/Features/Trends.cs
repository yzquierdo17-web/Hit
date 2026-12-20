namespace Hilt.Core.Features;

/// <summary>Turns match reports into "am I getting better?" numbers: week-on-week, per profile, moving average.</summary>
public static class Trends
{
    public enum Metric { Tracking, AimTime, AdsSpeed, ShotsPerMinute }

    public static string Name(Metric m) => m switch
    {
        Metric.Tracking => "Tracking while aiming",
        Metric.AimTime => "Time spent aiming",
        Metric.AdsSpeed => "Average ADS length",
        Metric.ShotsPerMinute => "Shots per minute",
        _ => m.ToString(),
    };

    public static string Unit(Metric m) => m switch { Metric.AdsSpeed => "s", Metric.ShotsPerMinute => "/min", _ => "%" };
    /// <summary>Whether a higher number is better (ADS length isn't "better" either way, so it's neutral).</summary>
    public static int Better(Metric m) => m switch { Metric.Tracking => 1, _ => 0 };

    public static double Value(MatchReport r, Metric m) => m switch
    {
        Metric.Tracking => r.TrackingPercent,
        Metric.AimTime => r.AimPercent,
        Metric.AdsSpeed => r.AvgAdsSeconds,
        Metric.ShotsPerMinute => r.Minutes > 0 ? r.Shots / r.Minutes : 0,
        _ => 0,
    };

    public sealed record Week(double? ThisWeek, double? LastWeek, int SessionsThis, int SessionsLast)
    {
        public double? Change => ThisWeek is double a && LastWeek is double b ? a - b : null;
    }

    public sealed record ProfileStat(string Profile, int Sessions, double Minutes, double Average, double Best);

    /// <summary>Minute-weighted average so a 2-minute warm-up doesn't count as much as a 25-minute match.</summary>
    public static double? Weighted(IEnumerable<MatchReport> rs, Metric m)
    {
        double sum = 0, w = 0;
        foreach (var r in rs) { double wt = Math.Max(0.5, r.Minutes); sum += Value(r, m) * wt; w += wt; }
        return w > 0 ? sum / w : null;
    }

    public static Week WeekOnWeek(IReadOnlyList<MatchReport> rs, Metric m, DateTime now)
    {
        var a = rs.Where(r => r.Started > now.AddDays(-7) && r.Started <= now).ToList();
        var b = rs.Where(r => r.Started > now.AddDays(-14) && r.Started <= now.AddDays(-7)).ToList();
        return new Week(Weighted(a, m), Weighted(b, m), a.Count, b.Count);
    }

    public static List<ProfileStat> ByProfile(IReadOnlyList<MatchReport> rs, Metric m) =>
        rs.GroupBy(r => string.IsNullOrWhiteSpace(r.Profile) ? "(unknown)" : r.Profile)
          .Select(g => new ProfileStat(g.Key, g.Count(), g.Sum(r => r.Minutes), Weighted(g, m) ?? 0, g.Max(r => Value(r, m))))
          .OrderByDescending(p => p.Sessions >= 3).ThenByDescending(p => p.Average).ToList();

    /// <summary>Trailing moving average over the last <paramref name="window"/> sessions (shorter at the start).</summary>
    public static List<double> MovingAverage(IReadOnlyList<double> v, int window = 5)
    {
        var o = new List<double>(v.Count); double s = 0;
        for (int i = 0; i < v.Count; i++)
        {
            s += v[i]; if (i >= window) s -= v[i - window];
            o.Add(s / Math.Min(i + 1, window));
        }
        return o;
    }

    /// <summary>One plain-English line for the top of the Reports page.</summary>
    public static string Headline(IReadOnlyList<MatchReport> rs, Metric m, DateTime now)
    {
        if (rs.Count == 0) return "Play a few matches and your progress shows up here.";
        var w = WeekOnWeek(rs, m, now); string u = Unit(m), f = u == "s" ? "0.00" : "0";
        if (w.ThisWeek is not double t) return $"No sessions in the last 7 days. All-time average: {(Weighted(rs, m) ?? 0).ToString(f)}{u}.";
        if (w.Change is not double c) return $"This week: {t.ToString(f)}{u} over {w.SessionsThis} session(s). Next week you'll see the change.";
        string dir = Math.Abs(c) < (u == "s" ? 0.02 : 1) ? "about the same as" : c > 0 ? "up from" : "down from";
        string good = Better(m) == 0 || Math.Abs(c) < 1 ? "" : (c > 0) == (Better(m) > 0) ? " — nice, keep these settings." : " — try your previous settings (Profiles → History).";
        return $"This week {t.ToString(f)}{u}, {dir} {w.LastWeek!.Value.ToString(f)}{u} last week{good}";
    }
}
