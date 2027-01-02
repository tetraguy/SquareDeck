using System.IO;
using System.Text.Json;

namespace SquareDeck.Services;

/// <summary>User settings, stored in %LOCALAPPDATA%\SquareDeck\settings.json.</summary>
public sealed class Settings
{
    /// <summary>Key used until the user saves a different one in Settings.</summary>
    private const string DefaultApiKey = "92f04a765a92a367d9135cec7b563540";

    public string SteamGridDbApiKey { get; set; } = DefaultApiKey;
    /// <summary>Kept so settings saved by older versions still load; see <see cref="ThemeMode"/>.</summary>
    public bool DarkTheme { get; set; }

    /// <summary>"light", "dark" or "system" (follow the Windows app theme).</summary>
    public string? ThemeMode { get; set; }

    /// <summary>Highlight / title color as #RRGGBB, "system" to follow the Windows accent color, or empty for the theme's own.</summary>
    public string AccentColor { get; set; } = "";
    public string Language { get; set; } = "";              // "" follows Windows; otherwise a Loc.Languages code

    /// <summary>Highlight effect id ("" for none), its colors ("palette:id" or "#hex,#hex,…"), speed and glow.</summary>
    public string? HighlightEffect { get; set; } = HighlightEffects.SwitchEffect;
    public string? HighlightColors { get; set; } = HighlightEffects.SwitchColors;
    public string? HighlightSpeed { get; set; } = "normal";
    public string? HighlightGlow { get; set; } = "style";

    /// <summary>Short controller rumble each time a tile is highlighted.</summary>
    public bool Vibration { get; set; }

    public bool UiSounds { get; set; }

    /// <summary>"preset:N" for a built-in picture, or the path of a custom image.</summary>
    public string Avatar { get; set; } = "preset:0";
    /// <summary>Its shape on Home: an id from AvatarShapes.All.</summary>
    public string AvatarShape { get; set; } = "round";

    /// <summary>Blurred artwork of the highlighted game behind the home row. On to start with, the Switch style included (10.8.3).</summary>
    public bool HeroBackgrounds { get; set; } = true;
    /// <summary>10.8.3: the Switch style got the artwork behind Home switched on once (it used to start without it).</summary>
    public bool HeroOnSwitch1083 { get; set; }
    /// <summary>"Customize the hero artwork" (HeroLook): the choices below are used instead of the style's or layout's own look.</summary>
    public bool HeroCustom { get; set; }
    public string HeroShape { get; set; } = "banner";   // an id from HeroLook.Shapes: its aspect ratio
    public int HeroSize { get; set; } = 100;            // percent of the largest that shape can be
    public string HeroSpot { get; set; } = "top";       // where it sits (HeroLook.Spots)
    public string HeroPart { get; set; } = "middle";    // which part of the picture is kept: left, middle or right
    public string HeroFade { get; set; } = "bottom";    // which edges fade out (HeroLook.Fades)
    public int HeroFadeSize { get; set; } = 30;         // how far in, percent
    public int HeroCorners { get; set; }                // corner radius
    public int HeroSoftness { get; set; } = -1;         // blur (-1: the style's)
    public int HeroStrength { get; set; } = -1;         // percent (-1: the style's)
    /// <summary>10.6.2: the artwork behind Home slowly zooms in, as in Steam Big Picture. Off to start with.</summary>
    public bool HeroZoom { get; set; }

    /// <summary>8.5.29: the hero background set once to off for the Switch style, its default.</summary>
    public bool HeroOff8529 { get; set; }
    public bool CloudIntro8533 { get; set; }
    public bool BrowserKeep8539 { get; set; }

    // Explorer: folders pinned to its sidebar, grid or list, sort order, and hidden files.
    public List<string> ExplorerPins { get; set; } = new();
    public List<FtpServer> FtpServers { get; set; } = new();
    public string ExplorerView { get; set; } = "grid";
    public bool WelcomeMessage { get; set; } = true;
    /// <summary>9.2.7: open on the same Home tab, game and page as when SquareDeck was closed.</summary>
    public bool ResumeSpot { get; set; } = true;
    public bool SteamArtworkFirst { get; set; }              // set once SteamGridDB copies of Steam's own art were let go (6.3)
    public bool ShowHowLongToBeat { get; set; } = true;       // game pages: HowLongToBeat times (kept in hltb.json)
    public bool ShowPlayerStats { get; set; } = true;                 // game pages: players now, peaks, owners, monthly players, review history
    public bool ShowClock { get; set; } = true;
    public int WallpaperBlur { get; set; }                  // still wallpaper blur radius (same levels as the moving background)
    public string UiFont { get; set; } = "style";           // app-wide font, or "style" for the UI style's own
    public string TileArt { get; set; } = "style";          // home row art: style | square | tall | wide
    public string TileSize { get; set; } = "style";         // home row size: style | small | medium | large | custom (10.6.0: "style" is small, standard in Big Picture)
    /// <summary>9.1.1: Game art size > Custom, in percent of the standard size (60 to 150).</summary>
    public int TileSizeCustom { get; set; } = 100;
    /// <summary>10.7.0: a game art size still on the old default (Medium) was moved to Default once.</summary>
    public bool TileSizeDefault1070 { get; set; }
    // The choices of home button style, button shelf and footer were removed in 6.4.1 (theming is being rebuilt).
    // Kept so older settings files load; always "style" (the UI style's own) and no longer read.
    public string NavButtonStyle { get; set; } = "style";
    public string FooterStyle { get; set; } = "style";
    public string DockStyle { get; set; } = "style";
    public string LockScreenSource { get; set; } = "";       // the picture SquareDeck last put on the Windows lock screen
    // The performance overlay (Power and performance)
    public bool OsdEnabled { get; set; }
    /// <summary>Lets SquareDeck's Xbox Game Bar widget connect (TDP, stats and quick toggles from Game Bar).</summary>
    public bool GameBarWidget { get; set; } = true;
    /// <summary>The widget package version SquareDeck last tried to install by itself (so a declined prompt isn't repeated).</summary>
    public string WidgetInstallTried { get; set; } = "";
    /// <summary>SquareDeck's widget first in Game Bar's compact row: null follows Armoury Crate (first only when it isn't installed).</summary>
    public bool? WidgetFirst { get; set; }
    /// <summary>The widget Windows named there before SquareDeck's (the device maker's), put back when this is turned off.</summary>
    public string WidgetFirstPrevious { get; set; } = "";
    /// <summary>SquareDeck offered once to take the first place by itself.</summary>
    public bool WidgetFirstTried { get; set; }
    /// <summary>"Don't ask again" on the start-up offer to install the Game Bar widget.</summary>
    public bool WidgetPromptIgnored { get; set; }
    /// <summary>The Game Bar widget's colors: "squaredeck" (teal), "style" (the UI style's highlight color) or "game" (the running game's art).</summary>
    public string? WidgetTheme { get; set; } = "squaredeck";
    /// <summary>The widget's background: squaredeck, glass, oled, accent, aurora, sunset or game (the running game's art).</summary>
    public string WidgetBackground { get; set; } = "squaredeck";
    /// <summary>The widget's quick settings that show, in order (null: all of them). Changed from the widget's Edit button or Settings.</summary>
    public List<string>? WidgetQuick { get; set; }
    /// <summary>9.0.16: the order of the round buttons under the games, by id (null: as they come). See MainWindow.HomeButtonIds.</summary>
    public List<string>? HomeButtonOrder { get; set; }
    /// <summary>Every quick setting the widget has (id, name), in its own order.</summary>
    public static readonly (string Id, string Name)[] WidgetQuickTiles =
    {
        ("perf", "Overlay"), ("refresh", "Refresh rate"), ("nightlight", "Night light"), ("hdr", "HDR"), ("dnd", "Do not disturb"),
        ("playpause", "Play / pause"), ("wifi", "Wi-Fi"), ("bluetooth", "Bluetooth"), ("keyboard", "Keyboard"), ("taskmanager", "Task Manager"),
        ("amdoverlay", "AMD overlay"), ("screenoff", "Screen off"), ("mic", "Microphone"), ("desktop", "Show desktop"), ("amdmetrics", "AMD metrics"),
        ("cpuboost", "CPU boost"), ("ris", "Image sharpening"), ("chill", "Radeon Chill"), ("ledlevel", "LED brightness"),
        ("airplane", "Airplane mode"),
    };
    /// <summary>The widget's cards that show, in order (Power always shows).</summary>
    public List<string>? WidgetSections { get; set; } = new(WidgetSectionIds);
    public static readonly string[] WidgetSectionIds = { "game", "record", "live", "ally", "launch", "favorites", "resume", "quick" };
    public bool WidgetCards917 { get; set; } // 9.0.17: Launch and Favorites joined the cards that can be hidden (on to start with)
    /// <summary>The widget's Close game button (two presses) on the game card.</summary>
    public bool WidgetCloseGame { get; set; } = true;
    public string OsdWhen { get; set; } = "games";        // games (full-screen programs) | always
    public string OsdPosition { get; set; } = "top-left";
    public string OsdLayout { get; set; } = "row";         // row | column | tiles
    public string OsdDetail { get; set; } = "standard";    // minimal | standard | full
    public string OsdStyle { get; set; } = "dark";         // dark | glass | text | neon | accent | retro
    public string OsdSize { get; set; } = "medium";
    public string OsdItems { get; set; } = "";            // Details > Custom: the readings, comma-separated (PerfOverlay.Readings)
    public string OsdMeters { get; set; } = "numbers";    // numbers | bars | rings | blocks
    public string OsdShape { get; set; } = "rounded";     // rounded | square | pill
    public bool OsdColors { get; set; } = true;           // green / amber / red by how hard something works
    public int OsdOpacity { get; set; } = 90;          // "Good morning, Richy" by the profile picture at startup
    public List<string> CloudServices { get; set; } = new(); // cloud gaming services shown on the Stores page (xcloud, geforcenow, luna, antstream)
    public string CloudCorner { get; set; } = "top-right";
    /// <summary>Controller buttons held to leave a cloud game (an id from CloudGameScreen.LeaveButtons).</summary>
    public string CloudLeaveButtons { get; set; } = "view+start";
    /// <summary>How long they're held, in seconds.</summary>
    public double CloudLeaveHold { get; set; } = 1.5;
    /// <summary>Keyboard shortcut that leaves a cloud game (an id from CloudGameScreen.LeaveKeys).</summary>
    public string CloudLeaveKey { get; set; } = "ctrl+shift+q";
    public string CloudIntro { get; set; } = "switch2";     // switch2 | skyrise | storm | beam | random | none    // where the little exit button sits during a cloud game
    public string LibraryLayout { get; set; } = "sidebar"; // Game library: sidebar, compact, large, list, shelves or spotlight
    public string LibraryView { get; set; } = "square"; // Game library: square covers, tall "grid" art, or wide "header" capsules
    public string ExplorerSort { get; set; } = "name";
    public bool ExplorerSortDescending { get; set; }
    public bool ExplorerShowHidden { get; set; }
    /// <summary>The features that left Experimental in 7.2 have been turned on once (those meant to be on by default).</summary>
    public bool LabsGraduated72 { get; set; }
    public bool LabsGraduated818 { get; set; }
    public bool LabsGraduated819 { get; set; }
    public bool LabsGraduated8124 { get; set; }
    public bool LabsGraduated8158 { get; set; }
    public bool SwitchBootOff8541 { get; set; }
    public bool TdpBoost8542 { get; set; }
    public bool ParallaxOff8160 { get; set; }
    public bool LabsGraduated8162 { get; set; }
    public bool OemFooterOff8165 { get; set; }
    public bool LabsGraduated8166 { get; set; }
    public bool LabsGraduated8168 { get; set; }
    public bool LabsGraduatedPcTools { get; set; }
    public bool LabsGraduated85102 { get; set; }
    /// <summary>9.0.20: the companion playground left Experimental (on once, with a switch).</summary>
    public bool LabsGraduated9020 { get; set; }
    public bool QuickResumeOn1001 { get; set; }
    /// <summary>The widget's Quick Resume card was switched on once (it's on by default now).</summary>
    public bool WidgetResumeCardOn { get; set; }
    /// <summary>The widget's TDP look was set to the mini dial once (the default now).</summary>
    public bool WidgetMiniDialOn { get; set; }
    /// <summary>9.2.7: "Trailers in SquareDeck" has been turned on once (it's the default now).</summary>
    public bool TrailersOn927 { get; set; }
    public bool StreamFxOff930 { get; set; }
    /// <summary>10.6.3: the streaming service filters were switched off once more (no filter anywhere until you choose one).</summary>
    public bool StreamFxOff1063 { get; set; }
    public bool NavSwitch2_903 { get; set; }
    public bool PlayerStats913 { get; set; }  // 9.0.13: Player stats on game details is on by default
    /// <summary>Explorer's sidebar is open (L1 or F1 folds it away).</summary>
    public bool ExplorerSidebarOpen { get; set; } = true;

    // Task Manager: the tab it opens on, the sort, and how often it updates (0 = paused).
    public string TaskManagerTab { get; set; } = "Apps";
    public string TaskManagerSort { get; set; } = "memory";
    public int TaskManagerRefreshMs { get; set; } = 1500;

    /// <summary>The last few things searched for (Search everything), newest first.</summary>
    public List<string> RecentSearches { get; set; } = new();

    // ---- TDP control (Settings > Power and performance). See TdpControl.
    public bool TdpEnabled { get; set; }
    /// <summary>The processor power limit, in watts.</summary>
    public int TdpWatts { get; set; } = 15;
    /// <summary>A different limit while plugged in (0 = the same).</summary>
    public int TdpPluggedWatts { get; set; }
    public bool CpuBoost { get; set; } = true;
    /// <summary>Maximum CPU speed as a percentage (100 = no cap).</summary>
    public int MaxCpu { get; set; } = 100;
    /// <summary>Windows' power mode: "", "efficiency", "balanced" or "performance".</summary>
    public string WindowsPowerMode { get; set; } = "";
    /// <summary>Processor temperature limit in °C (0 = the device's own).</summary>
    public int TdpTempLimit { get; set; }

    /// <summary>Boost window: "off" (all three limits equal) or "short" (brief bursts above the limit, like the device's own software).</summary>
    public string TdpBoostWindow { get; set; } = "short";

    /// <summary>RyzenAdj's own power profile: "" (leave), "saving" or "performance".</summary>
    public string RyzenProfile { get; set; } = "";

    /// <summary>Energy preference for the CPU, 0 (performance) to 100 (power saving); -1 leaves Windows' setting.</summary>
    public int CpuEpp { get; set; } = -1;

    /// <summary>Share of CPU cores Windows may use, in percent (100 = all). Fewer cores save battery in light games.</summary>
    public int CpuCores { get; set; } = 100;
    /// <summary>Apply the limit again every few seconds (for devices whose own software puts theirs back).</summary>
    public bool TdpReapply { get; set; }

    /// <summary>Choosing a UI style also brings its wallpaper or moving background, sounds, menu music and colors.</summary>
    public bool StyleMatching { get; set; } = true;

    /// <summary>Performance mode: "off", "battery" (on while unplugged) or "on". See Perf.</summary>
    public string PerformanceMode { get; set; } = "off";

    /// <summary>Web pages saved in the browser's favorites, in order.</summary>
    public List<BrowserFavorite> BrowserFavorites { get; set; } = new();

    /// <summary>Settings' list of sections shrunk to icons only.</summary>
    public bool SettingsNavCollapsed { get; set; }

    /// <summary>The game library's sidebar shrunk to a blade of icons.</summary>
    public bool LibrarySidebarCollapsed { get; set; }

    /// <summary>Moving background: a name from Backgrounds\ (or a video file's full path); empty for none.</summary>
    public string DynamicBackground { get; set; } = "";

    /// <summary>How much the moving background is blurred (blur radius, 0 for none).</summary>
    public int DynamicBlur { get; set; }

    /// <summary>The look chosen in Settings > Themes (see Looks.All). "switch" is the original design.</summary>
    public string LookId { get; set; } = "switch";

    /// <summary>The look of the whole launcher. Only "switch" exists now (see UiStyles.All); kept for the theming rebuild.</summary>
    public string UiStyle { get; set; } = "switch";

    /// <summary>Come back to the front when a game closes.</summary>
    public bool ReturnToLauncher { get; set; } = true;

    /// <summary>Start Steam games from their own program instead of the steam:// link (no Steam launch pop-up).</summary>
    public bool SteamDirectLaunch { get; set; } = true; // 9.4.2: on by default (straight from the game's .exe)
    public bool SteamDirectOn942 { get; set; }

    /// <summary>Guide button (or View+Menu together) brings the launcher to the front from anywhere.</summary>
    public bool GuideSummon { get; set; } = true;

    /// <summary>Show games from Epic, GOG, Xbox, Battle.net and Steam's non-Steam shortcuts.</summary>
    public bool OtherStores { get; set; } = true;

    /// <summary>Other stores left out of the library (ids: epic, gog, battlenet, xbox, steamshortcuts).</summary>
    public List<string> DisabledStores { get; set; } = new();

    /// <summary>Keyboard for typing in SquareDeck: "squaredeck" (built-in, works with a controller) or "windows" (touch keyboard).</summary>
    public string TouchKeyboard { get; set; } = "windows";

    /// <summary>The keyboard was picked by hand (Windows' touch keyboard became the default in 5.9; earlier picks of
    /// SquareDeck's keyboard were the old default, so they're moved over once).</summary>
    public bool KeyboardChosen { get; set; }

    /// <summary>Home background: empty for none, "preset:N" for a built-in one, or an image path.</summary>
    public string Wallpaper { get; set; } = "";

    /// <summary>A color theme for the base colors ("" = the standard grays, "gtavi" = GTA VI). See Theme.Palettes.</summary>
    public string ThemePalette { get; set; } = "steel";

    /// <summary>Set once Steel has been made the Switch style's color theme for someone who had none.</summary>
    public bool SteelDefault { get; set; }
    /// <summary>Set once the Switch 2 gradient highlight has been given to someone already on Switch (7.3.17).</summary>
    public bool SwitchRingDefault { get; set; }

    /// <summary>Corner radius of the game tiles: 0 square, 10 rounded, 22 round.</summary>
    public int TileCorner { get; set; }
    /// <summary>9.4.2: the tile corners chosen in Settings > Themes win over the UI style's own (false = the style's, when it has some).</summary>
    public bool TileCornerOwn { get; set; }

    /// <summary>"classic", "soft", "retro", or "custom" (sound files from <see cref="SoundFolder"/>), or "pack:(folder)".</summary>
    public string SoundSet { get; set; } = "pack:Switch 2 Sounds"; // 9.0.25: the Switch style's own (a new install starts on Switch)
    public bool SwitchSounds925 { get; set; } // 9.0.25: the Switch style's interface sounds became the Switch 2 sounds

    public string SoundFolder { get; set; } = "";

    /// <summary>Large "Continue playing" tile at the start of the home row.</summary>
    public bool ContinueTile { get; set; } = true;
    /// <summary>Home's Favorites button shows your collections instead (the right stick pressed in switches).</summary>
    public bool HomeCollections { get; set; }
    /// <summary>9.0.35: games show their logo (SteamGridDB) in place of their name wherever the name is big (Settings > Themes).</summary>
    public bool GameLogos { get; set; }

    /// <summary>Pop-up when a game you just closed gave you new achievements.</summary>
    public bool AchievementToasts { get; set; } = true;

    /// <summary>Controller rumble strength, 0 (off) to 100. -1 means "not set yet" (older settings files).</summary>
    public int RumbleStrength { get; set; } = -1;
    public bool Rumble917 { get; set; } // 9.0.17: interface rumble on by default
    /// <summary>10.8.1: a vibration strength still on the old default (60%) was lowered to the new one (20%) once.</summary>
    public bool Rumble1081 { get; set; }

    /// <summary>Silence Windows notification pop-ups while a game is running.</summary>
    public bool DoNotDisturb { get; set; }

    /// <summary>Set while we have notification pop-ups switched off, so a crash can't leave them off.</summary>
    public bool ToastsSuppressed { get; set; }

    /// <summary>Folder that receives an automatic backup each time the launcher closes. Empty for none.</summary>
    public string BackupFolder { get; set; } = "";

    /// <summary>Card with session length and achievements when a game closes.</summary>
    public bool SessionSummary { get; set; } = true;

    /// <summary>While a game runs, the summon shortcut opens SquareDeck's Game Bar widget instead of the whole launcher.</summary>
    public bool InGameQuickMenu { get; set; } = true;

    /// <summary>9.0.21: what opens over a game: "widget" (SquareDeck's Xbox Game Bar widget) or "squaredeck" (the quick menu).</summary>
    public string InGameMenu { get; set; } = "widget";
    /// <summary>9.0.21: the quick menu's side: left or right.</summary>
    public string QuickMenuSide { get; set; } = "left";
    /// <summary>9.0.21: the quick menu takes the focus (and so the controller) from the game while it's open.</summary>
    public bool QuickMenuFocus { get; set; } = true;
    /// <summary>10.9.7: the quick menu pauses the game while it's open (not games with anti-cheat).</summary>
    public bool QuickMenuPause { get; set; }
    /// <summary>"Pause when opened" was switched on once, so a game can't hear the controller behind the menu.</summary>
    public bool QuickMenuPauseSet { get; set; }
    /// <summary>The tab the quick menu opens on: a tab's name (QuickMenuTabs), or "last" for where it was left.</summary>
    public string QuickMenuStart { get; set; } = "game";
    public string QuickMenuLastTab { get; set; } = "game";
    /// <summary>The quick menu's tabs in order, and the ones taken out (names, with commas).</summary>
    public string QuickMenuTabOrder { get; set; } = "";
    public string QuickMenuTabsOff { get; set; } = "";
    /// <summary>The apps opened last, under the quick menu's Recently Played.</summary>
    public bool QuickMenuApps { get; set; }
    /// <summary>10.9.9: the quick menu plays its sounds as you move around in it.</summary>
    public bool QuickMenuSounds { get; set; } = true;
    /// <summary>10.9.9: the quick menu vibrates the controller as you move around in it.</summary>
    public bool QuickMenuVibration { get; set; } = true;
    /// <summary>The quick menu's Spotify tab, after Device.</summary>
    public bool QuickMenuSpotify { get; set; } = true;
    /// <summary>No longer used (10.6.2: View on Home always opens quick settings; B on the running game's tile quits or suspends it); kept so saved settings still read.</summary>
    public bool HomeViewQuick { get; set; } = true;

    /// <summary>Tint the highlight to match the highlighted game's cover.</summary>
    public bool GameAccent { get; set; }

    /// <summary>Three-second "Starting…" window with Cancel before a game launches.</summary>
    public bool LaunchCountdown { get; set; }

    /// <summary>Length of the launch countdown, in seconds.</summary>
    public int LaunchCountdownSeconds { get; set; } = 3;

    /// <summary>How the countdown looks: "s2" (full screen, the Switch 2 manner) or "card" (the pop-up card).</summary>
    public string LaunchCountdownLook { get; set; } = "s2";

    /// <summary>Before a Steam game with a waiting update starts, ask whether to update it first.</summary>
    public bool AskAboutUpdates { get; set; } = true;

    /// <summary>Background music pauses while your own music plays (the Music page, Spotify, any media player).</summary>
    public bool MenuMusicPausesForMedia { get; set; } = true;

    /// <summary>YouTube in the Streaming tab uses its TV layout (built for arrow keys / a controller).</summary>
    public bool StreamingYouTubeTv { get; set; }
    /// <summary>A streaming service that's playing goes on in a small window when you leave it, games included (StreamingPip).</summary>
    public bool StreamingPip { get; set; }
    public string StreamingPipCorner { get; set; } = "top-right";
    public string StreamingPipSize { get; set; } = "medium";
    /// <summary>PCs added for Moonlight (Multimedia, PC streaming): their names or addresses.</summary>
    public List<string> MoonlightPcs { get; set; } = new();
    /// <summary>The animation while a streaming service opens: an id from StreamingIntro.Styles.</summary>
    public string StreamingIntro { get; set; } = "random";
    /// <summary>How the library groups games: "", "category", "genre" or "played".</summary>
    public string LibraryGroupBy { get; set; } = "";

    /// <summary>Show a splash screen with the game's cover from pressing Play until the game is running.</summary>
    public bool LaunchSplash { get; set; } = true;
    /// <summary>Recomp Zone games start with a short "recompiling" animation.</summary>
    public bool RecompLaunchAnimation { get; set; } = true;

    /// <summary>Limit for downloaded art and video, in megabytes. 0 means no limit.</summary>
    public int CacheLimitMb { get; set; }

    public bool Clock24Hour { get; set; }
    public bool ClockSeconds { get; set; }
    public bool ClockDate { get; set; }

    /// <summary>Video played instead of the logo animation at startup. Empty for the built-in animation.</summary>
    public string BootVideo { get; set; } = "";

    /// <summary>False until the first-run setup has been completed (or skipped).</summary>
    public bool? SetupDone { get; set; }

    /// <summary>Sound played when a game starts: "off", "rise", "sparkle", "powerup", or "custom".</summary>
    public string LaunchChime { get; set; } = "rise";

    /// <summary>WAV file used when <see cref="LaunchChime"/> is "custom".</summary>
    public string LaunchChimeFile { get; set; } = "";

    /// <summary>How buttons are named in hints: "xbox", "playstation" or "switch".</summary>
    public string GlyphStyle { get; set; } = "auto";

    /// <summary>How buttons are drawn in hints: "text" (names on pills), "default" (controller icons) or "pixel".</summary>
    public string GlyphLook { get; set; } = "text";
    public bool OemGlyphsDefault941 { get; set; }

    /// <summary>Music apps removed from the "Open player" list (by app id).</summary>
    public List<string> HiddenPlayers { get; set; } = new();

    /// <summary>Background music on the home screen: empty for none, or "pack:&lt;folder&gt;" for a music sound pack.</summary>
    public string MenuMusic { get; set; } = "";

    /// <summary>Looks the user saved (Settings > Appearance > My themes): every appearance setting at once.</summary>
    public List<SavedTheme> SavedThemes { get; set; } = new();

    /// <summary>UI styles you made yourself (Settings > Themes > Your styles).</summary>
    public List<CustomStyle> CustomStyles { get; set; } = new();

    /// <summary>The sound set for moving around ("" = the same as <see cref="SoundSet"/>). Styles of your own can choose their own.</summary>
    public string NavSoundSet { get; set; } = "pack:Switch 2 Sounds"; // 9.0.3: the Switch style's own (a new install starts on Switch)

    /// <summary>The color variant chosen for each Advanced style that has some (style id → variant id).</summary>
    public Dictionary<string, string> SkinVariants { get; set; } = new();
    public HashSet<string> UnlockedStyles { get; set; } = new();   // Unlockable styles earned (Themes > Unlockable)
    public bool UnlocksChecked { get; set; }                        // the first check unlocks quietly what was already earned

    /// <summary>Loudness of the menu music, in percent.</summary>
    public int MenuMusicVolume { get; set; } = 30;
    /// <summary>Recomp Zone plays its own music while it's open (at the same loudness as the launcher's).</summary>
    public bool RecompZoneMusic { get; set; } = true;
    /// <summary>Retro Lounge plays its own music while it's open (RetroLounge\music.mp3), at the launcher's music loudness.</summary>
    public bool RetroLoungeMusic { get; set; } = true;
    /// <summary>Device health: a notice a little after start when something needs attention.</summary>
    public bool HealthStartupCheck { get; set; } = true;
    /// <summary>Device health checks set aside ("Don't warn me about this"), by id.</summary>
    public List<string> HealthDismissed { get; set; } = new();
    /// <summary>What's new: after an update, the new version's changes show once on the next start.</summary>
    public bool WhatsNewAfterUpdate { get; set; } = true;
    /// <summary>The last version whose What's new was shown (or that was first run).</summary>
    public string WhatsNewSeen { get; set; } = "";
    /// <summary>Retro Lounge: RetroAchievements sign-in (the user name and their web API key).</summary>
    public string RaUser { get; set; } = "";
    public string RaApiKey { get; set; } = "";
    /// <summary>Retro Lounge: a folder of No-Intro / Redump DAT files to check ROMs against.</summary>
    public string RetroDatFolder { get; set; } = "";

    /// <summary>Look for a newer release on GitHub when the launcher starts.</summary>
    public bool AutoUpdateCheck { get; set; } = true;

    /// <summary>When SquareDeck last looked for a new version (it looks every 12 hours while Check for updates automatically is on).</summary>
    public DateTime LastUpdateCheck { get; set; }

    /// <summary>A release the user chose to ignore; it isn't offered again.</summary>
    public string SkippedVersion { get; set; } = "";

    /// <summary>What shows after the home screen has been idle: "off", "gradient" or "heroes".</summary>
    public string Screensaver { get; set; } = "heroes"; // 10.6.3: on by default, as the game artwork slideshow

    /// <summary>Idle minutes before the screen saver starts (on battery, and plugged in too unless that has its own).</summary>
    public int ScreensaverMinutes { get; set; } = 2; // 10.6.3: 2 minutes on battery

    /// <summary>10.1.0: idle minutes before the screen saver starts while plugged in (0 = the same as on battery).</summary>
    public int ScreensaverPluggedMinutes { get; set; } = 5; // 10.6.3: 5 minutes plugged in

    /// <summary>10.6.3: the screen saver was switched on once for settings saved before it was on by default.</summary>
    public bool ScreensaverOn1063 { get; set; }

    /// <summary>The idle minutes that count right now: plugged in's own when it has one and the charger is connected.</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public int ScreensaverMinutesNow => Math.Max(1, ScreensaverPluggedMinutes > 0 && Battery.IsPluggedIn() ? ScreensaverPluggedMinutes : ScreensaverMinutes);

    /// <summary>Optional round buttons on the home screen.</summary>
    public bool ShowBrowserButton { get; set; } = true;
    public bool ShowMusicButton { get; set; } = true;

    /// <summary>SquareDeck is registered as the Xbox mode home app (Services/HomeApp), and kept registered from this folder.</summary>
    public bool HomeAppOn { get; set; }

    /// <summary>Windows' home app before SquareDeck took over, given back when it's switched off.</summary>
    public string PreviousHomeApp { get; set; } = "";
    /// <summary>Windows' "DeviceForm" before SquareDeck set this device up for Xbox mode (-1: there was none; null: SquareDeck didn't).</summary>
    public int? DeviceFormBefore { get; set; }

    /// <summary>The pages LB / RB flip through, in order (ids from MainWindow.CyclePages).</summary>
    public List<string> PageOrder { get; set; } = new();

    /// <summary>Pages LB / RB skip over (they can still be opened from their buttons).</summary>
    public List<string> PagesOff { get; set; } = new() { "library", "captures", "music", "friends", "settings" };
    /// <summary>The Friends button on the home screen (off by default since 9.0.24; on in Settings > Home screen).</summary>
    public bool ShowFriendsButton { get; set; }
    public bool ShowExplorerButton { get; set; } = true;

    /// <summary>The News button on the home screen (off by default since 9.0.24; on in Settings > Home screen).</summary>
    public bool ShowNewsButton { get; set; }
    /// <summary>9.3.0: the Companion playground button on Home (off by default; shown only while the companion is on).</summary>
    public bool ShowPlaygroundButton { get; set; }
    public bool HomeButtons913 { get; set; } // 9.0.13: every home button on (My Device moved to Settings)
    public bool HomeButtons924 { get; set; } // 9.0.24: Friends and News off by default

    /// <summary>
    /// 8.5.15: the home buttons were set once to the new defaults (Home, Favorites, Apps, Captures, Multimedia, Web
    /// browser, Explorer, Stores, Settings and Power; Friends, News and My Device off, each still a switch in Settings).
    /// </summary>
    public bool HomeButtons8515 { get; set; }

    /// <summary>8.5.16: LB / RB set once to flip between Home, Favorites and Apps only (the rest can be added back in Settings).</summary>
    public bool PageCycle8516 { get; set; }

    /// <summary>Built-in web browser: start page, search engine ("google", "bing", "duckduckgo") and zoom in percent.</summary>
    public string BrowserHome { get; set; } = "https://www.google.com";
    public string BrowserSearch { get; set; } = "google";
    public int BrowserZoom { get; set; } = 125;

    /// <summary>Keep the browser (and its tabs) running when you leave it, so it comes back exactly where you were.</summary>
    public bool BrowserKeepOpen { get; set; } // off: the browser is closed when you leave it (8.5.39); on, it sleeps in the background

    /// <summary>Web links anywhere in SquareDeck open in its own browser rather than Windows' default one.</summary>
    public bool OpenLinksInSquareDeck { get; set; } = true;

    /// <summary>The right stick moves a mouse pointer in the browser (otherwise it scrolls).</summary>
    public bool BrowserStickMouse { get; set; } = true;

    /// <summary>Most browser tabs open at once (each one costs memory and battery).</summary>
    public int BrowserMaxTabs { get; set; } = 6;

    /// <summary>The starter favorites (YouTube, Twitch...) have been added once.</summary>
    public bool BrowserFavoritesSeeded { get; set; }
    public bool BrowserStartersRemoved935 { get; set; }

    /// <summary>A notification when the battery runs low (and again when it's nearly empty).</summary>
    public bool LowBatteryAlert { get; set; } = true;

    /// <summary>Battery percentage for the low-battery notification.</summary>
    public int LowBatteryLevel { get; set; } = 20;

    /// <summary>Closing animation: "logo", "fade", "shrink", "curtain" or "tv".</summary>
    public string ExitStyle { get; set; } = "logo";
    /// <summary>10.7.0: the animation before the device sleeps (MainWindow.SleepAnimations; "off" for none).</summary>
    public string SleepAnimation { get; set; } = "crt";
    /// <summary>The animation before a restart or shut down (MainWindow.PowerAnimations; "off" for none).</summary>
    public string PowerAnimation { get; set; } = "blend";
    /// <summary>Your lock screen picture comes down over SquareDeck before the PC locks.</summary>
    public bool LockAnimation { get; set; } = true;
    /// <summary>10.7.0: what the Ally's stick lights do while an update downloads (LightFx.UpdateEffects; "off" for nothing).</summary>
    public string UpdateLightFx { get; set; } = "progress";
    /// <summary>The device's own speakers are muted while its screen is off (Services/QuietScreen.cs).</summary>
    public bool MuteWhenScreenOff { get; set; }

    /// <summary>10.7.0: adaptive hibernation (Services/AdaptiveHibernate.cs): off by default, it changes a Windows power setting.</summary>
    public bool AdaptiveHibernate { get; set; }
    /// <summary>Windows' own "Hibernate after" on battery (minutes) from before adaptive hibernation was turned on; -1 for none kept.</summary>
    public int AdaptiveHibernateSaved { get; set; } = -1;

    /// <summary>Layout shape: "16:9", "16:10", or "auto" to follow the screen.</summary>
    public string AspectRatio { get; set; } = "16:9";

    /// <summary>Loudness of interface sounds, in percent (25 to 100).</summary>
    public int SoundVolume { get; set; } = 100;

    /// <summary>Which kinds of interface sound play: moving the highlight, select / back, changing page, pop-ups.</summary>
    public bool SoundMove { get; set; } = true;
    public bool SoundSelect { get; set; } = true;
    public bool SoundPage { get; set; } = true;
    public bool SoundToast { get; set; } = true;

    /// <summary>Remap the ROG Ally's Armoury Crate / Command Center / Library buttons.</summary>
    public bool AllyRemap { get; set; }

    /// <summary>Ally button id ("ac", "mode-cc", ...) to action id (see AllyButtons.Actions).</summary>
    public Dictionary<string, string> AllyBindings { get; set; } = AllyButtons.DefaultBindings();
    public bool AllyButtonsCleared940 { get; set; }

    /// <summary>9.0.23: what the MSI Claw's OEM buttons do (MsiClaw.Buttons ids to AllyButtons action ids, plus "msicenter").</summary>
    public Dictionary<string, string> ClawBindings { get; set; } = MsiClaw.DefaultBindings();
    /// <summary>9.0.23: keep MSI Center M from also answering the MSI button while SquareDeck runs.</summary>
    public bool ClawTakeOver { get; set; } = true;
    /// <summary>Buttons set up by pressing them: raw code ("147", "m166" with Mode held) to action. These come first.</summary>
    public Dictionary<string, string> AllyCodeBindings { get; set; } = new();
    /// <summary>The Ally button (an id from AllyButtons.Buttons) that opens the in-game quick menu; "" = off. (Was experimental; the name is kept so the setting carries over.)</summary>
    public string ExperimentAllyQuickMenu { get; set; } = "";
    /// <summary>Which ROG Ally this is, when it isn't found by itself ("" = find out by itself).</summary>
    public string AllyModel { get; set; } = "";

    /// <summary>Also handle the Ally's other keys (microphone, screenshot, keyboard, record).</summary>
    public bool AllyExtraKeys { get; set; } = true;

    // ---- ROG Ally controls (Settings > ROG Ally). "" means leave it as ASUS / Armoury Crate set it.
    /// <summary>The lights: "" (leave), off, solid, breathing, rainbow, wheel, sticks, accent, battery, game.</summary>
    public string AllyLights { get; set; } = "";
    /// <summary>The effect to come back to when the lights are switched on again.</summary>
    public string AllyLightsLastOn { get; set; } = "";
    public string AllyLightColor { get; set; } = "#FF0033";
    public string AllyLightColor2 { get; set; } = "#00A0FF";
    /// <summary>slow, medium or fast.</summary>
    public string AllyLightSpeed { get; set; } = "medium";
    /// <summary>2, 5, 10, 30, 60 or 100 (percent).</summary>
    public int AllyLightPercent { get; set; } = 100;
    /// <summary>10.6.3: the thumbstick lights are as bright as the screen (off by default).</summary>
    public bool AllyLightSyncScreen { get; set; }
    /// <summary>The lights pulse red when the battery is low (whatever they're set to).</summary>
    public bool AllyLowBatteryFlash { get; set; } = true;
    /// <summary>The lights react: a gold sweep for an achievement, a green double pulse when a download or update finishes (8.5.49, off).</summary>
    public bool AllyLightReactions { get; set; }
    /// <summary>A game's details show how long the battery should last in it, from its own past sessions (8.5.49, off).</summary>
    public bool BatteryEstimate { get; set; }
    /// <summary>The running game is paused (frozen) while SquareDeck is in front, and carries on when you go back (8.5.49, off).</summary>
    public bool SuspendGames { get; set; }
    /// <summary>Auto TDP remembers, per game, the lowest power that held the frame rate, and starts there next time (8.5.49, off).</summary>
    public bool AutoTdpLearn { get; set; }
    /// <summary>Game lights: while a game runs, the lights use its game profile's effect (its cover's colors by default).</summary>
    public bool AllyGameLights { get; set; } // off to start with (it used to start on)
    /// <summary>Game lights were switched off once, when off became the default.</summary>
    public bool GameLightsOff1087 { get; set; }
    /// <summary>When a game closes, SquareDeck comes back to the front (also when the game's store launcher took it).</summary>
    public bool FocusAfterGame { get; set; } = true;
    /// <summary>Stuck game detector: a running game with no window for two minutes is offered to be closed. Off to start with.</summary>
    public bool StuckGameDetector { get; set; }
    /// <summary>Flash the Ally's lights when a notification pops up (a download finished, an achievement). Off to start with.</summary>
    public bool AllyNotifyFlash { get; set; }
    /// <summary>Haptic patterns: an error, a notification and a low battery each feel different (with vibration on).</summary>
    public bool HapticPatterns { get; set; } = true;
    /// <summary>The companion speaks up about a low battery, a full charge and finished downloads.</summary>
    public bool CompanionReminders { get; set; } = true;
    /// <summary>Your own line for the greeting by the profile picture at startup; empty for the usual one.</summary>
    public string BootMessage { get; set; } = "";
    /// <summary>The tour was offered after first-time setup (it's offered once).</summary>
    public bool TourOffered { get; set; }
    /// <summary>The lights go off while a game is running, and come back after.</summary>
    public bool AllyLightsOffPlaying { get; set; }
    /// <summary>The lights' power states have been chosen here (otherwise Armoury Crate SE's stay).</summary>
    public bool AllyLightPowerSet { get; set; }
    /// <summary>The rings light while the Ally boots up and shuts down.</summary>
    public bool AllyLightBootShutdown { get; set; } = true;
    /// <summary>The rings light while it's awake, on battery.</summary>
    public bool AllyLightAwakeBattery { get; set; } = true;
    /// <summary>The rings light while it's awake, plugged in.</summary>
    public bool AllyLightAwakePlugged { get; set; } = true;
    /// <summary>On battery, the rings go dark after a minute without input (and come back at the next touch).</summary>
    public bool AllyLightBatteryIdleOff { get; set; }
    /// <summary>10.6.0: the stick lights play a short animation when the charger is connected (off unless turned on).</summary>
    public bool AllyChargeFx { get; set; }
    public string AllyChargeFxKind { get; set; } = "charge-fill";
    /// <summary>The rings light while it sleeps.</summary>
    public bool AllyLightSleep { get; set; }
    /// <summary>The Xbox button's light (ROG Xbox Ally): "" (leave), "on" or "off".</summary>
    public string AllyXboxLight { get; set; } = "";
    /// <summary>Its brightness, 1 (dim) to 3 (ASUS's default).</summary>
    public int AllyXboxLightLevel { get; set; } = 3;
    /// <summary>It breathes instead of staying steady.</summary>
    public bool AllyXboxLightBreathe { get; set; }
    /// <summary>It goes dark while a game runs.</summary>
    public bool AllyXboxLightOffPlaying { get; set; }
    /// <summary>It breathes when the battery is low (15% or less, unplugged).</summary>
    public bool AllyXboxLightLowBattery { get; set; } = true;
    /// <summary>ASUS operating mode: "" (leave), silent, performance or turbo.</summary>
    public string AllyAsusMode { get; set; } = "";
    /// <summary>Fan curve: "" (leave), quiet, balanced, cool or max.</summary>
    public string AllyFan { get; set; } = "";
    /// <summary>Stop charging at this percentage; 0 = leave as it is.</summary>
    public int AllyChargeLimit { get; set; }
    /// <summary>M1 / M2 send F18 / F17, so they can be given actions in ROG Ally buttons.</summary>
    public bool AllyBackKeys { get; set; }
    /// <summary>The built-in controller's rumble strength, in its firmware (percent; ASUS's default is 100).</summary>
    public int AllyVibration { get; set; } = 100;
    /// <summary>The sticks' dead zone (inner) and where they reach full (outer), in the controller's firmware, percent.</summary>
    public int AllyStickInner { get; set; }
    public int AllyStickOuter { get; set; } = 100;
    /// <summary>The triggers' dead zone (inner) and where they reach full (outer), percent.</summary>
    public int AllyTriggerInner { get; set; }
    public int AllyTriggerOuter { get; set; } = 100;
    // 9.0.13: the left and right sides on their own. The values above are the left stick, the left trigger and the left
    // motor; these are the right ones (-1: the same as the left, as before 9.0.13).
    public int AllyVibrationR { get; set; } = -1;
    public int AllyStickInnerR { get; set; } = -1;
    public int AllyStickOuterR { get; set; } = -1;
    public int AllyTriggerInnerR { get; set; } = -1;
    public int AllyTriggerOuterR { get; set; } = -1;
    /// <summary>The sticks' anti-deadzone (0 to 32%): the smallest movement past the dead zone a game sees, for games with dead zones of their own.</summary>
    public int AllyAdzL { get; set; }
    public int AllyAdzR { get; set; }
    /// <summary>Each stick's response curve: four points of "movement, response" in percent, comma-separated ("" is straight).</summary>
    public string AllyCurveL { get; set; } = "";
    public string AllyCurveR { get; set; } = "";
    /// <summary>9.0.13: gyro aiming. "off", or "mouse" (tilting the Ally moves the mouse, for games that aim with a mouse).</summary>
    public string GyroMode { get; set; } = "off";
    public int GyroSensitivity { get; set; } = 100;
    public int GyroDeadzone { get; set; }
    /// <summary>When the gyro aims: "always", or while a button is held ("lb", "rb", "lt", "rt", "ls", "rs", "lbrb").</summary>
    public string GyroButton { get; set; } = "always";
    public bool GyroInvertX { get; set; }
    public bool GyroInvertY { get; set; }
    /// <summary>Turning the Ally (yaw) or tilting it sideways (roll) moves the aim left and right.</summary>
    public string GyroHorizontal { get; set; } = "yaw";
    public bool GyroOnlyInGames { get; set; } = true;
    /// <summary>The gyro's resting reading, measured by Calibration > Gyro (degrees per second), taken off every reading.</summary>
    public double GyroBiasX { get; set; }
    public double GyroBiasY { get; set; }
    public double GyroBiasZ { get; set; }
    /// <summary>9.0.13 OLED care: SquareDeck's picture moves by a few pixels now and then, so nothing stays in the same place.</summary>
    public bool OledPixelShift { get; set; }
    /// <summary>OLED care: after this many idle minutes on SquareDeck (0 off), a pixel refresh plays until you press something.</summary>
    public int OledRefreshMinutes { get; set; }

    /// <summary>9.0.18: how the user manual was last turned: 0 as usual, 90 turned right, 270 turned left.</summary>
    public int ManualRotation { get; set; }
    /// <summary>The one-time note that SquareDeck is made for the ROG Ally family was shown (on any other PC, 8.5.81).</summary>
    public bool NotAllyNoticeShown { get; set; }
    /// <summary>"My Device" on the home screen's buttons (handhelds only).</summary>
    public bool ShowMyDeviceButton { get; set; }
    /// <summary>Settings > Experimental: Adrenaline Hook (AMD graphics only).</summary>
    public bool ExperimentAdrenalineHook { get; set; }
    /// <summary>Experimental features (Settings > Experimental) that are turned on, by id (see Labs.Features).</summary>
    public List<string> Labs { get; set; } = new();
    /// <summary>Choices and remembered state for the experimental features (style schedule, dead zone, celebrated milestones...).</summary>
    public Dictionary<string, string> LabValues { get; set; } = new();
    /// <summary>Adrenaline Hook: add new games from the library to AMD Software by themselves.</summary>
    public bool AdrenalineAutoHook { get; set; }
    /// <summary>10.6.3: a notification when Adrenaline Hook adds a game by itself.</summary>
    public bool AdrenalineAutoNotify { get; set; } = true;

    /// <summary>The update screen's moving background (an id from SilentUpdate.Looks; "random" = a different one each time).
    /// Building blocks to start with (9.1.27; a different one each time before).</summary>
    public string UpdaterLook { get; set; } = "blocks";
    /// <summary>The update screen's vibration style (an id from SilentUpdate.Haptics).</summary>
    public string UpdaterHaptic { get; set; } = "random";
    /// <summary>How TDP is set: "" (RyzenAdj helper) or "asus" (the Ally's firmware, no setup needed).</summary>
    public string TdpMethod { get; set; } = "";

    /// <summary>Open Captures showing one album per game.</summary>
    public bool CaptureAlbums { get; set; }
    /// <summary>How many captures fit across the Captures page (3 to 6).</summary>
    public int CapturesPerRow { get; set; } = 3;
    public bool CaptureAlbumIcons { get; set; } = true; // the game's picture next to each album's name
    public bool RumbleOnNotifications { get; set; } = true; // a short buzz when a notification pops up
    public bool RumbleOnButtons { get; set; } = true;       // A taps, B thuds, on every page
    public bool RumbleInSettings { get; set; } = true;      // a light tick moving from row to row in Settings
    /// <summary>Extra frames between the game's own, made on the AMD NPU by Ally FrameGen (FrameGen.cs), in every game unless its profile says otherwise.</summary>
    public bool FrameGen { get; set; }
    /// <summary>How many: an id from FrameGen.Modes.</summary>
    public string FrameGenMode { get; set; } = "2x";
    /// <summary>Ally FrameGen's own counter (the game's frames and what's shown) and its frame time graph.</summary>
    public bool FrameGenCounter { get; set; } = true;
    public bool FrameGenGraph { get; set; }
    /// <summary>When a newer Ally FrameGen was last looked for, the last one a notification told you about, and one you chose to skip.</summary>
    public DateTime LastFrameGenCheck { get; set; }
    public string FrameGenTold { get; set; } = "";
    public string FrameGenSkipped { get; set; } = "";
    public bool PerformanceBoost { get; set; }              // free memory before a game starts, with an animation
    public string BoostAnimation { get; set; } = "switch2"; // switch2, rings, warp, gauge, orbit, shockwave… or random
    public bool BoostRumble { get; set; } = true;           // the animation's vibration pattern

    /// <summary>Store apps hidden from the Stores page (by name).</summary>
    public List<string> HiddenStores { get; set; } = new();

    /// <summary>Hand the graphics card back to the game: draw the launcher in software while a game runs.</summary>
    public bool FreeGpuDuringGames { get; set; } = true;
    public bool LeanInBackground { get; set; } = true;      // the same after a minute out of sight behind another app or minimized
    public bool LeanWhilePlaying { get; set; } = true;      // let go of covers, pages and caches while a game runs in front
    public bool ClosePagesWhilePlaying { get; set; } = true; // part of the above: open pages close (you come back to Home)

    /// <summary>Which service the Music page searches: "youtube" or "spotify".</summary>
    public string MusicService { get; set; } = "youtube";

    /// <summary>The Client ID of the user's own Spotify app (developer.spotify.com).</summary>
    public string SpotifyClientId { get; set; } = "";

    /// <summary>The permissions version of the Spotify sign-in (see SpotifyClient.ScopesVersion).</summary>
    public int SpotifyScopes { get; set; }

    /// <summary>Spotify plays inside SquareDeck (as a Spotify device called "SquareDeck"), no Spotify app needed.</summary>
    public bool SpotifyInLauncher { get; set; } = true;

    /// <summary>The folder the Music page's own player plays from.</summary>
    public string MusicFolder { get; set; } = "";

    /// <summary>The Music page's tab: "now", "local" or "spotify".</summary>
    public string MusicTab { get; set; } = "now";

    public int LocalVolume { get; set; } = 80;
    public bool LocalShuffle { get; set; }
    public string LocalRepeat { get; set; } = "off";

    /// <summary>Spotify sign-in, encrypted for this Windows account (see LocalSecret).</summary>
    public string SpotifyToken { get; set; } = "";

    /// <summary>Device name of the display the launcher opens on ("" = wherever Windows puts it).</summary>
    public string MainDisplay { get; set; } = "";

    /// <summary>Show other apps' Windows notifications in the launcher too.</summary>
    public bool WindowsNotifications { get; set; } = true;

    /// <summary>Fewer moving parts: no pulsing highlight, slides, fades or intro animation.</summary>
    public bool ReduceMotion { get; set; }
    /// <summary>Accessibility: a thicker highlight ring around the selected item.</summary>
    public bool ThickFocusRing { get; set; }
    /// <summary>Game Genie writes answers for newly added games in the background (GeniePrep).</summary>
    public bool GeniePrepare { get; set; } = true;
    /// <summary>Accessibility: holding a direction repeats "normal", "slow" or "off".</summary>
    public string NavRepeat { get; set; } = "normal";
    /// <summary>Accessibility: how long pop-up notifications stay, in seconds (0 = the usual 4.5).</summary>
    public int ToastSeconds { get; set; }
    /// <summary>Accessibility: interface sounds also flash the screen's edge (for people who can't hear them).</summary>
    public bool VisualSounds { get; set; }

    /// <summary>Home screen buttons grow when highlighted and spring when pressed.</summary>
    public bool ButtonAnimations { get; set; } = true;
    public bool PunchIn { get; set; } = true;               // a game or app punches in as it's opened
    public string LaunchAnimation { get; set; } = "classic"; // the splash while a game starts: classic, spotlight, flip, ripples, ring, cinema or random

    /// <summary>How home buttons react to the highlight: "grow", "lift", "bounce", "pulse" or "wiggle".</summary>
    public string ButtonAnimationStyle { get; set; } = "grow";

    /// <summary>How pages open: "slide", "fade", "zoom" or "none".</summary>
    public string PageTransition { get; set; } = "slide";

    /// <summary>The selected game's tile: "pulse" (breathing ring), "steady" (still ring) or "grow" (tile grows).</summary>
    public string TileHighlight { get; set; } = "pulse";

    /// <summary>Size of text and controls on pages, in percent (100, 115, 130 or 150).</summary>
    public int TextScale { get; set; } = 100;

    /// <summary>Fade-out animation when leaving with "Exit SquareDeck".</summary>
    public bool ExitAnimation { get; set; } = true;

    /// <summary>Startup animation: an id from MainWindow.BootAnimations. "deck" (Square deck) unless another is picked.</summary>
    public string BootAnimation { get; set; } = "deck";
    /// <summary>Square deck has taken over from Logo pop, the one everybody had before (once; picking Logo pop again keeps it).</summary>
    public bool BootDeckDefault { get; set; }

    /// <summary>Controller buttons that summon the launcher / in-game menu: "default", "guide", "view+menu", "l3+r3", "lb+rb+view".</summary>
    public string SummonCombo { get; set; } = "default";

    /// <summary>Keyboard shortcut that does the same: "none", "f9", "f10", "ctrl+alt+q", "ctrl+shift+space".</summary>
    public string SummonKey { get; set; } = "none";

    /// <summary>SquareDeck's screen recorder: the controller buttons held to start and stop it (MainWindow.RecordCombos), or "none".</summary>
    public string RecordCombo { get; set; } = "view+rb";
    /// <summary>The keyboard shortcut that does the same (MainWindow.RecordKeys), or "none".</summary>
    public string RecordKey { get; set; } = "ctrl+alt+r";
    /// <summary>Where the counter shows while recording: "topright", "topleft", "bottomright", "bottomleft" or "off".</summary>
    public string RecordCounter { get; set; } = "topright";
    /// <summary>"standard" (1080p at 30), "high" or "best" (the screen's own resolution at 60).</summary>
    public string RecordQuality { get; set; } = "high";
    /// <summary>Seconds counted down before a recording starts.</summary>
    public int RecordCountdown { get; set; } = 3;
    /// <summary>The widget's Recording card has been switched on once for everyone.</summary>
    public bool WidgetRecordCardOn { get; set; }

    /// <summary>Wash the game details page in a soft gradient of the cover's colors.</summary>
    public bool DetailsGradient { get; set; } = true;

    /// <summary>Switch style: the game's hero artwork, blurred, behind the card at the top of the details page (instead of the plain card color).</summary>
    public bool DetailsCardHero { get; set; } = true;
    /// <summary>The hero background behind the details card turned on once for everyone, when it became the default.</summary>
    public bool DetailsHeroOn1004 { get; set; }

    /// <summary>Show the game's logo artwork instead of its name at the top of the details page.</summary>
    public bool DetailsLogo { get; set; } = true;

    /// <summary>Play SteamGridDB's animated cover on the highlighted tile, when one exists.</summary>
    public bool AnimatedCovers { get; set; } = true;

    /// <summary>Chime and short animation when the launcher opens.</summary>
    public bool StartupIntro { get; set; } = true;

    /// <summary>The user's own Steam Web API key, for the Friends page. Empty until they add one.</summary>
    public string SteamWebApiKey { get; set; } = "";
    /// <summary>Who answers in Ask Genie: gemini, claude or chatgpt (the last two with a key of your own).</summary>
    public string GenieAi { get; set; } = "gemini";
    public string ClaudeApiKey { get; set; } = "";
    public string OpenAiApiKey { get; set; } = "";
    public string GeminiApiKey { get; set; } = "";          // Game Genie: your own Google Gemini key (empty: the one built into this copy)
    /// <summary>A notification when a wishlist or watched game goes on sale (at least <see cref="SaleAlertMin"/>% off).</summary>
    public bool SaleAlerts { get; set; } = true;
    public int SaleAlertMin { get; set; } = 1;
    /// <summary>A notification on the day a wishlist game comes out.</summary>
    public bool ReleaseAlerts { get; set; } = true;
    /// <summary>A notification when a game on the wishlist gets a free demo.</summary>
    public bool DemoAlerts { get; set; } = true;
    /// <summary>A sweeping sheen where a cover or store picture is still loading.</summary>
    public bool LoadingSkeletons { get; set; } = true;

    /// <summary>Show the battery percentage next to the battery icon.</summary>
    public bool ShowBatteryPercent { get; set; } = true;
    public string BatteryIcon { get; set; } = "classic"; // the battery in the top bar: see BatteryFace.Styles

    /// <summary>Battery of connected Bluetooth headphones beside the Bluetooth icon on the home screen.</summary>
    public bool ShowHeadphoneBattery { get; set; } = true;

    /// <summary>Steam friends pinned to the top of the Friends page (SteamID64s).</summary>
    public List<string> PinnedFriends { get; set; } = new();

    /// <summary>Pop-ups when friends come online or start a game: "all", "pinned" or "off".</summary>
    public string FriendAlerts { get; set; } = "all";

    // 9.0.36: which friend pop-ups (Settings > System > Steam friends).
    /// <summary>A pop-up when a friend comes online.</summary>
    public bool FriendAlertOnline { get; set; } = true;
    /// <summary>A pop-up when a friend starts a game (or switches to another).</summary>
    public bool FriendAlertPlaying { get; set; } = true;
    /// <summary>Friend pop-ups while you're playing a game; off keeps them quiet until you're back (they still go to the notification center).</summary>
    public bool FriendAlertsInGame { get; set; } = true;
    /// <summary>Friend news kept in the notification center (the bell).</summary>
    public bool FriendAlertsKept { get; set; } = true;

    /// <summary>Controller buttons for Select, Back, Details, Options, in that order.</summary>
    public string ButtonMap { get; set; } = "ABXY";

    public static string DataDir { get; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "SquareDeck");

    private static string FilePath => Path.Combine(DataDir, "settings.json");

    public static Settings Load()
    {
        try
        {
            if (File.Exists(FilePath))
            {
                var s = JsonSerializer.Deserialize<Settings>(File.ReadAllText(FilePath));
                if (s != null)
                {
                    if (string.IsNullOrWhiteSpace(s.SteamGridDbApiKey)) s.SteamGridDbApiKey = DefaultApiKey;
                    if (string.IsNullOrWhiteSpace(s.Avatar)) s.Avatar = "preset:0";
                    s.ThemeMode ??= s.DarkTheme ? "dark" : "light"; // saved before "follow system" existed
                    s.AccentColor ??= "";
                    s.SteamWebApiKey ??= "";
                    s.Labs ??= new();
                    s.LabValues ??= new();
                    s.Wallpaper ??= "";
                    s.ThemePalette ??= "";
                    // Steel became Switch's standard color theme: given once to anyone on Switch with no color theme.
                    if (!s.SteelDefault)
                    {
                        if (s.ThemePalette.Length == 0 && (string.IsNullOrEmpty(s.UiStyle) || s.UiStyle == "switch")) s.ThemePalette = "steel";
                        s.SteelDefault = true;
                    }
                    // 7.3.17: the Switch 2 gradient became Switch's standard highlight; given once to anyone on Switch still on the plain ring.
                    if (!s.SwitchRingDefault)
                    {
                        if ((string.IsNullOrEmpty(s.UiStyle) || s.UiStyle == "switch") && string.IsNullOrEmpty(s.HighlightEffect)
                            && (string.IsNullOrEmpty(s.HighlightColors) || s.HighlightColors == "palette:accent"))
                        {
                            s.HighlightEffect = HighlightEffects.SwitchEffect;
                            s.HighlightColors = HighlightEffects.SwitchColors;
                        }
                        s.SwitchRingDefault = true;
                    }
                    s.LaunchChime ??= "rise";
                    s.BackupFolder ??= "";
                    s.BootVideo ??= "";
                    s.BootAnimation ??= "deck";
                    if (!s.BootDeckDefault)
                    {
                        if (s.BootAnimation == "logo") s.BootAnimation = "deck";
                        s.BootDeckDefault = true;
                    }
                    s.SummonCombo ??= "default";
                    s.SummonKey ??= "none";
                    s.RecordCombo ??= "view+rb";
                    s.RecordKey ??= "ctrl+alt+r";
                    s.RecordCounter ??= "topright";
                    s.RecordQuality ??= "high";
                    if (s.RecordCountdown is not (3 or 5 or 10)) s.RecordCountdown = 3;
                    s.MainDisplay ??= "";
                    s.HiddenStores ??= new();
                    s.ButtonAnimationStyle ??= "grow";
                    s.PageTransition ??= "slide";
                    s.TileHighlight ??= "pulse";
                    if (s.LaunchCountdownSeconds is < 1 or > 30) s.LaunchCountdownSeconds = 3;
                    s.LaunchCountdownLook ??= "s2";
                    if (!s.HomeButtons8515)
                    {
                        s.ShowMusicButton = s.ShowBrowserButton = s.ShowExplorerButton = true;
                        s.ShowFriendsButton = s.ShowNewsButton = s.ShowMyDeviceButton = false;
                        s.HomeButtons8515 = true;
                    }
                    if (!s.HomeButtons913)
                    {
                        // 9.0.13: with My Device gone from the row, every button under the games is on (each can still be hidden in Settings).
                        s.ShowMusicButton = s.ShowBrowserButton = s.ShowExplorerButton = s.ShowFriendsButton = s.ShowNewsButton = true;
                        s.HomeButtons913 = true;
                    }
                    if (!s.HomeButtons924)
                    {
                        // 9.0.24: Friends and News start off; each can be turned on in Settings > Home screen.
                        s.ShowFriendsButton = s.ShowNewsButton = false;
                        s.HomeButtons924 = true;
                    }
                    if (!s.TdpBoost8542)
                    {
                        s.TdpBoostWindow = "short"; // short bursts above the limit, as ASUS's own modes allow: no more sluggish menus
                        s.TdpBoost8542 = true;
                    }
                    if (!s.BrowserKeep8539)
                    {
                        s.BrowserKeepOpen = false; // pages you've left don't stay loaded in the background
                        s.BrowserKeep8539 = true;
                    }
                    if (!s.PlayerStats913)
                    {
                        s.ShowPlayerStats = true; // 9.0.13: on for everyone once; the switch stays in Settings > Library and stores
                        s.PlayerStats913 = true;
                    }
                    if (!s.NavSwitch2_903)
                    {
                        // 9.0.3: the Switch style moves around with the Switch 2 sounds (moving the same as the other sounds before).
                        if (s.UiStyle == "switch" && string.IsNullOrEmpty(s.NavSoundSet)) s.NavSoundSet = "pack:Switch 2 Sounds";
                        s.NavSwitch2_903 = true;
                    }
                    if (!s.SwitchSounds925)
                    {
                        // 9.0.25: the Switch style uses the Switch 2 sounds for everything, moving around included (once; a
                        // sound set chosen by hand other than the old default is kept).
                        if (s.UiStyle is null or "" or "switch")
                        {
                            if (s.SoundSet is null or "" or "classic") s.SoundSet = "pack:Switch 2 Sounds";
                            if (string.IsNullOrEmpty(s.NavSoundSet)) s.NavSoundSet = "pack:Switch 2 Sounds";
                        }
                        s.SwitchSounds925 = true;
                    }
                    if (!s.CloudIntro8533)
                    {
                        if (s.CloudIntro is null or "random") s.CloudIntro = "switch2"; // the Switch 2 animation is the new default
                        s.CloudIntro8533 = true;
                    }
                    if (!s.DetailsHeroOn1004)
                    {
                        s.DetailsCardHero = true; // the new default; it can be turned off again in Settings
                        s.DetailsHeroOn1004 = true;
                    }
                    s.HeroOff8529 = true; // 8.5.29 turned the artwork off for the Switch style once; 10.8.3 starts with it on
                    // 10.8.3: the Switch style shows the game's artwork behind Home by default (it looked bland without).
                    // Switched on once, unless a live wallpaper or a wallpaper is what's behind Home.
                    if (!s.HeroOnSwitch1083)
                    {
                        if (s.UiStyle == "switch" && (s.DynamicBackground ?? "").Length == 0 && (s.Wallpaper ?? "").Length == 0) s.HeroBackgrounds = true;
                        s.HeroOnSwitch1083 = true;
                    }
                    if (!s.PageCycle8516)
                    {
                        s.PagesOff = new List<string> { "library", "captures", "music", "friends", "settings" };
                        s.PageCycle8516 = true;
                    }
                    s.DisabledStores ??= new();
                    s.ExplorerPins ??= new();
                    s.FtpServers ??= new();
                    s.ExplorerView ??= "grid";
                    s.ExplorerSort ??= "name";
                    s.TaskManagerTab ??= "Apps";
                    s.DynamicBackground ??= "";
                    s.RecentSearches ??= new();
                    s.PerformanceMode ??= "off";
                    s.WindowsPowerMode ??= "";
                    s.BrowserFavorites ??= new();
                    // 6.4: the old UI styles were removed (theming is being rebuilt; the looks have their own styles now).
                    // Someone on a removed style is moved to Switch once; when their style had brought its own colors, wallpaper, sounds, music,
                    // moving background and button pictures (style matching), those go back to Switch's too.
                    if (!string.IsNullOrEmpty(s.UiStyle) && !MyStyles.IsCustom(s.UiStyle) && !UiStyles.IsAdvanced(s.UiStyle) && UiStyles.All.All(x => x.Id != s.UiStyle))
                    {
                        if (s.StyleMatching)
                        {
                            var basic = UiStyles.All[0];
                            s.AccentColor = "";
                            s.ThemePalette = "steel";
                            s.Wallpaper = basic.Wallpaper;
                            s.SoundSet = basic.Sounds;
                            s.MenuMusic = basic.Music;
                            s.DynamicBackground = basic.Moving;
                            if (s.GlyphLook == "pixel") s.GlyphLook = "text";
                        }
                        s.UiStyle = "switch";
                    }
                    s.UiStyle = UiStyles.Upgrade(s.UiStyle);
                    s.LookId = Looks.Find(s.LookId).Id; // a look that's gone (or none yet) becomes Switch
                    s.NavButtonStyle = s.FooterStyle = s.DockStyle = "style"; // 6.4.1: these choices are gone
                    s.TaskManagerSort ??= "memory";
                    s.TouchKeyboard ??= "windows";
                    if (!s.KeyboardChosen)
                    {
                        s.TouchKeyboard = "windows";
                        s.KeyboardChosen = true;
                    }
                    s.AllyBindings ??= AllyButtons.DefaultBindings();
                    foreach (var (k, v) in AllyButtons.DefaultBindings()) s.AllyBindings.TryAdd(k, v);
                    // 9.4.0: the button actions start at Nothing (set once), and a button learned from code 236 (the X20's
                    // own reports, mistaken for a press) is forgotten.
                    if (!s.AllyButtonsCleared940)
                    {
                        s.AllyBindings = AllyButtons.DefaultBindings();
                        s.AllyCodeBindings?.Remove("236");
                        s.AllyCodeBindings?.Remove("m236");
                        s.AllyButtonsCleared940 = true;
                    }
                    // 9.4.2: Steam games start straight from their own .exe by default (switched on once).
                    if (!s.SteamDirectOn942) { s.SteamDirectLaunch = true; s.SteamDirectOn942 = true; }
                    s.ClawBindings ??= MsiClaw.DefaultBindings();
                    foreach (var (k, v) in MsiClaw.DefaultBindings()) s.ClawBindings.TryAdd(k, v);
                    // 7.3.25: the quick menu became the Game Bar widget.
                    foreach (var k in s.AllyBindings.Where(b => b.Value == "quickmenu").Select(b => b.Key).ToList()) s.AllyBindings[k] = "widget";
                    s.WidgetTheme ??= "squaredeck";
                    s.WidgetSections ??= new List<string>(WidgetSectionIds);
                    if (!s.WidgetCards917)
                    {
                        foreach (var id in new[] { "launch", "favorites" }) if (!s.WidgetSections.Contains(id)) s.WidgetSections.Add(id);
                        s.WidgetCards917 = true;
                    }
                    // The Quick Resume card is on by default (switched on once; it only shows while a game is suspended).
                    if (!s.WidgetResumeCardOn)
                    {
                        if (!s.WidgetSections.Contains("resume")) s.WidgetSections.Add("resume");
                        s.WidgetResumeCardOn = true;
                    }
                    if (!s.WidgetRecordCardOn)
                    {
                        if (!s.WidgetSections.Contains("record")) s.WidgetSections.Add("record");
                        s.WidgetRecordCardOn = true;
                    }
                    s.SpotifyClientId ??= "";
                    s.MusicService ??= "youtube";
                    s.SpotifyToken ??= "";
                    s.MusicFolder ??= "";
                    s.MusicTab ??= "now";
                    s.LocalRepeat ??= "off";
                    if (s.TextScale < 100 || s.TextScale > 200) s.TextScale = 100;
                    if (s.SoundVolume < 10 || s.SoundVolume > 100) s.SoundVolume = 100;
                    s.GlyphStyle ??= "xbox";
                    s.GlyphLook ??= "text";
                    s.HiddenPlayers ??= new();
                    s.PageOrder ??= new();
                    s.PagesOff ??= new();
                    s.TdpBoostWindow ??= "off";
                    s.RyzenProfile ??= "";
                    s.SavedThemes ??= new();
                    s.PinnedFriends ??= new();
                    s.FriendAlerts ??= "all";
                    s.PreviousHomeApp ??= "";
                    s.MenuMusic ??= "";
                    s.SkippedVersion ??= "";
                    s.Screensaver ??= "heroes";
                    if (s.ScreensaverMinutes < 1) s.ScreensaverMinutes = 2;
                    // 10.6.3: on by default (the game artwork slideshow, after 2 minutes on battery and 5 plugged in). Settings saved
                    // before that with the screen saver never set up (off, at the old times) get the new default once; a screen
                    // saver or times you chose yourself are left alone.
                    // 10.7.0: "Default" game art size is small in Cinema (and most layouts), but settings saved before 10.6.0 still
                    // hold the old default, Medium, which kept Cinema's covers at the larger size. Those move to Default once; Small,
                    // Large and Custom are choices and stay.
                    if (!s.TileSizeDefault1070)
                    {
                        if (s.TileSize == "medium") s.TileSize = "style";
                        s.TileSizeDefault1070 = true;
                    }
                    if (!s.ScreensaverOn1063)
                    {
                        if (s.Screensaver == "off" && s.ScreensaverMinutes == 5 && s.ScreensaverPluggedMinutes == 0)
                        {
                            s.Screensaver = "heroes";
                            s.ScreensaverMinutes = 2;
                            s.ScreensaverPluggedMinutes = 5;
                        }
                        s.ScreensaverOn1063 = true;
                    }
                    s.BrowserHome ??= "https://www.google.com";
                    s.BrowserSearch ??= "google";
                    if (s.BrowserZoom < 50 || s.BrowserZoom > 300) s.BrowserZoom = 125;
                    s.ExitStyle ??= "logo";
                    s.SleepAnimation ??= "crt";
                    s.PowerAnimation ??= "blend";
                    s.UpdateLightFx ??= "progress";
                    s.AspectRatio ??= "16:9";
                    s.SetupDone ??= true;                                   // an existing user: don't run first-time setup
                    if (s.RumbleStrength < 0) s.RumbleStrength = s.Vibration ? 20 : 0;
                    if (!s.Rumble917)
                    {
                        // 9.0.17: the controller's little buzzes in the interface are on by default (Settings > Controller turns them off).
                        if (s.RumbleStrength <= 0) s.RumbleStrength = 20;
                        s.RumbleOnButtons = true;
                        s.Rumble917 = true;
                    }
                    // 10.8.1: the default strength is 20% (60% was a little strong while moving around). A strength still at
                    // the old default moves once; one you set yourself, and off, stay.
                    if (!s.Rumble1081)
                    {
                        if (s.RumbleStrength == 60) s.RumbleStrength = 20;
                        s.Rumble1081 = true;
                    }
                    // "Game lights while playing" is off by default now: switched off once (it can be turned back on,
                    // and that sticks). An effect chosen in a game's own profile is still used either way.
                    if (!s.GameLightsOff1087)
                    {
                        s.AllyGameLights = false;
                        s.GameLightsOff1087 = true;
                    }
                    s.LaunchChimeFile ??= "";
                    s.SoundSet ??= "classic";
                    s.SoundFolder ??= "";
                    if (!Hints.IsValidMap(s.ButtonMap)) s.ButtonMap = "ABXY";
                    s.NavSoundSet ??= "";
                    s.SkinVariants ??= new();
                    s.UnlockedStyles ??= new();
                    s.CustomStyles ??= new();
                    s.CustomStyles.RemoveAll(c => c == null);
                    MyStyles.Load(s);
                    // A style of yours that's gone (deleted, or a settings file copied without it) becomes Switch.
                    if (MyStyles.IsCustom(s.UiStyle) && !UiStyles.Exists(s.UiStyle)) s.UiStyle = "switch";
                    return s;
                }
            }
        }
        catch
        {
            // Corrupt settings file: fall back to defaults.
        }
        return new Settings { ThemeMode = "system", SetupDone = false, RumbleStrength = 20, Rumble917 = true, Rumble1081 = true, GameLightsOff1087 = true,
                              InGameMenu = "squaredeck" }; // nothing to install; setup offers the Game Bar widget instead
    }

    public void Save()
    {
        try
        {
            // Gathered with the saves of the next moment and written on a background thread (9.0.1).
            SafeFile.WriteSoon(FilePath, () => JsonSerializer.Serialize(this, SafeFile.Indented));
        }
        catch
        {
            // Settings are a convenience; never crash the launcher over them.
        }
    }
}

/// <summary>A page saved in the browser's favorites.</summary>
public sealed class BrowserFavorite
{
    public string Title { get; set; } = "";
    public string Url { get; set; } = "";
}

/// <summary>A look the user saved: UI style, colors, wallpaper, moving background, sounds, music and button pictures.</summary>
public sealed class SavedTheme
{
    public string Name { get; set; } = "My theme";
    public DateTime Saved { get; set; } = DateTime.Now;
    public string UiStyle { get; set; } = "switch";
    public string? ThemeMode { get; set; }
    public string ThemePalette { get; set; } = "";
    public string AccentColor { get; set; } = "";
    public string Wallpaper { get; set; } = "";
    public string DynamicBackground { get; set; } = "";
    public int DynamicBlur { get; set; }
    public int TileCorner { get; set; }
    public string SoundSet { get; set; } = "classic";
    public string SoundFolder { get; set; } = "";
    public string MenuMusic { get; set; } = "";
    public string GlyphLook { get; set; } = "text";
    public bool HeroBackgrounds { get; set; } = true;

    public static SavedTheme From(Settings s, string name) => new()
    {
        Name = name, Saved = DateTime.Now, UiStyle = s.UiStyle, ThemeMode = s.ThemeMode, ThemePalette = s.ThemePalette ?? "",
        AccentColor = s.AccentColor ?? "", Wallpaper = s.Wallpaper ?? "", DynamicBackground = s.DynamicBackground ?? "",
        DynamicBlur = s.DynamicBlur, TileCorner = s.TileCorner, SoundSet = s.SoundSet ?? "classic", SoundFolder = s.SoundFolder ?? "",
        MenuMusic = s.MenuMusic ?? "", GlyphLook = s.GlyphLook ?? "text", HeroBackgrounds = s.HeroBackgrounds
    };

    /// <summary>Copies this look into the settings (the caller applies and saves).</summary>
    public void ApplyTo(Settings s)
    {
        s.UiStyle = UiStyles.Find(UiStyle).Id; s.ThemeMode = ThemeMode; // a theme saved with a removed style uses Switch
        s.ThemePalette = ThemePalette; s.AccentColor = AccentColor; // 10.6.0: these two had ended up inside the note above, and were never applied
        s.Wallpaper = Wallpaper; s.DynamicBackground = DynamicBackground; s.DynamicBlur = DynamicBlur; s.TileCorner = TileCorner;
        s.SoundSet = SoundSet; s.SoundFolder = SoundFolder; s.MenuMusic = MenuMusic; s.GlyphLook = GlyphLook; s.HeroBackgrounds = HeroBackgrounds;
    }
}
