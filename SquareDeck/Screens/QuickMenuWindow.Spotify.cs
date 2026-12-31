using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using SquareDeck.Services;

namespace SquareDeck.Screens;

/// <summary>
/// The menu's Spotify tab, after Device: what's playing with its controls and volume, and your playlists, saved albums,
/// recently played and top songs to play from, all without leaving the game. It uses the same Spotify sign-in and the
/// same built-in player as SquareDeck's own Spotify page, so the music comes out of SquareDeck with no Spotify app
/// needed. On from the start; Settings > In-game menu and widget (or Device > This menu) takes it out.
/// </summary>
public sealed partial class QuickMenuWindow
{
    private const int DeviceTab = 4, SpotifyTab = 5;
    private static readonly SpEntry LikedSongs = new("liked", "squaredeck:liked", "Liked Songs", "Your library", "");

    private SpotifyClient? _sp;
    private SpotifyState? _spState;
    private DateTime _spAt, _spAsked;
    private bool _spAsking, _spDoing;
    private string _spShelf = "playlists";
    private SpEntry? _spOpen;           // the playlist or album that's open, null on the shelves
    private int _spVersion, _spVolumeTurn;
    private int? _spVolume;
    private bool? _spLiked;
    private string _spLikedFor = "";
    private readonly Dictionary<string, (List<SpEntry> List, DateTime At, bool Failed)> _spLists = new();
    private readonly HashSet<string> _spLoading = new();
    private readonly Dictionary<string, ImageSource> _spPictures = new();

    private SpotifyClient Sp => _sp ??= new SpotifyClient(_host.Settings);

    /// <summary>The tabs as Settings has them: the Spotify one can be off.</summary>
    private void SetTabs()
    {
        bool want = _host.Settings.QuickMenuSpotify, have = _tabs.Count > SpotifyTab;
        if (want && !have) _tabs.Add(("Spotify", "\uE8D6"));
        else if (!want && have) _tabs.RemoveAt(SpotifyTab);
        _spOpen = null; // every time, the shelves first
    }

    /// <summary>What changes this tab's layout.</summary>
    private string SpShape() => _tab == SpotifyTab ? $"{_spVersion}" : "";

    private void SpRedraw(bool keepFocus = true)
    {
        _spVersion++;
        if (IsOpen && !_closing && _tab == SpotifyTab) BuildTab(keepFocus);
    }

    /// <summary>B in an open playlist goes back to the shelves (true); on the shelves it closes the menu as always.</summary>
    private bool SpBack()
    {
        if (_tab != SpotifyTab || _spOpen == null) return false;
        _spOpen = null;
        Sound(UiSound.Back); _host.QuickMenuRumble("back");
        SpRedraw(keepFocus: false);
        _scroll.ScrollToTop();
        return true;
    }

    // ---------------------------------------------------------------- the tab

    private void BuildSpotify()
    {
        if (!Sp.IsSignedIn || Sp.NeedsNewSignIn)
        {
            Header("Spotify");
            NoteText(Sp.IsSignedIn
                ? "Spotify needs you to sign in once more before it can play here. It's done on SquareDeck's Spotify page."
                : "Sign in to Spotify once on SquareDeck's Spotify page, and your playlists and songs are here while you play. Needs Spotify Premium.");
            Row(72, MakeCell("\uE8D6", "Sign in to Spotify", SpOpenPage, bar: true, primary: true, tip: "Opens SquareDeck's Spotify page. The game stays running."));
            NoteText("Don't use Spotify? Take this tab out in Settings > In-game menu and widget.");
            return;
        }

        if (_spOpen == null) BuildSpotifyPlayer();

        if (_spOpen is { } open)
        {
            var songs = SpList(open.Uri);
            Row(56, MakeCell("\uE72B", "Back", () => SpBack(), bar: true, tip: "Back to your music. B does the same."));
            Header(Trim(open.Name, 40), songs is { Count: > 0 } ? Loc.F("{0} songs", songs.Count) : null);
            if (SpMissing(open.Uri, songs, "Nothing to play in here.")) return;
            Row(64, MakeCell("\uE768", "Play", () => _ = SpPlayListAsync(open, songs!, shuffle: false), bar: true, primary: true),
                    MakeCell("\uE8B1", "Shuffle", () => _ = SpPlayListAsync(open, songs!, shuffle: true), bar: true));
            foreach (var song in songs!.Take(60)) SpSong(song, () => SpPlaySongAsync(song, songs!, open.Kind == "liked" ? null : open.Uri));
            if (songs!.Count > 60) NoteText("The first 60 are shown; Play and Shuffle play them all.");
            return;
        }

        // The shelves.
        Header("Your music");
        (string Id, string Name, string Glyph)[] shelves = { ("playlists", "Playlists", "\uE8FD"), ("albums", "Albums", "\uE93C"), ("recent", "Recent", "\uE81C"), ("top", "Top songs", "\uE735") };
        Row(74, shelves.Select(s => MakeCell(s.Glyph, s.Name, () =>
        {
            if (_spShelf == s.Id) return;
            _spShelf = s.Id;
            SpRedraw();
        }, on: () => _spShelf == s.Id ? true : null)).ToArray());

        var list = SpList(_spShelf);
        bool cards = _spShelf is "playlists" or "albums";
        if (_spShelf == "playlists")
        {
            // Liked Songs is always there, first, while the rest load.
            var all = new List<SpEntry> { LikedSongs };
            if (list != null) all.AddRange(list);
            Rows(all.Take(48).Select(SpCard), 3, 146);
            if (list == null || _spLists["playlists"].Failed) SpMissing("playlists", list, "");
        }
        else if (!SpMissing(_spShelf, list, _spShelf == "albums" ? "Albums you save on Spotify show here." : "Nothing here yet. Play something first."))
        {
            if (cards) Rows(list!.Take(48).Select(SpCard), 3, 146);
            else foreach (var song in list!.Take(40)) SpSong(song, () => SpPlaySongAsync(song, list!, null));
        }

        Header("More");
        Row(64, MakeCell("\uE721", "Search in SquareDeck", SpOpenPage, bar: true, tip: "Opens SquareDeck's Spotify page, with search, artists and podcasts. The game stays running."));
    }

    /// <summary>What's playing: the picture, the song with a line that moves, the buttons and Spotify's own volume.</summary>
    private void BuildSpotifyPlayer()
    {
        var art = new Border { Width = 84, Height = 84, CornerRadius = new CornerRadius(14), Margin = new Thickness(0, 0, 16, 0) };
        var none = Glyph("\uE8D6", 30);
        none.HorizontalAlignment = HorizontalAlignment.Center;
        none.Foreground = Solid(_subtle);
        art.Child = none;
        var title = Label("", 18, bold: true);
        title.TextTrimming = TextTrimming.CharacterEllipsis;
        var artist = Label("", 13);
        artist.Foreground = Solid(_subtle);
        artist.TextTrimming = TextTrimming.CharacterEllipsis;
        Loc.SetKeep(title, true); // names are never translated
        Loc.SetKeep(artist, true);
        var track = new Border { Height = 5, CornerRadius = new CornerRadius(2.5), Background = Solid(_off) };
        var fill = new Border { Height = 5, CornerRadius = new CornerRadius(2.5), Background = Solid(_accent), HorizontalAlignment = HorizontalAlignment.Left, Width = 0 };
        var line = new Grid { Margin = new Thickness(0, 12, 0, 0) };
        line.Children.Add(track);
        line.Children.Add(fill);
        var words = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        words.Children.Add(title);
        words.Children.Add(artist);
        words.Children.Add(line);
        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        Grid.SetColumn(words, 1);
        grid.Children.Add(art);
        grid.Children.Add(words);
        var card = new Border { Child = grid, CornerRadius = new CornerRadius(22), Padding = new Thickness(16), Margin = new Thickness(0, 0, 0, 12), Background = Solid(_card), BorderBrush = Solid(_line), BorderThickness = new Thickness(1) };

        string shown = "?";
        void Song()
        {
            var st = _spState;
            bool any = st?.Title.Length > 0;
            title.Text = any ? st!.Title : Loc.T("Nothing playing");
            bool here = any && st!.DeviceId.Length > 0 && st.DeviceId == SpotifyPlayer.DeviceId;
            artist.Text = !any ? Loc.T("Choose something to play") : here || st!.Device.Length == 0 ? st!.Artist : st.Artist + "  \u00B7  " + st.Device;
            double part = any && st!.DurationMs > 0 ? Math.Clamp((st.ProgressMs + (st.IsPlaying ? (DateTime.UtcNow - _spAt).TotalMilliseconds : 0)) / st.DurationMs, 0, 1) : 0;
            fill.Width = Math.Max(0, track.ActualWidth * part);
            string url = st?.ImageUrl ?? "";
            if (url == shown) return;
            shown = url;
            art.Background = Solid(_off);
            none.Visibility = Visibility.Visible;
            if (url.Length > 0) SpPicture(url, p => { if (shown == url) { art.Background = new ImageBrush(p) { Stretch = Stretch.UniformToFill }; none.Visibility = Visibility.Collapsed; } });
        }
        track.SizeChanged += (_, _) => Song();
        Song();
        _list.Add(new Static(card, Song));

        Func<string?> nothing = () => _spState?.Title.Length > 0 ? null : "Choose something to play first";
        var play = MakeCell("\uE768", "Play", () => _ = SpToggleAsync(), blocked: nothing, primary: true, weight: 1.3);
        play.Face = () => _spState?.IsPlaying == true ? ("\uE769", "Pause") : ("\uE768", "Play");
        Row(70, MakeCell("\uE892", "Previous", () => _ = SpDoAsync(c => c.PreviousAsync(default)), blocked: nothing),
                play,
                MakeCell("\uE893", "Next", () => _ = SpDoAsync(c => c.NextAsync(default)), blocked: nothing));
        var repeat = MakeCell("\uE8EE", "Repeat", () => _ = SpRepeatAsync(), on: () => _spState is { } r ? r.Repeat != "off" : null, blocked: nothing,
            tip: "Off, the whole list, or this one song.");
        repeat.Face = () => _spState?.Repeat == "track" ? ("\uE8ED", "Repeat song") : ("\uE8EE", "Repeat");
        var like = MakeCell("\uEB51", "Like", () => _ = SpLikeAsync(), on: () => _spLiked, blocked: nothing, tip: "Adds the song to your Liked Songs, or takes it out.");
        like.Face = () => _spLiked == true ? ("\uEB52", "Liked") : ("\uEB51", "Like");
        Row(70, MakeCell("\uE8B1", "Shuffle", () => _ = SpShuffleAsync(), on: () => _spState?.Shuffle, blocked: nothing), repeat, like);
        _list.Add(new SliderRow(this, "\uE767", "Spotify volume", 0, 100, 5, () => _spVolume ?? (_spState?.Volume >= 0 ? _spState.Volume : 0), SpVolume,
            v => _spVolume != null || _spState?.Volume >= 0 ? v + "%" : "\u2013",
            tip: "Only the music: the game stays as loud as it is."));
    }

    /// <summary>A playlist or album: its picture with the name under it.</summary>
    private Cell SpCard(SpEntry entry)
    {
        bool liked = entry.Kind == "liked";
        var cell = MakeCell("\uE8D6", entry.Name, () => { _spOpen = entry; SpRedraw(keepFocus: false); _scroll.ScrollToTop(); }, tip: liked || entry.Sub.Length == 0 ? "Opens it, to play or shuffle." : entry.Sub);
        cell.Label.FontSize = 12;
        cell.Label.Margin = new Thickness(0, 7, 0, 0);
        if (!liked) Loc.SetKeep(cell.Label, true);
        cell.Glyph.Visibility = Visibility.Collapsed;
        if (cell.Box.Child is Grid holder && holder.Children.Count > 0 && holder.Children[0] is StackPanel stack)
            stack.Children.Insert(0, SpCover(entry.Image, 84, 12, liked ? "\uEB52" : "\uE8D6"));
        return cell;
    }

    /// <summary>A song: its picture, name and artist, lit while it's the one playing.</summary>
    private void SpSong(SpEntry song, Func<Task> play)
    {
        var cell = MakeCell("\uE8D6", song.Name, () => _ = play(), text: () => song.Sub, on: () => _spState?.Uri == song.Uri ? true : null, bar: true, tip: "Plays it, and the ones after it.");
        cell.Label.TextWrapping = TextWrapping.NoWrap;
        Loc.SetKeep(cell.Label, true);
        Loc.SetKeep(cell.Value, true);
        if (song.Image.Length > 0 && cell.Box.Child is Grid holder && holder.Children[0] is Grid grid)
        {
            cell.Glyph.Visibility = Visibility.Collapsed;
            grid.Margin = new Thickness(9, 0, 22, 0);
            var cover = SpCover(song.Image, 44, 8, "\uE8D6");
            cover.Margin = new Thickness(0, 0, 12, 0);
            grid.Children.Add(cover); // the first column, where the icon was
        }
        _list.Add(new CellRow(this, new[] { cell }, 62));
    }

    private Border SpCover(string url, double size, double radius, string glyph)
    {
        var cover = new Border { Width = size, Height = size, CornerRadius = new CornerRadius(radius), Background = Solid(_off), HorizontalAlignment = HorizontalAlignment.Center };
        var sign = Glyph(glyph, size * 0.36);
        sign.HorizontalAlignment = HorizontalAlignment.Center;
        sign.Foreground = Solid(_accent);
        cover.Child = sign;
        if (url.Length > 0) SpPicture(url, p => { cover.Child = null; cover.Background = new ImageBrush(p) { Stretch = Stretch.UniformToFill }; });
        return cover;
    }

    private async void SpPicture(string url, Action<ImageSource> show)
    {
        if (_spPictures.TryGetValue(url, out var had)) { show(had); return; }
        try
        {
            if (await ImageLoader.FromUrlAsync(url, 180) is not { } picture) return;
            if (_spPictures.Count > 150) _spPictures.Clear();
            _spPictures[url] = picture;
            show(picture);
        }
        catch (Exception) { }
    }

    // ---------------------------------------------------------------- lists

    /// <summary>A list as it was last read (null while it's still coming); one that's missing or old is asked for.</summary>
    private List<SpEntry>? SpList(string id)
    {
        bool have = _spLists.TryGetValue(id, out var kept);
        if ((!have || DateTime.UtcNow - kept.At > TimeSpan.FromMinutes(kept.Failed ? 0.25 : id == "recent" ? 1 : 5)) && _spLoading.Add(id)) _ = SpLoadAsync(id, _spOpen);
        return have ? kept.List : null;
    }

    private async Task SpLoadAsync(string id, SpEntry? open)
    {
        List<SpEntry> list = new();
        bool failed = false;
        try
        {
            list = id switch
            {
                "playlists" => await Sp.PlaylistsAsync(default),
                "albums" => await Sp.SavedAlbumsAsync(default),
                "recent" => await Sp.RecentTracksAsync(default),
                "top" => await Sp.TopTracksAsync(default),
                "squaredeck:liked" => await Sp.LikedTracksAsync(default),
                _ when open == null => new(),
                _ => open.Kind == "album" ? await Sp.AlbumTracksAsync(open, default) : await Sp.PlaylistTracksAsync(open, default),
            };
        }
        catch (Exception) { failed = true; }
        await Dispatcher.InvokeAsync(() =>
        {
            _spLoading.Remove(id);
            bool had = _spLists.TryGetValue(id, out var old);
            if (failed && had && old.List.Count > 0) list = old.List; // the old list is better than none
            bool same = had && old.Failed == failed && old.List.Select(e => e.Uri).SequenceEqual(list.Select(e => e.Uri));
            if (_spLists.Count > 30) _spLists.Clear();
            _spLists[id] = (list, DateTime.UtcNow, failed);
            if (!same && (id == _spShelf && _spOpen == null || id == _spOpen?.Uri)) SpRedraw();
        });
    }

    /// <summary>Says why there's nothing to list (true), when there isn't.</summary>
    private bool SpMissing(string id, List<SpEntry>? list, string empty)
    {
        if (list is { Count: > 0 }) return false;
        if (list == null) NoteText("Loading\u2026");
        else if (_spLists[id].Failed)
        {
            NoteText("Spotify didn't answer. Check the internet connection.");
            Row(60, MakeCell("\uE72C", "Try again", () => { _spLists.Remove(id); SpRedraw(); }, bar: true));
        }
        else if (empty.Length > 0) NoteText(empty);
        return true;
    }

    // ---------------------------------------------------------------- what's playing

    /// <summary>Every second while the menu is open: Spotify is asked every three seconds while something plays, else every six.</summary>
    private void SpTick()
    {
        if (_tab != SpotifyTab || _spAsking || _spDoing) return;
        if (DateTime.UtcNow - _spAsked < TimeSpan.FromSeconds(_spState?.IsPlaying == true ? 3 : 6)) return;
        _ = SpReadAsync();
    }

    private async Task SpReadAsync()
    {
        if (_spAsking) return;
        _spAsking = true;
        _spAsked = DateTime.UtcNow;
        try
        {
            if (!Sp.IsSignedIn || Sp.NeedsNewSignIn) return;
            var state = await Sp.StateAsync(default);
            _spState = state;
            _spAt = DateTime.UtcNow;
            string uri = state?.Uri ?? "";
            if (uri != _spLikedFor)
            {
                _spLikedFor = uri;
                _spLiked = null;
                if (uri.StartsWith("spotify:track:", StringComparison.Ordinal))
                {
                    var liked = await Sp.InLibraryAsync(uri, default);
                    if (_spLikedFor == uri) _spLiked = liked;
                }
            }
        }
        catch (Exception) { }
        finally { _spAsking = false; }
        SpShow();
    }

    private void SpShow()
    {
        if (!IsOpen || _closing || _tab != SpotifyTab) return;
        if (Shape() != _shape) { BuildTab(keepFocus: true); return; }
        foreach (var item in _list) item.Refresh();
    }

    // ---------------------------------------------------------------- playing

    /// <summary>Makes SquareDeck itself what the music plays on, starting the built-in player if it isn't running (unless that's off in Settings).</summary>
    private async Task<bool> SpHereAsync()
    {
        if (!_host.Settings.SpotifyInLauncher) return false;
        string? id = SpotifyPlayer.DeviceId;
        if (id == null)
        {
            ShowNote("Starting Spotify\u2026");
            id = await SpotifyPlayer.EnsureStartedAsync(_host, _host.Settings);
            if (id == null) { ShowNote(SpotifyPlayer.Problem ?? "Spotify's player didn't start."); return false; }
        }
        if (_spState?.DeviceId != id)
        {
            try { await Sp.TransferAsync(id, default, play: false); } catch (Exception) { }
            await Task.Delay(400); // Spotify takes a moment to switch devices
        }
        return true;
    }

    /// <summary>Runs a command (one at a time) and says why when it can't work; then reads what's playing again.</summary>
    private async Task<bool> SpDoAsync(Func<SpotifyClient, Task<string?>> command, bool here = false)
    {
        if (_spDoing) return false;
        _spDoing = true;
        string? problem;
        try
        {
            bool ready = here && await SpHereAsync();
            problem = await command(Sp);
            if (problem == "nodevice" && !ready && !here && await SpHereAsync()) problem = await command(Sp);
        }
        catch (Exception ex) { problem = ex.Message; }
        finally { _spDoing = false; }
        if (problem != null)
            ShowNote(problem switch
            {
                "nodevice" => _host.Settings.SpotifyInLauncher ? SpotifyPlayer.Problem ?? "Spotify isn't ready yet. Try again in a moment." : "Spotify isn't open on any device. Open it, or turn on Play Spotify inside SquareDeck in Settings.",
                "premium" => "Spotify only allows this with Premium.",
                "signin" => "Sign in to Spotify again on SquareDeck's Spotify page.",
                _ => problem
            });
        await Task.Delay(400);
        await SpReadAsync();
        return problem == null;
    }

    private Task SpPlaySongAsync(SpEntry song, List<SpEntry> among, string? context)
    {
        if (context != null) return SpDoAsync(c => c.PlayFromAsync(context, song.Uri, default), here: true);
        var uris = among.Select(e => e.Uri).ToList();
        return SpDoAsync(c => c.PlayTracksAsync(uris.Skip(Math.Max(0, uris.IndexOf(song.Uri))), default), here: true);
    }

    private Task SpPlayListAsync(SpEntry open, List<SpEntry> songs, bool shuffle) => SpDoAsync(async c =>
    {
        try { await c.ShuffleAsync(shuffle, default); } catch (Exception) { }
        if (open.Kind != "liked") return await c.PlayContextAsync(open.Uri, default);
        // Liked Songs has no address to play: its songs are sent, mixed here when shuffling.
        return await c.PlayTracksAsync((shuffle ? songs.OrderBy(_ => Random.Shared.Next()) : songs.AsEnumerable()).Select(e => e.Uri), default);
    }, here: true);

    private Task SpToggleAsync()
    {
        bool playing = _spState?.IsPlaying == true;
        SpExpect(s => s with { IsPlaying = !playing, ProgressMs = playing ? s.ProgressMs + (int)(DateTime.UtcNow - _spAt).TotalMilliseconds : s.ProgressMs });
        return SpDoAsync(c => playing ? c.PauseAsync(default) : c.ResumeAsync(default));
    }

    private Task SpShuffleAsync()
    {
        bool on = _spState?.Shuffle != true;
        SpExpect(s => s with { Shuffle = on });
        return SpDoAsync(c => c.ShuffleAsync(on, default));
    }

    private Task SpRepeatAsync()
    {
        string next = _spState?.Repeat switch { "off" => "context", "context" => "track", _ => "off" };
        SpExpect(s => s with { Repeat = next });
        return SpDoAsync(c => c.RepeatAsync(next, default));
    }

    /// <summary>Shows a change right away, before Spotify has confirmed it.</summary>
    private void SpExpect(Func<SpotifyState, SpotifyState> change)
    {
        if (_spState == null || _spDoing) return;
        _spState = change(_spState);
        _spAt = DateTime.UtcNow;
        SpShow();
    }

    private async Task SpLikeAsync()
    {
        string uri = _spState?.Uri ?? "";
        if (!uri.StartsWith("spotify:track:", StringComparison.Ordinal)) { ShowNote("Only songs can be liked."); return; }
        bool want = _spLiked != true;
        bool done = false;
        try { done = await Sp.SetInLibraryAsync(uri, want, default); } catch (Exception) { }
        if (done) { if (_spLikedFor == uri) _spLiked = want; _spLists.Remove(LikedSongs.Uri); }
        ShowNote(!done ? "Spotify didn't answer. Try again." : want ? "Added to your Liked Songs" : "Taken out of your Liked Songs");
        SpShow();
    }

    /// <summary>The slider moves at once; Spotify hears the last value once it rests.</summary>
    private async void SpVolume(int percent)
    {
        _spVolume = percent;
        int turn = ++_spVolumeTurn;
        await Task.Delay(300);
        if (turn != _spVolumeTurn) return;
        string? problem = null;
        try { problem = await Sp.VolumeAsync(percent, default); } catch (Exception ex) { problem = ex.Message; }
        if (turn != _spVolumeTurn) return;
        if (problem != null) ShowNote("This device's volume can't be changed from here.");
        else if (_spState != null) _spState = _spState with { Volume = percent };
        _spVolume = null;
    }

    private void SpOpenPage() => Then(() => _host.QuickMenuOpenPage("spotify"), 120, restore: false);
}
