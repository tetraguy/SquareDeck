using System.Windows.Controls;
using SquareDeck.Services;

namespace SquareDeck.Screens;

/// <summary>Choosing what Spotify plays as a game starts: Liked Songs, one of your playlists or albums, a song played lately, or anything found by name.</summary>
public sealed class SpotifyPickScreen : ListScreen
{
    private readonly Action<SpEntry> _chosen;
    private readonly SpotifyClient _client;
    private readonly CancellationTokenSource _life = new();
    private List<SpEntry>? _playlists, _albums, _recent, _found;
    private string _words = "";

    public SpotifyPickScreen(string game, Settings settings, Action<SpEntry> chosen) : base("Music for " + game, "{Select}  Choose      {Details}  Search      {Back}  Back")
    {
        _chosen = chosen;
        _client = new SpotifyClient(settings);
    }

    public override void OnShown()
    {
        base.OnShown();
        _ = LoadAsync();
    }

    public override void OnClosed()
    {
        _life.Cancel();
        base.OnClosed();
    }

    private async Task LoadAsync()
    {
        async Task<List<SpEntry>> Try(Func<Task<List<SpEntry>>> ask) { try { return await ask(); } catch (Exception) { return new(); } }
        var ct = _life.Token;
        _playlists = await Try(() => _client.PlaylistsAsync(ct));
        if (Host.IsTop(this)) Rebuild();
        _albums = await Try(() => _client.SavedAlbumsAsync(ct));
        _recent = await Try(() => _client.RecentTracksAsync(ct));
        if (!ct.IsCancellationRequested && Host.IsTop(this)) Rebuild();
    }

    protected override void Build()
    {
        AddRow("Search Spotify", _words.Length > 0 ? "\u201C" + _words + "\u201D" : null, "\uE721", click: () => _ = SearchAsync(), subtitle: "A song, an album or a playlist");
        if (_found != null)
        {
            AddHeader("Found");
            var usable = _found.Where(e => e.Kind is "track" or "album" or "playlist").ToList();
            if (usable.Count == 0) AddNote("Nothing found for that.");
            foreach (var e in usable.Take(30)) Entry(e);
        }
        AddHeader("Your music");
        Entry(new SpEntry("liked", "squaredeck:liked", "Liked Songs", "Your library", ""));
        if (_playlists == null) { AddNote("Asking Spotify\u2026"); return; }
        foreach (var e in _playlists) Entry(e);
        if (_albums is { Count: > 0 })
        {
            AddHeader("Albums");
            foreach (var e in _albums) Entry(e);
        }
        if (_recent is { Count: > 0 })
        {
            AddHeader("Songs you played lately");
            foreach (var e in _recent.Take(20)) Entry(e);
        }
    }

    private void Entry(SpEntry e)
    {
        Image? picture = e.Image.Length > 0 ? new Image() : null;
        if (picture != null) _ = PictureAsync(picture, e.Image);
        AddRow(e.Name, null, picture == null ? e.Kind == "liked" ? "\uEB52" : "\uE8D6" : null, picture, () => { _chosen(e); Host.Pop(this); }, e.Sub);
    }

    private static async Task PictureAsync(Image view, string address)
    {
        try { view.Source = await Task.Run(() => ImageLoader.FromUrlAsync(address, 96)); } catch (Exception) { }
    }

    private async Task SearchAsync()
    {
        var text = await Host.PromptAsync("Search Spotify", "A song, an album or a playlist.", _words, "Search");
        if (string.IsNullOrWhiteSpace(text)) return;
        _words = text.Trim();
        try { _found = await _client.FindAsync(_words, _life.Token); } catch (Exception) { _found = new(); }
        FocusLabel = "Search Spotify";
        if (Host.IsTop(this)) Rebuild();
    }

    public override bool OnAction(NavAction action)
    {
        if (action == NavAction.X) { _ = SearchAsync(); return true; }
        return base.OnAction(action);
    }
}
