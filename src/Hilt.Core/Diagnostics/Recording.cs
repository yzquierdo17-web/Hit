using System.Globalization;
using System.Text;
using Hilt.Core.Engine;
using Hilt.Core.Model;

namespace Hilt.Core.Diagnostics;

/// <summary>Records raw controller input so it can be replayed through two profiles and compared.</summary>
public sealed class InputRecording
{
    public List<PadState> Frames { get; } = new();
    public double Duration => Frames.Count < 2 ? 0 : Frames[^1].Time - Frames[0].Time;

    public void Add(in PadState s) { if (Frames.Count < 120_000) Frames.Add(s); }

    /// <summary>Run the recording through a profile and return what games would have received.</summary>
    public List<OutputPad> Replay(Profile p)
    {
        var e = new MappingEngine(); e.SetProfile(p);
        var sink = new RecordingSink(); var outList = new List<OutputPad>(Frames.Count);
        double t0 = Frames.Count > 0 ? Frames[0].Time : 0;
        foreach (var f in Frames) { e.Update(f, f.Time - t0, sink); outList.Add(e.LastOutput); }
        return outList;
    }

    public string ToCsv()
    {
        var sb = new StringBuilder("t,buttons,lx,ly,rx,ry,lt,rt,gx,gy,gz,ax,ay,az\n");
        foreach (var f in Frames)
            sb.Append(string.Join(",", new object[] { f.Time, (uint)f.Buttons, f.LeftStick.X, f.LeftStick.Y, f.RightStick.X, f.RightStick.Y, f.LeftTrigger, f.RightTrigger,
                f.Gyro.X, f.Gyro.Y, f.Gyro.Z, f.Accel.X, f.Accel.Y, f.Accel.Z }.Select(o => Convert.ToString(o, CultureInfo.InvariantCulture)))).Append('\n');
        return sb.ToString();
    }

    public static InputRecording FromCsv(string csv)
    {
        var r = new InputRecording();
        foreach (var line in csv.Split('\n').Skip(1))
        {
            var c = line.Split(',');
            if (c.Length < 14) continue;
            float F(int i) => float.Parse(c[i], CultureInfo.InvariantCulture);
            r.Add(new PadState
            {
                Time = double.Parse(c[0], CultureInfo.InvariantCulture), Buttons = (Btn)ulong.Parse(c[1], CultureInfo.InvariantCulture),
                LeftStick = new(F(2), F(3)), RightStick = new(F(4), F(5)), LeftTrigger = F(6), RightTrigger = F(7),
                Gyro = new(F(8), F(9), F(10)), Accel = new(F(11), F(12), F(13)), HasMotion = F(12) != 0 || F(8) != 0,
            });
        }
        return r;
    }
}

/// <summary>Time Hilt adds between reading the controller and handing the frame to the virtual pad.</summary>
public sealed class LatencyMeter
{
    private readonly double[] _ring = new double[2000]; private int _n, _i;
    public void Add(double ms) { _ring[_i] = ms; _i = (_i + 1) % _ring.Length; _n = Math.Min(_n + 1, _ring.Length); }
    public void Reset() { _n = 0; _i = 0; }
    public int Count => _n;
    public double Average => _n == 0 ? 0 : _ring.Take(_n).Average();
    public double Max => _n == 0 ? 0 : _ring.Take(_n).Max();
    public double P99 { get { if (_n == 0) return 0; var s = _ring.Take(_n).OrderBy(x => x).ToArray(); return s[(int)Math.Min(s.Length - 1, Math.Ceiling(s.Length * 0.99) - 1)]; } }
}

/// <summary>Compares two HID lab captures to spot which bytes changed (e.g. before/after changing one setting).</summary>
public static class CaptureDiff
{
    public static List<byte[]> Parse(string log) =>
        log.Split('\n').Where(l => l.Length > 0 && l[0] != '#')
           .Select(l => l.Trim().Split(' ', StringSplitOptions.RemoveEmptyEntries).Skip(1)
                         .Select(h => byte.Parse(h, NumberStyles.HexNumber)).ToArray())
           .Where(b => b.Length > 0).ToList();

    /// <summary>For each byte position: how many distinct values it took in each capture. Positions that are constant in A
    /// but different (or constant with another value) in B are the interesting ones.</summary>
    public static List<string> Compare(List<byte[]> a, List<byte[]> b)
    {
        int len = Math.Max(a.Count == 0 ? 0 : a.Max(x => x.Length), b.Count == 0 ? 0 : b.Max(x => x.Length));
        var res = new List<string>();
        for (int i = 0; i < len; i++)
        {
            var va = a.Where(x => x.Length > i).Select(x => x[i]).Distinct().OrderBy(x => x).ToList();
            var vb = b.Where(x => x.Length > i).Select(x => x[i]).Distinct().OrderBy(x => x).ToList();
            if (va.SequenceEqual(vb)) continue;
            string S(List<byte> v) => v.Count == 0 ? "—" : v.Count > 6 ? $"{v.Count} values (varies)" : string.Join(" ", v.Select(x => x.ToString("X2")));
            res.Add($"byte {i,3}: A = {S(va)}   B = {S(vb)}");
        }
        return res;
    }
}
