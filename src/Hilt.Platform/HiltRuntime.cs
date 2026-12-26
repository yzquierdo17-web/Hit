using System.Collections.Concurrent;
using System.Diagnostics;
using Hilt.Core.Diagnostics;
using Hilt.Core.Engine;
using Hilt.Core.Model;
using Hilt.Core.Profiles;

namespace Hilt.Platform;

/// <summary>A virtual controller that games see (implemented with ViGEm in the app).</summary>
public interface IVirtualPad : IDisposable
{
    VirtualPadType Type { get; }
    void Update(in OutputPad pad);
    /// <summary>XInput slot (0-3) if known, else -1.</summary>
    int UserIndex { get; }
    /// <summary>Game asked for vibration: (low/large motor, high/small motor) 0..1.</summary>
    event Action<float, float>? Rumble;
}

public sealed record Snapshot(
    PadState Raw, PadState Processed, OutputPad Output, Vec2 GyroRate, bool GyroActive, int Layer, bool TurboOn,
    string Profile, string? Foreground, DeviceInfo? Device, double LoopHz, double InputHz, bool Connected, bool OutputOn, string Status,
    string? Menu = null, Btn PaddlesFromSdl = Btn.None, Btn PaddlesFromKeys = Btn.None, double LatencyAvgMs = 0, double LatencyP99Ms = 0);

/// <summary>
/// Runs everything on one high-priority thread: read controller → map → write virtual pad / keys / mouse.
/// The UI only reads Snapshot and calls the public methods.
/// </summary>
public sealed class HiltRuntime : IDisposable
{
    private readonly Func<VirtualPadType, IVirtualPad?> _padFactory;
    private readonly ConcurrentQueue<Action> _jobs = new();
    private Thread? _thread; private volatile bool _run;
    private IVirtualPad? _pad;
    private readonly Sink _sink;
    private float _rumbleLow, _rumbleHigh; private bool _rumbleDirty;
    private Snapshot _snap;
    private readonly object _snapLock = new();
    private string _status = "Starting…";

    public AppSettings Settings { get; }
    public ProfileStore Store { get; }
    public MappingEngine Engine { get; } = new();
    public SdlGamepadSource Source { get; } = new();
    public PaddleKeyHook Hook { get; } = new();
    public PollingMeter InputRate { get; } = new();
    public StickAnalyzer LeftAnalyzer { get; } = new();
    public StickAnalyzer RightAnalyzer { get; } = new();
    public TriggerAnalyzer LtAnalyzer { get; } = new();
    public TriggerAnalyzer RtAnalyzer { get; } = new();
    public ButtonTester Tester { get; } = new();
    public LatencyMeter Latency { get; } = new();
    public TrackingMeter Tracking { get; } = new();
    public Hilt.Core.Features.DriftWatch Drift { get; } = new();
    public Hilt.Core.Features.SessionTracker Sessions { get; } = new();
    /// <summary>Raised (engine thread) when a play session ends with a report.</summary>
    public event Action<Hilt.Core.Features.MatchReport>? Report;
    private readonly HashSet<string> _driftWarned = new();
    private double _lastDriftCheck;
    private bool _fgIsGame;
    private readonly Hilt.Core.Features.HapticShots _haptic = new();
    private readonly Hilt.Core.Features.ThumbRest _thumbRest = new();
    private int _buzzLeft; private double _nextBuzz;
    public int ThumbRestAlerts => _thumbRest.Alerts;
    private volatile bool _endSessionRequested;
    public void EndSessionNow() => _endSessionRequested = true;

    private List<double>? _rateTimes; // filled by the engine thread for SDL devices during a test

    /// <summary>
    /// Measures the controller's real report rate for `seconds` while you spin a stick.
    /// X-input: polls Windows thousands of times a second and timestamps every new packet.
    /// Other modes: timestamps every changed report the engine sees.
    /// </summary>
    public async Task<ReportRate.Result> MeasureReportRateAsync(double seconds = 5)
    {
        int slot = Source.DirectSlot;
        if (slot >= 0)
        {
            return await Task.Run(() =>
            {
                var times = new List<double>(20000);
                var sw = Stopwatch.StartNew(); uint last = 0; bool first = true;
                var prio = Thread.CurrentThread.Priority; Thread.CurrentThread.Priority = ThreadPriority.Highest;
                try
                {
                    while (sw.Elapsed.TotalSeconds < seconds)
                    {
                        if (XInputDirect.Get(slot, out var st))
                        {
                            if (first) { last = st.Packet; first = false; }
                            else if (st.Packet != last) { last = st.Packet; times.Add(sw.Elapsed.TotalSeconds); }
                        }
                        Thread.SpinWait(20);
                    }
                }
                finally { Thread.CurrentThread.Priority = prio; }
                return ReportRate.Analyze(times);
            });
        }
        var list = new List<double>(20000);
        _rateTimes = list;
        await Task.Delay(TimeSpan.FromSeconds(seconds));
        _rateTimes = null;
        lock (list) return ReportRate.Analyze(list.ToList());
    }
    public QuickMenu Menu { get; } = new();
    /// <summary>Set to a new recording to capture raw input; null when not recording.</summary>
    public InputRecording? Recording { get; set; }
    public RemoteServer? Remote { get; private set; }
    public bool Analyzing { get; set; }
    /// <summary>Updated every 2 s on the engine thread.</summary>
    public BatteryInfo Battery { get; private set; } = new(-1, "Disconnected", "-");
    private bool _lowWarned;
    public Profile Active => _previewBase ?? Engine.Profile;
    private volatile Profile? _previewBase;
    /// <summary>True while a test setup (A/B tuner) temporarily drives the engine.</summary>
    public bool Previewing => _previewBase != null;

    /// <summary>
    /// Temporarily run the engine with <paramref name="p"/> without saving or switching profiles (A/B tuner).
    /// Pass null to go back to the real active profile.
    /// </summary>
    public void Preview(Profile? p) => Post(() =>
    {
        if (p == null)
        {
            if (_previewBase == null) return;
            var back = _previewBase; _previewBase = null;
            Engine.ReleaseAll(_sink); Engine.SetProfile(back);
            return;
        }
        _previewBase ??= Engine.Profile;
        ApplyAimLayout(p);
        Engine.ReleaseAll(_sink); Engine.SetProfile(p);
    });
    /// <summary>Raised on the engine thread. UI must marshal to its own thread.</summary>
    public event Action<string>? Notice;
    /// <summary>A controller nobody has set up yet was connected (engine thread).</summary>
    public event Action<DeviceInfo>? NewController;
    public readonly Hilt.Core.Features.HealthMonitor Health = new();
    private string _devKey = "";
    private int _aiFix; private List<Hilt.Core.Features.AiChange>? _aiUndo; private string _aiUndoName = "";
    public string ControllerKeyNow => _devKey;
    public event Action? ProfileChanged;
    public event Action<EngineEvent>? EngineEvent;

    public HiltRuntime(AppSettings settings, ProfileStore store, Func<VirtualPadType, IVirtualPad?> padFactory)
    {
        Settings = settings; Store = store; _padFactory = padFactory;
        _sink = new Sink(this);
        _snap = new Snapshot(default, default, default, default, false, 0, true, "", null, null, 0, 0, false, false, "");
        Engine.Event += OnEngineEvent;
        Engine.MenuNavigate += n => Menu.Navigate(n);
        Sessions.Finished += r =>
        {
            var pr = Engine.Profile;
            r.RightDeadzone = pr.RightStick.InnerDeadzone; r.RightSensitivity = pr.RightStick.Sensitivity; r.RightCurve = pr.RightStick.Curve.ToString();
            r.AdsScale = pr.AimSlowdown.Enabled ? pr.AimSlowdown.Scale : 1f; r.AdsCurve = pr.AimSlowdown.UseAdsCurve;
            try { Hilt.Core.Features.ReportStore.Append(r); } catch { }
            Notice?.Invoke($"Match report: {r.Summary}");
            Report?.Invoke(r);
            if (Settings.StickyAutoLearn && pr.Name == Hilt.Core.Features.Sticky.Name && r.Minutes >= 3) LearnSticky(pr);
        };
        BuildMenu();
        // One control layout for every profile (aim LB / fire RB by default).
        foreach (var prof in Store.Profiles)
            if (prof.AimOnBumpers != Settings.AimOnBumpers) { prof.SetAimOnBumpers(Settings.AimOnBumpers); try { Store.Save(prof); } catch { } }
        var first = (Pinned ? Store.Profiles.FirstOrDefault(p => p.Name == Settings.PinnedProfile) : null)
                    ?? Store.Profiles.FirstOrDefault(p => p.Name == Settings.LastProfile) ?? Store.Profiles.FirstOrDefault() ?? Presets.Default();
        ApplyAimLayout(first);
        Engine.SetProfile(first);
    }

    public Snapshot Snapshot { get { lock (_snapLock) return _snap; } }

    /// <summary>Spartan Sticky learns one small step from your history after a match (undo with UndoStickyLearn).</summary>
    private void LearnSticky(Profile current)
    {
        try
        {
            var step = Hilt.Core.Features.StickyLearn.Learn(current, Hilt.Core.Features.ReportStore.Load());
            if (step.Changes.Count == 0) return;
            Settings.StickyUndo = ProfileStore.Serialize(current);
            try { Settings.Save(); } catch { }
            var stored = Store.Profiles.FirstOrDefault(x => x.Name == current.Name);
            var next = stored != null ? Store.Replace(stored, step.Next) : step.Next;
            if (stored == null) Store.Profiles.Add(next);
            Store.Save(next);
            Post(() => { if (Engine.Profile.Name == next.Name) { ApplyAimLayout(next); Engine.SetProfile(next); } });
            ProfileChanged?.Invoke();
            Notice?.Invoke("Sticky learned from this match: " + string.Join(", ", step.Changes) + "  (Aim page → Undo)");
        }
        catch { }
    }

    public bool CanUndoStickyLearn => Settings.StickyUndo.Length > 0;

    public void UndoStickyLearn()
    {
        var old = ProfileStore.Deserialize(Settings.StickyUndo);
        Settings.StickyUndo = ""; try { Settings.Save(); } catch { }
        if (old == null) return;
        var stored = Store.Profiles.FirstOrDefault(x => x.Name == old.Name);
        var p = stored != null ? Store.Replace(stored, old) : old;
        if (stored == null) Store.Profiles.Add(p);
        Store.Save(p);
        Post(() => { if (Engine.Profile.Name == p.Name) { ApplyAimLayout(p); Engine.SetProfile(p); } });
        ProfileChanged?.Invoke();
        Notice?.Invoke("Sticky's last learning step undone.");
    }

    private void BuildMenu()
    {
        Menu.Items.Add(new("Profile", () => Engine.Profile.Name, d =>
        {
            var l = Store.Profiles; if (l.Count == 0) return;
            int i = (l.IndexOf(Engine.Profile) + d + l.Count) % l.Count; SelectProfile(l[i]);
        }));
        Menu.Items.Add(new("Gyro", () => Engine.Profile.Gyro.Output == GyroOutput.Off ? "off in this profile" : Engine.GyroUserEnabled ? "on" : "paused",
            _ => Engine.GyroUserEnabled = !Engine.GyroUserEnabled));
        Menu.Items.Add(new("Aim slowdown", () => Engine.Profile.AimSlowdown.Enabled ? $"on ({Engine.Profile.AimSlowdown.Scale * 100:0}%)" : "off",
            _ => { Engine.Profile.AimSlowdown.Enabled = !Engine.Profile.AimSlowdown.Enabled; Dirty = true; }));
        Menu.Items.Add(new("Slowdown amount", () => $"{Engine.Profile.AimSlowdown.Scale * 100:0}%",
            d => { var a = Engine.Profile.AimSlowdown; a.Scale = Math.Clamp(a.Scale + d * 0.05f, 0.2f, 1f); Dirty = true; }));
        Menu.Items.Add(new("Right stick sensitivity", () => $"{Engine.Profile.RightStick.Sensitivity:0.00}",
            d => { var r = Engine.Profile.RightStick; r.Sensitivity = Math.Clamp(r.Sensitivity + d * 0.05f, 0.3f, 2.5f); Dirty = true; }));
        Menu.Items.Add(new("AI quick fix", () => $"◀ {Hilt.Core.Features.OfflineTuner.QuickFixes[_aiFix]} ▶",
            d => _aiFix = (_aiFix + d + Hilt.Core.Features.OfflineTuner.QuickFixes.Length) % Hilt.Core.Features.OfflineTuner.QuickFixes.Length));
        Menu.Items.Add(new("AI fix: ▶ apply  ◀ undo", () => _aiUndo == null ? "nothing applied" : $"applied: {_aiUndoName}",
            d => { if (d > 0) ApplyQuickFix(_aiFix); else UndoQuickFix(); }));
        Menu.Items.Add(new("Launch Warzone", () => "▶ check + launch", d => { if (d > 0) LaunchRequested?.Invoke(); }));
        Menu.Items.Add(new("Weapon", () => Engine.ActiveWeapon is { } w ? $"{w.Name} ({w.Scale * 100:0}% speed)" : "—", d => Engine.StepWeapon(d)));
        Menu.Items.Add(new("Sniper mode", () => Engine.PrecisionOn ? $"on ({Engine.Profile.Precision.Scale * 100:0}% speed)" : "off",
            _ => Engine.PrecisionOn = !Engine.PrecisionOn));
        Menu.Items.Add(new("Turbo", () => Engine.TurboEnabled ? "on" : "off", _ => Engine.TurboEnabled = !Engine.TurboEnabled));
        Menu.Items.Add(new("Rumble", () => $"{Engine.Profile.Rumble.Strength * 100:0}%",
            d => { var r = Engine.Profile.Rumble; r.Strength = Math.Clamp(r.Strength + d * 0.1f, 0f, 2f); Dirty = true; Source.Rumble(0.5f * r.Strength, 0.5f * r.Strength, 150); }));
        Menu.Items.Add(new("Send to games", () => Settings.OutputEnabled ? "on" : "off", _ => SetOutputEnabled(!Settings.OutputEnabled)));
        Menu.Items.Add(new("Battery", () => Battery.Percent >= 0 ? $"{Battery.Percent}% {Battery.State}" : Battery.Connection, _ => { }));
    }

    /// <summary>Set when something on the engine side changed the profile; the UI saves it.</summary>
    public volatile bool Dirty;

    public void StartRemote()
    {
        Remote?.Dispose(); Remote = null;
        if (!Settings.RemoteEnabled && !Settings.OverlayEnabled) return;
        try
        {
            Remote = new RemoteServer(this); Remote.Start();
            if (Settings.RemoteEnabled) Notice?.Invoke($"Phone remote on {Remote.Url}");
            if (Settings.OverlayEnabled) Notice?.Invoke($"Stream overlay: {Remote.OverlayUrl}");
        }
        catch (Exception e) { Notice?.Invoke("Phone remote couldn't start: " + e.Message); Remote = null; }
    }

    public void Start()
    {
        Hook.SetMap(Settings.PaddleKeys);
        if (Settings.PaddleKeyCapture) Hook.Start();
        _run = true;
        _thread = new Thread(Loop) { IsBackground = true, Name = "Spartan engine", Priority = ThreadPriority.Highest };
        _thread.Start();
        StartRemote();
    }

    /// <summary>Run an action on the engine thread (safe place to touch Engine/Source/profile objects).</summary>
    public void Post(Action a) => _jobs.Enqueue(a);

    /// <summary>Makes a profile follow the app-wide aim/fire layout (LB/RB or LT/RT).</summary>
    public void ApplyAimLayout(Profile p) { if (p.AimOnBumpers != Settings.AimOnBumpers) p.SetAimOnBumpers(Settings.AimOnBumpers); }

    /// <summary>Change the app-wide layout and apply it to every profile now.</summary>
    public void SetAimLayout(bool bumpers)
    {
        Settings.AimOnBumpers = bumpers;
        try { Settings.Save(); } catch { }
        foreach (var prof in Store.Profiles) { ApplyAimLayout(prof); try { Store.Save(prof); } catch { } }
        Post(() => ApplyAimLayout(Engine.Profile));
        Notice?.Invoke(bumpers ? "Layout: aim LB · fire RB (all profiles)" : "Layout: aim LT · fire RT (all profiles)");
    }

    public void SwitchProfile(Profile p, bool announce = true) => Post(() =>
    {
        _previewBase = null;   // a real switch always ends a test preview
        ApplyAimLayout(p);
        Engine.ReleaseAll(_sink);
        Engine.SetProfile(p);
        Settings.LastProfile = p.Name;
        EnsurePad();
        if (p.Rumble.Feedback) Source.Rumble(0.2f, 0.4f, 80);
        if (p.Light.Enabled && !p.Light.BatteryColor) Source.SetLed(p.Light.R, p.Light.G, p.Light.B);
        _lastLed = -10;
        ProfileChanged?.Invoke();
        if (announce) Notice?.Invoke($"Profile: {p.Name}");
    });

    /// <summary>User picked a profile by hand: keep it until a different program comes to the front.</summary>
    /// <summary>You chose this profile: it stays active (no switching by game) until you choose another or call <see cref="AutoByGame"/>.</summary>
    public void SelectProfile(Profile p)
    {
        Settings.PinnedProfile = p.Name;
        // Remember this profile for the controller that's connected right now.
        var key = Hilt.Core.Features.ControllerKey.For(Source.Current);
        if (key.Length > 0) Settings.ControllerProfiles[key] = p.Name;
        try { Settings.Save(); } catch { }
        SwitchProfile(p);
    }
    /// <summary>Go back to switching profiles automatically by the game in front.</summary>
    public void AutoByGame()
    {
        Settings.PinnedProfile = "";
        try { Settings.Save(); } catch { }
    }
    public bool Pinned => !string.IsNullOrEmpty(Settings.PinnedProfile);
    private volatile string? _lastFg;

    public void SetOutputEnabled(bool on) => Post(() =>
    {
        Settings.OutputEnabled = on;
        if (!on) { Engine.ReleaseAll(_sink); _pad?.Dispose(); _pad = null; Source.VirtualSlot = -1; Source.VirtualKnown = true; }
        else EnsurePad();
    });

    public void UseDevice(DeviceInfo d) => Post(() => { Settings.PreferredDevicePath = d.Path; Source.PreferredPath = d.Path; Source.Open(d); });

    public void TestRumble() => Post(() => Source.Rumble(0.8f, 0.8f, 400));

    /// <summary>Everything needed to work out why a game isn't responding. Paste it to whoever's helping.</summary>
    public string Diagnostics()
    {
        var s = Snapshot; var d = s.Device; var b = Battery;
        var sb = new System.Text.StringBuilder();
        sb.AppendLine($"Spartan {typeof(HiltRuntime).Assembly.GetName().Version}  ·  {DateTime.Now:s}  ·  Windows {Environment.OSVersion.Version}");
        sb.AppendLine($"Profile: {s.Profile}  ·  output type {Engine.Profile.Output}  ·  send to games: {Settings.OutputEnabled}  ·  auto-switch: {Settings.AutoSwitchProfiles}");
        sb.AppendLine($"Virtual pad: {(s.OutputOn ? "ON" : "OFF")}  ·  {(_pad != null ? $"{_pad.Type}, XInput slot {(_pad.UserIndex >= 0 ? (_pad.UserIndex + 1).ToString() : "unknown")}" : "none")}  ·  status: {s.Status}");
        sb.AppendLine($"Controller: {(d == null ? "none" : $"{d.Name} [{d.Vendor:X4}:{d.Product:X4}] mode {d.Mode}, gyro {d.HasGyro}")}  ·  read via {Source.Backend}  ·  virtual slot {(Source.VirtualKnown ? (Source.VirtualSlot >= 0 ? (Source.VirtualSlot + 1).ToString() : "none") : "probing")}");
        sb.AppendLine($"Timing: {(_timerPrecise ? "precise (spin)" : "timer")}");
        if (_lastError.Length > 0) sb.AppendLine($"Last engine error: {_lastError}");
        sb.AppendLine($"Input: {s.InputHz:0}/s  ·  engine {s.LoopHz:0} Hz  ·  battery {b.Percent}% {b.State} {b.Connection}");
        sb.AppendLine($"Raw now: buttons {s.Raw.Buttons}  L {s.Raw.LeftStick}  R {s.Raw.RightStick}  LT {s.Raw.LeftTrigger:0.00} RT {s.Raw.RightTrigger:0.00}");
        sb.AppendLine($"Sent now: buttons {s.Output.Buttons}  L {s.Output.LeftStick}  R {s.Output.RightStick}  LT {s.Output.LeftTrigger:0.00} RT {s.Output.RightTrigger:0.00}");
        try { var hh = HidHide.Check(); sb.AppendLine("HidHide: " + hh.Summary); foreach (var xd in hh.Xusb) sb.AppendLine($"  {xd.Kind} {(xd.IsVirtual ? "virtual" : "REAL")}: {xd.InstanceId}  (parent {xd.ParentId})"); }
        catch (Exception e) { sb.AppendLine("HidHide check failed: " + e.Message); }
        sb.AppendLine($"Quick menu open: {Engine.MenuOpen}  ·  paddle key hook: {Hook.Running}  ·  HidHide installed: {HidHide.Installed}");
        sb.AppendLine($"In front: {s.Foreground ?? "-"}  ·  Steam running: {System.Diagnostics.Process.GetProcessesByName("steam").Length > 0}");
        sb.AppendLine("SDL devices:");
        foreach (var x in Source.Devices) sb.AppendLine($"  {x.Name} [{x.Vendor:X4}:{x.Product:X4}] {x.Mode}{(x.Index == d?.Index ? "  ← in use" : "")}");
        try { sb.AppendLine(XInputDirect.Describe(_pad?.UserIndex ?? -1)); } catch (Exception e) { sb.AppendLine("XInput check failed: " + e.Message); }
        return sb.ToString();
    }

    private long _probeUntil;
    private string _lastError = "";
    private double _lastGameLog;
    public static string GameLogPath => Path.Combine(Path.GetDirectoryName(AppSettings.FilePath)!, "game-log.txt");

    /// <summary>
    /// While a game is in front, write a line every 0.5 s: what Hilt reads, what it sends, and whether Windows'
    /// controller slots are updating. Keeps the last ~2 MB. Used to see exactly where input stops in a game.
    /// </summary>
    private void GameLog(double now, string? fg, bool ok, in PadState raw)
    {
        if (fg == null || fg.Equals("Hilt.exe", StringComparison.OrdinalIgnoreCase) || now - _lastGameLog < 0.5) return;
        _lastGameLog = now;
        try
        {
            string Slot(int i) => i < 0 ? "-" : XInputDirect.Get(i, out var st) ? $"pkt {st.Packet} LX {st.Pad.LX} btn {st.Pad.Buttons:X4}" : "empty";
            var o = Engine.LastOutput;
            var line = $"{DateTime.Now:HH:mm:ss.fff} fg={fg} prof={Engine.Profile.Name} ok={ok} via={Source.Backend} vslot={(Source.VirtualKnown ? Source.VirtualSlot + 1 : 0)} " +
                       $"pad={(_pad != null ? "on" : "OFF")} loop={InputRate.Hz:0}/{_loopHzForLog:0} " +
                       $"raw[b={raw.Buttons} L={raw.LeftStick} R={raw.RightStick} LT={raw.LeftTrigger:0.00} RT={raw.RightTrigger:0.00}] " +
                       $"sent[b={o.Buttons} L={o.LeftStick} R={o.RightStick} LT={o.LeftTrigger:0.00} RT={o.RightTrigger:0.00}] " +
                       $"real({Slot(Source.DirectSlot)}) virtual({Slot(Source.VirtualKnown ? Source.VirtualSlot : -1)}) menu={Engine.MenuOpen}" +
                       (_lastError.Length > 0 ? $" err={_lastError}" : "");
            var f = new FileInfo(GameLogPath);
            if (f.Exists && f.Length > 2_000_000) { File.Move(GameLogPath, GameLogPath + ".old", true); }
            File.AppendAllText(GameLogPath, line + Environment.NewLine);
        }
        catch { }
    }
    private double _loopHzForLog;
    private volatile bool _timerPrecise;
    private static readonly OutputPad Probe = new() { LeftTrigger = 90 / 255f, RightTrigger = 60 / 255f };

    /// <summary>
    /// Sends a short, unusual trigger pattern through the virtual pad and looks for it in the four XInput slots.
    /// Whichever slot shows it is Hilt's own pad; every other slot is a real controller.
    /// </summary>
    private void ProbeVirtualSlot()
    {
        if (_pad == null || _pad.Type != VirtualPadType.Xbox360) { Source.VirtualKnown = true; return; }
        if (_pad.UserIndex >= 0) { Found(_pad.UserIndex, "reported by ViGEm"); return; }
        _pad.Update(Probe);
        for (int slot = 0; slot < 4; slot++)
            if (XInputDirect.Get(slot, out var st) && st.Pad.LeftTrigger == 90 && st.Pad.RightTrigger == 60 && st.Pad.Buttons == 0) { Found(slot, "found by test signal"); return; }
        if (Environment.TickCount64 > _probeUntil)
        {
            Source.VirtualKnown = true; Source.VirtualSlot = -1;
            _status = "Couldn't tell which X-input slot is Spartan's virtual pad — pick your controller on the Dashboard.";
            Notice?.Invoke(_status);
        }

        void Found(int slot, string how)
        {
            Source.VirtualSlot = slot; Source.VirtualKnown = true;
            _pad.Update(default);
            _status = $"Virtual Xbox pad is X-input slot {slot + 1} ({how})";
        }
    }

    private void EnsurePad()
    {
        var want = Settings.OutputEnabled ? Engine.Profile.Output : VirtualPadType.None;
        if (_pad?.Type == want) return;
        _pad?.Dispose(); _pad = null;
        if (want == VirtualPadType.None) { Source.VirtualSlot = -1; Source.VirtualKnown = true; return; }
        try
        {
            _pad = _padFactory(want);
            if (_pad != null)
            {
                _pad.Rumble += (l, h) => { _rumbleLow = l; _rumbleHigh = h; _rumbleDirty = true; };
                // A virtual Xbox pad takes an XInput slot; find out which before reading X-input controllers.
                if (want == VirtualPadType.Xbox360) { Source.VirtualKnown = false; Source.VirtualSlot = -1; _probeUntil = Environment.TickCount64 + 4000; }
                else { Source.VirtualKnown = true; Source.VirtualSlot = -1; }
                _status = $"Virtual {want} pad connected" + (_pad.UserIndex >= 0 ? $" (player {_pad.UserIndex + 1})" : "");
            }
        }
        catch (Exception e)
        {
            _pad = null;
            _status = "Virtual pad unavailable: " + e.Message;
            Notice?.Invoke("ViGEmBus driver missing? Install it from Setup → Drivers.");
        }
    }

    private void Loop()
    {
        using var timer = new HighResTimer();
        HighResTimer.BoostThread();
        double nextTick = 0; int slowSeconds = 0;
        Source.PreferredPath = Settings.PreferredDevicePath;
        Source.FollowNew = Settings.FollowNewController;
        if (!Source.Init()) { _status = "SDL3 failed to start: " + Source.LastError; Notice?.Invoke(_status); }
        EnsurePad();
        var sw = Stopwatch.StartNew();
        double lastFg = 0, lastSnap = 0, lastBat = -10, loopCount = 0, loopT0 = 0, loopHz = 0;
        PadState raw = default, prevRaw = default;
        string? fg = null;
        bool hadDevice = false;

        while (_run)
        {
          try
          {
            double now = sw.Elapsed.TotalSeconds;
            while (_jobs.TryDequeue(out var job)) { try { job(); } catch (Exception e) { Notice?.Invoke("Error: " + e.Message); } }

            long t0 = Stopwatch.GetTimestamp();
            if (!Source.VirtualKnown && !Source.IsOpen) ProbeVirtualSlot();
            bool ok = Source.Poll(ref raw, now);
            Btn sdlPads = raw.Buttons & PaddleMask;
            if (ok != hadDevice)
            {
                hadDevice = ok;
                Notice?.Invoke(ok ? $"Connected: {Source.Current?.Name} ({Source.Current?.Mode})" : "Controller disconnected");
                if (!ok) Engine.ReleaseAll(_sink);
            }
            Btn keyPads = Hook.Running ? Hook.State : Btn.None;
            raw.Buttons |= keyPads;

            if (ok)
            {
                if (!Same(raw, prevRaw)) { InputRate.Sample(now); var rt = _rateTimes; if (rt != null) lock (rt) rt.Add(now); }
                prevRaw = raw;
                if (Analyzing)
                {
                    LeftAnalyzer.Add(raw.LeftStick); RightAnalyzer.Add(raw.RightStick);
                    LtAnalyzer.Add(raw.LeftTrigger); RtAnalyzer.Add(raw.RightTrigger);
                    Tester.Add(raw.Buttons, now);
                }
                Recording?.Add(raw);
                Engine.Update(raw, now, _sink);
                if (!Source.VirtualKnown) ProbeVirtualSlot();
                Latency.Add(Stopwatch.GetElapsedTime(t0).TotalMilliseconds);
                var prof = Engine.Profile;
                Tracking.Add(now, prof.IsAiming(raw), Engine.LastOutput);
                var hs = prof.HapticShots;
                bool firing = prof.AimOnBumpers ? (Engine.LastOutput.Buttons & Btn.RB) != 0 : Engine.LastOutput.RightTrigger >= 0.5f;
                if (_haptic.Step(hs, firing, now)) Source.Rumble(0, hs.Strength, (uint)Math.Clamp(hs.PulseMs, 10, 120));
                if (_buzzLeft > 0 && now >= _nextBuzz) { Source.Rumble(0.45f, 0.25f, 70); _buzzLeft--; _nextBuzz = now + 0.17; }
                if (_thumbRest.Step(prof.ThumbRest, prof.IsAiming(raw), raw.RightStick, prof.RightStick.InnerDeadzone, now))
                    Source.Rumble(prof.ThumbRest.Strength, prof.ThumbRest.Strength * 0.5f, 90);
                if (Settings.DriftWatch) Drift.Add(raw, now);
                if (Settings.HealthTracking && _devKey.Length > 0) Health.Feed(raw, now);
            }
            if (Settings.MatchReports)
            {
                Sessions.Add(now, _fgIsGame && ok, fg, Engine.Profile.Name, Engine.Profile.IsAiming(raw), Engine.Profile.IsFiring(raw), Engine.LastOutput);
            }
            if (_endSessionRequested) { _endSessionRequested = false; Sessions.End(); }
            if (Settings.DriftWatch && now - _lastDriftCheck > 60)
            {
                _lastDriftCheck = now;
                foreach (var w in Drift.Check(Engine.Profile))
                    if (_driftWarned.Add(w[..Math.Min(20, w.Length)] + Engine.Profile.Name)) Notice?.Invoke("Drift watch: " + w);
            }

            _loopHzForLog = loopHz;
            GameLog(now, fg, ok, raw);

            if (_rumbleDirty)
            {
                _rumbleDirty = false;
                var r = Engine.Profile.Rumble;
                if (r.Passthrough) Source.Rumble(_rumbleLow * r.Strength * r.LowFreqScale, _rumbleHigh * r.Strength * r.HighFreqScale, 2000);
            }

            if (now - lastBat > 2)
            {
                lastBat = now;
                Battery = Source.Battery();
                if (Settings.LowBatteryWarning && Battery.Percent is > 0 and <= 15 && Battery.State == "OnBattery")
                { if (!_lowWarned) { _lowWarned = true; Notice?.Invoke($"Controller battery low ({Battery.Percent}%)"); } }
                else if (Battery.Percent > 25) _lowWarned = false;
            }

            if (now - lastFg > 0.5) ControllerCheck(now);
            if (now - lastFg > 0.5)
            {
                lastFg = now;
                fg = Foreground.ProcessName();
                _lastFg = fg;
                _fgIsGame = fg != null && Store.ForProcess(fg) != null;
                // A pinned profile that was renamed or deleted follows whatever is active now.
                if (Pinned && _previewBase == null && Store.Profiles.All(p => p.Name != Settings.PinnedProfile)) Settings.PinnedProfile = Engine.Profile.Name;
                if (!Pinned && Settings.AutoSwitchProfiles && fg != null && !fg.Equals("Hilt.exe", StringComparison.OrdinalIgnoreCase))
                {
                    var target = Store.ForProcess(fg) ?? Store.Profiles.FirstOrDefault(p => p.Name == "Default");
                    if (target != null && target != Engine.Profile && (Store.ForProcess(fg) != null || Engine.Profile.Games.Count > 0))
                        SwitchProfile(target, Settings.ShowOverlayOnSwitch);
                }
            }

            loopCount++;
            if (now - loopT0 >= 1)
            {
                loopHz = loopCount / (now - loopT0); loopCount = 0; loopT0 = now;
                // Windows' timer is too coarse on some PCs (hidden window, power settings): switch to precise waits.
                _timerPrecise = timer.Precise;
                if (!timer.Precise && Settings.TickHz >= 1000 && loopHz < 800) { if (++slowSeconds >= 2) { timer.Precise = true; Notice?.Invoke("Precise timing on (Windows timer was too coarse) — engine now targets 1000 Hz"); } }
                else slowSeconds = 0;
            }
            if (now - lastSnap > 1.0 / 120)
            {
                lastSnap = now;
                var s = new Snapshot(Engine.LastRaw, Engine.LastProcessed, Engine.LastOutput, Engine.LastGyroRate, Engine.GyroActive,
                    Engine.ActiveLayer, Engine.TurboEnabled, Engine.Profile.Name, fg, Source.Current, loopHz,
                    InputRate.Stale(now) ? 0 : InputRate.Hz, ok, _pad != null, _status,
                    Engine.MenuOpen ? Menu.Render() : null, sdlPads, keyPads, Latency.Average, Latency.P99);
                lock (_snapLock) _snap = s;
            }
          }
          catch (Exception e)
          {
            // Never let one bad frame kill the engine — report it once and keep going.
            var key = e.GetType().Name + e.Message;
            if (key != _lastError)
            {
                _lastError = key; _status = "Engine error: " + e.Message;
                Notice?.Invoke(_status);
                try { File.AppendAllText(Path.Combine(Path.GetDirectoryName(AppSettings.FilePath)!, "crash.log"), $"{DateTime.Now:s} engine: {e}\n\n"); } catch { }
            }
          }
            {
                double period = 1.0 / Math.Clamp(Settings.TickHz, 60, 1000);
                double t = sw.Elapsed.TotalSeconds;
                nextTick = Math.Max(nextTick + period, t);           // don't try to "catch up" after a stall
                timer.WaitUntil(sw, nextTick);
            }
        }
        Engine.ReleaseAll(_sink);
        _pad?.Dispose(); _pad = null;
        Source.Dispose();
    }

    private const Btn PaddleMask = Btn.P1 | Btn.P2 | Btn.P3 | Btn.P4 | Btn.M1 | Btn.M2 | Btn.C;

    private static bool Same(in PadState a, in PadState b) =>
        a.Buttons == b.Buttons && a.LeftStick.X == b.LeftStick.X && a.LeftStick.Y == b.LeftStick.Y &&
        a.RightStick.X == b.RightStick.X && a.RightStick.Y == b.RightStick.Y &&
        a.LeftTrigger == b.LeftTrigger && a.RightTrigger == b.RightTrigger && a.Gyro.X == b.Gyro.X && a.Gyro.Y == b.Gyro.Y;

    private void OnEngineEvent(EngineEvent e)
    {
        switch (e)
        {
            case Core.Engine.EngineEvent.ProfileNext:
            case Core.Engine.EngineEvent.ProfilePrev:
            {
                var list = Store.Profiles; if (list.Count == 0) break;
                int i = list.IndexOf(Engine.Profile);
                i = (i + (e == Core.Engine.EngineEvent.ProfileNext ? 1 : -1) + list.Count) % list.Count;
                SelectProfile(list[i]);
                break;
            }
            case Core.Engine.EngineEvent.GyroToggled: Notice?.Invoke("Gyro toggled"); Source.Rumble(0.1f, 0.3f, 60); break;
            case Core.Engine.EngineEvent.WeaponChanged:
                Notice?.Invoke($"Weapon: {Engine.ActiveWeapon?.Name}");
                if (Settings.TuneBuzz) { _buzzLeft = Math.Clamp(Engine.WeaponIndex + 1, 1, 4); _nextBuzz = 0; }
                break;
            case Core.Engine.EngineEvent.PrecisionToggled: Notice?.Invoke(Engine.PrecisionOn ? "Sniper mode ON" : "Sniper mode OFF"); Source.Rumble(0.15f, 0.25f, 60); break;
            case Core.Engine.EngineEvent.TurboToggled: Notice?.Invoke(Engine.TurboEnabled ? "Turbo ON" : "Turbo OFF"); break;
            case Core.Engine.EngineEvent.LayerChanged: Notice?.Invoke(Engine.ActiveLayer == 0 ? "Base layer" : $"Layer {Engine.ActiveLayer}"); break;
            case Core.Engine.EngineEvent.GyroCalibrateEnd:
                Notice?.Invoke($"Gyro calibrated ({Engine.Gyro.Bias.X:0.00}, {Engine.Gyro.Bias.Y:0.00}, {Engine.Gyro.Bias.Z:0.00})");
                Store.Save(Engine.Profile);
                break;
        }
        EngineEvent?.Invoke(e);
    }

    private double _healthSaved;

    /// <summary>Per-controller profile, setup wizard trigger, battery light, health bookkeeping (twice a second).</summary>
    private void ControllerCheck(double now)
    {
        var dev = Source.Current;
        var key = Hilt.Core.Features.ControllerKey.For(dev);
        if (key != _devKey)
        {
            SaveHealth();
            _devKey = key;
            if (dev != null) Health.Start(key, Hilt.Core.Features.ControllerKey.Kind(dev), DateTime.Today);
            if (dev != null && _previewBase == null && Settings.ControllerProfiles.TryGetValue(key, out var pn)
                && Store.Profiles.FirstOrDefault(p => p.Name == pn) is { } target && target != Engine.Profile)
            {
                Settings.PinnedProfile = target.Name;
                SwitchProfile(target, true);
                Notice?.Invoke($"{Hilt.Core.Features.ControllerKey.Kind(dev)} connected — using \"{target.Name}\"");
            }
            // Upgrading from before v2.2: the profile you already kept becomes this controller's profile.
            if (dev != null && Settings.ControllerProfiles.Count == 0 && Pinned) Settings.ControllerProfiles[key] = Settings.PinnedProfile;
            if (dev != null && !Settings.KnownControllers.Contains(key)) NewController?.Invoke(dev);
        }
        if (now - _healthSaved > 300) { _healthSaved = now; SaveHealth(); if (dev != null) Health.Start(key, Hilt.Core.Features.ControllerKey.Kind(dev), DateTime.Today); }
        // Light bar shows battery: green → yellow → red.
        var light = Engine.Profile.Light;
        if (light.Enabled && light.BatteryColor && dev?.HasLed == true && now - _lastLed > 5)
        {
            _lastLed = now;
            int pct = Battery.Percent;
            if (pct >= 0)
            {
                (byte r, byte g, byte b) = pct >= 60 ? ((byte)0, (byte)220, (byte)90) : pct >= 30 ? ((byte)255, (byte)190, (byte)0) : ((byte)255, (byte)30, (byte)30);
                Source.SetLed(r, g, b);
            }
        }
    }
    private double _lastLed = -10;

    /// <summary>Writes the running health session to disk (and starts a fresh one) so the report is up to date.</summary>
    public void FlushHealth()
    {
        using var done = new System.Threading.ManualResetEventSlim();
        Post(() =>
        {
            SaveHealth();
            var dev = Source.Current;
            if (dev != null) Health.Start(_devKey, Hilt.Core.Features.ControllerKey.Kind(dev), DateTime.Today);
            done.Set();
        });
        if (_run) done.Wait(300); else { SaveHealth(); }
    }

    /// <summary>Applies one of the built-in AI quick fixes to the active profile (live). Returns what changed.</summary>
    public string ApplyQuickFix(int index)
    {
        var fixes = Hilt.Core.Features.OfflineTuner.QuickFixes;
        index = Math.Clamp(index, 0, fixes.Length - 1);
        string msg = "";
        using var done = new System.Threading.ManualResetEventSlim();
        Post(() =>
        {
            var plan = Hilt.Core.Features.OfflineTuner.Plan(fixes[index], Engine.Profile);
            if (plan.Changes.Count == 0) msg = "Nothing to change for that.";
            else
            {
                _aiUndo = plan.Changes; _aiUndoName = fixes[index];
                plan.Apply(Engine.Profile); Dirty = true;
                msg = string.Join(", ", plan.Changes.Select(c => $"{c.Label} {c.FromText}→{c.ToText}"));
            }
            done.Set();
        });
        if (_run) done.Wait(500);
        Notice?.Invoke("AI quick fix: " + msg);
        return msg;
    }

    public string UndoQuickFix()
    {
        string msg = "Nothing to undo.";
        using var done = new System.Threading.ManualResetEventSlim();
        Post(() =>
        {
            if (_aiUndo != null)
            {
                foreach (var c in _aiUndo) Hilt.Core.Features.SettingCatalog.Find(c.Id)?.Set(Engine.Profile, c.From);
                msg = $"Undid \"{_aiUndoName}\"."; _aiUndo = null; Dirty = true;
            }
            done.Set();
        });
        if (_run) done.Wait(500);
        Notice?.Invoke("AI quick fix: " + msg);
        return msg;
    }

    /// <summary>Asks the app to run the Launch Warzone pre-flight (UI handles prompts and the launch).</summary>
    public event Action? LaunchRequested;
    public void RequestLaunch() => LaunchRequested?.Invoke();

    /// <summary>
    /// One command language for voice, the phone app and the quick menu. Returns a short spoken/visible reply.
    /// </summary>
    public string RunCommand(string cmd)
    {
        cmd = cmd.Trim().ToLowerInvariant();
        var fixes = Hilt.Core.Features.OfflineTuner.QuickFixes;
        switch (cmd)
        {
            case "sniper mode": case "sniper": Post(() => { Engine.PrecisionOn = !Engine.PrecisionOn; }); return "Sniper mode toggled";
            case "next profile": Post(() => OnEngineEvent(Hilt.Core.Engine.EngineEvent.ProfileNext)); return "Next profile";
            case "previous profile": Post(() => OnEngineEvent(Hilt.Core.Engine.EngineEvent.ProfilePrev)); return "Previous profile";
            case "gyro on": Post(() => Engine.GyroUserEnabled = true); return "Gyro on";
            case "gyro off": Post(() => Engine.GyroUserEnabled = false); return "Gyro off";
            case "aim slowdown on": Post(() => { Engine.Profile.AimSlowdown.Enabled = true; Dirty = true; }); return "Aim slowdown on";
            case "aim slowdown off": Post(() => { Engine.Profile.AimSlowdown.Enabled = false; Dirty = true; }); return "Aim slowdown off";
            case "next weapon": Post(() => Engine.StepWeapon(1)); return "Next weapon";
            case "previous weapon": Post(() => Engine.StepWeapon(-1)); return "Previous weapon";
            case "turbo on": Post(() => Engine.TurboEnabled = true); return "Turbo on";
            case "turbo off": Post(() => Engine.TurboEnabled = false); return "Turbo off";
            case "pause": SetOutputEnabled(false); return "Paused — games get nothing";
            case "resume": SetOutputEnabled(true); return "Sending to games";
            case "battery": return Battery.Percent >= 0 ? $"Battery {Battery.Percent} percent" : "Battery level unknown";
            case "fix floaty": return ApplyQuickFix(0);
            case "fix overshoot": return ApplyQuickFix(1);
            case "fix range": return ApplyQuickFix(2);
            case "fix shaky": return ApplyQuickFix(3);
            case "fix lag": return ApplyQuickFix(4);
            case "fix drift": return ApplyQuickFix(5);
            case "undo fix": return UndoQuickFix();
            case "launch warzone": RequestLaunch(); return "Launching Warzone";
            default: return "Didn't catch that";
        }
    }

    public static readonly string[] Commands =
    {
        "sniper mode", "next profile", "previous profile", "gyro on", "gyro off", "aim slowdown on", "aim slowdown off",
        "next weapon", "previous weapon", "turbo on", "turbo off", "pause", "resume", "battery",
        "fix floaty", "fix overshoot", "fix range", "fix shaky", "fix lag", "fix drift", "undo fix", "launch warzone",
    };

    public void SaveHealth()
    {
        try { if (Settings.HealthTracking) Hilt.Core.Features.HealthStore.Save(Health.Current); } catch { }
    }

    public void Dispose()
    {
        _run = false;
        _thread?.Join(1500);
        SaveHealth();
        Hook.Dispose();
        Remote?.Dispose();
    }

    private sealed class Sink : IOutputSink
    {
        private readonly HiltRuntime _r;
        public Sink(HiltRuntime r) => _r = r;
        public void SetPad(in OutputPad pad) => _r._pad?.Update(pad);
        public void Key(ushort vk, bool down) => InputInjector.Key(vk, down);
        public void MouseButton(int b, bool down) => InputInjector.MouseButton(b, down);
        public void MouseMove(int dx, int dy) => InputInjector.MouseMove(dx, dy);
        public void Wheel(int n) => InputInjector.Wheel(n);
    }
}
