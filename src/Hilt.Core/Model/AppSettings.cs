using System.Text.Json;
using Hilt.Core.Profiles;

namespace Hilt.Core.Model;

/// <summary>App-wide settings (not per game).</summary>
public sealed class AppSettings
{
    /// <summary>
    /// XInput has no back/extra buttons, so in the Leadjoy app you set each extra button to an unused key
    /// (F13–F18 by default). Hilt catches those keys, hides them from Windows, and treats them as real buttons.
    /// </summary>
    public Dictionary<Btn, ushort> PaddleKeys { get; set; } = new()
    {
        [Btn.P1] = 0x7C, // F13
        [Btn.P2] = 0x7D, // F14
        [Btn.M1] = 0x7E, // F15
        [Btn.M2] = 0x7F, // F16
        [Btn.P3] = 0x80, // F17
        [Btn.P4] = 0x81, // F18
        [Btn.C] = 0x82,  // F19
    };
    public bool PaddleKeyCapture { get; set; } = true;
    public string? PreferredDevicePath { get; set; }
    public bool AutoSwitchProfiles { get; set; } = true;
    /// <summary>
    /// Profile you made active yourself. While set, it stays active whatever window is in front (no switching by game)
    /// until you pick another profile or choose "Switch by game". Empty = switch automatically by game.
    /// </summary>
    public string PinnedProfile { get; set; } = "";
    /// <summary>Controller (VID:PID or "xinput") → profile it uses. Set when you make a profile active with that controller connected.</summary>
    public Dictionary<string, string> ControllerProfiles { get; set; } = new();
    /// <summary>Controllers that have been through (or skipped) the setup wizard.</summary>
    public List<string> KnownControllers { get; set; } = new();
    /// <summary>Switch to a controller as soon as it's plugged in or paired.</summary>
    public bool FollowNewController { get; set; } = true;
    public bool HealthTracking { get; set; } = true;
    /// <summary>Your Anthropic API key, encrypted with Windows DPAPI (only this Windows account can read it).</summary>
    public string AnthropicKeyProtected { get; set; } = "";
    public string ClaudeModel { get; set; } = "claude-sonnet-5-5";
    /// <summary>After each match, suggest one change based on the stats.</summary>
    public bool AiAfterMatch { get; set; } = true;
    /// <summary>Which AI answers free-text questions: "builtin", "local" (Ollama, free) or "claude" (API key).</summary>
    public string AiMode { get; set; } = "local";
    public string OllamaUrl { get; set; } = "http://localhost:11434";
    /// <summary>Free local model; this one reads text and screenshots (≈3.2 GB download).</summary>
/// <summary>Spartan Sticky learns a small step from every match.</summary>
    /// <summary>Mouse &amp; keyboard setup (Mouse page).</summary>
    public int MouseDpi { get; set; } = 800;
    public double MouseGameSens { get; set; } = 5.0;
    public int MouseModel { get; set; }
    public int MouseStyle { get; set; } = 1;
    /// <summary>Small in-game HUD: active weapon tune + live "thumb moving" meter.</summary>
    public bool StickyHud { get; set; }
    /// <summary>0 top-left, 1 top-right, 2 bottom-left, 3 bottom-right.</summary>
    public int StickyHudCorner { get; set; } = 2;
    /// <summary>Short buzzes (1/2/3) when the weapon tune changes.</summary>
    public bool TuneBuzz { get; set; } = true;
    public bool StickyAutoLearn { get; set; } = true;
    /// <summary>Share code of Sticky before the last auto-learn step (for Undo).</summary>
    public string StickyUndo { get; set; } = "";
        public string OllamaModel { get; set; } = "qwen2.5vl:3b";
    /// <summary>Battle.net launch code for Warzone (Call of Duty HQ). Battle.net.exe --exec="launch CODE".</summary>
    public string LaunchCode { get; set; } = "AUKS";
    /// <summary>Full path to Battle.net.exe, if it isn't in the usual place.</summary>
    public string BattleNetPath { get; set; } = "";
    public bool VoiceEnabled { get; set; }
    public bool VoiceSpeakReplies { get; set; } = true;
    public string LastProfile { get; set; } = "Default";
    public bool StartMinimized { get; set; }
    public bool StartWithWindows { get; set; }
    public bool ShowOverlayOnSwitch { get; set; } = true;
    public bool LowBatteryWarning { get; set; } = true;
    public bool HighPrecisionTimer { get; set; } = true;
    /// <summary>Engine tick in Hz when the input source can't push events (polling fallback).</summary>
    public int TickHz { get; set; } = 1000;
    public bool OutputEnabled { get; set; } = true;
    public bool FirstRunDone { get; set; }
    /// <summary>App-wide control layout: aim with LB, fire with RB (Trigger Flip). Applied to every profile.</summary>
    public bool AimOnBumpers { get; set; } = true;
    // v1.4
    public bool AutoUpdateCheck { get; set; } = true;
    public DateTime LastUpdateCheckUtc { get; set; }
    public string? SkippedVersion { get; set; }
    public bool OverlayEnabled { get; set; }
    public bool HotkeysEnabled { get; set; } = true;
    public string BackupFolder { get; set; } = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "Hilt Backups");
    public bool AutoBackup { get; set; } = true;
    public DateTime LastBackupUtc { get; set; }
    public string? GistId { get; set; }
    /// <summary>GitHub token, encrypted with Windows DPAPI for this user (never stored in plain text).</summary>
    public string? GistTokenProtected { get; set; }
    public bool DriftWatch { get; set; } = true;
    public bool MatchReports { get; set; } = true;
    public bool AudioEnabled { get; set; }
    public string AudioPreset { get; set; } = "Warzone footsteps";
    public double AudioFootstepBoost { get; set; }
    public double AudioBassCut { get; set; }
    public float TrainerSpeed { get; set; } = 900f;
    /// <summary>Off = edits wait for the Apply button. On = every edit goes to the controller immediately.</summary>
    public bool LiveApply { get; set; }
    /// <summary>Phone remote: a small web page on your home network (PIN protected).</summary>
    public bool RemoteEnabled { get; set; }
    public int RemotePort { get; set; } = 47800;
    public string RemotePin { get; set; } = Random.Shared.Next(100000, 999999).ToString();
    /// <summary>Check for broken hiding / other controller apps in the background and warn.</summary>
    public bool Guardian { get; set; } = true;
    /// <summary>At startup, if the real controller is visible to games again, run the hiding fix (one Windows prompt).</summary>
    public bool AutoRepairAtStartup { get; set; } = true;
    /// <summary>Set once hiding has been seen working, so the background check only "repairs" a setup you actually use.</summary>
    public bool HidingConfirmed { get; set; }
    public bool MiniWidget { get; set; }
    public double MiniX { get; set; } = -1e5;   // -1e5 = not placed yet (JSON can't store NaN)
    public double MiniY { get; set; } = -1e5;
    public double OverlayX { get; set; } = 40;
    public double OverlayY { get; set; } = 40;

    public static string FilePath => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Hilt", "settings.json");

    public static AppSettings Load()
    {
        try { if (File.Exists(FilePath)) return JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(FilePath), ProfileStore.Json) ?? new(); }
        catch { }
        return new();
    }

    public void Save()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
        File.WriteAllText(FilePath, JsonSerializer.Serialize(this, ProfileStore.Json));
    }
}
