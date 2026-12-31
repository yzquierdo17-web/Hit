using System;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Effects;
using Hilt.Core.Features;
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
            CornerRadius = new CornerRadius(8), Padding = new Thickness(26, 22, 26, 22), Margin = new Thickness(0, 0, 0, 16),
            Background = HeroBrush(), BorderBrush = Ui.Line, BorderThickness = new Thickness(1),
            Child = new DockPanel { Children = { Dock(_ring, System.Windows.Controls.Dock.Left), heroText } },
        };

        // Live tracking signal
        _trackLight = new TrackingLight { Label = "TRACKING", Color = Color.FromRgb(0x35, 0xD0, 0xBA) };
        _aimLight = new TrackingLight { Label = _rt.Settings.AimOnBumpers ? "AIMING (LB)" : "AIMING (LT)", Color = Color.FromRgb(0x9B, 0x5C, 0xFF) };
        _trackPct = new TextBlock { FontSize = 34, FontWeight = FontWeights.SemiBold, Foreground = Ui.Text, Text = "Waiting for aim input" };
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
        var checkCard = Ui.Card(checks, "Spartan settings check");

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
            Ui.Note("Set these in Warzone / Black Ops 7: Settings → Controller. Spartan handles stick deadzones, so keep the in-game minimums at 0 unless a stick drifts."),
            grid,
            Ui.Btn("Copy list", () => { Clipboard.SetText(string.Join("\n", AimAssist.InGame.Select(x => $"{x.Setting}: {x.Value}"))); _win.Notify("In-game settings copied"); })),
            "In-game settings");

        return Scroll(Ui.Stack(hero, StickyCard(), StickyExtrasCard(), Wrap(live, checkCard), inGame,
            Ui.Card(Ui.Stack(
                Ui.Note("• Wired or R10 2.4 GHz dongle (1000 Hz). Bluetooth is 125 Hz — fine for casual, not for ranked."),
                Ui.Note("• Trigger switches on the back: RT in short-travel/microswitch mode for fire, LT in Hall mode."),
                Ui.Note("• Leadjoy app: jitter filter and smoothing OFF; profile in X-input mode."),
                Ui.Note("• Keep the right thumb moving on targets. Strafing with only the left stick gives less rotational aim assist."),
                Ui.Note("• Aiming on LT: Spartan's LT reaches 100% at 40% travel and RT fires at 4%. Aiming on LB / firing on RB: bumpers are already instant, nothing to tune — keep Trigger Flip on in Warzone.")), "Pro tips")));
    }

    private static T Dock<T>(T e, System.Windows.Controls.Dock d) where T : UIElement { DockPanel.SetDock(e, d); return e; }

    private static Brush HeroBrush()
    {
        var g = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(1, 1) };
        g.GradientStops.Add(new GradientStop(Color.FromRgb(0x1D, 0x1A, 0x33), 0));
        g.GradientStops.Add(new GradientStop(Color.FromRgb(0x16, 0x17, 0x1F), 0.7));
        g.Freeze(); return g;
    }

    /// <summary>Spartan Sticky: the profile made for this player, plus "Tune to my matches".</summary>
    private UIElement StickyCard()
    {
        var outp = new StackPanel();
        var inGame = new StackPanel();
        foreach (var (k, v) in Sticky.InGame) inGame.Children.Add(Ui.Note($"• {k}: {v}"));
        return Ui.Card(Ui.Stack(
            Ui.Note("Built for how you play: aim LB, fire RB, close-to-mid fights, and overshooting up close. Tiny deadzone and zero delay keep " +
                    "rotational aim assist switched on; while aiming, the middle of the stick is tamed so the crosshair stays in the assist " +
                    "bubble instead of flying past, while full push stays 100% for strafing targets. No automatic aim, nothing that can get you banned."),
            Ui.Row(
                Ui.Btn("🎯  Use Spartan Sticky", () => ApplyPreset(Sticky.FromHistory(ReportStore.Load()).Profile,
                    "Spartan Sticky is live (tuned to your matches) and switches on for Call of Duty. Match the in-game settings below."), primary: true),
                Ui.Btn("🎯  Use Spartan Sticky 2 (gyro)", () => ApplyPreset(Sticky.FromHistory(ReportStore.Load(), Sticky.Preset2()).Profile,
                    "Spartan Sticky 2 is live: Sticky + gyro while aiming (LB). Lay the controller flat for 3 s so the gyro calibrates."), primary: true),
                Ui.Btn("🎯  Use Spartan Sticky 4 (gyro, max aim assist)", () => ApplyPreset(Sticky.FromHistory(ReportStore.Load(), Sticky.Preset4()).Profile,
                    "Spartan Sticky 4 is live: thumb-led tracking + capped fine gyro while aiming (LB). In game: Target + ADS Aim Assist ON, Motion Sensor OFF. Lay the controller flat for 3 s."), primary: true),
                Ui.Btn("Tune to my matches", () =>
                {
                    var r = Sticky.FromHistory(ReportStore.Load(), Sticky.IsSticky(P.Name) ? Sticky.BaseFor(P.Name) : null);
                    outp.Children.Clear();
                    outp.Children.Add(new TextBlock { Text = r.Matches == 0 ? "No matches yet" : $"What {r.Matches} recent matches say about you", Foreground = Ui.Text, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 8, 0, 4) });
                    foreach (var t in r.Traits)
                    {
                        outp.Children.Add(new TextBlock { Text = "• " + t.Title, Foreground = Ui.Text, TextWrapping = TextWrapping.Wrap });
                        outp.Children.Add(Ui.Note(t.Detail));
                    }
                    var a = r.Profile.AimSlowdown;
                    outp.Children.Add(Ui.Note($"Result: right deadzone {r.Profile.RightStick.InnerDeadzone:0.000} · aiming speed {a.Scale:0.00} · ADS curve {string.Join(" ", a.AdsCurve.Select(x => x.ToString("0.00")))}"));
                    outp.Children.Add(Ui.Btn("Apply this to Spartan Sticky", () => ApplyPreset(r.Profile, "Spartan Sticky updated from your matches."), primary: true));
                })),
            outp,
            new TextBlock { Text = "In-game settings for Sticky", Foreground = Ui.Text, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 8, 0, 2) },
            inGame), "Spartan Sticky — made for you");
    }

    private void ApplyCompetitive() => ApplyPreset(AimAssist.CompetitivePreset(), "Competitive setup is live and switches on for cod.exe. Now match the in-game settings below.");

    /// <summary>Installs (or refreshes) a preset, keeping the user's buttons and calibration, and makes it the CoD profile.</summary>
    private void ApplyPreset(Profile freshPreset, string message)
    {
        if (!_win.ConfirmLeaveEdits()) return;
        var store = _rt.Store;
        bool bumpers = _rt.Settings.AimOnBumpers;
        var p = store.Profiles.FirstOrDefault(x => x.Name == freshPreset.Name);
        if (p == null) { p = freshPreset; store.Profiles.Add(p); }
        else
        {
            // Refresh the tuning but keep the user's own button layout and calibration.
            var fresh = freshPreset;
            fresh.Map = p.Map; fresh.Layers = p.Layers; fresh.Macros = p.Macros; fresh.Games = p.Games;
            fresh.Gyro.Bias = p.Gyro.Bias;
            fresh.LeftStick.CenterOffset = p.LeftStick.CenterOffset; fresh.LeftStick.RangeScale = p.LeftStick.RangeScale;
            fresh.RightStick.CenterOffset = p.RightStick.CenterOffset; fresh.RightStick.RangeScale = p.RightStick.RangeScale;
            if (Sticky.IsSticky(fresh.Name)) Sticky.AddTuneSwitch(fresh);   // double-tap Home = next tune
            p = store.Replace(p, fresh);
        }
        // Warzone / MW (Battle.net: cod.exe) and Black Ops 6 (Steam: cod24-cod.exe) all switch to this profile.
        string[] codExes = { "cod.exe", "cod24-cod.exe" };
        bool IsCod(string g) => codExes.Any(c => g.Equals(c, StringComparison.OrdinalIgnoreCase));
        foreach (var other in store.Profiles.Where(x => x != p && x.Games.Any(IsCod)))
        { other.Games.RemoveAll(IsCod); store.Save(other); }
        foreach (var c in codExes) if (!p.Games.Contains(c, StringComparer.OrdinalIgnoreCase)) p.Games.Add(c);
        p.SetAimOnBumpers(bumpers);
        store.Save(p);
        _rt.SelectProfile(p);
        _win.BeginEdit(p);
        _win.Rebuild();
        _win.Notify(message);
    }

    // ---------- Sticky extras: auto-learn, weapon tunes, thumb-rest alert, zero-deadzone test ----------
    private Hilt.Core.Features.ZeroDeadzoneTest? _zdz; private TextBlock? _zdzStatus; private StackPanel? _zdzResult;

    private UIElement StickyExtrasCard()
    {
        _zdzStatus = Ui.Note("Finds the smallest deadzone your right stick can take without drifting, so every tiny movement reaches the game.");
        _zdzResult = new StackPanel();
        var weapon = Ui.Note(WeaponText());
        bool hasWeaponTunes = P.Weapons.Any(w => w.AdsCurve != null);
        return Ui.Card(Ui.Stack(
            Ui.Check("Learn after every match", () => _rt.Settings.StickyAutoLearn, v => { _rt.Settings.StickyAutoLearn = v; _win.MarkSettingsChanged(); },
                "After each real match (3+ min) with Spartan Sticky, Spartan moves it one small step toward what your history says: deadzone ±0.004, aiming speed ±0.02, ADS curve ±0.03 at most. Never a big jump.", app: true),
            Ui.Row(Ui.Btn("Undo last learning step", () => { if (_rt.CanUndoStickyLearn) { _rt.UndoStickyLearn(); _win.Rebuild(); } else _win.Notify("Nothing to undo yet."); })),
            new TextBlock { Text = "Weapon tunes", Foreground = Ui.Text, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 10, 0, 2) },
            Ui.Note(hasWeaponTunes
                ? "Four aiming curves: SMG / close (tames overshoot hardest), AR / mid (your base), Long range for ARs/LMGs at 40 m+ (finer, with steady fire), Sniper / long (finest small movements). Switch in game from the quick menu (Home button → Weapon) or with weapon-swap follow. Hip-fire is never changed."
                : "This profile has no Sticky weapon tunes. Use Spartan Sticky to get SMG / AR / Sniper versions."),
            weapon,
            hasWeaponTunes ? (UIElement)Ui.Row(
                Ui.Btn("◀ Previous", () => { _rt.Post(() => _rt.Engine.StepWeapon(-1)); System.Threading.Tasks.Task.Delay(120).ContinueWith(_ => weapon.Dispatcher.Invoke(() => weapon.Text = WeaponText())); }),
                Ui.Btn("Next ▶", () => { _rt.Post(() => _rt.Engine.StepWeapon(1)); System.Threading.Tasks.Task.Delay(120).ContinueWith(_ => weapon.Dispatcher.Invoke(() => weapon.Text = WeaponText())); })) : new StackPanel(),
            Ui.Check("Double-tap Home = next weapon tune", () => P.Map.TryGetValue(Btn.Guide, out var g) && g.DoubleTap?.Kind == ActionKind.WeaponNext,
                v => { if (v) Sticky.AddTuneSwitch(P); else if (P.Map.TryGetValue(Btn.Guide, out var g)) g.DoubleTap = null; Ui.Changed?.Invoke(); },
                "Fastest way to switch in a match: double-tap the Home button. Single tap is still Home, hold is still the quick menu. Input to the game never pauses."),
            Ui.Check("Buzz to confirm the tune (1 = SMG, 2 = AR, 3 = Long range, 4 = Sniper)", () => _rt.Settings.TuneBuzz, v => { _rt.Settings.TuneBuzz = v; _win.MarkSettingsChanged(); },
                "Short buzzes tell you which tune is active without looking at the screen.", app: true),
            Ui.Check("Switch the tune when I swap weapons (tap Y)", () => P.WeaponSwap.Enabled, v => { P.WeaponSwap.Enabled = v; P.WeaponSwap.Button = Btn.Y; Ui.Changed?.Invoke(); },
                "Tap Y to swap guns in game and Spartan swaps the tune with it. Holding Y doesn't count (that's a different action in CoD). If it ever gets out of step, double-tap Home once."),
            hasWeaponTunes ? (UIElement)Ui.Row(
                Ui.Labeled("Primary gun", Ui.Combo(P.Weapons.Select(w => w.Name).ToList(), Math.Clamp(P.WeaponSwap.Primary, 0, P.Weapons.Count - 1), i => { P.WeaponSwap.Primary = i; Ui.Changed?.Invoke(); })),
                Ui.Labeled("Secondary gun", Ui.Combo(P.Weapons.Select(w => w.Name).ToList(), Math.Clamp(P.WeaponSwap.Secondary, 0, P.Weapons.Count - 1), i => { P.WeaponSwap.Secondary = i; Ui.Changed?.Invoke(); }))) : new StackPanel(),
            SteadyFireSliders(),
            new TextBlock { Text = "Movement tune", Foreground = Ui.Text, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 10, 0, 2) },
            Ui.Check("Snappier strafes and slide cancels (left stick)", () => Sticky.HasMovementTune(P.LeftStick),
                v => { if (v) Sticky.MovementTune(P.LeftStick); else { P.LeftStick.Curve = CurveKind.Linear; P.LeftStick.Gate = Gate.Circle; P.LeftStick.OuterDeadzone = 0.03f; } Ui.Changed?.Invoke(); },
                "Movement starts faster from small pushes, full speed arrives a little before the edge, diagonals are full speed, and stick bounce on release can't flick you the other way. Set the in-game left stick min to 0."),
            new TextBlock { Text = "In-game HUD", Foreground = Ui.Text, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 10, 0, 2) },
            Ui.Check("Show the Sticky HUD over the game", () => _rt.Settings.StickyHud, v => { _rt.Settings.StickyHud = v; _win.MarkSettingsChanged(); },
                "A small corner box: active weapon tune, and a live bar of how much your thumb is moving while you aim (green = aim assist engaged). Needs the game in Borderless / Windowed mode, not exclusive Fullscreen.", app: true),
            Ui.Labeled("HUD corner", Ui.Combo(new System.Collections.Generic.List<string> { "Top left", "Top right", "Bottom left", "Bottom right" }, _rt.Settings.StickyHudCorner, i => { _rt.Settings.StickyHudCorner = i; _win.MarkSettingsChanged(); })),
            new TextBlock { Text = "Thumb-rest alert", Foreground = Ui.Text, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 10, 0, 2) },
            Ui.Check("Nudge me when my thumb stops while aiming", () => P.ThumbRest.Enabled, v => { P.ThumbRest.Enabled = v; Ui.Changed?.Invoke(); },
                "A tiny rumble (once per aim) when your right thumb has rested for a second while you aim. Rotational aim assist needs your thumb moving — this trains the habit. It only buzzes your controller; it never moves your aim."),
            Ui.Slider("Rest time before the nudge (s)", () => P.ThumbRest.Seconds, v => { P.ThumbRest.Seconds = (float)v; Ui.Changed?.Invoke(); }, 0.5, 2.5, 0.1, "0.0"),
            Ui.Slider("Nudge strength", () => P.ThumbRest.Strength, v => { P.ThumbRest.Strength = (float)v; Ui.Changed?.Invoke(); }, 0.1, 0.6, 0.05, "0.00"),
            new TextBlock { Text = "Zero-deadzone test", Foreground = Ui.Text, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 10, 0, 2) },
            _zdzStatus,
            Ui.Row(Ui.Btn("▶  Start test", () => { _zdz = new Hilt.Core.Features.ZeroDeadzoneTest(); _zdzResult!.Children.Clear(); }, primary: true),
                   Ui.Btn("Cancel", () => { _zdz = null; _zdzStatus!.Text = "Cancelled."; })),
            _zdzResult), "Make Sticky even stronger");
    }

    /// <summary>One "steady fire" slider per weapon tune (finer up/down while aiming + firing). 1.00 = off.</summary>
    private UIElement SteadyFireSliders()
    {
        var tunes = P.Weapons.Where(w => w.FireVerticalScale != null).ToList();
        var box = new StackPanel();
        if (tunes.Count == 0) return box;
        box.Children.Add(new TextBlock { Text = "Recoil control — steady fire", Foreground = Ui.Text, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 10, 0, 2) });
        box.Children.Add(Ui.Note("While you aim AND fire, your up/down stick gets finer by this much, so YOUR pull-down against the kick is smoother and easier to hold on target. Lower = finer. 1.00 = off. It only scales your thumb's input — it never pulls down for you. The Recoil coach on the Trainer page can set these from a drill."));
        foreach (var w in tunes)
        {
            var wt = w;
            box.Children.Add(Ui.Slider($"{wt.Name}", () => wt.FireVerticalScale ?? 1f, v => { wt.FireVerticalScale = (float)v; Ui.Changed?.Invoke(); }, 0.7, 1.0, 0.01, "0.00"));
        }
        return box;
    }

    private string WeaponText()
    {
        var w = _rt.Engine.ActiveWeapon;
        return w == null ? "Weapon: —" : w.AdsCurve != null ? $"Active now: {w.Name} (aiming speed {w.AdsScale ?? P.AimSlowdown.Scale:0.00})" : $"Active now: {w.Name}";
    }

    private void TickZeroDeadzone(Snapshot s)
    {
        if (_zdz == null || _zdzStatus == null || _zdzResult == null) return;
        _zdz.Feed(s.Raw.RightStick, Environment.TickCount64 / 1000.0);
        switch (_zdz.Phase)
        {
            case Hilt.Core.Features.ZeroDeadzoneTest.Step.Rest:
                _zdzStatus.Text = $"Step 1 of 2 — put the controller down, don't touch the right stick…  {_zdz.Progress * 100:0}%"; break;
            case Hilt.Core.Features.ZeroDeadzoneTest.Step.Flicks:
                _zdzStatus.Text = $"Step 2 of 2 — flick the RIGHT stick hard in any direction and let it snap back. {_zdz.Flicks} of {Hilt.Core.Features.ZeroDeadzoneTest.FlicksNeeded}"; break;
            default:
                var r = _zdz.Result(); _zdz = null;
                _zdzStatus.Text = "✔ Done. " + r.Verdict;
                _zdzResult.Children.Add(Ui.Note($"Noise at rest {r.RestNoise:0.000} · worst return-to-centre {r.SettleError:0.000} → safe deadzone {r.Deadzone:0.000} (now {P.RightStick.InnerDeadzone:0.000})"));
                _zdzResult.Children.Add(Ui.Btn($"Use deadzone {r.Deadzone:0.000} on \"{P.Name}\"", () => { P.RightStick.InnerDeadzone = r.Deadzone; Ui.Changed?.Invoke(); _win.Notify("Deadzone set — press Apply if Apply instantly is off"); }, primary: true));
                break;
        }
    }

    public void TickAim(Snapshot s)
    {
        TickZeroDeadzone(s);
        if (_trackLight == null || _aimLight == null || _trackPct == null || _trackSmall == null) return;
        var t = _rt.Tracking;
        _trackLight.On = t.TrackingNow; _trackLight.InvalidateVisual();
        _aimLight.On = t.AimingNow; _aimLight.InvalidateVisual();
        var pct = t.TrackingWhileAimingPercent;
        bool none = double.IsNaN(pct);
        _trackPct.Text = none ? "Waiting for aim input" : $"{pct:0}%";
        _trackPct.FontSize = none ? 17 : 34; _trackPct.Foreground = none ? Ui.Faint : Ui.Text;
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
        var pen = new Pen(Ui.Saber, 12) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
        if (frac >= 0.999) dc.DrawEllipse(null, pen, c, r, r);
        else if (frac > 0)
        {
            double a0 = -Math.PI / 2, a1 = a0 + frac * 2 * Math.PI;
            var g = new StreamGeometry();
            using (var ctx = g.Open())
            {
                ctx.BeginFigure(new Point(c.X + r * Math.Cos(a0), c.Y + r * Math.Sin(a0)), false, false);
                ctx.ArcTo(new Point(c.X + r * Math.Cos(a1), c.Y + r * Math.Sin(a1)), new Size(r, r), 0, frac > 0.5, SweepDirection.Clockwise, true, false);
            }
            g.Freeze();
            dc.DrawGeometry(null, pen, g);
        }
        var big = new FormattedText(Value.ToString(), CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, new Typeface(new FontFamily("Segoe UI Variable Display, Segoe UI"), FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal), 40, Ui.Text, 1.25);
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
