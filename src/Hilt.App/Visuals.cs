using System;
using System.Collections.Generic;
using System.Globalization;
using System.Windows;
using System.Windows.Media;
using Hilt.Core.Engine;
using Hilt.Core.Model;
using Hilt.Core.Processing;
using Hilt.Platform;

namespace Hilt.App;

/// <summary>Live drawing of the controller: raw vs processed sticks, triggers, every button incl. paddles, gyro.</summary>
public sealed class ControllerView : FrameworkElement
{
    public Snapshot? Snap { get; set; }
    private static readonly Typeface Face = new("Segoe UI");
    private static readonly Pen LinePen = new(Ui.Line, 1.5), AccentPen = new(Ui.Accent, 2), DimPen = new(Ui.Dim, 1);

    public ControllerView() { Height = 300; }
    private readonly Queue<Vec2> _trailL = new(), _trailR = new();

    protected override void OnRender(DrawingContext dc)
    {
        var s = Snap;
        double w = ActualWidth;
        dc.DrawRoundedRectangle(Ui.Panel, new Pen(Ui.Saber, 1), new Rect(0, 0, w, Height), 16, 16);
        if (s == null) return;
        Push(_trailL, s.Output.LeftStick); Push(_trailR, s.Output.RightStick);
        StickPlot(dc, new Point(90, 150), 62, s.Raw.LeftStick, s.Output.LeftStick, "L", _trailL);
        StickPlot(dc, new Point(w - 90, 150), 62, s.Raw.RightStick, s.Output.RightStick, "R", _trailR);
        Bar(dc, new Rect(20, 20, 140, 12), s.Raw.LeftTrigger, s.Output.LeftTrigger, "LT");
        Bar(dc, new Rect(w - 160, 20, 140, 12), s.Raw.RightTrigger, s.Output.RightTrigger, "RT");

        // Button chips in the middle
        var items = new (Btn b, string t)[]
        {
            (Btn.LB, "LB"), (Btn.M1, "M1"), (Btn.M2, "M2"), (Btn.RB, "RB"),
            (Btn.Back, "View"), (Btn.Guide, "Home"), (Btn.C, "C"), (Btn.Start, "Menu"),
            (Btn.DUp, "▲"), (Btn.DDown, "▼"), (Btn.DLeft, "◀"), (Btn.DRight, "▶"),
            (Btn.Y, "Y"), (Btn.X, "X"), (Btn.B, "B"), (Btn.A, "A"),
            (Btn.LS, "L3"), (Btn.RS, "R3"), (Btn.P1, "Back L"), (Btn.P2, "Back R"),
            (Btn.P3, "P3"), (Btn.P4, "P4"), (Btn.Touch, "Touch"), (Btn.Misc, "Misc"),
        };
        double cx = w / 2, startX = cx - 2 * 62, y0 = 60;
        for (int i = 0; i < items.Length; i++)
        {
            double x = startX + (i % 4) * 62, y = y0 + (i / 4) * 34;
            bool on = s.Raw.Has(items[i].b);
            bool outOn = (s.Output.Buttons & items[i].b) != 0;
            var r = new Rect(x, y, 56, 26);
            dc.DrawRoundedRectangle(on ? Ui.Saber : Ui.Panel2, outOn ? new Pen(Ui.Accent2, 2) : LinePen, r, 8, 8);
            Text(dc, items[i].t, new Point(x + 28, y + 13), 11, on ? Brushes.White : Ui.Dim, center: true);
        }

        // Gyro
        var g = s.GyroRate;
        var gc = new Point(cx, y0 + 6 * 34 + 22);
        dc.DrawEllipse(null, DimPen, gc, 18, 18);
        dc.DrawEllipse(s.GyroActive ? Ui.Accent2 : Ui.Dim, null, new Point(gc.X + Math.Clamp(g.X / 200, -1, 1) * 18, gc.Y - Math.Clamp(g.Y / 200, -1, 1) * 18), 4, 4);
        Text(dc, s.Raw.HasMotion ? (s.GyroActive ? "gyro ON" : "gyro idle") : "no gyro in this mode", new Point(gc.X + 26, gc.Y), 11, Ui.Dim);
        Text(dc, $"layer {(s.Layer == 0 ? "base" : s.Layer.ToString())}  ·  turbo {(s.TurboOn ? "on" : "off")}", new Point(cx, Height - 14), 11, Ui.Dim, center: true);
    }

    private static void Push(Queue<Vec2> q, Vec2 v) { q.Enqueue(v); while (q.Count > 28) q.Dequeue(); }

    private static readonly Brush StickBg = MakeStickBg();
    private static Brush MakeStickBg()
    {
        var g = new RadialGradientBrush();
        g.GradientStops.Add(new GradientStop(Color.FromRgb(0x2A, 0x22, 0x48), 0));
        g.GradientStops.Add(new GradientStop(Color.FromRgb(0x18, 0x19, 0x26), 1));
        g.Freeze(); return g;
    }

    private static void StickPlot(DrawingContext dc, Point c, double r, Vec2 raw, Vec2 output, string label, Queue<Vec2> trail)
    {
        dc.DrawEllipse(StickBg, new Pen(Ui.Saber, 1.5), c, r, r);
        int i = 0, n = trail.Count;
        foreach (var t in trail)
        {
            byte a = (byte)(20 + 150 * ++i / Math.Max(1, n));
            dc.DrawEllipse(new SolidColorBrush(Color.FromArgb(a, 0x9B, 0x5C, 0xFF)), null, new Point(c.X + t.X * r, c.Y - t.Y * r), 2 + 3.0 * i / Math.Max(1, n), 2 + 3.0 * i / Math.Max(1, n));
        }
        dc.DrawLine(DimPen, new Point(c.X - r, c.Y), new Point(c.X + r, c.Y));
        dc.DrawLine(DimPen, new Point(c.X, c.Y - r), new Point(c.X, c.Y + r));
        dc.DrawEllipse(Ui.Dim, null, new Point(c.X + raw.X * r, c.Y - raw.Y * r), 4, 4);
        var op = new Point(c.X + output.X * r, c.Y - output.Y * r);
        dc.DrawEllipse(new SolidColorBrush(Color.FromArgb(0x50, 0x9B, 0x5C, 0xFF)), null, op, 11, 11);
        dc.DrawEllipse(Brushes.White, new Pen(Ui.Accent, 3), op, 6, 6);
        Text(dc, $"{label}  in {raw.X:+0.00;-0.00} {raw.Y:+0.00;-0.00}   out {output.X:+0.00;-0.00} {output.Y:+0.00;-0.00}", new Point(c.X, c.Y + r + 16), 11, Ui.Dim, center: true);
    }

    private static void Bar(DrawingContext dc, Rect r, float raw, float output, string label)
    {
        dc.DrawRoundedRectangle(Ui.Panel2, LinePen, r, 4, 4);
        dc.DrawRoundedRectangle(Ui.Dim, null, new Rect(r.X, r.Y, r.Width * raw, r.Height / 2), 3, 3);
        dc.DrawRoundedRectangle(Ui.Saber, null, new Rect(r.X, r.Y + r.Height / 2, r.Width * output, r.Height / 2), 3, 3);
        Text(dc, $"{label} {raw * 100:0}% → {output * 100:0}%", new Point(r.X, r.Bottom + 10), 11, Ui.Dim);
    }

    public static void Text(DrawingContext dc, string t, Point p, double size, Brush b, bool center = false)
    {
        var ft = new FormattedText(t, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, Face, size, b, 1.25);
        dc.DrawText(ft, new Point(center ? p.X - ft.Width / 2 : p.X, p.Y - ft.Height / 2));
    }
}

/// <summary>Shows a stick's response curve (input distance → output) including deadzones.</summary>
public sealed class CurveView : FrameworkElement
{
    public StickSettings? Settings { get; set; }
    public float Live { get; set; } = -1;
    public CurveView() { Width = 220; Height = 220; }

    protected override void OnRender(DrawingContext dc)
    {
        var r = new Rect(0, 0, Width, Height);
        dc.DrawRoundedRectangle(Ui.Panel2, new Pen(Ui.Line, 1), r, 8, 8);
        if (Settings == null) return;
        var pen = new Pen(Ui.Accent, 2);
        var diag = new Pen(Ui.Line, 1) { DashStyle = DashStyles.Dash };
        dc.DrawLine(diag, new Point(8, Height - 8), new Point(Width - 8, 8));
        Point? prev = null;
        var s = Settings;
        var calm = new StickSettings
        {
            InnerDeadzone = s.InnerDeadzone, OuterDeadzone = s.OuterDeadzone, AntiDeadzone = s.AntiDeadzone, Shape = DeadzoneShape.ScaledRadial,
            Curve = s.Curve, Exponent = s.Exponent, CustomCurve = s.CustomCurve,
        };
        for (int i = 0; i <= 100; i++)
        {
            float x = i / 100f;
            float y = StickProcessor.ApplyDeadzone(new Vec2(x, 0), calm).X * s.Sensitivity;
            var p = new Point(8 + x * (Width - 16), Height - 8 - Math.Min(1, y) * (Height - 16));
            if (prev.HasValue) dc.DrawLine(pen, prev.Value, p);
            prev = p;
        }
        if (Live >= 0)
        {
            float y = StickProcessor.ApplyDeadzone(new Vec2(Live, 0), calm).X * s.Sensitivity;
            dc.DrawEllipse(Ui.Accent2, null, new Point(8 + Live * (Width - 16), Height - 8 - Math.Min(1, y) * (Height - 16)), 5, 5);
        }
        ControllerView.Text(dc, "input →", new Point(Width - 40, Height - 18), 10, Ui.Dim);
    }
}

/// <summary>Plots a stick test: outline of maximum reach per angle vs a perfect circle.</summary>
public sealed class StickTestView : FrameworkElement
{
    public IReadOnlyList<float>? Outline { get; set; }
    public Vec2 Live { get; set; }
    public StickTestView() { Width = 200; Height = 200; }

    protected override void OnRender(DrawingContext dc)
    {
        var c = new Point(Width / 2, Height / 2); double r = Width / 2 - 10;
        dc.DrawRectangle(Ui.Panel2, null, new Rect(0, 0, Width, Height));
        dc.DrawEllipse(null, new Pen(Ui.Line, 1) { DashStyle = DashStyles.Dash }, c, r, r);
        if (Outline != null)
        {
            var geo = new StreamGeometry();
            using (var ctx = geo.Open())
            {
                bool started = false;
                for (int i = 0; i <= Outline.Count; i++)
                {
                    int k = i % Outline.Count; float m = Outline[k]; if (m <= 0) continue;
                    double a = (k + 0.5) / Outline.Count * 2 * Math.PI - Math.PI;
                    var p = new Point(c.X + Math.Cos(a) * m * r, c.Y - Math.Sin(a) * m * r);
                    if (!started) { ctx.BeginFigure(p, false, false); started = true; } else ctx.LineTo(p, true, false);
                }
            }
            dc.DrawGeometry(null, new Pen(Ui.Accent, 2), geo);
        }
        dc.DrawEllipse(Ui.Accent2, null, new Point(c.X + Live.X * r, c.Y - Live.Y * r), 4, 4);
    }
}
