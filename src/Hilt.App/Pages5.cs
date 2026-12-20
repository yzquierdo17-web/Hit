using System;
using System.Linq;
using System.Net.Http;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Hilt.Core.Features;
using Hilt.Core.Model;
using Hilt.Core.Profiles;

namespace Hilt.App;

/// <summary>v1.5: per-weapon sensitivity, haptic shots, community profiles.</summary>
public sealed partial class Pages
{
    // ===================================================================== WEAPONS (Sticks page)
    private UIElement WeaponsCard()
    {
        var rows = new StackPanel();
        void Fill()
        {
            rows.Children.Clear();
            foreach (var w in P.Weapons.ToList())
            {
                var ww = w;
                rows.Children.Add(new Border
                {
                    Background = Ui.Panel2, CornerRadius = new CornerRadius(10), Padding = new Thickness(12, 8, 12, 8), Margin = new Thickness(0, 0, 0, 6),
                    Child = Ui.Stack(
                        Ui.Row(Ui.Input(ww.Name, t => { if (t.Trim().Length > 0) ww.Name = t.Trim(); }, 160),
                               Ui.Btn("Remove", () => { if (P.Weapons.Count > 1) { P.Weapons.Remove(ww); Ui.Changed?.Invoke(); Fill(); } })),
                        Ui.Slider("Speed", () => ww.Scale, v => ww.Scale = v, 0.3, 1.6, 0.01, "0.00"),
                        Ui.Slider("Fine-aim curve", () => ww.Exponent, v => ww.Exponent = v, 0.7, 2.0, 0.05, "0.00", "1 = unchanged. Above 1 = finer near centre, below 1 = snappier.")),
                });
            }
        }
        Fill();
        var swap = new ContentControl { Content = SwapPanel() };
        return Ui.Card(Ui.Stack(
            Ui.Note("Each weapon class gets its own right-stick speed and curve. Switch with the quick menu (hold Home → Weapon), Ctrl+Alt+W, the phone remote, " +
                    "or put \"Next weapon\" / \"Previous weapon\" on a button (a back button works well)."),
            rows,
            Ui.Row(
                Ui.Btn("Add weapon", () => { P.Weapons.Add(new WeaponPreset { Name = $"Weapon {P.Weapons.Count + 1}" }); Ui.Changed?.Invoke(); Fill(); swap.Content = SwapPanel(); }),
                Ui.Btn("Reset to defaults", () => { P.Weapons = WeaponPreset.Defaults(); Ui.Changed?.Invoke(); Fill(); swap.Content = SwapPanel(); })),
            Ui.Eyebrow("Follow weapon swap"),
            swap), "Per-weapon sensitivity");
    }

    /// <summary>Tap of the swap button (Y) flips between a primary and a secondary preset, matching Warzone's swap.</summary>
    private UIElement SwapPanel()
    {
        var ws = P.WeaponSwap; var names = P.Weapons.Select(w => w.Name).ToList();
        return Ui.Stack(
            Ui.Check("Switch preset when I swap weapons (tap Y)", () => ws.Enabled, v => ws.Enabled = v),
            Ui.Labeled("Primary", Ui.Combo(names, Math.Clamp(ws.Primary, 0, Math.Max(0, names.Count - 1)), i => { ws.Primary = i; Ui.Changed?.Invoke(); })),
            Ui.Labeled("Secondary", Ui.Combo(names, Math.Clamp(ws.Secondary, 0, Math.Max(0, names.Count - 1)), i => { ws.Secondary = i; Ui.Changed?.Invoke(); })),
            Ui.Enum("Swap button", () => ws.Button, v => ws.Button = v, new[] { Btn.Y, Btn.X, Btn.B, Btn.A, Btn.DUp, Btn.DLeft, Btn.DRight, Btn.P1, Btn.P2, Btn.P3, Btn.P4 }, b => Buttons.Label(b)),
            Ui.Note("Holding the button (over 0.35 s) doesn't count, so picking things up doesn't flip it. If it ever gets out of step with the game — e.g. you picked up a weapon — tap Y twice or set it from the quick menu (hold Home → Weapon)."));
    }

    // ===================================================================== HAPTIC SHOTS (Triggers page)
    private UIElement HapticCard()
    {
        var h = P.HapticShots;
        return Ui.Card(Ui.Stack(
            Ui.Note($"A short buzz every time you fire ({(_rt.Settings.AimOnBumpers ? "RB" : "RT")}), so you feel each shot even with in-game vibration off (recommended for competitive). " +
                    "While the fire button is held it repeats at the rate below — set it near your weapon's fire rate ÷ 60 (e.g. 600 RPM → 10)."),
            Ui.Check("Haptic shot feedback", () => h.Enabled, v => h.Enabled = v),
            Ui.Slider("Strength", () => h.Strength, v => h.Strength = v, 0.05, 1, 0.05, "0.00"),
            Ui.Slider("Pulses per second while held", () => h.RepeatHz, v => h.RepeatHz = v, 0, 20, 0.5, "0.0", "0 = one pulse per trigger pull."),
            Ui.Slider("Pulse length (ms)", () => h.PulseMs, v => h.PulseMs = (int)v, 10, 80, 1, "0")), "Haptic shot feedback");
    }

    // ===================================================================== COMMUNITY (Profiles page)
    private UIElement CommunityCard()
    {
        var list = new StackPanel();
        var status = Ui.Note("Browse profiles other Spartan users have shared, and share yours.");
        async void Load()
        {
            status.Text = "Loading…"; list.Children.Clear();
            try
            {
                using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(15) };
                var items = Community.Parse(await http.GetStringAsync(Community.FeedUrl));
                status.Text = items.Count == 0 ? "No community profiles yet — be the first to share one." : $"{items.Count} community profiles";
                foreach (var c in items)
                {
                    var cc = c;
                    list.Children.Add(new Border
                    {
                        Background = Ui.Panel2, CornerRadius = new CornerRadius(10), Padding = new Thickness(12, 8, 12, 8), Margin = new Thickness(0, 0, 0, 6),
                        Child = new DockPanel
                        {
                            Children =
                            {
                                Dock(Ui.Btn("Import", () => ImportCommunity(cc), primary: true), System.Windows.Controls.Dock.Right),
                                Ui.Stack(
                                    new TextBlock { Text = cc.Name, Foreground = Ui.Text, FontWeight = FontWeights.SemiBold, FontSize = 14 },
                                    new TextBlock { Text = $"{cc.Game}{(cc.Author.Length > 0 ? "  ·  by " + cc.Author : "")}", Foreground = Ui.Accent2, FontSize = 11 },
                                    new TextBlock { Text = cc.Description, Foreground = Ui.Dim, TextWrapping = TextWrapping.Wrap, MaxWidth = 520 }),
                            },
                        },
                    });
                }
            }
            catch (Exception e) { status.Text = "Couldn't load the gallery: " + e.Message; }
        }
        return Ui.Card(Ui.Stack(status,
            Ui.Row(Ui.Btn("Load community profiles", Load),
                   Ui.Btn("Share this profile…", () =>
                   {
                       Clipboard.SetText(ShareCode.Encode(P));
                       MessageBox.Show("Your share code is copied.\n\nOn the page that opens, add an entry with your profile's name, game, a short description and paste the code as \"code\", then press Commit changes (GitHub will offer to open a pull request).", "Spartan Controller Pro");
                       OpenUrl("https://github.com/yzquierdo17-web/Hit/edit/main/docs/profiles.json");
                   }),
                   Ui.Btn("Open gallery page", () => OpenUrl("https://yzquierdo17-web.github.io/Hit/"))),
            list), "Community profiles");
    }

    private void ImportCommunity(CommunityProfile c)
    {
        try
        {
            if (!_win.ConfirmLeaveEdits()) return;
            var p = ShareCode.Decode(c.Code);
            var name = p.Name; int i = 2; while (_rt.Store.Profiles.Any(x => x.Name == name)) name = $"{p.Name} {i++}";
            p.Name = name; p.Games.Clear();
            _rt.Store.Profiles.Add(p); _rt.Store.Save(p); _win.EditProfile(p);
            _win.Notify($"Imported \"{p.Name}\" — make it active from Profiles when you want to use it");
        }
        catch (Exception e) { MessageBox.Show("Couldn't import: " + e.Message, "Spartan Controller Pro"); }
    }
}
