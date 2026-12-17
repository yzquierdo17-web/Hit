using System.Diagnostics;
using static Hilt.Platform.Win32;

namespace Hilt.Platform;

/// <summary>Keyboard and mouse output via SendInput, using scan codes so DirectInput/raw-input games see it.</summary>
public static class InputInjector
{
    private static readonly int Size = System.Runtime.InteropServices.Marshal.SizeOf<INPUT>();
    private static readonly HashSet<ushort> Extended = new() { 0x21, 0x22, 0x23, 0x24, 0x25, 0x26, 0x27, 0x28, 0x2D, 0x2E, 0x5B, 0x5C, 0x5D, 0xA3, 0xA5, 0x6F, 0x90, 0x2C };
    private static readonly HashSet<ushort> MediaVk = new() { 0xAD, 0xAE, 0xAF, 0xB0, 0xB1, 0xB2, 0xB3 };

    public static void Key(ushort vk, bool down)
    {
        var ki = new KEYBDINPUT { wVk = vk, dwExtraInfo = HiltTag, dwFlags = down ? 0 : KEYEVENTF_KEYUP };
        if (!MediaVk.Contains(vk))
        {
            ki.wScan = (ushort)MapVirtualKey(vk, 0);
            if (ki.wScan != 0) { ki.dwFlags |= KEYEVENTF_SCANCODE; ki.wVk = 0; }
            if (Extended.Contains(vk)) ki.dwFlags |= KEYEVENTF_EXTENDEDKEY;
        }
        Send(new INPUT { type = INPUT_KEYBOARD, u = new InputUnion { ki = ki } });
    }

    public static void MouseButton(int b, bool down)
    {
        uint f; uint data = 0;
        switch (b)
        {
            case 1: f = down ? MOUSEEVENTF_LEFTDOWN : MOUSEEVENTF_LEFTUP; break;
            case 2: f = down ? MOUSEEVENTF_RIGHTDOWN : MOUSEEVENTF_RIGHTUP; break;
            case 3: f = down ? MOUSEEVENTF_MIDDLEDOWN : MOUSEEVENTF_MIDDLEUP; break;
            case 4: f = down ? MOUSEEVENTF_XDOWN : MOUSEEVENTF_XUP; data = 1; break;
            case 5: f = down ? MOUSEEVENTF_XDOWN : MOUSEEVENTF_XUP; data = 2; break;
            default: return;
        }
        Send(new INPUT { type = INPUT_MOUSE, u = new InputUnion { mi = new MOUSEINPUT { dwFlags = f, mouseData = data, dwExtraInfo = HiltTag } } });
    }

    public static void MouseMove(int dx, int dy) =>
        Send(new INPUT { type = INPUT_MOUSE, u = new InputUnion { mi = new MOUSEINPUT { dx = dx, dy = dy, dwFlags = MOUSEEVENTF_MOVE, dwExtraInfo = HiltTag } } });

    public static void Wheel(int notches) =>
        Send(new INPUT { type = INPUT_MOUSE, u = new InputUnion { mi = new MOUSEINPUT { mouseData = unchecked((uint)(notches * 120)), dwFlags = MOUSEEVENTF_WHEEL, dwExtraInfo = HiltTag } } });

    private static void Send(INPUT i) => SendInput(1, new[] { i }, Size);
}

/// <summary>Tells you which program is in front (for automatic profile switching).</summary>
public static class Foreground
{
    public static string? ProcessName()
    {
        try
        {
            var h = GetForegroundWindow();
            if (h == IntPtr.Zero) return null;
            GetWindowThreadProcessId(h, out uint pid);
            if (pid == 0) return null;
            using var p = Process.GetProcessById((int)pid);
            return p.ProcessName + ".exe";
        }
        catch { return null; }
    }
}

/// <summary>1 ms Windows timer resolution while Hilt runs, for a steady 1000 Hz loop.</summary>
public sealed class HighResTimer : IDisposable
{
    private bool _on;
    public HighResTimer() { try { _on = timeBeginPeriod(1) == 0; } catch { } }
    public void Dispose() { if (_on) { try { timeEndPeriod(1); } catch { } _on = false; } }
}
