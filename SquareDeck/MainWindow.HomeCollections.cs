using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using SquareDeck.Screens;
using SquareDeck.Services;

namespace SquareDeck;

/// <summary>
/// Home's Favorites button can show your collections instead: with it highlighted (or its row open), the right stick
/// pressed in switches between the two, and the heart turns into the collections symbol and back. The row then has a tile
/// for each collection; opening one shows its games in the row, and B goes back to the collections.
/// </summary>
public partial class MainWindow
{
    private static readonly SolidColorBrush CollectionsColor = Frozen(Color.FromRgb(0x8B, 0x6C, 0xF0));
    private const string HeartGlyph = "\uEB52", CollectionsGlyph = "\uE8F1";

    private readonly Dictionary<string, (string Look, Game Tile)> _collectionTiles = new();
    private readonly Game _manageCollectionsTile = new() { Kind = ItemKind.CollectionTile, Name = "Manage collections", OriginalName = "Manage collections", CollectionIcon = "\uE713" };
    private string? _openCollection;   // the collection whose games fill the row
    private bool _rightStickHeld;
    private bool _favoritesSwitched;   // switched from the button itself: the next press of it goes into the row
    private int _coverLooks;



    /// <summary>The Favorites button is highlighted, or the row under the highlight is its own.</summary>
    private bool FavoritesPicked => _screens.Count == 0 && _topIndex < 0 && FavoritesButton >= 0 &&
                                    (_buttonIndex >= 0 ? _buttonIndex == FavoritesButton : _mode == HomeView.Favorites);

    /// <summary>The name of the Favorites view now: "Favorites", "Collections" or the open collection's name.</summary>
    private string FavoritesTitle() => !Settings.HomeCollections ? "Favorites" : OpenCollection()?.Name ?? "Collections";

    private GameCollection? OpenCollection() => _openCollection == null ? null : Library.Collections.FirstOrDefault(c => c.Id == _openCollection);

    /// <summary>The right stick pressed in, once per press (looked at with every reading of the controller).</summary>
    private void WatchRightStickPress()
    {
        bool down = _gamepad.RightStickPressed;
        bool pressed = down && !_rightStickHeld;
        _rightStickHeld = down;
        if (!pressed || _screens.Count > 0 || (_gamepad.GetRaw().Buttons & 0x0040) != 0) return; // with the left stick too, it's the summon combo
        Hints.SetKeyboard(false);
        SwitchFavorites();
    }

    /// <summary>Favorites to collections, or back.</summary>
    private void SwitchFavorites()
    {
        if (_powerLeaving || _bootVideo != null || _boot != null || WakeFromScreensaver() || !FavoritesPicked) return;
        Settings.HomeCollections = !Settings.HomeCollections;
        Settings.Save();
        UiSound.Page();
        Rumble();
        TurnFavoritesButton(animate: true);
        SetMode(HomeView.Favorites); // the other row straight away; the highlight stays where it was
        _favoritesSwitched = _buttonIndex >= 0;
    }

    /// <summary>What the Favorites row holds while it shows collections: the collections, or the games of the open one.</summary>
    private IEnumerable<Game> CollectionRow()
    {
        if (OpenCollection() is { } open)
        {
            var games = CollectionsScreen.GamesOf(this, open);
            var bare = games.Where(g => g.Cover == null && g.IsSteam).ToList();
            if (bare.Count > 0) EnsureCovers(bare);
            return games;
        }
        _openCollection = null;
        var row = new List<Game>();
        bool waiting = false;
        foreach (var c in Library.Collections)
        {
            var games = CollectionsScreen.GamesOf(this, c);
            var covers = games.Take(4).Select(g => g.Cover).OfType<BitmapSource>().ToList();
            waiting |= covers.Count < Math.Min(4, games.Count) && string.IsNullOrEmpty(c.CoverPath);
            string look = string.Join("|", c.Name, c.Icon, c.CoverPath, games.Count, string.Join(",", covers.Select(System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode)));
            if (!_collectionTiles.TryGetValue(c.Id, out var known) || known.Look != look)
            {
                var tile = new Game
                {
                    Kind = ItemKind.CollectionTile, LaunchId = c.Id, Name = c.Name, OriginalName = c.Name, CollectionIcon = c.Icon,
                    Subtitle = games.Count == 1 ? Loc.T("1 game") : Loc.F("{0} games", games.Count), Cover = CollectionPicture(c, covers)
                };
                _collectionTiles[c.Id] = known = (look, tile);
            }
            row.Add(known.Tile);
        }
        // Covers still on their way (just after starting): looked at again a few times.
        if (waiting && _coverLooks < 6)
        {
            _coverLooks++;
            var later = new DispatcherTimer { Interval = TimeSpan.FromSeconds(3) };
            later.Tick += (_, _) =>
            {
                later.Stop();
                if (_mode == HomeView.Favorites && Settings.HomeCollections && _openCollection == null && _screens.Count == 0) ApplyView();
            };
            later.Start();
        }
        row.Add(_manageCollectionsTile);
        return row;
    }

    /// <summary>The collection's own picture, else its first covers, four to a tile. Null: its symbol is shown.</summary>
    private static ImageSource? CollectionPicture(GameCollection c, List<BitmapSource> covers)
    {
        if (!string.IsNullOrEmpty(c.CoverPath) && File.Exists(c.CoverPath) && ImageLoader.FromFile(c.CoverPath, 400) is { } own) return own;
        if (covers.Count == 0) return null;
        try
        {
            const int Size = 400;
            int across = covers.Count == 1 ? 1 : 2;
            double cell = Size / (double)across;
            var visual = new DrawingVisual();
            RenderOptions.SetBitmapScalingMode(visual, BitmapScalingMode.HighQuality);
            using (var dc = visual.RenderOpen())
            {
                dc.DrawRectangle(Frozen(Color.FromRgb(0x24, 0x27, 0x30)), null, new Rect(0, 0, Size, Size));
                for (int i = 0; i < across * across && i < covers.Count; i++)
                    dc.DrawRectangle(new ImageBrush(covers[i]) { Stretch = Stretch.UniformToFill }, null, new Rect(i % across * cell, i / across * cell, cell, cell));
            }
            var picture = new RenderTargetBitmap(Size, Size, 96, 96, PixelFormats.Pbgra32);
            picture.Render(visual);
            picture.Freeze();
            return picture;
        }
        catch (Exception) { return null; }
    }

    /// <summary>A on a collection's tile: its games fill the row. On the last tile: the Collections page.</summary>
    private void OpenCollectionTile(Game tile)
    {
        if (tile.LaunchId.Length == 0) { Push(new CollectionsScreen()); return; }
        _openCollection = tile.LaunchId;
        _scrollTarget = 0;
        GameList.SelectedItem = null;
        ApplyView();
    }

    /// <summary>B in a collection: back to the collections, on the one that was open. False when none is.</summary>
    private bool LeaveCollection()
    {
        if (_mode != HomeView.Favorites || _openCollection is not { } id) return false;
        _openCollection = null;
        GameList.SelectedItem = null;
        ApplyView();
        if (_view.FirstOrDefault(g => g.Kind == ItemKind.CollectionTile && g.LaunchId == id) is { } tile) GameList.SelectedItem = tile;
        return true;
    }

    /// <summary>The Favorites button as a heart or as collections. Animated: the symbol turns over into the other.</summary>
    private void TurnFavoritesButton(bool animate)
    {
        bool collections = Settings.HomeCollections;
        string glyph = collections ? CollectionsGlyph : HeartGlyph;
        FavBtn.ToolTip = collections ? "Collections" : "Favorites"; // also its label where the buttons have names

        void Show()
        {
            if (animate && Skins.Current != null) { ApplySkinIcons(); return; } // which comes back here, without the animation
            if (Skins.Current?.GlyphColor != null) return; // the style colors every symbol itself
            if (collections) FavBtn.Foreground = CollectionsColor;
            else if (ReferenceEquals(FavBtn.Foreground, CollectionsColor))
            {
                if (_glyphColors.GetValueOrDefault(FavBtn) is Brush own) FavBtn.Foreground = own;
                else FavBtn.Foreground = Frozen(Color.FromRgb(0xE8, 0x45, 0x3C));
            }
        }

        if (!animate || Theme.ReduceMotion || Perf.Active)
        {
            FavBtn.Content = glyph;
            Show();
            return;
        }
        var turn = new ScaleTransform(1, 1);
        var symbol = new TextBlock { Text = collections ? HeartGlyph : CollectionsGlyph, RenderTransformOrigin = new Point(0.5, 0.5), RenderTransform = turn };
        FavBtn.Content = symbol;
        var away = new DoubleAnimation(1, 0, TimeSpan.FromMilliseconds(130)) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseIn } };
        away.Completed += (_, _) =>
        {
            if (!ReferenceEquals(FavBtn.Content, symbol)) return; // pressed again meanwhile
            symbol.Text = glyph;
            Show();
            if (!ReferenceEquals(FavBtn.Content, symbol)) return;
            var back = new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(260)) { EasingFunction = new BackEase { EasingMode = EasingMode.EaseOut, Amplitude = 0.6 } };
            back.Completed += (_, _) => { if (ReferenceEquals(FavBtn.Content, symbol)) FavBtn.Content = glyph; };
            turn.BeginAnimation(ScaleTransform.ScaleXProperty, back);
        };
        turn.BeginAnimation(ScaleTransform.ScaleXProperty, away);
    }

    /// <summary>The hint for switching, while it can be done: what the press would show.</summary>
    private string FavoritesHint() => !FavoritesPicked ? "" : "{R3}  " + (Settings.HomeCollections ? "Show favorites" : "Show collections") + "      ";
}
