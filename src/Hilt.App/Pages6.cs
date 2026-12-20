using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using Hilt.Core.Features;
using Hilt.Core.Model;
using Hilt.Core.Processing;
using Hilt.Core.Profiles;
using Hilt.Platform;

namespace Hilt.App;

/// <summary>v1.9 Pro Tuner: auto-calibrate, curve editor, A/B blind tuner, Warzone settings matcher.</summary>
public sealed partial class Pages
{
    private static Profile CloneProfile(Profile p) => ProfileStore.Deserialize(ProfileStore.Serialize(p))!;

    public UIElement TunerPage()
    {
        return Scroll(Ui.Stack(
            Ui.H1("Pro Tuner"),
            Ui.Note("Four steps to the best setup your controller can physically give you: measure your sticks, shape your curves, prove which setup you actually aim better with, then match Warzone's settings so they don't fight Spartan."),
            CalibrateCard(),
            CurveCard(),
            ABCard(),
            MatcherCard(),
            LatencyCard()));
    }

    public void TickTuner(Snapshot s)
    {
        TickCalibrate(s);
        if (_curve != null) { _curve.Live = Math.Min(1, s.Raw.RightStick.Length); _curve.LiveOut = Math.Min(1, s.Output.RightStick.Length); _curve.Aiming = P.IsAiming(s.Raw); _curve.InvalidateVisual(); }
        TickAB(s);
    }

    // ===================================================================== 1. AUTO-CALIBRATE
    private Calibrator? _calL, _calR;
    private StickTestView? _calViewL, _calViewR;
    private TextBlock? _calStatus;
    private StackPanel? _calResult;
    private bool _calRunning;

    private UIElement CalibrateCard()
    {
        _calViewL = new StickTestView { Margin = new Thickness(0, 0, 16, 0) }; _calViewR = new StickTestView();
        _calStatus = new TextBlock { Foreground = Ui.Text, FontSize = 14, FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 6, 0, 8),
                                     Text = "Measures both sticks: how they rest, how far they reach in every direction, and whether one axis is longer. Takes about 15 seconds." };
        _calResult = new StackPanel();
        var labels = Ui.Row(new TextBlock { Text = "Left stick", Width = 216, Foreground = Ui.Faint, FontSize = 11 }, new TextBlock { Text = "Right stick", Foreground = Ui.Faint, FontSize = 11 });
        return Ui.Card(Ui.Stack(
            _calStatus,
            Ui.Row(
                Ui.Btn("▶  Start calibration", () => { _calL = new Calibrator(); _calR = new Calibrator(); _calRunning = true; _calResult!.Children.Clear(); }, primary: true),
                Ui.Btn("Finish now", () => { _calL?.Finish(); _calR?.Finish(); }),
                Ui.Btn("Undo calibration", () => { foreach (var st in new[] { P.LeftStick, P.RightStick }) { st.CenterOffset = default; st.RangeScale = 1; st.GainX = st.GainY = 1; } Ui.Changed?.Invoke(); _win.Notify("Calibration cleared — press Apply to keep"); })),
            labels,
            Ui.Row(_calViewL, _calViewR),
            _calResult), "1 · Auto-calibrate sticks");
    }

    private void TickCalibrate(Snapshot s)
    {
        if (_calViewL == null || _calViewR == null) return;
        _calViewL.Live = s.Raw.LeftStick; _calViewR.Live = s.Raw.RightStick;
        if (_calRunning && _calL != null && _calR != null)
        {
            double now = Environment.TickCount64 / 1000.0;
            _calL.Feed(s.Raw.LeftStick, now); _calR.Feed(s.Raw.RightStick, now);
            _calViewL.Outline = _calL.Reach; _calViewR.Outline = _calR.Reach;
            if (!s.Connected) _calStatus!.Text = "Connect your controller to calibrate.";
            else if (_calL.Phase == Calibrator.Step.Rest || _calR.Phase == Calibrator.Step.Rest)
                _calStatus!.Text = $"Step 1 of 2 — put the controller down and don't touch the sticks…  {Math.Min(_calL.Progress, _calR.Progress) * 100:0}%";
            else if (_calL.Phase != Calibrator.Step.Done || _calR.Phase != Calibrator.Step.Done)
                _calStatus!.Text = $"Step 2 of 2 — slowly roll BOTH sticks around the edge, 2–3 full circles.  Left {_calL.Progress * 100:0}% · Right {_calR.Progress * 100:0}%";
            else FinishCalibration();
        }
        _calViewL.InvalidateVisual(); _calViewR.InvalidateVisual();
    }

    private void FinishCalibration()
    {
        _calRunning = false;
        var rl = _calL!.Result(); var rr = _calR!.Result();
        Calibrator.Apply(rl, P.LeftStick); Calibrator.Apply(rr, P.RightStick);
        Ui.Changed?.Invoke();
        _calStatus!.Text = "✔ Calibrated. Press Apply (bottom right) to keep it.";
        _calResult!.Children.Clear();
        UIElement Block(string name, Calibrator.CalResult r) => Ui.Stack(
            Ui.Eyebrow(name),
            Ui.Label($"Rest offset {r.Center.Length * 100:0.0}%  ·  noise {r.Noise * 100:0.0}%  →  deadzone {r.InnerDeadzone * 100:0.0}%"),
            Ui.Label($"Reach {r.WorstReach * 100:0}% (range ×{r.RangeScale:0.00})  ·  axes X ×{r.GainX:0.00}, Y ×{r.GainY:0.00}  ·  circularity {(float.IsNaN(r.CircularityError) ? "–" : r.CircularityError.ToString("0.0") + "%")}"),
            Ui.Note(string.Join("\n", r.Notes)));
        _calResult.Children.Add(Block("Left stick", rl));
        _calResult.Children.Add(Block("Right stick", rr));
    }

    // ===================================================================== 2. CURVE EDITOR
    private CurveEditor? _curve;
    private bool _curveAds;

    private UIElement CurveCard()
    {
        _curve = new CurveEditor();
        var info = Ui.Note("");
        void Load()
        {
            if (_curveAds) _curve.Points = (float[])P.AimSlowdown.AdsCurve.Clone();
            else if (P.RightStick.Curve == CurveKind.Custom) _curve.Points = (float[])P.RightStick.CustomCurve.Clone();
            else _curve.Points = Enumerable.Range(1, 8).Select(i => Curves.Apply(P.RightStick.Curve, i / 8f, P.RightStick.Exponent, null)).ToArray();
            _curve.Title = _curveAds ? "Aiming (LB held)" : "Hip-fire";
            info.Text = _curveAds
                ? (P.AimSlowdown.UseAdsCurve ? "This curve is used while you aim, fading in with the aim blend." : "Not in use yet — drag a point or pick a preset to switch it on.")
                : "Drag the dots. Lower = finer aim for small movements; higher = faster. The dot shows your thumb live; the vertical line is what reaches the game.";
            _curve.InvalidateVisual();
        }
        _curve.Edited += pts =>
        {
            var clean = CurvePresets.Sanitize(pts);
            if (_curveAds) { P.AimSlowdown.AdsCurve = clean; P.AimSlowdown.UseAdsCurve = true; P.AimSlowdown.Enabled = true; }
            else { P.RightStick.CustomCurve = clean; P.RightStick.Curve = CurveKind.Custom; }
            _curve.Points = (float[])clean.Clone();
            Ui.Changed?.Invoke(); Load();
        };
        Load();
        var hip = new RadioButton { Content = "Hip-fire curve", IsChecked = true, Foreground = Ui.Text, Margin = new Thickness(0, 0, 16, 0) };
        var ads = new RadioButton { Content = "Aiming curve (while LB held)", Foreground = Ui.Text };
        hip.Checked += (_, _) => { _curveAds = false; Load(); };
        ads.Checked += (_, _) => { _curveAds = true; Load(); };
        var presets = Ui.Combo(CurvePresets.Names, -1, i => { _curve.RaiseEdited(CurvePresets.Get(CurvePresets.Names[i])); }, 200);
        var off = Ui.Btn("Turn aiming curve off", () => { P.AimSlowdown.UseAdsCurve = false; Ui.Changed?.Invoke(); Load(); });
        return Ui.Card(Ui.Stack(
            Ui.Row(hip, ads),
            Ui.Row(new TextBlock { Text = "Preset", Foreground = Ui.Dim, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 4, 0) }, presets, off),
            _curve, info), "2 · Curve editor");
    }

    // ===================================================================== 3. A/B BLIND TUNER
    private ABTest? _ab;
    private TrainerView? _abTrainer;
    private TextBlock? _abStatus;
    private StackPanel? _abResult;
    private Profile? _abA, _abB; private string _abBName = "";
    private DateTime _abNextStart = DateTime.MaxValue;

    private UIElement ABCard()
    {
        var options = new List<(string Name, Func<Profile?> Get)>();
        if (_win.Pending) options.Add(($"My unapplied changes to \"{_win.EditingOf}\"", () => CloneProfile(_win.Editing)));
        foreach (var prof in _rt.Store.Profiles.Where(x => x.Name != _rt.Active.Name)) { var pp = prof; options.Add((pp.Name, () => CloneProfile(pp))); }
        int pick = 0;
        var combo = Ui.Combo(options.Select(o => o.Name).ToList(), options.Count > 0 ? 0 : -1, i => pick = i, 340);
        _abStatus = new TextBlock { Foreground = Ui.Text, FontSize = 14, FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 8, 0, 6),
                                    Text = "6 short tracking rounds. Spartan secretly switches between your current profile (A) and the one you pick (B), so you can't favour either. Your scores decide. Tuning your aiming feel? Hold LB through every round." };
        _abResult = new StackPanel();
        _abTrainer = new TrainerView { Speed = _rt.Settings.TrainerSpeed, Duration = 20, Height = 300 };
        _abTrainer.Scored += OnAbScored;
        var rounds = 6;
        return Ui.Card(Ui.Stack(
            Ui.Labeled("A (current)", new TextBlock { Text = _rt.Active.Name, Foreground = Ui.Text, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(6, 0, 0, 0) }),
            Ui.Labeled("B (compare with)", combo),
            Ui.Row(
                Ui.Btn("▶  Start blind test", () =>
                {
                    if (options.Count == 0) { _abStatus!.Text = "Make another profile first (Profiles → Duplicate), change it, then compare."; return; }
                    _abA = CloneProfile(_rt.Active); _abB = options[Math.Clamp(pick, 0, options.Count - 1)].Get(); _abBName = options[Math.Clamp(pick, 0, options.Count - 1)].Name;
                    _ab = new ABTest(rounds); _abResult!.Children.Clear();
                    StartAbRound();
                }, primary: true),
                Ui.Btn("■  Stop", StopAb)),
            _abStatus, _abTrainer, _abResult), "3 · A/B blind tuner");
    }

    private void StartAbRound()
    {
        if (_ab == null || _ab.Done) return;
        _rt.Preview(_ab.CurrentIsB ? _abB : _abA);
        _abStatus!.Text = $"Round {_ab.Round + 1} of {_ab.Rounds} — get ready… (setup hidden)";
        _abNextStart = DateTime.Now.AddSeconds(3);
    }

    private void TickAB(Snapshot s)
    {
        if (_abTrainer == null) return;
        if (_ab != null && !_ab.Done && !_abTrainer.Running && DateTime.Now >= _abNextStart)
        {
            _abNextStart = DateTime.MaxValue;
            _abTrainer.Start(TrainerView.Mode.Tracking);
        }
        if (_ab != null && !_ab.Done && _abNextStart != DateTime.MaxValue)
            _abStatus!.Text = $"Round {_ab.Round + 1} of {_ab.Rounds} — starts in {Math.Max(0, (_abNextStart - DateTime.Now).TotalSeconds):0}…  (setup hidden)";
        else if (_ab != null && _abTrainer.Running) _abStatus!.Text = $"Round {_ab.Round + 1} of {_ab.Rounds}  ·  {_abTrainer.LiveText}";
        _abTrainer.Step(s.Output.RightStick);
    }

    private void OnAbScored(double score)
    {
        if (_ab == null || _ab.Done) return;
        _ab.Record(score);
        if (!_ab.Done) { StartAbRound(); return; }
        _rt.Preview(null);
        var v = _ab.Result();
        _abStatus!.Text = v.Text;
        _abResult!.Children.Clear();
        _abResult.Children.Add(Ui.Label($"A  {_rt.Active.Name}: {string.Join(" · ", _ab.ScoresA.Select(x => x.ToString("0")))}  →  avg {v.MeanA:0}"));
        _abResult.Children.Add(Ui.Label($"B  {_abBName}: {string.Join(" · ", _ab.ScoresB.Select(x => x.ToString("0")))}  →  avg {v.MeanB:0}"));
        if (v.Winner == "B")
        {
            var name = _abBName;
            _abResult.Children.Add(Ui.Btn(name.StartsWith("My unapplied") ? "Apply my changes (B won)" : $"Switch to \"{name}\" (B won)", () =>
            {
                if (name.StartsWith("My unapplied")) _win.Apply();
                else if (_rt.Store.Profiles.FirstOrDefault(x => x.Name == name) is { } prof) _rt.SelectProfile(prof);
            }, primary: true));
        }
    }

    private void StopAb()
    {
        _ab = null; _abNextStart = DateTime.MaxValue; _abTrainer?.Stop(); _rt.Preview(null);
        if (_abStatus != null) _abStatus.Text = "Stopped. Your normal profile is back.";
    }

    /// <summary>Leaving the page mid-test must always restore the real profile.</summary>
    public void LeaveTuner() { if (_ab != null && !_ab.Done) StopAb(); _calRunning = false; }

    // ===================================================================== 4. WARZONE MATCHER
    private UIElement MatcherCard()
    {
        var items = WarzoneMatch.For(P, _rt.Settings);
        var g = new Grid();
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(22) });
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(220) });
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(170) });
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        int row = 0;
        foreach (var it in items.OrderBy(i => i.Level == WarzoneMatch.Level.Conflict ? 0 : i.Level == WarzoneMatch.Level.Check ? 1 : 2))
        {
            g.RowDefinitions.Add(new RowDefinition());
            var (mark, col) = it.Level switch
            {
                WarzoneMatch.Level.Conflict => ("✖", Ui.Bad), WarzoneMatch.Level.Check => ("!", Ui.Warn), _ => ("✔", Ui.Good),
            };
            void Cell(UIElement e, int c) { Grid.SetRow(e, row); Grid.SetColumn(e, c); g.Children.Add(e); }
            Cell(new TextBlock { Text = mark, Foreground = col, FontWeight = FontWeights.Bold, Margin = new Thickness(0, 5, 0, 5) }, 0);
            Cell(new TextBlock { Text = it.Setting, Foreground = Ui.Text, Margin = new Thickness(0, 5, 8, 5), TextWrapping = TextWrapping.Wrap }, 1);
            Cell(new TextBlock { Text = it.Value, Foreground = Ui.Accent2, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 5, 8, 5), TextWrapping = TextWrapping.Wrap }, 2);
            Cell(new TextBlock { Text = it.Why, Foreground = Ui.Dim, FontSize = 12, Margin = new Thickness(0, 5, 0, 5), TextWrapping = TextWrapping.Wrap }, 3);
            row++;
        }
        int conflicts = items.Count(i => i.Level == WarzoneMatch.Level.Conflict), checks = items.Count(i => i.Level == WarzoneMatch.Level.Check);
        var head = new TextBlock
        {
            Text = conflicts > 0 ? $"✖ {conflicts} setting{(conflicts == 1 ? "" : "s")} will fight Spartan — fix these first." :
                   checks > 0 ? $"Pairs well. {checks} Spartan setting{(checks == 1 ? "" : "s")} worth a look." : "✔ Spartan and Warzone are matched.",
            Foreground = conflicts > 0 ? Ui.Bad : checks > 0 ? Ui.Warn : Ui.Good, FontWeight = FontWeights.SemiBold, FontSize = 14, Margin = new Thickness(0, 0, 0, 8),
        };
        return Ui.Card(Ui.Stack(
            Ui.Note($"Based on the profile you're editing (\"{_win.EditingOf}\"). Changes here update after you edit."),
            head, g,
            Ui.Row(Ui.Btn("Copy checklist", () => { try { Clipboard.SetText(WarzoneMatch.Checklist(P, _rt.Settings)); _win.Notify("Warzone checklist copied"); } catch { } }),
                   Ui.Btn("Refresh", () => _win.Rebuild()))), "4 · Warzone settings matcher");
    }
}

public sealed partial class Pages
{
    // ===================================================================== 5. LATENCY
    private UIElement LatencyCard()
    {
        var body = new StackPanel();
        void Fill()
        {
            body.Children.Clear();
            var s = _rt.Snapshot;
            var parts = LatencyBudget.For(P, s.InputHz, s.LatencyAvgMs, s.LoopHz);
            double total = LatencyBudget.Total(parts), fixable = parts.Where(x => x.Fixable).Sum(x => x.Ms);
            body.Children.Add(new TextBlock
            {
                Text = $"≈ {total:0.0} ms from your thumb to the virtual controller" + (fixable > 1 ? $"  ·  {fixable:0} ms of it can be cut" : "  ·  nothing left to cut"),
                Foreground = fixable > 1 ? Ui.Warn : Ui.Good, FontSize = 14, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 0, 8),
            });
            double max = Math.Max(10, parts.Max(x => x.Ms));
            foreach (var part in parts)
            {
                var g = new Grid { Margin = new Thickness(0, 3, 0, 3) };
                g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(250) });
                g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(70) });
                var name = new TextBlock { Text = part.Name, Foreground = Ui.Text, ToolTip = part.Note, VerticalAlignment = VerticalAlignment.Center, TextWrapping = TextWrapping.Wrap };
                var bar = new Border { Height = 8, CornerRadius = new CornerRadius(4), Background = part.Fixable ? Ui.Warn : Ui.Accent2, HorizontalAlignment = HorizontalAlignment.Left,
                                       Width = Math.Max(3, part.Ms / max * 360), VerticalAlignment = VerticalAlignment.Center };
                var ms = new TextBlock { Text = $"{part.Ms:0.0} ms", Foreground = Ui.Dim, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center };
                Grid.SetColumn(bar, 1); Grid.SetColumn(ms, 2);
                g.Children.Add(name); g.Children.Add(bar); g.Children.Add(ms);
                body.Children.Add(g);
            }
            body.Children.Add(Ui.Note("Orange = Spartan settings you can trim. Teal = hardware and processing. The game itself adds its own frame time on top; play at a high, stable FPS."));
        }
        Fill();
        var log = Ui.Note("");
        return Ui.Card(Ui.Stack(body,
            Ui.Row(Ui.Btn("Optimize for lowest delay", () =>
                   {
                       var changes = LatencyBudget.Optimize(P);
                       if (!changes[0].StartsWith("Already")) Ui.Changed?.Invoke();
                       log.Text = string.Join("\n", changes) + (changes[0].StartsWith("Already") ? "" : "\nPress Apply to keep. Re-run a drill to make sure aim still feels steady.");
                       Fill();
                   }, primary: true),
                   Ui.Btn("Measure again", Fill)),
            log), "5 · Input delay");
    }
}

/// <summary>Drag-the-dots response curve editor with your live stick drawn on it.</summary>
public sealed class CurveEditor : FrameworkElement
{
    public float[] Points { get; set; } = { 0.125f, 0.25f, 0.375f, 0.5f, 0.625f, 0.75f, 0.875f, 1f };
    public double Live { get; set; }
    public double LiveOut { get; set; }
    public bool Aiming { get; set; }
    public string Title { get; set; } = "";
    public event Action<float[]>? Edited;
    private int _drag = -1;
    private const double Pad = 34;

    public CurveEditor() { Height = 300; MinWidth = 320; Margin = new Thickness(0, 8, 0, 4); Cursor = Cursors.Hand; }

    public void RaiseEdited(float[] pts) => Edited?.Invoke(pts);

    private double Size => Math.Min(Math.Max(100, ActualWidth - 2 * Pad), Height - 2 * Pad);
    private Point P(double x, double y) => new(Pad + x * Size, Pad + (1 - y) * Size);

    protected override void OnRender(DrawingContext dc)
    {
        double s = Size;
        dc.DrawRoundedRectangle(Ui.Panel2, null, new Rect(0, 0, ActualWidth, Height), 6, 6);
        var grid = new Pen(Ui.Line, 1);
        for (int i = 0; i <= 4; i++)
        {
            double f = i / 4.0;
            dc.DrawLine(grid, P(f, 0), P(f, 1)); dc.DrawLine(grid, P(0, f), P(1, f));
        }
        dc.DrawLine(new Pen(Ui.Faint, 1) { DashStyle = DashStyles.Dash }, P(0, 0), P(1, 1));
        ControllerView.Text(dc, "stick →", new Point(Pad + s - 40, Pad + s + 8), 10, Ui.Faint);
        ControllerView.Text(dc, "speed", new Point(4, Pad - 4), 10, Ui.Faint);
        ControllerView.Text(dc, Title, new Point(Pad + 6, Pad + 4), 12, Aiming && Title.StartsWith("Aiming") ? Ui.Accent2 : Ui.Dim);

        // curve
        var geo = new StreamGeometry();
        using (var c = geo.Open())
        {
            c.BeginFigure(P(0, 0), false, false);
            for (int i = 0; i < Points.Length; i++) c.LineTo(P((i + 1) / (double)Points.Length, Points[i]), true, true);
        }
        geo.Freeze();
        dc.DrawGeometry(null, new Pen(Ui.Accent, 2.5) { LineJoin = PenLineJoin.Round }, geo);
        for (int i = 0; i < Points.Length; i++)
            dc.DrawEllipse(i == _drag ? Ui.Accent : Ui.Panel, new Pen(Ui.Accent, 2), P((i + 1) / (double)Points.Length, Points[i]), 6, 6);

        // live thumb
        if (Live > 0.01)
        {
            double y = Curves.Piecewise((float)Live, Points);
            dc.DrawLine(new Pen(Ui.Accent2, 1) { DashStyle = DashStyles.Dot }, P(Live, 0), P(Live, y));
            dc.DrawEllipse(Ui.Accent2, null, P(Live, y), 5, 5);
            ControllerView.Text(dc, $"in {Live * 100:0}% → game {LiveOut * 100:0}%", new Point(Pad + s + 8 > ActualWidth - 140 ? Pad + 8 : Pad + s + 8, Pad + 22), 11, Ui.Accent2);
        }
    }

    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        var m = e.GetPosition(this); double best = 18; _drag = -1;
        for (int i = 0; i < Points.Length; i++)
        {
            double d = (P((i + 1) / (double)Points.Length, Points[i]) - m).Length;
            if (d < best) { best = d; _drag = i; }
        }
        if (_drag >= 0) { CaptureMouse(); InvalidateVisual(); }
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        if (_drag < 0 || e.LeftButton != MouseButtonState.Pressed) return;
        double y = 1 - (e.GetPosition(this).Y - Pad) / Size;
        Points[_drag] = (float)Math.Round(Math.Clamp(y, 0, 1), 3);
        InvalidateVisual();
    }

    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
    {
        if (_drag < 0) return;
        _drag = -1; ReleaseMouseCapture();
        Edited?.Invoke((float[])Points.Clone());
    }
}
