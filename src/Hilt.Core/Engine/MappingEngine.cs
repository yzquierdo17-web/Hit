using Hilt.Core.Model;
using Hilt.Core.Processing;

namespace Hilt.Core.Engine;

public enum EngineEvent { ProfileNext, ProfilePrev, GyroToggled, GyroCalibrateStart, GyroCalibrateEnd, TurboToggled, LayerChanged, OverlayToggle, MenuOpen, MenuClose, PrecisionToggled, WeaponChanged, VoiceStart, VoiceStop }

/// <summary>
/// The heart of Hilt: raw Saber Plus state in → processed virtual pad + keyboard/mouse out.
/// Run Update() once per input sample (up to 1000 Hz).
/// </summary>
public sealed class MappingEngine
{
    private const double PulseTime = 0.05;

    private sealed class BtnState
    {
        public bool Down; public double DownAt, UpAt;
        public bool HoldFired; public bool ToggledOn;
        public double PulseUntil; public ActionBinding? Pulse; public bool PulseHeld; // second-press double tap held
        public ActionBinding? Active;      // binding currently held because of this button
        public bool PendingTap;            // waiting to see if a double-tap follows
    }

    private readonly Dictionary<Btn, BtnState> _st = new();
    private readonly StickProcessor _ls = new(), _rs = new();
    private readonly TriggerProcessor _lt = new(), _rt = new();
    public GyroProcessor Gyro { get; } = new();
    private readonly FlickStick _flick = new();
    private readonly MacroRunner _macros = new();
    private readonly HashSet<ushort> _keysDown = new();
    private readonly HashSet<int> _mouseDown = new();
    private readonly HashSet<ActionBinding> _edgeSeen = new();
    private double _last = -1;
    private int _toggledLayer; // 0 = none
    private bool _gyroToggle, _gyroBtnPrev;
    private bool _gyroOffByUser;
    private float _wasdRem;

    public Profile Profile { get; private set; } = new();
    public bool TurboEnabled { get; set; } = true;
    public int ActiveLayer { get; private set; }
    public PadState LastRaw { get; private set; }
    public PadState LastProcessed { get; private set; }
    public OutputPad LastOutput { get; private set; }

    /// <summary>Limits how much of the stick the gyro may drive (keeps direction, caps length).</summary>
    private static Vec2 CapGyro(Vec2 v, GyroSettings g)
    {
        float cap = Math.Clamp(g.MaxStickContribution, 0.1f, 1f);
        float m = v.Length;
        return cap >= 1f || m <= cap ? v : v * (cap / m);
    }
    public Vec2 LastGyroRate { get; private set; }
    public bool GyroActive { get; private set; }
    public event Action<EngineEvent>? Event;
    public event Action<MenuNav>? MenuNavigate;
    public bool MenuOpen { get; private set; }
    /// <summary>Sniper / long-range mode (toggled). Held mode is per-frame.</summary>
    public bool PrecisionOn { get; set; }
    public bool PrecisionActive { get; private set; }
    /// <summary>Index into Profile.Weapons (per-weapon sensitivity).</summary>
    public int WeaponIndex { get; set; }
    /// <summary>Push-to-talk button for voice commands is held.</summary>
    public bool VoiceHeld { get; private set; }
    private double _swapDownAt = -1;
    /// <summary>Weapon-swap follow: a quick tap of the swap button flips between primary and secondary presets.</summary>
    private void FollowSwap(PadState raw, double now)
    {
        var ws = Profile.WeaponSwap; int n = Profile.Weapons.Count;
        if (!ws.Enabled || n == 0) { _swapDownAt = -1; return; }
        bool down = raw.Has(ws.Button);
        if (down && _swapDownAt < 0) _swapDownAt = now;
        else if (!down && _swapDownAt >= 0)
        {
            bool tap = now - _swapDownAt <= ws.MaxTapSeconds;
            _swapDownAt = -1;
            if (!tap) return;
            int a = Math.Clamp(ws.Primary, 0, n - 1), b = Math.Clamp(ws.Secondary, 0, n - 1);
            WeaponIndex = WeaponIndex == a ? b : a;
            Event?.Invoke(EngineEvent.WeaponChanged);
        }
    }
    public WeaponPreset? ActiveWeapon => Profile.Weapons.Count == 0 ? null : Profile.Weapons[Math.Clamp(WeaponIndex, 0, Profile.Weapons.Count - 1)];
    public void StepWeapon(int d) { int n = Profile.Weapons.Count; if (n == 0) return; WeaponIndex = ((WeaponIndex + d) % n + n) % n; Event?.Invoke(EngineEvent.WeaponChanged); }
    public bool GyroUserEnabled { get => !_gyroOffByUser; set => _gyroOffByUser = !value; }
    private Btn _menuPrev;
    private float _slowBlend;

    public void SetProfile(Profile p)
    {
        Profile = p;
        if (WeaponIndex >= p.Weapons.Count) WeaponIndex = 0;
        Gyro.Bias = p.Gyro.Bias.Length > 0 ? p.Gyro.Bias : Gyro.Bias;
        _ls.Reset(); _rs.Reset(); _toggledLayer = 0;
        foreach (var s in _st.Values) { s.ToggledOn = false; s.Active = null; s.PendingTap = false; }
        _macros.StopAll();
    }

    public void Update(PadState raw, double now, IOutputSink sink)
    {
        float dt = _last < 0 ? 0.001f : (float)Math.Clamp(now - _last, 0.0001, 0.1);
        _last = now;
        LastRaw = raw;
        var p = Profile;
        FollowSwap(raw, now);

        // ---------- pre-mapping input fixes ----------
        if (p.NintendoLayout)
        {
            var b = raw.Buttons;
            raw.Set(Btn.A, (b & Btn.B) != 0); raw.Set(Btn.B, (b & Btn.A) != 0);
            raw.Set(Btn.X, (b & Btn.Y) != 0); raw.Set(Btn.Y, (b & Btn.X) != 0);
        }
        if (p.DPadNoDiagonals)
        {
            bool v = raw.Has(Btn.DUp) || raw.Has(Btn.DDown), h = raw.Has(Btn.DLeft) || raw.Has(Btn.DRight);
            if (v && h) { raw.Set(Btn.DLeft, false); raw.Set(Btn.DRight, false); }
        }

        // ---------- analog ----------
        var (ltv, ltd) = _lt.Process(raw.LeftTrigger, p.LeftTrigger);
        var (rtv, rtd) = _rt.Process(raw.RightTrigger, p.RightTrigger);
        raw.Set(Btn.LTDigital, ltd); raw.Set(Btn.RTDigital, rtd);

        var ls = _ls.Process(raw.LeftStick, p.LeftStick, dt, now);
        var rs = _rs.Process(raw.RightStick, p.RightStick, dt, now);

        Gyro.Observe(raw, p.Gyro, now);
        var rate = raw.HasMotion ? Gyro.TurnRate(raw, p.Gyro) : default;
        LastGyroRate = rate;
        if (raw.HasMotion) raw.Buttons |= GyroProcessor.Gestures(rate, p.Gyro);

        // ---------- layers (resolved from the base map) ----------
        int momentary = 0;
        foreach (var (src, map) in p.Map)
            if (map.Tap.Kind == ActionKind.Layer && raw.Has(src)) momentary = map.Tap.Layer;
        ActiveLayer = momentary != 0 ? momentary : _toggledLayer;

        // ---------- buttons ----------
        var active = new List<ActionBinding>();
        foreach (var src in Buttons.Physical)
        {
            var map = Resolve(src, p);
            if (!_st.TryGetValue(src, out var s)) _st[src] = s = new BtnState();
            bool down = raw.Has(src);
            if (map is null) { s.Down = down; continue; }
            StepButton(src, s, map, down, now, active);
        }

        // ---------- collect actions ----------
        Btn padBtn = Btn.None; float extraLt = 0, extraRt = 0;
        var wantKeys = new HashSet<ushort>(); var wantMouse = new HashSet<int>();
        bool gyroHeldAction = false, overlayHeld = false, precisionHeld = false, voiceHeld = false;
        var nowSeen = new HashSet<ActionBinding>();
        foreach (var a in active)
        {
            bool edge = !_edgeSeen.Contains(a);
            nowSeen.Add(a);
            switch (a.Kind)
            {
                case ActionKind.Button: padBtn |= a.Buttons; extraLt = Math.Max(extraLt, a.LeftTrigger); extraRt = Math.Max(extraRt, a.RightTrigger); break;
                case ActionKind.Key: foreach (var k in a.Keys) wantKeys.Add(k); break;
                case ActionKind.MouseButton: wantMouse.Add(a.MouseButton); break;
                case ActionKind.MouseWheel: if (edge) sink.Wheel(a.Wheel); break;
                case ActionKind.Macro:
                    if (edge && a.Macro is not null)
                    {
                        var m = p.Macros.FirstOrDefault(x => x.Name == a.Macro);
                        if (m is not null)
                        {
                            if (m.Mode == MacroMode.Toggle && _macros.IsRunning(m.Name)) _macros.Stop(m.Name);
                            else _macros.Start(m, now, m.Mode != MacroMode.Once);
                        }
                    }
                    break;
                case ActionKind.LayerToggle:
                    if (edge) { _toggledLayer = _toggledLayer == a.Layer ? 0 : a.Layer; Event?.Invoke(EngineEvent.LayerChanged); }
                    break;
                case ActionKind.ProfileNext: if (edge) Event?.Invoke(EngineEvent.ProfileNext); break;
                case ActionKind.ProfilePrev: if (edge) Event?.Invoke(EngineEvent.ProfilePrev); break;
                case ActionKind.GyroToggle: if (edge) { _gyroOffByUser = !_gyroOffByUser; Event?.Invoke(EngineEvent.GyroToggled); } break;
                case ActionKind.GyroCalibrate:
                    gyroHeldAction = true;
                    if (edge) { Gyro.BeginCalibration(); Event?.Invoke(EngineEvent.GyroCalibrateStart); }
                    break;
                case ActionKind.TurboToggle: if (edge) { TurboEnabled = !TurboEnabled; Event?.Invoke(EngineEvent.TurboToggled); } break;
                case ActionKind.Overlay: overlayHeld = true; break;
                case ActionKind.Voice: voiceHeld = true; break;
                case ActionKind.PrecisionHold: precisionHeld = true; break;
                case ActionKind.WeaponNext: if (edge) StepWeapon(+1); break;
                case ActionKind.WeaponPrev: if (edge) StepWeapon(-1); break;
                case ActionKind.PrecisionToggle: if (edge) { PrecisionOn = !PrecisionOn; Event?.Invoke(EngineEvent.PrecisionToggled); } break;
            }
        }
        // Macros stop on release for WhileHeld mode
        foreach (var gone in _edgeSeen.Where(a => !nowSeen.Contains(a) && a.Kind == ActionKind.Macro && a.Macro != null))
        {
            var m = p.Macros.FirstOrDefault(x => x.Name == gone.Macro);
            if (m?.Mode == MacroMode.WhileHeld) _macros.Stop(m.Name);
        }
        if (!gyroHeldAction && Gyro.IsCalibrating) { Gyro.EndCalibration(); p.Gyro.Bias = Gyro.Bias; Event?.Invoke(EngineEvent.GyroCalibrateEnd); }
        _edgeSeen.Clear(); _edgeSeen.UnionWith(nowSeen);

        var (mBtn, mKeys, mL, mR) = _macros.Step(now);
        padBtn |= mBtn; wantKeys.UnionWith(mKeys);

        // ---------- sticks: output routing ----------
        if (p.LeftStick.Swap ^ p.RightStick.Swap) (ls, rs) = (rs, ls);
        var outL = default(Vec2); var outR = default(Vec2);
        int mouseDx = 0, mouseDy = 0;
        RouteStick(ls, p.LeftStick, ref outL, ref padBtn, wantKeys, ref mouseDx, ref mouseDy, dt, isLeft: true);
        if (p.FlickStick.Enabled) mouseDx += _flick.Step(rs, p.FlickStick, dt);
        else RouteStick(rs, p.RightStick, ref outR, ref padBtn, wantKeys, ref mouseDx, ref mouseDy, dt, isLeft: false);
        if (mL.HasValue) outL = mL.Value;
        if (mR.HasValue) outR = mR.Value;

        // ---------- gyro ----------
        var g = p.Gyro;
        bool gyroOn = g.Output != GyroOutput.Off && raw.HasMotion && !_gyroOffByUser;
        if (gyroOn)
        {
            bool held = raw.Has(g.ActivationButton);
            if (g.Activation == GyroActivation.Toggle && held && !_gyroBtnPrev) _gyroToggle = !_gyroToggle;
            _gyroBtnPrev = held;
            gyroOn = g.Activation switch
            {
                GyroActivation.Always => true,
                GyroActivation.WhileHeld => held,
                GyroActivation.DisableWhileHeld => !held,
                GyroActivation.Toggle => _gyroToggle,
                _ => false,
            };
        }
        GyroActive = gyroOn;
        if (gyroOn)
        {
            switch (g.Output)
            {
                case GyroOutput.Mouse: { var (dx, dy) = Gyro.ToMouse(rate, g, dt); mouseDx += dx; mouseDy += dy; break; }
                case GyroOutput.RightStick: outR = Mix(outR, CapGyro(GyroProcessor.ToStick(rate, g), g), g.MixWithStick); break;
                case GyroOutput.LeftStick: outL = Mix(outL, GyroProcessor.ToStick(rate, g), g.MixWithStick); break;
            }
        }

        // ---------- aim slowdown (e.g. while aiming down sights) ----------
        var slow = p.AimSlowdown;
        if (slow.Enabled)
        {
            bool held = raw.Has(slow.Button);
            float target = held ? 1f : 0f;
            float blendStep = slow.Blend <= 0 ? 1f : dt / slow.Blend;
            _slowBlend = target > _slowBlend ? Math.Min(target, _slowBlend + blendStep) : Math.Max(target, _slowBlend - blendStep);
            // Optional aiming curve: reshape the right stick while aiming, faded in with the same blend.
            var wAds = ActiveWeapon;
            var adsCurve = wAds?.AdsCurve is { Length: > 0 } wc ? wc : slow.AdsCurve;
            float adsScale = wAds?.AdsScale ?? slow.Scale;
            if (slow.UseAdsCurve && _slowBlend > 0 && adsCurve is { Length: > 0 })
            {
                float m = outR.Length;
                if (m > 1e-5f)
                {
                    float shaped = Curves.Piecewise(Math.Min(m, 1f), adsCurve);
                    float mixed = m + (shaped - Math.Min(m, 1f)) * _slowBlend;
                    outR *= mixed / m;
                }
            }
            float k = 1f - (1f - adsScale) * _slowBlend;
            outR *= k;
            // Steady fire (per weapon tune): finer vertical control while aiming and firing — your input, just scaled.
            if (wAds?.FireVerticalScale is float fv && fv < 1f && p.IsFiring(raw))
                outR = new Vec2(outR.X, outR.Y * (1f - (1f - Math.Clamp(fv, 0.6f, 1f)) * _slowBlend));
            if (slow.AffectsGyro) { mouseDx = (int)MathF.Round(mouseDx * k); mouseDy = (int)MathF.Round(mouseDy * k); }
        }

        // ---------- per-weapon sensitivity ----------
        if (ActiveWeapon is { } wpn && (wpn.Scale != 1f || wpn.Exponent != 1f))
        {
            float m = outR.Length;
            if (m > 1e-5f)
            {
                float shaped = MathF.Pow(Math.Min(m, 1f), Math.Max(0.5f, wpn.Exponent)) * wpn.Scale;
                outR *= Math.Min(shaped, 1f) / m;
            }
            mouseDx = (int)MathF.Round(mouseDx * wpn.Scale); mouseDy = (int)MathF.Round(mouseDy * wpn.Scale);
        }

        // ---------- precision / sniper mode ----------
        PrecisionActive = PrecisionOn || precisionHeld;
        if (PrecisionActive)
        {
            var pr = p.Precision;
            float m = outR.Length;
            if (m > 1e-5f)
            {
                float shaped = MathF.Pow(Math.Min(m, 1f), Math.Max(0.5f, pr.Exponent)) * pr.Scale;
                outR *= shaped / m;
            }
            if (pr.AffectsGyro) { mouseDx = (int)MathF.Round(mouseDx * pr.Scale); mouseDy = (int)MathF.Round(mouseDy * pr.Scale); }
        }

        // ---------- triggers ----------
        bool ltRemapped = p.Map.ContainsKey(Btn.LTDigital) || LayerHas(Btn.LTDigital);
        bool rtRemapped = p.Map.ContainsKey(Btn.RTDigital) || LayerHas(Btn.RTDigital);
        float outLt = Math.Max(ltRemapped ? 0 : ltv, extraLt);
        float outRt = Math.Max(rtRemapped ? 0 : rtv, extraRt);

        // ---------- push-to-talk for voice commands ----------
        if (voiceHeld != VoiceHeld) { VoiceHeld = voiceHeld; Event?.Invoke(voiceHeld ? EngineEvent.VoiceStart : EngineEvent.VoiceStop); }

        // ---------- quick menu: games get a neutral pad while it's open ----------
        if (overlayHeld != MenuOpen)
        {
            MenuOpen = overlayHeld;
            _menuPrev = raw.Buttons;
            Event?.Invoke(MenuOpen ? EngineEvent.MenuOpen : EngineEvent.MenuClose);
        }
        if (MenuOpen)
        {
            Btn pressedNow = raw.Buttons & ~_menuPrev;
            if ((pressedNow & Btn.DUp) != 0) MenuNavigate?.Invoke(MenuNav.Up);
            if ((pressedNow & Btn.DDown) != 0) MenuNavigate?.Invoke(MenuNav.Down);
            if ((pressedNow & Btn.DLeft) != 0) MenuNavigate?.Invoke(MenuNav.Left);
            if ((pressedNow & Btn.DRight) != 0) MenuNavigate?.Invoke(MenuNav.Right);
            _menuPrev = raw.Buttons;
            padBtn = Btn.None; outL = outR = default; outLt = outRt = 0;
            wantKeys.Clear(); wantMouse.Clear(); mouseDx = mouseDy = 0;
        }

        // ---------- emit ----------
        var o = new OutputPad
        {
            Buttons = padBtn & Buttons.XboxMask,
            LeftStick = Clamp(outL), RightStick = Clamp(outR),
            LeftTrigger = outLt, RightTrigger = outRt,
        };
        if (p.Output != VirtualPadType.None) sink.SetPad(o);
        LastOutput = o;
        LastProcessed = raw with { LeftStick = ls, RightStick = rs, LeftTrigger = ltv, RightTrigger = rtv };

        foreach (var k in _keysDown.Where(k => !wantKeys.Contains(k)).ToList()) { sink.Key(k, false); _keysDown.Remove(k); }
        foreach (var k in wantKeys.Where(k => !_keysDown.Contains(k))) { sink.Key(k, true); _keysDown.Add(k); }
        foreach (var m in _mouseDown.Where(m => !wantMouse.Contains(m)).ToList()) { sink.MouseButton(m, false); _mouseDown.Remove(m); }
        foreach (var m in wantMouse.Where(m => !_mouseDown.Contains(m))) { sink.MouseButton(m, true); _mouseDown.Add(m); }
        if (mouseDx != 0 || mouseDy != 0) sink.MouseMove(mouseDx, mouseDy);
    }

    /// <summary>Release everything (call when pausing or exiting).</summary>
    public void ReleaseAll(IOutputSink sink)
    {
        foreach (var k in _keysDown) sink.Key(k, false);
        foreach (var m in _mouseDown) sink.MouseButton(m, false);
        _keysDown.Clear(); _mouseDown.Clear(); _macros.StopAll();
        sink.SetPad(default);
    }

    private bool LayerHas(Btn b) => ActiveLayer > 0 && ActiveLayer <= Profile.Layers.Count && Profile.Layers[ActiveLayer - 1].Map.ContainsKey(b);

    private ButtonMap? Resolve(Btn src, Profile p)
    {
        if (ActiveLayer > 0 && ActiveLayer <= p.Layers.Count && p.Layers[ActiveLayer - 1].Map.TryGetValue(src, out var lm)) return lm;
        if (p.Map.TryGetValue(src, out var m)) return m;
        if ((src & Buttons.XboxMask) != 0) return DefaultMaps.GetValueOrDefault(src);
        return null; // extras do nothing until you assign them
    }

    private static readonly Dictionary<Btn, ButtonMap> DefaultMaps =
        Buttons.Physical.Where(b => (b & Buttons.XboxMask) != 0).ToDictionary(b => b, b => new ButtonMap { Tap = ActionBinding.Pad(b) });

    private void StepButton(Btn src, BtnState s, ButtonMap map, bool down, double now, List<ActionBinding> active)
    {
        bool pressed = down && !s.Down, released = !down && s.Down;
        s.Down = down;
        bool simple = map.Hold is null && map.DoubleTap is null;

        if (simple)
        {
            if (map.Toggle)
            {
                if (pressed) s.ToggledOn = !s.ToggledOn;
                if (s.ToggledOn) Add(map.Tap);
                return;
            }
            if (down)
            {
                if (pressed) s.DownAt = now;
                if (map.TurboHz > 0 && TurboEnabled && map.Tap.Kind is ActionKind.Button or ActionKind.Key or ActionKind.MouseButton)
                {
                    double period = 1.0 / map.TurboHz;
                    if (((now - s.DownAt) % period) < period * 0.5) Add(map.Tap);
                }
                else Add(map.Tap);
            }
            return;
        }

        // ---- complex: tap / hold / double-tap ----
        if (pressed)
        {
            s.DownAt = now; s.HoldFired = false;
            if (s.PendingTap && map.DoubleTap is not null && now - s.UpAt <= map.DoubleTapWindow)
            {
                s.PendingTap = false; s.PulseHeld = true; s.Pulse = map.DoubleTap;
            }
        }
        if (down)
        {
            if (s.PulseHeld && s.Pulse is not null) { Add(s.Pulse); return; }
            if (map.Hold is not null && now - s.DownAt >= map.HoldTime) { s.HoldFired = true; Add(map.Hold); }
            else if (map.Hold is null && map.DoubleTap is not null && !s.PendingTap)
            {
                // no hold binding: tap action can act as "hold" when the user keeps it pressed past the window
                if (now - s.DownAt >= map.DoubleTapWindow) Add(map.Tap);
            }
            return;
        }
        if (released)
        {
            s.UpAt = now;
            if (s.PulseHeld) { s.PulseHeld = false; s.Pulse = null; return; }
            if (s.HoldFired) return;
            if (map.Hold is null && map.DoubleTap is not null && now - s.DownAt >= map.DoubleTapWindow) return;
            if (map.DoubleTap is not null) s.PendingTap = true;
            else { s.Pulse = map.Tap; s.PulseUntil = now + PulseTime; }
        }
        if (s.PendingTap && map.DoubleTap is not null && now - s.UpAt > map.DoubleTapWindow)
        {
            s.PendingTap = false; s.Pulse = map.Tap; s.PulseUntil = now + PulseTime;
        }
        if (s.Pulse is not null && !s.PulseHeld)
        {
            if (now <= s.PulseUntil) Add(s.Pulse); else s.Pulse = null;
        }

        void Add(ActionBinding a) { if (!a.IsNone) active.Add(a); }
    }

    private void RouteStick(Vec2 v, StickSettings s, ref Vec2 stickOut, ref Btn pad, HashSet<ushort> keys, ref int mdx, ref int mdy, float dt, bool isLeft)
    {
        switch (s.Output)
        {
            case StickOutput.Stick: stickOut = v; break;
            case StickOutput.Off: break;
            case StickOutput.DPad:
                if (v.Y > 0.5f) pad |= Btn.DUp; if (v.Y < -0.5f) pad |= Btn.DDown;
                if (v.X < -0.5f) pad |= Btn.DLeft; if (v.X > 0.5f) pad |= Btn.DRight;
                break;
            case StickOutput.Wasd:
            case StickOutput.Arrows:
            {
                // Analog-ish keys: pulse-width modulate partial deflection so movement speed still varies.
                bool arrows = s.Output == StickOutput.Arrows;
                if (isLeft) _wasdRem = (_wasdRem + dt * 20f) % 1f;
                float ph = _wasdRem;
                bool On(float a) => a > 0.85f || (a > 0.3f && ph < a);
                if (On(v.Y)) keys.Add(arrows ? (ushort)0x26 : (ushort)0x57);
                if (On(-v.Y)) keys.Add(arrows ? (ushort)0x28 : (ushort)0x53);
                if (On(-v.X)) keys.Add(arrows ? (ushort)0x25 : (ushort)0x41);
                if (On(v.X)) keys.Add(arrows ? (ushort)0x27 : (ushort)0x44);
                break;
            }
            case StickOutput.Mouse:
                mdx += (int)MathF.Round(v.X * s.MouseSpeed * dt);
                mdy += (int)MathF.Round(-v.Y * s.MouseSpeed * dt);
                break;
        }
    }

    private static Vec2 Mix(Vec2 stick, Vec2 gyro, bool mix) => mix ? stick + gyro : (gyro.Length > 0 ? gyro : stick);
    private static Vec2 Clamp(Vec2 v) { float m = v.Length; return m > 1f ? v * (1f / m) : v; }
}
