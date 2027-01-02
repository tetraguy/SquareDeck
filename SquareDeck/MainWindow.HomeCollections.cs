using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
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
        _coverLooks = 0;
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
        var row = Library.Collections.Select(c => CollectionTile(c).Tile).ToList();
        row.Add(_manageCollectionsTile);
        // Games you own but haven't installed are only read when something asks for them: a collection can be made of them.
        if (!_listsApplied && AllGames.Any() && Library.Collections.Any(c => CollectionsScreen.GamesOf(this, c).Count < c.Games.Count))
            Dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(() =>
            {
                ApplyCachedLists();
                _coverLooks = 0;
                RefreshCollages();
            }));
        WatchCollages();
        return row;
    }

    /// <summary>Most games a collage shows.</summary>
    private const int CollageGames = 12;

    /// <summary>A collection's tile, with its picture, name and count as they are now. Changed: something about it is new.</summary>
    private (Game Tile, bool Changed, bool Waiting) CollectionTile(GameCollection c)
    {
        var games = CollectionsScreen.GamesOf(this, c);
        bool own = !string.IsNullOrEmpty(c.CoverPath) && File.Exists(c.CoverPath);
        var shown = games.Take(CollageGames).ToList();
        bool known = _collectionTiles.TryGetValue(c.Id, out var before);
        // While a game is played the covers are put away: the collage made before stays.
        if (known && shown.Any(g => g.Parked)) return (before.Tile, false, false);
        if (!own) EnsureCovers(shown.Where(g => g.Cover == null).ToList());
        var ready = shown.Where(g => g.Cover is BitmapSource || g.PortraitCover is BitmapSource).ToList();
        string shape = Game.Wide ? "wide" : Game.Portrait ? "tall" : "square";
        int Id(object? o) => o == null ? 0 : System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(o);
        string look = string.Join("|", c.Name, c.Icon, own ? c.CoverPath : "", games.Count, shape, FontFamily.Source, string.Join(",", ready.Select(g => Id(g.Cover) + "-" + Id(g.PortraitCover))));
        bool waiting = !own && (ready.Count < shown.Count || games.Count < c.Games.Count);
        if (known && before.Look == look) return (before.Tile, false, waiting);
        string count = games.Count == 1 ? Loc.T("1 game") : Loc.F("{0} games", games.Count);
        var tile = known && before.Tile.CollectionIcon == c.Icon ? before.Tile
            : new Game { Kind = ItemKind.CollectionTile, LaunchId = c.Id, CollectionIcon = c.Icon, OriginalName = c.Name };
        tile.Name = c.Name;
        tile.Subtitle = count;
        var pictures = own && ImageLoader.FromFile(c.CoverPath!, 600) is { } picture ? new List<(ImageSource?, ImageSource?)> { (picture, null) }
            : ready.Select(g => (g.Cover, g.PortraitCover)).ToList();
        tile.Cover = Collage(pictures, shape, c.Name, count);
        _collectionTiles[c.Id] = (look, tile);
        return (tile, true, waiting);
    }

    private bool _collageWatch;

    /// <summary>Covers still on their way (just after starting, or after games were added): looked at again until they're in.</summary>
    private void WatchCollages()
    {
        if (_collageWatch || _coverLooks >= 12 || !Library.Collections.Any(c => CollectionTile(c).Waiting)) return;
        _collageWatch = true;
        _coverLooks++;
        var later = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1.5) };
        later.Tick += (_, _) => { later.Stop(); _collageWatch = false; RefreshCollages(); };
        later.Start();
    }

    private void RefreshCollages()
    {
        if (_mode != HomeView.Favorites || !Settings.HomeCollections || _openCollection != null || _screens.Count > 0) return;
        bool changed = false;
        foreach (var c in Library.Collections) changed |= CollectionTile(c).Changed;
        if (changed) { _coverLooks = 0; ApplyView(); } // which goes on watching
        else WatchCollages();
    }

    /// <summary>How many covers go on each line of a collage, for a number of games and the tile's shape.</summary>
    private static int[] CollageLines(int games, string shape) => shape switch
    {
        "tall" => games switch
        {
            1 => new[] { 1 }, 2 => new[] { 1, 1 }, 3 => new[] { 1, 2 }, 4 => new[] { 2, 2 }, 5 => new[] { 2, 1, 2 }, 6 => new[] { 2, 2, 2 },
            7 => new[] { 2, 3, 2 }, 8 => new[] { 3, 2, 3 }, 9 => new[] { 3, 3, 3 }, 10 => new[] { 3, 2, 3, 2 }, 11 => new[] { 3, 3, 2, 3 }, _ => new[] { 3, 3, 3, 3 }
        },
        "wide" => games switch
        {
            <= 4 => new[] { games }, 5 => new[] { 2, 3 }, 6 => new[] { 3, 3 }, 7 => new[] { 3, 4 }, 8 => new[] { 4, 4 },
            9 => new[] { 4, 5 }, 10 => new[] { 5, 5 }, 11 => new[] { 5, 6 }, _ => new[] { 6, 6 }
        },
        _ => games switch
        {
            1 => new[] { 1 }, 2 => new[] { 2 }, 3 => new[] { 1, 2 }, 4 => new[] { 2, 2 }, 5 => new[] { 2, 3 }, 6 => new[] { 3, 3 },
            7 => new[] { 2, 3, 2 }, 8 => new[] { 3, 2, 3 }, 9 => new[] { 3, 3, 3 }, 10 => new[] { 3, 4, 3 }, 11 => new[] { 4, 3, 4 }, _ => new[] { 4, 4, 4 }
        }
    };

    /// <summary>
    /// The covers of a collection's games (or the one picture you chose for it) put together in the shape of Home's tiles, with its name and number of games
    /// along the bottom. Null without covers: its symbol is shown.
    /// </summary>
    private ImageSource? Collage(List<(ImageSource? Square, ImageSource? Tall)> games, string shape, string name, string count)
    {
        if (games.Count == 0) return null;
        try
        {
            var (w, h) = shape switch { "tall" => (400, 600), "wide" => (690, 322), _ => (480, 480) };
            const double gap = 4;
            var visual = new DrawingVisual();
            RenderOptions.SetBitmapScalingMode(visual, BitmapScalingMode.HighQuality);
            using (var dc = visual.RenderOpen())
            {
                dc.DrawRectangle(Frozen(Color.FromRgb(0x12, 0x14, 0x1A)), null, new Rect(0, 0, w, h));
                var lines = CollageLines(games.Count, shape);
                double high = (h - gap * (lines.Length - 1)) / lines.Length;
                int at = 0;
                for (int line = 0; line < lines.Length; line++)
                {
                    double across = (w - gap * (lines[line] - 1)) / lines[line];
                    for (int i = 0; i < lines[line] && at < games.Count; i++, at++)
                    {
                        // The tall cover where the space is tall, so less of it is cut off.
                        var g = games[at];
                        var cover = (across < high * 0.85 ? g.Tall ?? g.Square : g.Square ?? g.Tall)!;
                        var brush = new ImageBrush(cover) { Stretch = Stretch.UniformToFill };
                        RenderOptions.SetBitmapScalingMode(brush, BitmapScalingMode.HighQuality);
                        dc.DrawRectangle(brush, null, new Rect(i * (across + gap), line * (high + gap), across, high));
                    }
                }
                // The name, on a shade that rises from the bottom.
                double size = shape == "tall" ? 38 : 34, side = 22;
                FormattedText Words(string text, double em, FontWeight weight, int most) => new(text, System.Globalization.CultureInfo.CurrentUICulture, FlowDirection.LeftToRight,
                    new Typeface(FontFamily, FontStyles.Normal, weight, FontStretches.Normal), em, Brushes.White, 1.0)
                    { MaxTextWidth = w - side * 2, MaxLineCount = most, Trimming = TextTrimming.CharacterEllipsis };
                var title = Words(name, size, FontWeights.Bold, 2);
                var small = Words(count, size * 0.62, FontWeights.Normal, 1);
                double top = h - 20 - small.Height - title.Height;
                double from = Math.Max(0, top - 90);
                var shade = new LinearGradientBrush(Color.FromArgb(0, 0, 0, 0), Color.FromArgb(0xE6, 0, 0, 0), 90);
                shade.GradientStops.Add(new GradientStop(Color.FromArgb(0xB4, 0, 0, 0), 0.45));
                dc.DrawRectangle(shade, null, new Rect(0, from, w, h - from));
                dc.DrawText(title, new Point(side, top));
                dc.PushOpacity(0.85);
                dc.DrawText(small, new Point(side, top + title.Height));
                dc.Pop();
            }
            var picture = new RenderTargetBitmap(w, h, 96, 96, PixelFormats.Pbgra32);
            picture.Render(visual);
            picture.Freeze();
            return picture;
        }
        catch (Exception) { return null; }
    }

    /// <summary>X on a collection's tile: its name, its games, its picture, or the whole collection gone.</summary>
    private async Task ManageCollectionTileAsync(Game tile)
    {
        if (Library.Collections.FirstOrDefault(c => c.Id == tile.LaunchId) is not { } c) return;
        int at = _view.IndexOf(tile);
        if (!await CollectionsScreen.ManageAsync(this, c)) return;
        _coverLooks = 0;
        Library.Save();
        NotifyLibraryChanged();
        if (Library.Collections.Contains(c) || _view.Count == 0) return;
        _collectionTiles.Remove(c.Id);
        GameList.SelectedItem = _view[Math.Clamp(at, 0, _view.Count - 1)]; // deleted: on to the one that took its place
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
