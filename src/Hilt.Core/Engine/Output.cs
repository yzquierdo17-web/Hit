using Hilt.Core.Model;

namespace Hilt.Core.Engine;

/// <summary>What the virtual Xbox/DS4 pad will report this frame.</summary>
public struct OutputPad
{
    public Btn Buttons;   // only XboxMask bits are used
    public Vec2 LeftStick, RightStick;
    public float LeftTrigger, RightTrigger;
}

/// <summary>Where the engine sends its results. The Windows app implements this with ViGEm + SendInput.</summary>
public interface IOutputSink
{
    void SetPad(in OutputPad pad);
    void Key(ushort vk, bool down);
    void MouseButton(int button, bool down);
    void MouseMove(int dx, int dy);
    void Wheel(int notches);
}

/// <summary>Records everything (used by tests and the "Preview" panel).</summary>
public sealed class RecordingSink : IOutputSink
{
    public OutputPad Pad;
    public readonly HashSet<ushort> KeysDown = new();
    public readonly HashSet<int> MouseDown = new();
    public readonly List<string> Log = new();
    public int MouseX, MouseY, WheelTotal;
    public void SetPad(in OutputPad pad) => Pad = pad;
    public void Key(ushort vk, bool down) { if (down) KeysDown.Add(vk); else KeysDown.Remove(vk); Log.Add($"key {vk} {(down ? "down" : "up")}"); }
    public void MouseButton(int b, bool down) { if (down) MouseDown.Add(b); else MouseDown.Remove(b); Log.Add($"mouse {b} {(down ? "down" : "up")}"); }
    public void MouseMove(int dx, int dy) { MouseX += dx; MouseY += dy; }
    public void Wheel(int n) { WheelTotal += n; Log.Add($"wheel {n}"); }
}
