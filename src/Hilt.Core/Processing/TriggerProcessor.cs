using Hilt.Core.Model;

namespace Hilt.Core.Processing;

public sealed class TriggerProcessor
{
    private bool _rapidDown; private float _rapidPeak = 0f, _rapidValley = 0f;

    /// <summary>Returns processed value 0..1 and whether it counts as a digital press.</summary>
    public (float value, bool pressed) Process(float raw, TriggerSettings s)
    {
        raw = Math.Clamp(raw, 0f, 1f);
        float dz = Math.Clamp(s.Deadzone, 0f, 0.9f);
        float max = Math.Clamp(s.MaxAt, dz + 0.02f, 1f);

        if (s.Rapid) return Rapid(raw, s);

        if (s.Instant)
        {
            bool on = raw >= Math.Max(s.Threshold, dz);
            return (on ? 1f : 0f, on);
        }

        float t = raw <= dz ? 0f : Math.Clamp((raw - dz) / (max - dz), 0f, 1f);
        t = Curves.Apply(s.Curve, t, s.Exponent, null);
        return (t, raw >= Math.Max(s.Threshold, dz));
    }

    // Rapid trigger: press registers once travel goes down by RapidDistance from the last valley,
    // release registers once it comes up by RapidDistance from the last peak — like rapid-trigger keyboards.
    private (float, bool) Rapid(float raw, TriggerSettings s)
    {
        float d = Math.Max(0.01f, s.RapidDistance);
        if (raw <= s.Deadzone) { _rapidDown = false; _rapidValley = raw; _rapidPeak = raw; return (0f, false); }
        if (_rapidDown)
        {
            _rapidPeak = Math.Max(_rapidPeak, raw);
            if (raw < _rapidPeak - d) { _rapidDown = false; _rapidValley = raw; }
        }
        else
        {
            _rapidValley = Math.Min(_rapidValley, raw);
            if (raw > _rapidValley + d) { _rapidDown = true; _rapidPeak = raw; }
        }
        return (_rapidDown ? 1f : 0f, _rapidDown);
    }
}
