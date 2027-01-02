using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Microsoft.Win32;
using SquareDeck.Services;
using Windows.Devices.Radios;

namespace SquareDeck.Screens;

// The Settings page, continued: Sound and music, Controller, Apps, and Gaming power (split out of SettingsScreens.cs in 9.2.7; same class).
public sealed partial class SettingsScreen
{
    private void BuildSound(Settings s)
    {
        AddHeader("Interface sounds");
        AddRow("Interface sounds", !s.UiSounds ? "Off" : UiSound.SetName(s.SoundSet) + ", " + s.SoundVolume + "%",
            "\uE767", click: () => Host.Push(new SoundsScreen()));
        AddNote("Choose a built-in set or one of the sound packs, set the loudness, and pick which kinds of sound play.");
        AddRow("Game start chime", UiSound.LaunchChimes.FirstOrDefault(c => c.Id == s.LaunchChime).Name ?? "Rise", "\uE767",
            click: ChooseLaunchChime);

        AddHeader("Background music");
        AddRow("Music on the launcher's screens", BackgroundMusic.NameOf(s.MenuMusic), "\uE8D6", click: () => _ = ChooseBackgroundMusicAsync(Host, Rebuild));
        if (Labs.On("recomp"))
            AddRow("Recomp Zone music", OnOff(s.RecompZoneMusic), "\uE8D6", click: () => Toggle(() => s.RecompZoneMusic = !s.RecompZoneMusic),
                subtitle: "Recomp Zone plays its own music while it's open, at the same loudness as the launcher's music");
        AddRow("Retro Lounge music", OnOff(s.RetroLoungeMusic), "\uE8D6", click: () => Toggle(() => s.RetroLoungeMusic = !s.RetroLoungeMusic),
            subtitle: "Retro Lounge plays its own music while it's open, at the same loudness as the launcher's music");
        if (s.MenuMusic.Length > 0 || s.RecompZoneMusic || s.RetroLoungeMusic)
            AddRow("Music loudness", s.MenuMusicVolume + "%", "\uE995", click: () =>
            {
                int[] levels = { 10, 20, 30, 50, 75, 100 };
                Toggle(() => s.MenuMusicVolume = levels[(Array.IndexOf(levels, s.MenuMusicVolume) + 1) % levels.Length]);
            });
        if (s.MenuMusic.Length > 0)
            AddRow("Pause it while your music plays", OnOff(s.MenuMusicPausesForMedia), "\uE8D6", click: () =>
                Toggle(() => s.MenuMusicPausesForMedia = !s.MenuMusicPausesForMedia),
                subtitle: "Music from the Multimedia page, Spotify or any other player takes over, and it comes back when that stops");
        AddNote("Plays quietly only while SquareDeck is in front and no game is running, and pauses for videos, streaming and the browser.");
        AddRow("Add your own music (MP3 files)", glyph: "\uE8B7", click: () =>
        {
            try { Directory.CreateDirectory(BackgroundMusic.UserDir); } catch (Exception) { }
            ProcessUtil.Open(BackgroundMusic.UserDir);
        });
        AddFeature("genresound"); // 9.2.6: music that follows the game sits with the rest of the music

        // 9.2.6: where the sound goes and how it's shaped, together (the equalizer was a group of its own).
        AddHeader("Sound output and equalizer");
        AddRow("Sound output device", glyph: "\uE7F5", click: () => Host.Push(new PcSettingsScreen()));
        AddFeaturePage("squareeq", "SquareDeck EQ");
        AddRow("Volume, brightness and radios", glyph: "\uE9E9", click: () => Host.Push(new QuickSettingsScreen()));
        // 10.6.2: the "View button on Home opens quick settings" switch is gone: View on Home always opens them, and B on the running game's tile quits or suspends it.

        AddHeader("Multimedia page");
        AddRow("Streaming opening animation", StreamingIntro.Styles.FirstOrDefault(c => c.Id == s.StreamingIntro).Name ?? "Surprise me", "\uE714",
            click: () => Pick("Streaming opening animation", StreamingIntro.Styles, id => s.StreamingIntro = id),
            subtitle: "Plays while Netflix, Hulu and the other streaming services open. The music services have their own music ones (None turns those off too)");
        AddRow("Picture in Picture for streaming services", OnOff(s.StreamingPip), "\uE8A7", click: () => Toggle(() => s.StreamingPip = !s.StreamingPip),
            subtitle: "Leave Netflix, Hulu or another video service while it plays and it goes on in a small window, over your games too (borderless or windowed; a game in exclusive full screen covers it)");
        if (s.StreamingPip)
        {
            AddRow("Picture in Picture corner", StreamingPip.Corners.FirstOrDefault(c => c.Id == s.StreamingPipCorner).Name ?? "Top right", "\uE8A7",
                click: () => Toggle(() => { s.StreamingPipCorner = StreamingPip.Corners[(Array.FindIndex(StreamingPip.Corners, c => c.Id == s.StreamingPipCorner) + 1) % StreamingPip.Corners.Length].Id; StreamingScreen.Current?.PipPlace(); }));
            AddRow("Picture in Picture size", StreamingPip.Sizes.FirstOrDefault(c => c.Id == s.StreamingPipSize).Name ?? "Medium", "\uE740",
                click: () => Toggle(() => { s.StreamingPipSize = StreamingPip.Sizes[(Array.FindIndex(StreamingPip.Sizes, c => c.Id == s.StreamingPipSize) + 1) % StreamingPip.Sizes.Length].Id; StreamingScreen.Current?.PipPlace(); }));
        }
        var spotify = new SpotifyClient(s);
        AddRow("Spotify Client ID", s.SpotifyClientId.Length > 0 ? Mask(s.SpotifyClientId) : "SquareDeck's (built in)", "\uE8D7", click: () => _ = EditSpotifyIdAsync(),
            subtitle: "Only needed to use a Spotify app of your own; leave it empty to use SquareDeck's");
        if (spotify.HasClientId)
            AddRow(spotify.IsSignedIn ? "Signed in to Spotify (sign out)" : "Sign in to Spotify", glyph: "\uE77B", click: () => _ = SpotifySignInAsync(spotify));
        if (spotify.HasClientId)
        {
            AddRow("Play Spotify inside SquareDeck", OnOff(s.SpotifyInLauncher), "\uE7FC", click: () =>
            {
                s.SpotifyInLauncher = !s.SpotifyInLauncher;
                if (!s.SpotifyInLauncher) SpotifyPlayer.Stop();
                Toggle(() => { });
            }, subtitle: spotify.NeedsNewSignIn
                ? "Sign in to Spotify again first: it needs one more permission"
                : "Music plays from the launcher itself, no Spotify app needed (Spotify Premium)");
            if (SpotifyPlayer.IsRunning)
                AddRow("Stop the built-in Spotify player", glyph: "\uE71A", click: () => { SpotifyPlayer.Stop(); Rebuild(); },
                    subtitle: "SquareDeck stops being a Spotify device until you play something here again");
        }
        AddNote("Search and play Spotify from its tab on the Multimedia page; YouTube Music is there under Streaming. Spotify works with SquareDeck's " +
                "built-in app: just sign in. To use an app of your own instead, create one at developer.spotify.com, add the redirect URI " +
                SpotifyClient.RedirectUri + ", and enter its Client ID above. Playing from the launcher needs Spotify Premium; " +
                "without it, results open in the Spotify app.");
    }

    private void BuildController(Settings s)
    {
        AddHeader("Buttons");
        AddRow("Button names shown on screen", Hints.Styles.FirstOrDefault(x => x.Id == s.GlyphStyle).Name ?? "Xbox", "\uE7FC", click: () =>
        {
            int index = Array.FindIndex(Hints.Styles, x => x.Id == s.GlyphStyle);
            Toggle(() => s.GlyphStyle = Hints.Styles[(index + 1) % Hints.Styles.Length].Id);
        });
        AddNote("Match the controller picks PlayStation or Switch names when one of those controllers is connected, Xbox otherwise. Xbox shows A B X Y, PlayStation shows ✕ ○ □ △, Switch shows B A Y X for the same button positions. " +
                "When you use a keyboard or mouse the hints switch to keys (Enter, Esc, X, Y) by themselves.");
        AddRow("How buttons are drawn", Hints.Looks.FirstOrDefault(x => x.Id == s.GlyphLook).Name ?? "Simple", "\uE7FC", click: () =>
        {
            int index = Array.FindIndex(Hints.Looks, x => x.Id == s.GlyphLook);
            Toggle(() => s.GlyphLook = Hints.Looks[(index + 1) % Hints.Looks.Length].Id);
        });
        AddNote("Simple draws the button's name on a pill. Controller icons and Pixel art show pictures of the buttons, " +
                "for the controller chosen above, and of the keys when you use a keyboard.");
        int pagesOn = MainWindow.CyclePages.Count(p => !s.PagesOff.Contains(p.Id));
        AddRow("Pages LB / RB switch between", $"{pagesOn} of {MainWindow.CyclePages.Length}", "\uE8A9",
            click: () => Host.Push(new PageOrderScreen()), subtitle: "Choose which pages, and their order");
        AddRow("Which button does what", string.Join(" ", Hints.Map.Select(Hints.ButtonName)), "\uE7FC",
            click: () => Host.Push(new ControlsScreen()));

        AddHeader("Vibration and testing");
        AddRow("Vibration strength", s.RumbleStrength <= 0 ? "Off" : s.RumbleStrength + "%", "\uE7FC", click: RumbleStrength);
        AddRow("Vibrate when a notification pops up", OnOff(s.RumbleOnNotifications), "\uEA8F",
            click: () => Toggle(() => s.RumbleOnNotifications = !s.RumbleOnNotifications));
        AddRow("Haptic patterns", OnOff(s.HapticPatterns), "\uE7FC", click: () => Toggle(() => s.HapticPatterns = !s.HapticPatterns),
            subtitle: "An error, a notification and a low battery each feel different, so they can be told apart without looking");
        AddRow("Vibrate on A and B", OnOff(s.RumbleOnButtons), "\uE7FC",
            click: () => Toggle(() => s.RumbleOnButtons = !s.RumbleOnButtons), subtitle: "On every page: a crisp tap when you press A, a softer double thud when you press B to go back");
        AddRow("Vibrate while moving through menus", OnOff(s.RumbleInSettings), "\uE7FC",
            click: () => Toggle(() => s.RumbleInSettings = !s.RumbleInSettings), subtitle: "A light tick from row to row in Settings, Search, quick settings and the power menu");
        AddFeaturePage("padtest", "Controller tester", "Every button, trigger and stick live on screen with your handheld's own drawing, plus a stick drift check and a rumble test");
        AddRow("Simple controller test", glyph: "\uE7FC", click: () => Host.Push(new ControllerTestScreen()));
        AddFeaturePage("sticks", "Stick check and dead zone");

        AddHeader("Typing");
        AddRow("Keyboard for typing", s.TouchKeyboard == "windows" ? "Windows touch keyboard" : "SquareDeck keyboard", "\uE765",
            click: () => Toggle(() => { s.TouchKeyboard = s.TouchKeyboard == "windows" ? "squaredeck" : "windows"; s.KeyboardChosen = true; }),
            subtitle: s.TouchKeyboard == "windows" ? "Best on a touchscreen; Windows' keyboard opens when you type"
                                                   : "Built in, works with the controller");

        AddHeader("Summon");
        AddRow("Summon buttons bring the launcher forward", OnOff(s.GuideSummon), "\uE7FC", click: () =>
            Toggle(() => s.GuideSummon = !s.GuideSummon));
        AddRow("Over a game, summon opens the in-game menu", OnOff(s.InGameQuickMenu), "\uE7FC", click: () =>
            Toggle(() => s.InGameQuickMenu = !s.InGameQuickMenu),
            subtitle: s.InGameMenu == "squaredeck" ? "SquareDeck's quick menu (see In-game menu below)" : "The Game Bar widget (see In-game menu below)");
        AddRow("Controller buttons", SummonLabel(s.SummonCombo), "\uE7FC", click: ChooseSummonButtons);
        AddRow("Keyboard shortcut", MainWindow.SummonKeys.FirstOrDefault(k => k.Id == s.SummonKey).Name ?? "None", "\uE765",
            click: ChooseSummonKey);

        // 9.0.21: the Game Bar widget or SquareDeck's own quick menu.
        AddHeader("In-game menu");
        AddRow("In-game menu", s.InGameMenu == "squaredeck" ? "SquareDeck quick menu" : "Xbox Game Bar widget", "\uE8A9", click: () =>
            Toggle(() => s.InGameMenu = s.InGameMenu == "squaredeck" ? "widget" : "squaredeck"),
            subtitle: "What the summon buttons, the keyboard shortcut and the Ally's button open over a game: SquareDeck's widget in Game Bar, or SquareDeck's own quick menu drawn over any game or app");
        if (s.InGameMenu == "squaredeck")
        {
            AddRow("Quick menu side", s.QuickMenuSide == "right" ? "Right" : "Left", "\uE76C", click: () =>
                Toggle(() => s.QuickMenuSide = s.QuickMenuSide == "right" ? "left" : "right"));
            AddRow("Opens on", QuickMenuTabs.StartName(s), "\uE8BC", click: () => _ = MenuStartAsync(),
                subtitle: "Always the same tab, or the one you left it on");
            AddRow("Tabs", string.Join(", ", QuickMenuTabs.Order(s).Where(k => QuickMenuTabs.Shown(s, k)).Select(k => Loc.T(QuickMenuTabs.Of(k).Name))), "\uE8FD",
                click: () => Host.Push(new QuickMenuTabsScreen()), subtitle: "Move them around, or take out the ones you don't use");
            AddRow("Show apps in the quick menu", OnOff(s.QuickMenuApps), "\uE71D", click: () => Toggle(() => s.QuickMenuApps = !s.QuickMenuApps),
                subtitle: "The four apps you opened last, under Recently Played");
            AddRow("Pause the game while the quick menu is open", OnOff(s.QuickMenuPause), "\uE769", click: () => Toggle(() => { s.QuickMenuPause = !s.QuickMenuPause; s.QuickMenuPauseSet = true; }),
                subtitle: "Some games listen to the controller even behind another window. Held still, they can't react to what you press in the menu. Games with anti-cheat aren't paused");
            AddRow("Quick menu takes the controller", OnOff(s.QuickMenuFocus), "\uE7FC", click: () => Toggle(() => s.QuickMenuFocus = !s.QuickMenuFocus),
                subtitle: "On: the game stops reacting to the controller while the menu is open. Turn it off if a game minimizes or goes black when the menu opens (some older games in exclusive full screen do)");
            AddRow("Open the quick menu now", null, "\uE8A7", click: () => Host.ToggleQuickMenu(), subtitle: "B or the summon buttons close it again");
        }

        AddHeader("Screen recording");
        string Picked((string Id, string Name)[] choices, string id) => choices.FirstOrDefault(c => c.Id == id).Name ?? choices[0].Name;
        AddRow("Recording quality", Picked(MainWindow.RecordQualities, s.RecordQuality), "\uE714",
            click: () => ChooseRecording("quality", "Recording quality", "High and Best record the screen's own resolution at 60 frames a second; Best makes files about twice as big. 1080p at 30 frames makes the smallest ones.", MainWindow.RecordQualities),
            subtitle: "SquareDeck records the game itself: Record in the in-game menu or the widget. Videos go with your other captures");
        AddRow("Start and stop with the controller", Picked(MainWindow.RecordCombos, s.RecordCombo), "\uE7FC",
            click: () => ChooseRecording("combo", "Recording buttons", "Hold them together for half a second over a game to start a recording, and again to stop it.", MainWindow.RecordCombos));
        AddRow("Start and stop with the keyboard", Picked(MainWindow.RecordKeys, s.RecordKey), "\uE765",
            click: () => ChooseRecording("key", "Recording shortcut", "Works anywhere in Windows while SquareDeck is open, including inside a game.", MainWindow.RecordKeys));
        AddRow("Countdown before recording", Picked(MainWindow.RecordCountdowns, s.RecordCountdown.ToString()), "\uE916",
            click: () => ChooseRecording("countdown", "Countdown before recording", "Time to get ready. Tap the countdown, or press Record again, to call it off.", MainWindow.RecordCountdowns));
        AddRow("Recording counter", Picked(MainWindow.RecordCounters, s.RecordCounter), "\uE7F4",
            click: () => ChooseRecording("counter", "Recording counter", "The time, Pause and Stop, shown over the game while it records. It isn't in the video.", MainWindow.RecordCounters));

        AddHeader("Xbox Game Bar widget");
        AddRow("Widget connection", OnOff(s.GameBarWidget), "\uE7FC", click: () => Toggle(() =>
            {
                s.GameBarWidget = !s.GameBarWidget;
                if (s.GameBarWidget) WidgetBridge.Start(); else WidgetBridge.Stop();
            }),
            subtitle: (s.GameBarWidget && WidgetBridge.Connected > 0 ? "Connected now. " : "") +
                      "Lets the SquareDeck widget in Game Bar (Win + G) change the TDP, sound, brightness and quick toggles while you play");
        {
            var installedWidget = WidgetInstaller.InstalledVersion();
            var bundled = WidgetInstaller.Find();
            string value = WidgetInstaller.Busy ? "Installing…"
                : bundled != null && (installedWidget == null || installedWidget < bundled.Version) ? (installedWidget == null ? "Install" : "Update to " + bundled.Version)
                : installedWidget != null ? "Installed (" + installedWidget + ")" : "Not included";
            AddRow("Install the widget", value, "\uE896", click: () => _ = InstallWidgetAsync(),
                subtitle: bundled != null ? "From the Widget folder where SquareDeck is installed. The first time, Windows asks an administrator to trust its certificate"
                    : "Put the widget package (from Visual Studio's Create App Packages) in a Widget folder next to SquareDeck");
        }
        if (WidgetInstaller.InstalledVersion() != null)
        {
            bool first = GameBarFirst.IsOurs();
            AddRow("First widget in Game Bar", OnOff(first), "\uE8D0", click: () => _ = ToggleWidgetFirstAsync(!first),
                subtitle: "SquareDeck's widget at the start of Game Bar's compact row, where Armoury Crate's Command Center or MSI's Quick Settings sit. " +
                          "On by itself when Armoury Crate isn't installed. Windows asks an administrator");
        }
        AddFeature("wtheme", "Widget: match my style");
        AddFeature("wcompanion", "Widget: companion");
        AddFeature("wfpsslider", "Widget: frame cap slider");
        {
            string look = Labs.On("wpowerlook") && Labs.Has("w.powerlook") ? Labs.Get("w.powerlook") : "dial";
            AddRow("Widget: wattage look", PowerLooks.FirstOrDefault(l => l.Id == look).Name ?? "Full dial", "\uE945",
                click: () => LabPage("wpowerlook")?.Invoke(),
                subtitle: $"How the TDP shows in the Power card: {PowerLooks.Length} looks, each shown with a preview: dials, bars, a gauge, an equalizer, zones and more");
        }
        AddNote("The widget's cards are all built in now: media controls, frame cap buttons, Auto TDP and the thermal warning in the Power and Live cards, " +
                "game notes, launch apps and SquareDeck shortcuts, and the card editor (order, hiding, a layout and preset per game).");
        AddRow("Widget colors", WidgetThemeName(s.WidgetTheme), "\uE790", click: () => _ = ChooseWidgetThemeAsync(),
            subtitle: "SquareDeck's teal, your UI style's highlight color, or the colors of the game you're playing");
        AddRow("Widget background", WidgetBackgrounds.FirstOrDefault(b => b.Id == s.WidgetBackground).Name ?? "SquareDeck", "\uE771", click: () => _ = ChooseWidgetBackgroundAsync(),
            subtitle: "Behind the widget's cards: SquareDeck's dark, frosted glass, true black, your highlight color, two gradients or the game's art");
        AddRow("Widget quick settings", s.WidgetQuick == null ? "All" : $"{s.WidgetQuick.Count} of {Settings.WidgetQuickTiles.Length}", "\uE762", click: () => _ = ChooseWidgetQuickAsync(),
            subtitle: "Which tiles the widget's Quick card shows. The Edit button on the card changes them too");
        AddRow("Widget cards", WidgetCardsLabel(s), "\uE8A9", click: () => _ = ChooseWidgetCardsAsync(),
            subtitle: "Which cards the widget shows below Power: the game, live stats, the ROG Ally and quick toggles");
        AddRow("Widget card order", null, "\uE8CB", click: () => Host.Push(new WidgetOrderScreen()),
            subtitle: "Put the cards in the order you like: Power, Live, ROG Ally, Launch, Favorites and the rest");
        AddRow("Close game in the widget", OnOff(s.WidgetCloseGame), "\uE711", click: () => Toggle(() => s.WidgetCloseGame = !s.WidgetCloseGame),
            subtitle: "A Close game button on the widget's game card (press twice)");
        AddRow("Open the widget now", null, "\uE8A7", click: () => Host.OpenGameBarWidget(),
            subtitle: "Opens Game Bar with SquareDeck's widget");

        if (Handheld.IsHandheld)
        {
            AddHeader("Handheld buttons");
            AddRow(Handheld.DisplayName + " Specific Settings", null, Ui.HandheldGlyph, click: () => Show("handheld", focusContent: true),
                subtitle: "The device's own buttons, lights, power and controls");
        }
    }

    /// <summary>Power and performance: TDP control for AMD handhelds, and the launcher's own Performance mode.</summary>
    private void BuildApps(Settings s)
    {
        AddHeader("Apps on this device");
        AddRow("Installed apps", glyph: "\uE71D", click: () => Host.Push(new InstalledAppsScreen()),
            subtitle: "See every app, and uninstall, modify, repair or reset them");
        AddRow("Apps that start with Windows", glyph: "\uE7E8", click: () => ProcessUtil.Open("ms-settings:startupapps"),
            subtitle: "Opens Windows Settings");
        AddRow("Default apps", glyph: "\uE7AC", click: () => ProcessUtil.Open("ms-settings:defaultapps"),
            subtitle: "Which app opens each kind of file and link (opens Windows Settings)");
        AddRow("Optional features", glyph: "\uE8F1", click: () => ProcessUtil.Open("ms-settings:optionalfeatures"),
            subtitle: "Opens Windows Settings");
    }

    private void BuildPower(Settings s)
    {
        var chip = TdpControl.Chip;
        // What's inside and how busy it is, live.
        AddHeader("This device");
        Rows.Children.Add(new HardwarePanel());

        AddHeader("Performance Boost");
        AddRow("Performance Boost", OnOff(s.PerformanceBoost), "\uE945",
            click: () => Toggle(() => s.PerformanceBoost = !s.PerformanceBoost),
            subtitle: "Frees memory used by other programs just before a game starts, with an animation");
        string animation = s.BoostAnimation == "random" ? "Surprise me" : BoostScreen.Styles.FirstOrDefault(x => x.Id == s.BoostAnimation).Name ?? "Pulse rings";
        AddRow("Animation", animation, "\uE768", click: ChooseBoostAnimation);
        AddRow("Vibration with the animation", OnOff(s.BoostRumble), "\uE7FC",
            click: () => Toggle(() => s.BoostRumble = !s.BoostRumble),
            subtitle: s.RumbleStrength > 0 ? "Each animation has its own pattern, timed to it" : "Turn on vibration in Controller settings to feel it");
        AddRow("Try it", glyph: "\uE768", click: () => Host.Push(new BoostScreen(null, s.BoostAnimation, s.BoostRumble, preview: true)),
            subtitle: "Plays the animation without freeing anything");
        AddRow("Auto TDP learns each game", OnOff(s.AutoTdpLearn), "\uE945", click: () =>
        {
            s.AutoTdpLearn = !s.AutoTdpLearn;
            s.Save();
            Rebuild();
        }, subtitle: "Auto TDP remembers the power that held each game's frame rate, and starts there next time");
        // SquareDeck's own lighter mode (it was in Power and performance, now gone).
        AddRow("SquareDeck performance mode", Perf.Label(s.PerformanceMode), "\uEC4A", click: () =>
        {
            // Off -> on battery only -> always -> off
            s.PerformanceMode = s.PerformanceMode switch { "off" => "battery", "battery" => "on", _ => "off" };
            s.Save();
            Host.ApplyPerformance();
            Rebuild();
        }, subtitle: Perf.Active ? "On now: lighter effects to save battery and graphics power" : "Uses less graphics power and battery");
        AddNote("Turns off drop shadows, glows and live blurs (artwork is softened a cheaper way), the pulsing highlight and " +
                "animated covers, and draws animations at 30 frames a second (from the next start). While a game runs and " +
                "SquareDeck is in the background, it always stops drawing and gives the game its CPU and graphics time.");
        AddHeader("NPU frame generation");
        AddRow("NPU frame generation", OnOff(s.FrameGen), "\uE916", click: () => _ = ToggleFrameGenAsync(),
            subtitle: "Extra frames between the game's own, worked out on the AMD NPU so the graphics keep their power for the game. For every game; a game's profile can turn it on or off just for itself");
        if (s.FrameGen || FrameGen.Installed)
        {
            AddRow("Frames", FrameGen.ModeName(s.FrameGenMode), "\uE9E9",
                click: () => Pick("Frames", FrameGen.Modes.Select(m => (m.Id, m.Name, "")).ToArray(), id => s.FrameGenMode = id),
                subtitle: "2X shows one extra frame for each of the game's, up to 120 FPS. Best when the game itself runs at 30 FPS or more");
            AddRow("Frame generation's own counter", OnOff(s.FrameGenCounter), "\uE9D9", click: () => Toggle(() => s.FrameGenCounter = !s.FrameGenCounter),
                subtitle: "The game's frames in white and what you see in green, at the top left. SquareDeck's performance overlay only counts the game's own");
            AddRow("Frame time graph", OnOff(s.FrameGenGraph), "\uE9D2", click: () => Toggle(() => s.FrameGenGraph = !s.FrameGenGraph));
            if (FrameGen.Problem is string why) AddNote("Frame generation didn't run last time: " + why + ".");
            AddNote("Play in borderless or windowed mode. While playing, hold View and press the right stick to turn it off and on. Don't use it together with AMD Fluid Motion Frames. " +
                    "Games where SquareDeck finds Easy Anti-Cheat or BattlEye are left out unless you turn it on in the game's own profile; other anti-cheats aren't recognized, so turn it off for those games yourself.");
            if (FrameGen.InstalledVersion is { } version)
            {
                AddRow("Check for a newer Ally FrameGen", null, "\uE895", click: () => _ = CheckFrameGenAsync(),
                    subtitle: s.AutoUpdateCheck ? "Also looked for every 12 hours. A notification says when there's one" : "SquareDeck only looks by itself with \u201CCheck for updates automatically\u201D on");
                AddRow("Remove Ally FrameGen", Loc.F("Version {0}", version), "\uE74D", click: () => _ = RemoveFrameGenAsync(), subtitle: "By sdil87, MIT license. Deletes it from this PC and turns this off");
            }
        }
        AddHeader("Game profiles");
        AddRow("Export all game profiles", null, "\uEDE1", click: () => _ = ProfileShareUi.ExportAllAsync(Host),
            subtitle: "Every game's own settings in one file, to keep, share or use on another device. Launch options and scripts aren't included");
        AddRow("Import game profiles", null, "\uE8B5", click: () => _ = ProfileShareUi.ImportAllAsync(Host),
            subtitle: "From a .sdprofile file, each for the same game in your library. One game's profile can also be saved and used on its own Game profile page");
        AddHeader("Performance overlay");
        AddRow("Performance overlay", OnOff(s.OsdEnabled), "\uE9D9",
            click: () =>
            {
                Toggle(() => s.OsdEnabled = !s.OsdEnabled);
                // Turned on with the frame counter still to set up: offered there and then, so FPS isn't left at "n/a".
                if (s.OsdEnabled && !FrameCounter.Ready) _ = SetUpFrameCounterAsync(ask: true);
            },
            subtitle: "FPS, CPU and GPU use, CPU speed, memory, TDP and battery, floating over your games");
        if (s.OsdEnabled)
        {
            // 10.1.0: right under the switch while it's still to do (it was at the bottom of the page, easy to miss:
            // the overlay just said "n/a" for FPS).
            if (!FrameCounter.Ready)
                AddRow("Set up the frame counter", "Set up", "\uE7EF", click: () => _ = SetUpFrameCounterAsync(ask: false),
                    subtitle: "FPS says n/a until this is done, once. Windows only lets an administrator count a game's frames, so this adds a Windows task that lets SquareDeck do it (one administrator prompt)");
            string Name<T>(IEnumerable<T> list, Func<T, string> id, Func<T, string> name, string current) => list.Where(x => id(x) == current).Select(name).FirstOrDefault() ?? name(list.First());
            AddRow("Show it", s.OsdWhen == "always" ? "All the time" : "In full-screen games", "\uE7FC",
                click: () => Toggle(() => s.OsdWhen = s.OsdWhen == "always" ? "games" : "always"),
                subtitle: "In games means whenever a program other than SquareDeck fills the screen");
            AddRow("Details", Name(PerfOverlay.Details, d => d.Id, d => d.Name, s.OsdDetail), "\uE8FD",
                click: () => Pick("Overlay details", PerfOverlay.Details.Select(d => (d.Id, d.Name, d.About)).ToArray(), id => s.OsdDetail = id),
                subtitle: PerfOverlay.Details.FirstOrDefault(d => d.Id == s.OsdDetail).About ?? "");
            if (s.OsdDetail == "custom")
            {
                var chosen = (s.OsdItems ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries).ToHashSet();
                if (chosen.Count == 0) chosen = new() { "fps", "cpu", "gpu", "battery" };
                AddRow("Readings", chosen.Count + " of " + PerfOverlay.Readings.Length, "\uE762", click: () => _ = PickReadingsAsync(),
                    subtitle: string.Join(", ", PerfOverlay.Readings.Where(x => chosen.Contains(x.Id)).Select(x => x.Name)));
            }
            AddRow("Readings look", Name(PerfOverlay.Meters, d => d.Id, d => d.Name, s.OsdMeters), "\uE9D2",
                click: () => Pick("How readings look", PerfOverlay.Meters.Select(d => (d.Id, d.Name, d.About)).ToArray(), id => s.OsdMeters = id),
                subtitle: PerfOverlay.Meters.FirstOrDefault(d => d.Id == s.OsdMeters).About ?? "Just the values");
            AddRow("Layout", Name(PerfOverlay.Layouts, d => d.Id, d => d.Name, s.OsdLayout), "\uE8A9",
                click: () => Pick("Overlay layout", PerfOverlay.Layouts.Select(d => (d.Id, d.Name, d.About)).ToArray(), id => s.OsdLayout = id));
            AddRow("Style", Name(PerfOverlay.Looks, d => d.Id, d => d.Name, s.OsdStyle), "\uE790",
                click: () => Pick("Overlay style", PerfOverlay.Looks.Select(d => (d.Id, d.Name, "")).ToArray(), id => s.OsdStyle = id));
            AddRow("Shape", Name(PerfOverlay.Shapes, d => d.Id, d => d.Name, s.OsdShape), "\uE7C9",
                click: () => Pick("Overlay shape", PerfOverlay.Shapes.Select(d => (d.Id, d.Name, "")).ToArray(), id => s.OsdShape = id));
            AddRow("Colors by load", OnOff(s.OsdColors), "\uE7E6", click: () => Toggle(() => s.OsdColors = !s.OsdColors),
                subtitle: "Green, amber and red as the frame rate drops or the chip works harder");
            AddRow("Position", Name(PerfOverlay.Positions, d => d.Id, d => d.Name, s.OsdPosition), "\uE8A0",
                click: () => Pick("Overlay position", PerfOverlay.Positions.Select(d => (d.Id, d.Name, "")).ToArray(), id => s.OsdPosition = id));
            AddRow("Size", Name(PerfOverlay.Sizes, d => d.Id, d => d.Name, s.OsdSize), "\uE8E8",
                click: () => Toggle(() => s.OsdSize = s.OsdSize switch { "small" => "medium", "medium" => "large", _ => "small" }));
            AddRow("Opacity", $"{Math.Clamp(s.OsdOpacity, 30, 100)}%", "\uE706",
                click: () => Toggle(() => s.OsdOpacity = s.OsdOpacity >= 100 ? 40 : Math.Min(100, s.OsdOpacity + 10)));
            if (FrameCounter.Ready)
            {
                if (FrameCounter.Problem is string problem)
                    AddNote("FPS isn't showing: " + problem + ". SquareDeck tries again every 10 seconds.");
                if (FrameCounter.SetUp)
                    AddRow("Frame counter", "Set up", "\uE73E", click: async () =>
                    {
                        if (await Host.AskAsync("Remove the frame counter's task?", "FPS goes blank until it's set up again. Windows asks an administrator.", "Remove", "Cancel") != 0) return;
                        string? error = null;
                        await Host.RunBusyAsync("Removing the frame counter's task", async () => error = await FrameCounter.RemoveAsync());
                        if (error != null) await Host.AskAsync("Frame counter", error, "OK");
                        Rebuild();
                    }, subtitle: "SquareDeck counts frames itself, from Windows' own graphics events. Select to remove its Windows task");
            }
            AddNote("FPS is counted by SquareDeck itself, from the same Windows events Xbox Game Bar's counter reads: nothing else to install. Everything else in the overlay works without it.");
            AddNote("The overlay shows over borderless and windowed games. Games in exclusive full-screen mode draw over everything, so switch them to borderless to see it.");
        }
        // TDP and processor tuning: on a handheld they live in its own section of Settings, so there is one place for them.
        // 9.2.0: Processor power and Processor are no longer in Gaming; they're in the handheld's own section only.


    }

    private async Task ToggleFrameGenAsync()
    {
        var s = Host.Settings;
        if (!s.FrameGen && !await Host.EnsureFrameGenAsync()) return;
        Toggle(() => s.FrameGen = !s.FrameGen);
    }

    private async Task CheckFrameGenAsync()
    {
        if (await Host.OfferFrameGenUpdateAsync()) Rebuild();
    }

    private async Task RemoveFrameGenAsync()
    {
        if (await Host.AskAsync("Remove Ally FrameGen?", "Frame generation is turned off in Settings. Games with it on in their profile go without it until it's downloaded again.", "Remove", "Cancel") != 0) return;
        Host.Settings.FrameGen = false;
        Host.Settings.Save();
        string? error = null;
        await Host.RunBusyAsync("Removing Ally FrameGen", async () => error = await FrameGen.RemoveAsync());
        if (error != null) await Host.AskAsync("Couldn't remove Ally FrameGen", error, "OK");
        Rebuild();
    }

    /// <summary>
    /// The frame counter's one-time setup (one administrator prompt), from its row or offered as the overlay is turned
    /// on. Says how it went.
    /// </summary>
    private async Task SetUpFrameCounterAsync(bool ask)
    {
        if (ask && await Task.Run(FrameCounter.FindTask)) { Rebuild(); return; } // it was set up already
        if (ask && await Host.AskAsync("One more step for FPS",
                "Windows only lets an administrator count a game's frames. Set that up now? Windows asks once, and after that the overlay shows FPS by itself. " +
                "Until it's done FPS says n/a; everything else in the overlay works.", "Set up now", "Later") != 0) return;
        string? error = null;
        await Host.RunBusyAsync("Setting up the frame counter", async () => error = await FrameCounter.SetUpAsync());
        await Host.AskAsync("Frame counter", error == null
            ? "Done. The overlay shows FPS from now on, with no more questions from Windows."
            : "It didn't work: " + error, "OK");
        Rebuild();
    }

    /// <summary>
    /// Processor power: the TDP limit (and its helper) and the Ryzen tuning. In the handheld's own section on a handheld,
    /// in Power and performance on any other PC; never in both.
    /// </summary>
    private void BuildTdp(Settings s, bool handheld = false, Action? first = null)
    {
        var chip = TdpControl.Chip;
        // In the handheld's own section the groups read as Performance, Processor tuning and Advanced; the device's own
        // power mode (from <paramref name="first"/>) leads the Performance group.
        AddHeader(handheld ? "Performance" : "Processor power (TDP)");
        first?.Invoke();
        if (chip == null)
        {
            AddNote("TDP control works with AMD and Intel processors. This PC has " +
                    (TdpControl.CpuName.Length > 0 ? TdpControl.CpuName : "a processor SquareDeck couldn't identify") + ".");
        }
        else if (!TdpControl.CanApply)
        {
            AddNote(chip.Name + ". " + chip.Note);
            if (TdpControl.IsIntel)
                AddNote("SquareDeck sets power limits on the ROG Ally family's AMD processors; Intel processors aren't supported.");
            if (!TdpControl.IsIntel)
            {
                AddRow("Set up TDP control", "Not set up", "\uE896", click: SetUpTdp,
                    subtitle: TdpControl.HasBundled ? "Installs RyzenAdj, which comes with SquareDeck (one Windows permission prompt)"
                                                    : "Downloads RyzenAdj from GitHub and installs it (one Windows permission prompt)");
                AddNote("Setting the power limit needs administrator rights. Setup installs RyzenAdj (an open-source tool, " +
                            "github.com/FlyGoat/RyzenAdj) into Program Files and adds a background task, \"SquareDeck\\ApplyTdp\", " +
                            "that applies your limits without asking each time. You can remove both here later.");
            }
        }
        else
        {
            AddRow("TDP control", OnOff(s.TdpEnabled), "\uEC4A", click: () =>
            {
                s.TdpEnabled = !s.TdpEnabled;
                SaveTdp();
            }, subtitle: s.TdpEnabled ? (TdpControl.LastResult.Length > 0 ? TdpControl.LastResult : chip.Name) : chip.Name);
            AddTdpMethodRow(s);
            if (s.TdpEnabled)
            {
                AddRow("TDP limit", TdpControl.Clamp(s.TdpWatts) + " W", "\uE945", click: () => _ = PickWattsAsync("TDP limit",
                    "The processor's power limit. Lower lasts longer on battery and runs cooler; higher runs games faster.",
                    s.TdpWatts, w => { s.TdpWatts = w; SaveTdp(); }));
                AddRow("Quick presets", null, "\uE9E9", click: () => _ = TdpPresetAsync(s));
                AddRow("Different limit when plugged in", s.TdpPluggedWatts > 0 ? TdpControl.Clamp(s.TdpPluggedWatts) + " W" : "Same", "\uEBB5", click: async () =>
                {
                    int choice = await Host.AskAsync("When plugged in", "Use a different limit while the charger is connected?", "Same as on battery", "Choose a limit…");
                    if (choice == 0) { s.TdpPluggedWatts = 0; SaveTdp(); }
                    else if (choice == 1)
                        await PickWattsAsync("TDP when plugged in", "Used while the charger is connected.",
                            s.TdpPluggedWatts > 0 ? s.TdpPluggedWatts : chip.Max, w => { s.TdpPluggedWatts = w; SaveTdp(); });
                });
                AddRow("Temperature limit", s.TdpTempLimit > 0 ? s.TdpTempLimit + " °C" : "Device default", "\uE9CA", click: async () =>
                {
                    int[] temps = { 0, 80, 85, 90, 95 };
                    int choice = await Host.AskAsync("Temperature limit", "The processor slows down before it gets hotter than this. Lower is cooler and quieter.",
                        temps.Select(t => t == 0 ? "Device default" : t + " °C").ToArray());
                    if (choice < 0) return;
                    s.TdpTempLimit = temps[choice];
                    SaveTdp();
                });
                AddRow("Boost window", s.TdpBoostWindow == "short" ? "Short bursts" : "Off", "\uE9F5", click: () =>
                {
                    s.TdpBoostWindow = s.TdpBoostWindow == "short" ? "off" : "short";
                    SaveTdp();
                }, subtitle: s.TdpBoostWindow == "short"
                    ? $"Up to {TdpControl.BoostLimits(TdpControl.Clamp(s.TdpWatts)).Fast} W for a few seconds, then back to the limit (recommended)"
                    : "The limit holds all the time, with no bursts above it: menus and loading can feel sluggish at lower limits");
                AddRow("Power profile", s.RyzenProfile switch { "saving" => "Power saving", "performance" => "Maximum performance", _ => "Device default" }, "\uE83F",
                    click: async () =>
                    {
                        string[] ids = { "", "saving", "performance" };
                        int choice = await Host.AskAsync("Power profile",
                            "AMD's own tuning for Ryzen Z1 and Z2 chips, on top of the limit. Power saving keeps clocks lower when there's little to do; " +
                            "maximum performance holds them high (more heat and fan).",
                            "Device default", "Power saving", "Maximum performance");
                        if (choice < 0) return;
                        s.RyzenProfile = ids[choice];
                        SaveTdp();
                    }, subtitle: TdpControl.HelperNeedsUpdate ? "Needs the TDP helper updated (below)" : "AMD's power saving or maximum performance tuning");
            }
        }

        AddHeader(handheld ? "Processor tuning" : "Processor (Ryzen Z1 / Z2)");
        AddRow("CPU boost", OnOff(s.CpuBoost), "\uE9F5", click: () => { s.CpuBoost = !s.CpuBoost; SaveTdp(); },
            subtitle: "Short bursts above the base speed. Off saves battery and heat; most games barely notice");
        AddRow("Maximum CPU speed", s.MaxCpu >= 100 ? "No limit" : s.MaxCpu + "%", "\uEC48", click: async () =>
        {
            int[] caps = { 100, 90, 80, 70, 60, 50 };
            int choice = await Host.AskAsync("Maximum CPU speed", "Caps how fast the processor may run. Leaves more of the power limit for graphics.",
                caps.Select(c => c >= 100 ? "No limit" : c + "%").ToArray());
            if (choice < 0) return;
            s.MaxCpu = caps[choice];
            SaveTdp();
        });
        AddRow("Energy preference", s.CpuEpp < 0 ? "Windows default" : s.CpuEpp switch { <= 10 => "Performance", <= 40 => "Balanced performance", <= 70 => "Balanced saving", _ => "Power saving" }, "\uEBB4",
            click: async () =>
            {
                int[] values = { -1, 0, 33, 60, 85 };
                int choice = await Host.AskAsync("Energy preference",
                    "How eagerly the processor speeds up (EPP). Saving waits a little longer before clocking up, which helps battery in lighter games.",
                    "Windows default", "Performance", "Balanced performance", "Balanced saving", "Power saving");
                if (choice < 0) return;
                s.CpuEpp = values[choice];
                SaveTdp();
            });
        AddRow("CPU cores in use", s.CpuCores >= 100 ? "All" : s.CpuCores + "%", "\uE964", click: async () =>
        {
            int[] shares = { 100, 75, 50, 25 };
            int choice = await Host.AskAsync("CPU cores in use",
                "Windows parks the rest. On a Z1 Extreme or Z2 Extreme (8 cores), half is plenty for older and indie games and saves battery. " +
                "Demanding games want all of them.",
                shares.Select(c => c >= 100 ? "All cores" : c + "% of the cores").ToArray());
            if (choice < 0) return;
            s.CpuCores = shares[choice];
            SaveTdp();
        });
        AddRow("Windows power mode", TdpControl.PowerModeName(s.WindowsPowerMode), "\uE83F", click: async () =>
        {
            var modes = TdpControl.WindowsPowerModes;
            int choice = await Host.AskAsync("Windows power mode", "The same as Settings > System > Power in Windows (used with the Balanced power plan).",
                modes.Select(m => m.Name).ToArray());
            if (choice < 0) return;
            s.WindowsPowerMode = modes[choice].Id;
            SaveTdp();
        });
        AddNote("Games can have their own TDP, CPU boost, speed and power mode: open a game's options (Y) > Game profile. " +
                "The TDP can also be changed while playing from the Guide menu or Quick settings, until the game closes.");

        if (!handheld) BuildTdpHelper(s, "TDP helper");
    }

    /// <summary>The TDP helper (RyzenAdj): set it up too, keep re-applying, update or remove it. Under <paramref name="header"/>, if given.</summary>
    private void BuildTdpHelper(Settings s, string? header)
    {
        var chip = TdpControl.Chip;
        if (!TdpControl.Installed && TdpControl.Method == "asus" && !TdpControl.IsIntel && chip != null)
        {
            if (header != null) AddHeader(header);
            AddRow("Set up RyzenAdj too", "Optional", "\uE896", click: SetUpTdp,
                subtitle: "Not needed on this device. Adds the temperature limit and power profile, which the firmware can't set");
        }
        if (TdpControl.Installed)
        {
            if (header != null) AddHeader(header);
            AddRow("Keep re-applying", OnOff(s.TdpReapply), "\uE72C", click: () => { s.TdpReapply = !s.TdpReapply; SaveTdp(); },
                subtitle: "Every 15 seconds, in case Armoury Crate puts its own limit back");
            AddRow("Apply now", TdpControl.LastResult, "\uE768", click: async () => { await TdpControl.ApplyAsync(); Rebuild(); });
            if (TdpControl.HelperNeedsUpdate)
                AddRow("Update the TDP helper", "Needed for the power profile", "\uE895", click: SetUpTdp,
                    subtitle: "Reinstalls RyzenAdj and its task with this version's script (one Windows permission prompt)");
            AddRow("Remove TDP control", null, "\uE74D", click: async () =>
            {
                if (await Host.AskAsync("Remove TDP control?", "This removes RyzenAdj and the background task. The current limit stays until the device restarts or its own software changes it.", "Remove", "Cancel") != 0) return;
                var error = await TdpControl.UninstallAsync();
                if (error != null) await Host.AskAsync("Couldn't remove everything", error, "OK");
                s.TdpEnabled = false;
                s.Save();
                Rebuild();
            });
        }
    }

    /// <summary>"How the limit is set": a choice when there's more than one way on this PC.</summary>
    private void AddTdpMethodRow(Settings s)
    {
        var methods = TdpControl.AvailableMethods;
        if (methods.Count == 0) return;
        string now = TdpControl.Method;
        string about = now switch
        {
            "asus" => "Through the Ally's firmware, like Armoury Crate (no helper needed)",
            _ => "Through the RyzenAdj helper"
        };
        AddRow("How the limit is set", TdpControl.MethodName(now), "\uE950", click: async () =>
        {
            if (methods.Count < 2)
            {
                await Host.AskAsync("How the limit is set", about + ". It's the only way set up on this device.", "OK");
                return;
            }
            int choice = await Host.AskAsync("How the limit is set", null, methods.Select(TdpControl.MethodName).ToArray());
            if (choice < 0) return;
            s.TdpMethod = methods[choice];
            SaveTdp();
        }, subtitle: about);
    }

    /// <summary>The first place in Game Bar's compact row, taken or given back (one administrator prompt).</summary>
    private async Task ToggleWidgetFirstAsync(bool on)
    {
        var s = Host.Settings;
        string? problem = null;
        await Host.RunBusyAsync(on ? "Putting SquareDeck first in Game Bar" : "Putting the first widget back", async () => problem = await GameBarFirst.SetAsync(s, on));
        if (problem != null) { await Host.AskAsync("Couldn't change the first widget", problem, "OK"); return; }
        s.WidgetFirst = on;
        s.WidgetFirstTried = true;
        s.Save();
        Build();
        await Host.AskAsync(on ? "SquareDeck is the first widget" : "The first widget is back as it was",
            "Game Bar was closed so it picks this up. Open it again with Win + G or the Xbox button.", "OK");
    }

    /// <summary>Which tab the in-game menu opens on.</summary>
    private async Task MenuStartAsync()
    {
        var s = Host.Settings;
        var shown = QuickMenuTabs.Order(s).Where(k => QuickMenuTabs.Shown(s, k)).Select(QuickMenuTabs.Of).ToList();
        var choices = shown.Select(t => (t.Name, t.Glyph)).Append(("Where you left it", "\uE81C")).ToArray();
        int pick = await Host.AskWithIconsAsync("The in-game menu opens on", null, choices);
        if (pick < 0) return;
        s.QuickMenuStart = pick < shown.Count ? shown[pick].Key : "last";
        s.Save();
        Rebuild();
    }
}
