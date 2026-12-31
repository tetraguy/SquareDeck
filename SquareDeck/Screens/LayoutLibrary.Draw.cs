using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using SquareDeck.Services;

namespace SquareDeck.Screens;

/// <summary>The two arrangements of <see cref="LayoutLibraryScreen"/>: what's behind, the games, and the highlighted game's line.</summary>
public sealed partial class LayoutLibraryScreen
{
    /// <summary>Behind everything (drawn once): Desktop's sidebar.</summary>
    private void DrawBack()
    {
        _back.Children.Clear();
        if (_id != "desktop") return;
        Put(_back, Block(232, H, Tint("CircleBrush", 0x80)), 0, 0);
        Put(_back, Block(1, H, Tint("FgBrush", 0x22)), 232, 0);
    }

    /// <summary>Where a game goes, by its place on the page (0 is the first one showing).</summary>
    private (double X, double Y, double W, double H) Spot(int place) => _id == "desktop"
        ? (276 + place % 6 * 164, 100 + place / 6 * 240, 148, 190)
        : (63 + place % 8 * 146, 140 + place / 8 * 212, 132, 198);

    private void DrawTiles(int first)
    {
        if (Blades) { DrawBladeRows(first); return; }
        var (cols, rows) = GridOf;
        for (int i = first; i < Math.Min(_list.Count, first + cols * rows); i++)
        {
            var (x, y, w, h) = Spot(i - first);
            Put(_tiles, Tile(i, w, h, 6), x, y);
            // Desktop: each game's name under its cover.
            if (_id == "desktop") Put(_tiles, Words(_list[i].Name, 13, Res("SubtleBrush"), width: w, keep: true), x, y + h + 8);
        }
    }

    /// <summary>The highlight ring, and the highlighted game's name, facts and Play along the bottom.</summary>
    private void DrawInfo(Game g, int first)
    {
        if (Blades) { DrawBladeInfo(g, first); return; }
        var (x, y, w, h) = Spot(_at - first);
        if (_zone == "games") Ring(_info, x, y, w, h, 6); // elsewhere, the highlight is on the sections or the buttons
        if (_id == "desktop") Put(_info, NameLine(g, 960, 22), 276, 578);
        else Put(_info, NameLine(g, 1154, 26), 63, 566);
    }
}
