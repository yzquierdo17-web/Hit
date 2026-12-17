using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using Hilt.Core.Model;

namespace Hilt.Core.Profiles;

/// <summary>Loads/saves profiles as JSON files and picks the right one for the game in front.</summary>
public sealed class ProfileStore
{
    public static readonly JsonSerializerOptions Json = new()
    {
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter() },
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };

    public string Folder { get; }
    public List<Profile> Profiles { get; } = new();

    public ProfileStore(string? folder = null)
    {
        Folder = folder ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Hilt", "profiles");
        Directory.CreateDirectory(Folder);
    }

    public void Load()
    {
        Profiles.Clear();
        foreach (var f in Directory.GetFiles(Folder, "*.json").OrderBy(f => f))
        {
            try { if (Deserialize(File.ReadAllText(f)) is { } p) Profiles.Add(p); }
            catch { /* skip corrupt file, keep going */ }
        }
        // Add built-in presets the user hasn't been offered yet (new ones arrive with updates).
        var offeredFile = Path.Combine(Folder, ".presets");
        var offered = File.Exists(offeredFile) ? File.ReadAllLines(offeredFile).ToHashSet() : new HashSet<string>(Profiles.Select(p => p.Name));
        foreach (var preset in Presets.All())
        {
            if (offered.Contains(preset.Name)) continue;
            offered.Add(preset.Name);
            if (Profiles.Any(p => p.Name == preset.Name)) continue;
            Profiles.Add(preset); Save(preset);
        }
        try { File.WriteAllLines(offeredFile, offered); } catch { }
        Profiles.Sort((a, b) => a.Name == "Default" ? -1 : b.Name == "Default" ? 1 : string.Compare(a.Name, b.Name, StringComparison.OrdinalIgnoreCase));
    }

    public void Save(Profile p) => File.WriteAllText(PathFor(p.Name), Serialize(p));

    /// <summary>Swap a profile object for a new version (undo / revert / import over).</summary>
    public Profile Replace(Profile old, Profile updated)
    {
        int i = Profiles.IndexOf(old);
        if (i < 0) { Profiles.Add(updated); }
        else
        {
            if (old.Name != updated.Name) { var f = PathFor(old.Name); if (File.Exists(f)) File.Delete(f); }
            Profiles[i] = updated;
        }
        Save(updated);
        return updated;
    }

    public void Delete(Profile p)
    {
        var f = PathFor(p.Name);
        if (File.Exists(f)) File.Delete(f);
        Profiles.Remove(p);
    }

    public Profile Duplicate(Profile p, string newName)
    {
        var copy = Deserialize(Serialize(p))!;
        copy.Name = newName; copy.Games.Clear();
        Profiles.Add(copy); Save(copy);
        return copy;
    }

    public string PathFor(string name)
    {
        var safe = string.Concat(name.Select(c => Path.GetInvalidFileNameChars().Contains(c) || c is '/' or '\\' ? '_' : c));
        return Path.Combine(Folder, safe + ".json");
    }

    public static string Serialize(Profile p) => JsonSerializer.Serialize(p, Json);
    public static Profile? Deserialize(string json) => JsonSerializer.Deserialize<Profile>(json, Json);

    /// <summary>Find the profile assigned to a process (supports * wildcards, case-insensitive).</summary>
    public Profile? ForProcess(string? exe)
    {
        if (string.IsNullOrWhiteSpace(exe)) return null;
        exe = exe.Split('\\', '/').Last();
        foreach (var p in Profiles)
            foreach (var g in p.Games)
                if (Matches(g, exe)) return p;
        return null;
    }

    public static bool Matches(string pattern, string exe)
    {
        pattern = pattern.Trim();
        if (pattern.Length == 0) return false;
        var rx = "^" + Regex.Escape(pattern).Replace("\\*", ".*").Replace("\\?", ".") + "$";
        return Regex.IsMatch(exe, rx, RegexOptions.IgnoreCase) ||
               (!pattern.Contains('.') && Regex.IsMatch(exe, rx.TrimEnd('$') + "\\.exe$", RegexOptions.IgnoreCase));
    }
}
