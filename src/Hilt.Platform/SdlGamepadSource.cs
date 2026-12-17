using Hilt.Core.Model;
using static Hilt.Platform.Sdl3;

namespace Hilt.Platform;

public sealed record BatteryInfo(int Percent, string State, string Connection);

/// <summary>Reads the Saber Plus (any mode) through SDL3. Call Poll() from the engine thread only.</summary>
public sealed unsafe class SdlGamepadSource : IDisposable
{
    private IntPtr _pad; private uint _openId;
    private bool _gyro, _accel;
    private int _xslot = -1;
    /// <summary>XInput slot read directly (0–3), or -1 when SDL is used.</summary>
    public int DirectSlot => _xslot;
    public string Backend => _xslot >= 0 ? $"XInput direct (slot {_xslot + 1})" : _pad != IntPtr.Zero ? "SDL3" : "none";
    private double _lastScan = -10;
    private List<DeviceInfo> _devices = new();
    public IReadOnlyList<DeviceInfo> Devices => _devices;
    public DeviceInfo? Current { get; private set; }
    public bool IsOpen => _pad != IntPtr.Zero;
    public string LastError { get; private set; } = "";
    /// <summary>XInput slot of Hilt's own virtual pad, so we never read ourselves back.</summary>
    public int IgnorePlayerIndex { get; set; } = -1;
    public string? PreferredPath { get; set; }
    public event Action? DevicesChanged;

    // Guard against reading Hilt's own virtual pad back (feedback loop): any gamepad that shows up
    // right after we create the virtual pad is ours, even if SDL can't tell us its XInput slot.
    private HashSet<uint> _before = new();
    private long _virtualWindowUntil;
    public void MarkVirtualPadCreated()
    {
        _before = CurrentIds();
        _virtualWindowUntil = Environment.TickCount64 + 2500;
    }
    private HashSet<uint> CurrentIds()
    {
        var set = new HashSet<uint>();
        uint* ids = SDL_GetGamepads(out int n);
        if (ids != null) { for (int i = 0; i < n; i++) set.Add(ids[i]); SDL_free((IntPtr)ids); }
        return set;
    }

    public bool Init()
    {
        // Keep reading while a game has focus, and let SDL's HIDAPI drivers handle DS4/Switch (gyro + rumble + LED).
        SDL_SetHint("SDL_JOYSTICK_ALLOW_BACKGROUND_EVENTS", "1");
        SDL_SetHint("SDL_JOYSTICK_HIDAPI", "1");
        SDL_SetHint("SDL_JOYSTICK_HIDAPI_PS4", "1");
        SDL_SetHint("SDL_JOYSTICK_HIDAPI_SWITCH", "1");
        SDL_SetHint("SDL_JOYSTICK_ENHANCED_REPORTS", "1");
        SDL_SetHint("SDL_JOYSTICK_RAWINPUT", "1");
        // Windows.Gaming.Input stops delivering input when another app (the game) has focus. Don't use it.
        SDL_SetHint("SDL_JOYSTICK_WGI", "0");
        // Run SDL's device handling on its own thread so raw input keeps flowing in the background.
        SDL_SetHint("SDL_JOYSTICK_THREAD", "1");
        if (!SDL_Init(INIT_GAMEPAD | INIT_JOYSTICK | INIT_SENSOR | INIT_HAPTIC | INIT_EVENTS)) { LastError = Error; return false; }
        SDL_SetGamepadEventsEnabled(false); // we pump manually from the engine thread
        return true;
    }

    public void Scan()
    {
        var list = new List<DeviceInfo>();
        uint* ids = SDL_GetGamepads(out int n);
        if (ids != null)
        {
            for (int i = 0; i < n; i++)
            {
                uint id = ids[i];
                ushort vid = SDL_GetGamepadVendorForID(id), pid = SDL_GetGamepadProductForID(id);
                bool looksVirtual = (vid == 0x045E && pid == 0x028E) || (vid == 0x054C && pid == 0x05C4);
                // While the virtual pad is still being set up, skip new devices that look like it (temporarily, not forever).
                if (IgnorePlayerIndex < 0 && looksVirtual && Environment.TickCount64 < _virtualWindowUntil && !_before.Contains(id)) continue;
                if (IgnorePlayerIndex >= 0 && SDL_GetGamepadPlayerIndexForID(id) == IgnorePlayerIndex) continue;
                var name = Str(SDL_GetGamepadNameForID(id)) ?? "Gamepad";
                var path = Str(SDL_GetGamepadPathForID(id)) ?? $"sdl:{id}";
                list.Add(new DeviceInfo((int)id, name, SDL_GetGamepadVendorForID(id), SDL_GetGamepadProductForID(id), path, false, true, false, false));
            }
            SDL_free((IntPtr)ids);
        }
        bool changed = list.Count != _devices.Count || list.Zip(_devices).Any(z => z.First.Index != z.Second.Index);
        _devices = list;
        if (changed) DevicesChanged?.Invoke();

        if (_pad != IntPtr.Zero && !SDL_GamepadConnected(_pad)) Close();
        // If what we opened turns out to be Hilt's own virtual pad, let go of it.
        if (_pad != IntPtr.Zero && IgnorePlayerIndex >= 0 && SDL_GetGamepadPlayerIndexForID(_openId) == IgnorePlayerIndex) Close();
        if (_xslot >= 0 && _xslot == IgnorePlayerIndex) _xslot = -1;
        if (_pad == IntPtr.Zero && _devices.Count > 0)
        {
            var pick = _devices.FirstOrDefault(d => PreferredPath != null && d.Path == PreferredPath)
                       ?? _devices.FirstOrDefault(d => d.LooksLikeSaber)
                       ?? _devices[0];
            Open(pick);
        }
    }

    public bool Open(DeviceInfo d)
    {
        Close();
        _pad = SDL_OpenGamepad((uint)d.Index);
        if (_pad == IntPtr.Zero) { LastError = Error; return false; }
        _openId = (uint)d.Index;
        _gyro = SDL_GamepadHasSensor(_pad, SensorType.Gyro) && SDL_SetGamepadSensorEnabled(_pad, SensorType.Gyro, true);
        _accel = SDL_GamepadHasSensor(_pad, SensorType.Accel) && SDL_SetGamepadSensorEnabled(_pad, SensorType.Accel, true);
        bool paddles = SDL_GamepadHasButton(_pad, Button.LeftPaddle1) || SDL_GamepadHasButton(_pad, Button.RightPaddle1);
        Current = d with { HasGyro = _gyro, HasPaddles = paddles, HasLed = d.Mode == SaberMode.DS4 };
        // X-input mode: read the slot straight from Windows (works while the game is focused).
        _xslot = -1;
        if (d.Mode == SaberMode.XInput)
        {
            int slot = SDL_GetGamepadPlayerIndexForID((uint)d.Index);
            if (slot is >= 0 and <= 3 && slot != IgnorePlayerIndex) _xslot = slot;
        }
        return true;
    }

    public void Close()
    {
        if (_pad != IntPtr.Zero) SDL_CloseGamepad(_pad);
        _pad = IntPtr.Zero; Current = null; _gyro = _accel = false; _xslot = -1;
    }

    /// <summary>Pumps SDL and fills the state. Returns false if no controller.</summary>
    public bool Poll(ref PadState s, double now)
    {
        SDL_UpdateGamepads();
        if (now - _lastScan > 1.0) { _lastScan = now; Scan(); }
        if (_pad == IntPtr.Zero) return false;

        Btn b = Btn.None;
        void B(Button sb, Btn hb) { if (SDL_GetGamepadButton(_pad, sb)) b |= hb; }
        B(Button.South, Btn.A); B(Button.East, Btn.B); B(Button.West, Btn.X); B(Button.North, Btn.Y);
        B(Button.LeftShoulder, Btn.LB); B(Button.RightShoulder, Btn.RB);
        B(Button.LeftStick, Btn.LS); B(Button.RightStick, Btn.RS);
        B(Button.Back, Btn.Back); B(Button.Start, Btn.Start); B(Button.Guide, Btn.Guide);
        B(Button.DPadUp, Btn.DUp); B(Button.DPadDown, Btn.DDown); B(Button.DPadLeft, Btn.DLeft); B(Button.DPadRight, Btn.DRight);
        B(Button.LeftPaddle1, Btn.P1); B(Button.RightPaddle1, Btn.P2); B(Button.LeftPaddle2, Btn.P3); B(Button.RightPaddle2, Btn.P4);
        B(Button.Misc1, Btn.C); B(Button.Touchpad, Btn.Touch); B(Button.Misc2, Btn.Misc);
        s.Buttons = b;

        if (_xslot >= 0 && _xslot != IgnorePlayerIndex && XInputDirect.Get(_xslot, out var xs))
        {
            XInputDirect.Fill(xs, ref s);
            s.HasMotion = false; s.Time = now;
            return true;
        }

        const float S = 1f / 32767f;
        s.LeftStick = new Vec2(Math.Clamp(SDL_GetGamepadAxis(_pad, Axis.LeftX) * S, -1, 1), -Math.Clamp(SDL_GetGamepadAxis(_pad, Axis.LeftY) * S, -1, 1));
        s.RightStick = new Vec2(Math.Clamp(SDL_GetGamepadAxis(_pad, Axis.RightX) * S, -1, 1), -Math.Clamp(SDL_GetGamepadAxis(_pad, Axis.RightY) * S, -1, 1));
        s.LeftTrigger = Math.Clamp(SDL_GetGamepadAxis(_pad, Axis.LeftTrigger) * S, 0, 1);
        s.RightTrigger = Math.Clamp(SDL_GetGamepadAxis(_pad, Axis.RightTrigger) * S, 0, 1);

        s.HasMotion = _gyro;
        if (_gyro)
        {
            float* g = stackalloc float[3];
            if (SDL_GetGamepadSensorData(_pad, SensorType.Gyro, g, 3))
            {
                const float R2D = 180f / MathF.PI; // SDL gives rad/s
                s.Gyro = new Vec3(g[0] * R2D, g[1] * R2D, g[2] * R2D);
            }
            if (_accel)
            {
                float* a = stackalloc float[3];
                if (SDL_GetGamepadSensorData(_pad, SensorType.Accel, a, 3))
                    s.Accel = new Vec3(a[0] / 9.80665f, a[1] / 9.80665f, a[2] / 9.80665f); // m/s² → g
            }
        }
        s.Time = now;
        return true;
    }

    public void Rumble(float low, float high, uint ms = 100)
    {
        if (_pad == IntPtr.Zero) return;
        SDL_RumbleGamepad(_pad, (ushort)(Math.Clamp(low, 0, 1) * 65535), (ushort)(Math.Clamp(high, 0, 1) * 65535), ms);
    }

    public void SetLed(byte r, byte g, byte b) { if (_pad != IntPtr.Zero) SDL_SetGamepadLED(_pad, r, g, b); }

    public BatteryInfo Battery()
    {
        if (_pad == IntPtr.Zero) return new BatteryInfo(-1, "Disconnected", "-");
        var st = SDL_GetGamepadPowerInfo(_pad, out int pct);
        var conn = SDL_GetGamepadConnectionState(_pad) switch
        {
            ConnectionState.Wired => "Wired", ConnectionState.Wireless => "Wireless (2.4G/BT)", _ => "Unknown",
        };
        return new BatteryInfo(pct, st.ToString(), conn);
    }

    public float GyroRate => _pad != IntPtr.Zero && _gyro ? SDL_GetGamepadSensorDataRate(_pad, SensorType.Gyro) : 0;

    public void Dispose() { Close(); try { SDL_Quit(); } catch { } }
}
