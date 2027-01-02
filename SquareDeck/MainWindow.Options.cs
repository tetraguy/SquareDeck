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

// MainWindow, continued: the Y options menu and the page stack (split out of MainWindow.xaml.cs in 9.2.7; same class).
public partial class MainWindow
{
    // ================================================================ per-tile options (Y)

    public void ToggleFavorite(Game item, FrameworkElement? from = null)
    {
        item.IsFavorite = !item.IsFavorite;
        if (item.IsFavorite) { ShowHeartBurst(item, from); CompanionReact("hearts"); } // a heart pops up once, instead of a badge that stays
        else ShowHeartBreak(item, from); // taken out of favorites: the heart breaks in two
        Library.For(item.Key).Favorite = item.IsFavorite;
        Library.Save();
        NotifyLibraryChanged();
    }

    /// <summary>Every added app, for the All apps page.</summary>
    public IReadOnlyList<Game> Apps => _apps;

    /// <summary>The Y menu for a tile.</summary>
    public async Task OpenOptionsAsync(Game item)
    {
        item = item.Actual;
        if (item is { IsCollectionTile: true, LaunchId.Length: > 0 }) { await ManageCollectionTileAsync(item); return; } // also a right click
        if (item.OpensPage) return;
        if (!item.IsInstalled)
        {
            await OfferInstallAsync(item);
            return;
        }

        // Grouped, each with an icon, under the game's logo.
        var options = new List<(GameOptionsScreen.Option Option, Func<Task> Run)>();
        void Add(string group, string label, string glyph, Action run, bool danger = false) =>
            options.Add((new GameOptionsScreen.Option(group, label, glyph, danger), () => { run(); return Task.CompletedTask; }));
        void AddAsync(string group, string label, string glyph, Func<Task> run, bool danger = false) =>
            options.Add((new GameOptionsScreen.Option(group, label, glyph, danger), run));
        bool hasFolder = !string.IsNullOrEmpty(item.InstallDir) && Directory.Exists(item.InstallDir);
        void Hide() { Library.For(item.Key).Hidden = true; Library.Save(); NotifyLibraryChanged(); }

        const string Play = "Play", Mine = "Your library", Look = "Customize", Steam = "Steam", Manage = "Manage";
        if (QuickResume.IsSuspended(item.Actual.Key))
        {
            // 9.4.3, Experimental Quick Resume.
            AddAsync(Play, "Resume game", "\uE768", () => ResumeFromQuickResumeAsync(item));
            AddAsync(Play, "Close game", "\uE71A", () => CloseSuspendedAsync(item), danger: true);
        }
        else if (item.IsRunning)
        {
            Add(Play, "Return to game", "\uE768", () => ReturnToGame(item));
            if (QuickResume.On && QuickResume.Blocker(item.Actual) == null)
                AddAsync(Play, "Suspend (Quick Resume)", "\uE769", async () => { await SuspendToQuickResumeAsync(item); });
            AddAsync(Play, "Stop game", "\uE71A", () => StopGameAsync(item, confirm: true), danger: true);
        }
        // Not when the menu was opened from the game's details page itself.
        if (item.IsGame && _screens.LastOrDefault() is not DetailsScreen) Add(Play, "Game details", "\uE946", () => Push(new DetailsScreen(item)));
        // 9.2.6: straight to those sections of the game's details page (or there on the page, when opened from it).
        void ToSection(string section)
        {
            if (_screens.LastOrDefault() is DetailsScreen open && open.Game.Key == item.Key) { open.ShowSection(section); return; }
            Push(new DetailsScreen(item) { JumpTo = section });
        }
        if (item.IsGame) Add(Play, "Your play time", "\uE823", () => ToSection(DetailsScreen.PlaytimeTitle));
        if (item.IsSteam) Add(Play, "Achievements", "\uE7C1", () => ToSection("Achievements"));
        if (item.IsGame && GameCaptures.For(item, 1).Count > 0)
            Add(Play, "Screenshots", "\uE722", () =>
            {
                var shots = GameCaptures.For(item, 200);
                if (shots.Count > 0) Push(new ViewerScreen(shots, 0));
            });

        Add(Mine, item.IsFavorite ? "Remove from favorites" : "Add to favorites", item.IsFavorite ? "\uE735" : "\uE734", () => ToggleFavorite(item));
        if (item.IsGame)
        {
            AddAsync(Mine, "Add to a collection", "\uE8F1", () => ChooseCollectionsAsync(item));
            AddAsync(Mine, "Set category", "\uE8EC", () => SetCategoryAsync(item));
            Add(Mine, "Notebook, rating and status", "\uE70B", () => Push(new GameNotesScreen(item)));
            if (Labs.On("diary")) Add(Mine, "Game diary", "\uE787", () => Push(new GameDiaryScreen(item)));
            if (Labs.On("stickers") && item.IsSteam) Add(Mine, "Sticker book", "\uE8EC", () => Push(new StickerBookScreen(item)));
        }

        if (item.IsGame) Add(Look, "Game profile", "\uE713", () => Push(new GameProfileScreen(item))); // 9.2.6: first under Customize
        Add(Look, item.IsApp ? "Change icon" : "Change artwork", "\uE8B9", () => Push(new CoverPickerScreen(item)));
        // Games added by hand can change everything about them; the rest just their title.
        if (item.IsCustom) Add(Look, "Edit information", "\uE70F", () => Push(new EditCustomGameScreen(item)));
        else AddAsync(Look, "Edit title", "\uE70F", () => EditTitleAsync(item));

        if (item.IsSteam)
        {
            Add(Steam, "Full achievement list", "\uE7C1", () => Push(new GameAchievementsScreen(item))); // the page of its own, as before
            Add(Steam, "Store page", "\uE719", () => ProcessUtil.Open($"steam://store/{item.AppId}"));
            // With "Start Steam games directly" on in Settings, every game already does (and finds its program itself):
            // nothing to show. With it off, this game can start directly on its own.
            if (!Settings.SteamDirectLaunch && item.IsInstalled)
                AddAsync(Steam, "Start directly" + (Library.Find(item.Key)?.SteamDirect == true ? "  ·  On" : ""), "\uE756", () => ChooseSteamProgramAsync(item));
        }

        // (Recomp Zone and Retro Lounge games keep copies of their saves on their own pages.)
        if (item.IsGame && !item.IsRecomp && !item.IsRetro)
        {
            Add(Manage, "Game saves", "\uE74E", () => Push(new GameSavesScreen(item)));
            if (hasFolder) AddAsync(Manage, "Unreal Engine 5 Lighting Fix", "\uE793", () => LumenFixAsync(item));
        }
        if (item.IsCustom)
        {
            // In SquareDeck's own file explorer, in the folder the game's program is in.
            if (hasFolder) Add(Manage, "Show in folder", "\uE838", () => Push(new SquareDeck.Screens.ExplorerScreen(System.IO.Path.GetDirectoryName(item.LaunchPath) ?? item.InstallDir)));
            if (hasFolder) Add(Manage, "Fix this game", "\uE90F", () => Push(new FixGameScreen(item)));
            Add(Manage, "Remove from library", "\uE711", () => RemoveCustomGame(item), danger: true);
        }
        else if (item.IsExternal)
        {
            if (hasFolder) Add(Manage, "Show in folder", "\uE838", () => Push(new SquareDeck.Screens.ExplorerScreen(item.InstallDir))); // SquareDeck's own file explorer
            if (hasFolder) Add(Manage, "Fix this game", "\uE90F", () => Push(new FixGameScreen(item)));
            Add(Manage, "Remove from list", "\uE711", Hide, danger: true);
            // 9.0.8: uninstalling through the game's own store app.
            if (item.Source == "Epic") Add(Manage, "Uninstall (Epic Games Launcher)", "\uE74D", () => ProcessUtil.Open("com.epicgames.launcher://"), danger: true);
            else if (item.Source == "Xbox") Add(Manage, "Uninstall (Windows settings)", "\uE74D", () => ProcessUtil.Open("ms-settings:appsfeatures"), danger: true);
        }
        else if (item.IsSteam)
        {
            if (hasFolder) Add(Manage, "Show in folder", "\uE838", () => Push(new SquareDeck.Screens.ExplorerScreen(item.InstallDir))); // SquareDeck's own file explorer
            Add(Manage, "Fix this game", "\uE90F", () => Push(new FixGameScreen(item)));
            Add(Manage, "Move to another drive", "\uE8DE", () => Push(new MoveGameScreen(item)));
            AddAsync(Manage, "Uninstall", "\uE74D", () => UninstallAsync(item), danger: true);
            Add(Manage, "Remove from list", "\uE711", Hide, danger: true);
        }
        else
        {
            Add(Manage, "Uninstall (Windows settings)", "\uE74D", () => ProcessUtil.Open("ms-settings:appsfeatures"), danger: true);
            Add(Manage, "Remove from launcher", "\uE711", () => RemoveApp(item.LaunchId), danger: true);
        }

        // A line about the game under its logo.
        string source = item.IsSteam ? "Steam" : item.IsApp ? "App" : item.IsRecomp ? "Recomp Zone" : item.IsRetro ? "Retro Lounge" : item.Source.Length > 0 ? item.Source : "Added by you";
        string subtitle = item.IsRunning ? "Running now  ·  " + source : source;
        var sheet = new GameOptionsScreen(item, options.Select(o => o.Option).ToList(), subtitle);
        Push(sheet);
        int choice = await sheet.Result;
        if (choice >= 0) await options[choice].Run();
    }

    private async Task EditTitleAsync(Game item)
    {
        var title = await PromptAsync("Edit title", "Leave it empty to go back to the original name.", item.Name);
        if (title == null) return;
        title = title.Trim();
        Library.For(item.Key).Title = title.Length == 0 ? null : title;
        Library.Save();
        item.Name = title.Length == 0 ? item.OriginalName : title;
        LibraryChanged?.Invoke();
    }

    private async Task SetCategoryAsync(Game item)
    {
        var existing = Categories;
        var labels = existing.Concat(new[] { "New category\u2026", "No category" }).ToArray();
        var current = CategoryOf(item);
        int choice = await AskAsync("Category for " + item.Name,
            current == null ? "Not in a category yet." : "Currently in: " + current, labels);
        if (choice < 0) return;

        string? category;
        if (choice < existing.Count) category = existing[choice];
        else if (choice == existing.Count)
        {
            category = (await PromptAsync("New category", "For example: Co-op, Backlog, Racing.", "", "Create"))?.Trim();
            if (string.IsNullOrEmpty(category)) return;
        }
        else category = null;

        Library.For(item.Key).Category = category;
        Library.Save();
        NotifyLibraryChanged();
    }

    private async Task UninstallAsync(Game game)
    {
        int choice = await AskAsync("Uninstall " + game.Name + "?",
            "Steam will open and ask you to confirm. The game's files will be removed from this PC.",
            "Continue in Steam", "Cancel");
        if (choice == 0) ProcessUtil.Open($"steam://uninstall/{game.AppId}");
    }

    // ================================================================ screens

    /// <summary>The page at the bottom of the stack (the one opened from the home screen), if any.</summary>
    public Screen? RootScreen => _screens.Count > 0 ? _screens[0] : null;

    /// <summary>Puts the keyboard / controller focus on an element once the page has finished laying out.</summary>
    public void FocusSoon(UIElement? element)
    {
        if (element == null) return;
        Dispatcher.BeginInvoke(new Action(() => element.Focus()), System.Windows.Threading.DispatcherPriority.Background);
    }

    public bool IsTop(Screen screen) => _screens.Count > 0 && ReferenceEquals(_screens[^1], screen);

    /// <summary>Whether a screen is still open (anywhere in the stack).</summary>
    public bool IsOpen(Screen screen) => _screens.Contains(screen);

    public void Push(Screen screen)
    {
        // 9.1.2: with a UI layout, every pop-up and menu takes its look (and its place on screen), wherever it opens.
        if (UiLayouts.Active)
        {
            if (screen is MenuScreen menu) menu.UseSwitch2Look();
            else if (screen is SliderDialog slider) slider.UseSwitch2LookOnce();
        }
        // A page that is already open (the browser kept running in the background): go back to it instead.
        int open = _screens.IndexOf(screen);
        if (open >= 0)
        {
            if (open < _screens.Count - 1) Pop(_screens[open + 1]);
            return;
        }
        screen.Visibility = Visibility.Visible; // a page reused from earlier may still be hidden

        if (_screens.Count > 0)
        {
            var below = _screens[^1];
            below.LastFocus = Keyboard.FocusedElement;
            below.SavedScroll = ScrollersOf(below).Select(v => v.VerticalOffset).ToList();
            below.OnCovered();
            // A whole page over it: it's out of sight, so it isn't drawn and its own timers wait until it's back.
            if (!screen.IsDialog) { below.Visibility = Visibility.Collapsed; below.PauseTimers(); }
        }

        screen.Host = this;
        // Accessibility: larger text and controls on every page and pop-up.
        if (Theme.TextScale != 1) screen.LayoutTransform = new ScaleTransform(Theme.TextScale, Theme.TextScale);
        _screens.Add(screen);
        ScreenLayer.Children.Add(screen);
        Motion.OpenPage(screen, screen.IsDialog);
        // 9.0.3: a page that fails while it sets itself up is still a page you can leave with B (the failure used to
        // escape from here, half way through opening it).
        try { screen.OnShown(); screen.AttachOfflineNote(); }
        catch (Exception ex) { CrashLog.Write("Opening " + screen.GetType().Name, ex); }
        screen.FocusDefaultLater();
    }

    /// <summary>Takes a screen out from under the top one without disturbing what's on top.</summary>
    public void RemoveBelow(Screen screen)
    {
        if (IsTop(screen)) { Pop(screen); return; }
        if (!_screens.Remove(screen)) return;
        ScreenLayer.Children.Remove(screen);
        screen.OnClosed();
        screen.StopTimers();
    }

    /// <summary>Closes a screen (and anything opened on top of it).</summary>
    public void Pop(Screen screen)
    {
        int index = _screens.IndexOf(screen);
        if (index < 0) return;

        bool closedConnectionPage = false;
        for (int i = _screens.Count - 1; i >= index; i--)
        {
            var closing = _screens[i];
            closedConnectionPage |= closing is WifiScreen or BluetoothScreen or ConnectionBladeScreen;
            _screens.RemoveAt(i);
            ScreenLayer.Children.Remove(closing);
            // 9.0.3: a page that fails while closing doesn't stop the pages under it coming back.
            try { closing.OnClosed(); } catch (Exception ex) { CrashLog.Write("Closing " + closing.GetType().Name, ex); }
            closing.StopTimers(); // anything it forgot to stop
        }
        // Nothing left drawn that isn't open (a page that failed half way through opening or closing).
        foreach (var stray in ScreenLayer.Children.OfType<Screen>().Where(x => !_screens.Contains(x)).ToList()) ScreenLayer.Children.Remove(stray);

        if (closedConnectionPage) UpdateConnections();

        if (_screens.Count == 0)
        {
            Keyboard.ClearFocus();
            Focus();
            // Collections may have been made, renamed, moved or removed meanwhile.
            if (_mode == HomeView.Favorites && Settings.HomeCollections) ApplyView();
            return;
        }

        var top = _screens[^1];
        top.Visibility = Visibility.Visible;
        if (!_backgroundMode) top.ResumeTimers();
        try { top.OnResumed(); } catch (Exception ex) { CrashLog.Write("Back to " + top.GetType().Name, ex); }
        Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(() =>
        {
            if (!IsTop(top)) return;
            if (Keyboard.FocusedElement is Visual current && top.IsAncestorOf(current)) return;
            if (top.LastFocus is UIElement last && top.IsAncestorOf(last) && last.Focus()) return;
            top.FocusDefault();
        }));
        // Back where you were: the page scrolled as it was when you left it, with the highlight on something in view
        // (a page that rebuilt itself on return would otherwise start again from the top).
        if (top.SavedScroll is { Count: > 0 } saved)
        {
            top.SavedScroll = null;
            Dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(() => RestoreScroll(top, saved)));
        }
    }

    /// <summary>The vertically scrolling areas inside a page, in order.</summary>
    private static List<ScrollViewer> ScrollersOf(DependencyObject root)
    {
        var list = new List<ScrollViewer>();
        void Walk(DependencyObject d)
        {
            int n = VisualTreeHelper.GetChildrenCount(d);
            for (int i = 0; i < n; i++)
            {
                var child = VisualTreeHelper.GetChild(d, i);
                if (child is ScrollViewer { VerticalScrollBarVisibility: not ScrollBarVisibility.Disabled } v) list.Add(v);
                Walk(child);
            }
        }
        Walk(root);
        return list;
    }

    private void RestoreScroll(Screen top, List<double> saved)
    {
        if (!IsTop(top)) return;
        var scrollers = ScrollersOf(top);
        ScrollViewer? main = null;
        for (int i = 0; i < scrollers.Count && i < saved.Count; i++)
        {
            if (saved[i] <= 1 || Math.Abs(scrollers[i].VerticalOffset - saved[i]) <= 1) continue;
            scrollers[i].ScrollToVerticalOffset(saved[i]);
            main ??= scrollers[i];
        }
        if (main == null) return;
        top.UpdateLayout();
        // If the highlight is off screen now, move it to the first button in view instead of scrolling back to it.
        bool Visible(FrameworkElement e)
        {
            try
            {
                if (!e.IsVisible || !main.IsAncestorOf(e)) return false;
                var r = e.TransformToAncestor(main).TransformBounds(new Rect(e.RenderSize));
                return r.Bottom > 0 && r.Top < main.ViewportHeight;
            }
            catch (InvalidOperationException) { return false; }
        }
        if (Keyboard.FocusedElement is FrameworkElement f && (!main.IsAncestorOf(f) || Visible(f))) return;
        var first = FindVisualChildren<Button>(main).FirstOrDefault(b => b.Focusable && b.IsEnabled && Visible(b));
        first?.Focus();
    }

    private static IEnumerable<T> FindVisualChildren<T>(DependencyObject d) where T : DependencyObject
    {
        int n = VisualTreeHelper.GetChildrenCount(d);
        for (int i = 0; i < n; i++)
        {
            var child = VisualTreeHelper.GetChild(d, i);
            if (child is T t) yield return t;
            foreach (var deeper in FindVisualChildren<T>(child)) yield return deeper;
        }
    }

    /// <summary>Shows a dialog with choices. Returns the chosen index, or -1 if dismissed.</summary>
    public async Task<int> AskAsync(string title, string? message, params string[] options)
    {
        var dialog = new MenuScreen(title, message, options);
        if (_screens.Count > 0 && SquareDeck.Screens.Switch2Pages.Applies(_screens[^1])) dialog.UseSwitch2Look();
        Push(dialog);
        return await dialog.Result;
    }

    /// <summary>A dialog that B can't close: one of the options has to be chosen.</summary>
    public async Task<int> AskMandatoryAsync(string title, string? message, params string[] options)
    {
        var dialog = new MenuScreen(title, message, options) { Mandatory = true };
        if (_screens.Count > 0 && SquareDeck.Screens.Switch2Pages.Applies(_screens[^1])) dialog.UseSwitch2Look();
        Push(dialog);
        return await dialog.Result;
    }

    /// <summary>A dialog of choices with an icon beside each. Returns the chosen index, or -1 if dismissed.</summary>
    public async Task<int> AskWithIconsAsync(string title, string? message, params (string Label, string Glyph)[] options)
    {
        var dialog = new MenuScreen(title, message, options.Select(o => o.Label).ToArray(), null, options.Select(o => o.Glyph).ToArray());
        // Switch 2 style: plain rows on thin lines in the card (the icons and round marks left off, as on its menus).
        if (_screens.Count > 0 && SquareDeck.Screens.Switch2Pages.Applies(_screens[^1])) dialog.UseSwitch2Look(marks: false);
        Push(dialog);
        return await dialog.Result;
    }

    /// <summary>Shows a "working" pop-up that can't be dismissed while <paramref name="work"/> runs.</summary>
    public async Task RunBusyAsync(string message, Func<Task> work, ImageSource? picture = null)
    {
        var busy = new BusyScreen(message, picture);
        Push(busy);
        try { await work(); }
        finally { Pop(busy); }
    }

    /// <summary>
    /// Like RunBusyAsync, for a wait that depends on something outside SquareDeck (finishing a sign-in in the browser):
    /// B or Cancel stops it, so coming back without finishing never leaves the screen stuck. Returns false if cancelled.
    /// </summary>
    public async Task<bool> RunCancellableBusyAsync(string message, Func<CancellationToken, Task> work, CancellationToken outer = default)
    {
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(outer);
        var busy = new BusyScreen(message, cancel: () => { try { cts.Cancel(); } catch (ObjectDisposedException) { } });
        Push(busy);
        try
        {
            await work(cts.Token);
            return true;
        }
        catch (OperationCanceledException) when (cts.IsCancellationRequested) { return false; }
        finally { Pop(busy); }
    }

    /// <summary>Asks for a password: what's typed shows as dots. Returns null if cancelled.</summary>
    public async Task<string?> PromptSecretAsync(string title, string? message, string okLabel = "OK")
    {
        var dialog = new MenuScreen(title, message, new[] { okLabel, "Cancel" }, "", secret: true);
        Push(dialog);
        return await dialog.Result == 0 ? dialog.InputText : null;
    }

    /// <summary>Asks for a line of text. Returns null if cancelled.</summary>
    public async Task<string?> PromptAsync(string title, string? message, string initial, string okLabel = "Save")
    {
        var dialog = new MenuScreen(title, message, new[] { okLabel, "Cancel" }, initial);
        Push(dialog);
        return await dialog.Result == 0 ? dialog.InputText : null;
    }
}
