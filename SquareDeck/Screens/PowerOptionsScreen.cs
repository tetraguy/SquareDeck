using SquareDeck.Services;

namespace SquareDeck.Screens;

/// <summary>
/// Settings > Power options (on the Home tab, under Device health): everything about sleeping in one place. The sleep
/// animation used to be under Looks and adaptive hibernation at the bottom of System > "Display, sound output, sleep,
/// power plan", which is why they were hard to find; they're still there too.
/// </summary>
public sealed class PowerOptionsScreen : ListScreen
{
    private (int PluggedIn, int Battery)? _screenOff, _sleep;
    private List<(string Id, string Name, bool Active)> _plans = new();

    public PowerOptionsScreen() : base("Power options") { }

    public override void OnShown()
    {
        Rebuild();
        _ = LoadAsync();
    }

    public override void OnResumed() => _ = LoadAsync();

    private async Task LoadAsync()
    {
        try
        {
            _screenOff = await PowerSettings.GetScreenTimeoutAsync();
            _sleep = await PowerSettings.GetSleepTimeoutAsync();
            _plans = await PowerSettings.GetPlansAsync();
        }
        catch (Exception) { }
        if (Host.IsTop(this)) Rebuild();
    }

    protected override void Build()
    {
        var s = Host.Settings;

        AddHeader("Going to sleep");
        AddRow("Sleep animation", MainWindow.SleepAnimations.FirstOrDefault(x => x.Id == s.SleepAnimation).Name ?? "Old TV switch-off", "\uE708",
            click: () => _ = ChooseSleepAnimationAsync(), subtitle: "Plays before the device sleeps or hibernates from SquareDeck's power menu");
        AddRow("Adaptive hibernation", AdaptiveHibernate.Describe(s), "\uEC46", click: async () =>
        {
            if (!AdaptiveHibernate.Available)
            {
                if (!await PowerOptionsScreen.OfferHibernationAsync(Host)) return;
            }
            await AdaptiveHibernate.SetAsync(s, !s.AdaptiveHibernate);
            if (Host.IsTop(this)) Rebuild();
        }, subtitle: "On battery, a sleeping device hibernates sooner the lower the battery is, so it isn't empty when you pick it up");
        if (s.AdaptiveHibernate && AdaptiveHibernate.Available)
            AddNote("Asleep on battery, the device hibernates after " +
                    string.Join(", ", AdaptiveHibernate.Bands.Select(b => PowerSettings.Describe(b.Minutes) + (b.AtLeast > 0 ? $" at {b.AtLeast}% or more" : " below that"))) +
                    $". At {AdaptiveHibernate.HibernateNowPercent}% or less, Sleep in SquareDeck hibernates straight away. Waking from hibernation takes longer than from sleep.");
        else
            AddNote("The power button itself is Windows' own: on handhelds like the ROG Ally it turns the screen off before any app can draw, so the animation plays for Sleep and Hibernate chosen in SquareDeck.");

        AddHeader("Timers and power plan");
        string screen = _screenOff is { } so ? $"Screen off: {PowerSettings.Describe(so.Battery)} on battery, {PowerSettings.Describe(so.PluggedIn)} plugged in" : "";
        string sleep = _sleep is { } sl ? $"Sleep: {PowerSettings.Describe(sl.Battery)} on battery, {PowerSettings.Describe(sl.PluggedIn)} plugged in" : "";
        string plan = _plans.FirstOrDefault(p => p.Active).Name is { Length: > 0 } active ? "Power plan: " + active : "";
        string summary = string.Join("  \u00B7  ", new[] { screen, sleep, plan }.Where(t => t.Length > 0));
        AddRow("Sleep, screen-off and power plan", null, "\uE7E8", click: () => Host.Push(new PcSettingsScreen()),
            subtitle: summary.Length > 0 ? summary : "When the screen turns off, when the device sleeps, and which power plan Windows uses");
        AddRow("Battery", null, "\uE83F", click: () => Host.Push(new BatteryScreen()), subtitle: "Charge, health and what's using it");

        AddHeader("In Windows");
        AddRow("Power & battery in Windows Settings", null, "\uE713", click: () => ProcessUtil.Open("ms-settings:powersleep"),
            subtitle: "Windows' own page, for anything that isn't here");
    }

    /// <summary>
    /// Hibernation is off in Windows: offers to turn it on (one administrator prompt), instead of only saying how.
    /// True when it's on afterwards, so what was asked for can go ahead.
    /// </summary>
    public static async Task<bool> OfferHibernationAsync(MainWindow host)
    {
        int choice = await host.AskAsync("Hibernation is turned off in Windows",
            "Adaptive hibernation needs Windows' hibernation. SquareDeck can turn it on for you: Windows will ask for administrator permission once. " +
            "It sets aside a file on the system drive about as large as part of the memory.",
            "Turn it on", "Cancel");
        if (choice != 0) return false;
        var (on, problem) = await AdaptiveHibernate.TurnOnHibernationAsync();
        if (on) return true;
        await host.AskAsync("Hibernation wasn't turned on",
            problem + "\n\nYou can also do it by hand: open Terminal as administrator and run \"powercfg /hibernate on\".", "OK");
        return false;
    }

    private async Task ChooseSleepAnimationAsync()
    {
        var all = MainWindow.SleepAnimations;
        string now = Host.Settings.SleepAnimation;
        int choice = await Host.AskAsync("Sleep animation",
            "Plays when you choose Sleep or Hibernate in SquareDeck, then the device sleeps. Picking one shows it once.",
            all.Select(a => (a.Id == now ? "\u2713  " : "") + a.Name + "  \u00B7  " + a.About).ToArray());
        if (choice < 0 || choice >= all.Length) return;
        Host.Settings.SleepAnimation = all[choice].Id;
        Host.Settings.Save();
        if (Host.IsTop(this)) Rebuild();
        await Host.PreviewSleepAnimationAsync(all[choice].Id);
    }
}
