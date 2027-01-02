using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Shapes;
using SquareDeck.Services;

namespace SquareDeck.Screens;

/// <summary>
/// Experimental "Switch 2 style pages": Captures, Multimedia and Stores laid out like the Switch 2's System Settings,
/// as the Switch 2 style Settings and Library are. The pieces they share: the two panes (sections on the left, the
/// page on the right, a thin line between), the section buttons, the plain rows, and the grid tile with the rimmed
/// highlight. Colors come from the page (Switch2Settings.ApplyColors), so they follow the UI style.
/// </summary>
public static class Switch2Pages
{
    public static bool On => Labs.On("s2pages");

    /// <summary>Experimental "Switch 2 style Recomp Zone, Retro Lounge, Explorer and Task Manager".</summary>
    public static bool ToolsOn => Labs.On("s2tools");

    /// <summary>Experimental "Switch 2 style News and Friends".</summary>
    public static bool SocialOn => Labs.On("s2social");

    /// <summary>Experimental "Switch 2 style menus, Search, Browser, Notifications and game pages".</summary>
    public static bool SystemOn => Labs.On("s2system");

    /// <summary>Experimental "Switch 2 style PC tools and info pages".</summary>
    public static bool PcOn => Labs.On("s2pctools");

    /// <summary>The PC tools and info pages drawn the Switch 2 way (most are lists: ListScreen redraws them).</summary>
    public static bool PcPage(Screen screen) => PcOn && screen is PcSettingsScreen or BatteryScreen or DeviceInfoScreen
        or WifiScreen or BluetoothScreen or SpeedTestScreen or NetworkToolsScreen or DiskCleanupScreen or StorageSpeedScreen
        or DriveSpeedScreen or StorageScreen or DriverCheckScreen or StorageAdvisorScreen or CleanupScreen or AdrenalineHookScreen
        or TerminalScreen or HomeAppScreen or WhatsNewScreen or ChangelogScreen or CreditsScreen or MoveGameScreen or UpdateScreen
        or AllyControlScreen or DeviceHealthScreen or BatteryInsightScreen or BatteryHealthScreen or VisualModesScreen or CpuCoresScreen
        or CustomFanScreen or ControllerTesterScreen or ControllerTestScreen or LedColorScreen;

    /// <summary>List pages drawn the Switch 2 way by ListScreen: the PC tools and info pages, and a game's profile (with the game pages).</summary>
    public static bool ListPage(Screen screen) => PcPage(screen) || (Labs.On("s2details") && screen is GameProfileScreen or FixGameScreen)
        || (On && screen is AddStoresScreen) // from Stores, with Captures, Multimedia and Stores
        || screen is StyleScheduleScreen     // Settings > Themes > Style schedule
        || screen is CompanionScreen         // the companion's character, color, name, outfit and reactions
        || screen is SessionSummaryScreen    // one session, from its summary
        || screen is PlaytimeScreen          // Your play time: the week, the charts and the games, on Switch 2 cards
        || screen is AllyButtonsScreen       // ROG Ally buttons: remapping and the button test
        || screen is SoundsScreen            // Interface sounds: the sound set, navigation sound and loudness (8.5.81)
        || screen is EqScreen or EqPresetScreen // SquareDeck EQ (8.5.81)
        || screen is StreamFilterScreen or CloudFilterScreen // Streaming service filters (8.5.89), cloud gaming filters (10.6.3)
        || screen is StoreAccountScreen      // Epic Games account and Xbox account (9.0.11)
        || screen is UnlockablesScreen       // Unlockables: the outfits and highlight colors (9.0.17)
        || (ThemePages && screen is ThemeScreen or WallpaperEngineScreen); // with the Switch style: My themes, looks and wallpaper

    /// <summary>
    /// The Switch style is in use: its theme pages (My themes, Wallpaper, Color theme, Moving background, Wallpaper Engine)
    /// take the Switch 2 look.
    /// </summary>
    public static bool ThemePages => UiStyles.Current.Id == "switch";

    /// <summary>The icon beside a PC tool or info page's name in its title.</summary>
    public static string PcGlyph(Screen screen) => screen switch
    {
        PcSettingsScreen => "\uE7F5",
        BatteryScreen => "\uE945",
        DeviceInfoScreen or CreditsScreen => "\uE946",
        WifiScreen => "\uE701",
        AllyButtonsScreen => "\uE7FC",
        SoundsScreen => "\uE767",
        EqScreen or EqPresetScreen => "\uE9E9",
        StreamFilterScreen or CloudFilterScreen => "\uE7F4",
        BluetoothScreen => "\uE702",
        SpeedTestScreen or StorageSpeedScreen or DriveSpeedScreen => "\uEC4A",
        NetworkToolsScreen => "\uE968",
        DiskCleanupScreen or CleanupScreen => "\uE74D",
        StorageScreen => "\uE88E",
        MoveGameScreen => "\uE8DE",
        GameProfileScreen => "\uE7FC",
        FixGameScreen => "\uE90F",
        AddStoresScreen => "\uE710",
        StyleScheduleScreen => "\uE823",
        CompanionScreen => "\uE899",
        SessionSummaryScreen => "\uE823",
        ThemeScreen => "\uE771",
        PlaytimeScreen => "\uE823",
        WallpaperEngineScreen => "\uE714",
        AllyControlScreen => Ui.HandheldGlyph,
        DeviceHealthScreen => "\uE95E",
        BatteryInsightScreen or BatteryHealthScreen => "\uE945",
        VisualModesScreen or LedColorScreen => "\uE790",
        CpuCoresScreen => "\uE950",
        CustomFanScreen => "\uE9CA",
        ControllerTesterScreen or ControllerTestScreen => "\uE7FC",
        DriverCheckScreen => "\uE964",
        StorageAdvisorScreen => "\uEDA2",
        AdrenalineHookScreen => "\uE768",
        StoreAccountScreen => "\uE77B",
        UnlockablesScreen => "\uE734",
        TerminalScreen => "\uE756",
        HomeAppScreen => "\uE7FC",
        WhatsNewScreen => "\uE734",
        UpdateScreen => "\uE896",
        ChangelogScreen => "\uE81C",
        _ => "\uE713",
    };

    /// <summary>Pages drawn this way, whose pop-ups take the Switch 2 look too.</summary>
    public static bool Applies(Screen screen) =>
        screen is Switch2LibraryScreen || (Switch2Settings.On && screen is SettingsScreen)
        || (On && screen is CapturesScreen or MediaScreen or StoresScreen or ReleaseCalendarScreen or AddStoresScreen)
        || (ToolsOn && screen is RecompZoneScreen or RetroLoungeScreen or ExplorerScreen or TaskManagerScreen)
        || (SocialOn && screen is GameNewsScreen or FriendsScreen or ProfileScreen)
        || (SystemOn && screen is SearchScreen or DetailsScreen)
        || screen is S2PlayScreen
        || (Labs.On("s2apps") && screen is InstalledAppsScreen or AppOptionsScreen)
        || (Labs.On("s2device") && screen is MyDeviceScreen)
        || (Labs.On("s2details") && screen is DetailsScreen or GameNotesScreen or ArtPickerScreen or CoverPickerScreen or GameProfileScreen or FixGameScreen)
        || (Labs.On("s2genie") && screen is GameGenieScreen)
        || (Labs.On("s2setup") && screen is OnboardingScreen)
        || screen is StyleScheduleScreen or CompanionScreen or PlaytimeScreen or AllyButtonsScreen or SoundsScreen or EqScreen or EqPresetScreen or StreamFilterScreen
        || (ThemePages && screen is ThemeScreen or WallpaperScreen or ColorThemeScreen or DynamicBackgroundScreen or WallpaperEngineScreen)
        || PcPage(screen);

    /// <summary>
    /// The two panes: the sections (and anything under them) on the left, the page on the right, a thin line between.
    /// </summary>
    /// <param name="drawer">False for pages that go without the fold-away sections pane in Cinema (9.2.5: a game's details
    /// and its options). With <paramref name="keepNav"/> the sections stay as an ordinary pane that's always open (the
    /// options pop-up, whose groups are how you get around it); without it the page has the whole width.</param>
    public static Grid Shell(UIElement nav, UIElement page, UIElement? underNav = null, double navWidth = 272, bool drawer = true, bool keepNav = false)
    {
        // 9.1.3: the UI layout decides where the sections go (left, right, tabs on top, a dock at the bottom, or a drawer).
        string place = PageDesigns.IsClassic ? "left" : PageDesigns.Current.Shell;
        if (place == "drawer" && !drawer)
        {
            if (!keepNav)
            {
                var whole = new Grid();
                whole.Children.Add(page);
                return whole;
            }
            place = "left";
        }
        bool across = place is "top" or "bottom";
        if (across && nav is StackPanel row)
        {
            row.Orientation = Orientation.Horizontal;
            row.VerticalAlignment = VerticalAlignment.Center;
            foreach (var line in row.Children.OfType<Rectangle>()) line.Visibility = Visibility.Collapsed; // the lines between groups
            foreach (var item in row.Children.OfType<Button>()) item.Margin = new Thickness(0, 0, 4, 0);
        }
        else across = across && nav is StackPanel; // anything else stays a list down the side

        var left = new Grid { Tag = ShellTag, Uid = across ? place : place == "right" ? "right" : place == "drawer" ? "drawer" : "left" };
        if (!across) left.Width = UiLayoutPages.NavWidth(navWidth); // 9.0.31: Experimental > UI layout
        if (across)
        {
            left.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            left.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            left.Margin = place == "top" ? new Thickness(20, 0, 20, 8) : new Thickness(20, 8, 20, 4);
            left.Children.Add(nav is ScrollViewer ? nav : new ScrollViewer
            {
                VerticalScrollBarVisibility = ScrollBarVisibility.Disabled, HorizontalScrollBarVisibility = ScrollBarVisibility.Hidden,
                PanningMode = PanningMode.HorizontalOnly, Focusable = false, Content = nav
            });
            if (underNav != null)
            {
                Grid.SetColumn(underNav, 1);
                if (underNav is FrameworkElement fe) { fe.VerticalAlignment = VerticalAlignment.Center; fe.Margin = new Thickness(18, 0, 0, 0); }
                left.Children.Add(underNav);
            }
        }
        else
        {
            left.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            left.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            left.Children.Add(nav is ScrollViewer ? nav : new ScrollViewer
            {
                VerticalScrollBarVisibility = ScrollBarVisibility.Hidden, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
                PanningMode = PanningMode.VerticalOnly, Focusable = false, Content = nav
            });
            if (underNav != null)
            {
                Grid.SetRow(underNav, 1);
                left.Children.Add(underNav);
            }
        }
        var divider = new Rectangle { Width = 1, Margin = new Thickness(8, 18, 18, 18) };
        divider.SetResourceReference(Shape.FillProperty, "S2Line");

        var grid = new Grid { Margin = new Thickness(0, 4, 0, 0) };
        ShellPages.AddOrUpdate(left, page);
        MakeRoomForHighlight(page);
        switch (place)
        {
            case "top" or "bottom" when across:
            {
                bool top = place == "top";
                grid.RowDefinitions.Add(new RowDefinition { Height = top ? GridLength.Auto : new GridLength(1, GridUnitType.Star) });
                grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
                grid.RowDefinitions.Add(new RowDefinition { Height = top ? new GridLength(1, GridUnitType.Star) : GridLength.Auto });
                divider.Width = double.NaN;
                divider.Height = 1;
                divider.Margin = new Thickness(30, 0, 30, 0);
                Grid.SetRow(left, top ? 0 : 2);
                Grid.SetRow(divider, 1);
                Grid.SetRow((UIElement)page, top ? 2 : 0);
                grid.Children.Add(left);
                grid.Children.Add(divider);
                grid.Children.Add(page);
                break;
            }
            case "right":
                grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                divider.Margin = new Thickness(18, 18, 8, 18);
                Grid.SetColumn(page, 0);
                Grid.SetColumn(divider, 1);
                Grid.SetColumn(left, 2);
                grid.Children.Add(page);
                grid.Children.Add(divider);
                grid.Children.Add(left);
                break;
            default: // left, drawer
                grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                grid.Children.Add(left);
                Grid.SetColumn(divider, 1);
                grid.Children.Add(divider);
                Grid.SetColumn(page, 2);
                grid.Children.Add(page);
                if (place == "drawer") MakeDrawer(left, divider);
                break;
        }
        UiLayoutPages.Dress(grid, left, divider, page);
        return grid;
    }

    /// <summary>
    /// A scrolling page cuts off what reaches past its edge, and a highlighted row's rim and glow reach past the row's
    /// left end. The scrolling area starts a little further left and what's in it moves right by as much, so everything
    /// stays where it was with room for the highlight.
    /// </summary>
    private static void MakeRoomForHighlight(UIElement page)
    {
        const double room = 16; // the divider beside the page leaves 18
        if (page is not ScrollViewer { Content: FrameworkElement inside } scroll) return;
        double more = room - inside.Margin.Left;
        if (more <= 0) return;
        var m = inside.Margin;
        inside.Margin = new Thickness(m.Left + more, m.Top, m.Right, m.Bottom);
        var s = scroll.Margin;
        scroll.Margin = new Thickness(s.Left - more, s.Top, s.Right, s.Bottom);
    }

    /// <summary>Marks a page's sections (Shell) for the controller handling in MainWindow (9.1.3).</summary>
    public const string ShellTag = "s2-shell-nav";

    /// <summary>The page beside each list of sections, to move the highlight into.</summary>
    internal static readonly System.Runtime.CompilerServices.ConditionalWeakTable<FrameworkElement, UIElement> ShellPages = new();

    /// <summary>
    /// The drawer (Cinema): the sections fold away to a slim handle with ☰, and slide open while they have
    /// the highlight (Left from the page, or the mouse over them), folding back when the highlight leaves.
    /// </summary>
    private static void MakeDrawer(Grid holder, Rectangle divider)
    {
        double open = holder.Width;
        const double shut = 46;
        var handle = new TextBlock { Text = "\uE700", FontFamily = Ui.IconFont, FontSize = 20, HorizontalAlignment = HorizontalAlignment.Left,
                                     VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(4, 18, 0, 0), IsHitTestVisible = false };
        // 9.2.0: in the middle of the folded pane's glass panel (which reaches 10 to the left of the pane and stops 8 short of
        // its right edge, so its middle is at 14). It sat at 14 to 34, hard against the panel's right edge and its rounded corner.
        handle.SetResourceReference(TextBlock.ForegroundProperty, "SubtleBrush");
        Grid.SetRowSpan(handle, 2);
        holder.Children.Add(handle);
        var list = holder.Children.OfType<ScrollViewer>().FirstOrDefault();
        holder.Background = Brushes.Transparent; // the mouse can open it
        holder.ClipToBounds = true;
        void Set(bool wide)
        {
            double to = wide ? open : shut;
            if (list != null) list.Opacity = wide ? 1 : 0.0;
            handle.Visibility = wide ? Visibility.Collapsed : Visibility.Visible;
            divider.Opacity = wide ? 1 : 0.35;
            if (Theme.ReduceMotion || double.IsNaN(holder.ActualWidth) || holder.ActualWidth <= 0) { holder.BeginAnimation(FrameworkElement.WidthProperty, null); holder.Width = to; return; }
            holder.BeginAnimation(FrameworkElement.WidthProperty, new System.Windows.Media.Animation.DoubleAnimation(holder.ActualWidth, to, TimeSpan.FromMilliseconds(200))
            { EasingFunction = new System.Windows.Media.Animation.CubicEase { EasingMode = System.Windows.Media.Animation.EasingMode.EaseOut } });
        }
        Set(false);
        holder.IsKeyboardFocusWithinChanged += (_, e) => Set((bool)e.NewValue || holder.IsMouseOver);
        holder.MouseEnter += (_, _) => Set(true);
        holder.MouseLeave += (_, _) => { if (!holder.IsKeyboardFocusWithin) Set(false); };
    }

    /// <summary>The list of sections (Shell) on a page, if it has one (for the controller handling).</summary>
    public static FrameworkElement? ShellNavOf(DependencyObject root)
    {
        if (root is FrameworkElement { Tag: ShellTag } found) return found;
        int n = VisualTreeHelper.GetChildrenCount(root);
        for (int i = 0; i < n; i++)
            if (ShellNavOf(VisualTreeHelper.GetChild(root, i)) is { } deeper) return deeper;
        return null;
    }

    /// <summary>A section on the left: its name, and a count in gray; blue with a bar beside it when it's the one shown.</summary>
    public static Button NavItem(string name, string? count, bool selected, Action click, bool focusable = true)
    {
        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.Children.Add(new TextBlock { Text = name, TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center });
        if (!string.IsNullOrEmpty(count))
        {
            var n = Ui.Text(count, 16, "SubtleBrush");
            n.VerticalAlignment = VerticalAlignment.Center;
            n.Margin = new Thickness(12, 0, 0, 0);
            Grid.SetColumn(n, 1);
            grid.Children.Add(n);
        }
        var button = new Button { Style = Switch2Settings.NavStyle, Content = grid, Tag = selected ? "selected" : null, Focusable = focusable };
        button.Click += (_, _) => click();
        return button;
    }

    /// <summary>The thin line between groups of sections.</summary>
    public static Rectangle NavLine()
    {
        var line = new Rectangle { Height = 1, Margin = new Thickness(40, 8, 18, 8) };
        line.SetResourceReference(Shape.FillProperty, "S2Line");
        return line;
    }

    /// <summary>A plain settings row: the name on the left, its value in blue on the right.</summary>
    public static Button SettingRow(string name, string? value, Action click)
    {
        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.Children.Add(new TextBlock { Text = name, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis });
        if (!string.IsNullOrEmpty(value))
        {
            var v = Ui.Text(value, 19, "AccentBrush");
            v.VerticalAlignment = VerticalAlignment.Center;
            v.Margin = new Thickness(12, 0, 0, 0);
            Grid.SetColumn(v, 1);
            grid.Children.Add(v);
        }
        var button = new Button { Style = Switch2Settings.RowStyle, Content = grid, DataContext = "setting:" + name };
        button.Click += (_, _) => click();
        return button;
    }

    /// <summary>Two settings side by side on one line (the second from the middle), as the Library's Show as and Sort by.</summary>
    public static UniformGrid OptionLine(params Button[] rows)
    {
        var line = new UniformGrid { Rows = 1, Columns = 2 };
        foreach (var r in rows) line.Children.Add(r);
        return line;
    }

    /// <summary>The page's own title over the right pane, with a count on the right in gray.</summary>
    public static Grid PageTitle(string name, string? count)
    {
        var title = new Grid { Margin = new Thickness(14, 22, 14, 4) };
        title.Children.Add(Ui.Text(name, 28, "FgBrush"));
        if (!string.IsNullOrEmpty(count))
        {
            var c = Ui.Text(count, 18, "SubtleBrush");
            c.HorizontalAlignment = HorizontalAlignment.Right;
            c.VerticalAlignment = VerticalAlignment.Bottom;
            title.Children.Add(c);
        }
        return title;
    }

    /// <summary>
    /// A grid tile SquareDeck already built (a picture with its caption under it) redrawn the Switch 2 way: the rimmed
    /// highlight card round it, the caption in regular type.
    /// </summary>
    public static void RestyleTile(Button tile)
    {
        tile.Style = TileStyle;
        tile.Margin = new Thickness(0, 0, 8, 10);
        if (tile.Content is StackPanel stack)
            foreach (var caption in stack.Children.OfType<TextBlock>())
            {
                caption.FontWeight = FontWeights.Normal;
                caption.SetResourceReference(TextBlock.ForegroundProperty, "FgBrush");
            }
    }

    /// <summary>
    /// Redraws what SquareDeck built under <paramref name="root"/> the Switch 2 way: tiles get the rimmed highlight card,
    /// rows become flat rows on thin lines. Anything already redrawn is left alone, so it can be run again as a page
    /// fills in.
    /// </summary>
    public static void RestyleTree(DependencyObject root, double rowHeight = 64)
    {
        var tile = Ui.StyleOf("TileButton");
        var row = Ui.StyleOf("RowButton");
        // Section titles marked for it become the bar-and-name kind.
        foreach (var title in Descendants<TextBlock>(root).Where(t => t.Tag as string == "s2title").ToList())
            if (title.Parent is Panel panel)
            {
                int at = panel.Children.IndexOf(title);
                panel.Children.RemoveAt(at);
                var header = Switch2Settings.Header(title.Text);
                header.Margin = new Thickness(4, title.Margin.Top, 0, title.Margin.Bottom);
                panel.Children.Insert(at, header);
            }
        foreach (var button in Descendants<Button>(root).ToList())
        {
            if (button.Style == tile) RestyleTile(button);
            else if (button.Style == row)
            {
                button.Style = Switch2Settings.RowStyle;
                button.MinHeight = rowHeight;
                button.Margin = new Thickness(0);
                button.Resources.Remove("RowCorner");
            }
        }
    }

    /// <summary>Keeps redrawing a part of a page the Switch 2 way as it's built and rebuilt (a moment after it changes).</summary>
    public static void AutoRestyle(FrameworkElement root, double rowHeight = 64)
    {
        var soon = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(90) };
        soon.Tick += (_, _) => { soon.Stop(); RestyleTree(root, rowHeight); };
        root.LayoutUpdated += (_, _) => { if (!soon.IsEnabled) soon.Start(); };
        root.Unloaded += (_, _) => soon.Stop();
    }

    private static IEnumerable<T> Descendants<T>(DependencyObject root) where T : DependencyObject
    {
        foreach (var child in LogicalTreeHelper.GetChildren(root).OfType<DependencyObject>())
        {
            if (child is T found) yield return found;
            foreach (var deeper in Descendants<T>(child)) yield return deeper;
        }
    }

    /// <summary>
    /// A page's own sidebar (Recomp Zone, Retro Lounge) as the Switch 2's list of sections: no card behind it, a thin
    /// line down its right side.
    /// </summary>
    public static Grid SidebarHolder(UIElement nav, double width = 272)
    {
        var holder = new Grid { Width = width, Margin = new Thickness(0, 0, 18, 12) };
        holder.Children.Add(new ScrollViewer
        {
            VerticalScrollBarVisibility = ScrollBarVisibility.Hidden, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
            PanningMode = PanningMode.VerticalOnly, Focusable = false, Content = nav, Margin = new Thickness(0, 6, 9, 0)
        });
        var line = new Rectangle { Width = 1, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 18, 0, 18) };
        line.SetResourceReference(Shape.FillProperty, "S2Line");
        holder.Children.Add(line);
        return holder;
    }

    private static Style? _tile;

    /// <summary>A grid tile: a little padding round the picture, and the rimmed card behind it when highlighted.</summary>
    public static Style TileStyle => PageDesigns.StyleFor("tile") ?? (_tile ??= (Style)System.Windows.Markup.XamlReader.Parse(
        """
        <Style xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation" xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml" xmlns:sd="clr-namespace:SquareDeck;assembly=SquareDeck" TargetType="Button">
          <Setter Property="Foreground" Value="{DynamicResource FgBrush}"/>
          <Setter Property="Margin" Value="0,0,8,10"/>
          <Setter Property="FocusVisualStyle" Value="{x:Null}"/>
          <Setter Property="Cursor" Value="Hand"/>
          <Setter Property="Template">
            <Setter.Value>
              <ControlTemplate TargetType="Button">
                <Grid>
                  <Border x:Name="Card" CornerRadius="14" BorderThickness="3" BorderBrush="Transparent" Background="Transparent"/>
                  <Border Padding="8,8,8,10">
                    <ContentPresenter/>
                  </Border>
                </Grid>
                <ControlTemplate.Triggers>
                  <Trigger Property="IsKeyboardFocused" Value="True">
                    <Setter TargetName="Card" Property="Background" Value="{DynamicResource S2Card}"/>
                    <Setter TargetName="Card" Property="BorderBrush" Value="{DynamicResource S2Rim}"/>
                    <Setter TargetName="Card" Property="Effect" Value="{DynamicResource S2Glow}"/>
                  </Trigger>
                  <MultiTrigger>
                    <MultiTrigger.Conditions>
                      <Condition Property="IsMouseOver" Value="True"/>
                      <Condition Property="sd:PointerMode.Active" Value="True"/>
                    </MultiTrigger.Conditions>
                    <Setter TargetName="Card" Property="Background" Value="{DynamicResource S2Card}"/>
                  </MultiTrigger>
                </ControlTemplate.Triggers>
              </ControlTemplate>
            </Setter.Value>
          </Setter>
        </Style>
        """));
}
