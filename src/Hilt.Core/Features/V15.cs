using Hilt.Core.Model;

namespace Hilt.Core.Features;

/// <summary>Decides when to fire a short rumble pulse for each shot (first pull, then at RepeatHz while held).</summary>
public sealed class HapticShots
{
    private bool _wasDown; private double _nextAt;

    /// <summary>Returns true when a pulse should start now.</summary>
    public bool Step(HapticShotSettings s, float rightTriggerOut, double now) => Step(s, rightTriggerOut >= 0.5f, now);

    public bool Step(HapticShotSettings s, bool down, double now)
    {
        bool pulse = false;
        if (s.Enabled && down)
        {
            if (!_wasDown) { pulse = true; _nextAt = s.RepeatHz > 0 ? now + 1.0 / s.RepeatHz : double.MaxValue; }
            else if (now >= _nextAt) { pulse = true; _nextAt += 1.0 / Math.Max(0.5, s.RepeatHz); if (_nextAt < now) _nextAt = now + 1.0 / Math.Max(0.5, s.RepeatHz); }
        }
        _wasDown = down;
        return pulse;
    }
}

/// <summary>One entry in the community profile gallery (docs/profiles.json in the repo).</summary>
public sealed class CommunityProfile
{
    public string Name { get; set; } = "";
    public string Author { get; set; } = "";
    public string Game { get; set; } = "";
    public string Description { get; set; } = "";
    public string Code { get; set; } = "";
}

public static class Community
{
    public const string FeedUrl = "https://raw.githubusercontent.com/yzquierdo17-web/Hit/main/docs/profiles.json";

    public static List<CommunityProfile> Parse(string json)
    {
        var list = System.Text.Json.JsonSerializer.Deserialize<List<CommunityProfile>>(json, new System.Text.Json.JsonSerializerOptions { PropertyNameCaseInsensitive = true }) ?? new();
        // Only keep entries whose code actually decodes to a profile.
        return list.Where(p => { try { Profiles.ShareCode.Decode(p.Code); return true; } catch { return false; } }).ToList();
    }
}
