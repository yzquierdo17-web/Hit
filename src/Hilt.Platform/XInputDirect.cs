using System.Runtime.InteropServices;
using Hilt.Core.Model;

namespace Hilt.Platform;

/// <summary>
/// Reads X-input controllers straight from Windows. Unlike some SDL backends, this keeps working
/// while a game window has focus, so Hilt never feeds the game a frozen controller.
/// </summary>
public static class XInputDirect
{
    [StructLayout(LayoutKind.Sequential)]
    public struct Gamepad { public ushort Buttons; public byte LeftTrigger, RightTrigger; public short LX, LY, RX, RY; }
    [StructLayout(LayoutKind.Sequential)]
    public struct State { public uint Packet; public Gamepad Pad; }

    [DllImport("xinput1_4.dll", EntryPoint = "XInputGetState")] private static extern int GetState14(int user, out State s);
    [DllImport("xinput1_4.dll", EntryPoint = "#100")] private static extern int GetStateEx14(int user, out State s); // includes the Guide button
    [DllImport("xinput9_1_0.dll", EntryPoint = "XInputGetState")] private static extern int GetState910(int user, out State s);

    private static bool _noEx, _no14;

    [StructLayout(LayoutKind.Sequential)] private struct Vibration { public ushort Left, Right; }
    [DllImport("xinput1_4.dll", EntryPoint = "XInputSetState")] private static extern int SetState14(int user, ref Vibration v);
    [StructLayout(LayoutKind.Sequential)] private struct BatteryInformation { public byte Type, Level; }
    [DllImport("xinput1_4.dll", EntryPoint = "XInputGetBatteryInformation")] private static extern int GetBattery14(int user, byte devType, out BatteryInformation b);

    public static void Rumble(int slot, float low, float high)
    {
        var v = new Vibration { Left = (ushort)(Math.Clamp(low, 0, 1) * 65535), Right = (ushort)(Math.Clamp(high, 0, 1) * 65535) };
        try { SetState14(slot, ref v); } catch { }
    }

    public static BatteryInfo Battery(int slot)
    {
        try
        {
            if (GetBattery14(slot, 0, out var b) == 0)
            {
                string conn = b.Type switch { 1 => "Wired", 0 => "Disconnected", _ => "Wireless (2.4G/BT)" };
                if (b.Type == 1) return new BatteryInfo(-1, "Wired", conn);
                int pct = b.Level switch { 0 => 5, 1 => 30, 2 => 65, 3 => 100, _ => -1 };
                return new BatteryInfo(pct, "OnBattery", conn);
            }
        }
        catch { }
        return new BatteryInfo(-1, "Unknown", "X-input");
    }

    /// <summary>Returns true and the state if a controller is connected in that slot (0–3).</summary>
    public static bool Get(int slot, out State s)
    {
        s = default;
        try
        {
            if (!_no14)
            {
                if (!_noEx) { try { return GetStateEx14(slot, out s) == 0; } catch (EntryPointNotFoundException) { _noEx = true; } }
                return GetState14(slot, out s) == 0;
            }
        }
        catch (DllNotFoundException) { _no14 = true; }
        catch (EntryPointNotFoundException) { _no14 = true; }
        try { return GetState910(slot, out s) == 0; } catch { return false; }
    }

    public static void Fill(in State st, ref PadState s)
    {
        var g = st.Pad; Btn b = s.Buttons & ~(Buttons.XboxMask);
        void B(int bit, Btn hb) { if ((g.Buttons & bit) != 0) b |= hb; }
        B(0x0001, Btn.DUp); B(0x0002, Btn.DDown); B(0x0004, Btn.DLeft); B(0x0008, Btn.DRight);
        B(0x0010, Btn.Start); B(0x0020, Btn.Back); B(0x0040, Btn.LS); B(0x0080, Btn.RS);
        B(0x0100, Btn.LB); B(0x0200, Btn.RB); B(0x0400, Btn.Guide);
        B(0x1000, Btn.A); B(0x2000, Btn.B); B(0x4000, Btn.X); B(0x8000, Btn.Y);
        s.Buttons = b;
        static float A(short v) => Math.Clamp(v / 32767f, -1f, 1f);
        s.LeftStick = new Vec2(A(g.LX), A(g.LY));
        s.RightStick = new Vec2(A(g.RX), A(g.RY));
        s.LeftTrigger = g.LeftTrigger / 255f; s.RightTrigger = g.RightTrigger / 255f;
    }

    /// <summary>One line per slot, for diagnostics.</summary>
    public static string Describe(int hiltSlot)
    {
        var lines = new List<string>();
        for (int i = 0; i < 4; i++)
        {
            bool on = Get(i, out var s);
            lines.Add($"  XInput slot {i + 1}: {(on ? $"connected (packet {s.Packet}, buttons {s.Pad.Buttons:X4}, LX {s.Pad.LX}, RT {s.Pad.RightTrigger})" : "empty")}{(i == hiltSlot ? "  ← Hilt virtual pad" : "")}");
        }
        return string.Join("\n", lines);
    }
}
