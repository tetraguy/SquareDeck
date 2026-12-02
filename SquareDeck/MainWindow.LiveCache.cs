using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Controls.Primitives;

namespace SquareDeck;

/// <summary>
/// 9.1.22: while a live wallpaper plays, the whole home screen is redrawn for every frame of the video, and every shadow,
/// glow and blur on it (the tiles' shadows, the game's name, the buttons, the top bar) was worked out again each time.
/// With a live wallpaper the parts that rarely change are kept as ready-made pictures instead, so a video frame only
/// has to lay them over it. The highlighted tile stays live (it moves and grows); the rest catch up by themselves when
/// they change (the clock ticking, a button growing, the next game's name).
/// </summary>
public partial class MainWindow
{
    private bool _liveCaching, _liveCacheHooked;
    private BitmapCache? _liveCache, _tileCache;

    private static BitmapCache Cache(double scale)
    {
        var c = new BitmapCache(Math.Clamp(scale, 0.25, 2)) { SnapsToDevicePixels = true };
        c.Freeze();
        return c;
    }

    /// <summary>Turns the pictures on while a live wallpaper is playing, and off again when it stops.</summary>
    private void UpdateLiveCaching()
    {
        bool on = _dynamicVideo != null && DynamicLayer.Visibility == Visibility.Visible;
        if (on && !_liveCacheHooked)
        {
            _liveCacheHooked = true;
            GameList.ItemContainerGenerator.StatusChanged += (_, _) =>
            {
                if (_liveCaching && GameList.ItemContainerGenerator.Status == GeneratorStatus.ContainersGenerated) CacheTiles();
            };
            GameList.SelectionChanged += (_, _) => { if (_liveCaching) CacheTiles(); };
            GameList.LayoutUpdated += (_, _) =>
            {
                // A layout that shrinks or grows the row (Game art size, Console Home's small icons): tiles are drawn at that size.
                if (_liveCaching && _tileCache != null && Math.Abs(_tileCache.RenderAtScale - RowScale()) > 0.01) { _tileCache = null; CacheTiles(); }
            };
        }
        _liveCaching = on;
        _liveCache ??= Cache(1);
        var cache = on ? _liveCache : null;
        foreach (var e in new FrameworkElement?[] { TopBar, StylePanel, ButtonRow, FooterGrid, _uiDecor })
            if (e != null && !ReferenceEquals(e.CacheMode, cache)) e.CacheMode = cache;
        CacheTiles();
    }

    private double RowScale() => GameList.LayoutTransform is ScaleTransform t ? t.ScaleX : 1;

    /// <summary>Every tile but the highlighted one as a picture (at the row's own size, so they stay sharp).</summary>
    private void CacheTiles()
    {
        if (_liveCaching) _tileCache ??= Cache(RowScale());
        int selected = GameList.SelectedIndex;
        for (int i = 0; i < GameList.Items.Count; i++)
        {
            if (GameList.ItemContainerGenerator.ContainerFromIndex(i) is not ListBoxItem tile) continue;
            var want = _liveCaching && i != selected ? _tileCache : null;
            if (!ReferenceEquals(tile.CacheMode, want)) tile.CacheMode = want;
        }
    }
}
