using SquareDeck.Services;

namespace SquareDeck;

/// <summary>
/// 9.2.7: a game highlighted on Home for a second gets its details page ready in the background (store details, news,
/// reviews, achievements, DLC names and the top pictures, kept on disk), so pressing A opens a page that's already
/// filled in. Not while a game is running, in performance mode, or when SquareDeck isn't in front.
/// </summary>
public partial class MainWindow
{
    private System.Windows.Threading.DispatcherTimer? _preloadTimer;

    private void QueuePreload()
    {
        if (_preloadTimer == null)
        {
            _preloadTimer = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
            _preloadTimer.Tick += (_, _) =>
            {
                _preloadTimer.Stop();
                if (GameList.SelectedItem is not Game item || !IsActive || PlayingAGame || Perf.Active) return;
                var game = item.Actual;
                if (game.IsActionTile || !game.IsGame || !game.IsSteam || game.AppId <= 0) return;
                int appId = game.AppId;
                _ = Task.Run(() => SteamStoreClient.WarmGameAsync(appId));
            };
        }
        _preloadTimer.Stop();
        _preloadTimer.Start();
    }

    // ================================================================ 9.4.0: HowLongToBeat kept ready

    private System.Windows.Threading.DispatcherTimer? _hltbTimer;
    private bool _hltbBusy;

    /// <summary>
    /// 9.4.0: HowLongToBeat's times for every installed game are looked up in the background and kept (a minute after
    /// SquareDeck starts, then every six hours, only the ones that are new or out of date), so the library's game card
    /// shows them straight away. One game every couple of seconds, and never while a game runs, in performance mode,
    /// offline or with HowLongToBeat turned off.
    /// </summary>
    private void StartHltbWarm()
    {
        if (_hltbTimer != null) return;
        _hltbTimer = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMinutes(1) };
        _hltbTimer.Tick += (_, _) =>
        {
            _hltbTimer.Interval = TimeSpan.FromHours(6);
            _ = WarmHltbAsync();
        };
        _hltbTimer.Start();
    }

    /// <summary>Looks up the installed games' times now, if it isn't already (Backlog Boss is made of them).</summary>
    public void WarmHltbNow()
    {
        HowLongToBeat.TryAgain();
        _ = WarmHltbAsync();
    }

    private async Task WarmHltbAsync()
    {
        if (_hltbBusy || !Settings.ShowHowLongToBeat) return;
        _hltbBusy = true;
        try
        {
            var games = AllGames.Where(g => g.IsGame && g.IsInstalled && !g.IsActionTile && HowLongToBeat.IsStale(g))
                .GroupBy(g => g.Key).Select(x => x.First()).ToList();
            foreach (var game in games)
            {
                if (!Settings.ShowHowLongToBeat) break;
                // Waits out a game, performance mode or being offline, then carries on.
                while (PlayingAGame || Perf.Active || Net.Offline) await Task.Delay(TimeSpan.FromMinutes(2));
                if (!HowLongToBeat.IsStale(game)) continue;
                try { await Task.Run(() => HowLongToBeat.GetAsync(game, CancellationToken.None)); }
                catch (Exception) { }
                await Task.Delay(TimeSpan.FromSeconds(2.5)); // gentle with the site
            }
        }
        finally { _hltbBusy = false; }
    }
}
