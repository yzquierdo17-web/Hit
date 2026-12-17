using Hilt.Core.Model;

namespace Hilt.Core.Engine;

/// <summary>Runs macros on a timeline. Several can run at once (max 8).</summary>
public sealed class MacroRunner
{
    private sealed class Run
    {
        public required Macro Macro; public int Index; public double StepStart; public bool Loop; public bool StopRequested;
        public Btn Held; public readonly HashSet<ushort> Keys = new(); public Vec2? L, R;
        public Btn TapBtn;
    }
    private readonly List<Run> _runs = new();

    public bool IsRunning(string name) => _runs.Any(r => r.Macro.Name == name);
    public int Count => _runs.Count;

    public void Start(Macro m, double now, bool loop)
    {
        if (_runs.Count >= 8 || IsRunning(m.Name)) return;
        _runs.Add(new Run { Macro = m, StepStart = now, Loop = loop });
    }
    public void Stop(string name) { foreach (var r in _runs.Where(r => r.Macro.Name == name)) r.StopRequested = true; }
    public void StopAll() { foreach (var r in _runs) r.StopRequested = true; }

    /// <summary>Advance all macros and return what they are holding right now.</summary>
    public (Btn buttons, HashSet<ushort> keys, Vec2? left, Vec2? right) Step(double now)
    {
        Btn btn = Btn.None; var keys = new HashSet<ushort>(); Vec2? l = null, r = null;
        for (int i = _runs.Count - 1; i >= 0; i--)
        {
            var run = _runs[i];
            int guard = 0;
            while (guard++ < 64)
            {
                if (run.Index >= run.Macro.Steps.Count)
                {
                    if (run.Loop && !run.StopRequested && run.Macro.Steps.Count > 0) { run.Index = 0; run.StepStart = now; continue; }
                    run.Held = Btn.None; run.Keys.Clear(); run.L = run.R = null; run.TapBtn = Btn.None;
                    _runs.RemoveAt(i); goto next;
                }
                var st = run.Macro.Steps[run.Index];
                double elapsed = (now - run.StepStart) * 1000.0;
                bool done = true;
                switch (st.Kind)
                {
                    case MacroStepKind.Press: run.Held |= st.Button; break;
                    case MacroStepKind.Release: run.Held &= ~st.Button; break;
                    case MacroStepKind.KeyDown: run.Keys.Add(st.Key); break;
                    case MacroStepKind.KeyUp: run.Keys.Remove(st.Key); break;
                    case MacroStepKind.Tap:
                        if (elapsed < Math.Max(16, st.Ms)) { run.TapBtn = st.Button; done = false; } else run.TapBtn = Btn.None;
                        break;
                    case MacroStepKind.Key:
                        if (elapsed < Math.Max(16, st.Ms)) { run.Keys.Add(st.Key); done = false; } else run.Keys.Remove(st.Key);
                        break;
                    case MacroStepKind.Wait: done = elapsed >= st.Ms; break;
                    case MacroStepKind.Stick:
                        if (st.RightStick) run.R = new Vec2(st.X, st.Y); else run.L = new Vec2(st.X, st.Y);
                        if (st.Ms > 0 && elapsed < st.Ms) done = false;
                        break;
                }
                if (!done) break;
                run.Index++; run.StepStart = now;
            }
            if (run.StopRequested && run.Loop) run.Loop = false;
            btn |= run.Held | run.TapBtn;
            keys.UnionWith(run.Keys);
            l ??= run.L; r ??= run.R;
            next:;
        }
        return (btn, keys, l, r);
    }
}
