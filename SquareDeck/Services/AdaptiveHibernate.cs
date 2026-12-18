using Microsoft.Win32;

namespace SquareDeck.Services;

/// <summary>
/// 10.7.0: adaptive hibernation (Settings > System > Power and sleep). A sleeping handheld still drains its battery;
/// hibernating doesn't, but takes longer to come back. With this on, how long the device stays asleep on battery
/// before Windows hibernates it follows the battery: hours when it's full, minutes when it's low. And a sleep started
/// from SquareDeck with the battery nearly empty hibernates straight away.
///
/// A sleeping app can't act, so it works through Windows' own "Hibernate after" timer (powercfg, on battery only): the
/// timer is set again whenever the battery moves into another band, so it's right however the device goes to sleep
/// (the power button included). Your own value is remembered and put back when this is turned off. Plugged in, nothing
/// is changed.
/// </summary>
public static class AdaptiveHibernate
{
    /// <summary>Battery at or above this percent: asleep this many minutes before hibernating. Lowest band last.</summary>
    public static readonly (int AtLeast, int Minutes)[] Bands = { (70, 180), (40, 90), (20, 30), (0, 10) };

    /// <summary>At or under this percent on battery, sleeping from SquareDeck hibernates instead.</summary>
    public const int HibernateNowPercent = 10;

    private static Settings? _settings;
    private static System.Threading.Timer? _timer;
    private static int _applied = -1;          // the minutes last given to Windows
    private static DateTime _appliedAt;
    private static int _busy;

    /// <summary>True when Windows has hibernation turned on (it needs its hibernation file).</summary>
    public static bool Available
    {
        get
        {
            try { return Registry.GetValue(@"HKEY_LOCAL_MACHINE\SYSTEM\CurrentControlSet\Control\Power", "HibernateEnabled", 0) is int on && on == 1; }
            catch (Exception) { return false; }
        }
    }

    /// <summary>
    /// Turns Windows' hibernation on ("powercfg /hibernate on", as administrator: Windows asks first). True when it's on
    /// afterwards; otherwise what went wrong (the prompt declined, no room for the hibernation file, not supported).
    /// </summary>
    public static async Task<(bool On, string Problem)> TurnOnHibernationAsync()
    {
        string said;
        try { said = await Maintenance.RunElevatedAsync("powercfg /hibernate on"); }
        catch (Exception ex) { said = ex.Message; }
        if (Available) return (true, "");
        return (false, string.IsNullOrWhiteSpace(said) || said == "Done." ? "Windows didn't turn hibernation on. This device may not support it." : said);
    }

    public static int MinutesFor(int percent)
    {
        foreach (var (atLeast, minutes) in Bands) if (percent >= atLeast) return minutes;
        return Bands[^1].Minutes;
    }

    /// <summary>What it's doing now, for Settings: "Hibernates after 90 min asleep (battery at 55%)".</summary>
    public static string Describe(Settings s)
    {
        if (!Available) return "Hibernation is turned off in Windows";
        if (!s.AdaptiveHibernate) return "Off";
        if (Battery.IsPluggedIn()) return "On (plugged in: your own setting is used)";
        return Battery.GetPercent() is int p ? $"On: hibernates after {PowerSettings.Describe(MinutesFor(p))} asleep (battery at {p}%)" : "On";
    }

    /// <summary>A sleep started from SquareDeck should be a hibernate: it's on, on battery, and the battery is nearly empty.</summary>
    public static bool HibernateNow(Settings s) =>
        s.AdaptiveHibernate && Available && !Battery.IsPluggedIn() && Battery.GetPercent() is int p && p <= HibernateNowPercent;

    /// <summary>Starts watching the battery (once, at startup). Does nothing until the setting is on.</summary>
    public static void Start(Settings settings)
    {
        _settings = settings;
        _timer ??= new System.Threading.Timer(_ => _ = CheckAsync(), null, TimeSpan.FromSeconds(20), TimeSpan.FromMinutes(2));
        try { SystemEvents.PowerModeChanged += (_, _) => _ = CheckAsync(); } catch (Exception) { }
    }

    /// <summary>Turns it on or off from Settings. Turning it on remembers Windows' own value; off puts it back.</summary>
    public static async Task SetAsync(Settings s, bool on)
    {
        if (on == s.AdaptiveHibernate) return;
        if (on)
        {
            var now = await PowerSettings.GetHibernateTimeoutAsync();
            s.AdaptiveHibernateSaved = now?.Battery ?? -1;
            s.AdaptiveHibernate = true;
            s.Save();
            _applied = -1;
            await CheckAsync();
        }
        else
        {
            s.AdaptiveHibernate = false;
            int back = s.AdaptiveHibernateSaved;
            s.AdaptiveHibernateSaved = -1;
            s.Save();
            _applied = -1;
            if (back >= 0) await PowerSettings.SetHibernateOnBatteryAsync(back);
        }
    }

    /// <summary>Sets Windows' "Hibernate after" (on battery) for the battery's level, when that has changed.</summary>
    public static async Task CheckAsync()
    {
        var s = _settings;
        if (s == null || !s.AdaptiveHibernate || !Available || Battery.IsPluggedIn()) return;
        if (Battery.GetPercent() is not int percent) return;
        int minutes = MinutesFor(percent);
        // Again every 20 minutes even when unchanged: another power plan may have been chosen, with its own value.
        if (minutes == _applied && (DateTime.UtcNow - _appliedAt).TotalMinutes < 20) return;
        if (System.Threading.Interlocked.Exchange(ref _busy, 1) == 1) return;
        try
        {
            if (await PowerSettings.SetHibernateOnBatteryAsync(minutes)) { _applied = minutes; _appliedAt = DateTime.UtcNow; }
        }
        finally { System.Threading.Interlocked.Exchange(ref _busy, 0); }
    }
}
