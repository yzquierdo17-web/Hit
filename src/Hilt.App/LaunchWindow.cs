using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Hilt.Platform;

namespace Hilt.App;

/// <summary>
/// "Launch Warzone": checks everything a match needs, fixes what it can, then starts the game through Battle.net.
/// </summary>
public sealed class LaunchWindow : Window
{
    private readonly HiltRuntime _rt;
    private readonly StackPanel _list = new();
    private readonly TextBlock _status = new() { Foreground = Ui.Text, FontSize = 14, FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 10, 0, 0) };
    private readonly bool _remote;
    private bool _cancel;

    public LaunchWindow(HiltRuntime rt, bool remote)
    {
        _rt = rt; _remote = remote;
        Title = "Launch Warzone — Spartan"; Width = 560; SizeToContent = SizeToContent.Height; ResizeMode = ResizeMode.NoResize;
        WindowStartupLocation = WindowStartupLocation.CenterScreen; Background = Ui.Bg; Topmost = true;
        if (AppIcon.WindowIcon() is { } ico) Icon = ico;
        var cancel = Ui.Btn("Cancel", () => { _cancel = true; Close(); });
        Content = new Border
        {
            Padding = new Thickness(24, 20, 24, 20),
            Child = Ui.Stack(
                new TextBlock { Text = "Launch Warzone", FontSize = 22, FontWeight = FontWeights.SemiBold, Foreground = Ui.Text },
                Ui.Note("Checking your controller and setup before the game starts."),
                _list, _status, cancel),
        };
        Loaded += async (_, _) => await Run();
    }

    private TextBlock Step(string text)
    {
        var mark = new TextBlock { Text = "…", Width = 24, FontWeight = FontWeights.Bold, Foreground = Ui.Faint };
        var label = new TextBlock { Text = text, Foreground = Ui.Text, TextWrapping = TextWrapping.Wrap };
        var row = new DockPanel { Margin = new Thickness(0, 5, 0, 5) };
        DockPanel.SetDock(mark, System.Windows.Controls.Dock.Left); row.Children.Add(mark); row.Children.Add(label);
        _list.Children.Add(row);
        return mark;
    }

    private static void Mark(TextBlock m, bool? ok) { m.Text = ok == true ? "✔" : ok == false ? "✖" : "!"; m.Foreground = ok == true ? Ui.Good : ok == false ? Ui.Bad : Ui.Warn; }

    private async Task Run()
    {
        bool problems = false;

        // 1. Controller
        var s1 = Step("Controller connected");
        for (int i = 0; i < 40 && !_rt.Snapshot.Connected && !_cancel; i++) { _status.Text = "Turn on your controller…"; await Task.Delay(500); }
        if (_cancel) return;
        Mark(s1, _rt.Snapshot.Connected);
        if (!_rt.Snapshot.Connected) { problems = true; _status.Text = ""; }
        else ((TextBlock)((DockPanel)_list.Children[^1]).Children[1]).Text = $"Controller connected — {Hilt.Core.Features.ControllerKey.Kind(_rt.Source.Current)}";

        // 2. Sending to games
        var s2 = Step("Virtual controller on");
        if (!_rt.Settings.OutputEnabled) { _rt.SetOutputEnabled(true); await Task.Delay(800); }
        Mark(s2, _rt.Snapshot.OutputOn);
        if (!_rt.Snapshot.OutputOn) problems = true;

        // 3. Profile
        var s3 = Step($"Profile: {_rt.Active.Name}" + (_rt.Pinned ? " (stays active)" : ""));
        Mark(s3, true);

        // 4. Other controller apps
        var s4 = Step("No other controller apps");
        var apps = await Task.Run(HealthCheck.ConflictingApps);
        if (apps.Count == 0) Mark(s4, true);
        else
        {
            ((TextBlock)((DockPanel)_list.Children[^1]).Children[1]).Text = "Other controller apps running: " + string.Join(", ", apps);
            bool close = !_remote && MessageBox.Show(this, $"These can make Warzone stop responding:\n\n{string.Join("\n", apps)}\n\nClose them now?", "Spartan Controller Pro",
                                                     MessageBoxButton.YesNo, MessageBoxImage.Warning) == MessageBoxResult.Yes;
            if (close)
            {
                foreach (var n in apps)
                    foreach (var p in Process.GetProcessesByName(n)) using (p) { try { p.Kill(); } catch { } }
                await Task.Delay(800);
                Mark(s4, (await Task.Run(HealthCheck.ConflictingApps)).Count == 0);
            }
            else { Mark(s4, null); problems = true; }
        }

        // 5. Hiding
        var s5 = Step("Games see only Spartan's controller");
        HidHide.Status? hh = null;
        try { hh = await Task.Run(HidHide.Check); } catch { }
        if (hh == null || !hh.Installed) { Mark(s5, false); problems = true; }
        else if (hh.Good || (hh.Unknown && _rt.Settings.HidingConfirmed)) Mark(s5, true);
        else
        {
            _status.Text = "Hiding your real controller (Windows will ask permission)…";
            bool outOn = _rt.Snapshot.OutputOn;
            var r = await Task.Run(() => HidHide.HideRealXInputControllers(outOn));
            Mark(s5, r.StartsWith("✔"));
            if (!r.StartsWith("✔")) problems = true;
            _status.Text = "";
        }
        if (_cancel) return;

        // 6. Launch
        var s6 = Step("Start Warzone");
        if (GameLauncher.GameRunning()) { Mark(s6, null); _status.Text = "Warzone is already running — restart it if you just fixed hiding."; return; }
        if (problems && !_remote && MessageBox.Show(this, "Some checks didn't pass (marked ✖ or !). Launch anyway?", "Spartan Controller Pro",
                                                    MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) { _status.Text = "Launch cancelled."; return; }
        var msg = GameLauncher.Launch(_rt.Settings);
        bool ok = msg.StartsWith("Starting");
        Mark(s6, ok);
        _status.Text = msg;
        if (ok) { await Task.Delay(3500); if (IsLoaded) Close(); }
    }
}
