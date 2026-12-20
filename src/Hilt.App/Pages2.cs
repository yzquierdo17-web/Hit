using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Hilt.Core.Diagnostics;
using Hilt.Core.Engine;
using Hilt.Core.Model;
using Hilt.Core.Profiles;
using Hilt.Platform;

namespace Hilt.App;

/// <summary>v1.1 pages and sections: setup wizard, undo/share, aim slowdown, tester tools, phone remote, capture diff.</summary>
public sealed partial class Pages
{
    // ===================================================================== WELCOME / SETUP WIZARD
    private TextBlock? _wDrivers, _wDevice, _wPaddles, _wGyro;
    private Btn _seenPaddles;

    public UIElement Welcome()
    {
        _seenPaddles = Btn.None;
        _wDrivers = Ui.Label(""); _wDevice = Ui.Label(""); _wPaddles = Ui.Label(""); _wGyro = Ui.Label("");
        bool vigem = ViGEmPad.DriverAvailable(), hidhide = HidHide.Installed;
        _wDrivers.Text = $"{(vigem ? "✔" : "✖")} ViGEmBus (virtual controller)\n{(hidhide ? "✔" : "✖")} HidHide (stops double input)";
        var hideLog = Ui.Note("");
        var profiles = _rt.Store.Profiles;

        return Scroll(Ui.Stack(
            Ui.H1("Welcome to Spartan"),
            Ui.Note("Five quick steps. Everything here can be changed later on the other pages."),
            Ui.Card(Ui.Stack(_wDrivers,
                Ui.Row(Ui.Btn("Get ViGEmBus", () => OpenUrl("https://github.com/nefarius/ViGEmBus/releases/latest")),
                       Ui.Btn("Get HidHide", () => OpenUrl("https://github.com/nefarius/HidHide/releases/latest"))),
                Ui.Note("Install both, reboot after HidHide, then come back here.")), "1 · Drivers"),
            Ui.Card(Ui.Stack(_wDevice, _wGyro,
                Ui.Note("Plug in the cable or the R10 dongle. For gyro aim, put the controller in Switch mode (see docs/SETUP.md).")), "2 · Controller"),
            Ui.Card(Ui.Stack(
                Ui.Note("Press each back button and top button once. If a box stays empty, set it to F13–F16 in the Leadjoy app (Setup page explains)."),
                _wPaddles), "3 · Back and top buttons"),
            Ui.Card(Ui.Stack(
                Ui.Btn("Hide the real controller from games", () =>
                {
                    var d = _rt.Source.Current;
                    hideLog.Text = !hidhide ? "Install HidHide first." : d == null ? "Connect the controller first." : HidHide.HideController(d.Path);
                }, hidhide),
                hideLog,
                Ui.Note("Steam games: Properties → Controller → Disable Steam Input.")), "4 · No double input"),
            Ui.Card(Ui.Stack(
                Ui.Check("I aim with LB and fire with RB", () => _rt.Settings.AimOnBumpers, v => _rt.SetAimLayout(v), null, app: true),
                Ui.Labeled("Start with", Ui.Combo(profiles.Select(p => p.Name).ToList(), profiles.IndexOf(_rt.Active), i => { if (_win.ConfirmLeaveEdits()) _rt.SelectProfile(profiles[i]); }, 300)),
                Ui.Note("Game profiles (CoD, Delta Force, racing) switch on by themselves when the game is in front."),
                Ui.Btn("Finish", () => { _rt.Settings.FirstRunDone = true; _rt.Settings.Save(); _win.Go("Dashboard"); }, true)), "5 · Profile")));
    }

    public void TickWelcome(Snapshot s)
    {
        if (_wDevice == null || _wPaddles == null || _wGyro == null) return;
        _wDevice.Text = s.Device == null ? "✖ No controller found yet" : $"✔ {s.Device.Name} — {s.Device.Mode} mode";
        _wGyro.Text = s.Device == null ? "" : s.Device.HasGyro ? "✔ Gyro available" : "Gyro not available in this mode (fine if you don't use gyro aim)";
        _seenPaddles |= s.PaddlesFromSdl | s.PaddlesFromKeys;
        string Mark(Btn b, string n) => $"{((_seenPaddles & b) != 0 ? "✔" : "○")} {n}";
        _wPaddles.Text = string.Join("    ", Mark(Btn.P1, "Back L"), Mark(Btn.P2, "Back R"), Mark(Btn.M1, "Top L"), Mark(Btn.M2, "Top R"));
    }

    private static void OpenUrl(string url) { try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(url) { UseShellExecute = true }); } catch { } }

    // ===================================================================== UNDO / SHARE / COMPARE
    private UIElement ProfileTools()
    {
        var diffText = Ui.Note(""); diffText.FontFamily = new FontFamily("Consolas");
        var codeBox = Ui.Input("", _ => { }, 360, multiline: true); codeBox.MinHeight = 60;
        return Ui.Stack(
            Ui.Row(
                Ui.Btn("Undo last Apply", () => { if (_win.Pending) { _win.Notify("Discard or apply your current changes first"); return; } _win.UndoApply(); }),
                Ui.Btn("Revert to when opened", () =>
                {
                    if (MessageBox.Show("Go back to how this profile was when you opened it? This applies immediately.", "Spartan Controller Pro", MessageBoxButton.YesNo) == MessageBoxResult.Yes)
                        _win.RevertToOpened();
                }),
                Ui.Btn("What changed?", () =>
                {
                    var stored = _rt.Store.Profiles.FirstOrDefault(x => x.Name == _win.EditingOf);
                    var pending = stored == null ? new List<string>() : ProfileHistory.Diff(ProfileStore.Serialize(stored), ProfileStore.Serialize(P));
                    var applied = stored == null ? new List<string>() : ProfileHistory.Diff(_win.History.Saved, ProfileStore.Serialize(stored));
                    string Block(string title, List<string> d) => $"{title}\n" + (d.Count == 0 ? "  (none)" : string.Join("\n", d.Take(30).Select(x => "  " + x)) + (d.Count > 30 ? $"\n  …and {d.Count - 30} more" : ""));
                    diffText.Text = Block("Not applied yet:", pending) + "\n\n" + Block("Applied since opened:", applied);
                })),
            diffText,
            Ui.H2("Share code"),
            Ui.Note("Copy a code to share this profile, or paste someone's code to add theirs. Calibration isn't included (it's per controller)."),
            codeBox,
            Ui.Row(
                Ui.Btn("Copy code for this profile", () => { var c = ShareCode.Encode(P); codeBox.Text = c; Clipboard.SetText(c); _win.Notify("Share code copied"); }),
                Ui.Btn("Add profile from code", () =>
                {
                    try
                    {
                        if (!_win.ConfirmLeaveEdits()) return;
                        var text = codeBox.Text.Trim().Length > 0 ? codeBox.Text : Clipboard.GetText();
                        var p = ShareCode.Decode(text);
                        var name = p.Name; int i = 2; while (_rt.Store.Profiles.Any(x => x.Name == name)) name = $"{p.Name} {i++}";
                        p.Name = name; p.Games.Clear();
                        _rt.Store.Profiles.Add(p); _rt.Store.Save(p); _win.EditProfile(p);
                        _win.Notify($"Added profile \"{p.Name}\"");
                    }
                    catch (Exception e) { MessageBox.Show("That code didn't work: " + e.Message, "Spartan Controller Pro"); }
                })));
    }

    // ===================================================================== AIM SLOWDOWN
    private UIElement AimCard()
    {
        var a = P.AimSlowdown;
        var srcBtns = Buttons.Physical.ToList();
        return Ui.Card(Ui.Stack(
            Ui.Note("Slows the right stick while you hold a button — usually LT, so aiming down sights is steadier without changing your hip-fire speed."),
            Ui.Check("Enable aim slowdown", () => a.Enabled, v => a.Enabled = v),
            Ui.Labeled("While holding", Ui.Combo(srcBtns.Select(Buttons.Label).ToList(), srcBtns.IndexOf(a.Button), i => { a.Button = srcBtns[i]; Ui.Changed?.Invoke(); })),
            Ui.Slider("Speed while held", () => a.Scale, v => a.Scale = v, 0.2, 1, 0.01, "0.00"),
            Ui.Slider("Blend time (s)", () => a.Blend, v => a.Blend = v, 0, 0.4, 0.01, "0.00", "Eases in and out so the crosshair doesn't jump."),
            Ui.Check("Also slow gyro/mouse aim", () => a.AffectsGyro, v => a.AffectsGyro = v)), "Aim slowdown");
    }

    // ===================================================================== AIM ASSIST
    private float _gameRightMin, _gameLeftMin;
    private UIElement AimAssistCard()
    {
        var review = new StackPanel();
        void Fill()
        {
            review.Children.Clear();
            foreach (var c in AimAssist.Review(P))
                review.Children.Add(new TextBlock { Text = (c.Ok ? "✔  " : "⚠  ") + c.Text, Foreground = c.Ok ? Ui.Dim : Ui.Warn, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 2, 0, 2), MaxWidth = 900 });
        }
        Fill();
        return Ui.Stack(
            Ui.Note("In current CoD, rotational aim assist only reaches full strength while your right stick is giving tracking input. Spartan's job is to get every small " +
                    "right-stick movement to the game cleanly, with no added delay or stacked curves. It doesn't add aim help of its own, and it won't run stick-jitter " +
                    "scripts — Activision bans those."),
            review,
            Ui.Slider("In-game Right Stick Min", () => _gameRightMin * 100, v => _gameRightMin = v / 100f, 0, 30, 1, "0", "What your in-game deadzone is set to. 0 is best; Spartan handles drift.", app: true),
            Ui.Slider("In-game Left Stick Min", () => _gameLeftMin * 100, v => _gameLeftMin = v / 100f, 0, 30, 1, "0", null, app: true),
            Ui.Row(
                Ui.Btn("Tune this profile for aim assist", () => { AimAssist.Tune(P, _gameRightMin, _gameLeftMin); Ui.Changed?.Invoke(); _win.Rebuild(); _win.Notify("Tuned for aim assist — press Apply"); }, true),
                Ui.Btn("Re-check", Fill),
                Ui.Btn("Use the Warzone profile for cod.exe", () =>
                {
                    if (_win.Pending) { _win.Notify("Apply or discard your changes first"); return; }
                    var wz = _rt.Store.Profiles.FirstOrDefault(x => x.Name.StartsWith("Warzone"));
                    if (wz == null) { wz = AimAssist.WarzonePreset(); _rt.Store.Profiles.Add(wz); }
                    foreach (var other in _rt.Store.Profiles.Where(x => x != wz && x.Games.Any(g => g.Equals("cod.exe", StringComparison.OrdinalIgnoreCase))))
                    { other.Games.RemoveAll(g => g.Equals("cod.exe", StringComparison.OrdinalIgnoreCase)); _rt.Store.Save(other); }
                    if (!wz.Games.Contains("cod.exe")) wz.Games.Add("cod.exe");
                    _rt.Store.Save(wz);
                    _win.BeginEdit(_rt.Store.Profiles.First(x => x.Name == _win.EditingOf));
                    _win.Rebuild(); _win.Notify("Warzone profile now switches on automatically for cod.exe");
                })),
            Ui.Note("Warzone and multiplayer both run as cod.exe, so only one profile can switch on automatically for it. Pick the other from the quick menu (hold Home)."));
    }

    // ===================================================================== TESTER EXTRAS
    private TextBlock? _extraText;
    private UIElement TesterExtras()
    {
        _extraText = Ui.Label(""); _extraText.FontFamily = new FontFamily("Consolas");
        return Ui.Stack(_extraText, Ui.Btn("Reset latency", () => _rt.Latency.Reset()),
            Ui.Note("Latency = time Spartan adds between reading the controller and handing the frame to the virtual pad. " +
                    "Connection delay (cable vs 2.4G vs Bluetooth) shows up as the input rate: ~1000/s means ~1 ms between updates, ~125/s means ~8 ms."));
    }

    private UIElement ReportRateCard()
    {
        var result = Ui.Label("Spin the RIGHT stick in fast circles for the whole test, then read the result.");
        var big = new TextBlock { FontSize = 38, FontWeight = FontWeights.SemiBold, Foreground = Ui.Text, Text = "— Hz" };
        var bar = new ProgressBar { Maximum = 1, Value = 0, Margin = new Thickness(0, 6, 0, 6) };
        var start = Ui.Btn("Start 5-second test", () => { }, primary: true);
        start.Click += async (_, _) =>
        {
            start.IsEnabled = false; big.Text = "Spin!"; result.Text = "Measuring… keep spinning the right stick";
            var timer = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(50) };
            var t0 = DateTime.Now; timer.Tick += (_, _) => bar.Value = Math.Min(1, (DateTime.Now - t0).TotalSeconds / 5); timer.Start();
            try
            {
                var r = await _rt.MeasureReportRateAsync(5);
                big.Text = $"{r.PeakHz:0} Hz";
                result.Text = $"{r.Verdict}\nAverage {r.AverageHz:0} Hz · peak {r.PeakHz:0} Hz · timing jitter {r.JitterMs:0.00} ms · {r.Reports} reports in {r.Seconds:0.0} s · read via {_rt.Source.Backend}";
            }
            catch (Exception e) { result.Text = "Test failed: " + e.Message; }
            finally { timer.Stop(); bar.Value = 0; start.IsEnabled = true; }
        };
        return Ui.Card(Ui.Stack(big, bar, result, start,
            Ui.Note("Cable or R10 2.4 GHz dongle should show ~1000 Hz. Bluetooth shows ~125 Hz. The rate is set inside the controller (Leadjoy app), so Spartan measures it but can't raise it.")), "Report rate test");
    }

    private void TickTesterExtras(Snapshot s)
    {
        if (_extraText == null) return;
        string Src(Btn b) => (s.PaddlesFromSdl & b) != 0 ? "SDL (direct)" : (s.PaddlesFromKeys & b) != 0 ? "F-key" : "—";
        double gap = s.InputHz > 0 ? 1000 / s.InputHz : 0;
        _extraText.Text =
            $"Spartan processing: avg {s.LatencyAvgMs:0.000} ms   99% {s.LatencyP99Ms:0.000} ms\n" +
            $"Input updates: {s.InputHz:0}/s  (~{gap:0.0} ms apart)  ·  {_rt.Battery.Connection}\n" +
            $"Back L: {Src(Btn.P1)}   Back R: {Src(Btn.P2)}   Top L: {Src(Btn.M1)}   Top R: {Src(Btn.M2)}\n" +
            (s.PaddlesFromSdl != Btn.None ? "✔ Windows sees the extra buttons directly in this mode — no F-key mapping needed." : "Press a back button to see where it comes from.");
    }

    // ===================================================================== RECORD & COMPARE
    private InputRecording? _rec;
    private UIElement RecordCompare()
    {
        var status = Ui.Note("Record a few seconds of real stick movement, then replay it through two profiles to see the difference.");
        var trace = new TraceView();
        var names = _rt.Store.Profiles.Select(p => p.Name).ToList();
        int other = Math.Min(names.Count - 1, Math.Max(0, names.IndexOf(P.Name) == 0 ? 1 : 0));
        var pick = Ui.Combo(names, other, i => other = i, 260);
        return Ui.Stack(status,
            Ui.Row(
                Ui.Btn("Record 5 s", async () =>
                {
                    _rec = new InputRecording(); _rt.Recording = _rec; status.Text = "Recording… move the right stick like you would in game";
                    await System.Threading.Tasks.Task.Delay(5000);
                    _rt.Recording = null; status.Text = $"Recorded {_rec.Frames.Count} samples ({_rec.Duration:0.0} s).";
                }, true),
                Ui.Labeled("Compare with", pick),
                Ui.Btn("Compare", () =>
                {
                    if (_rec == null || _rec.Frames.Count < 10) { status.Text = "Record first."; return; }
                    var b = _rt.Store.Profiles[Math.Clamp(other, 0, _rt.Store.Profiles.Count - 1)];
                    trace.A = _rec.Replay(P); trace.B = _rec.Replay(b); trace.Raw = _rec.Frames;
                    trace.Label = $"grey = raw · purple = {P.Name} · teal = {b.Name}"; trace.InvalidateVisual();
                }),
                Ui.Btn("Save as CSV", () =>
                {
                    if (_rec == null) return;
                    var dlg = new Microsoft.Win32.SaveFileDialog { Filter = "CSV|*.csv", FileName = $"hilt-recording-{DateTime.Now:yyyyMMdd-HHmmss}.csv" };
                    if (dlg.ShowDialog() == true) File.WriteAllText(dlg.FileName, _rec.ToCsv());
                }),
                Ui.Btn("Load CSV", () =>
                {
                    var dlg = new Microsoft.Win32.OpenFileDialog { Filter = "CSV|*.csv" };
                    if (dlg.ShowDialog() == true) { _rec = InputRecording.FromCsv(File.ReadAllText(dlg.FileName)); status.Text = $"Loaded {_rec.Frames.Count} samples."; }
                })),
            trace);
    }

    // ===================================================================== PHONE REMOTE
    private UIElement RemoteCard()
    {
        var st = _rt.Settings;
        var info = Ui.Label("");
        void Fill() => info.Text = st.RemoteEnabled
            ? $"On your phone (same Wi-Fi), open:\n{_rt.Remote?.Url ?? "starting…"}\nPIN: {st.RemotePin}"
            : "Off";
        Fill();
        return Ui.Stack(
            Ui.Note("Switch profiles, toggle gyro/turbo/slowdown, adjust sensitivity and see battery from your phone's browser. Works on your home network only, and every action needs the PIN. Windows may ask to allow Spartan through the firewall — choose Private networks."),
            Ui.Check("Enable phone remote", () => st.RemoteEnabled, v => { st.RemoteEnabled = v; st.Save(); _rt.StartRemote(); Fill(); }, app: true),
            info,
            Ui.Row(
                Ui.Btn("New PIN", () => { st.RemotePin = Random.Shared.Next(100000, 999999).ToString(); st.Save(); Fill(); }),
                Ui.Btn("Copy address", () => { if (_rt.Remote != null) Clipboard.SetText(_rt.Remote.Url); })),
            Ui.Slider("Port", () => st.RemotePort, v => st.RemotePort = (int)v, 1024, 65000, 1, "0", app: true),
            Ui.Btn("Apply port", () => { st.Save(); _rt.StartRemote(); Fill(); }));
    }

    // ===================================================================== CAPTURE DIFF
    private UIElement DiffCard(Func<string> logDir)
    {
        string? a = null, b = null;
        var res = Ui.Note(""); res.FontFamily = new FontFamily("Consolas");
        string? Pick()
        {
            var dlg = new Microsoft.Win32.OpenFileDialog { Filter = "Spartan capture|*.txt", InitialDirectory = logDir() };
            return dlg.ShowDialog() == true ? dlg.FileName : null;
        }
        return Ui.Stack(
            Ui.Note("Capture once, change ONE thing (a setting in the Leadjoy app, a mode, or hold one button), capture again, then compare. " +
                    "Bytes that changed point at what the controller is reporting or acknowledging."),
            Ui.Row(Ui.Btn("Pick capture A", () => { a = Pick(); res.Text = $"A: {Path.GetFileName(a)}\nB: {Path.GetFileName(b)}"; }),
                   Ui.Btn("Pick capture B", () => { b = Pick(); res.Text = $"A: {Path.GetFileName(a)}\nB: {Path.GetFileName(b)}"; }),
                   Ui.Btn("Compare", () =>
                   {
                       if (a == null || b == null) { res.Text = "Pick both captures first."; return; }
                       var d = CaptureDiff.Compare(CaptureDiff.Parse(File.ReadAllText(a)), CaptureDiff.Parse(File.ReadAllText(b)));
                       res.Text = d.Count == 0 ? "No differences." : string.Join("\n", d.Take(60));
                   }, true)),
            res);
    }
}

/// <summary>Plots right-stick X over time for a recording replayed through two profiles.</summary>
public sealed class TraceView : FrameworkElement
{
    public List<OutputPad>? A, B; public List<PadState>? Raw; public string Label = "";
    public TraceView() { Height = 220; MinWidth = 600; Margin = new Thickness(0, 8, 0, 0); }

    protected override void OnRender(DrawingContext dc)
    {
        double w = ActualWidth, h = Height;
        dc.DrawRoundedRectangle(Ui.Panel2, new Pen(Ui.Line, 1), new Rect(0, 0, w, h), 8, 8);
        dc.DrawLine(new Pen(Ui.Line, 1), new Point(0, h / 2), new Point(w, h / 2));
        if (A == null || B == null || Raw == null || A.Count < 2) { ControllerView.Text(dc, "Record, then Compare", new Point(w / 2, h / 2), 12, Ui.Dim, center: true); return; }
        void Line(Func<int, float> y, Brush b, double thick)
        {
            var g = new StreamGeometry();
            using (var c = g.Open())
            {
                int n = A.Count, step = Math.Max(1, n / 1500);
                c.BeginFigure(new Point(0, h / 2 - y(0) * (h / 2 - 8)), false, false);
                for (int i = step; i < n; i += step) c.LineTo(new Point(i * w / (n - 1), h / 2 - y(i) * (h / 2 - 8)), true, false);
            }
            g.Freeze(); dc.DrawGeometry(null, new Pen(b, thick), g);
        }
        Line(i => Raw[i].RightStick.X, Ui.Dim, 1);
        Line(i => A[i].RightStick.X, Ui.Accent, 2);
        Line(i => B[i].RightStick.X, Ui.Accent2, 2);
        ControllerView.Text(dc, "right stick X over time   " + Label, new Point(10, 12), 11, Ui.Dim);
    }
}
