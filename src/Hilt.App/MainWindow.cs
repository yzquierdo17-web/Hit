using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using Hilt.Core.Engine;
using Hilt.Platform;
using Forms = System.Windows.Forms;

namespace Hilt.App;

public sealed class MainWindow : Window
{
    private readonly HiltRuntime _rt;
    private readonly Pages _pages;
    private readonly ListBox _nav;
    private readonly ContentControl _content = new();
    private readonly DispatcherTimer _fast, _slow;
    private StickyHud? _hud; private int _hudTick;   // created lazily: the first window made must be the main window
    private Overlay _overlay = null!;   // created in the constructor, after this window, so this stays the app's main window
    private Forms.NotifyIcon? _tray;
    private bool _exiting;
    private string _page = "Dashboard";
    public readonly List<string> Notices = new();
    public readonly Hilt.Core.Profiles.ProfileHistory History = new();
    private bool _menuShown;

    private static readonly (string Section, string[] Pages)[] NavGroups =
    {
        ("Overview", new[] { "Dashboard", "Welcome" }),
        ("Aim", new[] { "AI Tuner", "Aim", "Pro Tuner", "Trainer", "Reports" }),
        ("Controller", new[] { "Profiles", "Buttons", "Sticks", "Triggers", "Gyro" }),
        ("Tools", new[] { "Controller setup", "Controller health", "Tester", "Mouse", "Audio", "Setup", "HID lab" }),
    };
    private static readonly string[] PageNames = NavGroups.SelectMany(g => g.Pages).ToArray();

    // Segoe MDL2 Assets / Fluent icon glyphs for the sidebar
    private static readonly Dictionary<string, string> Icons = new()
    {
        ["Welcome"] = "\uE8BC", ["Dashboard"] = "\uE7FC", ["Aim"] = "\uE1D3", ["Profiles"] = "\uE77B", ["Buttons"] = "\uE765",
        ["Sticks"] = "\uE7C9", ["Triggers"] = "\uE945", ["Gyro"] = "\uE7AD", ["Macros"] = "\uE8E9", ["Tester"] = "\uE9D9",
        ["Setup"] = "\uE713", ["HID lab"] = "\uE9F5", ["AI Tuner"] = "\uE99A", ["Controller setup"] = "\uE710", ["Controller health"] = "\uE95E", ["Pro Tuner"] = "\uE71C", ["Trainer"] = "\uE916", ["Reports"] = "\uE9D2", ["Audio"] = "\uE7F5", ["Mouse"] = "\uE962",
    };

    private readonly bool _selfTest;

    public MainWindow(HiltRuntime rt, bool selfTest = false)
    {
        _selfTest = selfTest;
        _rt = rt;
        _pages = new Pages(rt, this);
        _overlay = new Overlay();
        SourceInitialized += (_, _) => Taskbar.EnsureButton(this);
        Title = "Spartan Controller Pro";
        if (AppIcon.WindowIcon() is { } ico) Icon = ico;
        Width = 1280; Height = 860; MinWidth = 960; MinHeight = 640;
        Background = MakeBackdrop(); Foreground = Ui.Text;
        FontFamily = new FontFamily("Segoe UI Variable Text, Segoe UI");
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        Theme.DarkTitleBar(this);

        _nav = new ListBox { Background = Brushes.Transparent, BorderThickness = new Thickness(0), Padding = new Thickness(10, 4, 10, 8), FontSize = 13.5 };
        ScrollViewer.SetVerticalScrollBarVisibility(_nav, ScrollBarVisibility.Hidden);
        ScrollViewer.SetHorizontalScrollBarVisibility(_nav, ScrollBarVisibility.Disabled);
        var navStyle = Theme.Get("NavItem");
        foreach (var (section, pages) in NavGroups)
        {
            _nav.Items.Add(new ListBoxItem
            {
                Content = new TextBlock { Text = section.ToUpperInvariant(), FontSize = 10.5, FontWeight = FontWeights.SemiBold, Foreground = Ui.Faint },
                IsEnabled = false, Focusable = false, IsHitTestVisible = false, Padding = new Thickness(12, 9, 0, 3), Background = Brushes.Transparent,
                Template = HeaderTemplate(),
            });
            foreach (var n in pages)
            {
                var row = new StackPanel { Orientation = Orientation.Horizontal };
                row.Children.Add(new TextBlock { Text = Icons.GetValueOrDefault(n, "\uE8A5"), FontFamily = new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets"), FontSize = 15, Width = 28, VerticalAlignment = VerticalAlignment.Center });
                row.Children.Add(new TextBlock { Text = n, VerticalAlignment = VerticalAlignment.Center });
                var item = new ListBoxItem { Content = row, Tag = n };
                if (navStyle != null) item.Style = navStyle; else item.Padding = new Thickness(12, 7, 12, 7);
                _nav.Items.Add(item);
            }
        }
        _nav.SelectionChanged += (_, _) => { if (_nav.SelectedItem is ListBoxItem { Tag: string n }) { _page = n; Rebuild(); } };

        // Brand: a small logo mark + wordmark, no glow.
        FrameworkElement mark = AppIcon.Image(34) is { } logo
            ? new System.Windows.Controls.Image { Source = logo, Width = 34, Height = 34, VerticalAlignment = VerticalAlignment.Center }
            : new Border
            {
                Width = 34, Height = 34, CornerRadius = new CornerRadius(8), Background = Ui.Saber, VerticalAlignment = VerticalAlignment.Center,
                Child = new TextBlock { Text = "S", Foreground = Brushes.White, FontWeight = FontWeights.Bold, FontSize = 17, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center },
            };
        var words = new StackPanel { Margin = new Thickness(11, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
        words.Children.Add(new TextBlock { Text = "Spartan", FontSize = 17, FontWeight = FontWeights.SemiBold, Foreground = Ui.Text });
        words.Children.Add(new TextBlock { Text = "Controller Pro", FontSize = 11, Foreground = Ui.Faint });
        var head = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(20, 18, 16, 6) };
        head.Children.Add(mark); head.Children.Add(words);

        // Footer: live connection status, always visible.
        _statusDot = new System.Windows.Shapes.Ellipse { Width = 8, Height = 8, Fill = Ui.Faint, Margin = new Thickness(0, 0, 9, 0), VerticalAlignment = VerticalAlignment.Center };
        _statusMain = new TextBlock { Text = "Starting…", Foreground = Ui.Text, FontSize = 12.5, FontWeight = FontWeights.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis };
        _statusSub = new TextBlock { Text = "", Foreground = Ui.Faint, FontSize = 11.5, TextTrimming = TextTrimming.CharacterEllipsis };
        var statusText = new StackPanel(); statusText.Children.Add(_statusMain); statusText.Children.Add(_statusSub);
        var statusRow = new DockPanel(); DockPanel.SetDock(_statusDot, Dock.Left); statusRow.Children.Add(_statusDot); statusRow.Children.Add(statusText);
        var foot = new Border
        {
            Margin = new Thickness(12, 4, 12, 12), Padding = new Thickness(12, 9, 12, 10), CornerRadius = new CornerRadius(6),
            Background = Ui.Panel, BorderBrush = Ui.Line, BorderThickness = new Thickness(1), Child = statusRow,
            ToolTip = "Controller and virtual pad status. Click for the full health check.", Cursor = System.Windows.Input.Cursors.Hand,
        };
        foot.MouseLeftButtonUp += (_, _) => Go("Dashboard");

        var search = BuildSearch();
        var left = new DockPanel { Background = Ui.Hex("#0C0D11"), Width = 236 };
        DockPanel.SetDock(head, Dock.Top); left.Children.Add(head);
        DockPanel.SetDock(search, Dock.Top); left.Children.Add(search);
        DockPanel.SetDock(foot, Dock.Bottom); left.Children.Add(foot);
        left.Children.Add(_nav);
        var leftWrap = new Border { BorderBrush = Ui.Line, BorderThickness = new Thickness(0, 0, 1, 0), Child = left };

        var root = new DockPanel();
        DockPanel.SetDock(leftWrap, Dock.Left);
        root.Children.Add(leftWrap);
        var bar = BuildApplyBar();
        DockPanel.SetDock(bar, Dock.Bottom);
        root.Children.Add(bar);
        root.Children.Add(_content);
        Content = root;

        Ui.Changed = OnEdited;
        _rt.Notice += n => Dispatcher.InvokeAsync(() => Notify(n));
        _rt.LaunchRequested += () => Dispatcher.InvokeAsync(() => LaunchWarzone(remote: true));
        _rt.EngineEvent += e =>
        {
            if (e == Hilt.Core.Engine.EngineEvent.VoiceStart) Dispatcher.InvokeAsync(() => Voice?.Listen(true));
            else if (e == Hilt.Core.Engine.EngineEvent.VoiceStop) Dispatcher.InvokeAsync(() => Voice?.Listen(false));
        };
        if (rt.Settings.VoiceEnabled && !selfTest) EnableVoice(true);
        _rt.NewController += d => Dispatcher.InvokeAsync(() =>
        {
            if (_selfTest) return;
            var kind = Hilt.Core.Features.ControllerKey.Kind(d);
            Alert($"Spartan check: new controller — {kind}. Open Controller setup to get it ready (profile, calibration, hiding).");
            if (IsVisible && WindowState != WindowState.Minimized) Go("Controller setup");
        });
        _rt.ProfileChanged += () => Dispatcher.InvokeAsync(() =>
        {
            // Follow the active profile only when nothing is waiting to be applied.
            if (!Pending && EditingOf != _rt.Active.Name) { BeginEdit(_rt.Active); if (IsSettingsPage) Rebuild(); }
            else if (_page == "Dashboard") Rebuild();
            RefreshTray(); UpdateBar();
            ApplyProfileAudio();
        });
        BeginEdit(_rt.Active);
        _rt.Report += r => Dispatcher.InvokeAsync(() =>
        {
            if (_rt.Settings.AiAfterMatch)
                try
                {
                    var plan = Hilt.Core.Features.OfflineTuner.AfterMatch(r, Hilt.Core.Features.ReportStore.Load(), _rt.Active);
                    Pages.PendingMatchPlan = plan;
                    if (plan != null) Notify("AI suggestion after this match: " + plan.Reply + " — see Reports");
                }
                catch { }
        });
        _rt.Report += r => Dispatcher.InvokeAsync(() => { if (_page == "Reports") Rebuild(); string coach = "";
            try { coach = Hilt.Core.Features.SessionCoach.Compare(r, Hilt.Core.Features.ReportStore.Load()).FirstOrDefault() ?? ""; } catch { }
            _tray?.ShowBalloonTip(5000, "Spartan match report", coach.Length > 0 && !coach.StartsWith("Play") ? coach + "\n" + r.Summary : r.Summary, Forms.ToolTipIcon.None); });
        if (!selfTest)
        {
            RegisterHotkeys();
            Dispatcher.InvokeAsync(StartupChecks, DispatcherPriority.ApplicationIdle);
        }
        KeyDown += (_, e) =>
        {
            if (e.Key == System.Windows.Input.Key.S && System.Windows.Input.Keyboard.Modifiers == System.Windows.Input.ModifierKeys.Control) { Apply(); e.Handled = true; }
            if (e.Key == System.Windows.Input.Key.F && System.Windows.Input.Keyboard.Modifiers == System.Windows.Input.ModifierKeys.Control) { _searchBox.Focus(); _searchBox.SelectAll(); e.Handled = true; }
        };

        _fast = new DispatcherTimer(DispatcherPriority.Render) { Interval = TimeSpan.FromMilliseconds(16) };
        _fast.Tick += (_, _) => TickFast();
        _slow = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        _slow.Tick += (_, _) => TickSlow();
        _fast.Start(); _slow.Start();

        if (!selfTest) SetupTray();
        _mini = new MiniWidget(rt, ShowMain);
        if (rt.Settings.MiniWidget && !selfTest) { _mini.Show(); _mini.Update(); }
        if (!selfTest) { var once = new DispatcherTimer { Interval = TimeSpan.FromSeconds(4) }; once.Tick += (_, _) => { once.Stop(); Guard(startup: true); }; once.Start(); }
        Go(rt.Settings.FirstRunDone ? "Dashboard" : "Welcome");
        UpdateStatusFooter();
        Closing += (_, e) => { if (!_exiting) { e.Cancel = true; Hide(); _tray?.ShowBalloonTip(1500, "Spartan Controller Pro", "Still running in the tray.", Forms.ToolTipIcon.None); } };
    }

    public void Rebuild()
    {
        if (_page != "Tester") _rt.Analyzing = false;
        if (_page != "Pro Tuner" && _page != "Controller setup") _pages.LeaveTuner();
        _content.Content = BuildPage(_page);
    }

    private UIElement? BuildPage(string page)
    {
        return page switch
        {
            "Welcome" => _pages.Welcome(),
            "Dashboard" => _pages.Dashboard(),
            "Aim" => _pages.AimPage(),
            "AI Tuner" => _pages.AiPage(),
            "Pro Tuner" => _pages.TunerPage(),
            "Controller setup" => _pages.ControllerSetupPage(),
            "Controller health" => _pages.HealthPage(),
            "Trainer" => _pages.TrainerPage(),
            "Reports" => _pages.ReportsPage(),
            "Audio" => _pages.AudioPage(),
            "Profiles" => _pages.Profiles(),
            "Buttons" => _pages.ButtonsPage(),
            "Sticks" => _pages.Sticks(),
            "Triggers" => _pages.Triggers(),
            "Gyro" => _pages.Gyro(),
            "Macros" => _pages.Macros(),
            "Tester" => _pages.Tester(),
            "Setup" => _pages.Setup(),
            "HID lab" => _pages.Lab(),
            "Mouse" => _pages.MousePage(),
            _ => null,
        };
    }

    /// <summary>Self-test: run the per-frame and slow UI updates once, as if the app were running.</summary>
    public void TestTicks() { TickFast(true); TickSlow(); }
    public static IReadOnlyList<string> AllPages => PageNames;
    public string CurrentPage => _page;

    private void TickFast() => TickFast(false);
    private void TickFast(bool force)
    {
        var s = _rt.Snapshot;
        if (++_hudTick % 6 == 0)
        {
            if (_hud != null || _rt.Settings.StickyHud) { try { (_hud ??= new StickyHud()).Update(_rt, s); } catch { } }
            try { if (_mini.IsVisible) _mini.UpdateWeapon(); } catch { }
        }
        // In-game quick menu (hold Home) lives in the overlay, even when this window is hidden.
        if (s.Menu != null) { _overlay.Show(s.Menu); _menuShown = true; }
        else if (_menuShown) { _menuShown = false; _overlay.Flash("Closed", 0.6); }
        if (!IsVisible && !force) return;
        switch (_page)
        {
            case "Dashboard": _pages.Tick(s); break;
            case "Sticks": _pages.TickSticks(s); break;
            case "Triggers": _pages.TickTriggers(s); break;
            case "Gyro": _pages.TickGyro(s); break;
            case "Tester": _pages.TickTester(s); break;
            case "Welcome": _pages.TickWelcome(s); break;
            case "Aim": _pages.TickAim(s); break;
            case "Trainer": _pages.TickTrainer(s); break;
            case "Pro Tuner": _pages.TickTuner(s); break;
            case "Controller setup": _pages.TickTuner(s); break;
            case "Reports": _pages.TickReports(s); break;
        }
    }

    private void TickSlow()
    {
        try { UpdateStatusFooter(); } catch { }
        try { if (_mini.IsVisible) _mini.Update(); } catch { }
        if (!_selfTest && _rt.Settings.Guardian && DateTime.UtcNow >= _guardNext) { _guardNext = DateTime.UtcNow.AddSeconds(30); Guard(startup: false); }
        if (_rt.Dirty)
        {
            // The quick menu or the phone remote changed the active profile.
            _rt.Dirty = false;
            try { _rt.Store.Save(_rt.Active); _rt.Settings.Save(); } catch (Exception e) { Notify("Save failed: " + e.Message); }
            if (!Pending && EditingOf == _rt.Active.Name) { BeginEdit(_rt.Active); if (IsSettingsPage) Rebuild(); }
        }
        if (_settingsDirty) { _settingsDirty = false; try { _rt.Settings.Save(); } catch { } }
        if (_page == "Dashboard") _pages.TickSlow();
        if (_rt.Settings.AutoBackup && (DateTime.UtcNow >= _backupDue || DateTime.UtcNow - _rt.Settings.LastBackupUtc > TimeSpan.FromDays(1)))
        {
            _backupDue = DateTime.MaxValue;
            try { BackupNow(); } catch { }
        }
        if (_tray != null)
        {
            var s = _rt.Snapshot; var b = _rt.Battery;
            var text = $"Spartan · {s.Profile}" + (s.Connected ? (b.Percent >= 0 ? $" · {b.Percent}%" : " · connected") : " · no controller");
            _tray.Text = text.Length > 63 ? text[..63] : text;
        }
    }

    // ------------------------------------------------------------------ editing + Apply
    /// <summary>The copy of a profile you're editing. Nothing reaches the controller until Apply.</summary>
    public Hilt.Core.Model.Profile Editing { get; private set; } = new();
    /// <summary>Name of the saved profile that Editing is a copy of.</summary>
    public string EditingOf { get; private set; } = "";
    public bool Pending { get; private set; }
    private bool _settingsDirty;
    private TextBlock? _barText; private Button? _applyBtn, _discardBtn;
    private bool IsSettingsPage => _page is "Aim" or "Profiles" or "Buttons" or "Sticks" or "Triggers" or "Gyro" or "Dashboard" or "Pro Tuner";

    private static Hilt.Core.Model.Profile Clone(Hilt.Core.Model.Profile p) =>
        Hilt.Core.Profiles.ProfileStore.Deserialize(Hilt.Core.Profiles.ProfileStore.Serialize(p))!;

    public void BeginEdit(Hilt.Core.Model.Profile stored)
    {
        Editing = Clone(stored); EditingOf = stored.Name; Pending = false;
        History.Clear(); History.MarkSaved(stored);
        UpdateBar();
    }

    /// <summary>Ask before throwing away unapplied edits. Returns false if the user wants to keep editing.</summary>
    public bool ConfirmLeaveEdits()
    {
        if (!Pending) return true;
        var r = MessageBox.Show($"Apply your changes to \"{EditingOf}\" first?", "Spartan Controller Pro", MessageBoxButton.YesNoCancel);
        if (r == MessageBoxResult.Cancel) return false;
        if (r == MessageBoxResult.Yes) Apply(); else Pending = false;
        return true;
    }

    public void EditProfile(Hilt.Core.Model.Profile stored)
    {
        if (!ConfirmLeaveEdits()) return;
        BeginEdit(stored); Rebuild();
    }

    private void OnEdited()
    {
        Pending = true;
        if (_rt.Settings.LiveApply) Apply(quiet: true); else UpdateBar();
    }

    public void MarkSettingsChanged() => _settingsDirty = true;

    public void Apply(bool quiet = false)
    {
        if (!Pending) { if (!quiet) Notify("Nothing to apply"); return; }
        var stored = _rt.Store.Profiles.FirstOrDefault(p => p.Name == EditingOf);
        var nu = Clone(Editing);
        if (nu.Name != EditingOf && _rt.Store.Profiles.Any(p => p.Name == nu.Name)) { Notify($"A profile called \"{nu.Name}\" already exists"); return; }
        if (stored != null) History.PushJson(Hilt.Core.Profiles.ProfileStore.Serialize(stored));
        bool wasActive = stored != null && stored == _rt.Active;
        try { nu = stored != null ? _rt.Store.Replace(stored, nu) : AddNew(nu); }
        catch (Exception e) { Notify("Couldn't save: " + e.Message); return; }
        EditingOf = nu.Name; Pending = false;
        _backupDue = DateTime.UtcNow.AddMinutes(1);
        if (wasActive) _rt.SwitchProfile(nu, false);
        RefreshTray(); UpdateBar();
        if (!quiet) Notify(wasActive ? $"Applied to \"{nu.Name}\" — live on the controller now" : $"Saved \"{nu.Name}\" (not the active profile)");
    }

    private Hilt.Core.Model.Profile AddNew(Hilt.Core.Model.Profile p) { _rt.Store.Profiles.Add(p); _rt.Store.Save(p); return p; }

    public void Discard()
    {
        var stored = _rt.Store.Profiles.FirstOrDefault(p => p.Name == EditingOf) ?? _rt.Active;
        BeginEdit(stored); Rebuild(); Notify("Changes discarded");
    }

    /// <summary>Undo the last Apply (restores the previous saved version).</summary>
    public void UndoApply()
    {
        var prev = History.Undo();
        if (prev == null) { Notify("Nothing to undo"); return; }
        var keep = History;
        Editing = prev; Editing.Name = EditingOf; Pending = true;
        Apply(quiet: true);
        // Apply pushed the version we just replaced; drop it so repeated undo walks backwards.
        keep.Undo();
        Rebuild(); Notify("Undone");
    }

    public void RevertToOpened()
    {
        var r = History.Revert(); if (r == null) return;
        Editing = r; Editing.Name = EditingOf; Pending = true; Apply(quiet: true); Rebuild(); Notify("Reverted");
    }

    private Border BuildApplyBar()
    {
        _barText = new TextBlock { Foreground = Ui.Text, VerticalAlignment = VerticalAlignment.Center, FontSize = 13 };
        _applyBtn = Ui.Btn("Apply", () => Apply(), primary: true);
        _discardBtn = Ui.Btn("Discard", Discard);
        var live = Ui.Check("Apply instantly", () => _rt.Settings.LiveApply, v => { _rt.Settings.LiveApply = v; _settingsDirty = true; if (v) Apply(quiet: true); }, app: true);
        live.VerticalAlignment = VerticalAlignment.Center;
        var dock = new DockPanel { LastChildFill = true };
        var right = new StackPanel { Orientation = Orientation.Horizontal };
        right.Children.Add(live); right.Children.Add(_discardBtn); right.Children.Add(_applyBtn);
        DockPanel.SetDock(right, Dock.Right);
        dock.Children.Add(right); dock.Children.Add(_barText);
        return new Border { Background = Ui.Panel, BorderBrush = Ui.Line, BorderThickness = new Thickness(0, 1, 0, 0), Padding = new Thickness(32, 8, 20, 8), Child = dock };
    }

    private void UpdateBar()
    {
        if (_barText == null || _applyBtn == null || _discardBtn == null) return;
        bool active = EditingOf == _rt.Active.Name;
        _barText.Text = Pending
            ? $"● Unapplied changes to \"{EditingOf}\"  ·  Ctrl+S or Apply to send them to the controller"
            : $"Editing \"{EditingOf}\"{(active ? " (active)" : $"  ·  active: {_rt.Active.Name}")}  ·  all changes applied";
        _barText.Foreground = Pending ? Ui.Warn : Ui.Dim;
        _applyBtn.IsEnabled = Pending; _discardBtn.IsEnabled = Pending;
    }

    /// <summary>Near-black background with a barely-there lift at the top.</summary>
    private static Brush MakeBackdrop()
    {
        var g = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(0, 1) };
        g.GradientStops.Add(new GradientStop(Color.FromRgb(0x13, 0x13, 0x1B), 0));
        g.GradientStops.Add(new GradientStop(Color.FromRgb(0x0F, 0x10, 0x15), 0.35));
        g.Freeze(); return g;
    }

    // ------------------------------------------------------------------ v1.4 services
    private DateTime _backupDue = DateTime.MaxValue;

    public string BackupNow()
    {
        try
        {
            var file = Hilt.Core.Features.Backups.Create(_rt.Store.Folder, Hilt.Core.Model.AppSettings.FilePath, _rt.Settings.BackupFolder);
            _rt.Settings.LastBackupUtc = DateTime.UtcNow; _settingsDirty = true;
            return $"Backed up to {file}";
        }
        catch (Exception e) { return "Backup failed: " + e.Message; }
    }

    private string? _lastAudio;
    private void ApplyProfileAudio()
    {
        var want = _rt.Active.AudioPreset;
        if (want == null || want == _lastAudio || !EqualizerApo.Installed) return;
        var preset = Hilt.Core.Features.AudioPresets.All().FirstOrDefault(p => p.Name == want);
        if (preset == null) return;
        preset.FootstepBoost = _rt.Settings.AudioFootstepBoost; preset.BassCut = _rt.Settings.AudioBassCut;
        var (ok, _, msg) = EqualizerApo.Apply(preset);
        if (ok) { _lastAudio = want; Notify(msg); }
    }

    private async void StartupChecks()
    {
        var st = _rt.Settings;
        if (!st.AutoUpdateCheck || DateTime.UtcNow - st.LastUpdateCheckUtc < TimeSpan.FromHours(20)) return;
        try
        {
            var rel = await Updater.CheckAsync(Updater.Current);
            st.LastUpdateCheckUtc = DateTime.UtcNow; _settingsDirty = true;
            if (rel != null && rel.Tag != st.SkippedVersion)
            {
                Notify($"Spartan {rel.Tag} is available — Setup → Updates");
                _tray?.ShowBalloonTip(5000, "Spartan update", $"Version {rel.Tag} is ready. Open Spartan → Setup → Updates.", Forms.ToolTipIcon.None);
            }
        }
        catch { /* offline — try again tomorrow */ }
    }

    // Global hotkeys (Ctrl+Alt+…) that work while a game has focus
    [System.Runtime.InteropServices.DllImport("user32.dll")] private static extern bool RegisterHotKey(IntPtr hWnd, int id, uint mods, uint vk);
    [System.Runtime.InteropServices.DllImport("user32.dll")] private static extern bool UnregisterHotKey(IntPtr hWnd, int id);
    private System.Windows.Interop.HwndSource? _hwnd;
    private static readonly (int id, uint vk)[] HotkeyMap = { (1, 0x21), (2, 0x22), (3, 0x47), (4, 0x50), (5, 0x54), (6, 0x4F), (7, 0x48), (8, 0x45), (9, 0x57), (10, 0x4D) };

    public void RegisterHotkeys()
    {
        var h = new System.Windows.Interop.WindowInteropHelper(this).EnsureHandle();
        if (_hwnd == null) { _hwnd = System.Windows.Interop.HwndSource.FromHwnd(h); _hwnd?.AddHook(HotkeyHook); }
        foreach (var (id, _) in HotkeyMap) UnregisterHotKey(h, id);
        if (!_rt.Settings.HotkeysEnabled) return;
        int failed = 0;
        foreach (var (id, vk) in HotkeyMap) if (!RegisterHotKey(h, id, 0x0001 | 0x0002 | 0x4000, vk)) failed++;
        if (failed > 0) Notify($"{failed} shortcut(s) are already used by another app");
    }

    private IntPtr HotkeyHook(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg != 0x0312) return IntPtr.Zero;
        handled = true;
        switch (wParam.ToInt32())
        {
            case 1: case 2:
            {
                var list = _rt.Store.Profiles; if (list.Count == 0) break;
                int i = (list.IndexOf(_rt.Active) + (wParam.ToInt32() == 1 ? 1 : -1) + list.Count) % list.Count;
                _rt.SelectProfile(list[i]); break;
            }
            case 3: _rt.Post(() => _rt.Engine.GyroUserEnabled = !_rt.Engine.GyroUserEnabled); Notify("Gyro toggled"); break;
            case 4: _rt.Post(() => _rt.Engine.PrecisionOn = !_rt.Engine.PrecisionOn); Notify("Sniper mode toggled"); break;
            case 5: _rt.Post(() => _rt.Engine.TurboEnabled = !_rt.Engine.TurboEnabled); Notify("Turbo toggled"); break;
            case 6: _rt.SetOutputEnabled(!_rt.Settings.OutputEnabled); Notify(_rt.Settings.OutputEnabled ? "Send to games OFF" : "Send to games ON"); break;
            case 7: if (IsVisible && IsActive) Hide(); else ShowMain(); break;
            case 8: _rt.EndSessionNow(); Notify("Session ended"); break;
            case 9: _rt.Post(() => _rt.Engine.StepWeapon(1)); break;
            case 10: ToggleMini(!_mini.IsVisible); break;
        }
        return IntPtr.Zero;
    }

    // ------------------------------------------------------------------ launch + voice
    private LaunchWindow? _launch;
    public void LaunchWarzone(bool remote = false)
    {
        if (_selfTest) return;
        if (_launch is { IsLoaded: true }) { _launch.Activate(); return; }
        _launch = new LaunchWindow(_rt, remote);
        if (IsVisible) _launch.Owner = this;
        _launch.Show();
    }

    public VoiceControl? Voice { get; private set; }
    public string EnableVoice(bool on)
    {
        _rt.Settings.VoiceEnabled = on; MarkSettingsChanged();
        if (!on) { Voice?.Dispose(); Voice = null; return "Voice commands off."; }
        Voice ??= new VoiceControl(_rt, m => Dispatcher.InvokeAsync(() => Notify(m)));
        Voice.Start();
        return Voice.Status;
    }

    // ------------------------------------------------------------------ mini widget
    private MiniWidget _mini = null!;
    public void ToggleMini(bool on)
    {
        _rt.Settings.MiniWidget = on; MarkSettingsChanged();
        if (on) { _mini.Show(); _mini.Update(); } else _mini.Hide();
    }

    // ------------------------------------------------------------------ background checks ("guardian")
    private DateTime _guardNext = DateTime.UtcNow.AddSeconds(30);
    private bool _guardBusy, _hideWasBad, _repairTried;
    private readonly HashSet<string> _warnedApps = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// Keeps Warzone working: notices when a Windows/driver update un-hides the real controller, or another controller
    /// app starts, and says so over the game. At startup it can run the hiding fix itself (one Windows prompt) —
    /// never mid-game, because a permission prompt would pull you out of the match.
    /// </summary>
    private void Guard(bool startup)
    {
        if (_guardBusy || _selfTest) return;
        _guardBusy = true;
        bool connected = _rt.Snapshot.Connected, outputOn = _rt.Snapshot.OutputOn;
        System.Threading.Tasks.Task.Run(() =>
        {
            HidHide.Status? hh = null; List<string> apps = new();
            try { hh = HidHide.Check(); } catch { }
            try { apps = HealthCheck.ConflictingApps(); } catch { }
            return (hh, apps);
        }).ContinueWith(t => Dispatcher.InvokeAsync(() =>
        {
            _guardBusy = false;
            var (hh, apps) = t.Result;
            // Other controller apps
            foreach (var a in apps.Where(a => !_warnedApps.Contains(a)))
                Alert($"Spartan check: {a} is running — it can make Warzone stop responding. Close it (also in the tray).");
            _warnedApps.RemoveWhere(a => !apps.Contains(a, StringComparer.OrdinalIgnoreCase));
            foreach (var a in apps) _warnedApps.Add(a);

            // Hiding
            if (hh == null || !hh.Installed || hh.Unknown || !connected) return;
            bool bad = !hh.Good;
            if (!bad && !_rt.Settings.HidingConfirmed) { _rt.Settings.HidingConfirmed = true; MarkSettingsChanged(); }
            if (!_rt.Settings.HidingConfirmed) return;   // never set up / not used: don't nag or prompt
            if (bad && startup && _rt.Settings.AutoRepairAtStartup && !_repairTried && hh.Xusb.Any(d => !d.IsVirtual))
            {
                _repairTried = true;
                Notify("Spartan check: your real controller is visible to games again — fixing it (Windows will ask permission)…");
                System.Threading.Tasks.Task.Run(() => HidHide.HideRealXInputControllers(outputOn))
                    .ContinueWith(r => Dispatcher.InvokeAsync(() => { Notify("Spartan check: " + r.Result); _hideWasBad = !r.Result.StartsWith("✔"); }));
                return;
            }
            if (bad && !_hideWasBad) Alert("Spartan check: games can see your real controller again. Open Spartan → Dashboard → Fix, then restart the game.");
            if (!bad && _hideWasBad) Notify("Spartan check: controller hiding is OK again.");
            _hideWasBad = bad;
        }));
    }

    private void Alert(string msg)
    {
        Notify(msg);
        if (!IsVisible) _tray?.ShowBalloonTip(5000, "Spartan Controller Pro", msg.Replace("Spartan check: ", ""), Forms.ToolTipIcon.Warning);
    }

    // ------------------------------------------------------------------ settings search
    private TextBox _searchBox = null!;
    private System.Windows.Controls.Primitives.Popup _searchPop = null!;
    private ListBox _searchList = null!;

    private FrameworkElement BuildSearch()
    {
        _searchBox = new TextBox { Padding = new Thickness(30, 6, 8, 6), FontSize = 13, Background = Ui.Panel, Foreground = Ui.Text, BorderBrush = Ui.Line, CaretBrush = Ui.Text };
        var icon = new TextBlock { Text = "\uE721", FontFamily = new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets"), FontSize = 12, Foreground = Ui.Faint, Margin = new Thickness(11, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center, IsHitTestVisible = false };
        var hint = new TextBlock { Text = "Search settings   Ctrl+F", FontSize = 12.5, Foreground = Ui.Faint, Margin = new Thickness(31, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center, IsHitTestVisible = false };
        var box = new Grid { Margin = new Thickness(12, 4, 12, 6) };
        box.Children.Add(_searchBox); box.Children.Add(icon); box.Children.Add(hint);

        _searchList = new ListBox { Background = Ui.Panel, BorderThickness = new Thickness(0), MaxHeight = 420, Width = 360 };
        ScrollViewer.SetHorizontalScrollBarVisibility(_searchList, ScrollBarVisibility.Disabled);
        _searchPop = new System.Windows.Controls.Primitives.Popup
        {
            PlacementTarget = _searchBox, Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom, StaysOpen = false, AllowsTransparency = true,
            Child = new Border { Background = Ui.Panel, BorderBrush = Ui.Line, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(6), Padding = new Thickness(4), Margin = new Thickness(0, 4, 0, 0), Child = _searchList },
        };

        _searchBox.GotKeyboardFocus += (_, _) => EnsureIndex();
        _searchBox.TextChanged += (_, _) =>
        {
            hint.Visibility = _searchBox.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
            FillSearch();
        };
        _searchBox.PreviewKeyDown += (_, e) =>
        {
            switch (e.Key)
            {
                case System.Windows.Input.Key.Down when _searchList.Items.Count > 0:
                    _searchList.SelectedIndex = Math.Min(_searchList.Items.Count - 1, _searchList.SelectedIndex + 1); e.Handled = true; break;
                case System.Windows.Input.Key.Up when _searchList.Items.Count > 0:
                    _searchList.SelectedIndex = Math.Max(0, _searchList.SelectedIndex - 1); e.Handled = true; break;
                case System.Windows.Input.Key.Enter:
                    if (_searchList.SelectedItem is ListBoxItem { Tag: SettingsIndex.Entry en }) OpenResult(en); e.Handled = true; break;
                case System.Windows.Input.Key.Escape:
                    _searchBox.Text = ""; _searchPop.IsOpen = false; e.Handled = true; break;
            }
        };
        _searchList.MouseLeftButtonUp += (_, _) => { if (_searchList.SelectedItem is ListBoxItem { Tag: SettingsIndex.Entry en }) OpenResult(en); };
        return box;
    }

    /// <summary>Builds every page once (off-screen) so each setting registers itself with the search index.</summary>
    private void EnsureIndex()
    {
        if (SettingsIndex.Built) return;
        SettingsIndex.Indexing = true;
        try
        {
            foreach (var p in PageNames)
            {
                SettingsIndex.BuildingPage = p; SettingsIndex.AddPage(p);
                try { BuildPage(p); } catch { }
            }
        }
        finally { SettingsIndex.Indexing = false; SettingsIndex.BuildingPage = null; SettingsIndex.Built = true; }
        Rebuild(); // page objects hold live references; rebuild the visible one so it's the one being updated
    }

    private void FillSearch()
    {
        _searchList.Items.Clear();
        var q = _searchBox.Text.Trim();
        if (q.Length == 0) { _searchPop.IsOpen = false; return; }
        EnsureIndex();
        var hits = SettingsIndex.Search(q);
        if (hits.Count == 0)
            _searchList.Items.Add(new ListBoxItem { Content = new TextBlock { Text = "No settings match \"" + q + "\"", Foreground = Ui.Dim, Margin = new Thickness(6) }, IsEnabled = false });
        foreach (var h in hits)
        {
            var sub = h.Label == h.Page ? "Page" : h.Help != null ? $"{h.Page} · {h.Help}" : h.Page;
            _searchList.Items.Add(new ListBoxItem
            {
                Tag = h, Padding = new Thickness(8, 6, 8, 6),
                Content = Ui.Stack(new TextBlock { Text = h.Label, Foreground = Ui.Text, FontWeight = FontWeights.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis },
                                   new TextBlock { Text = sub, Foreground = Ui.Faint, FontSize = 11.5, TextTrimming = TextTrimming.CharacterEllipsis }),
            });
        }
        if (hits.Count > 0) _searchList.SelectedIndex = 0;
        _searchPop.IsOpen = true;
    }

    private void OpenResult(SettingsIndex.Entry e)
    {
        _searchPop.IsOpen = false; _searchBox.Text = "";
        Go(e.Page);
        if (e.Label != e.Page)
            Dispatcher.BeginInvoke(new Action(() => { if (_content.Content is DependencyObject d) SettingsIndex.Reveal(d, e.Label); }), DispatcherPriority.Loaded);
    }

    /// <summary>Self-test hook: search must find settings and jump to them.</summary>
    public int TestSearch(string q) { EnsureIndex(); return SettingsIndex.Search(q).Count; }
    public bool TestReveal(string page, string label) { Go(page); UpdateLayout(); return _content.Content is DependencyObject d && SettingsIndex.Reveal(d, label); }

    public void Go(string page)
    {
        foreach (ListBoxItem it in _nav.Items) if (it.Tag as string == page) { _nav.SelectedItem = it; it.BringIntoView(); return; }
    }

    private System.Windows.Shapes.Ellipse _statusDot = null!; private TextBlock _statusMain = null!, _statusSub = null!;

    /// <summary>Sidebar footer: one glance tells you whether games are getting input.</summary>
    private void UpdateStatusFooter()
    {
        var s = _rt.Snapshot;
        (Brush dot, string main) = !s.Connected ? (Ui.Bad, "No controller")
            : !s.OutputOn ? (Ui.Warn, "Virtual pad off")
            : (Ui.Good, "Sending to games");
        _statusDot.Fill = dot; _statusMain.Text = main;
        _statusSub.Text = s.Connected ? $"{_rt.Active.Name}  ·  {s.LoopHz:0} Hz" : "Plug in the cable or dongle";
    }

    private static ControlTemplate HeaderTemplate()
    {
        var t = new ControlTemplate(typeof(ListBoxItem));
        var f = new FrameworkElementFactory(typeof(ContentPresenter));
        f.SetValue(ContentPresenter.MarginProperty, new TemplateBindingExtension(Control.PaddingProperty));
        t.VisualTree = f; return t;
    }

    public void Notify(string msg)
    {
        var line = $"{DateTime.Now:HH:mm:ss}  {msg}";
        Notices.Add(line); if (Notices.Count > 200) Notices.RemoveAt(0);
        _pages.AddNotice(line);
        if (msg.StartsWith("Profile:") ? _rt.Settings.ShowOverlayOnSwitch : msg.Contains("battery", StringComparison.OrdinalIgnoreCase) || msg.StartsWith("Turbo") || msg.StartsWith("Gyro") || msg.StartsWith("Sniper") || msg.StartsWith("Weapon") || msg.StartsWith("Send to games") || msg.StartsWith("Drift") || msg.StartsWith("Match report") || msg.StartsWith("Spartan check") || msg.StartsWith("Voice") || msg.StartsWith("AI quick fix") || msg.Contains("ayer"))
            _overlay.Flash(msg, 2);
    }

    // ------------------------------------------------------------------ tray
    private void SetupTray()
    {
        _tray = new Forms.NotifyIcon { Icon = AppIcon.Tray() ?? TrayIcon.Make(), Visible = true, Text = "Spartan Controller Pro" };
        _tray.DoubleClick += (_, _) => ShowMain();
        RefreshTray();
    }

    private void RefreshTray()
    {
        if (_tray == null) return;
        var menu = new Forms.ContextMenuStrip();
        menu.Items.Add("Open Spartan", null, (_, _) => ShowMain());
        menu.Items.Add("▶ Launch Warzone", null, (_, _) => LaunchWarzone());
        var profiles = new Forms.ToolStripMenuItem("Profile");
        foreach (var p in _rt.Store.Profiles)
        {
            var pp = p;
            profiles.DropDownItems.Add(new Forms.ToolStripMenuItem(p.Name, null, (_, _) => _rt.SelectProfile(pp)) { Checked = p == _rt.Active });
        }
        menu.Items.Add(profiles);
        menu.Items.Add(new Forms.ToolStripMenuItem("Send to games", null, (_, _) => { _rt.SetOutputEnabled(!_rt.Settings.OutputEnabled); RefreshTray(); }) { Checked = _rt.Settings.OutputEnabled });
        menu.Items.Add(new Forms.ToolStripMenuItem("Auto-switch profiles", null, (_, _) => { _rt.Settings.AutoSwitchProfiles = !_rt.Settings.AutoSwitchProfiles; RefreshTray(); }) { Checked = _rt.Settings.AutoSwitchProfiles });
        menu.Items.Add(new Forms.ToolStripSeparator());
        menu.Items.Add("Exit", null, (_, _) => ExitApp());
        var old = _tray.ContextMenuStrip; _tray.ContextMenuStrip = menu; old?.Dispose();
    }

    public void ShowMain() { Show(); WindowState = WindowState.Normal; Activate(); }

    public void ExitApp()
    {
        _exiting = true;
        if (Pending && MessageBox.Show($"Apply your changes to \"{EditingOf}\" before closing?", "Spartan Controller Pro", MessageBoxButton.YesNo) == MessageBoxResult.Yes) Apply(quiet: true);
        try { _rt.Store.Save(_rt.Active); _rt.Settings.Save(); } catch { }
        if (_tray != null) { _tray.Visible = false; _tray.Dispose(); }
        _overlay.Close();
        try { _mini.Close(); } catch { }
        try { Voice?.Dispose(); } catch { }
        _rt.Dispose();
        Application.Current.Shutdown();
    }
}

/// <summary>Small always-on-top, click-through notice in the corner (works over borderless-fullscreen games).</summary>
public sealed class Overlay : Window
{
    private readonly TextBlock _text = new() { Foreground = Ui.Text, FontSize = 16, TextWrapping = TextWrapping.Wrap, MaxWidth = 420 };
    private readonly DispatcherTimer _hide = new();

    public Overlay()
    {
        WindowStyle = WindowStyle.None; AllowsTransparency = true; Background = Brushes.Transparent; Topmost = true;
        ShowInTaskbar = false; ShowActivated = false; SizeToContent = SizeToContent.WidthAndHeight; Focusable = false;
        Left = 40; Top = 40; IsHitTestVisible = false;
        Content = new Border
        {
            Background = new SolidColorBrush(Color.FromArgb(225, 20, 18, 30)), BorderBrush = Ui.Accent, BorderThickness = new Thickness(0, 0, 0, 3),
            CornerRadius = new CornerRadius(10), Padding = new Thickness(16, 10, 16, 10), Child = _text,
        };
        _hide.Tick += (_, _) => { _hide.Stop(); Hide(); };
        SourceInitialized += (_, _) => ClickThrough.Apply(this);
    }

    public void Show(string text)
    {
        _hide.Stop();
        if (_text.Text != text) _text.Text = text;
        _text.FontFamily = new FontFamily("Consolas");
        if (!IsVisible) Show();
    }

    public void Flash(string text, double seconds)
    {
        _text.Text = text; _text.FontFamily = new FontFamily("Segoe UI");
        if (!IsVisible) Show();
        _hide.Stop(); _hide.Interval = TimeSpan.FromSeconds(seconds); _hide.Start();
    }
}

internal static class ClickThrough
{
    [System.Runtime.InteropServices.DllImport("user32.dll")] private static extern int GetWindowLong(IntPtr h, int i);
    [System.Runtime.InteropServices.DllImport("user32.dll")] private static extern int SetWindowLong(IntPtr h, int i, int v);
    public static void Apply(Window w)
    {
        var h = new System.Windows.Interop.WindowInteropHelper(w).Handle;
        const int GWL_EXSTYLE = -20, WS_EX_TRANSPARENT = 0x20, WS_EX_TOOLWINDOW = 0x80, WS_EX_NOACTIVATE = 0x08000000;
        SetWindowLong(h, GWL_EXSTYLE, GetWindowLong(h, GWL_EXSTYLE) | WS_EX_TRANSPARENT | WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE);
    }
}

/// <summary>Makes sure the main window gets its own taskbar button with the Spartan icon.</summary>
internal static class Taskbar
{
    public const string AppId = "SpartanControllerPro.App";
    [System.Runtime.InteropServices.DllImport("shell32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode)]
    private static extern int SetCurrentProcessExplicitAppUserModelID(string id);
    [System.Runtime.InteropServices.DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW")] private static extern IntPtr GetLong(IntPtr h, int i);
    [System.Runtime.InteropServices.DllImport("user32.dll", EntryPoint = "SetWindowLongPtrW")] private static extern IntPtr SetLong(IntPtr h, int i, IntPtr v);
    [System.Runtime.InteropServices.DllImport("user32.dll")] private static extern IntPtr GetWindow(IntPtr h, uint cmd);
    private const int GWL_EXSTYLE = -20, GWLP_HWNDPARENT = -8;
    private const long WS_EX_TOOLWINDOW = 0x80, WS_EX_APPWINDOW = 0x40000;

    /// <summary>One app id for the process and the shortcuts, so a pinned button and the running window are the same button.</summary>
    public static void SetAppId() { try { SetCurrentProcessExplicitAppUserModelID(AppId); } catch { } }

    public static void EnsureButton(Window w)
    {
        try
        {
            var h = new System.Windows.Interop.WindowInteropHelper(w).Handle;
            if (h == IntPtr.Zero) return;
            SetLong(h, GWLP_HWNDPARENT, IntPtr.Zero);                     // no hidden owner window
            long ex = GetLong(h, GWL_EXSTYLE).ToInt64();
            ex = (ex | WS_EX_APPWINDOW) & ~WS_EX_TOOLWINDOW;              // always on the taskbar
            SetLong(h, GWL_EXSTYLE, new IntPtr(ex));
        }
        catch { }
    }

    /// <summary>For the self-test: (has owner, ex-style) of a window.</summary>
    public static (bool Owned, long ExStyle) Inspect(Window w)
    {
        var h = new System.Windows.Interop.WindowInteropHelper(w).Handle;
        return (GetWindow(h, 4 /* GW_OWNER */) != IntPtr.Zero, GetLong(h, GWL_EXSTYLE).ToInt64());
    }
}

/// <summary>The Spartan helmet icon, embedded in the app (window, taskbar, tray, sidebar).</summary>
internal static class AppIcon
{
    private static Uri U(string f) => new("pack://application:,,,/Hilt;component/Assets/" + f, UriKind.Absolute);

    public static System.Windows.Media.ImageSource? Image(int px)
    {
        try
        {
            var b = new System.Windows.Media.Imaging.BitmapImage();
            b.BeginInit(); b.UriSource = U(px <= 64 ? "spartan-64.png" : "spartan-256.png"); b.DecodePixelWidth = px * 2; b.CacheOption = System.Windows.Media.Imaging.BitmapCacheOption.OnLoad; b.EndInit(); b.Freeze();
            return b;
        }
        catch { return null; }
    }

    /// <summary>Multi-size .ico for the window/taskbar (Windows picks 16/24/32/48 as needed).</summary>
    public static System.Windows.Media.ImageSource? WindowIcon()
    {
        try { var f = System.Windows.Media.Imaging.BitmapFrame.Create(U("spartan.ico")); return f; }
        catch { return null; }
    }

    public static System.Drawing.Icon? Tray()
    {
        try
        {
            var res = System.Windows.Application.GetResourceStream(U("spartan.ico"));
            if (res == null) return null;
            using var st = res.Stream;
            return new System.Drawing.Icon(st, System.Windows.Forms.SystemInformation.SmallIconSize);
        }
        catch { return null; }
    }
}

/// <summary>Fallback tray icon drawn at runtime, used only if the embedded icon can't be loaded.</summary>
internal static class TrayIcon
{
    [System.Runtime.InteropServices.DllImport("user32.dll")] private static extern bool DestroyIcon(IntPtr h);
    public static System.Drawing.Icon Make()
    {
        using var bmp = new System.Drawing.Bitmap(32, 32);
        using (var g = System.Drawing.Graphics.FromImage(bmp))
        {
            g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            g.Clear(System.Drawing.Color.Transparent);
            using var blade = new System.Drawing.Pen(System.Drawing.Color.FromArgb(255, 155, 92, 255), 6) { StartCap = System.Drawing.Drawing2D.LineCap.Round, EndCap = System.Drawing.Drawing2D.LineCap.Round };
            using var hilt = new System.Drawing.Pen(System.Drawing.Color.FromArgb(255, 220, 220, 235), 7) { StartCap = System.Drawing.Drawing2D.LineCap.Round, EndCap = System.Drawing.Drawing2D.LineCap.Round };
            g.DrawLine(blade, 26, 6, 13, 19);
            g.DrawLine(hilt, 12, 20, 6, 26);
        }
        var h = bmp.GetHicon();
        var icon = (System.Drawing.Icon)System.Drawing.Icon.FromHandle(h).Clone();
        DestroyIcon(h);
        return icon;
    }
}
