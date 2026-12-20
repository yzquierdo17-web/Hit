using System.Runtime.InteropServices;
using System.Text;
using static Hilt.Platform.Win32;

namespace Hilt.Platform;

public sealed record HidDevice(string Path, ushort Vid, ushort Pid, ushort Version, string Product, string Maker,
    ushort UsagePage, ushort Usage, int InLen, int OutLen, int FeatLen)
{
    public bool IsVendorPage => UsagePage >= 0xFF00;
    public override string ToString() =>
        $"{Vid:X4}:{Pid:X4} v{Version:X4}  page {UsagePage:X4} usage {Usage:X2}  in {InLen} out {OutLen} feat {FeatLen}  {Maker} {Product}";
}

/// <summary>
/// Read-only HID explorer. Lists every HID interface (the Saber Plus/R10 dongle exposes a gamepad interface and,
/// usually, a vendor-specific one the Leadjoy app talks to), and records raw reports to a log.
/// It never writes to the device. See docs/PROTOCOL.md for how to use the logs.
/// </summary>
public static class HidProbe
{
    public static List<HidDevice> Enumerate()
    {
        var list = new List<HidDevice>();
        HidD_GetHidGuid(out var guid);
        var set = SetupDiGetClassDevs(ref guid, IntPtr.Zero, IntPtr.Zero, DIGCF_PRESENT | DIGCF_DEVICEINTERFACE);
        if (set == IntPtr.Zero || set == new IntPtr(-1)) return list;
        try
        {
            for (int i = 0; ; i++)
            {
                var data = new SP_DEVICE_INTERFACE_DATA { cbSize = Marshal.SizeOf<SP_DEVICE_INTERFACE_DATA>() };
                if (!SetupDiEnumDeviceInterfaces(set, IntPtr.Zero, ref guid, i, ref data)) break;
                SetupDiGetDeviceInterfaceDetail(set, ref data, IntPtr.Zero, 0, out int req, IntPtr.Zero);
                var buf = Marshal.AllocHGlobal(req);
                try
                {
                    Marshal.WriteInt32(buf, IntPtr.Size == 8 ? 8 : 6); // cbSize of SP_DEVICE_INTERFACE_DETAIL_DATA_W
                    if (!SetupDiGetDeviceInterfaceDetail(set, ref data, buf, req, out _, IntPtr.Zero)) continue;
                    var path = Marshal.PtrToStringUni(buf + 4)!;
                    if (Describe(path) is { } d) list.Add(d);
                }
                finally { Marshal.FreeHGlobal(buf); }
            }
        }
        finally { SetupDiDestroyDeviceInfoList(set); }
        return list;
    }

    public static HidDevice? Describe(string path)
    {
        using var h = CreateFile(path, 0, FILE_SHARE_READ | FILE_SHARE_WRITE, IntPtr.Zero, OPEN_EXISTING, 0, IntPtr.Zero);
        if (h.IsInvalid) return null;
        var a = new HIDD_ATTRIBUTES { Size = Marshal.SizeOf<HIDD_ATTRIBUTES>() };
        if (!HidD_GetAttributes(h, ref a)) return null;
        string S(Func<char[], bool> f) { var c = new char[128]; return f(c) ? new string(c).TrimEnd('\0') : ""; }
        string product = S(c => HidD_GetProductString(h, c, c.Length * 2));
        string maker = S(c => HidD_GetManufacturerString(h, c, c.Length * 2));
        HIDP_CAPS caps = default;
        if (HidD_GetPreparsedData(h, out var pp)) { HidP_GetCaps(pp, out caps); HidD_FreePreparsedData(pp); }
        return new HidDevice(path, a.VendorID, a.ProductID, a.VersionNumber, product, maker,
            caps.UsagePage, caps.Usage, caps.InputReportByteLength, caps.OutputReportByteLength, caps.FeatureReportByteLength);
    }

    /// <summary>Try reading every feature report ID (read-only GET_FEATURE). Returns the ones the device answered.</summary>
    public static List<(byte id, byte[] data)> ProbeFeatures(HidDevice d)
    {
        var res = new List<(byte, byte[])>();
        if (d.FeatLen <= 0) return res;
        using var h = CreateFile(d.Path, GENERIC_READ | GENERIC_WRITE, FILE_SHARE_READ | FILE_SHARE_WRITE, IntPtr.Zero, OPEN_EXISTING, 0, IntPtr.Zero);
        if (h.IsInvalid) return res;
        for (int id = 0; id < 256; id++)
        {
            var buf = new byte[d.FeatLen]; buf[0] = (byte)id;
            if (HidD_GetFeature(h, buf, buf.Length)) res.Add(((byte)id, buf));
        }
        return res;
    }

    /// <summary>Record raw input reports for `seconds` into a log file (one hex line per report, with ms timestamps).</summary>
    public static async Task<string> Capture(HidDevice d, double seconds, string file, CancellationToken ct = default)
    {
        using var h = CreateFile(d.Path, GENERIC_READ, FILE_SHARE_READ | FILE_SHARE_WRITE, IntPtr.Zero, OPEN_EXISTING, 0x40000000 /*OVERLAPPED*/, IntPtr.Zero);
        if (h.IsInvalid) return $"Could not open (error {Marshal.GetLastWin32Error()}). Some interfaces are locked by Windows (keyboards/mice) — that's normal.";
        using var fs = new FileStream(h, FileAccess.Read, Math.Max(1, d.InLen), isAsync: true);
        using var log = new StreamWriter(file, append: false);
        await log.WriteLineAsync($"# Spartan HID capture  {DateTime.Now:s}  {d}");
        var sw = System.Diagnostics.Stopwatch.StartNew();
        var buf = new byte[Math.Max(1, d.InLen)]; int count = 0;
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        cts.CancelAfter(TimeSpan.FromSeconds(seconds));
        try
        {
            while (!cts.IsCancellationRequested)
            {
                int n = await fs.ReadAsync(buf, cts.Token);
                if (n <= 0) break;
                await log.WriteLineAsync($"{sw.Elapsed.TotalMilliseconds,10:0.000}  {Hex(buf, n)}");
                count++;
            }
        }
        catch (OperationCanceledException) { }
        catch (IOException e) { await log.WriteLineAsync("# stopped: " + e.Message); }
        return $"{count} reports in {sw.Elapsed.TotalSeconds:0.0}s ({count / Math.Max(0.001, sw.Elapsed.TotalSeconds):0} Hz) → {file}";
    }

    public static string Hex(byte[] b, int n)
    {
        var sb = new StringBuilder(n * 3);
        for (int i = 0; i < n; i++) sb.Append(b[i].ToString("X2")).Append(' ');
        return sb.ToString().TrimEnd();
    }
}
