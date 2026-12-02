using System.Windows.Media;
using SquareDeck.Services;

namespace SquareDeck;

/// <summary>
/// 9.2.7: Home covers are read at the size they're actually drawn on this screen (the tile's width at Game art size,
/// scaled to the window and the display's scaling, with a little room for the highlighted tile growing) instead of a
/// fixed 640 pixels. On a 1080p handheld at the standard size that's about 480: the covers take a little over half the
/// memory they did. Picking a bigger Game art size reads them again, sharper.
/// </summary>
public partial class MainWindow
{
    private const int CoverDecodeMin = 256, CoverDecodeMax = 640;
    private volatile int _coverDecode = CoverDecodeMax;

    /// <summary>How wide (in pixels) a Home cover is read, for the size it's drawn at now.</summary>
    internal int HomeCoverDecode => _coverDecode;

    /// <summary>Works out the size again (after the layout or the window changed); covers already read too small are read again.</summary>
    private void UpdateCoverDecode()
    {
        try
        {
            if (RootGrid.ActualWidth <= 0 || ActualWidth <= 0) return;
            double k = Math.Max((GameList.LayoutTransform as ScaleTransform)?.ScaleX ?? 1, _tileScale);
            double tile = Game.Wide ? Game.WideWidth : Game.Portrait ? Game.PortraitWidth * 1.5 : 270; // posters are 2:3: their width decides less
            double view = ActualWidth / RootGrid.Width;                     // the 1280-wide layout, scaled to the window
            double dpi = VisualTreeHelper.GetDpi(this).DpiScaleX;           // and to the display's scaling
            double px = tile * k * view * dpi * 1.1;                        // the highlighted tile grows a little
            int size = Math.Clamp((int)Math.Ceiling(px / 32) * 32, CoverDecodeMin, CoverDecodeMax);
            int before = _coverDecode;
            _coverDecode = size;
            if (size > before * 1.1) _ = SharpenCoversAsync(size);
        }
        catch (Exception) { }
    }

    /// <summary>Covers read smaller than <paramref name="size"/> are read again at it (off the interface thread).</summary>
    private async Task SharpenCoversAsync(int size)
    {
        foreach (var game in AllGames.ToList())
        {
            if (game.Cover is not { } cover || ImageLoader.OriginOf(cover) is not { } origin || origin.Width >= size * 0.95) continue;
            var sharper = await Task.Run(() => ImageLoader.FromFile(origin.Path, size));
            if (sharper != null && ReferenceEquals(game.Cover, cover)) game.Cover = sharper;
        }
    }
}
