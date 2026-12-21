using System.Runtime.InteropServices;

namespace Hilt.Platform;

/// <summary>
/// Minimal SDL3 bindings (gamepad + sensors). SDL3.dll ships next to Hilt.exe
/// (bootstrap.ps1 / CI download it from the official libsdl-org release).
/// SDL handles X-input, DS4, Switch Pro and generic HID, including the gyro in DS4/Switch mode.
/// </summary>
public static unsafe class Sdl3
{
    private const string Lib = "SDL3";

    public const uint INIT_JOYSTICK = 0x00000200, INIT_HAPTIC = 0x00001000, INIT_GAMEPAD = 0x00002000,
                      INIT_EVENTS = 0x00004000, INIT_SENSOR = 0x00008000;

    public enum Axis { LeftX, LeftY, RightX, RightY, LeftTrigger, RightTrigger }
    public enum Button
    {
        South, East, West, North, Back, Guide, Start, LeftStick, RightStick, LeftShoulder, RightShoulder,
        DPadUp, DPadDown, DPadLeft, DPadRight, Misc1, RightPaddle1, LeftPaddle1, RightPaddle2, LeftPaddle2,
        Touchpad, Misc2, Misc3, Misc4, Misc5, Misc6,
    }
    public enum SensorType { Invalid = -1, Unknown = 0, Accel = 1, Gyro = 2 }
    public enum PowerState { Error = -1, Unknown = 0, OnBattery = 1, NoBattery = 2, Charging = 3, Charged = 4 }
    public enum ConnectionState { Invalid = -1, Unknown = 0, Wired = 1, Wireless = 2 }

    [DllImport(Lib, CallingConvention = CallingConvention.Cdecl)] [return: MarshalAs(UnmanagedType.I1)]
    public static extern bool SDL_Init(uint flags);
    [DllImport(Lib, CallingConvention = CallingConvention.Cdecl)]
    public static extern void SDL_Quit();
    [DllImport(Lib, CallingConvention = CallingConvention.Cdecl)] [return: MarshalAs(UnmanagedType.I1)]
    public static extern bool SDL_SetHint([MarshalAs(UnmanagedType.LPUTF8Str)] string name, [MarshalAs(UnmanagedType.LPUTF8Str)] string value);
    [DllImport(Lib, CallingConvention = CallingConvention.Cdecl)]
    public static extern IntPtr SDL_GetError();
    [DllImport(Lib, CallingConvention = CallingConvention.Cdecl)]
    public static extern void SDL_free(IntPtr mem);

    [DllImport(Lib, CallingConvention = CallingConvention.Cdecl)]
    public static extern uint* SDL_GetGamepads(out int count);
    [DllImport(Lib, CallingConvention = CallingConvention.Cdecl)]
    public static extern IntPtr SDL_GetGamepadNameForID(uint id);
    [DllImport(Lib, CallingConvention = CallingConvention.Cdecl)]
    public static extern IntPtr SDL_GetGamepadPathForID(uint id);
    [DllImport(Lib, CallingConvention = CallingConvention.Cdecl)]
    public static extern ushort SDL_GetGamepadVendorForID(uint id);
    [DllImport(Lib, CallingConvention = CallingConvention.Cdecl)]
    public static extern ushort SDL_GetGamepadProductForID(uint id);
    [DllImport(Lib, CallingConvention = CallingConvention.Cdecl)]
    public static extern int SDL_GetGamepadPlayerIndexForID(uint id);

    [DllImport(Lib, CallingConvention = CallingConvention.Cdecl)]
    public static extern IntPtr SDL_OpenGamepad(uint id);
    [DllImport(Lib, CallingConvention = CallingConvention.Cdecl)]
    public static extern void SDL_CloseGamepad(IntPtr pad);
    [DllImport(Lib, CallingConvention = CallingConvention.Cdecl)] [return: MarshalAs(UnmanagedType.I1)]
    public static extern bool SDL_GamepadConnected(IntPtr pad);
    [DllImport(Lib, CallingConvention = CallingConvention.Cdecl)]
    public static extern void SDL_UpdateGamepads();
    [DllImport(Lib, CallingConvention = CallingConvention.Cdecl)]
    public static extern void SDL_SetGamepadEventsEnabled([MarshalAs(UnmanagedType.I1)] bool enabled);

    [DllImport(Lib, CallingConvention = CallingConvention.Cdecl)]
    public static extern short SDL_GetGamepadAxis(IntPtr pad, Axis axis);
    [DllImport(Lib, CallingConvention = CallingConvention.Cdecl)] [return: MarshalAs(UnmanagedType.I1)]
    public static extern bool SDL_GetGamepadButton(IntPtr pad, Button button);
    [DllImport(Lib, CallingConvention = CallingConvention.Cdecl)] [return: MarshalAs(UnmanagedType.I1)]
    public static extern bool SDL_GamepadHasButton(IntPtr pad, Button button);

    [DllImport(Lib, CallingConvention = CallingConvention.Cdecl)] [return: MarshalAs(UnmanagedType.I1)]
    public static extern bool SDL_GamepadHasSensor(IntPtr pad, SensorType type);
    [DllImport(Lib, CallingConvention = CallingConvention.Cdecl)] [return: MarshalAs(UnmanagedType.I1)]
    public static extern bool SDL_SetGamepadSensorEnabled(IntPtr pad, SensorType type, [MarshalAs(UnmanagedType.I1)] bool enabled);
    [DllImport(Lib, CallingConvention = CallingConvention.Cdecl)] [return: MarshalAs(UnmanagedType.I1)]
    public static extern bool SDL_GetGamepadSensorData(IntPtr pad, SensorType type, float* data, int numValues);
    [DllImport(Lib, CallingConvention = CallingConvention.Cdecl)]
    public static extern float SDL_GetGamepadSensorDataRate(IntPtr pad, SensorType type);

    [DllImport(Lib, CallingConvention = CallingConvention.Cdecl)] [return: MarshalAs(UnmanagedType.I1)]
    public static extern bool SDL_RumbleGamepad(IntPtr pad, ushort low, ushort high, uint durationMs);
    [DllImport(Lib, CallingConvention = CallingConvention.Cdecl)] [return: MarshalAs(UnmanagedType.I1)]
    public static extern bool SDL_SetGamepadLED(IntPtr pad, byte r, byte g, byte b);
    [DllImport(Lib, CallingConvention = CallingConvention.Cdecl)]
    public static extern int SDL_GetNumGamepadTouchpads(IntPtr pad);
    [DllImport(Lib, CallingConvention = CallingConvention.Cdecl)] [return: MarshalAs(UnmanagedType.I1)]
    public static extern bool SDL_GetGamepadTouchpadFinger(IntPtr pad, int touchpad, int finger, byte* down, float* x, float* y, float* pressure);
    [DllImport(Lib, CallingConvention = CallingConvention.Cdecl)]
    public static extern PowerState SDL_GetGamepadPowerInfo(IntPtr pad, out int percent);
    [DllImport(Lib, CallingConvention = CallingConvention.Cdecl)]
    public static extern ConnectionState SDL_GetGamepadConnectionState(IntPtr pad);

    public static string? Str(IntPtr p) => p == IntPtr.Zero ? null : Marshal.PtrToStringUTF8(p);
    public static string Error => Str(SDL_GetError()) ?? "";
}
