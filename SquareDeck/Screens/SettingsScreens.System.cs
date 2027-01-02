using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Microsoft.Win32;
using SquareDeck.Services;
using Windows.Devices.Radios;

namespace SquareDeck.Screens;

// The Settings page, continued: Gaming, Library and stores, Connections, System and tools, Experimental (split out of SettingsScreens.cs in 9.2.7; same class).
public sealed partial class SettingsScreen
{
    private void BuildGames(Settings s)
    {
        AddHeader("Launching games");
        AddRow("Countdown before a game starts", s.LaunchCountdown ? s.LaunchCountdownSeconds + " seconds" : "Off", "\uE916", click: () =>
        {
            // Off -> 3 -> 5 -> 10 -> off
            Toggle(() =>
            {
                if (!s.LaunchCountdown) { s.LaunchCountdown = true; s.LaunchCountdownSeconds = 3; }
                else if (s.LaunchCountdownSeconds < 5) s.LaunchCountdownSeconds = 5;
                else if (s.LaunchCountdownSeconds < 10) s.LaunchCountdownSeconds = 10;
                else s.LaunchCountdown = false;
            });
        }, subtitle: "A moment to change your mind, with Start now and Cancel");
        if (s.LaunchCountdown)
        {
            AddRow("Countdown look", s.LaunchCountdownLook == "card" ? "Card" : "Switch 2 full screen", "\uE768",
                click: () => Toggle(() => s.LaunchCountdownLook = s.LaunchCountdownLook == "card" ? "s2" : "card"),
                subtitle: "Full screen: the cover large, the Switch 2 rim draining around it and the seconds rising. Card: a small pop-up");
            AddRow("Try the countdown", glyph: "\uE768", click: () =>
            {
                var game = (Host.GameList.SelectedItem as Game)?.Actual;
                if (s.LaunchCountdownLook == "card") { if (game != null) Host.Push(new CountdownScreen(game, s.LaunchCountdownSeconds)); else Host.Push(new Switch2CountdownScreen(null, s.LaunchCountdownSeconds, preview: true)); }
                else Host.Push(new Switch2CountdownScreen(game, s.LaunchCountdownSeconds, preview: true));
            }, subtitle: "Plays it with the highlighted game on Home; nothing starts");
        }
        AddRow("Ask about updates before playing", OnOff(s.AskAboutUpdates), "\uE896", click: () => Toggle(() => s.AskAboutUpdates = !s.AskAboutUpdates),
            subtitle: "When a Steam game has an update waiting: update it first, or play anyway");
        AddRow("Recompiling animation for Recomp Zone games", OnOff(s.RecompLaunchAnimation), "\uE943", click: () => Toggle(() => s.RecompLaunchAnimation = !s.RecompLaunchAnimation),
            subtitle: "The console's machine code streams in and native PC code streams out as the cover is rebuilt");
        AddRow("Splash screen while a game starts", OnOff(s.LaunchSplash), "\uE7F4", click: () => Toggle(() => s.LaunchSplash = !s.LaunchSplash),
            subtitle: "The game's cover fills the screen until the game is running");
        if (s.LaunchSplash)
        {
            string launchName = s.LaunchAnimation == "random" ? "Surprise me" : LaunchSplashScreen.Styles.FirstOrDefault(x => x.Id == s.LaunchAnimation).Name ?? "Classic";
            AddRow("Splash animation", launchName, "\uE768", click: ChooseLaunchAnimation,
                subtitle: LaunchSplashScreen.Styles.Length + " to choose from, from Classic to Sunrise. A game's own profile can pick its own");
        }
        AddRow("Come back to the front when a game closes", OnOff(s.FocusAfterGame), "\uE8A7", click: () => Toggle(() => s.FocusAfterGame = !s.FocusAfterGame),
            subtitle: "SquareDeck returns with the controller on Home, also when the game's store launcher pops up instead");
        AddRow("Stuck game detector", OnOff(s.StuckGameDetector), "\uE9F9", click: () => Toggle(() => s.StuckGameDetector = !s.StuckGameDetector),
            subtitle: "Offers to close a game that's still running but has had no window for two minutes");
        AddFeature("switchboot");
        if (Labs.On("switchboot")) AddFeature("switchbootplus", "Logo and loading line on the Switch boot");
        AddFeature("zoneexit");
        AddFeature("storeintro");
        AddFeature("rasurprise", "Surprise me in Retro Lounge");
        AddRow("Start Steam games directly", OnOff(s.SteamDirectLaunch), "\uE756", click: () => Toggle(() => s.SteamDirectLaunch = !s.SteamDirectLaunch),
            subtitle: "From the game's own program instead of a Steam link, so Steam's launch pop-up stays away");
        AddNote("With this on, SquareDeck starts the game's .exe itself and tells it which Steam game it is. Steam must already be " +
                "running; if it isn't, or the program can't be found, the game starts through Steam as usual. SquareDeck remembers each " +
                "game's program the first time you play it, and you can pick it yourself in the game's options (Program to start " +
                "directly). Launch options set in Steam aren't used, the Steam overlay may not appear, and a few games (with their own " +
                "launcher or copy protection) still restart themselves through Steam.");

        AddHeader("While playing");
        AddRow("Battery estimate for each game", OnOff(s.BatteryEstimate), "\uEBA7", click: () =>
            Toggle(() => s.BatteryEstimate = !s.BatteryEstimate),
            subtitle: "A game's page shows about how long the battery lasts in it, learned from your time playing it unplugged");
        AddRow("Pause the game while you're in SquareDeck", OnOff(s.SuspendGames), "\uE769", click: () =>
            Toggle(() => { s.SuspendGames = !s.SuspendGames; if (!s.SuspendGames) Host.ResumeGame(); }),
            subtitle: "Freezes the game a few seconds after you open SquareDeck over it, so it stops using power. It carries on when you go back");
        if (s.SuspendGames) AddNote("Online games and games with anti-cheat can disconnect or refuse to be paused. Those just keep running.");
        // 9.4.3: Quick Resume, out of Experimental (10.0.1: on by default, can be turned off).
        AddFeature(QuickResume.Lab, "Allow suspend and resume (Quick Resume)");
        AddRow("Free graphics memory for the game", OnOff(s.FreeGpuDuringGames), "\uE7F4", click: () =>
            Toggle(() => s.FreeGpuDuringGames = !s.FreeGpuDuringGames));
        AddRow("Use as little memory as possible while playing", OnOff(s.LeanWhilePlaying), "\uE964", click: () =>
            Toggle(() => s.LeanWhilePlaying = !s.LeanWhilePlaying),
            subtitle: "Behind a game, SquareDeck lets go of covers and pictures, stops an idle Spotify player and lets Windows reclaim its memory first");
        if (s.LeanWhilePlaying)
            AddRow("Close open pages while playing", OnOff(s.ClosePagesWhilePlaying), "\uE8BB", click: () =>
                Toggle(() => s.ClosePagesWhilePlaying = !s.ClosePagesWhilePlaying),
                subtitle: "Frees the most memory. After the game you come back to Home instead of the page you left");
        AddRow("Free memory when SquareDeck is out of sight", OnOff(s.LeanInBackground), "\uE964", click: () =>
            Toggle(() => s.LeanInBackground = !s.LeanInBackground),
            subtitle: "After a minute behind another app or minimized, SquareDeck lets go of covers, the moving background and the " +
                      "menu music. They come back when you return; music you're listening to keeps playing");
        AddNote("While a game runs, the launcher stops using the graphics card and lets go of its pictures, so the game gets the " +
                "video memory. Recommended; turn off only if switching back to the launcher feels slow.");
        AddRow("Do not disturb (hide Windows notifications)", OnOff(s.DoNotDisturb), "\uE708", click: () =>
            Toggle(() => s.DoNotDisturb = !s.DoNotDisturb));
        AddRow("Return to the launcher when a game closes", OnOff(s.ReturnToLauncher), "\uE72B", click: () =>
            Toggle(() => s.ReturnToLauncher = !s.ReturnToLauncher));
        AddRow("Session summary when a game closes", OnOff(s.SessionSummary), "\uE823", click: () =>
            Toggle(() => s.SessionSummary = !s.SessionSummary));
        AddFeaturePage("fpscap", "Frame rate cap per game", "Cap a game at 30, 40, 45 or 60 FPS in its game profile, applied when it starts");
        AddFeature("sessiontimer");
        AddFeature("docked");
        AddNote("Each game's profile also has launch options (command-line options, environment variables, run as administrator) " +
                "and scripts to run before it starts and after it closes.");

        AddHeader("Cloud gaming");
        AddNote("Turned-on services appear on the Stores page. They open full screen, and the controller goes straight to the game. " +
                "To leave, hold the leave buttons, press the leave shortcut (both below), or use the small button in a corner.");
        foreach (var service in CloudService.All)
        {
            var cs = service;
            bool on = s.CloudServices.Contains(cs.Id);
            AddRow(cs.Name, OnOff(on), "\uE753", click: () => Toggle(() =>
            {
                if (s.CloudServices.Contains(cs.Id)) s.CloudServices.Remove(cs.Id); else s.CloudServices.Add(cs.Id);
            }), subtitle: cs.About);
        }
        AddRow("Picture filters", CloudFilterScreen.Summary(), "\uE7F4", click: () => Host.Push(new CloudFilterScreen()),
            subtitle: "CRT television, VHS tape, black and white, old film or late-night cable over a service's games");
        AddRow("Leave with these buttons", CloudGameScreen.LeaveButtonsName(s.CloudLeaveButtons), "\uE7FC",
            click: () => Pick("Buttons that leave a cloud game", CloudGameScreen.LeaveButtons, id => s.CloudLeaveButtons = id),
            subtitle: "Hold them together to close the stream and go back to SquareDeck. Pick ones your games don't need");
        AddRow("How long to hold them", CloudGameScreen.LeaveHolds.FirstOrDefault(h => double.Parse(h.Id, System.Globalization.CultureInfo.InvariantCulture) == s.CloudLeaveHold).Name ?? $"{s.CloudLeaveHold:0.#} seconds", "\uE916",
            click: () => Pick("How long to hold the leave buttons", CloudGameScreen.LeaveHolds, id => s.CloudLeaveHold = double.Parse(id, System.Globalization.CultureInfo.InvariantCulture)),
            subtitle: "Longer means you won't leave by accident; the corner button fills up while you hold");
        AddRow("Leave with this shortcut", CloudGameScreen.LeaveKeyName(s.CloudLeaveKey), "\uE765",
            click: () => Pick("Keyboard shortcut that leaves a cloud game", CloudGameScreen.LeaveKeys, id => s.CloudLeaveKey = id),
            subtitle: "For a keyboard, or handheld buttons set to send keys");
        AddRow("Exit button corner", s.CloudCorner switch { "top-left" => "Top left", "bottom-left" => "Bottom left", "bottom-right" => "Bottom right", _ => "Top right" }, "\uE8A0",
            click: () => Toggle(() => s.CloudCorner = s.CloudCorner switch { "top-right" => "bottom-right", "bottom-right" => "bottom-left", "bottom-left" => "top-left", _ => "top-right" }),
            subtitle: "Where the nearly invisible exit button waits during a cloud game");
        AddRow("Launch animation", CloudIntro.Styles.FirstOrDefault(c => c.Id == s.CloudIntro).Name ?? "Surprise me", "\uE753",
            click: () => Pick("Cloud launch animation", CloudIntro.Styles, id => s.CloudIntro = id),
            subtitle: "Plays while a cloud gaming service opens");
        // 9.2.6: the library itself, then wishlist alerts, then what game pages show (they were one long group).
        AddHeader("Your library");
        string libraryLayout = UiLayouts.LibraryOverride ?? s.LibraryLayout;
        AddRow("Library layout", LibraryScreen.Layouts.First(l => l.Id == libraryLayout || (l.Id == "sidebar" && LibraryScreen.Layouts.All(x => x.Id != libraryLayout))).Name, "\uE8A9",
            click: ChooseLibraryLayout, subtitle: UiLayouts.LibraryOverride != null
                ? $"Goes with the {UiLayouts.CurrentLayout.Name} Home UI layout. Picking one here keeps yours instead"
                : "How the Game library page is laid out: eleven to choose from");
        AddRow("Library view", s.LibraryView switch { "grid" => "Grid", "header" => "Rectangle", _ => "Square" }, "\uE8B9",
            click: () => { s.LibraryView = s.LibraryView switch { "square" => "grid", "grid" => "header", _ => "square" }; s.Save(); Rebuild(); },
            subtitle: "Square covers, tall grid art or wide store headers");
        AddRow("Rescan Steam library", glyph: "\uE72C", click: Rescan);
        AddRow("Re-download cover art", glyph: "\uE896", click: Redownload);
        int hidden = Host.HiddenCount;
        if (hidden > 0)
            AddRow("Hidden games", hidden.ToString(), "\uE7A7", click: async () =>
            {
                // Each by name, so one can come back without the rest (it was all or nothing).
                var games = Host.HiddenGames();
                var names = new List<string> { "Bring them all back" };
                names.AddRange(games.Select(g => g.Name));
                int pick = await Host.AskAsync("Hidden games", "Games you removed from Home and the library. They're still installed. Choose one to bring it back.", names.ToArray());
                if (pick == 0) Host.RestoreHidden();
                else if (pick > 0 && pick <= games.Count) Host.Unhide(games[pick - 1]);
                else return;
                if (Host.IsTop(this)) Rebuild();
            }, subtitle: "Hide a game from its Options (Remove from library); bring it back here");
        AddRow("Show games from other stores", OnOff(s.OtherStores), "\uE7BF", click: () =>
        {
            Toggle(() => s.OtherStores = !s.OtherStores);
            _ = Host.ReloadAsync(waitForArt: false);
        });
        if (s.OtherStores)
        {
            // Each store on its own, so one can be left out without losing the others.
            foreach (var (id, name) in ExternalStores.Stores)
            {
                string store = id;
                AddRow(name, OnOff(!s.DisabledStores.Contains(id)), "\uE719", click: () =>
                {
                    Toggle(() =>
                    {
                        if (!s.DisabledStores.Remove(store)) s.DisabledStores.Add(store);
                    });
                    _ = Host.ReloadAsync(waitForArt: false);
                });
            }
        }

        AddHeader("Wishlist and releases");
        AddRow("Wishlist sale alerts", s.SaleAlerts ? (s.SaleAlertMin <= 1 ? "Any discount" : $"{s.SaleAlertMin}% off or more") : "Off", "\uE8EC",
            click: () => Toggle(() =>
            {
                // Off → any → 25% → 50% → 75% → off
                if (!s.SaleAlerts) { s.SaleAlerts = true; s.SaleAlertMin = 1; }
                else if (s.SaleAlertMin < 25) s.SaleAlertMin = 25;
                else if (s.SaleAlertMin < 50) s.SaleAlertMin = 50;
                else if (s.SaleAlertMin < 75) s.SaleAlertMin = 75;
                else s.SaleAlerts = false;
            }),
            subtitle: "A notification when a game on your Steam wishlist (or one you watch) goes on sale");
        AddRow("Release-day alerts", OnOff(s.ReleaseAlerts), "\uE787", click: () => Toggle(() => s.ReleaseAlerts = !s.ReleaseAlerts),
            subtitle: "A notification the day a wishlist game comes out");
        AddRow("Open the wishlist and release calendar", glyph: "\uE8A7", click: () => Host.Push(new WishlistScreen()));

        AddHeader("Game pages");
        AddRow("How long to beat on game pages", OnOff(s.ShowHowLongToBeat), "\uE916",
            click: () => Toggle(() => s.ShowHowLongToBeat = !s.ShowHowLongToBeat),
            subtitle: "Main story, main + extras and completionist times from HowLongToBeat.com, next to your own play time. Each game is looked up once and kept");
        if (s.ShowHowLongToBeat)
            AddRow("Forget the kept HowLongToBeat times", glyph: "\uE74D", click: () =>
            {
                HowLongToBeat.Clear();
                Host.ShowToast("HowLongToBeat", "Times forgotten", "Each game is looked up again when its page opens.", "", "info");
            });
        AddRow("Player stats on game pages", OnOff(s.ShowPlayerStats), "\uE9D9",
            click: () => Toggle(() => s.ShowPlayerStats = !s.ShowPlayerStats),
            subtitle: "Players now and peaks, owner estimate, store data, monthly players and review history, with SteamDB's full page a press away");

        AddHeader("Achievements, play time and captures");
        AddRow("Battery and performance by game", null, "\uE859", click: () => Host.Push(new BatteryInsightScreen()),
            subtitle: "How long a full battery lasts in each game, with its power, frame rate and temperature");
        AddRow("Achievement pop-ups", OnOff(s.AchievementToasts), "\uE734", click: () =>
            Toggle(() => s.AchievementToasts = !s.AchievementToasts));
        AddFeature("achtoasts", "Achievement pop-ups in your style");
        AddRow("Recent achievements", glyph: "\uE734", click: () => Host.Push(new UnlocksScreen()));
        AddRow("Your play time", glyph: "\uE823", click: () => Host.Push(new PlaytimeScreen()));

        AddRow("Open Captures as albums (one per game)", OnOff(s.CaptureAlbums), "\uE8B9",
            click: () => Toggle(() => s.CaptureAlbums = !s.CaptureAlbums),
            subtitle: "Albums are made from the game name in each capture's file name");
        AddRow("Show the game's picture next to album names", OnOff(s.CaptureAlbumIcons), "\uE8B9",
            click: () => Toggle(() => s.CaptureAlbumIcons = !s.CaptureAlbumIcons),
            subtitle: "In the Captures albums, for games in your library");

        AddFeature("microsd", "microSD awareness");
        // 9.0.20: out of Experimental.
        AddHeader("Store accounts");
        AddRow("Epic Games account", StoreAccounts.EpicSignedIn ? (StoreAccounts.EpicName.Length > 0 ? StoreAccounts.EpicName : "Signed in") : "Not signed in", "\uE719",
            click: () => Host.Push(new StoreAccountScreen("Epic")), subtitle: "Every game on your Epic account in the library, installed or not. Installing goes through the Epic Games Launcher");
        AddRow("Xbox account", StoreAccounts.XboxSignedIn ? (StoreAccounts.XboxName.Length > 0 ? StoreAccounts.XboxName : "Signed in") : "Not signed in", "\uE990",
            click: () => Host.Push(new StoreAccountScreen("Xbox")), subtitle: "Your PC games from Xbox, and all of PC Game Pass if you like. Installing goes through the Xbox app");
        AddHeader("Library and store features");
        foreach (var id in new[] { "installestimate", "overnight", "closelaunchers", "steamfullscreen", "refund", "trailers", "diary", "guides",
                                   "achshot", "watermark", "milestones", "stickers", "discord" })
            AddFeature(id);
        AddHeader("Pages and services");
        foreach (var id in new[] { "recomp", "freegames", "vacuumtube", "musicstreams", "leaderboard", "boss", "mood", "passport", "streamfx" })
            AddFeature(id);

        AddHeader("Service keys");
        AddRow("Steam Web API key (friends, not-installed games)", s.SteamWebApiKey.Length > 0 ? Mask(s.SteamWebApiKey) : "Not set", "\uE716",
            click: () => _ = EditSteamKeyAsync(Host, Rebuild));
        AddRow("SteamGridDB API key (cover art)", Mask(s.SteamGridDbApiKey), "\uE8D7", click: EditApiKey);
        // Ask Genie: who answers, and the keys. A key is never shown (the built-in one or yours): only whether there is one.
        var ai = GameGenie.Current;
        AddRow("Ask Genie answers with", ai.Name, "\uE945", click: async () =>
        {
            int pick = await Host.AskAsync("Ask Genie answers with", "Gemini is the default and works with the key built into SquareDeck. Claude and ChatGPT need an API key of your own.",
                GameGenie.Ais.Select(a => (a == GameGenie.Current ? "\u2713  " : "") + a.Name).ToArray());
            if (pick < 0) return;
            var chosen = GameGenie.Ais[pick];
            if (chosen.Id != "gemini" && GameGenie.OwnKey(chosen.Id).Length == 0) { await EditGenieKeyAsync(chosen); return; }
            s.GenieAi = chosen.Id;
            s.Save();
            Rebuild();
        }, subtitle: "Google Gemini, Claude or ChatGPT. Games that already have their answers keep them");
        foreach (var a in GameGenie.Ais)
        {
            var one = a;
            bool own = GameGenie.OwnKey(a.Id).Length > 0;
            AddRow(Loc.F("{0} API key (Ask Genie)", a.Name), own ? "Yours" : a.Id == "gemini" && GameGenie.Key.Length > 0 ? "Built in" : "Not set", "\uE8D7",
                click: () => _ = EditGenieKeyAsync(one),
                subtitle: a.Id == "gemini" ? "Your own Google Gemini key for Game Genie's answers, instead of the one built in" : a.Cost);
        }
        AddRow("Prepare Genie answers for new games", s.GeniePrepare ? "On" : "Off", "\uE945", click: () =>
        {
            s.GeniePrepare = !s.GeniePrepare;
            s.Save();
            Rebuild();
        }, subtitle: $"Games added from now on get their answers in the background (up to {GeniePrep.DailyLimit} a day), so Ask Genie opens with them ready. " +
                     $"{GeniePrep.Ready} {(GeniePrep.Ready == 1 ? "game" : "games")} ready" + (GeniePrep.Waiting > 0 ? $", {GeniePrep.Waiting} waiting" : ""));
    }

    private void BuildNetwork(Settings s)
    {
        AddHeader("Connections");
        AddRow("Wi-Fi", glyph: "\uE701", click: () => Host.Push(new WifiScreen()));
        AddRow("Bluetooth", glyph: "\uE702", click: () => Host.Push(new BluetoothScreen()));
        AddRow("Quick settings (volume, brightness, radios)", glyph: "\uE9E9", click: () => Host.Push(new QuickSettingsScreen()));

        AddHeader("Troubleshooting");
        AddRow("Network speed test", glyph: "\uE774", click: () => Host.Push(new SpeedTestScreen()));
        AddRow("Network troubleshooting", glyph: "\uE9D9", click: () => Host.Push(new NetworkToolsScreen()),
            subtitle: "Diagnose, flush DNS, renew the IP address, reset Winsock and TCP/IP");

        AddHeader("Web browser");
        AddRow("Open the browser", glyph: "\uE774", click: () => Host.Push(BrowserScreen.Open(Host)));
        AddRow("Show its button on the home screen", OnOff(s.ShowBrowserButton), "\uE80F", click: () =>
            Toggle(() => s.ShowBrowserButton = !s.ShowBrowserButton));
        AddRow("Open web links in SquareDeck", OnOff(s.OpenLinksInSquareDeck), "\uE71B", click: () =>
            Toggle(() => s.OpenLinksInSquareDeck = !s.OpenLinksInSquareDeck),
            subtitle: s.OpenLinksInSquareDeck ? "Links from news, game pages, updates and settings open here, not in Windows' browser"
                : "Links open in Windows' default browser");
        AddRow("Keep the browser open when you leave it", OnOff(s.BrowserKeepOpen), "\uE8A7", click: () =>
        {
            Toggle(() => s.BrowserKeepOpen = !s.BrowserKeepOpen);
            if (!s.BrowserKeepOpen) BrowserScreen.DisposeKept();
        }, subtitle: "Tabs and pages stay as they were when you come back. It sleeps while you're away, so it uses no power, but it keeps its memory");
        AddRow("Most tabs open at once", s.BrowserMaxTabs + " tabs", "\uE737", click: async () =>
        {
            int[] counts = { 2, 3, 4, 6, 8, 10, 15 };
            int choice = await Host.AskAsync("Most tabs open at once",
                "Every open tab uses memory and battery, even in the background. When the limit is reached, open a new tab by closing one.",
                counts.Select(c => c + " tabs" + (c == 6 ? " (recommended)" : "")).ToArray());
            if (choice >= 0) Toggle(() => s.BrowserMaxTabs = counts[choice]);
        }, subtitle: "Fewer tabs keep the browser quick on a handheld");
        AddRow("Right stick in the browser", s.BrowserStickMouse ? "Moves a pointer" : "Scrolls the page", "\uE962", click: () =>
            Toggle(() => s.BrowserStickMouse = !s.BrowserStickMouse),
            subtitle: "As a pointer, press the stick in (or A just after moving it) to click");
        AddRow("Home page", s.BrowserHome, "\uE80F", click: async () =>
        {
            var text = await Host.PromptAsync("Browser home page", "The page the browser opens with.", s.BrowserHome);
            if (string.IsNullOrWhiteSpace(text)) return;
            text = text.Trim();
            if (!text.Contains("://")) text = "https://" + text;
            Toggle(() => s.BrowserHome = text);
        });
        AddRow("Search engine", BrowserScreen.Engines.FirstOrDefault(e => e.Id == s.BrowserSearch).Name ?? "Google", "\uE721", click: () =>
        {
            int index = Array.FindIndex(BrowserScreen.Engines, e => e.Id == s.BrowserSearch);
            Toggle(() => s.BrowserSearch = BrowserScreen.Engines[(index + 1) % BrowserScreen.Engines.Length].Id);
        });
        AddRow("Page zoom", s.BrowserZoom + "%", "\uE8A3", click: () =>
        {
            int[] zooms = { 100, 110, 125, 150, 175, 200 };
            int index = Array.IndexOf(zooms, s.BrowserZoom);
            Toggle(() => s.BrowserZoom = zooms[(index + 1) % zooms.Length]);
        });
        AddNote("More (clear cookies and history, set the current page as home) is in the browser's own menu.");
    }

    private void BuildSystem(Settings s)
    {
        // SquareDeck in other languages.
        AddHeader("Language");
        AddRow("Language", s.Language.Length == 0 ? Loc.F("Automatic ({0})", Loc.NativeName(Loc.Detected)) : Loc.NativeName(s.Language), "\uE774",
            click: ChooseLanguage, subtitle: "Follows Windows unless you choose one");

        AddHeader("This PC");
        AddRow("Display, sound output, sleep, power plan", glyph: "\uE7F8", click: () => Host.Push(new PcSettingsScreen()));
        AddRow("Battery", glyph: "\uE83F", click: () => Host.Push(new BatteryScreen()));
        AddRow("Low battery notification", s.LowBatteryAlert ? "At " + s.LowBatteryLevel + "%" : "Off", "\uEBA0", click: async () =>
        {
            int[] levels = { 0, 30, 25, 20, 15, 10 };
            int choice = await Host.AskAsync("Low battery notification",
                "A notification when the battery gets down to this level, even over a game, and again at 5%.",
                levels.Select(l => l == 0 ? "Off" : "At " + l + "%").ToArray());
            if (choice < 0) return;
            Toggle(() => { s.LowBatteryAlert = levels[choice] > 0; if (levels[choice] > 0) s.LowBatteryLevel = levels[choice]; });
        }, subtitle: "Shown over games too");
        AddFeature("charger"); // 9.2.6: with the battery (it was in Gaming)
        AddRow("Device information", glyph: "\uE946", click: () => Host.Push(new DeviceInfoScreen()));

        AddHeader("Notifications");
        AddRow("Show Windows notifications in the launcher", !s.WindowsNotifications ? "Off" : WindowsNotifications.Status switch
            {
                "allowed" => "On", "denied" => "On, but Windows hasn't allowed it", "unsupported" => "Not supported on this PC", _ => "On"
            }, "\uEA8F", click: ToggleWindowsNotifications);
        if (s.WindowsNotifications && WindowsNotifications.Status == "denied")
            AddRow("Allow it in Windows (Privacy > Notifications)", glyph: "\uE713", click: () => ProcessUtil.Open("ms-settings:privacy-notifications"));
        AddRow("Notifications", Host.Notifications.Unread > 0 ? Host.Notifications.Unread + " new" : null, "\uEA8F",
            click: () => Host.Push(new NotificationsScreen()));
        AddFeature("drivenotice");

        // 9.0.36: Steam friend pop-ups, each kind on its own (the Friends page's Y still picks who).
        AddHeader("Steam friends");
        string who = s.FriendAlerts switch { "pinned" => "Pinned friends only", "off" => "Off", _ => "Everyone" };
        AddRow("Friend notifications", who, "\uE716", click: async () =>
        {
            string[] ids = { "all", "pinned", "off" };
            int choice = await Host.AskAsync("Friend notifications", "Pop-ups about your Steam friends. Pin friends on the Friends page to hear only about them.",
                new[] { "Everyone", "Pinned friends only", "Off" });
            if (choice < 0) return;
            Toggle(() => s.FriendAlerts = ids[choice]);
        }, subtitle: s.SteamWebApiKey.Length == 0 ? "Needs your Steam Web API key (Settings > Library and stores), the same as the Friends page" : "Everyone, only the friends you've pinned, or none");
        if (s.FriendAlerts != "off")
        {
            AddRow("When a friend comes online", OnOff(s.FriendAlertOnline), "\uE8FA",
                click: () => Toggle(() => s.FriendAlertOnline = !s.FriendAlertOnline), subtitle: "\"is now online\"");
            AddRow("When a friend starts a game", OnOff(s.FriendAlertPlaying), "\uE7FC",
                click: () => Toggle(() => s.FriendAlertPlaying = !s.FriendAlertPlaying), subtitle: "\"is playing ...\", and again when they switch games");
            AddRow("While you're playing", s.FriendAlertsInGame ? "Show them" : "Keep them quiet", "\uE7E8",
                click: () => Toggle(() => s.FriendAlertsInGame = !s.FriendAlertsInGame),
                subtitle: "Quiet: no pop-ups over your game; they wait in the notification center instead");
            AddRow("Keep them in the notification center", OnOff(s.FriendAlertsKept), "\uEA8F",
                click: () => Toggle(() => s.FriendAlertsKept = !s.FriendAlertsKept), subtitle: "Off: friend pop-ups come and go without being kept under the bell");
        }

        AddHeader("Maintenance");
        AddRow("Disk cleanup", glyph: "\uE74D", click: () => Host.Push(new DiskCleanupScreen()),
            subtitle: "Temporary files, crash reports, shader and browser caches, the Recycle Bin");
        AddRow("Storage speed test", glyph: "\uEC4A", click: () => Host.Push(new StorageSpeedScreen()),
            subtitle: "How fast the internal drive, a memory card or a USB drive reads and writes");
        AddRow("Format a USB drive or memory card", glyph: "\uE88E", click: () => Host.Push(new StorageScreen()));
        AddRow("Restart to UEFI / BIOS setup", glyph: "\uE950", click: () => _ = Host.RestartToFirmwareAsync());

        AddHeader("Tools");
        AddRow("Task Manager", "Apps, processes, performance", "\uE9D9", click: () => Host.Push(new TaskManagerScreen()));
        AddFeaturePage("drivercheck", "Driver check", "Your graphics, BIOS and ASUS driver versions and how old they are, with links to the official downloads");
        AddRow("File explorer", glyph: "\uEC50", click: () => Host.Push(new ExplorerScreen()));
        AddFeaturePage("storage", "Storage advisor");
        AddFeaturePage("cleanup", "Library cleanup");
        BuildAdrenalineHook(s);
        AddRow("Open Terminal", "Command Prompt or PowerShell", "\uE756", click: async () =>
        {
            int shell = await Host.AskWithIconsAsync("Open Terminal", "Runs inside SquareDeck. Type with the keyboard, or press A for the touch keyboard.",
                ("Command Prompt", "\uE756"), ("PowerShell", "\uE756"));
            if (shell >= 0) Host.Push(new TerminalScreen(powerShell: shell == 1));
        }, subtitle: "Type and run commands here; Y has handy ones (network, disk space, battery report)");

        AddHeader("Windows");
        AddFeature("updateguard");
        void Tweak(string label, Func<bool> get, Action<bool> set, string glyph, string about) =>
            AddRow(label, OnOff(get()), glyph, click: () =>
            {
                try { set(!get()); }
                catch (Exception ex) { _ = Host.AskAsync("Couldn't change that", ex.Message, "OK"); }
                Rebuild();
            }, subtitle: about);
        Tweak("Dark mode for Windows", () => WindowsTweaks.DarkMode, v => WindowsTweaks.DarkMode = v, "\uE793", "Windows' own apps, menus and taskbar");
        Tweak("Game Mode", () => WindowsTweaks.GameMode, v => WindowsTweaks.GameMode = v, "\uE7FC", "Gives games priority and keeps Windows Update quiet while you play");
        Tweak("Background recording", () => WindowsTweaks.BackgroundRecording, v => WindowsTweaks.BackgroundRecording = v, "\uE714",
            "Game Bar keeps the last minutes of play to save as a clip. Off saves battery and performance");
        Tweak("Xbox button opens Game Bar", () => WindowsTweaks.GameBarOnGuide, v => WindowsTweaks.GameBarOnGuide = v, "\uE990",
            "Turn off so the Guide button only brings up SquareDeck");
        Tweak("Transparency effects", () => WindowsTweaks.Transparency, v => WindowsTweaks.Transparency = v, "\uE727", "See-through Windows menus (off saves a little battery)");
        Tweak("Sticky Keys shortcut", () => WindowsTweaks.StickyKeysShortcut, v => WindowsTweaks.StickyKeysShortcut = v, "\uE765",
            "The pop-up after pressing Shift five times, often set off by handheld buttons");
        AddRow("More Windows settings", null, "\uE713", click: async () =>
        {
            var pages = WindowsTweaks.Pages;
            int choice = await Host.AskWithIconsAsync("Windows settings", "Opens the page in Windows Settings.", pages.Select(p => (p.Name, p.Glyph)).ToArray());
            if (choice >= 0) ProcessUtil.Open(pages[choice].Uri);
        }, subtitle: "Windows Update, night light, HDR and VRR, battery saver, storage and more");

        AddHeader("Starting with Windows");
        AddFeaturePage("startupapps", "Startup apps", "The apps that start with Windows: turn them off right here");
        AddRow("Start with Windows", OnOff(Startup.RunAtSignIn), "\uE7E8", click: () =>
        {
            try { Startup.RunAtSignIn = !Startup.RunAtSignIn; }
            catch (Exception ex) { _ = Host.AskAsync("Couldn't change startup", ex.Message, "OK"); }
            Rebuild();
        });
        AddRow("Replace the Windows desktop", OnOff(Startup.ReplacesDesktop), "\uE8FC", click: ToggleDesktop);
        bool homeApp = HomeApp.IsHomeApp || (AnyFse.IsInstalled() && AnyFse.LaunchesUs() && AnyFse.IsHomeApp());
        AddRow("Xbox mode home app", homeApp ? "SquareDeck" : "Set up", "\uE7FC",
            click: () => Host.Push(new HomeAppScreen()), subtitle: "Start Xbox mode (the full screen experience) straight into SquareDeck");
    }

    /// <summary>Features still being tried out. Each one is off until you turn it on here.</summary>
    private void BuildExperimental(Settings s)
    {
        AddHeader("Experimental features");
        AddNote("Features that are still being tried out live here first. They may change, move or go away, and " +
                "they might not work everywhere yet. Nothing here is turned on unless you turn it on. Features that have " +
                "settled in have moved to their own places in Settings.");

        if (!Labs.Features.Any(f => !Labs.Graduated.Contains(f.Id)))
            AddNote("Nothing to try out right now: every feature has either settled into its own place in Settings or been removed.");
        BuildLabs();
    }

    /// <summary>Adrenaline Hook (off until turned on): in System and tools.</summary>
    private void BuildAdrenalineHook(Settings s)
    {
        bool amd = AdrenalineHook.HasAmdGraphics;
        AddRow("Adrenaline Hook", amd ? OnOff(s.ExperimentAdrenalineHook) : "Needs AMD graphics", "\uE7F4", click: () =>
        {
            if (!amd)
            {
                _ = Host.AskAsync("Adrenaline Hook", "Adrenaline Hook adds games to AMD Software: Adrenalin Edition, so it needs AMD Radeon graphics. " +
                    "This PC has " + (AdrenalineHook.GraphicsName.Length > 0 ? AdrenalineHook.GraphicsName : "no AMD graphics") + ".", "OK");
                return;
            }
            s.ExperimentAdrenalineHook = !s.ExperimentAdrenalineHook;
            s.Save();
            Rebuild();
        }, subtitle: "Adds Xbox, Microsoft Store and other games to AMD Software, so its per-game settings (frame generation, sharpening and more) work for them");
        if (amd && s.ExperimentAdrenalineHook)
            AddRow("Open Adrenaline Hook", null, "\uE768", click: () => Host.Push(new AdrenalineHookScreen()),
                subtitle: "Hook games, AMD per-game settings, the Radeon overlays, backups");
    }

    /// <summary>The newer experimental features, by group: a switch for each, and its page once it's on.</summary>
    private void BuildLabs()
    {
        foreach (var group in Labs.Features.Where(f => !Labs.Graduated.Contains(f.Id)).GroupBy(f => f.Group))
        {
            AddHeader(group.Key);
            foreach (var f in group)
            {
                var feature = f;
                bool on = Labs.On(f.Id);
                string? blocked = f.Id == "tilt" && Host?.HasMotionSensor == false ? "No motion sensor" : null;
                AddRow(f.Name, blocked ?? OnOff(on), f.Glyph, click: () =>
                {
                    if (blocked != null && !on) { _ = Host.AskAsync(feature.Name, "This PC doesn't report a motion sensor, so the covers can't follow its tilt.", "OK"); return; }
                    if (Labs.IsScoped(feature.Id)) { ToggleLab(feature.Id, feature.Name, Rebuild); return; }
                    Labs.Set(feature.Id, !on);
                    if (feature.Id == UiLayouts.Lab) Host.ApplyLook(); // 9.0.30: Home takes (or gives back) the chosen layout
                    if (feature.Id is "newsettings" or "settingsview" or UiLayouts.Lab)
                    {
                        // The layout is set up when Settings opens: open it again, on this page.
                        Host.Pop(this);
                        Host.Push(new SettingsScreen("experimental"));
                        return;
                    }
                    Rebuild();
                }, subtitle: f.About);
                if (on && Labs.IsScoped(f.Id)) AddScopeRow(f.Id, f.Name);
                if (on && LabPage(f.Id) is { } open) AddRow(f.Id == UiLayouts.Lab ? "Choose a Home UI layout" : "Open " + f.Name.ToLowerInvariant(), null, "\uE768", click: open);
            }
        }
    }

    /// <summary>Your own key for one of the services Ask Genie can use. Empty removes it.</summary>
    private async Task EditGenieKeyAsync(GameGenie.Ai ai)
    {
        bool own = GameGenie.OwnKey(ai.Id).Length > 0;
        string about = Loc.F("Paste or type the key from {0}. It's kept on this device only.", ai.Site) + " " +
            Loc.T(own ? ai.Id == "gemini" ? "Leave it empty to go back to the built-in key." : "Leave it empty to remove yours." : ai.Cost);
        while (true)
        {
            int go = own ? 1 : await Host.AskAsync(Loc.F("{0} API key", ai.Name), about, Loc.F("Open {0}", ai.Site), "Enter a key", "Cancel");
            if (go == 0)
            {
                Host.Push(StoreWebScreen.Open(new StoreWebScreen.KeyStore(ai.Site, ai.KeyPage, "\uE8D7", Hosts: ai.Hosts)));
                return;
            }
            if (go != 1) return;
            var key = (await Host.PromptAsync(Loc.F("{0} API key", ai.Name), about, "", "Save"))?.Trim();
            if (key == null || key.Length == 0 && !own) return;
            if (key.Length > 0 && GameGenie.KeyKind(key) is { } kind && kind != ai &&
                await Host.AskAsync(Loc.F("That looks like a {0} key", kind.Name), null, "Use it anyway", "Type it again") != 0) continue;
            GameGenie.UseOwnKey(ai.Id, key);
            Rebuild();
            return;
        }
    }

    /// <summary>Companion on the update screens: plays either screen with nothing downloaded or installed.</summary>
    private async void TryUpdateCompanion()
    {
        int choice = await Host.AskAsync("Try the update screens", "Nothing is downloaded or installed.", "The download card", "The install screen", "Cancel");
        if (choice == 0)
        {
            var next = Updater.Current;
            var fake = new ReleaseInfo($"v{next.Major}.{next.Minor}.{Math.Max(0, next.Build) + 1}", null, "", "", "", null, null, 48L * 1024 * 1024, null);
            Host.Push(new UpdateDownloadScreen(fake, preview: true));
        }
        else if (choice == 1) Host.PreviewUpdateScreen();
    }

    private Action? LabPage(string id) => id switch
    {
        "plxcontinue" => () => Pick("Parallax depth", new[]
        {
            ("0.6", "Subtle", "A gentle drift"), ("1", "Normal", "Clear depth without overdoing it"),
            ("1.6", "Deep", "The art moves well past the words"), ("2.3", "Dramatic", "As far as it'll go"),
        }, choice => Labs.Put("plx.depth", choice)),
        "storeintro" => () => Pick("Store opening animation", StoreOpeningScreen.Styles, choice => Labs.Put("storeintro.style", choice)),
        "updatecompanion" => TryUpdateCompanion,
        "storage" => () => Host.Push(new StorageAdvisorScreen()),
        "cleanup" => () => Host.Push(new CleanupScreen()),
        "overnight" => () => Host.Push(new OvernightScreen()),
        "bugreport" => () => Host.Push(new BugReportScreen()),
        "refund" => () => Host.Push(new RefundScreen()),
        "sticks" => () => Host.Push(new StickCheckScreen()),
        "battery" => () => Host.Push(new BatteryHealthScreen()),
        "recomp" => () => Host.Push(new RecompZoneScreen()),
        "discord" => () => Host.Push(new DiscordScreen()),
        "musicstreams" => () => { Host.Settings.MusicTab = "streaming"; Host.Push(new MediaScreen()); },
        "freegames" => () => Host.Push(PlayPages.FreeGames()),
        "leaderboard" => () => Host.Push(PlayPages.Leaderboard()),
        "styleschedule" => () => Host.Push(new StyleScheduleScreen()),
        "wallpaperengine" => () => Host.Push(new WallpaperEngineScreen()),
        "boss" => () => Host.Push(PlayPages.Boss()),
        "unlockables" => () => Host.Push(new UnlockablesScreen()),
        "passport" => () => Host.Push(PlayPages.Passport()),
        "mood" => () => Host.Push(PlayPages.Mood()),
        "companion" => () => Host.Push(new CompanionScreen()),
        "companionplay" => () => Host.Push(new CompanionPlayground()),
        "epicaccount" => () => Host.Push(new StoreAccountScreen("Epic")),
        "xboxaccount" => () => Host.Push(new StoreAccountScreen("Xbox")),
        "settingsview" => ChooseLayout,
        "uilayout" => () => Host.Push(new UiLayoutScreen()),
        "stylelights" => () => _ = Host.AskAsync("Lights match the UI style",
            $"{UiStyles.Current.Name} plays {StyleLights.NameFor(UiStyles.Current, Host.Settings)}, in its own colors. Each UI style has its own effect; " +
            "a style you made can have one of your choice in the style builder (Lights). Turning the lights off, and a game profile's own lights, still win.", "OK"),
        "coverstyle" => () => Host.Push(new CoverStyleScreen()),
        "squareeq" => () => Host.Push(new EqScreen()),
        "streamfx" => () => Host.Push(new StreamFilterScreen()),
        "stylegallery" => () => StyleGalleryScreen.Open(Host, "all"),
        "coverdim" => () => Host.Push(new CoverLabsScreen(effect: false)),
        "covereffect" => () => Host.Push(new CoverLabsScreen(effect: true)),
        "closelaunchers" => async () =>
        {
            bool steam = Labs.Get("closelaunchers.steam") == "1";
            int c = await Host.AskAsync("Close Steam too?", "Steam also handles downloads, friends and chat, so it's left open unless you choose otherwise. " +
                "It's never closed while it's downloading.", steam ? "Keep closing Steam" : "Close Steam too", steam ? "Leave Steam open" : "Leave Steam open");
            if (c == 0) Labs.Put("closelaunchers.steam", "1");
            else if (c == 1) Labs.Put("closelaunchers.steam", "0");
        },
        _ => EightPage(id)
    };

    /// <summary>A feature that has left Experimental: its switch, and a row to open its page while it's on.</summary>
    private void AddFeature(string id, string? name = null)
    {
        if (Labs.Feature(id) is not { } f) return;
        bool on = Labs.On(id);
        string label = name ?? f.Name;
        string? blocked = id == "tilt" && Host?.HasMotionSensor == false ? "No motion sensor" : null;
        // Covers that tilt and the Continue parallax both follow the motion sensor, so only one can be on: while the other is
        // on, this one is greyed out, and selecting it asks which to keep.
        string? rival = Labs.MotionRival(id);
        bool taken = blocked == null && !on && rival != null && Labs.On(rival);
        string rivalName = rival != null && Labs.Feature(rival) is { } rf ? rf.Name : "";
        var row = AddRow(label, blocked ?? (taken ? "Off  ·  " + rivalName + " is on" : OnOff(on)), f.Glyph, click: () =>
        {
            if (blocked != null && !on) { _ = Host.AskAsync(label, "This PC doesn't report a motion sensor, so the covers can't follow its tilt.", "OK"); return; }
            if (taken) { _ = ChooseMotionEffectAsync(id, label, rival!, rivalName); return; }
            if (Labs.IsScoped(id)) { ToggleLab(id, label, Rebuild); return; }
            Labs.Set(id, !on);
            if (id is "newsettings" or "settingsview")
            {
                // The layout is set up when Settings opens: open it again, on this page.
                Host.Pop(this);
                Host.Push(new SettingsScreen(_category) { FocusLabel = label });
                return;
            }
            Rebuild();
        }, subtitle: taken ? $"Can't be on with {rivalName}: both use the motion sensor. Select to choose which one you want" : f.About);
        if (taken && row != null) row.Opacity = 0.5;
        if (on && Labs.IsScoped(id)) AddScopeRow(id, label);
        if (on && LabPage(id) is { } open) AddRow("Open " + label.ToLowerInvariant(), null, "\uE768", click: open);
    }

    private async void ChooseLanguage()
    {
        var s = Host.Settings;
        var options = new List<string> { Loc.F("Automatic ({0})", Loc.NativeName(Loc.Detected)) };
        var langs = Loc.Available;
        options.AddRange(langs.Select(l => l.Native));
        int choice = await Host.AskAsync("Language", "SquareDeck restarts to change its language.", options.ToArray());
        if (choice < 0) return;
        string code = choice == 0 ? "" : langs[choice - 1].Code;
        if (code == s.Language) return;
        s.Language = code;
        Host.SaveEverything();
        string now = code.Length == 0 ? Loc.Detected : code;
        if (now == Loc.Current) { Build(); return; }
        int restart = await Host.AskAsync("Restart SquareDeck?", "The new language shows after SquareDeck restarts.", "Restart now", "Later");
        if (restart == 0) Host.RestartWithoutSaving(); // everything was just saved
        else Build();
    }
}
