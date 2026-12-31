namespace SquareDeck.Services;

/// <summary>
/// How fast the battery is charging right now and about how long until it's full, read live from the battery itself
/// (Windows gives no "time until full" of its own). The rate is steadied over the last few readings, and the time
/// counts to the charge limit when one is set, since that's where charging stops.
/// </summary>
public static class Charging
{
    /// <param name="Watts">Power going into the battery.</param>
    /// <param name="UntilFull">Time to the target at this rate (null when it can't be worked out, or it's there already).</param>
    /// <param name="TargetPercent">100, or the charge limit.</param>
    public readonly record struct Reading(double Watts, TimeSpan? UntilFull, int TargetPercent);

    private static readonly Queue<(DateTime At, double Watts)> Recent = new();
    private static readonly object Lock = new();

    /// <summary>The reading while the battery is taking charge; null on battery, when full, or with no battery.</summary>
    public static Reading? Now(int limitPercent = 0)
    {
        try
        {
            if (!Battery.IsPluggedIn()) { lock (Lock) Recent.Clear(); return null; }
            var report = global::Windows.Devices.Power.Battery.AggregateBattery.GetReport();
            if (report.ChargeRateInMilliwatts is not int rate || rate <= 0) { lock (Lock) Recent.Clear(); return null; }
            double watts = rate / 1000.0, steady;
            lock (Lock)
            {
                // One reading kept every few seconds (this is asked for often), over the last minute or two.
                var now = DateTime.UtcNow;
                if (Recent.Count == 0 || now - Recent.Last().At >= TimeSpan.FromSeconds(5)) Recent.Enqueue((now, watts));
                while (Recent.Count > 16 || (Recent.Count > 0 && now - Recent.Peek().At > TimeSpan.FromMinutes(2))) Recent.Dequeue();
                steady = Recent.Count > 0 ? Recent.Average(r => r.Watts) : watts;
            }
            int target = limitPercent is >= 20 and < 100 ? limitPercent : 100;
            TimeSpan? until = null;
            if (report.RemainingCapacityInMilliwattHours is int remaining && report.FullChargeCapacityInMilliwattHours is int full && full > 0 && steady > 0.2)
            {
                double goal = full * (target / 100.0);
                if (goal > remaining)
                {
                    double hours = (goal - remaining) / (steady * 1000.0);
                    // The last stretch to 100% is slower than the rest (the battery tapers), so that part is padded.
                    if (target == 100 && remaining < full) hours *= 1 + 0.25 * Math.Clamp((full * 0.2) / Math.Max(1, full - remaining), 0, 1);
                    if (hours is > 0 and < 24) until = TimeSpan.FromHours(hours);
                }
            }
            return new Reading(steady, until, target);
        }
        catch (Exception) { return null; }
    }

    /// <summary>"Fast", "Normal" or "Slow", by the power going in.</summary>
    public static string Speed(double watts) => watts >= 45 ? "Fast" : watts >= 18 ? "Normal" : "Slow";

    /// <summary>"1 h 10 min" / "25 min".</summary>
    public static string Duration(TimeSpan t) =>
        t.TotalHours >= 1 ? $"{(int)t.TotalHours} h {t.Minutes} min" : $"{Math.Max(1, t.Minutes)} min";

    /// <summary>"1h 10m" / "25m", for tight spots.</summary>
    public static string Short(TimeSpan t) =>
        t.TotalHours >= 1 ? $"{(int)t.TotalHours}h {t.Minutes:00}m" : $"{Math.Max(1, t.Minutes)}m";
}
