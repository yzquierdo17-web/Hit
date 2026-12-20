namespace Hilt.Core.Model;

/// <summary>How the Saber Plus is presenting itself to Windows right now.</summary>
public enum SaberMode { Unknown, XInput, DInput, Switch, DS4, DualSense }
public enum Brand { Generic, LeadjoySaber, GameSir, Sony, Xbox, Nintendo }

public sealed record DeviceInfo(int Index, string Name, ushort Vendor, ushort Product, string Path, bool HasGyro, bool HasRumble, bool HasLed, bool HasPaddles)
{
    public SaberMode Mode => Classify(Vendor, Product, Name);

    public bool LooksLikeSaber =>
        Name.Contains("Leadjoy", StringComparison.OrdinalIgnoreCase) ||
        Name.Contains("Saber", StringComparison.OrdinalIgnoreCase) ||
        Name.Contains("R10", StringComparison.OrdinalIgnoreCase);

    public Brand Brand => BrandOf(Vendor, Name);

    public static Brand BrandOf(ushort vid, string name)
    {
        if (name.Contains("Leadjoy", StringComparison.OrdinalIgnoreCase) || name.Contains("Saber", StringComparison.OrdinalIgnoreCase)) return Brand.LeadjoySaber;
        if (vid == 0x3537 || name.Contains("GameSir", StringComparison.OrdinalIgnoreCase)) return Brand.GameSir;
        if (vid == 0x054C) return Brand.Sony;
        if (vid == 0x057E) return Brand.Nintendo;
        if (vid == 0x045E) return Brand.Xbox;
        return Brand.Generic;
    }

    public static SaberMode Classify(ushort vid, ushort pid, string name)
    {
        if (vid == 0x054C && (pid == 0x0CE6 || pid == 0x0DF2)) return SaberMode.DualSense;   // DualSense / Edge
        if (vid == 0x045E) return SaberMode.XInput;                                   // Microsoft (Xbox 360 / One IDs)
        if (vid == 0x057E) return SaberMode.Switch;                                   // Nintendo (Switch Pro)
        if (vid == 0x054C) return SaberMode.DS4;                                      // Sony (DualShock 4)
        if (name.Contains("XInput", StringComparison.OrdinalIgnoreCase) || name.Contains("Xbox", StringComparison.OrdinalIgnoreCase)) return SaberMode.XInput;
        if (name.Contains("Pro Controller", StringComparison.OrdinalIgnoreCase)) return SaberMode.Switch;
        if (name.Contains("PS4", StringComparison.OrdinalIgnoreCase) || name.Contains("DualShock", StringComparison.OrdinalIgnoreCase)) return SaberMode.DS4;
        return vid != 0 ? SaberMode.DInput : SaberMode.Unknown;
    }

    public string ModeAdvice => Mode switch
    {
        SaberMode.XInput => "X-input mode: works everywhere, but Windows can't see gyro. Back/top buttons need key assignments in the Leadjoy app (see Setup).",
        SaberMode.Switch => "Switch mode: native gyro is available to Spartan. Best mode for gyro aiming. Hide the real controller with HidHide to avoid double input.",
        SaberMode.DS4 => "DS4 mode: gyro (simulated by the controller), light bar and touch available. Hide the real controller with HidHide to avoid double input.",
        SaberMode.DualSense => "DualSense: gyro, touchpad, light bar and rumble all work through Spartan. Hide it with HidHide to avoid double input.",
        SaberMode.DInput => "D-input mode: generic HID. Works, but X-input or Switch mode are better supported.",
        _ => "Unknown mode.",
    };
}
