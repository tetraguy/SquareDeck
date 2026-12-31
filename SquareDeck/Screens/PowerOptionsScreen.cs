using SquareDeck.Services;

namespace SquareDeck.Screens;

/// <summary>
/// Settings > Power options (on the Home tab, under Device health): everything about sleeping in one place. The sleep
/// animation used to be under Looks and adaptive hibernation at the bottom of System > "Display, sound output, sleep,
/// power plan", which is why they were hard to find; they're still there too.
/// </summary>
public sealed class PowerOptionsScreen : ListScreen
{
    private (int PluggedIn, int Battery)? _screenOff, _sleep, _hibernate;
    private bool _loaded;

    /// <summary>"Hibernate after" runs longer than the other two: up to twelve hours asleep.</summary>
    private static readonly int[] HibernateChoices = { 5, 10, 15, 30, 60, 120, 180, 360, 720, 0 };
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
            _hibernate = await PowerSettings.GetHibernateTimeoutAsync();
            _plans = await PowerSettings.GetPlansAsync();
        }
        catch (Exception) { }
        _loaded = true;
        if (Host.IsTop(this)) Rebuild();
    }

    /// <summary>One timer row: what it's set to now, and a list of times to choose from.</summary>
    private void AddTimer(string label, string title, string what, bool onBattery, int minutes, int[] choices, string glyph)
    {
        AddRow(label, PowerSettings.Describe(minutes), glyph, click: async () =>
        {
            // Hibernating at all needs Windows' hibernation: offered here too, rather than a timer that does nothing.
            if (what == "hibernate" && !AdaptiveHibernate.Available && !await OfferHibernationAsync(Host, forTimer: true)) return;
            int choice = await Host.AskAsync(title, null, choices.Select(m => (m == minutes ? "\u2713  " : "") + PowerSettings.Describe(m)).ToArray());
            if (choice < 0 || choice >= choices.Length) return;
            await PowerSettings.SetAsync(what, onBattery, choices[choice]);
            await LoadAsync();
        });
    }

    protected override void Build()
    {
        var s = Host.Settings;

        AddHeader("Going to sleep");
        AddRow("Sleep animation", MainWindow.SleepAnimations.FirstOrDefault(x => x.Id == s.SleepAnimation).Name ?? "Old TV switch-off", "\uE708",
            click: () => _ = ChooseSleepAnimationAsync(), subtitle: "Plays before the device sleeps or hibernates from SquareDeck's power menu");
        AddRow("Restart and shut down animation", MainWindow.PowerAnimations.FirstOrDefault(x => x.Id == s.PowerAnimation).Name ?? "Blend into Windows", "\uE777",
            click: async () => { if (await Host.ChoosePowerAnimationAsync() && Host.IsTop(this)) Rebuild(); }, subtitle: "Plays first, then turns into Windows' own screen");
        AddRow("Lock animation", s.LockAnimation ? "On" : "Off", "\uE72E", click: () =>
        {
            s.LockAnimation = !s.LockAnimation;
            s.Save();
            Rebuild();
            if (s.LockAnimation) _ = Host.PreviewLockAnimationAsync();
        }, subtitle: "Your lock screen picture comes down over SquareDeck, then the PC locks");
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

        // The three timers, each on battery and plugged in: how long left alone before the screen turns off, before the
        // device sleeps, and how long asleep before it hibernates. They're Windows' own, for the power plan in use.
        AddHeader("Turn off the screen after");
        if (!_loaded) AddNote("Reading power settings…");
        if (_screenOff is { } screen)
        {
            AddTimer("On battery", "Turn off the screen on battery after", "monitor", true, screen.Battery, PowerSettings.MinuteChoices, "\uE83F");
            AddTimer("Plugged in", "Turn off the screen when plugged in after", "monitor", false, screen.PluggedIn, PowerSettings.MinuteChoices, "\uE945");
        }
        if (_sleep is { } sleep)
        {
            AddHeader("Sleep after");
            AddTimer("On battery", "Sleep on battery after", "standby", true, sleep.Battery, PowerSettings.MinuteChoices, "\uE83F");
            AddTimer("Plugged in", "Sleep when plugged in after", "standby", false, sleep.PluggedIn, PowerSettings.MinuteChoices, "\uE945");
        }
        if (_hibernate is { } hibernate)
        {
            AddHeader("Hibernate after (time asleep)");
            if (s.AdaptiveHibernate && AdaptiveHibernate.Available)
                AddRow("On battery", "Adaptive: " + PowerSettings.Describe(hibernate.Battery) + " now", "\uE83F", click: async () =>
                {
                    int choice = await Host.AskAsync("Set by adaptive hibernation",
                        "Adaptive hibernation changes this timer with the battery level, so a time chosen here wouldn't last. Turn adaptive hibernation off to set your own.",
                        "Turn adaptive hibernation off", "Cancel");
                    if (choice != 0) return;
                    await AdaptiveHibernate.SetAsync(s, false);
                    await LoadAsync();
                });
            else
                AddTimer("On battery", "Hibernate on battery after this long asleep", "hibernate", true, hibernate.Battery, HibernateChoices, "\uE83F");
            AddTimer("Plugged in", "Hibernate when plugged in after this long asleep", "hibernate", false, hibernate.PluggedIn, HibernateChoices, "\uE945");
            if (!AdaptiveHibernate.Available) AddNote("Hibernation is turned off in Windows, so these do nothing yet. Choosing a time offers to turn it on.");
        }

        AddHeader("Power plan and more");
        string plan = _plans.FirstOrDefault(p => p.Active).Name is { Length: > 0 } active ? "Power plan: " + active : "Which power plan Windows uses";
        AddRow("Power plan, display and sound", null, "\uE7E8", click: () => Host.Push(new PcSettingsScreen()), subtitle: plan);
        AddRow("Battery", null, "\uE83F", click: () => Host.Push(new BatteryScreen()), subtitle: "Charge, health and what's using it");

        AddHeader("In Windows");
        AddRow("Power & battery in Windows Settings", null, "\uE713", click: () => ProcessUtil.Open("ms-settings:powersleep"),
            subtitle: "Windows' own page, for anything that isn't here");
    }

    /// <summary>
    /// Hibernation is off in Windows: offers to turn it on (one administrator prompt), instead of only saying how.
    /// True when it's on afterwards, so what was asked for can go ahead.
    /// </summary>
    public static async Task<bool> OfferHibernationAsync(MainWindow host, bool forTimer = false)
    {
        // Each a whole sentence of its own (not pieced together), so the translations match.
        int choice = await host.AskAsync("Hibernation is turned off in Windows",
            forTimer
                ? "A hibernate timer needs Windows' hibernation. SquareDeck can turn it on for you: Windows will ask for administrator permission once. It sets aside a file on the system drive about as large as part of the memory."
                : "Adaptive hibernation needs Windows' hibernation. SquareDeck can turn it on for you: Windows will ask for administrator permission once. It sets aside a file on the system drive about as large as part of the memory.",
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
