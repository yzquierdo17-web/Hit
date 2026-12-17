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
    private bool _dirty, _exiting;
    private string _page = "Dashboard";
    public readonly List<string> Notices = new();
    public readonly Hilt.Core.Profiles.ProfileHistory History = new();
    private string _baseline = "";
    private bool _menuShown, _keepHistoryOnce;

    private static readonly string[] PageNames = { "Welcome", "Dashboard", "Profiles", "Buttons", "Sticks", "Triggers", "Gyro", "Macros", "Tester", "Setup", "HID lab" };

    public MainWindow(HiltRuntime rt)
    {
        _rt = rt;
        _pages = new Pages(rt, this);
        Title = "Hilt — Saber Plus";
        Width = 1240; Height = 820; MinWidth = 900; MinHeight = 600;
        Background = Ui.Bg; Foreground = Ui.Text;
        FontFamily = new FontFamily("Segoe UI");
        WindowStartupLocation = WindowStartupLocation.CenterScreen;

        _nav = new ListBox { Background = Ui.Panel, BorderThickness = new Thickness(0), Foreground = Ui.Text, Padding = new Thickness(8, 12, 8, 12), FontSize = 14 };
        foreach (var n in PageNames) _nav.Items.Add(new ListBoxItem { Content = n, Padding = new Thickness(12, 8, 12, 8) });
        _nav.SelectionChanged += (_, _) => { if (_nav.SelectedIndex >= 0) { _page = PageNames[_nav.SelectedIndex]; Rebuild(); } };

        var brand = new TextBlock { Text = "HILT", FontSize = 26, FontWeight = FontWeights.Bold, Foreground = Ui.Accent, Margin = new Thickness(20, 18, 0, 0) };
        var sub = new TextBlock { Text = "Leadjoy Saber Plus companion", FontSize = 11, Foreground = Ui.Dim, Margin = new Thickness(20, 0, 0, 10) };
        var left = new DockPanel { Background = Ui.Panel, Width = 220 };
        var head = new StackPanel(); head.Children.Add(brand); head.Children.Add(sub);
        DockPanel.SetDock(head, Dock.Top); left.Children.Add(head); left.Children.Add(_nav);

        var root = new DockPanel();
        DockPanel.SetDock(left, Dock.Left);
        root.Children.Add(left); root.Children.Add(_content);
        Content = root;

        Ui.Changed = () => _dirty = true;
        _rt.Notice += n => Dispatcher.InvokeAsync(() => Notify(n));
        _rt.ProfileChanged += () => Dispatcher.InvokeAsync(() => { if (_keepHistoryOnce) _keepHistoryOnce = false; else ResetHistory(); if (_page != "Tester" && _page != "HID lab" && _page != "Setup" && _page != "Welcome") Rebuild(); RefreshTray(); });
        ResetHistory();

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
        }
    }

    private void TickSlow()
    {
        if (_rt.Dirty) { _rt.Dirty = false; _dirty = true; }
        if (_dirty)
        {
            _dirty = false;
            try
            {
                var now = Hilt.Core.Profiles.ProfileStore.Serialize(_rt.Active);
                if (now != _baseline) { History.PushJson(_baseline); _baseline = now; }
                _rt.Store.Save(_rt.Active); _rt.Settings.Save();
            }
            catch (Exception e) { Notify("Save failed: " + e.Message); }
        }
        if (_page == "Dashboard") _pages.TickSlow();
        if (_tray != null)
        {
            var s = _rt.Snapshot; var b = _rt.Battery;
            var text = $"Hilt · {s.Profile}" + (s.Connected ? (b.Percent >= 0 ? $" · {b.Percent}%" : " · connected") : " · no controller");
            _tray.Text = text.Length > 63 ? text[..63] : text;
        }
    }

    public void ResetHistory()
    {
        History.Clear(); History.MarkSaved(_rt.Active);
        _baseline = Hilt.Core.Profiles.ProfileStore.Serialize(_rt.Active);
    }

    /// <summary>Put an older version of the active profile back (undo / revert / paste).</summary>
    public void ApplyProfileVersion(Hilt.Core.Model.Profile version, bool keepHistory)
    {
        var old = _rt.Active;
        version.Name = old.Name;
        var nu = _rt.Store.Replace(old, version);
        _baseline = Hilt.Core.Profiles.ProfileStore.Serialize(nu);
        _keepHistoryOnce = keepHistory;
        _rt.SwitchProfile(nu, false);
    }

    public void SaveNow() => _dirty = true;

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
