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

// MainWindow, continued: launching and stopping games (split out of MainWindow.xaml.cs in 9.2.7; same class).
public partial class MainWindow
{
    // ================================================================ launching and stopping

    /// <summary>What "A" does on a tile: start the game or app (or open the add-app page).</summary>
    public async Task ActivateAsync(Game item)
    {
        // The game or app punches in as it opens (Settings > Home screen > Animations).
        if (item.Actual is { } real && (real.IsGame || real.IsApp) && Motion.PunchIn && !Theme.ReduceMotion)
        {
            // The home row's tile, or (on another page: library, apps, a game's page) the button that was pressed.
            UIElement? target = _screens.Count == 0 ? GameList.ItemContainerGenerator.ContainerFromItem(item) as UIElement : null;
            if (target is not { IsVisible: true } && Keyboard.FocusedElement is UIElement focused && (focused is ButtonBase || focused is ListBoxItem))
                target = focused;
            if (target is { IsVisible: true }) await Motion.PunchAsync(target);
        }
        item = item.Actual; // "Continue playing" stands in for a real game
        if (item.IsAddTile)
        {
            Push(new AddAppScreen());
            return;
        }

        if (item.IsLibraryTile)
        {
            Push(SquareDeck.Screens.Switch2LibraryScreen.Create());
            return;
        }

        if (item.IsCollectionTile)
        {
            OpenCollectionTile(item);
            return;
        }

        if (item.IsMoreAppsTile)
        {
            Push(new AllAppsScreen());
            return;
        }

        if (item.IsApp)
        {
            bool appStarted = InstalledApps.Launch(item.LaunchId);
            StatusText.Text = appStarted ? "" : "Couldn't start " + item.Name + ".";
            if (appStarted)
            {
                // Remembered, so the app opened last moves to the front of the Apps row.
                item.RecentAt = DateTime.Now;
                Library.For(item.Key).LastPlayed = item.RecentAt;
                Library.Save();
                if (_mode == HomeView.Apps) ApplyView();
            }
            return;
        }

        if (item.OnWishlist)
        {
            await OfferWishlistAsync(item);
            return;
        }

        if (!item.IsInstalled)
        {
            await OfferInstallAsync(item);
            return;
        }

        // Already running: go back to it rather than starting it again.
        if (item.IsRunning)
        {
            ReturnToGame(item);
            return;
        }

        // Only one game at a time: the other one has to be stopped first.
        var running = AllGames.FirstOrDefault(g => g.IsRunning && g != item);
        if (running != null && QuickResume.On && QuickResume.Blocker(running.Actual) == null)
        {
            // 9.4.3: Quick Resume: suspend it (to pick up later) or close it.
            UiSound.Error();
            int pick = await AskAsync(running.Name + " is still running",
                $"Suspend it to pick up where you left off later (Quick Resume), or close it. Closing loses any unsaved progress in {running.Name}.",
                "Suspend and start", "Close and start", "Cancel");
            if (pick == 0) { if (!await SuspendToQuickResumeAsync(running)) return; }
            else if (pick == 1) { if (!await StopGameAsync(running, confirm: false, settleMs: 1500)) return; }
            else return;
        }
        else if (running != null)
        {
            UiSound.Error();
            var ask = new GameConfirmScreen(running, running.Name + " is still running",
                $"It has to be stopped before {item.Name} can start. Any unsaved progress in {running.Name} will be lost.",
                "Stop and start", "Still running");
            Push(ask);
            if (!await ask.Result) return;
            // The "Closing software" pop-up stays up a moment longer so Steam notices the game has gone.
            if (!await StopGameAsync(running, confirm: false, settleMs: 1500)) return;
        }

        // Quick Resume: a suspended game picks up where it was instead of starting again (10.0.1: after whatever else was
        // running has been suspended or closed, as for any game). If its processes have gone meanwhile, it starts afresh.
        if (QuickResume.IsSuspended(item.Actual.Key) && await ResumeFromQuickResumeAsync(item)) return;

        if (QuickResume.On && !await MakeRoomForGameAsync(item)) return; // memory for the new game (asks first)

        // An update waiting in Steam: update first, or play the version that's here?
        if (Settings.AskAboutUpdates && item.IsSteam && item.HasUpdate)
        {
            var update = new GameUpdateScreen(item);
            Push(update);
            if (!await update.Result) return;
        }

        if (Settings.LaunchCountdown && !item.IsRunning)
        {
            if (Settings.LaunchCountdownLook == "card")
            {
                var countdown = new CountdownScreen(item, Settings.LaunchCountdownSeconds);
                Push(countdown);
                if (!await countdown.Result) return;
            }
            else
            {
                // Full screen, the Switch 2 way: the cover with the rim draining around it and the seconds rising.
                var countdown = new Switch2CountdownScreen(item, Settings.LaunchCountdownSeconds);
                Push(countdown);
                if (!await countdown.Result) return;
            }
        }

        // Recomp Zone games: a short "recompiling" animation (console machine code in, native PC code out).
        if (item.IsRecomp && !item.IsRunning && Settings.RecompLaunchAnimation)
        {
            var recompile = new RecompileScreen(item);
            Push(recompile);
            await recompile.Result;
        }

        // Performance Boost: free memory first, with its animation. With the launch splash on, the splash fades in
        // over the end of the boost (a cross-fade) instead of the boost closing to the home screen first.
        LaunchSplashScreen? splash = null;
        // 9.4.1: the game's own profile can pick its splash ("none" = no splash for it) and its chime.
        var launchProfile = Library.Find(item.Key)?.Profile;
        string? gameSplash = launchProfile?.LaunchAnimation;
        bool wantSplash = gameSplash == "none" ? false : gameSplash != null || Settings.LaunchSplash || LaunchSplashScreen.SwitchBoot;
        // One decision, one boost: the game's own choice when it has one, otherwise the setting. On in both places
        // still means it runs once.
        bool wantBoost = launchProfile?.PerformanceBoost ?? Settings.PerformanceBoost;
        if (wantBoost && !item.IsRunning)
        {
            var boost = new BoostScreen(item, Settings.BoostAnimation, Settings.BoostRumble) { KeepOpenOnFinish = wantSplash };
            Push(boost);
            await boost.Result;
            if (boost.KeepOpenOnFinish && IsTop(boost))
            {
                splash = new LaunchSplashScreen(item, gameSplash);
                Push(splash);
                boost.Visibility = Visibility.Visible; // stays under the splash while it fades in
                var fade = new System.Windows.Media.Animation.DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(420)) { EasingFunction = new System.Windows.Media.Animation.CubicEase { EasingMode = System.Windows.Media.Animation.EasingMode.EaseOut } };
                fade.Completed += (_, _) => RemoveBelow(boost);
                splash.BeginAnimation(OpacityProperty, fade);
            }
            else if (boost.KeepOpenOnFinish) RemoveBelow(boost);
        }

        // 9.2.5: the splash comes up first, and gets a moment to itself, before anything else happens. It used to wait for
        // the game's display, sound and power settings to be switched and for the game to be handed to Windows or Steam, so
        // there was a pause with nothing on screen and then the splash stuttered in while the game was already loading.
        if (splash == null && wantSplash && !item.IsRunning)
        {
            splash = new LaunchSplashScreen(item, gameSplash);
            Push(splash);
            await Task.Delay(Theme.ReduceMotion ? 60 : 320);
        }

        // Switch to the game's own display / sound / power settings, and quieten Windows, before it starts.
        if (!item.IsRunning) await PrepareLaunchAsync(item);

        bool started;
        if (item.IsCustom || item.IsExternal)
        {
            // (Off the screen's own thread, so the splash keeps moving while Windows starts the program, 9.2.5.)
            started = await Task.Run(() =>
                item.LaunchPath.StartsWith("shell:", StringComparison.OrdinalIgnoreCase)
                    ? ProcessUtil.Open("explorer.exe", item.LaunchPath)       // Xbox / Store game
                : item.LaunchPath.Contains("://")
                    ? ProcessUtil.Open(item.LaunchPath)                       // another launcher's link
                    : Eight.HasLaunchOptions(item) ? Eight.StartWithOptions(item, item.LaunchPath, item.LaunchArgs) // its own launch options (Experimental)
                    : ProcessUtil.Start(item.LaunchPath, item.LaunchArgs));   // a program
            StatusText.Text = started ? "" : "Couldn't start " + item.Name + ". Has it been moved or uninstalled?";
            if (started)
            {
                Library.For(item.Key).LastPlayed = DateTime.Now; // Steam tracks this itself; other games need us to
                Library.Save();
            }
        }
        else
        {
            // Straight from the game's own program when that's switched on (no Steam "Launching…" pop-up over the
            // splash). Steam must already be running; otherwise, or with no program found, the usual Steam link.
            // Experimental: launch options of its own go through Steam's run link, which passes them to the game.
            if (Labs.On("launchopts") && Eight.Args(item.Key).Length > 0)
            {
                started = ProcessUtil.OpenOutside(Eight.SteamRunLink(item));
            }
            // The game's profile decides first: through Steam for one that needs its own launcher, or straight from its program.
            else if (launchProfile?.StartWith != "steam" && (launchProfile?.StartWith == "exe" || Settings.SteamDirectLaunch || Library.Find(item.Key)?.SteamDirect == true) && await Task.Run(() => SteamDirect.SteamIsRunning() ? SteamDirect.FindExe(item, Library.For(item.Key)) : null) is string exe
                && SteamDirect.Start(item, exe))
            {
                started = true;
                _directLaunched[item.AppId] = DateTime.UtcNow;
            }
            else started = await Task.Run(() => ProcessUtil.Open($"steam://rungameid/{item.AppId}"));
            StatusText.Text = started ? "" : "Couldn't start the game. Is Steam installed?";
        }

        if (!started)
        {
            await RestoreLaunchAsync();
            if (splash != null) Pop(splash);
        }

        if (started)
        {
            UiSound.Launch(launchProfile?.LaunchChime);
            CompanionLaunch(item);
            // A splash screen with the cover until the game is running.
            if (wantSplash && !item.IsRunning && splash == null) Push(new LaunchSplashScreen(item, gameSplash));
            _ = CheckWindowsUpdateAsync(atLaunch: true); // a pending restart could cut the session short
            // Move it to the front of the home row straight away.
            item.RecentAt = DateTime.Now;
            NotifyLibraryChanged();
        }
    }

    /// <summary>Ends a running game's processes. Returns false if cancelled or nothing could be stopped.</summary>
    private bool _gameRunningNow;

    /// <summary>View on the running game's tile on Home: asks, then closes it (9.2.6).</summary>
    private async Task QuitFromHomeAsync(Game game)
    {
        UiSound.Select();
        // 9.4.3: with Quick Resume on, View offers both: suspend it (pick up later) or quit it.
        if (QuickResume.On && QuickResume.Blocker(game.Actual) == null)
        {
            int pick = await AskAsync(game.Name, "Suspend it to pick up where you left off later, or quit it. Quitting loses any unsaved progress.",
                "Suspend", "Quit game", "Cancel");
            if (pick == 0) { await SuspendToQuickResumeAsync(game); return; }
            if (pick != 1) return;
            if (await StopGameAsync(game, confirm: false)) { UpdateRunningBanner(); UpdateHomeHints(); }
            return;
        }
        if (await StopGameAsync(game, confirm: true)) { UpdateRunningBanner(); UpdateHomeHints(); }
    }

    public async Task<bool> StopGameAsync(Game game, bool confirm, int settleMs = 0)
    {
        // 9.2.7: the "Continue where you left off" tile stands in for the game; it has no folder of its own, so closing
        // it found nothing to stop. It's always the real game that's closed.
        game = game.Actual;
        if (confirm)
        {
            // Asked like the Switch does: "Close the software you are currently using?", Cancel | Close.
            var ask = new GameConfirmScreen(game, "Close the game you are currently playing?",
                "Any unsaved progress in " + game.Name + " will be lost.", "Close");
            Push(ask);
            if (!await ask.Result) return false;
        }

        // Like a console: a "Closing software" pop-up, with the game's picture, that stays until the game has really
        // gone. Shown in front of the game, even when it's closed from the in-game menu.
        ResumeGame(); // a paused game closes cleanly (and can save) only once it's running again
        var busy = new GameBusyScreen(game, "Closing game"); // 9.2.7: "game", not "software"
        HoldVisible(true);
        Push(busy);
        int killed = 0;
        try
        {
            var shownAt = DateTime.UtcNow;
            // The closing animation plays for three seconds before the game is told to stop, so it's always seen
            // (some games close so fast it used to flash by).
            await Task.Delay(3000);
            string? exe = ExactProgram(game);
            string? dir = exe == null && !string.IsNullOrEmpty(game.InstallDir) && Directory.Exists(game.InstallDir) ? game.InstallDir : null;

            if (exe != null) killed = await Task.Run(() => ProcessUtil.KillByPath(exe));
            else if (dir != null) killed = await Task.Run(() => ProcessUtil.KillProcessesUnder(dir));
            // Nothing in its folder: the program seen showing the game's window last time (some games run from elsewhere).
            if (killed == 0 && Library.Find(game.Key)?.SteamExeSeen is { Length: > 0 } seen && File.Exists(seen))
            {
                killed = await Task.Run(() => ProcessUtil.KillByPath(seen));
                if (killed > 0) exe = seen;
            }

            if (killed > 0)
            {
                // Some games take a few seconds to let go (saving, anti-cheat, their own launcher).
                for (int i = 0; i < 40 && await Task.Run(() => ProcessUtil.IsRunning(exe, dir)); i++)
                {
                    await Task.Delay(250);
                    if (i == 12) // still there after three seconds: ask again, in case something restarted it
                    {
                        if (exe != null) await Task.Run(() => ProcessUtil.KillByPath(exe));
                        else if (dir != null) await Task.Run(() => ProcessUtil.KillProcessesUnder(dir));
                    }
                }
                if (settleMs > 0) await Task.Delay(settleMs);
                // Long enough to read, even when the game closes instantly.
                var remaining = TimeSpan.FromMilliseconds(900) - (DateTime.UtcNow - shownAt);
                if (remaining > TimeSpan.Zero) await Task.Delay(remaining);
            }
        }
        finally
        {
            Pop(busy);
            HoldVisible(false);
        }

        if (killed == 0)
        {
            await AskAsync("Couldn't stop " + game.Name,
                "No running program was found in the game's folder. Close it from the game itself or from Steam.", "OK");
            return false;
        }

        if (game.IsSteam) { _stoppedAt[game.AppId] = DateTime.UtcNow; _stoppedByUs.Add(game.AppId); }
        game.IsRunning = false;
        if (_continueTile?.Target == game) _continueTile.IsRunning = false;
        UpdateRunningBanner();
        return true;
    }

    /// <summary>
    /// For games identified by one program rather than a folder (custom games and Steam shortcuts,
    /// whose folder may be shared with other things): that program's path. Null otherwise.
    /// </summary>
    /// <summary>
    /// Notes which program is the game (the one in its folder that shows the game's window), so "Start Steam games
    /// directly" can start that same program next time instead of guessing.
    /// </summary>
    private async Task RememberSteamProgramAsync(Game game)
    {
        if (string.IsNullOrEmpty(game.InstallDir)) return;
        try
        {
            for (int i = 0; i < 12 && game.IsRunning; i++)
            {
                await Task.Delay(5000);
                var program = await Task.Run(() => ProcessUtil.FindGameWindowProgram(null, game.InstallDir));
                if (program == null) continue;
                var entry = Library.For(game.Key);
                if (!string.Equals(entry.SteamExeSeen, program, StringComparison.OrdinalIgnoreCase))
                {
                    entry.SteamExeSeen = program;
                    Library.Save();
                }
                return;
            }
        }
        catch (Exception) { }
    }

    /// <summary>
    /// Game options > "Start directly" (shown while "Start Steam games directly" is off in Settings): this game alone
    /// starts from its own program, found automatically or the one you choose; or back to starting through Steam.
    /// </summary>
    private async Task ChooseSteamProgramAsync(Game game)
    {
        var entry = Library.For(game.Key);
        string now = entry.SteamDirect ? "On  \u00B7  " + SteamDirect.Describe(game, entry) : "Off (it starts through Steam)";
        int choice = await AskAsync("Start directly",
            "Starts this game from its own program instead of through Steam (no Steam \"Launching…\" pop-up). Steam still has to be running.\n\nNow: " + now +
            (string.IsNullOrEmpty(game.InstallDir) ? "" : "\nGame folder: " + game.InstallDir),
            "On (find the program automatically)", "On, and choose the program…", "Off", "Cancel");
        if (choice == 0) { entry.SteamDirect = true; entry.SteamExe = null; entry.SteamExeSeen = null; }
        else if (choice == 1)
        {
            var picked = await PickFileAsync("Choose the game's program", new[] { ".exe" });
            if (picked == null) return;
            entry.SteamDirect = true;
            entry.SteamExe = picked;
        }
        else if (choice == 2) entry.SteamDirect = false;
        else return;
        Library.Save();
    }

    internal static string? ExactProgram(Game game)
    {
        bool byProgram = game.IsCustom || (game.IsExternal && string.IsNullOrEmpty(game.InstallDir));
        return byProgram && game.LaunchPath.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)
            ? game.LaunchPath
            : null;
    }

    private async void PollRunning()
    {
        if (_pollingRunning) return;
        _pollingRunning = true;
        try
        {
            // Steam says which of its games are running; everything else is matched against running programs.
            var ids = _steam.Select(g => g.AppId).ToList();
            var others = _external.Concat(_custom).ToList();
            var (steamRunning, programs) = await Task.Run(() => (
                SteamLibrary.GetRunningAppIds(ids),
                others.Count > 0 || _stoppedByUs.Count > 0 || _directLaunched.Count > 0 ? ProcessUtil.GetRunningImagePaths() : new List<string>()));

            var now = DateTime.UtcNow;
            foreach (var g in _steam)
            {
                // Steam takes a few seconds to clear its flag after we end a game.
                bool justStopped = _stoppedAt.TryGetValue(g.AppId, out var at) && now - at < TimeSpan.FromSeconds(8);
                bool flagged = steamRunning.Contains(g.AppId);
                if (!flagged) _stoppedByUs.Remove(g.AppId); // Steam has caught up
                else if (_stoppedByUs.Contains(g.AppId) && !justStopped)
                {
                    // We closed it, but Steam still says "running" (it can hold that for a long time while it
                    // syncs saves). Believe the processes instead, so the "is running" label doesn't linger.
                    string? prefix = string.IsNullOrEmpty(g.InstallDir) ? null : g.InstallDir.TrimEnd('\\') + "\\";
                    flagged = prefix != null && programs.Any(p => p.StartsWith(prefix, StringComparison.OrdinalIgnoreCase));
                }
                if (_directLaunched.TryGetValue(g.AppId, out var launchedAt))
                {
                    string? prefix = string.IsNullOrEmpty(g.InstallDir) ? null : g.InstallDir.TrimEnd('\\') + "\\";
                    bool alive = prefix != null && programs.Any(p => p.StartsWith(prefix, StringComparison.OrdinalIgnoreCase));
                    flagged = alive; // its processes say when it's running, whatever Steam's flag says
                    if (!alive && now - launchedAt > TimeSpan.FromSeconds(20)) _directLaunched.Remove(g.AppId);
                }
                g.IsRunning = flagged && !justStopped;
            }
            foreach (var g in others)
            {
                if (ExactProgram(g) is string exe)
                    g.IsRunning = programs.Any(p => string.Equals(p, exe, StringComparison.OrdinalIgnoreCase));
                else if (!string.IsNullOrEmpty(g.InstallDir))
                {
                    var prefix = g.InstallDir.TrimEnd('\\') + "\\";
                    g.IsRunning = programs.Any(p => p.StartsWith(prefix, StringComparison.OrdinalIgnoreCase));
                }
            }
            // 9.4.3: a game suspended in Quick Resume isn't running, whatever its processes and Steam say.
            if (QuickResume.Count > 0)
                foreach (var g in _steam.Concat(others))
                    if (g.IsRunning && QuickResume.IsSuspended(g.Key)) g.IsRunning = false;
            if (_continueTile?.Target is { } continuing && _continueTile.IsRunning != continuing.IsRunning)
            {
                _continueTile.IsRunning = continuing.IsRunning;
                _continueTile.Subtitle = ContinueSubtitle(continuing);
            }

            // Steam games starting and stopping: note what was unlocked before, look for new ones after.
            foreach (var g in _steam)
            {
                bool was = _steamWasRunning.Contains(g.AppId);
                if (g.IsRunning && !was)
                {
                    _steamWasRunning.Add(g.AppId);
                    _ = SnapshotAchievementsAsync(g);
                    _ = RememberSteamProgramAsync(g);
                }
                else if (!g.IsRunning && was)
                {
                    _steamWasRunning.Remove(g.AppId);
                    _ = CheckAchievementsAsync(g);
                }
            }

            BackUpClosedRecomps();
            UpdateRunningBanner();
            TrackPlaytime();
            TrackSessions();

            // A game just closed: come back to the front, with the focus, so the controller works straight away.
            bool anyRunning = AllGames.Any(g => g.IsRunning);
            if (_anyGameWasRunning && !anyRunning && Settings.ReturnToLauncher)
                ComeBackAfterGame();
            _anyGameWasRunning = anyRunning;
        }
        catch (Exception)
        {
            // Never let a failed check stop the timer.
        }
        finally
        {
            _pollingRunning = false;
        }
    }

    private readonly HashSet<string> _recompsRunning = new();

    /// <summary>A recomp started from its tile on Home just closed: its saves are copied (Recomp Zone does it for its own).</summary>
    private void BackUpClosedRecomps()
    {
        foreach (var g in _custom.Where(g => g.IsRecomp))
        {
            if (g.IsRunning) { _recompsRunning.Add(g.LaunchId); continue; }
            if (!_recompsRunning.Remove(g.LaunchId)) continue;
            string id = g.LaunchId["recomp-".Length..];
            _ = Task.Run(async () => { if (RecompZone.InstalledFor(id) is { } install) await RecompSaves.AutomaticAsync(install, "After playing"); });
        }
    }

    // ---------------------------------------------------------------- achievements and pop-ups

    private async Task SnapshotAchievementsAsync(Game game)
    {
        if (!Settings.AchievementToasts) return;
        try
        {
            var all = await Task.Run(() => SteamStoreClient.GetAchievementsAsync(game.AppId, CancellationToken.None));
            if (all != null) Achievements.SetBaseline(game.AppId, all);
        }
        catch (Exception) { }
    }

    private async Task CheckAchievementsAsync(Game game)
    {
        if (!Settings.AchievementToasts) return; // (the session summary is then shown straight away instead)
        try
        {
            // Steam's public page can lag behind the game by a little, so look twice.
            foreach (var wait in new[] { 8, 60 })
            {
                await Task.Delay(TimeSpan.FromSeconds(wait));
                var all = await Task.Run(() => SteamStoreClient.GetAchievementsAsync(game.AppId, CancellationToken.None));
                if (all == null)
                {
                    FinishPendingSummary(game, null); // profile not public: report the session without a count
                    return;
                }
                Achievements.NoteProgress(game.AppId, all);
                var fresh = Achievements.TakeNew(game.AppId, game.Name, all);
                FinishPendingSummary(game, fresh.Count);
                foreach (var a in fresh)
                    ShowToast("ACHIEVEMENT UNLOCKED", a.Name, game.Name, a.Icon, "achievement", game: game);
            }
        }
        catch (Exception) { }
    }

    /// <summary>Queues a small pop-up in the bottom-right corner. They show one at a time.</summary>
    public void ShowToast(string heading, string title, string detail, string iconUrl, string kind = "info", ImageSource? picture = null, Game? game = null, bool remember = true)
    {
        // Behind a game SquareDeck keeps quiet: nothing pops up, buzzes, plays or flashes. What would have shown is
        // still kept in the notification center (below), to read once you're back.
        bool quiet = QuietBehindGame;
        if (!quiet && kind == "achievement") CompanionReact("jump");
        if (!quiet && remember) { AllyControl.React(kind == "achievement" ? "achievement" : "notify", notification: true); CompanionNoticeToast(heading, title); }
        // Everything that pops up is also kept in the notification center (with its game, for the icon there),
        // except quick confirmations of something you just did.
        if (remember)
        {
            Notifications.Add(kind, title, detail, iconUrl, game?.Key ?? "");
            UpdateBell();
        }
        if (quiet) return;
        _toasts.Enqueue((heading, title, detail, iconUrl, picture, kind, game));
        if (!_toastShowing) _ = RunToastsAsync();
    }

    /// <summary>A game is being played with SquareDeck out of sight behind it: no pop-ups, rumble, sounds or light flashes from SquareDeck.</summary>
    private bool QuietBehindGame => _backgroundMode && AllGames.Any(g => g.IsRunning);

    private async Task RunToastsAsync()
    {
        _toastShowing = true;
        try
        {
            while (_toasts.Count > 0)
            {
                var (heading, title, detail, iconUrl, picture, kind, game) = _toasts.Dequeue();
                // Feel it as it pops up: a soft rising double tap with haptic patterns on, else one plain pulse.
                if (Settings.RumbleOnNotifications)
                {
                    if (Settings.HapticPatterns && Settings.RumbleStrength > 0) _gamepad.Taps(Settings.RumbleStrength, (0, 45, 50), (0, 0, 60), (30, 80, 70));
                    else Rumble(110);
                }
                if (Labs.On("s2toast")) { await RunSwitch2ToastAsync(heading, title, detail, iconUrl, picture, kind, game); continue; }

                var icon = new Image { Width = 56, Height = 56, Margin = new Thickness(0, 0, 14, 0), Stretch = Stretch.UniformToFill };
                if (picture != null) icon.Source = picture;
                else if (iconUrl.Length > 0) _ = LoadToastIconAsync(icon, iconUrl);
                else icon.Visibility = Visibility.Collapsed;

                var text = new StackPanel { VerticalAlignment = VerticalAlignment.Center, MaxWidth = 360 };
                var top = Ui.Text(heading, 12, "AccentBrush", bold: true);
                text.Children.Add(top);
                text.Children.Add(Ui.Text(title, 20, "FgBrush", bold: true));
                text.Children.Add(Ui.Text(detail, 15, "SubtleBrush"));

                var content = new StackPanel { Orientation = Orientation.Horizontal };
                content.Children.Add(icon);
                content.Children.Add(text);

                var slide = new TranslateTransform(0, 30);
                var toast = new Border
                {
                    Child = content,
                    Padding = new Thickness(14),
                    CornerRadius = new CornerRadius(8),
                    BorderThickness = new Thickness(2),
                    HorizontalAlignment = HorizontalAlignment.Right,
                    VerticalAlignment = VerticalAlignment.Bottom,
                    Margin = new Thickness(0, 0, 40, 96),
                    RenderTransform = slide,
                    Opacity = 0
                };
                toast.SetResourceReference(Border.BackgroundProperty, "CircleBrush");
                toast.SetResourceReference(Border.BorderBrushProperty, "AccentBrush");
                // Tap (or click) it to open what it's about; it goes away straight after.
                var tapped = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
                toast.Cursor = System.Windows.Input.Cursors.Hand;
                toast.MouseLeftButtonUp += (_, e) =>
                {
                    e.Handled = true;
                    if (!tapped.TrySetResult()) return;
                    OpenNotification(kind, title, detail, game);
                };
                ToastLayer.Children.Add(toast);

                var quick = TimeSpan.FromMilliseconds(300);
                toast.BeginAnimation(OpacityProperty, new System.Windows.Media.Animation.DoubleAnimation(0, 1, quick));
                slide.BeginAnimation(TranslateTransform.YProperty, new System.Windows.Media.Animation.DoubleAnimation(30, 0, quick));
                UiSound.Toast();

                // Accessibility can keep them up longer, to read them.
                await Task.WhenAny(Task.Delay(Settings.ToastSeconds > 0 ? Settings.ToastSeconds * 1000 : 4500), tapped.Task);
                toast.IsHitTestVisible = false;
                toast.BeginAnimation(OpacityProperty, new System.Windows.Media.Animation.DoubleAnimation(1, 0, quick));
                await Task.Delay(340);
                ToastLayer.Children.Remove(toast);
            }
        }
        finally
        {
            _toastShowing = false;
        }
    }

    /// <summary>
    /// Experimental "Switch 2 style notifications": the pop-up as a Switch 2 style card in the UI style's colors. A soft
    /// rounded panel in the card color with a thin line around it, the icon in a rounded square, the heading as a short
    /// accent bar and its name, and a slim bar along the bottom that runs down while it's up. Slides in from the right.
    /// </summary>
    private async Task RunSwitch2ToastAsync(string heading, string title, string detail, string iconUrl, ImageSource? picture, string kind, Game? game)
    {
        Switch2Settings.Refresh();
        Brush B(Color c) { var b = new SolidColorBrush(c); b.Freeze(); return b; }
        var accent = Switch2Settings.Blue;

        var icon = new Image { Width = 60, Height = 60, Stretch = Stretch.UniformToFill };
        if (picture != null) icon.Source = picture;
        else if (iconUrl.Length > 0) _ = LoadToastIconAsync(icon, iconUrl);
        var iconBox = new Border
        {
            Width = 60, Height = 60, CornerRadius = new CornerRadius(14), Margin = new Thickness(0, 0, 16, 0), ClipToBounds = true,
            Background = B(Switch2Settings.Off), Child = icon, VerticalAlignment = VerticalAlignment.Center,
            Visibility = picture != null || iconUrl.Length > 0 ? Visibility.Visible : Visibility.Collapsed
        };
        iconBox.Clip = new RectangleGeometry(new Rect(0, 0, 60, 60), 14, 14);

        // The heading as the Switch 2 pages title a section: a short bar in the accent color, then the name.
        var head = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 4) };
        head.Children.Add(new Border { Width = 4, Height = 14, CornerRadius = new CornerRadius(2), Background = B(accent), Margin = new Thickness(0, 0, 8, 0), VerticalAlignment = VerticalAlignment.Center });
        head.Children.Add(new TextBlock { Text = heading.Length > 0 ? char.ToUpper(heading[0]) + heading[1..].ToLowerInvariant() : "", FontSize = 13, FontWeight = FontWeights.SemiBold, Foreground = B(accent) });
        var text = new StackPanel { VerticalAlignment = VerticalAlignment.Center, MaxWidth = 360 };
        text.Children.Add(head);
        text.Children.Add(new TextBlock { Text = title, FontSize = 19, FontWeight = FontWeights.SemiBold, Foreground = B(Switch2Settings.Text), TextTrimming = TextTrimming.CharacterEllipsis });
        if (detail.Length > 0) text.Children.Add(new TextBlock { Text = detail, FontSize = 14, Foreground = B(Switch2Settings.Subtle), TextWrapping = TextWrapping.Wrap, MaxHeight = 40, TextTrimming = TextTrimming.CharacterEllipsis });

        var row = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(16, 14, 22, 16) };
        row.Children.Add(iconBox);
        row.Children.Add(text);

        // The time left, as a slim bar along the bottom.
        var timer = new ScaleTransform(1, 1);
        var bar = new Border { Height = 3, CornerRadius = new CornerRadius(1.5), Background = B(accent), Margin = new Thickness(18, 0, 18, 7), VerticalAlignment = VerticalAlignment.Bottom, RenderTransform = timer, Opacity = 0.85 };
        var body = new Grid();
        body.Children.Add(row);
        body.Children.Add(bar);

        var slide = new TranslateTransform(80, 0);
        var toast = new Border
        {
            Child = body,
            MinWidth = 340,
            CornerRadius = new CornerRadius(20),
            BorderThickness = new Thickness(1),
            Background = B(Switch2Settings.Card),
            BorderBrush = B(Switch2Settings.Line),
            HorizontalAlignment = HorizontalAlignment.Right,
            VerticalAlignment = VerticalAlignment.Bottom,
            Margin = new Thickness(0, 0, 36, 92),
            RenderTransform = slide,
            Opacity = 0,
            Effect = new System.Windows.Media.Effects.DropShadowEffect { BlurRadius = 28, ShadowDepth = 6, Direction = 270, Opacity = 0.35, Color = Colors.Black },
            Cursor = System.Windows.Input.Cursors.Hand
        };
        var tapped = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        toast.MouseLeftButtonUp += (_, e) =>
        {
            e.Handled = true;
            if (!tapped.TrySetResult()) return;
            OpenNotification(kind, title, detail, game);
        };
        ToastLayer.Children.Add(toast);

        int stay = Settings.ToastSeconds > 0 ? Settings.ToastSeconds * 1000 : 4500;
        var ease = new System.Windows.Media.Animation.CubicEase { EasingMode = System.Windows.Media.Animation.EasingMode.EaseOut };
        toast.BeginAnimation(OpacityProperty, new System.Windows.Media.Animation.DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(260)));
        slide.BeginAnimation(TranslateTransform.XProperty, new System.Windows.Media.Animation.DoubleAnimation(80, 0, TimeSpan.FromMilliseconds(380)) { EasingFunction = ease });
        bar.Loaded += (_, _) => timer.CenterX = 0;
        timer.BeginAnimation(ScaleTransform.ScaleXProperty, new System.Windows.Media.Animation.DoubleAnimation(1, 0, TimeSpan.FromMilliseconds(stay)) { BeginTime = TimeSpan.FromMilliseconds(300) });
        UiSound.Toast();

        await Task.WhenAny(Task.Delay(stay), tapped.Task);
        toast.IsHitTestVisible = false;
        var away = TimeSpan.FromMilliseconds(260);
        toast.BeginAnimation(OpacityProperty, new System.Windows.Media.Animation.DoubleAnimation(1, 0, away));
        slide.BeginAnimation(TranslateTransform.XProperty, new System.Windows.Media.Animation.DoubleAnimation(0, 60, away) { EasingFunction = new System.Windows.Media.Animation.CubicEase { EasingMode = System.Windows.Media.Animation.EasingMode.EaseIn } });
        await Task.Delay(300);
        ToastLayer.Children.Remove(toast);
    }

    /// <summary>
    /// Opens what a notification is about: the game's page (achievements, downloads, play sessions), the Friends page,
    /// quick settings for the battery, the notification center for Windows notifications, or else the full text.
    /// </summary>
    public void OpenNotification(string kind, string title, string detail, Game? game)
    {
        UiSound.Select();
        // A session summary opens that session, with its screenshots (Your play time when it isn't on record).
        if (kind == "session") { if (!OpenSessionSummary(title)) Push(new PlaytimeScreen()); return; }
        // 9.3.0: a wishlist game out now or on sale: its Steam store page, to buy it.
        if (kind.StartsWith("store:", StringComparison.Ordinal) && int.TryParse(kind[6..], out var storeId) && storeId > 0)
        {
            SquareDeck.Screens.WishTabs.OpenStore(storeId);
            return;
        }
        if (game != null && game.IsGame) { Push(new DetailsScreen(game)); return; }
        switch (kind)
        {
            case "friend": Push(new FriendsScreen()); return;
            case "battery": Push(new QuickSettingsScreen()); return;
            case "framegen": _ = OfferFrameGenUpdateAsync(); return;
            case "drive": OpenDriveNotification(title); return;
            case "windows": Push(new NotificationsScreen()); return;
            case "download" when _installing != null: Push(new DetailsScreen(_installing)); return;
        }
        _ = AskAsync(title, detail.Length > 0 ? detail : null, "OK");
    }

    private static async Task LoadToastIconAsync(Image view, string url) =>
        view.Source = await Task.Run(() => ImageLoader.FromUrlAsync(url, 112));

    /// <summary>Adds the time since the last check to every game that is running.</summary>
    private void TrackPlaytime()
    {
        var now = DateTime.UtcNow;
        // Capped so a sleep / resume gap is never counted as play time.
        double elapsed = Math.Min((now - _lastPlaytimeTick).TotalSeconds, 10);
        _lastPlaytimeTick = now;

        bool any = false;
        foreach (var g in AllGames.Where(g => g.IsRunning))
        {
            Playtime.Add(g.Key, g.Name, elapsed);
            any = true;
        }
        if (any && now - _lastPlaytimeSave > TimeSpan.FromSeconds(60))
        {
            _lastPlaytimeSave = now;
            Playtime.Save();
        }
    }

    /// <summary>Re-reads Steam's update state so "Update queued" / "Updating 40%" stay current.</summary>
    private async void RefreshUpdateStates()
    {
        if (WokeWithin(10)) return;
        ProcessInstallQueue();
        if (_steam.Count == 0) return;
        try
        {
            var states = await Task.Run(SteamLibrary.GetUpdateStates);
            foreach (var g in _steam.ToList())
            {
                if (!states.TryGetValue(g.AppId, out var text)) continue;
                bool fresh = _steamFresh.Contains(g.AppId); // added to the library while it was still downloading
                bool finished = text.Length == 0 && (fresh || g.UpdateText.StartsWith("Updating"));
                g.UpdateText = text;
                if (!finished) continue;
                _steamFresh.Remove(g.AppId);
                if (fresh && await Task.Run(() => SteamLibrary.SizeOf(g.AppId)) is > 0 and var size) g.SizeOnDisk = size;
                if (_justInstalled == g.AppId) { _justInstalled = 0; continue; }
                ShowToast("DOWNLOAD", g.Name, fresh ? "has finished installing" : "has finished updating", "", "download", game: g);
                AllyControl.React("download");
            }
            if (GameList.SelectedItem is Game selected) InfoText.Text = selected.InfoLine;
        }
        catch (Exception) { }
    }

    private bool _tdpHadGame; // a game was running at the last check: its closing ends the session's power limit

    private void UpdateRunningBanner()
    {
        var running = AllGames.FirstOrDefault(g => g.IsRunning);
        // 9.2.6: the footer no longer shows the running game with a Stop button: View on the game's own tile quits it.
        RunningPanel.Visibility = Visibility.Collapsed;
        _gameRunningNow = running != null;
        CompanionGameState(running != null);
        PauseParallaxForGame(running != null); // the parallax rests while a game runs
        // Checked every second while a game runs, so SquareDeck is back quickly once it closes.
        var interval = TimeSpan.FromSeconds(running == null ? 2 : 1);
        if (_runningTimer.Interval != interval) _runningTimer.Interval = interval;
        UpdateGpuSaver(); // hand the graphics memory to the game while it runs
        UpdateHomeHints(); // "Back to game" only shows while one is running
        // The Ally's lights while playing: off, or the game's own effect (game profile, its cover's colors by default).
        AllyControl.SetRunning(running, running == null ? null : Library.Find(running.Key)?.Profile);
        if (SquareEq.On) SquareEq.SetRunning(running, running == null ? null : Library.Find(running.Key)?.Profile); // the game's EQ
        UpdateAmdMetrics(running);
        UpdateFrameGen(running); // frames made on the NPU
        UpdateGameMusic(running); // the game's own music on Spotify
        AmdGraphics.SetRunning(running, running == null ? null : Library.Find(running.Key)?.Profile); // the game's own AMD switches
        if (running != null)
        {
            _tdpHadGame = true;
            CheckStuckGame(running);
            EnsureRunningMarquee();
            string label = running.Name + " is running";
            if (RunningText.Text != label) RunningText.Text = label;
            ShowRunningIcon(running);
        }
        else
        {
            if (_stopFocused) SetStopFocus(false); // the game closed while Stop was highlighted
            // Back to the everyday limit once the game has closed.
            // Only when a game has just closed. This used to run every two seconds with no game open, which
            // threw away a limit set from the Game Bar widget or the quick menu moments after it was applied.
            if (_tdpHadGame) OnGameJustClosed(); // back in front with the controller on Home (MainWindow.GameCare.cs)
            if (_tdpHadGame || TdpControl.GameProfile != null) { _tdpHadGame = false; TdpControl.SetGame(null); }
            // And no frame cap left in AMD's driver.
            LiftStrayCap();
        }
    }

    private MarqueeText? _runningMarquee;
    private Game? _runningIconFor;
    private ImageSource? _runningIconCover;

    /// <summary>The game's name scrolls when it's longer than the space for it.</summary>
    private void EnsureRunningMarquee()
    {
        if (_runningMarquee != null || RunningText.Parent is not Panel panel) return;
        int index = panel.Children.IndexOf(RunningText);
        panel.Children.Remove(RunningText);
        _runningMarquee = new MarqueeText(RunningText) { MaxWidth = 190, VerticalAlignment = VerticalAlignment.Center, Margin = RunningText.Margin };
        RunningText.Margin = new Thickness(0);
        panel.Children.Insert(index, _runningMarquee);
    }

    /// <summary>The running game's own icon (or cover) instead of a green dot; the dot stays if it has no picture.</summary>
    private void ShowRunningIcon(Game game)
    {
        // Called every second while a game runs: the picture is only made again when the game (or its art) changed.
        if (ReferenceEquals(_runningIconFor, game) && ReferenceEquals(_runningIconCover, game.Cover)) return;
        _runningIconFor = game;
        _runningIconCover = game.Cover;
        if (game.Cover == null)
        {
            RunningIcon.Visibility = Visibility.Collapsed;
            RunningDot.Visibility = Visibility.Visible;
            return;
        }
        if (game.UsesIcon)
        {
            RunningIcon.Background = game.TileBackground ?? (Brush?)TryFindResource("CircleBrush");
            RunningIcon.Child = new Image { Source = game.Cover, Margin = new Thickness(game.IconFills ? 0 : 4), Stretch = game.IconFills ? Stretch.UniformToFill : Stretch.Uniform };
        }
        else
        {
            RunningIcon.Background = new ImageBrush(game.Cover) { Stretch = Stretch.UniformToFill };
            RunningIcon.Child = null;
        }
        StyleRunningIcon(); // Experimental "Cover styles": the icon shape
        RunningIcon.Visibility = Visibility.Visible;
        RunningDot.Visibility = Visibility.Collapsed;
    }

    /// <summary>
    /// Brings the running game back in front of the launcher. It never starts the game: if the game
    /// turns out to have closed, the launcher just says so.
    /// </summary>
    private void ReturnToGame(Game game)
    {
        string? exe = ExactProgram(game);
        string? dir = exe == null && !string.IsNullOrEmpty(game.InstallDir) ? game.InstallDir : null;
        if (ProcessUtil.FocusWindow(exe, dir)) return;

        if (!ProcessUtil.IsRunning(exe, dir))
        {
            // Our "running" mark was out of date (the game closed a moment ago, or Steam hadn't caught up).
            game.IsRunning = false;
            if (game.IsSteam) { _stoppedAt[game.AppId] = DateTime.UtcNow; _stoppedByUs.Add(game.AppId); }
            UpdateRunningBanner();
            StatusText.Text = game.Name + " is no longer running.";
            return;
        }
        StatusText.Text = "Couldn't switch to " + game.Name + ". Use Alt+Tab.";
    }

    private async void StopRunning_Click(object sender, RoutedEventArgs e)
    {
        var running = AllGames.FirstOrDefault(g => g.IsRunning);
        if (running != null) await StopGameAsync(running, confirm: true);
    }
}
