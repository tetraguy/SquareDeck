using System.IO;
using System.Windows;
using System.Windows.Controls;
using SquareDeck.Services;

namespace SquareDeck.Screens;

/// <summary>
/// A recomp's own settings (resolution, V-Sync, frame rate and so on), changed here instead of in its files: left and
/// right step through the choices, A shows them all. Saved straight away.
/// </summary>
public sealed class RecompSettingsScreen : ListScreen
{
    private readonly RecompInstall _install;
    private RecompConfig? _config;
    private string? _problem;
    private bool _loaded, _running, _advanced, _busy;
    private readonly Dictionary<Button, RecompSetting> _rows = new();

    public RecompSettingsScreen(RecompInstall install) : base("Game settings") => _install = install;

    public override void OnShown()
    {
        base.OnShown();
        _ = LoadAsync();
    }

    private async Task LoadAsync()
    {
        try
        {
            (_config, _running) = await Task.Run(() => (RecompConfig.Load(_install), RecompPaths.IsRunning(_install)));
            _problem = null;
        }
        catch (Exception ex) { _problem = ex.Message; }
        _loaded = true;
        if (Host.IsTop(this)) RebuildFromTop();
    }

    protected override void Build()
    {
        _rows.Clear();
        AddNote(_install.Name);
        if (!_loaded) { AddNote("Reading its settings…"); return; }
        if (_problem != null) { AddNote("Its settings couldn't be read: " + _problem); return; }
        if (_config == null) { AddNote("Recomp Zone's list has no settings for this version."); return; }
        if (_config.StartFirst) { AddNote("The game makes its settings file the first time it runs. Start it once, then come back here."); return; }
        if (_running) AddNote("The game is running. Close it before changing anything here, or it may put its own settings back when it closes.");

        try
        {
            string? group = null;
            foreach (var s in _config.Settings.Where(s => _advanced || !s.Advanced))
            {
                if (group == null || s.Group != group) AddHeader(s.Group.Length > 0 ? s.Group : "Settings");
                group = s.Group;
                bool on = _config.Applies(s);
                var row = RowFor(s.Label, _config.Shown(s), GlyphFor(s), () => _ = ChooseAsync(s), s.Help.Length > 0 ? s.Help : null, enabled: on);
                if (on) _rows[row] = s;
            }
        }
        catch (Exception ex) { AddNote("Its settings couldn't be read: " + ex.Message); return; }

        AddHeader("More");
        if (_config.Settings.Any(s => s.Advanced))
            AddRow(_advanced ? "Hide advanced settings" : "Show advanced settings", null, "\uE712", click: () => { _advanced = !_advanced; Rebuild(); });
        AddRow("Reset to defaults", null, "\uE777", click: () => _ = ResetAsync(), subtitle: "Puts every setting on this page back to the developer's own");
        AddNote("These are the game's own settings, so they're the same ones its menus show. Left and right change one; A lists the choices.");
    }

    private static string GlyphFor(RecompSetting s)
    {
        string words = (s.Label + " " + s.Group).ToLowerInvariant();
        return words.Contains("volume") || words.Contains("audio") || words.Contains("sound") || words.Contains("music") ? "\uE767"
            : words.Contains("control") || words.Contains("stick") || words.Contains("vibration") || words.Contains("rumble") ? "\uE7FC"
            : words.Contains("language") ? "\uE774"
            : words.Contains("resolution") || words.Contains("window") || words.Contains("screen") || words.Contains("display") || words.Contains("aspect") ? "\uE7F4"
            : words.Contains("fps") || words.Contains("frame") || words.Contains("sync") ? "\uE916" : "\uE713";
    }

    private async Task ChooseAsync(RecompSetting s)
    {
        if (_config is not { } config || _busy) return;
        int now = config.Current(s);
        int choice = await Host.AskAsync(s.Label, s.Help.Length > 0 ? s.Help : null, s.Choices.Select((c, i) => (i == now ? "\u2713  " : "") + c.Label).ToArray());
        if (choice >= 0 && choice < s.Choices.Count) await ApplyAsync(s, choice);
    }

    private async Task ApplyAsync(RecompSetting s, int choice)
    {
        if (_config is not { } config || _busy) return;
        _busy = true;
        try
        {
            await Task.Run(() => config.Choose(s, choice));
            if (s.IsArgs) UpdateHomeTile();
        }
        catch (Exception ex) { await Host.AskAsync("Couldn't change it", ex.Message, "OK"); }
        finally { _busy = false; }
        if (Host.IsTop(this)) Rebuild();
    }

    private async Task ResetAsync()
    {
        if (_config is not { } config || _busy) return;
        if (await Host.AskAsync("Reset to defaults?", "Every setting on this page goes back to the developer's own.", "Cancel", "Reset") != 1) return;
        _busy = true;
        try { await Task.Run(config.Reset); UpdateHomeTile(); }
        catch (Exception ex) { await Host.AskAsync("Couldn't reset them", ex.Message, "OK"); }
        finally { _busy = false; }
        if (Host.IsTop(this)) Rebuild();
    }

    private string? _tileArgs = null;

    /// <summary>Settings passed to the program when it starts go on its Home tile too, unless the tile has options of its own.</summary>
    private void UpdateHomeTile()
    {
        if (Host.Library.CustomGames.FirstOrDefault(c => c.Id == "recomp-" + _install.Id) is not { } tile) return;
        string now = StartOptions(_install.Id);
        bool ours = string.IsNullOrWhiteSpace(tile.Arguments) || tile.Arguments == _tileArgs;
        _tileArgs = now;
        if (!ours || (tile.Arguments ?? "") == now) return;
        tile.Arguments = now.Length > 0 ? now : null;
        Host.UpdateCustomGame(tile);
    }

    /// <summary>The start options its settings make, as they're written on a tile.</summary>
    internal static string StartOptions(string id) =>
        string.Join(' ', (RecompPrefs.Current.StartArgs.GetValueOrDefault(id) ?? new()).Select(a => a.Length > 0 && !a.Any(c => char.IsWhiteSpace(c) || c == '"') ? a : "\"" + a.Replace("\"", "\\\"") + "\""));

    public override bool OnAction(NavAction action)
    {
        if (action is NavAction.Left or NavAction.Right && _config is { } config && System.Windows.Input.Keyboard.FocusedElement is Button b && _rows.TryGetValue(b, out var s))
        {
            _tileArgs ??= StartOptions(_install.Id);
            int now = config.Current(s), next = now < 0 ? 0 : now + (action == NavAction.Right ? 1 : -1);
            if (next >= 0 && next < s.Choices.Count) _ = ApplyAsync(s, next);
            return true;
        }
        _tileArgs ??= StartOptions(_install.Id);
        return base.OnAction(action);
    }
}

/// <summary>Copies of a recomp's saves: made by SquareDeck before updates and after playing, or here; and put back from here.</summary>
public sealed class RecompSavesScreen : ListScreen
{
    private readonly RecompInstall _install;
    private List<RecompBackup>? _copies;

    public RecompSavesScreen(RecompInstall install) : base("Save backups") => _install = install;

    public override void OnShown()
    {
        base.OnShown();
        _ = LoadAsync();
    }

    private async Task LoadAsync()
    {
        try { _copies = await Task.Run(() => RecompSaves.List(_install.Id)); }
        catch (Exception) { _copies = new(); }
        if (Host.IsTop(this)) Rebuild();
    }

    protected override void Build()
    {
        var prefs = RecompPrefs.Current;
        bool known = RecompSaves.Known(_install);
        string? chosen = RecompSaves.ChosenFolder(_install.Id);
        AddNote(_install.Name);
        if (!known) AddNote("Recomp Zone's list doesn't say where this one keeps its saves. Choose its save folder, and SquareDeck copies it from then on.");
        else AddRow("Back up now", null, "\uE74E", click: () => _ = BackUpAsync(), subtitle: "Copies you make yourself stay until you delete them");
        AddRow("Save folder", chosen ?? (known ? "Found by itself" : "Not known"), "\uE838", click: () => _ = ChooseFolderAsync(chosen != null),
            subtitle: "Where the game keeps its saves");
        AddRow("Back up by itself", prefs.BackUpSaves ? "On" : "Off", "\uE895", click: () => { prefs.BackUpSaves = !prefs.BackUpSaves; prefs.Save(); Rebuild(); },
            subtitle: "For every recomp: before an update, before uninstalling and after playing. The newest 10 are kept");

        AddHeader("Copies");
        if (_copies == null) { AddNote("Looking…"); return; }
        if (_copies.Count == 0) AddNote("None yet.");
        foreach (var copy in _copies)
            AddRow(copy.When.ToString("MMM d, h:mm tt"), SystemStats.Bytes(copy.Size), copy.Manual ? "\uE74E" : "\uE81C", click: () => _ = OpenAsync(copy),
                subtitle: copy.Reason + (copy.Tag.Length > 0 ? "  \u00B7  " + copy.Tag : ""));
        if (_copies.Count > 0) AddRow("Open the folder", null, "\uE838", click: () => Host.Push(new ExplorerScreen(RecompSaves.FolderFor(_install.Id))));
    }

    private async Task BackUpAsync()
    {
        bool made = false;
        try { await Host.RunBusyAsync("Copying the saves…", async () => made = await RecompSaves.BackUpAsync(_install, "Made by you", manual: true)); }
        catch (Exception ex) { await Host.AskAsync("Couldn't copy the saves", ex.Message, "OK"); return; }
        await LoadAsync();
        if (!made)
            await Host.AskAsync("Nothing new to copy", _copies?.Count > 0 ? "The saves haven't changed since the newest copy." : "There are no saves yet. Play the game first.", "OK");
    }

    private async Task ChooseFolderAsync(bool chosen)
    {
        if (chosen)
        {
            int pick = await Host.AskAsync("Save folder", RecompSaves.ChosenFolder(_install.Id), "Choose another folder", "Find it by itself again");
            if (pick < 0) return;
            if (pick == 1) { RecompPrefs.Current.SaveFolders.Remove(_install.Id); RecompPrefs.Current.Save(); Rebuild(); return; }
        }
        if (await Host.PickFolderAsync("Choose the folder with its saves") is not { Length: > 0 } folder || !Directory.Exists(folder)) return;
        string Slash(string p) => Path.GetFullPath(p).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
        if (Slash(_install.Program).StartsWith(Slash(folder), StringComparison.OrdinalIgnoreCase))
        {
            await Host.AskAsync("That's the whole game", "Choose the folder inside it (or in your user folder) that holds only the saves.", "OK");
            return;
        }
        RecompPrefs.Current.SaveFolders[_install.Id] = folder;
        RecompPrefs.Current.Save();
        Rebuild();
    }

    private async Task OpenAsync(RecompBackup copy)
    {
        int pick = await Host.AskAsync(copy.When.ToString("dddd, MMM d, h:mm tt"), Loc.F("Files: {0}.", copy.Files) + " " + Loc.T("Putting it back replaces the saves there now. Those are copied first."), "Put it back", "Delete this copy");
        if (pick == 0)
        {
            try { await Host.RunBusyAsync("Putting the saves back…", () => RecompSaves.RestoreAsync(_install, copy)); }
            catch (Exception ex) { await Host.AskAsync("The saves weren't put back", ex.Message, "OK"); await LoadAsync(); return; }
            await LoadAsync();
            Host.ShowToast("Recomp Zone", _install.Name, "Its saves are back.", "", "info");
        }
        else if (pick == 1)
        {
            if (await Host.AskAsync("Delete this copy?", "This can't be undone.", "Cancel", "Delete") != 1) return;
            try { File.Delete(copy.File); } catch (Exception ex) { await Host.AskAsync("Couldn't delete it", ex.Message, "OK"); }
            await LoadAsync();
        }
    }
}
