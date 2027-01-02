using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using SquareDeck.Services;

namespace SquareDeck.Screens;

/// <summary>
/// Spotify, inside the launcher, laid out the way Spotify is: Home, Search and Your Library down the left, the page
/// you're on in the middle (Home with its shelves, a playlist, an album, an artist, a podcast, Liked Songs, the
/// queue, search results), and the bar along the bottom with what's playing and every control. It keeps its own dark
/// look whatever SquareDeck's theme is. Music plays on a Spotify device (SquareDeck itself, this PC's Spotify app, a
/// phone, a speaker); controlling it from here needs Spotify Premium, otherwise songs open in the Spotify app.
/// </summary>
public sealed class SpotifyView : Grid
{
    // ---------------------------------------------------------------- the look

    private static readonly Brush Base = Frozen("#121212"), Black = Frozen("#000000"), Raised = Frozen("#181818"), Lifted = Frozen("#282828"),
        White = Frozen("#FFFFFF"), Grey = Frozen("#B3B3B3"), Dim = Frozen("#4D4D4D"), Green = Frozen("#1DB954");

    private static Brush Frozen(string hex)
    {
        var b = new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));
        b.Freeze();
        return b;
    }

    private static readonly Dictionary<double, ControlTemplate> Templates = new();

    /// <summary>A button with nothing of the theme in it: a faint lift under the pointer, a white ring under the controller.</summary>
    private static ControlTemplate TemplateFor(double radius)
    {
        if (Templates.TryGetValue(radius, out var made)) return made;
        string r = radius.ToString(System.Globalization.CultureInfo.InvariantCulture);
        string xaml =
            "<ControlTemplate xmlns=\"http://schemas.microsoft.com/winfx/2006/xaml/presentation\" xmlns:x=\"http://schemas.microsoft.com/winfx/2006/xaml\" TargetType=\"Button\">" +
            "<Grid>" +
            $"<Border CornerRadius=\"{r}\" Background=\"{{TemplateBinding Background}}\"/>" +
            $"<Border x:Name=\"Lift\" CornerRadius=\"{r}\" Background=\"White\" Opacity=\"0\"/>" +
            "<ContentPresenter Margin=\"{TemplateBinding Padding}\" HorizontalAlignment=\"{TemplateBinding HorizontalContentAlignment}\" VerticalAlignment=\"{TemplateBinding VerticalContentAlignment}\"/>" +
            $"<Border x:Name=\"Ring\" CornerRadius=\"{r}\" BorderThickness=\"3\" BorderBrush=\"Transparent\"/>" +
            "</Grid>" +
            "<ControlTemplate.Triggers>" +
            "<Trigger Property=\"IsMouseOver\" Value=\"True\"><Setter TargetName=\"Lift\" Property=\"Opacity\" Value=\"0.07\"/></Trigger>" +
            "<Trigger Property=\"IsKeyboardFocused\" Value=\"True\"><Setter TargetName=\"Lift\" Property=\"Opacity\" Value=\"0.13\"/><Setter TargetName=\"Ring\" Property=\"BorderBrush\" Value=\"White\"/></Trigger>" +
            "</ControlTemplate.Triggers>" +
            "</ControlTemplate>";
        return Templates[radius] = (ControlTemplate)XamlReader.Parse(xaml);
    }

    private static Button Btn(UIElement content, Action click, double radius = 8, Thickness? padding = null, Brush? background = null)
    {
        var b = new Button
        {
            Template = TemplateFor(radius), Content = content, Background = background ?? Brushes.Transparent, Padding = padding ?? new Thickness(8),
            FocusVisualStyle = null, Cursor = Cursors.Hand, HorizontalContentAlignment = HorizontalAlignment.Stretch, VerticalContentAlignment = VerticalAlignment.Center,
            Margin = new Thickness(1)
        };
        b.Click += (_, _) => click();
        return b;
    }

    /// <summary>A name from Spotify (a song, an artist): shown as it is, never translated.</summary>
    private static TextBlock Name(string text, double size, Brush brush, bool bold = false)
    {
        var t = Words(text, size, brush, bold);
        Loc.SetKeep(t, true);
        return t;
    }

    /// <summary>SquareDeck's own words.</summary>
    private static TextBlock Words(string text, double size, Brush brush, bool bold = false) => new()
    {
        Text = text, FontSize = size, Foreground = brush, FontWeight = bold ? FontWeights.Bold : FontWeights.Normal,
        TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center
    };

    /// <summary>The line under a name: SquareDeck's word when it's only "Artist" or "Podcast", otherwise left as Spotify gave it.</summary>
    private static TextBlock Sub(string text, double size = 13) =>
        text is "Artist" or "Podcast" or "Playlist" or "Album" or "Single" ? Words(text, size, Grey) : Name(text, size, Grey);

    private static TextBlock Icon(string glyph, double size, Brush brush) => new()
    {
        Text = glyph, FontFamily = Ui.IconFont, FontSize = size, Foreground = brush,
        HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center
    };

    private static string GlyphFor(string kind) => kind switch
    {
        "artist" => "\uE77B", "show" or "episode" => "\uE720", "playlist" => "\uE8D6", _ => "\uE93C"
    };

    // ---------------------------------------------------------------- what it's made of

    private sealed record Page(string Kind, SpEntry? Entry = null, string Query = "");

    private readonly Screen _page;
    private readonly SpotifyClient _client;
    private readonly CancellationTokenSource _cts = new();
    private readonly Grid _setup = new();
    private readonly Border _app = new() { Background = Base, CornerRadius = new CornerRadius(14), ClipToBounds = true };
    private readonly StackPanel _main = new() { Margin = new Thickness(26, 22, 26, 26) };
    private readonly ScrollViewer _mainScroll = new() { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, PanningMode = PanningMode.VerticalFirst, Focusable = false };
    private readonly StackPanel _libraryList = new();
    private readonly StackPanel _libraryChips = new() { Orientation = Orientation.Horizontal, Margin = new Thickness(10, 2, 6, 8) };
    private readonly TextBlock _homeLabel = Words("Home", 16, White, true), _searchLabel = Words("Search", 16, Grey, true);
    private readonly Button _home, _search, _play, _shuffle, _repeat, _like, _seek, _deviceButton, _queueButton;
    private readonly Border _barArt = new() { Width = 60, Height = 60, CornerRadius = new CornerRadius(6), Background = Lifted };
    private readonly TextBlock _barTitle = Name("", 15, White, true), _barArtist = Name("", 13, Grey);
    private readonly TextBlock _time = Words("0:00", 12, Grey), _length = Words("0:00", 12, Grey), _deviceText = Name("", 12, Green);
    private readonly ColumnDefinition _seekDone = new() { Width = new GridLength(0, GridUnitType.Star) }, _seekLeft = new() { Width = new GridLength(1, GridUnitType.Star) };
    private readonly ColumnDefinition _volumeDone = new() { Width = new GridLength(1, GridUnitType.Star) }, _volumeLeft = new() { Width = new GridLength(1, GridUnitType.Star) };
    private readonly Border _seekFill = new() { Background = White, CornerRadius = new CornerRadius(3) };
    private readonly DispatcherTimer _poll = new() { Interval = TimeSpan.FromSeconds(2) };
    private readonly DispatcherTimer _tick = new() { Interval = TimeSpan.FromMilliseconds(500) };
    private readonly List<Page> _history = new();
    private readonly List<(string Uri, TextBlock Title)> _rows = new();
    private readonly List<string> _searches = new();
    private List<SpEntry> _playlists = new();
    private SpotifyState? _state;
    private string _me = "", _artUrl = "", _likedFor = "", _libraryFilter = "playlists";
    private bool? _liked;
    private double _shownMs;
    private int _render;
    private bool _started;

    public SpotifyView(Screen page)
    {
        _page = page;
        _client = new SpotifyClient(page.Host.Settings);
        Children.Add(_setup);
        Children.Add(_app);

        var layout = new Grid();
        layout.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        layout.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        var top = new Grid();
        top.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(292) });
        top.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        layout.Children.Add(top);

        // ---- the left side: Home, Search, Your Library
        var side = new DockPanel { Margin = new Thickness(8, 8, 4, 8) };
        var nav = new StackPanel { Margin = new Thickness(0, 0, 0, 8) };
        _home = SideButton("\uE80F", _homeLabel, () => Go(new Page("home")));
        _search = SideButton("\uE721", _searchLabel, () => _ = SearchAsync(ask: _history.Count > 0 && _history[^1].Kind == "search"));
        nav.Children.Add(_home);
        nav.Children.Add(_search);
        var navBox = new Border { Background = Base, CornerRadius = new CornerRadius(10), Padding = new Thickness(6), Child = nav, Margin = new Thickness(0, 0, 0, 8) };
        DockPanel.SetDock(navBox, Dock.Top);
        side.Children.Add(navBox);

        var library = new DockPanel();
        var libraryHead = new DockPanel { Margin = new Thickness(14, 6, 6, 6) };
        var add = Btn(Icon("\uE710", 15, Grey), () => _ = NewPlaylistAsync(null), 18, new Thickness(9));
        add.ToolTip = "New playlist";
        DockPanel.SetDock(add, Dock.Right);
        libraryHead.Children.Add(add);
        var libraryTitle = new StackPanel { Orientation = Orientation.Horizontal };
        libraryTitle.Children.Add(Icon("\uE8F1", 18, Grey));
        var yourLibrary = Words("Your Library", 16, Grey, true);
        yourLibrary.Margin = new Thickness(12, 0, 0, 0);
        libraryTitle.Children.Add(yourLibrary);
        libraryHead.Children.Add(libraryTitle);
        DockPanel.SetDock(libraryHead, Dock.Top);
        library.Children.Add(libraryHead);
        DockPanel.SetDock(_libraryChips, Dock.Top);
        library.Children.Add(_libraryChips);
        library.Children.Add(new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Hidden, PanningMode = PanningMode.VerticalOnly, Focusable = false, Content = _libraryList });
        side.Children.Add(new Border { Background = Base, CornerRadius = new CornerRadius(10), Padding = new Thickness(4, 6, 4, 6), Child = library });
        top.Children.Add(new Border { Background = Black, Child = side });

        // ---- the page in the middle
        _mainScroll.Content = _main;
        var middle = new Border { Background = Black, Padding = new Thickness(4, 8, 8, 8), Child = new Border { Background = Base, CornerRadius = new CornerRadius(10), ClipToBounds = true, Child = _mainScroll } };
        Grid.SetColumn(middle, 1);
        top.Children.Add(middle);
        // Top right: the whole screen for Spotify, and back.
        _fullButton = Round("\uE740", "Full screen", () => FullScreenAsked?.Invoke());
        _fullButton.HorizontalAlignment = HorizontalAlignment.Right;
        _fullButton.VerticalAlignment = VerticalAlignment.Top;
        _fullButton.Margin = new Thickness(0, 16, 24, 0);
        Grid.SetColumn(_fullButton, 1);
        top.Children.Add(_fullButton);

        // ---- the bar along the bottom
        var bar = new Grid { Margin = new Thickness(14, 8, 14, 10) };
        bar.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        bar.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.5, GridUnitType.Star) });
        bar.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

        var now = new DockPanel { VerticalAlignment = VerticalAlignment.Center };
        var artButton = Btn(_barArt, () => { if (PlayingEntry() is { AlbumUri.Length: > 0 } t) Go(new Page("album", new SpEntry("album", t.AlbumUri, t.AlbumName, t.Sub, t.Image))); }, 8, new Thickness(3));
        artButton.ToolTip = "Go to album";
        DockPanel.SetDock(artButton, Dock.Left);
        now.Children.Add(artButton);
        _like = Btn(Icon("\uEB51", 18, Grey), () => _ = ToggleLikeAsync(), 20, new Thickness(10));
        _like.ToolTip = "Save to Liked Songs";
        _like.VerticalAlignment = VerticalAlignment.Center;
        DockPanel.SetDock(_like, Dock.Right);
        now.Children.Add(_like);
        var names = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(10, 0, 8, 0) };
        names.Children.Add(_barTitle);
        names.Children.Add(_barArtist);
        now.Children.Add(names);
        bar.Children.Add(now);

        var centre = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        var controls = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center };
        _shuffle = Round("\uE8B1", "Shuffle", () => _ = Do(c => c.ShuffleAsync(!(_state?.Shuffle ?? false), _cts.Token)));
        _repeat = Round("\uE8EE", "Repeat", () => _ = Do(c => c.RepeatAsync((_state?.Repeat ?? "off") switch { "off" => "context", "context" => "track", _ => "off" }, _cts.Token)));
        _play = Btn(Icon("\uE768", 18, Black), () => _ = TogglePlayAsync(), 23, new Thickness(0), White);
        _play.Width = _play.Height = 46;
        _play.Margin = new Thickness(10, 0, 10, 0);
        _play.ToolTip = "Play or pause";
        controls.Children.Add(_shuffle);
        controls.Children.Add(Round("\uE892", "Previous", () => _ = Do(c => c.PreviousAsync(_cts.Token)), 18));
        controls.Children.Add(_play);
        controls.Children.Add(Round("\uE893", "Next", () => _ = Do(c => c.NextAsync(_cts.Token)), 18));
        controls.Children.Add(_repeat);
        centre.Children.Add(controls);
        var seekRow = new DockPanel { Margin = new Thickness(0, 2, 0, 0) };
        _time.Width = _length.Width = 46;
        _time.TextAlignment = TextAlignment.Right;
        DockPanel.SetDock(_time, Dock.Left);
        DockPanel.SetDock(_length, Dock.Right);
        seekRow.Children.Add(_time);
        seekRow.Children.Add(_length);
        var seekTrack = BarTrack(_seekDone, _seekLeft, _seekFill);
        _seek = Btn(seekTrack, () => { }, 6, new Thickness(8, 9, 8, 9));
        _seek.ToolTip = "Left and right move through the song";
        _seek.GotKeyboardFocus += (_, _) => _seekFill.Background = Green;
        _seek.LostKeyboardFocus += (_, _) => _seekFill.Background = White;
        _seek.PreviewMouseLeftButtonUp += (_, e) =>
        {
            if (_state is not { DurationMs: > 0 } st || seekTrack.ActualWidth <= 0) return;
            double at = Math.Clamp(e.GetPosition(seekTrack).X / seekTrack.ActualWidth, 0, 1);
            _ = Do(c => c.SeekAsync((int)(at * st.DurationMs), _cts.Token));
        };
        seekRow.Children.Add(_seek);
        centre.Children.Add(seekRow);
        Grid.SetColumn(centre, 1);
        bar.Children.Add(centre);

        var right = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center };
        _deviceText.MaxWidth = 150;
        _deviceText.Margin = new Thickness(0, 0, 4, 0);
        right.Children.Add(_deviceText);
        _queueButton = Round("\uE8FD", "Queue", () => Go(new Page("queue")));
        _deviceButton = Round("\uE7F4", "Play on another device", () => _ = ChooseDeviceAsync());
        right.Children.Add(_deviceButton);
        right.Children.Add(_queueButton);
        right.Children.Add(Round("\uE993", "Volume down", () => _ = SetVolumeAsync((_state?.Volume ?? 50) - 10)));
        var volumeFill = new Border { Background = White, CornerRadius = new CornerRadius(3) };
        var volumeTrack = BarTrack(_volumeDone, _volumeLeft, volumeFill);
        volumeTrack.Width = 90;
        volumeTrack.Cursor = Cursors.Hand;
        volumeTrack.Background = Brushes.Transparent;
        volumeTrack.MouseLeftButtonUp += (_, e) => _ = SetVolumeAsync((int)Math.Round(Math.Clamp(e.GetPosition(volumeTrack).X / Math.Max(1, volumeTrack.ActualWidth), 0, 1) * 100));
        right.Children.Add(volumeTrack);
        right.Children.Add(Round("\uE995", "Volume up", () => _ = SetVolumeAsync((_state?.Volume ?? 50) + 10)));
        Grid.SetColumn(right, 2);
        bar.Children.Add(right);

        var barBox = new Border { Background = Black, Child = bar };
        Grid.SetRow(barBox, 1);
        layout.Children.Add(barBox);
        _app.Child = layout;
        ShowLiked();

        _poll.Tick += (_, _) => _ = RefreshAsync();
        _tick.Tick += (_, _) =>
        {
            if (_state is not { IsPlaying: true, DurationMs: > 0 } st) return;
            _shownMs = Math.Min(st.DurationMs, _shownMs + _tick.Interval.TotalMilliseconds);
            ShowProgress(st);
        };
        Loaded += (_, _) =>
        {
            if (!_started || _app.Visibility != Visibility.Visible) { Show(); return; }
            _poll.Start();
            _tick.Start();
            _ = RefreshAsync();
        };
        Unloaded += (_, _) => { _poll.Stop(); _tick.Stop(); };
        // Out of sight (a page over this one, or SquareDeck behind a game): Spotify isn't asked what's playing, and
        // nothing is drawn. Back in sight, it catches up straight away.
        Ui.PauseWhileHidden(this, _poll, _tick);
        IsVisibleChanged += (_, e) => { if (e.NewValue is true && IsLoaded && _app.Visibility == Visibility.Visible) _ = RefreshAsync(); };
    }

    private readonly Button _fullButton;
    /// <summary>The full screen button was pressed.</summary>
    public event Action? FullScreenAsked;

    /// <summary>Shown over the whole screen or in its tab: the button's picture says which way it goes.</summary>
    public void ShowFull(bool full)
    {
        SetIcon(_fullButton, full ? "\uE73F" : "\uE740", Grey);
        _fullButton.ToolTip = full ? "Exit full screen" : "Full screen";
        _app.CornerRadius = new CornerRadius(full ? 0 : 14);
    }

    public void FocusFullButton() => _page.Host.FocusSoon(_fullButton);

    private Button SideButton(string glyph, TextBlock label, Action click)
    {
        var line = new StackPanel { Orientation = Orientation.Horizontal };
        line.Children.Add(Icon(glyph, 20, White));
        label.Margin = new Thickness(16, 0, 0, 0);
        line.Children.Add(label);
        return Btn(line, click, 8, new Thickness(12, 11, 12, 11));
    }

    private static Button Round(string glyph, string tip, Action click, double size = 16)
    {
        var b = Btn(Icon(glyph, size, Grey), click, 20, new Thickness(0));
        b.Width = b.Height = 40;
        b.ToolTip = tip;
        return b;
    }

    private static void SetIcon(Button b, string glyph, Brush brush)
    {
        if (b.Content is TextBlock t) { t.Text = glyph; t.Foreground = brush; }
    }

    private static Grid BarTrack(ColumnDefinition done, ColumnDefinition left, Border fill)
    {
        var g = new Grid { Height = 5, VerticalAlignment = VerticalAlignment.Center };
        g.ColumnDefinitions.Add(done);
        g.ColumnDefinitions.Add(left);
        var back = new Border { Background = Dim, CornerRadius = new CornerRadius(3) };
        Grid.SetColumnSpan(back, 2);
        g.Children.Add(back);
        g.Children.Add(fill);
        return g;
    }

    public UIElement? FirstFocus => _app.Visibility == Visibility.Visible
        ? FirstButton(_main) ?? _home
        : FirstButton(_setup);

    private static Button? FirstButton(DependencyObject parent)
    {
        foreach (var child in LogicalTreeHelper.GetChildren(parent))
        {
            if (child is Button { IsEnabled: true, Focusable: true } b) return b;
            if (child is DependencyObject d && FirstButton(d) is { } found) return found;
        }
        return null;
    }

    // ---------------------------------------------------------------- getting started

    /// <summary>Set up and signed in: Spotify. Otherwise the steps to get there.</summary>
    private void Show()
    {
        bool ready = _client.HasClientId && _client.IsSignedIn && !_client.NeedsNewSignIn;
        _app.Visibility = ready ? Visibility.Visible : Visibility.Collapsed;
        _setup.Visibility = ready ? Visibility.Collapsed : Visibility.Visible;
        if (!ready) { BuildSetup(); _poll.Stop(); _tick.Stop(); return; }
        _poll.Start();
        _tick.Start();
        _ = RefreshAsync();
        if (_started) return;
        _started = true;
        _history.Clear();
        _history.Add(new Page("home"));
        _ = StartAsync();
    }

    private async Task StartAsync()
    {
        _ = RenderAsync(focus: false);
        try
        {
            _me = await _client.NameAsync(_cts.Token);
            await LoadLibraryAsync();
        }
        catch (Exception) { }
    }

    private void BuildSetup()
    {
        _setup.Children.Clear();
        var panel = new StackPanel { MaxWidth = 760, HorizontalAlignment = HorizontalAlignment.Left };
        panel.Children.Add(Ui.Text("Spotify in SquareDeck", 28, "FgBrush", bold: true));
        var about = Ui.Text(
            "Your Spotify, inside SquareDeck: Home, Search, Your Library, your playlists, albums, artists and podcasts, Liked Songs, the queue, and the player with every control. " +
            "Music plays through Spotify (right here, the Spotify app on this PC, your phone or a speaker). Controlling playback from here needs Spotify Premium.",
            16, "SubtleBrush");
        about.TextWrapping = TextWrapping.Wrap;
        about.Margin = new Thickness(0, 8, 0, 18);
        panel.Children.Add(about);
        var rows = new StackPanel();
        void Step(string label, string glyph, string? sub, Action click)
        {
            var r = Ui.Row(label, null, glyph, subtitle: sub);
            r.Click += (_, _) => click();
            rows.Children.Add(r);
        }
        var host = _page.Host;
        if (!_client.HasClientId)
        {
            Step("1.  Create a free Spotify app", "\uE774",
                "Opens Spotify's developer dashboard. Create an app, choose Web API, and add the redirect URI " + SpotifyClient.RedirectUri,
                () => host.Push(BrowserScreen.Open(host, "https://developer.spotify.com/dashboard")));
            Step("2.  Paste its Client ID", "\uE8AC", "Copied from the app's settings page", () => _ = EnterClientIdAsync());
        }
        else
        {
            Step(_client.NeedsNewSignIn ? "Sign in again (the new Spotify page needs a few more permissions)" : "Sign in to Spotify", "\uE77B",
                "Finish signing in in the browser window that opens", () => _ = SignInAsync());
            Step(_client.UsesBuiltInApp ? "Use my own Spotify app (optional)" : "Change the Client ID", "\uE8AC", null, () => _ = EnterClientIdAsync());
        }
        Step("Open the Spotify app instead", "\uE8A7", null, () => ProcessUtil.Open("spotify:"));
        Ui.GroupRows(rows);
        panel.Children.Add(rows);
        _setup.Children.Add(panel);
    }

    private async Task EnterClientIdAsync()
    {
        var host = _page.Host;
        var id = await host.PromptAsync("Spotify Client ID",
            "From your own app at developer.spotify.com (32 letters and numbers). Leave it empty to use SquareDeck's.", host.Settings.SpotifyClientId);
        if (id == null) return;
        if (id.Trim() != host.Settings.SpotifyClientId) host.Settings.SpotifyToken = ""; // a sign-in belongs to one app
        host.Settings.SpotifyClientId = id.Trim();
        host.Settings.Save();
        Show();
        host.FocusSoon(FirstFocus);
    }

    private async Task SignInAsync()
    {
        try
        {
            await _page.Host.RunCancellableBusyAsync("Finish signing in to Spotify in your browser…", token => _client.SignInAsync(token), _cts.Token);
        }
        catch (Exception ex)
        {
            await _page.Host.AskAsync("Couldn't sign in to Spotify", ex.Message, "OK");
        }
        Show();
        _page.Host.FocusSoon(FirstFocus);
    }

    // ---------------------------------------------------------------- pictures

    private async Task LoadArtAsync(Border box, string url, int width)
    {
        if (url.Length == 0) return;
        try
        {
            var image = await ImageLoader.FromUrlAsync(url, width, _cts.Token);
            if (image == null) return;
            box.Background = new ImageBrush(image) { Stretch = Stretch.UniformToFill };
            box.Child = null;
        }
        catch (Exception) { }
    }

    /// <summary>A cover: the picture once it's here, the kind's symbol until then. Round for artists.</summary>
    private Border Art(SpEntry entry, double size)
    {
        var box = new Border
        {
            Width = size, Height = size, Background = Lifted, CornerRadius = new CornerRadius(entry.Kind == "artist" ? size / 2 : Math.Max(4, size / 22)),
            Child = Icon(GlyphFor(entry.Kind), size * 0.36, Grey)
        };
        if (entry.Uri == LikedUri) LikedArt(box, size);
        else _ = LoadArtAsync(box, entry.Image, size > 120 ? 400 : 160);
        return box;
    }

    private const string LikedUri = "squaredeck:liked";
    private static readonly SpEntry LikedEntry = new("liked", LikedUri, "Liked Songs", "Playlist", "");

    private static void LikedArt(Border box, double size)
    {
        var fill = new LinearGradientBrush(Color.FromRgb(0x45, 0x0A, 0xF5), Color.FromRgb(0x8E, 0xC8, 0xBE), 45);
        fill.Freeze();
        box.Background = fill;
        box.Child = Icon("\uEB52", size * 0.36, White);
    }

    // ---------------------------------------------------------------- Your Library, on the left

    private async Task LoadLibraryAsync()
    {
        _libraryChips.Children.Clear();
        foreach (var (id, name) in new[] { ("playlists", "Playlists"), ("albums", "Albums"), ("artists", "Artists"), ("shows", "Podcasts") })
        {
            string filter = id;
            bool on = _libraryFilter == id;
            var chip = Btn(Words(name, 13, on ? Black : White), () => { _libraryFilter = filter; _ = LoadLibraryAsync(); }, 15, new Thickness(11, 6, 11, 6), on ? White : Lifted);
            _libraryChips.Children.Add(chip);
        }
        string shown = _libraryFilter;
        List<SpEntry> entries;
        try
        {
            entries = shown switch
            {
                "albums" => await _client.SavedAlbumsAsync(_cts.Token),
                "artists" => await _client.FollowedArtistsAsync(_cts.Token),
                "shows" => await _client.SavedShowsAsync(_cts.Token),
                _ => _playlists = await _client.PlaylistsAsync(_cts.Token)
            };
        }
        catch (Exception) { return; }
        if (shown != _libraryFilter) return;
        bool focusWasHere = Keyboard.FocusedElement is DependencyObject f && _libraryList.IsAncestorOf(f);
        _libraryList.Children.Clear();
        if (shown == "playlists") _libraryList.Children.Add(LibraryRow(LikedEntry));
        foreach (var e in entries) _libraryList.Children.Add(LibraryRow(e));
        if (entries.Count == 0 && shown != "playlists")
        {
            var none = Words("Nothing saved here yet.", 13, Grey);
            none.Margin = new Thickness(14, 10, 10, 0);
            _libraryList.Children.Add(none);
        }
        if (focusWasHere) _page.Host.FocusSoon(FirstButton(_libraryList));
    }

    private Button LibraryRow(SpEntry entry)
    {
        var line = new DockPanel();
        var art = Art(entry, 46);
        DockPanel.SetDock(art, Dock.Left);
        line.Children.Add(art);
        var text = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(12, 0, 0, 0) };
        text.Children.Add(entry.Uri == LikedUri ? Words(entry.Name, 15, White) : Name(entry.Name, 15, White));
        text.Children.Add(Sub(entry.Sub));
        line.Children.Add(text);
        var b = Btn(line, () => Open(entry), 8, new Thickness(8, 7, 8, 7));
        b.Tag = entry;
        return b;
    }

    // ---------------------------------------------------------------- moving between pages

    private void Go(Page page)
    {
        if (_history.Count > 0 && _history[^1] == page) { _mainScroll.ScrollToTop(); return; }
        if (page.Kind == "home") _history.Clear(); // Home is where Back leaves from
        _history.Add(page);
        if (_history.Count > 40) _history.RemoveAt(1);
        _ = RenderAsync(focus: true);
    }

    /// <summary>Opens what was chosen: a page for an album, artist, playlist or podcast; a song plays.</summary>
    private void Open(SpEntry entry, IReadOnlyList<SpEntry>? among = null, string? context = null)
    {
        if (entry.Uri == LikedUri) Go(new Page("liked"));
        else if (entry.Kind is "track" or "episode") _ = PlayAsync(entry, among, context);
        else Go(new Page(entry.Kind, entry));
    }

    private async Task RenderAsync(bool focus)
    {
        int version = ++_render;
        var page = _history[^1];
        _rows.Clear();
        _main.Children.Clear();
        _mainScroll.ScrollToTop();
        _homeLabel.Foreground = page.Kind == "home" ? White : Grey;
        _searchLabel.Foreground = page.Kind == "search" ? White : Grey;
        try
        {
            switch (page.Kind)
            {
                case "home": await BuildHomeAsync(version); break;
                case "search": await BuildSearchAsync(version, page.Query); break;
                case "liked": await BuildLikedAsync(version); break;
                case "queue": await BuildQueueAsync(version); break;
                case "artist": await BuildArtistAsync(version, page.Entry!); break;
                case "show": await BuildListPageAsync(version, page.Entry!, "Podcast"); break;
                case "album": await BuildListPageAsync(version, page.Entry!, "Album"); break;
                default: await BuildListPageAsync(version, page.Entry!, "Playlist"); break;
            }
        }
        catch (OperationCanceledException) { return; }
        catch (Exception ex)
        {
            if (version == _render) Note(Loc.T("Couldn't load from Spotify: ") + ex.Message);
        }
        if (version != _render) return;
        MarkPlaying();
        // The button that was chosen is gone with the old page: the highlight goes to the new one.
        if (focus && IsLoaded && IsVisible && (Keyboard.FocusedElement is not DependencyObject at || !IsAncestorOf(at)))
            _page.Host.FocusSoon(FirstButton(_main) ?? _home);
    }

    private bool Back()
    {
        if (_history.Count <= 1) return false;
        _history.RemoveAt(_history.Count - 1);
        _ = RenderAsync(focus: false);
        Dispatcher.BeginInvoke(new Action(() => _page.Host.FocusSoon(FirstButton(_main) ?? _home)), DispatcherPriority.Background);
        return true;
    }

    private TextBlock Note(string text)
    {
        var t = Name(text, 15, Grey);
        t.TextWrapping = TextWrapping.Wrap;
        t.TextTrimming = TextTrimming.None;
        t.Margin = new Thickness(4, 14, 0, 0);
        _main.Children.Add(t);
        return t;
    }

    private void Heading(string text, Panel? into = null)
    {
        var t = Words(text, 22, White, true);
        t.Margin = new Thickness(4, 22, 0, 10);
        (into ?? _main).Children.Add(t);
    }

    // ---------------------------------------------------------------- Home

    private async Task BuildHomeAsync(int version)
    {
        int hour = DateTime.Now.Hour;
        var hello = Words(hour < 12 ? "Good morning" : hour < 18 ? "Good afternoon" : "Good evening", 30, White, true);
        hello.Margin = new Thickness(4, 4, 0, 14);
        _main.Children.Add(hello);

        var quick = new UniformGrid { Columns = 3 };
        _main.Children.Add(quick);
        var shelves = new StackPanel();
        _main.Children.Add(shelves);
        var ct = _cts.Token;
        var recent = _client.RecentTracksAsync(ct);
        var topTracks = _client.TopTracksAsync(ct);
        var topArtists = _client.TopArtistsAsync(ct);
        var albums = _client.SavedAlbumsAsync(ct);
        var following = _client.FollowedArtistsAsync(ct);
        var shows = _client.SavedShowsAsync(ct);

        if (_playlists.Count == 0) _playlists = await _client.PlaylistsAsync(ct);
        if (version != _render) return;
        quick.Children.Add(QuickTile(LikedEntry));
        foreach (var p in _playlists.Take(5)) quick.Children.Add(QuickTile(p));

        foreach (var (title, task) in new[]
                 {
                     ("Recently played", recent), ("Your top songs this month", topTracks), ("Your top artists this month", topArtists),
                     ("Your albums", albums), ("Artists you follow", following), ("Your podcasts", shows)
                 })
        {
            var list = await task;
            if (version != _render) return;
            if (list.Count > 0) Shelf(title, list, shelves);
        }
        if (shelves.Children.Count == 0 && _playlists.Count == 0)
            Note(Loc.T("Nothing from your Spotify yet. Play something, save an album or follow an artist, and it shows up here."));
    }

    private Button QuickTile(SpEntry entry)
    {
        var line = new DockPanel();
        var art = Art(entry, 62);
        art.CornerRadius = new CornerRadius(6, 0, 0, 6);
        DockPanel.SetDock(art, Dock.Left);
        line.Children.Add(art);
        var name = entry.Uri == LikedUri ? Words(entry.Name, 15, White, true) : Name(entry.Name, 15, White, true);
        name.Margin = new Thickness(14, 0, 12, 0);
        line.Children.Add(name);
        var b = Btn(line, () => Open(entry), 6, new Thickness(0), Lifted);
        b.Margin = new Thickness(4);
        b.Tag = entry;
        return b;
    }

    /// <summary>A row of covers you move along sideways.</summary>
    private void Shelf(string title, List<SpEntry> entries, Panel into)
    {
        Heading(title, into);
        var row = new StackPanel { Orientation = Orientation.Horizontal };
        foreach (var e in entries) row.Children.Add(Card(e, entries));
        var scroll = new ScrollViewer
        {
            HorizontalScrollBarVisibility = ScrollBarVisibility.Hidden, VerticalScrollBarVisibility = ScrollBarVisibility.Disabled,
            PanningMode = PanningMode.HorizontalFirst, Focusable = false, Content = row
        };
        // The wheel scrolls the page, not the shelf under the pointer.
        scroll.PreviewMouseWheel += (_, e) =>
        {
            e.Handled = true;
            _mainScroll.RaiseEvent(new MouseWheelEventArgs(e.MouseDevice, e.Timestamp, e.Delta) { RoutedEvent = MouseWheelEvent });
        };
        into.Children.Add(scroll);
    }

    private Button Card(SpEntry entry, IReadOnlyList<SpEntry> among)
    {
        var stack = new StackPanel { Width = 156 };
        stack.Children.Add(Art(entry, 156));
        var name = Name(entry.Name, 15, White, true);
        name.Margin = new Thickness(0, 10, 0, 2);
        stack.Children.Add(name);
        stack.Children.Add(Sub(entry.Sub));
        var tracks = among.Where(x => x.Kind == entry.Kind).ToList();
        var b = Btn(stack, () => Open(entry, tracks), 8, new Thickness(12), Raised);
        b.Margin = new Thickness(4, 2, 8, 6);
        b.Tag = entry;
        return b;
    }

    // ---------------------------------------------------------------- a playlist, an album, a podcast

    /// <summary>The top of a page: the cover, what it is, its name, and Play with the buttons beside it.</summary>
    private void Header(SpEntry entry, string kind, Func<Task> play, bool canSave)
    {
        var hero = new Border { Margin = new Thickness(-26, -22, -26, 0), Padding = new Thickness(26, 30, 26, 22) };
        void Tint(Color c)
        {
            var fill = new LinearGradientBrush(Color.FromRgb((byte)(c.R * 0.75), (byte)(c.G * 0.75), (byte)(c.B * 0.75)), Color.FromRgb(0x12, 0x12, 0x12), 90);
            fill.Freeze();
            hero.Background = fill;
        }
        Tint(Color.FromRgb(0x53, 0x53, 0x53));
        var line = new DockPanel();
        var art = Art(entry, 190);
        art.Effect = new System.Windows.Media.Effects.DropShadowEffect { BlurRadius = 30, ShadowDepth = 6, Opacity = 0.5, Color = Colors.Black };
        DockPanel.SetDock(art, Dock.Left);
        line.Children.Add(art);
        var text = new StackPanel { VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(24, 0, 0, 0) };
        text.Children.Add(Words(kind, 13, White, true));
        var name = entry.Uri == LikedUri ? Words(entry.Name, 44, White, true) : Name(entry.Name, 44, White, true);
        name.TextWrapping = TextWrapping.Wrap;
        name.MaxHeight = 124;
        name.Margin = new Thickness(0, 4, 0, 8);
        text.Children.Add(name);
        string under = entry.Uri == LikedUri ? _me : entry.Sub;
        if (under.Length > 0 && under != kind) text.Children.Add(Name(under, 14, Grey));
        line.Children.Add(text);
        hero.Child = line;
        _main.Children.Add(hero);
        if (entry.Uri == LikedUri) Tint(Color.FromRgb(0x50, 0x38, 0xA0));
        else if (entry.Image.Length > 0) _ = TintFromAsync(entry.Image, Tint);

        var buttons = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(2, 4, 0, 14) };
        var playButton = Btn(Icon("\uE768", 22, Black), () => _ = play(), 29, new Thickness(0), Green);
        playButton.Width = playButton.Height = 58;
        playButton.ToolTip = "Play";
        playButton.Margin = new Thickness(2, 0, 14, 0);
        buttons.Children.Add(playButton);
        var shuffled = Round("\uE8B1", "Shuffle play", () => _ = ShufflePlayAsync(play), 22);
        shuffled.Width = shuffled.Height = 50;
        buttons.Children.Add(shuffled);
        if (canSave)
        {
            var save = Round("\uEB51", entry.Kind == "artist" ? "Follow" : "Save to Your Library", () => { }, 22);
            save.Width = save.Height = 50;
            bool? saved = null;
            async Task CheckAsync()
            {
                saved = await _client.InLibraryAsync(entry.Uri, _cts.Token);
                SetIcon(save, saved == true ? "\uEB52" : "\uEB51", saved == true ? Green : Grey);
            }
            save.Click += async (_, _) =>
            {
                try
                {
                    await SaveAsync(entry, !(saved ?? false));
                    await CheckAsync();
                }
                catch (Exception) { }
            };
            _ = Quiet(CheckAsync());
            buttons.Children.Add(save);
            var more = Round("\uE712", "More", () => _ = MenuAsync(entry), 20);
            more.Width = more.Height = 50;
            buttons.Children.Add(more);
        }
        _main.Children.Add(buttons);
    }

    private static async Task Quiet(Task task)
    {
        try { await task; } catch (Exception) { }
    }

    private async Task TintFromAsync(string url, Action<Color> tint)
    {
        try
        {
            if (await ImageLoader.FromUrlAsync(url, 160, _cts.Token) is BitmapSource picture && ImageLoader.DominantColor(picture) is { } colour) tint(colour);
        }
        catch (Exception) { }
    }

    private async Task ShufflePlayAsync(Func<Task> play)
    {
        try { await _client.ShuffleAsync(true, _cts.Token); } catch (Exception) { }
        await play();
    }

    private async Task BuildListPageAsync(int version, SpEntry entry, string kind)
    {
        // Reached from a song (only the name and address known): the picture and the line under the name are fetched.
        if (entry.Image.Length == 0 && await _client.EntryAsync(entry.Uri, _cts.Token) is { } full) entry = full;
        if (version != _render) return;
        Header(entry, kind, () => PlayAsync(entry), canSave: true);
        var loading = Note(Loc.T("Loading…"));
        var tracks = entry.Kind switch
        {
            "album" => await _client.AlbumTracksAsync(entry, _cts.Token),
            "show" => await _client.ShowEpisodesAsync(entry, _cts.Token),
            _ => await _client.PlaylistTracksAsync(entry, _cts.Token)
        };
        if (version != _render) return;
        _main.Children.Remove(loading);
        if (tracks.Count == 0)
        {
            Note(Loc.T(entry.Kind == "playlist"
                ? "Spotify only shows apps the songs of playlists you made yourself. Press Play to listen to this one."
                : "Nothing here yet."));
            return;
        }
        bool playlist = entry.Kind == "playlist";
        TrackHeader(playlist);
        for (int i = 0; i < tracks.Count; i++) _main.Children.Add(TrackRow(i + 1, tracks[i], tracks, entry.Uri, art: playlist, album: playlist));
        if (entry.Kind == "album" && entry.ArtistUri.Length > 0)
        {
            var artist = new SpEntry("artist", entry.ArtistUri, entry.ArtistName, "Artist", "");
            var more = Btn(Name(Loc.F("More by {0}", entry.ArtistName), 15, White, true), () => Open(artist), 18, new Thickness(18, 10, 18, 10), Lifted);
            more.HorizontalAlignment = HorizontalAlignment.Left;
            more.Margin = new Thickness(4, 18, 0, 0);
            _main.Children.Add(more);
        }
    }

    private void TrackHeader(bool album)
    {
        var g = TrackGrid(album);
        g.Margin = new Thickness(10, 0, 10, 0);
        void Put(string text, int column, HorizontalAlignment align = HorizontalAlignment.Left)
        {
            var t = Words(text, 13, Grey);
            t.HorizontalAlignment = align;
            Grid.SetColumn(t, column);
            g.Children.Add(t);
        }
        Put("#", 0, HorizontalAlignment.Center);
        Put("Title", 1);
        if (album) Put("Album", 2);
        var clock = Icon("\uE823", 14, Grey);
        clock.HorizontalAlignment = HorizontalAlignment.Right;
        Grid.SetColumn(clock, 3);
        g.Children.Add(clock);
        _main.Children.Add(g);
        _main.Children.Add(new Border { Height = 1, Background = Lifted, Margin = new Thickness(4, 8, 4, 8) });
    }

    private static Grid TrackGrid(bool album)
    {
        var g = new Grid();
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(44) });
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.6, GridUnitType.Star) });
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = album ? new GridLength(1, GridUnitType.Star) : new GridLength(0) });
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(64) });
        return g;
    }

    /// <summary>A song in a list: its number, cover, title and artist, album, and length. It goes green while it plays.</summary>
    private Button TrackRow(int number, SpEntry track, IReadOnlyList<SpEntry> among, string? context, bool art, bool album)
    {
        var g = TrackGrid(album);
        var index = Words(number.ToString(), 15, Grey);
        index.HorizontalAlignment = HorizontalAlignment.Center;
        g.Children.Add(index);
        var title = new DockPanel();
        if (art)
        {
            var cover = Art(track, 44);
            cover.Margin = new Thickness(0, 0, 12, 0);
            DockPanel.SetDock(cover, Dock.Left);
            title.Children.Add(cover);
        }
        var text = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        var name = Name(track.Name, 16, White);
        text.Children.Add(name);
        if (track.Sub.Length > 0) text.Children.Add(Name(track.Sub, 13, Grey));
        title.Children.Add(text);
        Grid.SetColumn(title, 1);
        g.Children.Add(title);
        if (album)
        {
            var from = Name(track.AlbumName, 14, Grey);
            from.Margin = new Thickness(12, 0, 12, 0);
            Grid.SetColumn(from, 2);
            g.Children.Add(from);
        }
        var length = Words(track.DurationMs > 0 ? MusicUi.Clock(TimeSpan.FromMilliseconds(track.DurationMs)) : "", 14, Grey);
        length.HorizontalAlignment = HorizontalAlignment.Right;
        Grid.SetColumn(length, 3);
        g.Children.Add(length);
        var b = Btn(g, () => Open(track, among, context), 6, new Thickness(8, 7, 10, 7));
        b.Tag = track;
        _rows.Add((track.Uri, name));
        return b;
    }

    private void MarkPlaying()
    {
        string playing = _state?.Uri ?? "";
        foreach (var (uri, title) in _rows) title.Foreground = uri == playing && playing.Length > 0 ? Green : White;
    }

    // ---------------------------------------------------------------- Liked Songs, the queue, an artist

    private async Task BuildLikedAsync(int version)
    {
        var tracks = await _client.LikedTracksAsync(_cts.Token);
        if (version != _render) return;
        Header(LikedEntry, "Playlist", () => PlayAsync(tracks.FirstOrDefault(), tracks), canSave: false);
        if (tracks.Count == 0) { Note(Loc.T("Songs you like show up here. Press the heart on a song to save it.")); return; }
        TrackHeader(true);
        var list = new StackPanel();
        _main.Children.Add(list);
        void AddRows(int from)
        {
            for (int i = from; i < tracks.Count; i++) list.Children.Add(TrackRow(i + 1, tracks[i], tracks, null, art: true, album: true));
        }
        AddRows(0);
        if (tracks.Count < 50) return;
        Button? more = null;
        more = Btn(Words("Show more", 15, White, true), async () =>
        {
            try
            {
                int had = tracks.Count;
                var next = await _client.LikedTracksAsync(_cts.Token, had);
                if (version != _render) return;
                tracks.AddRange(next.Where(n => tracks.All(t => t.Uri != n.Uri)));
                AddRows(had);
                MarkPlaying();
                if (next.Count < 50) _main.Children.Remove(more);
                if (list.Children.Count > had) _page.Host.FocusSoon(list.Children[had]);
            }
            catch (Exception) { }
        }, 18, new Thickness(18, 10, 18, 10), Lifted);
        more.HorizontalAlignment = HorizontalAlignment.Left;
        more.Margin = new Thickness(4, 14, 0, 0);
        _main.Children.Add(more);
    }

    private async Task BuildQueueAsync(int version)
    {
        var title = Words("Queue", 30, White, true);
        title.Margin = new Thickness(4, 4, 0, 0);
        _main.Children.Add(title);
        var next = await _client.QueueAsync(_cts.Token);
        if (version != _render) return;
        if (PlayingEntry() is { } now)
        {
            Heading("Now playing");
            _main.Children.Add(TrackRow(1, now, new[] { now }, null, art: true, album: false));
        }
        if (next.Count == 0) { Note(Loc.T("Nothing is lined up. Add songs with More on any song.")); return; }
        Heading("Next up");
        for (int i = 0; i < next.Count; i++) _main.Children.Add(TrackRow(i + 2, next[i], next, null, art: true, album: true));
    }

    private async Task BuildArtistAsync(int version, SpEntry artist)
    {
        if (artist.Image.Length == 0 && await _client.EntryAsync(artist.Uri, _cts.Token) is { } full) artist = full;
        if (version != _render) return;
        Header(artist, "Artist", () => PlayAsync(artist), canSave: true);
        var albums = await _client.ArtistAlbumsAsync(artist.Id, _cts.Token);
        if (version != _render) return;
        if (albums.Count == 0) { Note(Loc.T("Nothing here yet.")); return; }
        foreach (var (title, single) in new[] { ("Albums", false), ("Singles and EPs", true) })
        {
            var some = albums.Where(a => a.Sub.Contains("Single") == single).ToList();
            if (some.Count == 0) continue;
            Heading(title);
            var wrap = new WrapPanel();
            foreach (var a in some) wrap.Children.Add(Card(a, some));
            _main.Children.Add(wrap);
        }
    }

    // ---------------------------------------------------------------- Search

    private async Task SearchAsync(bool ask)
    {
        string query = _history.Count > 0 && _history[^1].Kind == "search" ? _history[^1].Query : "";
        if (ask)
        {
            var typed = await _page.Host.PromptAsync("Search Spotify", "A song, artist, album or playlist.", query, "Search");
            if (typed == null) { if (_history.Count > 0 && _history[^1].Kind == "search") return; typed = ""; }
            query = typed.Trim();
            if (query.Length > 0) { _searches.Remove(query); _searches.Insert(0, query); if (_searches.Count > 8) _searches.RemoveAt(8); }
        }
        if (_history.Count > 0 && _history[^1].Kind == "search") _history.RemoveAt(_history.Count - 1); // one search page, however many searches
        _history.Add(new Page("search", null, query));
        await RenderAsync(focus: true);
    }

    private async Task BuildSearchAsync(int version, string query)
    {
        var box = new StackPanel { Orientation = Orientation.Horizontal };
        box.Children.Add(Icon("\uE721", 18, Black));
        var asked = query.Length > 0 ? Name(query, 16, Black) : Words("What do you want to play?", 16, Black);
        asked.Margin = new Thickness(12, 0, 0, 0);
        box.Children.Add(asked);
        var field = Btn(box, () => _ = SearchAsync(ask: true), 24, new Thickness(18, 12, 22, 12), White);
        field.HorizontalAlignment = HorizontalAlignment.Left;
        field.MinWidth = 380;
        field.Margin = new Thickness(2, 2, 0, 6);
        _main.Children.Add(field);
        if (query.Length == 0)
        {
            if (_searches.Count > 0)
            {
                Heading("Recent searches");
                var wrap = new WrapPanel();
                foreach (var s in _searches)
                {
                    string again = s;
                    var chip = Btn(Name(s, 14, White), () =>
                    {
                        _history[^1] = new Page("search", null, again);
                        _ = RenderAsync(focus: true);
                    }, 16, new Thickness(14, 8, 14, 8), Lifted);
                    chip.Margin = new Thickness(3);
                    wrap.Children.Add(chip);
                }
                _main.Children.Add(wrap);
            }
            return;
        }
        var loading = Note(Loc.T("Loading…"));
        var found = await _client.FindAsync(query, _cts.Token);
        if (version != _render) return;
        _main.Children.Remove(loading);
        if (found.Count == 0) { Note(Loc.F("No results found for \"{0}\"", query)); return; }
        var songs = found.Where(f => f.Kind == "track").ToList();
        if (songs.Count > 0)
        {
            Heading("Songs");
            for (int i = 0; i < songs.Count; i++) _main.Children.Add(TrackRow(i + 1, songs[i], songs, null, art: true, album: true));
        }
        foreach (var (title, kind) in new[] { ("Artists", "artist"), ("Albums", "album"), ("Playlists", "playlist") })
        {
            var some = found.Where(f => f.Kind == kind).ToList();
            if (some.Count > 0) Shelf(title, some, _main);
        }
    }

    // ---------------------------------------------------------------- More: the choices for one thing

    private async Task MenuAsync(SpEntry entry)
    {
        if (entry.Uri == LikedUri) return;
        var host = _page.Host;
        bool song = entry.Kind is "track" or "episode";
        bool? saved = null;
        try { saved = await _client.InLibraryAsync(entry.Uri, _cts.Token); } catch (Exception) { }
        var options = new List<(string Label, string Glyph)>();
        var actions = new List<Func<Task>>();
        void Option(string label, string glyph, Func<Task> action) { options.Add((label, glyph)); actions.Add(action); }

        if (!song) Option("Play", "\uE768", () => PlayAsync(entry));
        if (song) Option("Add to queue", "\uE8FD", async () =>
        {
            await PlayHereIfNothingAsync();
            await Do(c => c.AddToQueueAsync(entry.Uri, _cts.Token));
            host.ShowToast("Spotify", "Added to queue", entry.Name, "", "info");
        });
        string saveLabel = entry.Kind switch
        {
            "track" or "episode" => saved == true ? "Remove from Liked Songs" : "Save to Liked Songs",
            "artist" => saved == true ? "Unfollow" : "Follow",
            _ => saved == true ? "Remove from Your Library" : "Add to Your Library"
        };
        Option(saveLabel, saved == true ? "\uEB52" : "\uEB51", () => SaveAsync(entry, saved != true));
        if (entry.Kind == "track") Option("Add to playlist", "\uE710", () => AddToPlaylistAsync(entry));
        if (entry.ArtistUri.Length > 0) Option("Go to artist", "\uE77B", () => { Open(new SpEntry("artist", entry.ArtistUri, entry.ArtistName, "Artist", "")); return Task.CompletedTask; });
        if (song && entry.AlbumUri.Length > 0) Option("Go to album", "\uE93C", () => { Open(new SpEntry("album", entry.AlbumUri, entry.AlbumName, "", entry.Image)); return Task.CompletedTask; });
        if (!song) Option("Open", "\uE8A7", () => { Open(entry); return Task.CompletedTask; });

        int choice = await host.AskWithIconsAsync(entry.Name, entry.Sub.Length > 0 ? entry.Sub : null, options.ToArray());
        if (choice < 0) return;
        try { await actions[choice](); }
        catch (OperationCanceledException) { }
        catch (Exception ex) { host.ShowToast("Spotify", "Couldn't do that", ex.Message, "", "info"); }
    }

    /// <summary>Saves to (or takes out of) Liked Songs or Your Library, says so, and brings the left side up to date.</summary>
    private async Task SaveAsync(SpEntry entry, bool save)
    {
        var host = _page.Host;
        if (!await _client.SetInLibraryAsync(entry.Uri, save, _cts.Token))
        {
            host.ShowToast("Spotify", "Couldn't do that", "Spotify didn't allow it.", "", "info");
            return;
        }
        bool song = entry.Kind is "track" or "episode";
        string where = song ? "Liked Songs" : "Your Library";
        host.ShowToast("Spotify", save ? (song ? "Added to Liked Songs" : entry.Kind == "artist" ? "Following" : "Added to Your Library")
            : (entry.Kind == "artist" ? "Unfollowed" : Loc.F("Removed from {0}", where)), entry.Name, "", "info");
        if (entry.Uri == _state?.Uri) { _liked = save; ShowLiked(); }
        if (!song) await LoadLibraryAsync();
    }

    private async Task AddToPlaylistAsync(SpEntry track)
    {
        var host = _page.Host;
        if (_playlists.Count == 0) _playlists = await _client.PlaylistsAsync(_cts.Token);
        // Only your own playlists take new songs.
        var mine = _me.Length > 0 ? _playlists.Where(p => p.Sub.EndsWith("·  " + _me, StringComparison.Ordinal)).ToList() : _playlists;
        if (mine.Count == 0) mine = _playlists;
        var options = mine.Take(14).Select(p => (p.Name, "\uE8D6")).Prepend(("New playlist", "\uE710")).ToArray();
        int choice = await host.AskWithIconsAsync("Add to playlist", track.Name, options);
        if (choice < 0) return;
        if (choice == 0) { await NewPlaylistAsync(track); return; }
        var playlist = mine[choice - 1];
        bool ok = await _client.AddToPlaylistAsync(playlist, track.Uri, _cts.Token);
        host.ShowToast("Spotify", ok ? Loc.F("Added to {0}", playlist.Name) : "Couldn't do that", ok ? track.Name : "Spotify only lets you add to playlists you made.", "", "info");
    }

    private async Task NewPlaylistAsync(SpEntry? first)
    {
        var host = _page.Host;
        var name = await host.PromptAsync("New playlist", "Give your playlist a name.", first?.Name ?? "", "Create");
        if (string.IsNullOrWhiteSpace(name)) return;
        var made = await _client.CreatePlaylistAsync(name.Trim(), _cts.Token);
        if (made == null) { host.ShowToast("Spotify", "Couldn't do that", "Spotify didn't make the playlist.", "", "info"); return; }
        if (first != null) await _client.AddToPlaylistAsync(made, first.Uri, _cts.Token);
        host.ShowToast("Spotify", "Playlist created", made.Name, "", "info");
        _libraryFilter = "playlists";
        await LoadLibraryAsync();
        if (first == null) Go(new Page("playlist", made));
    }

    // ---------------------------------------------------------------- playing

    private SpEntry? PlayingEntry() => _state is { Uri.Length: > 0 } st
        ? new SpEntry(st.Uri.Contains(":episode:") ? "episode" : "track", st.Uri, st.Title, st.Artist, st.ImageUrl, st.DurationMs, _nowArtistUri, _nowArtistName, _nowAlbumUri, _nowAlbumName)
        : null;

    private string _nowArtistUri = "", _nowArtistName = "", _nowAlbumUri = "", _nowAlbumName = "", _nowFor = "";

    /// <summary>Plays a song (from there on in the list it's in), or an album, playlist, artist or podcast from its start.</summary>
    private async Task PlayAsync(SpEntry? entry, IReadOnlyList<SpEntry>? among = null, string? context = null)
    {
        if (entry == null) return;
        await PlayHereAsync();
        if (entry.Kind is "track" or "episode")
        {
            if (context != null) await Do(c => c.PlayFromAsync(context, entry.Uri, _cts.Token), entry.Uri);
            else
            {
                var uris = (among ?? new[] { entry }).Select(e => e.Uri).ToList();
                int at = Math.Max(0, uris.IndexOf(entry.Uri));
                await Do(c => c.PlayTracksAsync(uris.Skip(at), _cts.Token), entry.Uri);
            }
        }
        else await Do(c => c.PlayContextAsync(entry.Uri, _cts.Token), entry.Uri);
    }

    private async Task RefreshAsync()
    {
        try { _state = await _client.StateAsync(_cts.Token); }
        catch (Exception) { return; }
        var st = _state;
        // While something plays, Spotify is asked every two seconds (the line between moves by itself); with nothing
        // playing there's little to miss, so every five.
        var pace = TimeSpan.FromSeconds(st?.IsPlaying == true ? 2 : 5);
        if (_poll.Interval != pace) _poll.Interval = pace;
        _barTitle.Text = st?.Title.Length > 0 ? st.Title : Loc.T("Nothing playing");
        _barArtist.Text = st == null ? Loc.T("Choose something to play") : st.Artist;
        SetIcon(_play, st?.IsPlaying == true ? "\uE769" : "\uE768", Black);
        SetIcon(_shuffle, "\uE8B1", st?.Shuffle == true ? Green : Grey);
        SetIcon(_repeat, st?.Repeat == "track" ? "\uE8ED" : "\uE8EE", st != null && st.Repeat != "off" ? Green : Grey);
        bool here = st != null && st.DeviceId.Length > 0 && st.DeviceId == SpotifyPlayer.DeviceId;
        _deviceText.Text = st?.Device.Length > 0 && !here ? st.Device : "";
        SetIcon(_deviceButton, "\uE7F4", _deviceText.Text.Length > 0 ? Green : Grey);
        SetIcon(_queueButton, "\uE8FD", _history.Count > 0 && _history[^1].Kind == "queue" ? Green : Grey);
        int volume = Math.Clamp(st?.Volume ?? 100, 0, 100);
        _volumeDone.Width = new GridLength(volume, GridUnitType.Star);
        _volumeLeft.Width = new GridLength(100 - volume, GridUnitType.Star);
        if (st != null) { _shownMs = st.ProgressMs; ShowProgress(st); }
        else { _time.Text = _length.Text = "0:00"; _seekDone.Width = new GridLength(0, GridUnitType.Star); _seekLeft.Width = new GridLength(1, GridUnitType.Star); }
        MarkPlaying();
        string uri = st?.Uri ?? "";
        if (uri != _likedFor)
        {
            _likedFor = uri;
            _liked = null;
            ShowLiked();
            if (uri.Length > 0) _ = Quiet(CheckLikedAsync(uri));
        }
        string url = st?.ImageUrl ?? "";
        if (url != _artUrl)
        {
            _artUrl = url;
            ImageSource? picture = null;
            try { picture = url.Length > 0 ? await ImageLoader.FromUrlAsync(url, 600, _cts.Token) : null; } catch (Exception) { }
            _barArt.Background = picture != null ? new ImageBrush(picture) { Stretch = Stretch.UniformToFill } : Lifted;
            _page.SetBackdrop(picture);
        }
    }

    /// <summary>Whether the song that's playing is liked, and where its album and artist are (for "Go to album").</summary>
    private async Task CheckLikedAsync(string uri)
    {
        var liked = await _client.InLibraryAsync(uri, _cts.Token);
        if (uri != _likedFor) return;
        _liked = liked;
        ShowLiked();
        if (_nowFor == uri) return;
        _nowFor = uri;
        _nowArtistUri = _nowArtistName = _nowAlbumUri = _nowAlbumName = "";
        if (await _client.EntryAsync(uri, _cts.Token) is { } full && uri == _likedFor)
            (_nowArtistUri, _nowArtistName, _nowAlbumUri, _nowAlbumName) = (full.ArtistUri, full.ArtistName, full.AlbumUri, full.AlbumName);
    }

    private void ShowLiked()
    {
        SetIcon(_like, _liked == true ? "\uEB52" : "\uEB51", _liked == true ? Green : Grey);
        _like.Visibility = _likedFor.Length > 0 ? Visibility.Visible : Visibility.Hidden;
    }

    private async Task ToggleLikeAsync()
    {
        if (PlayingEntry() is not { } now) return;
        try { await SaveAsync(now, _liked != true); }
        catch (Exception) { }
    }

    private void ShowProgress(SpotifyState st)
    {
        double done = st.DurationMs > 0 ? Math.Clamp(_shownMs / st.DurationMs, 0, 1) : 0;
        _seekDone.Width = new GridLength(done, GridUnitType.Star);
        _seekLeft.Width = new GridLength(1 - done, GridUnitType.Star);
        _time.Text = MusicUi.Clock(TimeSpan.FromMilliseconds(_shownMs));
        _length.Text = st.DurationMs > 0 ? MusicUi.Clock(TimeSpan.FromMilliseconds(st.DurationMs)) : "0:00";
    }

    private async Task SetVolumeAsync(int percent)
    {
        percent = Math.Clamp(percent, 0, 100);
        await Do(c => c.VolumeAsync(percent, _cts.Token));
    }

    private async Task TogglePlayAsync()
    {
        if (_state?.IsPlaying == true) await Do(c => c.PauseAsync(_cts.Token));
        else await Do(c => c.ResumeAsync(_cts.Token));
    }

    /// <summary>Runs a playback command and explains when it can't work (no device open, or no Premium).</summary>
    private async Task Do(Func<SpotifyClient, Task<string?>> command, string? openUri = null)
    {
        string? problem;
        try { problem = await command(_client); }
        catch (OperationCanceledException) { return; }
        catch (Exception ex) { problem = ex.Message; }
        if (problem == null)
        {
            await Task.Delay(350);
            await RefreshAsync();
            return;
        }
        var host = _page.Host;
        switch (problem)
        {
            case "nodevice" when host.Settings.SpotifyInLauncher && SpotifyPlayer.DeviceId == null:
                // Nothing playing anywhere: play right here, then try the command again.
                if (await PlayHereAsync())
                {
                    try { problem = await command(_client); } catch (Exception ex) { problem = ex.Message; }
                    if (problem == null) { await Task.Delay(350); await RefreshAsync(); }
                    else host.ShowToast("Spotify", "Couldn't do that", problem, "", "info");
                }
                break;
            case "nodevice":
                int choice = await host.AskWithIconsAsync("Nothing to play on",
                    "Spotify isn't open on any device. Open it on this PC (it starts in the background), or choose another device.",
                    ("Open Spotify on this PC", "\uE7F8"), ("Choose a device", "\uE7F4"));
                if (choice == 0) await StartLocalSpotifyAsync(openUri);
                else if (choice == 1) await ChooseDeviceAsync();
                break;
            case "premium":
                if (openUri != null && !openUri.StartsWith("squaredeck:", StringComparison.Ordinal)) { ProcessUtil.Open(openUri); break; }
                await host.AskAsync("Spotify Premium needed", "Spotify only lets other apps control playback for Premium accounts. You can still open songs in the Spotify app.", "OK");
                break;
            case "signin":
                _started = false;
                Show();
                break;
            default:
                host.ShowToast("Spotify", "Couldn't do that", problem, "", "info");
                break;
        }
    }

    /// <summary>Starts this PC's Spotify app and moves playback to it once it shows up.</summary>
    private async Task StartLocalSpotifyAsync(string? uri)
    {
        ProcessUtil.Open(uri ?? "spotify:");
        var host = _page.Host;
        await host.RunBusyAsync("Opening Spotify…", async () =>
        {
            for (int i = 0; i < 20; i++)
            {
                await Task.Delay(750);
                var devices = await _client.DevicesAsync(_cts.Token);
                var pc = devices.FirstOrDefault(d => d.Type.Equals("Computer", StringComparison.OrdinalIgnoreCase) && d.Name.Equals(Environment.MachineName, StringComparison.OrdinalIgnoreCase))
                         ?? devices.FirstOrDefault(d => d.Type.Equals("Computer", StringComparison.OrdinalIgnoreCase));
                if (pc != null) { await _client.TransferAsync(pc.Id, _cts.Token); return; }
            }
        });
        WindowActivator.BringToFront(host); // Spotify's window came forward; back to the launcher
        await RefreshAsync();
    }

    private async Task ChooseDeviceAsync()
    {
        var host = _page.Host;
        List<SpotifyDevice> devices;
        try { devices = await _client.DevicesAsync(_cts.Token); }
        catch (Exception) { devices = new(); }
        var options = devices.Select(d => (d.Name + (d.Active ? "  (playing)" : ""), d.Type switch
        {
            "Smartphone" => "\uE8EA", "Speaker" => "\uE7F5", "TV" => "\uE7F4", _ => "\uE7F8"
        })).Append(("Open Spotify on this PC", "\uE8A7")).ToArray();
        bool offerHere = host.Settings.SpotifyInLauncher && !devices.Any(d => d.Id == SpotifyPlayer.DeviceId);
        if (offerHere) options = options.Prepend(("SquareDeck (play here)", "\uE7FC")).ToArray();
        int choice = await host.AskWithIconsAsync("Play on", devices.Count == 0 && !offerHere ? "No Spotify devices are open right now." : null, options);
        if (choice < 0) return;
        if (offerHere)
        {
            if (choice == 0) { if (await PlayHereAsync()) { try { await _client.TransferAsync(SpotifyPlayer.DeviceId!, _cts.Token); } catch (Exception) { } await RefreshAsync(); } return; }
            choice--;
        }
        if (choice == devices.Count) { await StartLocalSpotifyAsync(null); return; }
        await Do(c => c.TransferAsync(devices[choice].Id, _cts.Token));
    }

    /// <summary>
    /// Makes SquareDeck itself the device the music plays on (when that's switched on): starts the built-in player if
    /// needed and moves playback to it. False, with the reason shown, if it can't.
    /// </summary>
    private async Task<bool> PlayHereAsync()
    {
        var host = _page.Host;
        if (!host.Settings.SpotifyInLauncher) return false;
        string? id = SpotifyPlayer.DeviceId;
        if (id == null)
        {
            await host.RunBusyAsync("Starting Spotify in SquareDeck…", async () => id = await SpotifyPlayer.EnsureStartedAsync(host, host.Settings));
        }
        if (id == null)
        {
            host.ShowToast("Spotify", "Couldn't play here", SpotifyPlayer.Problem ?? "Spotify's player didn't start.", "", "info");
            return false;
        }
        if (_state?.DeviceId != id)
        {
            try { await _client.TransferAsync(id, _cts.Token, play: false); } catch (Exception) { }
            await Task.Delay(400); // Spotify takes a moment to switch devices
        }
        return true;
    }

    /// <summary>Adding to the queue needs something to be playing somewhere: with nothing open, SquareDeck's own player is started.</summary>
    private async Task PlayHereIfNothingAsync()
    {
        if (_state == null || _state.DeviceId.Length == 0) await PlayHereAsync();
    }

    // ---------------------------------------------------------------- the controller

    public bool OnAction(NavAction action)
    {
        if (_app.Visibility != Visibility.Visible) return false;
        var focused = Keyboard.FocusedElement;
        switch (action)
        {
            case NavAction.X: _ = SearchAsync(ask: true); return true;
            case NavAction.Y:
                if (focused is Button { Tag: SpEntry entry } && entry.Uri != LikedUri) _ = MenuAsync(entry);
                else _ = TogglePlayAsync();
                return true;
            case NavAction.LB: _ = Do(c => c.PreviousAsync(_cts.Token)); return true;
            case NavAction.RB: _ = Do(c => c.NextAsync(_cts.Token)); return true;
            // On the progress line, left and right move through the song.
            case NavAction.Left or NavAction.Right when ReferenceEquals(focused, _seek):
                if (_state is { DurationMs: > 0 } st)
                {
                    _shownMs = Math.Clamp(_shownMs + (action == NavAction.Left ? -10000 : 10000), 0, st.DurationMs);
                    ShowProgress(st);
                    _ = Do(c => c.SeekAsync((int)_shownMs, _cts.Token));
                }
                return true;
            case NavAction.Back: return Back();
        }
        return false;
    }

    public void Stop()
    {
        _poll.Stop();
        _tick.Stop();
        _cts.Cancel();
    }
}
