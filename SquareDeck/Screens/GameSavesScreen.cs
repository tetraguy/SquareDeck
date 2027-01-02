using System.IO;
using SquareDeck.Services;

namespace SquareDeck.Screens;

/// <summary>A game's saves (its options, Manage): where they are, copies of them, and putting one back.</summary>
public sealed class GameSavesScreen : ListScreen
{
    private readonly Game _game;
    private List<(string Folder, int Files, long Size, DateTime? Changed)>? _places;
    private List<SaveCopy> _copies = new();

    public GameSavesScreen(Game game) : base("Game saves") { _game = game.Actual; }

    public override void OnShown()
    {
        Rebuild();
        _ = LoadAsync();
    }

    private async Task LoadAsync()
    {
        try
        {
            (_places, _copies) = await Task.Run(() => (GameSaves.Places(_game).Select(p => { var l = GameSaves.Look(p); return (p, l.Files, l.Size, l.Changed); }).ToList(), GameSaves.List(_game)));
        }
        catch (Exception ex) { CrashLog.Write("Looking for saves", ex); _places ??= new(); }
        if (Host.IsTop(this)) Rebuild();
    }

    protected override void Build()
    {
        AddNote(_game.Name);
        if (_places == null) { AddNote("Looking for its saves\u2026"); return; }

        AddHeader("Where they are");
        if (_places.Count == 0) AddNote("SquareDeck couldn't find this game's saves. If you know the folder, choose it below. (Nothing may be there until you've played it.)");
        foreach (var place in _places)
        {
            string folder = place.Folder;
            AddRow(Path.GetFileName(folder), SystemStats.Bytes(place.Size), "\uE8B7", click: () => Host.Push(new ExplorerScreen(folder)),
                subtitle: folder + (place.Changed is { } when ? "  \u00B7  " + Ui.Ago(when) : ""));
        }
        AddRow("Save folder", GameSaves.Chosen(_game) != null ? "Chosen by you" : "Found by itself", "\uE838", click: () => _ = ChooseFolderAsync(),
            subtitle: "Choose it yourself if the one found isn't right");

        AddHeader("Copies");
        if (_places.Count > 0) AddRow("Back up now", null, "\uE74E", click: () => _ = BackUpAsync(), subtitle: "Copies you make yourself stay until you delete them");
        if (_copies.Count == 0) AddNote("None yet.");
        foreach (var copy in _copies)
            AddRow(copy.When.ToString("MMM d, h:mm tt"), SystemStats.Bytes(copy.Size), copy.Manual ? "\uE74E" : "\uE81C", click: () => _ = OpenAsync(copy), subtitle: copy.Reason);
        if (_copies.Count > 0) AddRow("Open the folder", null, "\uE838", click: () => Host.Push(new ExplorerScreen(GameSaves.FolderFor(_game))));
    }

    private async Task BackUpAsync()
    {
        bool made = false;
        try { await Host.RunBusyAsync("Copying the saves\u2026", async () => made = await GameSaves.BackUpAsync(_game)); }
        catch (Exception ex) { await Host.AskAsync("Couldn't copy the saves", ex.Message, "OK"); return; }
        await LoadAsync();
        if (!made) await Host.AskAsync("Nothing new to copy", _copies.Count > 0 ? "The saves haven't changed since the newest copy." : "There are no saves yet. Play the game first.", "OK");
    }

    private async Task ChooseFolderAsync()
    {
        if (GameSaves.Chosen(_game) is { } now)
        {
            int pick = await Host.AskAsync("Save folder", now, "Choose another folder", "Find it by itself again");
            if (pick < 0) return;
            if (pick == 1) { GameSaves.Choose(_game, null); _places = null; Rebuild(); await LoadAsync(); return; }
        }
        if (await Host.PickFolderAsync("Choose the folder with its saves") is not { Length: > 0 } folder || !Directory.Exists(folder)) return;
        string full = Path.GetFullPath(folder).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
        bool tooWide = Path.GetPathRoot(full) == full ||
            new[] { Environment.SpecialFolder.UserProfile, Environment.SpecialFolder.MyDocuments, Environment.SpecialFolder.LocalApplicationData, Environment.SpecialFolder.ApplicationData, Environment.SpecialFolder.Windows, Environment.SpecialFolder.ProgramFiles }
                .Select(Environment.GetFolderPath).Where(p => p.Length > 0).Any(p => (p + Path.DirectorySeparatorChar).StartsWith(full, StringComparison.OrdinalIgnoreCase)) ||
            (!string.IsNullOrEmpty(_game.InstallDir) && (Path.GetFullPath(_game.InstallDir).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar).StartsWith(full, StringComparison.OrdinalIgnoreCase));
        if (tooWide)
        {
            await Host.AskAsync("That folder holds more than the saves", "Choose the folder inside it (or in your user folder) that holds only the saves.", "OK");
            return;
        }
        GameSaves.Choose(_game, folder);
        _places = null;
        Rebuild();
        await LoadAsync();
    }

    private async Task OpenAsync(SaveCopy copy)
    {
        string about = Loc.F("Files: {0}.", copy.Files) + " " + Loc.T("Putting it back replaces the saves there now. Those are copied first.");
        if (_game.IsSteam) about += " " + Loc.T("With Steam Cloud, Steam may ask which saves to keep the next time you play: choose the ones on this device.");
        int pick = await Host.AskAsync(copy.When.ToString("dddd, MMM d, h:mm tt"), about, "Put it back", "Delete this copy", "Cancel");
        if (pick == 0)
        {
            if (_game.IsRunning) { await Host.AskAsync("Close the game first", "Its saves can't be changed while it's running.", "OK"); return; }
            try { await Host.RunBusyAsync("Putting the saves back\u2026", () => GameSaves.RestoreAsync(_game, copy)); }
            catch (Exception ex) { await Host.AskAsync("Couldn't put the saves back", ex.Message, "OK"); await LoadAsync(); return; }
            Host.ShowToast("GAME SAVES", "The copy is back in place", _game.Name, "", "success", game: _game, remember: false);
            await LoadAsync();
        }
        else if (pick == 1)
        {
            if (await Host.AskAsync("Delete this copy?", "It can't be brought back. The game's own saves aren't touched.", "Delete", "Cancel") != 0) return;
            try { File.Delete(copy.File); } catch (Exception ex) { await Host.AskAsync("Couldn't delete it", ex.Message, "OK"); }
            await LoadAsync();
        }
    }
}
