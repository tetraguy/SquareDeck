using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using SquareDeck.Services;

namespace SquareDeck.Screens;

/// <summary>
/// Choosing a collection's games: every game with its picture, A puts it in or takes it out. X sorts the list (the ones
/// already in it first, A to Z, by genre, never played, played last, played most, by store) and Y finds one by name.
/// </summary>
public sealed class CollectionPickScreen : ListScreen
{
    private static readonly (string Id, string Name, string Glyph)[] Sorts =
    {
        ("in", "In the collection first", "\uE73E"), ("name", "A to Z", "\uE8CB"), ("genre", "Genre", "\uE8EC"), ("never", "Never played first", "\uE734"),
        ("recent", "Played last", "\uE81C"), ("most", "Most played", "\uE916"), ("store", "Store", "\uE719"),
    };
    private static string _sort = "in"; // kept while SquareDeck is open

    private readonly GameCollection _c;
    private readonly HashSet<string> _first;
    private readonly CancellationTokenSource _life = new();
    private string _find = "";

    public CollectionPickScreen(GameCollection c) : base("Games in " + c.Name, "{Select}  Add or remove      {Details}  Sort      {Options}  Find      {Back}  Done")
    {
        _c = c;
        _first = new HashSet<string>(c.Games); // the order stays put while you tick
    }

    private double Hours(Game g)
    {
        double steam = 0;
        try { if (g.IsSteam) steam = (SteamLibrary.GetPlaytimeMinutes(g.AppId) ?? 0) / 60.0; } catch (Exception) { }
        return Math.Max(Host.Playtime.TotalSeconds(g.Key) / 3600, steam);
    }

    protected override void Build()
    {
        var games = Host.AllGames.Concat(Host.NotInstalledGames).Where(g => g.IsGame).GroupBy(g => g.Key).Select(g => g.First()).ToList();
        if (games.Count == 0) { AddNote("There are no games in your library yet."); return; }
        int count = games.Count(g => _c.Games.Contains(g.Key));
        AddRow("Sort by", Sorts.First(s => s.Id == _sort).Name, "\uE8CB", click: () => _ = SortAsync());
        AddRow("Find a game", _find.Length > 0 ? "\u201C" + _find + "\u201D" : null, "\uE721", click: () => _ = FindAsync());
        AddNote(count == 1 ? "1 game in this collection." : count + " games in this collection.");

        if (_find.Length > 0) games = games.Where(g => g.Name.Contains(_find, StringComparison.CurrentCultureIgnoreCase)).ToList();
        if (games.Count == 0) { AddNote("No game has that in its name."); return; }

        var byName = StringComparer.CurrentCultureIgnoreCase;
        var hours = _sort is "never" or "most" ? games.ToDictionary(g => g.Key, Hours) : new Dictionary<string, double>();
        DateTime When(Game g) => g.LastPlayed ?? DateTime.MinValue;
        string Genre(Game g) => GenreCache.Of(g) is { Length: > 0 } genre ? genre : "";
        IEnumerable<(string Title, IEnumerable<Game> Games)> groups = _sort switch
        {
            "genre" => games.GroupBy(Genre).OrderBy(g => g.Key.Length == 0).ThenBy(g => g.Key, byName).Select(g => (g.Key.Length == 0 ? "Genre not known yet" : g.Key, (IEnumerable<Game>)g.OrderBy(x => x.Name, byName))),
            "store" => games.GroupBy(g => g.SourceName).OrderBy(g => g.Key, byName).Select(g => (g.Key, (IEnumerable<Game>)g.OrderBy(x => x.Name, byName))),
            "never" => new[]
            {
                ("Never played", games.Where(g => hours[g.Key] <= 0 && g.LastPlayed == null).OrderBy(g => g.Name, byName).AsEnumerable()),
                ("Played", games.Where(g => hours[g.Key] > 0 || g.LastPlayed != null).OrderBy(g => hours[g.Key]).ThenBy(g => g.Name, byName)),
            },
            "recent" => new[] { ("", games.OrderByDescending(When).ThenBy(g => g.Name, byName).AsEnumerable()) },
            "most" => new[] { ("", games.OrderByDescending(g => hours[g.Key]).ThenBy(g => g.Name, byName).AsEnumerable()) },
            "name" => new[] { ("", games.OrderBy(g => g.Name, byName).AsEnumerable()) },
            _ => new[]
            {
                ("In the collection", games.Where(g => _first.Contains(g.Key)).OrderBy(g => g.Name, byName).AsEnumerable()),
                ("Your other games", games.Where(g => !_first.Contains(g.Key)).OrderBy(g => g.Name, byName)),
            },
        };

        var pictures = new List<(Game Game, Image View)>();
        foreach (var (title, list) in groups)
        {
            var these = list.ToList();
            if (these.Count == 0) continue;
            if (title.Length > 0) AddHeader(title);
            foreach (var game in these)
            {
                var g = game;
                bool inside = _c.Games.Contains(g.Key);
                var picture = new Image();
                string about = g.IsInstalled ? g.SourceName : Loc.T("Not installed");
                if (_sort is "never" or "most" && hours[g.Key] > 0) about += "  \u00B7  " + Labs.Hours(hours[g.Key]);
                else if (_sort == "recent" && g.LastPlayed is { } played) about += "  \u00B7  " + Ui.Ago(played);
                else if (_sort != "genre" && Genre(g) is { Length: > 0 } genre) about += "  \u00B7  " + genre;
                AddRow(g.Name, inside ? "In the collection  \u2713" : null, icon: picture, click: () =>
                {
                    if (!_c.Games.Remove(g.Key)) _c.Games.Add(g.Key);
                    Host.Library.Save();
                    Rebuild();
                }, subtitle: about);
                pictures.Add((g, picture));
            }
        }
        _ = FillAsync(pictures);
    }

    // ---------------------------------------------------------------- the pictures

    // Small copies, so a library of hundreds costs a few megabytes. Null: looked for, and it has none.
    private static readonly Dictionary<string, ImageSource?> Small = new();
    private int _turn;

    private async Task FillAsync(List<(Game Game, Image View)> rows)
    {
        int turn = ++_turn;
        var ct = _life.Token;
        foreach (var (g, view) in rows)
            if (Small.TryGetValue(g.Key, out var had)) Show(g, view, had);
        try
        {
            // A few at a time, from the top of the list down.
            foreach (var some in rows.Where(r => !Small.ContainsKey(r.Game.Key)).Chunk(8))
            {
                if (turn != _turn || ct.IsCancellationRequested) return; // the list was made again
                await Task.WhenAll(some.Select(async r =>
                {
                    var (g, view) = r;
                    var art = await Task.Run(() => SmallAsync(g, ct), ct);
                    Small[g.Key] = art;
                    Show(g, view, art);
                }));
            }
        }
        catch (Exception) { }
    }

    /// <summary>The picture, or a controller on a plain square.</summary>
    private static void Show(Game g, Image view, ImageSource? art)
    {
        art ??= g.Cover;
        if (art != null) { view.Source = art; return; }
        if (view.Parent is not Border box) return;
        box.SetResourceReference(Border.BackgroundProperty, "CircleBrush");
        var pad = Ui.Glyph("\uE7FC", 18, "SubtleBrush");
        pad.HorizontalAlignment = HorizontalAlignment.Center;
        pad.VerticalAlignment = VerticalAlignment.Center;
        box.Child = pad;
    }

    private static async Task<ImageSource?> SmallAsync(Game g, CancellationToken ct)
    {
        try
        {
            string? file = MainWindowArt(g);
            if (file != null && ImageLoader.FromFile(file, 80) is { } saved) return saved;
            if (g.IsSteam) return await ImageLoader.FromUrlAsync($"https://cdn.cloudflare.steamstatic.com/steam/apps/{g.AppId}/capsule_184x69.jpg", 184, ct);
        }
        catch (Exception) { }
        return null;
    }

    private static string? MainWindowArt(Game g) =>
        g.ParkedCoverFile ?? (g.IsSteam ? SteamGridDbClient.FindCachedCover(g.AppId) : SteamGridDbClient.FindCachedCoverByName(g.Key));

    // ---------------------------------------------------------------- sorting and finding

    private async Task SortAsync()
    {
        int pick = await Host.AskWithIconsAsync("Sort the games by", null, Sorts.Select(s => (s.Name, s.Glyph)).ToArray());
        if (pick < 0) return;
        _sort = Sorts[pick].Id;
        if (_sort == "genre") _ = GenreCache.EnsureAsync(Host.AllGames.Concat(Host.NotInstalledGames).Where(g => g.IsGame).ToList());
        FocusLabel = "Sort by";
        Rebuild();
    }

    private async Task FindAsync()
    {
        var text = await Host.PromptAsync("Find a game", "Part of its name. Leave it empty to see them all.", _find, "Find");
        if (text == null) return;
        _find = text.Trim();
        FocusLabel = "Find a game";
        Rebuild();
    }

    public override bool OnAction(NavAction action)
    {
        if (action == NavAction.X) { _ = SortAsync(); return true; }
        if (action == NavAction.Y) { _ = FindAsync(); return true; }
        return base.OnAction(action);
    }

    public override void OnClosed()
    {
        _life.Cancel();
        Host.NotifyLibraryChanged();
        base.OnClosed();
    }
}
