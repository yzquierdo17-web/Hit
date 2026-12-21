using System.Runtime.InteropServices;
using Hilt.Core.Model;
using static Hilt.Platform.Win32;

namespace Hilt.Platform;

/// <summary>
/// The Saber Plus back buttons and extra shoulder buttons have no X-input equivalent.
/// In the Leadjoy app you assign them to unused keys (F13–F19). This hook catches those keys,
/// swallows them so games never see them, and exposes them as P1/P2/M1/M2/... buttons.
/// </summary>
public sealed class PaddleKeyHook : IDisposable
{
    private Thread? _thread; private uint _threadId; private IntPtr _hook;
    private HookProc? _proc; // keep alive
    private volatile uint _state;
    private Dictionary<uint, Btn> _map = new();
    public Btn State => (Btn)(ulong)_state;
    public bool Running => _hook != IntPtr.Zero;
    /// <summary>Raised (on the hook thread) for every key, so the UI can "learn" which key a paddle sends.</summary>
    public event Action<ushort, bool>? AnyKey;

    public void SetMap(Dictionary<Btn, ushort> paddleKeys)
    {
        _map = paddleKeys.Where(kv => kv.Value != 0).GroupBy(kv => (uint)kv.Value).ToDictionary(g => g.Key, g => g.First().Key);
        _state = 0;
    }

    public void Start()
    {
        if (_thread != null) return;
        var ready = new ManualResetEventSlim();
        _thread = new Thread(() =>
        {
            _threadId = GetCurrentThreadId();
            _proc = Proc;
            _hook = SetWindowsHookEx(WH_KEYBOARD_LL, _proc, GetModuleHandle(null), 0);
            ready.Set();
            while (GetMessage(out var msg, IntPtr.Zero, 0, 0) > 0) { }
            if (_hook != IntPtr.Zero) UnhookWindowsHookEx(_hook);
            _hook = IntPtr.Zero;
        }) { IsBackground = true, Name = "Spartan paddle hook", Priority = ThreadPriority.Highest };
        _thread.Start();
        ready.Wait(2000);
    }

    private IntPtr Proc(int code, IntPtr wParam, IntPtr lParam)
    {
        if (code >= 0)
        {
            var k = Marshal.PtrToStructure<KBDLLHOOKSTRUCT>(lParam);
            if (k.dwExtraInfo != HiltTag)
            {
                int msg = (int)wParam;
                bool down = msg is WM_KEYDOWN or WM_SYSKEYDOWN, up = msg is WM_KEYUP or WM_SYSKEYUP;
                AnyKey?.Invoke((ushort)k.vkCode, down);
                if ((down || up) && _map.TryGetValue(k.vkCode, out var btn))
                {
                    uint bit = (uint)btn;
                    if (down) _state |= bit; else _state &= ~bit;
                    return (IntPtr)1; // swallow
                }
            }
        }
        return CallNextHookEx(_hook, code, wParam, lParam);
    }

    public void Dispose()
    {
        if (_thread == null) return;
        PostThreadMessage(_threadId, WM_QUIT, IntPtr.Zero, IntPtr.Zero);
        _thread.Join(1000); _thread = null;
    }
}
