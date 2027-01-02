using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;
using SquareDeck.Services;

namespace SquareDeck.Screens;

/// <summary>
/// Experimental "Switch 2 style Library": the game library laid out the way the Switch 2 lays out System Settings.
/// The sections on the left in plain type, the one you're in blue with a bar beside it, and a storage gauge under
/// them like the Switch's System Memory bar. The games on the right as flat rows on thin lines, each with its small
/// cover, its store and facts in gray and the play time in blue, under bar-and-name headings (Today, This week... or
/// A, B, C...). The highlight is the soft card with the rim, and every color follows the UI style, as Settings does.
///
/// 9.2.7: a detail panel across the top of the games shows the highlighted game: its banner art faded in, the cover,
/// the name, its play time, achievements, when it was last played and its size, following the highlight. The section's
/// name and count share one line with Show as and Sort by, as two chips.
///
/// Controls: up / down move, moving through the sections shows each straight away, right goes into the games and left
/// back to the sections. A plays, X opens the game's page, Y its options, LT / RT change section, View changes how the games are shown (rows, compact list, square icons, tall covers,
/// banners or spotlight), Sort by changes the
/// order, and B goes from the games back to the sections, then out.
/// </summary>
public sealed class Switch2LibraryScreen : Screen
{
    public static bool On => Labs.On("newlibrary");

    /// <summary>The library page in the look chosen in Experimental.</summary>
    /// 10.6.1: the design chosen in Settings > Themes > Library UI layout, when that isn't Default.
    public static Screen Create() => LayoutLibraryScreen.On ? new LayoutLibraryScreen() : CreateUsual();

    /// <summary>The usual library page (the full one: collections, the wishlist, search and its own views).</summary>
    public static Screen CreateUsual() => On ? new Switch2LibraryScreen() : new LibraryScreen();

    private const int MaxShown = 400;

    private sealed record Section(string Id, string Name, string Group, Func<Game, bool> Matches);

    private static readonly (string Id, string Name)[] Sorts =
        { ("recent", "Recently played"), ("name", "Name"), ("playtime", "Play time"), ("size", "Size") };

    /// <summary>How the games are shown (Show as, or the View button).</summary>
    public static readonly (string Id, string Name, string About)[] Views =
    {
        // 9.3.5: just these three (Compact list, Banners and Spotlight are gone; a saved one falls back to Tall covers).
        ("square", "Square icons", "The square covers in a grid, as on the Home screen"),
        ("tall", "Tall covers", "Tall poster art in a grid"),
        ("rows", "Rows", "A row per game: small cover and facts"),
    };

    private bool GridView => _view is "square" or "tall" or "wide" or "spotlight";

    /// <summary>A cover on the page: bound to its picture only near the screen.</summary>
    private sealed class CoverSlot
    {
        public required Border Box;
        public required Image Picture;
        public required Game Game;
        public string Kind = "square"; // square | tall | wide
        public bool Bound;
        public Action? Done; // 9.3.0: after the art is put in (the backdrop fades it in)
    }

    /// <summary>Wide banner art fetched this session, by game (tall art is kept on the game itself).</summary>
    private static readonly Dictionary<string, ImageSource?> BannerArt = new();

    private readonly StackPanel _nav = new() { Margin = new Thickness(0, 6, 0, 10) };
    private readonly StackPanel _rows = new() { Margin = new Thickness(0, 0, 18, 30) };
    private readonly ScrollViewer _navScroll;
    private readonly ScrollViewer _rowScroll;
    private readonly Border _storage = new() { Margin = new Thickness(2, 4, 2, 4), Padding = new Thickness(8, 8, 8, 8), CornerRadius = new CornerRadius(10), BorderThickness = new Thickness(3) };
    private readonly System.Windows.Threading.DispatcherTimer _showSoon = new() { Interval = TimeSpan.FromMilliseconds(110) };
    private readonly System.Windows.Threading.DispatcherTimer _realizeSoon = new() { Interval = TimeSpan.FromMilliseconds(60) };
    private readonly List<CoverSlot> _covers = new();
    private readonly Border _spotlight = new() { Margin = new Thickness(6, 14, 6, 4), Height = 230, CornerRadius = new CornerRadius(14), ClipToBounds = true };
    // 9.2.7: the highlighted game, large, across the top of the games (not in Spotlight, which has its own).
    // 9.3.0: the highlighted game's card, down the right of the games: its art, name, and a few facts in tiles.
    private readonly Border _detail = new() { Width = 400, Margin = new Thickness(10, 12, 18, 12), Padding = new Thickness(14), CornerRadius = new CornerRadius(14), BorderThickness = new Thickness(1) };
    // 9.2.7: the fun parts of the library in a line above the panel: the friends leaderboard, the Backlog Boss fight,
    // the mood picker and your Gamer Passport (each when it's turned on in Settings).
    // Shared out evenly across the width (a plain line ran off the edge with five of them and wide fonts).
    // 9.3.0: slim chips (an icon and a short name) in a line from the left, so none are cut off.
    private readonly StackPanel _extras = new() { Orientation = Orientation.Horizontal, Margin = new Thickness(2, 10, 14, 0) };
    private readonly System.Windows.Threading.DispatcherTimer _detailSoon = new() { Interval = TimeSpan.FromMilliseconds(90) };
    private Game? _detailWanted;
    private string? _detailShown;
    private CancellationTokenSource? _artCts;
    private readonly SemaphoreSlim _artGate = new(3);
    private string _view = "tall";

    private List<Section> _sections = new();
    private string _section = "all";
    private string _sort = "recent";
    private string? _lastGame;
    private Button? _pendingNav;

    // 9.1.9: the sections blade folds away (the button at its top; 9.3.0: no longer LB, which switches pages), and the grids fit more games to a row.
    private bool _folded = Labs.Get("newlibrary.folded", "0") == "1";
    private Grid _left = null!;
    private Rectangle _divider = null!;
    private readonly Border _unfold = new() { Width = 48, Visibility = Visibility.Collapsed };
    private FrameworkElement _foldButton = null!;

    public Switch2LibraryScreen()
    {
        _navScroll = new ScrollViewer
        {
            VerticalScrollBarVisibility = ScrollBarVisibility.Hidden, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
            PanningMode = PanningMode.VerticalOnly, Focusable = false, Content = _nav
        };
        _rowScroll = new ScrollViewer
        {
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
            PanningMode = PanningMode.VerticalOnly, Focusable = false, Content = _rows
        };
        _rowScroll.ScrollChanged += (_, _) => RealizeSoon();
        _rowScroll.SizeChanged += (_, e) =>
        {
            RealizeSoon();
            // Banners are sized to fit the row: a new width lays them out again.
            // (The page's first layout always does, even while it's still sliding in: the covers were sized on a guess
            // until then, and used to stay that way, a row short.)
            if (GridView && e.WidthChanged && (Math.Abs(e.NewSize.Width - e.PreviousSize.Width) > 40 || _roomGuessed) && (_roomGuessed || Host?.IsTop(this) == true)
                && Math.Abs(RowRoom() - _roomBuilt) > 10)
                Dispatcher.BeginInvoke(new Action(() => ShowSection(_section, focusRows: _rows.IsKeyboardFocusWithin)));
        };
        _realizeSoon.Tick += (_, _) => Realize();
        _showSoon.Tick += (_, _) =>
        {
            _showSoon.Stop();
            if (_pendingNav?.DataContext is string id && id != _section) ShowSection(id, focusRows: false);
        };

        // Left: the sections over the storage gauge. Right: the games. A thin line between, as on the Switch 2.
        var left = new Grid { Width = 272 };
        _left = left;
        left.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        left.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        left.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        // Fold the sections away: a small button at the top of the blade.
        _foldButton = FoldButton("\uE76B", "Hide the sections", () => SetFolded(true, focusNav: false));
        _foldButton.HorizontalAlignment = HorizontalAlignment.Right;
        _foldButton.Margin = new Thickness(0, 0, 10, 0);
        left.Children.Add(_foldButton);
        Grid.SetRow(_navScroll, 1);
        left.Children.Add(_navScroll);
        Grid.SetRow(_storage, 2);
        left.Children.Add(_storage);
        // 9.2.7: the storage gauge opens the Storage advisor (select it, click it or tap it).
        _storage.Focusable = true;
        _storage.FocusVisualStyle = null;
        _storage.Cursor = System.Windows.Input.Cursors.Hand;
        _storage.ToolTip = "Storage advisor: every installed game and its size";
        _storage.BorderBrush = Brushes.Transparent;
        _storage.Background = Brushes.Transparent;
        _storage.GotKeyboardFocus += (_, _) => { _storage.SetResourceReference(Border.BorderBrushProperty, "S2Rim"); _storage.SetResourceReference(Border.BackgroundProperty, "S2Card"); };
        _storage.LostKeyboardFocus += (_, _) => { _storage.BorderBrush = Brushes.Transparent; _storage.Background = Brushes.Transparent; };
        _storage.MouseLeftButtonUp += (_, e) => { e.Handled = true; OpenStorage(); };
        _storage.TouchUp += (_, e) => { e.Handled = true; OpenStorage(); };
        // Folded: a slim strip with the button that brings them back.
        _unfold.Child = UnfoldTab(() => SetFolded(false, focusNav: true));

        var divider = new Rectangle { Width = 1, Margin = new Thickness(8, 18, 18, 18) };
        divider.SetResourceReference(Shape.FillProperty, "S2Line");
        _divider = divider;

        var body = new Grid { Margin = new Thickness(0, 4, 0, 0) };
        body.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        body.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        body.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        var leftHolder = new Grid();
        leftHolder.Children.Add(left);
        leftHolder.Children.Add(_unfold);
        body.Children.Add(leftHolder);
        Grid.SetColumn(divider, 1);
        body.Children.Add(divider);
        // Right: the chips over the games, with the highlighted game's card down the right-hand side (9.3.0).
        var right = new Grid();
        right.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        right.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        right.Children.Add(_extras);
        var games = new Grid();
        games.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        games.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        games.Children.Add(_rowScroll);
        Grid.SetColumn(_detail, 1);
        games.Children.Add(_detail);
        Grid.SetRow(games, 1);
        right.Children.Add(games);
        _detail.SetResourceReference(Border.BackgroundProperty, "S2Card");
        _detail.SetResourceReference(Border.BorderBrushProperty, "S2Line");
        _detailSoon.Tick += (_, _) => { _detailSoon.Stop(); if (_detailWanted != null) ShowDetail(_detailWanted); };
        Grid.SetColumn(right, 2);
        body.Children.Add(right);

        SetPage("Library", body,
            "{Select}  Play      {Details}  Details      {Options}  Options      LT / RT  Section      {Back}  Back", wide: true);
        UseSwitch2Chrome("Library", "\uE8F1");
        // A light tick on the controller as the highlight moves, as in Settings (if vibration is on there).
        AddHandler(UIElement.GotKeyboardFocusEvent, new System.Windows.Input.KeyboardFocusChangedEventHandler((_, e) =>
        {
            if (Host?.Settings.RumbleInSettings == true && e.NewFocus is Button && e.OldFocus is Button && !ReferenceEquals(e.NewFocus, e.OldFocus))
                Host.Rumble(16);
        }));
    }

    // ---------------------------------------------------------------- life

    public override void OnShown()
    {
        ApplyFold();
        _sort = Sorts.Any(s => s.Id == Labs.Get("newlibrary.sort", "recent")) ? Labs.Get("newlibrary.sort", "recent") : "recent";
        // 9.3.5: Tall covers by default (and for a saved view that's gone); switched to once, after which your choice stays.
        if (Labs.Get("newlibrary.tall935") != "1") { Labs.Put("newlibrary.view", "tall"); Labs.Put("newlibrary.tall935", "1"); }
        _view = Views.Any(v => v.Id == Labs.Get("newlibrary.view", "tall")) ? Labs.Get("newlibrary.view", "tall") : "tall";
        Host.LibraryChanged += OnLibraryChanged;
        Host.ApplyCachedLists();
        Rebuild(focusRows: true);
        Host.FreshenLists();
    }

    public override void OnResumed()
    {
        RefreshSwitch2Colors(); // a UI style may have been chosen meanwhile
        Rebuild(focusRows: true);
    }

    public override void OnClosed()
    {
        Host.LibraryChanged -= OnLibraryChanged;
        _showSoon.Stop();
        _realizeSoon.Stop();
        _detailSoon.Stop();
        _artCts?.Cancel();
    }

    private void OnLibraryChanged() => Dispatcher.BeginInvoke(new Action(() =>
    {
        if (Host.IsTop(this)) Rebuild(focusRows: _rows.IsKeyboardFocusWithin);
    }));

    // ---------------------------------------------------------------- what's in the library

    private List<Game> Everything() => Host.AllGames.Concat(Host.NotInstalledGames).Concat(Host.WishlistGames)
        .Where(g => g.IsGame).GroupBy(g => g.Key).Select(x => x.First()).ToList();

    private double Minutes(Game g) => g.IsSteam ? SteamLibrary.GetPlaytimeMinutes(g.AppId) ?? 0 : Host.Playtime.TotalSeconds(g.Key) / 60;

    private static bool Played(DateTime when) => when > DateTime.MinValue.AddYears(1) && when < DateTime.Now.AddDays(1);

    private List<Section> BuildSections(List<Game> everything)
    {
        var list = new List<Section>
        {
            new("all", "All games", "Library", g => g.IsInstalled), // 9.2.7: "games", not "software"
            new("recent", "Recently played", "Library", g => g.IsInstalled && Played(g.RecentAt) && g.RecentAt > DateTime.Now.AddDays(-30)),
            new("favorites", "Favorites", "Library", g => g.IsFavorite),
            new("updates", "Updates", "Library", g => g.IsInstalled && g.HasUpdate),
        };
        foreach (var store in everything.Where(g => g.IsInstalled).Select(g => g.SourceName).Where(s => s.Length > 0)
                     .Distinct().OrderBy(s => s, StringComparer.CurrentCultureIgnoreCase))
            list.Add(new("src:" + store, store, "Stores", g => g.IsInstalled && g.SourceName == store));
        foreach (var c in Host.Library.Collections.OrderBy(c => c.Name, StringComparer.CurrentCultureIgnoreCase))
        {
            var keys = new HashSet<string>(c.Games);
            list.Add(new("col:" + c.Id, c.Name, "Collections", g => keys.Contains(g.Key)));
        }
        list.Add(new("notinstalled", "Not installed", "More", g => !g.IsInstalled && !g.OnWishlist));
        list.Add(new("wishlist", "Wishlist", "More", g => g.OnWishlist));
        // 9.3.5: wishlist games on sale now.
        list.Add(new("onsale", "On sale", "More", g => g.OnWishlist && g.DiscountPercent > 0));
        return list;
    }

    // ---------------------------------------------------------------- building

    private void BuildExtras()
    {
        _extras.Children.Clear();
        void Extra(string? lab, string glyph, string label, string full, Func<Screen>? page, Action? act = null)
        {
            if (lab != null && !Labs.On(lab)) return;
            var content = new StackPanel { Orientation = Orientation.Horizontal };
            content.Children.Add(new TextBlock { Text = glyph, FontFamily = Ui.IconFont, FontSize = 14, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 1, 7, 0) });
            content.Children.Add(new TextBlock { Text = label, VerticalAlignment = VerticalAlignment.Center });
            var b = new Button { Style = ChipStyle, Content = content, DataContext = "extra:" + (lab ?? label), FontSize = 13, ToolTip = full };
            b.Margin = new Thickness(0, 0, 8, 0);
            b.Click += (_, _) => { if (page != null) Host.Push(page()); else act?.Invoke(); };
            _extras.Children.Add(b);
        }
        Extra(null, "\uE8F1", "Collections", "Your collections", () => new CollectionsScreen());
        Extra(null, "\uE916", "Play time", "Your play time", () => new PlaytimeScreen()); // 9.2.7: moved here from Your profile
        Extra("leaderboard", "\uE716", "Leaderboard", "Friends leaderboard", PlayPages.Leaderboard);
        Extra("boss", "\uE945", "Boss fight", "Backlog Boss fight", PlayPages.Boss);
        Extra("mood", "\uE76E", "Mood", "Mood picker", PlayPages.Mood);
        Extra("passport", "\uE909", "Passport", "Gamer Passport", PlayPages.Passport);
        // 10.6.2: adding your own game (a program, a shortcut or link, a script), last in the line.
        Extra(null, "\uE710", "Add a game", "Add your own game: a program, a shortcut or link, or a script", () => new AddCustomGameScreen());
        Extra(null, "\uE72C", "Scan", "Look for newly installed games", null, () => _ = Host.ScanForNewGamesAsync());
        _extras.Visibility = _extras.Children.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    private IEnumerable<Button> ExtraButtons => _extras.Children.OfType<Button>();

    private void Rebuild(bool focusRows)
    {
        BuildExtras();
        var everything = Everything();
        _sections = BuildSections(everything);
        if (_sections.All(s => s.Id != _section)) _section = "all";
        BuildNav(everything);
        BuildStorage(everything);
        ShowSection(_section, focusRows);
    }

    private void BuildNav(List<Game> everything)
    {
        _nav.Children.Clear();
        string? group = null;
        foreach (var s in _sections)
        {
            if (group != null && s.Group != group)
            {
                var line = new Rectangle { Height = 1, Margin = new Thickness(40, 8, 18, 8) };
                line.SetResourceReference(Shape.FillProperty, "S2Line");
                _nav.Children.Add(line);
            }
            group = s.Group;
            int count = everything.Count(s.Matches);
            var grid = new Grid();
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            grid.Children.Add(new TextBlock { Text = s.Name, TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center });
            if (count > 0)
            {
                var n = Ui.Text(count.ToString("N0"), 16, "SubtleBrush");
                n.VerticalAlignment = VerticalAlignment.Center;
                n.Margin = new Thickness(12, 0, 0, 0);
                Grid.SetColumn(n, 1);
                grid.Children.Add(n);
            }
            var button = new Button { Style = Switch2Settings.NavStyle, Content = grid, DataContext = s.Id, Tag = s.Id == _section ? "selected" : null };
            button.GotKeyboardFocus += (_, _) =>
            {
                // Moving through the sections shows each one, once the highlight settles.
                _pendingNav = button;
                _showSoon.Stop();
                _showSoon.Start();
            };
            button.Click += (_, _) =>
            {
                _showSoon.Stop();
                if (s.Id != _section) ShowSection(s.Id, focusRows: true);
                else FocusRows();
            };
            _nav.Children.Add(button);
        }
    }

    /// <summary>
    /// Under the sections: how much room the games take, as the Switch shows System Memory. The bar is the drives the
    /// games are installed on: the games in the highlight color, everything else on them in gray, the free space empty.
    /// </summary>
    private void BuildStorage(List<Game> everything)
    {
        var installed = everything.Where(g => g.IsInstalled).ToList();
        long games = installed.Sum(g => Math.Max(0, g.SizeOnDisk));
        long total = 0, free = 0;
        try
        {
            var roots = installed.Select(g => g.InstallDir).Where(d => !string.IsNullOrEmpty(d))
                .Select(d => System.IO.Path.GetPathRoot(d!)).Where(r => !string.IsNullOrEmpty(r))
                .Distinct(StringComparer.OrdinalIgnoreCase);
            foreach (var root in roots)
            {
                var drive = new DriveInfo(root!);
                if (!drive.IsReady) continue;
                total += drive.TotalSize;
                free += drive.AvailableFreeSpace;
            }
        }
        catch (Exception) { }

        var panel = new StackPanel();
        // 9.2.7: the name and the games' share side by side in their own columns, so they can't run into each other.
        var head = new Grid { Margin = new Thickness(0, 0, 0, 8) };
        head.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        head.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        head.Children.Add(Ui.Text("Storage", 16, "FgBrush"));
        var used = Ui.Text(Size(games) + " in games", 16, "AccentBrush");
        used.HorizontalAlignment = HorizontalAlignment.Right;
        used.TextTrimming = TextTrimming.CharacterEllipsis;
        used.Margin = new Thickness(10, 0, 0, 0);
        Grid.SetColumn(used, 1);
        head.Children.Add(used);
        panel.Children.Add(head);

        if (total > 0)
        {
            double width = 240;
            double gameShare = Math.Clamp((double)games / total, 0, 1);
            double otherShare = Math.Clamp((double)(total - free - games) / total, 0, 1 - gameShare);
            var track = new Grid { Height = 12, Width = width, HorizontalAlignment = HorizontalAlignment.Left, ClipToBounds = true };
            track.Clip = new RectangleGeometry(new Rect(0, 0, width, 12), 6, 6);
            var back = new Border { Background = new SolidColorBrush(Switch2Settings.Off) { Opacity = 0.55 } };
            track.Children.Add(back);
            var bars = new StackPanel { Orientation = Orientation.Horizontal };
            var mine = new Border { Width = Math.Max(gameShare > 0 ? 4 : 0, width * gameShare) };
            mine.SetResourceReference(Border.BackgroundProperty, "AccentBrush");
            bars.Children.Add(mine);
            bars.Children.Add(new Border { Width = width * otherShare, Background = new SolidColorBrush(Switch2Settings.Subtle) { Opacity = 0.6 } });
            track.Children.Add(bars);
            panel.Children.Add(track);
            panel.Children.Add(Ui.Text($"{Size(free)} free of {Size(total)}", 14, "SubtleBrush"));
            ((TextBlock)panel.Children[^1]).Margin = new Thickness(0, 8, 0, 0);
        }
        _storage.Child = panel;
        _storage.Visibility = games > 0 || total > 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    private void OpenStorage()
    {
        UiSound.Select();
        Host.Push(new StorageAdvisorScreen());
    }

    private static string Size(long bytes) =>
        bytes >= 1L << 40 ? $"{bytes / (double)(1L << 40):0.#} TB" : bytes >= 1L << 30 ? $"{bytes / (double)(1L << 30):0.#} GB" : $"{bytes / (double)(1L << 20):0} MB";

    private void ShowSection(string id, bool focusRows)
    {
        if (id != _section && id is "notinstalled" or "wishlist" or "onsale") Dispatcher.BeginInvoke(new Action(() => Host.FreshenLists(opened: true)));
        _section = id;
        foreach (var b in _nav.Children.OfType<Button>()) b.Tag = Equals(b.DataContext, id) ? "selected" : null;
        var section = _sections.FirstOrDefault(s => s.Id == id) ?? _sections[0];

        IEnumerable<Game> games = Everything().Where(section.Matches);
        string sort = id == "recent" ? "recent" : _sort;
        games = sort switch
        {
            "name" => games.OrderBy(g => g.Name, StringComparer.CurrentCultureIgnoreCase),
            "playtime" => games.OrderByDescending(Minutes).ThenBy(g => g.Name, StringComparer.CurrentCultureIgnoreCase),
            "size" => games.OrderByDescending(g => g.SizeOnDisk).ThenBy(g => g.Name, StringComparer.CurrentCultureIgnoreCase),
            _ => games.OrderByDescending(g => Played(g.RecentAt) ? g.RecentAt : DateTime.MinValue).ThenBy(g => g.Name, StringComparer.CurrentCultureIgnoreCase)
        };
        var list = games.Take(MaxShown).ToList();

        _rows.Children.Clear();
        _covers.Clear();
        _artCts?.Cancel();
        _artCts = new CancellationTokenSource();
        _rowScroll.ScrollToTop();

        // 9.2.7: the section's title and how many games on the left, Show as and Sort by as two chips on the right, all
        // on one line (they were two settings rows taking a line of their own).
        var top = new DockPanel { Margin = new Thickness(10, 18, 8, 8), LastChildFill = true };
        if (id != "recent")
        {
            var sortChip = Chip("\uE8CB", Sorts.First(x => x.Id == _sort).Name, "setting:Sort by", CycleSort);
            DockPanel.SetDock(sortChip, Dock.Right);
            top.Children.Add(sortChip);
        }
        var viewChip = Chip(ViewGlyph(_view), Views.First(v => v.Id == _view).Name, "setting:Show as", () => _ = ChooseViewAsync());
        DockPanel.SetDock(viewChip, Dock.Right);
        top.Children.Add(viewChip);
        var heading = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        heading.Children.Add(Ui.Text(section.Name, 28, "FgBrush").Also(t => t.TextTrimming = TextTrimming.CharacterEllipsis));
        if (list.Count > 0)
            heading.Children.Add(Ui.Text(list.Count == 1 ? "1 game" : $"{list.Count:N0} games", 17, "SubtleBrush")
                .Also(t => { t.VerticalAlignment = VerticalAlignment.Bottom; t.Margin = new Thickness(14, 0, 0, 4); }));
        top.Children.Add(heading);
        _rows.Children.Add(top);

        if (_view == "spotlight" && list.Count > 0)
        {
            _rows.Children.Add(_spotlight);
            ShowSpotlight(list.FirstOrDefault(g => g.Key == _lastGame) ?? list[0]);
        }

        var problem = id == "notinstalled" ? Host.NotInstalledProblem() : null;
        if (problem is { } why)
        {
            _rows.Children.Add(Ui.Text(why.Text, 17, "SubtleBrush").Also(t => { t.TextWrapping = TextWrapping.Wrap; t.TextTrimming = TextTrimming.None; t.Margin = new Thickness(26, 14, 26, 6); }));
            if (why.NeedsKey)
            {
                var add = Ui.PanelButton("Add Steam Web API key");
                add.HorizontalAlignment = HorizontalAlignment.Left;
                add.Margin = new Thickness(26, 6, 0, 10);
                add.Click += (_, _) => _ = SettingsScreen.EditSteamKeyAsync(Host, () => _ = Host.LoadOwnedGamesAsync(refresh: true));
                _rows.Children.Add(add);
            }
        }
        if (list.Count == 0 && problem == null)
        {
            var empty = Ui.Text(id switch
            {
                "favorites" => "No favorites yet. Press Y on a game and choose Favorite to add one.",
                "updates" => "Everything's up to date.",
                "recent" => "Nothing played in the last 30 days.",
                "wishlist" => "Your Steam wishlist is empty, or Steam isn't connected.",
                "onsale" => "Nothing on your wishlist is on sale right now.",
                _ when id.StartsWith("col:") => "This collection is empty. Press Y on a game to add it.",
                _ => "No games here."
            }, 18, "SubtleBrush");
            empty.TextWrapping = TextWrapping.Wrap;
            empty.Margin = new Thickness(26, 30, 26, 0);
            _rows.Children.Add(empty);
        }

        string? group = null;
        WrapPanel? shelf = null;
        Func<Game, string?> groupOf = g => sort switch
        {
            "recent" => When(g),
            "name" when !GridView || list.Count > 24 => Letter(g),
            _ => null
        };
        foreach (var g in list)
        {
            string? next = groupOf(g);
            if (next != null && next != group)
            {
                group = next;
                _rows.Children.Add(Switch2Settings.Header(next));
                shelf = null;
            }
            if (GridView)
            {
                if (shelf == null) { shelf = new WrapPanel { Margin = new Thickness(4, 4, 0, 6) }; _rows.Children.Add(shelf); }
                shelf.Children.Add(GameTile(g));
            }
            else _rows.Children.Add(_view == "compact" ? CompactRow(g) : GameRow(g));
        }
        if (list.Count == MaxShown)
            _rows.Children.Add(new TextBlock { Text = $"Showing the first {MaxShown}.", Margin = new Thickness(26, 18, 0, 0) }
                .Also(t => t.SetResourceReference(TextBlock.ForegroundProperty, "SubtleBrush")));

        if (id is "notinstalled" or "wishlist" or "onsale")
        {
            var missing = list.Where(g => g.Cover == null && g.IsSteam).Take(80).ToList();
            if (missing.Count > 0) Host.EnsureCovers(missing);
        }
        _detailShown = null;
        // 9.3.0: the game's card down the right (not in Spotlight, which shows the game large itself).
        _detail.Visibility = _view != "spotlight" && list.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        _detailShown = null;
        if (_detail.Visibility == Visibility.Visible) ShowDetail(list.FirstOrDefault(g => g.Key == _lastGame) ?? list[0]);
        Dispatcher.BeginInvoke(new Action(Realize), System.Windows.Threading.DispatcherPriority.Loaded);
        if (focusRows) FocusRows();
    }

    private static string When(Game g)
    {
        if (!Played(g.RecentAt)) return "Not played yet";
        var days = (DateTime.Today - g.RecentAt.Date).TotalDays;
        return days < 1 ? "Today" : days < 2 ? "Yesterday" : days < 7 ? "This week" : days < 31 ? "This month" : days < 365 ? "This year" : "Earlier";
    }

    private static string Letter(Game g)
    {
        char c = g.Name.Length > 0 ? char.ToUpperInvariant(g.Name[0]) : '#';
        return char.IsLetter(c) ? c.ToString() : "#";
    }

    private static Style? _chip;

    /// <summary>9.2.7: a rounded chip (Show as, Sort by): a soft card, and the Switch 2's rimmed highlight when chosen.</summary>
    private static Style ChipStyle => _chip ??= (Style)System.Windows.Markup.XamlReader.Parse(
        """
        <Style xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation" xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml" TargetType="Button">
          <Setter Property="Foreground" Value="{DynamicResource FgBrush}"/>
          <Setter Property="FontSize" Value="16"/>
          <Setter Property="Margin" Value="8,0,0,0"/>
          <Setter Property="Height" Value="42"/>
          <Setter Property="VerticalAlignment" Value="Center"/>
          <Setter Property="FocusVisualStyle" Value="{x:Null}"/>
          <Setter Property="Cursor" Value="Hand"/>
          <Setter Property="Template">
            <Setter.Value>
              <ControlTemplate TargetType="Button">
                <Grid>
                  <Border x:Name="Card" CornerRadius="21" BorderThickness="3" BorderBrush="Transparent" Background="{DynamicResource S2Card}"/>
                  <Border Padding="12,0,12,0">
                    <ContentPresenter VerticalAlignment="Center"/>
                  </Border>
                </Grid>
                <ControlTemplate.Triggers>
                  <Trigger Property="IsKeyboardFocused" Value="True">
                    <Setter TargetName="Card" Property="BorderBrush" Value="{DynamicResource S2Rim}"/>
                    <Setter TargetName="Card" Property="Effect" Value="{DynamicResource S2Glow}"/>
                  </Trigger>
                  <Trigger Property="IsMouseOver" Value="True">
                    <Setter TargetName="Card" Property="BorderBrush" Value="{DynamicResource S2Line}"/>
                  </Trigger>
                </ControlTemplate.Triggers>
              </ControlTemplate>
            </Setter.Value>
          </Setter>
        </Style>
        """);

    private Button Chip(string glyph, string value, string id, Action click)
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal };
        row.Children.Add(new TextBlock { Text = glyph, FontFamily = new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets"), FontSize = 15, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 1, 10, 0) }
            .Also(t => t.SetResourceReference(TextBlock.ForegroundProperty, "AccentBrush")));
        row.Children.Add(new TextBlock { Text = value, VerticalAlignment = VerticalAlignment.Center });
        row.Children.Add(new TextBlock { Text = "\uE70D", FontFamily = new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets"), FontSize = 10, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(10, 2, 0, 0), Opacity = 0.7 });
        var button = new Button { Style = ChipStyle, Content = row, DataContext = id, ToolTip = id == "setting:Sort by" ? "Sort by" : "Show as (View)" };
        button.Click += (_, _) => click();
        return button;
    }

    private static string ViewGlyph(string view) => view switch
    {
        "rows" => "\uE8FD",
        "compact" => "\uE8A4",
        "tall" => "\uE8B9",
        "wide" => "\uE8A1",
        "spotlight" => "\uE7B3",
        _ => "\uF0E2"
    };

    /// <summary>A game: its small cover, the name, its store and facts in gray, small labels, and the play time in blue.</summary>
    private Button GameRow(Game g)
    {
        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(78) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var box = GridScreen.ImageBox(60, 60, out var cover);
        if (g.UsesIcon && !g.IconFills) { cover.Stretch = Stretch.Uniform; cover.Margin = new Thickness(10); if (g.TileBackground != null) box.Background = g.TileBackground; }
        box.VerticalAlignment = VerticalAlignment.Center;
        box.HorizontalAlignment = HorizontalAlignment.Left;
        if (!g.IsInstalled && !g.OnWishlist) box.Opacity = 0.55;
        grid.Children.Add(box);
        _covers.Add(new CoverSlot { Box = box, Picture = cover, Game = g });

        var words = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 14, 0) };
        words.Children.Add(new TextBlock { Text = g.Name, FontSize = 20, TextTrimming = TextTrimming.CharacterEllipsis });
        var facts = new List<string> { g.IsInstalled ? g.SourceName : g.OnWishlist ? "Wishlist" + (g.Price.Length > 0 ? "  ·  " + g.Price : "") : "Not installed" };
        if (!g.IsInstalled && StoreCountBadge.Words(g) is { } onStores) facts.Add(onStores);
        if (Host.CategoryOf(g) is string category) facts.Add(category);
        if (g.SizeOnDisk > 0) facts.Add(Size(g.SizeOnDisk));
        if (Played(g.RecentAt)) facts.Add("Played " + Ui.Ago(g.RecentAt));
        var line = Ui.Text(string.Join("  ·  ", facts), 15, "SubtleBrush");
        line.TextTrimming = TextTrimming.CharacterEllipsis;
        line.Margin = new Thickness(0, 3, 0, 0);
        words.Children.Add(line);
        Grid.SetColumn(words, 1);
        grid.Children.Add(words);

        var right = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        if (g.IsRunning) right.Children.Add(Label("Running", Color.FromRgb(0x2E, 0xB8, 0x72)));
        else if (g.HasUpdate) right.Children.Add(Label("Update", Switch2Settings.Blue));
        if (g.IsFavorite) right.Children.Add(Ui.Glyph("\uE735", 16, "AccentBrush").Also(t => { t.VerticalAlignment = VerticalAlignment.Center; t.Margin = new Thickness(0, 0, 16, 0); }));
        // 9.3.5: no play time here: the card on the right shows it. The size, when sorted by size.
        string value = _sort == "size" && g.SizeOnDisk > 0 ? Size(g.SizeOnDisk)
            : g.OnWishlist && g.DiscountPercent > 0 ? $"-{g.DiscountPercent}%" + (g.Price.Length > 0 ? "  " + g.Price : "") : "";
        if (value.Length > 0)
        {
            var v = Ui.Text(value, 19, "AccentBrush");
            v.VerticalAlignment = VerticalAlignment.Center;
            right.Children.Add(v);
        }
        Grid.SetColumn(right, 2);
        grid.Children.Add(right);

        var button = new Button { Style = Switch2Settings.RowStyle, Content = grid, Tag = g, MinHeight = 84 };
        button.Click += (_, _) => _ = Host.ActivateAsync(g);
        button.GotKeyboardFocus += (_, _) => { _lastGame = g.Key; QueueDetail(g); };
        return button;
    }

    private string PlayValue(Game g)
    {
        double minutes = Minutes(g);
        return _sort == "size" && g.SizeOnDisk > 0 ? Size(g.SizeOnDisk)
            : minutes >= 60 ? $"{minutes / 60:0.#} hrs" : minutes >= 1 ? $"{minutes:0} min" : "";
    }

    /// <summary>Compact list: a plain settings row per game, the name and the play time in blue, nothing else.</summary>
    private Button CompactRow(Game g)
    {
        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var name = new TextBlock { Text = g.Name, TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center };
        if (!g.IsInstalled && !g.OnWishlist) name.Opacity = 0.6;
        grid.Children.Add(name);
        var right = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        if (g.IsRunning) right.Children.Add(Label("Running", Color.FromRgb(0x2E, 0xB8, 0x72)));
        else if (g.HasUpdate) right.Children.Add(Label("Update", Switch2Settings.Blue));
        if (g.IsFavorite) right.Children.Add(Ui.Glyph("\uE735", 15, "AccentBrush").Also(t => { t.VerticalAlignment = VerticalAlignment.Center; t.Margin = new Thickness(0, 0, 16, 0); }));
        right.Children.Add(Ui.Text(PlayValue(g), 19, "AccentBrush").Also(t => t.VerticalAlignment = VerticalAlignment.Center));
        Grid.SetColumn(right, 1);
        grid.Children.Add(right);
        var button = new Button { Style = Switch2Settings.RowStyle, Content = grid, Tag = g, MinHeight = 58 };
        button.Click += (_, _) => _ = Host.ActivateAsync(g);
        button.GotKeyboardFocus += (_, _) => { _lastGame = g.Key; QueueDetail(g); };
        return button;
    }

    /// <summary>
    /// A game in one of the grids: its picture in a card that takes the Switch 2's rimmed highlight, the name under it
    /// (and the play time in blue, for the bigger ones).
    /// </summary>
    private Button GameTile(Game g)
    {
        string kind = _view switch { "tall" => "tall", "wide" => "wide", _ => "square" };
        // With the sections hidden the covers stay a good size and one more fits: five to a row (it was meant to be
        // seven, which made them tiny). Spotlight keeps its smaller ones, eight to a row.
        double cell = CellWidth(_view == "spotlight" ? (_folded ? 8 : 6) : 5);
        (double w, double h) = kind switch { "tall" => (cell, Math.Round(cell * 1.5)), "wide" => (WideWidth(), WideWidth() * 215 / 460), _ => (cell, cell) };
        var box = GridScreen.ImageBox(w, h, out var picture);
        if (kind == "square" && g.UsesIcon && !g.IconFills) { picture.Stretch = Stretch.Uniform; picture.Margin = new Thickness(w * 0.18); if (g.TileBackground != null) box.Background = g.TileBackground; }
        if (!g.IsInstalled && !g.OnWishlist) box.Opacity = 0.55;
        _covers.Add(new CoverSlot { Box = box, Picture = picture, Game = g, Kind = kind });

        var art = new Grid();
        art.Children.Add(box);
        if (!g.IsInstalled && StoreCountBadge.For(g) is { } stores) art.Children.Add(stores); // on several stores, shown once (9.0.11)
        string? label = g.IsRunning ? "Running" : g.HasUpdate ? "Update" : null;
        if (label != null)
        {
            var tag = Label(label, g.IsRunning ? Color.FromRgb(0x2E, 0xB8, 0x72) : Switch2Settings.Blue);
            tag.Margin = new Thickness(8);
            tag.HorizontalAlignment = HorizontalAlignment.Left;
            tag.VerticalAlignment = VerticalAlignment.Top;
            art.Children.Add(tag);
        }
        if (g.IsFavorite)
        {
            var star = new Border
            {
                Width = 30, Height = 30, CornerRadius = new CornerRadius(15), Margin = new Thickness(8),
                HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top,
                Background = new SolidColorBrush(Color.FromArgb(0xB0, 0, 0, 0)),
                Child = Ui.Glyph("\uE735", 15, "AccentBrush").Also(t => { t.HorizontalAlignment = HorizontalAlignment.Center; t.VerticalAlignment = VerticalAlignment.Center; })
            };
            art.Children.Add(star);
        }

        var stack = new StackPanel { Width = w };
        stack.Children.Add(art);
        MarqueeText? title = null;
        if (_view != "spotlight")
        {
            // A long name is cut short with "…", and scrolls to show all of it while the tile is selected.
            title = new MarqueeText(new TextBlock { Text = g.Name, FontSize = kind == "wide" ? 17 : 15 }, onlyWhenActive: true)
            {
                Margin = new Thickness(2, 8, 2, 0), Width = w - 4, HorizontalAlignment = HorizontalAlignment.Left
            };
            stack.Children.Add(title);
            // 9.3.5: no play time under the name (the card on the right shows it): just the size when sorted by size, and
            // the discount for a wishlist game on sale.
            string value = _sort == "size" && g.SizeOnDisk > 0 ? Size(g.SizeOnDisk)
                : g.OnWishlist && g.DiscountPercent > 0 ? $"-{g.DiscountPercent}%" + (g.Price.Length > 0 ? "  " + g.Price : "") : "";
            if (kind != "square" && value.Length > 0)
                stack.Children.Add(Ui.Text(value, 14, "AccentBrush").Also(t => t.Margin = new Thickness(2, 2, 2, 0)));
        }
        var button = new Button { Style = Switch2Pages.TileStyle, Content = stack, Tag = g, ToolTip = g.Name };
        button.Click += (_, _) => _ = Host.ActivateAsync(g);
        button.GotKeyboardFocus += (_, _) =>
        {
            _lastGame = g.Key;
            if (title != null) title.Active = true;
            if (_view == "spotlight") ShowSpotlight(g);
            else QueueDetail(g);
        };
        button.LostKeyboardFocus += (_, _) => { if (title != null) title.Active = false; };
        return button;
    }

    /// <summary>
    /// Square icons and tall covers fit five to a row with the sections folded (six and eight in Spotlight): the picture width is the row shared out, less
    /// each tile's padding (16) and gap (8), kept between a size that stays readable and one that isn't oversized.
    /// </summary>
    private double CellWidth(int across)
    {
        double room = RowRoom();
        _roomBuilt = room;
        return Math.Clamp(Math.Floor(room / across - 24), 110, 230);
    }

    private double _roomBuilt;
    private bool _roomGuessed;

    /// <summary>
    /// The width the covers have to share: the games' area less the card down the right when this view has one. Worked
    /// out from the whole area rather than the list's own width, which is still the wider one from before the card
    /// appears (or nothing at all, the first time the page is built) at the moment the covers are sized.
    /// </summary>
    private double RowRoom()
    {
        double card = _view != "spotlight" ? _detail.Width + _detail.Margin.Left + _detail.Margin.Right : 0;
        double area = (_rowScroll.Parent as FrameworkElement)?.ActualWidth ?? 0;
        _roomGuessed = area <= 300;
        if (_roomGuessed)
        {
            // Not laid out yet: the window's width, less the sections down the left when they're showing.
            double window = Host is System.Windows.Window w && w.ActualWidth > 600 ? w.ActualWidth : 1280;
            area = window - (_folded ? 70 : 340);
        }
        return Math.Max(360, area - card - 42);
    }

    /// <summary>Banners fit two to a row on a handheld and three on a wider screen.</summary>
    private double WideWidth()
    {
        double room = _rowScroll.ActualWidth > 300 ? _rowScroll.ActualWidth - 40 : 820;
        int across = (room >= 1150 ? 3 : 2) + (_folded ? 1 : 0);
        return Math.Floor(room / across - 22);
    }

    /// <summary>The panel follows the highlight, once it settles (moving quickly doesn't build each one on the way).</summary>
    private void QueueDetail(Game g)
    {
        if (_detail.Visibility != Visibility.Visible) return;
        _detailWanted = g;
        _detailSoon.Stop();
        _detailSoon.Start();
    }

    /// <summary>
    /// 9.3.0: the card down the right: the game's wide art (its cover until that comes), the name, six tiles (play time,
    /// last played, status, and release year, developer and publisher from its store page, or store, size and category
    /// for games not on Steam), achievements with a bar, the critic score, and its genres.
    /// </summary>
    private void ShowDetail(Game g)
    {
        if (_detailShown == g.Key) return;
        _detailShown = g.Key;
        string key = g.Key;
        var page = new StackPanel();

        // The art, 460 x 215 like Steam's header, rounded.
        var art = new Border { CornerRadius = new CornerRadius(10), ClipToBounds = true, Height = 150 };
        art.SetResourceReference(Border.BackgroundProperty, "S2Line");
        var artGrid = new Grid();
        var cover = new Image { Stretch = Stretch.Uniform, Margin = new Thickness(10) };
        cover.SetBinding(Image.SourceProperty, new Binding(nameof(Game.Cover)) { Source = g });
        var hero = new Image { Stretch = Stretch.UniformToFill, Opacity = 0 };
        artGrid.Children.Add(cover);
        artGrid.Children.Add(hero);
        art.Child = artGrid;
        art.SizeChanged += (_, e) => art.Clip = new RectangleGeometry(new Rect(e.NewSize), 10, 10);
        // Settings > hero background behind the game details card: the same artwork, softly blurred, behind this card too.
        Image? backdrop = Host.Settings.DetailsCardHero ? new Image { Stretch = Stretch.UniformToFill, Margin = new Thickness(-40), Opacity = 0,
            HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
            Effect = new System.Windows.Media.Effects.BlurEffect { Radius = 30, KernelType = System.Windows.Media.Effects.KernelType.Gaussian } } : null;
        void FadeIn()
        {
            if (hero.Source == null) return;
            if (backdrop != null && backdrop.Source == null)
            {
                ImageSource small = hero.Source;
                try
                {
                    if (small is System.Windows.Media.Imaging.BitmapSource b && b.PixelWidth > 160)
                    {
                        var shrunk = new System.Windows.Media.Imaging.TransformedBitmap(b, new ScaleTransform(160.0 / b.PixelWidth, 160.0 / b.PixelWidth));
                        shrunk.Freeze();
                        small = shrunk;
                    }
                }
                catch (Exception) { }
                backdrop.Source = small;
                backdrop.BeginAnimation(OpacityProperty, new DoubleAnimation(1, TimeSpan.FromMilliseconds(320)));
            }
            hero.BeginAnimation(OpacityProperty, new DoubleAnimation(1, TimeSpan.FromMilliseconds(220)));
            cover.BeginAnimation(OpacityProperty, new DoubleAnimation(0, TimeSpan.FromMilliseconds(220)));
        }
        page.Children.Add(art);

        page.Children.Add(new TextBlock { Text = g.Name, FontSize = 21, FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap, MaxHeight = 58, TextTrimming = TextTrimming.CharacterEllipsis, Margin = new Thickness(2, 9, 2, 7) }
            .Also(t => t.SetResourceReference(TextBlock.ForegroundProperty, "FgBrush")));

        // Six tiles, three across: a small label over the value.
        var tiles = new UniformGrid { Columns = 3 };
        TextBlock Tile(string label, string value)
        {
            var cell = new Border { CornerRadius = new CornerRadius(8), Margin = new Thickness(2), Padding = new Thickness(6, 4, 6, 5) };
            cell.SetResourceReference(Border.BackgroundProperty, "S2Line");
            var stack = new StackPanel();
            stack.Children.Add(Ui.Text(label, 12, "SubtleBrush").Also(t => { t.HorizontalAlignment = HorizontalAlignment.Center; t.TextTrimming = TextTrimming.CharacterEllipsis; }));
            var v = new TextBlock { Text = value, FontSize = 13.5, HorizontalAlignment = HorizontalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis, Margin = new Thickness(0, 3, 0, 0) };
            v.SetResourceReference(TextBlock.ForegroundProperty, "FgBrush");
            stack.Children.Add(v);
            cell.Child = stack;
            tiles.Children.Add(cell);
            return v;
        }
        double minutes = Minutes(g);
        Tile("Time played", minutes >= 60 ? $"{minutes / 60:0.#} h" : minutes >= 1 ? $"{minutes:0} min" : "Not played");
        Tile("Last played", Played(g.RecentAt) ? Ui.Ago(g.RecentAt) : "Never");
        Tile("Status", g.IsRunning ? "Running now" : g.Actual.IsSuspended ? "Suspended" : g.HasUpdate ? "Update ready" : g.IsInstalled ? "Installed" : g.OnWishlist ? (g.Price.Length > 0 ? g.Price : "Wishlist") : "Not installed");
        TextBlock? year = null, dev = null, pub = null;
        if (g.IsSteam)
        {
            year = Tile("Release year", "…");
            dev = Tile("Developer", "…");
            pub = Tile("Publisher", "…");
        }
        else
        {
            Tile("Store", g.SourceName.Length > 0 ? g.SourceName : "—");
            Tile("Size", g.SizeOnDisk > 0 ? Size(g.SizeOnDisk) : "—");
            Tile("Category", Host.CategoryOf(g) is { Length: > 0 } c ? c : "—");
        }
        page.Children.Add(tiles);

        // Achievements: the count and share, over a bar. 9.3.5: always shown for a Steam game with achievements; when
        // SquareDeck hasn't seen its progress yet it's fetched (and kept), and the box goes away if there's none to show.
        Border? achBox = null;
        TextBlock? achCount = null, achShare = null;
        Border? achFill = null;
        double achRatio = 0;
        void SetAch(int unlocked, int total)
        {
            if (achCount == null || achShare == null || achFill == null || total <= 0) return;
            achRatio = (double)unlocked / total;
            achCount.Text = $"Achievements: {unlocked} / {total}";
            achShare.Text = $"({achRatio:0%})";
            if (achFill.Parent is FrameworkElement track && track.ActualWidth > 0) achFill.Width = Math.Max(5, track.ActualWidth * achRatio);
        }
        if (g.IsSteam)
        {
            achBox = new Border { CornerRadius = new CornerRadius(8), Margin = new Thickness(2, 6, 2, 0), Padding = new Thickness(10, 6, 10, 8) };
            achBox.SetResourceReference(Border.BackgroundProperty, "S2Line");
            var stack = new StackPanel();
            var line = new DockPanel();
            achShare = Ui.Text("", 13, "SubtleBrush").Also(t => DockPanel.SetDock(t, Dock.Right));
            line.Children.Add(achShare);
            achCount = Ui.Text("Achievements: …", 13, "FgBrush");
            line.Children.Add(achCount);
            stack.Children.Add(line);
            var track = new Grid { Height = 5, Margin = new Thickness(0, 7, 0, 0) };
            track.Children.Add(new Border { CornerRadius = new CornerRadius(3), Opacity = 0.35 }.Also(b => b.SetResourceReference(Border.BackgroundProperty, "SubtleBrush")));
            achFill = new Border { CornerRadius = new CornerRadius(3), HorizontalAlignment = HorizontalAlignment.Left, Width = 0 };
            achFill.SetResourceReference(Border.BackgroundProperty, "AccentBrush");
            var fillRef = achFill;
            track.SizeChanged += (_, e) => fillRef.Width = achRatio > 0 || achShare.Text.Length > 0 ? Math.Max(5, e.NewSize.Width * achRatio) : 0;
            track.Children.Add(achFill);
            stack.Children.Add(track);
            achBox.Child = stack;
            page.Children.Add(achBox);
            if (Host.Achievements.ProgressOf(g.AppId) is { Total: > 0 } a) SetAch(a.Unlocked, a.Total);
        }

        // HowLongToBeat: main story, main + extra and completionist side by side, each in its own color. It says so while
        // it's looking and when there's nothing, so the card never just leaves it out.
        var hltbBox = new Border { CornerRadius = new CornerRadius(8), Margin = new Thickness(2, 6, 2, 0), Padding = new Thickness(10, 6, 10, 8), Visibility = Visibility.Collapsed };
        hltbBox.SetResourceReference(Border.BackgroundProperty, "S2Line");
        var hltb = new StackPanel();
        hltbBox.Child = hltb;
        page.Children.Add(hltbBox);
        // The critic score on the right; the genres under it.
        var info = new Grid { Margin = new Thickness(2, 10, 2, 0) };
        info.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        info.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        
        var scores = new StackPanel { HorizontalAlignment = HorizontalAlignment.Right };
        Grid.SetColumn(scores, 1);
        info.Children.Add(scores);
        page.Children.Add(info);
        void FillHltb(HltbTimes? t, string? note = null)
        {
            hltb.Children.Clear();
            hltbBox.Visibility = Visibility.Visible;
            hltb.Children.Add(Ui.Text("How long to beat", 13, "FgBrush"));
            if (t == null || !t.Any)
            {
                hltb.Children.Add(Ui.Text(note ?? "No times for this game yet", 12.5, "SubtleBrush").Also(x => x.Margin = new Thickness(0, 3, 0, 0)));
                return;
            }
            var times = new List<(double Hours, string Label, Color Color)>
            {
                (t.Main, "Main story", Color.FromRgb(0x5A, 0xA9, 0xF0)), (t.Extra, "Main + extra", Color.FromRgb(0x5C, 0xC8, 0x6E)), (t.Complete, "Completionist", Color.FromRgb(0xE8, 0x6A, 0x5C))
            }.Where(x => x.Hours > 0).ToList();
            if (times.Count == 0) times.Add((t.AllStyles, "All styles", Color.FromRgb(0x5A, 0xA9, 0xF0))); // games without a story
            var row = new UniformGrid { Rows = 1, Columns = times.Count, Margin = new Thickness(-2, 5, -2, 0) };
            foreach (var (hours, label, color) in times)
            {
                var cell = new Border { CornerRadius = new CornerRadius(6), Margin = new Thickness(2, 0, 2, 0), Padding = new Thickness(4, 4, 4, 5), Background = new SolidColorBrush(Color.FromArgb(0x30, color.R, color.G, color.B)) };
                var words = new StackPanel();
                words.Children.Add(new TextBlock { Text = HowLongToBeat.Format(hours), FontSize = 14, FontWeight = FontWeights.SemiBold, Foreground = new SolidColorBrush(color), HorizontalAlignment = HorizontalAlignment.Center });
                words.Children.Add(Ui.Text(label, 11.5, "SubtleBrush").Also(x => { x.HorizontalAlignment = HorizontalAlignment.Center; x.Margin = new Thickness(0, 1, 0, 0); }));
                cell.Child = words;
                row.Children.Add(cell);
            }
            hltb.Children.Add(row);
        }
        bool hltbOn = Host.Settings.ShowHowLongToBeat && g.IsGame; // the same setting as the game's page
        var (keptTimes, knownTimes, _) = HowLongToBeat.Cached(g);
        bool askHltb = hltbOn && HowLongToBeat.IsStale(g);
        if (hltbOn) FillHltb(keptTimes, askHltb ? "Looking it up\u2026" : null);
        var score = Ui.Text("", 13, "SubtleBrush").Also(t => { t.HorizontalAlignment = HorizontalAlignment.Right; t.Visibility = Visibility.Collapsed; });
        scores.Children.Add(score);
        var genres = new WrapPanel { HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 6, 0, 0) };
        page.Children.Add(genres);

        // Fetched in the background: achievements not seen yet, and HowLongToBeat when it's old or never looked up.
        var bg = _artCts?.Token ?? CancellationToken.None;
        if (g.IsSteam && Host.Achievements.ProgressOf(g.AppId) == null && achBox != null)
        {
            var boxRef = achBox;
            _ = Task.Run(async () => await SteamStoreClient.GetAchievementsAsync(g.AppId, bg)).ContinueWith(t =>
            {
                if (_detailShown != key) return;
                var all = t.Status == TaskStatus.RanToCompletion ? t.Result : null;
                if (all == null || all.Count == 0) { boxRef.Visibility = Visibility.Collapsed; return; }
                if (Host.Achievements.NoteProgress(g.AppId, all)) Host.Achievements.Save();
                SetAch(all.Count(x => x.Unlocked == true), all.Count);
            }, TaskScheduler.FromCurrentSynchronizationContext());
        }
        if (askHltb)
            _ = Task.Run(async () => await HowLongToBeat.GetAsync(g, bg)).ContinueWith(t =>
            {
                _ = t.Exception; // the site couldn't be reached: what was kept stays, and it isn't an error to log
                if (_detailShown != key || t.IsCanceled) return;
                bool answered = t.Status == TaskStatus.RanToCompletion && !HowLongToBeat.Away;
                FillHltb(answered ? t.Result : keptTimes, answered ? null : "HowLongToBeat isn't answering right now");
            }, TaskScheduler.FromCurrentSynchronizationContext());

        // 9.3.0: the card always shows whole: on a short window it shrinks to fit instead of cutting off the bottom.
        page.Width = 370;
        var fitted = new Viewbox { Stretch = Stretch.Uniform, StretchDirection = StretchDirection.DownOnly, VerticalAlignment = VerticalAlignment.Top, Child = page };
        if (backdrop == null)
        {
            _detail.Padding = new Thickness(14);
            _detail.Child = fitted;
        }
        else
        {
            // The picture fills the card to its rounded edge, with the card color over it so the text stays readable.
            var layers = new Grid();
            layers.SizeChanged += (_, e) => layers.Clip = new RectangleGeometry(new Rect(0, 0, e.NewSize.Width, e.NewSize.Height), 13, 13);
            layers.Children.Add(backdrop);
            var c = Switch2Settings.Card;
            var wash = new LinearGradientBrush { StartPoint = new Point(0.5, 0), EndPoint = new Point(0.5, 1) };
            wash.GradientStops.Add(new GradientStop(Color.FromArgb(0x78, c.R, c.G, c.B), 0));
            wash.GradientStops.Add(new GradientStop(Color.FromArgb(0xB4, c.R, c.G, c.B), 0.5));
            wash.GradientStops.Add(new GradientStop(Color.FromArgb(0xD2, c.R, c.G, c.B), 1));
            layers.Children.Add(new Border { Background = wash, IsHitTestVisible = false });
            layers.Children.Add(new Border { Padding = new Thickness(14), Child = fitted });
            _detail.Padding = new Thickness(0);
            _detail.Child = layers;
        }
        page.Opacity = 0;
        page.BeginAnimation(OpacityProperty, new DoubleAnimation(1, TimeSpan.FromMilliseconds(160)));

        // The wide art (fetched once, then kept).
        if (BannerArt.TryGetValue(g.Actual.Key, out var known)) { hero.Source = known; FadeIn(); }
        else _ = FetchArtAsync(new CoverSlot { Box = _detail, Picture = hero, Game = g, Kind = "wide", Bound = true, Done = FadeIn });

        // Steam games: the store page's facts (kept on disk, so usually straight away).
        if (g.IsSteam && year != null && dev != null && pub != null)
        {
            var ct = _artCts?.Token ?? CancellationToken.None;
            _ = Task.Run(async () => await SteamStoreClient.GetDetailsAsync(g.AppId, ct)).ContinueWith(t =>
            {
                if (_detailShown != key) return;
                var d = t.Status == TaskStatus.RanToCompletion ? t.Result : null;
                string Or(string v) => string.IsNullOrWhiteSpace(v) ? "—" : v.Split(',')[0].Trim();
                var y = d == null ? null : System.Text.RegularExpressions.Regex.Match(d.ReleaseDate, @"\b(19|20)\d\d\b").Value;
                year.Text = string.IsNullOrEmpty(y) ? "—" : y;
                dev.Text = Or(d?.Developers ?? "");
                pub.Text = Or(d?.Publishers ?? "");
                if (d == null) return;
                year.ToolTip = d.ReleaseDate; dev.ToolTip = d.Developers; pub.ToolTip = d.Publishers;
                if (d.Metacritic is int m and > 0)
                {
                    score.Inlines.Clear();
                    score.Inlines.Add(new System.Windows.Documents.Run("Critic score  "));
                    score.Inlines.Add(new System.Windows.Documents.Run(m.ToString()) { Foreground = new SolidColorBrush(m >= 75 ? Color.FromRgb(0x5C, 0xC8, 0x6E) : m >= 50 ? Color.FromRgb(0xE8, 0xB8, 0x4A) : Color.FromRgb(0xE8, 0x6A, 0x5C)), FontWeight = FontWeights.SemiBold });
                    score.Visibility = Visibility.Visible;
                }
                foreach (var genre in d.Genres.Split(',').Select(x => x.Trim()).Where(x => x.Length > 0).Take(4))
                {
                    var chip = new Border { CornerRadius = new CornerRadius(6), Padding = new Thickness(7, 2, 7, 3), Margin = new Thickness(4, 4, 0, 0) };
                    chip.SetResourceReference(Border.BackgroundProperty, "S2Line");
                    chip.Child = Ui.Text(genre, 12, "FgBrush");
                    genres.Children.Add(chip);
                }
            }, TaskScheduler.FromCurrentSynchronizationContext());
        }
    }

    /// <summary>
    /// Spotlight: the highlighted game large across the top, its hero picture faded into the page with the name, its
    /// facts and the play time in blue, as the Switch 2 shows the software you've picked.
    /// </summary>
    private void ShowSpotlight(Game g)
    {
        var grid = new Grid();
        grid.SetResourceReference(Panel.BackgroundProperty, "S2Card");
        var hero = new Image { Stretch = Stretch.UniformToFill, HorizontalAlignment = HorizontalAlignment.Right, Opacity = 0.9 };
        hero.OpacityMask = new LinearGradientBrush(Colors.Transparent, Colors.Black, 0) { StartPoint = new Point(0.15, 0), EndPoint = new Point(0.7, 0) };
        grid.Children.Add(hero);
        var row = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(24), VerticalAlignment = VerticalAlignment.Center };
        var box = GridScreen.ImageBox(170, 170, out var cover);
        cover.Source = g.Cover;
        if (g.UsesIcon && !g.IconFills) { cover.Stretch = Stretch.Uniform; cover.Margin = new Thickness(28); if (g.TileBackground != null) box.Background = g.TileBackground; }
        row.Children.Add(box);
        var words = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(26, 0, 0, 0), MaxWidth = 520 };
        words.Children.Add(new TextBlock { Text = g.Name, FontSize = 30, TextWrapping = TextWrapping.Wrap, MaxHeight = 82, TextTrimming = TextTrimming.CharacterEllipsis }
            .Also(t => t.SetResourceReference(TextBlock.ForegroundProperty, "FgBrush")));
        var facts = new List<string> { g.IsInstalled ? g.SourceName : g.OnWishlist ? "Wishlist" : "Not installed" };
        if (Host.CategoryOf(g) is string category) facts.Add(category);
        if (g.SizeOnDisk > 0) facts.Add(Size(g.SizeOnDisk));
        words.Children.Add(Ui.Text(string.Join("  ·  ", facts), 16, "SubtleBrush").Also(t => t.Margin = new Thickness(0, 6, 0, 0)));
        double minutes = Minutes(g);
        var line = new List<string>();
        if (minutes >= 1) line.Add(minutes >= 60 ? $"{minutes / 60:0.#} hours played" : $"{minutes:0} minutes played");
        if (Played(g.RecentAt)) line.Add("Last played " + Ui.Ago(g.RecentAt));
        if (line.Count > 0) words.Children.Add(Ui.Text(string.Join("  ·  ", line), 17, "AccentBrush").Also(t => t.Margin = new Thickness(0, 10, 0, 0)));
        row.Children.Add(words);
        grid.Children.Add(row);
        _spotlight.Child = grid;

        // The wide banner behind, when there is one (fetched once, then kept).
        if (BannerArt.TryGetValue(g.Actual.Key, out var known)) { hero.Source = known ?? g.Cover; return; }
        hero.Source = g.Cover;
        var slot = new CoverSlot { Box = _spotlight, Picture = hero, Game = g, Kind = "wide", Bound = true };
        _ = FetchArtAsync(slot);
    }

    /// <summary>A small rounded label, as the Switch 2 marks software with an update.</summary>
    private static Border Label(string text, Color color) => new()
    {
        CornerRadius = new CornerRadius(12), Padding = new Thickness(12, 3, 12, 4), Margin = new Thickness(0, 0, 16, 0),
        VerticalAlignment = VerticalAlignment.Center, Background = new SolidColorBrush(color),
        Child = new TextBlock { Text = text, FontSize = 14, FontWeight = FontWeights.SemiBold, Foreground = Brushes.White }
    };

    // ---------------------------------------------------------------- covers, only near the screen

    private void RealizeSoon()
    {
        _realizeSoon.Stop();
        _realizeSoon.Start();
    }

    private void Realize()
    {
        _realizeSoon.Stop();
        double vh = _rowScroll.ViewportHeight;
        if (vh <= 0) return;
        var near = new Rect(-2000, -vh, 6000, vh * 3);
        var far = new Rect(-2000, -vh * 4, 6000, vh * 9);
        foreach (var c in _covers)
        {
            Rect r;
            try
            {
                if (!c.Box.IsVisible) continue;
                r = c.Box.TransformToAncestor(_rowScroll).TransformBounds(new Rect(c.Box.RenderSize));
            }
            catch (InvalidOperationException) { continue; }
            if (r.IntersectsWith(near))
            {
                if (c.Bound) continue;
                c.Bound = true;
                var known = c.Kind == "tall" ? c.Game.Actual.PortraitCover
                    : c.Kind == "wide" && BannerArt.TryGetValue(c.Game.Actual.Key, out var b) ? b : null;
                RenderOptions.SetBitmapScalingMode(c.Picture, CoverScaling);
                if (known != null) { ShowArt(c, known); continue; }
                // The square cover until the tall or wide art arrives (or for good, if there's none).
                c.Picture.SetBinding(Image.SourceProperty, new Binding(nameof(Game.ShownCover)) { Source = c.Game, Mode = BindingMode.OneWay });
                bool tried = c.Kind == "tall" ? c.Game.Actual.PortraitTried : c.Kind == "wide" && BannerArt.ContainsKey(c.Game.Actual.Key);
                if (c.Kind != "square" && !tried) _ = FetchArtAsync(c);
            }
            else if (c.Bound && !r.IntersectsWith(far))
            {
                BindingOperations.ClearBinding(c.Picture, Image.SourceProperty);
                c.Picture.Source = null;
                c.Bound = false;
            }
        }
    }

    /// <summary>How covers are scaled: sharp squares for the pixel art effects.</summary>
    private static BitmapScalingMode CoverScaling => Application.Current.Resources["CoverScaling"] is BitmapScalingMode mode ? mode : BitmapScalingMode.HighQuality;

    /// <summary>Puts art in a slot; a tall cover through the game, so the "Cover art effect" shows here as on Home.</summary>
    private static void ShowArt(CoverSlot slot, ImageSource art)
    {
        BindingOperations.ClearBinding(slot.Picture, Image.SourceProperty);
        if (slot.Kind == "tall" && Game.CoverEffect != null)
            slot.Picture.SetBinding(Image.SourceProperty, new Binding(nameof(Game.ShownPortrait)) { Source = slot.Game.Actual, Mode = BindingMode.OneWay });
        else slot.Picture.Source = art;
    }

    /// <summary>Tall or wide art from SteamGridDB (or Steam's own banner), a few at a time, kept for the session.</summary>
    private async Task FetchArtAsync(CoverSlot slot)
    {
        var cts = _artCts;
        if (cts == null) return;
        var actual = slot.Game.Actual;
        bool tall = slot.Kind == "tall";
        ImageSource? art = null;
        await _artGate.WaitAsync();
        try
        {
            if (cts.IsCancellationRequested) return;
            if (tall ? actual.PortraitCover is { } p : BannerArt.TryGetValue(actual.Key, out var had) && had is { } h)
                art = tall ? actual.PortraitCover : BannerArt[actual.Key];
            else
            {
                using var client = new SteamGridDbClient(Host.Settings.SteamGridDbApiKey);
                art = await Task.Run(async () =>
                {
                    var path = tall ? await client.GetPortraitAsync(actual, cts.Token) : await client.GetHeaderAsync(actual, cts.Token);
                    return path == null ? null : (ImageSource?)ImageLoader.FromFile(path, tall ? 360 : 640);
                }, cts.Token);
                if (tall) { actual.PortraitTried = true; if (art != null) actual.PortraitCover = art; }
                else BannerArt[actual.Key] = art;
            }
        }
        catch (Exception) { }
        finally { _artGate.Release(); }
        if (art == null && !cts.IsCancellationRequested && slot.Bound) slot.Done?.Invoke(); // nothing found: the old art still goes
        if (art == null || cts.IsCancellationRequested || !slot.Bound) return;
        ShowArt(slot, art);
        slot.Done?.Invoke();
    }

    // ---------------------------------------------------------------- moving around

    private IEnumerable<Button> NavButtons => _nav.Children.OfType<Button>();

    /// <summary>Everything to choose on the right: the setting rows, the game rows and the tiles in the grids.</summary>
    private IEnumerable<Button> RowButtons => _rows.Children.OfType<FrameworkElement>()
        .SelectMany(e => e is Panel p and not Grid ? p.Children.OfType<Button>() : e is Button b ? new[] { b } : Enumerable.Empty<Button>());

    /// <summary>A small round button for folding the sections away or bringing them back (mouse and touch).</summary>
    private static FrameworkElement FoldButton(string glyph, string tip, Action click)
    {
        var icon = Ui.Glyph(glyph, 16, "AccentBrush");
        icon.HorizontalAlignment = HorizontalAlignment.Center;
        icon.VerticalAlignment = VerticalAlignment.Center;
        return Clickable(new Border { Width = 40, Height = 40, CornerRadius = new CornerRadius(20), Child = icon, ToolTip = tip }, click);
    }

    /// <summary>
    /// With the sections folded: a round button at the top of the strip, the same as the one that folds them but
    /// pointing the other way, so it's plain they're still there. A click or a tap brings them back.
    /// </summary>
    private static FrameworkElement UnfoldTab(Action click)
    {
        var icon = Ui.Glyph("\uE76C", 16, "AccentBrush");
        icon.HorizontalAlignment = HorizontalAlignment.Center;
        icon.VerticalAlignment = VerticalAlignment.Center;
        var box = new Border
        {
            Width = 40, Height = 40, CornerRadius = new CornerRadius(20), Child = icon, ToolTip = "Show the sections",
            HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Top
        };
        return Clickable(box, click);
    }

    /// <summary>A border that lights up under the pointer and does <paramref name="click"/> when clicked or tapped.</summary>
    private static FrameworkElement Clickable(Border box, Action click)
    {
        box.SetResourceReference(Border.BackgroundProperty, "CircleBrush");
        box.Cursor = System.Windows.Input.Cursors.Hand;
        box.Opacity = 0.85;
        box.MouseEnter += (_, _) => box.Opacity = 1;
        box.MouseLeave += (_, _) => { if (!box.IsKeyboardFocused) box.Opacity = 0.85; };
        // The controller reaches it too (9.1.12): it takes the highlight, a ring in the highlight color, and A presses it.
        box.Focusable = true;
        box.FocusVisualStyle = null;
        box.DataContext = click;
        box.BorderThickness = new Thickness(2.5);
        box.BorderBrush = Brushes.Transparent;
        box.GotKeyboardFocus += (_, _) => { box.SetResourceReference(Border.BorderBrushProperty, "AccentBrush"); box.Opacity = 1; };
        box.LostKeyboardFocus += (_, _) => { box.BorderBrush = Brushes.Transparent; box.Opacity = 0.85; };
        box.MouseLeftButtonUp += (_, e) => { e.Handled = true; click(); };
        box.TouchUp += (_, e) => { e.Handled = true; click(); };
        return box;
    }

    /// <summary>Folds the sections away (more games to a row) or brings them back, and remembers it.</summary>
    private void SetFolded(bool folded, bool focusNav)
    {
        if (_folded == folded) { if (!folded && focusNav) SelectedNav?.Focus(); return; }
        _folded = folded;
        Labs.Put("newlibrary.folded", folded ? "1" : "0");
        UiSound.Page();
        bool inRows = _rows.IsKeyboardFocusWithin;
        ApplyFold();
        // The grids lay out again for the new width: more covers to a row when folded.
        Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Loaded, new Action(() =>
        {
            ShowSection(_section, focusRows: folded || (inRows && !focusNav));
            if (!folded && focusNav) FocusLater(SelectedNav);
        }));
    }

    private void ApplyFold()
    {
        _left.Visibility = _folded ? Visibility.Collapsed : Visibility.Visible;
        _unfold.Visibility = _folded ? Visibility.Visible : Visibility.Collapsed;
        _divider.Margin = _folded ? new Thickness(4, 18, 18, 18) : new Thickness(8, 18, 18, 18);
    }

    private Button? SelectedNav => NavButtons.FirstOrDefault(b => Equals(b.Tag, "selected")) ?? NavButtons.FirstOrDefault();

    private void FocusRows()
    {
        var target = RowButtons.FirstOrDefault(b => b.Tag is Game g && g.Key == _lastGame)
                     ?? RowButtons.FirstOrDefault(b => b.Tag is Game) ?? RowButtons.FirstOrDefault();
        FocusLater(target ?? SelectedNav);
    }

    public override void FocusDefault() => (RowButtons.FirstOrDefault(b => b.Tag is Game) ?? RowButtons.FirstOrDefault() ?? SelectedNav)?.Focus();

    private void CycleSort()
    {
        int at = Array.FindIndex(Sorts, s => s.Id == _sort);
        _sort = Sorts[(at + 1) % Sorts.Length].Id;
        Labs.Put("newlibrary.sort", _sort);
        ShowSection(_section, focusRows: false);
        FocusLater(RowButtons.FirstOrDefault(b => Equals(b.DataContext, "setting:Sort by")));
    }

    /// <summary>Show as: the ways to lay out the games, the one in use marked.</summary>
    private async Task ChooseViewAsync()
    {
        var options = Views.Select(v => (v.Id == _view ? "\u2713  " : "") + v.Name).Append("Cancel").ToArray();
        int choice = await Host.AskAsync("Show games as", string.Join("\n", Views.Select(v => v.Name + ": " + v.About)), options);
        if (choice < 0 || choice >= Views.Length) return;
        SetView(Views[choice].Id, "setting:Show as");
    }

    private void SetView(string id, string? focus)
    {
        if (id == _view) return;
        _view = id;
        Labs.Put("newlibrary.view", id);
        ShowSection(_section, focusRows: focus == null);
        if (focus != null) FocusLater(RowButtons.FirstOrDefault(b => Equals(b.DataContext, focus)));
    }

    private Rect At(FrameworkElement e)
    {
        try { return e.IsVisible && e.ActualWidth > 0 ? e.TransformToAncestor(_rows).TransformBounds(new Rect(e.RenderSize)) : Rect.Empty; }
        catch (InvalidOperationException) { return Rect.Empty; }
    }

    /// <summary>
    /// The next thing on the right, worked out from where things are (rows or grids, scrolled out of sight or not):
    /// up / down to the nearest row above or below and the closest across in it, left / right along the row.
    /// </summary>
    private Button? Next(Button current, NavAction action)
    {
        var here = At(current);
        if (here.IsEmpty) return null;
        var places = RowButtons.Where(b => b != current).Select(b => (Item: b, At: At(b))).Where(x => !x.At.IsEmpty).ToList();
        double cx = here.Left + here.Width / 2, cy = here.Top + here.Height / 2;
        bool wideRow = current.Tag is not Game || current.Style == Switch2Settings.RowStyle;
        if (action is NavAction.Up or NavAction.Down)
        {
            bool down = action == NavAction.Down;
            var beyond = places.Where(x => down ? x.At.Top + x.At.Height / 2 > here.Bottom - 2 : x.At.Top + x.At.Height / 2 < here.Top + 2).ToList();
            if (beyond.Count == 0) return null;
            double edge = down ? beyond.Min(x => x.At.Top) : beyond.Max(x => x.At.Bottom);
            var row = beyond.Where(x => down ? x.At.Top < edge + Math.Max(12, x.At.Height / 2) : x.At.Bottom > edge - Math.Max(12, x.At.Height / 2)).ToList();
            // From a full-width row into a grid: the first tile of the row, as reading starts.
            if (wideRow) return row.OrderBy(x => x.At.Left).First().Item;
            return row.OrderBy(x => Math.Max(0, Math.Max(x.At.Left - cx, cx - x.At.Right))).ThenBy(x => Math.Abs(x.At.Left + x.At.Width / 2 - cx)).First().Item;
        }
        bool right = action == NavAction.Right;
        return places.Where(x => Math.Abs(x.At.Top + x.At.Height / 2 - cy) < here.Height / 2 && (right ? x.At.Left >= here.Right - 2 : x.At.Right <= here.Left + 2))
            .OrderBy(x => right ? x.At.Left - here.Right : here.Left - x.At.Right).Select(x => x.Item).FirstOrDefault();
    }

    private void Go(Button target)
    {
        target.Focus();
        if (ReferenceEquals(target, RowButtons.FirstOrDefault())) _rowScroll.ScrollToTop(); // the section title stays in view
        else target.BringIntoView(new Rect(-10, -60, target.ActualWidth + 20, target.ActualHeight + 90));
    }

    public override bool OnAction(NavAction action)
    {
        var focused = System.Windows.Input.Keyboard.FocusedElement as Button;
        bool inRows = focused != null && _rows.IsAncestorOf(focused);
        bool inNav = focused != null && _nav.Children.Contains(focused);

        // The storage gauge under the sections: A opens the Storage advisor.
        if (System.Windows.Input.Keyboard.FocusedElement == _storage)
        {
            switch (action)
            {
                case NavAction.Accept: OpenStorage(); return true;
                case NavAction.Up: NavButtons.LastOrDefault()?.Focus(); return true;
                case NavAction.Right: FocusRows(); return true;
                case NavAction.Down or NavAction.Left: return true;
            }
            return false;
        }

        // The round fold / unfold buttons, when the controller has them.
        if (System.Windows.Input.Keyboard.FocusedElement is Border { DataContext: Action press } round)
        {
            bool unfold = _unfold.IsAncestorOf(round);
            switch (action)
            {
                case NavAction.Accept:
                    UiSound.Select();
                    press();
                    return true;
                case NavAction.Down when !unfold: // the fold button: down to the sections
                    NavButtons.FirstOrDefault()?.Focus();
                    return true;
                case NavAction.Right:
                    FocusRows();
                    return true;
                case NavAction.Back:
                    return false; // 9.2.7: B / Esc leaves the page; it doesn't bring folded sections back
                case NavAction.Up or NavAction.Down or NavAction.Left:
                    return true;
            }
            return false;
        }

        // The line of buttons above the panel: left / right along it, down into the games.
        if (focused != null && _extras.Children.Contains(focused))
        {
            var line = ExtraButtons.ToList();
            int at = line.IndexOf(focused);
            switch (action)
            {
                case NavAction.Left:
                    if (at > 0) line[at - 1].Focus();
                    else if (_folded) _unfold.Child?.Focus();
                    else SelectedNav?.Focus();
                    return true;
                case NavAction.Right:
                    if (at < line.Count - 1) line[at + 1].Focus();
                    return true;
                case NavAction.Down:
                    FocusRows();
                    return true;
                case NavAction.Up:
                    return true;
            }
            return false;
        }

        switch (action)
        {
            case NavAction.Right when inNav:
                _showSoon.Stop();
                if (_pendingNav?.DataContext is string id && id != _section) ShowSection(id, focusRows: true);
                else FocusRows();
                return true;
            case NavAction.Back when inRows:
                // 9.2.7: with the sections folded away, B / Esc leaves the page instead of bringing them back (the
                // arrow, or moving left past the first cover still shows them).
                if (_folded) return false;
                SelectedNav?.Focus();
                return true;
            // 9.3.0: LB / RB no longer fold the sections: they switch between pages, as everywhere else. The arrow at
            // the top of the blade (or moving left past the first cover) still folds and unfolds them.
            case NavAction.Up or NavAction.Down or NavAction.Left or NavAction.Right when inRows:
            {
                var next = Next(focused!, action);
                if (next != null) Go(next);
                else if (action == NavAction.Up && ExtraButtons.FirstOrDefault() is { } extra)
                {
                    _rowScroll.ScrollToTop();
                    extra.Focus(); // past the top: the buttons above the panel
                }
                else if (action == NavAction.Left)
                {
                    if (_folded) _unfold.Child?.Focus(); // past the left edge with them folded: the button that brings them back
                    else SelectedNav?.Focus(); // past the left edge: back to the sections
                }
                return true; // at the other edges, nothing happens
            }
            case NavAction.Up or NavAction.Down when inNav:
            {
                var column = NavButtons.ToList();
                int at = column.IndexOf(focused!) + (action == NavAction.Down ? 1 : -1);
                if (at >= 0 && at < column.Count) { column[at].Focus(); column[at].BringIntoView(); }
                else if (at >= column.Count && _storage.Visibility == Visibility.Visible) _storage.Focus(); // past the last section: the storage gauge
                else if (at < 0) { _foldButton.Focus(); _navScroll.ScrollToTop(); } // above the first section: the fold button
                return true;
            }
            case NavAction.Left when inNav:
                return true;
            case NavAction.LT or NavAction.RT:
            {
                // The triggers change section (All software, Favorites, each store...).
                var ids = _sections.Select(s => s.Id).ToList();
                int at = Math.Max(0, ids.IndexOf(_section));
                string next = ids[(at + (action == NavAction.RT ? 1 : -1) + ids.Count) % ids.Count];
                UiSound.Page();
                ShowSection(next, focusRows: !inNav);
                if (inNav) FocusLater(NavButtons.FirstOrDefault(b => Equals(b.DataContext, next)));
                return true;
            }
            case NavAction.View:
            {
                // The next way of showing the games, staying on the same game.
                int at = Array.FindIndex(Views, v => v.Id == _view);
                UiSound.Page();
                SetView(Views[(at + 1) % Views.Length].Id, null);
                return true;
            }
            case NavAction.X when focused?.Tag is Game game:
                Host.Push(new DetailsScreen(game));
                return true;
            case NavAction.Y when focused?.Tag is Game game:
                _ = Host.OpenOptionsAsync(game);
                return true;
        }
        return false;
    }
}

internal static class Switch2LibraryExtensions
{
    /// <summary>Sets something up inline and hands it back.</summary>
    public static T Also<T>(this T item, Action<T> setUp) { setUp(item); return item; }
}
