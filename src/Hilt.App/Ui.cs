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
    public static readonly Brush Bg = Hex("#121218"), Panel = Hex("#1C1C26"), Panel2 = Hex("#262634"), Line = Hex("#33334A"),
        Text = Hex("#E8E8F0"), Dim = Hex("#9090A8"), Accent = Hex("#9B5CFF"), Accent2 = Hex("#35D0BA"), Warn = Hex("#FFB347"), Bad = Hex("#FF5C7A");

    public static SolidColorBrush Hex(string h) { var b = new SolidColorBrush((Color)ColorConverter.ConvertFromString(h)); b.Freeze(); return b; }

    /// <summary>Called whenever a setting changes (the window saves the profile shortly after).</summary>
    public static Action? Changed;
    private static void Touch() => Changed?.Invoke();

    public static TextBlock H1(string t) => new() { Text = t, FontSize = 22, FontWeight = FontWeights.SemiBold, Foreground = Text, Margin = new Thickness(0, 0, 0, 12) };
    public static TextBlock H2(string t) => new() { Text = t, FontSize = 15, FontWeight = FontWeights.SemiBold, Foreground = Text, Margin = new Thickness(0, 10, 0, 6) };
    public static TextBlock Label(string t, double size = 13) => new() { Text = t, FontSize = size, Foreground = Text, VerticalAlignment = VerticalAlignment.Center, TextWrapping = TextWrapping.Wrap };
    public static TextBlock Note(string t) => new() { Text = t, FontSize = 12, Foreground = Dim, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 2, 0, 8) };

    public static Border Card(UIElement child, string? title = null)
    {
        var sp = new StackPanel();
        if (title != null) sp.Children.Add(H2(title));
        sp.Children.Add(child);
        return new Border { Background = Panel, CornerRadius = new CornerRadius(10), Padding = new Thickness(14), Margin = new Thickness(0, 0, 12, 12), Child = sp, BorderBrush = Line, BorderThickness = new Thickness(1) };
    }

    public static StackPanel Stack(params UIElement[] items) { var s = new StackPanel(); foreach (var i in items) s.Children.Add(i); return s; }
    public static StackPanel Row(params UIElement[] items) { var s = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 3, 0, 3) }; foreach (var i in items) s.Children.Add(i); return s; }

    public static Button Btn(string t, Action onClick, bool primary = false)
    {
        var b = new Button
        {
            Content = t, Padding = new Thickness(12, 6, 12, 6), Margin = new Thickness(0, 4, 8, 4), Foreground = Text,
            Background = primary ? Accent : Panel2, BorderBrush = primary ? Accent : Line, Cursor = System.Windows.Input.Cursors.Hand,
        };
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
        var l = Label(label); if (tip != null) l.ToolTip = tip;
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
        var c = new CheckBox { Content = label, IsChecked = get(), Foreground = Text, Margin = new Thickness(0, 4, 12, 4), ToolTip = tip };
        c.Checked += (_, _) => { set(true); Touch(); };
        c.Unchecked += (_, _) => { set(false); Touch(); };
        return c;
    }

    public static FrameworkElement Enum<T>(string label, Func<T> get, Action<T> set, IEnumerable<T>? only = null, Func<T, string>? name = null) where T : struct, System.Enum
    {
        var items = (only ?? System.Enum.GetValues<T>()).ToList();
        var cb = Combo(items.Select(i => name?.Invoke(i) ?? Spaced(i.ToString())).ToList(), items.IndexOf(get()), i => { set(items[i]); Touch(); });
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
        var l = Label(label); Grid.SetColumn(l, 0); Grid.SetColumn(control, 1);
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
