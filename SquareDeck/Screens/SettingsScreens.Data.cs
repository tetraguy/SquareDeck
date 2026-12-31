using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Microsoft.Win32;
using SquareDeck.Services;
using Windows.Devices.Radios;

namespace SquareDeck.Screens;

// The Settings page, continued: per-style settings, tilt options, Updates and data, and the helpers they share (split out of SettingsScreens.cs in 9.2.7; same class).
public sealed partial class SettingsScreen
{
    // ---------------------------------------------------------------- this style only, or every style (8.5.81)

    /// <summary>
    /// Turns a cover or tile effect on or off. Turning one on asks whether it's for the UI style in use only (it then
    /// turns itself off on other styles and back on when this one returns) or for every style.
    /// </summary>
    internal void ToggleLab(string id, string label, Action done)
    {
        if (Labs.On(id)) { Labs.TurnOff(id); done(); return; }
        if (!Labs.IsScoped(id)) { Labs.Set(id, true); done(); return; }
        _ = TurnOnScopedAsync(id, label, done);
    }

    private async Task TurnOnScopedAsync(string id, string label, Action done)
    {
        var style = UiStyles.Current;
        int c = await Host.AskAsync(label, $"Use it with {style.Name} only, or with every UI style? Kept to {style.Name}, it turns off " +
            "when you choose another style and comes back, as you left it, when you return.", $"{style.Name} only", "Every UI style", "Cancel");
        if (c is < 0 or > 1) return;
        Labs.SetScope(id, null);
        if (c == 0) Labs.SetScope(id, style.Id);
        Labs.Set(id, true);
        done();
    }

    /// <summary>"Applies to": which styles an effect that's on is kept to, changeable without turning it off.</summary>
    internal void AddScopeRow(string id, string label)
    {
        var styles = Labs.ScopeStyles(id);
        string value = styles == null ? "Every UI style"
            : styles.Length == 1 ? UiStyles.Find(styles[0]).Name + " only"
            : $"{styles.Length} styles";
        AddRow("Applies to", value, "\uE790", click: async () =>
        {
            var style = UiStyles.Current;
            int c = await Host.AskAsync(label + ": applies to", styles is { Length: > 1 }
                    ? "On with: " + string.Join(", ", styles.Select(x => UiStyles.Find(x).Name)) + "." : null,
                $"{style.Name} only", "Every UI style", "Cancel");
            if (c is < 0 or > 1) return;
            Labs.SetScope(id, null);
            if (c == 0) Labs.SetScope(id, style.Id);
            Rebuild();
        }, subtitle: "Kept to some styles, it turns off on the others and comes back when you return to them");
    }

    /// <summary>Covers that tilt or the Continue parallax: one or the other, chosen here.</summary>
    private async Task ChooseMotionEffectAsync(string id, string label, string rival, string rivalName)
    {
        int c = await Host.AskAsync("Choose one tilt effect",
            $"{label} and {rivalName} both move with the handheld's motion sensor, so only one can be on at a time. Which do you want?",
            label, rivalName, "Cancel");
        if (c == 0) Labs.Set(id, true);        // turns the other off
        else if (c == 1) Labs.Set(rival, true); // keeps the other (on already)
        else return;
        Rebuild();
    }

    /// <summary>A feature that's always there now: a row that opens its page.</summary>
    private void AddFeaturePage(string id, string label, string? subtitle = null)
    {
        if (Labs.Feature(id) is not { } f || LabPage(id) is not { } open) return;
        AddRow(label, null, f.Glyph, click: open, subtitle: subtitle ?? f.About);
    }

    /// <summary>Covers that tilt: how far they move, how they move, the zoom, and which way.</summary>
    private void BuildTiltOptions()
    {
        string strength = Labs.Get("tilt.strength", "1");
        AddRow("Tilt strength", strength switch { "0.5" => "Subtle", "1.6" => "Strong", "2.4" => "Extreme", _ => "Normal" }, "\uE8B4",
            click: () => { Labs.Put("tilt.strength", strength switch { "0.5" => "1", "1" => "1.6", "1.6" => "2.4", _ => "0.5" }); Rebuild(); });
        string style = Labs.Get("tilt.style", "shift");
        AddRow("Tilt effect", style switch { "swing" => "Swing", "skew" => "3D lean", "float" => "Float with shadow", _ => "Parallax shift" }, "\uE7B8",
            click: () => { Labs.Put("tilt.style", style switch { "shift" => "swing", "swing" => "skew", "skew" => "float", _ => "shift" }); Rebuild(); },
            subtitle: "Parallax shift slides the art, Swing turns it, 3D lean leans it like a card, Float lifts it with a moving shadow");
        bool zoom = Labs.Get("tilt.zoom", "1") == "1";
        AddRow("Zoom the tilted cover", OnOff(zoom), "\uE71E", click: () => { Labs.Put("tilt.zoom", zoom ? "0" : "1"); Rebuild(); },
            subtitle: "A little larger, so its edges never show while it moves");
        bool invert = Labs.Get("tilt.invert") == "1";
        AddRow("Reverse the direction", OnOff(invert), "\uE8AB", click: () => { Labs.Put("tilt.invert", invert ? "0" : "1"); Rebuild(); });
    }

    private void BuildData(Settings s)
    {
        AddHeader("Updates");
        // Press it five times for a surprise.
        AddRow("This version", "SquareDeck " + Updater.Current, "\uE946", click: () => EasterEgg.Tap(Host));
        AddRow("Check for updates automatically", OnOff(s.AutoUpdateCheck), "\uE777", click: () =>
            Toggle(() => s.AutoUpdateCheck = !s.AutoUpdateCheck),
            subtitle: "When SquareDeck starts and every 12 hours" + (s.LastUpdateCheck > DateTime.MinValue ? "  ·  Last checked " + Ui.Ago(s.LastUpdateCheck.ToLocalTime()) : ""));
        AddRow("Check for updates now", glyph: "\uE895", click: () => _ = Host.CheckForUpdatesAsync(manual: true));
        AddRow("What's new after an update", OnOff(s.WhatsNewAfterUpdate), "\uE789", click: () =>
            Toggle(() => s.WhatsNewAfterUpdate = !s.WhatsNewAfterUpdate), subtitle: "The new version's changes, once, the first time SquareDeck starts after an update");
        AddFeature("autoupdate");
        // 9.3.5: the developer's site, opened in SquareDeck's own browser.
        AddRow("View developer's page", "squaredeck.net", "\uE774", click: () => Host.Push(new BrowserScreen("https://squaredeck.net")),
            subtitle: "SquareDeck's website: what's new, what's coming and more about the launcher");
        // 10.1.0: who made it, with their picture (Assets\Developer.png, kept with SquareDeck: nothing is fetched to show it).
        var developer = DeveloperPicture();
        AddRow("Developed with love by TetraDev", "github.com/tetraguy", glyph: developer == null ? "\uE77B" : null, icon: developer,
            click: () => Host.Push(new BrowserScreen("https://github.com/tetraguy?tab=repositories")));
        if (s.SkippedVersion.Length > 0)
            AddRow("Stop ignoring " + s.SkippedVersion, glyph: "\uE7A7", click: () => Toggle(() => s.SkippedVersion = ""));

        // 9.2.6: Updates had grown to fifteen rows; what's new and the update screen's look are groups of their own.
        AddHeader("What's new");
        AddRow("What's new in this version", null, "\uE81C", click: () => _ = ShowThisVersionAsync());
        AddRow("View changelogs", null, "\uE81C", subtitle: "What changed in each version", click: () => Host.Push(new ChangelogScreen()));
        AddRow("Credits", null, "\uE946", subtitle: "The artists behind the Advanced styles' kits, sounds and fonts", click: () => Host.Push(new CreditsScreen()));

        AddHeader("Update screen");
        AddRow("Update screen animation", SilentUpdate.Looks.FirstOrDefault(l => l.Id == s.UpdaterLook).Name ?? "Building blocks", "\uE768",
            click: () => Pick("Update screen animation", SilentUpdate.Looks.Select(l => (l.Id, l.Name, "")).ToArray(), id => s.UpdaterLook = id),
            subtitle: "What moves behind the progress while SquareDeck updates itself");
        AddRow("Update screen vibration", SilentUpdate.Haptics.FirstOrDefault(h => h.Id == s.UpdaterHaptic).Name ?? "A different one each time", "\uE7FC",
            click: () => Pick("Update screen vibration", SilentUpdate.Haptics.Select(h => (h.Id, h.Name, "")).ToArray(), id => s.UpdaterHaptic = id),
            subtitle: s.RumbleStrength > 0 ? "How the controller vibrates during an update" : "Turn on vibration in Controller settings to feel it");
        // 10.7.0: the stick lights during an update's download (ROG Ally).
        if (AllyControl.IsAlly)
            AddRow("Update light animation", LightFx.UpdateEffects.FirstOrDefault(e => e.Id == s.UpdateLightFx).Name ?? LightFx.UpdateEffects[0].Name, "\uE781",
                click: () => _ = ChooseUpdateLightsAsync(),
                subtitle: "What the thumbstick lights do while SquareDeck downloads an update");
        AddRow("Try the update screen", glyph: "\uE7B3", click: () => Host.PreviewUpdateScreen(),
            subtitle: "Plays it without installing anything. Press any button to close it");

        AddHeader("Crashes and bug reports");
        AddFeature("crashrecovery");
        AddFeature("bugreport");

        AddHeader("Your data");
        AddRow("Backup and restore", glyph: "\uE74E", click: () => Host.Push(new BackupScreen()));
        AddRow("Downloaded art and video", CacheLabel(s), "\uE7B8", click: CacheOptions);
        AddHeader("Start over");
        AddRow("Run first-time setup again", glyph: "\uE771", click: () => _ = Host.RunSetupAsync());
        AddRow("Reset the launcher", "Settings only, or everything", "\uE74D", click: () => _ = Host.ResetLauncherAsync());
        // 9.4.0
        AddRow("Repair or uninstall SquareDeck", null, "\uE90F", click: () => _ = Host.RepairOrUninstallAsync(),
            subtitle: "Download SquareDeck again and reinstall it, or remove it from this PC. Keep your data or start fresh either way");
    }

    private async void ChooseExitStyle()
    {
        int choice = await Host.AskAsync("Closing animation", "Plays when you choose Exit SquareDeck from the Power menu.",
            MainWindow.ExitStyles.Select(x => x.Name).ToArray());
        if (choice >= 0) Toggle(() => { Host.Settings.ExitStyle = MainWindow.ExitStyles[choice].Id; Host.Settings.ExitAnimation = true; });
    }

    private static string OnOff(bool on) => on ? "On" : "Off";

    private static readonly int[] CacheLimits = { 0, 250, 500, 1000, 2000, 5000 };

    private static string LimitName(int mb) => mb <= 0 ? "No limit" : mb >= 1000 ? mb / 1000 + " GB" : mb + " MB";

    private static string CacheLabel(Settings s) =>
        $"{CacheControl.SizeBytes() / 1024d / 1024d:0} MB used, limit: {LimitName(s.CacheLimitMb).ToLowerInvariant()}";

    private async void CacheOptions()
    {
        var s = Host.Settings;
        var labels = CacheLimits.Select(m => "Limit: " + LimitName(m)).Append("Clear downloaded art now").ToArray();
        int choice = await Host.AskAsync("Downloaded art and video",
            "Covers, backgrounds, logos, animated covers and store details saved on this PC. When the limit is reached the " +
            "items you haven't seen for longest are removed; they download again when needed. Images you chose yourself are never removed.",
            labels);
        if (choice < 0) return;
        if (choice == CacheLimits.Length)
        {
            _ = Host.RedownloadArtAsync();
        }
        else
        {
            s.CacheLimitMb = CacheLimits[choice];
            s.Save();
            if (s.CacheLimitMb > 0) await Task.Run(() => CacheControl.Trim(s.CacheLimitMb * 1024L * 1024L));
        }
        Rebuild();
    }

    private async void ClockOptions()
    {
        var s = Host.Settings;
        int choice = await Host.AskAsync("Clock", null,
            s.Clock24Hour ? "Use 12-hour time" : "Use 24-hour time",
            s.ClockSeconds ? "Hide seconds" : "Show seconds",
            s.ClockDate ? "Hide the date" : "Show the date");
        if (choice < 0) return;
        if (choice == 0) s.Clock24Hour = !s.Clock24Hour;
        else if (choice == 1) s.ClockSeconds = !s.ClockSeconds;
        else s.ClockDate = !s.ClockDate;
        s.Save();
        Host.ApplySettings();
        Rebuild();
    }

    private async void ChooseBootVideo()
    {
        var s = Host.Settings;
        int choice = await Host.AskAsync("Boot video",
            "Played when the launcher opens, instead of the logo animation. Any button skips it. " +
            "\u201CStartup chime and intro\u201D must be on.",
            "Choose a video\u2026", "Use the built-in animation", "Cancel");
        if (choice == 1) s.BootVideo = "";
        else if (choice == 0)
        {
            var file = await Host.PickFileAsync("Choose a boot video", new[] { ".mp4", ".wmv", ".avi", ".mov", ".mkv", ".webm" });
            if (file == null) return;
            s.BootVideo = file;
        }
        else return;
        s.Save();
        Rebuild();
    }

    private async void ChooseLibraryLayout()
    {
        var s = Host.Settings;
        var layouts = LibraryScreen.Layouts;
        int choice = await Host.AskAsync("Library layout", null, layouts.Select(l => l.Name).ToArray());
        if (choice < 0) return;
        if (UiLayouts.LibraryOverride != null) UiLayouts.LibraryFollows = false; // 9.0.30: your pick wins over the UI layout's
        s.LibraryLayout = layouts[choice].Id;
        if (s.LibraryLayout == "showcase") s.LibraryView = "header"; // Showcase is rectangles
        s.Save();
        Rebuild();
    }

    /// <summary>Pick one of the boost animations (or a different one each time); each plays as it's chosen.</summary>
    private async void ChooseLaunchAnimation()
    {
        var s = Host.Settings;
        var names = LaunchSplashScreen.Styles.Select(x => x.Name + "  —  " + x.About).Append("Surprise me  —  a different one each time").ToArray();
        int choice = await Host.AskAsync("Splash animation", "What plays while a game starts. Pick one to see it.", names);
        if (choice < 0) return;
        s.LaunchAnimation = choice < LaunchSplashScreen.Styles.Length ? LaunchSplashScreen.Styles[choice].Id : "random";
        s.Save();
        Rebuild();
        Host.Push(LaunchSplashScreen.Preview(s.LaunchAnimation));
    }

    private async void ChooseBoostAnimation()
    {
        var s = Host.Settings;
        var names = BoostScreen.Styles.Select(x => x.Name).Append("Surprise me").ToArray();
        int current = Array.FindIndex(BoostScreen.Styles, x => x.Id == s.BoostAnimation);
        int choice = await Host.AskAsync("Boost animation", null, names);
        if (choice < 0) return;
        s.BoostAnimation = choice < BoostScreen.Styles.Length ? BoostScreen.Styles[choice].Id : "random";
        s.Save();
        Rebuild();
        Host.Push(new BoostScreen(null, s.BoostAnimation, s.BoostRumble, preview: true));
    }

    private async void RumbleStrength()
    {
        var s = Host.Settings;
        var dialog = new SliderDialog("Vibration strength",
            "How strongly the controller buzzes as you move around. Slide to the far left to turn it off.",
            "Strength", "\uE7FC", s.RumbleStrength, v => Host.RumbleTest(v));
        Host.Push(dialog);
        s.RumbleStrength = await dialog.Result;
        s.Vibration = s.RumbleStrength > 0;
        s.Save();
        Rebuild();
    }

    private async void ChooseLaunchChime()
    {
        var s = Host.Settings;
        int choice = await Host.AskAsync("Game start chime", "Played each time you start a game.",
            UiSound.LaunchChimes.Select(c => c.Name).ToArray());
        if (choice < 0) return;
        var id = UiSound.LaunchChimes[choice].Id;

        if (id == "custom")
        {
            var picked = await Host.PickFileAsync("Choose a sound", new[] { ".wav" });
        if (picked == null) return;
            s.LaunchChimeFile = picked;
        }
        s.LaunchChime = id;
        s.Save();
        UiSound.SetLaunchChime(s.LaunchChime, s.LaunchChimeFile);
        UiSound.Launch(); // preview
        Rebuild();
    }

    /// <summary>Asks for the user's Steam Web API key and saves it. Shared with the Friends page.</summary>
    public const string SteamKeyPage = "https://steamcommunity.com/dev/apikey";

    public static async Task EditSteamKeyAsync(MainWindow host, Action done)
    {
        // A key copied from Steam's page is offered straight away.
        string copied = "";
        try
        {
            var text = System.Windows.Clipboard.ContainsText() ? System.Windows.Clipboard.GetText().Trim() : "";
            if (System.Text.RegularExpressions.Regex.IsMatch(text, "^[0-9A-Fa-f]{32}$") && text != host.Settings.SteamWebApiKey) copied = text;
        }
        catch (Exception) { }

        bool has = host.Settings.SteamWebApiKey.Length > 0;
        var options = new List<(string, string)>
        {
            ("Sign in with Steam (scan a QR code with the Steam app)", "\uE8D7"),
            (copied.Length > 0 ? "Use the key I copied" : "Enter my key", copied.Length > 0 ? "\uE77F" : "\uE765"),
            ("Get a key from Steam (opens in the browser)", "\uE774")
        };
        if (has) options.Add(("Remove my key", "\uE74D"));
        int choice = await host.AskWithIconsAsync("Steam Web API key",
            "A free key from Steam lets SquareDeck list your friends and the games you own but haven't installed. " +
            "On Steam's page, sign in, type any domain name (for example \"localhost\"), agree, and copy the key. " +
            "It's stored only on this PC.", options.ToArray());
        if (choice == 0)
        {
            // Steam's own sign-in (a QR code for the Steam app), then SquareDeck reads or registers the key itself.
            var signIn = new SteamSignInScreen();
            host.Push(signIn);
            if (await signIn.Result) done();
            return;
        }
        choice--; // the rest as before
        if (choice == 1)
        {
            host.Push(BrowserScreen.Open(host, SteamKeyPage));
            host.ShowToast("Steam Web API key", "Copy your key, then come back", "Press B to leave the browser, then choose Steam Web API key again.", "", "info");
            return;
        }
        if (choice == 2)
        {
            host.Settings.SteamWebApiKey = "";
            host.Settings.Save();
            done();
            return;
        }
        if (choice != 0) return;
        var key = await host.PromptAsync("Steam Web API key", "Paste or type the 32-character key from " + SteamKeyPage + ".",
            copied.Length > 0 ? copied : host.Settings.SteamWebApiKey);
        if (key == null) return;
        host.Settings.SteamWebApiKey = key.Trim();
        host.Settings.Save();
        done();
    }

    private static readonly (string Id, string Name)[] SummonCombos =
    {
        ("default", "Guide, or View + Menu"), ("guide", "Guide only"), ("view+menu", "View + Menu"),
        ("l3+r3", "Both sticks pressed in"), ("lb+rb+view", "LB + RB + View")
    };

    private static string SummonLabel(string id) => SummonCombos.FirstOrDefault(c => c.Id == id).Name ?? SummonCombos[0].Name;

    private async void ChooseSummonButtons()
    {
        int choice = await Host.AskAsync("Buttons that open the Game Bar widget",
            "Hold them together while a game is running to open SquareDeck's widget in Game Bar (or, without a game, bring SquareDeck forward). Pick a combination your games don't use. " +
            "Windows may keep the Guide button for the Game Bar; if it does, use one of the others.",
            SummonCombos.Select(c => c.Name).ToArray());
        if (choice >= 0) Toggle(() => Host.Settings.SummonCombo = SummonCombos[choice].Id);
    }

    private async void ChooseSummonKey()
    {
        int choice = await Host.AskAsync("Keyboard shortcut for the Game Bar widget",
            "Works anywhere in Windows while the launcher is open, including inside a game. Handy for handhelds whose extra " +
            "buttons can be set to send a key.", MainWindow.SummonKeys.Select(k => k.Name).ToArray());
        if (choice >= 0) Toggle(() => Host.Settings.SummonKey = MainWindow.SummonKeys[choice].Id);
    }

    /// <summary>10.7.0: which animation the stick lights play during an update. Each choice is shown on screen and played on the lights once.</summary>
    private async Task ChooseUpdateLightsAsync()
    {
        var s = Host.Settings;
        var all = LightFx.UpdateEffects;
        int current = Math.Max(0, Array.FindIndex(all, e => e.Id == s.UpdateLightFx));
        await LightEffectPicker.AskAsync(this, "Update light animation", "Played on the thumbstick lights while SquareDeck downloads an update. They turn green when it's done.",
            all.Select(e => ((string?)e.Id, LightFx.UpdatePreviewMode(e.Id), e.Name, e.About)).ToArray(), current,
            AllyControl.FxInputs(s) with { Progress = -1 }, choice =>
            {
                if (choice < 0 || choice >= all.Length) return Task.CompletedTask;
                s.UpdateLightFx = all[choice].Id;
                s.Save();
                LightFx.TryProgress(s, all[choice].Id);
                return Task.CompletedTask;
            });
        Rebuild();
    }

    private async void ChooseSleepAnimation()
    {
        var all = MainWindow.SleepAnimations;
        string now = Host.Settings.SleepAnimation;
        int choice = await Host.AskAsync("Sleep animation",
            "Plays when you choose Sleep or Hibernate in SquareDeck, then the device sleeps. Picking one shows it once. " +
            "The power button itself is Windows' own: on handhelds like the ROG Ally it turns the screen off before any app can draw.",
            all.Select(a => (a.Id == now ? "\u2713  " : "") + a.Name + "  \u00B7  " + a.About).ToArray());
        if (choice < 0) return;
        Toggle(() => Host.Settings.SleepAnimation = all[choice].Id);
        await Host.PreviewSleepAnimationAsync(all[choice].Id);
    }

    private async void ChooseBootAnimation()
    {
        int choice = await Host.AskAsync("Startup animation", "Plays when the launcher opens. A boot video, if one is set, replaces it.",
            MainWindow.BootAnimations.Select(b => b.Name).ToArray());
        if (choice < 0) return;
        Toggle(() => { Host.Settings.BootAnimation = MainWindow.BootAnimations[choice].Id; Host.Settings.BootDeckDefault = true; });
        if (Host.Settings.StartupIntro) Host.PreviewIntro();
    }

    private async void ChooseDisplay()
    {
        var displays = Monitors.List();
        var labels = new List<string> { "Windows decides" };
        labels.AddRange(displays.Select(d => d.Label));
        int choice = await Host.AskAsync("Main display for the launcher",
            "The launcher opens on this display and moves there now. If it isn't connected, Windows' own choice is used.",
            labels.ToArray());
        if (choice < 0) return;
        Host.Settings.MainDisplay = choice == 0 ? "" : displays[choice - 1].Device;
        Host.Settings.Save();
        Host.ApplyMainDisplay();
        Rebuild();
    }

    private async void ToggleWindowsNotifications()
    {
        var s = Host.Settings;
        s.WindowsNotifications = !s.WindowsNotifications;
        s.Save();
        if (s.WindowsNotifications) await WindowsNotifications.RequestAccessAsync();
        if (Host.IsTop(this)) Rebuild();
    }

    /// <summary>The background music picker, shared with the Interface sounds page.</summary>
    public static async Task ChooseBackgroundMusicAsync(MainWindow host, Action done)
    {
        var tracks = BackgroundMusic.List();
        // Yours: added to SquareDeck's Music folder, or downloaded from Chosic. Those can be deleted here.
        var mine = tracks.Where(t => t.File.StartsWith(BackgroundMusic.UserDir, StringComparison.OrdinalIgnoreCase)).ToList();
        var labels = new List<string> { "Off", "Shuffle all" };
        labels.AddRange(tracks.Select(t => (t.Id == host.Settings.MenuMusic ? "\u2713  " : "") + t.Name));
        int download = labels.Count;
        labels.Add("Download more music from Chosic");
        int import = labels.Count; // 10.6.3: a sound file of your own, copied into SquareDeck's music folder
        labels.Add("Import your own\u2026");
        int delete = mine.Count > 0 ? labels.Count : -1;
        if (mine.Count > 0) labels.Add("Delete one of your tracks\u2026");
        int choice = await host.AskAsync("Background music", "Plays only while no game is running.", labels.ToArray());
        if (choice < 0) return;
        if (choice == download) { host.Push(StoreWebScreen.Open(StoreWebScreen.Chosic)); return; }
        if (choice == import)
        {
            var picked = await host.PickFileAsync("Choose a music file", new[] { ".mp3", ".wav", ".wma", ".m4a", ".aac" });
            if (picked == null) return;
            try
            {
                System.IO.Directory.CreateDirectory(BackgroundMusic.UserDir);
                string name = System.IO.Path.GetFileName(picked);
                string dest = System.IO.Path.Combine(BackgroundMusic.UserDir, name);
                // Already in SquareDeck's music folder (picked from there): used as it is. Another file with that name: kept, this one gets a number.
                if (!string.Equals(System.IO.Path.GetFullPath(picked), System.IO.Path.GetFullPath(dest), StringComparison.OrdinalIgnoreCase))
                {
                    dest = StoreDownloads.FreeName(BackgroundMusic.UserDir, name);
                    await Task.Run(() => System.IO.File.Copy(picked, dest));
                }
                string title = System.IO.Path.GetFileNameWithoutExtension(dest);
                host.Settings.MenuMusic = BackgroundMusic.List().FirstOrDefault(t => string.Equals(t.File, dest, StringComparison.OrdinalIgnoreCase))?.Id ?? "track:" + title;
                host.Settings.Save();
                host.RestartMenuMusic();
                host.ShowToast("BACKGROUND MUSIC", "Imported and playing", title, "", "info", remember: false);
                done();
            }
            catch (Exception ex)
            {
                await host.AskAsync("Couldn't import that file", ex.Message, "OK");
            }
            return;
        }
        if (choice == delete)
        {
            int which = await host.AskAsync("Delete which track?", "Only music you added or downloaded is listed.", mine.Select(t => t.Name).ToArray());
            if (which < 0) return;
            var gone = mine[which];
            if (await host.AskAsync("Delete \u201C" + gone.Name + "\u201D?", "It's deleted from SquareDeck's music folder.", "Delete", "Cancel") != 0) return;
            if (host.Settings.MenuMusic == gone.Id) { host.Settings.MenuMusic = ""; host.Settings.Save(); }
            host.RestartMenuMusic(); // lets go of the file if it was playing
            await Task.Delay(300);
            try { System.IO.File.Delete(gone.File); } catch (Exception) { }
            done();
            await ChooseBackgroundMusicAsync(host, done);
            return;
        }
        host.Settings.MenuMusic = choice == 0 ? "" : choice == 1 ? "shuffle" : tracks[choice - 2].Id;
        host.Settings.Save();
        host.RestartMenuMusic();
        done();
    }

    private async void ToggleNightLight()
    {
        var on = NightLight.IsOn;
        if (on == null || !NightLight.Set(!on.Value))
        {
            if (await Host.AskAsync("Night light", "Windows doesn't let the launcher switch Night light on this PC. Its settings page can.",
                    "Open Night light settings", "Cancel") == 0)
                ProcessUtil.Open("ms-settings:nightlight");
            return;
        }
        await Task.Delay(400); // Windows picks the change up a moment later
        Rebuild();
    }

    private async Task EditSpotifyIdAsync()
    {
        var id = await Host.PromptAsync("Spotify Client ID",
            "From your app's page at developer.spotify.com (Dashboard > your app > Settings). Its redirect URI must be " +
            SpotifyClient.RedirectUri + ".", Host.Settings.SpotifyClientId, "Save");
        if (id == null) return;
        if (id.Trim() != Host.Settings.SpotifyClientId) Host.Settings.SpotifyToken = ""; // a sign-in belongs to one app
        Host.Settings.SpotifyClientId = id.Trim();
        Host.Settings.Save();
        Rebuild();
    }

    private async Task SpotifySignInAsync(SpotifyClient spotify)
    {
        if (spotify.IsSignedIn)
        {
            if (await Host.AskAsync("Sign out of Spotify?", null, "Cancel", "Sign out") == 1) spotify.SignOut();
            Rebuild();
            return;
        }
        try
        {
            await Host.RunCancellableBusyAsync("Finish signing in to Spotify in your browser\u2026", token => spotify.SignInAsync(token));
        }
        catch (Exception ex)
        {
            await Host.AskAsync("Couldn't sign in to Spotify", ex.Message, "OK");
        }
        Rebuild();
    }

    /// <summary>A page of pictures of each choice; choosing one stores it and applies the look straight away.</summary>
    /// <summary>An animation choice with a live preview of each option (see <see cref="AnimationPreviews"/>).</summary>
    private void AnimationPicker(string kind, string title, string note, (string Id, string Name)[] options, Func<string> current, Action<string> store)
    {
        var choices = options.Select(o => (o.Id, o.Name, o.Name)).ToArray();
        Host.Push(new PreviewPickerScreen(title, note, choices, current, id => AnimationPreviews.Draw(kind, id), id =>
        {
            store(id);
            Host.Settings.Save();
            Host.ApplySettings();
        }, (id, drawing, on) => AnimationPreviews.Play(kind, id, drawing, on)));
    }

    /// <summary>
    /// 9.1.1: Game art size > Custom: a slider from 60% to 150% of the standard size with a picture of the home row at
    /// that size; Home behind it follows as the slider moves (a moment after it stops).
    /// </summary>
    private void ChooseCustomArtSize()
    {
        var s = Host.Settings;
        string shape = s.TileArt == "style" ? "square" : s.TileArt;
        var later = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(300) };
        later.Tick += (_, _) =>
        {
            later.Stop();
            Host.ApplyLook();
            Host.ApplySettings();
        };
        var dialog = new SliderDialog("Custom game art size", "Bigger art shows fewer games at a time; smaller shows more. Home changes as you move it.",
            "Size", "\uE740", Math.Clamp(s.TileSizeCustom, 60, 150), changed: v =>
            {
                s.TileSizeCustom = v;
                s.TileSize = "custom";
                later.Stop();
                later.Start();
            }, min: 60, max: 150, format: v => v + "%", step: 5,
            preview: v =>
            {
                var art = PreviewPickerScreen.Art(shape, "custom", v);
                art.HorizontalAlignment = HorizontalAlignment.Left;
                return new Viewbox { Stretch = Stretch.None, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Center, Child = art,
                                     Margin = new Thickness(8, 0, 0, 0) };
            });
        if (Switch2Pages.Applies(this)) dialog.UseSwitch2Look();
        Host.Push(dialog);
        _ = dialog.Result.ContinueWith(_ =>
        {
            later.Stop();
            s.Save();
            Host.ApplyLook();
            Host.ApplySettings();
            Rebuild();
        }, TaskScheduler.FromCurrentSynchronizationContext());
    }

    private void Preview(string title, string note, (string Id, string Name, string About)[] options, Func<string> current,
        Func<string, FrameworkElement> draw, Action<string> store)
    {
        Host.Push(new PreviewPickerScreen(title, note, options, current, draw, id =>
        {
            store(id);
            Host.Settings.Save();
            Host.ApplyLook();
            Host.ApplySettings();
        }));
    }

    /// <summary>The fonts to choose from: Windows' own, and those of SquareDeck's whose file is in its Fonts folder (one that's missing isn't offered).</summary>
    private static System.Windows.Controls.Image? DeveloperPicture()
    {
        try
        {
            string path = System.IO.Path.Combine(AppContext.BaseDirectory, "Assets", "Developer.png");
            if (!System.IO.File.Exists(path)) return null;
            var picture = new System.Windows.Media.Imaging.BitmapImage();
            picture.BeginInit();
            picture.CacheOption = System.Windows.Media.Imaging.BitmapCacheOption.OnLoad;
            picture.DecodePixelWidth = 96;
            picture.UriSource = new Uri(path);
            picture.EndInit();
            picture.Freeze();
            return new System.Windows.Controls.Image { Source = picture };
        }
        catch (Exception) { return null; }
    }

    public static readonly (string Id, string Name, string About)[] UiFonts = EveryUiFont()
        .Where(f => !f.Id.StartsWith("file:", StringComparison.Ordinal) || System.IO.File.Exists(System.IO.Path.Combine(AppFonts.Folder, f.Id[5..].Split('#')[0])))
        .ToArray();

    private static (string Id, string Name, string About)[] EveryUiFont() => new (string Id, string Name, string About)[]
    {
        ("style", "Match the style", "Each UI style comes with a font picked to go with it"),
        ("Segoe UI", "Segoe UI", "Windows' clean everyday font"),
        ("Segoe UI Variable Display", "Segoe UI Variable", "Windows 11's rounder, modern take"),
        ("Bahnschrift", "Bahnschrift", "Condensed and technical, like signage"),
        ("Trebuchet MS", "Trebuchet", "Friendly and a little playful"),
        ("Franklin Gothic Medium", "Franklin Gothic", "Bold, newsy headlines"),
        ("Georgia", "Georgia", "A readable serif with character"),
        ("Palatino Linotype", "Palatino", "Elegant, classic book type"),
        ("Cascadia Mono, Consolas", "Cascadia Mono", "Monospaced, like a terminal"),
        ("Ink Free", "Ink Free", "Handwritten marker"),
        ("Comic Sans MS", "Comic Sans", "Casual and cartoony"),
        // Fonts that come with SquareDeck (its Fonts folder)
        ("file:Modesans-FreeDemo.otf#Modesans#Modesans Free Demo", "Modesans", "Clean geometric sans (this demo has no numbers)"),
        ("file:Vislar-Thin.otf#Vislar#Vislar Thin", "Vislar", "Thin, airy and futuristic"),
        ("file:Synth2-Thin.ttf#Synth#Synth Thin", "Synth", "Thin retro-future lines, very 80s"),
        ("file:ESSENTIALO.ttf#ESSENTIALO", "Essentialo", "Scratchy, hand-drawn and a little eerie"),
        ("file:Glafort-Regular.ttf#Glafort Demo#Glafort", "Glafort", "Light, stylish display type (this demo has no numbers)"),
        ("file:Against_Perfection_Serif_Personal_Use.ttf#Against Perfection Personal Use#Against Perfection Personal Use Serif", "Against Perfection", "Rough, imperfect serif with charm"),
        ("file:Amazing_Midnight_Personal_Use.ttf#Amazing Midnight Personal Use", "Amazing Midnight", "Tall, condensed poster lettering"),
        ("file:SoulSeashell-Regular.ttf#Soul Seashell", "Soul Seashell", "Soft, flowing beach-day script"),
        ("file:Dreamink_Cream_Ginger.ttf#Dreamink Cream Ginger", "Dreamink", "Sweet, rounded hand lettering"),
        ("file:Jotbrisk_Demo.otf#Jotbrisk Demo", "Jotbrisk", "Quick, brisk handwriting (this demo has no numbers)"),
        ("file:Always_be_honest.otf#Always be honest", "Always Be Honest", "Neat, friendly handwriting"),
        ("file:ChildnotesHandwriting-Demo.otf#Childnotes Handwriting#Childnotes Handwriting Demo", "Childnotes", "Notes from a school notebook (demo: numbers show as DEMO)"),
        ("file:Aboli-DemoVersion-Regular.ttf#Aboli - Demo Version", "Aboli", "Chunky, playful and bouncy (demo: numbers show as DEMO)"),
        ("file:Happy_Chicken.ttf#Happy Chicken", "Happy Chicken", "Goofy, cartoony and fun"),
        ("file:HomeVideo-Regular.ttf#Home Video", "Home Video", "A VHS camcorder date stamp"),
        ("file:pixel-it-5x4.ttf#Pixel It! 5x4", "Pixel It", "Tiny blocky pixels, like an old handheld"),
        ("file:Cyber_Gaming.ttf#Cyber Gaming", "Cyber Gaming", "Wide, techy gamer lettering"),
        // 10.1.0: ASUS's own ROG lettering, added by hand. The font's notice says it may not be released without ASUS's
        // permission, so the file stays out of the public repo and the releases (the entry is skipped where it's missing).
        ("file:ROG_Fonts_v1.5_Regular.otf#ROG Fonts v1.5", "ROG", "The angular lettering of ASUS Republic of Gamers"),
        ("file:ForbiddenLove.otf#Forbidden Love", "Forbidden Love", "Thin, tall and elegant"),
        ("file:Sixrow-Thin.ttf#Sixrow#Sixrow Thin", "Sixrow", "Thin, square capitals like a dot-matrix display"),
        ("file:Tindamare.ttf#Tindamare", "Tindamare", "A clean, round geometric sans"),
        ("file:BarlowCondensed-SemiBold.ttf#Barlow Condensed SemiBold#Barlow Condensed", "Barlow Condensed", "Tall, condensed and sporty"),
        ("file:AfacadFlux-Regular.ttf#Afacad Flux", "Afacad Flux", "Friendly, rounded and easy to read"),
        ("file:Windows2000XP.otf#windows 2000 and xp", "Windows 2000", "The crisp system type of old Windows"),
        ("file:WindowsXPLike.otf#WindowsXPlike A", "Windows XP", "Friendly early-2000s desktop type"),
        ("file:OpenDyslexic-Regular.otf#OpenDyslexic", "OpenDyslexic", "Weighted letters that some people with dyslexia find easier to read"),
        ("file:Ubuntu-Regular.ttf#Ubuntu", "Ubuntu", "Ubuntu Linux's friendly, rounded sans-serif"),
        ("file:Marcellus-Regular.ttf#Marcellus", "Marcellus", "Classic carved Roman letters with a gentle flare"),
        ("file:Philosopher-Regular.ttf#Philosopher", "Philosopher", "Flowing Art Nouveau letters"),
        ("file:Play-Regular.ttf#Play", "Play", "Rounded and techy"),
        ("file:CrimsonText-Regular.ttf#Crimson Text", "Crimson Text", "A bookish old-style serif"),
        ("file:VarelaRound-Regular.ttf#Varela Round", "Varela Round", "Soft and round"),
        ("file:Spectral-Regular.ttf#Spectral", "Spectral", "An elegant, quiet serif"),
        ("file:SairaCondensed-Regular.ttf#Saira Condensed", "Saira Condensed", "Tall, narrow and strong"),
        ("file:DidactGothic-Regular.ttf#Didact Gothic", "Didact Gothic", "Clean and open, easy to read"),
        ("file:IMFeENrm28P.ttf#IM FELL English", "IM FELL English", "Old printed letters from the 1600s"),
        ("file:Sniglet-Regular.ttf#Sniglet", "Sniglet", "Chunky and playful"),
        ("file:PoiretOne-Regular.ttf#Poiret One", "Poiret One", "Thin Art Deco lines"),
        ("file:Cinzel-Regular.ttf#Cinzel", "Cinzel", "Stately capitals carved like an old inscription"),
        ("file:Comfortaa-Regular.ttf#Comfortaa", "Comfortaa", "Round and soft, built from circles"),
        ("file:ShareTechMono-Regular.ttf#Share Tech Mono", "Share Tech Mono", "A technical monospace for drawings and readouts"),
        ("file:JosefinSans-Regular.ttf#Josefin Sans", "Josefin Sans", "Geometric and elegant, from the 1920s"),
        ("file:TenorSans-Regular.ttf#Tenor Sans", "Tenor Sans", "Calm, open and classical"),
        ("file:ElMessiri-Regular.ttf#El Messiri", "El Messiri", "Gently curved, with an Arabic calligraphic air"),
        ("file:ChakraPetch-Regular.ttf#Chakra Petch", "Chakra Petch", "Squared-off and techy"),
        ("file:Almendra-Regular.ttf#Almendra", "Almendra", "A calligraphic book hand with a medieval feel"),
        ("file:Merienda-Regular.ttf#Merienda", "Merienda", "Warm, flowing casual script"),
        ("file:Bangers-Regular.ttf#Bangers", "Bangers", "Loud comic-book capitals"),
        ("file:VT323-Regular.ttf#VT323", "VT323", "An old computer terminal's pixel type"),
        ("file:Jersey10-Regular.ttf#Jersey 10", "Jersey 10", "Tall, condensed pixel type like a team jersey"),
        ("file:PixelOperator16-Regular.ttf#Pixel Operator", "Pixel Operator", "A tidy, readable pixel font"),
        ("file:orange_juice_2.0.ttf#orange juice", "Orange Juice", "Bold, bubbly hand lettering"),
        ("file:Aurely_Roliste_Demo.ttf#Aurely Roliste Demo", "Aurely Roliste", "Bold brush script (this demo has no numbers)"),
        ("file:Marching_Brush.otf#Marching Brush", "Marching Brush", "Rough brushed capitals (this demo's numbers are scribbles)"),
        ("file:Foliager_Warmth.otf#Foliager Warmth", "Foliager Warmth", "Curly, warm handwriting (demo: numbers show a logo)"),
        ("file:Frostpop.otf#Frostpop", "Frostpop", "Tall, narrow and playful (demo: numbers show a logo)"),
        ("file:Jhendela.otf#Jhendela", "Jhendela", "Bold, flowing marker script (demo: numbers show a logo)"),
        ("file:Prixma-Regular.otf#Prixma", "Prixma", "Light and modern (numbers are pictures in this version)"),
    };

    /// <summary>A list of choices for a setting; the chosen id is stored and applied straight away.</summary>
    /// <summary>Performance overlay > Readings: tick readings on and off until Done.</summary>
    private async Task PickReadingsAsync()
    {
        var s = Host.Settings;
        var chosen = (s.OsdItems ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries).ToHashSet();
        if (chosen.Count == 0) chosen = new() { "fps", "cpu", "gpu", "battery" };
        while (true)
        {
            var labels = PerfOverlay.Readings.Select(x => (chosen.Contains(x.Id) ? "\u2714  " : "      ") + x.Name).Append("Done").ToArray();
            int choice = await Host.AskAsync("Overlay readings", "Choose a reading to show or hide it.", labels);
            if (choice < 0 || choice >= PerfOverlay.Readings.Length) break;
            string id = PerfOverlay.Readings[choice].Id;
            if (!chosen.Remove(id)) chosen.Add(id);
            s.OsdItems = string.Join(",", PerfOverlay.Readings.Select(x => x.Id).Where(chosen.Contains));
            s.Save();
            Host.ApplySettings(); // the overlay changes while you choose
        }
        Rebuild();
    }

    private async void Pick(string title, (string Id, string Name, string About)[] options, Action<string> store)
    {
        // Just the names: a line of description for each made long lists too tall to use.
        int choice = await Host.AskAsync(title, null, options.Select(o => o.Name).ToArray());
        if (choice < 0) return;
        Toggle(() => store(options[choice].Id));
    }

    private void Toggle(Action change)
    {
        change();
        Host.Settings.Save();
        Host.ApplySettings();
        Rebuild();
    }

    private async void ToggleDesktop()
    {
        try
        {
            if (Startup.ReplacesDesktop)
            {
                Startup.ReplacesDesktop = false;
                Rebuild();
                await Host.AskAsync("Windows desktop restored",
                    "The normal desktop will load again the next time you sign in.", "OK");
                return;
            }

            int choice = await Host.AskAsync("Replace the Windows desktop?",
                "After you next sign in, Windows opens this launcher instead of the desktop: no taskbar or Start menu " +
                "until you choose Power \u2192 Exit SquareDeck. Programs that normally start with Windows will not start " +
                "until then. If the launcher ever fails to open, press Ctrl+Shift+Esc, choose Run new task and type " +
                "explorer.exe. Only your user account is affected.",
                "Replace the desktop", "Cancel");
            if (choice != 0) return;
            Startup.ReplacesDesktop = true;
        }
        catch (Exception ex)
        {
            await Host.AskAsync("Couldn't change the setting", ex.Message, "OK");
        }
        Rebuild();
    }

    private static string ThemeLabel(string? mode) => mode switch
    {
        "dark" => "Dark",
        "oled" => "OLED (black)",
        "light" => "Light",
        _ => "Follow system (" + (Theme.SystemIsDark() ? "dark" : "light") + ")"
    };

    private static string AccentLabel(string hex)
    {
        if (hex == "system") return "Follow Windows";
        if (!Theme.TryParseColor(hex, out _)) return "Default";
        var known = Theme.AccentChoices.FirstOrDefault(c => string.Equals(c.Hex, hex, StringComparison.OrdinalIgnoreCase));
        return known.Name ?? "Custom (" + hex.ToUpperInvariant() + ")";
    }


    private static string Mask(string key) => key.Length <= 4 ? "****" : "•••• " + key[^4..];

    private async void Rescan()
    {
        await Host.ReloadAsync(waitForArt: false);
        await Host.AskAsync("Library rescanned", $"Found {Host.GameCount} installed Steam games.", "OK");
    }

    private async void Redownload()
    {
        int choice = await Host.AskAsync("Re-download cover art?",
            "All downloaded covers are fetched again from SteamGridDB. Covers you picked yourself are kept.",
            "Re-download", "Cancel");
        if (choice != 0) return;
        _ = Host.RedownloadArtAsync();
        await Host.AskAsync("Downloading covers", "New covers will appear on the home screen as they arrive.", "OK");
    }

    private async void EditApiKey()
    {
        var key = await Host.PromptAsync("SteamGridDB API key",
            "Find your key at steamgriddb.com under Preferences → API.", Host.Settings.SteamGridDbApiKey);
        if (string.IsNullOrWhiteSpace(key) || key.Trim() == Host.Settings.SteamGridDbApiKey) return;
        Host.Settings.SteamGridDbApiKey = key.Trim();
        Host.Settings.Save();
        Rebuild();
        _ = Host.ReloadAsync();
    }

    /// <summary>
    /// Settings > Privacy: what SquareDeck does with your data, in plain words. Nothing is collected or tracked; what
    /// it keeps stays on this device; and the features that go online are listed with who they talk to.
    /// </summary>
    private void BuildPrivacy()
    {
        AddHeader("Your data stays with you");
        AddNote("SquareDeck doesn't collect any data about you and doesn't track anything you do. There are no analytics, no usage statistics, " +
                "no advertising and no SquareDeck account. Nothing is sent to SquareDeck's developer.");
        AddNote("Everything SquareDeck keeps (your settings, favorites, collections, play time, session records, notes and the keys you enter) " +
                "is saved on this device only, in its own data folder. Removing SquareDeck's data removes all of it.");
        AddRow("Open SquareDeck's data folder", null, "\uE838", click: () => Host.Push(new ExplorerScreen(Settings.DataDir)), subtitle: Settings.DataDir);

        AddHeader("When SquareDeck goes online");
        AddNote("Some features need the internet. They ask the service for what they show, and that service sees the request like any website would " +
                "(your internet address, and what was asked for). SquareDeck adds nothing that identifies you.");
        AddNote("Updates: GitHub, to see whether there's a new version.");
        AddNote("Game information and artwork: the Steam store, SteamGridDB, HowLongToBeat and Wikipedia, asked by the game's name or number.");
        AddNote("News, free games and prices: the sites' own public feeds.");
        AddNote("The network speed test: public test servers (Cloudflare first), with test data only.");
        AddNote("Game Genie: your question and the game's name go to Google Gemini, with the key you entered. Only when you use it.");
        AddNote("Accounts you sign in to (Steam, Epic, Xbox, Spotify, Discord, RetroAchievements, ScreenScraper): SquareDeck talks to that service directly, " +
                "and your sign-in is kept on this device.");
        AddNote("Web pages inside SquareDeck (the browser, streaming services, DeckTube, stores, MoeWalls and 4K Wallpapers): those sites work as they do " +
                "in any browser, with their own cookies and their own privacy policies.");

        AddHeader("Only when you choose to");
        AddNote("A bug report is sent only if you send it yourself (Updates and data > One-tap bug report): it opens a GitHub issue with the crash log, " +
                "the version, the style and the device, and no personal details. You see it before it's posted.");
        AddNote("A backup file holds your settings and the keys you entered. It goes only where you save it, so keep it private.");
    }
}
