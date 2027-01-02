namespace Hilt.Core.Features;

/// <summary>
/// Mouse setup for playing Call of Duty on mouse &amp; keyboard (native input — nothing is converted to controller
/// input, so there's no aim assist and nothing that breaks the rules).
/// </summary>
public static class MouseSens
{
    /// <summary>Degrees the camera turns per mouse count at sensitivity 1 in Modern Warfare / Warzone.</summary>
    public const double CodYaw = 0.0066;

    /// <summary>Centimetres of mouse movement for a full 360° turn.</summary>
    public static double Cm360(double dpi, double sens, double yaw = CodYaw) =>
        dpi <= 0 || sens <= 0 ? 0 : 360.0 / (dpi * sens * yaw) * 2.54;

    /// <summary>In-game sensitivity that gives this cm/360 at this DPI.</summary>
    public static double SensFor(double dpi, double cm360, double yaw = CodYaw) =>
        dpi <= 0 || cm360 <= 0 ? 0 : Math.Round(360.0 * 2.54 / (cm360 * dpi * yaw), 2);

    public static double Edpi(double dpi, double sens) => dpi * sens;

    /// <summary>Keeps the same feel when you change DPI.</summary>
    public static double Convert(double sens, double fromDpi, double toDpi) => toDpi <= 0 ? sens : Math.Round(sens * fromDpi / toDpi, 2);

    public sealed record Style(string Name, double Cm360, string Why);

    public static readonly Style[] Styles =
    {
        new("Aggressive / close range (SMG, fast fights)", 30, "Quick 180s and snapping to close targets. Harder to be precise at long range."),
        new("Balanced (recommended start)", 38, "Good for most players in MW4 and Warzone: fast enough up close, steady enough at range."),
        new("Precision / long range (AR, LMG, sniper)", 46, "Very steady tracking at distance. Turning needs bigger arm movements, so use a large mouse pad."),
    };

    public sealed record MouseModel(string Name, int MaxDpi, int PollingHz, int RecommendedDpi, string[] Tips);

    public static readonly MouseModel[] Models =
    {
        new("Razer Basilisk X HyperSpeed", 16000, 1000, 800, new[]
        {
            "Connect with the HyperSpeed USB dongle (switch on the bottom set to the 2.4 GHz HyperSpeed mode), not Bluetooth — Bluetooth adds noticeable delay.",
            "Plug the dongle into a front USB port or a USB extension so it sits close to the mouse, not behind the PC.",
            "In Razer Synapse: DPI 800 (one stage only, so a button can't change it mid-match), polling 1000 Hz.",
            "Turn off any acceleration or angle snapping in Synapse if shown.",
            "Use a fresh battery: a weak AA battery can cause stutter.",
            "Bind the two side buttons to things you press a lot (e.g. tactical and lethal, or ping), not to DPI change.",
        }),
        new("Other mouse", 16000, 1000, 800, new[]
        {
            "DPI 800 or 1600, polling 1000 Hz, no acceleration or angle snapping in the mouse software.",
            "Wireless: use the USB receiver, not Bluetooth.",
        }),
    };

    /// <summary>In-game settings for mouse &amp; keyboard in MW4 / Warzone.</summary>
    public static readonly (string Setting, string Value)[] InGame =
    {
        ("Mouse sensitivity", "from the calculator or the finder below"),
        ("ADS sensitivity multiplier", "1.00"),
        ("ADS sensitivity transition timing", "Instant"),
        ("Custom sensitivity per zoom", "Off to start (1.00 everywhere); lower high zoom only if sniping feels too fast"),
        ("Mouse acceleration", "0"),
        ("Mouse filtering / smoothing", "0 / Off"),
        ("Mouse invert", "Off"),
        ("Field of view", "your controller FOV; ADS field of view: Affected"),
        ("Raw input (if shown)", "On"),
    };

    /// <summary>
    /// Sensitivity finder (the "perfect sensitivity approximation" method): each round you try a higher and a lower
    /// sensitivity in the Firing Range and pick the one that felt better; the gap halves every round, so after
    /// 7 rounds you're within a few percent of your own best sensitivity.
    /// </summary>
    public sealed class Finder
    {
        public const int Rounds = 7;
        public double Current { get; private set; }
        public int Round { get; private set; } = 1;
        private double _gap;
        public bool Done => Round > Rounds;
        public List<(int Round, double Low, double High, double Picked)> History { get; } = new();

        public Finder(double start)
        {
            Current = Math.Max(0.05, start);
            _gap = Current * 0.5;
        }

        public double Low => Math.Round(Math.Max(0.05, Current - _gap), 2);
        public double High => Math.Round(Current + _gap, 2);

        /// <summary>Record which one felt better (true = the higher one).</summary>
        public void Pick(bool higher)
        {
            if (Done) return;
            double picked = higher ? High : Low;
            History.Add((Round, Low, High, picked));
            Current = picked;
            _gap /= 2;
            Round++;
        }

        /// <summary>Final answer: the middle of the last choice.</summary>
        public double Result => Math.Round(Current, 2);
    }

    public sealed record WindowsMouse(bool Known, bool EnhancePrecision, int PointerSpeed);

    /// <summary>Plain-English check of the Windows mouse settings that matter for games.</summary>
    public static List<(bool Ok, string Text)> Check(WindowsMouse w)
    {
        var list = new List<(bool, string)>();
        if (!w.Known) { list.Add((false, "Couldn't read the Windows mouse settings.")); return list; }
        list.Add(w.EnhancePrecision
            ? (false, "\"Enhance pointer precision\" is ON — that's mouse acceleration: the same hand movement turns different amounts depending on speed. Turn it off.")
            : (true, "\"Enhance pointer precision\" is off — no acceleration."));
        list.Add(w.PointerSpeed == 10
            ? (true, "Windows pointer speed is the middle notch (6 of 11) — 1 : 1, nothing skipped.")
            : (false, $"Windows pointer speed is {w.PointerSpeed} of 20. The middle notch (10, shown as 6 of 11) is the clean 1 : 1 setting."));
        return list;
    }
}
