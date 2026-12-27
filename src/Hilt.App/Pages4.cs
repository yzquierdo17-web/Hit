using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Hilt.Core.Features;
using Hilt.Core.Model;
using Hilt.Platform;

namespace Hilt.App;

/// <summary>v1.4: aim trainer, match reports, audio, sniper mode, updates, backups, hotkeys, stream overlay.</summary>
public sealed partial class Pages
{
    // ===================================================================== AIM TRAINER
    private TrainerView? _trainer; private TextBlock? _trainerStatus;

    public UIElement TrainerPage()
    {
        _trainer = new TrainerView { Speed = _rt.Settings.TrainerSpeed };
        _trainerStatus = Ui.Label("Pick a drill. Your current profile's right-stick settings are used, so you can compare profiles.");
        var history = Ui.Note(string.Join("\n", _trainerHistory.TakeLast(8).Reverse()));
        _trainer.Finished += r =>
        {
            _trainerHistory.Add($"{DateTime.Now:HH:mm}  {r}  ·  {P.Name}");
            history.Text = string.Join("\n", _trainerHistory.TakeLast(8).Reverse());
        };
        return Scroll(Ui.Stack(
            Ui.H1("Aim trainer"),
            Ui.Note("Track the target with your right stick. Tracking scores how long you stay on it; Flicks counts how fast you snap to new targets. " +
                    "Runs 30 seconds. It uses the same processing as in game, so try a profile change here first."),
            Ui.Row(
                Ui.Btn("▶  Tracking drill", () => _trainer.Start(TrainerView.Mode.Tracking), primary: true),
                Ui.Btn("▶  Flick drill", () => _trainer.Start(TrainerView.Mode.Flick)),
                Ui.Btn("▶  Strafe drill", () => _trainer.Start(TrainerView.Mode.Strafe)),
                Ui.Btn("▶  Recoil drill", () => { _trainer.Recoil.Pattern = Hilt.Core.Features.RecoilPattern.All[_recoilPick]; _trainer.Start(TrainerView.Mode.Recoil); }),
                Ui.Btn("■  Stop", () => _trainer.Stop())),
            Ui.Slider("Crosshair speed (px/s)", () => _trainer.Speed, v => { _trainer.Speed = v; _rt.Settings.TrainerSpeed = v; _win.MarkSettingsChanged(); }, 300, 2500, 10, "0",
                "How fast the crosshair moves at full stick. Match it roughly to how fast your in-game camera turns.", app: true),
            Ui.Labeled("Recoil pattern", Ui.Combo(Hilt.Core.Features.RecoilPattern.All.Select(x => x.Name).ToList(), _recoilPick, i => _recoilPick = i)),
            Ui.Note("Recoil drill: practise the pull-down yourself. Hold aim (LB) and fire (RB) and keep the crosshair on the target with your right stick — holding LB uses your real weapon tune and steady fire, exactly like in game. Spartan never moves your aim — this builds the muscle memory."),
            RecoilCoachCard(),
            _trainerStatus,
            _trainer,
            AnalysisCard(),
            Ui.Card(history, "Recent results")));
    }
    private static readonly List<string> _trainerHistory = new();
    private static int _recoilPick;

    /// <summary>"Your aim": steadiness, overshoot, flick speed and tracking lag from the drills, with one-click fixes.</summary>
    private UIElement AnalysisCard()
    {
        var body = new StackPanel();
        void Fill()
        {
            body.Children.Clear();
            var a = _trainer!.Analyzer;
            string F(double v, string fmt, string unit) => double.IsNaN(v) ? "–" : v.ToString(fmt) + unit;
            body.Children.Add(Ui.Row(
                Stat("Steadiness (shake)", F(a.Shake, "0.0", ""), "lower is steadier"),
                Stat("Overshoot", F(a.Overshoot, "0", " px"), "flick drill"),
                Stat("Time to target", F(a.Acquire, "0.00", " s"), "flick drill"),
                Stat("Trailing", F(a.Trail, "0", " px"), "tracking drill")));
            var sug = a.Suggest(P);
            if (double.IsNaN(a.Shake) && double.IsNaN(a.Overshoot))
                body.Children.Add(Ui.Note("Run a tracking drill and a flick drill — the analysis fills in from your real movements."));
            else if (sug.Count == 0)
                body.Children.Add(Ui.Label("✔ Nothing to fix — your curve and speed suit how you aim."));
            foreach (var sgs in sug)
            {
                var sg = sgs;
                body.Children.Add(new Border
                {
                    Background = Ui.Panel2, BorderBrush = Ui.Line, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(6), Padding = new Thickness(12, 8, 12, 8), Margin = new Thickness(0, 6, 0, 0),
                    Child = Ui.Stack(new TextBlock { Text = sg.Finding, Foreground = Ui.Text, FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap },
                                     new TextBlock { Text = "→ " + sg.Change, Foreground = Ui.Dim, TextWrapping = TextWrapping.Wrap },
                                     Ui.Btn("Apply this", () => { sg.Apply(P); Ui.Changed?.Invoke(); _win.Notify("Applied to your edit — press Apply to keep, then re-run a drill to compare"); Fill(); })),
                });
            }
        }
        Fill();
        _trainer!.Finished += _ => Fill();
        return Ui.Card(Ui.Stack(body, Ui.Row(Ui.Btn("Reset analysis", () => { _trainer!.Analyzer.Reset(); Fill(); }))), "Your aim");
    }

    private static UIElement Stat(string label, string value, string sub) => new Border
    {
        Background = Ui.Panel2, BorderBrush = Ui.Line, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(6), Padding = new Thickness(14, 8, 14, 10), Margin = new Thickness(0, 0, 10, 0), MinWidth = 140,
        Child = Ui.Stack(new TextBlock { Text = label, Foreground = Ui.Faint, FontSize = 11 }, new TextBlock { Text = value, Foreground = Ui.Text, FontSize = 20, FontWeight = FontWeights.SemiBold },
                         new TextBlock { Text = sub, Foreground = Ui.Faint, FontSize = 10.5 }),
    };

    private UIElement RecoilCoachCard()
    {
        var outp = new StackPanel();
        return Ui.Stack(
            Ui.Row(Ui.Btn("🎯  Recoil coach: check my last drill", () =>
            {
                outp.Children.Clear();
                var e = _rt.Engine; var w = e.Profile.Weapons.Count > 0 ? e.ActiveWeapon : null;
                var tune = w == null ? null : P.Weapons.FirstOrDefault(x => x.Name == w.Name);
                var adv = Hilt.Core.Features.RecoilCoach.Suggest(_trainer.Recoil, tune?.FireVerticalScale ?? 1f);
                outp.Children.Add(new TextBlock { Text = adv.Verdict, Foreground = Ui.Text, FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 6, 0, 2) });
                outp.Children.Add(Ui.Note(adv.Detail));
                if (tune == null) { outp.Children.Add(Ui.Note("Use Spartan Sticky (Aim page) to get weapon tunes with steady fire.")); return; }
                if (Math.Abs(adv.SteadyFire - (tune.FireVerticalScale ?? 1f)) >= 0.005f)
                    outp.Children.Add(Ui.Btn($"Set steady fire {adv.SteadyFire:0.00} on \"{tune.Name}\"", () =>
                    {
                        tune.FireVerticalScale = adv.SteadyFire; Ui.Changed?.Invoke();
                        _win.Notify($"Steady fire {adv.SteadyFire:0.00} on {tune.Name}. Run the drill again to check.");
                    }, primary: true));
            })),
            outp);
    }

    public void TickTrainer(Snapshot s)
    {
        if (_trainer == null) return;
        _trainer.Step(s.Output.RightStick, P.IsFiring(s.Raw), P.IsAiming(s.Raw));
        if (_trainerStatus != null && _trainer.Running) _trainerStatus.Text = _trainer.LiveText;
    }

    // ===================================================================== MATCH REPORTS
    private TextBlock? _sessionLive;
    private Hilt.Core.Features.Trends.Metric _metric = Hilt.Core.Features.Trends.Metric.Tracking;

    /// <summary>Am I getting better? Week-on-week headline, trend chart and per-profile averages for one metric.</summary>
    private UIElement ProgressCard(List<MatchReport> reports)
    {
        var body = new StackPanel();
        void Fill()
        {
            body.Children.Clear();
            var m = _metric; string u = Hilt.Core.Features.Trends.Unit(m), f = u == "s" ? "0.00" : "0";
            var w = Hilt.Core.Features.Trends.WeekOnWeek(reports, m, DateTime.Now);
            var head = new TextBlock { Text = Hilt.Core.Features.Trends.Headline(reports, m, DateTime.Now), Foreground = Ui.Text, FontSize = 14, FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 4, 0, 10) };
            body.Children.Add(head);
            var tiles = new WrapPanel { Margin = new Thickness(0, 0, 0, 10) };
            UIElement Tile(string label, string value, Brush? color = null) => new Border
            {
                Background = Ui.Panel2, BorderBrush = Ui.Line, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(6), Padding = new Thickness(14, 8, 14, 10), Margin = new Thickness(0, 0, 10, 0), MinWidth = 130,
                Child = Ui.Stack(new TextBlock { Text = label, Foreground = Ui.Faint, FontSize = 11 }, new TextBlock { Text = value, Foreground = color ?? Ui.Text, FontSize = 20, FontWeight = FontWeights.SemiBold }),
            };
            tiles.Children.Add(Tile("Last 7 days", w.ThisWeek is double t ? t.ToString(f) + u : "–"));
            tiles.Children.Add(Tile("Previous 7 days", w.LastWeek is double l ? l.ToString(f) + u : "–"));
            if (w.Change is double c)
            {
                int better = Hilt.Core.Features.Trends.Better(m);
                Brush col = better == 0 || Math.Abs(c) < 1 ? Ui.Text : (c > 0) == (better > 0) ? Ui.Good : Ui.Bad;
                tiles.Children.Add(Tile("Change", (c >= 0 ? "▲ " : "▼ ") + Math.Abs(c).ToString(f) + u, col));
            }
            tiles.Children.Add(Tile("Sessions", reports.Count.ToString()));
            body.Children.Add(tiles);
            var last = reports.TakeLast(40).ToList();
            body.Children.Add(new TrendChart { Values = last.Select(r => Hilt.Core.Features.Trends.Value(r, m)).ToList(), Dates = last.Select(r => r.Started).ToList(), Unit = u });
            body.Children.Add(Ui.Note("Dots are sessions; the teal line is your 5-session average, so one bad match doesn't hide the trend."));
            var by = Hilt.Core.Features.Trends.ByProfile(reports, m);
            if (by.Count > 0)
            {
                var g = new Grid { Margin = new Thickness(0, 6, 0, 0) };
                foreach (var cw in new[] { 2.2, 1, 1, 1, 1 }) g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(cw, GridUnitType.Star) });
                void Row(int r, string[] cells, bool header)
                {
                    g.RowDefinitions.Add(new RowDefinition());
                    for (int i = 0; i < cells.Length; i++)
                    {
                        var tb = new TextBlock { Text = cells[i], Foreground = header ? Ui.Faint : Ui.Text, FontSize = header ? 11 : 13, FontWeight = header ? FontWeights.SemiBold : FontWeights.Normal, Margin = new Thickness(0, 4, 8, 4), TextTrimming = TextTrimming.CharacterEllipsis };
                        Grid.SetRow(tb, r); Grid.SetColumn(tb, i); g.Children.Add(tb);
                    }
                }
                Row(0, new[] { "PROFILE", "SESSIONS", "HOURS", "AVERAGE", "BEST" }, true);
                int ri = 1;
                foreach (var p in by.Take(8)) Row(ri++, new[] { p.Profile, p.Sessions.ToString(), (p.Minutes / 60).ToString("0.0"), p.Average.ToString(f) + u, p.Best.ToString(f) + u }, false);
                body.Children.Add(Ui.Eyebrow("By profile"));
                body.Children.Add(g);
                body.Children.Add(Ui.Note("Compare profiles once each has 3+ sessions — that's when the averages mean something."));
            }
        }
        Fill();
        var pick = Ui.Enum("Show", () => _metric, v => { _metric = v; Fill(); }, name: Hilt.Core.Features.Trends.Name, app: true);
        return Ui.Card(Ui.Stack(pick, body), "Progress");
    }

    /// <summary>Last match compared with your best matches, including the settings that differed.</summary>
    private UIElement CoachCard(List<MatchReport> reports)
    {
        if (reports.Count == 0) return new Border();
        var last = reports[^1];
        var lines = Hilt.Core.Features.SessionCoach.Compare(last, reports);
        var st = new StackPanel();
        st.Children.Add(new TextBlock { Text = $"{last.Started:ddd MMM d, h:mm tt}  ·  {last.Profile}  ·  {last.Minutes:0} min", Foreground = Ui.Faint, FontSize = 11, Margin = new Thickness(0, 0, 0, 6) });
        for (int i = 0; i < lines.Count; i++)
            st.Children.Add(new TextBlock { Text = (i == 0 ? "" : "•  ") + lines[i], Foreground = i == 0 ? Ui.Text : Ui.Dim, FontSize = i == 0 ? 15 : 13, FontWeight = i == 0 ? FontWeights.SemiBold : FontWeights.Normal, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 2, 0, 2) });
        return Ui.Card(st, "Last match vs your best");
    }

    public UIElement ReportsPage()
    {
        var reports = ReportStore.Load();
        _sessionLive = Ui.Label("");
        var list = new StackPanel();
        foreach (var r in reports.AsEnumerable().Reverse().Take(30))
            list.Children.Add(new Border
            {
                Background = Ui.Panel2, CornerRadius = new CornerRadius(10), Padding = new Thickness(12, 8, 12, 8), Margin = new Thickness(0, 0, 0, 6),
                Child = Ui.Stack(
                    new TextBlock { Text = $"{r.Started:ddd MMM d, h:mm tt}  ·  {r.Game}  ·  {r.Profile}", Foreground = Ui.Dim, FontSize = 11 },
                    new TextBlock { Text = r.Summary, Foreground = Ui.Text, FontWeight = FontWeights.SemiBold },
                    new TextBlock { Text = $"avg ADS {r.AvgAdsSeconds:0.00}s · right-stick activity while aiming {r.RightStickActivity * 100:0}% · finest movement {r.SmallestMovement * 100:0.0}%", Foreground = Ui.Dim, FontSize = 11 }),
            });
        if (reports.Count == 0) list.Children.Add(Ui.Note("No reports yet. Play a match with a game that has a Spartan profile (CoD is set up already) and a report appears when you stop playing."));
        var tips = ReportStore.Coach(reports);
        return Scroll(Ui.Stack(
            Ui.H1("Match reports"),
            Ui.Card(Ui.Stack(_sessionLive,
                Ui.Row(Ui.Btn("End session now", () => { _rt.EndSessionNow(); _win.Notify("Session ended — report saved if it was over a minute"); }),
                       Ui.Check("Record match reports", () => _rt.Settings.MatchReports, v => { _rt.Settings.MatchReports = v; _win.MarkSettingsChanged(); }, app: true))), "Now"),
            CoachCard(reports),
            AiMatchCard(reports),
            ProgressCard(reports),
            Ui.Card(Ui.Stack(tips.Count == 0 ? new UIElement[] { Ui.Note("Play a few sessions for coaching tips.") } : tips.Select(t => (UIElement)Ui.Label("•  " + t)).ToArray()), "Coach"),
            Ui.Card(list, "History"),
            Ui.Btn("Open reports file", () => { if (File.Exists(ReportStore.FilePath)) Process.Start("explorer.exe", $"/select,\"{ReportStore.FilePath}\""); })));
    }

    public void TickReports(Snapshot s)
    {
        if (_sessionLive == null) return;
        double pct = _rt.Tracking.TrackingWhileAimingPercent;
        string trk = double.IsNaN(pct) ? "—" : pct.ToString("0") + "%";
        _sessionLive.Text = _rt.Sessions.Active
            ? $"● Recording session — {s.Foreground} · tracking while aiming {trk}"
            : "Not in a game with a Spartan profile. A session starts automatically when one is in front.";
    }

    // ===================================================================== AUDIO (Equalizer APO)
    public UIElement AudioPage()
    {
        var st = _rt.Settings;
        var presets = AudioPresets.All();
        int sel = Math.Max(0, presets.FindIndex(p => p.Name == st.AudioPreset));
        var preview = Ui.Note(""); preview.FontFamily = new FontFamily("Consolas");
        var status = Ui.Label("");
        EqPreset Current() { var p = presets[Math.Clamp(sel, 0, presets.Count - 1)]; p.FootstepBoost = st.AudioFootstepBoost; p.BassCut = st.AudioBassCut; return p; }
        void Refresh() { var p = Current(); preview.Text = p.Description + "\n\n" + p.ToApoConfig(); }
        void ApplyNow()
        {
            var (ok, needs, msg) = EqualizerApo.Apply(Current());
            if (needs && MessageBox.Show(msg + "\n\nAllow it now? Windows will ask for admin permission once.", "Spartan Controller Pro", MessageBoxButton.YesNo) == MessageBoxResult.Yes && EqualizerApo.GrantAccess())
                (ok, _, msg) = EqualizerApo.Apply(Current());
            status.Text = (ok ? "✔ " : "✖ ") + msg; status.Foreground = ok ? Ui.Good : Ui.Warn;
            if (ok) { st.AudioEnabled = true; _win.MarkSettingsChanged(); }
        }
        Refresh();
        bool installed = EqualizerApo.Installed;
        return Scroll(Ui.Stack(
            Ui.H1("Audio"),
            Ui.Note("Footstep-focused EQ for your headphones/IEMs, applied system-wide through Equalizer APO (free). " +
                    "Each Spartan profile can switch its own audio preset — CoD and Delta Force get footsteps, everything else stays normal."),
            Ui.Card(Ui.Stack(
                Ui.Label(installed ? "✔ Equalizer APO found" : "✖ Equalizer APO not installed"),
                installed ? Ui.Note("In Equalizer APO's Configurator, make sure your headphones/IEM output is ticked.") : Ui.Note("Install it, tick your headphones in its Configurator, reboot, then come back."),
                Ui.Btn("Get Equalizer APO", () => OpenUrl("https://sourceforge.net/projects/equalizerapo/"))), "Setup"),
            Wrap(
                Ui.Card(Ui.Stack(
                    Ui.Labeled("Preset", Ui.Combo(presets.Select(p => p.Name).ToList(), sel, i => { sel = i; st.AudioPreset = presets[i].Name; _win.MarkSettingsChanged(); Refresh(); }, 260)),
                    Ui.Slider("Extra footstep boost (dB)", () => (float)st.AudioFootstepBoost, v => { st.AudioFootstepBoost = v; _win.MarkSettingsChanged(); Refresh(); }, -3, 6, 0.5, "0.0", null, app: true),
                    Ui.Slider("Extra bass cut (dB)", () => (float)st.AudioBassCut, v => { st.AudioBassCut = v; _win.MarkSettingsChanged(); Refresh(); }, 0, 9, 0.5, "0.0", "Less explosion and vehicle rumble.", app: true),
                    Ui.Row(Ui.Btn("Apply audio", ApplyNow, primary: true),
                           Ui.Btn("Use this preset with the profile I'm editing", () => { P.AudioPreset = presets[sel].Name; Ui.Changed?.Invoke(); _win.Notify($"\"{P.Name}\" will switch audio to {presets[sel].Name} — press Apply"); }),
                           Ui.Btn("Turn EQ off", () => { sel = 0; st.AudioPreset = presets[0].Name; ApplyNow(); Refresh(); })),
                    status), "Preset"),
                Ui.Card(preview, "What gets applied"))));
    }

    // ===================================================================== SNIPER MODE (Sticks page)
    private UIElement SniperCard()
    {
        var pr = P.Precision;
        return Ui.Card(Ui.Stack(
            Ui.Note("A slower right stick with a finer curve for snipers and long range. Toggle it from the quick menu (hold Home), Ctrl+Alt+P, " +
                    "or put \"Sniper mode toggle\" / \"Sniper mode (hold)\" on a button."),
            Ui.Slider("Speed in sniper mode", () => pr.Scale, v => pr.Scale = v, 0.2, 1, 0.01, "0.00"),
            Ui.Slider("Fine-aim curve", () => pr.Exponent, v => pr.Exponent = v, 1, 2.5, 0.05, "0.00", "1 = same curve. Higher = finer control near centre."),
            Ui.Check("Also slow gyro/mouse aim", () => pr.AffectsGyro, v => pr.AffectsGyro = v)), "Sniper / long-range mode");
    }

    // ===================================================================== SETUP EXTRAS
    private UIElement UpdatesCard()
    {
        var st = _rt.Settings;
        var status = Ui.Label($"This version: {Updater.Current.ToString(3)}");
        var bar = new ProgressBar { Maximum = 1, Visibility = Visibility.Collapsed, Margin = new Thickness(0, 6, 0, 6) };
        Versions.Release? found = null;
        var install = Ui.Btn("Install update", async () =>
        {
            if (found == null) return;
            bar.Visibility = Visibility.Visible;
            try
            {
                var (ok, msg) = await Updater.InstallAsync(found, new Progress<double>(v => bar.Value = v));
                status.Text = msg;
                if (ok) { await System.Threading.Tasks.Task.Delay(800); _win.ExitApp(); }
            }
            catch (Exception e) { status.Text = "Update failed: " + e.Message; }
        }, primary: true);
        install.Visibility = Visibility.Collapsed;
        return Ui.Card(Ui.Stack(status, bar,
            Ui.Row(Ui.Btn("Check for updates", async () =>
            {
                status.Text = "Checking…";
                try
                {
                    found = await Updater.CheckAsync(Updater.Current);
                    st.LastUpdateCheckUtc = DateTime.UtcNow; _win.MarkSettingsChanged();
                    status.Text = found == null ? $"You're up to date ({Updater.Current.ToString(3)})." : $"New version {found.Tag} available.";
                    install.Visibility = found == null ? Visibility.Collapsed : Visibility.Visible;
                }
                catch (Exception e) { status.Text = "Couldn't check: " + e.Message; }
            }), install),
            Ui.Check("Check automatically every day", () => st.AutoUpdateCheck, v => { st.AutoUpdateCheck = v; _win.MarkSettingsChanged(); }, app: true)), "Updates");
    }

    private UIElement BackupCard()
    {
        var st = _rt.Settings;
        var status = Ui.Note(st.LastBackupUtc == default ? "No backup yet." : $"Last backup: {st.LastBackupUtc.ToLocalTime():g}");
        var folder = Ui.Input(st.BackupFolder, t => { if (t.Trim().Length > 0) { st.BackupFolder = t.Trim(); _win.MarkSettingsChanged(); } }, 380, app: true);
        var tokenBox = new PasswordBox { Width = 300, Background = Ui.Panel2, Foreground = Ui.Text, BorderBrush = Ui.Line, Padding = new Thickness(6, 4, 6, 4) };
        return Ui.Card(Ui.Stack(
            Ui.Note("Every profile and your settings, zipped. Point the folder at OneDrive and it's in the cloud automatically. Keeps the last 20."),
            Ui.Labeled("Backup folder", folder),
            Ui.Row(
                Ui.Btn("Use my OneDrive", () =>
                {
                    var od = Environment.GetEnvironmentVariable("OneDrive");
                    if (string.IsNullOrEmpty(od)) { _win.Notify("OneDrive isn't set up on this PC"); return; }
                    st.BackupFolder = Path.Combine(od, "Hilt Backups"); folder.Text = st.BackupFolder; _win.MarkSettingsChanged();
                }),
                Ui.Btn("Back up now", () => { status.Text = _win.BackupNow(); }, primary: true),
                Ui.Btn("Restore…", () =>
                {
                    var dlg = new Microsoft.Win32.OpenFileDialog { Filter = "Spartan backup|Hilt-backup-*.zip", InitialDirectory = Directory.Exists(st.BackupFolder) ? st.BackupFolder : null };
                    if (dlg.ShowDialog() != true || !_win.ConfirmLeaveEdits()) return;
                    int n = Backups.Restore(dlg.FileName, _rt.Store.Folder);
                    _rt.Store.Load(); _win.BeginEdit(_rt.Store.Profiles.FirstOrDefault(p => p.Name == _rt.Active.Name) ?? _rt.Store.Profiles[0]); _win.Rebuild();
                    _win.Notify($"Restored {n} profiles");
                })),
            Ui.Check("Back up automatically (daily, and after you Apply changes)", () => st.AutoBackup, v => { st.AutoBackup = v; _win.MarkSettingsChanged(); }, app: true),
            status,
            Ui.H2("GitHub backup (optional)"),
            Ui.Note("Saves all profiles to a secret GitHub Gist. Create a token at github.com → Settings → Developer settings → Personal access tokens with only the \"gist\" permission, then paste it here. " +
                    "Spartan encrypts it for your Windows account; it never leaves this PC except to talk to GitHub."),
            Ui.Labeled("GitHub token", tokenBox),
            Ui.Row(
                Ui.Btn("Save token", () =>
                {
                    if (tokenBox.Password.Trim().Length < 20) { _win.Notify("That doesn't look like a GitHub token"); return; }
                    st.GistTokenProtected = GistBackup.Protect(tokenBox.Password.Trim()); tokenBox.Clear(); _win.MarkSettingsChanged(); _win.Notify("Token saved (encrypted)");
                }),
                Ui.Btn("Back up to GitHub", async () =>
                {
                    if (st.GistTokenProtected == null) { _win.Notify("Save a token first"); return; }
                    try
                    {
                        st.GistId = await GistBackup.UploadAsync(st.GistTokenProtected, st.GistId, Backups.Bundle(_rt.Store.Profiles));
                        _win.MarkSettingsChanged(); _win.Notify("Backed up to GitHub");
                    }
                    catch (Exception e) { _win.Notify("GitHub backup failed: " + e.Message); }
                }),
                Ui.Btn("Open gist", () => { if (st.GistId != null) OpenUrl($"https://gist.github.com/{st.GistId}"); }),
                Ui.Btn("Forget token", () => { st.GistTokenProtected = null; _win.MarkSettingsChanged(); _win.Notify("Token removed"); }))), "Backup");
    }

    private UIElement HotkeysCard() => Ui.Card(Ui.Stack(
        Ui.Check("Keyboard shortcuts (work while a game is in front)", () => _rt.Settings.HotkeysEnabled, v => { _rt.Settings.HotkeysEnabled = v; _win.MarkSettingsChanged(); _win.RegisterHotkeys(); }, app: true),
        Ui.Note("Ctrl+Alt+PageUp / PageDown — next / previous profile\nCtrl+Alt+G — gyro on/off\nCtrl+Alt+P — sniper mode\nCtrl+Alt+T — turbo on/off\n" +
                "Ctrl+Alt+O — send to games on/off\nCtrl+Alt+H — show / hide Spartan\nCtrl+Alt+E — end session (save match report)\nCtrl+Alt+W — next weapon\nCtrl+Alt+M — mini status widget")), "Hotkeys");

    private UIElement OverlayCard()
    {
        var st = _rt.Settings;
        var url = Ui.Label(st.OverlayEnabled ? $"http://127.0.0.1:{st.RemotePort}/overlay" : "Off");
        return Ui.Card(Ui.Stack(
            Ui.Note("Show your controller inputs on stream. In OBS: Sources → + → Browser → paste the address → width 420, height 170. Background is transparent. Only works on this PC."),
            Ui.Check("Enable stream overlay", () => st.OverlayEnabled, v =>
            {
                st.OverlayEnabled = v; st.Save(); _rt.StartRemote();
                url.Text = v ? $"http://127.0.0.1:{st.RemotePort}/overlay" : "Off";
            }, app: true),
            url,
            Ui.Row(Ui.Btn("Copy address", () => Clipboard.SetText($"http://127.0.0.1:{st.RemotePort}/overlay")),
                   Ui.Btn("Preview in browser", () => OpenUrl($"http://127.0.0.1:{st.RemotePort}/overlay")))), "Stream overlay");
    }

    private UIElement DriftCard()
    {
        var st = _rt.Settings;
        var text = Ui.Note("");
        void Fill()
        {
            var d = _rt.Drift;
            text.Text = !d.HasData ? "Learning where your sticks rest… (needs a few minutes with the controller untouched)"
                : $"Left rests at {d.RestLeft}  ·  Right rests at {d.RestRight}\n" +
                  (d.Check(_rt.Active) is { Count: > 0 } w ? string.Join("\n", w) : "✔ No drift creeping toward your deadzones.");
        }
        Fill();
        return Ui.Card(Ui.Stack(
            Ui.Check("Watch for stick drift in the background", () => st.DriftWatch, v => { st.DriftWatch = v; _win.MarkSettingsChanged(); }, app: true),
            text, Ui.Btn("Refresh", Fill)), "Drift watch");
    }
}

/// <summary>Simple aim trainer: a moving or jumping target and a crosshair driven by the processed right stick.</summary>
public sealed class TrainerView : FrameworkElement
{
    public enum Mode { Tracking, Flick, Recoil, Strafe }
    /// <summary>Strafe drill: an ADAD-strafing enemy; only time spent aiming (LB) counts.</summary>
    public Hilt.Core.Features.StrafeDrill Strafe { get; } = new(Environment.TickCount);
    /// <summary>Collects steadiness / overshoot / speed across drills for the "Your aim" analysis.</summary>
    public Hilt.Core.Features.AimAnalyzer Analyzer { get; } = new();
    public Hilt.Core.Features.RecoilDrill Recoil { get; } = new();
    private bool _wasIn; private Point _flickFrom;
    public float Speed { get; set; } = 900;
    public bool Running { get; private set; }
    public string LiveText { get; private set; } = "";
    public event Action<string>? Finished;

    private Mode _mode; private Point _cross, _target; private Vector _tv;
    private DateTime _start, _last; private double _onTime, _distSum; private int _samples, _hits; private double _holdOn;
    private readonly Random _rng = new();
    private readonly List<double> _flickTimes = new(); private DateTime _targetShown;
    private const double TargetR = 26;
    /// <summary>Drill length in seconds (the A/B tuner uses shorter rounds).</summary>
    public double Duration { get; set; } = 30;
    /// <summary>Last finished drill as a number: tracking = % on target, flicks = hits per 10 s.</summary>
    public double Score { get; private set; }
    public event Action<double>? Scored;

    public TrainerView() { Height = 420; MinWidth = 700; Margin = new Thickness(0, 8, 14, 14); }

    public void Start(Mode m)
    {
        _mode = m; Running = true; _start = _last = DateTime.Now; _onTime = _distSum = 0; _samples = _hits = 0; _holdOn = 0; _flickTimes.Clear();
        Recoil.Reset(); _wasIn = false;
        double w = Math.Max(400, ActualWidth), h = Height;
        _cross = new Point(w / 2, h / 2); _target = new Point(w * 0.7, h * 0.4);
        _tv = new Vector(160, 90); _targetShown = DateTime.Now; _flickFrom = _cross;
        if (m == Mode.Recoil) _target = new Point(w / 2, h * 0.45);
        if (m == Mode.Strafe) { Strafe.Duration = Duration; Strafe.Start(w / 2); }
        InvalidateVisual();
    }

    public void Stop() { if (Running) Finish(); }

    public void Step(Vec2 stick, bool firing = false, bool aiming = false)
    {
        if (!Running) { InvalidateVisual(); return; }
        var now = DateTime.Now; double dt = Math.Clamp((now - _last).TotalSeconds, 0, 0.05); _last = now;
        double w = Math.Max(400, ActualWidth), h = Height;
        double secs = (now - _start).TotalSeconds;
        Analyzer.Stick(stick);
        if (_mode == Mode.Strafe)
        {
            Strafe.Step(dt, stick, aiming, Speed);
            _target = new Point(w / 2 + Strafe.X, h * 0.5 + Strafe.Y);
            _cross = new Point(w / 2 + Strafe.CrossX, h * 0.5 + Strafe.CrossY);
            Analyzer.TrackingError((_cross - _target).Length);
            LiveText = aiming ? $"On target {Strafe.OnTargetPercent:0}%  ·  overshoots {Strafe.Overshoots}  ·  {Duration - secs:0}s left"
                              : $"Hold your aim button (LB) and stay on the strafing enemy  ·  {Duration - secs:0}s left";
            if (!Strafe.Running) Finish();
            InvalidateVisual();
            return;
        }
        if (_mode == Mode.Recoil)
        {
            Recoil.Step(dt, firing, stick, Speed);
            _cross = new Point(_target.X + Recoil.X, _target.Y - Recoil.Y);
            LiveText = firing ? $"On target {Recoil.Score:0}% while firing  ·  {Duration - secs:0}s left"
                              : $"Hold your fire button (RB) and pull the right stick DOWN against the kick  ·  {Duration - secs:0}s left";
            if (secs >= Duration) Finish();
            InvalidateVisual();
            return;
        }
        _cross = new Point(Math.Clamp(_cross.X + stick.X * Speed * dt, 0, w), Math.Clamp(_cross.Y - stick.Y * Speed * dt, 0, h));
        double d = (_cross - _target).Length;
        if (_mode == Mode.Tracking)
        {
            // Smooth wandering target with occasional direction changes, like a strafing enemy.
            if (_rng.NextDouble() < dt * 0.9) _tv = new Vector(_rng.Next(-260, 260), _rng.Next(-140, 140));
            _target += _tv * dt;
            if (_target.X < 40 || _target.X > w - 40) { _tv.X = -_tv.X; _target.X = Math.Clamp(_target.X, 40, w - 40); }
            if (_target.Y < 40 || _target.Y > h - 40) { _tv.Y = -_tv.Y; _target.Y = Math.Clamp(_target.Y, 40, h - 40); }
            _samples++; _distSum += d; if (d <= TargetR) _onTime += dt;
            Analyzer.TrackingError(d);
            double elapsed = (now - _start).TotalSeconds;
            double onPct = elapsed > 0 ? _onTime / elapsed * 100 : 0;
            LiveText = $"On target {onPct:0}%  ·  {Duration - elapsed:0}s left";
        }
        else
        {
            double t = Environment.TickCount64 / 1000.0;
            bool inside = d <= TargetR;
            if (inside && !_wasIn) Analyzer.FlickEnter(t, _cross.X, _cross.Y, _target.X, _target.Y, _flickFrom.X, _flickFrom.Y, (now - _targetShown).TotalSeconds);
            _wasIn = inside;
            Analyzer.FlickFollow(t, _cross.X, _cross.Y);
            if (inside) { _holdOn += dt; if (_holdOn >= 0.2) { _hits++; _flickTimes.Add((now - _targetShown).TotalSeconds); NewFlickTarget(w, h); } }
            else _holdOn = 0;
            LiveText = $"Hits {_hits}  ·  avg {(_flickTimes.Count > 0 ? _flickTimes.Average() : 0):0.00}s  ·  {Duration - (now - _start).TotalSeconds:0}s left";
        }
        if ((now - _start).TotalSeconds >= Duration) Finish();
        InvalidateVisual();
    }

    private void NewFlickTarget(double w, double h)
    {
        _holdOn = 0; _targetShown = DateTime.Now; _flickFrom = _cross; _wasIn = false;
        _target = new Point(_rng.Next(60, (int)w - 60), _rng.Next(60, (int)h - 60));
    }

    private void Finish()
    {
        Running = false;
        double secs = Math.Max(0.1, (DateTime.Now - _start).TotalSeconds);
        var r = _mode switch
        {
            Mode.Tracking => $"Tracking: {_onTime / secs * 100:0}% on target, avg miss {(_samples > 0 ? _distSum / _samples : 0):0} px",
            Mode.Recoil => $"Recoil ({Recoil.Pattern.Name}): {Recoil.Score:0}% on target while firing, avg miss {Recoil.AvgMiss:0} px",
            Mode.Strafe => Strafe.Summary + "  —  " + Strafe.Advice(),
            _ => $"Flicks: {_hits} hits, avg {(_flickTimes.Count > 0 ? _flickTimes.Average() : 0):0.00}s to target",
        };
        Score = _mode switch { Mode.Tracking => _onTime / secs * 100, Mode.Recoil => Recoil.Score, Mode.Strafe => Strafe.OnTargetPercent, _ => _hits / secs * 10 };
        LiveText = r; Finished?.Invoke(r); Scored?.Invoke(Score); InvalidateVisual();
    }

    protected override void OnRender(DrawingContext dc)
    {
        double w = ActualWidth, h = Height;
        var bg = Ui.Panel;
        dc.DrawRoundedRectangle(bg, new Pen(Ui.Line, 1), new Rect(0, 0, w, h), 8, 8);
        var grid = new Pen(new SolidColorBrush(Color.FromArgb(0x22, 0x9B, 0x5C, 0xFF)), 1);
        for (double x = 40; x < w; x += 40) dc.DrawLine(grid, new Point(x, 0), new Point(x, h));
        for (double y = 40; y < h; y += 40) dc.DrawLine(grid, new Point(0, y), new Point(w, y));
        if (!Running && _samples == 0 && _hits == 0 && Recoil.Samples == 0 && Strafe.Elapsed == 0)
        {
            ControllerView.Text(dc, "Press a drill to start", new Point(w / 2, h / 2), 16, Ui.Dim, center: true);
            return;
        }
        bool on = (_cross - _target).Length <= TargetR;
        if (_mode == Mode.Recoil)
        {
            // Recoil drill: the target stays put; a faint trail shows where the kick is pulling you.
            dc.DrawLine(new Pen(Ui.Line, 1) { DashStyle = DashStyles.Dash }, new Point(_target.X, 0), new Point(_target.X, h));
            ControllerView.Text(dc, Recoil.Pattern.Name, new Point(w - 140, 18), 12, Ui.Dim);
        }
        dc.DrawEllipse(new SolidColorBrush(Color.FromArgb(0x30, 0xFF, 0x5C, 0x7A)), null, _target, TargetR + 10, TargetR + 10);
        dc.DrawEllipse(new SolidColorBrush(on ? Color.FromRgb(0x3D, 0xDC, 0x97) : Color.FromRgb(0xFF, 0x5C, 0x7A)), new Pen(Brushes.White, 2), _target, TargetR, TargetR);
        var cp = new Pen(Brushes.White, 2);
        dc.DrawLine(cp, new Point(_cross.X - 12, _cross.Y), new Point(_cross.X - 4, _cross.Y));
        dc.DrawLine(cp, new Point(_cross.X + 4, _cross.Y), new Point(_cross.X + 12, _cross.Y));
        dc.DrawLine(cp, new Point(_cross.X, _cross.Y - 12), new Point(_cross.X, _cross.Y - 4));
        dc.DrawLine(cp, new Point(_cross.X, _cross.Y + 4), new Point(_cross.X, _cross.Y + 12));
        ControllerView.Text(dc, LiveText, new Point(16, 18), 13, Ui.Text);
    }
}

/// <summary>Line chart of a value per session (0–100).</summary>
public sealed class TrendChart : FrameworkElement
{
    public List<double> Values { get; set; } = new();
    public List<DateTime> Dates { get; set; } = new();
    public string Unit { get; set; } = "%";
    public TrendChart() { Height = 200; MinWidth = 320; }

    protected override void OnRender(DrawingContext dc)
    {
        double w = ActualWidth, h = Height, left = 42, right = 16, top = 16, bottom = 28;
        dc.DrawRoundedRectangle(Ui.Panel2, null, new Rect(0, 0, w, h), 6, 6);
        bool pct = Unit == "%";
        double max = pct ? 100 : Math.Max(1e-6, (Values.Count == 0 ? 1 : Values.Max()) * 1.2);
        string Fmt(double v) => Unit == "s" ? v.ToString("0.0") + "s" : v.ToString("0") + (pct ? "%" : "");
        double Y(double v) => h - bottom - Math.Clamp(v, 0, max) / max * (h - top - bottom);
        var grid = new Pen(Ui.Line, 1);
        foreach (var f in new[] { 0.0, 0.25, 0.5, 0.75, 1.0 })
        {
            double y = Y(max * f);
            dc.DrawLine(grid, new Point(left, y), new Point(w - right, y));
            ControllerView.Text(dc, Fmt(max * f), new Point(6, y - 7), 10, Ui.Faint);
        }
        if (Values.Count == 0) { ControllerView.Text(dc, "No sessions yet", new Point(w / 2, h / 2), 13, Ui.Dim, center: true); return; }
        double X(int i) => left + 8 + (Values.Count == 1 ? 0.5 : (double)i / (Values.Count - 1)) * (w - left - right - 16);
        var avg = Hilt.Core.Features.Trends.MovingAverage(Values, 5);
        // faint session line + dots, then the bold 5-session trend on top
        var raw = new StreamGeometry();
        using (var c = raw.Open()) { c.BeginFigure(new Point(X(0), Y(Values[0])), false, false); for (int i = 1; i < Values.Count; i++) c.LineTo(new Point(X(i), Y(Values[i])), true, true); }
        raw.Freeze(); dc.DrawGeometry(null, new Pen(new SolidColorBrush(Color.FromArgb(0x70, 0x8B, 0x5C, 0xF6)), 1.2), raw);
        for (int i = 0; i < Values.Count; i++) dc.DrawEllipse(Ui.Panel2, new Pen(Ui.Accent, 1.5), new Point(X(i), Y(Values[i])), 3, 3);
        if (Values.Count >= 3)
        {
            var tr = new StreamGeometry();
            using (var c = tr.Open()) { c.BeginFigure(new Point(X(0), Y(avg[0])), false, false); for (int i = 1; i < avg.Count; i++) c.LineTo(new Point(X(i), Y(avg[i])), true, true); }
            tr.Freeze(); dc.DrawGeometry(null, new Pen(Ui.Accent2, 2.5) { LineJoin = PenLineJoin.Round, StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round }, tr);
        }
        var last = new Point(X(Values.Count - 1), Y(Values[^1]));
        ControllerView.Text(dc, Fmt(Values[^1]), new Point(Math.Min(last.X - 12, w - right - 34), last.Y - 18), 11, Ui.Text);
        if (Dates.Count == Values.Count)
        {
            ControllerView.Text(dc, Dates[0].ToString("MMM d"), new Point(X(0) - 4, h - bottom + 8), 10, Ui.Faint);
            if (Values.Count > 1) ControllerView.Text(dc, Dates[^1].ToString("MMM d"), new Point(X(Values.Count - 1) - 30, h - bottom + 8), 10, Ui.Faint);
        }
    }
}
