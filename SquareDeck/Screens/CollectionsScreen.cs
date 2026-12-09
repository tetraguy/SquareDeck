using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Media;
using SquareDeck.Services;

namespace SquareDeck.Screens;

/// <summary>
/// Library > Collections: your own groups of games as tiles (a picture you chose, else the first four covers, else an
/// icon). A opens one; Y renames it, adds or removes games, changes its picture or icon, moves it, copies it, plays a
/// random game from it or deletes it. The first tile makes a new one.
/// </summary>
public sealed class CollectionsScreen : GridScreen
{
    private const double Size = 190;
    private string? _focusId;

    public CollectionsScreen() : base("Collections", "{Select}  Open      {Options}  Options      {Back}  Back")
    {
        if (Switch2Pages.ThemePages) UseSwitch2Grid("Collections", "\uE8F1");
    }

    public override void OnShown() => Build();

    internal static List<Game> GamesOf(MainWindow host, GameCollection c)
    {
        var all = host.AllGames.Concat(host.NotInstalledGames).Where(g => g.IsGame).GroupBy(g => g.Key).ToDictionary(g => g.Key, g => g.First());
        return c.Games.Where(all.ContainsKey).Select(k => all[k]).ToList();
    }

    private void Build()
    {
        Tiles.Children.Clear();
        while (Body.Children.Count > 1) Body.Children.RemoveAt(1);
        Button? focus = null;
        var add = AddTile(GlyphBox(Size, Size, "\uE710"), "New collection", Size, () => _ = NewAsync());
        foreach (var collection in Host.Library.Collections)
        {
            var c = collection;
            var games = GamesOf(Host, c);
            var tile = AddTile(Face(c, games), c.Name + "  ·  " + games.Count, Size, () => Host.Push(new CollectionGamesScreen(c)), tag: c);
            if (c.Id == _focusId) focus = tile;
        }
        var note = Ui.Text(Host.Library.Collections.Count == 0
            ? "Collections are your own groups of games: co-op night, backlog, cozy games. A game can be in as many as you like."
            : "A game can be in as many collections as you like. Collections also show as sections in the library.", 15, "SubtleBrush");
        note.TextWrapping = TextWrapping.Wrap;
        note.Margin = new Thickness(4, 10, 0, 0);
        Body.Children.Add(note);
        FocusLater(focus ?? (Host.Library.Collections.Count == 0 ? add : Tiles.Children.OfType<Button>().Skip(1).FirstOrDefault() ?? add));
    }

    /// <summary>The collection's picture; without one, its first four covers; without games, its icon.</summary>
    private static UIElement Face(GameCollection c, List<Game> games)
    {
        if (!string.IsNullOrEmpty(c.CoverPath) && File.Exists(c.CoverPath) && ImageLoader.FromFile(c.CoverPath, 400) is { } picture)
        {
            var box = ImageBox(Size, Size, out var view);
            view.Source = picture;
            return box;
        }
        if (games.Count == 0) return GlyphBox(Size, Size, c.Icon);
        var grid = new System.Windows.Controls.Primitives.UniformGrid { Rows = games.Count == 1 ? 1 : 2, Columns = games.Count == 1 ? 1 : 2, Width = Size, Height = Size };
        foreach (var g in games.Take(4))
        {
            var image = new Image { Stretch = Stretch.UniformToFill };
            image.SetBinding(Image.SourceProperty, new Binding(nameof(Game.Cover)) { Source = g });
            var cell = new Border { Child = image, ClipToBounds = true };
            cell.SetResourceReference(Border.BackgroundProperty, "TileBrush");
            grid.Children.Add(cell);
        }
        return new Border { Width = Size, Height = Size, Child = grid, ClipToBounds = true, Clip = new RectangleGeometry(new Rect(0, 0, Size, Size), 12, 12) };
    }

    private async Task NewAsync()
    {
        var name = await Host.PromptAsync("New collection", "For example: Co-op night, Backlog, Cozy games.", "", "Create");
        if (string.IsNullOrWhiteSpace(name)) return;
        var c = Host.CreateCollection(name);
        _focusId = c.Id;
        Host.NotifyLibraryChanged();
        Host.Push(new CollectionPickScreen(c)); // straight to choosing its games
    }

    public override bool OnAction(NavAction action)
    {
        if (action == NavAction.Y && System.Windows.Input.Keyboard.FocusedElement is Button { Tag: GameCollection c })
        {
            _ = OptionsAsync(c);
            return true;
        }
        return base.OnAction(action);
    }

    private async Task OptionsAsync(GameCollection c)
    {
        _focusId = c.Id;
        var list = Host.Library.Collections;
        int at = list.IndexOf(c);
        var options = new List<(string Label, string Glyph, Func<Task> Run)>
        {
            ("Open", "\uE8E5", () => { Host.Push(new CollectionGamesScreen(c)); return Task.CompletedTask; }),
            ("Add or remove games", "\uE710", () => { Host.Push(new CollectionPickScreen(c)); return Task.CompletedTask; }),
            ("Play a random game from it", "\uE8B1", () => PlayRandomAsync(Host, c)),
            ("Rename", "\uE8AC", () => RenameAsync(Host, c)),
            ("Choose a picture (1:1 image file)", "\uEB9F", () => PictureAsync(c)),
            ("Use a game's cover from this collection", "\uE7FC", () => CoverAsync(c)),
            ("Choose an icon", "\uE8F1", () => IconAsync(c)),
        };
        if (at > 0) options.Add(("Move earlier", "\uE76B", () => { list.RemoveAt(at); list.Insert(at - 1, c); return Task.CompletedTask; }));
        if (at >= 0 && at < list.Count - 1) options.Add(("Move later", "\uE76C", () => { list.RemoveAt(at); list.Insert(at + 1, c); return Task.CompletedTask; }));
        options.Add(("Make a copy", "\uE8C8", () =>
        {
            var copy = Host.CreateCollection(c.Name + " (2)");
            copy.Icon = c.Icon;
            copy.Games.AddRange(c.Games);
            _focusId = copy.Id;
            return Task.CompletedTask;
        }));
        options.Add(("Delete collection", "\uE74D", async () =>
        {
            if (await Host.AskAsync("Delete “" + c.Name + "”?", "The games stay in your library; only the collection goes.", "Cancel", "Delete") == 1)
                list.Remove(c);
        }));
        int count = GamesOf(Host, c).Count;
        int choice = await Host.AskWithIconsAsync(c.Name, count == 1 ? "1 game" : count + " games", options.Select(o => (o.Label, o.Glyph)).ToArray());
        if (choice < 0) return;
        await options[choice].Run();
        Host.Library.Save();
        Host.NotifyLibraryChanged();
        if (ReferenceEquals(Host.TopScreen, this)) Build();
    }

    internal static async Task PlayRandomAsync(MainWindow host, GameCollection c)
    {
        var games = GamesOf(host, c).Where(g => g.IsInstalled).ToList();
        if (games.Count == 0) { await host.AskAsync("Nothing to play yet", "This collection has no installed games.", "OK"); return; }
        var pick = games[Random.Shared.Next(games.Count)];
        if (await host.AskAsync(pick.Name, "Picked at random from " + c.Name + ".", "Play", "Pick another", "Cancel") is int answer)
        {
            if (answer == 0) await host.ActivateAsync(pick);
            else if (answer == 1) await PlayRandomAsync(host, c);
        }
    }

    internal static async Task RenameAsync(MainWindow host, GameCollection c)
    {
        var name = await host.PromptAsync("Rename collection", null, c.Name, "Rename");
        if (!string.IsNullOrWhiteSpace(name)) c.Name = name.Trim();
    }

    private async Task PictureAsync(GameCollection c)
    {
        var file = await Host.PickFileAsync("Choose a square picture", new[] { ".png", ".jpg", ".jpeg", ".bmp" });
        if (file == null) return;
        try
        {
            Directory.CreateDirectory(SteamGridDbClient.CustomDir);
            var copy = Path.Combine(SteamGridDbClient.CustomDir, "collection_" + c.Id + "_" + DateTime.Now.Ticks + Path.GetExtension(file));
            File.Copy(file, copy, true);
            c.CoverPath = copy;
        }
        catch (Exception) { c.CoverPath = file; }
    }

    private async Task CoverAsync(GameCollection c)
    {
        var games = GamesOf(Host, c).Where(g => g.Cover is System.Windows.Media.Imaging.BitmapSource).Take(30).ToList();
        if (games.Count == 0) { await Host.AskAsync("No covers to use yet", "Add a game with a cover to this collection first.", "OK"); return; }
        int game = await Host.AskAsync("Use which game's cover?", null, games.Select(g => g.Name).ToArray());
        if (game < 0) return;
        try
        {
            Directory.CreateDirectory(SteamGridDbClient.CustomDir);
            var copy = Path.Combine(SteamGridDbClient.CustomDir, "collection_" + c.Id + "_" + DateTime.Now.Ticks + ".png");
            var encoder = new System.Windows.Media.Imaging.PngBitmapEncoder();
            encoder.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create((System.Windows.Media.Imaging.BitmapSource)games[game].Cover!));
            using (var stream = File.Create(copy)) encoder.Save(stream);
            c.CoverPath = copy;
        }
        catch (Exception) { await Host.AskAsync("Couldn't use that cover", "The picture could not be saved.", "OK"); }
    }

    private async Task IconAsync(GameCollection c)
    {
        var icons = LibraryScreen.CollectionIcons;
        int icon = await Host.AskWithIconsAsync("Icon for " + c.Name, null, icons.Select(i => (i.Name, i.Glyph)).ToArray());
        if (icon < 0) return;
        c.Icon = icons[icon].Glyph;
        c.CoverPath = null; // the icon (or the games' covers) instead of a picture
    }
}

/// <summary>One collection's games as cover tiles. A plays, X opens the game's page, Y takes it out or changes the collection.</summary>
public sealed class CollectionGamesScreen : GridScreen
{
    private const double W = 150;
    private readonly GameCollection _c;
    private string _sort = "added";

    public CollectionGamesScreen(GameCollection c) : base(c.Name, "{Select}  Play      {Details}  Details      {Options}  Options      {Back}  Back")
    {
        _c = c;
        if (Switch2Pages.ThemePages) UseSwitch2Grid(c.Name, "\uE8F1");
    }

    public override void OnShown() => Build();

    private void Build()
    {
        Tiles.Children.Clear();
        var games = CollectionsScreen.GamesOf(Host, _c);
        if (_sort == "name") games = games.OrderBy(g => g.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
        else if (_sort == "recent") games = games.OrderByDescending(g => g.LastPlayed ?? DateTime.MinValue).ToList();
        var add = AddTile(GlyphBox(W, W * 1.5, "\uE710"), "Add or remove games", W, () => Host.Push(new CollectionPickScreen(_c)));
        Button? first = null;
        foreach (var game in games)
        {
            var g = game;
            var box = ImageBox(W, W * 1.5, out var picture);
            picture.SetBinding(Image.SourceProperty, new Binding(nameof(Game.Cover)) { Source = g });
            if (!g.IsInstalled) box.Opacity = 0.55;
            var tile = AddTile(box, g.Name, W, () => _ = Host.ActivateAsync(g), tag: g);
            first ??= tile;
        }
        FocusLater(first ?? add);
    }

    public override bool OnAction(NavAction action)
    {
        var focused = System.Windows.Input.Keyboard.FocusedElement as Button;
        if (action == NavAction.X && focused?.Tag is Game details) { Host.Push(new DetailsScreen(details)); return true; }
        if (action == NavAction.Y) { _ = OptionsAsync(focused?.Tag as Game); return true; }
        return base.OnAction(action);
    }

    private async Task OptionsAsync(Game? g)
    {
        var options = new List<(string Label, string Glyph, Func<Task> Run)>();
        if (g != null)
        {
            options.Add(("Take " + g.Name + " out of this collection", "\uE738", () => { _c.Games.Remove(g.Key); return Task.CompletedTask; }));
            options.Add(("Game options", "\uE712", () => Host.OpenOptionsAsync(g)));
        }
        options.Add(("Add or remove games", "\uE710", () => { Host.Push(new CollectionPickScreen(_c)); return Task.CompletedTask; }));
        options.Add(("Play a random game", "\uE8B1", () => CollectionsScreen.PlayRandomAsync(Host, _c)));
        options.Add((_sort switch { "added" => "Sort: as added", "name" => "Sort: by name", _ => "Sort: last played" }, "\uE8CB", () =>
        {
            _sort = _sort switch { "added" => "name", "name" => "recent", _ => "added" };
            return Task.CompletedTask;
        }));
        options.Add(("Rename the collection", "\uE8AC", () => CollectionsScreen.RenameAsync(Host, _c)));
        int choice = await Host.AskWithIconsAsync(_c.Name, null, options.Select(o => (o.Label, o.Glyph)).ToArray());
        if (choice < 0) return;
        await options[choice].Run();
        Host.Library.Save();
        Host.NotifyLibraryChanged();
        if (ReferenceEquals(Host.TopScreen, this)) Build();
    }
}

/// <summary>Every game as a row: A puts it in the collection or takes it out. The ones already in it come first.</summary>
public sealed class CollectionPickScreen : ListScreen
{
    private readonly GameCollection _c;
    private readonly HashSet<string> _first;

    public CollectionPickScreen(GameCollection c) : base("Games in " + c.Name, "{Select}  Add or remove      {Back}  Done")
    {
        _c = c;
        _first = new HashSet<string>(c.Games); // the order stays put while you tick
    }

    protected override void Build()
    {
        var games = Host.AllGames.Concat(Host.NotInstalledGames).Where(g => g.IsGame).GroupBy(g => g.Key).Select(g => g.First())
            .OrderBy(g => _first.Contains(g.Key) ? 0 : 1).ThenBy(g => g.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
        if (games.Count == 0) { AddNote("There are no games in your library yet."); return; }
        int count = games.Count(g => _c.Games.Contains(g.Key));
        AddNote(count == 1 ? "1 game in this collection." : count + " games in this collection.");
        foreach (var game in games)
        {
            var g = game;
            bool inside = _c.Games.Contains(g.Key);
            AddRow(g.Name, inside ? "In the collection  ✓" : null, inside ? "\uE73E" : "\uE710", click: () =>
            {
                if (!_c.Games.Remove(g.Key)) _c.Games.Add(g.Key);
                Host.Library.Save();
                Rebuild();
            }, subtitle: g.IsInstalled ? g.SourceName : "Not installed");
        }
    }

    public override void OnClosed()
    {
        Host.NotifyLibraryChanged();
        base.OnClosed();
    }
}
