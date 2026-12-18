using System;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Effects;
using Hilt.Core.Model;
using Hilt.Core.Profiles;
using Hilt.Platform;

namespace Hilt.App;

/// <summary>The Aim page: one-click competitive setup, aim-assist score, live tracking signal, in-game settings.</summary>
public sealed partial class Pages
{
    private ScoreRing? _ring; private TrackingLight? _trackLight, _aimLight;
    private TextBlock? _trackPct, _trackSmall;

    public UIElement AimPage()
    {
        var score = AimAssist.Score(P);
        _ring = new ScoreRing { Value = score, Width = 150, Height = 150, Margin = new Thickness(0, 0, 28, 0) };
        var heroText = Ui.Stack(
            new TextBlock { Text = "Max aim assist & tracking", FontSize = 26, FontWeight = FontWeights.Bold, Foreground = Ui.Text },
            new TextBlock
            {
                Text = "In current CoD, rotational aim assist is strongest while your right stick is tracking. The competitive setup gets every tiny " +
                       "right-stick movement to the game instantly — no stacked curves, no smoothing delay, hair-trigger fire, fastest ADS, " +
                       "and jump/crouch on the back buttons so your thumb never leaves the stick.",
                Foreground = Ui.Dim, TextWrapping = TextWrapping.Wrap, MaxWidth = 640, Margin = new Thickness(0, 6, 0, 12), FontSize = 13,
            },
            Ui.Check("I aim with LB and fire with RB (all profiles)", () => _rt.Settings.AimOnBumpers, v =>
                {
                    _rt.SetAimLayout(v);
                    var stored = _rt.Store.Profiles.FirstOrDefault(x => x.Name == _win.EditingOf);
                    if (!_win.Pending && stored != null) _win.BeginEdit(stored); else P.SetAimOnBumpers(v);
                    _win.Rebuild();
                },
                "One setting for every profile. Aim slowdown, gyro-while-aiming, the tracking meter, match reports and shot haptics follow LB/RB.", app: true),
            Ui.Row(
                Ui.Btn("⚡  Apply competitive setup", ApplyCompetitive, primary: true),
                Ui.Btn("Tune the profile I'm editing", () => { AimAssist.Tune(P); Ui.Changed?.Invoke(); _win.Rebuild(); _win.Notify("Tuned — press Apply"); })),
            new TextBlock { Text = $"Score for \"{P.Name}\"", Foreground = Ui.Dim, FontSize = 12, Margin = new Thickness(0, 6, 0, 0) });
        var hero = new Border
        {
            CornerRadius = new CornerRadius(18), Padding = new Thickness(26, 22, 26, 22), Margin = new Thickness(0, 0, 14, 16),
            Background = HeroBrush(), BorderBrush = Ui.Saber, BorderThickness = new Thickness(1),
            Effect = new DropShadowEffect { Color = Color.FromRgb(0x9B, 0x5C, 0xFF), BlurRadius = 30, ShadowDepth = 0, Opacity = 0.25 },
            Child = new DockPanel { Children = { Dock(_ring, System.Windows.Controls.Dock.Left), heroText } },
        };

        // Live tracking signal
        _trackLight = new TrackingLight { Label = "TRACKING", Color = Color.FromRgb(0x35, 0xD0, 0xBA) };
        _aimLight = new TrackingLight { Label = _rt.Settings.AimOnBumpers ? "AIMING (LB)" : "AIMING (LT)", Color = Color.FromRgb(0x9B, 0x5C, 0xFF) };
        _trackPct = new TextBlock { FontSize = 36, FontWeight = FontWeights.Bold, Foreground = Ui.Saber, Text = "—" };
        _trackSmall = Ui.Note("");
        var live = Ui.Card(Ui.Stack(
            Ui.Row(_aimLight, _trackLight),
            new TextBlock { Text = "Right stick tracking while aiming (last 30 s)", Foreground = Ui.Dim, FontSize = 12, Margin = new Thickness(0, 10, 0, 0) },
            _trackPct, _trackSmall,
            Ui.Note("Aim at something and keep making small right-stick corrections. Higher is better: above ~70% means aim assist " +
                    "is getting the tracking input it needs most of the time you're aiming."),
            Ui.Btn("Reset", () => _rt.Post(() => _rt.Tracking.Reset()))), "Live tracking signal");

        // Checks
        var checks = new StackPanel();
        foreach (var c in AimAssist.Review(P))
            checks.Children.Add(new DockPanel
            {
                Margin = new Thickness(0, 3, 0, 3),
                Children =
                {
                    Dock(new TextBlock { Text = c.Ok ? "✔" : "!", Width = 22, FontWeight = FontWeights.Bold, Foreground = c.Ok ? Ui.Good : Ui.Warn }, System.Windows.Controls.Dock.Left),
                    new TextBlock { Text = c.Text, Foreground = c.Ok ? Ui.Dim : Ui.Text, TextWrapping = TextWrapping.Wrap, MaxWidth = 560 },
                },
            });
        var checkCard = Ui.Card(checks, "Hilt settings check");

        // In-game settings
        var grid = new Grid { Margin = new Thickness(0, 4, 0, 0) };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(250) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        int r = 0;
        foreach (var (setting, value) in AimAssist.InGame)
        {
            grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            var a = new TextBlock { Text = setting, Foreground = Ui.Dim, Margin = new Thickness(0, 4, 12, 4) };
            var b = new TextBlock { Text = value, Foreground = Ui.Text, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 4, 0, 4), TextWrapping = TextWrapping.Wrap };
            Grid.SetRow(a, r); Grid.SetRow(b, r); Grid.SetColumn(b, 1);
            grid.Children.Add(a); grid.Children.Add(b); r++;
        }
        var inGame = Ui.Card(Ui.Stack(
            Ui.Note("Set these in Warzone / Black Ops 7: Settings → Controller. Hilt handles stick deadzones, so keep the in-game minimums at 0 unless a stick drifts."),
            grid,
            Ui.Btn("Copy list", () => { Clipboard.SetText(string.Join("\n", AimAssist.InGame.Select(x => $"{x.Setting}: {x.Value}"))); _win.Notify("In-game settings copied"); })),
            "In-game settings");

        return Scroll(Ui.Stack(hero, Wrap(live, checkCard), inGame,
            Ui.Card(Ui.Stack(
                Ui.Note("• Wired or R10 2.4 GHz dongle (1000 Hz). Bluetooth is 125 Hz — fine for casual, not for ranked."),
                Ui.Note("• Trigger switches on the back: RT in short-travel/microswitch mode for fire, LT in Hall mode."),
                Ui.Note("• Leadjoy app: jitter filter and smoothing OFF; profile in X-input mode."),
                Ui.Note("• Keep the right thumb moving on targets. Strafing with only the left stick gives less rotational aim assist."),
                Ui.Note("• Aiming on LT: Hilt's LT reaches 100% at 40% travel and RT fires at 4%. Aiming on LB / firing on RB: bumpers are already instant, nothing to tune — keep Trigger Flip on in Warzone.")), "Pro tips")));
    }

    private static T Dock<T>(T e, System.Windows.Controls.Dock d) where T : UIElement { DockPanel.SetDock(e, d); return e; }

    private static Brush HeroBrush()
    {
        var g = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(1, 1) };
        g.GradientStops.Add(new GradientStop(Color.FromRgb(0x24, 0x1A, 0x45), 0));
        g.GradientStops.Add(new GradientStop(Color.FromRgb(0x17, 0x18, 0x24), 0.6));
        g.GradientStops.Add(new GradientStop(Color.FromRgb(0x10, 0x2A, 0x30), 1));
        g.Freeze(); return g;
    }

    private void ApplyCompetitive()
    {
        if (!_win.ConfirmLeaveEdits()) return;
        var store = _rt.Store;
        bool bumpers = _rt.Settings.AimOnBumpers;
        var p = store.Profiles.FirstOrDefault(x => x.Name == AimAssist.CompetitivePreset().Name);
        if (p == null) { p = AimAssist.CompetitivePreset(); store.Profiles.Add(p); }
        else
        {
            // Refresh the tuning but keep the user's own button layout and calibration.
            var fresh = AimAssist.CompetitivePreset();
            fresh.Map = p.Map; fresh.Layers = p.Layers; fresh.Macros = p.Macros; fresh.Games = p.Games;
            fresh.Gyro.Bias = p.Gyro.Bias;
            fresh.LeftStick.CenterOffset = p.LeftStick.CenterOffset; fresh.LeftStick.RangeScale = p.LeftStick.RangeScale;
            fresh.RightStick.CenterOffset = p.RightStick.CenterOffset; fresh.RightStick.RangeScale = p.RightStick.RangeScale;
            p = store.Replace(p, fresh);
        }
        foreach (var other in store.Profiles.Where(x => x != p && x.Games.Any(g => g.Equals("cod.exe", StringComparison.OrdinalIgnoreCase))))
        { other.Games.RemoveAll(g => g.Equals("cod.exe", StringComparison.OrdinalIgnoreCase)); store.Save(other); }
        if (!p.Games.Contains("cod.exe")) p.Games.Add("cod.exe");
        p.SetAimOnBumpers(bumpers);
        store.Save(p);
        _rt.SelectProfile(p);
        _win.BeginEdit(p);
        _win.Rebuild();
        _win.Notify("Competitive setup is live and switches on for cod.exe. Now match the in-game settings below.");
    }

    public void TickAim(Snapshot s)
    {
        if (_trackLight == null || _aimLight == null || _trackPct == null || _trackSmall == null) return;
        var t = _rt.Tracking;
        _trackLight.On = t.TrackingNow; _trackLight.InvalidateVisual();
        _aimLight.On = t.AimingNow; _aimLight.InvalidateVisual();
        var pct = t.TrackingWhileAimingPercent;
        _trackPct.Text = double.IsNaN(pct) ? "—" : $"{pct:0}%";
        _trackSmall.Text = t.SmallestSent < 1f
            ? $"Smallest right-stick movement sent to the game: {t.SmallestSent * 100:0.0}% of full tilt  ·  {s.InputHz:0} updates/s"
            : $"Move the right stick to measure  ·  {s.InputHz:0} updates/s";
    }
}

/// <summary>Circular 0–100 score with the saber gradient and a soft glow.</summary>
public sealed class ScoreRing : FrameworkElement
{
    public int Value { get; set; }
    protected override void OnRender(DrawingContext dc)
    {
        double w = ActualWidth, h = ActualHeight, r = Math.Min(w, h) / 2 - 10;
        var c = new Point(w / 2, h / 2);
        dc.DrawEllipse(null, new Pen(Ui.Panel2, 12), c, r, r);
        double frac = Math.Clamp(Value / 100.0, 0, 1);
        if (frac > 0)
        {
            double a0 = -Math.PI / 2, a1 = a0 + frac * 2 * Math.PI;
            var g = new StreamGeometry();
            using (var ctx = g.Open())
            {
                ctx.BeginFigure(new Point(c.X + r * Math.Cos(a0), c.Y + r * Math.Sin(a0)), false, false);
                if (frac >= 0.999)
                {
                    ctx.ArcTo(new Point(c.X - r, c.Y), new Size(r, r), 0, false, SweepDirection.Clockwise, true, false);
                    ctx.ArcTo(new Point(c.X + r * Math.Cos(a0), c.Y + r * Math.Sin(a0) + 0.01), new Size(r, r), 0, false, SweepDirection.Clockwise, true, false);
                }
                else ctx.ArcTo(new Point(c.X + r * Math.Cos(a1), c.Y + r * Math.Sin(a1)), new Size(r, r), 0, frac > 0.5, SweepDirection.Clockwise, true, false);
            }
            g.Freeze();
            dc.DrawGeometry(null, new Pen(Ui.Saber, 12) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round }, g);
        }
        var big = new FormattedText(Value.ToString(), CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, new Typeface(new FontFamily("Segoe UI"), FontStyles.Normal, FontWeights.Bold, FontStretches.Normal), 40, Ui.Text, 1.25);
        dc.DrawText(big, new Point(c.X - big.Width / 2, c.Y - big.Height / 2 - 8));
        var small = new FormattedText("AIM ASSIST", CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, new Typeface("Segoe UI"), 11, Ui.Dim, 1.25);
        dc.DrawText(small, new Point(c.X - small.Width / 2, c.Y + 18));
    }
}

/// <summary>A pill-shaped indicator that glows while its signal is active.</summary>
public sealed class TrackingLight : FrameworkElement
{
    public bool On { get; set; }
    public string Label { get; set; } = "";
    public Color Color { get; set; } = Colors.White;
    public TrackingLight() { Width = 170; Height = 46; Margin = new Thickness(0, 0, 12, 0); }

    protected override void OnRender(DrawingContext dc)
    {
        var rect = new Rect(0, 4, Width, Height - 8);
        var fill = new SolidColorBrush(On ? Color.FromArgb(0x40, Color.R, Color.G, Color.B) : Color.FromArgb(0xFF, 0x20, 0x21, 0x2F));
        var pen = new Pen(new SolidColorBrush(On ? Color : Color.FromRgb(0x34, 0x35, 0x4D)), On ? 2 : 1);
        if (On) dc.DrawRoundedRectangle(new SolidColorBrush(Color.FromArgb(0x30, Color.R, Color.G, Color.B)), null, new Rect(-4, 0, Width + 8, Height), 22, 22);
        dc.DrawRoundedRectangle(fill, pen, rect, 19, 19);
        dc.DrawEllipse(new SolidColorBrush(On ? Color : Color.FromRgb(0x50, 0x52, 0x6E)), null, new Point(22, Height / 2), 6, 6);
        var ft = new FormattedText(Label, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight,
            new Typeface(new FontFamily("Segoe UI"), FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal), 12, On ? Brushes.White : Ui.Dim, 1.25);
        dc.DrawText(ft, new Point(38, Height / 2 - ft.Height / 2));
    }
}
