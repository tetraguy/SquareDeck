using System.IO;
using System.Windows.Threading;
using SquareDeck.Screens;
using SquareDeck.Services;

namespace SquareDeck;

/// <summary>
/// Quick Resume (see Services/QuickResume.cs): suspend a game instead of closing it, start another, and pick the first one
/// up where you left off. A suspended game counts as not running for the rest of SquareDeck (play time, game profiles, the
/// running banner); starting it again resumes it instead of launching it.
///
/// 10.0.1, made sturdier: one suspend or resume at a time (a second press waits its turn instead of racing the first);
/// "Pause the game while you're in SquareDeck" lets go of the game before it's suspended or resumed, so the two never
/// freeze it twice (which left it frozen after resuming); resuming a game whose processes have gone starts it afresh;
/// and SquareDeck asks before closing suspended games to make room for another.
/// </summary>
public partial class MainWindow
{
    private readonly DispatcherTimer _quickResumeWatch = new() { Interval = TimeSpan.FromSeconds(5) };
    private readonly SemaphoreSlim _quickResumeTurn = new(1, 1);

    private void InitQuickResume()
    {
        QuickResume.Changed += () => Dispatcher.BeginInvoke(new Action(SyncSuspendedFlags));
        if (!QuickResume.On && QuickResume.Count > 0) QuickResume.ThawAll(); // turned off while games were frozen
        else QuickResume.Prune(); // games that ended (or a restart) while SquareDeck was closed
        SyncSuspendedFlags();
        // A game closed elsewhere leaves Quick Resume within a few seconds.
        _quickResumeWatch.Tick += (_, _) =>
        {
            if (QuickResume.Count > 0 && QuickResume.Prune()) UpdateRunningBanner();
        };
        _quickResumeWatch.Start();
    }

    /// <summary>The highlighted (running) game can go into Quick Resume: View reads "Quit / Suspend".</summary>
    private bool CanSuspendSelected() =>
        QuickResume.On && GameList.SelectedItem is Game g && QuickResume.Blocker(g.Actual) == null;

    /// <summary>The Suspended badges on the tiles, the Continue tile's line and the footer follow Quick Resume.</summary>
    private void SyncSuspendedFlags()
    {
        try
        {
            foreach (var g in AllGames) g.IsSuspended = QuickResume.IsSuspended(g.Key);
            if (_continueTile?.Target is { } target)
            {
                _continueTile.IsSuspended = target.IsSuspended;
                _continueTile.Subtitle = ContinueSubtitle(target);
            }
            UpdateStyleTitle(); // Play becomes Resume on a suspended game
            UpdateHomeHints();
        }
        catch (Exception) { }
    }

    /// <summary>The game's processes, found the way closing it finds them.</summary>
    private async Task<List<int>> GamePidsAsync(Game game)
    {
        string? exe = ExactProgram(game);
        string? dir = exe == null && !string.IsNullOrEmpty(game.InstallDir) && Directory.Exists(game.InstallDir) ? game.InstallDir : null;
        var pids = exe == null && dir == null ? new List<int>() : await Task.Run(() => ProcessUtil.PidsFor(exe, dir));
        if (pids.Count == 0 && Library.Find(game.Key)?.SteamExeSeen is { Length: > 0 } seen && File.Exists(seen))
            pids = await Task.Run(() => ProcessUtil.PidsFor(seen, null));
        return pids;
    }

    /// <summary>Suspends a running game into Quick Resume. True when it worked.</summary>
    internal async Task<bool> SuspendToQuickResumeAsync(Game game)
    {
        game = game.Actual;
        if (!await _quickResumeTurn.WaitAsync(0)) return false; // already suspending or resuming something
        string? error = null;
        QuickResume.Entry? entry = null;
        try
        {
            if (QuickResume.IsSuspended(game.Key)) return true;
            // "Pause the game while you're in SquareDeck" lets go first, so the game is frozen once, not twice.
            _suspendDelay.Stop();
            ResumeGame();
            // Like closing: SquareDeck comes forward over the game with a "Suspending game" pop-up and its picture, then Home.
            WindowActivator.ShowOnTop(this);
            var busy = new GameBusyScreen(game, "Suspending game");
            HoldVisible(true);
            Push(busy);
            try
            {
                var shownAt = DateTime.UtcNow;
                await Task.Delay(1200); // the animation is always seen, even when freezing takes no time
                var pids = await GamePidsAsync(game);
                (entry, error) = await Task.Run(() => QuickResume.Freeze(game, pids));
                if (entry != null) QuickResume.Add(entry); // on SquareDeck's thread
                var remaining = TimeSpan.FromMilliseconds(2000) - (DateTime.UtcNow - shownAt);
                if (remaining > TimeSpan.Zero) await Task.Delay(remaining);
            }
            catch (Exception ex) { error ??= ex.Message; }
            finally
            {
                Pop(busy);
                HoldVisible(false);
            }
        }
        finally { _quickResumeTurn.Release(); }

        if (entry == null)
        {
            await AskAsync("Couldn't suspend " + game.Name, (error ?? "Something went wrong") + ".", "OK");
            return false;
        }
        game.IsRunning = false;
        if (_continueTile?.Target == game) _continueTile.IsRunning = false;
        // Nothing runs now: SquareDeck comes out of its lean, behind-the-game state (power, graphics memory, timers).
        UpdateRunningBanner();
        UpdateLean(hidden: false);
        SyncSuspendedFlags();
        WindowActivator.ShowOnTop(this);
        string freed = entry.FreedBytes > 0 ? $" {SystemStats.Bytes(entry.FreedBytes)} of memory freed." : "";
        ShowToast("QUICK RESUME", game.Name + " is suspended", "Start it again to pick up where you left off." + freed, "", "info", game: game, remember: false);
        return true;
    }

    /// <summary>The widget's Suspend game button: Game Bar steps aside, SquareDeck comes forward, the game is suspended.</summary>
    private async Task SuspendFromWidgetAsync(bool barOpen)
    {
        try
        {
            if (AllGames.FirstOrDefault(g => g.IsRunning) is not { } running || !QuickResume.On) return;
            if (barOpen)
            {
                ToggleGameBar();
                await Task.Delay(450); // its overlay fades out
            }
            WindowActivator.ShowOnTop(this);
            await Task.Delay(120);
            await SuspendToQuickResumeAsync(running);
        }
        catch (Exception) { }
    }

    /// <summary>
    /// Starting a suspended game: thaws it and brings it back to the front. False when it wasn't suspended any more (its
    /// processes had gone): then it's started like any game.
    /// </summary>
    internal async Task<bool> ResumeFromQuickResumeAsync(Game game)
    {
        game = game.Actual;
        await _quickResumeTurn.WaitAsync();
        QuickResume.Entry? entry;
        try
        {
            QuickResume.Prune();
            if (!QuickResume.IsSuspended(game.Key)) return false;
            _suspendDelay.Stop();
            ResumeGame(); // never frozen twice (see SuspendToQuickResumeAsync)
            var busy = new GameBusyScreen(game, "Resuming game");
            HoldVisible(true);
            Push(busy);
            try
            {
                entry = QuickResume.Thaw(game.Key);
                if (entry != null) await QuickResume.WaitResponsiveAsync(entry, TimeSpan.FromSeconds(15));
                await Task.Delay(300);
            }
            finally
            {
                Pop(busy);
                HoldVisible(false);
            }
        }
        finally { _quickResumeTurn.Release(); }
        if (entry == null) return false;
        game.IsRunning = true;
        if (_continueTile?.Target == game) _continueTile.IsRunning = true;
        UpdateRunningBanner();
        ReturnToGame(game);
        return true;
    }

    /// <summary>Closes a suspended game: thawed first, so it can close cleanly.</summary>
    internal async Task CloseSuspendedAsync(Game game)
    {
        game = game.Actual;
        var ask = new GameConfirmScreen(game, "Close the suspended game?", "Any unsaved progress in " + game.Name + " will be lost.", "Close");
        Push(ask);
        if (!await ask.Result) return;
        await _quickResumeTurn.WaitAsync();
        try { QuickResume.Thaw(game.Key); }
        finally { _quickResumeTurn.Release(); }
        await StopGameAsync(game, confirm: false);
        QuickResume.Forget(game.Key);
        UpdateHomeHints();
    }

    /// <summary>
    /// Before a game starts: if suspended games leave too little memory for it, asks whether to close the oldest of them
    /// (they're asked to close, so they can save). False when the launch was cancelled.
    /// </summary>
    private async Task<bool> MakeRoomForGameAsync(Game next)
    {
        if (QuickResume.Count == 0) return true;
        var close = QuickResume.RoomNeeded(); // quick (a memory reading), and on SquareDeck's thread like every change to the list
        if (close.Count == 0) return true;
        string names = string.Join(", ", close.Select(e => e.Name));
        int pick = await AskAsync("Make room for " + next.Name + "?",
            $"Memory is running low with {QuickResume.Count} suspended game{(QuickResume.Count == 1 ? "" : "s")}. Closing {names} makes room " +
            "(they're asked to close, so they can save). Starting anyway may make the new game slow or stop it from starting.",
            "Close and start", "Start anyway", "Cancel");
        if (pick == 2 || pick < 0) return false;
        if (pick == 0)
        {
            QuickResume.CloseGames(close);
            ShowToast("QUICK RESUME", "Made room for " + next.Name, "Closed " + names + ".", "", "info", remember: false);
            await Task.Delay(1500); // a moment for them to go
        }
        return true;
    }
}
