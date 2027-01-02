using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Threading;
using Hilt.Core.Features;
using Hilt.Platform;

namespace Hilt.App;

/// <summary>Mouse page: best settings for playing CoD on mouse &amp; keyboard (native input, no conversion).</summary>
public sealed partial class Pages
{
    private MouseSens.Finder? _finder;

    public UIElement MousePage()
    {
        var st = _rt.Settings;
        var model = MouseSens.Models[Math.Clamp(st.MouseModel, 0, MouseSens.Models.Length - 1)];

        // ---------- 1. Your mouse ----------
        var tips = new StackPanel();
        void ShowTips(MouseSens.MouseModel m) { tips.Children.Clear(); foreach (var t in m.Tips) tips.Children.Add(Ui.Note("• " + t)); }
        ShowTips(model);
        var mouseCard = Ui.Card(Ui.Stack(
            Ui.Note("For playing Call of Duty on mouse & keyboard. This is the game's own mouse input — Spartan doesn't convert it into controller input, so there's no aim assist and nothing against the rules."),
            Ui.Labeled("Mouse", Ui.Combo(MouseSens.Models.Select(m => m.Name).ToList(), Math.Clamp(st.MouseModel, 0, MouseSens.Models.Length - 1), i =>
            { st.MouseModel = i; _win.MarkSettingsChanged(); ShowTips(MouseSens.Models[i]); }, 280)),
            tips), "Your mouse");

        // ---------- 2. Windows check ----------
        var winOut = new StackPanel();
        void CheckWindows()
        {
            winOut.Children.Clear();
            foreach (var (ok, text) in MouseSens.Check(WindowsMouseSettings.Read()))
                winOut.Children.Add(new TextBlock { Text = (ok ? "✔ " : "✖ ") + text, Foreground = ok ? Ui.Good : Ui.Bad, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 2, 0, 2) });
        }
        CheckWindows();
        var winCard = Ui.Card(Ui.Stack(winOut,
            Ui.Row(Ui.Btn("Fix for gaming", () => { _win.Notify(WindowsMouseSettings.FixForGaming() ? "Windows mouse set: acceleration off, pointer speed 6/11." : "Couldn't change the Windows mouse settings."); CheckWindows(); }, primary: true),
                   Ui.Btn("Check again", CheckWindows)),
            Ui.Note("Fix turns off \"Enhance pointer precision\" and sets pointer speed to the middle notch, for your Windows account only. You can change them back in Windows Settings → Bluetooth & devices → Mouse.")), "Windows mouse settings");

        // ---------- 3. Polling rate test ----------
        var rateText = Ui.Note("Press Start, then move the mouse quickly in circles for 3 seconds.");
        var rateCard = Ui.Card(Ui.Stack(rateText,
            Ui.Row(Ui.Btn("▶  Start polling test", () => MouseRateMeter.Run(_win, 3.0,
                s => rateText.Text = s,
                hz => rateText.Text = hz <= 0 ? "No mouse movement seen — move the mouse during the test." :
                      hz >= 900 ? $"✔ About {hz:0} Hz — full 1000 Hz polling." :
                      hz >= 450 ? $"! About {hz:0} Hz. Set polling to 1000 Hz in Razer Synapse, and use the HyperSpeed dongle (not Bluetooth)." :
                                  $"✖ About {hz:0} Hz — that's low. Use the HyperSpeed USB dongle, not Bluetooth, set 1000 Hz in Synapse, and check the battery."))),
            Ui.Note("Moving the mouse slowly reads lower than its real rate — move it fast.")), "Polling rate test");

        // ---------- 4. Calculator ----------
        var calcOut = new TextBlock { Foreground = Ui.Text, FontSize = 15, FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 6, 0, 4) };
        var sensBox = Ui.Input(st.MouseGameSens.ToString("0.00"), _ => { }, 100, app: true);
        var dpiBox = Ui.Input(st.MouseDpi.ToString(), _ => { }, 100, app: true);
        void Recalc()
        {
            double cm = MouseSens.Cm360(st.MouseDpi, st.MouseGameSens);
            calcOut.Text = $"{cm:0.0} cm per 360°  ·  eDPI {MouseSens.Edpi(st.MouseDpi, st.MouseGameSens):0}";
        }
        void Commit()
        {
            if (int.TryParse(dpiBox.Text.Trim(), out var d) && d >= 100 && d <= 32000) st.MouseDpi = d;
            if (double.TryParse(sensBox.Text.Trim().Replace(',', '.'), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var s) && s > 0 && s < 100) st.MouseGameSens = Math.Round(s, 2);
            _win.MarkSettingsChanged(); Recalc();
        }
        dpiBox.LostFocus += (_, _) => Commit(); sensBox.LostFocus += (_, _) => Commit();
        Recalc();
        var styleNote = Ui.Note(MouseSens.Styles[Math.Clamp(st.MouseStyle, 0, 2)].Why);
        var calcCard = Ui.Card(Ui.Stack(
            Ui.Row(Ui.Labeled("Mouse DPI", dpiBox), Ui.Labeled("In-game sensitivity", sensBox), Ui.Btn("Calculate", Commit)),
            calcOut,
            Ui.Labeled("How you play", Ui.Combo(MouseSens.Styles.Select(x => $"{x.Name} — {x.Cm360:0} cm/360").ToList(), Math.Clamp(st.MouseStyle, 0, 2), i =>
            { st.MouseStyle = i; styleNote.Text = MouseSens.Styles[i].Why; _win.MarkSettingsChanged(); }, 360)),
            styleNote,
            Ui.Row(
                Ui.Btn("Use the recommended sensitivity", () =>
                {
                    var s = MouseSens.SensFor(st.MouseDpi, MouseSens.Styles[Math.Clamp(st.MouseStyle, 0, 2)].Cm360);
                    st.MouseGameSens = s; sensBox.Text = s.ToString("0.00"); _win.MarkSettingsChanged(); Recalc();
                    _win.Notify($"Set in game: mouse sensitivity {s:0.00} at {st.MouseDpi} DPI");
                }, primary: true),
                Ui.Btn("Keep my feel at 1600 DPI", () =>
                {
                    var s = MouseSens.Convert(st.MouseGameSens, st.MouseDpi, 1600);
                    st.MouseDpi = 1600; st.MouseGameSens = s; dpiBox.Text = "1600"; sensBox.Text = s.ToString("0.00"); _win.MarkSettingsChanged(); Recalc();
                }),
                Ui.Btn("… at 800 DPI", () =>
                {
                    var s = MouseSens.Convert(st.MouseGameSens, st.MouseDpi, 800);
                    st.MouseDpi = 800; st.MouseGameSens = s; dpiBox.Text = "800"; sensBox.Text = s.ToString("0.00"); _win.MarkSettingsChanged(); Recalc();
                })),
            Ui.Note("cm/360 = how far you move the mouse for one full turn. It's the number that stays the same across games and DPI, so it's the one to remember.")), "Sensitivity calculator");

        // ---------- 5. Finder ----------
        var finderOut = new StackPanel();
        void ShowFinder()
        {
            finderOut.Children.Clear();
            if (_finder == null) { finderOut.Children.Add(Ui.Note("Finds YOUR best sensitivity in 7 quick rounds in the Firing Range. Each round you try two sensitivities and pick the one that felt better; the gap halves every round.")); return; }
            if (_finder.Done)
            {
                var res = _finder.Result;
                finderOut.Children.Add(new TextBlock { Text = $"Your sensitivity: {res:0.00}  ({MouseSens.Cm360(st.MouseDpi, res):0.0} cm/360 at {st.MouseDpi} DPI)", Foreground = Ui.Good, FontSize = 15, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 4, 0, 4) });
                finderOut.Children.Add(Ui.Btn("Save this sensitivity", () => { st.MouseGameSens = res; sensBox.Text = res.ToString("0.00"); _win.MarkSettingsChanged(); Recalc(); _win.Notify($"Saved: {res:0.00}"); }, primary: true));
                return;
            }
            finderOut.Children.Add(new TextBlock { Text = $"Round {_finder.Round} of {MouseSens.Finder.Rounds}", Foreground = Ui.Text, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 4, 0, 2) });
            finderOut.Children.Add(Ui.Note($"In the Firing Range, set sensitivity {_finder.Low:0.00} and flick + track targets for 30 seconds. Then set {_finder.High:0.00} and do the same. Which felt better?"));
            finderOut.Children.Add(Ui.Row(
                Ui.Btn($"{_finder.Low:0.00} (lower) felt better", () => { _finder.Pick(false); ShowFinder(); }),
                Ui.Btn($"{_finder.High:0.00} (higher) felt better", () => { _finder.Pick(true); ShowFinder(); })));
        }
        ShowFinder();
        var finderCard = Ui.Card(Ui.Stack(finderOut,
            Ui.Row(Ui.Btn("▶  Start from my sensitivity", () => { Commit(); _finder = new MouseSens.Finder(st.MouseGameSens); ShowFinder(); }, primary: true),
                   Ui.Btn("Start over", () => { _finder = null; ShowFinder(); }))), "Sensitivity finder");

        // ---------- 6. In game ----------
        var ig = new StackPanel();
        foreach (var (k, v) in MouseSens.InGame) ig.Children.Add(Ui.Note($"• {k}: {v}"));
        var inGameCard = Ui.Card(ig, "In-game settings (MW4 / Warzone, mouse & keyboard)");

        // ---------- 7. Controller pause ----------
        var padText = Ui.Note(st.OutputEnabled ? "Spartan's virtual controller is ON." : "Spartan's virtual controller is PAUSED.");
        var padCard = Ui.Card(Ui.Stack(
            Ui.Note("If both a controller and the mouse send input, CoD keeps switching between them (and between aim styles). Pause Spartan's virtual controller while you play on mouse; turn it back on when you pick up the controller."),
            padText,
            Ui.Row(Ui.Btn("Pause / resume the virtual controller", () =>
            {
                bool next = !st.OutputEnabled;
                _rt.SetOutputEnabled(next);
                padText.Text = next ? "Spartan's virtual controller is ON." : "Spartan's virtual controller is PAUSED.";
            }))), "Switching between mouse and controller");

        return Scroll(Ui.Stack(Ui.H1("Mouse"), mouseCard, calcCard, finderCard, winCard, rateCard, inGameCard, padCard));
    }
}

/// <summary>Counts raw mouse reports (WM_INPUT) for a few seconds to estimate the polling rate.</summary>
public static class MouseRateMeter
{
    [StructLayout(LayoutKind.Sequential)]
    private struct RAWINPUTDEVICE { public ushort UsagePage; public ushort Usage; public uint Flags; public IntPtr Target; }
    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool RegisterRawInputDevices(RAWINPUTDEVICE[] devices, uint count, uint size);
    private const uint RIDEV_INPUTSINK = 0x00000100, RIDEV_REMOVE = 0x00000001;
    private const int WM_INPUT = 0x00FF;
    private static bool _running;

    public static void Run(Window win, double seconds, Action<string> status, Action<double> done)
    {
        if (_running) return;
        var hwnd = new WindowInteropHelper(win).Handle;
        var src = HwndSource.FromHwnd(hwnd);
        if (src == null) { done(0); return; }
        _running = true;
        var perSecond = new List<int>(); int count = 0; double started = -1, lastTick = 0;
        var clock = System.Diagnostics.Stopwatch.StartNew();
        IntPtr Hook(IntPtr h, int msg, IntPtr w, IntPtr l, ref bool handled)
        {
            if (msg == WM_INPUT) { if (started < 0) { started = clock.Elapsed.TotalSeconds; lastTick = started; } count++; }
            return IntPtr.Zero;
        }
        src.AddHook(Hook);
        var dev = new[] { new RAWINPUTDEVICE { UsagePage = 0x01, Usage = 0x02, Flags = RIDEV_INPUTSINK, Target = hwnd } };
        RegisterRawInputDevices(dev, 1, (uint)Marshal.SizeOf<RAWINPUTDEVICE>());
        var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(250) };
        double lastCount = 0;
        timer.Tick += (_, _) =>
        {
            double now = clock.Elapsed.TotalSeconds;
            if (started >= 0 && now - lastTick >= 0.5) { perSecond.Add((int)((count - lastCount) / (now - lastTick))); lastCount = count; lastTick = now; }
            status(started < 0 ? "Move the mouse fast in circles…" : $"Measuring… {count} reports");
            if (started >= 0 && now - started >= seconds || now > seconds + 8)
            {
                timer.Stop();
                src.RemoveHook(Hook);
                var remove = new[] { new RAWINPUTDEVICE { UsagePage = 0x01, Usage = 0x02, Flags = RIDEV_REMOVE, Target = IntPtr.Zero } };
                RegisterRawInputDevices(remove, 1, (uint)Marshal.SizeOf<RAWINPUTDEVICE>());
                _running = false;
                done(perSecond.Count == 0 ? 0 : perSecond.Max());
            }
        };
        timer.Start();
    }
}
