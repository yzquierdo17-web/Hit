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
    private readonly Overlay _overlay = new();
    private Forms.NotifyIcon? _tray;
    private bool _exiting;
    private string _page = "Dashboard";
    public readonly List<string> Notices = new();
    public readonly Hilt.Core.Profiles.ProfileHistory History = new();
    private bool _menuShown;

    private static readonly string[] PageNames = { "Welcome", "Dashboard", "Aim", "Profiles", "Buttons", "Sticks", "Triggers", "Gyro", "Macros", "Tester", "Setup", "HID lab" };

    // Segoe MDL2 Assets / Fluent icon glyphs for the sidebar
    private static readonly Dictionary<string, string> Icons = new()
    {
        ["Welcome"] = "\uE8BC", ["Dashboard"] = "\uE7FC", ["Aim"] = "\uE1D3", ["Profiles"] = "\uE77B", ["Buttons"] = "\uE765",
        ["Sticks"] = "\uE7C9", ["Triggers"] = "\uE945", ["Gyro"] = "\uE7AD", ["Macros"] = "\uE8E9", ["Tester"] = "\uE9D9",
        ["Setup"] = "\uE713", ["HID lab"] = "\uE9F5",
    };

    public MainWindow(HiltRuntime rt)
    {
        _rt = rt;
        _pages = new Pages(rt, this);
        Title = "Hilt — Saber Plus";
        Width = 1240; Height = 820; MinWidth = 900; MinHeight = 600;
        Background = MakeBackdrop(); Foreground = Ui.Text;
        FontFamily = new FontFamily("Segoe UI Variable Text, Segoe UI");
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        Theme.DarkTitleBar(this);

        _nav = new ListBox { Background = Brushes.Transparent, BorderThickness = new Thickness(0), Padding = new Thickness(10, 8, 10, 12), FontSize = 14 };
        var navStyle = Theme.Get("NavItem");
        foreach (var n in PageNames)
        {
            var row = new StackPanel { Orientation = Orientation.Horizontal };
            row.Children.Add(new TextBlock { Text = Icons.GetValueOrDefault(n, "\uE8A5"), FontFamily = new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets"), FontSize = 16, Width = 28, VerticalAlignment = VerticalAlignment.Center });
            row.Children.Add(new TextBlock { Text = n, VerticalAlignment = VerticalAlignment.Center });
            var item = new ListBoxItem { Content = row };
            if (navStyle != null) item.Style = navStyle; else item.Padding = new Thickness(12, 8, 12, 8);
            _nav.Items.Add(item);
        }
        _nav.SelectionChanged += (_, _) => { if (_nav.SelectedIndex >= 0) { _page = PageNames[_nav.SelectedIndex]; Rebuild(); } };

        var brand = new TextBlock
        {
            Text = "HILT", FontSize = 34, FontWeight = FontWeights.Black, Foreground = Ui.Saber, Margin = new Thickness(22, 20, 0, 0),
            Effect = new System.Windows.Media.Effects.DropShadowEffect { Color = Color.FromRgb(0x9B, 0x5C, 0xFF), BlurRadius = 22, ShadowDepth = 0, Opacity = 0.75 },
        };
        var sub = new TextBlock { Text = "SABER PLUS  ·  CONTROL CENTER", FontSize = 10, FontWeight = FontWeights.SemiBold, Foreground = Ui.Dim, Margin = new Thickness(24, 0, 0, 14) };
        var blade = new Border { Height = 2, Margin = new Thickness(22, 0, 22, 10), Background = Ui.Saber, CornerRadius = new CornerRadius(1),
            Effect = new System.Windows.Media.Effects.DropShadowEffect { Color = Color.FromRgb(0x9B, 0x5C, 0xFF), BlurRadius = 10, ShadowDepth = 0, Opacity = 0.9 } };
        var left = new DockPanel { Background = new SolidColorBrush(Color.FromArgb(0xE6, 0x13, 0x14, 0x1E)), Width = 232 };
        var head = new StackPanel(); head.Children.Add(brand); head.Children.Add(sub); head.Children.Add(blade);
        DockPanel.SetDock(head, Dock.Top); left.Children.Add(head); left.Children.Add(_nav);

        var root = new DockPanel();
        DockPanel.SetDock(left, Dock.Left);
        root.Children.Add(left);
        var bar = BuildApplyBar();
        DockPanel.SetDock(bar, Dock.Bottom);
        root.Children.Add(bar);
        root.Children.Add(_content);
        Content = root;

        Ui.Changed = OnEdited;
        _rt.Notice += n => Dispatcher.InvokeAsync(() => Notify(n));
        _rt.ProfileChanged += () => Dispatcher.InvokeAsync(() =>
        {
            // Follow the active profile only when nothing is waiting to be applied.
            if (!Pending && EditingOf != _rt.Active.Name) { BeginEdit(_rt.Active); if (IsSettingsPage) Rebuild(); }
            else if (_page == "Dashboard") Rebuild();
            RefreshTray(); UpdateBar();
        });
        BeginEdit(_rt.Active);
        KeyDown += (_, e) =>
        {
            if (e.Key == System.Windows.Input.Key.S && System.Windows.Input.Keyboard.Modifiers == System.Windows.Input.ModifierKeys.Control) { Apply(); e.Handled = true; }
        };

        _fast = new DispatcherTimer(DispatcherPriority.Render) { Interval = TimeSpan.FromMilliseconds(16) };
        _fast.Tick += (_, _) => TickFast();
        _slow = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2) };
        _slow.Tick += (_, _) => TickSlow();
        _fast.Start(); _slow.Start();

        SetupTray();
        _nav.SelectedIndex = rt.Settings.FirstRunDone ? 1 : 0;
        Closing += (_, e) => { if (!_exiting) { e.Cancel = true; Hide(); _tray?.ShowBalloonTip(1500, "Hilt", "Still running in the tray.", Forms.ToolTipIcon.None); } };
    }

    public void Rebuild()
    {
        if (_page != "Tester") _rt.Analyzing = false;
        _content.Content = _page switch
        {
            "Welcome" => _pages.Welcome(),
            "Dashboard" => _pages.Dashboard(),
            "Aim" => _pages.AimPage(),
            "Profiles" => _pages.Profiles(),
            "Buttons" => _pages.ButtonsPage(),
            "Sticks" => _pages.Sticks(),
            "Triggers" => _pages.Triggers(),
            "Gyro" => _pages.Gyro(),
            "Macros" => _pages.Macros(),
            "Tester" => _pages.Tester(),
            "Setup" => _pages.Setup(),
            "HID lab" => _pages.Lab(),
            _ => null,
        };
    }

    private void TickFast()
    {
        var s = _rt.Snapshot;
        // In-game quick menu (hold Home) lives in the overlay, even when this window is hidden.
        if (s.Menu != null) { _overlay.Show(s.Menu); _menuShown = true; }
        else if (_menuShown) { _menuShown = false; _overlay.Flash("Closed", 0.6); }
        if (!IsVisible) return;
        switch (_page)
        {
            case "Dashboard": _pages.Tick(s); break;
            case "Sticks": _pages.TickSticks(s); break;
            case "Triggers": _pages.TickTriggers(s); break;
            case "Gyro": _pages.TickGyro(s); break;
            case "Tester": _pages.TickTester(s); break;
            case "Welcome": _pages.TickWelcome(s); break;
            case "Aim": _pages.TickAim(s); break;
        }
    }

    private void TickSlow()
    {
        if (_rt.Dirty)
        {
            // The quick menu or the phone remote changed the active profile.
            _rt.Dirty = false;
            try { _rt.Store.Save(_rt.Active); _rt.Settings.Save(); } catch (Exception e) { Notify("Save failed: " + e.Message); }
            if (!Pending && EditingOf == _rt.Active.Name) { BeginEdit(_rt.Active); if (IsSettingsPage) Rebuild(); }
        }
        if (_settingsDirty) { _settingsDirty = false; try { _rt.Settings.Save(); } catch { } }
        if (_page == "Dashboard") _pages.TickSlow();
        if (_tray != null)
        {
            var s = _rt.Snapshot; var b = _rt.Battery;
            var text = $"Hilt · {s.Profile}" + (s.Connected ? (b.Percent >= 0 ? $" · {b.Percent}%" : " · connected") : " · no controller");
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
    private bool IsSettingsPage => _page is "Aim" or "Profiles" or "Buttons" or "Sticks" or "Triggers" or "Gyro" or "Macros" or "Dashboard";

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
        var r = MessageBox.Show($"Apply your changes to \"{EditingOf}\" first?", "Hilt", MessageBoxButton.YesNoCancel);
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
        return new Border { Background = Ui.Panel, BorderBrush = Ui.Line, BorderThickness = new Thickness(0, 1, 0, 0), Padding = new Thickness(16, 6, 12, 6), Child = dock };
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

    /// <summary>Deep background with a faint violet glow in the corner.</summary>
    private static Brush MakeBackdrop()
    {
        var g = new RadialGradientBrush { Center = new Point(0.9, 0.0), GradientOrigin = new Point(0.9, 0.0), RadiusX = 0.9, RadiusY = 0.9 };
        g.GradientStops.Add(new GradientStop(Color.FromRgb(0x24, 0x18, 0x3E), 0));
        g.GradientStops.Add(new GradientStop(Color.FromRgb(0x0E, 0x0F, 0x15), 1));
        g.Freeze(); return g;
    }

    public void Go(string page) { int i = Array.IndexOf(PageNames, page); if (i >= 0) _nav.SelectedIndex = i; }

    public void Notify(string msg)
    {
        var line = $"{DateTime.Now:HH:mm:ss}  {msg}";
        Notices.Add(line); if (Notices.Count > 200) Notices.RemoveAt(0);
        _pages.AddNotice(line);
        if (msg.StartsWith("Profile:") ? _rt.Settings.ShowOverlayOnSwitch : msg.Contains("battery", StringComparison.OrdinalIgnoreCase) || msg.StartsWith("Turbo") || msg.StartsWith("Gyro") || msg.Contains("ayer"))
            _overlay.Flash(msg, 2);
    }

    // ------------------------------------------------------------------ tray
    private void SetupTray()
    {
        _tray = new Forms.NotifyIcon { Icon = TrayIcon.Make(), Visible = true, Text = "Hilt" };
        _tray.DoubleClick += (_, _) => ShowMain();
        RefreshTray();
    }

    private void RefreshTray()
    {
        if (_tray == null) return;
        var menu = new Forms.ContextMenuStrip();
        menu.Items.Add("Open Hilt", null, (_, _) => ShowMain());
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
        if (Pending && MessageBox.Show($"Apply your changes to \"{EditingOf}\" before closing?", "Hilt", MessageBoxButton.YesNo) == MessageBoxResult.Yes) Apply(quiet: true);
        try { _rt.Store.Save(_rt.Active); _rt.Settings.Save(); } catch { }
        if (_tray != null) { _tray.Visible = false; _tray.Dispose(); }
        _overlay.Close();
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

/// <summary>Draws the tray icon at runtime (purple saber blade), so no .ico file is needed.</summary>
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
