using System.Text.Json.Nodes;
using System.Windows.Media;
using SquareDeck.Screens;
using SquareDeck.Services;

namespace SquareDeck;

/// <summary>
/// 9.0.21: SquareDeck's own in-game quick menu (Screens/QuickMenuWindow.cs), the other choice beside the Game Bar
/// widget for what the summon buttons, the keyboard shortcut and the Ally's button open over a game. It reads and
/// changes everything through the widget's own calls, so the two always do the same things.
/// </summary>
public partial class MainWindow
{
    private QuickMenuWindow? _quickMenu;

    /// <summary>The quick menu is on the screen.</summary>
    public bool QuickMenuOpen => _quickMenu?.IsOpen == true;

    /// <summary>Opens the quick menu over whatever is in front, or closes it when it's open.</summary>
    public void ToggleQuickMenu()
    {
        _quickMenu ??= new QuickMenuWindow(this);
        if (_quickMenu.IsOpen) _quickMenu.CloseMenu();
        else _quickMenu.OpenMenu();
        _gamepad.Reset(); // the buttons that opened (or closed) it don't count as presses
    }

    /// <summary>What the widget is told (the game, power, sound, toggles…), for the menu.</summary>
    public JsonObject QuickMenuState() => WidgetSnapshot();

    /// <summary>A change the widget could ask for (the TDP, volume, a quick tile…), asked for by the menu.</summary>
    public void QuickMenuRequest(string op, JsonObject? args = null) => WidgetRequest(op, args ?? new JsonObject());

    /// <summary>One of the actions the Ally's buttons can do (screenshot, record, keyboard, SquareDeck…).</summary>
    public void QuickMenuAction(string id) => RunAllyAction(id);

    /// <summary>The menu's Library and Settings buttons: SquareDeck comes forward on that page. A game stays running.</summary>
    public void QuickMenuOpenPage(string page)
    {
        if (WindowState == System.Windows.WindowState.Minimized) WindowState = System.Windows.WindowState.Maximized;
        WindowActivator.BringToFront(this);
        var top = _screens.Count > 0 ? _screens[^1] : null;
        if (_screens.Any(s => s is OnboardingScreen) || top is MenuScreen { Mandatory: true } or BusyScreen) return; // has to be finished first
        if (page == "settings")
        {
            if (top is not SettingsScreen) Push(new SettingsScreen()); // over what's open: B goes back to it
            return;
        }
        if (page == "spotify")
        {
            Settings.MusicTab = "spotify";
            if (top is MediaScreen) Pop(top); // opened again, on the Spotify tab
            Push(new MediaScreen());
            return;
        }
        if (top != null && top.GetType() == Switch2LibraryScreen.Create().GetType()) return; // there already, where you left it
        GameBarGo("library", fresh: false);
    }

    /// <summary>9.2.7: the five games played most recently (not the one running), for the menu's Switch game strip.</summary>
    public List<(string Key, string Name)> QuickMenuRecentGames() =>
        AllGames.Where(g => g.IsGame && g.IsInstalled && !g.IsActionTile && !g.IsRunning)
            .OrderByDescending(g => g.RecentAt).Take(5).Select(g => (g.Key, g.Name)).ToList();

    /// <summary>
    /// 9.2.7: from the menu's Switch game strip. A game that's running comes to the front; any other starts the usual
    /// way, with SquareDeck in front so it can ask to stop the game that's running first.
    /// </summary>
    public void QuickMenuSwitchTo(string key)
    {
        if (AllGames.FirstOrDefault(g => g.Key == key) is not { } game) return;
        if (game.IsRunning) { ReturnToGame(game); return; }
        if (WindowState == System.Windows.WindowState.Minimized) WindowState = System.Windows.WindowState.Maximized;
        WindowActivator.BringToFront(this);
        _ = ActivateAsync(game);
    }

    /// <summary>The apps opened most recently, for the row under Recently Played.</summary>
    public List<(string Key, string Name)> QuickMenuRecentApps() =>
        _apps.Where(a => a.RecentAt > DateTime.MinValue).OrderByDescending(a => a.RecentAt).Take(4).Select(a => (a.Key, a.Name)).ToList();

    /// <summary>Starts an app over the game. The game keeps running.</summary>
    public void QuickMenuOpenApp(string key) { if (_apps.FirstOrDefault(a => a.Key == key) is { } app) _ = ActivateAsync(app); }

    /// <summary>A game's suspended-in-the-background state aside, is one running that the menu can go back to?</summary>
    public bool QuickMenuBringGame()
    {
        try
        {
            if (QuickMenuRunningGame() is not { } game) return false;
            QuickMenuUnpause();
            ResumeGame(); // frozen while SquareDeck was in front ("Pause the game while you're in SquareDeck"): it has to run to answer
            string? exe = ExactProgram(game);
            return ProcessUtil.FocusWindow(exe, exe == null && !string.IsNullOrEmpty(game.InstallDir) ? game.InstallDir : null);
        }
        catch (Exception) { return false; }
    }

    private bool _phonesAsking;

    /// <summary>The Bluetooth headphones' battery as last read; asked for again when it's a minute old.</summary>
    public (string Name, int Percent)? QuickMenuHeadphones()
    {
        if (!Settings.ShowHeadphoneBattery) return null;
        if (!_phonesAsking && DateTime.UtcNow - _phonesCheckedAt > TimeSpan.FromSeconds(55))
        {
            _phonesAsking = true;
            _phonesCheckedAt = DateTime.UtcNow;
            _ = Ask();
        }
        return _phones;

        async Task Ask()
        {
            try { _phones = await NetworkService.GetHeadphoneBatteryAsync(); }
            catch (Exception) { }
            finally { _phonesAsking = false; }
        }
    }

    /// <summary>A game's cover for the menu's game card.</summary>
    public ImageSource? QuickMenuCover(string key)
    {
        try
        {
            if (AllGames.Concat(_apps).FirstOrDefault(g => g.Key == key) is not { } game) return null;
            if (game.Cover is { } cover) return cover;
            string? file = game.ParkedCoverFile ?? CustomCoverPath(game) ?? (game.IsSteam ? SteamGridDbClient.FindCachedCover(game.AppId) : null);
            return file != null ? ImageLoader.FromFile(file, 256) : null;
        }
        catch (Exception) { return null; }
    }

    /// <summary>
    /// While the menu is open the controller is its own: every button goes to it, and the summon buttons close it.
    /// True when the menu took the controller this time.
    /// </summary>
    private bool PollQuickMenu()
    {
        if (_quickMenu is not { IsOpen: true } menu) return false;
        _gamepad.Fast = true;
        if (_gamepad.PollSummon())
        {
            QuickMenuRumble("back");
            menu.CloseMenu();
            _gamepad.Reset();
            return true;
        }
        foreach (var action in _gamepad.Poll()) menu.OnAction(action);
        return true;
    }

    // ================================================================ 10.9.7: suspend and resume from the menu

    /// <summary>The game that's running (a library game, not a cloud game or another app), or null.</summary>
    private Game? QuickMenuRunningGame() => AllGames.FirstOrDefault(g => g.IsRunning && g.IsGame)?.Actual;

    /// <summary>Quick Resume is turned on (Settings > Gaming > While playing > Allow suspend and resume).</summary>
    public bool QuickMenuQuickResumeOn => QuickResume.On;

    /// <summary>Turns Quick Resume on, from the menu's Suspend button.</summary>
    public void QuickMenuEnableQuickResume() { try { Labs.Set(QuickResume.Lab, true); } catch (Exception) { } }

    /// <summary>Why the running game can't be suspended, or null when it can (or nothing is running).</summary>
    public string? QuickMenuSuspendBlocker() =>
        QuickMenuRunningGame() is { } game ? QuickResume.Blocker(game) : null;

    /// <summary>The suspended games, newest first.</summary>
    public List<(string Key, string Name, DateTime At)> QuickMenuSuspendedGames() =>
        QuickResume.Games.OrderByDescending(e => e.At).Select(e => (e.Key, e.Name, e.At)).ToList();

    /// <summary>SquareDeck comes out from behind the game, so its busy screens and questions can be seen.</summary>
    private void QuickMenuComeForward()
    {
        if (WindowState == System.Windows.WindowState.Minimized) WindowState = System.Windows.WindowState.Maximized;
        WindowActivator.BringToFront(this);
    }

    /// <summary>The menu's Suspend button: the running game goes into Quick Resume.</summary>
    public async Task QuickMenuSuspendAsync()
    {
        try
        {
            QuickMenuUnpause();
            if (QuickMenuRunningGame() is not { } game) return;
            if (!QuickResume.On) QuickMenuEnableQuickResume();
            QuickMenuComeForward();
            await Task.Delay(120);
            await SuspendToQuickResumeAsync(game);
        }
        catch (Exception) { }
    }

    /// <summary>
    /// A suspended game chosen in the menu. A game that's running is suspended first (the menu asked), so the two swap;
    /// one whose processes have gone starts afresh.
    /// </summary>
    public async Task QuickMenuResumeAsync(string key)
    {
        try
        {
            QuickMenuUnpause();
            var game = AllGames.Select(g => g.Actual).FirstOrDefault(g => g.Key == key);
            if (game == null) return;
            QuickMenuComeForward();
            await Task.Delay(120);
            if (QuickMenuRunningGame() is { } running && running != game && !await SuspendToQuickResumeAsync(running)) return;
            if (!await ResumeFromQuickResumeAsync(game)) await ActivateAsync(game);
        }
        catch (Exception) { }
    }

    /// <summary>Closes a suspended game from the menu (SquareDeck asks first, then thaws it so it closes cleanly).</summary>
    public async Task QuickMenuCloseSuspendedAsync(string key)
    {
        try
        {
            var game = AllGames.Select(g => g.Actual).FirstOrDefault(g => g.Key == key);
            if (game == null) { QuickResume.Forget(key); return; }
            QuickMenuComeForward();
            await Task.Delay(120);
            await CloseSuspendedAsync(game);
        }
        catch (Exception) { }
    }

    /// <summary>
    /// 10.9.8: closes a suspended game straight from the menu, which has already asked (press again): it's let go and
    /// its processes are ended in the background, with no SquareDeck screen in front. True when it's gone.
    /// </summary>
    public async Task<bool> QuickMenuCloseSuspendedHereAsync(string key)
    {
        try
        {
            if (!await _quickResumeTurn.WaitAsync(TimeSpan.FromSeconds(5))) return false; // a suspend or resume is still going
            QuickResume.Entry? entry;
            try { entry = QuickResume.Thaw(key); }
            finally { _quickResumeTurn.Release(); }
            if (entry != null)
                await Task.Run(() =>
                {
                    foreach (int pid in entry.Pids)
                    {
                        try
                        {
                            using var p = System.Diagnostics.Process.GetProcessById(pid);
                            if (MenuNeverPause.Contains(p.ProcessName)) continue;
                            p.Kill(entireProcessTree: true);
                        }
                        catch (Exception) { } // already gone
                    }
                });
            QuickResume.Forget(key);
            SyncSuspendedFlags();
            UpdateHomeHints();
            return true;
        }
        catch (Exception) { return false; }
    }

    /// <summary>
    /// 11.0.0: the menu's Close game button, the way closing from Home does it: SquareDeck comes out in front of the game
    /// and plays its "Closing game" animation, with the game's picture, while the game is stopped, then Home. Called
    /// while the menu still has the focus, so Windows lets SquareDeck come forward (asked after the menu had gone, it
    /// was often refused: the game just vanished and the animation played out of sight). A cloud game or another app
    /// closes the way the widget closes it.
    /// </summary>
    public async Task QuickMenuCloseGameAsync()
    {
        try
        {
            QuickMenuUnpause(); // a paused game closes cleanly (and can save) only once it's running again
            if (QuickMenuRunningGame() is not { } game)
            {
                QuickMenuRequest("closegame", new System.Text.Json.Nodes.JsonObject { ["bar"] = false });
                return;
            }
            UpdateLean(hidden: false); // out of its low-power state behind the game, so the animation plays smoothly
            QuickMenuComeForward();
            WindowActivator.ShowOnTop(this);
            await Task.Delay(250); // drawn and in front before the animation starts
            await StopGameAsync(game, confirm: false);
        }
        catch (Exception) { }
    }

    /// <summary>The menu's Restart game button: the game is closed the usual way, then started again.</summary>
    public async Task QuickMenuRestartAsync()
    {
        try
        {
            QuickMenuUnpause();
            if (QuickMenuRunningGame() is not { } game) return;
            QuickMenuComeForward();
            await Task.Delay(120);
            if (await StopGameAsync(game, confirm: false, settleMs: 1500)) await ActivateAsync(game);
        }
        catch (Exception) { }
    }

    // ================================================================ 10.9.7: pause while the menu is open

    private readonly List<int> _menuPaused = new();
    private bool _menuPausing;

    /// <summary>Processes never frozen by the menu's pause, whatever folder they run from.</summary>
    private static readonly HashSet<string> MenuNeverPause = new(StringComparer.OrdinalIgnoreCase)
    {
        "steam", "steamwebhelper", "steamservice", "gameoverlayui", "explorer", "dwm", "csrss", "svchost", "conhost",
        "EpicGamesLauncher", "EpicWebHelper", "GalaxyClient", "EADesktop", "upc", "Battle.net", "XboxPcApp", "GameBar",
        "GameBarFTServer", "SquareDeck", "SquareDeck.Widget", "msedgewebview2", "RuntimeBroker",
    };

    /// <summary>The game is frozen by the menu right now.</summary>
    public bool QuickMenuPaused => _menuPaused.Count > 0;

    /// <summary>Why the menu can't pause what's running, or null when it can.</summary>
    public string? QuickMenuPauseBlocker()
    {
        if (QuickMenuRunningGame() is not { } game) return "Only a game started from SquareDeck can be paused";
        if (IsSuspended(game)) return null;
        return QuickResume.Blocker(game);
    }

    /// <summary>
    /// Freezes the running game while the menu is open (all of its processes, or none), so it stops using the processor,
    /// graphics and battery. Games with anti-cheat are left alone. The menu lets it go when it closes. True when paused.
    /// </summary>
    public async Task<bool> QuickMenuPauseAsync()
    {
        if (_menuPaused.Count > 0) return true;
        if (_menuPausing || QuickMenuPauseBlocker() != null || QuickMenuRunningGame() is not { } game) return false;
        if (IsSuspended(game)) return true; // already frozen by "Pause the game while you're in SquareDeck"
        _menuPausing = true;
        try
        {
            var pids = await GamePidsAsync(game);
            pids = pids.Where(pid =>
            {
                try { using var p = System.Diagnostics.Process.GetProcessById(pid); return !MenuNeverPause.Contains(p.ProcessName); }
                catch (Exception) { return false; }
            }).ToList();
            if (pids.Count == 0 || !QuickMenuOpen || _menuPaused.Count > 0) return false;
            foreach (int pid in pids)
            {
                if (Suspend(pid)) { _menuPaused.Add(pid); continue; }
                QuickMenuUnpause(); // all or nothing: a half-frozen game hangs
                return false;
            }
            Labs.Put("menupaused", string.Join(",", _menuPaused));
            return true;
        }
        catch (Exception) { QuickMenuUnpause(); return false; }
        finally { _menuPausing = false; }
    }

    /// <summary>Lets the game the menu paused carry on. Safe to call any time.</summary>
    public void QuickMenuUnpause()
    {
        if (_menuPaused.Count == 0) return;
        foreach (int pid in _menuPaused) Resume(pid);
        _menuPaused.Clear();
        Labs.Put("menupaused", "");
    }

    // ================================================================ 10.9.8: the menu's vibration

    private long _menuTickAt;

    /// <summary>
    /// The menu feels like the rest of SquareDeck, with the same settings deciding (Settings > Controller): A is one crisp
    /// tap and B a softer double thud ("Vibrate on A and B"); moving between cards, switching tabs and stepping a slider
    /// tick lightly, as in quick settings and the power menu ("Vibrate while moving through menus"). "confirm" is the
    /// first press of something that asks for a second one: two quick taps. Errors buzz by themselves (UiSound.Error).
    /// </summary>
    public void QuickMenuRumble(string kind)
    {
        try
        {
            if (Settings.RumbleStrength <= 0 || !Settings.QuickMenuVibration) return; // 10.9.9: the menu's own switch too
            // The light ticks at most every 110 ms: holding the d-pad or a slider repeats many times a second, and each
            // vibration command goes to the controller the menu is reading, which made the menu feel slow to answer.
            if (kind is "move" or "tab" or "slider")
            {
                long now = Environment.TickCount64;
                if (now - _menuTickAt < 110) return;
                _menuTickAt = now;
            }
            switch (kind)
            {
                case "select": ButtonRumble(back: false); break;
                case "back": ButtonRumble(back: true); break;
                case "confirm" when Settings.RumbleOnButtons: _gamepad.Taps(Settings.RumbleStrength, (10, 85, 38), (0, 0, 55), (10, 85, 38)); break;
                case "move" or "tab" when Settings.RumbleInSettings: Rumble(16); break;
                case "slider" when Settings.RumbleInSettings: Rumble(12); break;
            }
        }
        catch (Exception) { }
    }

    // ================================================================ 10.9.9: the Details tab

    /// <summary>A game by its key (the real one, not the Continue tile standing in for it).</summary>
    public Game? QuickMenuGame(string key) => AllGames.Select(g => g.Actual).FirstOrDefault(g => g.Key == key);

    /// <summary>Hours played in all.</summary>
    public double QuickMenuHours(string key) { try { return Playtime.TotalSeconds(key) / 3600; } catch (Exception) { return 0; } }

    /// <summary>The game's screenshots (Game Bar's Captures folder and Steam's), newest first, found in the background.</summary>
    public Task<List<string>> QuickMenuShotsAsync(Game game, int max) => Task.Run(() => GameCaptures.For(game, max));

    /// <summary>The game's store details (kept from last time when there's a copy).</summary>
    public Task<StoreDetails?> QuickMenuStoreAsync(int appId, CancellationToken ct) => SteamStoreClient.GetDetailsAsync(appId, ct);

    /// <summary>The achievements kept from last time (no waiting), or null.</summary>
    public List<Achievement>? QuickMenuCachedAchievements(int appId) => SteamStoreClient.CachedAchievements(appId);

    /// <summary>The achievements as Steam has them now (null when the profile's game details are private).</summary>
    public Task<List<Achievement>?> QuickMenuAchievementsAsync(int appId, CancellationToken ct) => SteamStoreClient.GetAchievementsAsync(appId, ct);

    /// <summary>The game's unlocks SquareDeck saw happen, newest first (they have a time).</summary>
    public List<UnlockEntry> QuickMenuRecentUnlocks(int appId, int max) =>
        Achievements.Feed.Where(f => f.AppId == appId).OrderByDescending(f => f.When).Take(max).ToList();

    /// <summary>Opens screenshots in SquareDeck's own viewer, from the menu.</summary>
    public void QuickMenuOpenShots(List<string> paths, int index)
    {
        if (paths.Count == 0) return;
        QuickMenuComeForward();
        Push(new ViewerScreen(paths, Math.Clamp(index, 0, paths.Count - 1)));
    }

    /// <summary>Opens the game's full details page in SquareDeck, from the menu.</summary>
    public void QuickMenuOpenDetails(string key)
    {
        if (QuickMenuGame(key) is not { } game) return;
        QuickMenuComeForward();
        Push(new DetailsScreen(game));
    }
}
