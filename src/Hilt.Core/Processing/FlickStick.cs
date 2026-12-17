using Hilt.Core.Model;

namespace Hilt.Core.Processing;

/// <summary>
/// Flick stick: point the right stick in a direction and the camera instantly turns to face it;
/// rotate the stick around the edge to keep turning. Outputs mouse pixels (needs a mouse-aim game
/// or a game that accepts mixed input). Pair with gyro for vertical aim.
/// </summary>
public sealed class FlickStick
{
    private bool _active; private float _lastAngle;
    private float _flickRemaining, _flickPerSec; private float _rem;

    public int Step(Vec2 stick, FlickStickSettings s, float dt)
    {
        float pxPerRad = s.PixelsPer360 / (2f * MathF.PI);
        float m = stick.Length;
        float outRad = 0;

        if (m >= s.Threshold)
        {
            // angle measured from "up", clockwise positive
            float angle = MathF.Atan2(stick.X, stick.Y);
            if (!_active)
            {
                _active = true;
                _flickRemaining = angle;
                _flickPerSec = angle / Math.Max(0.001f, s.FlickTime);
            }
            else
            {
                float delta = angle - _lastAngle;
                if (delta > MathF.PI) delta -= 2 * MathF.PI;
                if (delta < -MathF.PI) delta += 2 * MathF.PI;
                outRad += delta;
            }
            _lastAngle = angle;
        }
        else if (m < s.Threshold * 0.8f) _active = false;

        if (MathF.Abs(_flickRemaining) > 1e-5f)
        {
            float step = _flickPerSec * dt;
            if (MathF.Abs(step) >= MathF.Abs(_flickRemaining)) step = _flickRemaining;
            _flickRemaining -= step;
            outRad += step;
        }

        float px = outRad * pxPerRad + _rem;
        int ipx = (int)MathF.Truncate(px);
        _rem = px - ipx;
        return ipx;
    }
}
