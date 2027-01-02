namespace SquareDeck.Services;

/// <summary>Power being used right now: what the processor's own counters say, and what's leaving the battery.</summary>
public static class PowerDraw
{
    private static PowerMeter? _meter;

    /// <summary>The processor and graphics together, in watts. Null where Windows has no reading of it. Ask off the interface thread, about once a second.</summary>
    public static double? Chip()
    {
        try { return (_meter ??= new PowerMeter()).Watts(); }
        catch (Exception) { return null; }
    }

    /// <summary>The whole device while it runs on battery, in watts. Null while it's plugged in.</summary>
    public static double? Battery()
    {
        try
        {
            var report = Windows.Devices.Power.Battery.AggregateBattery.GetReport();
            return report.ChargeRateInMilliwatts is int rate && rate < -100 ? -rate / 1000.0 : null;
        }
        catch (Exception) { return null; }
    }
}
