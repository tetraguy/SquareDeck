using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Shapes;
using SquareDeck.Services;

namespace SquareDeck;

/// <summary>
/// Experimental "UI layout" (9.0.30) on the home screen. The same pieces as Classic, put somewhere else: your profile
/// and the status icons, the games, the highlighted game's details, the round buttons and the footer. Each layout
/// (Cinema) moves and resizes the games row itself, so everything that follows the
/// selection (artwork, music, the companion, A / X / Y) works the same.
/// Classic leaves everything to <see cref="ApplyLayout"/> as it always was.
/// </summary>
public partial class MainWindow
{
    private Image? _uiArt;
    private Border? _uiPanel;
    private Grid? _uiDecor;
    private bool _uiParts;
    private string _uiApplied = "classic";
    private double _uiNavScale = 1;

    private string UiId => UiLayouts.Current;
    /// <summary>A slim rail of round buttons down the left (Side Rail did; removed in 9.2.5).</summary>
    private bool UiRail => false;

    /// <summary>How the round buttons are reached in this UI layout: "side" (a column), "tabs" (in the top bar) or "round".</summary>
    private string UiNav => UiId == "desktop" ? "side" : "round"; // 10.5.0: Desktop's sidebar

    /// <summary>Play, More and favorite under the game's details (Console Home did; removed in 9.2.5).</summary>
    private bool UiActions => false;

    /// <summary>10.5.0: the Play / favorite / More buttons this layout shows under the game: "words" (Spotlight), "icons" or none.</summary>
    private string UiActionsKind => _uiApplied == "spotlight" ? "words" : _uiApplied is "deckstation" or "desktop" || (IsStageLayout(_uiApplied) && _uiApplied != "blades") || UiActions ? "icons" : "";

    /// <summary>10.5.0, Desktop and Magazine: the game's description and genres from its store page, under its details.</summary>
    private bool UiStoreWords => _uiApplied is "desktop" or "magazine" or "marquee" or "blades";

    /// <summary>10.5.0, Desktop: Play, More and favorite sit above the covers (Up from the covers reaches them).</summary>
    private bool UiActionsAbove => _uiApplied is "desktop" or "magazine" or "cartridge";

    /// <summary>10.5.0, Spotlight: the round buttons sit in the top bar, after your picture (Up from the games reaches them).</summary>
    private bool UiButtonsOnTop => _uiApplied is "spotlight" or "deckstation" or "katana" or "dashboard2" || IsStageLayout(_uiApplied);

    /// <summary>10.5.0, DeckStation: the highlighted game is always the first one on screen; the row slides under it.</summary>
    private bool UiLeadRow => _uiApplied == "deckstation";

    private const double DeckGrow = 1.55;
    private bool _spreadHooked, _spread;

    /// <summary>
    /// DeckStation: the highlighted cover is half as big again as the others and grows from its top left corner, so
    /// the covers after it make room (they'd be under it otherwise). Any other layout: every cover back in its place.
    /// </summary>
    private void SpreadSelectedTile()
    {
        bool on = _uiApplied == "deckstation";
        if (on && !_spreadHooked)
        {
            _spreadHooked = true;
            GameList.ItemContainerGenerator.StatusChanged += (_, _) =>
            {
                if (_uiApplied == "deckstation" && GameList.ItemContainerGenerator.Status == System.Windows.Controls.Primitives.GeneratorStatus.ContainersGenerated)
                    Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Loaded, new Action(SpreadSelectedTile));
            };
        }
        if (!on && !_spread) return;
        _spread = on;
        int selected = GameList.SelectedIndex;
        for (int i = 0; i < GameList.Items.Count; i++)
        {
            if (GameList.ItemContainerGenerator.ContainerFromIndex(i) is not ListBoxItem container) continue;
            if (on && i == selected && i < _view.Count) container.Margin = new Thickness(0, 0, _view[i].TileWidth * (DeckGrow - 1), 0);
            else container.ClearValue(MarginProperty);
        }
    }

    /// <summary>
    /// The arrangement with one game in the middle and its name, buttons, page dots and details centered under it:
    /// the Spotlight layout, or a UI style laid out as "stage" while no UI layout is in use.
    /// </summary>
    private bool StageNow => UiLayouts.Active ? _uiApplied == "spotlight" : UiStyles.Current.Layout == "stage";

    /// <summary>Layouts that show the game's artwork sharp, in <see cref="_uiArt"/>.</summary>
    private bool UiArtLayout => UiArtKind && UiArtOn;

    /// <summary>The layouts that put the highlighted game's artwork behind everything (10.7.0: Spotlight too).</summary>
    private bool UiArtKind => _uiApplied is "cinema" or "bigpicture" or "deckstation" or "desktop" or "spotlight";

    /// <summary>
    /// 10.8.1: that artwork follows "Hero background behind the home row" (Settings > Look and feel > Artwork), as the
    /// Classic layout's does: off there, these layouts show your wallpaper instead. A live wallpaper also takes its place.
    /// </summary>
    private bool UiArtOn => !UiLiveWallpaper && Settings.HeroBackgrounds;

    /// <summary>The setting changed: the artwork comes or goes at once.</summary>
    private void RefreshUiArt()
    {
        if (_uiArt == null || !UiLayouts.Active || !UiArtKind) return;
        _uiArt.Visibility = UiArtOn ? Visibility.Visible : Visibility.Collapsed;
        if (UiArtOn) _ = ShowUiArtAsync();
        else { _uiArt.Source = null; _uiArtKey = null; }
    }

    /// <summary>9.1.21: a live wallpaper is playing, so the layouts leave the game's artwork out and let it show.</summary>
    private bool UiLiveWallpaper => Settings.DynamicBackground.Length > 0;

    /// <summary>The Play button's own fill in this layout (DeckStation: a dark pill), or null for the highlight color.</summary>
    private (Brush, Color)? UiPlayFill()
    {
        if (_uiApplied != "deckstation") return null;
        var dark = Color.FromArgb(0xEC, 0x1B, 0x1B, 0x21);
        return (new SolidColorBrush(dark), dark);
    }

    /// <summary>The selected game sits in the middle of the row. None of the remaining layouts do (Coverflow and Arc Dock did).</summary>
    private bool UiCenterRow => _uiApplied == "spotlight";

    /// <summary>"Continue where you left off" over the most recently played game.</summary>
    private bool UiKicker => false; // 9.2.6: the Continue tile on the row already says it (it showed twice in Cinema)

    private void EnsureUiParts()
    {
        if (_uiParts) return;
        _uiParts = true;
        int behind = RootGrid.Children.IndexOf(HeroScrim) + 1;
        _uiArt = new Image { Stretch = Stretch.UniformToFill, IsHitTestVisible = false, Visibility = Visibility.Collapsed };
        _uiPanel = new Border { IsHitTestVisible = false, Visibility = Visibility.Collapsed };
        _uiDecor = new Grid { IsHitTestVisible = false, Visibility = Visibility.Collapsed };
        foreach (var e in new FrameworkElement[] { _uiArt, _uiPanel, _uiDecor }) { Place(e, 0, 7); RootGrid.Children.Insert(behind++, e); }
        _uiArtHolder = HoldArt(_uiArt); // shaped and faded by "Customize the hero artwork"
    }

    // ---------------------------------------------------------------- resources the layout changes, and gives back

    private readonly Dictionary<string, (object? Before, object Mine)> _uiRes = new();

    private void UiRes(string key, object value)
    {
        var res = Application.Current.Resources;
        if (!_uiRes.ContainsKey(key)) _uiRes[key] = (res.Contains(key) ? res[key] : null, value);
        else _uiRes[key] = (_uiRes[key].Before, value);
        res[key] = value;
    }

    /// <summary>Puts back what the layout changed, unless the style has set something new since (then that stays).</summary>
    private void RestoreUiRes()
    {
        var res = Application.Current.Resources;
        foreach (var (key, (before, mine)) in _uiRes)
        {
            if (!Equals(res[key], mine)) continue;
            if (before == null) res.Remove(key); else res[key] = before;
        }
        _uiRes.Clear();
    }

    /// <summary>Anywhere above the footer: rows 0 to 5, lined up by its alignment and margin.</summary>
    private static void Pin(FrameworkElement e, double left, double top, HorizontalAlignment h = HorizontalAlignment.Left,
                            VerticalAlignment v = VerticalAlignment.Top, double right = 0, double bottom = 0)
    {
        Place(e, 0, 6);
        e.HorizontalAlignment = h;
        e.VerticalAlignment = v;
        e.Margin = new Thickness(left, top, right, bottom);
    }

    private double RowTop(int row)
    {
        double y = 0;
        for (int i = 0; i < row && i < RootGrid.RowDefinitions.Count; i++) y += RootGrid.RowDefinitions[i].Height.IsAbsolute ? RootGrid.RowDefinitions[i].Height.Value : 0;
        return y;
    }

    /// <summary>
    /// The games row at this layout's size, times Settings > Game art size (9.1.1: not held back by Classic's row height,
    /// so every size shows here). Returns the scale used; <see cref="_uiGrow"/> is how much taller than the standard size
    /// the row came out, for the things under it to move down by.
    /// </summary>
    private double ScaleRow(double factor)
    {
        double art = UiStyles.ArtScale <= 0 ? 1 : UiStyles.ArtScale;
        double full = UiStyles.Current.TileScale, standard = full / art;
        double k = Math.Clamp(full, 0.3, 2.0) * factor;
        GameList.LayoutTransform = new ScaleTransform(k, k);
        _uiGrow = (_rowPad.Top + 322 + _rowPad.Bottom) * factor * (full - standard);
        return k;
    }

    private double _uiGrow;


    // ---------------------------------------------------------------- arranging

    /// <summary>Called from ApplyLayout every time: undoes the last UI layout, then lays out the one chosen (if not Classic).</summary>
    private void ApplyUiLayout(UiStyle s)
    {
        EnsureUiParts();
        string id = UiId;

        // ---- Undo.
        _uiArt!.Visibility = _uiPanel!.Visibility = _uiDecor!.Visibility = Visibility.Collapsed;
        _uiDecor.Children.Clear();
        _uiArt.Margin = _uiDecor.Margin = new Thickness(0);
        HideDeskParts();
        TopBarOverButtons(id is "spotlight" or "deckstation" or "katana" or "dashboard2" || IsStageLayout(id));
        if (_scrollName != null) _scrollName.Visibility = Visibility.Collapsed;
        HideBigCaption();
        if (id != "katana") HideKatana();
        if (id != "dashboard2") HideDashboard();
        if (!IsStageLayout(id) || _stageFor != id) HideStage();
        GameList.Visibility = Visibility.Visible;
        GameList.HorizontalAlignment = HorizontalAlignment.Stretch;
        HeroImage.Visibility = Visibility.Visible;
        ButtonRow.Mode = "line";
        _uiGrow = 0;
        ButtonRow.Visibility = Visibility.Visible;
        ButtonLabel.VerticalAlignment = VerticalAlignment.Bottom;
        _uiNavScale = 1;
        StyleTitle.SetResourceReference(TextBlock.ForegroundProperty, "FgBrush");
        StyleInfo.MaxWidth = StyleTitle.MaxWidth = double.PositiveInfinity;
        StyleInfo.TextWrapping = TextWrapping.NoWrap;
        StyleTitle.TextWrapping = TextWrapping.NoWrap; // 9.4.2: Cinema can put a long name on two lines
        StyleTitle.MaxHeight = double.PositiveInfinity;
        _kicker!.HorizontalAlignment = HorizontalAlignment.Stretch;
        _kicker.FontSize = 24;
        _kicker.Margin = new Thickness(2, 10, 0, 0);
        _kicker.SetResourceReference(TextBlock.ForegroundProperty, "FgBrush");
        Place(_sidebar!, 0, 7);
        _sidebar!.CornerRadius = new CornerRadius(0);
        RestoreUiRes();
        if (_uiApplied == "bigpicture") // as they're written in the window
        {
            RowHeader.FontSize = 18;
            StyleInfo.Margin = new Thickness(2, 4, 0, 0);
        }
        ArrangeTopBar(id);
        // Spotlight has no "where you left off" banner: the row is made again when coming to it or leaving it.
        bool rowChanges = _mode == HomeView.Games && (((id == "spotlight") != (_uiApplied == "spotlight") && Settings.ContinueTile)
                                                      || (id is "shelf" or "blades") != (_uiApplied is "shelf" or "blades")); // 10.6.0: Shelf shows fifteen games (and Blades' list)
        _uiApplied = id;
        if (rowChanges) Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Loaded, new Action(ApplyView));
        SpreadSelectedTile(); // DeckStation's larger cover; undone for the others
        PlaceSearchBar(id); // 9.3.0
        if (id == "classic")
        {
            Application.Current.Resources["TileTitleOpacity"] = UiStyles.TitleOverTile(UiStyles.Current); // the names over the tiles are back
            return;
        }

        // ---- Shared by every other layout: the game's name in the details panel, not over the tile.
        UiRes("TileTitleOpacity", 0.0);
        ButtonDock.Visibility = Visibility.Collapsed;
        ButtonLabel.Visibility = Visibility.Collapsed;
        ModeText.Visibility = Visibility.Collapsed;
        StylePanel.Visibility = Visibility.Visible;
        InfoText.Visibility = Visibility.Hidden;
        PlayPill.Visibility = Visibility.Collapsed;
        StyleLogo.Visibility = Visibility.Collapsed;
        StyleTitle.Effect = new DropShadowEffect { BlurRadius = 14, ShadowDepth = 0, Opacity = 0.5 };
        StyleInfo.FontSize = 16;
        _kicker.FontSize = 14;
        _kicker.Margin = new Thickness(2, 4, 0, 6);
        _kicker.SetResourceReference(TextBlock.ForegroundProperty, "AccentOnDarkBrush");
        var res = Application.Current.Resources;
        var bg = (res["BgBrush"] as SolidColorBrush)?.Color ?? Colors.Black;
        double H = RootGrid.Height;

        switch (id)
        {
            case "cinema":
            {
                // The artwork fills the screen like a film poster; the name large at the left, the row of covers along the
                // bottom and the buttons just above it on the right. 9.2.5: the covers are the same ones, at the same size, as
                // in Classic (they were a smaller strip), so the two layouts read as one launcher.
                HeroImage.Visibility = Visibility.Hidden;
                HeroScrim.Visibility = Visibility.Collapsed;
                _uiArt!.Visibility = UiArtOn ? Visibility.Visible : Visibility.Collapsed;
                _uiArt.Opacity = 1;
                Place(_uiArt, 0, 7);
                _uiDecor!.Visibility = Visibility.Visible;
                Place(_uiDecor, 0, 7);
                _uiDecor.ClipToBounds = true;
                Color B(byte a) => Color.FromArgb(a, bg.R, bg.G, bg.B);
                _uiDecor.Children.Add(new Rectangle { Fill = new LinearGradientBrush(new GradientStopCollection { new(B(0xE8), 0), new(B(0x90), 0.38), new(B(0x00), 0.66) }, 0) });
                _uiDecor.Children.Add(new Rectangle { Fill = new LinearGradientBrush(new GradientStopCollection { new(B(0x00), 0.42), new(B(0xC0), 0.78), new(B(0xF4), 1) }, 90) });
                _uiDecor.Children.Add(new Rectangle { Fill = new LinearGradientBrush(new GradientStopCollection { new(B(0xA0), 0), new(B(0x00), 0.2) }, 90) });
                double rowH = (_rowPad.Top + 322 + _rowPad.Bottom) * ScaleRow(1.0);
                Pin(GameList, 0, 0, HorizontalAlignment.Stretch, VerticalAlignment.Bottom, 0, 4);
                Pin(StylePanel, 72, 0, HorizontalAlignment.Left, VerticalAlignment.Bottom, 0, rowH + 22);
                StyleTitle.FontSize = CinemaTitleSize;
                // Kept to the left of the buttons, which now sit beside the name instead of under it.
                StyleTitle.MaxWidth = 520;
                StyleLogo.MaxWidth = 460;
                StyleLogo.MaxHeight = 120;
                StyleInfo.MaxWidth = 520;
                StyleInfo.TextWrapping = TextWrapping.Wrap;
                Pin(ButtonRow, 0, 0, HorizontalAlignment.Right, VerticalAlignment.Bottom, 64, rowH + 4);
                // 9.4.2: "No favorites yet" and the like sit where the covers would be, under the buttons (it was in the
                // middle of the screen, over the buttons).
                Pin(EmptyText, 0, 0, HorizontalAlignment.Center, VerticalAlignment.Bottom, 0, Math.Max(4, 4 + rowH / 2 - 34));
                _uiNavScale = 0.7;
                KeepNameLeftOfButtons();
                _ = ShowUiArtAsync();
                break;
            }
            case "spotlight":
            {
                // 10.5.0: one game in the spotlight. The highlighted cover large in the middle of the row, the others
                // smaller either side; under it its name, where it's from, Play / favorite / More, the page dots and its
                // details. The round buttons sit in the top bar, small, after your picture; the status icons stay right.
                const double grow = 1.2;
                Motion.SelectGrow = grow;
                Motion.GrowOrigin = new Point(0.5, 0.5);
                // Room inside the row for the grown cover and its ring, above and below (the row clips at its edges).
                double spread = 270 * (grow - 1) / 2;
                _rowPad = new Thickness(0, Math.Max(_rowPad.Top, 8), 0, Math.Max(_rowPad.Bottom, spread + 26));
                // 10.7.0: the highlighted game's artwork behind everything (a live wallpaper shows instead when one is on),
                // under a wash of the background color so the covers, the name and the top bar still read.
                HeroImage.Visibility = Visibility.Hidden;
                HeroScrim.Visibility = Visibility.Collapsed;
                _uiArt!.Visibility = UiArtOn ? Visibility.Visible : Visibility.Collapsed;
                _uiArt.Opacity = 1;
                Place(_uiArt, 0, 7);
                _uiDecor!.Visibility = Visibility.Visible;
                Place(_uiDecor, 0, 7);
                _uiDecor.ClipToBounds = true;
                Color Wash(byte a) => Color.FromArgb(a, bg.R, bg.G, bg.B);
                _uiDecor.Children.Add(new Rectangle { Fill = new SolidColorBrush(Wash(0x9C)) });
                _uiDecor.Children.Add(new Rectangle { Fill = new LinearGradientBrush(new GradientStopCollection { new(Wash(0x90), 0), new(Wash(0x00), 0.24), new(Wash(0x00), 0.62), new(Wash(0xC8), 1) }, 90) });
                double k = ScaleRow(1.06);
                // Under the top bar, so the row never covers its buttons. 10.7.0: 44 lower (it was 74): the cover, the name
                // and Play sat high, with the empty space all under them.
                const double listTop = 118;
                Pin(GameList, 0, listTop, HorizontalAlignment.Stretch, VerticalAlignment.Top);
                _rowSide = Math.Max(RowSideMargin, RootGrid.Width / k / 2 - 90 - s.TileGap); // the first and last can reach the middle
                double coverTop = listTop + (2 + _rowPad.Top + 48) * k;
                double under = coverTop + (270 + spread) * k + 8;

                Pin(StylePanel, 0, under, HorizontalAlignment.Center, VerticalAlignment.Top);
                StyleTitle.FontSize = 32;
                StyleTitle.HorizontalAlignment = HorizontalAlignment.Center;
                StyleTitle.TextAlignment = TextAlignment.Center;
                StyleLogo.HorizontalAlignment = HorizontalAlignment.Center;
                StyleInfo.Visibility = Visibility.Collapsed; // the details are in the pill at the bottom
                _subtitle!.Visibility = Visibility.Visible;
                _actions!.Visibility = Visibility.Visible;
                _actions.HorizontalAlignment = HorizontalAlignment.Center;
                _dots!.Visibility = Visibility.Visible;
                _infoPill!.Visibility = Visibility.Collapsed; // 10.6.0: it repeated the line under the name
                Pin(EmptyText, 0, coverTop + 110 * k, HorizontalAlignment.Center, VerticalAlignment.Top);

                // The top bar: your picture, then the round buttons, small, all on one line with the status icons.
                TopBar.Margin = new Thickness(30, 24, 40, 0);
                TopBar.LayoutTransform = new ScaleTransform(0.82, 0.82);
                Pin(ButtonRow, 30 + 70 * 0.82 + 12, 19, HorizontalAlignment.Left, VerticalAlignment.Top);
                _uiNavScale = 0.6;
                QueueFitStylePanel();
                _ = ShowUiArtAsync();
                break;
            }
            case "wheel" or "magazine" or "timeline" or "marquee" or "shelf" or "cartridge" or "cascade" or "blades":
            {
                // 10.5.0: the layouts that draw the games themselves (MainWindow.Stage.cs). The games row is
                // hidden; the wallpaper stays behind, darkened so the words read. The top bar is Spotlight's.
                BuildStage(id);
                GameList.Visibility = Visibility.Hidden;
                RowHeader.Visibility = Visibility.Collapsed;
                _uiDecor!.Visibility = Visibility.Visible;
                Place(_uiDecor, 0, 7);
                _uiDecor.Children.Add(new Rectangle { Fill = new SolidColorBrush(Color.FromArgb(0xCC, bg.R, bg.G, bg.B)) });
                TopBar.Margin = new Thickness(30, 24, 40, 0);
                TopBar.LayoutTransform = new ScaleTransform(0.82, 0.82);
                Pin(ButtonRow, 30 + 70 * 0.82 + 12, 19, HorizontalAlignment.Left, VerticalAlignment.Top);
                _uiNavScale = 0.6;
                Pin(EmptyText, 0, 0, HorizontalAlignment.Center, VerticalAlignment.Center);
                _actions!.Visibility = Visibility.Visible;
                _actions.HorizontalAlignment = HorizontalAlignment.Left;
                StyleInfo.FontSize = 15;
                StyleLogo.MaxHeight = 90;
                StyleLogo.MaxWidth = 380;
                switch (id)
                {
                    case "blades": ArrangeBlades(); break;
                    case "wheel":
                        Pin(StylePanel, 502, 486, HorizontalAlignment.Left, VerticalAlignment.Top);
                        StyleTitle.FontSize = 30;
                        StyleTitle.MaxWidth = StyleInfo.MaxWidth = 720;
                        StyleLogo.MaxHeight = 64;
                        break;
                    case "magazine":
                        // The name very large, on two lines when it's long; under it its details, its description
                        // and genres from the store page, then Play and More.
                        EnsureDeskParts();
                        Pin(StylePanel, 64, 124, HorizontalAlignment.Left, VerticalAlignment.Top);
                        StyleTitle.FontSize = 68;
                        StyleTitle.MaxWidth = 760;
                        StyleTitle.TextWrapping = TextWrapping.Wrap;
                        StyleTitle.MaxHeight = 172;
                        StyleLogo.MaxHeight = 150;
                        StyleLogo.MaxWidth = 520;
                        StyleInfo.MaxWidth = 700;
                        _deskAbout!.MaxHeight = 21 * 4 + 2; // 10.6.0: four lines of the description
                        _deskAbout.MaxWidth = _deskTags!.MaxWidth = 640;
                        _ = ShowDeskDetailsAsync();
                        break;
                    case "marquee":
                        // Beside the banners: its name large, its details, its description and genres, then Play.
                        EnsureDeskParts();
                        Pin(StylePanel, 560, 150, HorizontalAlignment.Left, VerticalAlignment.Top);
                        StyleTitle.FontSize = 54;
                        StyleTitle.MaxWidth = StyleInfo.MaxWidth = 660;
                        StyleTitle.TextWrapping = TextWrapping.Wrap;
                        StyleTitle.MaxHeight = 140;
                        StyleLogo.MaxHeight = 130;
                        StyleLogo.MaxWidth = 480;
                        // 10.6.0: up to five lines of the description here (two cut it short).
                        _deskAbout!.MaxHeight = 21 * 5 + 2;
                        _deskAbout.MaxWidth = _deskTags!.MaxWidth = 640;
                        _ = ShowDeskDetailsAsync();
                        break;
                    case "shelf":
                        Pin(StylePanel, 72, 484, HorizontalAlignment.Left, VerticalAlignment.Top);
                        StyleTitle.FontSize = 30;
                        StyleTitle.MaxWidth = StyleInfo.MaxWidth = 900;
                        StyleLogo.MaxHeight = 52;
                        break;
                    case "cartridge":
                        // Beside the television.
                        Pin(StylePanel, 660, 104, HorizontalAlignment.Left, VerticalAlignment.Top);
                        StyleTitle.FontSize = 38;
                        StyleTitle.MaxWidth = StyleInfo.MaxWidth = 560;
                        StyleTitle.TextWrapping = TextWrapping.Wrap;
                        StyleTitle.MaxHeight = 104;
                        StyleLogo.MaxHeight = 110;
                        StyleLogo.MaxWidth = 420;
                        break;
                    case "cascade":
                        Pin(StylePanel, 152, 490, HorizontalAlignment.Left, VerticalAlignment.Top);
                        StyleTitle.FontSize = 30;
                        StyleTitle.MaxWidth = StyleInfo.MaxWidth = 900;
                        StyleLogo.MaxHeight = 52;
                        break;
                    default: // timeline
                        Pin(StylePanel, 58, 462, HorizontalAlignment.Left, VerticalAlignment.Top);
                        StyleTitle.FontSize = 32;
                        StyleTitle.MaxWidth = StyleInfo.MaxWidth = 900;
                        StyleLogo.MaxHeight = 60;
                        break;
                }
                StageSync(false);
                break;
            }
            case "dashboard2":
            {
                // 10.5.0: tall covers standing on a curved floor of dark glass (MainWindow.Dashboard.cs). The wallpaper stays
                // behind them. The games row is still there, hidden: the covers follow its highlight. The top bar is
                // Katana's: your picture, the round buttons small in the middle, the status icons.
                EnsureDashboard();
                GameList.Visibility = Visibility.Hidden;
                StylePanel.Visibility = Visibility.Collapsed;
                RowHeader.Visibility = Visibility.Collapsed;
                _dash!.Visibility = Visibility.Visible;
                TintDashFloor(bg);
                // A dark band behind the footer, the floor's own color there, so the floor carries on under it.
                _uiDecor!.Visibility = Visibility.Visible;
                Place(_uiDecor, 0, 7);
                _uiDecor.Children.Add(new Rectangle { Height = RootGrid.Height - RowTop(6), VerticalAlignment = VerticalAlignment.Bottom,
                                                      Fill = new SolidColorBrush(Color.FromArgb(0xF2, (byte)(bg.R * 0.5 + 8), (byte)(bg.G * 0.5 + 8), (byte)(bg.B * 0.5 + 10))) });
                TopBar.Margin = new Thickness(22, 17, 26, 0);
                TopBar.LayoutTransform = new ScaleTransform(0.74, 0.74);
                Pin(ButtonRow, 0, 14, HorizontalAlignment.Center, VerticalAlignment.Top);
                _uiNavScale = 0.5;
                Pin(EmptyText, 0, 0, HorizontalAlignment.Center, VerticalAlignment.Center);
                DashboardSync(false);
                break;
            }
            case "katana":
            {
                // 10.5.0: every game is a slanted blade (MainWindow.Katana.cs). The games row is still there, hidden:
                // the blades follow its highlight. Your picture top left, the round buttons small in the middle of the
                // top, the status icons top right. No details panel: the open blade has the game's logo on it.
                EnsureKatana();
                HeroImage.Visibility = Visibility.Hidden;
                HeroScrim.Visibility = Visibility.Collapsed;
                GameList.Visibility = Visibility.Hidden;
                StylePanel.Visibility = Visibility.Collapsed;
                RowHeader.Visibility = Visibility.Collapsed;
                _katana!.Visibility = Visibility.Visible;
                _katanaFrost!.Visibility = Visibility.Visible;
                _katanaFrostTint!.Fill = new SolidColorBrush(Color.FromArgb(0x8C, (byte)(bg.R * 0.3), (byte)(bg.G * 0.3), (byte)(bg.B * 0.3)));
                _katana.Background = new SolidColorBrush(Color.FromRgb((byte)(bg.R * 0.2), (byte)(bg.G * 0.2), (byte)(bg.B * 0.2)));
                // Your picture, search and the status icons on one line with the buttons; the buttons a little smaller
                // than Spotlight's, so the row in the middle stops short of the clock.
                TopBar.Margin = new Thickness(22, 17, 26, 0);
                TopBar.LayoutTransform = new ScaleTransform(0.74, 0.74);
                Pin(ButtonRow, 0, 14, HorizontalAlignment.Center, VerticalAlignment.Top);
                _uiNavScale = 0.5;
                TopBarOverButtons(true);
                Pin(EmptyText, 0, 0, HorizontalAlignment.Center, VerticalAlignment.Center);
                KatanaSync(false);
                break;
            }
            case "desktop":
            {
                // 10.5.0: like a launcher on a PC. A sidebar: SquareDeck's name, your picture, every button with its
                // name, and at the bottom the clock, battery, status icons and search. Beside it the game's artwork, sharp,
                // with its logo (its name until there is one), its details, description, genres, Play / More / favorite,
                // and the developer's screenshots down the right. Along the bottom, a labeled row of tall covers.
                const double side = 232, left = side + 44;
                EnsureDeskParts();
                _deskAbout!.MaxHeight = 44; // two lines: the covers are close under it here
                _deskAbout.MaxWidth = _deskTags!.MaxWidth = 560;
                _sidebar!.Visibility = Visibility.Visible;
                _sidebar.Background = new SolidColorBrush(Color.FromArgb(0xF4, (byte)(bg.R * 0.8 + 4), (byte)(bg.G * 0.8 + 4), (byte)(bg.B * 0.8 + 10)));
                _sidebar.BorderBrush = new SolidColorBrush(Color.FromArgb(0x26, 0xFF, 0xFF, 0xFF));
                _sidebar.BorderThickness = new Thickness(0, 0, 1, 0);
                _sidebar.Child = DeskBrand();
                Place(_sidebar, 0, 6); // it and its edge line stop at the footer's line (they ran through it)
                Pin(ButtonRow, 16, 132, HorizontalAlignment.Left, VerticalAlignment.Top);
                ButtonRow.Orientation = Orientation.Vertical;
                TopBar.Margin = new Thickness(0);
                TopBar.LayoutTransform = Transform.Identity;

                HeroImage.Visibility = Visibility.Hidden;
                HeroScrim.Visibility = Visibility.Collapsed;
                _uiArt!.Visibility = UiArtOn ? Visibility.Visible : Visibility.Collapsed;
                _uiArt.Opacity = 1;
                Place(_uiArt, 0, 7);
                _uiDecor!.Visibility = Visibility.Visible;
                Place(_uiDecor, 0, 7);
                _uiDecor.ClipToBounds = true;
                _uiArt.Margin = _uiDecor.Margin = new Thickness(side, 0, 0, 0);
                Color B(byte a) => Color.FromArgb(a, bg.R, bg.G, bg.B);
                // The artwork is the top half; it fades into the background where the covers are, and at the left for the words.
                _uiDecor.Children.Add(new Rectangle { Fill = new LinearGradientBrush(new GradientStopCollection { new(B(0xE0), 0), new(B(0x80), 0.3), new(B(0x00), 0.62) }, 0) });
                _uiDecor.Children.Add(new Rectangle { Fill = new LinearGradientBrush(new GradientStopCollection { new(B(0x00), 0.3), new(B(0xD8), 0.54), new(B(0xFF), 0.66) }, 90) });

                double k = ScaleRow(0.72);
                Pin(GameList, side, 0, HorizontalAlignment.Stretch, VerticalAlignment.Bottom, 0, 4);
                _rowSide = Math.Max(0, (left - side) / k - 8 - s.TileGap);
                double labelBottom = 4 + (270 + _rowPad.Bottom) * k + 12;
                RowHeader.Visibility = Visibility.Visible;
                RowHeader.Text = BigPictureHeader();
                RowHeader.FontSize = 20;
                RowHeader.FontWeight = FontWeights.SemiBold;
                Pin(RowHeader, left + 2, 0, HorizontalAlignment.Left, VerticalAlignment.Bottom, 0, labelBottom);
                _deskViewAll!.Visibility = Visibility.Visible;
                Pin(_deskViewAll, 0, 0, HorizontalAlignment.Right, VerticalAlignment.Bottom, 30, labelBottom);
                Pin(EmptyText, side, 0, HorizontalAlignment.Center, VerticalAlignment.Bottom, 0, 4 + 100 * k);

                Pin(StylePanel, left, 96, HorizontalAlignment.Left, VerticalAlignment.Top);
                StyleTitle.FontSize = 44;
                StyleTitle.MaxWidth = 640;
                StyleLogo.MaxWidth = 420;
                StyleLogo.MaxHeight = 96;
                StyleInfo.FontSize = 15;
                StyleInfo.MaxWidth = 640;
                _actions!.Visibility = Visibility.Visible;
                _actions.HorizontalAlignment = HorizontalAlignment.Left;
                _deskShots!.Visibility = Visibility.Visible;
                Pin(_deskShots, 0, 26, HorizontalAlignment.Right, VerticalAlignment.Top, 28);
                _ = ShowUiArtAsync();
                _ = ShowDeskDetailsAsync();
                break;
            }
            case "deckstation":
            {
                // 10.5.0: a row of small square covers under the top bar, the highlighted one larger and always first,
                // with its name beside it. The game's artwork fills the screen, sharp; at the bottom left its logo (its
                // name until there is one), its details, Play and More. The round buttons sit in the top bar.
                Motion.SelectGrow = DeckGrow;
                Motion.GrowOrigin = new Point(0, 0);
                _rowPad = new Thickness(0, Math.Max(_rowPad.Top, 8), 0, Math.Max(_rowPad.Bottom, 270 * (DeckGrow - 1) + 26));

                HeroImage.Visibility = Visibility.Hidden;
                HeroScrim.Visibility = Visibility.Collapsed;
                _uiArt!.Visibility = UiArtOn ? Visibility.Visible : Visibility.Collapsed;
                _uiArt.Opacity = 1;
                Place(_uiArt, 0, 7);
                _uiDecor!.Visibility = Visibility.Visible;
                Place(_uiDecor, 0, 7);
                _uiDecor.ClipToBounds = true;
                Color B(byte a) => Color.FromArgb(a, bg.R, bg.G, bg.B);
                // Darker at the left and the bottom, where the words are, and a little at the top behind the covers.
                _uiDecor.Children.Add(new Rectangle { Fill = new LinearGradientBrush(new GradientStopCollection { new(B(0xD0), 0), new(B(0x70), 0.3), new(B(0x00), 0.6) }, 0) });
                _uiDecor.Children.Add(new Rectangle { Fill = new LinearGradientBrush(new GradientStopCollection { new(B(0x00), 0.5), new(B(0xB0), 0.86), new(B(0xE8), 1) }, 90) });
                _uiDecor.Children.Add(new Rectangle { Fill = new LinearGradientBrush(new GradientStopCollection { new(B(0x90), 0), new(B(0x00), 0.3) }, 90) });

                double k = ScaleRow(0.34);
                const double listTop = 70, left = 92;
                Pin(GameList, 0, listTop, HorizontalAlignment.Stretch, VerticalAlignment.Top);
                _rowSide = Math.Max(0, left / k - 8 - s.TileGap);
                _rowSideRight = RootGrid.Width / k; // room after the last cover, so it too can be the first on screen
                double coverTop = listTop + (2 + _rowPad.Top + 48) * k, small = 270 * k;
                _rowTitle!.Visibility = Visibility.Visible; // the name, beside the large cover and under the small ones
                _deckLeft = left; _deckScale = k; _deckNameTop = coverTop + small + 12;
                PlaceDeckName();
                Pin(EmptyText, left, coverTop + 24, HorizontalAlignment.Left, VerticalAlignment.Top);

                Pin(StylePanel, left, 0, HorizontalAlignment.Left, VerticalAlignment.Bottom, 0, 14);
                StyleTitle.FontSize = 44;
                StyleTitle.MaxWidth = 620;
                StyleLogo.MaxWidth = 440;
                StyleLogo.MaxHeight = 120;
                StyleInfo.FontSize = 17;
                StyleInfo.MaxWidth = 620;
                _actions!.Visibility = Visibility.Visible;
                _actions.HorizontalAlignment = HorizontalAlignment.Left;

                // The top bar: your picture, then the round buttons, small, all on one line with the status icons.
                TopBar.Margin = new Thickness(30, 24, 40, 0);
                TopBar.LayoutTransform = new ScaleTransform(0.82, 0.82);
                Pin(ButtonRow, 30 + 70 * 0.82 + 12, 19, HorizontalAlignment.Left, VerticalAlignment.Top);
                _uiNavScale = 0.6;
                _ = ShowUiArtAsync();
                break;
            }
            case "bigpicture":
            {
                // 10.5.0: the game's artwork behind everything, sharp. Along the bottom, under a "Recent Games" label: where
                // you left off, large, then tall covers. Under them the game's name on the left and the round buttons in
                // the middle. The top bar is small, on the right: search, the status icons, the clock, then your picture.
                HeroImage.Visibility = Visibility.Hidden;
                HeroScrim.Visibility = Visibility.Collapsed;
                _uiArt!.Visibility = UiArtOn ? Visibility.Visible : Visibility.Collapsed;
                _uiArt.Opacity = 1;
                Place(_uiArt, 0, 7);
                _uiDecor!.Visibility = Visibility.Visible;
                Place(_uiDecor, 0, 7);
                _uiDecor.ClipToBounds = true;
                Color B(byte a) => Color.FromArgb(a, bg.R, bg.G, bg.B);
                // Darker toward the bottom, where the covers and the words are, and a little at the top behind the clock.
                _uiDecor.Children.Add(new Rectangle { Fill = new LinearGradientBrush(new GradientStopCollection { new(B(0x00), 0.36), new(B(0x8C), 0.62), new(B(0xE6), 1) }, 90) });
                _uiDecor.Children.Add(new Rectangle { Fill = new LinearGradientBrush(new GradientStopCollection { new(B(0x80), 0), new(B(0x00), 0.16) }, 90) });

                // 10.6.1: the band is 10 taller and the buttons sit 10 higher in it, so the dot under the button of the view
                // that's showing (it hangs below its button) clears the footer's line instead of sitting on it.
                // The band also holds the highlighted game's name and playtime, over the buttons (MainWindow.BigPicture.cs).
                const double left = 30;
                double k = ScaleRow(0.8);
                // Very large covers give way a little, so the row stays clear of the top bar.
                double room = RootGrid.Height - 72 - 74 - BigPictureBand(k), wants = (270 + _rowPad.Bottom) * k;
                if (room > 0 && wants > room) k = ScaleRow(0.8 * room / wants);
                double band = BigPictureBand(k);
                double rowH = (_rowPad.Top + 322 + _rowPad.Bottom) * k;
                Pin(GameList, 0, 0, HorizontalAlignment.Stretch, VerticalAlignment.Bottom, 0, band);
                _rowSide = Math.Max(0, left / k - 8 - s.TileGap); // the first cover starts at the left edge, under the label
                RowHeader.Text = BigPictureHeader();
                RowHeader.Visibility = RowHeader.Text.Length > 0 ? Visibility.Visible : Visibility.Collapsed; // 10.7.0: no "Recent Games" on Home
                RowHeader.FontSize = 18;
                RowHeader.FontWeight = FontWeights.SemiBold;
                Pin(RowHeader, left + 2, 0, HorizontalAlignment.Left, VerticalAlignment.Bottom, 0, band + (270 + _rowPad.Bottom) * k + 10);
                Pin(StylePanel, left + 2, 0, HorizontalAlignment.Left, VerticalAlignment.Bottom, 0, 16);
                StyleTitle.FontSize = 18;
                StyleTitle.MaxHeight = 0; // its scrolling copy shows instead (a long name scrolls; it isn't cut off)
                EnsureScrollingName();
                // 10.6.3: no game name (or its line) in the bottom left corner in Big Picture: it's under the highlighted cover.
                _scrollName!.Visibility = Visibility.Collapsed;
                StylePanel.Visibility = Visibility.Collapsed;
                StyleInfo.FontSize = 12;
                StyleInfo.Margin = new Thickness(1, 1, 0, 0);
                Pin(ButtonRow, 0, 0, HorizontalAlignment.Center, VerticalAlignment.Bottom, 0, BigButtonsBottom);
                _uiNavScale = BigButtonsScale;
                Pin(EmptyText, 0, 0, HorizontalAlignment.Center, VerticalAlignment.Bottom, 0, Math.Max(4, band + rowH / 2 - 34));
                TopBar.Margin = new Thickness(left, 10, 22, 0);
                TopBar.LayoutTransform = new ScaleTransform(0.78, 0.78);
                KeepNameLeftOfButtons();
                SyncBigCaption();
                _ = ShowUiArtAsync();
                break;
            }
        }
        UpdateStyleTitle();
        SizeLogo(StyleLogo.Source); // the layout's own largest logo size (9.2.6)
    }

    /// <summary>
    /// Fits the buttons to this layout (FitButtonRow calls it): the rail scales its column to the screen's height and
    /// centers it in the rail; grid and arc modes take the layout's size; a row is shrunk to fit and then sized.
    /// Returns false for Classic.
    /// </summary>
    private bool FitUiButtons(double fitted)
    {
        if (!UiLayouts.Active || TabsOnTop) return false;
        double k;
        if (UiRail)
        {
            double height = 0, widest = 0;
            foreach (UIElement child in ButtonRow.Children)
            {
                if (child.Visibility == Visibility.Collapsed) continue;
                child.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
                height += child.DesiredSize.Height;
                widest = Math.Max(widest, child.DesiredSize.Width);
            }
            double room = RootGrid.Height - 72 - ButtonRow.Margin.Top - 14;
            k = height > room && height > 0 ? room / height : 1;
            k = Math.Min(k, widest > 0 ? 66 / widest : 1);
            ButtonRow.Margin = new Thickness(Math.Max(0, (84 - widest * k) / 2), ButtonRow.Margin.Top, 0, 0);
        }
        else if (ButtonRow.Mode != "line") k = _uiNavScale;
        else k = Math.Min(1, fitted) * _uiNavScale;
        ButtonRow.LayoutTransform = Math.Abs(k - 1) < 0.001 ? Transform.Identity : new ScaleTransform(k, k);
        FitNameToButtons();
        return true;
    }


    /// <summary>The selection moved (from OnHomeSelectionForLabs): the poses, the cards and the artwork follow.</summary>
    private void OnUiLayoutSelection()
    {
        if (!UiLayouts.Active) return;
        SpreadSelectedTile();
        PlaceDeckName();
        if (UiArtLayout) _ = ShowUiArtAsync();
        if (UiStoreWords) _ = ShowDeskDetailsAsync();
        StageSync();
        if (_uiApplied == "bigpicture") SyncBigCaption();
        if (_uiApplied == "katana") KatanaSync();
        if (_uiApplied == "dashboard2") DashboardSync();
    }

    private bool _nameFitHooked;

    /// <summary>
    /// 9.2.6, Cinema: the name, its line under it and the logo stop short of the buttons beside them, however wide the
    /// buttons are on this screen ("Game library" and its line ran under the round buttons). The line wraps instead.
    /// </summary>
    private void KeepNameLeftOfButtons()
    {
        if (!_nameFitHooked)
        {
            _nameFitHooked = true;
            ButtonRow.SizeChanged += (_, _) => FitNameToButtons();
            RootGrid.SizeChanged += (_, _) => FitNameToButtons();
        }
        Dispatcher.BeginInvoke(new Action(FitNameToButtons), System.Windows.Threading.DispatcherPriority.Loaded);
    }

    private void FitNameToButtons()
    {
        if (_uiApplied is not ("cinema" or "bigpicture") || ButtonRow.ActualWidth <= 0) return;
        double buttons = ButtonRow.RenderSize.Width;
        if (ButtonRow.LayoutTransform is ScaleTransform k) buttons *= k.ScaleX;
        if (_uiApplied == "bigpicture")
        {
            // The name and its line sit left of the buttons, which are centered: they stop short of the first one.
            double beside = Math.Max(160, (RootGrid.ActualWidth - buttons) / 2 - StylePanel.Margin.Left - 18);
            StyleTitle.MaxWidth = StyleInfo.MaxWidth = beside;
            return;
        }
        double left = StylePanel.Margin.Left, right = ButtonRow.Margin.Right;
        double room = Math.Max(240, RootGrid.ActualWidth - right - buttons - left - 32);
        StyleTitle.MaxWidth = Math.Min(520, room);
        StyleInfo.MaxWidth = Math.Min(520, room);
        StyleLogo.MaxWidth = Math.Min(460, room);
        if (StyleLogo.Source != null) SizeLogo(StyleLogo.Source);
        FitTitleToRoom();
    }

    private const double CinemaTitleSize = 52, CinemaTitleSmallest = 28, CinemaTitleTwoLines = 38;

    /// <summary>
    /// 9.2.6: a name too long for the room left of the buttons ("Game library") gets smaller until it fits, instead of
    /// being cut off with an ellipsis. Only a very long one, still too wide at the smallest size, is cut off.
    /// </summary>
    private void FitTitleToRoom()
    {
        if (_uiApplied != "cinema") return;
        double room = StyleTitle.MaxWidth;
        if (string.IsNullOrEmpty(StyleTitle.Text) || double.IsInfinity(room) || room <= 0) { StyleTitle.FontSize = CinemaTitleSize; StyleTitle.TextWrapping = TextWrapping.NoWrap; StyleTitle.MaxHeight = double.PositiveInfinity; return; }
        try
        {
            var typeface = new Typeface(StyleTitle.FontFamily, StyleTitle.FontStyle, StyleTitle.FontWeight, StyleTitle.FontStretch);
            double dpi = VisualTreeHelper.GetDpi(this).PixelsPerDip;
            var text = new FormattedText(StyleTitle.Text, System.Globalization.CultureInfo.CurrentUICulture, StyleTitle.FlowDirection,
                typeface, CinemaTitleSize, Brushes.White, dpi);
            double width = text.WidthIncludingTrailingWhitespace + 4;
            double oneLine = width <= room ? CinemaTitleSize : Math.Floor(CinemaTitleSize * room / width);
            if (oneLine >= CinemaTitleTwoLines)
            {
                StyleTitle.FontSize = oneLine;
                StyleTitle.TextWrapping = TextWrapping.NoWrap;
                StyleTitle.MaxHeight = double.PositiveInfinity;
            }
            else
            {
                // 9.4.2: a long name ("Defragment and Optimize Drives") goes onto two lines, growing upward from the row,
                // instead of being cut off with "…". Only a name too long for two lines is still cut off.
                double size = Math.Clamp(Math.Floor(CinemaTitleSize * 2 * room / width * 0.9), CinemaTitleSmallest, 42);
                StyleTitle.FontSize = size;
                StyleTitle.TextWrapping = TextWrapping.Wrap;
                StyleTitle.MaxHeight = Math.Ceiling(size * 1.32 * 2) + 2;
            }
        }
        catch (Exception) { StyleTitle.FontSize = CinemaTitleSize; StyleTitle.TextWrapping = TextWrapping.NoWrap; StyleTitle.MaxHeight = double.PositiveInfinity; }
    }

    // ---------------------------------------------------------------- Big Picture's top bar and label

    /// <summary>
    /// The label over the row: the page's name on Favorites and Apps; on Home, "Installed games" in Desktop and nothing
    /// in Big Picture (10.7.0: its "Recent Games" label is gone).
    /// </summary>
    private string BigPictureHeader() => ModeText.Text is { Length: > 0 } page ? page : UiId == "desktop" ? "Installed games" : "";

    private Panel? _avatarHome, _statusPanel;
    private WrapPanel? _statusWrap;
    private List<UIElement>? _leftOrder, _statusOrder;
    private Thickness _clockMargin, _searchMargin;
    private HorizontalAlignment _searchAcross;
    private VerticalAlignment _searchDown;
    private bool _topRight;
    private string _topArranged = "classic";

    private static void Detach(UIElement e)
    {
        if (e is FrameworkElement { Parent: Panel parent }) parent.Children.Remove(e);
    }

    /// <summary>
    /// The top bar for this layout. Big Picture: search at the start of the status icons, then the clock and your
    /// picture at the right end. Spotlight and DeckStation: search moves to the status icons too, because the round
    /// buttons take its place beside your picture (DeckStation also has the clock last). Desktop: all of it goes down
    /// the sidebar (your picture at the top; the clock, battery and status icons, then search, at the bottom). Any
    /// other layout: everything back where the window has it.
    /// </summary>
    private void ArrangeTopBar(string id)
    {
        string want = id is "bigpicture" or "spotlight" or "deckstation" or "desktop" ? id : IsStageLayout(id) ? "spotlight" : "classic";
        if (want == _topArranged) return;
        _avatarHome ??= AvatarButton.Parent as Panel;
        _statusPanel ??= ClockText.Parent as Panel;
        if (_avatarHome == null || _statusPanel == null) return;
        var search = SearchBar; // made now if it wasn't yet, so it's moved with the rest

        if (_leftOrder == null || _statusOrder == null)
        {
            // As the window has them (this first runs from the Classic arrangement).
            _leftOrder = _avatarHome.Children.Cast<UIElement>().ToList();
            _statusOrder = _statusPanel.Children.Cast<UIElement>().ToList();
            _clockMargin = ClockText.Margin;
            _searchMargin = search.Margin;
            _searchAcross = search.HorizontalAlignment;
            _searchDown = search.VerticalAlignment;
        }
        if (_topArranged != "classic")
        {
            // Back to the window's own places first.
            foreach (var e in _leftOrder) Detach(e);
            foreach (var e in _statusOrder) Detach(e);
            foreach (var e in _leftOrder) _avatarHome.Children.Add(e);
            foreach (var e in _statusOrder) _statusPanel.Children.Add(e);
            AvatarButton.Margin = new Thickness(-6);
            ClockText.Margin = _clockMargin;
            search.Margin = _searchMargin;
            search.HorizontalAlignment = _searchAcross;
            search.VerticalAlignment = _searchDown;
            if (_statusWrap != null) TopBar.Children.Remove(_statusWrap);
            TopBar.ClearValue(WidthProperty);
            TopBar.ClearValue(HorizontalAlignmentProperty);
            TopBar.VerticalAlignment = VerticalAlignment.Top;
            Place(TopBar, 0);
            _avatarHome.ClearValue(MarginProperty);
            _avatarHome.ClearValue(VerticalAlignmentProperty);
            _avatarHome.ClearValue(LayoutTransformProperty);
        }

        if (want is "bigpicture" or "spotlight" or "deckstation")
        {
            Detach(search);
            search.Margin = new Thickness(0, 0, 8, 0);
            _statusPanel.Children.Insert(0, search);
        }
        if (want is "bigpicture" or "deckstation")
        {
            // The clock last, at the right end.
            _statusPanel.Children.Remove(ClockText);
            ClockText.Margin = new Thickness(18, 0, 0, 0);
            _statusPanel.Children.Add(ClockText);
        }
        if (want == "bigpicture")
        {
            _avatarHome.Children.Remove(AvatarButton);
            AvatarButton.Margin = new Thickness(16, -6, -6, -6);
            _statusPanel.Children.Add(AvatarButton);
        }
        if (want == "desktop")
        {
            // Down the sidebar: your picture under the name at the top; at the bottom the clock and battery on one
            // line, the status icons on the next, and search under them.
            _statusWrap ??= new WrapPanel { Width = 250, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Bottom,
                                            Margin = new Thickness(20, 0, 0, 60), LayoutTransform = new ScaleTransform(0.78, 0.78) };
            foreach (var e in _statusOrder) Detach(e);
            _statusWrap.Children.Add(ClockText);
            if (_statusOrder.Contains(BatteryButton)) _statusWrap.Children.Add(BatteryButton);
            foreach (var e in _statusOrder)
                if (!ReferenceEquals(e, ClockText) && !ReferenceEquals(e, BatteryButton)) _statusWrap.Children.Add(e);
            Detach(search);
            search.Margin = new Thickness(16, 0, 0, 8);
            search.HorizontalAlignment = HorizontalAlignment.Left;
            search.VerticalAlignment = VerticalAlignment.Bottom;
            TopBar.Children.Add(_statusWrap);
            TopBar.Children.Add(search);
            _avatarHome.VerticalAlignment = VerticalAlignment.Top;
            _avatarHome.Margin = new Thickness(22, 72, 0, 0);
            _avatarHome.LayoutTransform = new ScaleTransform(0.72, 0.72);
            Place(TopBar, 0, 6);
            TopBar.Width = 232;
            TopBar.HorizontalAlignment = HorizontalAlignment.Left;
            TopBar.VerticalAlignment = VerticalAlignment.Stretch;
        }
        _topArranged = want;
        _topRight = want == "bigpicture";
    }

    private double _deckLeft, _deckScale, _deckNameTop;

    /// <summary>
    /// DeckStation: the name sits just after the large cover, however wide that one is ("where you left off" is a
    /// banner twice as wide as a cover, and the name was drawn over it).
    /// </summary>
    private void PlaceDeckName()
    {
        if (_uiApplied != "deckstation" || _rowTitle == null || _deckScale <= 0) return;
        double wide = (GameList.SelectedItem as Game)?.TileWidth ?? 270;
        Pin(_rowTitle, _deckLeft + wide * _deckScale * DeckGrow + 16, _deckNameTop);
    }

    private bool _topBarOver;

    /// <summary>
    /// Spotlight and DeckStation: search is beside the round buttons and opens toward them, so the top bar is drawn
    /// over the buttons there (search opened underneath them). Elsewhere it's back where the window has it.
    /// </summary>
    private void TopBarOverButtons(bool over)
    {
        if (over == _topBarOver) return;
        _topBarOver = over;
        RootGrid.Children.Remove(TopBar);
        int at = over ? RootGrid.Children.IndexOf(ButtonLabel) + 1 : RootGrid.Children.IndexOf(_sidebar!) + 1;
        RootGrid.Children.Insert(Math.Clamp(at, 0, RootGrid.Children.Count), TopBar);
    }

    private Grid? _scrollName;

    /// <summary>
    /// Big Picture: the game's name beside the buttons has little room, so a name too long for it scrolls from end to
    /// end instead of being cut off with "...". This is a copy of the name that follows it (its words, size, whether
    /// it shows and how wide it may be), in the scrolling holder; the name itself is given no height there.
    /// </summary>
    private void EnsureScrollingName()
    {
        if (_scrollName != null) return;
        var name = new TextBlock { Effect = new DropShadowEffect { BlurRadius = 14, ShadowDepth = 0, Opacity = 0.5 } };
        Loc.SetKeep(name, true);
        void Follow(DependencyProperty what, FrameworkElement on, DependencyProperty theirs) =>
            on.SetBinding(theirs, new System.Windows.Data.Binding { Source = StyleTitle, Path = new PropertyPath(what), Mode = System.Windows.Data.BindingMode.OneWay });
        Follow(TextBlock.TextProperty, name, TextBlock.TextProperty);
        Follow(TextBlock.FontSizeProperty, name, TextBlock.FontSizeProperty);
        Follow(TextBlock.FontWeightProperty, name, TextBlock.FontWeightProperty);
        Follow(TextBlock.ForegroundProperty, name, TextBlock.ForegroundProperty);
        var scroll = new MarqueeText(name) { HorizontalAlignment = HorizontalAlignment.Left };
        Follow(MaxWidthProperty, scroll, MaxWidthProperty);
        Follow(VisibilityProperty, scroll, VisibilityProperty);
        _scrollName = new Grid { HorizontalAlignment = HorizontalAlignment.Left, Visibility = Visibility.Collapsed, IsHitTestVisible = false };
        _scrollName.Children.Add(scroll);
        StylePanel.Children.Insert(StylePanel.Children.IndexOf(StyleTitle) + 1, _scrollName);
    }

    // ---------------------------------------------------------------- Desktop's own parts

    private StackPanel? _deskInfo, _deskShots;
    private TextBlock? _deskAbout;
    private WrapPanel? _deskTags;
    private Button? _deskViewAll;
    private string? _deskKey;

    private void HideDeskParts()
    {
        if (_deskInfo != null) _deskInfo.Visibility = Visibility.Collapsed;
        if (_deskShots != null) _deskShots.Visibility = Visibility.Collapsed;
        if (_deskViewAll != null) _deskViewAll.Visibility = Visibility.Collapsed;
        _deskKey = null;
    }

    /// <summary>
    /// Desktop: the game's description and its genres (under its details, above Play), the developer's screenshots
    /// down the right, and "View all" at the end of the row's label. Made once, shown only in that layout.
    /// </summary>
    private void EnsureDeskParts()
    {
        if (_deskInfo != null) return;
        _deskAbout = new TextBlock { FontSize = 15, TextWrapping = TextWrapping.Wrap, TextTrimming = TextTrimming.CharacterEllipsis, MaxWidth = 560, MaxHeight = 44,
                                     LineHeight = 21, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(2, 10, 0, 0), IsHitTestVisible = false };
        _deskAbout.SetResourceReference(TextBlock.ForegroundProperty, "FgBrush");
        Loc.SetKeep(_deskAbout, true); // the store's own words
        _deskTags = new WrapPanel { MaxWidth = 560, MaxHeight = 34, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 10, 0, 0), IsHitTestVisible = false };
        _deskInfo = new StackPanel { Visibility = Visibility.Collapsed };
        _deskInfo.Children.Add(_deskAbout);
        _deskInfo.Children.Add(_deskTags);
        int at = StylePanel.Children.IndexOf(_actions!);
        StylePanel.Children.Insert(at < 0 ? StylePanel.Children.Count : at, _deskInfo);

        _deskShots = new StackPanel { Visibility = Visibility.Collapsed, IsHitTestVisible = false };
        _deskViewAll = new Button { Style = (Style)FindResource("BareButton"), Focusable = false, Cursor = Cursors.Hand, Visibility = Visibility.Collapsed };
        var words = new StackPanel { Orientation = Orientation.Horizontal };
        var view = new TextBlock { Text = "View all", FontSize = 15, VerticalAlignment = VerticalAlignment.Center };
        view.SetResourceReference(TextBlock.ForegroundProperty, "SubtleBrush");
        var arrow = new TextBlock { Text = "\uE76C", FontFamily = Ui.IconFont, FontSize = 11, Margin = new Thickness(12, 2, 0, 0), VerticalAlignment = VerticalAlignment.Center };
        arrow.SetResourceReference(TextBlock.ForegroundProperty, "SubtleBrush");
        words.Children.Add(view);
        words.Children.Add(arrow);
        _deskViewAll.Content = words;
        _deskViewAll.Click += (_, _) => Push(SquareDeck.Screens.Switch2LibraryScreen.Create());
        int over = RootGrid.Children.IndexOf(ButtonRow);
        RootGrid.Children.Insert(over, _deskShots);
        RootGrid.Children.Insert(over, _deskViewAll);
    }

    /// <summary>
    /// The highlighted game's description, genres and screenshots, from its Steam store page (kept on disk after the
    /// first time). A moment after the highlight settles, so moving along the row asks for nothing. Games that aren't
    /// from Steam have none, and the panel is just the name, the details and the buttons.
    /// </summary>
    private async Task ShowDeskDetailsAsync()
    {
        if (!UiStoreWords || _deskInfo == null) return;
        var game = (GameList.SelectedItem as Game)?.Actual;
        string key = game?.Key ?? "";
        if (key == _deskKey) return;
        _deskKey = key;
        _deskInfo.Visibility = Visibility.Collapsed;
        _deskShots!.Children.Clear();
        if (game == null || !game.IsSteam || game.AppId <= 0) return;
        try
        {
            await Task.Delay(280);
            if (_deskKey != key || !UiStoreWords) return;
            int id = game.AppId;
            var details = await Task.Run(() => SteamStoreClient.GetDetailsAsync(id, CancellationToken.None));
            if (_deskKey != key || !UiStoreWords || details == null) return;

            _deskAbout!.Text = details.Description;
            _deskAbout.Visibility = details.Description.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
            _deskTags!.Children.Clear();
            foreach (var genre in details.Genres.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Take(5))
            {
                var word = new TextBlock { Text = genre, FontSize = 13 };
                word.SetResourceReference(TextBlock.ForegroundProperty, "FgBrush");
                Loc.SetKeep(word, true);
                var pill = new Border { CornerRadius = new CornerRadius(14), Padding = new Thickness(13, 5, 13, 6), Margin = new Thickness(0, 0, 8, 6), Child = word,
                                        Background = new SolidColorBrush(Color.FromArgb(0x38, 0xFF, 0xFF, 0xFF)), BorderBrush = new SolidColorBrush(Color.FromArgb(0x30, 0xFF, 0xFF, 0xFF)), BorderThickness = new Thickness(1) };
                _deskTags.Children.Add(pill);
            }
            _deskInfo.Visibility = _deskAbout.Text.Length > 0 || _deskTags.Children.Count > 0 ? Visibility.Visible : Visibility.Collapsed;

            if (_uiApplied != "desktop") return; // the screenshots are Desktop's alone
            // The developer's screenshots from the store page, four of them, small.
            foreach (var shot in details.Screenshots.Take(4))
            {
                var picture = await ImageLoader.FromUrlAsync(shot.Thumb, 300);
                if (_deskKey != key || _uiApplied != "desktop") return;
                if (picture == null) continue;
                var frame = new Border { Width = 136, Height = 77, CornerRadius = new CornerRadius(7), Margin = new Thickness(0, 0, 0, 10),
                                         Background = new ImageBrush(picture) { Stretch = Stretch.UniformToFill },
                                         BorderBrush = new SolidColorBrush(Color.FromArgb(0x40, 0xFF, 0xFF, 0xFF)), BorderThickness = new Thickness(1) };
                _deskShots.Children.Add(frame);
            }
        }
        catch (Exception) { }
    }

    /// <summary>The sidebar's heading in Desktop: SquareDeck's mark and its name.</summary>
    private static UIElement DeskBrand()
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(20, 18, 0, 0), VerticalAlignment = VerticalAlignment.Top };
        row.Children.Add(BuildLogoMark(36));
        var name = new TextBlock { Text = "SquareDeck", FontSize = 21, FontWeight = FontWeights.SemiBold, Margin = new Thickness(12, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
        name.SetResourceReference(TextBlock.ForegroundProperty, "FgBrush");
        Loc.SetKeep(name, true);
        row.Children.Add(name);
        return row;
    }

    /// <summary>
    /// Desktop: the sidebar's buttons are made smaller when there are more than fit between your picture and the clock
    /// (every optional button turned on).
    /// </summary>
    private void FitSideButtons()
    {
        double height = 0;
        foreach (UIElement child in ButtonRow.Children)
        {
            if (child.Visibility == Visibility.Collapsed) continue;
            child.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            height += child.DesiredSize.Height;
        }
        double room = RowTop(6) - ButtonRow.Margin.Top - 126; // the clock, the status icons and search below
        double k = height > room && height > 0 && room > 0 ? Math.Max(0.6, room / height) : 1;
        ButtonRow.LayoutTransform = k < 0.999 ? new ScaleTransform(k, k) : Transform.Identity;
    }

    // ---------------------------------------------------------------- sharp artwork (Cinema and Console Home)

    private readonly Dictionary<string, ImageSource?> _uiArtCache = new();

    /// <summary>The game's wide artwork (SteamGridDB hero), sharp; its wide header or cover until then, or if there is none.</summary>
    private async Task<ImageSource?> UiArtAsync(Game item)
    {
        var game = item.Actual;
        ImageSource? fallback = game.HeaderCover ?? item.Cover;
        // 10.6.0: "Game library" and the other page tiles have no artwork of their own: a wall of your games' covers.
        if (item.IsActionTile || game.IsActionTile) return LibraryArt() ?? fallback;
        if (game.IsApp) return await AppWashAsync(game) ?? fallback; // a gradient in its icon's colors, not the icon itself
        if (!game.IsGame) return fallback;
        if (_uiArtCache.TryGetValue(game.Key, out var known)) return known ?? fallback;
        ImageSource? picture = null;
        try
        {
            picture = await Task.Run(async () =>
            {
                using var client = new SteamGridDbClient(Settings.SteamGridDbApiKey);
                var path = await client.GetHeroAsync(game, CancellationToken.None);
                return path == null ? null : ImageLoader.FromFile(path, Perf.Active ? 960 : 1600);
            });
        }
        catch (Exception) { }
        if (_uiArtCache.Count > 60) _uiArtCache.Clear();
        _uiArtCache[game.Key] = picture;
        return picture ?? fallback;
    }

    private ImageSource? _libraryArt;
    private int _libraryArtCovers = -1;

    /// <summary>
    /// A picture that stands for the game library, for the layouts that show a game's artwork: your games' covers as a
    /// tilted wall of tiles, darkened toward the bottom and the left so a name or logo over it reads. Made once and
    /// kept; made again when more covers have loaded. With few covers loaded, the empty places are plain tiles.
    /// </summary>
    private ImageSource? LibraryArt()
    {
        try
        {
            var covers = AllGames.Where(g => g.IsGame && g.Cover != null).Select(g => g.Cover!).Take(40).ToList();
            if (_libraryArt != null && covers.Count == _libraryArtCovers) return _libraryArt;
            const double W = 1280, H = 720, tile = 190, gap = 14;
            const int columns = 9, rows = 6;
            var bg = (TryFindResource("BgBrush") as SolidColorBrush)?.Color ?? Color.FromRgb(0x14, 0x16, 0x1C);
            var wall = new Canvas { Width = columns * (tile + gap), Height = rows * (tile + gap), RenderTransformOrigin = new Point(0.5, 0.5),
                                    RenderTransform = new RotateTransform(-9) };
            var random = new Random(covers.Count * 7919 + 11);
            var order = covers.OrderBy(_ => random.Next()).ToList();
            int next = 0;
            for (int r = 0; r < rows; r++)
                for (int c = 0; c < columns; c++)
                {
                    var cell = new Border { Width = tile, Height = tile, CornerRadius = new CornerRadius(12),
                                            Background = new SolidColorBrush(Color.FromArgb(0x30, 0xFF, 0xFF, 0xFF)) };
                    // Every place has a cover when there are enough; otherwise they're spread among plain tiles.
                    bool filled = order.Count > 0 && (order.Count >= 24 || (r * columns + c) % 2 == 0 || random.Next(3) == 0);
                    if (filled) cell.Background = new ImageBrush(order[next++ % order.Count]) { Stretch = Stretch.UniformToFill };
                    Canvas.SetLeft(cell, c * (tile + gap) + (r % 2 == 1 ? (tile + gap) / 2 : 0) - (tile + gap) / 2);
                    Canvas.SetTop(cell, r * (tile + gap));
                    wall.Children.Add(cell);
                }
            var scene = new Grid { Width = W, Height = H, ClipToBounds = true, Background = new SolidColorBrush(Color.FromRgb((byte)(bg.R * 0.5), (byte)(bg.G * 0.5), (byte)(bg.B * 0.5))) };
            var holder = new Canvas { Width = W, Height = H };
            Canvas.SetLeft(wall, (W - wall.Width) / 2);
            Canvas.SetTop(wall, (H - wall.Height) / 2);
            holder.Children.Add(wall);
            scene.Children.Add(holder);
            Color B(byte a) => Color.FromArgb(a, (byte)(bg.R * 0.35), (byte)(bg.G * 0.35), (byte)(bg.B * 0.35));
            scene.Children.Add(new Rectangle { Fill = new SolidColorBrush(B(0x70)) });
            scene.Children.Add(new Rectangle { Fill = new LinearGradientBrush(new GradientStopCollection { new(B(0x00), 0.35), new(B(0xD0), 1) }, 90) });
            scene.Children.Add(new Rectangle { Fill = new LinearGradientBrush(new GradientStopCollection { new(B(0xB0), 0), new(B(0x00), 0.55) }, 0) });
            scene.Measure(new Size(W, H));
            scene.Arrange(new Rect(0, 0, W, H));
            scene.UpdateLayout();
            var shot = new System.Windows.Media.Imaging.RenderTargetBitmap((int)W, (int)H, 96, 96, PixelFormats.Pbgra32);
            shot.Render(scene);
            shot.Freeze();
            _libraryArt = shot;
            _libraryArtCovers = covers.Count;
            return shot;
        }
        catch (Exception) { return _libraryArt; }
    }

    private string? _uiArtKey;

    private ScaleTransform? _uiArtZoom;

    /// <summary>
    /// "Slowly zoom the hero background" for the Home layouts, which show the game's artwork sharp in their own picture
    /// (not the blurred one behind the classic row, the only one the setting reached). Each time a game's artwork
    /// arrives it starts at its normal size and drifts in by a tenth over 24 seconds, then rests. Where a layout keeps
    /// the picture clear of a side panel it grows away from that edge, so it never slides under the panel.
    /// </summary>
    private void StartUiArtZoom()
    {
        if (_uiArt == null) return;
        if (!Settings.HeroZoom || Perf.Active || Theme.ReduceMotion)
        {
            if (_uiArtZoom == null) return;
            _uiArtZoom.BeginAnimation(ScaleTransform.ScaleXProperty, null);
            _uiArtZoom.BeginAnimation(ScaleTransform.ScaleYProperty, null);
            _uiArtZoom.ScaleX = _uiArtZoom.ScaleY = 1;
            return;
        }
        if (_uiArtZoom == null || !ReferenceEquals(_uiArt.RenderTransform, _uiArtZoom))
        {
            _uiArtZoom = new ScaleTransform(1, 1);
            _uiArt.RenderTransform = _uiArtZoom;
        }
        var m = _uiArt.Margin;
        _uiArt.RenderTransformOrigin = new Point(m.Left > 0 ? 0 : m.Right > 0 ? 1 : 0.5, m.Top > 0 ? 0 : m.Bottom > 0 ? 1 : 0.5);
        var drift = new System.Windows.Media.Animation.DoubleAnimation(1.0, 1.10, TimeSpan.FromSeconds(24))
        {
            EasingFunction = new System.Windows.Media.Animation.SineEase { EasingMode = System.Windows.Media.Animation.EasingMode.EaseOut }
        };
        System.Windows.Media.Animation.Timeline.SetDesiredFrameRate(drift, 30); // a slow drift doesn't need more
        _uiArtZoom.BeginAnimation(ScaleTransform.ScaleXProperty, drift);
        _uiArtZoom.BeginAnimation(ScaleTransform.ScaleYProperty, drift);
    }

    private async Task ShowUiArtAsync()
    {
        if (_uiArt == null || GameList.SelectedItem is not Game item) return;
        string key = item.Actual.Key;
        if (key == _uiArtKey && _uiArt.Source != null) return;
        _uiArtKey = key;
        var picture = await UiArtAsync(item);
        double soft = HeroLook.Blur(Settings, 0);
        if (soft > 0 && !Perf.Active && picture is { IsFrozen: true })
            picture = await Task.Run(() => (ImageSource?)ImageLoader.Blurred(picture, soft)) ?? picture;
        if (_uiArtKey != key || !UiArtLayout) return;
        _uiArt.Source = picture;
        StartUiArtZoom();
        if (!Perf.Active && !Theme.ReduceMotion)
            _uiArt.BeginAnimation(OpacityProperty, new System.Windows.Media.Animation.DoubleAnimation(0.2, 1, TimeSpan.FromMilliseconds(320)));
    }

    // ---------------------------------------------------------------- the controller

    /// <summary>
    /// The moves a UI layout changes (HandleHome calls this first; false leaves it to the usual handling):
    /// Cinema's buttons, which sit above its covers.
    /// </summary>
    private bool HandleUiLayoutNav(NavAction action, int viewButton)
    {
        if (!UiLayouts.Active) return false;
        string id = UiId;
        bool onGames = _buttonIndex < 0;

        if (id == "blades" && onGames) return BladesNav(action, viewButton);
        if (id is "wheel" or "marquee" && onGames)
        {
            // The list goes up and down. Above its first name are the round buttons, under its last the footer;
            // Right goes to Play and More beside it, Left to the round buttons.
            switch (action)
            {
                case NavAction.Up:
                    if (GameList.SelectedIndex > 0) MoveSelection(-1); else SetButtonIndex(viewButton);
                    return true;
                case NavAction.Down:
                    if (GameList.SelectedIndex < _view.Count - 1) MoveSelection(+1);
                    else if (FooterButtons().Count > 0) { _stopReturnIndex = -1; SetStopFocus(true); }
                    return true;
                case NavAction.Right:
                    if (ActionsReachable) SetActionIndex(0);
                    return true;
                case NavAction.Left:
                    SetButtonIndex(viewButton);
                    return true;
            }
            return false;
        }
        if (id is "magazine" or "cartridge" && onGames)
        {
            // The index is along the bottom: Play and More are above it, then the round buttons; under it the footer.
            switch (action)
            {
                case NavAction.Up:
                    if (ActionsReachable) SetActionIndex(0); else SetButtonIndex(viewButton);
                    return true;
                case NavAction.Down:
                    if (FooterButtons().Count > 0) { _stopReturnIndex = -1; SetStopFocus(true); }
                    return true;
            }
            return false;
        }

        if (id == "desktop")
        {
            // The sidebar's list: past its last button are the clock and the status icons, above its first your picture.
            if (!onGames)
            {
                var top = TopButtons();
                if (action == NavAction.Down && _buttonIndex >= _buttons.Length - 1 && top.Count > 1) { SetButtonIndex(-1); SetTopIndex(1); return true; }
                if (action == NavAction.Up && _buttonIndex <= 0 && top.Count > 0 && top[0] == AvatarButton) { SetButtonIndex(-1); SetTopIndex(0); return true; }
                return false;
            }
            // Play, More and favorite are above the covers here; under them is only the footer.
            switch (action)
            {
                case NavAction.Up:
                    if (ActionsReachable) SetActionIndex(0);
                    return true;
                case NavAction.Down:
                    if (FooterButtons().Count > 0) { _stopReturnIndex = -1; SetStopFocus(true); }
                    return true;
            }
            return false;
        }

        if (id is "spotlight" or "deckstation" or "katana" or "dashboard2" || IsStageLayout(id))
        {
            // The buttons are in the top bar: Up from the covers reaches them, Down from them goes back, and Up again
            // goes on to the status icons. Under the covers are Play / favorite / More, then the footer.
            if (!onGames)
            {
                switch (action)
                {
                    case NavAction.Down or NavAction.Back: SetButtonIndex(-1); return true;
                    case NavAction.Up:
                        SetButtonIndex(-1);
                        var status = TopButtons();
                        int wifi = status.IndexOf(WifiButton);
                        if (status.Count > 0) SetTopIndex(wifi >= 0 ? wifi : status.Count - 1);
                        return true;
                    // 10.6.0: the top bar is one row. Left from the first round button goes onto your picture (it
                    // stayed on Home); Right from the last goes on to search and the status icons.
                    case NavAction.Left when _buttonIndex <= 0:
                    {
                        var bar = TopButtons();
                        int split = TopSplit(bar);
                        if (split > 0) { SetButtonIndex(-1); SetTopIndex(split - 1); }
                        return true;
                    }
                    case NavAction.Right when _buttonIndex >= _buttons.Length - 1:
                    {
                        var bar = TopButtons();
                        int split = TopSplit(bar);
                        if (split >= 0 && split < bar.Count) { SetButtonIndex(-1); SetTopIndex(split); }
                        return true;
                    }
                }
                return false;
            }
            switch (action)
            {
                case NavAction.Up: SetButtonIndex(viewButton); return true;
                case NavAction.Down:
                    if (ActionsReachable) SetActionIndex(0);
                    else if (FooterButtons().Count > 0) { _stopReturnIndex = -1; SetStopFocus(true); }
                    return true;
            }
            return false;
        }

        if (id == "cinema")
        {
            // The buttons sit above the covers here: Up from the covers reaches them, Down from them goes back.
            if (!onGames)
            {
                switch (action)
                {
                    case NavAction.Up:
                        SetButtonIndex(-1);
                        var icons = TopButtons();
                        if (icons.Count > 0) SetTopIndex(icons.Count - 1);
                        return true;
                    case NavAction.Down: SetButtonIndex(-1); return true;
                }
                return false;
            }
            switch (action)
            {
                case NavAction.Up: SetButtonIndex(viewButton); return true;
                case NavAction.Down:
                    if (FooterButtons().Count > 0) { _stopReturnIndex = -1; SetStopFocus(true); }
                    return true;
            }
            return false;
        }
        return false;
    }
}
