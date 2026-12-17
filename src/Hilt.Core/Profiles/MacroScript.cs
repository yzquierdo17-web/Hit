using System.Globalization;
using Hilt.Core.Model;

namespace Hilt.Core.Profiles;

/// <summary>
/// Plain-text macro format, one step per line (or separated by ';'):
///   tap B 40        press B for 40 ms
///   press RB / release RB
///   wait 90
///   key F 30        tap keyboard F for 30 ms
///   keydown Shift / keyup Shift
///   stick R 0.5 -1 120   hold right stick at (0.5,-1) for 120 ms ("stick L 0 0" to recenter)
/// </summary>
public static class MacroScript
{
    public static List<MacroStep> Parse(string text, out List<string> errors)
    {
        errors = new List<string>();
        var steps = new List<MacroStep>();
        var lines = text.Replace(';', '\n').Split('\n');
        for (int ln = 0; ln < lines.Length; ln++)
        {
            var line = lines[ln].Split('#')[0].Trim();
            if (line.Length == 0) continue;
            var t = line.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            string cmd = t[0].ToLowerInvariant();
            try
            {
                switch (cmd)
                {
                    case "tap": steps.Add(new MacroStep { Kind = MacroStepKind.Tap, Button = Btn(t[1]), Ms = Int(t, 2, 40) }); break;
                    case "press": steps.Add(new MacroStep { Kind = MacroStepKind.Press, Button = Btn(t[1]) }); break;
                    case "release": steps.Add(new MacroStep { Kind = MacroStepKind.Release, Button = Btn(t[1]) }); break;
                    case "wait": steps.Add(new MacroStep { Kind = MacroStepKind.Wait, Ms = Int(t, 1, 50) }); break;
                    case "key": steps.Add(new MacroStep { Kind = MacroStepKind.Key, Key = Key(t[1]), Ms = Int(t, 2, 30) }); break;
                    case "keydown": steps.Add(new MacroStep { Kind = MacroStepKind.KeyDown, Key = Key(t[1]) }); break;
                    case "keyup": steps.Add(new MacroStep { Kind = MacroStepKind.KeyUp, Key = Key(t[1]) }); break;
                    case "stick":
                        steps.Add(new MacroStep
                        {
                            Kind = MacroStepKind.Stick, RightStick = t[1].StartsWith("r", StringComparison.OrdinalIgnoreCase),
                            X = F(t[2]), Y = F(t[3]), Ms = Int(t, 4, 0),
                        });
                        break;
                    default: errors.Add($"Line {ln + 1}: unknown command '{t[0]}'"); break;
                }
            }
            catch (Exception e) { errors.Add($"Line {ln + 1}: {e.Message}"); }
        }
        return steps;
    }

    public static string Format(IEnumerable<MacroStep> steps) => string.Join("\n", steps.Select(s => s.Kind switch
    {
        MacroStepKind.Tap => $"tap {s.Button} {s.Ms}",
        MacroStepKind.Press => $"press {s.Button}",
        MacroStepKind.Release => $"release {s.Button}",
        MacroStepKind.Wait => $"wait {s.Ms}",
        MacroStepKind.Key => $"key {KeyNames.Name(s.Key)} {s.Ms}",
        MacroStepKind.KeyDown => $"keydown {KeyNames.Name(s.Key)}",
        MacroStepKind.KeyUp => $"keyup {KeyNames.Name(s.Key)}",
        MacroStepKind.Stick => $"stick {(s.RightStick ? "R" : "L")} {s.X.ToString(CultureInfo.InvariantCulture)} {s.Y.ToString(CultureInfo.InvariantCulture)} {s.Ms}",
        _ => "",
    }));

    private static Model.Btn Btn(string s) =>
        Enum.TryParse<Model.Btn>(s, true, out var b) && b != Model.Btn.None ? b : throw new FormatException($"unknown button '{s}'");
    private static ushort Key(string s) => KeyNames.Parse(s) ?? throw new FormatException($"unknown key '{s}'");
    private static int Int(string[] t, int i, int def) => t.Length > i ? int.Parse(t[i], CultureInfo.InvariantCulture) : def;
    private static float F(string s) => float.Parse(s, CultureInfo.InvariantCulture);
}

/// <summary>Windows virtual-key names for display and parsing.</summary>
public static class KeyNames
{
    private static readonly Dictionary<ushort, string> Names = Build();
    private static readonly Dictionary<string, ushort> Lookup = Names.GroupBy(kv => kv.Value.ToLowerInvariant()).ToDictionary(g => g.Key, g => g.First().Key);

    private static Dictionary<ushort, string> Build()
    {
        var d = new Dictionary<ushort, string>
        {
            [0x08] = "Backspace", [0x09] = "Tab", [0x0D] = "Enter", [0x10] = "Shift", [0x11] = "Ctrl", [0x12] = "Alt", [0x13] = "Pause",
            [0x14] = "CapsLock", [0x1B] = "Esc", [0x20] = "Space", [0x21] = "PageUp", [0x22] = "PageDown", [0x23] = "End", [0x24] = "Home",
            [0x25] = "Left", [0x26] = "Up", [0x27] = "Right", [0x28] = "Down", [0x2C] = "PrintScreen", [0x2D] = "Insert", [0x2E] = "Delete",
            [0x5B] = "Win", [0x5D] = "Menu", [0xA0] = "LShift", [0xA1] = "RShift", [0xA2] = "LCtrl", [0xA3] = "RCtrl", [0xA4] = "LAlt", [0xA5] = "RAlt",
            [0xAD] = "Mute", [0xAE] = "VolumeDown", [0xAF] = "VolumeUp", [0xB0] = "NextTrack", [0xB1] = "PrevTrack", [0xB2] = "Stop", [0xB3] = "PlayPause",
            [0xBA] = ";", [0xBB] = "=", [0xBC] = ",", [0xBD] = "-", [0xBE] = ".", [0xBF] = "/", [0xC0] = "`", [0xDB] = "[", [0xDC] = "\\", [0xDD] = "]", [0xDE] = "'",
            [0x60] = "Num0", [0x61] = "Num1", [0x62] = "Num2", [0x63] = "Num3", [0x64] = "Num4", [0x65] = "Num5", [0x66] = "Num6", [0x67] = "Num7", [0x68] = "Num8", [0x69] = "Num9",
            [0x6A] = "Num*", [0x6B] = "Num+", [0x6D] = "Num-", [0x6E] = "Num.", [0x6F] = "Num/",
        };
        for (char c = 'A'; c <= 'Z'; c++) d[c] = c.ToString();
        for (char c = '0'; c <= '9'; c++) d[c] = c.ToString();
        for (int i = 1; i <= 24; i++) d[(ushort)(0x70 + i - 1)] = "F" + i;
        return d;
    }

    public static string Name(ushort vk) => Names.TryGetValue(vk, out var n) ? n : $"0x{vk:X2}";
    public static string Names_(IEnumerable<ushort> vks) => string.Join("+", vks.Select(Name));
    public static ushort? Parse(string s)
    {
        if (Lookup.TryGetValue(s.Trim().ToLowerInvariant(), out var v)) return v;
        if (s.StartsWith("0x", StringComparison.OrdinalIgnoreCase) && ushort.TryParse(s[2..], NumberStyles.HexNumber, null, out var h)) return h;
        return null;
    }
    public static ushort[] ParseCombo(string s) => s.Split('+', StringSplitOptions.RemoveEmptyEntries).Select(Parse).Where(v => v.HasValue).Select(v => v!.Value).ToArray();
    public static IEnumerable<string> All => Names.Values;
}
