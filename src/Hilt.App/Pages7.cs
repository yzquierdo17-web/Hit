using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using Hilt.Core.Features;
using Hilt.Core.Model;
using Hilt.Platform;

namespace Hilt.App;

/// <summary>v2.2: new-controller setup wizard and controller health report.</summary>
public sealed partial class Pages
{
    // ===================================================================== CONTROLLER SETUP WIZARD
    private TextBlock? _hideResult;

    public UIElement ControllerSetupPage()
    {
        var st = _rt.Settings;
        var dev = _rt.Source.Current;
        if (dev == null)
            return Scroll(Ui.Stack(Ui.H1("Controller setup"),
                Ui.Card(Ui.Stack(
                    Ui.Label("No controller connected."),
                    Ui.Note("Plug it in with a data cable, or pair it over Bluetooth (DualSense: hold PS + Create until the light flashes fast, then Windows Settings → Bluetooth → Add device). " +
                            "If Windows' controller list (Win+R → joy.cpl) doesn't show it, Spartan can't see it either.")), "Waiting for a controller"),
                KnownControllersCard()));

        var key = ControllerKey.For(dev); var kind = ControllerKey.Kind(dev);
        var names = _rt.Store.Profiles.Select(p => p.Name).ToList();
        string start = st.ControllerProfiles.TryGetValue(key, out var mapped) && names.Contains(mapped) ? mapped : ControllerKey.SuggestProfile(dev, names);
        int pick = Math.Max(0, names.IndexOf(start));
        bool usedElsewhere(string n) => st.ControllerProfiles.Any(kv => kv.Key != key && kv.Value == n);
        bool copy = usedElsewhere(start);
        var copyBox = Ui.Check("Make a copy just for this controller (keeps its calibration separate)", () => copy, v => copy = v, app: true);
        var combo = Ui.Combo(names, pick, i => pick = i, 320);
        bool known = st.KnownControllers.Contains(key);
        _hideResult = new TextBlock { Foreground = Ui.Dim, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 6, 0, 0) };

        var head = Ui.Card(Ui.Stack(
            new TextBlock { Text = kind, FontSize = 20, FontWeight = FontWeights.SemiBold, Foreground = Ui.Text },
            Ui.Note($"{dev.Name}  ·  {dev.Mode} mode  ·  via {_rt.Source.Backend}  ·  id {key}"),
            Ui.Note(known ? "✔ Already set up. You can change anything below." : "New controller — four quick steps and it's ready for Warzone.")), "Controller connected");

        var step1 = Ui.Card(Ui.Stack(
            Ui.Note($"Which profile should Spartan use whenever this {kind} is connected?"),
            Ui.Labeled("Profile", combo), copyBox,
            Ui.Btn("Use this profile", () =>
            {
                var p = _rt.Store.Profiles[Math.Clamp(pick, 0, _rt.Store.Profiles.Count - 1)];
                if (copy) p = _rt.Store.Duplicate(p, Unique($"{p.Name} — {kind}"));
                _rt.SelectProfile(p); _win.EditProfile(p); _win.MarkSettingsChanged();
                _win.Notify($"\"{p.Name}\" is now this {kind}'s profile"); _win.Rebuild();
            }, primary: true),
            Ui.Note(mapped != null ? $"Currently: \"{mapped}\"" : "Not set yet.")), "1 · Profile for this controller");

        var step2 = CalibrateCard();

        var step3 = Ui.Card(Ui.Stack(
            Ui.Note("Games must see only Spartan's virtual controller. This hides the real one (Windows will ask permission)."),
            Ui.Btn("Hide it from games", () =>
            {
                _hideResult!.Text = "Working…";
                bool outOn = _rt.Snapshot.OutputOn;
                Task.Run(() => HidHide.HideRealXInputControllers(outOn)).ContinueWith(t => _win.Dispatcher.InvokeAsync(() => _hideResult!.Text = t.Result));
            }, primary: true),
            _hideResult), "3 · Hide it from games");

        var step4 = Ui.Card(Ui.Stack(
            Ui.Note("Done. From now on, plugging this controller in switches to its profile automatically."),
            Ui.Row(
                Ui.Btn("Finish", () => { if (!st.KnownControllers.Contains(key)) st.KnownControllers.Add(key); _win.MarkSettingsChanged(); _win.Go("Dashboard"); }, primary: true),
                Ui.Btn("Skip setup for this controller", () => { if (!st.KnownControllers.Contains(key)) st.KnownControllers.Add(key); _win.MarkSettingsChanged(); _win.Go("Dashboard"); }))), "4 · Finish");

        return Scroll(Ui.Stack(Ui.H1("Controller setup"), head, step1, step2, step3, step4,
            Ui.Card(Ui.Stack(
                Ui.Check("Switch to a controller as soon as it's plugged in or paired", () => st.FollowNewController, v => { st.FollowNewController = v; _rt.Source.FollowNew = v; _win.MarkSettingsChanged(); }, app: true)), "Options"),
            KnownControllersCard()));
    }

    private UIElement KnownControllersCard()
    {
        var st = _rt.Settings; var list = new StackPanel();
        if (st.ControllerProfiles.Count == 0) list.Children.Add(Ui.Note("None yet."));
        foreach (var kv in st.ControllerProfiles.ToList())
        {
            var k = kv.Key;
            list.Children.Add(Ui.Row(
                new TextBlock { Text = (k == "xinput" ? "X-input controller" : k) + "  →  " + kv.Value, Foreground = Ui.Text, VerticalAlignment = VerticalAlignment.Center, Width = 420 },
                Ui.Btn("Forget", () => { st.ControllerProfiles.Remove(k); st.KnownControllers.Remove(k); _win.MarkSettingsChanged(); _win.Rebuild(); })));
        }
        return Ui.Card(list, "Controllers and their profiles");
    }

    // ===================================================================== CONTROLLER HEALTH
    public UIElement HealthPage()
    {
        _rt.FlushHealth();
        var all = HealthStore.Load();
        var st = _rt.Settings;
        var cards = new List<UIElement>();
        foreach (var grp in all.GroupBy(r => r.Key).OrderByDescending(g => g.Key == _rt.ControllerKeyNow).ThenByDescending(g => g.Max(r => r.Day)))
        {
            var days = grp.OrderBy(r => r.Day).ToList();
            var findings = HealthReport.For(days);
            var body = new StackPanel();
            body.Children.Add(Ui.Note($"{days.Count} day(s) tracked · {days.Sum(d => d.Minutes) / 60:0.0} h of play · since {days[0].Day:MMM d}" + (grp.Key == _rt.ControllerKeyNow ? "  ·  connected now" : "")));
            foreach (var f in findings.OrderBy(f => f.Level == HealthReport.Level.Bad ? 0 : f.Level == HealthReport.Level.Watch ? 1 : 2))
            {
                var (mark, col) = f.Level switch { HealthReport.Level.Bad => ("✖", Ui.Bad), HealthReport.Level.Watch => ("!", Ui.Warn), _ => ("✔", Ui.Good) };
                var row = new DockPanel { Margin = new Thickness(0, 3, 0, 3) };
                var m = new TextBlock { Text = mark, Width = 22, Foreground = col, FontWeight = FontWeights.Bold };
                DockPanel.SetDock(m, System.Windows.Controls.Dock.Left); row.Children.Add(m);
                row.Children.Add(Ui.Stack(new TextBlock { Text = f.Part, Foreground = Ui.Text, FontWeight = FontWeights.SemiBold },
                                          new TextBlock { Text = f.Text, Foreground = Ui.Dim, TextWrapping = TextWrapping.Wrap, FontSize = 12 }));
                body.Children.Add(row);
            }
            var k = grp.Key;
            body.Children.Add(Ui.Btn("Clear this controller's history", () =>
            {
                var keep = HealthStore.Load().Where(r => r.Key != k).ToList();
                System.IO.File.WriteAllLines(HealthStore.FilePath, keep.Select(r => System.Text.Json.JsonSerializer.Serialize(r)));
                _win.Rebuild();
            }));
            cards.Add(Ui.Card(body, days[^1].Name.Length > 0 ? days[^1].Name : k));
        }
        if (cards.Count == 0) cards.Add(Ui.Card(Ui.Note("Nothing yet — play for a few minutes with a controller connected and the report fills in."), "No data"));
        return Scroll(Ui.Stack(Ui.H1("Controller health"),
            Ui.Note("Spartan watches your raw input while you play: how far the sticks rest off-centre (drift), buttons that fire twice from one press (worn switches), triggers that stop short, and sticks that don't reach the edge. Saved once a day per controller; nothing leaves your PC."),
            Ui.Check("Track controller health", () => st.HealthTracking, v => { st.HealthTracking = v; _win.MarkSettingsChanged(); }, app: true),
            Wrap(cards.ToArray())));
    }
}
