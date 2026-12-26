using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Hilt.Platform;

namespace Hilt.App;

/// <summary>
/// Small click-through box over the game: active weapon tune and a live bar of how much your thumb moves while
/// aiming (green = rotational aim assist engaged). Shows only while a game from the active profile is in front.
/// </summary>
public sealed class StickyHud : Window
{
    private readonly TextBlock _tune = new() { Foreground = Brushes.White, FontSize = 13, FontWeight = FontWeights.SemiBold };
    private readonly Border _dot = new() { Width = 10, Height = 10, CornerRadius = new CornerRadius(5), Margin = new Thickness(0, 0, 8, 0), VerticalAlignment = VerticalAlignment.Center };
    private readonly Border _barFill = new() { Height = 6, CornerRadius = new CornerRadius(3), HorizontalAlignment = HorizontalAlignment.Left, Width = 0 };
    private readonly TextBlock _pct = new() { Foreground = new SolidColorBrush(Color.FromRgb(0xC8, 0xC4, 0xD8)), FontSize = 11, Margin = new Thickness(8, 0, 0, 0) };
    private const double BarW = 120;
    private int _corner = -1;

    public StickyHud()
    {
        WindowStyle = WindowStyle.None; AllowsTransparency = true; Background = Brushes.Transparent; Topmost = true;
        ShowInTaskbar = false; ShowActivated = false; SizeToContent = SizeToContent.WidthAndHeight; Focusable = false; IsHitTestVisible = false;
        var bar = new Grid { Width = BarW, VerticalAlignment = VerticalAlignment.Center };
        bar.Children.Add(new Border { Height = 6, CornerRadius = new CornerRadius(3), Background = new SolidColorBrush(Color.FromArgb(0x55, 0xFF, 0xFF, 0xFF)) });
        bar.Children.Add(_barFill);
        var row2 = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 5, 0, 0) };
        row2.Children.Add(_dot); row2.Children.Add(bar); row2.Children.Add(_pct);
        var stack = new StackPanel();
        stack.Children.Add(_tune); stack.Children.Add(row2);
        Content = new Border
        {
            Background = new SolidColorBrush(Color.FromArgb(0xB4, 0x14, 0x12, 0x1E)), CornerRadius = new CornerRadius(8),
            BorderBrush = new SolidColorBrush(Color.FromRgb(0x8B, 0x5C, 0xF6)), BorderThickness = new Thickness(0, 0, 0, 2),
            Padding = new Thickness(12, 7, 12, 8), Child = stack,
        };
        SourceInitialized += (_, _) => ClickThrough.Apply(this);
    }

    public void Update(HiltRuntime rt, Snapshot s)
    {
        var st = rt.Settings;
        bool inGame = s.Foreground is { Length: > 0 } fg && rt.Engine.Profile.Games.Any(g => g.Equals(fg, StringComparison.OrdinalIgnoreCase) || g.Equals(fg + ".exe", StringComparison.OrdinalIgnoreCase));
        if (!st.StickyHud || !s.Connected || !inGame) { if (IsVisible) Hide(); return; }
        var w = rt.Engine.ActiveWeapon;
        _tune.Text = (w != null ? w.Name : rt.Engine.Profile.Name) + (rt.Engine.PrecisionOn ? "  ·  SNIPER MODE" : "");
        var t = rt.Tracking;
        double pct = Math.Clamp(t.TrackingWhileAimingPercent, 0, 100);
        _barFill.Width = BarW * pct / 100;
        var good = Color.FromRgb(0x3D, 0xDC, 0x97); var warn = Color.FromRgb(0xFF, 0xB0, 0x3B); var off = Color.FromRgb(0x6B, 0x68, 0x80);
        _barFill.Background = new SolidColorBrush(pct >= 65 ? good : pct >= 45 ? warn : Color.FromRgb(0xFF, 0x5C, 0x7A));
        _dot.Background = new SolidColorBrush(!t.AimingNow ? off : t.TrackingNow ? good : warn);
        _pct.Text = $"{pct:0}% thumb moving";
        if (!IsVisible) Show();
        if (_corner != st.StickyHudCorner || ActualWidth > 0 && Left == 0) Place(st.StickyHudCorner);
    }

    private void Place(int corner)
    {
        _corner = corner;
        UpdateLayout();
        var a = SystemParameters.WorkArea; double m = 18, w = Math.Max(ActualWidth, 220), h = Math.Max(ActualHeight, 50);
        Left = corner is 1 or 3 ? a.Right - w - m : a.Left + m;
        Top = corner is 2 or 3 ? a.Bottom - h - m - 40 : a.Top + m + 40;
    }
}
