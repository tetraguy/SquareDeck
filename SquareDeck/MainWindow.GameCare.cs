using System.Windows;
using SquareDeck.Screens;
using SquareDeck.Services;

namespace SquareDeck;

/// <summary>
/// Looking after a game from start to finish:
/// - When a game closes, SquareDeck comes back to the front with the controller on Home, even when the game's store
///   launcher took the front instead.
/// - When a game never appears, it says what it can tell (offline, the store isn't running, the store has a window
///   waiting) and offers to show the store or try again, instead of the splash just going away.
/// - Stuck game detector (off to start with): a game still running with no window for two minutes is offered to be closed.
/// </summary>
public partial class MainWindow
{
    /// <summary>A game has just closed (called once, from the running-game check).</summary>
    private void OnGameJustClosed()
    {
        _stuckSince = null;
        _stuckAsked = null;
        if (!Settings.FocusAfterGame) return;
        _ = ReturnToFrontAsync();
    }

    private async Task ReturnToFrontAsync()
    {
        // Three looks over about five seconds: launchers tend to show themselves a moment after the game has gone.
        foreach (int wait in new[] { 600, 1600, 2800 })
        {
            await Task.Delay(wait);
            if (AllGames.Any(g => g.IsRunning)) return; // another game is still open (or one was started meanwhile)
            // In front already, or you've gone somewhere of your own choosing: only a store's launcher is taken over.
            bool store = false;
            try { store = await Task.Run(() => StoreWindows.InFront() != null); } catch (Exception) { }
            if (IsActive && !store) { FocusHomeIfBare(); continue; }
            if (!IsActive && !store && wait != 600) continue;
            try
            {
                if (WindowState == WindowState.Minimized) WindowState = WindowState.Normal;
                WindowActivator.BringToFront(this);
            }
            catch (Exception) { }
            FocusHomeIfBare();
        }
    }

    /// <summary>With no page open, the highlight goes back to the games row, so the controller works at once.</summary>
    private void FocusHomeIfBare()
    {
        try
        {
            if (_screens.Count > 0 || !IsActive) return;
            if (!GameList.IsKeyboardFocusWithin && _topIndex < 0 && _buttonIndex < 0)
                (GameList.ItemContainerGenerator.ContainerFromItem(GameList.SelectedItem) as UIElement)?.Focus();
        }
        catch (Exception) { }
    }

    // ---------------------------------------------------------------- a game that never appeared

    /// <summary>The splash gave up waiting: says what can be told, and offers the store's window or another try.</summary>
    public async void LaunchNeverAppeared(Game game)
    {
        try
        {
            if (game.IsRunning || _launchHelpOpen) return;
            _launchHelpOpen = true;
            string? store = StoreWindows.StoreOf(game);
            bool online = true, storeRunning = false, storeWindow = false;
            try
            {
                online = System.Net.NetworkInformation.NetworkInterface.GetIsNetworkAvailable();
                if (store != null)
                {
                    storeRunning = await Task.Run(() => StoreWindows.IsRunning(store));
                    storeWindow = storeRunning && await Task.Run(() => StoreWindows.VisibleWindow(store) != IntPtr.Zero);
                }
            }
            catch (Exception) { }

            string why =
                storeWindow ? $"{store} has a window open. It may be asking you to sign in, accept an agreement, or finish an update before the game can start."
                : store != null && !storeRunning ? $"{store} isn't running, so it couldn't start the game. It may not be installed, or it closed while starting."
                : !online ? "This device is offline. Some games and stores need a connection to start."
                : store != null ? $"{store} is running but the game didn't open. It may be updating, checking files, or waiting on something in its own window."
                : "Its program didn't open a window. The file may have moved, or it may need something else running first.";
            var options = new List<string>();
            if (storeWindow) options.Add("Show " + store);
            options.Add("Try again");
            options.Add("OK");
            UiSound.Error();
            int pick = await AskAsync(game.Name + " didn't start", why, options.ToArray());
            if (pick < 0 || pick >= options.Count) return;
            if (options[pick] == "Try again") await ActivateAsync(game);
            else if (options[pick].StartsWith("Show ", StringComparison.Ordinal) && store != null)
            {
                HoldVisible(false);
                await Task.Run(() => StoreWindows.Show(store));
            }
        }
        catch (Exception) { }
        finally { _launchHelpOpen = false; }
    }

    private bool _launchHelpOpen;

    // ---------------------------------------------------------------- stuck game detector

    private DateTime? _stuckSince;
    private DateTime _stuckChecked;
    private string? _stuckAsked;
    private bool _stuckBusy;

    /// <summary>
    /// With the detector on: a game that's still running but has had no window of its own for two minutes (it crashed
    /// to nothing, or hung while closing) is offered to be closed, once. Called from the running-game check.
    /// </summary>
    private void CheckStuckGame(Game running)
    {
        if (!Settings.StuckGameDetector || _stuckBusy || _stuckAsked == running.Key) return;
        if (QuickResume.IsSuspended(running.Key)) { _stuckSince = null; return; } // suspended on purpose
        if ((DateTime.UtcNow - _stuckChecked).TotalSeconds < 10) return;
        _stuckChecked = DateTime.UtcNow;
        string? exe = ExactProgram(running);
        string? dir = exe == null && !string.IsNullOrEmpty(running.InstallDir) && System.IO.Directory.Exists(running.InstallDir) ? running.InstallDir : null;
        if (exe == null && dir == null) return; // Xbox and Store games: no way to see their window
        _stuckBusy = true;
        _ = Task.Run(() => ProcessUtil.HasGameWindow(exe, dir)).ContinueWith(t =>
        {
            _stuckBusy = false;
            bool hasWindow = t.Status != TaskStatus.RanToCompletion || t.Result;
            if (hasWindow || !running.IsRunning) { _stuckSince = null; return; }
            _stuckSince ??= DateTime.UtcNow;
            if ((DateTime.UtcNow - _stuckSince.Value).TotalSeconds < 120) return;
            _stuckAsked = running.Key;
            _ = OfferCloseStuckAsync(running);
        }, TaskScheduler.FromCurrentSynchronizationContext());
    }

    private async Task OfferCloseStuckAsync(Game game)
    {
        try
        {
            try { WindowActivator.BringToFront(this); } catch (Exception) { }
            int pick = await AskAsync(game.Name + " may be stuck",
                "It's still running, but it hasn't had a window for two minutes. It may have crashed or hung. Closing it loses anything unsaved.",
                "Close it", "Keep waiting");
            if (pick == 0 && game.IsRunning) await StopGameAsync(game, confirm: false);
        }
        catch (Exception) { }
    }
}

public partial class MainWindow
{
    // ---------------------------------------------------------------- haptic patterns

    /// <summary>
    /// With haptic patterns on (and vibration on), an error is two hard knocks on the heavy motor and a low battery
    /// three slow thuds, so they can be told apart without looking. Moving and choosing keep their own taps.
    /// </summary>
    private void HapticForAlert(string kind)
    {
        try
        {
            if (!Settings.HapticPatterns || Settings.RumbleStrength <= 0) return;
            if (kind == "error") _gamepad.Taps(Settings.RumbleStrength, (90, 20, 70), (0, 0, 60), (90, 20, 90));
            else if (kind == "battery") _gamepad.Taps(Settings.RumbleStrength, (70, 0, 160), (0, 0, 180), (70, 0, 160), (0, 0, 180), (70, 0, 160));
        }
        catch (Exception) { }
    }

    // ---------------------------------------------------------------- reminders from the companion

    private System.Windows.Threading.DispatcherTimer? _remindTimer;
    private int _remindLastPercent = -1;
    private bool _remindLastPlugged, _remindedLow, _remindedFull;
    private DateTime _remindedToastAt;

    /// <summary>Once a minute: the companion mentions a battery that has dropped to 20% or reached full on the charger.</summary>
    private void StartCompanionReminders()
    {
        if (_remindTimer != null) return;
        _remindTimer = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(60) };
        _remindTimer.Tick += (_, _) =>
        {
            try
            {
                if (!Settings.CompanionReminders || !Labs.On("companion") || _companion == null || _companionAsleep || _companionNap) return;
                if (QuietBehindGame) return; // not over a game
                if (Battery.GetPercent() is not int percent) return;
                bool plugged = Battery.IsPluggedIn();
                if (plugged != _remindLastPlugged) { _remindedLow = false; _remindedFull = false; }
                if (!plugged && percent <= 20 && !_remindedLow && _remindLastPercent > 20)
                {
                    _remindedLow = true;
                    CompanionSay(Pick($"Battery's at {percent}%. Got a charger nearby?", $"{percent}% left. I'd plug in soon.", "Running low on juice… and so am I."));
                }
                else if (plugged && percent >= 100 && !_remindedFull && _remindLastPercent is >= 0 and < 100)
                {
                    _remindedFull = true;
                    CompanionSay(Pick("All charged up! Ready when you are.", "100%! Full tank.", "Fully charged. Let's go somewhere."));
                }
                _remindLastPercent = percent;
                _remindLastPlugged = plugged;
            }
            catch (Exception) { }
        };
        _remindTimer.Start();
    }

    /// <summary>A notification popped up: for a finished download or install, the companion says so too (not more than once a minute).</summary>
    private void CompanionNoticeToast(string heading, string title)
    {
        try
        {
            if (!Settings.CompanionReminders || !Labs.On("companion") || _companion == null || _companionAsleep || _companionNap) return;
            if ((DateTime.UtcNow - _remindedToastAt).TotalSeconds < 60) return;
            string text = (heading + " " + title).ToLowerInvariant();
            bool finished = (text.Contains("download") || text.Contains("install") || text.Contains("update")) &&
                            (text.Contains("finished") || text.Contains("complete") || text.Contains("ready") || text.Contains("installed") || text.Contains("done"));
            if (!finished) return;
            _remindedToastAt = DateTime.UtcNow;
            CompanionSay(Pick("Download's done! Want to try it?", "Ding! Something just finished.", "It's ready. I watched the whole progress bar."));
        }
        catch (Exception) { }
    }
}

public partial class MainWindow
{
    /// <summary>Started in safe mode: says so, and offers to keep the defaults or put everything back.</summary>
    private async Task SafeModeNoticeAsync()
    {
        try
        {
            await Task.Delay(900);
            int pick = await AskAsync("Safe mode",
                "SquareDeck started with the default style, no wallpaper and no experiments, because Shift (or LB + RB) was held as it started. " +
                "Your settings from before are kept, so nothing is lost. Change what was causing trouble and carry on, or put everything back as it was.",
                "Carry on with these", "Put my settings back and restart");
            if (pick != 1) { Settings.Save(); return; }
            if (!SafeMode.Restore())
            {
                await AskAsync("Couldn't put them back", "The copy of your settings wasn't found. It would be settings.before-safe-mode.json in SquareDeck's data folder.", "OK");
                return;
            }
            RestartWithoutSaving();
        }
        catch (Exception) { }
    }
}
