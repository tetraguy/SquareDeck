using System.Collections.ObjectModel;
using System.IO;
using System.Net.Http;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using SquareDeck.Screens;
using SquareDeck.Services;

namespace SquareDeck;

// MainWindow, continued: the library and cover art (split out of MainWindow.xaml.cs in 9.2.7; same class).
public partial class MainWindow
{
    // ================================================================ library

    public int GameCount => _steam.Count(g => !IsHidden(g));

    /// <summary>Raised when games, titles, favorites or categories change, so open pages can refresh.</summary>
    public event Action? LibraryChanged;

    /// <summary>Every game in the library: Steam, other stores and custom games, minus the ones removed from the list.</summary>
    public IEnumerable<Game> AllGames =>
        _steam.Concat(_external).Where(g => !IsHidden(g)).Concat(_custom);

    public string? CategoryOf(Game item)
    {
        var c = Library.Find(item.Key)?.Category;
        return string.IsNullOrWhiteSpace(c) ? null : c;
    }

    /// <summary>Categories currently used by at least one game, A to Z.</summary>
    public List<string> Categories => AllGames
        .Select(CategoryOf)
        .Where(c => c != null)
        .Select(c => c!)
        .Distinct(StringComparer.OrdinalIgnoreCase)
        .OrderBy(c => c, StringComparer.CurrentCultureIgnoreCase)
        .ToList();

    /// <summary>Refreshes the home row and tells open pages that the library changed.</summary>
    internal void NotifyLibraryChanged()
    {
        PruneNotInstalled();
        ApplyView();
        LibraryChanged?.Invoke();
    }

    public int HiddenCount => Library.Items.Values.Count(o => o.Hidden);

    private bool IsHidden(Game g) => Library.Find(g.Key)?.Hidden == true;

    /// <summary>Rescans Steam and reloads covers. Optionally returns before the covers have finished.</summary>
    public async Task ReloadAsync(bool waitForArt = true)
    {
        _loadCts?.Cancel();
        var cts = _loadCts = new CancellationTokenSource();
        var ct = cts.Token;
        _externalLoaded = false;

        StatusText.Text = "Scanning Steam library…";

        List<Game> found;
        var ids = await Task.Run(SteamLibrary.InstalledIds); // before the games: one that appears in between is then seen as new
        if (ct.IsCancellationRequested) return;
        try
        {
            found = await Task.Run(SteamLibrary.GetInstalledGames, ct);
        }
        catch (OperationCanceledException) { return; }
        catch (Exception ex)
        {
            found = new List<Game>();
            StatusText.Text = "Could not read the Steam library: " + ex.Message;
        }
        if (ct.IsCancellationRequested) return;

        TakeSavedChoices(found);

        // 6.3: Steam games' banners, logos and tall covers now come from Steam itself. Once, the ones downloaded from
        // SteamGridDB before are let go, so Steam's are fetched in their place (pictures you picked stay).
        if (!Settings.SteamArtworkFirst)
        {
            var steamGames = found.Where(g => g.IsSteam).ToList();
            await Task.Run(() => SteamGridDbClient.ForgetDownloadedArt(steamGames));
            Settings.SteamArtworkFirst = true;
            Settings.Save();
        }

        _steam.Clear();
        _steam.AddRange(found);
        _steamSeen = ids ?? new HashSet<int>(); // games installed from now on are added as they appear
        _steamTries = 0;
        SyncApps();
        SyncCustomGames();
        NotifyLibraryChanged();
        RestoreSpot(); // 9.2.7: the first time, the tab, game and page you left SquareDeck on
        BootShowReady(); // the startup animation can leave

        var art = WithSkeletons(LoadArtAsync(found, ct));
        var others = WithSkeletons(LoadExternalGamesAsync(ct));
        // Once every launcher's games are in: new ones get Genie answers ready in the background.
        _ = others.ContinueWith(_ => Dispatcher.BeginInvoke(() => { GeniePrep.NoteLibrary(AllGames); RestoreSpot(); }), TaskScheduler.Default);
        if (waitForArt) await Task.WhenAll(art, others);
    }

    /// <summary>Finds games from the other launchers (slower than Steam, so it runs after the row is up).</summary>
    private async Task LoadExternalGamesAsync(CancellationToken ct)
    {
        List<Game> found;
        try
        {
            found = Settings.OtherStores
                ? await Task.Run(() => ExternalStores.ScanAsync(ct, Settings.DisabledStores.ToHashSet()), ct)
                : new List<Game>();
        }
        catch (Exception)
        {
            if (!ct.IsCancellationRequested) _externalLoaded = true;
            return;
        }
        if (ct.IsCancellationRequested) return;

        TakeSavedPlay(found);
        _external.Clear();
        _external.AddRange(found);
        _externalLoaded = true;
        NotifyLibraryChanged();
        await LoadExternalArtAsync(found, ct);
    }

    /// <summary>The name, favorite and last played date kept for games of the other launchers.</summary>
    private void TakeSavedPlay(List<Game> games)
    {
        TakeSavedChoices(games);
        foreach (var g in games)
            if (Library.Find(g.Key)?.LastPlayed is DateTime played && played > g.RecentAt) g.RecentAt = played;
    }

    private async Task LoadExternalArtAsync(List<Game> found, CancellationToken ct)
    {
        // Covers: the user's own pick, else SteamGridDB looked up by the game's title.
        try
        {
            using var client = new SteamGridDbClient(Settings.SteamGridDbApiKey);
            foreach (var g in found)
            {
                if (ct.IsCancellationRequested) return;
                var custom = CustomCoverPath(g);
                if (SteamGridDbClient.IsIconFile(custom)) { await ShowIconFileAsync(g, custom!); continue; }
                var path = custom
                           ?? await Task.Run(() => client.GetCoverByNameAsync(g.Key, g.OriginalName, ct), ct);
                if (path != null) { int size = HomeCoverDecode; g.Cover = await Task.Run(() => ImageLoader.FromFile(path, size), ct); }
                else await UseIconAsync(g, client, ct);
            }
        }
        catch (Exception)
        {
            // Offline or a rejected key: tiles keep showing their titles.
        }
    }

    public async Task RedownloadArtAsync()
    {
        _loadCts?.Cancel();
        await Task.Run(SteamGridDbClient.ClearCache);
        await ReloadAsync();
    }

    /// <summary>The games hidden from Home and the library (Options > Remove from library), by name.</summary>
    public List<Game> HiddenGames() => _steam.Concat(_external).Where(IsHidden).OrderBy(g => g.Name, StringComparer.CurrentCultureIgnoreCase).ToList();

    /// <summary>Brings one hidden game back.</summary>
    public void Unhide(Game game)
    {
        if (Library.Find(game.Key) is { } entry) entry.Hidden = false;
        Library.Save();
        NotifyLibraryChanged();
    }

    public void RestoreHidden()
    {
        foreach (var o in Library.Items.Values) o.Hidden = false;
        Library.Save();
        NotifyLibraryChanged();
    }

    /// <summary>Makes the app tiles match the saved list, reusing tiles that already exist.</summary>
    private void SyncApps()
    {
        var existing = _apps.ToDictionary(a => a.LaunchId, StringComparer.OrdinalIgnoreCase);
        _apps.Clear();
        foreach (var entry in Library.Apps)
        {
            if (!existing.TryGetValue(entry.AppId, out var app))
            {
                app = new Game { Kind = ItemKind.App, LaunchId = entry.AppId, OriginalName = entry.Name, Name = entry.Name };
                _ = RefreshCoverAsync(app);
            }
            var o = Library.Find(app.Key);
            app.Name = string.IsNullOrWhiteSpace(o?.Title) ? entry.Name : o.Title;
            app.IsFavorite = o?.Favorite == true;
            _apps.Add(app);
        }
    }

    /// <summary>Makes the custom-game tiles match the saved list, reusing tiles that already exist.</summary>
    private void SyncCustomGames()
    {
        var existing = _custom.ToDictionary(c => c.LaunchId);
        _custom.Clear();
        foreach (var entry in Library.CustomGames)
        {
            if (!existing.TryGetValue(entry.Id, out var game) || game.LaunchPath != entry.Path || (game.LaunchArgs ?? "") != (entry.Arguments ?? ""))
            {
                game = new Game
                {
                    Kind = ItemKind.Custom,
                    LaunchId = entry.Id,
                    LaunchPath = entry.Path,
                    LaunchArgs = string.IsNullOrWhiteSpace(entry.Arguments) ? null : entry.Arguments,
                    InstallDir = Path.GetDirectoryName(entry.Path),
                    OriginalName = entry.Name,
                    Name = entry.Name
                };
                _ = RefreshCoverAsync(game);
            }
            var o = Library.Find(game.Key);
            game.Name = string.IsNullOrWhiteSpace(o?.Title) ? entry.Name : o.Title;
            game.IsFavorite = o?.Favorite == true;
            game.RecentAt = o?.LastPlayed ?? entry.AddedAt;
            if (entry.ReleaseYear is int year) game.ReleaseYear = year;
            _custom.Add(game);
        }
    }

    public void AddCustomGame(string id, string name, string programPath, string? coverPath, string? arguments = null)
    {
        Library.CustomGames.Add(new CustomGame { Id = id, Name = name, Path = programPath, Arguments = string.IsNullOrWhiteSpace(arguments) ? null : arguments, AddedAt = DateTime.Now });
        if (coverPath != null) Library.For("custom:" + id).CoverPath = coverPath;
        Library.Save();
        SyncCustomGames();
        NotifyLibraryChanged();
    }

    /// <summary>Saves changes to a game added by hand (Edit information) and refreshes its tile.</summary>
    public void UpdateCustomGame(CustomGame entry)
    {
        Library.Save();
        SyncCustomGames();
        NotifyLibraryChanged();
    }

    private void RemoveCustomGame(Game game)
    {
        SetCustomCover(game, null); // also deletes its image file
        Library.CustomGames.RemoveAll(c => c.Id == game.LaunchId);
        Library.Items.Remove(game.Key);
        Library.Save();
        SyncCustomGames();
        NotifyLibraryChanged();
    }

    public bool HasApp(string appId) =>
        Library.Apps.Any(a => string.Equals(a.AppId, appId, StringComparison.OrdinalIgnoreCase));

    public void AddApp(string name, string appId)
    {
        if (HasApp(appId)) return;
        Library.Apps.Add(new AppEntry { Name = name, AppId = appId });
        Library.Save();
        SyncApps();
        ApplyView();
    }

    public void RemoveApp(string appId)
    {
        Library.Apps.RemoveAll(a => string.Equals(a.AppId, appId, StringComparison.OrdinalIgnoreCase));
        Library.Items.Remove("app:" + appId);
        Library.Save();
        SyncApps();
        ApplyView();
    }

    /// <summary>Fills the home row for the current view, keeping the same tile selected when possible.</summary>
    private void ApplyView()
    {
        var selectedKey = (GameList.SelectedItem as Game)?.Key;
        // Games suspended before SquareDeck was closed (or force-closed) are still suspended, and were still on its
        // list, but the list was only matched to the library once, at start, before the library had loaded: so they
        // came back looking like games that weren't running. Matched every time the row is built now.
        try
        {
            bool any = QuickResume.Count > 0;
            foreach (var g in AllGames)
            {
                bool held = any && QuickResume.IsSuspended(g.Key);
                if (g.IsSuspended != held) g.IsSuspended = held;
            }
        }
        catch (Exception) { }

        IEnumerable<Game> items = _mode switch
        {
            HomeView.Favorites => Settings.HomeCollections ? CollectionRow() : AllGames.Concat(_apps).Where(g => g.IsFavorite),
            // The app opened last comes first. From ten apps on, the row ends with More apps, which holds Add app.
            HomeView.Apps => _apps.Count >= HomeAppCount
                ? _apps.OrderByDescending(a => a.RecentAt).Take(HomeAppCount).Append(_moreAppsTile)
                : _apps.OrderByDescending(a => a.RecentAt).Append(_addTile),
            // Home: the most recently played / installed games, then the way in to everything else.
            _ => HomeRow()
        };

        _view.Clear();
        foreach (var g in items) _view.Add(g);

        ModeText.Text = _mode switch
        {
            HomeView.Favorites => FavoritesTitle(),
            HomeView.Apps => "Apps",
            _ => ""
        };
        if (_uiApplied is "bigpicture" or "desktop")
        {
            RowHeader.Text = BigPictureHeader(); // the label over the row names the page
            RowHeader.Visibility = RowHeader.Text.Length > 0 ? Visibility.Visible : Visibility.Collapsed; // none on Big Picture's Home (10.7.0)
        }
        if (_uiApplied == "bigpicture") Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(SyncBigCaption));
        if (IsStageLayout(_uiApplied)) Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(() => StageSync(false)));
        if (_uiApplied == "dashboard2") Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(() => DashboardSync(false)));
        if (_uiApplied == "katana") Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(() => KatanaSync(false))); // 10.5.0: blades for the new list

        if (_view.Count == 0)
        {
            EmptyText.Text = _openCollection != null ? "No games in this collection yet." : "No favorites yet.\nHighlight a game and press Y to add it.";
            EmptyText.Visibility = Visibility.Visible;
            InfoText.Text = "";
        }
        else
        {
            EmptyText.Visibility = Visibility.Collapsed;
            GameList.SelectedItem = _view.FirstOrDefault(g => g.Key == selectedKey) ?? _view[0];
        }
        UpdateButtonHighlight();
        ScrollSelectionIntoView();
        UpdateHomeHints(); // Details only where there are details to see
        if (Labs.On("dust")) RefreshDust();
    }

    /// <summary>"Continue playing" (if on), the most recent games, then the Game library tile.</summary>
    private IEnumerable<Game> HomeRow()
    {
        var recent = AllGames.OrderByDescending(g => g.RecentAt).ToList();
        var row = new List<Game>();

        // Only for a game that has actually been played or installed at a known time.
        // 10.5.0: not in Spotlight, where every game is one cover in the middle (the banner doesn't fit that row).
        if (Settings.ContinueTile && UiLayouts.Current != "spotlight" && recent.Count > 0 && recent[0].RecentAt > DateTime.MinValue)
        {
            // The game played (or installed) last, as one big tile with its artwork.
            var target = recent[0];
            if (_continueTile == null || !ReferenceEquals(_continueTile.Target, target))
            {
                _continueTile = new Game { Kind = ItemKind.ContinueTile, Target = target, Cover = target.Cover };
                _ = LoadContinueArtAsync(_continueTile);
            }
            _continueTile.Name = target.Name;
            // Made while the cover was put away during a game, or still loading: the cover stands in, and the wide hero
            // art is looked for again (10.6.3: it used to stay on the square or tall cover from then on).
            if (_continueTile.Cover == null && !_continueTile.Parked)
            {
                _continueTile.Cover = target.Cover;
                _continueTile.ContinueHasHero = false;
                _continueTile.ContinueHasCapsule = false;
                _continueTile.ContinueHeroTried = false;
            }
            if (!_continueTile.ContinueHasHero && !_continueTile.ContinueHeroTried && !_continueTile.Parked && !_lean) _ = LoadContinueArtAsync(_continueTile);
            _continueTile.IsRunning = target.IsRunning;
            _continueTile.Subtitle = ContinueSubtitle(target);
            FillContinueDetail(_continueTile, target);
            row.Add(_continueTile);
            row.AddRange(recent.Skip(1).Take(HomeGameCount - 1));
        }
        else
        {
            _continueTile = null;
            row.AddRange(recent.Take(HomeGameCount));
        }

        row.Add(_libraryTile);
        return row;
    }

    private string ContinueSubtitle(Game target)
    {
        if (target.IsRunning) return "Running now";
        if (QuickResume.IsSuspended(target.Key)) return "Suspended"; // 9.4.3
        var parts = new List<string> { "Last played " + Ui.Ago(target.RecentAt) };
        // The last session: how long it lasted.
        var last = Playtime.Sessions.LastOrDefault(x => x.Key == target.Key);
        if (last != null && last.Seconds >= 60) parts.Add(PlaytimeStore.Format(last.Seconds) + " last session");
        double week = Playtime.GamesInWeek(PlaytimeStore.WeekStart(DateTime.Now))
            .FirstOrDefault(g => g.Key == target.Key).Seconds;
        if (week >= 60) parts.Add(PlaytimeStore.Format(week) + " this week");
        return string.Join("  \u00B7  ", parts);
    }

    /// <summary>
    /// The Continue tile's second line and bar: play time in total, achievements (with a bar), where you are in it
    /// (the status you gave it), your rating, and the start of your newest note for it.
    /// </summary>
    private void FillContinueDetail(Game tile, Game target)
    {
        var parts = new List<string>();
        double total = Playtime.TotalSeconds(target.Key);
        if (total >= 60) parts.Add(PlaytimeStore.Format(total) + " played");
        double progress = -1;
        if (target.IsSteam && Achievements.ProgressOf(target.AppId) is { Total: > 0 } a)
        {
            parts.Add($"{a.Unlocked} of {a.Total} achievements");
            progress = (double)a.Unlocked / a.Total;
        }
        var o = Library.Find(target.Key);
        if (o?.Status is { Length: > 0 } status) parts.Add(char.ToUpper(status[0]) + status[1..]);
        if (o is { Rating: > 0 }) parts.Add(new string('\u2605', Math.Clamp(o.Rating, 1, 5)));
        if (o?.Notes is { Length: > 0 } notes)
        {
            string line = notes.Split('\n').Select(l => l.Trim()).LastOrDefault(l => l.Length > 0 && !l.EndsWith(":")) ?? "";
            if (line.Length > 0) parts.Add("\u201C" + (line.Length > 48 ? line[..48] + "\u2026" : line) + "\u201D");
        }
        tile.ContinueDetail = string.Join("  \u00B7  ", parts);
        tile.ContinueProgress = progress;
    }

    /// <summary>The wide tile looks best with wide artwork; until it arrives it shows the square cover.</summary>
    private async Task LoadContinueArtAsync(Game tile)
    {
        var target = tile.Target!;
        if (tile.ContinueArtLoading) return; // already being looked for
        tile.ContinueArtLoading = true;
        try
        {
            // The game's header capsule, which has its logo in it; the hero art (with the logo over it) when there's none.
            var (art, capsule) = await Task.Run(async () =>
            {
                using var client = new SteamGridDbClient(Settings.SteamGridDbApiKey);
                string? header = null;
                try { header = await client.GetHeaderAsync(target, CancellationToken.None); } catch (Exception) { }
                if (header != null && ImageLoader.FromFile(header, 920) is { } picture) return (picture, true);
                var path = await client.GetHeroAsync(target, CancellationToken.None);
                return (path == null ? null : ImageLoader.FromFile(path, 1280), false);
            });
            if (art != null)
            {
                tile.Cover = art;
                tile.ContinueHasHero = true;
                tile.ContinueHasCapsule = capsule;
                if (capsule) tile.ContinueLogo = null;
            }
            else if (tile.Cover == null) tile.Cover = target.Cover;
        }
        catch (Exception)
        {
            tile.Cover ??= target.Cover;
        }
        finally { tile.ContinueArtLoading = false; tile.ContinueHeroTried = true; }
        if (tile.HasContinueLogo) return; // 10.6.3: only the picture was looked for again
        // The logo goes where the name was.
        try
        {
            var logo = await Task.Run(async () =>
            {
                using var client = new SteamGridDbClient(Settings.SteamGridDbApiKey);
                var path = await client.GetLogoAsync(target, CancellationToken.None);
                return path == null ? null : ImageLoader.FromFile(path, 720);
            });
            if (logo != null) tile.ContinueLogo = logo;
        }
        catch (Exception) { }
    }

    private void SetMode(HomeView mode)
    {
        _mode = mode;
        _openCollection = null;
        _favoritesSwitched = false;
        _scrollTarget = 0;
        GameList.SelectedItem = null;
        ApplyView();
    }

    // ================================================================ cover art

    private async Task LoadArtAsync(List<Game> games, CancellationToken ct)
    {
        using var client = new SteamGridDbClient(Settings.SteamGridDbApiKey);
        using var gate = new SemaphoreSlim(4);
        int done = 0;
        string? error = null;

        async Task LoadOne(Game game)
        {
            try
            {
                await gate.WaitAsync(ct);
            }
            catch (OperationCanceledException) { return; }

            try
            {
                var custom = CustomCoverPath(game);
                bool customIcon = SteamGridDbClient.IsIconFile(custom);
                if (customIcon) custom = null; // shown as an icon below, once the rest has loaded
                if (error != null)
                {
                    // e.g. bad API key: don't hammer the server, but still show what we have on disk.
                    var local = custom ?? SteamGridDbClient.FindCachedCover(game.AppId);
                    if (local != null) { int size = HomeCoverDecode; game.Cover = await Task.Run(() => ImageLoader.FromFile(local, size), ct); }
                    return;
                }

                int coverSize = HomeCoverDecode; // 9.2.7: the size it's drawn at
                var (info, image) = await Task.Run(async () =>
                {
                    var r = await client.GetAsync(game.AppId, ct);
                    var path = custom ?? r.CoverPath;
                    var img = path == null ? null : ImageLoader.FromFile(path, coverSize);
                    if (img == null && path != null && custom == null)
                    {
                        // Truncated download: drop it so it is fetched again next time.
                        try { File.Delete(path); } catch (IOException) { } catch (UnauthorizedAccessException) { }
                    }
                    return (r.Info, img);
                }, ct);

                if (ct.IsCancellationRequested) return;
                if (customIcon) await ShowIconFileAsync(game, CustomCoverPath(game)!);
                else if (image != null) game.Cover = image;
                else await UseIconAsync(game, client, ct); // no square cover exists: show the game's icon
                if (info?.ReleaseYear != null) game.ReleaseYear = info.ReleaseYear;
                if (ReferenceEquals(GameList.SelectedItem, game)) InfoText.Text = game.InfoLine;
            }
            catch (OperationCanceledException) { }
            catch (UnauthorizedAccessException)
            {
                error = "SteamGridDB rejected the API key. Check it in Settings.";
            }
            catch (HttpRequestException)
            {
                error ??= "Couldn't reach SteamGridDB. Showing saved covers only.";
            }
            catch (Exception)
            {
                // One bad title should not stop the rest.
            }
            finally
            {
                gate.Release();
                done++;
                if (!ct.IsCancellationRequested && error == null)
                    StatusText.Text = $"Loading covers {done}/{games.Count}";
            }
        }

        await Task.WhenAll(games.Select(LoadOne));
        if (ct.IsCancellationRequested) return;

        // Nothing to say when all went well.
        StatusText.Text = error ?? "";
    }

    /// <summary>
    /// When a game has no square cover, shows its icon instead, centered on a gradient of the icon's
    /// colors: SteamGridDB's icon, else Steam's own cached one, else the program's icon.
    /// </summary>
    private async Task UseIconAsync(Game game, SteamGridDbClient? client, CancellationToken ct)
    {
        try
        {
            bool fromGrid = false;
            var (icon, gradient) = await Task.Run(async () =>
            {
                System.Windows.Media.Imaging.BitmapSource? source = null;

                if (client != null)
                {
                    try
                    {
                        var path = await client.GetIconAsync(game, ct);
                        if (path != null) source = ImageLoader.FromFile(path, 512) as System.Windows.Media.Imaging.BitmapSource;
                        fromGrid = source != null;
                    }
                    catch (Exception e) when (e is not OperationCanceledException) { }
                }

                if (source == null && game.IsSteam && SteamLibrary.FindSteamPath() is string steam)
                {
                    var cached = Path.Combine(steam, "appcache", "librarycache", game.AppId + "_icon.jpg");
                    if (File.Exists(cached)) source = ImageLoader.FromFile(cached, 256) as System.Windows.Media.Imaging.BitmapSource;
                }

                if (source == null && game.LaunchPath.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) && File.Exists(game.LaunchPath))
                    source = ShellThumb.Get(game.LaunchPath, 256);
                if (source == null && game.LaunchPath.StartsWith(@"shell:AppsFolder\", StringComparison.OrdinalIgnoreCase))
                    source = ShellThumb.Get(game.LaunchPath, 256);

                return (source, source == null ? null : ImageLoader.GradientFrom(source));
            }, ct);

            if (icon == null || ct.IsCancellationRequested) return;
            game.TileBackground = gradient;
            game.Cover = icon;
            game.IconFills = fromGrid; // SteamGridDB artwork fills the tile; program icons stay centered
            game.UsesIcon = true;
        }
        catch (Exception)
        {
            // No icon either: the tile keeps showing the title.
        }
    }

    /// <summary>An icon chosen from SteamGridDB: centered on a wash of its own colors, like the automatic icon tiles.</summary>
    private async Task ShowIconFileAsync(Game item, string path)
    {
        var (icon, gradient) = await Task.Run(() =>
        {
            var source = ImageLoader.FromFile(path, 512) as System.Windows.Media.Imaging.BitmapSource;
            return (source, source == null ? null : ImageLoader.GradientFrom(source));
        });
        if (icon == null) return;
        item.TileBackground = gradient;
        item.Cover = icon;
        item.IconFills = true; // chosen from SteamGridDB: as big as the tile, like a cover
        item.IconIsSmall = false;
        item.UsesIcon = true;
    }

    private string? CustomCoverPath(Game item)
    {
        // After restoring a backup made elsewhere the saved path may not exist, but the file does in our folder.
        return Backup.Relocate(Library.Find(item.Key)?.CoverPath, SteamGridDbClient.CustomDir);
    }

    /// <summary>Reloads one tile's image: the user's own choice, else the default cover or app icon.</summary>
    private async Task RefreshCoverAsync(Game item)
    {
        var path = CustomCoverPath(item)
                   ?? (item.IsSteam ? SteamGridDbClient.FindCachedCover(item.AppId)
                       : item.IsExternal ? SteamGridDbClient.FindCachedCoverByName(item.Key)
                       : null);
        if (SteamGridDbClient.IsIconFile(path))
        {
            await ShowIconFileAsync(item, path!);
            return;
        }
        if (path != null)
        {
            int size = HomeCoverDecode;
            item.Cover = await Task.Run(() => ImageLoader.FromFile(path, size));
            item.UsesIcon = false;
            return;
        }

        if (!item.IsApp)
        {
            item.Cover = null;
            item.UsesIcon = false;
            await UseIconAsync(item, null, CancellationToken.None); // custom and other-store games: the program's icon
            return;
        }

        // Apps show their own icon, centered on a gradient made from the icon's colors.
        var (icon, gradient) = await Task.Run(() =>
        {
            var source = ShellThumb.BestForApp(item.LaunchId);
            return (source, source == null ? null : ImageLoader.GradientFrom(source));
        });
        bool small = icon != null && await Task.Run(() => ShellThumb.Detail(icon)) <= 64;
        item.TileBackground = gradient;
        item.IconIsSmall = small;
        item.IconFills = false;
        item.Cover = icon;
        item.UsesIcon = icon != null;
    }

    /// <summary>Sets (or with null, clears) the user's own image for a tile.</summary>
    public void SetCustomCover(Game item, string? path)
    {
        var o = Library.For(item.Key);
        var old = o.CoverPath;
        o.CoverPath = path;
        Library.Save();

        if (!string.IsNullOrEmpty(old) && old != path &&
            old.StartsWith(SteamGridDbClient.CustomDir, StringComparison.OrdinalIgnoreCase))
        {
            try { File.Delete(old); } catch (IOException) { } catch (UnauthorizedAccessException) { }
        }
        _ = ApplyNewCoverAsync(item);
    }

    /// <summary>
    /// A cover was changed: every copy of the game gets it now (the tile on Home and the one the options were opened
    /// from aren't always the same object), then everything else that had the old picture lets go of it. It used to
    /// reach one tile only, so Home could keep the old picture until SquareDeck was started again.
    /// </summary>
    private async Task ApplyNewCoverAsync(Game item)
    {
        var real = item.Actual;
        foreach (var g in AllGames.Where(g => g.Key == real.Key).Append(real).Distinct().ToList())
        {
            try { await RefreshCoverAsync(g); } catch (Exception) { }
        }
        ArtChanged(real);
    }
}
