using Hilt.Core.Model;
using static Hilt.Platform.Sdl3;

namespace Hilt.Platform;

public sealed record BatteryInfo(int Percent, string State, string Connection);

/// <summary>Reads the Saber Plus (any mode) through SDL3. Call Poll() from the engine thread only.</summary>
public sealed unsafe class SdlGamepadSource : IDisposable
{
    private IntPtr _pad; private uint _openId;
    private bool _gyro, _accel, _touch;
    private readonly Hilt.Core.Features.TouchGestures _gestures = new();
    /// <summary>Switch to a controller as soon as it's plugged in or paired (v2.2).</summary>
    public bool FollowNew { get; set; } = true;
    private bool _scannedOnce;
    private HashSet<string> _virtualInstances = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> _seenSony = new(StringComparer.OrdinalIgnoreCase);
    private int _xslot = -1;
    /// <summary>XInput slot read directly (0–3), or -1 when SDL is used.</summary>
    public int DirectSlot => _xslot;
    public string Backend => _xslot >= 0 ? $"XInput direct (slot {_xslot + 1})" : _pad != IntPtr.Zero ? "SDL3" : "none";
    private double _lastScan = -10;
    private List<DeviceInfo> _devices = new();
    public IReadOnlyList<DeviceInfo> Devices => _devices;
    public DeviceInfo? Current { get; private set; }
    public string LastError { get; private set; } = "";
    /// <summary>XInput slot (0–3) of Hilt's own virtual Xbox pad, so we never read ourselves back. -1 = none.</summary>
    public int VirtualSlot { get; set; } = -1;
    /// <summary>False while Hilt is still working out which XInput slot its virtual pad landed in.</summary>
    public bool VirtualKnown { get; set; } = true;
    public string? PreferredPath { get; set; }
    public event Action? DevicesChanged;
    private long _rumbleStopTicks;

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
        // 1) Controllers in Switch / DS4 / DualSense / D-input mode come through SDL (gyro, rumble, light).
        uint* ids = SDL_GetGamepads(out int n);
        if (ids != null)
        {
            for (int i = 0; i < n; i++)
            {
                uint id = ids[i];
                ushort vid = SDL_GetGamepadVendorForID(id), pid = SDL_GetGamepadProductForID(id);
                var name = Str(SDL_GetGamepadNameForID(id)) ?? "Gamepad";
                if (DeviceInfo.Classify(vid, pid, name) == SaberMode.XInput) continue; // X-input pads are read directly below
                var path = Str(SDL_GetGamepadPathForID(id)) ?? $"sdl:{id}";
                if (IsOwnVirtual(vid, path)) continue; // Spartan's own virtual DualShock 4 — never read ourselves back
                list.Add(new DeviceInfo((int)id, name, vid, pid, path, false, true, false, false));
            }
            SDL_free((IntPtr)ids);
        }
        // 2) X-input mode controllers: read straight from Windows, skipping Hilt's own virtual pad.
        if (VirtualKnown)
            for (int slot = 0; slot < 4; slot++)
                if (slot != VirtualSlot && XInputDirect.Get(slot, out _))
                    list.Add(new DeviceInfo(-100 - slot, $"X-input controller (slot {slot + 1})", 0x045E, 0x028E, $"xinput:{slot}", false, true, false, false));

        bool changed = list.Count != _devices.Count || list.Zip(_devices).Any(z => z.First.Path != z.Second.Path);
        var newcomer = _scannedOnce && changed ? list.FirstOrDefault(d => _devices.All(o => o.Path != d.Path)) : null;
        _scannedOnce = true;
        _devices = list;
        if (newcomer != null && FollowNew && (Current == null || Current.Path != newcomer.Path))
        {
            PreferredPath = newcomer.Path;
            Open(newcomer);
        }
        if (changed) DevicesChanged?.Invoke();

        if (_pad != IntPtr.Zero && !SDL_GamepadConnected(_pad)) Close();
        if (_xslot >= 0 && (_xslot == VirtualSlot || !VirtualKnown || !XInputDirect.Get(_xslot, out _))) Close();

        if (!IsOpen && _devices.Count > 0)
        {
            var pick = _devices.FirstOrDefault(d => PreferredPath != null && d.Path == PreferredPath)
                       ?? _devices.FirstOrDefault(d => d.LooksLikeSaber)
                       ?? _devices.FirstOrDefault(d => d.Mode is SaberMode.Switch or SaberMode.DS4 or SaberMode.DualSense)
                       ?? _devices.FirstOrDefault(d => d.Path.StartsWith("xinput:"))
                       ?? _devices[0];
            Open(pick);
        }
    }

    public bool Open(DeviceInfo d)
    {
        Close();
        if (d.Path.StartsWith("xinput:") && int.TryParse(d.Path[7..], out int slot))
        {
            if (slot == VirtualSlot || !XInputDirect.Get(slot, out _)) return false;
            _xslot = slot; Current = d;
            return true;
        }
        _pad = SDL_OpenGamepad((uint)d.Index);
        if (_pad == IntPtr.Zero) { LastError = Error; return false; }
        _openId = (uint)d.Index;
        _gyro = SDL_GamepadHasSensor(_pad, SensorType.Gyro) && SDL_SetGamepadSensorEnabled(_pad, SensorType.Gyro, true);
        _accel = SDL_GamepadHasSensor(_pad, SensorType.Accel) && SDL_SetGamepadSensorEnabled(_pad, SensorType.Accel, true);
        bool paddles = SDL_GamepadHasButton(_pad, Button.LeftPaddle1) || SDL_GamepadHasButton(_pad, Button.RightPaddle1);
        _touch = SDL_GetNumGamepadTouchpads(_pad) > 0;
        Current = d with { HasGyro = _gyro, HasPaddles = paddles, HasLed = d.Mode is SaberMode.DS4 or SaberMode.DualSense };
        return true;
    }

    public bool IsOpen => _pad != IntPtr.Zero || _xslot >= 0;

    /// <summary>SDL device path (\\?\HID#VID_054C&PID_05C4#8&abc&0&0000#{guid}) → device instance id (HID\VID_054C&PID_05C4\8&ABC&0&0000).</summary>
    public static string PathToInstance(string path)
    {
        var p = path.StartsWith(@"\\?\") ? path[4..] : path;
        var parts = p.Split('#');
        return parts.Length >= 3 ? $"{parts[0]}\\{parts[1]}\\{parts[2]}".ToUpperInvariant() : p.ToUpperInvariant();
    }

    /// <summary>Spartan's own ViGEm DualShock 4 shows up as a Sony HID pad; recognise it by its place in the device tree.</summary>
    private bool IsOwnVirtual(ushort vid, string path)
    {
        if (vid != 0x054C || !path.StartsWith(@"\\?\", StringComparison.Ordinal)) return false;
        try
        {
            // Ask Windows only when a Sony path shows up that we haven't checked yet (SetupAPI is slow-ish).
            if (_seenSony.Add(path))
                _virtualInstances = XusbDevices.Enumerate().Where(d => d.IsVirtual).Select(d => d.InstanceId).ToHashSet(StringComparer.OrdinalIgnoreCase);
            return _virtualInstances.Contains(PathToInstance(path));
        }
        catch { return false; }
    }

    public void Close()
    {
        if (_pad != IntPtr.Zero) SDL_CloseGamepad(_pad);
        if (_xslot >= 0) XInputDirect.Rumble(_xslot, 0, 0);
        _pad = IntPtr.Zero; Current = null; _gyro = _accel = false; _xslot = -1;
    }

    /// <summary>Pumps SDL and fills the state. Returns false if no controller.</summary>
    public bool Poll(ref PadState s, double now)
    {
        SDL_UpdateGamepads();
        if (now - _lastScan > 1.0) { _lastScan = now; Scan(); }
        if (_xslot >= 0)
        {
            if (_rumbleStopTicks != 0 && Environment.TickCount64 > _rumbleStopTicks) { _rumbleStopTicks = 0; XInputDirect.Rumble(_xslot, 0, 0); }
            if (!XInputDirect.Get(_xslot, out var xs)) { Close(); return false; }
            XInputDirect.Fill(xs, ref s);
            s.HasMotion = false; s.Time = now;
            return true;
        }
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
        if (_touch)
        {
            byte down; float tx, ty, tp;
            bool fing = SDL_GetGamepadTouchpadFinger(_pad, 0, 0, &down, &tx, &ty, &tp) && down != 0;
            b |= _gestures.Feed(fing, tx, ty, (b & Btn.Touch) != 0, now);
        }
        s.Buttons = b;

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
        if (_xslot >= 0)
        {
            XInputDirect.Rumble(_xslot, low, high);
            _rumbleStopTicks = Environment.TickCount64 + ms;
            return;
        }
        if (_pad == IntPtr.Zero) return;
        SDL_RumbleGamepad(_pad, (ushort)(Math.Clamp(low, 0, 1) * 65535), (ushort)(Math.Clamp(high, 0, 1) * 65535), ms);
    }

    public void SetLed(byte r, byte g, byte b) { if (_pad != IntPtr.Zero) SDL_SetGamepadLED(_pad, r, g, b); }

    public BatteryInfo Battery()
    {
        if (_xslot >= 0) return XInputDirect.Battery(_xslot);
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
