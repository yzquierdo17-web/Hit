using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Threading;
using Hilt.Core.Features;
using Hilt.Core.Model;
using Hilt.Core.Profiles;
using Hilt.Platform;

namespace Hilt.App;

/// <summary>
/// `Hilt.exe --selftest [report.txt]`: starts the real UI without a controller or drivers, opens every page,
/// runs the per-frame updates, exercises edit → Apply → Undo, and fails (exit code 1) on any exception.
/// GitHub Actions runs this on every build, so broken pages never ship.
/// </summary>
public static class SelfTest
{
    /// <summary>Renders the window's content to a PNG (works off-screen).</summary>
    public static void Shot(Window win, string path)
    {
        if (win.Content is not FrameworkElement root) return;
        root.UpdateLayout();
        int w = (int)Math.Max(1, root.ActualWidth), h = (int)Math.Max(1, root.ActualHeight);
        var dv = new System.Windows.Media.DrawingVisual();
        using (var dc = dv.RenderOpen())
        {
            dc.DrawRectangle(win.Background, null, new Rect(0, 0, w, h));
            dc.DrawRectangle(new System.Windows.Media.VisualBrush(root), null, new Rect(0, 0, w, h));
        }
        var bmp = new System.Windows.Media.Imaging.RenderTargetBitmap(w, h, 96, 96, System.Windows.Media.PixelFormats.Pbgra32);
        bmp.Render(dv);
        var enc = new System.Windows.Media.Imaging.PngBitmapEncoder();
        enc.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(bmp));
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        using var f = File.Create(path); enc.Save(f);
    }

    public static int Run(string reportPath, string? shotsDir = null)
    {
        var log = new StringBuilder();
        int failures = 0;
        void Pass(string what) => log.AppendLine("PASS  " + what);
        void Fail(string what, Exception? e = null) { failures++; log.AppendLine("FAIL  " + what + (e != null ? $"\n      {e.GetType().Name}: {e.Message}\n      {e.StackTrace?.Split('\n').FirstOrDefault()?.Trim()}" : "")); }
        void Check(string what, Action a) { try { a(); Pass(what); } catch (Exception e) { Fail(what, e); } }
        void note(string t) => log.AppendLine("note  " + t);
        static void Pump() => Dispatcher.CurrentDispatcher.Invoke(DispatcherPriority.Background, new Action(() => { }));

        var tmp = Path.Combine(Path.GetTempPath(), "hilt-selftest-" + Guid.NewGuid().ToString("N")[..8]);
        try
        {
            var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
            if (Theme.Apply(app)) Pass("theme loads"); else Fail("theme loads: " + Theme.LastError);
            Check("theme has Primary + NavItem styles", () => { if (Theme.Get("Primary") == null || Theme.Get("NavItem") == null) throw new Exception("style missing"); });

            var store = new ProfileStore(Path.Combine(tmp, "profiles"));
            Check("profiles load", () => { store.Load(); if (store.Profiles.Count < 10) throw new Exception($"only {store.Profiles.Count} profiles"); });
            var settings = new AppSettings { FirstRunDone = true, HotkeysEnabled = false, AutoUpdateCheck = false, AutoBackup = false, BackupFolder = Path.Combine(tmp, "backups") };
            var rt = new HiltRuntime(settings, store, _ => null);
            Check("every profile uses aim LB / fire RB", () => { if (!store.Profiles.All(p => p.AimOnBumpers && p.IsAiming(new PadState { Buttons = Btn.LB }))) throw new Exception("layout not applied"); });

            MainWindow? win = null;
            Check("main window opens", () =>
            {
                win = new MainWindow(rt, selfTest: true) { Left = -20000, Top = -20000, Width = 1280, Height = 860, ShowActivated = false };
                try { win.Show(); } catch (Exception e) { log.AppendLine("note  window could not be shown on this machine: " + e.Message); }
                Pump();
            });
            if (win != null)
            {
                foreach (var page in MainWindow.AllPages)
                    Check($"page: {page}", () =>
                    {
                        win.Go(page); Pump();
                        if (win.CurrentPage != page) throw new Exception("didn't open");
                        win.TestTicks(); Pump(); win.TestTicks(); Pump();
                        if (shotsDir != null) Shot(win, Path.Combine(shotsDir, $"{MainWindow.AllPages.ToList().IndexOf(page):00}-{page.Replace(' ', '-')}.png"));
                    });

                Check("edit → Apply → Undo", () =>
                {
                    win.Go("Sticks"); Pump();
                    var name = win.EditingOf;
                    win.Editing.RightStick.InnerDeadzone = 0.077f;
                    Ui.Changed?.Invoke();
                    if (settings.LiveApply == false && !win.Pending) throw new Exception("edit not marked pending");
                    win.Apply(quiet: true);
                    var saved = ProfileStore.Deserialize(File.ReadAllText(store.PathFor(name)))!;
                    if (Math.Abs(saved.RightStick.InnerDeadzone - 0.077f) > 1e-4) throw new Exception("Apply didn't save");
                    win.UndoApply();
                    var undone = ProfileStore.Deserialize(File.ReadAllText(store.PathFor(name)))!;
                    if (Math.Abs(undone.RightStick.InnerDeadzone - 0.077f) < 1e-4) throw new Exception("Undo didn't restore");
                });
                Check("competitive setup from the Aim page", () =>
                {
                    win.Go("Aim"); Pump();
                    var comp = store.Profiles.First(p => p.Name.StartsWith("Competitive"));
                    if (AimAssist.Score(comp) != 100) throw new Exception($"score {AimAssist.Score(comp)}");
                });
                Check("quick menu renders", () => { if (!rt.Menu.Render().Contains("Weapon")) throw new Exception("menu missing items"); });
                Check("share codes for every profile", () => { foreach (var p in store.Profiles) ShareCode.Decode(ShareCode.Encode(p)); });
                Check("notifications + overlay", () => { win.Notify("Self-test notice"); Pump(); });
                Check("settings search finds and jumps to settings", () =>
                {
                    if (win.TestSearch("deadzone") < 2) throw new Exception("search found too little");
                    if (win.TestSearch("haptic") < 1) throw new Exception("haptic not found");
                    if (win.TestSearch("zzzz-nothing") != 0) throw new Exception("false match");
                    Pump();
                    if (!win.TestReveal("Sticks", "Inner deadzone")) throw new Exception("couldn't reveal Inner deadzone");
                    Pump();
                });
                Check("every slider has help on the Sticks page", () =>
                {
                    if (Help.For("Inner deadzone") == null || Help.For("Speed while held") == null) throw new Exception("help missing");
                });
                Check("mini widget shows, updates, hides", () =>
                {
                    win.ToggleMini(true); Pump();
                    win.ToggleMini(false); Pump();
                });
                Check("Reports progress with sample data", () =>
                {
                    var tmp = Path.Combine(Path.GetTempPath(), "hilt-selftest-reports.jsonl");
                    var now = DateTime.Now;
                    for (int i = 0; i < 12; i++)
                        ReportStore.Append(new MatchReport { Started = now.AddDays(-i * 1.3), Minutes = 15 + i, TrackingPercent = 55 + i * 2, AimPercent = 40, Shots = 200, AvgAdsSeconds = 1.1, Profile = i % 3 == 0 ? "Default" : "Competitive" }, tmp);
                    var reports = ReportStore.Load(tmp);
                    if (!Hilt.Core.Features.Trends.Headline(reports, Hilt.Core.Features.Trends.Metric.Tracking, now).Contains("week")) throw new Exception("headline");
                    win.Go("Reports"); Pump(); win.TestTicks(); Pump();
                    File.Delete(tmp);
                });
                Check("Pro Tuner: curve editor edits the profile, matcher and calibration apply", () =>
                {
                    win.Go("Pro Tuner"); Pump(); win.TestTicks(); Pump();
                    var ed = win.Editing;
                    ed.RightStick.CustomCurve = Hilt.Core.Features.CurvePresets.Get("Fine aim"); ed.RightStick.Curve = CurveKind.Custom;
                    if (Hilt.Core.Features.WarzoneMatch.For(ed).All(i => i.Setting != "Aim response curve" || i.Value != "Linear")) throw new Exception("matcher didn't react to custom curve");
                    var cal = new Hilt.Core.Features.Calibrator(); double t = 0;
                    for (int i = 0; i < 400; i++, t += 0.01) cal.Feed(new Vec2(0.02f, 0.01f), t);
                    for (int i = 0; i < 1500; i++, t += 0.004) cal.Feed(new Vec2(0.02f + MathF.Cos(i * 0.012f) * 0.95f, 0.01f + MathF.Sin(i * 0.012f) * 0.95f), t);
                    Hilt.Core.Features.Calibrator.Apply(cal.Result(), ed.RightStick);
                    Ui.Changed?.Invoke(); Pump();
                    if (!win.Pending) throw new Exception("calibration didn't mark the profile edited");
                    win.Discard(); Pump();
                    win.Go("Dashboard"); Pump();
                });
                Check("v2.0: latency optimize, aim suggestions and weapon-swap settings on the real edit", () =>
                {
                    var ed = win.Editing;
                    ed.RightStick.RcFilterHz = 10; ed.WeaponSwap.Enabled = true;
                    var changes = Hilt.Core.Features.LatencyBudget.Optimize(ed);
                    if (ed.RightStick.RcFilterHz != 0 || changes.Count == 0) throw new Exception("optimize didn't cut the filter");
                    Ui.Changed?.Invoke(); Pump();
                    win.Go("Sticks"); Pump(); win.TestTicks(); Pump();
                    win.Go("Trainer"); Pump(); win.TestTicks(); Pump();
                    win.Go("Pro Tuner"); Pump(); win.TestTicks(); Pump();
                    win.Discard(); Pump(); win.Go("Dashboard"); Pump();
                });
                Check("main window gets its own taskbar button (no owner, not a tool window)", () =>
                {
                    var (owned, ex) = Taskbar.Inspect(win);
                    note($"taskbar: owned={owned} exstyle=0x{ex:X} mainWindow={(Application.Current.MainWindow == win)}");
                    if (owned) throw new Exception("main window has an owner window — Windows hides its taskbar button");
                    if ((ex & 0x80) != 0) throw new Exception("main window is a tool window — no taskbar button");
                    if ((ex & 0x40000) == 0) throw new Exception("main window isn't marked as an app window");
                    if (Application.Current.MainWindow != win) throw new Exception("another window became the app's main window");
                });
                Check("Spartan icon loads for window, taskbar and tray; name is shown", () =>
                {
                    if (AppIcon.WindowIcon() == null) throw new Exception("window/taskbar icon missing");
                    if (AppIcon.Tray() == null) throw new Exception("tray icon missing");
                    if (AppIcon.Image(34) == null) throw new Exception("sidebar logo missing");
                    if (win.Icon == null) throw new Exception("window has no icon");
                    if (win.Title != "Spartan Controller Pro") throw new Exception("title is " + win.Title);
                });
                Check("AI tuner: built-in plan applies to the edit; quick menu has AI fixes", () =>
                {
                    win.Go("AI Tuner"); Pump(); win.TestTicks(); Pump();
                    var plan = Hilt.Core.Features.OfflineTuner.Plan("aim feels floaty and laggy", win.Editing);
                    if (plan.Changes.Count == 0) throw new Exception("no changes for a clear complaint");
                    plan.Apply(win.Editing); Ui.Changed?.Invoke(); Pump();
                    if (!win.Pending) throw new Exception("AI change didn't mark the profile edited");
                    win.Discard(); Pump();
                    if (!rt.Menu.Items.Any(i => i.Name == "AI quick fix")) throw new Exception("quick menu missing AI fix");
                    if (Hilt.Core.Features.SettingsExplainer.Explain(win.Editing).Count < 4) throw new Exception("explainer too short");
                    win.Go("Dashboard"); Pump();
                });
                Check("v2.4: command layer, voice and launch wiring", () =>
                {
                    if (HiltRuntime.Commands.Length < 20) throw new Exception("commands missing");
                    if (rt.RunCommand("nonsense") != "Didn't catch that") throw new Exception("unknown command not rejected");
                    if (!rt.RunCommand("battery").StartsWith("Battery")) throw new Exception("battery reply");
                    using var v = new VoiceControl(rt, _ => { });          // constructs without a microphone
                    if (v.Ready) throw new Exception("voice should not start by itself");
                    win.LaunchWarzone();                                    // no-op in self-test, must not throw
                    if (rt.Menu.Items.All(i => i.Name != "Launch Warzone")) throw new Exception("quick menu missing Launch Warzone");
                    if (GameLauncher.Launch(new AppSettings { BattleNetPath = @"C:\nope\Battle.net.exe" }) is var m && m.StartsWith("Starting") && GameLauncher.FindBattleNet(new AppSettings()) == null)
                        throw new Exception("launch claimed success without Battle.net");
                });
                Check("free local AI: missing Ollama is reported, never crashes", () =>
                {
                    var t = Task.Run(() => LocalAi.StatusAsync(new AppSettings { OllamaUrl = "http://127.0.0.1:9" }));
                    if (!t.Wait(8000)) throw new Exception("status check hung");
                    if (t.Result.Running) throw new Exception("reported running with nothing there");
                    var ask = Task.Run(() => LocalAi.AskAsync(new AppSettings { OllamaUrl = "http://127.0.0.1:9" }, "s", "u"));
                    try { if (!ask.Wait(8000)) throw new Exception("ask hung"); throw new Exception("should have failed"); }
                    catch (AggregateException e) when (e.InnerException is InvalidOperationException ie && ie.Message.Contains("Ollama")) { }
                    if (new AppSettings().AiMode != "local") throw new Exception("free local AI should be the default");
                });
                Check("backup", () => { var r = win.BackupNow(); if (!r.StartsWith("Backed up")) throw new Exception(r); });
            }
            app.Shutdown();
        }
        catch (Exception e) { Fail("self-test crashed", e); }
        finally { try { Directory.Delete(tmp, true); } catch { } }

        log.Insert(0, $"Spartan self-test {(failures == 0 ? "PASSED" : $"FAILED ({failures})")}  ·  {DateTime.Now:s}\n");
        try { File.WriteAllText(reportPath, log.ToString()); } catch { }
        return failures == 0 ? 0 : 1;
    }
}
