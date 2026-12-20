using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using Hilt.Core.Profiles;

namespace Hilt.App;

/// <summary>Tiny code-only UI kit with a dark, purple-accented theme (matches the Saber Plus paracord).</summary>
public static class Ui
{
    public static readonly Brush Bg = Hex("#0F1015"), Panel = Hex("#16171F"), Panel2 = Hex("#1E2029"), Line = Hex("#2A2C38"),
        Text = Hex("#ECEDF3"), Dim = Hex("#9497A8"), Faint = Hex("#6B6E80"), Accent = Hex("#8B5CF6"), Accent2 = Hex("#2DD4BF"), Warn = Hex("#F5B544"), Bad = Hex("#F2607A"),
        Good = Hex("#34D399");

    /// <summary>The accent gradient (violet → indigo) used for primary actions and fills.</summary>
    public static readonly Brush Saber = MakeSaber();
    private static Brush MakeSaber()
    {
        var g = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(1, 1) };
        g.GradientStops.Add(new GradientStop((Color)ColorConverter.ConvertFromString("#8B5CF6"), 0));
        g.GradientStops.Add(new GradientStop((Color)ColorConverter.ConvertFromString("#6D62F4"), 1));
        g.Freeze(); return g;
    }

    public static SolidColorBrush Hex(string h) { var b = new SolidColorBrush((Color)ColorConverter.ConvertFromString(h)); b.Freeze(); return b; }

    /// <summary>Called whenever a setting changes (the window saves the profile shortly after).</summary>
    public static Action? Changed;
    private static void Touch() => Changed?.Invoke();

    public static TextBlock H1(string t) => new() { Text = t, FontSize = 26, FontWeight = FontWeights.SemiBold, Foreground = Text, Margin = new Thickness(0, 0, 0, 6) };
    public static TextBlock H2(string t) => new() { Text = t, FontSize = 15, FontWeight = FontWeights.SemiBold, Foreground = Text, Margin = new Thickness(0, 12, 0, 6) };
    /// <summary>Small upper-case section label.</summary>
    public static TextBlock Eyebrow(string t) => new() { Text = t.ToUpperInvariant(), FontSize = 11, FontWeight = FontWeights.SemiBold, Foreground = Faint, Margin = new Thickness(0, 4, 0, 8) };
    public static TextBlock Label(string t, double size = 13) => new() { Text = t, FontSize = size, Foreground = Text, VerticalAlignment = VerticalAlignment.Center, TextWrapping = TextWrapping.Wrap };
    /// <summary>A setting label; when there's a help text it gets a small ⓘ and a hover explanation.</summary>
    public static TextBlock HelpLabel(string label, string? tip = null)
    {
        var help = tip ?? Help.For(label);
        var tb = new TextBlock { FontSize = 13, Foreground = Text, VerticalAlignment = VerticalAlignment.Center, TextWrapping = TextWrapping.Wrap };
        tb.Inlines.Add(new System.Windows.Documents.Run(label));
        if (help != null)
        {
            tb.Inlines.Add(new System.Windows.Documents.Run("  \uE946") { FontFamily = new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets"), FontSize = 11, Foreground = Faint, BaselineAlignment = BaselineAlignment.Center });
            tb.ToolTip = new TextBlock { Text = help, TextWrapping = TextWrapping.Wrap, MaxWidth = 340 };
            ToolTipService.SetInitialShowDelay(tb, 250);
            ToolTipService.SetShowDuration(tb, 20000);
        }
        return tb;
    }
    public static TextBlock Note(string t) => new() { Text = t, FontSize = 12, Foreground = Dim, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 2, 0, 8) };

    public static Border Card(UIElement child, string? title = null)
    {
        var sp = new StackPanel();
        if (title != null) sp.Children.Add(new TextBlock { Text = title, FontSize = 15, FontWeight = FontWeights.SemiBold, Foreground = Text, Margin = new Thickness(0, 0, 0, 12) });
        sp.Children.Add(child);
        return new Border { Background = Panel, CornerRadius = new CornerRadius(8), Padding = new Thickness(20, 18, 20, 18), Margin = new Thickness(0, 0, 0, 16), Child = sp, BorderBrush = Line, BorderThickness = new Thickness(1) };
    }

    /// <summary>A small rounded status pill (e.g. "● Connected").</summary>
    public static Border Pill(string text, Brush color)
    {
        var tb = new TextBlock { Text = text, Foreground = color, FontSize = 12, FontWeight = FontWeights.SemiBold };
        var bg = color is SolidColorBrush sc ? new SolidColorBrush(Color.FromArgb(0x1F, sc.Color.R, sc.Color.G, sc.Color.B)) : Panel2;
        var bd = color is SolidColorBrush sc2 ? new SolidColorBrush(Color.FromArgb(0x55, sc2.Color.R, sc2.Color.G, sc2.Color.B)) : Line;
        return new Border { Background = bg, BorderBrush = bd, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(6), Padding = new Thickness(10, 4, 10, 5), Margin = new Thickness(0, 0, 8, 8), Child = tb };
    }

    public static StackPanel Stack(params UIElement[] items) { var s = new StackPanel(); foreach (var i in items) s.Children.Add(i); return s; }
    public static StackPanel Row(params UIElement[] items) { var s = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 3, 0, 3) }; foreach (var i in items) s.Children.Add(i); return s; }

    public static Button Btn(string t, Action onClick, bool primary = false)
    {
        var b = new Button { Content = t, Margin = new Thickness(0, 4, 8, 4), HorizontalAlignment = HorizontalAlignment.Left };
        if (primary && Theme.Get("Primary") is { } st) b.Style = st;
        else if (primary) { b.Background = Accent; b.Foreground = Brushes.White; }
        b.Click += (_, _) => onClick();
        return b;
    }

    public static FrameworkElement Slider(string label, Func<float> get, Action<float> set, double min, double max, double step = 0.01, string fmt = "0.00", string? tip = null, bool app = false)
    {
        Action Touch = app ? () => { } : Ui.Touch;
        var g = new Grid { Margin = new Thickness(0, 3, 0, 3) };
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(170) });
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(64) });
        var l = HelpLabel(label, tip);
        SettingsIndex.Add(label, g);
        var s = new Slider { Minimum = min, Maximum = max, Value = get(), SmallChange = step, LargeChange = step * 10, TickFrequency = step, IsSnapToTickEnabled = true, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(6, 0, 6, 0) };
        var v = new TextBox { Text = get().ToString(fmt, CultureInfo.InvariantCulture), Background = Panel2, Foreground = Text, BorderBrush = Line, VerticalAlignment = VerticalAlignment.Center, Padding = new Thickness(4, 2, 4, 2) };
        bool busy = false;
        s.ValueChanged += (_, e) => { if (busy) return; busy = true; set((float)e.NewValue); v.Text = e.NewValue.ToString(fmt, CultureInfo.InvariantCulture); busy = false; Touch(); };
        v.LostFocus += (_, _) =>
        {
            if (float.TryParse(v.Text, NumberStyles.Float, CultureInfo.InvariantCulture, out var f)) { f = (float)Math.Clamp(f, min, max); busy = true; set(f); s.Value = f; busy = false; Touch(); }
            v.Text = get().ToString(fmt, CultureInfo.InvariantCulture);
        };
        Grid.SetColumn(l, 0); Grid.SetColumn(s, 1); Grid.SetColumn(v, 2);
        g.Children.Add(l); g.Children.Add(s); g.Children.Add(v);
        return g;
    }

    public static CheckBox Check(string label, Func<bool> get, Action<bool> set, string? tip = null, bool app = false)
    {
        Action Touch = app ? () => { } : Ui.Touch;
        var help = tip ?? Help.For(label);
        var c = new CheckBox { Content = label, IsChecked = get(), Foreground = Text, Margin = new Thickness(0, 4, 12, 4) };
        if (help != null) { c.ToolTip = new TextBlock { Text = help, TextWrapping = TextWrapping.Wrap, MaxWidth = 340 }; ToolTipService.SetInitialShowDelay(c, 250); ToolTipService.SetShowDuration(c, 20000); }
        SettingsIndex.Add(label, c);
        c.Checked += (_, _) => { set(true); Touch(); };
        c.Unchecked += (_, _) => { set(false); Touch(); };
        return c;
    }

    public static FrameworkElement Enum<T>(string label, Func<T> get, Action<T> set, IEnumerable<T>? only = null, Func<T, string>? name = null, bool app = false) where T : struct, System.Enum
    {
        Action touch = app ? () => { } : Ui.Touch;
        var items = (only ?? System.Enum.GetValues<T>()).ToList();
        var cb = Combo(items.Select(i => name?.Invoke(i) ?? Spaced(i.ToString())).ToList(), items.IndexOf(get()), i => { set(items[i]); touch(); });
        return Labeled(label, cb);
    }

    public static ComboBox Combo(IList<string> items, int selected, Action<int> onPick, double width = 220)
    {
        var cb = new ComboBox { Width = width, Margin = new Thickness(6, 0, 0, 0), HorizontalAlignment = HorizontalAlignment.Left };
        foreach (var i in items) cb.Items.Add(i);
        cb.SelectedIndex = selected;
        cb.SelectionChanged += (_, _) => { if (cb.SelectedIndex >= 0) onPick(cb.SelectedIndex); };
        return cb;
    }

    public static FrameworkElement Labeled(string label, FrameworkElement control)
    {
        var g = new Grid { Margin = new Thickness(0, 3, 0, 3) };
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(170) });
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        var l = HelpLabel(label); Grid.SetColumn(l, 0); Grid.SetColumn(control, 1);
        SettingsIndex.Add(label, g);
        g.Children.Add(l); g.Children.Add(control);
        return g;
    }

    public static TextBox Input(string text, Action<string> onCommit, double width = 220, bool multiline = false, bool app = false)
    {
        Action Touch = app ? () => { } : Ui.Touch;
        var t = new TextBox
        {
            Text = text, Width = width, Background = Panel2, Foreground = Text, BorderBrush = Line, Padding = new Thickness(6, 4, 6, 4),
            CaretBrush = Text, HorizontalAlignment = HorizontalAlignment.Left, AcceptsReturn = multiline,
            TextWrapping = multiline ? TextWrapping.Wrap : TextWrapping.NoWrap, FontFamily = multiline ? new FontFamily("Consolas") : new FontFamily("Segoe UI"),
        };
        if (multiline) { t.MinHeight = 140; t.VerticalScrollBarVisibility = ScrollBarVisibility.Auto; }
        t.LostFocus += (_, _) => { onCommit(t.Text); Touch(); };
        return t;
    }

    /// <summary>A box that records the next key you press (for key bindings).</summary>
    public static TextBox KeyCapture(ushort[] current, Action<ushort[]> set, double width = 180)
    {
        var t = new TextBox { Text = current.Length == 0 ? "(click, then press keys)" : KeyNames.Names_(current), Width = width, IsReadOnly = true, Background = Panel2, Foreground = Text, BorderBrush = Line, Padding = new Thickness(6, 4, 6, 4), Margin = new Thickness(6, 0, 0, 0) };
        var held = new List<ushort>();
        t.PreviewKeyDown += (_, e) =>
        {
            e.Handled = true;
            var key = e.Key == System.Windows.Input.Key.System ? e.SystemKey : e.Key;
            var vk = (ushort)System.Windows.Input.KeyInterop.VirtualKeyFromKey(key);
            vk = vk switch { 0xA0 or 0xA1 => 0x10, 0xA2 or 0xA3 => 0x11, 0xA4 or 0xA5 => 0x12, _ => vk };
            if (!held.Contains(vk)) held.Add(vk);
            t.Text = KeyNames.Names_(held);
        };
        t.PreviewKeyUp += (_, e) => { e.Handled = true; if (held.Count > 0) { set(held.ToArray()); Touch(); } held.Clear(); };
        return t;
    }

    public static string Spaced(string s) => string.Concat(s.Select((c, i) => i > 0 && char.IsUpper(c) && !char.IsUpper(s[i - 1]) ? " " + c : c.ToString()));
}

/// <summary>
/// Responsive card grid: as many equal columns as fit (min 420 px each), cards stretched to the column width and
/// stacked into the shortest column, so pages line up cleanly at any window size.
/// </summary>
public sealed class Columns : Panel
{
    public double MinColumn { get; set; } = 420;
    public double Gap { get; set; } = 16;
    private int Count(double w) => double.IsInfinity(w) ? 1 : Math.Max(1, Math.Min(InternalChildren.Count, (int)((w + Gap) / (MinColumn + Gap))));

    protected override Size MeasureOverride(Size avail)
    {
        int n = Count(avail.Width);
        double colW = double.IsInfinity(avail.Width) ? MinColumn : (avail.Width - Gap * (n - 1)) / n;
        var h = new double[n];
        foreach (UIElement c in InternalChildren)
        {
            c.Measure(new Size(colW, double.PositiveInfinity));
            int i = Array.IndexOf(h, h.Min()); h[i] += c.DesiredSize.Height;
        }
        return new Size(double.IsInfinity(avail.Width) ? colW * n + Gap * (n - 1) : avail.Width, h.Max());
    }

    protected override Size ArrangeOverride(Size final)
    {
        int n = Count(final.Width);
        double colW = (final.Width - Gap * (n - 1)) / n;
        var h = new double[n];
        foreach (UIElement c in InternalChildren)
        {
            int i = Array.IndexOf(h, h.Min());
            c.Arrange(new Rect(i * (colW + Gap), h[i], colW, c.DesiredSize.Height));
            h[i] += c.DesiredSize.Height;
        }
        return final;
    }
}
