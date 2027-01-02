using System.Collections.ObjectModel;
using System.IO;
using System.Net.Http;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using SquareDeck.Screens;
using SquareDeck.Services;

namespace SquareDeck;

public enum HomeView { Games, Favorites, Apps }

public partial class MainWindow : Window
{
    // Must match the panel margin in MainWindow.xaml. Tile widths come from Game.TileWidth.
    private const double RowSideMargin = 86;

    // Positions of the Favorites and Apps buttons in the round-button row.
    // Positions in the row of round buttons (some can be hidden in Settings, so they are looked up).
    private int HomeButton => Array.IndexOf(_buttons, HomeBtn);
    private int FavoritesButton => Array.IndexOf(_buttons, FavBtn);
    private int AppsButton => Array.IndexOf(_buttons, AppsBtn);

    private readonly ObservableCollection<Game> _view = new();
    private readonly List<Game> _steam = new();
    private readonly List<Game> _apps = new();
    private readonly List<Game> _custom = new();
    private readonly List<Game> _external = new();   // Epic, GOG, Xbox, Battle.net, Steam shortcuts
    private readonly Game _addTile = new() { Kind = ItemKind.AddTile, Name = "Add app", OriginalName = "Add app" };
    private readonly Game _moreAppsTile = new() { Kind = ItemKind.MoreAppsTile, Name = "More apps", OriginalName = "More apps" };
    private const int HomeAppCount = 10;
    private readonly Game _libraryTile = new() { Kind = ItemKind.LibraryTile, Name = "Game library", OriginalName = "Game library" };

    /// <summary>How many recent games the home row shows before the "Game library" tile.</summary>
    /// <summary>How many recent games Home shows. 10.6.0: fifteen in the Shelf layout, so the shelf looks full.</summary>
    private static int HomeGameCount => UiLayouts.Current is "shelf" or "blades" ? 15 : 10;
    private readonly Dictionary<int, DateTime> _stoppedAt = new();
    private readonly HashSet<int> _stoppedByUs = new();     // Steam games we closed; see PollRunning

    private readonly Gamepad _gamepad = new();
    private readonly DispatcherTimer _clockTimer = new() { Interval = TimeSpan.FromSeconds(5) };
    private readonly DispatcherTimer _padTimer = new() { Interval = TimeSpan.FromMilliseconds(16) };
    private readonly DispatcherTimer _runningTimer = new() { Interval = TimeSpan.FromSeconds(2) };
    private readonly DispatcherTimer _connectionTimer = new() { Interval = TimeSpan.FromSeconds(10) };
    private readonly DispatcherTimer _updateTimer = new() { Interval = TimeSpan.FromSeconds(30) };
    private readonly DispatcherTimer _heroTimer = new() { Interval = TimeSpan.FromMilliseconds(350) };
    private CancellationTokenSource? _heroCts;
    private string? _heroKey;
    private bool _heroPreBlurred; // the artwork showing was blurred when it loaded
    private bool _anyGameWasRunning;
    private int _topIndex = -1;             // >= 0: a top-bar icon has focus (index into TopButtons)

    private readonly List<Screen> _screens = new();
    /// <summary>The page on top, if any.</summary>
    public Screen? TopScreen => _screens.Count > 0 ? _screens[^1] : null;
    private Button[] _buttons = Array.Empty<Button>();
    private int _buttonIndex = -1;          // -1: the game row has focus; otherwise index into _buttons
    private HomeView _mode = HomeView.Games;
    private ScrollViewer? _scroll;
    private double _scrollTarget;
    private bool _scrollAnimating;
    private bool _tileWasSelected;
    private bool _pollingRunning;
    private CancellationTokenSource? _loadCts;

    public Settings Settings { get; } = Remember(SafeMode.Apply(StartupLoads.TakeSettings()));

    /// <summary>The running launcher's settings, for code that has no window at hand (another thread).</summary>
    public static Settings? CurrentSettings { get; private set; }

    private static Settings Remember(Settings settings) => CurrentSettings = settings;
    public LibraryStore Library { get; } = StartupLoads.TakeLibrary();

    /// <summary>Play time measured by the launcher itself.</summary>
    public PlaytimeStore Playtime { get; } = StartupLoads.TakePlaytime();

    private DateTime _lastPlaytimeTick = DateTime.UtcNow;
    private DateTime _lastPlaytimeSave = DateTime.UtcNow;
    private Game? _animatedGame;
    private Game? _continueTile;
    private int _stopReturnIndex;           // round button to go back to from Stop

    /// <summary>Which achievements were already unlocked, and the feed of new ones.</summary>
    public AchievementStore Achievements { get; } = StartupLoads.TakeAchievements();

    private readonly HashSet<int> _steamWasRunning = new();
    // Steam games started from their own program: Steam may never mark them "running", so their processes are watched.
    private readonly Dictionary<int, DateTime> _directLaunched = new();
    private readonly Queue<(string Heading, string Title, string Detail, string IconUrl, ImageSource? Picture, string Kind, Game? Game)> _toasts = new();
    private bool _toastShowing;

    public MainWindow()
    {
        InitializeComponent();
        BootShow.Note("  window parts");
        JoinBootShow(); // the startup animation already playing in front
        // Touch: no press-and-hold circle, flick gestures or tap ripples getting in the way of scrolling and tapping.
        System.Windows.Input.Stylus.SetIsPressAndHoldEnabled(this, false);
        System.Windows.Input.Stylus.SetIsFlicksEnabled(this, false);
        System.Windows.Input.Stylus.SetIsTapFeedbackEnabled(this, false);
        // The Home UI layout has to be known before the look is first applied: the covers' shape (tall for Big
        // Picture, square for DeckStation…) is decided there, and without it the style's own shape was used until
        // something happened to apply the look again.
        Labs.Attach(Settings);
        Theme.Apply(Settings);
        UiSound.Alerted += FlashForAlert;
        UiSound.Alerted += HapticForAlert; // an error and a low battery each have their own feel
        StartCompanionReminders();
        Hints.Map = Settings.ButtonMap;
        Hints.SetStyle(Settings.GlyphStyle);
        // The keyboard choice from the start (it used to be applied only after a setting changed, so after a restart
        // SquareDeck's own keyboard came back whatever Settings said).
        TouchKeyboard.UseWindows = Settings.TouchKeyboard == "windows";
        // 9.4.1: on a ROG Ally (or another handheld with its own button pictures) the buttons are drawn as its own by
        // default: switched to once, then your choice stays.
        if (!Settings.OemGlyphsDefault941)
        {
            Settings.OemGlyphsDefault941 = true;
            if (OemGlyphs.Available && Settings.GlyphLook is "text" or "default") Settings.GlyphLook = "oem";
            Settings.Save();
        }
        Hints.SetLook(Settings.GlyphLook);
        ApplyHintLabels();
        UiSound.Configure(Settings);
        UiSound.SetLaunchChime(Settings.LaunchChime, Settings.LaunchChimeFile);
        BootShow.Note("  look and sounds");
        RelocateSavedPaths();
        BootShow.Note("  saved paths");
        Motion.RegisterTilePulse();
        _gamepad.SummonCombo = Settings.SummonCombo;
        ApplyWallpaper();
        BootShow.Note("  wallpaper");
        ApplyAvatar();
        BootShow.Note("  profile picture");
        InitExtras();
        BootShow.Note("  extras");
        InitMore();
        BootShow.Note("  more");
        InitFullscreenGuard();
        InitPower();
        BootShow.Note("  power");
        InitSuspend();
        InitQuickResume(); // 9.4.3, Experimental
        BootShow.Note("  quick resume");
        ApplyUiStyle();
        BootShow.Note("  style");
        InitDynamicBackground();
        BootShow.Note("  moving background");
        InitLeanMode();
        InitRest();
        InitLabs();
        BootShow.Note("  labs");

        GameList.ItemsSource = _view;
        RefreshHomeButtons();
        BootShow.Note("  home buttons");
        foreach (var b in ButtonRow.Children.OfType<Button>())
        {
            b.MouseEnter += (_, _) => ButtonLabel.Text = b.ToolTip as string ?? "";
            b.MouseLeave += (_, _) => UpdateButtonHighlight();
            ToolTipService.SetIsEnabled(b, false); // the label under the row replaces tooltips
        }

        _clockTimer.Tick += (_, _) => { UpdateClock(); Hints.Refresh(); }; // the button hints follow a controller connected since
        _clockTimer.Start();
        UpdateClock();

        _padTimer.Tick += (_, _) => PollGamepad();
        _padTimer.Start();
        _gamepad.StartSampler(); // 9.0.38: quick taps between polls still count
        BootShow.Note("  controller");
        Deactivated += (_, _) => _gamepad.Reset();

        _runningTimer.Tick += (_, _) => PollRunning();
        _runningTimer.Start();

        _updateTimer.Tick += (_, _) => RefreshUpdateStates();
        _updateTimer.Start();
        StartSteamWatch(); // games installed or uninstalled in Steam while SquareDeck is open
        BootShow.Note("  steam watch");

        // Wait until the highlight settles before fetching artwork for the background.
        _heroTimer.Tick += (_, _) =>
        {
            _heroTimer.Stop();
            _ = ShowHeroAsync((GameList.SelectedItem as Game)?.Actual);
            _ = ShowAnimatedCoverAsync(GameList.SelectedItem as Game);
            _ = ApplyGameAccentAsync((GameList.SelectedItem as Game)?.Actual);
        };

        _connectionTimer.Tick += (_, _) => UpdateConnections();
        _connectionTimer.Start();
        UpdateConnections();

        BootShow.Note("  connections");
        Loaded += async (_, _) =>
        {
            _scroll = FindChild<ScrollViewer>(GameList);
            Focus();
            if (SafeMode.Active) _ = SafeModeNoticeAsync();
            BootShowLoaded();
            if (Settings.StartupIntro && _boot == null) PlayIntro();
            // The greeting by the profile picture, once the intro has cleared.
            if (Settings.WelcomeMessage)
            {
                // 10.7.0: it waits for the startup animation to be gone from the screen (whatever its length: a built-in
                // one, the Armoury Crate video or your own video, plus the second it now stays), then half a second more
                // for Home to settle. It used to go by a fixed time and could come and go behind the animation.
                var started = DateTime.UtcNow;
                DateTime? clear = null;
                var greet = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(200) };
                greet.Tick += (_, _) =>
                {
                    var now = DateTime.UtcNow;
                    bool waited = (now - started).TotalSeconds > 60; // never held back for good
                    if (IntroLayer.Children.Count > 0 && !waited) { clear = null; return; }
                    clear ??= now;
                    if ((now - clear.Value).TotalMilliseconds < 500 || (now - started).TotalMilliseconds < 700) return;
                    greet.Stop();
                    if (Settings.SetupDone == true) ShowWelcome();
                };
                greet.Start();
            }
            // After a silent update: say whether it worked.
            if (SilentUpdate.TakeResult() is { } update)
            {
                if (update.Code is 0 or 3010 && update.Widget == "ok")
                    ShowToast("Updated", "SquareDeck " + Updater.Current + " and its widget", $"Both updated: the Game Bar widget is now version {update.WidgetMessage}. See what's new in Settings > About.", "", "success");
                else if (update.Code is 0 or 3010 && update.Widget == "fail")
                    ShowToast("Updated", "SquareDeck " + Updater.Current, "SquareDeck updated, but the widget didn't: " + update.WidgetMessage + " It's offered again in a moment.", "", "warning");
                else if (update.Code is 0 or 3010)
                    ShowToast("Updated", "SquareDeck " + Updater.Current, "The update installed. See what's new in Settings > About.", "", "success");
                else if (update.Code is not (1602 or 1223))
                    ShowToast("Update", "The update didn't install", $"Windows Installer stopped with error {update.Code}. Try again from Settings > About.", "", "warning");
                // Then any older widget versions go: an older copy still installed (it shows as a second widget in Game
                // Bar) and older package files left in the Widget folder.
                if (update.Code is 0 or 3010)
                    _ = Task.Run(WidgetInstaller.RemoveOlderVersions).ContinueWith(t =>
                    {
                        if (t.Result > 0) Dispatcher.BeginInvoke(() => ShowToast("Widget", "Older widget removed",
                            t.Result == 1 ? "An older copy of the Game Bar widget was removed, so only the current one is left." : $"{t.Result} older copies of the Game Bar widget were removed.", "", "info"));
                    });
            }
            StartPriceWatch();
            _ = PrepareSearchAsync(); // so the first search opens straight away
            StartHltbWarm(); // 9.3.5 (9.4.0): HowLongToBeat kept ready for installed games
            StartStreamPill();
            UpdateCoverDecode(); // 9.2.7: covers are read at the size they're drawn at on this screen
            SizeChanged += (_, _) => UpdateCoverDecode();
            // Games load while the welcome pages show, so they can say what was found.
            var loading = ReloadAsync();
            if (Settings.SetupDone != true)
            {
                BootShowReady();
                if (_boot != null) while (_boot != null) await Task.Delay(100);
                else await Task.Delay(Settings.StartupIntro ? 2100 : 200); // let the intro finish first
                await RunSetupAsync();
            }
            await loading;
            LiftCapFromLastTime(); // a frame cap left behind by a SquareDeck that closed mid-game
            if (Settings.AutoUpdateCheck) _ = CheckForUpdatesAsync(manual: false);
            StartUpdateChecks(); // and every 12 hours after that
        };
        Closing += (_, _) => SaveSpot(); // 9.2.7: where you were, for next time
        System.Windows.Application.Current.Exit += (_, _) => SaveSpot();
        Closed += (_, _) =>
        {
            // SquareDeck closing: its frame cap goes with it (straight away: the app is about to end).
            if (_capBefore is { } capBefore) { try { AmdAdlx.RestoreCap(capBefore); _capBefore = null; } catch (Exception) { } }
            Screens.PerfOverlay.CloseAll();
            if (Screens.StreamingScreen.Current?.InPip == true) Screens.StreamingScreen.CloseKept();
            FrameGen.Shutdown();
            _loadCts?.Cancel();
            OnClosedExtras();
        };
        PreviewKeyDown += OnPreviewKeyDown;
    }
}
