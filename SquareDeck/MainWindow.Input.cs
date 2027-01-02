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

// MainWindow, continued: controller and keyboard input, smooth scrolling and the round buttons (split out of MainWindow.xaml.cs in 9.2.7; same class).
public partial class MainWindow
{
    // ================================================================ input

    private void OnPreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.F11)
        {
            ToggleFullscreen();
            e.Handled = true;
            return;
        }

        bool home = _screens.Count == 0;
        if (home && e.Key == Key.F5)
        {
            _ = ReloadAsync();
            e.Handled = true;
            return;
        }

        if (home && e.Key == Key.C && Keyboard.FocusedElement is not TextBox && FavoritesPicked)
        {
            Hints.SetKeyboard(true);
            SwitchFavorites();
            e.Handled = true;
            return;
        }

        // A rich-text page (notes) keeps every key except Escape (leave) and Page Up / Down.
        if (Keyboard.FocusedElement is RichTextBox && e.Key is not (Key.Escape or Key.PageUp or Key.PageDown)) return;
        // While typing, letters and the left/right arrows belong to the text box.
        bool typing = Keyboard.FocusedElement is TextBox;
        NavAction? action = e.Key switch
        {
            Key.Up => NavAction.Up,
            Key.Down => NavAction.Down,
            Key.Enter => NavAction.Accept,
            Key.Escape => NavAction.Back,
            Key.Left when !typing => NavAction.Left,
            Key.Right when !typing => NavAction.Right,
            Key.Space when !typing => NavAction.Accept,
            Key.Back when !typing => NavAction.Back,
            Key.X when !typing => NavAction.X,
            Key.Y when !typing => NavAction.Y,
            Key.Q when !typing => NavAction.View,
            Key.F3 => NavAction.Start,
            Key.OemQuestion when !typing => NavAction.Start, // "/" to search, like many apps
            Key.PageUp => NavAction.LB,
            Key.PageDown => NavAction.RB,
            Key.OemOpenBrackets when !typing => NavAction.LT,
            Key.OemCloseBrackets when !typing => NavAction.RT,
            _ => null
        };
        if (action == null) return;
        e.Handled = true;
        Hints.SetKeyboard(true); // hints show keys while the keyboard is in use
        Handle(action.Value);
    }

    /// <summary>When SquareDeck itself last heard the controller do something (a web page's own reading is only used when it doesn't).</summary>
    public DateTime PadHeardAt { get; private set; }

    /// <summary>SquareDeck, or a web page inside it, is what's in front (never while a game or the in-game menu is).</summary>
    public bool PageMayDrive => _quickMenu is not { IsOpen: true } && (IsActive || WindowActivator.IsInFront(this) || WindowActivator.PageInFront());

    /// <summary>A button a web page heard, which SquareDeck didn't: handled as if it had.</summary>
    public void HandlePagePress(NavAction action)
    {
        if (!PageMayDrive) return;
        Hints.SetKeyboard(false);
        Handle(action);
    }

    private void PollGamepad()
    {
        PollRecordCombo(inFront: IsActive || WindowActivator.IsInFront(this));
        if (PollQuickMenu()) return; // 9.0.21: the in-game quick menu has the controller while it's open
        // A cloud game is in front: the controller belongs to the page, except the hold-to-exit combo.
        // A web page (streaming, browser, cloud) is its own window inside ours: while it has the keyboard focus WPF can
        // report the launcher as not active even though it's in front, so the foreground window decides too.
        // 9.3.5: a tapped leave panel is its own window in front, and still needs the controller.
        bool active = IsActive || WindowActivator.IsInFront(this) || CloudGameScreen.Active?.PanelInFront == true;
        _gamepad.Fast = active;
        if (CloudGameScreen.Active is { } cloud && active)
        {
            cloud.PollController(_gamepad);
            _gamepad.Reset();
            return;
        }
        // A page that reads the controller itself (a streaming service, VacuumTube): SquareDeck keeps out of its way (the page
        // says it's alive every second; if it stops, SquareDeck's own handling below takes over again).
        if (active && _screens.Count > 0 && _screens[^1] is IPagePad { PadInPage: true })
        {
            _gamepad.Poll(); // keeps the button state, so nothing fires twice when SquareDeck takes over
            return;
        }
        // Ignore the controller while a game (or anything else) is in front of us.
        if (!active)
        {
            // ...except for the one shortcut that brings the launcher back (or, over a game, opens the Game Bar widget).
            if ((Settings.GuideSummon || Settings.InGameQuickMenu) && _gamepad.PollSummon())
            {
                if (WidgetWanted()) OpenWidget();
                else if (Settings.GuideSummon) WindowActivator.BringToFront(this);
            }
            _gamepad.Reset();
            return;
        }
        // SquareDeck in front while a game it started is still running (switched back with Alt+Tab, say): the summon
        // buttons open the Game Bar widget here too.
        // (What the last check for running games found, every two seconds: walking the whole library here, sixty times a
        // second, was wasted work, 9.1.29.)
        if (Settings.InGameQuickMenu && _anyGameWasRunning && _gamepad.PollSummon())
        {
            OpenWidget();
            _gamepad.Reset();
            return;
        }
        var pressed = _gamepad.Poll();
        if (pressed.Any() || _gamepad.RightStickX != 0 || _gamepad.RightStickY != 0 || _gamepad.RightStickPressed || _gamepad.GetRaw().Buttons != 0) PadHeardAt = DateTime.UtcNow;
        foreach (var action in pressed)
        {
            Hints.SetKeyboard(false); // back to controller buttons in the hints
            Handle(action);
        }
        WatchRightStickPress(); // Home: Favorites or collections
        ScrollWithRightStick();
    }

    private void Handle(NavAction action)
    {
        if (_exiting || _exitShowing) return; // a closing animation is playing
        if (_powerLeaving)
        {
            // Restarting, shutting down or locking. A button pressed with SquareDeck in front after a lock: it's unlocked.
            if (LockIsOver && IsActive) BackFromLock();
            return;
        }
        if (_boot != null)
        {
            _boot.Skip(); // any button skips the startup animation (Home shows as soon as it's ready)
            return;
        }
        if (_bootVideo != null)
        {
            EndBootVideo(); // any button skips the boot video
            return;
        }
        DrawAfterWakePress();
        if (WakeFromScreensaver()) return; // the press that wakes the screen does nothing else
        if (PointerMode.GetActive(this)) PointerMode.SetActive(this, false); // the controller or keys: no hover looks

        switch (action)
        {
            case NavAction.Accept: UiSound.Select(); ButtonRumble(back: false); break;
            case NavAction.Back: UiSound.Back(); ButtonRumble(back: true); break;
        }

        // Moving around: the click (and buzz) only when something actually moved. At the bottom or edge of a page,
        // pressing on is silent.
        if (action is NavAction.Left or NavAction.Right or NavAction.Up or NavAction.Down)
        {
            var before = MoveSnapshot();
            _moveHappened = false;
            HandleCore(action);
            if (_moveHappened || !before.Equals(MoveSnapshot())) UiSound.Move();
            return;
        }
        HandleCore(action);
    }

    /// <summary>Set by anything that handles a direction in a way the snapshot can't see (a page's own handling, a scroll).</summary>
    private bool _moveHappened;

    private (object? Focus, int Screens, int Selected, int Top, int Button, int Footer, int Mode) MoveSnapshot() =>
        (Keyboard.FocusedElement, _screens.Count, GameList.SelectedIndex, _topIndex, _buttonIndex, _footerIndex, (int)_mode);

    private void HandleCore(NavAction action)
    {

        // LB / RB flip through the main pages from wherever that makes sense.
        if (action is NavAction.LB or NavAction.RB)
        {
            // A page may use the shoulder buttons itself (the screenshot viewer does).
            if (_screens.Count > 0 && _screens[^1].OnAction(action)) return;
            int page = CurrentPage();
            if (page >= 0)
            {
                UiSound.Page();
                StepPage(page, action == NavAction.RB ? 1 : -1);
            }
            return;
        }

        if (action == NavAction.View)
        {
            // 9.2.6: View no longer opens quick settings (they're in the top bar, and a pull down from the top edge).
            // On Home, on the game that's running, it offers to quit that game; elsewhere it's the page's own.
            // On Home it opens quick settings again, unless that's turned off in Settings > Controls.
            if (_screens.Count == 0)
            {
                // 10.6.2: View on Home always opens quick settings. Quitting or suspending the game that's running (or
                // closing a suspended one) moved to B, on that game's own tile.
                UiSound.Select();
                Push(new SquareDeck.Screens.QuickSettingsScreen());
                return;
            }
            // A full-screen web page (DeckTube, a streaming service): View + Menu together goes back to SquareDeck.
            if (_screens[^1] is IPagePad and Screen pagePad) { pagePad.OnAction(action); return; }
            if (_screens[^1] is QuickSettingsScreen quickOpen) { Pop(quickOpen); return; }
            _screens[^1].OnAction(action);
            return;
        }

        if (_screens.Count > 0) HandleScreen(_screens[^1], action);
        else HandleHome(action);
    }

    /// <summary>Every page LB / RB can flip through. The index is the page number used below.</summary>
    public static readonly (string Id, string Name, string Glyph)[] CyclePages =
    {
        ("games", "Home", "\uE80F"), ("favorites", "Favorites", "\uEB51"), ("apps", "Apps", "\uE71D"),
        ("library", "Game library", "\uE8F1"), ("captures", "Captures", "\uE722"), ("music", "Multimedia", "\uE8D6"),
        ("friends", "Friends", "\uE716"), ("settings", "Settings", "\uE713")
    };

    /// <summary>The pages in the order chosen in Settings (any page missing from the saved order goes at the end).</summary>
    public static List<int> PageOrderOf(Settings s)
    {
        var order = new List<int>();
        foreach (var id in s.PageOrder)
        {
            int i = Array.FindIndex(CyclePages, p => p.Id == id);
            if (i >= 0 && !order.Contains(i)) order.Add(i);
        }
        for (int i = 0; i < CyclePages.Length; i++) if (!order.Contains(i)) order.Add(i);
        return order;
    }

    /// <summary>Moves one page along the chosen order, skipping pages that are switched off.</summary>
    private void StepPage(int current, int step)
    {
        var order = PageOrderOf(Settings);
        int at = order.IndexOf(current);
        for (int n = 1; n <= order.Count; n++)
        {
            int page = order[(((at + step * n) % order.Count) + order.Count) % order.Count];
            if (page == current) return; // nothing else is switched on
            if (PageEnabled(page)) { GoToPage(page, step); return; }
        }
    }

    /// <summary>Index of the page being shown, or -1 when a sub-page or dialog is open.</summary>
    private int CurrentPage()
    {
        if (_screens.Count == 0) return (int)_mode;       // 0 Games, 1 Favorites, 2 Apps
        if (_screens.Count > 1) return -1;
        return _screens[0] switch
        {
            LibraryScreen => 3,
            CapturesScreen => 4,
            MediaScreen => 5,
            FriendsScreen => 6,
            SettingsScreen => 7,
            _ => -1
        };
    }

    /// <param name="direction">+1 or -1 to slide the new page in from that side; 0 for no animation.</param>
    /// <summary>False for a page whose home-screen button has been switched off in Settings.</summary>
    private bool PageEnabled(int page) => !Settings.PagesOff.Contains(CyclePages[page].Id) && page switch
    {
        5 => Settings.ShowMusicButton,
        6 => Settings.ShowFriendsButton,
        _ => true
    };

    private void GoToPage(int page, int direction = 0)
    {
        while (_screens.Count > 0) Pop(_screens[0]);
        SetButtonIndex(-1);
        SetTopIndex(-1);
        if (_stopFocused) SetStopFocus(false);

        switch (page)
        {
            case 3: Push(SquareDeck.Screens.Switch2LibraryScreen.Create()); break;
            case 4: Push(new CapturesScreen()); break;
            case 5: Push(new MediaScreen()); break;
            case 6: Push(new FriendsScreen()); break;
            case 7: Push(new SettingsScreen()); break;
            default:
                if (_mode != (HomeView)page) SetMode((HomeView)page);
                break;
        }

        // Slide the new page (or the home row, for the home views) in from the side we moved toward.
        SlideIn(_screens.Count > 0 ? _screens[^1] : GameList, direction);
    }

    private void HandleScreen(Screen top, NavAction action)
    {
        // 9.1.3: a UI layout can put a page's sections on the right, across the top or along the bottom.
        if (action is NavAction.Left or NavAction.Right or NavAction.Up or NavAction.Down && HandleShellNav(top, action)) return;
        if (top.OnAction(action)) { _moveHappened = true; return; }

        var focused = Keyboard.FocusedElement as UIElement;
        bool inside = focused != null && top.IsAncestorOf(focused);

        // Left / right on a highlighted slider changes its value instead of moving the highlight.
        if (inside && focused is Slider slider && action is (NavAction.Left or NavAction.Right))
        {
            double step = action == NavAction.Right ? slider.LargeChange : -slider.LargeChange;
            double was = slider.Value;
            slider.Value = Math.Clamp(slider.Value + step, slider.Minimum, slider.Maximum);
            if (slider.Value != was) _moveHappened = true;
            return;
        }

        switch (action)
        {
            case NavAction.Left: MoveFocus(FocusNavigationDirection.Left); break;
            case NavAction.Right: MoveFocus(FocusNavigationDirection.Right); break;
            case NavAction.Up: MoveFocus(FocusNavigationDirection.Up); break;
            case NavAction.Down: MoveFocus(FocusNavigationDirection.Down); break;
            case NavAction.Accept:
                if (inside && focused is Button button) button.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
                else if (!inside) top.FocusDefault();
                break;
            case NavAction.Back:
                Pop(top);
                break;
        }

        void MoveFocus(FocusNavigationDirection direction)
        {
            if (inside) focused!.MoveFocus(new TraversalRequest(direction));
            else top.FocusDefault();
            // Nothing further to highlight (a page of text): scroll instead, so long pages can be read to the end.
            if (inside && ReferenceEquals(Keyboard.FocusedElement, focused) &&
                direction is FocusNavigationDirection.Up or FocusNavigationDirection.Down &&
                FindScrollable(top) is { } scroller)
            {
                bool down = direction == FocusNavigationDirection.Down;
                // Already at the end: nothing to scroll, so no sound.
                if (down ? scroller.VerticalOffset < scroller.ScrollableHeight - 0.5 : scroller.VerticalOffset > 0.5) _moveHappened = true;
                scroller.ScrollToVerticalOffset(scroller.VerticalOffset + (down ? 120 : -120));
            }
            // Pages made of tiles (library, captures, pickers, Explorer, Multimedia) buzz like the home row does.
            if (top is GridScreen or LibraryScreen or ExplorerScreen or MediaScreen && !ReferenceEquals(Keyboard.FocusedElement, focused)) Rumble();
        }
    }

    /// <summary>
    /// The sections of a page somewhere other than the left (9.1.3). In them: along the tabs or down the list, and into
    /// the page toward it. In the page: the page moves as it always has; at its edge toward the sections, on into them.
    /// Sections on the left (and the drawer) are left to the page's own handling, as before.
    /// </summary>
    private bool HandleShellNav(Screen top, NavAction action)
    {
        if (!UiLayouts.Active || top.IsDialog) return false;
        if (Switch2Pages.ShellNavOf(top) is not { Uid: "top" or "bottom" or "right" } nav || !nav.IsVisible) return false;
        string place = nav.Uid;
        var focused = Keyboard.FocusedElement as UIElement;
        bool inNav = focused != null && nav.IsAncestorOf(focused);
        var items = NavButtons(nav);
        NavAction toPage = place switch { "top" => NavAction.Down, "bottom" => NavAction.Up, _ => NavAction.Left };
        NavAction toNav = place switch { "top" => NavAction.Up, "bottom" => NavAction.Down, _ => NavAction.Right };

        if (inNav)
        {
            int i = items.IndexOf(focused as Button ?? items.FirstOrDefault()!);
            bool across = place is "top" or "bottom";
            if (across && action is NavAction.Left or NavAction.Right)
            {
                int to = i + (action == NavAction.Right ? 1 : -1);
                if (to >= 0 && to < items.Count) { items[to].Focus(); items[to].BringIntoView(); _moveHappened = true; }
                return true;
            }
            if (action == toPage)
            {
                if (Switch2Pages.ShellPages.TryGetValue(nav, out var page) && FirstFocusable(page) is { } first) { first.Focus(); _moveHappened = true; }
                return true;
            }
            if (across || action == toNav) return true; // nothing further that way
            return false; // up and down a list on the right: as usual
        }

        if (action != toNav || focused == null || !top.IsAncestorOf(focused)) return false;
        // In the page, toward the sections: the page first; if the highlight didn't move (its edge), into the sections.
        if (top.OnAction(action)) { _moveHappened = true; if (!ReferenceEquals(Keyboard.FocusedElement, focused)) return true; }
        else
        {
            focused.MoveFocus(new TraversalRequest(action switch
            {
                NavAction.Up => FocusNavigationDirection.Up, NavAction.Down => FocusNavigationDirection.Down, _ => FocusNavigationDirection.Right
            }));
            if (!ReferenceEquals(Keyboard.FocusedElement, focused) && !nav.IsAncestorOf((DependencyObject)Keyboard.FocusedElement)) { _moveHappened = true; return true; }
        }
        var current = items.FirstOrDefault(b => b.Tag as string == "selected") ?? items.FirstOrDefault();
        if (current != null) { current.Focus(); current.BringIntoView(); _moveHappened = true; }
        return true;
    }

    private static List<Button> NavButtons(DependencyObject root)
    {
        var found = new List<Button>();
        void Walk(DependencyObject d)
        {
            int n = VisualTreeHelper.GetChildrenCount(d);
            for (int i = 0; i < n; i++)
            {
                var c = VisualTreeHelper.GetChild(d, i);
                if (c is Button { IsVisible: true, Focusable: true, IsEnabled: true } b) { found.Add(b); continue; }
                Walk(c);
            }
        }
        Walk(root);
        return found;
    }

    private static Control? FirstFocusable(DependencyObject root)
    {
        int n = VisualTreeHelper.GetChildrenCount(root);
        for (int i = 0; i < n; i++)
        {
            var c = VisualTreeHelper.GetChild(root, i);
            if (c is Control { Focusable: true, IsEnabled: true, IsVisible: true } ctl and (Button or TextBox or Slider)) return ctl;
            if (c is UIElement { IsVisible: false }) continue;
            if (FirstFocusable(c) is { } deeper) return deeper;
        }
        return null;
    }

    private void HandleHome(NavAction action)
    {
        var selected = GameList.SelectedItem as Game;

        if (action == NavAction.Start)
        {
            Push(new SearchScreen()); // search everything: games, apps, settings, files, store pages
            return;
        }

        // 9.0.13: R2 / L2 on the tiles (Home, Favorites, Apps) jump three tiles right / left, one after another.
        // Elsewhere on Home (the buttons below, the footer): next / previous song while something is playing.
        if (action is NavAction.RT or NavAction.LT)
        {
            bool onTiles = _footerIndex < 0 && _actionIndex < 0 && _buttonIndex < 0 && _topIndex < 0;
            if (onTiles && _view.Count > 0) _ = JumpThreeAsync(action == NavAction.RT ? 1 : -1);
            else if (MusicButton.Visibility == Visibility.Visible) _ = SkipSongAsync(action == NavAction.RT);
            return;
        }

        if (_footerIndex >= 0)
        {
            HandleFooter(action);
            return;
        }

        int viewButtonIndex = Math.Max(0, _mode == HomeView.Apps ? AppsButton : _mode == HomeView.Favorites ? FavoritesButton : HomeButton);
        if (_actionIndex >= 0 && UiLayouts.Active && UiActionsAbove && action is NavAction.Down or NavAction.Up)
        {
            // 10.5.0, Desktop: these buttons are above the covers. Down goes back to the covers, Up to your picture.
            SetActionIndex(-1);
            if (action == NavAction.Up && UiButtonsOnTop) SetButtonIndex(viewButtonIndex); // Magazine: the round buttons are above
            else if (action == NavAction.Up && TopButtons().Count > 0) SetTopIndex(0);
            return;
        }
        if (_actionIndex >= 0 && _uiApplied is "wheel" or "marquee" && (action is NavAction.Up or NavAction.Down || (action == NavAction.Left && _actionIndex == 0)))
        {
            // 10.5.0, Wheel: Play and More are beside the list. Left from Play, or up or down, goes back to it.
            SetActionIndex(-1);
            return;
        }
        if (_actionIndex >= 0)
        {
            // Below the action buttons: the round buttons in layouts that have them, else the footer.
            HandleActionRow(action, () =>
            {
                if (!TabsOnTop && !SidebarNav && !UiButtonsOnTop) SetButtonIndex(viewButtonIndex);
                else if (FooterButtons().Count > 0) { _stopReturnIndex = -1; SetStopFocus(true); }
            });
            return;
        }

        if (_topIndex >= 0)
        {
            var top = TopButtons();
            if (top.Count == 0) { SetTopIndex(-1); return; }
            int index = Math.Min(_topIndex, top.Count - 1);
            if (_topArranged == "desktop" && _buttons.Length > 0)
            {
                // 10.5.0, Desktop: these are down the sidebar. Your picture is above the list of buttons, and the
                // clock's row of icons under it; Right from your picture goes back to the games.
                bool picture = top[index] == AvatarButton;
                if (picture && action == NavAction.Down) { SetTopIndex(-1); SetButtonIndex(0); return; }
                if (picture && action is NavAction.Right or NavAction.Left) { if (action == NavAction.Right) SetTopIndex(-1); return; }
                if (!picture && action == NavAction.Up) { SetTopIndex(-1); SetButtonIndex(_buttons.Length - 1); return; }
                if (!picture && action == NavAction.Down) return;
                if (!picture && action == NavAction.Left && index <= 1) return; // not back up to your picture
            }
            int split = TopSplit(top);
            if (split >= 0)
            {
                // 10.6.0: in the layouts with the round buttons in the top bar, the bar is one row: your picture (and
                // search, where it's beside it), the round buttons, then the status icons. Right from the last one
                // before the buttons goes onto them; Left from the first one after them goes back onto them.
                if (action == NavAction.Right && index == split - 1) { SetTopIndex(-1); SetButtonIndex(0); return; }
                if (action == NavAction.Left && index == split) { SetTopIndex(-1); SetButtonIndex(_buttons.Length - 1); return; }
            }
            switch (action)
            {
                case NavAction.Left: SetTopIndex(Math.Max(0, index - 1)); break;
                case NavAction.Right: SetTopIndex(Math.Min(top.Count - 1, index + 1)); break;
                case NavAction.Down:
                case NavAction.Back: SetTopIndex(-1); break;
                case NavAction.Accept:
                    var target = top[index];
                    Motion.PressThen(target, () =>
                    {
                        SetTopIndex(-1);
                        target.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
                    });
                    break;
            }
            return;
        }

        // 9.0.30: moves that Experimental > UI layout changes (Cinema's buttons above its covers).
        if (HandleUiLayoutNav(action, viewButtonIndex)) return;

        if (_buttonIndex >= 0)
        {
            // Sidebar (Desktop): the list goes up and down; Right goes back to the games.
            if (SidebarNav)
            {
                switch (action)
                {
                    case NavAction.Up: SetButtonIndex(Math.Max(0, _buttonIndex - 1)); return;
                    case NavAction.Down: SetButtonIndex(Math.Min(_buttons.Length - 1, _buttonIndex + 1)); return;
                    case NavAction.Right or NavAction.Back: SetButtonIndex(-1); return;
                    case NavAction.Left: return;
                }
            }
            // Tabs in the top bar: Down goes back to the games, Up to the status icons.
            else if (TabsOnTop)
            {
                switch (action)
                {
                    case NavAction.Down or NavAction.Back: SetButtonIndex(-1); return;
                    case NavAction.Up:
                        SetButtonIndex(-1);
                        var status = TopButtons();
                        if (status.Count > 0) SetTopIndex(status.Count - 1);
                        return;
                }
            }
            switch (action)
            {
                case NavAction.Left: SetButtonIndex(Math.Max(0, _buttonIndex - 1)); break;
                case NavAction.Right: SetButtonIndex(Math.Min(_buttons.Length - 1, _buttonIndex + 1)); break;
                case NavAction.Up:
                case NavAction.Back: SetButtonIndex(-1); break;
                case NavAction.Down:
                    // Below the round buttons is the footer: the now-playing button and, while a game runs, Stop.
                    if (FooterButtons().Count > 0)
                    {
                        _stopReturnIndex = _buttonIndex;
                        SetButtonIndex(-1);
                        SetStopFocus(true); // Stop if a game is running, otherwise the now-playing button
                    }
                    break;
                case NavAction.Accept:
                    var pressed = _buttons[_buttonIndex];
                    Motion.PressThen(pressed, () => pressed.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent)));
                    break;
            }
            return;
        }

        int viewButton = Math.Max(0, _mode == HomeView.Apps ? AppsButton : _mode == HomeView.Favorites ? FavoritesButton : HomeButton);
        // Tabs on top: Up reaches them. Sidebar: Left from the first game reaches it.
        if (TabsOnTop && action == NavAction.Up) { SetButtonIndex(viewButton); return; }
        if (SidebarNav && action == NavAction.Left && GameList.SelectedIndex <= 0) { SetButtonIndex(viewButton); return; }
        // Down from the games: first the Play / favorite / More buttons under the game, in styles that show them.
        if (action == NavAction.Down && ActionsReachable) { SetActionIndex(0); return; }
        if ((TabsOnTop || SidebarNav) && action == NavAction.Down)
        {
            // Nothing below the games but the footer (Stop / now playing).
            if (FooterButtons().Count > 0) { _stopReturnIndex = -1; SetStopFocus(true); }
            return;
        }
        switch (action)
        {
            case NavAction.Left: MoveSelection(-1); break;
            case NavAction.Right: MoveSelection(+1); break;
            case NavAction.Down:
                SetButtonIndex(viewButton);
                break;
            case NavAction.Up:
                // Up from the games goes to the status icons: Wi-Fi first if it is showing.
                var icons = TopButtons();
                int wifi = icons.IndexOf(WifiButton);
                SetTopIndex(wifi >= 0 ? wifi : icons.Count - 1);
                break;
            case NavAction.Accept:
                if (selected != null) _ = ActivateAsync(selected);
                break;
            case NavAction.X:
                if (selected is { IsCollectionTile: true, LaunchId.Length: > 0 }) _ = ManageCollectionTileAsync(selected);
                else if (selected?.Actual is { IsGame: true } game) Push(new DetailsScreen(game));
                break;
            case NavAction.Y:
                if (selected != null) _ = OpenOptionsAsync(selected);
                break;
            case NavAction.Back:
                // 10.6.2: on the running game's own tile, B offers to quit it or suspend it (A goes back into it); on a
                // suspended game's tile, to close it. (These were on View, which opens quick settings.)
                if (selected is { IsRunning: true }) _ = QuitFromHomeAsync(selected.Actual); // the real game, not the Continue tile
                else if (selected != null && QuickResume.IsSuspended(selected.Actual.Key)) _ = CloseSuspendedAsync(selected);
                else if (LeaveCollection()) { } // from a collection's games to the collections
                // With a game running, B goes back to it; otherwise it leaves Favorites / Apps.
                // (ReturnToGame only ever switches to it; it never starts a game that has closed.)
                else if (AllGames.FirstOrDefault(g => g.IsRunning) is { } runningGame) ReturnToGame(runningGame);
                else if (_mode != HomeView.Games) SetMode(HomeView.Games);
                break;
        }
    }

    private bool _jumping;

    /// <summary>Three tiles along, a tile at a time (so the row slides past 1, 2, 3), stopping at either end.</summary>
    private async Task JumpThreeAsync(int direction)
    {
        if (_jumping) return;
        _jumping = true;
        try
        {
            for (int i = 0; i < 3; i++)
            {
                int before = GameList.SelectedIndex;
                MoveSelection(direction);
                if (GameList.SelectedIndex == before) break; // at the end of the row
                if (i == 0) Rumble();
                if (i < 2) await Task.Delay(Theme.ReduceMotion ? 0 : 70);
            }
        }
        finally { _jumping = false; }
    }

    private void MoveSelection(int delta)
    {
        if (_view.Count == 0) return;
        GameList.SelectedIndex = Math.Clamp(GameList.SelectedIndex + delta, 0, _view.Count - 1);
    }

    /// <summary>Top-bar buttons the thumbstick can reach, left to right (hidden ones are skipped).</summary>
    private Button[] AllTopButtons => new[] { AvatarButton, SearchBar, BellButton, QuickButton, WifiButton, BluetoothButton, BatteryButton };

    /// <summary>
    /// 10.6.0: in a layout with the round buttons in the top bar, how many of the top bar's own buttons are to the left
    /// of them (your picture; in Katana and Dashboard search too, which stays beside it). -1 in any other layout.
    /// Left from the first round button goes to the last of those, Right from the last round button to the next one.
    /// </summary>
    private int TopSplit(List<Button> top)
    {
        if (!UiLayouts.Active || !UiButtonsOnTop || _buttons.Length == 0) return -1;
        int search = top.IndexOf(SearchBar);
        return _topArranged == "classic" && search >= 0 ? search + 1 : top.IndexOf(AvatarButton) + 1;
    }

    private List<Button> TopButtons() =>
        // 10.5.0: in the order they're on screen. Big Picture has search first and your picture last, at the right.
        (_topRight ? new[] { SearchBar, BellButton, QuickButton, WifiButton, BluetoothButton, BatteryButton, AvatarButton }
         : _topArranged == "desktop" ? new[] { AvatarButton, BatteryButton, BellButton, QuickButton, WifiButton, BluetoothButton, SearchBar } // down the sidebar
                   : new[] { AvatarButton, SearchBar, BellButton, QuickButton, WifiButton, BluetoothButton, BatteryButton })
            .Where(b => b.Visibility == Visibility.Visible).ToList();

    private void SetTopIndex(int index)
    {
        if (index >= 0 && index != _topIndex) Rumble();
        _topIndex = index;
        var visible = TopButtons();
        // Every top-bar button, hidden ones included, so no highlight is ever left behind (the battery's used to stick).
        foreach (var b in AllTopButtons)
        {
            b.Tag = null;
            Motion.Highlight(b, false);
        }
        if (index >= 0 && index < visible.Count)
        {
            visible[index].Tag = "selected";
            Motion.Highlight(visible[index], true, visible[index] == _searchBar ? 1.03 : 1.18); // 9.3.0: the wide search bar grows only a little, so it keeps clear of your picture
            ButtonLabel.Text = visible[index] == AvatarButton ? "Your profile"
                : visible[index] == SearchBar ? "Search"
                : visible[index] == BellButton ? "Notifications"
                : visible[index] == QuickButton ? "Quick settings"
                : visible[index] == WifiButton ? "Wi-Fi"
                : visible[index] == BluetoothButton ? "Bluetooth" : "Battery";
        }
        else if (_buttonIndex < 0) ButtonLabel.Text = "";
        UpdateHomeRing();
        UpdateHomeHints(); // 9.3.0: the hints say what A does on the icon
        UpdateSearchBarOpen(); // 9.3.0: the search icon opens out into the bar while it's highlighted
    }

    private void SetButtonIndex(int index)
    {
        if (index >= 0 && index != _buttonIndex) Rumble();
        bool was = _buttonIndex >= 0;
        _buttonIndex = index;
        UpdateButtonHighlight();
    }

    private void UpdateButtonHighlight()
    {
        for (int i = 0; i < _buttons.Length; i++)
        {
            bool viewIsOn = (i == HomeButton && _mode == HomeView.Games) ||
                            (i == FavoritesButton && _mode == HomeView.Favorites) ||
                            (i == AppsButton && _mode == HomeView.Apps);
            bool focused = i == _buttonIndex;
            _buttons[i].Tag = focused && viewIsOn ? "selected-active" : focused ? "selected" : viewIsOn ? "active" : null;
            // Tabs and sidebar items barely grow (their ring or fill shows the focus).
            Motion.Highlight(_buttons[i], focused, TabsOnTop || SidebarNav ? 1.04 : 1.12);
        }
        UpdateHomeRing();
        ButtonLabel.Text = _buttonIndex >= 0 && _buttonIndex < _buttons.Length ? _buttons[_buttonIndex].ToolTip as string ?? "" : "";
        UpdateHomeHints(); // 9.3.0: the hints say what A does on the button
    }

    private void GameList_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        string before = InfoText.Text;
        InfoText.Text = (GameList.SelectedItem as Game)?.InfoLine ?? "";
        // The big title follows the info line; apps all share the same one, so it wouldn't change: update it here.
        if (InfoText.Text == before) UpdateStyleTitle();
        ScrollSelectionIntoView();
        UpdateHomeHints(); // "Quit game" only on the game that's running
        QueuePreload(); // 9.2.7: its details page gets ready once it's been highlighted a moment
        OnHomeSelectionForLabs();
        // The highlight ring breathes on the selected tile only.
        foreach (var old in e.RemovedItems)
        {
            Motion.StopPulse(RingOf(old));
            Motion.GrowTile(GameList.ItemContainerGenerator.ContainerFromItem(old) as UIElement, false);
        }
        Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(() =>
        {
            Motion.StartPulse(RingOf(GameList.SelectedItem));
            if (GameList.SelectedItem != null)
                Motion.GrowTile(GameList.ItemContainerGenerator.ContainerFromItem(GameList.SelectedItem) as UIElement, true);
        }));
        if (GameList.SelectedItem != null && e.RemovedItems.Count > 0) Rumble();
        if (Game.Portrait || Game.Wide) StartPortraits(); // poster art for the games coming into view
        // The animated cover belongs to the highlighted tile only.
        if (_animatedGame != null && !ReferenceEquals(_animatedGame, GameList.SelectedItem))
        {
            _animatedGame.AnimatedCover = null;
            _animatedGame = null;
        }
        _heroTimer.Stop();
        _heroTimer.Start();
    }

    private UIElement? RingOf(object? item) =>
        item != null && GameList.ItemContainerGenerator.ContainerFromItem(item) is ListBoxItem container
            ? container.Template?.FindName("Ring", container) as UIElement
            : null;

    /// <summary>Short controller pulse, if the user turned vibration on.</summary>
    public void Rumble()
    {
        if (Settings.RumbleStrength > 0) _gamepad.Pulse(45, Settings.RumbleStrength);
    }

    /// <summary>
    /// The feel of A and B on every page (Settings > Controller > Vibrate on A and B): A is one crisp tap on the light
    /// motor, B a softer double thud on the heavy one, so going back feels different from choosing.
    /// </summary>
    private void ButtonRumble(bool back)
    {
        if (Settings.RumbleStrength <= 0 || !Settings.RumbleOnButtons) return;
        if (back) _gamepad.Taps(Settings.RumbleStrength, (55, 0, 34), (0, 0, 46), (40, 0, 30));
        else _gamepad.Taps(Settings.RumbleStrength, (10, 85, 38));
    }

    /// <summary>A controller pulse of <paramref name="milliseconds"/>, if the user turned vibration on.</summary>
    public void Rumble(int milliseconds)
    {
        if (Settings.RumbleStrength > 0) _gamepad.Pulse(milliseconds, Settings.RumbleStrength);
    }

    /// <summary>
    /// A pulse at a share of full power (0–1) relative to the user's vibration strength, for effects that build up
    /// (the boost animations). Nothing when vibration is off.
    /// </summary>
    public void RumbleScaled(int milliseconds, double power)
    {
        if (Settings.RumbleStrength <= 0) return;
        _gamepad.Pulse(milliseconds, (int)Math.Clamp(Settings.RumbleStrength * power * 1.6, 1, 100));
    }

    private void GameList_PreviewMouseWheel(object sender, MouseWheelEventArgs e)
    {
        e.Handled = true;
        if (_screens.Count > 0) return;
        SetButtonIndex(-1);
        MoveSelection(e.Delta < 0 ? +1 : -1);
    }

    private void Tile_MouseDown(object sender, MouseButtonEventArgs e)
    {
        _tileWasSelected = sender is ListBoxItem { IsSelected: true };
        SetButtonIndex(-1);
    }

    private void Tile_MouseUp(object sender, MouseButtonEventArgs e)
    {
        // First click selects a tile; clicking the already-selected tile starts it.
        if (_tileWasSelected && sender is ListBoxItem { IsSelected: true, DataContext: Game g }) _ = ActivateAsync(g);
        _tileWasSelected = false;
    }

    // Touch is handled on its own rather than through the mouse events Windows makes from it, which didn't always
    // arrive (the Game library tile wouldn't open from a tap). A tap selects a tile; a tap on the selected tile
    // opens it; the Game library, More apps and Add app tiles open from the first tap.
    private bool _touchWasSelected;
    private Point _tileTouchStart;

    private void Tile_TouchDown(object? sender, TouchEventArgs e)
    {
        if (sender is not ListBoxItem item) return;
        _touchWasSelected = item.IsSelected;
        _tileTouchStart = e.GetTouchPoint(this).Position;
        SetButtonIndex(-1);
    }

    private void Tile_TouchUp(object? sender, TouchEventArgs e)
    {
        if (sender is not ListBoxItem { DataContext: Game g } item) return;
        var at = e.GetTouchPoint(this).Position;
        if (Math.Abs(at.X - _tileTouchStart.X) + Math.Abs(at.Y - _tileTouchStart.Y) > 30) return; // a swipe, not a tap
        e.Handled = true; // no mouse click made from this tap as well
        _tileWasSelected = false;
        item.IsSelected = true;
        if (_touchWasSelected || g.OpensPage) _ = ActivateAsync(g);
    }

    private void Tile_RightClick(object sender, MouseButtonEventArgs e)
    {
        if (sender is not ListBoxItem { DataContext: Game g } item) return;
        item.IsSelected = true;
        _ = OpenOptionsAsync(g);
    }

    // ================================================================ smooth scrolling

    private void ScrollSelectionIntoView()
    {
        if (_scroll == null || GameList.SelectedIndex < 0) return;

        // Tiles are not all the same width, so add up the ones before the selection.
        double side = _rowSide;
        double left = side;
        for (int i = 0; i < GameList.SelectedIndex && i < _view.Count; i++) left += _view[i].TileWidth;
        double right = left + _view[Math.Min(GameList.SelectedIndex, _view.Count - 1)].TileWidth;
        double viewport = _scroll.ViewportWidth;
        double target = _scrollTarget;

        if (LayoutName == "stage" || (UiLayouts.Active && UiCenterRow)) target = (left + right) / 2 - viewport / 2; // Stage: the selected game sits in the middle
        else if (UiLayouts.Active && UiLeadRow) target = left - side; // DeckStation: the selected game is always the first on screen
        else if (left - side < target) target = left - side;
        else if (right + side > target + viewport) target = right + side - viewport;

        _scrollTarget = Math.Max(0, target);
        if (!_scrollAnimating)
        {
            _scrollAnimating = true;
            _scrollLastFrame = TimeSpan.Zero;
            _scrollPos = _scroll.HorizontalOffset;
            CompositionTarget.Rendering += AnimateScroll;
        }
    }

    private TimeSpan _scrollLastFrame;

    /// <summary>
    /// Where the glide is, kept here rather than read back from the row: the row only takes a new offset at its next
    /// layout, so reading it every frame got last frame's value, and the glide stuttered and fought the selection when
    /// the stick was held.
    /// </summary>
    private double _scrollPos;

    /// <summary>
    /// Glides the row to the selection. Timed by the clock rather than by frames, so it's just as quick when frames
    /// are capped at 30 a second (Performance mode) or some are dropped; it settles in about a sixth of a second.
    /// </summary>
    private void AnimateScroll(object? sender, EventArgs e)
    {
        if (_scroll == null) return;
        var frameTime = e is RenderingEventArgs r ? r.RenderingTime : TimeSpan.Zero;
        if (frameTime == _scrollLastFrame && frameTime != TimeSpan.Zero) return; // the same frame reported twice
        double ms = _scrollLastFrame == TimeSpan.Zero ? 16.7 : Math.Clamp((frameTime - _scrollLastFrame).TotalMilliseconds, 1, 100);
        _scrollLastFrame = frameTime;

        double target = Math.Min(_scrollTarget, Math.Max(0, _scroll.ScrollableWidth));
        double diff = target - _scrollPos;
        if (Math.Abs(diff) < 0.5)
        {
            _scrollPos = target;
            _scroll.ScrollToHorizontalOffset(target);
            _scrollAnimating = false;
            CompositionTarget.Rendering -= AnimateScroll;
            return;
        }
        double step = 1 - Math.Exp(-ms / 45.0);
        _scrollPos += diff * step;
        // Whole device pixels: a fractional offset makes every cover resample (and shimmer) on each frame.
        _scroll.ScrollToHorizontalOffset(Math.Round(_scrollPos));
    }

    // ================================================================ round buttons

    private void Favorites_Click(object sender, RoutedEventArgs e)
    {
        SetButtonIndex(-1);
        if (_favoritesSwitched && _mode == HomeView.Favorites)
        {
            _favoritesSwitched = false; // just switched with the right stick: A goes up into the row, not back to Home
            UpdateHomeHints();
            return;
        }
        SetMode(_mode == HomeView.Favorites ? HomeView.Games : HomeView.Favorites);
    }

    private void Apps_Click(object sender, RoutedEventArgs e)
    {
        SetButtonIndex(-1);
        SetMode(_mode == HomeView.Apps ? HomeView.Games : HomeView.Apps);
    }

    private void Captures_Click(object sender, RoutedEventArgs e) => Push(new CapturesScreen());

    private void Music_Click(object sender, RoutedEventArgs e) => Push(new MediaScreen());

    private void Friends_Click(object sender, RoutedEventArgs e) => Push(new FriendsScreen());

    private void Playground_Click(object sender, RoutedEventArgs e) => Push(new SquareDeck.Screens.CompanionPlayground()); // 9.3.0

    private void Settings_Click(object sender, RoutedEventArgs e) => Push(new SettingsScreen());

    private void Power_Click(object sender, RoutedEventArgs e) => _ = PowerMenuAsync();

    public async Task PowerMenuAsync()
    {
        var running = AllGames.FirstOrDefault(g => g.IsRunning);
        var menu = new PowerMenuScreen(running == null ? null : running.Name + " is still running. Restarting or shutting down loses unsaved progress.");
        Push(menu);
        switch (await menu.Result)
        {
            case 0: await LockAsync(); break;                  // each with its own animation first
            case 1: await SleepAsync(); break;                 // 10.7.0: with the sleep animation
            case 2: await SleepAsync(hibernate: true); break;
            case 3: await RestartOrShutDownAsync(restart: true); break;   // confirmed on the button itself
            case 4: await RestartOrShutDownAsync(restart: false); break;
            case 5: await ExitToDesktopAsync(); break;
        }
    }

    private bool _exiting;

    /// <summary>Closes the launcher, with a short closing animation if that is switched on.</summary>
    public async Task ExitToDesktopAsync()
    {
        if (_exiting) return;
        _exiting = true;

        // If we are standing in for the desktop, bring the real one up before leaving.
        if (Startup.ReplacesDesktop && !Startup.DesktopIsRunning) await Startup.StartDesktopAsync();

        if (Settings.ExitAnimation && !Theme.ReduceMotion)
        {
            // Whatever goes wrong with the picture, SquareDeck still closes.
            try { await PlayExitAnimationAsync(); } catch (Exception ex) { CrashLog.Write("Closing animation", ex); }
        }
        Close();
    }

    private void Quick_Click(object sender, RoutedEventArgs e) => Push(new QuickSettingsScreen());

    private void Wifi_Click(object sender, RoutedEventArgs e) => Push(new ConnectionBladeScreen(bluetooth: false));

    private void Bluetooth_Click(object sender, RoutedEventArgs e) => Push(new ConnectionBladeScreen(bluetooth: true));

    private DateTime _phonesCheckedAt;
    private (string Name, int Percent)? _phones;

    /// <summary>Refreshes the Wi-Fi and Bluetooth icons in the top bar.</summary>
    private bool _readingConnections;

    private async void UpdateConnections()
    {
        if (_readingConnections) return; // the last time hasn't been answered yet
        _readingConnections = true;
        ConnectionStatus status;
        try { status = await NetworkService.GetStatusAsync(); }
        catch (Exception) { return; }
        finally { _readingConnections = false; }

        WifiButton.Visibility = status.WifiOn ? Visibility.Visible : Visibility.Collapsed;
        // Signal strength when connected; a dimmed icon when Wi-Fi is on but not connected.
        WifiIcon.Text = status.WifiBars switch
        {
            null => "\uE701",
            <= 1 => "\uE872",
            2 => "\uE873",
            3 => "\uE874",
            _ => "\uE701"
        };
        WifiIcon.Opacity = status.WifiBars == null ? 0.35 : 1;

        BluetoothButton.Visibility = status.BluetoothOn ? Visibility.Visible : Visibility.Collapsed;

        // Headphones' battery beside the Bluetooth icon (Settings > Home screen > Headphone battery).
        // Asked once a minute (the connection icons refresh every 10 seconds), and not during a game.
        (string Name, int Percent)? phones = null;
        if (status.BluetoothOn && Settings.ShowHeadphoneBattery && !AllGames.Any(g => g.IsRunning))
        {
            // Every minute once there's a number; every 15 seconds while there isn't (headphones just connected).
            if (DateTime.UtcNow - _phonesCheckedAt > TimeSpan.FromSeconds(_phones == null ? 15 : 55))
            {
                _phonesCheckedAt = DateTime.UtcNow;
                _phones = await NetworkService.GetHeadphoneBatteryAsync();
            }
            phones = _phones;
        }
        HeadphonePanel.Visibility = phones == null ? Visibility.Collapsed : Visibility.Visible;
        if (phones is { } p)
        {
            HeadphoneText.Text = p.Percent + "%";
            HeadphoneText.Foreground = p.Percent <= 15 ? Brushes.OrangeRed : (Brush)FindResource("FgBrush");
            BluetoothButton.ToolTip = $"{p.Name}: {p.Percent}% battery";
        }
        else BluetoothButton.ToolTip = null;
    }

    private void Avatar_Click(object sender, RoutedEventArgs e) => Push(new ProfileScreen());
}
