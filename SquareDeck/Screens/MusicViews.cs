using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Threading;
using SquareDeck.Services;

namespace SquareDeck.Screens;

/// <summary>Bits shared by the Music page's "My music" and "Spotify" tabs.</summary>
internal static class MusicUi
{
    public static Button Control(string glyph, string tip, Action click, double size = 54, bool primary = false)
    {
        var text = new TextBlock { Text = glyph, FontFamily = Ui.IconFont, FontSize = size * 0.38, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        var face = new Border { Width = size, Height = size, CornerRadius = new CornerRadius(size / 2), Child = text };
        if (primary)
        {
            face.SetResourceReference(Border.BackgroundProperty, "AccentBrush");
            text.SetResourceReference(TextBlock.ForegroundProperty, "BgBrush");
        }
        else
        {
            face.SetResourceReference(Border.BackgroundProperty, "CircleBrush");
            text.SetResourceReference(TextBlock.ForegroundProperty, "FgBrush");
        }
        var b = Ui.Tile(face);
        b.ToolTip = tip;
        b.Margin = new Thickness(-2);
        b.Click += (_, _) => click();
        return b;
    }

    public static void SetGlyph(Button b, string glyph, bool on = false)
    {
        if (b.Content is Border { Child: TextBlock t } face)
        {
            t.Text = glyph;
            face.Opacity = 1;
            if (on) t.SetResourceReference(TextBlock.ForegroundProperty, "AccentBrush");
            else if (face.Background is not SolidColorBrush s || !ReferenceEquals(s, face.TryFindResource("AccentBrush"))) t.SetResourceReference(TextBlock.ForegroundProperty, "FgBrush");
        }
    }

    /// <summary>A chip in a row of choices (Songs / Albums / Artists, Playlists / Liked songs...).</summary>
    public static Button Chip(string text, bool selected, Action click)
    {
        var label = Ui.Text(text, 15, selected ? "BgBrush" : "FgBrush", bold: selected);
        var face = new Border { CornerRadius = new CornerRadius(16), Padding = new Thickness(16, 7, 16, 7), Child = label };
        face.SetResourceReference(Border.BackgroundProperty, selected ? "AccentBrush" : "CircleBrush");
        var b = Ui.Tile(face);
        b.Margin = new Thickness(-4, -4, 2, -4);
        b.Click += (_, _) => click();
        return b;
    }

    public static string Clock(TimeSpan t) => t.TotalHours >= 1 ? t.ToString(@"h\:mm\:ss") : t.ToString(@"m\:ss");

    /// <summary>The square artwork box with a music note until there's a picture.</summary>
    /// <summary>The album cover with the song's title and artist beside it.</summary>
    public static Grid NowPlayingHeader(Image art, TextBlock title, TextBlock artist)
    {
        var grid = new Grid { Margin = new Thickness(0, 0, 0, 4) };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        var box = ArtBox(art, 150);
        box.VerticalAlignment = VerticalAlignment.Top;
        grid.Children.Add(box);
        var text = new StackPanel { Margin = new Thickness(18, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
        title.FontSize = 22;
        title.Margin = new Thickness(0, 0, 0, 4);
        title.TextWrapping = TextWrapping.Wrap;
        title.TextTrimming = TextTrimming.CharacterEllipsis;
        title.MaxHeight = 62; // two lines
        artist.TextWrapping = TextWrapping.Wrap;
        artist.TextTrimming = TextTrimming.CharacterEllipsis;
        artist.MaxHeight = 46;
        text.Children.Add(title);
        text.Children.Add(artist);
        Grid.SetColumn(text, 1);
        grid.Children.Add(text);
        return grid;
    }

    /// <summary>The player column: scrolls if larger text makes it taller than the page.</summary>
    public static ScrollViewer Column(StackPanel content) => new()
    {
        VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
        PanningMode = PanningMode.VerticalOnly, Focusable = false, Content = content
    };

    public static Border ArtBox(Image image, double size)
    {
        var grid = new Grid();
        var note = Ui.Glyph("\uE8D6", size * 0.3, "SubtleBrush");
        note.HorizontalAlignment = HorizontalAlignment.Center;
        note.VerticalAlignment = VerticalAlignment.Center;
        grid.Children.Add(note);
        grid.Children.Add(image);
        var box = new Border
        {
            Width = size, Height = size, CornerRadius = new CornerRadius(16), ClipToBounds = true, Child = grid,
            Effect = new System.Windows.Media.Effects.DropShadowEffect { BlurRadius = 30, ShadowDepth = 6, Opacity = 0.45 }
        };
        box.SetResourceReference(Border.BackgroundProperty, "TileBrush");
        grid.Clip = new RectangleGeometry(new Rect(0, 0, size, size), 16, 16);
        return box;
    }
}

/// <summary>
/// "My music": a player for a folder of songs. Now playing on the left (art, progress, controls, volume, what's
/// next); the library on the right as songs, albums or artists.
/// </summary>
public sealed class LocalMusicView : Grid
{
    private readonly Screen _page;
    private readonly Image _art = new() { Stretch = Stretch.UniformToFill };
    private readonly TextBlock _title = Ui.Text("Nothing playing", 26, "FgBrush", bold: true);
    private readonly TextBlock _artist = Ui.Text("", 17, "SubtleBrush");
    private readonly Slider _seek = new() { Minimum = 0, Maximum = 1, Focusable = true, IsMoveToPointEnabled = true };
    private readonly TextBlock _time = Ui.Text("", 14, "SubtleBrush"), _length = Ui.Text("", 14, "SubtleBrush");
    private readonly Button _play, _shuffle, _repeat;
    private readonly StackPanel _list = new();
    private readonly StackPanel _chips = new() { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 10) };
    private readonly TextBlock _folder = Ui.Text("", 14, "SubtleBrush");
    private readonly TextBlock _upNext = Ui.Text("", 14, "SubtleBrush");
    private readonly DispatcherTimer _clock = new() { Interval = TimeSpan.FromMilliseconds(500) };
    private string _view = "songs";          // songs, albums, artists
    private string? _filterAlbum, _filterArtist;
    private bool _seeking;
    private string _artKey = "";

    public LocalMusicView(Screen page)
    {
        _page = page;
        ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(420) });
        ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

        // ---- now playing
        var left = new StackPanel { Margin = new Thickness(0, 0, 30, 0) };
        // Cover and title side by side, so the player controls below still fit on the page.
        left.Children.Add(MusicUi.NowPlayingHeader(_art, _title, _artist));
        _seek.Margin = new Thickness(0, 14, 0, 0);
        _seek.PreviewMouseDown += (_, _) => _seeking = true;
        _seek.PreviewMouseUp += (_, _) => { _seeking = false; LocalMusic.Seek(TimeSpan.FromSeconds(_seek.Value)); };
        _seek.KeyUp += (_, _) => LocalMusic.Seek(TimeSpan.FromSeconds(_seek.Value));
        _seek.SmallChange = 5;
        _seek.LargeChange = 15;
        left.Children.Add(_seek);
        var times = new DockPanel();
        DockPanel.SetDock(_length, Dock.Right);
        times.Children.Add(_length);
        times.Children.Add(_time);
        left.Children.Add(times);

        var controls = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(-6, 12, 0, 0) };
        _shuffle = MusicUi.Control("\uE8B1", "Shuffle", LocalMusic.ToggleShuffle, 46);
        controls.Children.Add(_shuffle);
        controls.Children.Add(MusicUi.Control("\uE892", "Previous", LocalMusic.Previous));
        _play = MusicUi.Control("\uE768", "Play or pause", Play, 66, primary: true);
        controls.Children.Add(_play);
        controls.Children.Add(MusicUi.Control("\uE893", "Next", LocalMusic.Next));
        _repeat = MusicUi.Control("\uE8EE", "Repeat", LocalMusic.CycleRepeat, 46);
        controls.Children.Add(_repeat);
        left.Children.Add(controls);

        left.Children.Add(Ui.SliderRow("Volume", "\uE767", out var volume, out var volumeText));
        volume.Value = page.Host?.Settings.LocalVolume ?? 80;
        volumeText.Text = (int)volume.Value + "%";
        volume.ValueChanged += (_, e) => { LocalMusic.SetVolume((int)e.NewValue); volumeText.Text = (int)e.NewValue + "%"; };
        _upNext.Margin = new Thickness(4, 12, 0, 0);
        _upNext.TextWrapping = TextWrapping.Wrap;
        left.Children.Add(_upNext);
        Children.Add(MusicUi.Column(left));

        // ---- library
        var right = new DockPanel();
        var top = new DockPanel { Margin = new Thickness(0, 0, 0, 6) };
        var choose = Ui.PanelButton("Choose folder");
        choose.Click += (_, _) => _ = ChooseFolderAsync();
        DockPanel.SetDock(choose, Dock.Right);
        top.Children.Add(choose);
        var refresh = Ui.PanelButton("Refresh");
        refresh.Margin = new Thickness(0, 0, 8, 0);
        refresh.Click += (_, _) => _ = ScanAsync();
        DockPanel.SetDock(refresh, Dock.Right);
        top.Children.Add(refresh);
        _folder.VerticalAlignment = VerticalAlignment.Center;
        _folder.TextTrimming = TextTrimming.CharacterEllipsis;
        top.Children.Add(_folder);
        DockPanel.SetDock(top, Dock.Top);
        right.Children.Add(top);
        DockPanel.SetDock(_chips, Dock.Top);
        right.Children.Add(_chips);
        right.Children.Add(new ScrollViewer
        {
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto, PanningMode = PanningMode.VerticalOnly, Focusable = false, Content = _list
        });
        SetColumn(right, 1);
        Children.Add(right);

        _clock.Tick += (_, _) => ShowProgress();
        Ui.PauseWhileHidden(this, _clock);
        Loaded += (_, _) =>
        {
            LocalMusic.StateChanged += ShowState;
            LocalMusic.LibraryChanged += BuildList;
            _clock.Start();
            ShowState();
            BuildList();
            if (LocalMusic.Tracks.Count == 0 && (_page.Host?.Settings.MusicFolder.Length ?? 0) > 0) _ = ScanAsync();
        };
        Unloaded += (_, _) =>
        {
            LocalMusic.StateChanged -= ShowState;
            LocalMusic.LibraryChanged -= BuildList;
            _clock.Stop();
        };
    }

    public void Play() => LocalMusic.TogglePlay();

    public UIElement? FirstFocus => _play;

    private async Task ScanAsync()
    {
        _folder.Text = "Reading your music…";
        await LocalMusic.ScanAsync();
    }

    private async Task ChooseFolderAsync()
    {
        var host = _page.Host;
        string music = Environment.GetFolderPath(Environment.SpecialFolder.MyMusic);
        int choice = await host.AskWithIconsAsync("Music folder", "Songs in this folder and the folders inside it are played here.",
            ("Music (" + music + ")", "\uE8D6"), ("Choose another folder…", "\uE8B7"));
        string? folder = choice switch
        {
            0 => music,
            1 => await host.PickFolderAsync("Choose your music folder"),
            _ => null
        };
        if (string.IsNullOrEmpty(folder)) return;
        host.Settings.MusicFolder = folder;
        host.Settings.Save();
        _filterAlbum = _filterArtist = null;
        _view = "songs";
        await ScanAsync();
    }

    private void ShowState()
    {
        var t = LocalMusic.Current;
        _title.Text = t?.Title ?? "Nothing playing";
        _artist.Text = t == null ? (LocalMusic.Tracks.Count > 0 ? "Choose a song, or press Play to start from the top." : "")
                                 : t.Artist + (t.Album.Length > 0 ? "  ·  " + t.Album : "");
        MusicUi.SetGlyph(_play, LocalMusic.IsPlaying ? "\uE769" : "\uE768");
        MusicUi.SetGlyph(_shuffle, "\uE8B1", LocalMusic.Shuffle);
        MusicUi.SetGlyph(_repeat, LocalMusic.Repeat == "one" ? "\uE8ED" : "\uE8EE", LocalMusic.Repeat != "off");
        var next = LocalMusic.UpNext(3).ToList();
        _upNext.Text = next.Count == 0 ? "" : "Up next:  " + string.Join("   ·   ", next.Select(n => n.Title));
        if (t != null && t.Path != _artKey)
        {
            _artKey = t.Path;
            _ = LoadArtAsync(t);
        }
        HighlightPlaying();
        ShowProgress();
    }

    private async Task LoadArtAsync(LocalTrack t)
    {
        var bytes = await LocalMusic.ArtAsync(t);
        if (_artKey != t.Path) return;
        _art.Source = bytes != null ? ImageLoader.FromBytes(bytes, 600) : null;
        _page.SetBackdrop(_art.Source);
    }

    private void ShowProgress()
    {
        var length = LocalMusic.Length;
        var position = LocalMusic.Position;
        _time.Text = LocalMusic.Current == null ? "" : MusicUi.Clock(position);
        _length.Text = length > TimeSpan.Zero ? MusicUi.Clock(length) : "";
        if (_seeking || _seek.IsKeyboardFocused) return;
        _seek.Maximum = Math.Max(1, length.TotalSeconds);
        _seek.Value = Math.Min(_seek.Maximum, position.TotalSeconds);
    }

    // ---------------------------------------------------------------- the library

    private void BuildList()
    {
        var s = _page.Host?.Settings;
        string folder = s?.MusicFolder ?? "";
        var tracks = LocalMusic.Tracks;
        _folder.Text = folder.Length == 0 ? "No music folder chosen yet"
            : LocalMusic.Scanning ? "Reading your music…"
            : $"{tracks.Count} songs  ·  {folder}";

        _chips.Children.Clear();
        foreach (var (id, name) in new[] { ("songs", "Songs"), ("albums", "Albums"), ("artists", "Artists") })
        {
            string v = id;
            _chips.Children.Add(MusicUi.Chip(name, _view == id && _filterAlbum == null && _filterArtist == null, () =>
            {
                _view = v;
                _filterAlbum = _filterArtist = null;
                BuildList();
            }));
        }
        if (_filterAlbum != null || _filterArtist != null)
            _chips.Children.Add(MusicUi.Chip("‹  " + (_filterAlbum ?? _filterArtist), true, () => { _filterAlbum = _filterArtist = null; BuildList(); }));

        _list.Children.Clear();
        if (folder.Length == 0 || (tracks.Count == 0 && !LocalMusic.Scanning))
        {
            var note = Ui.Text(folder.Length == 0
                ? "Choose the folder your songs are in (MP3, M4A, AAC, WMA, WAV or FLAC). Folders inside it are included."
                : "No songs found in this folder.", 17, "SubtleBrush");
            note.TextWrapping = TextWrapping.Wrap;
            note.Margin = new Thickness(6, 20, 0, 0);
            _list.Children.Add(note);
            return;
        }

        if (_view == "albums" && _filterAlbum == null)
        {
            foreach (var album in tracks.GroupBy(t => (t.Album, t.Artist)).OrderBy(g => g.Key.Album, StringComparer.CurrentCultureIgnoreCase).Take(400))
            {
                var key = album.Key;
                AddRow(key.Album.Length > 0 ? key.Album : "Unknown album", $"{album.Count()} songs", "\uE93C", key.Artist,
                    () => { _filterAlbum = key.Album; _filterArtist = null; BuildList(); });
            }
            Ui.GroupRows(_list);
            return;
        }
        if (_view == "artists" && _filterArtist == null)
        {
            foreach (var artist in tracks.GroupBy(t => t.Artist).OrderBy(g => g.Key, StringComparer.CurrentCultureIgnoreCase).Take(400))
            {
                string name = artist.Key;
                AddRow(name, $"{artist.Count()} songs", "\uE77B", null, () => { _filterArtist = name; _filterAlbum = null; BuildList(); });
            }
            Ui.GroupRows(_list);
            return;
        }

        var songs = tracks.Where(t => (_filterAlbum == null || t.Album == _filterAlbum) && (_filterArtist == null || t.Artist == _filterArtist)).ToList();
        if (songs.Count > 1)
        {
            AddRow("Play all", songs.Count + " songs", "\uE768", null, () => LocalMusic.PlayList(songs, 0));
            AddRow("Shuffle all", null, "\uE8B1", null, () =>
            {
                if (!LocalMusic.Shuffle) LocalMusic.ToggleShuffle();
                LocalMusic.PlayList(songs, new Random().Next(songs.Count));
            });
        }
        const int Shown = 400;
        for (int i = 0; i < Math.Min(Shown, songs.Count); i++)
        {
            int index = i;
            var t = songs[i];
            var row = AddRow(t.Title, t.Duration, "\uE8D6", t.Artist + (t.Album.Length > 0 ? "  ·  " + t.Album : ""), () => LocalMusic.PlayList(songs, index));
            row.DataContext = t.Path;
        }
        if (songs.Count > Shown)
        {
            var more = Ui.Text($"Showing {Shown} of {songs.Count} songs. Choose an album or artist to see the rest.", 14, "SubtleBrush");
            more.Margin = new Thickness(6, 10, 0, 0);
            _list.Children.Add(more);
        }
        Ui.GroupRows(_list);
        HighlightPlaying();
    }

    private Button AddRow(string label, string? value, string glyph, string? subtitle, Action click)
    {
        var row = Ui.Row(label, value, glyph, subtitle: subtitle);
        row.FontSize = 17;
        row.Click += (_, _) => click();
        _list.Children.Add(row);
        return row;
    }

    /// <summary>The song that's playing is marked in the list.</summary>
    private void HighlightPlaying()
    {
        string? playing = LocalMusic.Current?.Path;
        foreach (var b in _list.Children.OfType<Button>())
            b.Tag = b.DataContext is string path && path == playing ? "selected" : null;
    }

    /// <summary>The page's controller shortcuts.</summary>
    public bool OnAction(NavAction action)
    {
        switch (action)
        {
            case NavAction.X: LocalMusic.TogglePlay(); return true;
            case NavAction.LB: LocalMusic.Previous(); return true;
            case NavAction.RB: LocalMusic.Next(); return true;
            case NavAction.Y: _ = ChooseFolderAsync(); return true;
        }
        return false;
    }
}
