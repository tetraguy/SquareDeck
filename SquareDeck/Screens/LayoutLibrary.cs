using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using SquareDeck.Services;

namespace SquareDeck.Screens;

/// <summary>
/// 10.6.1: the Game library in one of the two designs besides the Default one (Settings > Themes > Library UI
/// layout): Big Picture, with the sections as tabs over two rows of tall covers and the highlighted game's name and
/// Play along the bottom, and Desktop, with the sections down a sidebar and a grid of covers with their names.
/// (Eleven more were tried in 10.6.1 and taken out again: only these two were kept.)
///
/// Everything is drawn on a 1280 x 720 canvas that is scaled to the window, around one highlighted game. The page
/// takes the controller itself: the stick or d-pad moves the highlight, A plays, X chooses the section and the
/// order, Y opens the game's options, LB / RB change section, LT / RT jump (by letter when sorted by name) and B
/// leaves. A tap or click on a game highlights it; on the highlighted one, plays it.
///
/// It has what the Default library has: the same sections (All games, Recently played, Favorites, Updates, each
/// store, each collection, Not installed, Wishlist and On sale) and the same line of buttons above the games
/// (Collections, Play time, Leaderboard, Boss fight, Mood, Passport and Add a game, each when it's turned on). Up from the top
/// row of games goes to the sections (in Big Picture; left from the first column in Desktop), where moving along
/// shows each one, and up again to that line; down comes back.
/// </summary>
public sealed partial class LayoutLibraryScreen : Screen
{
    /// <summary>Whether the library opens in one of these designs (not the Default one).</summary>
    public static bool On => UiLayouts.LibraryDesign != "default";

    private const double W = 1280, H = 720, Foot = 656;
    private const int MaxOnline = 400;

    /// <summary>A section of the library: what it's called, the group it's listed with, and which games are in it.</summary>
    private sealed record Section(string Id, string Name, string Group, string Glyph, Func<Game, bool> Matches);

    /// <summary>One of the buttons above the games: a page of its own (Collections, Play time, the play pages).</summary>
    private sealed record Extra(string Glyph, string Label, Action Open);

    private static readonly (string Id, string Name)[] Sorts = { ("recent", "Recently played"), ("name", "Name"), ("playtime", "Play time") };

    private readonly string _id = UiLayouts.LibraryDesign;
    private readonly Grid _root = new() { ClipToBounds = true, Focusable = true, FocusVisualStyle = null };
    private readonly Canvas _back = new(), _tiles = new(), _info = new(), _head = new();
    private readonly Dictionary<string, Grid> _faces = new();
    private readonly SemaphoreSlim _artGate = new(3);
    private CancellationTokenSource _cts = new();
    private readonly System.Windows.Threading.DispatcherTimer _clockTimer = new() { Interval = TimeSpan.FromSeconds(20) };
    private TextBlock? _clock;

    private List<Game> _list = new();
    private readonly Dictionary<string, int> _counts = new();
    private List<Section> _sections = new();
    private readonly List<Extra> _extras = new();
    /// <summary>Where the highlight is: on a game ("games"), on the sections ("tabs") or on the line of buttons ("extras").</summary>
    private string _zone = "games";
    private bool _onExtras => _zone == "extras";
    private int _extraAt;
    private string _section = "all", _sort = "recent";
    private string? _key;
    private int _at, _first = -1, _firstRow;
    private bool _open;

    public LayoutLibraryScreen()
    {
        _root.SetResourceReference(Panel.BackgroundProperty, "BgBrush");
        var stage = new Canvas { Width = W, Height = H, ClipToBounds = true };
        foreach (var layer in new[] { _back, _tiles, _info, _head })
        {
            layer.Width = W;
            layer.Height = H;
            stage.Children.Add(layer);
        }
        _root.Children.Add(new Viewbox { Stretch = Stretch.Uniform, Child = stage });
        _root.MouseWheel += (_, e) =>
        {
            Step(e.Delta < 0 ? NavAction.Down : NavAction.Up); // a row at a time
            e.Handled = true;
        };
        _clockTimer.Tick += (_, _) => { if (_clock != null) _clock.Text = DateTime.Now.ToShortTimeString(); };
        Content = _root;
    }

    public override void FocusDefault() => _root.Focus();

    public override void OnShown()
    {
        _open = true;
        string saved = Labs.Get("uilayout.newlibrary.sort", "recent");
        _sort = Sorts.Any(s => s.Id == saved) ? saved : "recent";
        Host.LibraryChanged += OnLibraryChanged;
        Host.ApplyCachedLists();
        DrawBack();
        Reload();
        Host.FreshenLists();
        _clockTimer.Start();
    }

    public override void OnResumed() => Reload();

    public override void OnClosed()
    {
        _open = false;
        Host.LibraryChanged -= OnLibraryChanged;
        _clockTimer.Stop();
        _cts.Cancel();
    }

    private void OnLibraryChanged()
    {
        if (!_open || !Host.IsTop(this)) return;
        _faces.Clear(); // the games may be new objects: their pictures are bound again
        Reload();
    }

    // ---------------------------------------------------------------- what to show

    private static bool PlayedLately(Game g) => g.RecentAt > DateTime.Now.AddDays(-30) && g.RecentAt < DateTime.Now.AddDays(1);

    /// <summary>The same sections as the Default library, in the same order and groups.</summary>
    private List<Section> BuildSections(List<Game> everything)
    {
        var list = new List<Section>
        {
            new("all", "All games", "Library", "\uE7FC", g => g.IsInstalled),
            new("recent", "Recently played", "Library", "\uE823", g => g.IsInstalled && PlayedLately(g)),
            new("favorites", "Favorites", "Library", "\uE734", g => g.IsFavorite),
            new("updates", "Updates", "Library", "\uE895", g => g.IsInstalled && g.HasUpdate),
        };
        foreach (var store in everything.Where(g => g.IsInstalled).Select(g => g.SourceName).Where(n => n.Length > 0)
                     .Distinct().OrderBy(n => n, StringComparer.CurrentCultureIgnoreCase))
            list.Add(new("src:" + store, store, "Stores", "\uE7BF", g => g.IsInstalled && g.SourceName == store));
        foreach (var c in Host.Library.Collections.OrderBy(c => c.Name, StringComparer.CurrentCultureIgnoreCase))
        {
            var keys = new HashSet<string>(c.Games);
            list.Add(new("col:" + c.Id, c.Name, "Collections", "\uE8F1", g => keys.Contains(g.Key)));
        }
        list.Add(new("notinstalled", "Not installed", "More", "\uE896", g => !g.IsInstalled && !g.OnWishlist));
        list.Add(new("wishlist", "Wishlist", "More", "\uEB51", g => g.OnWishlist));
        list.Add(new("onsale", "On sale", "More", "\uE8EC", g => g.OnWishlist && g.DiscountPercent > 0));
        return list;
    }

    /// <summary>The same line of buttons as the Default library has above its games (each only when it's turned on).</summary>
    private void BuildExtras()
    {
        _extras.Clear();
        void Add(string? lab, string glyph, string label, Func<Screen> page)
        {
            if (lab == null || Labs.On(lab)) _extras.Add(new Extra(glyph, label, () => Host.Push(page())));
        }
        Add(null, "\uE8F1", "Collections", () => new CollectionsScreen());
        Add(null, "\uE916", "Play time", () => new PlaytimeScreen());
        Add("leaderboard", "\uE716", "Leaderboard", PlayPages.Leaderboard);
        Add("boss", "\uE945", "Boss fight", PlayPages.Boss);
        Add("mood", "\uE76E", "Mood", PlayPages.Mood);
        Add("passport", "\uE909", "Passport", PlayPages.Passport);
        Add(null, "\uE710", "Add a game", () => new AddCustomGameScreen()); // 10.6.2: last, as in the Default library
        _extras.Add(new Extra("\uE72C", "Scan", () => _ = Host.ScanForNewGamesAsync()));
        _extraAt = Math.Clamp(_extraAt, 0, Math.Max(0, _extras.Count - 1));
        if (_extras.Count == 0 && _zone == "extras") _zone = "games";
    }

    private double PlayedSeconds(Game g)
    {
        var a = g.Actual;
        return Math.Max(Host.Playtime.TotalSeconds(a.Key), a.IsSteam ? (SteamLibrary.GetPlaytimeMinutes(a.AppId) ?? 0) * 60.0 : 0);
    }

    private static bool Played(Game g) => g.RecentAt > DateTime.MinValue.AddYears(1);

    /// <summary>Reads the games for the section again, in order, keeping the highlight on the same game when it's still there.</summary>
    private void Reload()
    {
        var everything = Host.AllGames.Concat(Host.NotInstalledGames).Concat(Host.WishlistGames)
            .Where(g => g.IsGame).GroupBy(g => g.Key).Select(x => x.First()).ToList();
        BuildExtras();
        _sections = BuildSections(everything);
        if (_sections.All(x => x.Id != _section)) _section = "all";
        foreach (var x in _sections) _counts[x.Id] = everything.Count(x.Matches);
        var section = _sections.First(x => x.Id == _section);
        IEnumerable<Game> games = everything.Where(section.Matches);
        string sort = _section == "recent" ? "recent" : _sort;
        games = sort switch
        {
            "name" => games.OrderBy(g => g.Name, StringComparer.CurrentCultureIgnoreCase),
            "playtime" => games.OrderByDescending(PlayedSeconds).ThenBy(g => g.Name, StringComparer.CurrentCultureIgnoreCase),
            _ => games.OrderByDescending(g => g.RecentAt).ThenBy(g => g.Name, StringComparer.CurrentCultureIgnoreCase)
        };
        bool online = section.Group == "More";
        _list = games.Take(online ? MaxOnline : int.MaxValue).ToList();
        if (online)
        {
            var missing = _list.Where(g => g.Cover == null && g.IsSteam).Take(80).ToList();
            if (missing.Count > 0) Host.EnsureCovers(missing);
        }
        int kept = _key == null ? -1 : _list.FindIndex(g => g.Key == _key);
        _at = kept >= 0 ? kept : Math.Clamp(_at, 0, Math.Max(0, _list.Count - 1));
        if (kept < 0) _firstRow = 0;
        _head.Children.Clear();
        DrawHead();
        Render(force: true);
    }

    private string SortName => Sorts.First(s => s.Id == (_section == "recent" ? "recent" : _sort)).Name;
    private string SectionName => _sections.FirstOrDefault(s => s.Id == _section)?.Name ?? "";
    private Game? Selected => _at >= 0 && _at < _list.Count ? _list[_at] : null;

    // ---------------------------------------------------------------- moving around

    /// <summary>Both designs are a grid read across, row by row: how many to a row, and how many rows show.</summary>
    private (int Cols, int Rows) GridOf => Blades ? (1, BladeRows) : _id == "desktop" ? (6, 2) : (8, 2);

    private void Step(NavAction action)
    {
        if (Blades) { StepBlades(action); return; }
        int n = _list.Count;
        int dx = action == NavAction.Left ? -1 : action == NavAction.Right ? 1 : 0;
        int dy = action == NavAction.Up ? -1 : action == NavAction.Down ? 1 : 0;
        var (cols, _) = GridOf;
        bool side = _id == "desktop"; // its sections are down the left, not across the top
        // The line of buttons above the games: left and right along it, down to the sections (Big Picture) or the games.
        if (_zone == "extras")
        {
            if (dx != 0)
            {
                int next = Math.Clamp(_extraAt + dx, 0, _extras.Count - 1);
                if (next == _extraAt)
                {
                    if (!side || dx > 0) return;
                    _zone = "tabs"; // Desktop: left from the first button goes to the sections down the left
                }
                _extraAt = next;
            }
            else if (dy > 0) _zone = !side || n == 0 ? "tabs" : "games"; // (with no games, the sections are all there is)
            else return;
            Redraw();
            return;
        }
        // The sections: moving along them shows each one straight away; toward the games goes back to them.
        if (_zone == "tabs")
        {
            int along = side ? dy : dx;
            if (along != 0)
            {
                int at = Math.Max(0, _sections.FindIndex(x => x.Id == _section)), next = at + along;
                if (next >= 0 && next < _sections.Count) SetSection(_sections[next].Id);
                else if (side && along < 0 && _extras.Count > 0) { _zone = "extras"; Redraw(); }
                return;
            }
            if ((side ? dx > 0 : dy > 0) && n > 0) _zone = "games";
            else if (!side && dy < 0 && _extras.Count > 0) _zone = "extras";
            else return;
            Redraw();
            return;
        }
        // From the games: up from the top row (or anywhere, with no games) and, in Desktop, left from the first column.
        if (n == 0 || (dy < 0 && _at < cols) || (side && dx < 0 && _at % cols == 0))
        {
            if (n > 0 && side && dy < 0 && _extras.Count == 0) return;
            _zone = side && dy < 0 && _extras.Count > 0 && n > 0 ? "extras" : "tabs";
            Redraw();
            return;
        }
        if (n == 0) return;
        int to = _at;
        if (dx != 0) to = _at + dx;
        else
        {
            to = _at + dy * cols;
            if (to >= n && _at / cols < (n - 1) / cols) to = n - 1; // a short last row: its last game
        }
        if (to < 0 || to >= n || to == _at) return;
        _at = to;
        Render();
    }

    /// <summary>LT / RT: the next or previous letter when sorted by name, otherwise a screenful on.</summary>
    private void Jump(int direction)
    {
        int n = _list.Count;
        if (n == 0) return;
        int to = _at;
        bool byName = _sort == "name" && _section != "recent";
        if (byName)
        {
            string here = Letter(_list[_at]);
            if (direction > 0) to = _list.FindIndex(_at, g => Letter(g) != here);
            else
            {
                int before = _list.FindLastIndex(_at, _at + 1, g => Letter(g) != here);
                to = before < 0 ? -1 : _list.FindIndex(g => Letter(g) == Letter(_list[before]));
            }
            if (to < 0) return;
        }
        else
        {
            var (cols, rows) = GridOf;
            to = Math.Clamp(_at + direction * cols * rows, 0, n - 1);
        }
        if (to == _at) return;
        _at = to;
        UiSound.Page();
        Render();
    }

    private static string Letter(Game g)
    {
        char c = g.Name.Length > 0 ? char.ToUpperInvariant(g.Name[0]) : '#';
        return c is >= 'A' and <= 'Z' ? c.ToString() : "#";
    }

    private void SetSection(string id)
    {
        if (id == _section) return;
        _section = id;
        _key = null;
        _at = 0;
        _firstRow = 0;
        UiSound.Page();
        Reload();
        if (id is "notinstalled" or "wishlist" or "onsale") Host.FreshenLists(opened: true);
    }

    private void Tap(int index)
    {
        if (index < 0 || index >= _list.Count) return;
        if (index == _at && _zone == "games") { Play(); return; }
        _at = index;
        UiSound.Move();
        if (_zone != "games") { _zone = "games"; Redraw(); }
        else Render();
    }

    /// <summary>The head (where the highlight on the buttons is drawn) and the games, both again.</summary>
    private void Redraw()
    {
        _head.Children.Clear();
        DrawHead();
        Render();
    }

    private void OpenExtra(int index)
    {
        if (index < 0 || index >= _extras.Count) return;
        UiSound.Select();
        _extras[index].Open();
    }

    private void Play()
    {
        if (Selected is not { } g) return;
        UiSound.Select();
        _ = Host.ActivateAsync(g);
    }

    /// <summary>X: the section, the order, and the way to the full Game library.</summary>
    private async Task FilterAsync()
    {
        bool fixedOrder = _section == "recent";
        var options = new List<(string Label, string Glyph)>();
        var sections = _sections.ToList();
        foreach (var s in sections) options.Add((s.Name, s.Id == _section ? "\uE73E" : s.Glyph));
        if (!fixedOrder) foreach (var s in Sorts) options.Add((Loc.T("Sort by") + ": " + Loc.T(s.Name), s.Id == _sort ? "\uE73E" : "\uE8CB"));
        options.Add(("Open the full Game library", "\uE8F1"));
        int choice = await Host.AskWithIconsAsync("Show and sort", "Search and the other views are in the full Game library.", options.ToArray());
        if (choice < 0 || !_open) return;
        if (choice < sections.Count) { SetSection(sections[choice].Id); return; }
        choice -= sections.Count;
        if (!fixedOrder)
        {
            if (choice < Sorts.Length)
            {
                _sort = Sorts[choice].Id;
                Labs.Put("uilayout.newlibrary.sort", _sort);
                Reload();
                return;
            }
            choice -= Sorts.Length;
        }
        if (choice == 0) Host.Push(Switch2LibraryScreen.CreateUsual());
    }

    public override bool OnAction(NavAction action)
    {
        switch (action)
        {
            case NavAction.Left or NavAction.Right or NavAction.Up or NavAction.Down:
                Step(action);
                return true;
            case NavAction.Accept:
                if (_onExtras) OpenExtra(_extraAt);
                else if (_zone == "tabs") { if (_list.Count > 0) { _zone = "games"; UiSound.Select(); Redraw(); } }
                else Play();
                return true;
            case NavAction.X:
                UiSound.Select();
                _ = FilterAsync();
                return true;
            case NavAction.Y:
                if (_zone == "games" && Selected is { } g) _ = Host.OpenOptionsAsync(g);
                return true;
            case NavAction.LB or NavAction.RB:
            {
                if (_sections.Count == 0) return true;
                int at = Math.Max(0, _sections.FindIndex(s => s.Id == _section));
                SetSection(_sections[(at + (action == NavAction.RB ? 1 : -1) + _sections.Count) % _sections.Count].Id);
                return true;
            }
            case NavAction.LT or NavAction.RT:
                Jump(action == NavAction.RT ? 1 : -1);
                return true;
        }
        return false;
    }

    // ---------------------------------------------------------------- drawing: the pieces

    private static Brush Res(string key) => Application.Current.TryFindResource(key) as Brush ?? Brushes.Gray;
    private static Color ResColor(string key, Color otherwise) => (Application.Current.TryFindResource(key) as SolidColorBrush)?.Color ?? otherwise;
    private static Brush Tint(string key, byte alpha)
    {
        var c = ResColor(key, Colors.Gray);
        return new SolidColorBrush(Color.FromArgb(alpha, c.R, c.G, c.B));
    }

    private static T Put<T>(Canvas on, T element, double x, double y) where T : UIElement
    {
        Canvas.SetLeft(element, x);
        Canvas.SetTop(element, y);
        on.Children.Add(element);
        return element;
    }

    private static Rectangle Block(double w, double h, Brush fill, double radius = 0) =>
        new() { Width = w, Height = h, Fill = fill, RadiusX = radius, RadiusY = radius, IsHitTestVisible = false };

    /// <summary>Text in the page's own words (translated as usual), or a name that is kept as it is.</summary>
    private static TextBlock Words(string text, double size, Brush color, bool bold = false, double width = 0, bool keep = false, bool wrap = false)
    {
        var t = new TextBlock
        {
            Text = text, FontSize = size, Foreground = color, FontWeight = bold ? FontWeights.SemiBold : FontWeights.Normal,
            TextTrimming = TextTrimming.CharacterEllipsis, TextWrapping = wrap ? TextWrapping.Wrap : TextWrapping.NoWrap
        };
        if (width > 0) t.Width = width;
        if (keep) Loc.SetKeep(t, true);
        return t;
    }

    /// <summary>
    /// Shrinks something to a width when it's wider than that (never enlarges it): the chips, tabs and counts grow
    /// with the font and the language, and must stay whole inside the room the layout has for them.
    /// </summary>
    private static Viewbox Fit(UIElement child, double width) =>
        new() { Stretch = Stretch.Uniform, StretchDirection = StretchDirection.DownOnly, MaxWidth = width, Child = child };

    /// <summary>A box of a set width holding something at its left, middle or right (so nothing has to be measured).</summary>
    private static Grid Slot(double width, double height, UIElement child, HorizontalAlignment align, bool top = false)
    {
        var g = new Grid { Width = width, Height = height };
        if (child is FrameworkElement fe) { fe.HorizontalAlignment = align; fe.VerticalAlignment = top ? VerticalAlignment.Top : VerticalAlignment.Center; }
        g.Children.Add(child);
        return g;
    }

    /// <summary>
    /// A game's tall poster, filling whatever it's put in. Its square cover shows until the poster has been fetched
    /// (or for good, when the game has none), an app shows its icon, and the name
    /// stands in while there's no picture at all. Kept, so moving along doesn't make them again.
    /// </summary>
    private Grid Face(Game item, double radius)
    {
        string id = item.Key + "|" + radius;
        if (_faces.TryGetValue(id, out var had))
        {
            Detach(had);
            return had;
        }
        if (_faces.Count > 420) _faces.Clear();
        var actual = item.Actual;
        var corner = new CornerRadius(radius);
        var face = new Grid();
        face.Children.Add(new Border { CornerRadius = corner, Background = new SolidColorBrush(Color.FromRgb(0x24, 0x27, 0x30)) });
        Binding From(object source, string path) => new(path) { Source = source, Mode = BindingMode.OneWay };
        if (item.UsesIcon)
        {
            var wash = new Border { CornerRadius = corner };
            wash.SetBinding(Border.BackgroundProperty, From(item, nameof(Game.TileBackground)));
            var icon = new Image { Stretch = Stretch.Uniform, Margin = new Thickness(10), MaxWidth = 96, MaxHeight = 96 };
            icon.SetBinding(Image.SourceProperty, From(item, nameof(Game.ShownCover)));
            face.Children.Add(wash);
            face.Children.Add(icon);
        }
        else
        {
            var name = new TextBlock
            {
                Text = item.Name, FontSize = 12, FontWeight = FontWeights.SemiBold, Foreground = Brushes.White, TextWrapping = TextWrapping.Wrap,
                TextTrimming = TextTrimming.CharacterEllipsis, TextAlignment = TextAlignment.Center, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(6)
            };
            Loc.SetKeep(name, true);
            face.Children.Add(name);
            var square = new ImageBrush { Stretch = Stretch.UniformToFill };
            BindingOperations.SetBinding(square, ImageBrush.ImageSourceProperty, From(item, nameof(Game.ShownCover)));
            face.Children.Add(new Border { CornerRadius = corner, Background = square });
            if (actual.IsGame)
            {
                var tall = new ImageBrush { Stretch = Stretch.UniformToFill };
                BindingOperations.SetBinding(tall, ImageBrush.ImageSourceProperty, From(actual, nameof(Game.ShownPortrait)));
                face.Children.Add(new Border { CornerRadius = corner, Background = tall });
                if (actual.PortraitCover == null && !actual.PortraitTried) _ = FetchAsync(actual);
            }
        }
        _faces[id] = face;
        return face;
    }

    /// <summary>The tall art from SteamGridDB, a few at a time; it's kept on the game, and the tile shows it by itself.</summary>
    private async Task FetchAsync(Game actual)
    {
        var cts = _cts;
        try
        {
            await _artGate.WaitAsync(cts.Token);
        }
        catch (OperationCanceledException) { return; }
        try
        {
            if (cts.IsCancellationRequested || actual.PortraitCover != null || actual.PortraitTried) return;
            using var client = new SteamGridDbClient(Host.Settings.SteamGridDbApiKey);
            var art = await Task.Run(async () =>
            {
                var path = await client.GetPortraitAsync(actual, cts.Token);
                return path == null ? null : (ImageSource?)ImageLoader.FromFile(path, 360);
            }, cts.Token);
            actual.PortraitTried = true;
            if (art != null) actual.PortraitCover = art;
        }
        catch (Exception) { }
        finally { _artGate.Release(); }
    }

    /// <summary>A game on the page: its picture at a size, which a tap highlights (or plays, when it's the highlighted one).</summary>
    private Grid Tile(int index, double w, double h, double radius)
    {
        var tile = new Grid { Width = w, Height = h, Background = Brushes.Transparent, Cursor = Cursors.Hand };
        tile.Children.Add(Face(_list[index], radius));
        tile.MouseLeftButtonUp += (_, e) => { Tap(index); e.Handled = true; };
        return tile;
    }

    /// <summary>The highlight: a ring in the accent color just outside a tile.</summary>
    private void Ring(Canvas on, double x, double y, double w, double h, double radius)
    {
        Put(on, new Border { Width = w + 8, Height = h + 8, CornerRadius = new CornerRadius(radius + 4), BorderThickness = new Thickness(3), BorderBrush = Res("AccentBrush"), IsHitTestVisible = false }, x - 4, y - 4);
    }

    private Border PlayButton(Game g, double width = 0)
    {
        var label = Words(g.IsInstalled ? "Play" : "Open", 18, Res("BgBrush"), bold: true);
        label.HorizontalAlignment = HorizontalAlignment.Center;
        label.VerticalAlignment = VerticalAlignment.Center;
        var pill = new Border { Height = 46, CornerRadius = new CornerRadius(23), Padding = new Thickness(40, 0, 40, 0), Background = Res("AccentBrush"), Child = label, Cursor = Cursors.Hand, HorizontalAlignment = HorizontalAlignment.Left };
        if (width > 0) { pill.Width = width; pill.Padding = new Thickness(0); }
        pill.MouseLeftButtonUp += (_, e) => { Play(); e.Handled = true; };
        return pill;
    }

    private string PlayTime(Game g)
    {
        double minutes = PlayedSeconds(g) / 60;
        return minutes >= 60 ? Loc.T($"{minutes / 60:0.#} hrs") : minutes >= 1 ? Loc.T($"{minutes:0} min") : "";
    }

    private static string LastPlayed(Game g) => Played(g.Actual) ? Loc.T(Ui.Ago(g.Actual.RecentAt)) : Loc.T("Not played yet");

    /// <summary>"Last played: yesterday  ·  12 hrs  ·  Steam", each part only when there is one.</summary>
    private TextBlock Facts(Game g, double width = 0, bool store = true)
    {
        var parts = new List<string>();
        if (g.IsInstalled) parts.Add(Played(g.Actual) ? Loc.T("Last played") + ": " + LastPlayed(g) : Loc.T("Not played yet"));
        else if (g.OnWishlist) parts.Add(Loc.T("Wishlist") + (g.DiscountPercent > 0 ? $"  -{g.DiscountPercent}%" + (g.Price.Length > 0 ? "  " + g.Price : "") : ""));
        else parts.Add(Loc.T("Not installed"));
        if (PlayTime(g) is { Length: > 0 } time) parts.Add(time);
        if (store && g.Actual.SourceName is { Length: > 0 } source) parts.Add(source);
        return Words(string.Join("  ·  ", parts), 15, Res("SubtleBrush"), width: width, keep: true);
    }

    /// <summary>Name and facts at the left of a line, Play at its right.</summary>
    private Grid NameLine(Game g, double width, double titleSize)
    {
        var line = new Grid { Width = width };
        line.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        line.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var words = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        words.Children.Add(Words(g.Name, titleSize, Res("FgBrush"), bold: true, keep: true));
        var facts = Facts(g);
        facts.Margin = new Thickness(0, 4, 0, 0);
        words.Children.Add(facts);
        line.Children.Add(words);
        var play = PlayButton(g);
        play.VerticalAlignment = VerticalAlignment.Center;
        play.Margin = new Thickness(20, 0, 0, 0);
        Grid.SetColumn(play, 1);
        line.Children.Add(play);
        return line;
    }

    /// <summary>
    /// The sections as words on a line, the one in use underlined in the accent color, a little more room where one
    /// group ends and the next starts. With more sections than fit, the line is slid along so the one in use shows,
    /// and an arrow at either end says there are more that way. While the highlight is on the sections, the one in
    /// use is in a ring.
    /// </summary>
    private Canvas Tabs(double width)
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal };
        Border? current = null;
        string? group = null;
        foreach (var s in _sections)
        {
            bool on = s.Id == _section;
            string id = s.Id;
            var words = new StackPanel { Orientation = Orientation.Horizontal };
            words.Children.Add(Words(s.Name, 17, on ? Res("FgBrush") : Res("SubtleBrush"), bold: on, keep: s.Group is "Stores" or "Collections"));
            if (_counts.GetValueOrDefault(s.Id) is > 0 and var n)
            {
                var count = Words(n.ToString("N0"), 13, Res("SubtleBrush"), keep: true);
                count.Margin = new Thickness(7, 0, 0, 0);
                count.VerticalAlignment = VerticalAlignment.Center;
                words.Children.Add(count);
            }
            bool ringed = on && _zone == "tabs";
            var line = new Border { Padding = new Thickness(0, 0, 0, 4), BorderThickness = new Thickness(0, 0, 0, 3), Child = words, BorderBrush = on && !ringed ? Res("AccentBrush") : Brushes.Transparent };
            var tab = new Border { Padding = new Thickness(10, 3, 10, 0), Margin = new Thickness(group != null && s.Group != group ? 22 : 0, 0, 8, 0), BorderThickness = new Thickness(2), CornerRadius = new CornerRadius(9), Child = line,
                                   Cursor = Cursors.Hand, Background = ringed ? Tint("AccentBrush", 0x30) : Brushes.Transparent, BorderBrush = ringed ? Res("AccentBrush") : Brushes.Transparent };
            tab.MouseLeftButtonUp += (_, e) => { SetSection(id); e.Handled = true; };
            row.Children.Add(tab);
            if (on) current = tab;
            group = s.Group;
        }
        var strip = new Canvas { Width = width, Height = 40, ClipToBounds = true };
        strip.Children.Add(row);
        // An arrow over each end, on a patch of the page's color fading out toward the middle; shown only when there's more that way.
        Grid Arrow(bool right)
        {
            var bg = ResColor("BgBrush", Colors.Black);
            var clear = Color.FromArgb(0, bg.R, bg.G, bg.B);
            var patch = new Grid { Width = 64, Height = 40, Visibility = Visibility.Collapsed, IsHitTestVisible = false,
                                   Background = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(1, 0),
                                       GradientStops = { new GradientStop(right ? clear : bg, 0), new GradientStop(bg, right ? 0.55 : 0.45), new GradientStop(right ? bg : clear, 1) } } };
            patch.Children.Add(new TextBlock { Text = right ? "\uE76C" : "\uE76B", FontFamily = Ui.IconFont, FontSize = 16, Foreground = Res("AccentBrush"), VerticalAlignment = VerticalAlignment.Center,
                                               HorizontalAlignment = right ? HorizontalAlignment.Right : HorizontalAlignment.Left, Margin = new Thickness(4, 0, 4, 4) });
            Canvas.SetLeft(patch, right ? width - 64 : 0);
            strip.Children.Add(patch);
            return patch;
        }
        var before = Arrow(false);
        var after = Arrow(true);
        // Sizes are only known once it's on the page (the font comes from the style).
        row.Loaded += (_, _) =>
        {
            if (current == null || row.ActualWidth <= width) return;
            double left = current.TranslatePoint(new Point(0, 0), row).X;
            // The section in use near the middle, with room each side for the arrows.
            double offset = Math.Clamp(left + current.ActualWidth / 2 - width / 2, 0, row.ActualWidth - width);
            if (left - offset < 40 && offset > 0) offset = Math.Max(0, left - 40);
            Canvas.SetLeft(row, -offset);
            before.Visibility = offset > 1 ? Visibility.Visible : Visibility.Collapsed;
            after.Visibility = offset < row.ActualWidth - width - 1 ? Visibility.Visible : Visibility.Collapsed;
        };
        return strip;
    }

    /// <summary>The line of buttons above the games, the highlighted one ringed in the accent color.</summary>
    private StackPanel ExtraChips()
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal };
        for (int i = 0; i < _extras.Count; i++)
        {
            int index = i;
            bool on = _onExtras && i == _extraAt;
            var words = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            words.Children.Add(new TextBlock { Text = _extras[i].Glyph, FontFamily = Ui.IconFont, FontSize = 13, Foreground = Res("FgBrush"), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 1, 7, 0) });
            words.Children.Add(Words(_extras[i].Label, 13, Res("FgBrush")));
            var chip = new Border { Height = 30, CornerRadius = new CornerRadius(15), Padding = new Thickness(13, 0, 14, 0), Margin = new Thickness(0, 0, 8, 0), Child = words, Cursor = Cursors.Hand,
                                    Background = Res("CircleBrush"), BorderThickness = new Thickness(2), BorderBrush = on ? Res("AccentBrush") : Brushes.Transparent };
            chip.MouseLeftButtonUp += (_, e) => { OpenExtra(index); e.Handled = true; };
            row.Children.Add(chip);
        }
        return row;
    }

    /// <summary>"124  ·  Sort by: Name", for a corner of the page.</summary>
    private string CountLine => _list.Count.ToString("N0") + "  ·  " + Loc.T("Sort by") + ": " + Loc.T(SortName);

    // ---------------------------------------------------------------- drawing: the page

    /// <summary>The first game showing: the grid scrolls a row at a time, just far enough to keep the highlight on the page.</summary>
    private int Window()
    {
        var (cols, rows) = GridOf;
        int row = _at / cols;
        if (row < _firstRow) _firstRow = row;
        if (row >= _firstRow + rows) _firstRow = row - rows + 1;
        return _firstRow * cols;
    }

    private void Render(bool force = false)
    {
        _info.Children.Clear();
        if (_list.Count == 0)
        {
            _tiles.Children.Clear();
            _first = -1;
            _key = null;
            var note = Words((_section == "notinstalled" ? Host.NotInstalledProblem()?.Text : null) ?? "Nothing here yet. Try another section with LB / RB.", 18, Res("SubtleBrush"), wrap: true);
            note.TextAlignment = TextAlignment.Center;
            Put(_info, Slot(_id == "desktop" ? W - 232 : W, 60, note, HorizontalAlignment.Center), _id == "desktop" ? 232 : 0, 320);
            return;
        }
        _at = Math.Clamp(_at, 0, _list.Count - 1);
        var g = _list[_at];
        _key = g.Key;
        int first = Window();
        if (force || first != _first)
        {
            _first = first;
            _tiles.Children.Clear();
            DrawTiles(first);
        }
        DrawInfo(g, first);
    }

    /// <summary>The title, the clock and the button hints (the same in every layout, so the buttons never change meaning).</summary>
    private void DrawHead()
    {
        if (Blades) { DrawBladesHead(); return; }
        if (_id != "desktop") Put(_head, Words("Game library", 24, Res("FgBrush"), bold: true), 40, 18);
        _clock = Words(DateTime.Now.ToShortTimeString(), 18, Res("FgBrush"), keep: true);
        Put(_head, Slot(200, 30, _clock, HorizontalAlignment.Right), W - 240, 18);

        double left = _id == "desktop" ? 262 : 30;
        var line = Block(W - left - 30, 1, Res("FgBrush"));
        line.Opacity = 0.2;
        Put(_head, line, left, Foot);
        var hints = new HintBar("{Select}  Play      {Details}  Show and sort      {Options}  Options      LB / RB  Section      LT / RT  Jump      {Back}  Back");
        Put(_head, Slot(W - left - 56, H - Foot, hints, HorizontalAlignment.Right), left, Foot);

        TextBlock Count() => Words(CountLine, 14, Res("SubtleBrush"), keep: true);
        if (_id == "desktop")
        {
            DrawSidebar();
            if (_extras.Count > 0) Put(_head, Fit(ExtraChips(), 740), 276, 14);
            Put(_head, Words(SectionName, 24, Res("FgBrush"), bold: true, width: 500, keep: true), 276, 54);
            Put(_head, Slot(440, 24, Fit(Count(), 440), HorizontalAlignment.Right), 796, 62);
        }
        else
        {
            Put(_head, Slot(460, 30, Fit(Count(), 460), HorizontalAlignment.Right), 570, 18);
            if (_extras.Count > 0) Put(_head, Fit(ExtraChips(), 1154), 63, 58);
            Put(_head, Tabs(1174), 53, 96);
        }
    }

    /// <summary>
    /// Desktop: the sections down a sidebar with their counts, a thin line between the groups. With more than fit,
    /// the ones around the section in use show.
    /// </summary>
    private void DrawSidebar()
    {
        Put(_head, Words("Library", 22, Res("FgBrush"), bold: true), 22, 22);
        const int room = 14;
        int at = Math.Max(0, _sections.FindIndex(s => s.Id == _section));
        int from = _sections.Count <= room ? 0 : Math.Clamp(at - room / 2, 0, _sections.Count - room);
        double y = 64;
        string? group = null;
        foreach (var s in _sections.Skip(from).Take(room))
        {
            if (group != null && s.Group != group)
            {
                Put(_head, Block(184, 1, Tint("FgBrush", 0x26)), 24, y + 4);
                y += 10;
            }
            group = s.Group;
            bool on = s.Id == _section;
            string id = s.Id;
            var row = new Grid { Width = 208, Height = 34, Cursor = Cursors.Hand, Background = Brushes.Transparent };
            if (on)
            {
                bool ringed = _zone == "tabs"; // the highlight is on the sections
                row.Children.Add(new Border { CornerRadius = new CornerRadius(8), Background = ringed ? Tint("AccentBrush", 0x30) : Tint("FgBrush", 0x22), BorderThickness = new Thickness(2),
                                              BorderBrush = ringed ? Res("AccentBrush") : Brushes.Transparent });
                row.Children.Add(new Border { Width = 3, Height = 18, CornerRadius = new CornerRadius(1.5), Background = Res("AccentBrush"), HorizontalAlignment = HorizontalAlignment.Left });
            }
            var name = Words(s.Name, 15, on ? Res("FgBrush") : Res("SubtleBrush"), bold: on, width: 142, keep: s.Group is "Stores" or "Collections");
            name.Margin = new Thickness(12, 0, 0, 0);
            name.HorizontalAlignment = HorizontalAlignment.Left;
            name.VerticalAlignment = VerticalAlignment.Center;
            row.Children.Add(name);
            if (_counts.GetValueOrDefault(s.Id) is > 0 and var n)
            {
                var count = Words(n.ToString("N0"), 13, Res("SubtleBrush"), keep: true);
                count.HorizontalAlignment = HorizontalAlignment.Right;
                count.VerticalAlignment = VerticalAlignment.Center;
                count.Margin = new Thickness(0, 0, 12, 0);
                row.Children.Add(count);
            }
            row.MouseLeftButtonUp += (_, e) => { SetSection(id); e.Handled = true; };
            Put(_head, row, 12, y);
            y += 36;
        }
    }
}
