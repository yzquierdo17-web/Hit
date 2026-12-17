using System;
using Hilt.Core.Engine;
using Hilt.Core.Model;
using Hilt.Platform;
using Nefarius.ViGEm.Client;
using Nefarius.ViGEm.Client.Targets;
using Nefarius.ViGEm.Client.Targets.DualShock4;
using Nefarius.ViGEm.Client.Targets.Xbox360;

namespace Hilt.App;

/// <summary>Virtual Xbox 360 or DualShock 4 pad via the ViGEmBus driver.</summary>
public sealed class ViGEmPad : IVirtualPad
{
    private static ViGEmClient? _client;
    private readonly IXbox360Controller? _x;
    private readonly IDualShock4Controller? _ds;
    public VirtualPadType Type { get; }
    private int _userIndex = -1; private long _nextTry;
    /// <summary>Windows assigns the XInput slot shortly after connecting, so keep asking until it's known.</summary>
    public int UserIndex
    {
        get
        {
            if (_userIndex < 0 && _x != null && Environment.TickCount64 >= _nextTry)
            {
                _nextTry = Environment.TickCount64 + 250;
                try { _userIndex = _x.UserIndex; } catch { }
            }
            return _userIndex;
        }
    }
    public event Action<float, float>? Rumble;

    public static bool DriverAvailable()
    {
        try { _client ??= new ViGEmClient(); return true; } catch { return false; }
    }

    public ViGEmPad(VirtualPadType type)
    {
        _client ??= new ViGEmClient();
        Type = type;
        if (type == VirtualPadType.DualShock4)
        {
            _ds = _client.CreateDualShock4Controller();
            _ds.AutoSubmitReport = false;
            _ds.FeedbackReceived += (_, e) => Rumble?.Invoke(e.LargeMotor / 255f, e.SmallMotor / 255f);
            _ds.Connect();
        }
        else
        {
            _x = _client.CreateXbox360Controller();
            _x.AutoSubmitReport = false;
            _x.FeedbackReceived += (_, e) => Rumble?.Invoke(e.LargeMotor / 255f, e.SmallMotor / 255f);
            _x.Connect();
            for (int i = 0; i < 20 && UserIndex < 0; i++) System.Threading.Thread.Sleep(25);
        }
    }

    private static short Axis(float v) => (short)Math.Clamp((int)Math.Round(v * 32767f), -32768, 32767);
    private static byte Trig(float v) => (byte)Math.Clamp((int)Math.Round(v * 255f), 0, 255);
    private static byte Ds4Axis(float v) => (byte)Math.Clamp((int)Math.Round(128 + v * 127.5f), 0, 255);

    public void Update(in OutputPad p)
    {
        if (_x != null)
        {
            var b = p.Buttons;
            _x.SetButtonState(Xbox360Button.A, (b & Btn.A) != 0);
            _x.SetButtonState(Xbox360Button.B, (b & Btn.B) != 0);
            _x.SetButtonState(Xbox360Button.X, (b & Btn.X) != 0);
            _x.SetButtonState(Xbox360Button.Y, (b & Btn.Y) != 0);
            _x.SetButtonState(Xbox360Button.LeftShoulder, (b & Btn.LB) != 0);
            _x.SetButtonState(Xbox360Button.RightShoulder, (b & Btn.RB) != 0);
            _x.SetButtonState(Xbox360Button.LeftThumb, (b & Btn.LS) != 0);
            _x.SetButtonState(Xbox360Button.RightThumb, (b & Btn.RS) != 0);
            _x.SetButtonState(Xbox360Button.Back, (b & Btn.Back) != 0);
            _x.SetButtonState(Xbox360Button.Start, (b & Btn.Start) != 0);
            _x.SetButtonState(Xbox360Button.Guide, (b & Btn.Guide) != 0);
            _x.SetButtonState(Xbox360Button.Up, (b & Btn.DUp) != 0);
            _x.SetButtonState(Xbox360Button.Down, (b & Btn.DDown) != 0);
            _x.SetButtonState(Xbox360Button.Left, (b & Btn.DLeft) != 0);
            _x.SetButtonState(Xbox360Button.Right, (b & Btn.DRight) != 0);
            _x.SetAxisValue(Xbox360Axis.LeftThumbX, Axis(p.LeftStick.X));
            _x.SetAxisValue(Xbox360Axis.LeftThumbY, Axis(p.LeftStick.Y));
            _x.SetAxisValue(Xbox360Axis.RightThumbX, Axis(p.RightStick.X));
            _x.SetAxisValue(Xbox360Axis.RightThumbY, Axis(p.RightStick.Y));
            _x.SetSliderValue(Xbox360Slider.LeftTrigger, Trig(p.LeftTrigger));
            _x.SetSliderValue(Xbox360Slider.RightTrigger, Trig(p.RightTrigger));
            _x.SubmitReport();
        }
        else if (_ds != null)
        {
            var b = p.Buttons;
            _ds.SetButtonState(DualShock4Button.Cross, (b & Btn.A) != 0);
            _ds.SetButtonState(DualShock4Button.Circle, (b & Btn.B) != 0);
            _ds.SetButtonState(DualShock4Button.Square, (b & Btn.X) != 0);
            _ds.SetButtonState(DualShock4Button.Triangle, (b & Btn.Y) != 0);
            _ds.SetButtonState(DualShock4Button.ShoulderLeft, (b & Btn.LB) != 0);
            _ds.SetButtonState(DualShock4Button.ShoulderRight, (b & Btn.RB) != 0);
            _ds.SetButtonState(DualShock4Button.ThumbLeft, (b & Btn.LS) != 0);
            _ds.SetButtonState(DualShock4Button.ThumbRight, (b & Btn.RS) != 0);
            _ds.SetButtonState(DualShock4Button.Share, (b & Btn.Back) != 0);
            _ds.SetButtonState(DualShock4Button.Options, (b & Btn.Start) != 0);
            _ds.SetButtonState(DualShock4SpecialButton.Ps, (b & Btn.Guide) != 0);
            _ds.SetButtonState(DualShock4Button.TriggerLeft, p.LeftTrigger > 0.1f);
            _ds.SetButtonState(DualShock4Button.TriggerRight, p.RightTrigger > 0.1f);
            bool u = (b & Btn.DUp) != 0, d = (b & Btn.DDown) != 0, l = (b & Btn.DLeft) != 0, r = (b & Btn.DRight) != 0;
            _ds.SetDPadDirection(
                u && l ? DualShock4DPadDirection.Northwest : u && r ? DualShock4DPadDirection.Northeast :
                d && l ? DualShock4DPadDirection.Southwest : d && r ? DualShock4DPadDirection.Southeast :
                u ? DualShock4DPadDirection.North : d ? DualShock4DPadDirection.South :
                l ? DualShock4DPadDirection.West : r ? DualShock4DPadDirection.East : DualShock4DPadDirection.None);
            _ds.SetAxisValue(DualShock4Axis.LeftThumbX, Ds4Axis(p.LeftStick.X));
            _ds.SetAxisValue(DualShock4Axis.LeftThumbY, Ds4Axis(-p.LeftStick.Y));
            _ds.SetAxisValue(DualShock4Axis.RightThumbX, Ds4Axis(p.RightStick.X));
            _ds.SetAxisValue(DualShock4Axis.RightThumbY, Ds4Axis(-p.RightStick.Y));
            _ds.SetSliderValue(DualShock4Slider.LeftTrigger, Trig(p.LeftTrigger));
            _ds.SetSliderValue(DualShock4Slider.RightTrigger, Trig(p.RightTrigger));
            _ds.SubmitReport();
        }
    }

    public void Dispose()
    {
        try { _x?.Disconnect(); } catch { }
        try { _ds?.Disconnect(); } catch { }
    }
}
