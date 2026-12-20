using System.IO.Compression;
using System.Text;
using Hilt.Core.Model;

namespace Hilt.Core.Profiles;

/// <summary>Turns a profile into a short text code ("HILT1:...") you can paste in Discord or a text.</summary>
public static class ShareCode
{
    public const string Prefix = "HILT1:";

    public static string Encode(Profile p)
    {
        var copy = ProfileStore.Deserialize(ProfileStore.Serialize(p))!;
        copy.Gyro.Bias = default;                          // calibration is per controller
        copy.LeftStick.CenterOffset = default; copy.LeftStick.RangeScale = 1; copy.LeftStick.GainX = copy.LeftStick.GainY = 1;
        copy.RightStick.CenterOffset = default; copy.RightStick.RangeScale = 1; copy.RightStick.GainX = copy.RightStick.GainY = 1;
        var json = System.Text.Json.JsonSerializer.Serialize(copy, new System.Text.Json.JsonSerializerOptions(ProfileStore.Json) { WriteIndented = false });
        using var ms = new MemoryStream();
        using (var z = new DeflateStream(ms, CompressionLevel.SmallestSize, leaveOpen: true)) z.Write(Encoding.UTF8.GetBytes(json));
        return Prefix + Convert.ToBase64String(ms.ToArray()).TrimEnd('=').Replace('+', '-').Replace('/', '_');
    }

    public static Profile Decode(string code)
    {
        code = code.Trim();
        if (!code.StartsWith(Prefix, StringComparison.Ordinal)) throw new FormatException("Not a Spartan share code (should start with HILT1:).");
        var b64 = code[Prefix.Length..].Replace('-', '+').Replace('_', '/');
        b64 = b64.PadRight(b64.Length + (4 - b64.Length % 4) % 4, '=');
        using var z = new DeflateStream(new MemoryStream(Convert.FromBase64String(b64)), CompressionMode.Decompress);
        using var r = new StreamReader(z, Encoding.UTF8);
        var json = r.ReadToEnd();
        if (json.Length > 2_000_000) throw new FormatException("Code too large.");
        return ProfileStore.Deserialize(json) ?? throw new FormatException("Empty profile.");
    }
}

/// <summary>Undo stack and "revert to saved" for profile edits (stores JSON snapshots).</summary>
public sealed class ProfileHistory
{
    private readonly List<string> _undo = new();
    public string Saved { get; private set; } = "";
    public int Limit { get; set; } = 50;
    public bool CanUndo => _undo.Count > 0;

    public void MarkSaved(Profile p) => Saved = ProfileStore.Serialize(p);
    public bool IsDirty(Profile p) => ProfileStore.Serialize(p) != Saved;

    /// <summary>Call BEFORE a change with the current state (duplicates are ignored).</summary>
    public void Push(Profile p)
    {
        var j = ProfileStore.Serialize(p);
        if (_undo.Count > 0 && _undo[^1] == j) return;
        _undo.Add(j);
        if (_undo.Count > Limit) _undo.RemoveAt(0);
    }

    public void PushJson(string j)
    {
        if (j.Length == 0 || (_undo.Count > 0 && _undo[^1] == j)) return;
        _undo.Add(j); if (_undo.Count > Limit) _undo.RemoveAt(0);
    }

    public Profile? Undo() { if (_undo.Count == 0) return null; var j = _undo[^1]; _undo.RemoveAt(_undo.Count - 1); return ProfileStore.Deserialize(j); }
    public Profile? Revert() => Saved.Length == 0 ? null : ProfileStore.Deserialize(Saved);
    public void Clear() => _undo.Clear();

    /// <summary>Human-readable list of settings that differ from the saved version.</summary>
    public static List<string> Diff(string a, string b)
    {
        var la = Flatten(System.Text.Json.Nodes.JsonNode.Parse(a)); var lb = Flatten(System.Text.Json.Nodes.JsonNode.Parse(b));
        var keys = la.Keys.Union(lb.Keys).OrderBy(k => k);
        return keys.Where(k => la.GetValueOrDefault(k) != lb.GetValueOrDefault(k))
                   .Select(k => $"{k}: {la.GetValueOrDefault(k) ?? "—"} → {lb.GetValueOrDefault(k) ?? "—"}").ToList();
    }

    private static Dictionary<string, string?> Flatten(System.Text.Json.Nodes.JsonNode? n, string prefix = "", Dictionary<string, string?>? d = null)
    {
        d ??= new();
        switch (n)
        {
            case System.Text.Json.Nodes.JsonObject o: foreach (var kv in o) Flatten(kv.Value, prefix.Length == 0 ? kv.Key : prefix + "." + kv.Key, d); break;
            case System.Text.Json.Nodes.JsonArray a: for (int i = 0; i < a.Count; i++) Flatten(a[i], $"{prefix}[{i}]", d); break;
            default: d[prefix] = n?.ToJsonString(); break;
        }
        return d;
    }
}

/// <summary>Device-specific starting profiles.</summary>
public static class DevicePresets
{
    public static Profile GameSirG7SE() => new()
    {
        Name = "GameSir G7 SE",
        Notes = "The G7 SE is wired X-input. Its two back buttons are set in GameSir Nexus — assign them to F17/F18 there and Spartan will see them as Paddle 3/4. " +
                "Hall-effect sticks: small deadzone is fine.",
        LeftStick = { InnerDeadzone = 0.03f }, RightStick = { InnerDeadzone = 0.03f, Curve = CurveKind.Dynamic },
        RightTrigger = { Instant = true, Threshold = 0.06f }, LeftTrigger = { MaxAt = 0.6f },
        Map =
        {
            [Btn.P3] = new ButtonMap { Tap = ActionBinding.Pad(Btn.A) },
            [Btn.P4] = new ButtonMap { Tap = ActionBinding.Pad(Btn.B) },
        },
    };

    public static Profile DualSense() => new()
    {
        Name = "DualSense",
        Output = VirtualPadType.Xbox360,
        Notes = "DualSense through Spartan: gyro aim on the touchpad click (hold), back paddles of the Edge as P1/P2, touchpad click as View.",
        Gyro = { Output = GyroOutput.RightStick, Activation = GyroActivation.WhileHeld, ActivationButton = Btn.LTDigital },
        Map = { [Btn.Touch] = new ButtonMap { Tap = ActionBinding.Pad(Btn.Back) } },
        Light = { Enabled = true, R = 155, G = 92, B = 255 },
    };

    public static Profile CodGyroAimAssist() => new()
    {
        Name = "CoD + Gyro (aim-assist friendly)",
        Notes = "Gyro is added on top of the right stick (never replaces it), so CoD still sees a controller and keeps aim assist. " +
                "Gyro is active while aiming (LT). Set in-game stick deadzone to 0; the anti-deadzone below handles the rest. Needs Switch or DS4 mode.",
        LeftStick = { InnerDeadzone = 0.03f },
        RightStick = { InnerDeadzone = 0.03f, Curve = CurveKind.Linear },
        RightTrigger = { Instant = true, Threshold = 0.06f }, LeftTrigger = { MaxAt = 0.55f, Threshold = 0.1f },
        Gyro = { Output = GyroOutput.RightStick, Activation = GyroActivation.WhileHeld, ActivationButton = Btn.LTDigital, MixWithStick = true,
                 StickFullScaleDps = 200f, StickAntiDeadzone = 0.1f, Tightening = 2.5f, Space = GyroSpace.Player },
        AimSlowdown = { Enabled = false, Scale = 0.8f },
        Map =
        {
            [Btn.P1] = new ButtonMap { Tap = ActionBinding.Pad(Btn.A) },
            [Btn.P2] = new ButtonMap { Tap = ActionBinding.Pad(Btn.B) },
            [Btn.M1] = new ButtonMap { Tap = ActionBinding.Pad(Btn.LS) },
            [Btn.M2] = new ButtonMap { Tap = ActionBinding.Pad(Btn.RS) },
            [Btn.Guide] = new ButtonMap { Tap = ActionBinding.Pad(Btn.Guide), Hold = new ActionBinding { Kind = ActionKind.Overlay }, HoldTime = 0.6f },
        },
    };
}
