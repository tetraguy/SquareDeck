using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Microsoft.Win32;
using SquareDeck.Services;
using Windows.Devices.Radios;

namespace SquareDeck.Screens;

/// <summary>
/// Settings. The first page is a short list of categories; each opens a page of its own, so no list is
/// longer than a screen or two.
/// </summary>
public sealed partial class SettingsScreen : ListScreen
{
    private static readonly (string Id, string Name, string Glyph, string About)[] Categories =
    {
        // 9.0.26: My Device, above Home: the device's dashboard (overview, power and battery, system, more) on the right.
        ("mydevice", "My Device", Ui.HandheldGlyph, "Your device at a glance: live readings, power and battery, memory, storage and more"),
        ("overview", "Home", "\uE80F", "Your profile, your device at a glance, and the settings people change most"),
        // 9.0.12: right under Home, so Wi-Fi and Bluetooth are a press away (they were in Network and browser).
        ("connections", "Connections", "\uE701", "Wi-Fi, Bluetooth, quick settings, the network speed test and troubleshooting"),
        ("looks", "Themes", "\uE771", "Pick one of {styles} ready-made styles or create your own"),
        // 9.0.28: Look and feel is the look of everything (colors, background, font, the top bar, the display); what's
        // on Home (game art and covers, the corner icon) moved to Home screen.
        ("look", "Look and feel", "\uE790", "Wallpaper and moving background, colors, font, your profile picture, the top bar and the display"),
        ("home", "Home screen", "\uE8A9", "The games row and its buttons, game art and covers, animations, screen saver, starting and closing"),
        ("sound", "Sound and music", "\uE767", "Interface sounds, menu music, sound output and the equalizer, the Multimedia page"),
        ("gaming", "Gaming", "\uE768", "Launching games, while you play, Performance Boost, the overlay, cloud gaming"),
        ("library", "Library and stores", "\uE8F1", "Your library and stores, wishlist alerts, game pages, achievements, play time, service keys"),
        // 9.0.28: the controller and the in-game menu are two sections now (the in-game menu, its summon buttons and
        // the Game Bar widget had grown to half of Controller).
        ("controller", "Controller", "\uE7FC", "Button names and pictures, LB / RB pages, vibration, testing, typing and the handheld's buttons"),
        ("ingame", "In-game menu and widget", "\uE8A7", "Summon buttons, SquareDeck's quick menu or the Xbox Game Bar widget, and the widget's look and cards"),
        ("handheld", "{device}", Ui.HandheldGlyph, "TDP limit and processor power, lights, fans, battery care and buttons for this device"),
        // 9.0.28: the web browser joined Apps (it was a section of its own for a handful of settings).
        ("apps", "Apps and web browser", "\uE71D", "Installed apps, startup and default apps, and SquareDeck's web browser"),
        ("access", "Accessibility", "\uE776", "Seeing, motion, hearing, controls and timing, reading aloud"),
        ("system", "System and tools", "\uE7F8", "Battery and the charger check, notifications, disk cleanup, tools, Xbox mode, starting with Windows"),
        ("data", "Updates and data", "\uE777", "New versions, backup, downloaded art, start over"),
        ("privacy", "Privacy", "\uE72E", "SquareDeck collects nothing and tracks nothing: what stays on this device, and what goes online"),
        ("experimental", "Experimental", "\uE9D9", "Features still being tried out. They may change or go away")
    };

    /// <summary>
    /// The sections shown. On a recognized handheld it has a section of its own, named after the model, which is the one
    /// place for its TDP; on any other PC the TDP stays in Power and performance and that section isn't shown.
    /// </summary>
    private static (string Id, string Name, string Glyph, string About)[] VisibleCategories
    {
        get
        {
            // "{styles}" is the number of ready-made styles, counted when shown (see UiStyles.ReadyMadeCount).
            var all = Categories.Select(c => (c.Id, c.Name, c.Glyph, c.About.Replace("{styles}", UiStyles.ReadyMadeCount.ToString())));
            // 9.2.7: every feature has settled into its own place in Settings, so Experimental isn't listed while it's empty.
            if (!Labs.Features.Any(f => !Labs.Graduated.Contains(f.Id))) all = all.Where(c => c.Id != "experimental");
            if (!Handheld.IsHandheld) return all.Where(c => c.Id != "handheld").ToArray();
            return all.Select(c => c.Id switch
            {
                "handheld" => (c.Id, Handheld.DisplayName, c.Glyph, c.Item4),
                _ => c
            }).ToArray();
        }
    }

    /// <summary>
    /// Which groups of settings each section shows, from which part of the settings code. Null groups = all of that part.
    /// Sections can borrow groups from each other's parts, so settings sit where you'd look for them.
    /// </summary>
    private static readonly Dictionary<string, (string Part, string[]? Groups)[]> Sections = new()
    {
        ["looks"] = new[] { ("looks", (string[]?)null) },
        ["look"] = new[] { ("look", (string[]?)new[] { "Wallpaper and background", "Colors", "Font", "Your looks", "Profile" }), ("look", new[] { "Top bar", "Display", "Settings view and unlockables", "Switch 2 style pages", "Unlockables" }) },
        // 9.0.28: game art, covers and the corner icon sit with the rest of Home (Artwork and Home touches came from Look and feel).
        ["home"] = new[] { ("home", (string[]?)new[] { "Home row and buttons", "Buttons under the games" }), ("look", new[] { "Artwork" }), ("home", new[] { "Covers and companion" }),
                           ("look", new[] { "Home touches" }), ("home", new[] { "Animations", "Screen saver", "Starting and closing" }) },
        ["sound"] = new[] { ("sound", (string[]?)null) },
        ["gaming"] = new[] { ("games", (string[]?)new[] { "Launching games", "While playing" }), ("power", new[] { "Performance Boost", "NPU frame generation", "Game profiles", "Performance overlay" }), ("games", new[] { "Cloud gaming" }) },
        ["library"] = new[] { ("games", (string[]?)new[] { "Your library", "Wishlist and releases", "Game pages", "Store accounts", "Achievements, play time and captures", "Library and store features", "Pages and services", "Service keys" }) },
        ["controller"] = new[] { ("controller", (string[]?)new[] { "Buttons", "Vibration and testing", "Typing", "Handheld buttons" }) },
        ["ingame"] = new[] { ("controller", (string[]?)new[] { "Summon", "In-game menu", "Xbox Game Bar widget" }) },
        ["connections"] = new[] { ("network", (string[]?)new[] { "Connections", "Troubleshooting" }) },
        ["access"] = new[] { ("access", (string[]?)null) },
        ["apps"] = new[] { ("apps", (string[]?)null), ("network", new[] { "Web browser" }) },
        ["system"] = new[] { ("system", (string[]?)null) },
        ["data"] = new[] { ("data", (string[]?)null) },
        ["privacy"] = new[] { ("privacy", (string[]?)null) },
        ["experimental"] = new[] { ("experimental", (string[]?)null) },
        ["handheld"] = new[] { ("handheld", (string[]?)null) },
    };

    /// <summary>Section ids from earlier versions.</summary>
    private static string Upgrade(string id) => id switch
    {
        "games" => "gaming",
        "network" => "apps", // 9.0.28: the web browser is in Apps and web browser
        // Power and performance is gone: its TDP is in the handheld's section (or Gaming elsewhere), the rest in Gaming.
        "power" => Handheld.IsHandheld ? "handheld" : "gaming",
        _ => id
    };

    private string _category;
    private readonly StackPanel _nav = new();
    private Border _navPanel = null!;
    // How long the highlight rests on a category before its settings are shown (short, but moving through several
    // categories quickly doesn't build each one on the way).
    private readonly System.Windows.Threading.DispatcherTimer _switchSoon = new() { Interval = TimeSpan.FromMilliseconds(110) };
    private string? _pendingCategory;

    /// <summary>
    /// Every settings page and row, for Search: its name, subtitle, page, and how to open it there. A page has to be built to
    /// know its rows, so each page is a step of its own: built all at once they held Search shut for seconds.
    /// </summary>
    internal static List<Action<List<SearchSetting>>> IndexSteps(MainWindow host)
    {
        var steps = new List<Action<List<SearchSetting>>>();
        foreach (var c in VisibleCategories)
        {
            var cat = c;
            steps.Add(list =>
            {
            list.Add(new SearchSetting(cat.Name, cat.About, "Settings", cat.Glyph, () => new SettingsScreen(cat.Id)));
            try
            {
                var page = new SettingsScreen(cat.Id) { Host = host };
                foreach (var (label, sub) in page.RowLabels())
                {
                    string l = label;
                    list.Add(new SearchSetting(l, sub, cat.Name, cat.Glyph, () => new SettingsScreen(cat.Id) { FocusLabel = l }));
                }
            }
            catch (Exception) { }
            });
        }
        AddAllySteps(host, steps);
        return steps;
    }

    public SettingsScreen() : this((string?)null) { }

    /// <summary>
    /// Two panes: the sections on the left (moving through them shows each one straight away), their settings on
    /// the right. Your profile and a search box sit at the top of the left side.
    /// </summary>
    internal SettingsScreen(string? category) : this(category, null) { }

    /// <param name="allyPage">9.0.12: one of the device's Armoury Crate style pages (General, Performance, Lighting…), its tabs down the left.</param>
    internal SettingsScreen(string? category, string? allyPage)
        : base(allyPage != null ? AllyTitle(allyPage) : "Settings", "{Select}  Select      {Back}  Back", PanesLayout(allyPage != null))
    {
        _allyPage = allyPage;
        if (allyPage != null) category = AllyFirstTab(allyPage, category);
        _panes = _panesHost != null;
        if (_panes) BuildPanes(_panesHost!);
        _panesHost = null;
        _category = _allyPage != null ? category! : Upgrade(category ?? "overview"); // Settings opens on its home page
        // A light tick on the controller each time the highlight moves to another row (if vibration is on).
        AddHandler(UIElement.GotKeyboardFocusEvent, new System.Windows.Input.KeyboardFocusChangedEventHandler((_, e) =>
        {
            if (Host?.Settings.RumbleInSettings == true && e.NewFocus is Button && e.OldFocus is Button && !ReferenceEquals(e.NewFocus, e.OldFocus))
                Host.Rumble(16);
        }), true);
        _switchSoon.Tick += (_, _) =>
        {
            _switchSoon.Stop();
            if (_pendingCategory != null && _pendingCategory != _category) Show(_pendingCategory, focusContent: false);
        };
        BuildLayout();
        if (_switch2)
        {
            if (_allyPage != null) UseSwitch2Chrome(AllyTitle(_allyPage), AllyGlyph(_allyPage));
            else UseSwitch2Chrome("System Settings");
            Rows.Margin = new Thickness(18, 0, 40, 24);
            Rows.MaxWidth = 1180;
        }
    }

    /// <summary>Experimental > New Settings UI: drawn like the Switch 2's System Settings.</summary>
    private readonly bool _switch2 = Switch2Settings.On;

    protected override void AfterBuild()
    {
        if (!_switch2) return;
        RefreshSwitch2Colors(); // a UI style just chosen in Themes shows here straight away
        Switch2Settings.Restyle(Rows);
        // Themes: the style cards take the rimmed highlight card, like the tiles on the other Switch 2 pages.
        if (_category == "looks") Switch2Pages.RestyleTree(Rows);
    }


    /// <summary>
    /// The look decides the layout (PageDesign.Settings): one centered column (Home lists the sections; each opens
    /// on its own), a column on the left over the artwork (drawer), a wider column, or two panes with the sections
    /// on the left and their settings on the right (panes).
    /// </summary>
    private void BuildLayout()
    {
        switch (_panes ? "panes" : LayoutId)
        {
            case "drawer":
                Rows.Width = 880;
                Rows.HorizontalAlignment = HorizontalAlignment.Left;
                Rows.Margin = new Thickness(70, 0, 0, 24);
                break;
            case "wide":
                Rows.Width = 1180;
                Rows.HorizontalAlignment = HorizontalAlignment.Center;
                Rows.Margin = new Thickness(0, 0, 0, 24);
                break;
            case "panes":
                Rows.Width = double.NaN;
                Rows.MaxWidth = 1100;
                Rows.HorizontalAlignment = HorizontalAlignment.Stretch;
                Rows.Margin = new Thickness(0, 0, 36, 24);
                break;
            default:
                Rows.Width = 1040;
                Rows.HorizontalAlignment = HorizontalAlignment.Center;
                Rows.Margin = new Thickness(0, 0, 0, 24);
                break;
        }
    }

    /// <summary>
    /// The page's layout: the look's own, unless Experimental > Settings view style picks one. "column" (one
    /// centered column), "wide", "drawer" (on the left over the artwork), "panes" (sections on the left) or "tiles"
    /// (Settings home shows the sections as a grid of tiles).
    /// </summary>
    internal static string LayoutId
    {
        get
        {
            if (UiLayouts.SettingsOverride is { } follow) return follow; // 9.0.30: Experimental > UI layout
            if (Switch2Settings.On) return "panes"; // New Settings UI: sections on the left, as on the Switch 2
            var chosen = Labs.On("settingsview") ? Labs.Get("settings.layout", "auto") : "auto";
            return chosen == "auto" ? LookChrome.Design.Settings : chosen;
        }
    }

    public static readonly (string Id, string Name, string About)[] Layouts =
    {
        ("auto", "Follow the style", "Each UI style's own layout"),
        ("column", "Single column", "One centered list; Settings home lists the sections"),
        ("wide", "Wide column", "A wider list that shows more on each row"),
        ("drawer", "Side drawer", "A list on the left, over the wallpaper or artwork"),
        ("panes", "Two panes", "The sections down the left, their settings on the right"),
        ("tiles", "Tiles", "Settings home shows the sections as big tiles"),
    };

    private async void ChooseLayout()
    {
        int c = await Host.AskAsync("Settings view style", "How the Settings page is laid out. Settings reopens in the new layout.",
            Layouts.Select(l => l.Name).ToArray());
        if (c < 0) return;
        Labs.Put("settings.layout", Layouts[c].Id);
        // The layout is set up when the page opens, so open it again.
        Host.Pop(this);
        Host.Push(new SettingsScreen("look"));
    }

    // ---------------------------------------------------------------- two panes (console-style looks)

    [ThreadStatic] private static Grid? _panesHost;
    private readonly bool _panes;

    /// <summary>For looks with two panes: a grid with room on the left for the sections and the settings on the right.</summary>
    private static Func<ScrollViewer, UIElement>? PanesLayout(bool devicePage = false)
    {
        // The device's own pages keep their tabs down the left whatever the UI layout's Settings view is (9.0.30).
        if (LayoutId != "panes" && !(devicePage && Switch2Settings.On)) return null;
        return scroll =>
        {
            var grid = new Grid();
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            grid.ColumnDefinitions.Add(new ColumnDefinition());
            Grid.SetColumn(scroll, 1);
            grid.Children.Add(scroll);
            _panesHost = grid;
            return grid;
        };
    }

    private void BuildPanes(Grid host)
    {
        var navScroll = new ScrollViewer
        {
            Content = _nav, Focusable = false, VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, PanningMode = PanningMode.VerticalOnly
        };
        _navPanel = new Border { Child = navScroll, Margin = new Thickness(0, 0, 30, 12), Width = 300 };
        // Each console draws its list of sections its own way.
        if (Switch2Settings.On)
        {
            // The Switch 2: plain names, a thin line between the list and the settings.
            _navPanel.Background = Brushes.Transparent;
            _navPanel.SetResourceReference(Border.BorderBrushProperty, "S2Line");
            _navPanel.BorderThickness = new Thickness(0, 0, 1, 0);
            _navPanel.Margin = new Thickness(22, 8, 26, 8);
        }
        else switch (Looks.Current.Id)
        {
            case "deck":
                _navPanel.Background = new SolidColorBrush(Color.FromArgb(0xE6, 0x14, 0x16, 0x1B));
                _navPanel.CornerRadius = new CornerRadius(4);
                break;
            case "xdash":
                _navPanel.Background = new SolidColorBrush(Color.FromArgb(0xB3, 0x10, 0x12, 0x14));
                _navPanel.BorderBrush = new SolidColorBrush(Color.FromArgb(0x26, 0xFF, 0xFF, 0xFF));
                _navPanel.BorderThickness = new Thickness(0, 0, 1, 0);
                break;
            default:
                _navPanel.Background = Brushes.Transparent;
                break;
        }
        host.Children.Add(_navPanel);
    }

    /// <summary>Marks the section you're in on the left pane.</summary>
    private void MarkNav()
    {
        if (!_panes) return;
        foreach (var b in _nav.Children.OfType<Button>())
            if (b.DataContext is string tag && tag.StartsWith("nav:") && tag is not ("nav:toggle" or "nav:profile" or "nav:search"))
                b.Tag = tag == "nav:" + _category ? "selected" : null;
    }

    public override void OnShown()
    {
        if (_panes) { SizeNav(animate: false); BuildNav(); }
        if (FocusLabel != null) { Rebuild(); return; } // opened from Search: land on that row
        ForgetRow();
        Rebuild();
    }

    public override void OnResumed() => Rebuild(); // back on the setting that opened the page

    public override void OnCovered() { base.OnCovered(); _device?.StopEmbedded(); }

    public override void OnClosed() { _switchSoon.Stop(); _device?.StopEmbedded(); }

    /// <summary>9.0.26: the My Device dashboard shown in the My Device section.</summary>
    private MyDeviceScreen? _device;

    public override void FocusDefault()
    {
        if (_panes && NavRow(_category) is { } nav) { nav.Focus(); return; }
        Rows.Children.OfType<Button>().FirstOrDefault()?.Focus();
    }

    public override bool OnAction(NavAction action)
    {
        // Themes: LT / RT step through its tabs (Themes, My own style, Unlockable).
        // 9.4.1: only from inside Themes. With the highlight on the list of sections, LT / RT going past Themes used to
        // switch its tab and pull the highlight over into its styles, with no button pressed.
        if (action is NavAction.LT or NavAction.RT && _category == "looks" && _group == null && (!_panes || Rows.IsKeyboardFocusWithin))
        {
            string[] tabs = AnyUnlockable ? new[] { "themes", "mine", "unlockable" } : new[] { "themes", "mine" };
            int at = Math.Max(0, Array.IndexOf(tabs, _stylesTab));
            _stylesTab = tabs[(at + (action == NavAction.RT ? 1 : -1) + tabs.Length) % tabs.Length];
            UiSound.Page();
            Rebuild();
            FocusLater(Rows.Children.OfType<StackPanel>().SelectMany(p => p.Children.OfType<Button>()).FirstOrDefault(b => b.Tag as string == "active"));
            return true;
        }
        if (action != NavAction.Back) return false;
        // B steps back: a group to its section, a section to Settings home, then out of Settings.
        if (_group != null) { LeaveGroup(); return true; }
        // Two panes: from the settings back to the list of sections, then out.
        if (_panes)
        {
            if (Rows.IsKeyboardFocusWithin)
            {
                // 9.0.38: back to the section's name on the left; if that can't take the highlight, the first one that can
                // (B never just does nothing).
                if (NavRow(_category) is { } nav && nav.Focus()) { nav.BringIntoView(); return true; }
                if (_nav.Children.OfType<Button>().FirstOrDefault(b => b.IsVisible && b.Focusable) is { } any && any.Focus()) return true;
            }
            return false;
        }
        if (_category != "overview")
        {
            var from = _category;
            Show("overview", focusContent: false);
            ReturnScroll(Rows.Children.OfType<Button>().FirstOrDefault(b => b.DataContext as string == "section:" + from));
            return true;
        }
        return false;
    }

    private Button? NavRow(string id) => _nav.Children.OfType<Button>().FirstOrDefault(b => b.DataContext as string == "nav:" + id);

    private bool Collapsed => !_switch2 && Host.Settings.SettingsNavCollapsed;

    /// <summary>Shrinks the list of sections to icons only, or opens it back up (like the library's sidebar).</summary>
    private void ToggleNav()
    {
        Host.Settings.SettingsNavCollapsed = !Collapsed;
        Host.Settings.Save();
        SizeNav(animate: true);
        BuildNav();
        FocusLater(_nav.Children.OfType<Button>().FirstOrDefault(b => b.DataContext as string == "nav:toggle"));
    }

    private void SizeNav(bool animate)
    {
        double target = _switch2 ? 380 : Collapsed ? 96 : 300;
        _navPanel.Padding = Collapsed ? new Thickness(8, 12, 8, 12) : new Thickness(10, 12, 10, 12);
        if (!animate || Theme.ReduceMotion)
        {
            _navPanel.BeginAnimation(WidthProperty, null);
            _navPanel.Width = target;
            return;
        }
        var slide = new System.Windows.Media.Animation.DoubleAnimation(_navPanel.ActualWidth > 0 ? _navPanel.ActualWidth : target, target, TimeSpan.FromMilliseconds(220))
        {
            EasingFunction = new System.Windows.Media.Animation.CubicEase { EasingMode = System.Windows.Media.Animation.EasingMode.EaseOut }
        };
        slide.Completed += (_, _) => { _navPanel.BeginAnimation(WidthProperty, null); _navPanel.Width = target; };
        _navPanel.BeginAnimation(WidthProperty, slide);
    }

    private void BuildNav()
    {
        _nav.Children.Clear();
        if (_allyPage != null) { BuildAllyNav(); return; }
        if (_switch2) { BuildSwitch2Nav(); return; }
        if (Collapsed) { BuildBlade(); return; }

        var shrink = Ui.Row("Show icons only", null, "\uE76B");
        shrink.FontSize = 15;
        shrink.DataContext = "nav:toggle";
        shrink.Margin = new Thickness(0, 0, 0, 6);
        shrink.Click += (_, _) => ToggleNav();
        _nav.Children.Add(shrink);
        _nav.Children.Add(new Border { Height = 2 });

        // You: profile picture, name and version; opens the profile page.
        var me = new DockPanel();
        var face = Avatars.Build(Host.Settings.Avatar, 44);
        face.Margin = new Thickness(0, 0, 12, 0);
        DockPanel.SetDock(face, Dock.Left);
        me.Children.Add(face);
        var (persona, account) = SteamLibrary.GetSteamNames();
        var who = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        var name = Ui.Text(persona ?? account ?? "Your profile", 17, "FgBrush", bold: true);
        name.TextTrimming = TextTrimming.CharacterEllipsis;
        who.Children.Add(name);
        who.Children.Add(Ui.Text("SquareDeck " + Updater.Current, 13, "SubtleBrush"));
        me.Children.Add(who);
        var profile = new Button { Style = Ui.StyleOf("RowButton"), Content = me, Margin = new Thickness(0, 0, 0, 8), DataContext = "nav:profile" };
        profile.Click += (_, _) => Host.Push(new ProfileScreen());
        _nav.Children.Add(profile);
        _nav.Children.Add(new Border { Height = 2 }); // keeps it out of the group below

        // Find a setting by name.
        var search = Ui.Row("Find a setting", null, "\uE721");
        search.FontSize = 16;
        search.DataContext = "nav:search";
        search.Margin = new Thickness(0, 0, 0, 12);
        search.Click += (_, _) => Host.Push(new SearchScreen(settingsOnly: true));
        _nav.Children.Add(search);
        _nav.Children.Add(new Border { Height = 2 });

        foreach (var c in VisibleCategories)
        {
            string id = c.Id;
            var row = Ui.Row(c.Name, null, c.Glyph);
            row.FontSize = 16;
            row.Margin = new Thickness(0, 1, 0, 1);
            row.DataContext = "nav:" + id;
            if (id == _category) row.Tag = "selected";
            // Moving onto a section shows it; selecting it goes into its settings.
            row.GotKeyboardFocus += (_, _) =>
            {
                _pendingCategory = id;
                _switchSoon.Stop();
                _switchSoon.Start();
            };
            row.Click += (_, _) => Show(id, focusContent: true);
            _nav.Children.Add(row);
        }
        Ui.GroupRows(_nav);
    }

    /// <summary>
    /// The New Settings UI's list of sections, like the Switch 2's: plain names (no icons), a thin line between groups,
    /// the section you're in in blue with a bar beside it. "Find a setting" leads the list.
    /// </summary>
    private void BuildSwitch2Nav()
    {
        _navPanel.Padding = new Thickness(0, 4, 18, 4);
        Button Plain(string label, string tag)
        {
            // No color of its own: it takes the row's, so the section you're in turns blue.
            var text = new TextBlock { Text = label, FontSize = 19, TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center };
            var b = new Button { Style = Switch2Settings.NavStyle, Content = text, DataContext = tag };
            _nav.Children.Add(b);
            return b;
        }
        void Rule()
        {
            var line = new Border { Height = 1, Margin = new Thickness(40, 6, 10, 6) };
            line.SetResourceReference(Border.BackgroundProperty, "S2Line");
            _nav.Children.Add(line);
        }
        Plain("Find a setting", "nav:search").Click += (_, _) => Host.Push(new SearchScreen(settingsOnly: true));
        Rule();
        // Groups, as the Switch 2 rules off its list.
        // 9.0.28: you and your device | connecting | how it looks and sounds | playing | apps and Windows | updates.
        var breaks = new HashSet<string> { "overview", "connections", "sound", "handheld", "system", "data" };
        foreach (var c in VisibleCategories)
        {
            string id = c.Id;
            var row = Plain(c.Name, "nav:" + id);
            if (id == _category) row.Tag = "selected";
            row.GotKeyboardFocus += (_, _) =>
            {
                _pendingCategory = id;
                _switchSoon.Stop();
                _switchSoon.Start();
            };
            row.Click += (_, _) => Show(id, focusContent: true);
            if (breaks.Contains(id) && id != VisibleCategories[^1].Id) Rule();
        }
    }

    /// <summary>The sections as a blade of icons: open it up, you, find a setting, then each section.</summary>
    private void BuildBlade()
    {
        Button Add(Button b, string tag, Thickness margin)
        {
            b.DataContext = tag;
            b.Margin = margin;
            _nav.Children.Add(b);
            return b;
        }
        Add(Ui.BladeButton("\uE76C", "Show the names"), "nav:toggle", new Thickness(0, 0, 0, 4)).Click += (_, _) => ToggleNav();
        var face = Avatars.Build(Host.Settings.Avatar, 40);
        Add(Ui.BladeButton(null, "Your profile", picture: face), "nav:profile", new Thickness(0, 4, 0, 0)).Click += (_, _) => Host.Push(new ProfileScreen());
        Add(Ui.BladeButton("\uE721", "Find a setting"), "nav:search", new Thickness(0, 0, 0, 8)).Click += (_, _) => Host.Push(new SearchScreen(settingsOnly: true));
        foreach (var c in VisibleCategories)
        {
            string id = c.Id;
            var row = Add(Ui.BladeButton(c.Glyph, c.Name, selected: id == _category), "nav:" + id, new Thickness(0));
            row.GotKeyboardFocus += (_, _) =>
            {
                _pendingCategory = id;
                _switchSoon.Stop();
                _switchSoon.Start();
            };
            row.Click += (_, _) => Show(id, focusContent: true);
        }
    }

    /// <summary>Shows a section on the right, keeping the focus where it is unless asked to move into it.</summary>
    private void Show(string id, bool focusContent)
    {
        _switchSoon.Stop();
        RememberScroll();
        if (_category != id) _group = null;
        _category = id;
        _lastCategory = id;
        SuppressAutoFocus = true;
        ForgetRow(); // a different section starts at its top
        Rebuild();
        SuppressAutoFocus = false;
        RowsScroll.ScrollToTop();
        MarkNav();
        if (_panes && !focusContent)
        {
            // Moving through the sections: the highlight stays on the left. 9.4.1: and is put back there if anything in the
            // section just shown (Themes' style cards) took it while it was being drawn.
            var held = System.Windows.Input.Keyboard.FocusedElement as UIElement;
            if (held != null && _nav.IsAncestorOf(held))
                Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Background, new Action(() =>
                {
                    if (Rows.IsKeyboardFocusWithin && held.IsVisible) held.Focus();
                }));
            return;
        }
        // The first setting (past the way back), or the first card on Settings home.
        if (id == "mydevice") { FocusMyDevice(); return; }
        FocusLater(Rows.Children.OfType<Button>().Skip(id == "overview" || _panes ? 0 : 1).FirstOrDefault() ?? Rows.Children.OfType<Button>().FirstOrDefault());
    }

    /// <summary>
    /// 10.8.1: My Device opens at its top. Its first button is a long way down (the gauges and readings above it aren't
    /// buttons), and putting the highlight on it scrolled the page there, so the section opened part-way down. The
    /// highlight goes on that button only when it's on the first screenful; otherwise it stays where it is (the list of
    /// sections) and the page stays at its top. Either way Down and the right stick move on through it.
    /// </summary>
    private void FocusMyDevice()
    {
        Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Loaded, new Action(() =>
        {
            if (_category != "mydevice") return;
            RowsScroll.ScrollToTop();
            RowsScroll.UpdateLayout();
            var first = FirstButtonIn(Rows);
            if (first == null) return;
            bool inView = false;
            try
            {
                double bottom = first.TranslatePoint(new Point(0, first.ActualHeight), RowsScroll).Y;
                inView = bottom > 0 && bottom <= RowsScroll.ViewportHeight;
            }
            catch (Exception) { }
            if (inView || !_panes) first.Focus();
            // Without the list of sections there's nowhere else for the highlight, so it goes on the button, and the
            // page is put back at its top once that has scrolled it.
            if (!inView)
                Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.ContextIdle, new Action(() => { if (_category == "mydevice") RowsScroll.ScrollToTop(); }));
        }));
    }

    /// <summary>9.0.26: the first button anywhere inside (My Device's tiles sit in panels, not straight in the rows).</summary>
    private static Button? FirstButtonIn(DependencyObject root)
    {
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
        {
            var child = VisualTreeHelper.GetChild(root, i);
            if (child is Button b && b.Focusable && b.IsEnabled) return b;
            if (FirstButtonIn(child) is { } found) return found;
        }
        return null;
    }

    protected override void Build()
    {
        var s = Host.Settings;
        if (_allyPage != null) { BuildAllyPage(s); return; } // 9.0.12: a tab of one of the device's pages
        // The handheld's section only exists on a handheld; elsewhere its TDP settings are in Power and performance.
        if (_category == "handheld" && !Handheld.IsHandheld) _category = "gaming";
        var cat = VisibleCategories.FirstOrDefault(c => c.Id == _category);
        if (cat.Id == null) { _category = "overview"; cat = VisibleCategories.First(c => c.Id == "overview"); }
        // 9.0.26: My Device: the device's whole dashboard, live while it's shown.
        if (_category == "mydevice")
        {
            Rows.Children.Add(SectionHint(cat.About));
            if (_indexing) return;
            _device ??= new MyDeviceScreen(embedded: true);
            Rows.Children.Add(_device.Embed(Host));
            return;
        }
        _device?.StopEmbedded();

        // The top of a section is just its hint (what's in it); the section's name is already selected on the left.
        // Inside a group there's nothing up here: the group's own title is below. Organize keeps this first element.
        // Settings home has none: the page is already titled "Settings".
        if (_category == "overview") { Rows.Children.Add(new Border { Height = 6 }); AddUndoRow(); BuildOverview(s); return; }
        Rows.Children.Add(SectionHint(_group == null ? cat.About : null));

        if (_panes) goto sections; // the sections are on the left; no way back needed
        var back = Ui.Row("Settings", null, "\uE72B", subtitle: "Back to all settings");
        back.Click += (_, _) => OnAction(NavAction.Back);
        back.Margin = new Thickness(0, 8, 0, 4);
        back.Tag = "back";
        Rows.Children.Add(back);
        Rows.Children.Add(new Border { Height = 4 });
        sections:
        foreach (var (part, groups) in Sections[_category])
        {
            int start = Rows.Children.Count;
            switch (part)
            {
                case "looks": BuildLooks(s); break;
                case "look": BuildLook(s); break;
                case "home": BuildHome(s); break;
                case "sound": BuildSound(s); break;
                case "controller": BuildController(s); break;
                case "power": BuildPower(s); break;
                case "apps": BuildApps(s); break;
                case "games": BuildGames(s); break;
                case "access": BuildAccess(s); break;
                case "network": BuildNetwork(s); break;
                case "system": BuildSystem(s); break;
                case "data": BuildData(s); break;
                case "privacy": BuildPrivacy(); break;
                case "experimental": BuildExperimental(s); break;
                case "handheld": BuildAllyHub(s); break; // 9.0.12: Armoury Crate style, in the Switch 2 look
            }
            if (groups != null) KeepGroups(start, groups);
        }
        Organize(cat.Name);
        if (!_indexing) AddUndoRow(at: 1);
    }

    /// <summary>This version's changes, from the changelog that comes with SquareDeck (GitHub's if it's missing).</summary>
    private async Task ShowThisVersionAsync()
    {
        string? log = null;
        try
        {
            log = await Updater.ChangelogAsync(CancellationToken.None); // 10.0.1: the GitHub release notes
        }
        catch (Exception) { }
        var current = Updater.Current;
        var previous = new Version(current.Major, current.Minor, Math.Max(0, current.Build - 1));
        string notes = log == null ? "" : Updater.ChangelogSince(log, previous, current);
        if (notes.Length == 0) { Host.Push(new ChangelogScreen()); return; }
        Host.Push(new WhatsNewScreen(previous, current, notes));
    }

    // ---------------------------------------------------------------- undo

    /// <summary>"Undo …" for a minute after a big change (a new theme, a section reset).</summary>
    private void AddUndoRow(int at = -1)
    {
        if (Host.Undoable is not { } undo) return;
        var row = Ui.Row("Undo", null, "\uE7A7", subtitle: undo.What);
        row.Click += (_, _) => { Host.RunUndo(); Rebuild(); };
        row.Margin = new Thickness(0, 6, 0, 4);
        if (at >= 0 && at <= Rows.Children.Count) Rows.Children.Insert(at, row);
        else Rows.Children.Add(row);
    }

    /// <summary>Of the rows added since <paramref name="start"/>, keeps only the named groups (in the order they were built).</summary>
    private void KeepGroups(int start, string[] groups)
    {
        var added = Rows.Children.Cast<UIElement>().Skip(start).ToList();
        bool keep = false;
        foreach (var e in added)
        {
            if (e is TextBlock { Tag: "group" } h) keep = groups.Contains(h.Text);
            if (!keep) Rows.Children.Remove(e);
        }
    }

    // ---------------------------------------------------------------- the Home section: a dashboard

    private void BuildOverview(Settings s)
    {
        // You and your device.
        var me = new DockPanel();
        var face = Avatars.Build(s.Avatar, 64);
        face.Margin = new Thickness(0, 0, 18, 0);
        DockPanel.SetDock(face, Dock.Left);
        me.Children.Add(face);
        var who = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        who.Children.Add(Ui.Text(UserName.Display, 24, "FgBrush", bold: true));
        var facts = new List<string> { "SquareDeck " + Updater.Current };
        if (Battery.GetPercent() is int battery) facts.Add(battery + "% battery");
        if (TdpControl.Ready) facts.Add(TdpControl.EffectiveWatts + " W TDP");
        who.Children.Add(Ui.Text(string.Join("   \u00B7   ", facts), 14, "SubtleBrush"));
        me.Children.Add(who);
        var profile = new Button { Style = Ui.StyleOf("RowButton"), Content = me, Padding = new Thickness(18, 14, 18, 14) };
        profile.Click += (_, _) => Host.Push(new ProfileScreen());
        Rows.Children.Add(profile);
        Rows.Children.Add(new Border { Height = 4 });

        var search = Ui.Row("Find a setting", null, "\uE721", subtitle: "Search every setting by name");
        search.Click += (_, _) => Host.Push(new SearchScreen(settingsOnly: true));
        search.Margin = new Thickness(0, 8, 0, 0);
        Rows.Children.Add(search);
        var health = Ui.Row("Device health", null, "\uE95E", subtitle: "Who controls the lights, the TDP and the buttons, anything in the way, and Collect a report");
        health.Click += (_, _) => Host.Push(new DeviceHealthScreen());
        health.Margin = new Thickness(0, 4, 0, 0);
        Rows.Children.Add(health);
        // Sleep animation, adaptive hibernation, sleep timers and power plan together (they were spread over Looks and
        // System, and hard to find).
        var power = Ui.Row("Power options", null, "\uE7E8", subtitle: "Sleep animation, adaptive hibernation, sleep and screen-off timers, power plan");
        power.Click += (_, _) => Host.Push(new PowerOptionsScreen());
        power.Margin = new Thickness(0, 4, 0, 0);
        Rows.Children.Add(power);
        var windows = Ui.Row("Open Windows Settings", null, "\uE713", subtitle: "Windows' own Settings app, for anything SquareDeck doesn't cover");
        windows.Click += (_, _) => ProcessUtil.Open("ms-settings:");
        windows.Margin = new Thickness(0, 4, 0, 0);
        Rows.Children.Add(windows);
        var tour = Ui.Row("Take the tour", null, "\uE7BE", subtitle: "Seven short cards on where things are: Home, the library, the widget, Settings and power");
        tour.Click += (_, _) => _ = Host.RunTourAsync();
        tour.Margin = new Thickness(0, 4, 0, 0);
        Rows.Children.Add(tour);
        var feedback = Ui.Row("Send feedback", null, "\uED15", subtitle: "Report a problem or suggest an idea on GitHub, with your version and device filled in");
        feedback.Click += async (_, _) =>
        {
            int pick = await Host.AskAsync("Send feedback", "Both open in your browser on SquareDeck's GitHub page. A GitHub account is needed to post.", "Report a problem", "Suggest an idea", "Cancel");
            if (pick == 0) Host.Push(new BugReportScreen());
            else if (pick == 1) ProcessUtil.Open(Labs.IdeaUrl());
        };
        feedback.Margin = new Thickness(0, 4, 0, 0);
        Rows.Children.Add(feedback);
        // 10.1.0: no Your play time row here any more (it's in the Game library, and under Settings > System).
        // 9.2.7: no My Device row here: it has its own section, listed just above Home.
        Rows.Children.Add(new Border { Height = 4 });

        // Every section, as a card (two panes list them on the left already).
        if (_panes) return;
        if (LayoutId == "tiles")
        {
            AddHeader("All settings");
            var wrap = new WrapPanel { HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 4, 0, 8) };
            foreach (var c in VisibleCategories.Where(c => c.Id != "overview"))
            {
                var id = c.Id;
                var cardFace = new StackPanel { Width = 220, Height = 132, Margin = new Thickness(12) };
                var glyph = Ui.Glyph(c.Glyph, 40, "AccentBrush");
                glyph.HorizontalAlignment = HorizontalAlignment.Left;
                cardFace.Children.Add(glyph);
                var title = Ui.Text(c.Name, 19, "FgBrush", bold: true);
                title.Margin = new Thickness(0, 12, 0, 2);
                cardFace.Children.Add(title);
                var about = Ui.Text(c.About, 12, "SubtleBrush");
                about.TextWrapping = TextWrapping.Wrap;
                about.TextTrimming = TextTrimming.CharacterEllipsis;
                about.MaxHeight = 34;
                cardFace.Children.Add(about);
                var card = new Border { Child = cardFace, CornerRadius = new CornerRadius(Math.Max(Theme.TileCorner, 8)) };
                card.SetResourceReference(Border.BackgroundProperty, "CircleBrush");
                var tile = Ui.Tile(card);
                tile.Margin = new Thickness(6);
                tile.DataContext = "section:" + id;
                tile.Click += (_, _) => Show(id, focusContent: true);
                wrap.Children.Add(tile);
            }
            Rows.Children.Add(wrap);
            return;
        }
        AddHeader("All settings");
        foreach (var c in VisibleCategories.Where(c => c.Id != "overview"))
        {
            var id = c.Id;
            var row = AddRow(c.Name, null, c.Glyph, click: () => Show(id, focusContent: true), subtitle: c.About);
            row.DataContext = "section:" + id;
        }
    }

    /// <summary>Opens a section, a group in it, and puts the highlight on one row.</summary>
    private void Jump(string section, string group, string? row)
    {
        Show(section, focusContent: false);
        _group = group;
        ForgetRow();
        if (row != null) FocusLabel = row;
        Rebuild();
        if (row == null) FocusLater(Rows.Children.OfType<Button>().Skip(1).FirstOrDefault());
    }

    // ---------------------------------------------------------------- groups: a tidy overview, one group at a time

    private string? _group;       // the group open inside the section, or null for the overview
    private bool _indexing;        // building for Search: keep every row

    /// <summary>Headers in Settings mark the start of a group.</summary>
    private new void AddHeader(string text)
    {
        var header = Ui.Header(text);
        header.Tag = "group";
        Rows.Children.Add(header);
    }

    internal new List<(string Label, string? Subtitle)> RowLabels()
    {
        _indexing = true;
        try { return base.RowLabels(); }
        finally { _indexing = false; }
    }

    /// <summary>
    /// Sections with several groups open as a short list of group cards (name, icon, what's inside); choosing one
    /// shows just that group's settings, with a way back. Small sections stay as one list.
    /// </summary>
    private void Organize(string section)
    {
        if (_indexing) return;
        // The way back (to Settings home) stays at the top; it isn't part of any group.
        var backRow = Rows.Children.OfType<Button>().FirstOrDefault(b => b.Tag as string == "back");
        var all = Rows.Children.Cast<UIElement>().Skip(1).ToList();
        int backAt = backRow != null ? all.IndexOf(backRow) : -1;
        var body = backAt < 0 ? all : all.Where((e, i) => i != backAt && i != backAt + 1).ToList();
        // Pinned parts (a section's own header card, like the handheld's picture) stay at the top of the hub, in no group.
        var pinned = body.Where(e => e is FrameworkElement { Tag: "pinned" }).ToList();
        body = body.Except(pinned).ToList();
        var groups = new List<(string Name, List<UIElement> Items)>();
        foreach (var e in body)
        {
            if (e is TextBlock { Tag: "group" } h) groups.Add((h.Text, new List<UIElement>()));
            else
            {
                if (groups.Count == 0) groups.Add(("General", new List<UIElement>()));
                groups[^1].Items.Add(e);
            }
        }
        groups.RemoveAll(g => g.Items.Count == 0);
        int rows = body.Count(e => e is Button);
        if (groups.Count <= 1 || rows <= 8) { _group = null; return; }

        // Opened from Search: go straight to the group holding that row.
        if (FocusLabel != null)
            foreach (var g in groups)
                if (g.Items.OfType<Button>().Any(b => LabelOf(b)?.Label == FocusLabel)) { _group = g.Name; break; }

        if (_group != null && groups.FirstOrDefault(g => g.Name == _group) is { Name: not null } open)
        {
            var banner = Rows.Children[0];
            Rows.Children.Clear();
            Rows.Children.Add(banner);
            var back = Ui.Row(section, null, "\uE72B", subtitle: "Back to all " + section.ToLowerInvariant() + " settings");
            back.Click += (_, _) => LeaveGroup();
            back.Margin = new Thickness(0, 6, 0, 4);
            Rows.Children.Add(back);
            Rows.Children.Add(new Border { Height = 6 }); // keeps it out of the group below
            var title = Ui.Text(open.Name, 24, "FgBrush", bold: true);
            title.Margin = new Thickness(6, 14, 0, 8);
            Rows.Children.Add(title);
            foreach (var e in open.Items) Rows.Children.Add(e);
            return;
        }
        _group = null;

        var top = Rows.Children[0];
        Rows.Children.Clear();
        Rows.Children.Add(top);
        if (backRow != null) { Rows.Children.Add(backRow); Rows.Children.Add(new Border { Height = 6 }); }
        foreach (var p in pinned) Rows.Children.Add(p);
        Rows.Children.Add(new Border { Height = 4 });
        foreach (var g in groups)
        {
            var name = g.Name;
            var buttons = g.Items.OfType<Button>().ToList();
            string glyph = buttons.Select(GlyphOf).FirstOrDefault(x => x != null) ?? "\uE713";
            var labels = buttons.Select(b => LabelOf(b)?.Label).Where(l => !string.IsNullOrEmpty(l)).Take(3).ToList();
            var card = new Grid();
            card.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            card.ColumnDefinitions.Add(new ColumnDefinition());
            card.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var badge = new Border { Width = 50, Height = 50, CornerRadius = new CornerRadius(14), Margin = new Thickness(0, 0, 18, 0) };
            var a = (Application.Current.Resources["AccentBrush"] as SolidColorBrush)?.Color ?? Colors.DeepSkyBlue;
            badge.Background = new LinearGradientBrush(Color.FromArgb(0xFF, a.R, a.G, a.B), Color.FromArgb(0x90, a.R, a.G, a.B), 45);
            var icon = Ui.Glyph(glyph, 22, "BgBrush");
            icon.HorizontalAlignment = HorizontalAlignment.Center;
            icon.VerticalAlignment = VerticalAlignment.Center;
            badge.Child = icon;
            card.Children.Add(badge);
            var text = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            text.Children.Add(Ui.Text(name, 20, "FgBrush", bold: true));
            var sub = Ui.Text($"{buttons.Count} {(buttons.Count == 1 ? "setting" : "settings")}  \u00B7  {string.Join(", ", labels)}", 14, "SubtleBrush");
            sub.TextTrimming = TextTrimming.CharacterEllipsis;
            sub.Margin = new Thickness(0, 3, 0, 0);
            text.Children.Add(sub);
            Grid.SetColumn(text, 1);
            card.Children.Add(text);
            var chevron = Ui.Glyph("\uE76C", 16, "SubtleBrush");
            chevron.VerticalAlignment = VerticalAlignment.Center;
            Grid.SetColumn(chevron, 2);
            card.Children.Add(chevron);
            var button = new Button { Style = Ui.StyleOf("RowButton"), Content = card, Padding = new Thickness(18, 14, 18, 14), Margin = new Thickness(0, 0, 0, 10) };
            button.Click += (_, _) => EnterGroup(name);
            Rows.Children.Add(button);
            Rows.Children.Add(new Border { Height = 0 }); // each card stands on its own (not merged into one group)
        }
    }

    private static string? GlyphOf(Button b)
    {
        string? found = null;
        void Walk(object node)
        {
            if (found != null) return;
            if (node is TextBlock t && Equals(t.FontFamily, Ui.IconFont) && !string.IsNullOrEmpty(t.Text)) { found = t.Text; return; }
            if (node is DependencyObject d) foreach (var c in LogicalTreeHelper.GetChildren(d)) Walk(c);
        }
        Walk(b);
        return found;
    }

    /// <summary>How far each section (and group) was scrolled, so stepping back returns to the same place.</summary>
    private readonly Dictionary<string, double> _scrolled = new();
    private string ViewKey => _category + "|" + (_group ?? "");
    private void RememberScroll() => _scrolled[ViewKey] = RowsScroll.VerticalOffset;

    /// <summary>After stepping back: the page scrolled as it was, then the highlight on the row you came from.</summary>
    private void ReturnScroll(Button? row)
    {
        double at = _scrolled.TryGetValue(ViewKey, out var v) ? v : 0;
        Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Loaded, new Action(() =>
        {
            RowsScroll.ScrollToVerticalOffset(at);
            if (row != null) Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Background, new Action(() => { row.Focus(); row.BringIntoView(); }));
        }));
    }

    private void EnterGroup(string name)
    {
        RememberScroll();
        _group = name;
        ForgetRow();
        Rebuild();
        RowsScroll.ScrollToTop();
        // The first setting of the group, not the way back.
        FocusLater(Rows.Children.OfType<Button>().Skip(1).FirstOrDefault() ?? Rows.Children.OfType<Button>().FirstOrDefault());
    }

    private void LeaveGroup()
    {
        var name = _group;
        _group = null;
        ForgetRow();
        Rebuild();
        ReturnScroll(Rows.Children.OfType<Button>().FirstOrDefault(b => LabelOf(b)?.Label == name));
    }

    /// <summary>The section's banner: a big icon in a highlight-colored badge, its name, and what it covers.</summary>
    /// <summary>The line at the top of a section saying what's in it (an empty spacer inside a group).</summary>
    private static UIElement SectionHint(string? about)
    {
        if (about == null) return new Border { Height = 2 };
        var hint = Ui.Text(about, 15, "SubtleBrush");
        hint.TextWrapping = TextWrapping.Wrap;
        hint.TextTrimming = TextTrimming.None;
        hint.Margin = new Thickness(8, 2, 8, 8);
        return hint;
    }

    private static readonly int[] TextSizes = { 100, 115, 130, 150 };
}
