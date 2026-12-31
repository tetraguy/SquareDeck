using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Threading;
using SquareDeck.Services;

namespace SquareDeck;

/// <summary>
/// Home's tiles while their covers are being loaded: a sweeping sheen instead of the bare name. Each tile's sheen
/// goes when its cover (or icon) arrives; the rest go when loading ends, and the names show for games with no art.
/// </summary>
public partial class MainWindow
{
    private sealed record TileSheen(FrameworkElement Sheen, TextBlock Name, Game Game, PropertyChangedEventHandler Watch);

    private readonly Dictionary<ListBoxItem, TileSheen> _tileSheens = new();
    private int _artLoads;
    private bool _skeletonHooked;
    private DispatcherTimer? _skeletonTimer;

    /// <summary>Runs a cover-loading job with the sheens showing while it works.</summary>
    private async Task WithSkeletons(Task work)
    {
        BeginArtSkeletons();
        try { await work; }
        finally { EndArtSkeletons(); }
    }

    private void BeginArtSkeletons()
    {
        if (!Skeleton.On) return;
        _artLoads++;
        if (!_skeletonHooked)
        {
            _skeletonHooked = true;
            GameList.ItemContainerGenerator.StatusChanged += (_, _) =>
            {
                if (_artLoads > 0 && GameList.ItemContainerGenerator.Status == GeneratorStatus.ContainersGenerated)
                    Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(ApplyArtSkeletons));
            };
        }
        Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(ApplyArtSkeletons));
        // Never left sweeping for good: a slow or missing connection shows the names again after a while.
        _skeletonTimer ??= new DispatcherTimer { Interval = TimeSpan.FromSeconds(30) };
        _skeletonTimer.Stop();
        _skeletonTimer.Tick -= SkeletonTimeUp;
        _skeletonTimer.Tick += SkeletonTimeUp;
        _skeletonTimer.Start();
    }

    private void SkeletonTimeUp(object? sender, EventArgs e)
    {
        _skeletonTimer?.Stop();
        _artLoads = 0;
        ClearArtSkeletons();
    }

    private void EndArtSkeletons()
    {
        if (_artLoads <= 0) return;
        if (--_artLoads > 0) return;
        _skeletonTimer?.Stop();
        ClearArtSkeletons();
    }

    private void ClearArtSkeletons()
    {
        foreach (var container in _tileSheens.Keys.ToList()) ClearSheen(container);
    }

    /// <summary>A tile whose picture hasn't come yet (not the action tiles, icons, or covers put away while a game runs).</summary>
    private static bool AwaitingArt(Game g) =>
        g.Cover == null && g.PortraitCover == null && g.HeaderCover == null && !g.IsActionTile && !g.UsesIcon && !g.ShowContinueFace && !g.Parked;

    private void ApplyArtSkeletons()
    {
        if (_artLoads <= 0) return;
        // Tiles that were rebuilt or now show another game.
        foreach (var (container, sheen) in _tileSheens.ToList())
            if (!ReferenceEquals(container.DataContext, sheen.Game) || GameList.ItemContainerGenerator.IndexFromContainer(container) < 0) ClearSheen(container);
        for (int i = 0; i < GameList.Items.Count; i++)
        {
            if (GameList.ItemContainerGenerator.ContainerFromIndex(i) is not ListBoxItem container) continue;
            if (container.DataContext is not Game game || !AwaitingArt(game)) { ClearSheen(container); continue; }
            if (_tileSheens.ContainsKey(container)) continue;
            try
            {
                container.ApplyTemplate();
                if (container.Template?.FindName("Fallback", container) is not TextBlock name || VisualTreeHelper.GetParent(name) is not Panel face) continue;
                var sheen = Skeleton.Make();
                face.Children.Insert(face.Children.IndexOf(name) + 1, sheen); // over the name, under the cover
                name.Opacity = 0;
                var tile = container;
                PropertyChangedEventHandler watch = (_, _) =>
                {
                    if (!AwaitingArt(game)) Dispatcher.BeginInvoke(new Action(() => ClearSheen(tile)));
                };
                game.PropertyChanged += watch;
                _tileSheens[container] = new TileSheen(sheen, name, game, watch);
            }
            catch (Exception) { } // a tile that can't take one keeps its name, as before
        }
    }

    private void ClearSheen(ListBoxItem container)
    {
        if (!_tileSheens.Remove(container, out var sheen)) return;
        sheen.Game.PropertyChanged -= sheen.Watch;
        Skeleton.Stop(sheen.Sheen);
        sheen.Name.ClearValue(UIElement.OpacityProperty);
    }
}
