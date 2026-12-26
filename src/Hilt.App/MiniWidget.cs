using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Shapes;
using Hilt.Platform;

namespace Hilt.App;

/// <summary>
/// Small always-on-top status bar: connection, profile, battery, engine rate, with a send-to-games toggle.
/// Clicking it never takes focus away from the game (no-activate window). Drag to move; double-click opens Hilt.
/// </summary>
public sealed class MiniWidget : Window
{
    private readonly HiltRuntime _rt;
    private readonly Action _openMain;
    private readonly Ellipse _dot = new() { Width = 8, Height = 8, Margin = new Thickness(2, 0, 8, 0), VerticalAlignment = VerticalAlignment.Center };
    private readonly TextBlock _main = new() { FontWeight = FontWeights.SemiBold, FontSize = 12.5, Foreground = Ui.Text, VerticalAlignment = VerticalAlignment.Center, MaxWidth = 180, TextTrimming = TextTrimming.CharacterEllipsis };
    private readonly TextBlock _battery = Stat(), _hz = Stat();
    /// <summary>Active weapon tune (SMG / AR / Sniper) — follows double-tap Home, Y swaps and the quick menu.</summary>
    private readonly TextBlock _weapon = new() { FontSize = 12, FontWeight = FontWeights.SemiBold, Foreground = Ui.Accent, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(12, 0, 0, 0) };
    private readonly Button _pad;

    private static TextBlock Stat() => new() { FontSize = 12, Foreground = Ui.Dim, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(12, 0, 0, 0) };

    public MiniWidget(HiltRuntime rt, Action openMain)
    {
        _rt = rt; _openMain = openMain;
        Title = "Spartan mini"; WindowStyle = WindowStyle.None; AllowsTransparency = true; Background = Brushes.Transparent;
        Topmost = true; ShowInTaskbar = false; ResizeMode = ResizeMode.NoResize; SizeToContent = SizeToContent.WidthAndHeight; ShowActivated = false;

        _pad = new Button { Padding = new Thickness(8, 2, 8, 3), Margin = new Thickness(12, 0, 0, 0), FontSize = 11.5, Focusable = false, ToolTip = "Send to games on/off (Ctrl+Alt+O)" };
        _pad.Click += (_, _) => { _rt.SetOutputEnabled(!_rt.Settings.OutputEnabled); Dispatcher.BeginInvoke(new Action(Update), System.Windows.Threading.DispatcherPriority.Background); };
        var close = new Button { Content = "\uE711", FontFamily = new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets"), FontSize = 9, Padding = new Thickness(6, 4, 6, 4), Margin = new Thickness(6, 0, 0, 0), Focusable = false, ToolTip = "Hide (Ctrl+Alt+M)" };
        close.Click += (_, _) => { _rt.Settings.MiniWidget = false; SaveSettings(); Hide(); };

        var row = new StackPanel { Orientation = Orientation.Horizontal };
        row.Children.Add(_dot); row.Children.Add(_main); row.Children.Add(_weapon); row.Children.Add(_battery); row.Children.Add(_hz); row.Children.Add(_pad); row.Children.Add(close);
        Content = new Border
        {
            Background = new SolidColorBrush(Color.FromArgb(0xF0, 0x16, 0x17, 0x1F)), BorderBrush = Ui.Line, BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(8), Padding = new Thickness(10, 6, 6, 6), Child = row,
            ToolTip = "Drag to move · double-click to open Spartan",
        };

        MouseLeftButtonDown += (_, e) => { if (e.ClickCount == 2) _openMain(); else try { DragMove(); } catch { } };
        LocationChanged += (_, _) => { _rt.Settings.MiniX = Left; _rt.Settings.MiniY = Top; };
        MouseLeftButtonUp += (_, _) => SaveSettings();
        SourceInitialized += (_, _) => NoActivate();
        Loaded += (_, _) => Place();
    }

    private void SaveSettings() { try { _rt.Settings.Save(); } catch { } }

    private void Place()
    {
        var wa = SystemParameters.WorkArea;
        double x = _rt.Settings.MiniX, y = _rt.Settings.MiniY;
        // First run, or saved spot is off every screen now (monitor unplugged): top-right of the main screen.
        bool onScreen = x > SystemParameters.VirtualScreenLeft - 50 && x < SystemParameters.VirtualScreenLeft + SystemParameters.VirtualScreenWidth - 40 &&
                        y > SystemParameters.VirtualScreenTop - 10 && y < SystemParameters.VirtualScreenTop + SystemParameters.VirtualScreenHeight - 20;
        if (!onScreen) { UpdateLayout(); x = wa.Right - ActualWidth - 24; y = wa.Top + 24; }
        Left = x; Top = y;
    }

    public void Update()
    {
        var s = _rt.Snapshot;
        (Brush dot, string text) = !s.Connected ? (Ui.Bad, "No controller")
            : !s.OutputOn ? (Ui.Warn, _rt.Active.Name + " · paused")
            : (Ui.Good, _rt.Active.Name);
        _dot.Fill = dot; _main.Text = text;
        var b = _rt.Battery;
        _battery.Text = !s.Connected ? "" : b.Percent >= 0 ? $"\U0001F50B {b.Percent}%" : b.Connection;
        _battery.Foreground = b.Percent is >= 0 and <= 20 ? Ui.Bad : Ui.Dim;
        _battery.Visibility = string.IsNullOrEmpty(_battery.Text) ? Visibility.Collapsed : Visibility.Visible;
        _hz.Text = s.Connected ? $"{s.LoopHz:0} Hz" : "";
        _hz.Foreground = s.LoopHz >= 900 ? Ui.Dim : Ui.Warn;
        _hz.Visibility = s.Connected ? Visibility.Visible : Visibility.Collapsed;
        UpdateWeapon();
        _pad.Content = _rt.Settings.OutputEnabled ? "Pad on" : "Pad off";
        _pad.Foreground = _rt.Settings.OutputEnabled ? Ui.Good : Ui.Warn;
    }

    private string _lastWeapon = "\0";
    /// <summary>Cheap, called ~10× a second so a tune change shows right away.</summary>
    public void UpdateWeapon()
    {
        var e = _rt.Engine;
        var w = e.Profile.Weapons.Count > 0 ? e.ActiveWeapon : null;
        string text = w == null ? "" : "\U0001F52B " + w.Name + (e.PrecisionOn ? " · sniper mode" : "");
        if (text == _lastWeapon) return;
        _lastWeapon = text;
        _weapon.Text = text;
        _weapon.Visibility = text.Length == 0 ? Visibility.Collapsed : Visibility.Visible;
    }

    // Clicking the widget must not pull focus from the game.
    [DllImport("user32.dll")] private static extern int GetWindowLong(IntPtr h, int i);
    [DllImport("user32.dll")] private static extern int SetWindowLong(IntPtr h, int i, int v);
    private void NoActivate()
    {
        var h = new WindowInteropHelper(this).Handle;
        const int GWL_EXSTYLE = -20, WS_EX_NOACTIVATE = 0x08000000, WS_EX_TOOLWINDOW = 0x80;
        SetWindowLong(h, GWL_EXSTYLE, GetWindowLong(h, GWL_EXSTYLE) | WS_EX_NOACTIVATE | WS_EX_TOOLWINDOW);
    }
}
