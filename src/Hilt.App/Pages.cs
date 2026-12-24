using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Hilt.Core.Model;
using Hilt.Core.Profiles;
using Hilt.Platform;

namespace Hilt.App;

/// <summary>All pages, built in code. Each takes the runtime and the active profile.</summary>
public sealed partial class Pages
{
    private readonly HiltRuntime _rt;
    private readonly MainWindow _win;
    public Pages(HiltRuntime rt, MainWindow win) { _rt = rt; _win = win; }
    /// <summary>The profile being edited (a copy — changes go live when you press Apply).</summary>
    private Profile P => _win.Editing;

    /// <summary>Shows whether the active profile is kept (pinned) or follows the game in front, with a switch.</summary>
    private UIElement PinStatus()
    {
        var st = _rt.Settings;
        var box = new Border { Background = Ui.Panel2, BorderBrush = Ui.Line, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(6), Padding = new Thickness(12, 8, 12, 8), Margin = new Thickness(0, 10, 0, 0) };
        if (_rt.Pinned)
            box.Child = Ui.Stack(
                new TextBlock { Text = $"📌  \"{st.PinnedProfile}\" stays active", Foreground = Ui.Text, FontWeight = FontWeights.SemiBold },
                Ui.Note("Spartan won't change profiles when you switch windows or start a game. Make another profile active to change it."),
                Ui.Btn("Switch profiles by game instead", () => { _rt.AutoByGame(); _win.Notify("Profiles now switch automatically by the game in front"); _win.Rebuild(); }));
        else
            box.Child = Ui.Stack(
                new TextBlock { Text = "🔄  Switching automatically by game", Foreground = Ui.Text, FontWeight = FontWeights.SemiBold },
                Ui.Note("Each game uses the first profile that lists its .exe; anything else uses Default. Press Make active on a profile to keep that one instead."));
        return box;
    }

    private static ScrollViewer Scroll(UIElement e)
    {
        if (e is FrameworkElement fe) { fe.MaxWidth = 1180; fe.HorizontalAlignment = HorizontalAlignment.Left; }
        return new() { Content = e, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Padding = new Thickness(32, 26, 32, 24) };
    }
    /// <summary>Cards go into the responsive column grid; anything else (buttons, toggles) flows in a row.</summary>
    private static Panel Wrap(params UIElement[] e)
    {
        Panel w = e.Any(x => x is Border) ? new Columns() : new WrapPanel();
        foreach (var x in e) w.Children.Add(x);
        return w;
    }

    // ===================================================================== DASHBOARD
    public ControllerView? LiveView; public TextBlock? StatusText, DeviceText, AdviceText, BatteryText;
    public ListBox? NoticeList;

    public UIElement Dashboard()
    {
        LiveView = new ControllerView { Margin = new Thickness(0, 0, 0, 16) };
        StatusText = Ui.Label(""); DeviceText = Ui.Label(""); AdviceText = Ui.Note(""); BatteryText = Ui.Label("");
        NoticeList = new ListBox { Height = 160, Background = Ui.Panel2, Foreground = Ui.Text, BorderBrush = Ui.Line };
        foreach (var n in _win.Notices) NoticeList.Items.Insert(0, n);

        var profilePick = Ui.Combo(_rt.Store.Profiles.Select(p => p.Name).ToList(), _rt.Store.Profiles.IndexOf(_rt.Active), i => { if (_rt.Store.Profiles[i] != _rt.Active && _win.ConfirmLeaveEdits()) _rt.SelectProfile(_rt.Store.Profiles[i]); }, 300);
        var output = Ui.Check("Send to games (virtual controller + keys)", () => _rt.Settings.OutputEnabled, v => _rt.SetOutputEnabled(v), app: true);
        var auto = Ui.Check("Switch profile automatically by game", () => _rt.Settings.AutoSwitchProfiles, v => _rt.Settings.AutoSwitchProfiles = v, app: true);

        var devices = new ComboBox { Width = 300, Margin = new Thickness(6, 0, 0, 0) };
        void FillDevices()
        {
            devices.Items.Clear();
            foreach (var d in _rt.Source.Devices) devices.Items.Add($"{d.Name}  [{d.Mode}]  {d.Vendor:X4}:{d.Product:X4}");
            var cur = _rt.Source.Current; if (cur != null) devices.SelectedIndex = _rt.Source.Devices.ToList().FindIndex(d => d.Index == cur.Index);
        }
        FillDevices();
        devices.DropDownOpened += (_, _) => FillDevices();
        devices.SelectionChanged += (_, _) => { var i = devices.SelectedIndex; var list = _rt.Source.Devices; if (i >= 0 && i < list.Count && list[i].Index != _rt.Source.Current?.Index) _rt.UseDevice(list[i]); };

        _pills = new WrapPanel { Margin = new Thickness(0, -4, 0, 12) };
        _pillKey = "";
        var hideStatus = Ui.Label("Checking HidHide…");
        var fixBtn = Ui.Btn("Fix: hide the real controller from games", () =>
        {
            hideStatus.Text = "Working… (Windows may ask for permission)";
            var res = HidHide.HideRealXInputControllers(_rt.Snapshot.OutputOn);
            hideStatus.Text = res.Split('\n')[0];
            _win.Notify(res.Split('\n')[0]);
        }, primary: true);
        var fixCard = Ui.Card(Ui.Stack(hideStatus, fixBtn,
            Ui.Note("Games must see only Spartan's virtual controller. If they also see your real controller, Warzone takes one input and then stops responding. " +
                    "This hides your real controller (Saber, DualSense, DS4 or Switch) and keeps Spartan's visible. Restart the game afterwards.")), "Games see the right controller?");
        System.Threading.Tasks.Task.Run(() => { try { return HidHide.Check(); } catch { return null; } }).ContinueWith(t => _win.Dispatcher.InvokeAsync(() =>
        {
            var st = t.Result;
            if (st == null) { hideStatus.Text = "Couldn't check HidHide."; return; }
            hideStatus.Text = st.Good ? "✔ Games see only Spartan's controller." : (st.Installed ? "⚠ " + st.Summary : "⚠ HidHide isn't installed — games will see two controllers. Setup → Get HidHide.");
            hideStatus.Foreground = st.Good ? Ui.Good : Ui.Warn;
        }));

        var health = new StackPanel();
        void RunHealth()
        {
            health.Children.Clear();
            health.Children.Add(Ui.Note("Checking…"));
            System.Threading.Tasks.Task.Run(() => { try { return HealthCheck.Run(_rt); } catch (Exception e) { return new List<HealthCheck.Item> { new(HealthCheck.Level.Warn, "Check failed", e.Message) }; } })
                .ContinueWith(t => _win.Dispatcher.InvokeAsync(() =>
                {
                    health.Children.Clear();
                    int bad = t.Result.Count(i => i.Level == HealthCheck.Level.Fail);
                    health.Children.Add(new TextBlock
                    {
                        Text = bad == 0 ? "✔ Everything a game needs is in place." : $"✖ {bad} problem{(bad == 1 ? "" : "s")} to fix before Warzone will work properly:",
                        Foreground = bad == 0 ? Ui.Good : Ui.Bad, FontWeight = FontWeights.SemiBold, FontSize = 14, Margin = new Thickness(0, 0, 0, 6),
                    });
                    foreach (var i in t.Result.OrderBy(i => i.Level == HealthCheck.Level.Fail ? 0 : i.Level == HealthCheck.Level.Warn ? 1 : 2))
                        health.Children.Add(new DockPanel
                        {
                            Margin = new Thickness(0, 2, 0, 2),
                            Children =
                            {
                                Dock(new TextBlock { Text = i.Level == HealthCheck.Level.Ok ? "✔" : i.Level == HealthCheck.Level.Warn ? "!" : "✖", Width = 22, FontWeight = FontWeights.Bold,
                                    Foreground = i.Level == HealthCheck.Level.Ok ? Ui.Good : i.Level == HealthCheck.Level.Warn ? Ui.Warn : Ui.Bad }, System.Windows.Controls.Dock.Left),
                                Ui.Stack(new TextBlock { Text = i.Title, Foreground = Ui.Text, FontWeight = FontWeights.SemiBold },
                                         new TextBlock { Text = i.Detail, Foreground = Ui.Dim, TextWrapping = TextWrapping.Wrap, MaxWidth = 820, FontSize = 12 }),
                            },
                        });
                }));
        }
        RunHealth();
        var healthCard = Ui.Card(Ui.Stack(health, Ui.Btn("Run check again", RunHealth)), "Health check");

        var launch = new Button { Content = "▶  Launch Warzone", Style = Theme.Get("Primary"), FontSize = 16, Padding = new Thickness(22, 10, 22, 10), HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 4, 0, 12),
                                  ToolTip = "Checks your controller, hiding and other apps, fixes what it can, then starts Warzone through Battle.net" };
        launch.Click += (_, _) => _win.LaunchWarzone();
        return Scroll(Ui.Stack(
            Ui.H1("Dashboard"),
            launch,
            _pills,
            healthCard,
            fixCard,
            LiveView,
            Wrap(
                Ui.Card(Ui.Stack(DeviceText, AdviceText, Ui.Labeled("Controller", devices), BatteryText,
                    Ui.Row(Ui.Btn("Test rumble", _rt.TestRumble),
                           Ui.Btn("Open game log", () =>
                           {
                               if (File.Exists(HiltRuntime.GameLogPath)) Process.Start("explorer.exe", $"/select,\"{HiltRuntime.GameLogPath}\"");
                               else _win.Notify("No game log yet — it's written while a game is in front");
                           }),
                           Ui.Btn("See what games see", () =>
                           {
                               OpenUrl("https://hardwaretester.com/gamepad");
                               try { Process.Start(new ProcessStartInfo("joy.cpl") { UseShellExecute = true }); } catch { }
                           }),
                           Ui.Btn("Copy diagnostics", () =>
                           {
                               var report = _rt.Diagnostics() + "\nRecent activity:\n" + string.Join("\n", _win.Notices.TakeLast(15));
                               Clipboard.SetText(report);
                               _win.Notify("Diagnostics copied — paste them into the chat");
                           }, true))), "Controller"),
                Ui.Card(Ui.Stack(Ui.Labeled("Active profile", profilePick), output, auto, StatusText), "Output"),
                Ui.Card(NoticeList, "Activity"))));
    }

    private WrapPanel? _pills; private string _pillKey = ""; private DateTime _pillsAt;

    public void Tick(Snapshot s)
    {
        if (_pills != null && (DateTime.UtcNow - _pillsAt).TotalMilliseconds > 500)
        {
            _pillsAt = DateTime.UtcNow;
            var b = _rt.Battery;
            var items = new (string, Brush)[]
            {
                (s.Connected ? "● Controller connected" : "○ No controller", s.Connected ? Ui.Good : Ui.Bad),
                (s.OutputOn ? "● Virtual pad on" : "○ Virtual pad off", s.OutputOn ? Ui.Good : Ui.Warn),
                ($"{s.InputHz:0} Hz input", s.InputHz >= 500 ? Ui.Accent2 : s.InputHz > 0 ? Ui.Warn : Ui.Dim),
                ($"Profile · {(string.IsNullOrWhiteSpace(s.Profile) ? _rt.Active.Name : s.Profile)}{(_rt.Pinned ? "  📌" : "")}", Ui.Accent),
                (!s.Connected ? "" : b.Percent >= 0 ? $"Battery {b.Percent}%" : b.Connection, b.Percent is >= 0 and <= 20 ? Ui.Bad : Ui.Dim),
                ($"Aim assist score {AimAssist.Score(_rt.Active)}", Ui.Accent2),
            };
            var key = string.Join("|", items.Select(i => i.Item1));
            if (key != _pillKey) { _pillKey = key; _pills.Children.Clear(); foreach (var (t, c) in items) if (!string.IsNullOrWhiteSpace(t) && t.Trim() != "-" && t.Trim() != "—") _pills.Children.Add(Ui.Pill(t, c)); }
        }
        if (LiveView != null) { LiveView.Snap = s; LiveView.InvalidateVisual(); }
        if (DeviceText != null)
            DeviceText.Text = s.Device == null ? "No controller found. Plug in the cable or the R10 dongle, or pair Bluetooth." :
                $"{s.Device.Name}  ({Ui.Spaced(s.Device.Brand.ToString())})\nMode: {s.Device.Mode}   ·   gyro: {(s.Device.HasGyro ? "yes" : "no")}   ·   paddles via SDL: {(s.Device.HasPaddles ? "yes" : "no (use paddle keys)")}";
        if (AdviceText != null) AdviceText.Text = s.Device?.ModeAdvice ?? "";
        if (StatusText != null)
            StatusText.Text = $"Engine {s.LoopHz:0} Hz   ·   input changes {s.InputHz:0}/s (true report rate: Tester → Report rate test)\n" +
                              $"Virtual pad: {(s.OutputOn ? "on" : "off")}   ·   read via {_rt.Source.Backend}   ·   in front: {s.Foreground ?? "-"}\n{s.Status}";
    }

    public void TickSlow()
    {
        if (BatteryText == null) return;
        var b = _rt.Battery;
        BatteryText.Text = b.Percent >= 0 ? $"Battery {b.Percent}% ({b.State}) · {b.Connection}" : $"Battery: {b.State} · {b.Connection}  (X-input mode doesn't report a percentage; the LED flashes when low)";
    }

    public void AddNotice(string n) { NoticeList?.Items.Insert(0, n); if (NoticeList?.Items.Count > 200) NoticeList.Items.RemoveAt(200); }

    // ===================================================================== PROFILES
    public UIElement Profiles()
    {
        var list = new ListBox { MaxWidth = 520, HorizontalAlignment = HorizontalAlignment.Left, Width = 520, Height = 360, Background = Ui.Panel2, Foreground = Ui.Text, BorderBrush = Ui.Line };
        foreach (var p in _rt.Store.Profiles) list.Items.Add(p.Name + (p == _rt.Active ? "   ● active" : "") + (p.Name == _win.EditingOf ? "   ✎" : ""));
        list.SelectedIndex = _rt.Store.Profiles.FindIndex(p => p.Name == _win.EditingOf);
        Profile? Sel() => list.SelectedIndex >= 0 ? _rt.Store.Profiles[list.SelectedIndex] : null;

        var games = Ui.Input(string.Join("\n", P.Games), t => { P.Games = t.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToList(); }, 360, multiline: true);
        var name = Ui.Input(P.Name, t =>
        {
            t = t.Trim();
            if (t.Length == 0 || t == P.Name) return;
            if (_rt.Store.Profiles.Any(x => x.Name == t && x.Name != _win.EditingOf)) { _win.Notify($"\"{t}\" is already taken"); return; }
            P.Name = t;
        }, 360);
        var notes = Ui.Input(P.Notes, t => P.Notes = t, 360, multiline: true); notes.FontFamily = new FontFamily("Segoe UI"); notes.MinHeight = 80;

        var running = new ComboBox { Width = 260, Margin = new Thickness(6, 0, 0, 0) };
        running.DropDownOpened += (_, _) =>
        {
            running.Items.Clear();
            foreach (var n in Process.GetProcesses().Where(p => p.MainWindowHandle != IntPtr.Zero).Select(p => p.ProcessName + ".exe").Distinct().OrderBy(x => x)) running.Items.Add(n);
        };
        var addRunning = Ui.Btn("Add", () =>
        {
            if (running.SelectedItem is string exe && !P.Games.Contains(exe)) { P.Games.Add(exe); games.Text = string.Join("\n", P.Games); Ui.Changed?.Invoke(); }
        });

        return Scroll(Ui.Stack(
            Ui.H1("Profiles"),
            Wrap(
                Ui.Card(Ui.Stack(list,
                    Wrap(
                        Ui.Btn("Edit", () => { if (Sel() is { } p) _win.EditProfile(p); }),
                        Ui.Btn("Make active", () => { if (Sel() is { } p && _win.ConfirmLeaveEdits()) { _rt.SelectProfile(p); _win.EditProfile(p); } }, true),
                        Ui.Btn("New", () => { if (!_win.ConfirmLeaveEdits()) return; var p = new Profile { Name = Unique("New profile") }; _rt.Store.Profiles.Add(p); _rt.Store.Save(p); _win.EditProfile(p); }),
                        Ui.Btn("Duplicate", () => { if (Sel() is { } p && _win.ConfirmLeaveEdits()) _win.EditProfile(_rt.Store.Duplicate(p, Unique(p.Name + " copy"))); }),
                        Ui.Btn("Delete", () =>
                        {
                            if (Sel() is not { } p || _rt.Store.Profiles.Count <= 1) return;
                            if (p == _rt.Active) { _win.Notify("Make another profile active before deleting this one"); return; }
                            if (MessageBox.Show($"Delete \"{p.Name}\"?", "Spartan Controller Pro", MessageBoxButton.YesNo) != MessageBoxResult.Yes) return;
                            _rt.Store.Delete(p); if (p.Name == _win.EditingOf) _win.BeginEdit(_rt.Active); _win.Rebuild();
                        }),
                        Ui.Btn("Import…", Import), Ui.Btn("Export…", Export),
                        Ui.Btn("Restore presets", () => { foreach (var p in Presets.All()) if (_rt.Store.Profiles.All(x => x.Name != p.Name)) { _rt.Store.Profiles.Add(p); _rt.Store.Save(p); } _win.Rebuild(); }),
                        Ui.Btn("Open folder", () => Process.Start("explorer.exe", _rt.Store.Folder))),
                    PinStatus()), "All profiles"),
                Ui.Card(Ui.Stack(
                    Ui.Labeled("Name", name),
                    Ui.Enum("Virtual controller", () => P.Output, v => P.Output = v, null,
                        v => v switch { VirtualPadType.Xbox360 => "Xbox 360 (best for CoD/Steam)", VirtualPadType.DualShock4 => "DualShock 4 (PlayStation prompts)", _ => "None (keyboard/mouse only)" }),
                    Ui.Check("Nintendo layout (swap A/B, X/Y)", () => P.NintendoLayout, v => P.NintendoLayout = v),
                    Ui.Check("D-pad: no diagonals", () => P.DPadNoDiagonals, v => P.DPadNoDiagonals = v),
                    Ui.Label("Games that use this profile (one .exe per line, * wildcards OK):"), games,
                    Ui.Labeled("Running programs", Ui.Row(running, addRunning)),
                    Ui.Label("Notes:"), notes,
                    Ui.H2("Rumble"),
                    Ui.Check("Pass game vibration to the controller", () => P.Rumble.Passthrough, v => P.Rumble.Passthrough = v),
                    Ui.Slider("Strength", () => P.Rumble.Strength, v => P.Rumble.Strength = v, 0, 2, 0.05),
                    Ui.Slider("Heavy motor", () => P.Rumble.LowFreqScale, v => P.Rumble.LowFreqScale = v, 0, 2, 0.05),
                    Ui.Slider("Light motor", () => P.Rumble.HighFreqScale, v => P.Rumble.HighFreqScale = v, 0, 2, 0.05),
                    Ui.Check("Buzz on profile/layer change", () => P.Rumble.Feedback, v => P.Rumble.Feedback = v),
                    Ui.H2("Light bar (DualSense, DS4)"),
                    Ui.Check("Set light colour from Spartan", () => P.Light.Enabled, v => P.Light.Enabled = v),
                    Ui.Check("Light bar shows battery (green / yellow / red)", () => P.Light.BatteryColor, v => P.Light.BatteryColor = v),
                    Ui.Slider("Red", () => P.Light.R, v => P.Light.R = (byte)v, 0, 255, 1, "0"),
                    Ui.Slider("Green", () => P.Light.G, v => P.Light.G = (byte)v, 0, 255, 1, "0"),
                    Ui.Slider("Blue", () => P.Light.B, v => P.Light.B = (byte)v, 0, 255, 1, "0")), $"Editing: {P.Name}"),
                Ui.Card(ProfileTools(), "Undo, share and compare"),
                CommunityCard())));
    }

    private string Unique(string baseName) { var n = baseName; int i = 2; while (_rt.Store.Profiles.Any(p => p.Name == n)) n = $"{baseName} {i++}"; return n; }

    private void Import()
    {
        var dlg = new Microsoft.Win32.OpenFileDialog { Filter = "Spartan profile (*.json)|*.json" };
        if (dlg.ShowDialog() != true) return;
        try
        {
            var p = ProfileStore.Deserialize(File.ReadAllText(dlg.FileName)) ?? throw new Exception("empty file");
            if (!_win.ConfirmLeaveEdits()) return;
            p.Name = Unique(p.Name); _rt.Store.Profiles.Add(p); _rt.Store.Save(p); _win.EditProfile(p);
        }
        catch (Exception e) { MessageBox.Show("Couldn't import: " + e.Message); }
    }

    private void Export()
    {
        var dlg = new Microsoft.Win32.SaveFileDialog { Filter = "Spartan profile (*.json)|*.json", FileName = P.Name + ".json" };
        if (dlg.ShowDialog() == true) File.WriteAllText(dlg.FileName, ProfileStore.Serialize(P));
    }

    // ===================================================================== BUTTONS
    private int _layer; private Btn _selBtn = Btn.P1;

    public UIElement ButtonsPage()
    {
        var editorHost = new ContentControl();
        var list = new ListBox { MaxWidth = 520, HorizontalAlignment = HorizontalAlignment.Left, Width = 520, Background = Ui.Panel2, Foreground = Ui.Text, BorderBrush = Ui.Line, Height = 520 };
        var srcs = Buttons.Physical.ToList();
        Dictionary<Btn, ButtonMap> CurrentMap()
        {
            if (_layer == 0) return P.Map;
            while (P.Layers.Count < _layer) P.Layers.Add(new Layer { Name = $"Layer {P.Layers.Count + 1}" });
            return P.Layers[_layer - 1].Map;
        }
        void Fill()
        {
            list.Items.Clear();
            var m = CurrentMap();
            foreach (var b in srcs) list.Items.Add($"{Buttons.Label(b),-14}  →  {(m.TryGetValue(b, out var bm) ? Describe(bm) : (_layer == 0 ? ((b & Buttons.XboxMask) != 0 ? Buttons.Label(b) : "—") : "(base)"))}");
            list.SelectedIndex = srcs.IndexOf(_selBtn);
        }
        void ShowEditor()
        {
            var m = CurrentMap();
            if (!m.TryGetValue(_selBtn, out var bm))
            {
                editorHost.Content = Ui.Stack(Ui.H2(Buttons.Label(_selBtn)),
                    Ui.Note(_layer == 0 ? "Default behaviour. Click to customise." : "Falls through to the base layer."),
                    Ui.Btn("Customise", () => { m[_selBtn] = new ButtonMap { Tap = (_selBtn & Buttons.XboxMask) != 0 ? ActionBinding.Pad(_selBtn) : new ActionBinding { Kind = ActionKind.Button } }; Fill(); ShowEditor(); Ui.Changed?.Invoke(); }, true));
                return;
            }
            editorHost.Content = MapEditor(bm, () => { Fill(); }, () => { m.Remove(_selBtn); Fill(); ShowEditor(); Ui.Changed?.Invoke(); });
        }
        list.SelectionChanged += (_, _) => { if (list.SelectedIndex >= 0) { _selBtn = srcs[list.SelectedIndex]; ShowEditor(); } };
        var layerPick = Ui.Combo(new[] { "Base", "Layer 1 (shift)", "Layer 2", "Layer 3" }, _layer, i => { _layer = i; Fill(); ShowEditor(); }, 200);
        Fill(); ShowEditor();

        return Scroll(Ui.Stack(
            Ui.H1("Buttons"),
            Ui.Note("Every button can be a controller button, a key combo, a mouse button, a macro, a layer shift, or a Spartan action — with separate tap / hold / double-tap actions, turbo and toggle. " +
                    "To make a shift layer: set a button's action to \"Layer\" (hold) or \"Layer Toggle\", then edit Layer 1."),
            Ui.Labeled("Editing layer", layerPick),
            Wrap(Ui.Card(list, "Source"), Ui.Card(editorHost, "Action"))));
    }

    private static string Describe(ButtonMap m)
    {
        string s = Describe(m.Tap);
        if (m.Hold != null) s += $" | hold: {Describe(m.Hold)}";
        if (m.DoubleTap != null) s += $" | 2×: {Describe(m.DoubleTap)}";
        if (m.TurboHz > 0) s += $" | turbo {m.TurboHz:0}Hz";
        if (m.Toggle) s += " | toggle";
        return s;
    }

    private static string Describe(ActionBinding a) => a.Kind switch
    {
        ActionKind.None => "nothing",
        ActionKind.Button => string.Join("+", Buttons.Physical.Where(b => (a.Buttons & b) != 0).Select(Buttons.Label)
                                .Concat(a.LeftTrigger > 0 ? new[] { "LT" } : Array.Empty<string>()).Concat(a.RightTrigger > 0 ? new[] { "RT" } : Array.Empty<string>())) is { Length: > 0 } t ? t : "nothing",
        ActionKind.Key => KeyNames.Names_(a.Keys),
        ActionKind.MouseButton => new[] { "", "Left click", "Right click", "Middle click", "Mouse 4", "Mouse 5" }[Math.Clamp(a.MouseButton, 0, 5)],
        ActionKind.MouseWheel => a.Wheel > 0 ? "Wheel up" : "Wheel down",
        ActionKind.Macro => "Macro: " + a.Macro,
        ActionKind.Layer => $"Hold layer {a.Layer}",
        ActionKind.LayerToggle => $"Toggle layer {a.Layer}",
        _ => Ui.Spaced(a.Kind.ToString()),
    };

    private UIElement MapEditor(ButtonMap m, Action refresh, Action reset)
    {
        var hold = new ContentControl(); var dbl = new ContentControl();
        void FillHold() => hold.Content = m.Hold == null ? null : Ui.Stack(BindingEditor(m.Hold, refresh), Ui.Slider("Hold time (s)", () => m.HoldTime, v => m.HoldTime = v, 0.1, 1.5, 0.05));
        void FillDbl() => dbl.Content = m.DoubleTap == null ? null : Ui.Stack(BindingEditor(m.DoubleTap, refresh), Ui.Slider("Double-tap window (s)", () => m.DoubleTapWindow, v => m.DoubleTapWindow = v, 0.1, 0.6, 0.01));
        FillHold(); FillDbl();
        return Ui.Stack(
            Ui.H2($"{Buttons.Label(_selBtn)}: tap / press"),
            BindingEditor(m.Tap, refresh),
            Ui.Slider("Turbo (presses/sec)", () => m.TurboHz, v => { m.TurboHz = v; refresh(); }, 0, 30, 1, "0", "0 = off. Hold the button to auto-repeat."),
            Ui.Check("Toggle (press once = held, again = released)", () => m.Toggle, v => { m.Toggle = v; refresh(); }),
            Ui.Check("Different action when held", () => m.Hold != null, v => { m.Hold = v ? new ActionBinding { Kind = ActionKind.Button } : null; FillHold(); refresh(); }),
            hold,
            Ui.Check("Different action on double-tap", () => m.DoubleTap != null, v => { m.DoubleTap = v ? new ActionBinding { Kind = ActionKind.Button } : null; FillDbl(); refresh(); }),
            dbl,
            Ui.Btn("Reset to default", reset));
    }

    private UIElement BindingEditor(ActionBinding a, Action refresh)
    {
        var detail = new ContentControl();
        void Fill()
        {
            switch (a.Kind)
            {
                case ActionKind.Button:
                {
                    var wrap = new WrapPanel { MaxWidth = 460 };
                    foreach (var b in Buttons.Physical.Where(b => (b & Buttons.XboxMask) != 0))
                        wrap.Children.Add(Ui.Check(Buttons.Label(b), () => (a.Buttons & b) != 0, v => { if (v) a.Buttons |= b; else a.Buttons &= ~b; refresh(); }));
                    detail.Content = Ui.Stack(wrap,
                        Ui.Slider("Also press LT", () => a.LeftTrigger, v => { a.LeftTrigger = v; refresh(); }, 0, 1, 0.05),
                        Ui.Slider("Also press RT", () => a.RightTrigger, v => { a.RightTrigger = v; refresh(); }, 0, 1, 0.05));
                    break;
                }
                case ActionKind.Key:
                    detail.Content = Ui.Stack(Ui.Labeled("Keys", Ui.KeyCapture(a.Keys, k => { a.Keys = k; refresh(); })),
                        Ui.Labeled("…or type", Ui.Input(KeyNames.Names_(a.Keys), t => { a.Keys = KeyNames.ParseCombo(t); refresh(); }, 180)),
                        Ui.Note("Type names joined with +, e.g. Ctrl+Shift+S, F13, VolumeUp."));
                    break;
                case ActionKind.MouseButton:
                    detail.Content = Ui.Labeled("Mouse button", Ui.Combo(new[] { "Left", "Right", "Middle", "Mouse 4 (back)", "Mouse 5 (forward)" }, Math.Max(0, a.MouseButton - 1), i => { a.MouseButton = i + 1; refresh(); }));
                    if (a.MouseButton == 0) a.MouseButton = 1;
                    break;
                case ActionKind.MouseWheel:
                    if (a.Wheel == 0) a.Wheel = 1;
                    detail.Content = Ui.Labeled("Direction", Ui.Combo(new[] { "Up", "Down" }, a.Wheel > 0 ? 0 : 1, i => { a.Wheel = i == 0 ? 1 : -1; refresh(); }));
                    break;
                case ActionKind.Macro:
                {
                    var names = P.Macros.Select(x => x.Name).ToList();
                    if (names.Count == 0) { detail.Content = Ui.Note("No macros yet — create one on the Macros page."); break; }
                    if (a.Macro == null || !names.Contains(a.Macro)) a.Macro = names[0];
                    detail.Content = Ui.Labeled("Macro", Ui.Combo(names, names.IndexOf(a.Macro), i => { a.Macro = names[i]; refresh(); }));
                    break;
                }
                case ActionKind.Layer:
                case ActionKind.LayerToggle:
                    if (a.Layer < 1) a.Layer = 1;
                    detail.Content = Ui.Labeled("Layer", Ui.Combo(new[] { "1", "2", "3" }, a.Layer - 1, i => { a.Layer = i + 1; refresh(); }, 80));
                    break;
                default: detail.Content = null; break;
            }
        }
        // Macros were removed from the app; an old binding that still uses one keeps showing it so nothing breaks.
        var kinds = System.Enum.GetValues<ActionKind>().Where(k => k != ActionKind.Macro || a.Kind == ActionKind.Macro).ToList();
        var kindNames = kinds.Select(k => k switch
        {
            ActionKind.Button => "Controller button(s)", ActionKind.Key => "Keyboard key(s)", ActionKind.MouseButton => "Mouse button",
            ActionKind.MouseWheel => "Mouse wheel", ActionKind.Layer => "Layer (while held)", ActionKind.LayerToggle => "Layer toggle",
            ActionKind.ProfileNext => "Next profile", ActionKind.ProfilePrev => "Previous profile", ActionKind.GyroToggle => "Gyro on/off",
            ActionKind.GyroCalibrate => "Gyro calibrate (hold still)", ActionKind.TurboToggle => "Turbo on/off", ActionKind.Overlay => "Quick menu (hold)",
            ActionKind.PrecisionToggle => "Sniper mode toggle", ActionKind.PrecisionHold => "Sniper mode (hold)",
            ActionKind.WeaponNext => "Next weapon", ActionKind.WeaponPrev => "Previous weapon",
            _ => Ui.Spaced(k.ToString()),
        }).ToList();
        var kind = Ui.Combo(kindNames, kinds.IndexOf(a.Kind), i => { a.Kind = kinds[i]; Fill(); refresh(); Ui.Changed?.Invoke(); });
        Fill();
        return Ui.Stack(Ui.Labeled("Action", kind), detail);
    }

    // ===================================================================== STICKS
    private readonly List<CurveView> _curves = new();
    public UIElement Sticks()
    {
        _curves.Clear();
        return Scroll(Ui.Stack(Ui.H1("Sticks"),
            Ui.Note("The Saber Plus JS13 Pro TMR sticks barely drift, so you can run a much smaller deadzone than stock. Use the Tester page to measure yours and auto-calibrate. " +
                    "For CoD, set the in-game deadzone to 0 so Spartan's settings are the only ones applied."),
            Ui.Card(AimAssistCard(), "Aim assist (Warzone / CoD)"),
            Wrap(StickCard("Left stick", P.LeftStick, true), StickCard("Right stick", P.RightStick, false), AimCard(), SniperCard(), WeaponsCard())));
    }

    private UIElement StickCard(string title, StickSettings s, bool left)
    {
        var curve = new CurveView { Settings = s, Margin = new Thickness(0, 6, 0, 6), Tag = left };
        _curves.Add(curve);
        void Redraw() => curve.InvalidateVisual();
        var custom = new StackPanel();
        void FillCustom()
        {
            custom.Children.Clear();
            if (s.Curve != CurveKind.Custom) return;
            for (int i = 0; i < 8; i++) { int k = i; custom.Children.Add(Ui.Slider($"Point {k + 1} ({(k + 1) * 12.5:0}%)", () => s.CustomCurve[k], v => { s.CustomCurve[k] = v; Redraw(); }, 0, 1, 0.01)); }
        }
        FillCustom();
        return Ui.Card(Ui.Stack(
            curve,
            Ui.Slider("Inner deadzone", () => s.InnerDeadzone, v => { s.InnerDeadzone = v; Redraw(); }, 0, 0.4, 0.005, "0.000"),
            Ui.Slider("Outer deadzone", () => s.OuterDeadzone, v => { s.OuterDeadzone = v; Redraw(); }, 0, 0.3, 0.005, "0.000", "Reach 100% before the physical edge."),
            Ui.Slider("Anti-deadzone", () => s.AntiDeadzone, v => { s.AntiDeadzone = v; Redraw(); }, 0, 0.4, 0.005, "0.000", "Cancels a game's built-in deadzone so tiny movements register."),
            Ui.Enum("Deadzone shape", () => s.Shape, v => s.Shape = v),
            Ui.Enum("Response curve", () => s.Curve, v => { s.Curve = v; FillCustom(); Redraw(); }),
            Ui.Slider("Exponent", () => s.Exponent, v => { s.Exponent = v; Redraw(); }, 0.3, 4, 0.05, "0.00", "For the Exponential curve."),
            custom,
            Ui.Slider("Sensitivity", () => s.Sensitivity, v => { s.Sensitivity = v; Redraw(); }, 0.3, 2.5, 0.01),
            Ui.Slider("Ramp-up time (s)", () => s.RampTime, v => s.RampTime = v, 0, 1, 0.01, "0.00", "Speed builds to full over this time after leaving centre. 0 = off."),
            Ui.Slider("Ramp start speed", () => s.RampStart, v => s.RampStart = v, 0.1, 1, 0.01, "0.00"),
            Ui.Enum("Outer gate", () => s.Gate, v => s.Gate = v),
            Ui.Slider("Anti-shake", () => s.AntiShake, v => s.AntiShake = v, 0, 10, 0.1, "0.0", "Smooths tiny jitter while keeping fast flicks sharp (One-Euro filter). 0 = off."),
            Ui.Slider("RC filter (Hz)", () => s.RcFilterHz, v => s.RcFilterHz = v, 0, 120, 1, "0", "Low-pass filter. Lower = smoother but laggier. 0 = off. 40-60 is subtle."),
            Wrap(Ui.Check("Snap-back guard", () => s.SnapbackGuard, v => s.SnapbackGuard = v, "Stops the stick bouncing past centre when released."),
                 Ui.Check("8-way", () => s.EightWay, v => s.EightWay = v), Ui.Check("Invert X", () => s.InvertX, v => s.InvertX = v),
                 Ui.Check("Invert Y", () => s.InvertY, v => s.InvertY = v), Ui.Check("Swap sticks", () => s.Swap, v => s.Swap = v)),
            Ui.Enum("Output as", () => s.Output, v => s.Output = v, null, v => v switch
            {
                StickOutput.Stick => "Stick", StickOutput.Wasd => "WASD keys", StickOutput.Arrows => "Arrow keys",
                StickOutput.Mouse => "Mouse", StickOutput.DPad => "D-pad", _ => "Off",
            }),
            Ui.Slider("Mouse speed (px/s)", () => s.MouseSpeed, v => s.MouseSpeed = v, 100, 5000, 50, "0"),
            Ui.Note($"Calibration: centre {s.CenterOffset}, range ×{s.RangeScale:0.000}"),
            Ui.Btn("Clear calibration", () => { s.CenterOffset = default; s.RangeScale = 1; Ui.Changed?.Invoke(); _win.Rebuild(); })), title);
    }

    public void TickSticks(Snapshot s)
    {
        foreach (var c in _curves) { c.Live = (c.Tag is true ? s.Raw.LeftStick : s.Raw.RightStick).Length; c.InvalidateVisual(); }
    }

    // ===================================================================== TRIGGERS
    private ProgressBar? _ltBar, _rtBar;
    public UIElement Triggers()
    {
        _ltBar = new ProgressBar { Height = 10, Maximum = 1, Foreground = Ui.Accent, Background = Ui.Panel2 };
        _rtBar = new ProgressBar { Height = 10, Maximum = 1, Foreground = Ui.Accent, Background = Ui.Panel2 };
        UIElement Card(string t, TriggerSettings s, ProgressBar bar) => Ui.Card(Ui.Stack(bar,
            Ui.Slider("Deadzone", () => s.Deadzone, v => s.Deadzone = v, 0, 0.5, 0.005, "0.000"),
            Ui.Slider("Full at", () => s.MaxAt, v => s.MaxAt = v, 0.1, 1, 0.01, "0.00", "Hair trigger: output reaches 100% at this point."),
            Ui.Enum("Curve", () => s.Curve, v => s.Curve = v, new[] { CurveKind.Linear, CurveKind.Exponential, CurveKind.Dynamic, CurveKind.Aggressive, CurveKind.Precise }),
            Ui.Slider("Exponent", () => s.Exponent, v => s.Exponent = v, 0.3, 4, 0.05),
            Ui.Slider("Click point", () => s.Threshold, v => s.Threshold = v, 0.01, 0.95, 0.01, "0.00", "When the trigger counts as a click (LT click / RT click)."),
            Ui.Check("Instant (0 or 100% at the click point)", () => s.Instant, v => s.Instant = v),
            Ui.Check("Rapid trigger (re-fire without full release)", () => s.Rapid, v => s.Rapid = v),
            Ui.Slider("Rapid distance", () => s.RapidDistance, v => s.RapidDistance = v, 0.01, 0.3, 0.005, "0.000")), t);
        return Scroll(Ui.Stack(Ui.H1("Triggers"),
            Ui.Note("The Saber Plus has a physical switch on each trigger: Hall (analog, 255 steps) or microswitch (short click). These settings work on top of the Hall mode. " +
                    "For shooters use Instant on RT; for racing leave it off and use a curve. " +
                    (_rt.Settings.AimOnBumpers ? "You aim with LB and fire with RB, so these trigger settings don't affect your aiming or shooting." : "")),
            Wrap(Card("Left trigger (LT)", P.LeftTrigger, _ltBar), Card("Right trigger (RT)", P.RightTrigger, _rtBar), HapticCard())));
    }
    public void TickTriggers(Snapshot s) { if (_ltBar != null) _ltBar.Value = s.Output.LeftTrigger; if (_rtBar != null) _rtBar.Value = s.Output.RightTrigger; }

    // ===================================================================== GYRO
    private TextBlock? _gyroLive;
    public UIElement Gyro()
    {
        var g = P.Gyro; var f = P.FlickStick;
        _gyroLive = Ui.Label("");
        var srcBtns = Buttons.Physical.ToList();
        return Scroll(Ui.Stack(Ui.H1("Gyro & flick stick"),
            Ui.Note("Windows can only read the gyro when the controller is in Switch mode (native gyro) or DS4 mode. In X-input mode the controller's own " +
                    "\"simulated gyro\" (set in the Leadjoy app) is the only option. Calibrate with the controller lying still on a desk."),
            Wrap(
                Ui.Card(Ui.Stack(
                    _gyroLive,
                    Ui.Enum("Gyro output", () => g.Output, v => g.Output = v, null, v => v switch
                    {
                        GyroOutput.Off => "Off", GyroOutput.RightStick => "Right stick (works in every game)", GyroOutput.LeftStick => "Left stick", _ => "Mouse (smoothest, needs mixed-input game)",
                    }),
                    Ui.Enum("Active", () => g.Activation, v => g.Activation = v, null, v => v switch
                    {
                        GyroActivation.Always => "Always", GyroActivation.WhileHeld => "While button held", GyroActivation.Toggle => "Toggle with button", _ => "Always, except while held (ratchet)",
                    }),
                    Ui.Labeled("Button", Ui.Combo(srcBtns.Select(Buttons.Label).ToList(), srcBtns.IndexOf(g.ActivationButton), i => { g.ActivationButton = srcBtns[i]; Ui.Changed?.Invoke(); })),
                    Ui.Enum("Space", () => g.Space, v => g.Space = v, null, v => v switch
                    {
                        GyroSpace.Player => "Player space (recommended)", GyroSpace.World => "World space", _ => "Local space (yaw axis)",
                    }),
                    Ui.Slider("Stick: full at (°/s)", () => g.StickFullScaleDps, v => g.StickFullScaleDps = v, 30, 720, 5, "0", "Turn speed that gives full stick. Lower = more sensitive."),
                    Ui.Slider("Stick anti-deadzone", () => g.StickAntiDeadzone, v => g.StickAntiDeadzone = v, 0, 0.4, 0.005, "0.000", "Match your game's deadzone so small motions register."),
                    Ui.Slider("Mouse: px per degree", () => g.MouseSensitivity, v => g.MouseSensitivity = v, 1, 60, 0.5, "0.0"),
                    Ui.Slider("Vertical scale", () => g.VerticalScale, v => g.VerticalScale = v, 0.2, 2, 0.05),
                    Wrap(Ui.Check("Invert X", () => g.InvertX, v => g.InvertX = v), Ui.Check("Invert Y", () => g.InvertY, v => g.InvertY = v),
                         Ui.Check("Add to stick (don't replace)", () => g.MixWithStick, v => g.MixWithStick = v))), "Gyro aim"),
                Ui.Card(Ui.Stack(
                    Ui.Slider("Deadzone (°/s)", () => g.Deadzone, v => g.Deadzone = v, 0, 5, 0.1, "0.0"),
                    Ui.Slider("Tightening (°/s)", () => g.Tightening, v => g.Tightening = v, 0, 15, 0.5, "0.0", "Shrinks tiny hand tremor smoothly."),
                    Ui.Slider("Smooth below (°/s)", () => g.SmoothBelow, v => g.SmoothBelow = v, 0, 20, 0.5, "0.0"),
                    Ui.Slider("Acceleration ×", () => g.AccelMultiplier, v => g.AccelMultiplier = v, 1, 4, 0.05),
                    Ui.Slider("Accel from (°/s)", () => g.LowSpeed, v => g.LowSpeed = v, 0, 200, 5, "0"),
                    Ui.Slider("Accel full at (°/s)", () => g.HighSpeed, v => g.HighSpeed = v, 20, 600, 5, "0"),
                    Ui.Slider("Gesture speed (°/s)", () => g.GestureThresholdDps, v => g.GestureThresholdDps = v, 80, 800, 10, "0", "Flick the controller to press Gyro Up/Down/Left/Right buttons (map them on the Buttons page)."),
                    Ui.Check("Auto-calibrate when resting", () => g.AutoCalibrate, v => g.AutoCalibrate = v),
                    Ui.Btn("Calibrate now (3 s, keep it still)", CalibrateGyro, true)), "Fine tuning"),
                Ui.Card(Ui.Stack(
                    Ui.Note("Right stick turns the camera to face where you point it, instantly; spinning around the edge keeps turning. Uses the mouse, so it needs a game that accepts mouse + controller. Pair with gyro for up/down."),
                    Ui.Check("Enable flick stick", () => f.Enabled, v => f.Enabled = v),
                    Ui.Slider("Pixels per 360°", () => f.PixelsPer360, v => f.PixelsPer360 = v, 500, 30000, 50, "0", "Measure: how many mouse pixels make a full turn in your game."),
                    Ui.Slider("Flick time (s)", () => f.FlickTime, v => f.FlickTime = v, 0.02, 0.4, 0.01),
                    Ui.Slider("Edge threshold", () => f.Threshold, v => f.Threshold = v, 0.5, 1, 0.01)), "Flick stick"))));
    }

    private async void CalibrateGyro()
    {
        _rt.Post(() => _rt.Engine.Gyro.BeginCalibration());
        _win.Notify("Calibrating gyro… keep the controller still");
        await Task.Delay(3000);
        _rt.Post(() =>
        {
            _rt.Engine.Gyro.EndCalibration();
            _rt.Active.Gyro.Bias = _rt.Engine.Gyro.Bias;
            _rt.Store.Save(_rt.Active);
            var bias = _rt.Engine.Gyro.Bias;
            _win.Dispatcher.InvokeAsync(() => { if (_win.EditingOf == _rt.Active.Name) _win.Editing.Gyro.Bias = bias; });
        });
        _win.Notify("Gyro calibrated");
    }

    public void TickGyro(Snapshot s)
    {
        if (_gyroLive == null) return;
        _gyroLive.Text = s.Raw.HasMotion
            ? $"Gyro °/s  pitch {s.Raw.Gyro.X,6:0.0}  yaw {s.Raw.Gyro.Y,6:0.0}  roll {s.Raw.Gyro.Z,6:0.0}\nAccel g  {s.Raw.Accel.X:0.00} {s.Raw.Accel.Y:0.00} {s.Raw.Accel.Z:0.00}   ·   turn {s.GyroRate.X:0} / {s.GyroRate.Y:0} °/s  {(s.GyroActive ? "● active" : "")}"
            : "No motion data in the current mode. Switch the controller to Switch mode (hold the mode combo from the manual) for native gyro.";
    }

    // ===================================================================== MACROS
    public UIElement Macros()
    {
        var list = new ListBox { MaxWidth = 520, HorizontalAlignment = HorizontalAlignment.Left, Width = 520, Height = 300, Background = Ui.Panel2, Foreground = Ui.Text, BorderBrush = Ui.Line };
        var host = new ContentControl();
        void Fill() { list.Items.Clear(); foreach (var m in P.Macros) list.Items.Add(m.Name); }
        void Show(Macro m)
        {
            var err = Ui.Note("");
            var script = Ui.Input(MacroScript.Format(m.Steps), t =>
            {
                var steps = MacroScript.Parse(t, out var errs);
                err.Text = errs.Count == 0 ? $"{steps.Count} steps saved." : string.Join("\n", errs);
                err.Foreground = errs.Count == 0 ? Ui.Accent2 : Ui.Bad;
                if (errs.Count == 0) m.Steps = steps;
            }, 420, multiline: true);
            host.Content = Ui.Stack(
                Ui.Labeled("Name", Ui.Input(m.Name, t => { if (t.Trim().Length > 0) { RenameMacro(m.Name, t.Trim()); m.Name = t.Trim(); Fill(); } })),
                Ui.Enum("Mode", () => m.Mode, v => m.Mode = v, null, v => v switch { MacroMode.Once => "Run once per press", MacroMode.WhileHeld => "Repeat while held", _ => "Toggle repeat on/off" }),
                script, err,
                Ui.Note("tap B 40 · press RB · release RB · wait 90 · key F 30 · keydown Shift · keyup Shift · stick R 0.5 -1 120\nButtons: A B X Y LB RB LS RS Back Start Guide DUp DDown DLeft DRight"));
        }
        list.SelectionChanged += (_, _) => { if (list.SelectedIndex >= 0 && list.SelectedIndex < P.Macros.Count) Show(P.Macros[list.SelectedIndex]); };
        Fill(); if (P.Macros.Count > 0) list.SelectedIndex = 0;
        return Scroll(Ui.Stack(Ui.H1("Macros"),
            Ui.Note("Up to 500 steps each. Assign a macro to any button on the Buttons page (Action → Macro). Note: many online games' rules ban macros and turbo in ranked play — use them where allowed."),
            Wrap(Ui.Card(Ui.Stack(list,
                    Ui.Btn("New macro", () => { var m = new Macro { Name = $"Macro {P.Macros.Count + 1}", Steps = MacroScript.Parse("tap A 40\nwait 60\ntap A 40", out _) }; P.Macros.Add(m); Fill(); list.SelectedIndex = P.Macros.Count - 1; Ui.Changed?.Invoke(); }, true),
                    Ui.Btn("Delete", () => { if (list.SelectedIndex >= 0) { P.Macros.RemoveAt(list.SelectedIndex); Fill(); host.Content = null; Ui.Changed?.Invoke(); } })), "Macros"),
                 Ui.Card(host, "Steps"))));
    }

    private void RenameMacro(string old, string nu)
    {
        foreach (var bm in P.Map.Values.Concat(P.Layers.SelectMany(l => l.Map.Values)))
            foreach (var a in new[] { bm.Tap, bm.Hold, bm.DoubleTap })
                if (a?.Macro == old) a.Macro = nu;
    }

    // ===================================================================== TESTER
    private StickTestView? _lv, _rv; private TextBlock? _testText;
    public UIElement Tester()
    {
        _lv = new StickTestView(); _rv = new StickTestView(); _testText = Ui.Label(""); _testText.FontFamily = new FontFamily("Consolas");
        _rt.Analyzing = true;
        return Scroll(Ui.Stack(Ui.H1("Tester & calibration"),
            Ui.Note("1) Leave both sticks alone for 3 seconds.  2) Roll each stick slowly around the edge 3-4 times.  3) Squeeze each trigger fully.  4) Press every button. Then apply."),
            Wrap(Ui.Card(_lv, "Left stick"), Ui.Card(_rv, "Right stick"), Ui.Card(_testText, "Results"), Ui.Card(TesterExtras(), "Latency and back buttons")),
            ReportRateCard(),
            Ui.Card(RecordCompare(), "Record and compare profiles"),
            Wrap(
                Ui.Btn("Reset test", () => { _rt.LeftAnalyzer.Reset(); _rt.RightAnalyzer.Reset(); _rt.LtAnalyzer.Reset(); _rt.RtAnalyzer.Reset(); _rt.Tester.Reset(); }),
                Ui.Btn("Apply suggested deadzones", ApplyDeadzones, true),
                Ui.Btn("Apply stick calibration", ApplyCalibration),
                Ui.Btn("Test rumble", _rt.TestRumble))));
    }

    private void ApplyDeadzones()
    {
        P.LeftStick.InnerDeadzone = _rt.LeftAnalyzer.SuggestedDeadzone();
        P.RightStick.InnerDeadzone = _rt.RightAnalyzer.SuggestedDeadzone();
        P.LeftTrigger.Deadzone = _rt.LtAnalyzer.SuggestedDeadzone; P.LeftTrigger.MaxAt = Math.Max(P.LeftTrigger.MaxAt > 0.9f ? _rt.LtAnalyzer.SuggestedMaxAt : P.LeftTrigger.MaxAt, 0.3f);
        P.RightTrigger.Deadzone = _rt.RtAnalyzer.SuggestedDeadzone; P.RightTrigger.MaxAt = Math.Max(P.RightTrigger.MaxAt > 0.9f ? _rt.RtAnalyzer.SuggestedMaxAt : P.RightTrigger.MaxAt, 0.3f);
        Ui.Changed?.Invoke(); _win.Notify($"Suggested deadzones set on \"{P.Name}\" — press Apply to use them");
    }

    private void ApplyCalibration()
    {
        if (_rt.LeftAnalyzer.Coverage < 0.6f || _rt.RightAnalyzer.Coverage < 0.6f) { _win.Notify("Roll both sticks around the edge a few more times first."); return; }
        (var lc, var ls) = _rt.LeftAnalyzer.Calibration(); (var rc, var rs) = _rt.RightAnalyzer.Calibration();
        P.LeftStick.CenterOffset = lc; P.LeftStick.RangeScale = ls; P.RightStick.CenterOffset = rc; P.RightStick.RangeScale = rs;
        Ui.Changed?.Invoke(); _win.Notify($"Calibration set on \"{P.Name}\" — press Apply to use it");
    }

    public void TickTester(Snapshot s)
    {
        if (_lv == null || _rv == null || _testText == null) return;
        _lv.Outline = _rt.LeftAnalyzer.Outline; _lv.Live = s.Raw.LeftStick; _lv.InvalidateVisual();
        _rv.Outline = _rt.RightAnalyzer.Outline; _rv.Live = s.Raw.RightStick; _rv.InvalidateVisual();
        string Stick(string n, Core.Diagnostics.StickAnalyzer a) =>
            $"{n}: circularity error {(float.IsNaN(a.CircularityErrorPercent()) ? "—" : a.CircularityErrorPercent().ToString("0.0") + "%")}  coverage {a.Coverage * 100:0}%\n" +
            $"    rest centre {a.RestCenter()}  → suggested deadzone {a.SuggestedDeadzone():0.000}\n";
        var presses = string.Join("  ", _rt.Tester.Presses.Select(kv => $"{Buttons.Label(kv.Key)}×{kv.Value}"));
        var bounces = _rt.Tester.Bounces.Count == 0 ? "none" : string.Join("  ", _rt.Tester.Bounces.Select(kv => $"{Buttons.Label(kv.Key)}×{kv.Value}"));
        _testText.Text = Stick("Left ", _rt.LeftAnalyzer) + Stick("Right", _rt.RightAnalyzer) +
            $"LT range {_rt.LtAnalyzer.Min:0.000}–{_rt.LtAnalyzer.Max:0.000}   RT range {_rt.RtAnalyzer.Min:0.000}–{_rt.RtAnalyzer.Max:0.000}\n" +
            $"Input updates: {s.InputHz:0}/s  (≈1000 wired/2.4G, ≈125 Bluetooth while moving)\n" +
            $"Presses: {presses}\nSwitch bounce (double-click faults): {bounces}";
        TickTesterExtras(s);
    }

    // ===================================================================== SETUP
    public UIElement Setup()
    {
        var st = _rt.Settings;
        var keyRows = new StackPanel();
        var learnTarget = new TextBlock { Foreground = Ui.Warn };
        _rt.Hook.AnyKey -= OnLearnKey;
        foreach (var b in new[] { Btn.P1, Btn.P2, Btn.M1, Btn.M2, Btn.P3, Btn.P4, Btn.C })
        {
            var bb = b;
            var box = Ui.Input(st.PaddleKeys.TryGetValue(b, out var vk) ? KeyNames.Name(vk) : "", t =>
            {
                var k = KeyNames.Parse(t);
                if (k.HasValue) st.PaddleKeys[bb] = k.Value; else st.PaddleKeys.Remove(bb);
                _rt.Hook.SetMap(st.PaddleKeys); st.Save();
            }, 120, app: true);
            keyRows.Children.Add(Ui.Labeled(Buttons.Label(b), Ui.Row(box, Ui.Btn("Learn", () => { _learnBox = box; _learnBtn = bb; learnTarget.Text = $"Press {Buttons.Label(bb)} on the controller now…"; }))));
        }
        _learnText = learnTarget;
        _rt.Hook.AnyKey += OnLearnKey;

        bool vigem = ViGEmPad.DriverAvailable();
        bool hidhide = HidHide.Installed;
        var hideLog = Ui.Note("");

        var voiceStatus = Ui.Note(_win.Voice?.Status ?? (st.VoiceEnabled ? "Starting…" : "Off"));
        var pttButtons = Buttons.Physical.Where(b => b is not (Btn.LTDigital or Btn.RTDigital or Btn.GyroUp or Btn.GyroDown or Btn.GyroLeft or Btn.GyroRight)).ToList();
        int ptt = Math.Max(0, pttButtons.IndexOf(Btn.P4));
        var launchCard = Ui.Card(Ui.Stack(
            Ui.Note("The Launch Warzone button checks your controller, closes other controller apps (if you say yes), fixes hiding, then starts Warzone through Battle.net."),
            Ui.Labeled("Battle.net launch code", Ui.Input(st.LaunchCode, v => { st.LaunchCode = v.Trim(); _win.MarkSettingsChanged(); }, 140, app: true)),
            Ui.Labeled("Battle.net.exe location", Ui.Input(st.BattleNetPath, v => { st.BattleNetPath = v.Trim().Trim('"'); _win.MarkSettingsChanged(); }, 360, app: true)),
            Ui.Note($"Found: {GameLauncher.FindBattleNet(st) ?? "not found — paste the path above"}. \"AUKS\" is Call of Duty HQ (Warzone); change it only if Battle.net opens the wrong game."),
            Ui.Row(Ui.Btn("Launch Warzone now", () => _win.LaunchWarzone(), primary: true))), "Launch Warzone");
        var voiceCard = Ui.Card(Ui.Stack(
            Ui.Check("Voice commands (offline)", () => st.VoiceEnabled, v => { voiceStatus.Text = _win.EnableVoice(v); }, app: true),
            Ui.Check("Speak replies (\"Battery 80 percent\")", () => st.VoiceSpeakReplies, v => { st.VoiceSpeakReplies = v; _win.MarkSettingsChanged(); }, app: true),
            voiceStatus,
            Ui.Labeled("Push-to-talk button", Ui.Combo(pttButtons.Select(Buttons.Label).ToList(), ptt, i => ptt = i, 260)),
            Ui.Btn("Use it for push-to-talk in every profile", () =>
            {
                var b = pttButtons[ptt];
                if (MessageBox.Show($"{Buttons.Label(b)} will stop doing what it does now and become push-to-talk in every profile. OK?", "Spartan Controller Pro", MessageBoxButton.OKCancel) != MessageBoxResult.OK) return;
                foreach (var prof in _rt.Store.Profiles) { prof.Map[b] = new ButtonMap { Tap = new ActionBinding { Kind = ActionKind.Voice } }; _rt.Store.Save(prof); }
                _win.EditProfile(_rt.Active); _win.Notify($"Hold {Buttons.Label(b)} and speak");
            }),
            Ui.Note("Say: " + string.Join(" · ", HiltRuntime.Commands)),
            Ui.Note("Uses Windows' built-in speech recognition — nothing leaves your PC. Needs a microphone (your headset mic works).")), "Voice commands");
        static string FirewallText() => Firewall.Allowed()
            ? (Firewall.OnPublicNetwork() ? "! Firewall OK, but Windows thinks this network is Public — set it to Private (Settings → Network & internet)." : "✔ Windows Firewall allows the phone app.")
            : "✖ Windows Firewall isn't set up for the phone app yet — press Allow (one Windows prompt).";
        var fwStatus = Ui.Note("Checking Windows Firewall…");
        void RefreshFw() => System.Threading.Tasks.Task.Run(FirewallText).ContinueWith(t => { try { fwStatus.Dispatcher.Invoke(() => fwStatus.Text = t.Result); } catch { } });
        RefreshFw();
        var phoneCard = Ui.Card(Ui.Stack(
            Ui.Note("Android app: download SpartanRemote.apk from the latest release (github.com/yzquierdo17-web/Hit/releases), open it on your phone and allow \"install unknown apps\" for your browser. It finds this PC on Wi-Fi by itself; enter the PIN below."),
            Ui.Note(st.RemoteEnabled ? $"Phone remote is ON · PIN {st.RemotePin} · type this in the app if Search finds nothing: " + string.Join("  or  ", RemoteServer.LanAddresses().Select(x => $"{x}:{st.RemotePort}")) : "Turn on the phone remote below first (Phone remote → Enable)."),
            fwStatus,
            Ui.Row(Ui.Btn("Allow through Windows Firewall", () => { fwStatus.Text = "Waiting for Windows permission…"; System.Threading.Tasks.Task.Run(Firewall.Allow).ContinueWith(t => { try { fwStatus.Dispatcher.Invoke(() => fwStatus.Text = t.Result); } catch { } }); }, primary: true),
                   Ui.Btn("Check", RefreshFw)),
            Ui.Note("Phone and PC must be on the same home network (not guest Wi-Fi or mobile data). If your network is set to Public in Windows, change it to Private."),
            Ui.Note("No Android? Open the same address in any phone browser.")), "Phone app");

        return Scroll(Ui.Stack(Ui.H1("Setup"),
            launchCard, voiceCard, phoneCard,
            Ui.Card(Ui.Stack(
                Ui.Check("Background checks (warn if Warzone could break)", () => st.Guardian, v => { st.Guardian = v; _win.MarkSettingsChanged(); }, app: true),
                Ui.Check("Fix hiding automatically when Spartan starts", () => st.AutoRepairAtStartup, v => { st.AutoRepairAtStartup = v; _win.MarkSettingsChanged(); }, app: true),
                Ui.Note("Every 30 seconds Spartan checks that games can't see your real controller and that no other controller app has started, and tells you over the game if something changes. Repairs only happen when Spartan starts, never mid-match, because Windows asks permission."),
                Ui.Check("Mini status widget", () => st.MiniWidget, v => _win.ToggleMini(v), app: true),
                Ui.Note("Always-on-top bar with connection, profile, battery and engine speed. Ctrl+Alt+M shows/hides it. Works over borderless/windowed games (Warzone: Display Mode → Fullscreen Borderless).")), "Protection & widget"),
            Wrap(
                Ui.Card(Ui.Stack(
                    Ui.Label($"ViGEmBus (virtual controller driver): {(vigem ? "✔ installed" : "✖ missing")}"),
                    Ui.Btn("Get ViGEmBus", () => Open("https://github.com/nefarius/ViGEmBus/releases/latest")),
                    Ui.Label($"HidHide (stops double input): {(hidhide ? "✔ installed" : "✖ not installed")}"),
                    Ui.Btn("Get HidHide", () => Open("https://github.com/nefarius/HidHide/releases/latest")),
                    Ui.Btn("Hide the real controller from games", () =>
                    {
                        var d = _rt.Source.Current;
                        hideLog.Text = d == null ? "Connect the controller first." : HidHide.HideController(d.Path);
                    }, hidhide),
                    hideLog,
                    Ui.Note("Without HidHide a game sees two controllers (your real controller and Spartan's virtual one). CoD usually reads both and inputs double up. " +
                            "Steam: turn OFF Steam Input for the game, or it will remap Spartan's pad again.")), "Drivers"),
                Ui.Card(Ui.Stack(
                    Ui.Note("X-input has no back/extra buttons, so the Saber Plus can't send them to Windows as gamepad buttons. Fix: in the Leadjoy PC app, set " +
                            "the two back buttons and two top buttons to keyboard keys F13–F16 (keys no real keyboard has). Spartan catches those keys, hides them, and turns them into real buttons you can map here."),
                    Ui.Check("Capture paddle keys", () => st.PaddleKeyCapture, v => { st.PaddleKeyCapture = v; if (v) _rt.Hook.Start(); else _rt.Hook.Dispose(); st.Save(); }, app: true),
                    keyRows, learnTarget), "Back & extra buttons"),
                Ui.Card(RemoteCard(), "Phone remote"),
                UpdatesCard(), BackupCard(), HotkeysCard(), OverlayCard(), DriftCard(),
                Ui.Card(Ui.Stack(
                    Ui.Btn("Run the setup wizard again", () => _win.Go("Welcome")),
                    Ui.Check("Start with Windows", () => st.StartWithWindows, v => { st.StartWithWindows = v; Startup.Set(v); st.Save(); }, app: true),
                    Ui.Check("Start minimised to tray", () => st.StartMinimized, v => { st.StartMinimized = v; st.Save(); }, app: true),
                    Ui.Check("Show overlay when profile changes", () => st.ShowOverlayOnSwitch, v => { st.ShowOverlayOnSwitch = v; st.Save(); }, app: true),
                    Ui.Check("Low battery warning", () => st.LowBatteryWarning, v => { st.LowBatteryWarning = v; st.Save(); }, app: true),
                    Ui.Check("1 ms timer (steadier 1000 Hz, restart to apply)", () => st.HighPrecisionTimer, v => { st.HighPrecisionTimer = v; st.Save(); }, app: true)), "App"),
                Ui.Card(Ui.Stack(
                    Ui.Note("• X-input — default, most compatible. No gyro to Windows.\n" +
                            "• Switch — hold the mode combo from the Leadjoy manual. Native 6-axis gyro reaches Spartan. Best for gyro aim.\n" +
                            "• DS4 — PlayStation mode; gyro + light bar. Good alternative.\n" +
                            "• D-input — hold X + Home while powering on.\n" +
                            "Wired and 2.4G (R10 dongle) run at 1000 Hz; Bluetooth at 125 Hz. Use wired or 2.4G for shooters.\n" +
                            "Profiles stored on the controller and firmware updates still use the official Leadjoy app — Spartan works on top of whatever the controller sends.")), "Controller modes"))));
    }

    private TextBox? _learnBox; private Btn _learnBtn = Btn.None; private TextBlock? _learnText;
    private void OnLearnKey(ushort vk, bool down)
    {
        if (!down || _learnBtn == Btn.None) return;
        var b = _learnBtn; _learnBtn = Btn.None;
        _win.Dispatcher.InvokeAsync(() =>
        {
            _rt.Settings.PaddleKeys[b] = vk; _rt.Hook.SetMap(_rt.Settings.PaddleKeys); _rt.Settings.Save();
            if (_learnBox != null) _learnBox.Text = KeyNames.Name(vk);
            if (_learnText != null) _learnText.Text = $"{Buttons.Label(b)} = {KeyNames.Name(vk)} ✔";
        });
    }

    private static void Open(string url) { try { Process.Start(new ProcessStartInfo(url) { UseShellExecute = true }); } catch { } }

    // ===================================================================== HID LAB
    public UIElement Lab()
    {
        var list = new ListBox { Height = 260, Background = Ui.Panel2, Foreground = Ui.Text, BorderBrush = Ui.Line, FontFamily = new FontFamily("Consolas"), FontSize = 11 };
        var output = Ui.Note("");
        List<HidDevice> devs = new();
        void Refresh()
        {
            devs = HidProbe.Enumerate().OrderByDescending(d => d.Product.Contains("Leadjoy", StringComparison.OrdinalIgnoreCase) || d.Maker.Contains("Leadjoy", StringComparison.OrdinalIgnoreCase))
                .ThenBy(d => d.UsagePage == 1 && (d.Usage == 6 || d.Usage == 2)).ToList(); // push keyboards/mice down
            list.Items.Clear(); foreach (var d in devs) list.Items.Add(d.ToString());
        }
        Refresh();
        HidDevice? Sel() => list.SelectedIndex >= 0 ? devs[list.SelectedIndex] : null;
        string LogDir() { var d = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Hilt", "hid-logs"); Directory.CreateDirectory(d); return d; }

        return Scroll(Ui.Stack(Ui.H1("HID lab"),
            Ui.Note("For tinkering: see every interface the Saber Plus / R10 dongle exposes, and record raw reports. Read-only — Spartan never writes to the controller here. " +
                    "Vendor-specific interfaces (page FF00+) are where the Leadjoy app sends settings. See docs/PROTOCOL.md for the reverse-engineering workflow."),
            Ui.Card(list, "HID interfaces"),
            Wrap(
                Ui.Btn("Refresh", Refresh),
                Ui.Btn("Capture 10 s", async () =>
                {
                    if (Sel() is not { } d) return;
                    output.Text = "Capturing… move sticks / press buttons";
                    var file = Path.Combine(LogDir(), $"capture-{d.Vid:X4}-{d.Pid:X4}-{DateTime.Now:yyyyMMdd-HHmmss}.txt");
                    output.Text = await HidProbe.Capture(d, 10, file);
                }, true),
                Ui.Btn("Read feature reports", () =>
                {
                    if (Sel() is not { } d) return;
                    var res = HidProbe.ProbeFeatures(d);
                    var file = Path.Combine(LogDir(), $"features-{d.Vid:X4}-{d.Pid:X4}-{DateTime.Now:yyyyMMdd-HHmmss}.txt");
                    File.WriteAllLines(file, res.Select(r => $"id {r.id:X2}: {HidProbe.Hex(r.data, r.data.Length)}"));
                    output.Text = $"{res.Count} feature reports answered → {file}";
                }),
                Ui.Btn("Open logs", () => Process.Start("explorer.exe", LogDir()))),
            output,
            Ui.Card(DiffCard(LogDir), "Compare two captures")));
    }
}
