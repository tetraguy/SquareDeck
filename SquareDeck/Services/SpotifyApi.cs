using System.Net;
using System.Net.Http;
using System.Text.Json;

namespace SquareDeck.Services;

/// <summary>
/// One thing on Spotify, for the Spotify page: a song, episode, album, playlist, artist or podcast, with what the page
/// needs to draw it and to go from it to its album or artist.
/// </summary>
public sealed record SpEntry(string Kind, string Uri, string Name, string Sub, string Image, int DurationMs = 0,
    string ArtistUri = "", string ArtistName = "", string AlbumUri = "", string AlbumName = "")
{
    public string Id => Uri.Split(':') is { Length: >= 3 } parts ? parts[2] : "";
}

/// <summary>
/// What the Spotify page reads and changes, through the Web API as it stands after Spotify's February 2026 changes:
/// the library is saved to and checked through /me/library (the older per-type calls are tried when that isn't there
/// yet), a playlist's songs are its "items", and what Spotify no longer offers to apps like this one (new releases,
/// an artist's top songs, other people's playlists' songs, recommendations) isn't asked for. Nothing here throws:
/// a call that doesn't work gives an empty list, so one missing shelf doesn't take the page down.
/// </summary>
public sealed partial class SpotifyClient
{
    private async Task<JsonDocument?> GetAsync(string path, CancellationToken ct)
    {
        try
        {
            using var resp = await SendAsync(HttpMethod.Get, path, null, ct).ConfigureAwait(false);
            if (!resp.IsSuccessStatusCode || resp.StatusCode == HttpStatusCode.NoContent) return null;
            var json = await resp.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
            return json.Length == 0 ? null : JsonDocument.Parse(json);
        }
        catch (OperationCanceledException) { throw; }
        catch (Exception) { return null; }
    }

    private static string Str(JsonElement e, string name) =>
        e.ValueKind == JsonValueKind.Object && e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() ?? "" : "";

    private static string Picture(JsonElement e)
    {
        if (e.ValueKind != JsonValueKind.Object || !e.TryGetProperty("images", out var im) || im.ValueKind != JsonValueKind.Array || im.GetArrayLength() == 0) return "";
        return Str(im[Math.Min(1, im.GetArrayLength() - 1)], "url"); // largest first: the middle size
    }

    private static (string Names, string FirstUri, string FirstName) ArtistsOf(JsonElement e)
    {
        if (e.ValueKind != JsonValueKind.Object || !e.TryGetProperty("artists", out var a) || a.ValueKind != JsonValueKind.Array) return ("", "", "");
        var names = a.EnumerateArray().Select(x => Str(x, "name")).Where(n => n.Length > 0).ToList();
        var first = a.GetArrayLength() > 0 ? a[0] : default;
        return (string.Join(", ", names), Str(first, "uri"), Str(first, "name"));
    }

    /// <summary>One entry from Spotify's JSON; null for the empty entries Spotify sometimes sends.</summary>
    internal static SpEntry? Entry(JsonElement e, string? kind = null, SpEntry? album = null)
    {
        if (e.ValueKind != JsonValueKind.Object) return null;
        string type = Str(e, "type") is { Length: > 0 } t ? t : kind ?? "";
        string uri = Str(e, "uri"), name = Str(e, "name");
        if (uri.Length == 0 || name.Length == 0) return null;
        int duration = e.TryGetProperty("duration_ms", out var d) && d.ValueKind == JsonValueKind.Number ? d.GetInt32() : 0;
        switch (type)
        {
            case "track":
            {
                var (names, firstUri, firstName) = ArtistsOf(e);
                var al = e.TryGetProperty("album", out var a) ? a : default;
                return new SpEntry("track", uri, name, names, al.ValueKind == JsonValueKind.Object ? Picture(al) : album?.Image ?? "", duration,
                    firstUri, firstName, al.ValueKind == JsonValueKind.Object ? Str(al, "uri") : album?.Uri ?? "",
                    al.ValueKind == JsonValueKind.Object ? Str(al, "name") : album?.Name ?? "");
            }
            case "episode":
            {
                string show = e.TryGetProperty("show", out var sh) ? Str(sh, "name") : "";
                string image = Picture(e);
                return new SpEntry("episode", uri, name, show.Length > 0 ? show : Str(e, "release_date"), image.Length > 0 ? image : album?.Image ?? "", duration);
            }
            case "album":
            {
                var (names, firstUri, firstName) = ArtistsOf(e);
                string year = Str(e, "release_date") is { Length: >= 4 } date ? date[..4] : "";
                string what = Str(e, "album_type") == "single" ? "Single" : "Album";
                return new SpEntry("album", uri, name, string.Join("  ·  ", new[] { year, what, names }.Where(x => x.Length > 0)), Picture(e), 0, firstUri, firstName);
            }
            case "playlist":
            {
                string owner = e.TryGetProperty("owner", out var o) ? Str(o, "display_name") : "";
                return new SpEntry("playlist", uri, name, owner.Length > 0 ? "Playlist  ·  " + owner : "Playlist", Picture(e));
            }
            case "artist": return new SpEntry("artist", uri, name, "Artist", Picture(e));
            case "show": return new SpEntry("show", uri, name, "Podcast", Picture(e));
        }
        return null;
    }

    /// <summary>A page of things: the array at <paramref name="array"/> (dotted), each entry itself or wrapped in one of <paramref name="wrappers"/>.</summary>
    private async Task<List<SpEntry>> ListAsync(string path, string array, string? kind, CancellationToken ct, SpEntry? album = null, params string[] wrappers)
    {
        // Your library and the pages of albums, artists and playlists are kept for a minute: going Home and back, or
        // between Your Library's filters, doesn't ask Spotify for the same thing again. What's playing and the queue
        // are always asked for, and saving, following or adding to a playlist forgets what was kept.
        bool keep = !path.StartsWith("me/player", StringComparison.Ordinal);
        if (keep)
            lock (_kept)
                if (_kept.TryGetValue(path, out var had) && Environment.TickCount64 - had.At < 60_000) return new List<SpEntry>(had.List);
        var list = await FetchListAsync(path, array, kind, ct, album, wrappers).ConfigureAwait(false);
        if (keep && list.Count > 0)
            lock (_kept)
            {
                if (_kept.Count > 60) _kept.Clear();
                _kept[path] = (Environment.TickCount64, new List<SpEntry>(list));
            }
        return list;
    }

    private readonly Dictionary<string, (long At, List<SpEntry> List)> _kept = new();

    private void Forget() { lock (_kept) _kept.Clear(); }

    private async Task<List<SpEntry>> FetchListAsync(string path, string array, string? kind, CancellationToken ct, SpEntry? album, string[] wrappers)
    {
        var list = new List<SpEntry>();
        using var doc = await GetAsync(path, ct).ConfigureAwait(false);
        if (doc == null) return list;
        var at = doc.RootElement;
        foreach (var part in array.Split('.', StringSplitOptions.RemoveEmptyEntries))
            if (at.ValueKind != JsonValueKind.Object || !at.TryGetProperty(part, out at)) return list;
        if (at.ValueKind != JsonValueKind.Array) return list;
        foreach (var raw in at.EnumerateArray())
        {
            var e = raw;
            foreach (var w in wrappers)
                if (raw.ValueKind == JsonValueKind.Object && raw.TryGetProperty(w, out var inner) && inner.ValueKind == JsonValueKind.Object) { e = inner; break; }
            if (Entry(e, kind, album) is { } entry && list.All(x => x.Uri != entry.Uri)) list.Add(entry);
        }
        return list;
    }

    public Task<List<SpEntry>> PlaylistsAsync(CancellationToken ct) => ListAsync("me/playlists?limit=50", "items", "playlist", ct);
    public Task<List<SpEntry>> LikedTracksAsync(CancellationToken ct, int offset = 0) => ListAsync("me/tracks?limit=50&offset=" + offset, "items", "track", ct, null, "track");
    public Task<List<SpEntry>> RecentTracksAsync(CancellationToken ct) => ListAsync("me/player/recently-played?limit=30", "items", "track", ct, null, "track");
    public Task<List<SpEntry>> TopTracksAsync(CancellationToken ct) => ListAsync("me/top/tracks?limit=20&time_range=short_term", "items", "track", ct);
    public Task<List<SpEntry>> TopArtistsAsync(CancellationToken ct) => ListAsync("me/top/artists?limit=20&time_range=short_term", "items", "artist", ct);
    public Task<List<SpEntry>> SavedAlbumsAsync(CancellationToken ct) => ListAsync("me/albums?limit=30", "items", "album", ct, null, "album");
    public Task<List<SpEntry>> FollowedArtistsAsync(CancellationToken ct) => ListAsync("me/following?type=artist&limit=30", "artists.items", "artist", ct);
    public Task<List<SpEntry>> SavedShowsAsync(CancellationToken ct) => ListAsync("me/shows?limit=20", "items", "show", ct, null, "show");
    public Task<List<SpEntry>> ArtistAlbumsAsync(string id, CancellationToken ct) => ListAsync($"artists/{id}/albums?include_groups=album,single&limit=20", "items", "album", ct);
    public Task<List<SpEntry>> ShowEpisodesAsync(SpEntry show, CancellationToken ct) => ListAsync($"shows/{show.Id}/episodes?limit=30", "items", "episode", ct, show);
    public Task<List<SpEntry>> AlbumTracksAsync(SpEntry album, CancellationToken ct) => ListAsync($"albums/{album.Id}/tracks?limit=50", "items", "track", ct, album);

    /// <summary>A playlist's songs (Spotify gives them only for playlists you own or work on with others).</summary>
    public async Task<List<SpEntry>> PlaylistTracksAsync(SpEntry playlist, CancellationToken ct)
    {
        var list = await ListAsync($"playlists/{playlist.Id}/items?limit=100", "items", "track", ct, null, "item", "track").ConfigureAwait(false);
        if (list.Count == 0) list = await ListAsync($"playlists/{playlist.Id}/tracks?limit=100", "items", "track", ct, null, "track", "item").ConfigureAwait(false);
        return list;
    }

    /// <summary>Songs, artists, albums and playlists for some words (Spotify gives ten of each at most).</summary>
    public async Task<List<SpEntry>> FindAsync(string text, CancellationToken ct)
    {
        var list = new List<SpEntry>();
        using var doc = await GetAsync("search?limit=10&type=track,artist,album,playlist&q=" + Uri.EscapeDataString(text), ct).ConfigureAwait(false);
        if (doc == null) return list;
        foreach (var (group, kind) in new[] { ("tracks", "track"), ("artists", "artist"), ("albums", "album"), ("playlists", "playlist") })
            if (doc.RootElement.TryGetProperty(group, out var g) && g.TryGetProperty("items", out var items) && items.ValueKind == JsonValueKind.Array)
                foreach (var e in items.EnumerateArray())
                    if (Entry(e, kind) is { } entry) list.Add(entry);
        return list;
    }

    /// <summary>The whole of an album, artist, playlist or podcast known only by its address (its picture and the line under its name); null when Spotify didn't give it.</summary>
    public async Task<SpEntry?> EntryAsync(string uri, CancellationToken ct)
    {
        if (uri.Split(':') is not { Length: >= 3 } p || p[1] is not ("album" or "artist" or "playlist" or "show" or "track")) return null;
        using var doc = await GetAsync($"{p[1]}s/{p[2]}", ct).ConfigureAwait(false);
        return doc == null ? null : Entry(doc.RootElement, p[1]);
    }

    /// <summary>What plays next, in order.</summary>
    public Task<List<SpEntry>> QueueAsync(CancellationToken ct) => ListAsync("me/player/queue", "queue", "track", ct);

    public Task<string?> AddToQueueAsync(string uri, CancellationToken ct) =>
        CommandAsync(HttpMethod.Post, "me/player/queue?uri=" + Uri.EscapeDataString(uri), null, ct);

    /// <summary>Plays an album, playlist, artist or podcast from its start.</summary>
    public Task<string?> PlayContextAsync(string uri, CancellationToken ct) =>
        CommandAsync(HttpMethod.Put, "me/player/play", JsonSerializer.Serialize(new { context_uri = uri }), ct);

    /// <summary>Your name on Spotify.</summary>
    public async Task<string> NameAsync(CancellationToken ct)
    {
        using var doc = await GetAsync("me", ct).ConfigureAwait(false);
        return doc == null ? "" : Str(doc.RootElement, "display_name");
    }

    /// <summary>Whether it's in your library (a liked song, a saved album, an artist you follow); null when Spotify didn't say.</summary>
    public async Task<bool?> InLibraryAsync(string uri, CancellationToken ct)
    {
        foreach (var path in new[] { "me/library/contains?uris=" + Uri.EscapeDataString(uri), OldContains(uri) })
        {
            if (path == null) continue;
            using var doc = await GetAsync(path, ct).ConfigureAwait(false);
            if (doc != null && doc.RootElement.ValueKind == JsonValueKind.Array && doc.RootElement.GetArrayLength() > 0)
                return doc.RootElement[0].ValueKind == JsonValueKind.True;
        }
        return null;
    }

    private static string? OldContains(string uri) => uri.Split(':') is { Length: >= 3 } p ? p[1] switch
    {
        "track" => "me/tracks/contains?ids=" + p[2],
        "album" => "me/albums/contains?ids=" + p[2],
        "artist" => "me/following/contains?type=artist&ids=" + p[2],
        _ => null
    } : null;

    /// <summary>Saves it to your library, or takes it out (a song you like, an album, an artist you follow). True when Spotify did it.</summary>
    public async Task<bool> SetInLibraryAsync(string uri, bool save, CancellationToken ct)
    {
        var method = save ? HttpMethod.Put : HttpMethod.Delete;
        Forget();
        try
        {
            using (var resp = await SendAsync(method, "me/library?uris=" + Uri.EscapeDataString(uri), JsonSerializer.Serialize(new { uris = new[] { uri } }), ct).ConfigureAwait(false))
                if (resp.IsSuccessStatusCode) { Forget(); return true; }
            // Spotify apps not moved to the new library yet.
            string? old = uri.Split(':') is { Length: >= 3 } p ? p[1] switch
            {
                "track" => "me/tracks?ids=" + p[2],
                "album" => "me/albums?ids=" + p[2],
                "artist" => "me/following?type=artist&ids=" + p[2],
                _ => null
            } : null;
            if (old == null) return false;
            using var second = await SendAsync(method, old, null, ct).ConfigureAwait(false);
            Forget();
            return second.IsSuccessStatusCode;
        }
        catch (OperationCanceledException) { throw; }
        catch (Exception) { return false; }
    }

    public async Task<bool> AddToPlaylistAsync(SpEntry playlist, string uri, CancellationToken ct)
    {
        string body = JsonSerializer.Serialize(new { uris = new[] { uri } });
        Forget();
        try
        {
            foreach (var path in new[] { $"playlists/{playlist.Id}/items", $"playlists/{playlist.Id}/tracks" })
            {
                using var resp = await SendAsync(HttpMethod.Post, path, body, ct).ConfigureAwait(false);
                if (resp.IsSuccessStatusCode) { Forget(); return true; }
            }
        }
        catch (OperationCanceledException) { throw; }
        catch (Exception) { }
        return false;
    }

    /// <summary>A new, private playlist of yours; null when Spotify didn't make it.</summary>
    public async Task<SpEntry?> CreatePlaylistAsync(string name, CancellationToken ct)
    {
        try
        {
            Forget();
            using var resp = await SendAsync(HttpMethod.Post, "me/playlists", JsonSerializer.Serialize(new { name, @public = false }), ct).ConfigureAwait(false);
            if (!resp.IsSuccessStatusCode) return null;
            using var doc = JsonDocument.Parse(await resp.Content.ReadAsStringAsync(ct).ConfigureAwait(false));
            Forget();
            return Entry(doc.RootElement, "playlist");
        }
        catch (OperationCanceledException) { throw; }
        catch (Exception) { return null; }
    }
}
