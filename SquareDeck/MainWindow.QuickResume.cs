using System.IO;
using System.Windows.Threading;
using SquareDeck.Screens;
using SquareDeck.Services;

namespace SquareDeck;

/// <summary>
/// 9.4.3, Experimental "Quick Resume" (see Services/QuickResume.cs): suspend a game instead of closing it, start another,
/// and pick the first one up where you left off. A suspended game counts as not running for the rest of SquareDeck
/// (play time, game profiles, the running banner); starting it again resumes it instead of launching it.
/// </summary>
public partial class MainWindow
{
    private readonly DispatcherTimer _quickResumeWatch = new() { Interval = TimeSpan.FromSeconds(5) };

    private void InitQuickResume()
    {
        QuickResume.Changed += () => Dispatcher.BeginInvoke(new Action(SyncSuspendedFlags));
        SyncSuspendedFlags();
        // A game closed elsewhere (or gone after a restart) leaves Quick Resume within a few seconds.
        _quickResumeWatch.Tick += (_, _) =>
        {
            if (QuickResume.Games.Count > 0 && QuickResume.Prune()) { UpdateRunningBanner(); UpdateHomeHints(); }
        };
        _quickResumeWatch.Start();
        if (!QuickResume.On && QuickResume.Games.Count > 0) QuickResume.ThawAll(); // turned off while games were frozen
    }

    /// <summary>9.4.3: the highlighted (running) game can go into Quick Resume: View reads "Quit / Suspend".</summary>
    private bool CanSuspendSelected() =>
        QuickResume.On && GameList.SelectedItem is Game g && QuickResume.Blocker(g.Actual) == null;

    /// <summary>The SUSPENDED badges on the tiles, the Continue tile's line and the footer follow Quick Resume.</summary>
    private void SyncSuspendedFlags()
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
        ResumeGame(); // not also held by "Pause the game while you're in SquareDeck"
        // Like closing: SquareDeck comes forward over the game with a "Suspending game" pop-up and its picture, then Home.
        WindowActivator.ShowOnTop(this);
        var busy = new GameBusyScreen(game, "Suspending game");
        HoldVisible(true);
        Push(busy);
        string? error;
        try
        {
            var shownAt = DateTime.UtcNow;
            await Task.Delay(1200); // the animation is always seen, even when freezing takes no time
            var pids = await GamePidsAsync(game);
            error = await Task.Run(() => QuickResume.Suspend(game, pids));
            var remaining = TimeSpan.FromMilliseconds(2000) - (DateTime.UtcNow - shownAt);
            if (remaining > TimeSpan.Zero) await Task.Delay(remaining);
        }
        finally
        {
            Pop(busy);
            HoldVisible(false);
        }
        if (error != null)
        {
            await AskAsync("Couldn't suspend " + game.Name, error + ".", "OK");
            return false;
        }
        game.IsRunning = false;
        if (_continueTile?.Target == game) _continueTile.IsRunning = false;
        // Nothing runs now: SquareDeck comes out of its lean, behind-the-game state (power, graphics memory, timers).
        UpdateRunningBanner();
        UpdateLean(hidden: false);
        SyncSuspendedFlags();
        WindowActivator.ShowOnTop(this);
        var entry = QuickResume.Games.FirstOrDefault(e => e.Key == game.Key);
        string freed = entry != null && entry.FreedBytes > 0 ? $" {SystemStats.Bytes(entry.FreedBytes)} of memory freed." : "";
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

    /// <summary>Starting a suspended game: thaws it and brings it back to the front.</summary>
    internal async Task ResumeFromQuickResumeAsync(Game game)
    {
        game = game.Actual;
        // Whatever else is running stays as it is; one game in front at a time is Windows' business, not ours.
        var busy = new GameBusyScreen(game, "Resuming game");
        HoldVisible(true);
        Push(busy);
        try
        {
            var entry = QuickResume.Thaw(game.Key);
            if (entry != null) await QuickResume.WaitResponsiveAsync(entry);
            await Task.Delay(300);
        }
        finally
        {
            Pop(busy);
            HoldVisible(false);
        }
        game.IsRunning = true;
        if (_continueTile?.Target == game) _continueTile.IsRunning = true;
        UpdateRunningBanner();
        ReturnToGame(game);
    }

    /// <summary>Closes a suspended game: thawed first, so it can close cleanly.</summary>
    internal async Task CloseSuspendedAsync(Game game)
    {
        game = game.Actual;
        var ask = new GameConfirmScreen(game, "Close the suspended game?", "Any unsaved progress in " + game.Name + " will be lost.", "Close");
        Push(ask);
        if (!await ask.Result) return;
        QuickResume.Thaw(game.Key);
        await StopGameAsync(game, confirm: false);
        QuickResume.Forget(game.Key);
        UpdateHomeHints();
    }

    /// <summary>Before a game starts: room for it in memory (the oldest suspended games are asked to close).</summary>
    private void MakeRoomForGame()
    {
        if (QuickResume.Games.Count == 0) return;
        var closed = QuickResume.MakeRoom();
        if (closed.Count > 0)
            ShowToast("QUICK RESUME", "Made room for the next game", "Closed " + string.Join(", ", closed) + " (they save as they close).", "", "info", remember: false);
    }
}
