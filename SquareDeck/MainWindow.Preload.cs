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
}
