using Hilt.Core.Features;
using Hilt.Core.Diagnostics;
using Hilt.Core.Engine;
using Hilt.Core.Model;
using Hilt.Core.Processing;
using Hilt.Core.Profiles;

// Dependency-free test runner: `dotnet run --project src/Hilt.Tests`
int pass = 0, fail = 0;
void T(string name, Action body)
{
    try { body(); pass++; Console.WriteLine($"  ok   {name}"); }
    catch (Exception e) { fail++; Console.WriteLine($"  FAIL {name}: {e.Message}"); }
}
void Eq(float a, float b, float tol = 1e-3f, string? msg = null) { if (MathF.Abs(a - b) > tol) throw new Exception($"{msg} expected {b}, got {a}"); }
void True(bool c, string msg) { if (!c) throw new Exception(msg); }

PadState Pad(Btn b = Btn.None, float lx = 0, float ly = 0, float rx = 0, float ry = 0, float lt = 0, float rt = 0) =>
    new() { Buttons = b, LeftStick = new(lx, ly), RightStick = new(rx, ry), LeftTrigger = lt, RightTrigger = rt };

(MappingEngine e, RecordingSink s) Make(Profile p) { var e = new MappingEngine(); e.SetProfile(p); return (e, new RecordingSink()); }

Console.WriteLine("Sticks");
T("inner deadzone zeroes small input", () =>
{
    var s = new StickSettings { InnerDeadzone = 0.1f, OuterDeadzone = 0 };
    var v = StickProcessor.ApplyDeadzone(new Vec2(0.05f, 0.05f), s);
    Eq(v.Length, 0);
});
T("scaled radial reaches full at edge", () =>
{
    var s = new StickSettings { InnerDeadzone = 0.1f, OuterDeadzone = 0.05f };
    Eq(StickProcessor.ApplyDeadzone(new Vec2(0.95f, 0), s).X, 1f);
    Eq(StickProcessor.ApplyDeadzone(new Vec2(0.525f, 0), s).X, 0.5f, 0.01f);
});
T("anti-deadzone lifts first movement", () =>
{
    var s = new StickSettings { InnerDeadzone = 0.05f, OuterDeadzone = 0, AntiDeadzone = 0.15f };
    var v = StickProcessor.ApplyDeadzone(new Vec2(0.06f, 0), s);
    True(v.X >= 0.15f && v.X < 0.17f, $"got {v.X}");
});
T("square gate gives full diagonal", () =>
{
    var v = StickProcessor.ApplyGate(new Vec2(0.7071f, 0.7071f), Gate.Square);
    Eq(v.X, 1f, 0.01f); Eq(v.Y, 1f, 0.01f);
});
T("8-point custom curve interpolates", () =>
{
    var pts = new[] { 0.05f, 0.1f, 0.2f, 0.3f, 0.45f, 0.6f, 0.8f, 1f };
    Eq(Curves.Piecewise(0.125f, pts), 0.05f);
    Eq(Curves.Piecewise(0.1875f, pts), 0.075f);
    Eq(Curves.Piecewise(1f, pts), 1f);
});
T("eight-way snaps 30° to 45°", () =>
{
    var v = StickProcessor.EightWay(new Vec2(MathF.Cos(0.6f), MathF.Sin(0.6f)));
    Eq(v.X, v.Y, 0.001f);
});
T("anti-shake removes jitter at rest", () =>
{
    var p = new StickProcessor(); var s = new StickSettings { InnerDeadzone = 0, OuterDeadzone = 0, AntiShake = 1f, SnapbackGuard = false };
    var rng = new Random(1); float maxOut = 0;
    for (int i = 0; i < 2000; i++)
    {
        var o = p.Process(new Vec2(0.3f + (float)(rng.NextDouble() - 0.5) * 0.02f, 0), s, 0.001f, i * 0.001);
        if (i > 500) maxOut = Math.Max(maxOut, MathF.Abs(o.X - 0.3f));
    }
    True(maxOut < 0.004f, $"jitter {maxOut}");
});
T("snap-back guard blocks overshoot", () =>
{
    var p = new StickProcessor(); var s = new StickSettings { InnerDeadzone = 0, OuterDeadzone = 0 };
    p.Process(new Vec2(1, 0), s, 0.001f, 0);
    p.Process(new Vec2(0.1f, 0), s, 0.001f, 0.001);
    var o = p.Process(new Vec2(-0.2f, 0), s, 0.001f, 0.002);
    Eq(o.X, 0);
});

Console.WriteLine("Triggers");
T("instant trigger", () =>
{
    var t = new TriggerProcessor(); var s = new TriggerSettings { Instant = true, Threshold = 0.1f };
    Eq(t.Process(0.05f, s).value, 0); Eq(t.Process(0.12f, s).value, 1);
});
T("hair trigger maxes early", () =>
{
    var t = new TriggerProcessor(); var s = new TriggerSettings { Deadzone = 0, MaxAt = 0.5f };
    Eq(t.Process(0.5f, s).value, 1); Eq(t.Process(0.25f, s).value, 0.5f);
});
T("rapid trigger re-fires without full release", () =>
{
    var t = new TriggerProcessor(); var s = new TriggerSettings { Rapid = true, RapidDistance = 0.05f, Deadzone = 0.02f };
    True(t.Process(0.3f, s).pressed, "press");
    True(!t.Process(0.22f, s).pressed, "lift 0.08 releases");
    True(t.Process(0.28f, s).pressed, "push 0.06 re-presses");
});

Console.WriteLine("Mapping");
T("default passthrough", () =>
{
    var (e, s) = Make(new Profile());
    e.Update(Pad(Btn.A | Btn.DUp, lx: 1, rt: 1), 0, s);
    True(s.Pad.Buttons.HasFlag(Btn.A) && s.Pad.Buttons.HasFlag(Btn.DUp), "buttons");
    Eq(s.Pad.LeftStick.X, 1); Eq(s.Pad.RightTrigger, 1);
});
T("back paddle maps to A and does not leak P1", () =>
{
    var (e, s) = Make(Presets.CallOfDuty());
    e.Update(Pad(Btn.P1), 0, s);
    True(s.Pad.Buttons == Btn.A, $"got {s.Pad.Buttons}");
});
T("hold vs tap", () =>
{
    var p = new Profile(); p.Map[Btn.P2] = new ButtonMap { Tap = ActionBinding.Pad(Btn.B), Hold = ActionBinding.Pad(Btn.DUp), HoldTime = 0.3f };
    var (e, s) = Make(p);
    e.Update(Pad(Btn.P2), 0, s); True(s.Pad.Buttons == 0, "nothing yet");
    e.Update(Pad(), 0.1, s); True(s.Pad.Buttons == Btn.B, "tap pulse");
    e.Update(Pad(), 0.2, s); True(s.Pad.Buttons == 0, "pulse ends");
    e.Update(Pad(Btn.P2), 1.0, s); e.Update(Pad(Btn.P2), 1.35, s); True(s.Pad.Buttons == Btn.DUp, "hold");
    e.Update(Pad(), 1.4, s); True(s.Pad.Buttons == 0, "release");
});
T("double tap", () =>
{
    var p = new Profile(); p.Map[Btn.M1] = new ButtonMap { Tap = ActionBinding.Pad(Btn.X), DoubleTap = ActionBinding.Pad(Btn.Y) };
    var (e, s) = Make(p);
    e.Update(Pad(Btn.M1), 0, s); e.Update(Pad(), 0.05, s); e.Update(Pad(Btn.M1), 0.1, s);
    True(s.Pad.Buttons == Btn.Y, $"double {s.Pad.Buttons}");
    e.Update(Pad(), 0.15, s);
    e.Update(Pad(Btn.M1), 1, s); e.Update(Pad(), 1.05, s); e.Update(Pad(), 1.2, s); e.Update(Pad(), 1.31, s);
    True(s.Pad.Buttons == Btn.X, $"single {s.Pad.Buttons}");
});
T("turbo pulses", () =>
{
    var p = new Profile(); p.Map[Btn.A] = new ButtonMap { Tap = ActionBinding.Pad(Btn.A), TurboHz = 10 };
    var (e, s) = Make(p); int on = 0, edges = 0; bool prev = false;
    for (int i = 0; i <= 1000; i++) { e.Update(Pad(Btn.A), i * 0.001, s); bool b = s.Pad.Buttons.HasFlag(Btn.A); if (b) on++; if (b && !prev) edges++; prev = b; }
    True(edges >= 10 && edges <= 11, $"edges {edges}"); True(on > 400 && on < 600, $"on {on}");
});
T("toggle", () =>
{
    var p = new Profile(); p.Map[Btn.LS] = new ButtonMap { Tap = ActionBinding.Pad(Btn.LS), Toggle = true };
    var (e, s) = Make(p);
    e.Update(Pad(Btn.LS), 0, s); e.Update(Pad(), 0.1, s); True(s.Pad.Buttons == Btn.LS, "on");
    e.Update(Pad(Btn.LS), 0.2, s); e.Update(Pad(), 0.3, s); True(s.Pad.Buttons == 0, "off");
});
T("keyboard output + release", () =>
{
    var p = new Profile(); p.Map[Btn.P1] = new ButtonMap { Tap = ActionBinding.Key(0x11, 0x43) };
    var (e, s) = Make(p);
    e.Update(Pad(Btn.P1), 0, s); True(s.KeysDown.SetEquals(new ushort[] { 0x11, 0x43 }), "down");
    e.Update(Pad(), 0.01, s); True(s.KeysDown.Count == 0, "up");
});
T("shift layer", () =>
{
    var p = new Profile();
    p.Map[Btn.M2] = new ButtonMap { Tap = new ActionBinding { Kind = ActionKind.Layer, Layer = 1 } };
    p.Layers.Add(new Layer { Map = { [Btn.A] = new ButtonMap { Tap = ActionBinding.Pad(Btn.Y) } } });
    var (e, s) = Make(p);
    e.Update(Pad(Btn.A), 0, s); True(s.Pad.Buttons == Btn.A, "base");
    e.Update(Pad(Btn.A | Btn.M2), 0.01, s); True(s.Pad.Buttons == Btn.Y, $"layer {s.Pad.Buttons}");
});
T("trigger remap suppresses analog", () =>
{
    var p = new Profile(); p.Map[Btn.LTDigital] = new ButtonMap { Tap = new ActionBinding { Kind = ActionKind.MouseButton, MouseButton = 2 } };
    var (e, s) = Make(p);
    e.Update(Pad(lt: 1), 0, s); Eq(s.Pad.LeftTrigger, 0); True(s.MouseDown.Contains(2), "rmb");
});
T("button can press a trigger", () =>
{
    var p = new Profile(); p.Map[Btn.P1] = new ButtonMap { Tap = new ActionBinding { Kind = ActionKind.Button, RightTrigger = 1 } };
    var (e, s) = Make(p); e.Update(Pad(Btn.P1), 0, s); Eq(s.Pad.RightTrigger, 1);
});
T("macro runs its timeline", () =>
{
    var p = Presets.CallOfDuty(); p.Map[Btn.P3] = new ButtonMap { Tap = new ActionBinding { Kind = ActionKind.Macro, Macro = "Slide cancel" } };
    var (e, s) = Make(p); var seen = new List<Btn>();
    for (int i = 0; i < 400; i++) { e.Update(Pad(i < 20 ? Btn.P3 : Btn.None), i * 0.001, s); if (seen.Count == 0 || seen[^1] != s.Pad.Buttons) seen.Add(s.Pad.Buttons); }
    var str = string.Join(",", seen);
    True(str == "B,None,B,None,A,None", str);
});
T("left stick to WASD", () =>
{
    var p = new Profile { LeftStick = { Output = StickOutput.Wasd } };
    var (e, s) = Make(p); e.Update(Pad(ly: 1), 0, s);
    True(s.KeysDown.Contains(0x57), "W"); Eq(s.Pad.LeftStick.Y, 0);
});
T("right stick to mouse", () =>
{
    var p = new Profile { RightStick = { Output = StickOutput.Mouse, MouseSpeed = 1000 } };
    var (e, s) = Make(p);
    for (int i = 0; i <= 100; i++) e.Update(Pad(rx: 1), i * 0.01, s);
    True(s.MouseX > 900 && s.MouseX < 1100, $"x {s.MouseX}");
});
T("no-diagonal D-pad", () =>
{
    var (e, s) = Make(new Profile { DPadNoDiagonals = true });
    e.Update(Pad(Btn.DUp | Btn.DRight), 0, s); True(s.Pad.Buttons == Btn.DUp, $"{s.Pad.Buttons}");
});

Console.WriteLine("Gyro");
T("gyro to stick while LT held", () =>
{
    var p = new Profile { Gyro = { Output = GyroOutput.RightStick, Activation = GyroActivation.WhileHeld, ActivationButton = Btn.LTDigital, Space = GyroSpace.Local, SmoothBelow = 0, Tightening = 0, AutoCalibrate = false } };
    var (e, s) = Make(p);
    var pad = Pad(); pad.HasMotion = true; pad.Gyro = new Vec3(0, -90, 0); pad.Accel = new Vec3(0, 1, 0);
    e.Update(pad, 0, s); Eq(s.Pad.RightStick.X, 0);
    pad.LeftTrigger = 1; e.Update(pad, 0.001, s);
    True(s.Pad.RightStick.X > 0.5f, $"x {s.Pad.RightStick.X}");
});
T("gyro mouse keeps sub-pixel motion", () =>
{
    var g = new GyroProcessor(); var st = new GyroSettings { MouseSensitivity = 1f };
    int total = 0; for (int i = 0; i < 1000; i++) total += g.ToMouse(new Vec2(10f, 0), st, 0.001f).dx;
    True(total >= 9 && total <= 10, $"total {total}");
});
T("calibration learns bias", () =>
{
    var g = new GyroProcessor(); var st = new GyroSettings { AutoCalibrate = false };
    g.BeginCalibration();
    for (int i = 0; i < 100; i++) g.Observe(new PadState { HasMotion = true, Gyro = new Vec3(1.5f, -0.5f, 0.2f), Accel = new Vec3(0, 1, 0) }, st, i * 0.001);
    g.EndCalibration(); Eq(g.Bias.X, 1.5f); Eq(g.Bias.Y, -0.5f);
});
T("flick stick turns 90° on a right flick", () =>
{
    var f = new FlickStick(); var st = new FlickStickSettings { Enabled = true, PixelsPer360 = 3600, FlickTime = 0.1f };
    int total = 0; for (int i = 0; i < 200; i++) total += f.Step(new Vec2(1, 0), st, 0.001f);
    True(Math.Abs(total - 900) <= 1, $"px {total}");
});

Console.WriteLine("Profiles + diagnostics");
T("profile JSON round-trip", () =>
{
    var p = Presets.CallOfDuty();
    var json = ProfileStore.Serialize(p);
    var back = ProfileStore.Deserialize(json)!;
    True(back.Map[Btn.P1].Tap.Buttons == Btn.A, "map");
    True(back.Macros[0].Steps.Count == 5, "macro");
    True(json.Contains("\"P1\""), "readable keys");
});
T("store saves presets and matches games", () =>
{
    var dir = Path.Combine(Path.GetTempPath(), "hilt-test-" + Guid.NewGuid());
    var st = new ProfileStore(dir); st.Load();
    True(st.Profiles.Count >= 6, "presets"); True(st.Profiles[0].Name == "Default", "default first");
    True(st.ForProcess(@"C:\Games\cod.exe")?.Name.StartsWith("Call of Duty") == true, "cod");
    True(st.ForProcess("DeltaForceClient-Win64-Shipping.exe")?.Name == "Delta Force", "df");
    True(st.ForProcess("notepad.exe") is null, "none");
    var st2 = new ProfileStore(dir); st2.Load(); True(st2.Profiles.Count == st.Profiles.Count, "reload");
    st2.Delete(st2.Profiles.First(x => x.Name == "Racing"));
    var st3 = new ProfileStore(dir); st3.Load(); True(st3.Profiles.All(x => x.Name != "Racing"), "deleted preset stays deleted");
    File.WriteAllLines(Path.Combine(dir, ".presets"), new[] { "Default" });
    File.Delete(st3.PathFor("Delta Force"));
    var st4 = new ProfileStore(dir); st4.Load(); True(st4.Profiles.Any(x => x.Name == "Delta Force"), "new preset added on update");
    Directory.Delete(dir, true);
});
T("polling meter reads 1000 Hz", () =>
{
    var m = new PollingMeter(); for (int i = 0; i < 1500; i++) m.Sample(i * 0.001);
    True(Math.Abs(m.Hz - 1000) < 5, $"{m.Hz}");
});
T("stick analyzer: perfect circle ~0% error and drift detection", () =>
{
    var a = new StickAnalyzer();
    for (int i = 0; i < 3600; i++) { float t = i * MathF.PI / 180; a.Add(new Vec2(MathF.Cos(t), MathF.Sin(t))); }
    for (int i = 0; i < 200; i++) a.Add(new Vec2(0.03f, -0.01f));
    Eq(a.CircularityErrorPercent(), 0, 0.5f); Eq(a.RestCenter().X, 0.03f);
    True(a.SuggestedDeadzone() > 0.03f, "dz");
});
T("button bounce detection", () =>
{
    var b = new ButtonTester();
    b.Add(Btn.A, 0); b.Add(Btn.None, 0.05); b.Add(Btn.A, 0.055); b.Add(Btn.None, 0.2);
    True(b.Presses[Btn.A] == 2 && b.Bounces[Btn.A] == 1, "bounce");
});
T("mode detection", () =>
{
    True(DeviceInfo.Classify(0x057E, 0x2009, "") == SaberMode.Switch, "switch");
    True(DeviceInfo.Classify(0x054C, 0x05C4, "") == SaberMode.DS4, "ds4");
    True(DeviceInfo.Classify(0x045E, 0x028E, "") == SaberMode.XInput, "x");
});

T("macro script parse/format round-trip", () =>
{
    var steps = MacroScript.Parse("tap B 40; wait 90\nkey F13 30 # comment\nkeydown Shift; stick R 0.5 -1 120", out var errs);
    True(errs.Count == 0, string.Join(";", errs)); True(steps.Count == 5, $"{steps.Count}");
    True(steps[2].Key == 0x7C, "F13"); Eq(steps[4].Y, -1);
    var again = MacroScript.Parse(MacroScript.Format(steps), out var e2);
    True(e2.Count == 0 && again.Count == 5, "round trip");
    MacroScript.Parse("jump A", out var e3); True(e3.Count == 1, "error reported");
});
T("key combo parse", () => { var k = KeyNames.ParseCombo("Ctrl+Shift+S"); True(k.SequenceEqual(new ushort[] { 0x11, 0x10, 0x53 }), "combo"); });
T("HidHide instance path", () =>
{
    var p = Hilt.Platform.HidHide.InstancePath(@"\\?\hid#vid_057e&pid_2009#7&1a2b&0&0000#{4d1e55b2-f16f-11cf-88cb-001111000030}");
    True(p == @"HID\VID_057E&PID_2009\7&1A2B&0&0000", p ?? "null");
});

Console.WriteLine("v1.1");
T("aim slowdown scales right stick while LT held", () =>
{
    var p = new Profile { AimSlowdown = { Enabled = true, Scale = 0.5f, Blend = 0 }, RightStick = { InnerDeadzone = 0, OuterDeadzone = 0 } };
    var (e, s) = Make(p);
    e.Update(Pad(rx: 1), 0, s); Eq(s.Pad.RightStick.X, 1);
    e.Update(Pad(rx: 1, lt: 1), 0.01, s); Eq(s.Pad.RightStick.X, 0.5f);
});
T("ramp-up builds speed over time", () =>
{
    var sp = new StickProcessor(); var st = new StickSettings { InnerDeadzone = 0, OuterDeadzone = 0, RampTime = 0.2f, RampStart = 0.5f, SnapbackGuard = false };
    sp.Process(new Vec2(0, 0), st, 0.01f, 0);
    Eq(sp.Process(new Vec2(1, 0), st, 0.01f, 0.0).X, 0.5f, 0.01f);
    Eq(sp.Process(new Vec2(1, 0), st, 0.01f, 0.1).X, 0.75f, 0.01f);
    Eq(sp.Process(new Vec2(1, 0), st, 0.01f, 0.3).X, 1f, 0.01f);
});
T("quick menu: hold opens, d-pad navigates, game gets neutral pad", () =>
{
    var p = new Profile(); p.Map[Btn.Guide] = new ButtonMap { Tap = new ActionBinding { Kind = ActionKind.Overlay } };
    var (e, s) = Make(p); var navs = new List<MenuNav>(); e.MenuNavigate += navs.Add;
    e.Update(Pad(Btn.Guide), 0, s); True(e.MenuOpen, "open");
    e.Update(Pad(Btn.Guide | Btn.DDown, lx: 1), 0.01, s); e.Update(Pad(Btn.Guide), 0.02, s); e.Update(Pad(Btn.Guide | Btn.DRight), 0.03, s);
    True(navs.SequenceEqual(new[] { MenuNav.Down, MenuNav.Right }), string.Join(",", navs));
    True(s.Pad.Buttons == 0 && s.Pad.LeftStick.X == 0, "neutral");
    e.Update(Pad(), 0.04, s); True(!e.MenuOpen, "closed");
    var m = new QuickMenu(); int v = 0; m.Items.Add(new("A", () => "a", d => v += d)); m.Items.Add(new("B", () => "b", d => v += 10 * d));
    m.Navigate(MenuNav.Down); m.Navigate(MenuNav.Right); True(v == 10, $"{v}");
});
T("share code round-trip and strips calibration", () =>
{
    var p = Presets.CallOfDuty(); p.Gyro.Bias = new Vec3(1, 2, 3);
    var code = ShareCode.Encode(p); True(code.StartsWith("HILT1:") && code.Length < 3000, $"len {code.Length}");
    var back = ShareCode.Decode(code); True(back.Name == p.Name && back.Map[Btn.P1].Tap.Buttons == Btn.A, "content"); Eq(back.Gyro.Bias.X, 0);
    try { ShareCode.Decode("hello"); True(false, "should throw"); } catch (FormatException) { }
});
T("undo, revert and diff", () =>
{
    var p = Presets.Default(); var h = new ProfileHistory(); h.MarkSaved(p);
    h.Push(p); p.RightStick.InnerDeadzone = 0.2f; True(h.IsDirty(p), "dirty");
    var d = ProfileHistory.Diff(h.Saved, ProfileStore.Serialize(p)); True(d.Count == 1 && d[0].StartsWith("RightStick.InnerDeadzone"), string.Join(";", d));
    Eq(h.Undo()!.RightStick.InnerDeadzone, 0.04f); Eq(h.Revert()!.RightStick.InnerDeadzone, 0.04f);
});
T("recording replays through two profiles", () =>
{
    var r = new InputRecording(); for (int i = 0; i < 100; i++) r.Add(new PadState { Time = i * 0.001, RightStick = new Vec2(0.5f, 0) });
    var a = r.Replay(new Profile()); var b = r.Replay(new Profile { RightStick = { Sensitivity = 2f } });
    True(b[^1].RightStick.X > a[^1].RightStick.X * 1.5f, $"{a[^1].RightStick.X} {b[^1].RightStick.X}");
    var back = InputRecording.FromCsv(r.ToCsv()); True(back.Frames.Count == 100, "csv");
});
T("latency meter", () => { var m = new LatencyMeter(); for (int i = 1; i <= 100; i++) m.Add(i * 0.01); Eq((float)m.Average, 0.505f); Eq((float)m.P99, 0.99f); });
T("capture diff finds changed byte", () =>
{
    var a = CaptureDiff.Parse("# x\n 1.0  01 FF 00\n 2.0  01 FF 00"); var b = CaptureDiff.Parse(" 1.0  01 00 00");
    var d = CaptureDiff.Compare(a, b); True(d.Count == 1 && d[0].Contains("byte   1"), string.Join(";", d));
});
T("DualSense + brand detection", () =>
{
    True(DeviceInfo.Classify(0x054C, 0x0CE6, "") == SaberMode.DualSense, "ds");
    True(DeviceInfo.BrandOf(0, "Leadjoy Saber Plus") == Brand.LeadjoySaber, "saber");
    True(DeviceInfo.BrandOf(0x3537, "") == Brand.GameSir, "gamesir");
});
T("presets include new profiles", () => True(Presets.All().Count() == 14, $"{Presets.All().Count()}"));

T("phone remote: page, PIN, state, actions, lockout", () =>
{
    var dir = Path.Combine(Path.GetTempPath(), "hilt-remote-" + Guid.NewGuid());
    var store = new ProfileStore(dir); store.Load();
    var settings = new AppSettings { RemoteEnabled = true, RemotePort = 47899, RemotePin = "123456" };
    var rt = new Hilt.Platform.HiltRuntime(settings, store, _ => null);
    using var srv = new Hilt.Platform.RemoteServer(rt); srv.Start();
    using var http = new HttpClient { BaseAddress = new Uri("http://127.0.0.1:47899") };
    True(http.GetStringAsync("/").Result.Contains("Spartan remote"), "page");
    True((int)http.GetAsync("/api/state").Result.StatusCode == 401, "no pin rejected");
    var req = new HttpRequestMessage(HttpMethod.Get, "/api/state"); req.Headers.Add("X-Pin", "123456");
    var json = http.SendAsync(req).Result.Content.ReadAsStringAsync().Result;
    True(json.Contains("\"profiles\"") && json.Contains("Call of Duty"), json[..Math.Min(200, json.Length)]);
    var act = new HttpRequestMessage(HttpMethod.Post, "/api/do?action=auto"); act.Headers.Add("X-Pin", "123456");
    bool before = settings.AutoSwitchProfiles; http.SendAsync(act).Wait(); True(settings.AutoSwitchProfiles != before, "toggle");
    for (int i = 0; i < 5; i++) { var bad = new HttpRequestMessage(HttpMethod.Get, "/api/state"); bad.Headers.Add("X-Pin", "000000"); http.SendAsync(bad).Wait(); }
    var good = new HttpRequestMessage(HttpMethod.Get, "/api/state"); good.Headers.Add("X-Pin", "123456");
    True((int)http.SendAsync(good).Result.StatusCode == 429, "locked out after 5 bad PINs");
    Directory.Delete(dir, true);
});

T("aim assist review flags problems and Tune fixes them", () =>
{
    var p = new Profile { RightStick = { InnerDeadzone = 0.12f, Curve = CurveKind.Exponential, AntiShake = 5 }, Gyro = { Output = GyroOutput.Mouse }, FlickStick = { Enabled = true } };
    var bad = AimAssist.Review(p).Count(c => !c.Ok); True(bad >= 5, $"bad {bad}");
    AimAssist.Tune(p, gameRightMin: 0.05f);
    var still = AimAssist.Review(p).Where(c => !c.Ok).Select(c => c.Text).ToList(); True(still.Count == 0, string.Join(" | ", still));
    Eq(p.RightStick.AntiDeadzone, 0.06f);
});
T("Warzone preset passes the aim assist review", () =>
{
    var still = AimAssist.Review(AimAssist.WarzonePreset()).Where(c => !c.Ok).Select(c => c.Text).ToList(); True(still.Count == 0, string.Join(" | ", still));
    foreach (var pr in Presets.All().Where(x => x.Name.Contains("Call of Duty") || x.Name.Contains("CoD")))
    { var w = AimAssist.Review(pr).Where(c => !c.Ok).Select(c => c.Text).ToList(); True(w.Count == 0, pr.Name + ": " + string.Join(" | ", w)); }
});

T("competitive preset: perfect aim-assist score, tiny movements reach the game", () =>
{
    var p = AimAssist.CompetitivePreset();
    True(AimAssist.Score(p) == 100, $"score {AimAssist.Score(p)}");
    var (e, s) = Make(p);
    e.Update(Pad(rx: 0.03f), 0, s); True(s.Pad.RightStick.X > 0 && s.Pad.RightStick.X < 0.03f, $"tiny input passes: {s.Pad.RightStick.X}");
    e.Update(Pad(lt: 0.4f), 0.01, s); Eq(s.Pad.LeftTrigger, 1f);
    e.Update(Pad(rt: 0.05f), 0.02, s); Eq(s.Pad.RightTrigger, 1f);
    True(AimAssist.Score(new Profile { RightStick = { InnerDeadzone = 0.2f, Curve = CurveKind.Aggressive } }) < 100, "bad profile scores lower");
});
T("tracking meter", () =>
{
    var m = new TrackingMeter();
    for (int i = 0; i < 100; i++)
        m.Add(i * 0.01, new PadState { LeftTrigger = 1 }, new OutputPad { RightStick = new Vec2(i % 2 == 0 ? 0.01f : 0, 0) });
    Eq((float)m.TrackingWhileAimingPercent, 50f, 0.5f); Eq(m.SmallestSent, 0.01f);
});

Console.WriteLine("v1.4");
T("precision mode toggles and scales right stick", () =>
{
    var p = new Profile { RightStick = { InnerDeadzone = 0, OuterDeadzone = 0 }, Precision = { Scale = 0.5f, Exponent = 1f } };
    p.Map[Btn.M2] = new ButtonMap { Tap = new ActionBinding { Kind = ActionKind.PrecisionToggle } };
    var (e, s) = Make(p);
    e.Update(Pad(rx: 1), 0, s); Eq(s.Pad.RightStick.X, 1);
    e.Update(Pad(Btn.M2, rx: 1), 0.01, s); e.Update(Pad(rx: 1), 0.02, s); Eq(s.Pad.RightStick.X, 0.5f); True(e.PrecisionOn, "on");
    e.Update(Pad(Btn.M2, rx: 1), 0.03, s); e.Update(Pad(rx: 1), 0.04, s); Eq(s.Pad.RightStick.X, 1); True(!e.PrecisionOn, "off");
    True(!s.Pad.Buttons.HasFlag(Btn.RS), "M2 doesn't leak");
});
T("drift watch warns only when resting offset nears deadzone", () =>
{
    var d = new DriftWatch(); var p = new Profile { RightStick = { InnerDeadzone = 0.03f } };
    for (int i = 0; i < 3000; i++) d.Add(new PadState { RightStick = new Vec2(0.01f, 0), LeftStick = new Vec2(0, 0.005f) }, i * 0.01);
    True(d.HasData && d.Check(p).Count == 0, "small rest ok");
    var d2 = new DriftWatch();
    for (int i = 0; i < 3000; i++) d2.Add(new PadState { RightStick = new Vec2(0.028f, 0) }, i * 0.01);
    var w = d2.Check(p); True(w.Count == 1 && w[0].StartsWith("Right"), string.Join(";", w));
    var d3 = new DriftWatch(); // moving sticks are ignored
    for (int i = 0; i < 3000; i++) d3.Add(new PadState { RightStick = new Vec2(0.1f * MathF.Sin(i), 0) }, i * 0.01);
    True(!d3.HasData, "moving ignored");
});
T("session tracker builds a match report", () =>
{
    var t = new SessionTracker { GoneTimeout = 5 }; MatchReport? got = null; t.Finished += r => got = r;
    for (int i = 0; i < 9000; i++)
    {
        double now = i * 0.01; bool aim = (i / 100) % 2 == 0;
        t.Add(now, true, "cod.exe", "Comp", new PadState { LeftTrigger = aim ? 1 : 0, RightTrigger = (i % 50) < 10 ? 1 : 0 }, new OutputPad { RightStick = new Vec2(aim && i % 4 != 0 ? 0.05f : 0, 0) });
    }
    for (int i = 0; i < 700; i++) t.Add(90 + i * 0.01, false, null, "Comp", default, default);
    True(got != null, "finished"); Eq((float)got!.AimPercent, 50f, 1f); Eq((float)got.TrackingPercent, 75f, 1f);
    True(got.AdsCount == 45 && got.Shots == 180, $"{got.AdsCount} {got.Shots}"); True(got.Minutes >= 1.4, $"{got.Minutes}");
    var path = Path.Combine(Path.GetTempPath(), "hilt-rep-" + Guid.NewGuid() + ".jsonl");
    ReportStore.Append(got, path); ReportStore.Append(got, path); True(ReportStore.Load(path).Count == 2, "store"); File.Delete(path);
    True(ReportStore.Coach(new[] { got }).Count > 0, "coach");
});
T("Equalizer APO config is valid and never clips", () =>
{
    var p = AudioPresets.All().First(x => x.Name.StartsWith("Warzone")); p.FootstepBoost = 2;
    var cfg = p.ToApoConfig();
    True(cfg.Contains("Preamp: -5.5 dB") && cfg.Contains("Filter 1: ON HP Fc 45 Hz") && cfg.Contains("ON PK Fc 3300 Hz Gain 5.0 dB Q 1.00"), cfg);
    True(!cfg.Contains(","), "invariant culture");
});
T("version compare + release parse", () =>
{
    True(Versions.IsNewer("v1.4.0", new Version(1, 3, 0, 0)), "newer"); True(!Versions.IsNewer("v1.3.0", new Version(1, 3, 0)), "same");
    True(!Versions.IsNewer("1.2.9", new Version(1, 3, 0)), "older"); True(Versions.Parse("v2.0.1-beta") == new Version(2, 0, 1), "suffix");
    var r = Versions.ParseRelease("{\"tag_name\":\"v1.4.0\",\"body\":\"notes\",\"html_url\":\"https://x\",\"assets\":[{\"name\":\"Hilt-win-x64.zip\",\"browser_download_url\":\"https://z\"},{\"name\":\"Hilt-setup.exe\",\"browser_download_url\":\"https://s\"}]}");
    True(r.ZipUrl == "https://z" && r.InstallerUrl == "https://s" && r.Tag == "v1.4.0", "release");
});
T("backup and restore profiles", () =>
{
    var dir = Path.Combine(Path.GetTempPath(), "hilt-bk-" + Guid.NewGuid()); var prof = Path.Combine(dir, "p"); var bk = Path.Combine(dir, "b");
    var st = new ProfileStore(prof); st.Load(); int n = st.Profiles.Count;
    var zip = Backups.Create(prof, Path.Combine(dir, "none.json"), bk);
    foreach (var f in Directory.GetFiles(prof, "*.json")) File.Delete(f);
    True(Backups.Restore(zip, prof) == n, "restored all"); True(Backups.Bundle(st.Profiles).Contains("Competitive"), "bundle");
    Directory.Delete(dir, true);
});

T("stream overlay: local page + state, phone API stays off", () =>
{
    var dir = Path.Combine(Path.GetTempPath(), "hilt-ov-" + Guid.NewGuid());
    var store = new ProfileStore(dir); store.Load();
    var settings = new AppSettings { OverlayEnabled = true, RemoteEnabled = false, RemotePort = 47898 };
    var rt = new Hilt.Platform.HiltRuntime(settings, store, _ => null);
    using var srv = new Hilt.Platform.RemoteServer(rt); srv.Start();
    using var http = new HttpClient { BaseAddress = new Uri("http://127.0.0.1:47898") };
    True(http.GetStringAsync("/overlay").Result.Contains("canvas"), "page");
    var st = http.GetStringAsync("/overlay/state").Result; True(st.StartsWith("{\"lx\":0") && System.Text.Json.JsonDocument.Parse(st) != null, st);
    True((int)http.GetAsync("/api/state").Result.StatusCode == 404, "remote api off");
    Directory.Delete(dir, true);
});

Console.WriteLine("v1.5");
T("weapon presets scale the right stick and cycle", () =>
{
    var p = new Profile { RightStick = { InnerDeadzone = 0, OuterDeadzone = 0 } };
    p.Map[Btn.M1] = new ButtonMap { Tap = new ActionBinding { Kind = ActionKind.WeaponNext } };
    var (e, s) = Make(p);
    e.Update(Pad(rx: 0.5f), 0, s); Eq(s.Pad.RightStick.X, 0.5f);
    for (int i = 0; i < 4; i++) { e.Update(Pad(Btn.M1, rx: 0.5f), 0.01 + i * 0.02, s); e.Update(Pad(rx: 0.5f), 0.02 + i * 0.02, s); }
    True(e.ActiveWeapon!.Name == "Sniper", e.ActiveWeapon.Name);
    Eq(s.Pad.RightStick.X, MathF.Pow(0.5f, 1.35f) * 0.6f, 0.002f);
    e.StepWeapon(-3); True(e.ActiveWeapon!.Name == "SMG", e.ActiveWeapon.Name);
    True(ProfileStore.Deserialize(ProfileStore.Serialize(p))!.Weapons.Count == 6, "saved");
});
T("haptic shots: pulse on pull, then at repeat rate, stop on release", () =>
{
    var h = new HapticShots(); var st = new HapticShotSettings { Enabled = true, RepeatHz = 10 };
    int n = 0; for (int i = 0; i <= 1000; i++) if (h.Step(st, i < 500 ? 1f : 0f, i * 0.001)) n++;
    True(n == 5, $"{n}");
    st.RepeatHz = 0; var h2 = new HapticShots(); n = 0; for (int i = 0; i <= 1000; i++) if (h2.Step(st, 1f, i * 0.001)) n++;
    True(n == 1, $"single {n}");
    st.Enabled = false; True(!new HapticShots().Step(st, 1f, 0), "off");
});
T("community feed parses and drops bad codes", () =>
{
    var good = ShareCode.Encode(AimAssist.CompetitivePreset());
    var json = "[{\"name\":\"A\",\"code\":\"" + good + "\"},{\"name\":\"B\",\"code\":\"HILT1:broken\"}]";
    var list = Community.Parse(json); True(list.Count == 1 && list[0].Name == "A", $"{list.Count}");
});

T("report rate analysis", () =>
{
    var t = Enumerable.Range(0, 5000).Select(i => i * 0.001).ToList();
    var r = ReportRate.Analyze(t); Eq((float)r.AverageHz, 1000, 2); Eq((float)r.PeakHz, 1000, 25); True(r.Verdict.StartsWith("✔"), r.Verdict);
    var bt = ReportRate.Analyze(Enumerable.Range(0, 625).Select(i => i * 0.008).ToList()); Eq((float)bt.PeakHz, 125, 5); True(bt.Verdict.Contains("Bluetooth"), bt.Verdict);
    True(ReportRate.Analyze(new double[] { 0, 1 }).Verdict.StartsWith("Not enough"), "too few");
});

T("aim on bumpers: aim features follow LB/RB", () =>
{
    var p = AimAssist.CompetitivePreset(); p.AimSlowdown.Enabled = true; p.AimSlowdown.Scale = 0.5f; p.AimSlowdown.Blend = 0;
    p.SetAimOnBumpers(true);
    True(p.AimSlowdown.Button == Btn.LB && p.IsAiming(new PadState { Buttons = Btn.LB }) && !p.IsAiming(new PadState { LeftTrigger = 1 }), "aim");
    True(p.IsFiring(new PadState { Buttons = Btn.RB }), "fire");
    var (e, s) = Make(p);
    e.Update(Pad(rx: 1), 0, s); float full = s.Pad.RightStick.X;
    e.Update(Pad(Btn.LB, rx: 1), 0.01, s); Eq(s.Pad.RightStick.X, full * 0.5f, 0.01f);
    True(s.Pad.Buttons.HasFlag(Btn.LB), "LB still reaches the game");
    var t = new TrackingMeter(); t.Add(0, p.IsAiming(new PadState { Buttons = Btn.LB }), s.Pad); True(t.AimingNow, "tracking sees LB aim");
    p.SetAimOnBumpers(false); True(p.AimSlowdown.Button == Btn.LTDigital, "back");
});

T("app-wide LB/RB layout applies to every profile, including switches", () =>
{
    var dir = Path.Combine(Path.GetTempPath(), "hilt-layout-" + Guid.NewGuid());
    var store = new ProfileStore(dir); store.Load();
    var settings = new AppSettings();
    True(settings.AimOnBumpers, "default is LB/RB");
    var rt = new Hilt.Platform.HiltRuntime(settings, store, _ => null);
    True(store.Profiles.All(p => p.AimOnBumpers), "all profiles follow");
    var comp = store.Profiles.First(p => p.Name.StartsWith("Competitive"));
    True(comp.IsAiming(new PadState { Buttons = Btn.LB }) && comp.IsFiring(new PadState { Buttons = Btn.RB }), "LB aims, RB fires");
    True(!comp.IsAiming(new PadState { LeftTrigger = 1 }), "LT doesn't aim");
    var gyro = store.Profiles.First(p => p.Name.StartsWith("Gyro Aim")); True(gyro.Gyro.ActivationButton == Btn.LB, "gyro follows LB");
    var fresh = new Profile(); rt.ApplyAimLayout(fresh); True(fresh.AimOnBumpers && fresh.AimSlowdown.Button == Btn.LB, "new profiles follow");
    var reloaded = new ProfileStore(dir); reloaded.Load(); True(reloaded.Profiles.All(p => p.AimOnBumpers), "saved to disk");
    rt.SetAimLayout(false); True(store.Profiles.All(p => !p.AimOnBumpers && p.AimSlowdown.Button == Btn.LTDigital), "switch back");
    Directory.Delete(dir, true);
});

T("controller hiding finds DualSense over USB and Bluetooth, never Hilt's virtual pads", () =>
{

    string usb = @"HID\VID_054C&PID_0CE6&MI_03\7&1A2B3C4D&0&0000";
    string bt = @"HID\{00001124-0000-1000-8000-00805F9B34FB}_VID&0002054C_PID&0CE6\8&2F1E0D&0&0000";
    string edge = @"HID\VID_054C&PID_0DF2&MI_03\7&1&0&0000";
    string ds4 = @"HID\VID_054C&PID_09CC&MI_03\7&1&0&0000";
    True(Hilt.Platform.XusbDevices.VendorOf(usb) == 0x054C && Hilt.Platform.XusbDevices.VendorOf(bt) == 0x054C, "Sony vendor from USB and Bluetooth ids");
    True(Hilt.Platform.XusbDevices.KindOf(usb) == "DualSense" && Hilt.Platform.XusbDevices.KindOf(bt) == "DualSense" && Hilt.Platform.XusbDevices.KindOf(edge) == "DualSense", "DualSense / Edge");
    True(Hilt.Platform.XusbDevices.KindOf(ds4) == "PlayStation" && Hilt.Platform.XusbDevices.KindOf(@"HID\VID_057E&PID_2009\1") == "Switch", "DS4 and Switch");
    True(!Hilt.Platform.XusbDevices.IsVirtual(usb, new[] { @"USB\VID_054C&PID_0CE6\5&abc", @"USB\ROOT_HUB30\4&xyz", @"PCI\VEN_8086" }), "real DualSense stays hideable");
    True(Hilt.Platform.XusbDevices.IsVirtual(@"HID\VID_054C&PID_05C4\9&1", new[] { @"USB\VID_054C&PID_05C4\8&1", @"ROOT\SYSTEM\0001" }), "ViGEm DS4 (Hilt's own) is virtual");
    True(Hilt.Platform.XusbDevices.IsVirtual(@"USB\VID_045E&PID_028E\1", new[] { @"ROOT\VIGEMBUS\0000" }), "ViGEm Xbox 360 is virtual");
});

T("progress: week-on-week, per profile, moving average, headline", () =>
{
    var now = new DateTime(2026, 12, 20, 12, 0, 0);
    MatchReport R(double daysAgo, double track, string prof = "Competitive", double min = 20) =>
        new() { Started = now.AddDays(-daysAgo), TrackingPercent = track, Minutes = min, Profile = prof, Shots = 100, AimPercent = 40, AvgAdsSeconds = 1.2 };
    var rs = new List<MatchReport> { R(10, 50), R(9, 54), R(3, 70), R(2, 72, min: 2), R(1, 74), R(1, 30, "Default", 10) };
    var w = Trends.WeekOnWeek(rs, Trends.Metric.Tracking, now);
    True(w.SessionsThis == 4 && w.SessionsLast == 2, "sessions split by week");
    Eq((float)w.LastWeek!.Value, 52f, 0.01f);
    True(w.Change > 0, "improved");
    // minute-weighted: the 2-minute session barely counts
    var only = Trends.Weighted(new[] { R(0, 100, min: 2), R(0, 0, min: 18) }, Trends.Metric.Tracking)!.Value; Eq((float)only, 10f, 0.01f);
    var bp = Trends.ByProfile(rs, Trends.Metric.Tracking);
    True(bp[0].Profile == "Competitive" && bp[0].Sessions == 5 && bp.Any(p => p.Profile == "Default"), "per profile");
    var ma = Trends.MovingAverage(new double[] { 10, 20, 30, 40 }, 2);
    True(ma.SequenceEqual(new double[] { 10, 15, 25, 35 }), "moving average");
    True(Trends.Headline(rs, Trends.Metric.Tracking, now).Contains("up from"), "headline says up");
    True(Trends.Headline(new List<MatchReport>(), Trends.Metric.Tracking, now).StartsWith("Play"), "empty headline");
    Eq((float)Trends.Value(R(0, 0, min: 20), Trends.Metric.ShotsPerMinute), 5f, 0.001f);
});

T("HidHide app paths match whether stored as C:\\ or \\Device\\HarddiskVolume", () =>
{
    var exe = @"C:\Users\moise\AppData\Local\Programs\Hilt\Hilt.exe";
    True(Hilt.Platform.HidHide.SamePath(exe, exe), "same");
    True(Hilt.Platform.HidHide.SamePath(@"\Device\HarddiskVolume3\Users\moise\AppData\Local\Programs\Hilt\Hilt.exe", exe), "NT path");
    True(!Hilt.Platform.HidHide.SamePath(@"\Device\HarddiskVolume3\Program Files\Other\Hilt.exe", exe), "different folder");
});

T("calibrator: measures a worn stick and fixes centre, deadzone and reach", () =>
{
    var cal = new Calibrator(); var rng = new Random(3); double t = 0;
    // resting off-centre with noise
    for (int i = 0; i < 400; i++, t += 0.01) cal.Feed(new Vec2(0.04f + (float)(rng.NextDouble() - 0.5) * 0.02f, -0.03f + (float)(rng.NextDouble() - 0.5) * 0.02f), t);
    True(cal.Phase == Calibrator.Step.Rotate, "rest step done");
    // roll the stick: reaches 92% on X, 98% on Y
    for (int i = 0; i < 1500; i++, t += 0.004)
    {
        float a = i * 0.012f;
        cal.Feed(new Vec2(0.04f + MathF.Cos(a) * 0.92f, -0.03f + MathF.Sin(a) * 0.98f), t);
    }
    True(cal.Phase == Calibrator.Step.Done, "rotation done");
    var r = cal.Result();
    Eq(r.Center.X, 0.04f, 0.005f); Eq(r.Center.Y, -0.03f, 0.005f);
    True(r.InnerDeadzone > r.Noise && r.InnerDeadzone < 0.05f, $"deadzone just above noise ({r.InnerDeadzone:0.000} vs {r.Noise:0.000})");
    True(r.RangeScale > 1.0f && r.RangeScale < 1.1f, "range boosted for short reach");
    True(r.GainX > r.GainY, "short X axis gets more gain");
    var st = new StickSettings(); Calibrator.Apply(r, st);
    // After calibration the worn stick pushed fully right now reaches (near) full output.
    var proc = new StickProcessor();
    var o = proc.Process(new Vec2(0.04f + 0.92f, -0.03f), st, 0.004f, 1);
    True(o.X > 0.97f, $"full right reaches full output ({o.X:0.00})");
    var rest = proc.Process(new Vec2(0.045f, -0.025f), st, 0.004f, 2);
    True(rest.Length < 1e-4f, "resting stick outputs nothing");
    // touching the stick during rest restarts it
    var c2 = new Calibrator(); c2.Feed(default, 0); c2.Feed(new Vec2(0.8f, 0), 1); True(c2.MovedDuringRest && c2.Phase == Calibrator.Step.Rest, "restart on touch");
});

T("aiming curve reshapes the right stick only while aiming", () =>
{
    var p = new Profile(); p.AimOnBumpers = true; p.SetAimOnBumpers(true);
    p.AimSlowdown.Enabled = true; p.AimSlowdown.Scale = 1f; p.AimSlowdown.Blend = 0; p.AimSlowdown.UseAdsCurve = true;
    p.AimSlowdown.AdsCurve = CurvePresets.Get("Precise (sniper)");
    var (e, s) = Make(p);
    e.Update(Pad(rx: 0.3f), 0, s); float hip = s.Pad.RightStick.X;
    e.Update(Pad(Btn.LB, rx: 0.3f), 0.01, s); float ads = s.Pad.RightStick.X;
    True(ads < hip * 0.8f, $"finer while aiming ({ads:0.00} < {hip:0.00})");
    e.Update(Pad(Btn.LB, rx: 1f), 0.02, s); Eq(s.Pad.RightStick.X, 1f, 0.02f);
});

T("curve presets and sanitize keep curves usable", () =>
{
    foreach (var n in CurvePresets.Names) { var c = CurvePresets.Get(n); True(c.Length == 8 && Math.Abs(c[7] - 1) < 0.01f, n); }
    var s2 = CurvePresets.Sanitize(new[] { 0.5f, 0.2f, 1.4f });
    True(s2[1] >= s2[0] && s2.All(v => v <= 1f) && s2[7] == 1f, "monotonic, clamped, ends at 1");
});

T("A/B tuner: balanced blind order and honest verdicts", () =>
{
    var ab = new ABTest(6, seed: 7);
    True(ab.Order.Count(b => b) == 3 && ab.Order.Count(b => !b) == 3, "balanced");
    foreach (var _ in ab.Order) ab.Record(ab.CurrentIsB ? 72 + ab.Round % 2 : 60 + ab.Round % 2);
    var v = ab.Result(); True(ab.Done && v.Winner == "B" && v.Confident, v.Text);
    var noisy = new ABTest(4, seed: 1); var sc = new Queue<double>(new double[] { 40, 80, 75, 45 });
    while (!noisy.Done) noisy.Record(sc.Dequeue());
    True(!noisy.Result().Confident, "noisy rounds aren't called confidently");
});

T("Warzone matcher pairs in-game settings with the Hilt profile", () =>
{
    var p = Presets.All().First(x => x.Name.StartsWith("Competitive"));
    p.SetAimOnBumpers(true);
    var m = WarzoneMatch.For(p);
    True(m.Any(i => i.Setting == "Trigger flip" && i.Value == "On"), "trigger flip on for LB/RB");
    True(m.Any(i => i.Setting == "Right stick min" && i.Value == "0"), "game deadzone 0");
    p.RightStick.Curve = CurveKind.Exponential;
    True(WarzoneMatch.For(p).Any(i => i.Setting == "Aim response curve" && i.Value == "Linear"), "no double curve");
    p.RightStick.AntiDeadzone = 0.1f;
    True(WarzoneMatch.For(p).Any(i => i.Level == WarzoneMatch.Level.Conflict), "anti-deadzone conflict flagged");
    True(WarzoneMatch.Checklist(p).Contains("Trigger flip: On"), "checklist");
});

T("recoil drill: pulling down against the kick scores high, doing nothing scores low", () =>
{
    var pat = RecoilPattern.All[0]; double speed = 900, dt = 0.004;
    var good = new RecoilDrill { Pattern = pat }; var lazy = new RecoilDrill { Pattern = pat };
    for (int i = 0; i < 500; i++)
    {
        var (vx, vy) = pat.Velocity(good.SprayTime);
        good.Step(dt, true, new Vec2((float)(-vx / speed), (float)(-vy / speed)), speed);   // perfect counter
        lazy.Step(dt, true, default, speed);
    }
    True(good.Score > 80, $"countering scores {good.Score:0}");
    True(lazy.Score < 15, $"not countering scores {lazy.Score:0}");
    True(RecoilPattern.All.Length >= 5, "patterns");
});

T("weapon swap follow: a tap of Y flips primary/secondary, a hold doesn't", () =>
{
    var p = new Profile(); p.WeaponSwap.Enabled = true; p.WeaponSwap.Primary = 0; p.WeaponSwap.Secondary = 3;
    var (e, s) = Make(p);
    True(e.WeaponIndex == 0, "starts on primary");
    e.Update(Pad(Btn.Y), 1.0, s); e.Update(Pad(), 1.1, s); True(e.WeaponIndex == 3, "tap → secondary");
    e.Update(Pad(Btn.Y), 2.0, s); e.Update(Pad(), 2.1, s); True(e.WeaponIndex == 0, "tap → primary");
    e.Update(Pad(Btn.Y), 3.0, s); e.Update(Pad(), 3.8, s); True(e.WeaponIndex == 0, "hold isn't a swap");
    True(s.Pad.Buttons.HasFlag(Btn.Y) == false, "Y released reaches game"); 
});

T("aim analyzer: overshoot and shake turn into concrete changes", () =>
{
    var a = new AimAnalyzer();
    for (int k = 0; k < 4; k++)
    {
        double now = k;
        a.FlickEnter(now, 100, 0, 100, 0, 0, 0, 0.6);
        a.FlickFollow(now + 0.1, 150, 0); a.FlickFollow(now + 0.4, 110, 0);
    }
    True(a.Overshoot > 40, $"overshoot {a.Overshoot:0}");
    var rng = new Random(1);
    for (int i = 0; i < 200; i++) a.Stick(new Vec2(0.3f + (float)(rng.NextDouble() - 0.5) * 0.12f, 0));
    True(a.Shake > 2.2, $"shake {a.Shake:0.0}");
    var p = new Profile(); var sug = a.Suggest(p);
    True(sug.Count >= 2, "suggestions");
    foreach (var x in sug) x.Apply(p);
    True(p.RightStick.Curve == CurveKind.Exponential && p.RightStick.Exponent > 1, "finer curve applied");
    True(p.RightStick.AntiShake > 0, "anti-shake applied");
    var c = new StickSettings { Curve = CurveKind.Custom, CustomCurve = CurvePresets.Get("Linear") };
    AimAnalyzer.SteeperCurve(c, 1); True(c.CustomCurve[2] < 0.375f && c.CustomCurve[7] == 1f, "custom curve made finer");
});

T("latency budget finds and cuts avoidable delay", () =>
{
    var p = new Profile(); p.RightStick.RcFilterHz = 8; p.RightStick.AntiShake = 1; p.RightStick.RampTime = 0.3f; p.AimSlowdown.Enabled = true; p.AimSlowdown.Blend = 0.15f;
    var before = LatencyBudget.Total(LatencyBudget.For(p, 1000, 0.3, 1000));
    var changes = LatencyBudget.Optimize(p);
    var after = LatencyBudget.Total(LatencyBudget.For(p, 1000, 0.3, 1000));
    True(changes.Count >= 4 && after < before / 3, $"{before:0} ms → {after:0} ms");
    True(LatencyBudget.Optimize(p)[0].StartsWith("Already"), "second run has nothing left");
});

T("session coach compares a match with your best and names what changed", () =>
{
    var t0 = new DateTime(2026, 12, 1);
    MatchReport M(int day, double track, float dz, string prof = "Competitive") => new() { Started = t0.AddDays(day), Minutes = 20, TrackingPercent = track, AimPercent = 40, AvgAdsSeconds = 1.2, Profile = prof, RightDeadzone = dz, RightSensitivity = 1, RightCurve = "Custom", AdsScale = 0.7f };
    var hist = new List<MatchReport> { M(1, 70, 0.035f), M(2, 72, 0.035f), M(3, 69, 0.035f), M(4, 55, 0.08f), M(5, 71, 0.035f) };
    var last = M(6, 58, 0.08f, "Default"); hist.Add(last);
    var tips = SessionCoach.Compare(last, hist);
    True(tips[0].Contains("below your best"), tips[0]);
    True(tips.Any(x => x.Contains("deadzone")), "deadzone change named");
    True(tips.Any(x => x.Contains("Profile was")), "profile change named");
    True(SessionCoach.Compare(last, new List<MatchReport> { last })[0].StartsWith("Play"), "needs history");
});

T("a profile you make active stays active when other windows come to the front", () =>
{
    var dir = Path.Combine(Path.GetTempPath(), "hilt-pin-" + Guid.NewGuid().ToString("N")); Directory.CreateDirectory(dir);
    var store = new ProfileStore(dir); store.Load();
    var settings = new AppSettings { AutoSwitchProfiles = true };
    var rt = new Hilt.Platform.HiltRuntime(settings, store, _ => null);
    var pick = store.Profiles.First(p => p.Name == "DualSense");
    rt.SelectProfile(pick);
    True(rt.Pinned && settings.PinnedProfile == "DualSense", "pinned on Make active");
    rt.AutoByGame(); True(!rt.Pinned, "switch-by-game clears the pin");
    Directory.Delete(dir, true);
});

T("touchpad: swipes pulse a virtual button, clicks report the half", () =>
{
    var g = new TouchGestures(); double t = 0; Btn seen = Btn.None;
    for (int i = 0; i <= 10; i++, t += 0.02) g.Feed(true, 0.2f + i * 0.05f, 0.5f, false, t);   // finger slides right
    for (int i = 0; i < 3; i++, t += 0.02) seen |= g.Feed(false, 0, 0, false, t);
    True(seen.HasFlag(Btn.SwipeRight), "swipe right");
    True(g.Feed(false, 0, 0, false, t + 1) == Btn.None, "pulse ends");
    var up = new TouchGestures(); t = 10;
    for (int i = 0; i <= 10; i++, t += 0.02) up.Feed(true, 0.5f, 0.8f - i * 0.05f, false, t);
    True(up.Feed(false, 0, 0, false, t).HasFlag(Btn.SwipeUp), "swipe up");
    var tap = new TouchGestures(); tap.Feed(true, 0.5f, 0.5f, false, 0); True(tap.Feed(false, 0, 0, false, 0.05) == Btn.None, "a tap isn't a swipe");
    True(new TouchGestures().Feed(true, 0.2f, 0.5f, true, 0).HasFlag(Btn.TouchLeft), "left-half click");
    True(new TouchGestures().Feed(true, 0.8f, 0.5f, true, 0).HasFlag(Btn.TouchRight), "right-half click");
    True(Buttons.Physical.Contains(Btn.SwipeDown) && (ulong)Btn.TouchRight > uint.MaxValue, "64-bit buttons");
});

T("controller health: double-firing switch, drift and short trigger are reported", () =>
{
    var m = new HealthMonitor(); m.Start("054C:0CE6", "DualSense", new DateTime(2026, 12, 21)); double t = 0;
    PadState P(Btn b = Btn.None, float lx = 0, float rt = 0) => new() { Buttons = b, LeftStick = new Vec2(lx, 0.0f), RightStick = new Vec2(0.07f, 0.06f), RightTrigger = rt };
    for (int i = 0; i < 100; i++)
    {
        m.Feed(P(Btn.A), t); t += 0.08; m.Feed(P(), t); t += 0.01;        // normal press
        if (i % 10 == 0) { m.Feed(P(Btn.A), t); t += 0.05; m.Feed(P(), t); t += 0.01; }   // bounce: re-press 10 ms after release
        m.Feed(P(rt: 0.8f), t); t += 0.05;
    }
    for (int i = 0; i < 2000; i++, t += 0.01) m.Feed(P(), t);                   // resting with the right stick off-centre
    for (int i = 0; i < 400; i++, t += 0.01) { float a = i * 0.05f; m.Feed(new PadState { LeftStick = new Vec2(MathF.Cos(a), MathF.Sin(a)) }, t); }
    var r = m.Current;
    True(r.Chatter.GetValueOrDefault("A") >= 9, $"chatter counted ({r.Chatter.GetValueOrDefault("A")})");
    True(r.RestSamples > 1000 && r.RightRestX > 0.06f, "rest offset measured");
    var dir = Path.Combine(Path.GetTempPath(), "health-" + Guid.NewGuid().ToString("N") + ".jsonl");
    HealthStore.Save(r, dir); HealthStore.Save(r, dir);
    var days = HealthStore.Load(dir); True(days.Count == 1 && days[0].Presses["A"] >= 220, "same day merges");
    var rep = HealthReport.For(days);
    True(rep.Any(f => f.Level == HealthReport.Level.Bad && f.Text.Contains("Double-fires")), "worn switch flagged");
    True(rep.Any(f => f.Part == "Right stick" && f.Level == HealthReport.Level.Bad), "right stick drift flagged");
    True(rep.Any(f => f.Part == "Right trigger"), "short trigger flagged");
    File.Delete(dir);
});

T("controller identity, profile suggestion and virtual-device path matching", () =>
{
    var ds = new DeviceInfo(1, "DualSense Wireless Controller", 0x054C, 0x0CE6, @"\\?\HID#VID_054C&PID_0CE6&MI_03#7&1a2b&0&0000#{4d1e55b2-f16f-11cf-88cb-001111000030}", true, true, true, false);
    True(ControllerKey.For(ds) == "054C:0CE6" && ControllerKey.Kind(ds) == "DualSense", "key + kind");
    True(ControllerKey.SuggestProfile(ds, new[] { "Default", "DualSense", "Racing" }) == "DualSense", "suggests DualSense profile");
    True(Hilt.Platform.SdlGamepadSource.PathToInstance(ds.Path) == @"HID\VID_054C&PID_0CE6&MI_03\7&1A2B&0&0000", Hilt.Platform.SdlGamepadSource.PathToInstance(ds.Path));
    var xi = new DeviceInfo(-100, "X-input controller (slot 1)", 0x045E, 0x028E, "xinput:0", false, true, false, false);
    True(ControllerKey.For(xi) == "xinput", "xinput key");
});

T("AI tuner (built-in): understands complaints, changes only real settings within limits", () =>
{
    var p = new Profile(); p.RightStick.RampTime = 0.3f; p.AimSlowdown.Enabled = true; p.AimSlowdown.Scale = 0.6f;
    var floaty = OfflineTuner.Plan("my aim feels floaty and slow", p);
    True(floaty.Changes.Count >= 2 && floaty.Changes.Any(c => c.Id == "right.rampTime" && c.To < 0.3f), floaty.Reply);
    var q = PlanBuilder.ProfileClone(p); floaty.Apply(q);
    True(q.RightStick.RampTime < 0.3f && p.RightStick.RampTime == 0.3f, "apply works on a copy, original untouched");
    var over = OfflineTuner.Plan("I keep overshooting people up close", new Profile());
    True(over.Changes.Any(c => c.Id == "right.curve") && over.Changes.Any(c => c.Id == "aim.curveOn"), "overshoot + close range");
    var lag = OfflineTuner.Plan("input feels laggy", new Profile { RightStick = { RcFilterHz = 10 } });
    True(lag.Changes.Any(c => c.Id == "right.rcFilter" && c.To == 0) && lag.Tips.Count > 0, "lag");
    True(OfflineTuner.Plan("asdf qwerty", new Profile()).Changes.Count == 0, "nonsense changes nothing");
    var rec = OfflineTuner.Plan("give me anti recoil", new Profile());
    True(rec.Changes.Count == 0 && rec.Tips.Any(t => t.Contains("won't move your aim")), "no anti-recoil");
    foreach (var fix in OfflineTuner.QuickFixes) True(OfflineTuner.Detect(fix).Count > 0, "quick fix understood: " + fix);
});

T("Spartan Sticky: aim-assist friendly, LB layout, scores 100", () =>
{
    var p = Hilt.Core.Features.Sticky.Preset();
    True(p.RightStick.InnerDeadzone <= 0.03f && p.RightStick.Curve == CurveKind.Custom && p.GameCurveLinear && p.RightStick.AntiShake == 0 && p.RightStick.RampTime == 0, "no delay, no stacked curve");
    True(p.AimSlowdown.Enabled && p.AimSlowdown.UseAdsCurve && p.AimSlowdown.Scale >= 0.6f, "ADS curve on, mild");
    var c = p.AimSlowdown.AdsCurve;
    True(c[7] == 1f && c[0] >= 0.11f && c[3] < 0.5f, "full top, full-strength micro range, tamed middle");
    True(AimAssist.Score(p) == 100, "aim assist score");
    p.SetAimOnBumpers(true); True(p.AimSlowdown.Button == Btn.LB, "follows LB aiming");
});
T("Spartan Sticky: tunes itself from match history", () =>
{
    var none = Hilt.Core.Features.Sticky.FromHistory(new List<Hilt.Core.Features.MatchReport>());
    True(none.Matches == 0 && none.Traits.Count == 1, "no history -> base preset");
    var t0 = new DateTime(2026, 12, 1);
    var resting = Enumerable.Range(0, 5).Select(i => new Hilt.Core.Features.MatchReport { Started = t0.AddDays(i), Minutes = 20, AdsCount = 90, TrackingPercent = 38, RightStickActivity = 0.55, AvgAdsSeconds = 0.7, AimPercent = 40, SmallestMovement = 0.012f, RightDeadzone = 0.02f }).ToList();
    var r = Hilt.Core.Features.Sticky.FromHistory(resting);
    var a = r.Profile.AimSlowdown;
    True(r.Matches == 5, "used matches");
    True(a.Scale < 0.92f && a.AdsCurve[4] < Hilt.Core.Features.Sticky.BaseAdsCurve[4], "hard pusher -> tamer middle");
    True(a.AdsCurve[0] > Hilt.Core.Features.Sticky.BaseAdsCurve[0], "resting thumb -> stronger micro inputs");
    True(r.Profile.RightStick.InnerDeadzone < 0.02f && r.Profile.RightStick.InnerDeadzone >= 0.01f, "deadzone follows smallest movement");
    True(a.Blend <= 0.02f, "quick ADS -> instant blend");
    for (int i = 1; i < 8; i++) True(a.AdsCurve[i] > a.AdsCurve[i - 1], "curve rises");
    True(AimAssist.Score(r.Profile) == 100, "still fully aim-assist friendly");
    var mixed = Enumerable.Range(0, 6).Select(i => new Hilt.Core.Features.MatchReport { Started = t0.AddDays(i), Minutes = 15, AdsCount = 50, TrackingPercent = i < 3 ? 75 : 55, RightStickActivity = 0.3, AvgAdsSeconds = 1.2, AimPercent = 50, RightDeadzone = i < 3 ? 0.03f : 0.05f }).ToList();
    True(Math.Abs(Hilt.Core.Features.Sticky.FromHistory(mixed).Profile.RightStick.InnerDeadzone - 0.03f) < 0.001f, "picks the deadzone from your best games");
});
T("Sticky 2: weapon tunes, per-weapon ADS in engine", () =>
{
    var p = Hilt.Core.Features.Sticky.Preset();
    True(p.Weapons.Count == 4 && p.Weapons.All(w => w.AdsCurve != null && w.AdsCurve[7] == 1f), "three tunes");
    True(p.Weapons[0].AdsCurve![4] < p.Weapons[1].AdsCurve![4], "SMG tames the middle more than AR");
    True(p.Weapons[3].AdsScale < p.Weapons[1].AdsScale && p.Weapons[3].AdsCurve![0] < p.Weapons[1].AdsCurve![0], "sniper finer");
    True(p.Weapons[2].Name == "Long range" && p.Weapons[2].AdsScale < p.Weapons[1].AdsScale && p.Weapons[2].AdsScale > p.Weapons[3].AdsScale, "long range between AR and sniper");
    True(p.Weapons[2].FireVerticalScale is > 0.6f and < 1f, "long range has steady fire");
    True(p.Weapons.All(w => w.Scale == 1f && w.Exponent == 1f), "hip-fire untouched");
    p.SetAimOnBumpers(true);
    var (e, sink) = Make(p);
    Vec2 Out(int weapon) { e.WeaponIndex = weapon; var s = new PadState { RightStick = new Vec2(0.6f, 0), Buttons = Btn.LB };
        for (int i = 0; i < 40; i++) e.Update(s, i * 0.01, sink); return e.LastOutput.RightStick; }
    float smg = Out(0).X, ar = Out(1).X, sn = Out(3).X;
    True(sn < ar && smg < ar + 0.05f, $"sniper slower than AR while aiming ({smg:0.000} {ar:0.000} {sn:0.000})");
});
T("Sticky 2: auto-learn takes small steps only", () =>
{
    var p = Hilt.Core.Features.Sticky.Preset();
    var t0 = new DateTime(2026, 12, 1);
    var h = Enumerable.Range(0, 6).Select(i => new Hilt.Core.Features.MatchReport { Started = t0.AddDays(i), Minutes = 20, AdsCount = 80, TrackingPercent = 35, RightStickActivity = 0.6, AvgAdsSeconds = 0.7, AimPercent = 40, SmallestMovement = 0.011f, RightDeadzone = 0.02f }).ToList();
    var st = Hilt.Core.Features.StickyLearn.Learn(p, h);
    True(st.Changes.Count > 0, "changed something");
    True(Math.Abs(st.Next.RightStick.InnerDeadzone - p.RightStick.InnerDeadzone) <= 0.0041f, "deadzone step small");
    True(Math.Abs(st.Next.AimSlowdown.Scale - p.AimSlowdown.Scale) <= 0.021f, "scale step small");
    for (int i = 0; i < 8; i++) True(Math.Abs(st.Next.AimSlowdown.AdsCurve[i] - p.AimSlowdown.AdsCurve[i]) <= 0.031f, "curve step small");
    True(AimAssist.Score(st.Next) == 100, "still aim-assist friendly");
    True(st.Next.Weapons.Count == 4, "weapon tunes follow");
    var again = Hilt.Core.Features.StickyLearn.Learn(st.Next, h);
    True(again.Next.AimSlowdown.Scale <= st.Next.AimSlowdown.Scale, "keeps moving the same way");
});
T("Sticky 2: thumb-rest alert nudges once per aim", () =>
{
    var tr = new Hilt.Core.Features.ThumbRest(); var s = new Hilt.Core.Features.ThumbRestSettings { Enabled = true, Seconds = 1f };
    int n = 0;
    for (double t = 0; t < 3; t += 0.01) if (tr.Step(s, true, new Vec2(0, 0), 0.02f, t)) n++;
    True(n == 1, $"one nudge while holding an angle ({n})");
    tr.Step(s, false, default, 0.02f, 3.1);
    for (double t = 3.2; t < 3.9; t += 0.01) if (tr.Step(s, true, new Vec2(0.3f, 0), 0.02f, t)) n++;
    True(n == 1, "no nudge while tracking");
    for (double t = 4; t < 5.2; t += 0.01) if (tr.Step(s, true, default, 0.02f, t)) n++;
    True(n == 2, "next rest in the same aim... only if not yet alerted this aim");
});
T("Sticky 2: zero-deadzone test", () =>
{
    var z = new Hilt.Core.Features.ZeroDeadzoneTest(); var rng = new Random(3); double t = 0;
    for (; t < 4.5; t += 0.005) z.Feed(new Vec2(0.004f + (float)(rng.NextDouble() - 0.5) * 0.006f, (float)(rng.NextDouble() - 0.5) * 0.006f), t);
    True(z.Phase == Hilt.Core.Features.ZeroDeadzoneTest.Step.Flicks, "rest done");
    for (int f = 0; f < 8; f++)
    {
        for (double u = 0; u < 0.1; u += 0.005, t += 0.005) z.Feed(new Vec2(0.95f, 0), t);
        for (double u = 0; u < 0.6; u += 0.005, t += 0.005) z.Feed(new Vec2(0.004f + 0.012f, 0.0f), t);   // settles 0.012 off centre
    }
    var r = z.Result();
    True(z.Phase == Hilt.Core.Features.ZeroDeadzoneTest.Step.Done, "flicks done");
    True(r.SettleError > 0.010f && r.SettleError < 0.014f, $"settle {r.SettleError}");
    True(r.Deadzone >= 0.014f && r.Deadzone <= 0.02f, $"deadzone {r.Deadzone}");
});
T("Sticky 2: strafe drill scores and counts reversals", () =>
{
    var d = new Hilt.Core.Features.StrafeDrill(5) { Duration = 10 }; d.Start(400);
    // perfect follower: steer the crosshair toward the target
    while (d.Running) { var ex = d.X - d.CrossX; var ey = d.Y - d.CrossY; d.Step(0.005, new Vec2((float)Math.Clamp(ex / 30, -1, 1), (float)Math.Clamp(-ey / 30, -1, 1)), true, 900); }
    True(d.Reversals >= 8, $"reversals {d.Reversals}");
    True(d.OnTargetPercent > 70, $"good follower scores high ({d.OnTargetPercent:0})");
    var idle = new Hilt.Core.Features.StrafeDrill(5) { Duration = 10 }; idle.Start(400);
    while (idle.Running) idle.Step(0.005, default, true, 900);
    True(idle.OnTargetPercent < d.OnTargetPercent, "idle scores lower");
    True(d.Advice().Length > 0, "advice");
});
T("Mouse: cm/360 math, DPI conversion, finder converges, Windows check", () =>
{
    double cm = Hilt.Core.Features.MouseSens.Cm360(800, 5);
    True(Math.Abs(cm - 34.64) < 0.1, $"800 DPI sens 5 = ~34.6 cm/360 ({cm:0.00})");
    var s = Hilt.Core.Features.MouseSens.SensFor(800, 38);
    True(Math.Abs(Hilt.Core.Features.MouseSens.Cm360(800, s) - 38) < 0.2, "SensFor round-trips");
    True(Math.Abs(Hilt.Core.Features.MouseSens.Convert(5, 800, 1600) - 2.5) < 0.001, "1600 DPI halves sensitivity");
    True(Hilt.Core.Features.MouseSens.Edpi(800, 5) == 4000, "eDPI");
    var f = new Hilt.Core.Features.MouseSens.Finder(5);
    True(f.Low == 2.5 && f.High == 7.5, "round 1 = ±50%");
    const double best = 4.2;
    while (!f.Done) f.Pick(Math.Abs(f.High - best) < Math.Abs(f.Low - best));
    True(Math.Abs(f.Result - best) < 0.25 && f.History.Count == 7, $"converges near your best ({f.Result})");
    var bad = Hilt.Core.Features.MouseSens.Check(new(true, true, 14));
    True(bad.Count == 2 && !bad[0].Ok && !bad[1].Ok, "flags acceleration and non-1:1 speed");
    var good = Hilt.Core.Features.MouseSens.Check(new(true, false, 10));
    True(good.All(x => x.Ok), "good Windows settings pass");
    True(Hilt.Core.Features.MouseSens.Models[0].Name.Contains("Basilisk X HyperSpeed"), "Basilisk preset");
});
T("Spartan Sticky 4: thumb-led, gyro capped at 30%, aim assist 100", () =>
{
    var p = Hilt.Core.Features.Sticky.Preset4(); p.SetAimOnBumpers(true);
    True(p.Name == "Spartan Sticky 4" && Hilt.Core.Features.Sticky.IsSticky(p.Name), "name, learns");
    True(p.Gyro.Output == GyroOutput.RightStick && p.Gyro.MixWithStick && p.Gyro.ActivationButton == Btn.LB, "gyro -> stick, added, only while aiming");
    True(Math.Abs(p.Gyro.MaxStickContribution - 0.3f) < 0.001f && p.Gyro.AccelMultiplier == 1f && p.Gyro.StickFullScaleDps >= 300f, "capped, no accel, fine");
    True(p.RightStick.Curve == CurveKind.Custom && p.Weapons.Count == 4, "has Spartan Curve + weapon tunes");
    True(AimAssist.Score(p) == 100, "aim assist score 100");
    var (e, sink) = Make(p); double t = 0;
    for (int i = 0; i < 30; i++) { e.Update(new PadState { Buttons = Btn.LB, HasMotion = true, Gyro = new Vec3(0, 900, 0) }, t, sink); t += 0.01; }
    True(e.LastOutput.RightStick.Length <= 0.31f && e.LastOutput.RightStick.Length > 0.2f, $"a huge wrist swing is capped ({e.LastOutput.RightStick.Length:0.00})");
    for (int i = 0; i < 30; i++) { e.Update(new PadState { Buttons = Btn.LB, RightStick = new Vec2(1, 0) }, t, sink); t += 0.01; }
    True(e.LastOutput.RightStick.X > 0.8f, "thumb still has full range");
    var learned = Hilt.Core.Features.StickyLearn.Learn(p, new List<Hilt.Core.Features.MatchReport>());
    True(learned.Next.Gyro.MaxStickContribution < 0.31f, "auto-learn keeps Sticky 4's gyro");
});
T("Spartan Curve: one curve, near-linear micro range, tamed middle, full top", () =>
{
    var c = Hilt.Core.Features.Sticky.SpartanCurve;
    True(c.Length == 8 && c[7] == 1f, "8 points ending at 1");
    for (int i = 1; i < 8; i++) True(c[i] > c[i - 1], "rises");
    True(c[0] >= 0.09f && c[1] >= 0.19f, "micro range ~linear (aim assist keeps engaging)");
    True(c[3] < 0.5f && c[4] < 0.625f, "precision band under linear");
    True(c[7] - c[6] > c[1] - c[0], "steep top for turn speed");
    var p1 = Hilt.Core.Features.Sticky.Preset(); var p2 = Hilt.Core.Features.Sticky.Preset2();
    True(p1.RightStick.Curve == CurveKind.Custom && p2.RightStick.Curve == CurveKind.Custom && p2.RightStick.CustomCurve![3] == c[3], "both Sticky profiles use it");
    True(AimAssist.Score(p1) == 100 && AimAssist.Score(p2) == 100, "scores 100 because the game curve is Linear");
    var stacked = Hilt.Core.Features.Sticky.Preset(); stacked.GameCurveLinear = false;
    True(AimAssist.Score(stacked) < 100, "warns if the game's Dynamic curve would stack");
    AimAssist.Tune(p1); True(p1.RightStick.Curve == CurveKind.Custom, "auto-tune keeps Spartan Curve");
    var (e, sink) = Make(Hilt.Core.Features.Sticky.Preset()); double t = 0;
    for (int i = 0; i < 10; i++) { e.Update(new PadState { RightStick = new Vec2(0.5f, 0) }, t, sink); t += 0.01; }
    True(e.LastOutput.RightStick.X < 0.47f && e.LastOutput.RightStick.X > 0.35f, $"half push hip-fire ~0.41 ({e.LastOutput.RightStick.X:0.000})");
});
T("Spartan Sticky 2: gyro keeps aim assist, only while aiming, adds to thumb", () =>
{
    var p = Hilt.Core.Features.Sticky.Preset2(); p.SetAimOnBumpers(true);
    True(p.Name == "Spartan Sticky 2", "name");
    True(p.Gyro.Output == GyroOutput.RightStick && p.Gyro.MixWithStick, "gyro -> right stick, added to thumb");
    True(p.Gyro.Activation == GyroActivation.WhileHeld && p.Gyro.ActivationButton == Btn.LB, "only while aiming on LB");
    True(p.Weapons.Count == 4 && p.ThumbRest.Enabled && Hilt.Core.Features.Sticky.HasMovementTune(p.LeftStick), "keeps everything from Sticky");
    True(AimAssist.Score(p) == 100, "aim assist score 100");
    var s1 = Hilt.Core.Features.StickyLearn.Learn(p, new List<Hilt.Core.Features.MatchReport>());
    True(s1.Next.Gyro.Output == GyroOutput.RightStick, "auto-learn keeps the gyro");
    True(Hilt.Core.Features.Sticky.IsSticky("Spartan Sticky 2") && Hilt.Core.Features.Sticky.IsSticky("Spartan Sticky"), "both learn");
});
T("Recoil coach: under-pull eases off, over-pull/shaky gets finer, clamps", () =>
{
    var pat = Hilt.Core.Features.RecoilPattern.All[0];
    Hilt.Core.Features.RecoilDrill Drill(Func<double, double> pull) { var d = new Hilt.Core.Features.RecoilDrill { Pattern = pat }; for (double t = 0; t < 4; t += 0.005) { var (vx, vy) = pat.Velocity(t % 1.5, 0); d.Step(0.005, true, new Vec2(0, (float)pull(t)), 1); } return d; }
    var none = new Hilt.Core.Features.RecoilDrill();
    True(Hilt.Core.Features.RecoilCoach.Suggest(none, 0.9f).SteadyFire == 0.9f, "no data -> unchanged");
    var under = Drill(_ => 0); var u = Hilt.Core.Features.RecoilCoach.Suggest(under, 0.85f);
    True(under.AvgY > 0 && u.SteadyFire > 0.85f, $"under-pull -> ease off ({under.AvgY:0} px, {u.SteadyFire})");
    var over = Drill(_ => -400); var o = Hilt.Core.Features.RecoilCoach.Suggest(over, 0.85f);
    True(over.AvgY < 0 && o.SteadyFire < 0.85f, $"over-pull -> finer ({over.AvgY:0} px, {o.SteadyFire})");
    True(Hilt.Core.Features.RecoilCoach.Suggest(over, 0.71f).SteadyFire >= 0.7f && Hilt.Core.Features.RecoilCoach.Suggest(under, 0.99f).SteadyFire <= 1f, "clamped 0.70–1.00");
});
T("Steady fire: long-range tune scales vertical only while aiming + firing", () =>
{
    var p = Hilt.Core.Features.Sticky.Preset(); p.SetAimOnBumpers(true);
    var (e, sink) = Make(p); e.WeaponIndex = 2; double t = 0;
    Vec2 Run(Btn b) { var s = new PadState { RightStick = new Vec2(0.5f, -0.5f), Buttons = b }; for (int i = 0; i < 40; i++) { e.Update(s, t, sink); t += 0.01; } return e.LastOutput.RightStick; }
    var aim = Run(Btn.LB); var fire = Run(Btn.LB | Btn.RB);
    True(Math.Abs(fire.X - aim.X) < 0.01f, "horizontal unchanged");
    True(Math.Abs(fire.Y) < Math.Abs(aim.Y) * 0.9f && Math.Abs(fire.Y) > Math.Abs(aim.Y) * 0.8f, $"vertical ~15% finer ({aim.Y:0.000} -> {fire.Y:0.000})");
    var still = new PadState { Buttons = Btn.LB | Btn.RB }; for (int i = 0; i < 20; i++) { e.Update(still, t, sink); t += 0.01; }
    True(e.LastOutput.RightStick.Length < 0.001f, "no stick input -> no movement (nothing automatic)");
    e.WeaponIndex = 3; var arFire = Run(Btn.LB | Btn.RB); var arAim = Run(Btn.LB);
    True(Math.Abs(arFire.Y - arAim.Y) < 0.01f, "steady fire 1.00 (sniper) = off");
});
T("Sticky 3: double-tap Home cycles tunes, Y swap follows, movement tune", () =>
{
    var p = Hilt.Core.Features.Sticky.Preset(); p.SetAimOnBumpers(true);
    var g = p.Map[Btn.Guide];
    True(g.DoubleTap?.Kind == ActionKind.WeaponNext && g.Hold?.Kind == ActionKind.Overlay && g.Tap.Kind == ActionKind.Button, "tap Home / hold menu / double-tap tune");
    var (e, sink) = Make(p);
    int start = e.WeaponIndex; double t = 0;
    void Frame(Btn b) { e.Update(new PadState { Buttons = b }, t, sink); t += 0.01; }
    for (int i = 0; i < 5; i++) Frame(Btn.Guide); for (int i = 0; i < 8; i++) Frame(Btn.None);
    for (int i = 0; i < 5; i++) Frame(Btn.Guide); for (int i = 0; i < 40; i++) Frame(Btn.None);
    True(e.WeaponIndex == (start + 1) % 4, $"double-tap Home -> next tune ({start} -> {e.WeaponIndex})");
    True(p.WeaponSwap.Enabled && p.WeaponSwap.Button == Btn.Y, "swap follow on");
    e.WeaponIndex = p.WeaponSwap.Primary;
    for (int i = 0; i < 10; i++) Frame(Btn.Y); for (int i = 0; i < 5; i++) Frame(Btn.None);
    True(e.WeaponIndex == p.WeaponSwap.Secondary, "tap Y -> secondary tune");
    for (int i = 0; i < 60; i++) Frame(Btn.Y); for (int i = 0; i < 5; i++) Frame(Btn.None);
    True(e.WeaponIndex == p.WeaponSwap.Secondary, "hold Y doesn't swap");
    True(Hilt.Core.Features.Sticky.HasMovementTune(p.LeftStick), "movement tune on");
    var small = new PadState { LeftStick = new Vec2(0.2f, 0) };
    for (int i = 0; i < 5; i++) { e.Update(small, t, sink); t += 0.01; }
    True(e.LastOutput.LeftStick.X > 0.2f, $"small push moves faster ({e.LastOutput.LeftStick.X:0.00})");
    True(AimAssist.Score(p) == 100, "still scores 100");
});
T("HidHide: reads any CLI format; X-input pad counts hidden when its HID side is", () =>
{
    var H = typeof(Hilt.Platform.HidHide);
    True(Hilt.Platform.HidHide.ParseCloak("--cloak-on") == true && Hilt.Platform.HidHide.ParseCloak("true") == true, "cloak on formats");
    True(Hilt.Platform.HidHide.ParseCloak("--cloak-off") == false, "cloak off");
    True(Hilt.Platform.HidHide.ParseCloak("Access is denied.") == null && Hilt.Platform.HidHide.ParseCloak("") == null, "unreadable -> registry");
    var exe = @"C:\Users\moise\AppData\Local\Programs\Hilt\Hilt.exe";
    True(Hilt.Platform.HidHide.AppListed("--app-reg \"\\Device\\HarddiskVolume5\\Users\\moise\\AppData\\Local\\Programs\\Hilt\\Hilt.exe\"", exe), "quoted");
    True(Hilt.Platform.HidHide.AppListed("[\"\\\\Device\\\\HarddiskVolume5\\\\Users\\\\moise\\\\AppData\\\\Local\\\\Programs\\\\Hilt\\\\Hilt.exe\"]", exe), "json");
    True(Hilt.Platform.HidHide.AppListed(@"\Device\HarddiskVolume5\Users\moise\AppData\Local\Programs\Hilt\Hilt.exe", exe), "plain line");
    True(!Hilt.Platform.HidHide.AppListed(@"\Device\HarddiskVolume5\Program Files\Other.exe", exe), "other app");
    var ids = Hilt.Platform.HidHide.DeviceIds("[\"HID\\\\VID_045E&PID_028E&IG_00\\\\8&2a&0&0000\"]");
    True(ids.Count == 1 && ids[0] == @"HID\VID_045E&PID_028E&IG_00\8&2a&0&0000", "json device id");
    var usb = @"USB\VID_045E&PID_028E\1234";
    var kids = Hilt.Platform.XusbDevices.HidChildrenOf(usb, new List<(string, List<string>)> {
        (@"HID\VID_045E&PID_028E&IG_00\8&2a&0&0000", new List<string> { usb, @"USB\ROOT_HUB30\x" }),
        (@"HID\VID_045E&PID_028E&IG_00\9&ff&0&0000", new List<string> { @"USB\VID_045E&PID_028E\other" }) });
    True(kids.Count == 1 && kids[0].Contains("8&2a"), "only its own HID child (virtual pad with same VID/PID is not matched)");
    var dev = new Hilt.Platform.XusbDevices.Device(usb, "", false, "X-input", kids);
    var st = new Hilt.Platform.HidHide.Status(true, true, true, new List<string> { kids[0] }, new() { dev });
    True(st.RealVisible.Count == 0 && st.Good, "hidden via HID child -> good");
});
T("AI tuner: free Claude.ai pasted reply (code block, extra text) is read", () =>
{
    var p = new Profile();
    var pasted = "Here's what I'd change:\n\n```json\n{\n  \"reply\": \"Lower the deadzone\",\n  \"changes\": [ { \"id\": \"right.deadzone\", \"value\": 0.03, \"why\": \"less dead zone\" } ],\n  \"tips\": []\n}\n```\n\nHope that helps!";
    var (plan, _) = ClaudePrompt.Parse(pasted, p);
    True(plan.Reply == "Lower the deadzone" && plan.Changes.Count == 1 && plan.Changes[0].Id == "right.deadzone", "pasted reply parsed");
});
T("AI tuner (Claude): unknown settings dropped, values clamped, screenshot values read", () =>
{
    var p = new Profile();
    var json = "Sure! {\"reply\":\"Try this\",\"changes\":[{\"id\":\"right.deadzone\",\"value\":0.9,\"why\":\"x\"},{\"id\":\"anti.recoil\",\"value\":1},{\"id\":\"aim.slowdown\",\"value\":true},{\"id\":\"right.sensitivity\",\"value\":\"1.1\"}],\"tips\":[\"t\"],\"ingame\":[{\"setting\":\"Right Stick Min\",\"value\":\"0\"}]}";
    var (plan, ingame) = ClaudePrompt.Parse(json, p);
    True(plan.Reply == "Try this" && plan.Tips.Count == 1, "reply + tips");
    True(plan.Changes.All(c => SettingCatalog.Find(c.Id) != null), "unknown setting dropped");
    True(plan.Changes.First(c => c.Id == "right.deadzone").To == 0.25f, "clamped to max");
    True(plan.Changes.Any(c => c.Id == "aim.slowdown") == !p.AimSlowdown.Enabled, "bool parsed");
    True(plan.Changes.Any(c => c.Id == "right.sensitivity" && Math.Abs(c.To - 1.1f) < 1e-4), "string number parsed");
    True(ingame.Count == 1 && ingame[0].Setting == "Right Stick Min", "in-game values");
    True(ClaudePrompt.Parse("no json here", p).Plan.Changes.Count == 0, "plain text safe");
    True(ClaudePrompt.User("help", p, null, null).Contains("right.deadzone"), "prompt lists settings");
});

T("explain my settings and after-match suggestion", () =>
{
    var p = Presets.All().First(x => x.Name.StartsWith("Competitive")); p.SetAimOnBumpers(true);
    var ex = SettingsExplainer.Explain(p);
    True(ex.Count >= 5 && ex.Any(l => l.Contains("LB")), string.Join(" | ", ex.Take(3)));
    var t0 = new DateTime(2026, 12, 1);
    MatchReport M(int d, double tr, float dz) => new() { Started = t0.AddDays(d), Minutes = 20, TrackingPercent = tr, AvgAdsSeconds = 1.0, RightDeadzone = dz, Profile = "X" };
    var hist = new List<MatchReport> { M(1, 70, 0.03f), M(2, 71, 0.03f), M(3, 69, 0.03f), M(4, 72, 0.03f) };
    var last = M(5, 50, 0.08f); hist.Add(last);
    var q = new Profile(); q.RightStick.InnerDeadzone = 0.08f;
    var s = OfflineTuner.AfterMatch(last, hist, q);
    True(s != null && s.Changes.Any(c => c.Id == "right.deadzone" && c.To < 0.05f), s?.Reply ?? "none");
});

T("command layer: voice/phone commands are unique and answered", () =>
{
    var dir = Path.Combine(Path.GetTempPath(), "hilt-cmd-" + Guid.NewGuid().ToString("N")); Directory.CreateDirectory(dir);
    var store = new ProfileStore(dir); store.Load();
    var rt = new Hilt.Platform.HiltRuntime(new AppSettings(), store, _ => null);
    True(Hilt.Platform.HiltRuntime.Commands.Distinct().Count() == Hilt.Platform.HiltRuntime.Commands.Length, "no duplicate commands");
    foreach (var c in Hilt.Platform.HiltRuntime.Commands.Where(c => c != "launch warzone"))
        True(rt.RunCommand(c) != "Didn't catch that", "handled: " + c);
    True(rt.RunCommand("make me win") == "Didn't catch that", "unknown");
    Directory.Delete(dir, true);
});

Console.WriteLine($"\n{pass} passed, {fail} failed");
return fail == 0 ? 0 : 1;
