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

/// <summary>
/// Steady 1 ms waits for the 1000 Hz loop. Windows 11 ignores timer-resolution requests from apps whose window
/// is hidden (Hilt in the tray), which dropped the loop to ~130 Hz — so opt out of that throttling and use a
/// high-resolution waitable timer.
/// </summary>
public sealed class HighResTimer : IDisposable
{
    private bool _on; private IntPtr _timer;

    [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)]
    private struct PowerThrottlingState { public uint Version, ControlMask, StateMask; }
    [System.Runtime.InteropServices.DllImport("kernel32.dll")] private static extern bool SetProcessInformation(IntPtr process, int infoClass, ref PowerThrottlingState info, int size);
    [System.Runtime.InteropServices.DllImport("kernel32.dll")] private static extern IntPtr GetCurrentProcess();
    [System.Runtime.InteropServices.DllImport("kernel32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode)] private static extern IntPtr CreateWaitableTimerExW(IntPtr attr, string? name, uint flags, uint access);
    [System.Runtime.InteropServices.DllImport("kernel32.dll")] private static extern bool SetWaitableTimer(IntPtr timer, ref long due, int period, IntPtr cb, IntPtr arg, bool resume);
    [System.Runtime.InteropServices.DllImport("kernel32.dll")] private static extern uint WaitForSingleObject(IntPtr h, uint ms);
    [System.Runtime.InteropServices.DllImport("kernel32.dll")] private static extern bool CloseHandle(IntPtr h);

    public HighResTimer()
    {
        try
        {
            // ProcessPowerThrottling = 4; turn OFF timer-resolution (0x4) and execution-speed (0x1) throttling.
            var st = new PowerThrottlingState { Version = 1, ControlMask = 0x4 | 0x1, StateMask = 0 };
            SetProcessInformation(GetCurrentProcess(), 4, ref st, System.Runtime.InteropServices.Marshal.SizeOf<PowerThrottlingState>());
        }
        catch { }
        try { _on = timeBeginPeriod(1) == 0; } catch { }
        try { _timer = CreateWaitableTimerExW(IntPtr.Zero, null, 0x2 /*HIGH_RESOLUTION*/, 0x1F0003); } catch { _timer = IntPtr.Zero; }
    }

    [System.Runtime.InteropServices.DllImport("avrt.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode)]
    private static extern IntPtr AvSetMmThreadCharacteristicsW(string task, ref uint index);

    /// <summary>Ask Windows' multimedia scheduler to treat this thread like a game's input thread.</summary>
    public static void BoostThread() { try { uint i = 0; AvSetMmThreadCharacteristicsW("Games", ref i); } catch { } }

    /// <summary>True once the timer alone proved too coarse; then the last stretch of each wait spins.</summary>
    public bool Precise { get; set; }

    /// <summary>Waits until `deadline` (seconds on `sw`): timer for the bulk, a short yield-spin for the rest when Precise.</summary>
    public void WaitUntil(System.Diagnostics.Stopwatch sw, double deadline)
    {
        double remaining = deadline - sw.Elapsed.TotalSeconds;
        if (remaining <= 0) return;
        if (!Precise) { Wait1ms(); return; }
        if (remaining > 0.0015) Wait1ms();
        while (sw.Elapsed.TotalSeconds < deadline) Thread.Yield();
    }

    /// <summary>Waits about one millisecond.</summary>
    public void Wait1ms()
    {
        if (_timer != IntPtr.Zero)
        {
            long due = -10_000; // 1 ms, relative, in 100 ns units
            if (SetWaitableTimer(_timer, ref due, 0, IntPtr.Zero, IntPtr.Zero, false)) { WaitForSingleObject(_timer, 20); return; }
        }
        Thread.Sleep(1);
    }

    public void Dispose()
    {
        if (_on) { try { timeEndPeriod(1); } catch { } _on = false; }
        if (_timer != IntPtr.Zero) { CloseHandle(_timer); _timer = IntPtr.Zero; }
    }
}
