namespace Hilt.Core.Diagnostics;

/// <summary>
/// Works out a controller's real report rate from the moments new reports arrived
/// (while the stick is being spun, so every report carries a change).
/// </summary>
public static class ReportRate
{
    public sealed record Result(double AverageHz, double PeakHz, double JitterMs, int Reports, double Seconds, string Verdict);

    public static Result Analyze(IReadOnlyList<double> reportTimes)
    {
        if (reportTimes.Count < 20) return new Result(0, 0, 0, reportTimes.Count, 0, "Not enough movement — keep spinning the stick for the whole test.");
        double span = reportTimes[^1] - reportTimes[0];
        double avg = (reportTimes.Count - 1) / Math.Max(1e-6, span);

        // Peak: best rate over any 100 ms window.
        double peak = 0; int j = 0;
        for (int i = 0; i < reportTimes.Count; i++)
        {
            while (reportTimes[i] - reportTimes[j] > 0.1) j++;
            if (reportTimes[i] - reportTimes[j] >= 0.05) peak = Math.Max(peak, (i - j) / (reportTimes[i] - reportTimes[j]));
        }

        var gaps = new List<double>(reportTimes.Count);
        for (int i = 1; i < reportTimes.Count; i++) gaps.Add(reportTimes[i] - reportTimes[i - 1]);
        double mean = gaps.Average();
        double jitter = Math.Sqrt(gaps.Sum(g => (g - mean) * (g - mean)) / gaps.Count) * 1000;

        string verdict = peak switch
        {
            >= 800 => "✔ ~1000 Hz — full speed (cable or 2.4 GHz dongle). Nothing to change.",
            >= 400 => "~500 Hz — good, but the controller can do 1000 Hz. Check the polling rate in the Leadjoy app, and use the cable or dongle.",
            >= 200 => "~250 Hz — lower than it should be. Set polling rate to 1000 Hz in the Leadjoy app and use the cable or R10 dongle.",
            >= 90 => "~125 Hz — this is Bluetooth speed. Switch to the cable or the R10 dongle for 1000 Hz (8× more responsive).",
            _ => "Very low — the stick probably wasn't moving all the time, or the connection is struggling. Try again on the cable.",
        };
        return new Result(Math.Round(avg), Math.Round(peak), Math.Round(jitter, 2), reportTimes.Count, Math.Round(span, 2), verdict);
    }
}
