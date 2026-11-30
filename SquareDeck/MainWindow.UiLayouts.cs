using System.Collections.Specialized;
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
/// and the status icons, the games, the highlighted game's details, the round buttons and the footer. Row layouts
/// (Side Rail, Hero Spotlight, Coverflow, Diagonal Split, Arc Dock) move and resize the games row itself; card layouts
/// (Bento Grid, Library List, Minimal Light) draw the games their own way while the row, hidden, still keeps the
/// selection, so everything that follows it (artwork, music, the companion, A / X / Y) works the same.
/// Classic leaves everything to <see cref="ApplyLayout"/> as it always was.
/// </summary>
public partial class MainWindow
{
    private Image? _uiArt;
    private Border? _uiPanel, _uiPill;
    private Grid? _uiDecor, _uiBoard;
    private Canvas? _uiPins;
    private Border? _uiMenuTab;
    private TextBlock? _uiHeading;
    private bool _uiParts;
    private string _uiApplied = "classic";
    private double _uiNavScale = 1;

    private string UiId => UiLayouts.Current;
    /// <summary>A slim rail of round buttons down the left (Side Rail, Living Room).</summary>
    private bool UiRail => UiId is "rail" or "living";
    private bool UiBoard => UiId is "bento" or "list" or "light" or "stack" or "wall" or "living" or "orbit" or "spatial";

    /// <summary>How the round buttons are reached in this UI layout: "side" (a column), "tabs" (in the top bar) or "round".</summary>
    private string UiNav => UiId switch { "rail" or "bigpicture" or "living" => "side", "bento" or "list" or "ps" or "topshelf" => "tabs", _ => "round" };

    /// <summary>Play, More and favorite under the game's details (Console Home, Big Screen).</summary>
    private bool UiActions => UiId is "ps" or "bigpicture";

    /// <summary>Layouts that show the game's artwork sharp, in <see cref="_uiArt"/>.</summary>
    private bool UiArtLayout => _uiApplied is "diagonal" or "cinema" or "ps" or "xbox" or "topshelf" or "living";

    /// <summary>Play's color in the layouts that set their own: white (Console Home) or green (Big Screen).</summary>
    private (Brush, Color)? UiPlayFill()
    {
        if (!UiLayouts.Active) return null;
        if (UiId == "ps") return (new SolidColorBrush(Color.FromRgb(0xF4, 0xF4, 0xF6)), Color.FromRgb(0xF4, 0xF4, 0xF6));
        if (UiId == "bigpicture")
        {
            Color top = Color.FromRgb(0x75, 0xC2, 0x2B), low = Color.FromRgb(0x4A, 0x9A, 0x1C);
            return (new LinearGradientBrush(top, low, 90), top);
        }
        return null;
    }

    /// <summary>The selected game sits in the middle of the row (Coverflow, Arc Dock), as in the old Stage layout.</summary>
    private bool UiCenterRow => UiId is "coverflow" or "arc";

    /// <summary>"Continue where you left off" over the most recently played game.</summary>
    private bool UiKicker => UiId is "rail" or "hero" or "coverflow" or "diagonal" or "cinema" or "topshelf" or "living";

    private void EnsureUiParts()
    {
        if (_uiParts) return;
        _uiParts = true;
        int behind = RootGrid.Children.IndexOf(HeroScrim) + 1;
        _uiArt = new Image { Stretch = Stretch.UniformToFill, IsHitTestVisible = false, Visibility = Visibility.Collapsed };
        _uiPanel = new Border { IsHitTestVisible = false, Visibility = Visibility.Collapsed };
        _uiDecor = new Grid { IsHitTestVisible = false, Visibility = Visibility.Collapsed };
        foreach (var e in new FrameworkElement[] { _uiArt, _uiPanel, _uiDecor }) { Place(e, 0, 7); RootGrid.Children.Insert(behind++, e); }

        _uiBoard = new Grid { Visibility = Visibility.Collapsed, Background = Brushes.Transparent };
        _uiBoard.PreviewMouseWheel += (_, e) =>
        {
            e.Handled = true;
            if (_screens.Count > 0) return;
            SetButtonIndex(-1);
            MoveSelection(e.Delta < 0 ? +1 : -1);
        };
        RootGrid.Children.Insert(RootGrid.Children.IndexOf(GameList) + 1, _uiBoard);

        _uiPill = new Border { CornerRadius = new CornerRadius(40), IsHitTestVisible = false, Visibility = Visibility.Collapsed };
        RootGrid.Children.Insert(RootGrid.Children.IndexOf(ButtonRow), _uiPill);
        // Dashboard: a card behind each pin.
        _uiPins = new Canvas { IsHitTestVisible = false, Visibility = Visibility.Collapsed };
        Place(_uiPins, 0, 7);
        RootGrid.Children.Insert(RootGrid.Children.IndexOf(ButtonRow), _uiPins);
        // Big Screen: the tab at the left edge that opens the menu (with the mouse or touch; Left from the first game too).
        var tabFace = new StackPanel { Orientation = Orientation.Horizontal };
        tabFace.Children.Add(new TextBlock { Text = "\uE700", FontFamily = Ui.IconFont, FontSize = 16, Foreground = Brushes.White, VerticalAlignment = VerticalAlignment.Center });
        tabFace.Children.Add(new TextBlock { Text = "Menu", FontSize = 14, Foreground = Brushes.White, Margin = new Thickness(10, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center });
        _uiMenuTab = new Border
        {
            Child = tabFace, Padding = new Thickness(18, 10, 18, 10), CornerRadius = new CornerRadius(0, 20, 20, 0), Cursor = Cursors.Hand, Visibility = Visibility.Collapsed,
            Background = new SolidColorBrush(Color.FromArgb(0xB0, 0x10, 0x14, 0x1C)), BorderBrush = new SolidColorBrush(Color.FromArgb(0x30, 0xFF, 0xFF, 0xFF)),
            BorderThickness = new Thickness(0, 1, 1, 1)
        };
        _uiMenuTab.MouseLeftButtonUp += (_, e) => { e.Handled = true; if (_screens.Count == 0) SetButtonIndex(Math.Max(0, HomeButton)); };
        _uiMenuTab.TouchUp += (_, e) => { e.Handled = true; if (_screens.Count == 0) SetButtonIndex(Math.Max(0, HomeButton)); };
        RootGrid.Children.Insert(RootGrid.Children.IndexOf(ButtonRow), _uiMenuTab);

        // The card layouts redraw when the games change (a game added, Favorites or Apps opened).
        ((INotifyCollectionChanged)GameList.Items).CollectionChanged += (_, _) =>
        {
            if (UiBoard) Dispatcher.BeginInvoke(new Action(RenderBoard), System.Windows.Threading.DispatcherPriority.Background);
        };
        GameList.ItemContainerGenerator.StatusChanged += (_, _) =>
        {
            if (_uiApplied == "coverflow" && GameList.ItemContainerGenerator.Status == System.Windows.Controls.Primitives.GeneratorStatus.ContainersGenerated)
                Dispatcher.BeginInvoke(new Action(UpdateFlowPoses), System.Windows.Threading.DispatcherPriority.Loaded);
        };
        ButtonRow.SizeChanged += (_, _) => SizeUiPill();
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

    private void ScaleRow(double factor) => GameList.LayoutTransform = new ScaleTransform(_tileScale * factor, _tileScale * factor);

    // ---------------------------------------------------------------- arranging

    /// <summary>Called from ApplyLayout every time: undoes the last UI layout, then lays out the one chosen (if not Classic).</summary>
    private void ApplyUiLayout(UiStyle s)
    {
        EnsureUiParts();
        string id = UiId;

        // ---- Undo.
        _uiArt!.Visibility = _uiPanel!.Visibility = _uiDecor!.Visibility = _uiBoard!.Visibility = _uiPill!.Visibility = Visibility.Collapsed;
        _uiBoard.Children.Clear();
        _uiDecor.Children.Clear();
        GameList.Visibility = Visibility.Visible;
        GameList.HorizontalAlignment = HorizontalAlignment.Stretch;
        HeroImage.Visibility = Visibility.Visible;
        ButtonRow.Mode = "line";
        ButtonRow.Visibility = Visibility.Visible;
        _uiPins!.Visibility = _uiMenuTab!.Visibility = Visibility.Collapsed;
        _uiPins.Children.Clear();
        _sidebar!.Effect = null;
        _sidebar.RenderTransform = ButtonRow.RenderTransform = Transform.Identity;
        _uiHeading = null;
        ButtonLabel.VerticalAlignment = VerticalAlignment.Bottom;
        _uiNavScale = 1;
        StyleTitle.SetResourceReference(TextBlock.ForegroundProperty, "FgBrush");
        StyleInfo.MaxWidth = StyleTitle.MaxWidth = double.PositiveInfinity;
        StyleInfo.TextWrapping = TextWrapping.NoWrap;
        _kicker!.HorizontalAlignment = HorizontalAlignment.Stretch;
        _kicker.FontSize = 24;
        _kicker.Margin = new Thickness(2, 10, 0, 0);
        _kicker.SetResourceReference(TextBlock.ForegroundProperty, "FgBrush");
        Place(_sidebar!, 0, 7);
        if (_uiApplied == "coverflow" && id != "coverflow") ClearFlowPoses();
        RestoreUiRes();
        _uiApplied = id;
        if (id == "classic") return;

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
            case "rail":
            case "living":
            {
                // A slim rail down the left: your profile at the top, the buttons under it.
                _sidebar!.Visibility = Visibility.Visible;
                _sidebar.Width = 84;
                _sidebar.Child = null;
                Place(_sidebar, 0, 6);
                _sidebar.Background = new SolidColorBrush(Color.FromArgb(0xF0, (byte)(bg.R * 0.82 + 3), (byte)(bg.G * 0.82 + 3), (byte)(bg.B * 0.82 + 8)));
                _sidebar.BorderBrush = new SolidColorBrush(Color.FromArgb(0x22, 0xFF, 0xFF, 0xFF));
                _sidebar.BorderThickness = new Thickness(0, 0, 1, 0);
                TopBar.Margin = new Thickness(13, 22, 56, 0);
                ButtonRow.Orientation = Orientation.Vertical;
                Pin(ButtonRow, 0, 112);
                if (id == "living")
                {
                    // Living Room: the artwork top right, the details over it, three shelves under them.
                    ArtBehind(bg, left: 0.58, bottom: 0.26, top: 0.2, fadeTo: 0.5);
                    Pin(StylePanel, 120, 92);
                    StyleTitle.FontSize = 40;
                    StyleTitle.MaxWidth = 700;
                    StyleInfo.MaxWidth = 640;
                    GameList.Visibility = Visibility.Hidden;
                    _uiBoard.Visibility = Visibility.Visible;
                    Pin(_uiBoard, 112, 216, HorizontalAlignment.Stretch, VerticalAlignment.Top, 0, 0);
                    _uiBoard.Height = Math.Max(300, H - 72 - 216 - 4);
                    _uiBoard.ClipToBounds = true;
                    RenderBoard();
                    break;
                }
                GameList.Margin = new Thickness(84, 0, 0, 0);
                Pin(StylePanel, 84 + 42, RowTop(2) + 4);
                StyleTitle.FontSize = 36;
                break;
            }
            case "hero":
            {
                // The name large at the top, smaller covers under it, the buttons in a floating pill.
                Pin(StylePanel, 76, 118);
                StyleTitle.FontSize = 56;
                StyleTitle.MaxWidth = 1000;
                ScaleRow(0.62);
                Pin(GameList, 0, 284, HorizontalAlignment.Stretch);
                Pin(ButtonRow, 0, Math.Min(530, RootGrid.Height - 72 - 70), HorizontalAlignment.Center);
                _uiNavScale = 0.7;
                ShowPill(bg);
                break;
            }
            case "coverflow":
            {
                // The covers turned toward the middle, the selected one straight on; its details and the buttons centered under it.
                ScaleRow(1.0);
                Pin(GameList, 0, 104, HorizontalAlignment.Stretch); // below the status icons, so they can still be tapped
                Pin(StylePanel, 0, 430, HorizontalAlignment.Center);
                CenterDetails();
                StyleTitle.FontSize = 40;
                Pin(ButtonRow, 0, Math.Min(562, RootGrid.Height - 72 - 60), HorizontalAlignment.Center);
                _uiNavScale = 0.78;
                Dispatcher.BeginInvoke(new Action(UpdateFlowPoses), System.Windows.Threading.DispatcherPriority.Loaded);
                break;
            }
            case "diagonal":
            {
                // A slanted panel on the left (details and the buttons as a grid), the artwork sharp on the right.
                HeroImage.Visibility = Visibility.Hidden;
                HeroScrim.Visibility = Visibility.Collapsed;
                _uiArt!.Visibility = Visibility.Visible;
                _uiArt.Opacity = 1;
                Place(_uiArt, 0, 6);
                _uiPanel!.Visibility = Visibility.Visible;
                Place(_uiPanel, 0, 6);
                double low = H - 72;
                _uiPanel.Background = new LinearGradientBrush(Color.FromArgb(0xFA, bg.R, bg.G, bg.B), Color.FromArgb(0xEE, bg.R, bg.G, bg.B), 0);
                _uiPanel.Clip = new PathGeometry(new[] { new PathFigure(new Point(0, 0), new PathSegment[]
                {
                    new LineSegment(new Point(600, 0), true), new LineSegment(new Point(430, low), true), new LineSegment(new Point(0, low), true)
                }, true) });
                _uiPanel.Effect = null;
                // A soft shadow along the slanted edge.
                var edge = new Polygon { Points = { new Point(600, 0), new Point(640, 0), new Point(470, low), new Point(430, low) }, Opacity = 0.5,
                                         Fill = new LinearGradientBrush(Color.FromArgb(0x90, 0, 0, 0), Color.FromArgb(0, 0, 0, 0), 0) };
                _uiDecor!.Visibility = Visibility.Visible;
                Place(_uiDecor, 0, 6);
                _uiDecor.Children.Add(edge);
                Pin(StylePanel, 58, 118);
                StyleTitle.FontSize = 54;
                StyleTitle.MaxWidth = 470;
                StyleInfo.MaxWidth = 440;
                StyleInfo.TextWrapping = TextWrapping.Wrap;
                StyleTitle.SetResourceReference(TextBlock.ForegroundProperty, "AccentOnDarkBrush");
                ButtonRow.Mode = "grid";
                ButtonRow.Columns = 5;
                ButtonRow.Gap = 4;
                Pin(ButtonRow, 54, 352);
                _uiNavScale = 0.8;
                ScaleRow(0.5);
                Pin(GameList, 560, 0, HorizontalAlignment.Stretch, VerticalAlignment.Bottom, 0, 6);
                _ = ShowUiArtAsync();
                break;
            }
            case "arc":
            {
                // The games across the middle, the buttons curving along the bottom, a glow under them.
                Pin(StylePanel, 0, 62, HorizontalAlignment.Center);
                CenterDetails();
                StyleTitle.FontSize = 38;
                StyleTitle.SetResourceReference(TextBlock.ForegroundProperty, "AccentOnDarkBrush");
                ScaleRow(0.82);
                Pin(GameList, 0, 128, HorizontalAlignment.Stretch);
                ButtonRow.Mode = "arc";
                ButtonRow.ArcDepth = 64;
                ButtonRow.Gap = 14;
                Pin(ButtonRow, 0, 462, HorizontalAlignment.Center);
                _uiNavScale = 0.84;
                var accent = (res["AccentBrush"] as SolidColorBrush)?.Color ?? Colors.SteelBlue;
                var glow = new Ellipse
                {
                    Width = 1500, Height = 560, VerticalAlignment = VerticalAlignment.Bottom, HorizontalAlignment = HorizontalAlignment.Center,
                    Margin = new Thickness(-200, 0, -200, -300),
                    Fill = new RadialGradientBrush(Color.FromArgb(0x55, accent.R, accent.G, accent.B), Color.FromArgb(0, accent.R, accent.G, accent.B))
                };
                var line = new Ellipse
                {
                    Width = 2600, Height = 2600, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Top,
                    Margin = new Thickness(-1000, 494, -1000, 0), Stroke = new SolidColorBrush(Color.FromArgb(0x40, accent.R, accent.G, accent.B)), StrokeThickness = 1.5
                };
                _uiDecor!.Visibility = Visibility.Visible;
                Place(_uiDecor, 0, 7);
                _uiDecor.ClipToBounds = true;
                _uiDecor.Children.Add(glow);
                _uiDecor.Children.Add(line);
                break;
            }
            case "cinema":
            {
                // The artwork fills the screen like a film poster; the name large at the bottom left, a slim row of covers
                // along the bottom and the buttons just above it on the right.
                HeroImage.Visibility = Visibility.Hidden;
                HeroScrim.Visibility = Visibility.Collapsed;
                _uiArt!.Visibility = Visibility.Visible;
                _uiArt.Opacity = 1;
                Place(_uiArt, 0, 7);
                _uiDecor!.Visibility = Visibility.Visible;
                Place(_uiDecor, 0, 7);
                _uiDecor.ClipToBounds = true;
                Color B(byte a) => Color.FromArgb(a, bg.R, bg.G, bg.B);
                _uiDecor.Children.Add(new Rectangle { Fill = new LinearGradientBrush(new GradientStopCollection { new(B(0xE8), 0), new(B(0x90), 0.38), new(B(0x00), 0.66) }, 0) });
                _uiDecor.Children.Add(new Rectangle { Fill = new LinearGradientBrush(new GradientStopCollection { new(B(0x00), 0.42), new(B(0xC0), 0.78), new(B(0xF4), 1) }, 90) });
                _uiDecor.Children.Add(new Rectangle { Fill = new LinearGradientBrush(new GradientStopCollection { new(B(0xA0), 0), new(B(0x00), 0.2) }, 90) });
                double rowH = (_rowPad.Top + 322 + _rowPad.Bottom) * _tileScale * 0.42;
                ScaleRow(0.42);
                Pin(GameList, 0, 0, HorizontalAlignment.Stretch, VerticalAlignment.Bottom, 0, 4);
                Pin(StylePanel, 72, 0, HorizontalAlignment.Left, VerticalAlignment.Bottom, 0, rowH + 58);
                StyleTitle.FontSize = 66;
                StyleTitle.MaxWidth = 700;
                StyleInfo.MaxWidth = 620;
                StyleInfo.TextWrapping = TextWrapping.Wrap;
                Pin(ButtonRow, 0, 0, HorizontalAlignment.Right, VerticalAlignment.Bottom, 64, rowH + 4);
                _uiNavScale = 0.6;
                _ = ShowUiArtAsync();
                break;
            }
            case "ps":
            {
                // Console Home: tabs at the top left (ApplyLayout put the buttons there), small game icons under them, the
                // artwork filling the screen, the game's logo large with Play, More and favorite.
                ArtBehind(bg, left: 0.62, bottom: 0.5, top: 0.26);
                ScaleRow(0.36);
                Pin(GameList, 26, 104, HorizontalAlignment.Stretch); // below the status icons, so they can still be tapped
                Pin(StylePanel, 76, 244);
                StyleTitle.FontSize = 52;
                StyleTitle.MaxWidth = 720;
                StyleLogo.MaxHeight = 128;
                StyleLogo.MaxWidth = 460;
                StyleInfo.MaxWidth = 620;
                StyleInfo.TextWrapping = TextWrapping.Wrap;
                break;
            }
            case "xbox":
            {
                // Dashboard: the artwork across the top fading into the background, a big row of tiles, the buttons as
                // labeled pins in a grid of six across under it.
                ArtBehind(bg, left: 0.42, bottom: 0.3, top: 0.18, fadeTo: 0.66);
                Pin(StylePanel, 72, 104);
                StyleTitle.FontSize = 30;
                StyleInfo.FontSize = 15;
                ScaleRow(0.6);
                Pin(GameList, 0, 172, HorizontalAlignment.Stretch);
                ButtonRow.Mode = "grid";
                ButtonRow.Columns = 6;
                ButtonRow.Gap = 10;
                Pin(ButtonRow, 72, 410);
                _uiNavScale = 0.92;
                _uiPins.Visibility = Visibility.Visible;
                break;
            }
            case "bigpicture":
            {
                // Big Screen: tall posters under a heading, the details with a green Play under them, the menu out of sight
                // on the left until it's wanted.
                _uiDecor!.Visibility = Visibility.Visible;
                Place(_uiDecor, 0, 7);
                _uiDecor.ClipToBounds = true;
                _uiDecor.Children.Add(new Rectangle { Height = 104, VerticalAlignment = VerticalAlignment.Top,
                                                       Fill = new LinearGradientBrush(Color.FromArgb(0xD8, (byte)(bg.R * 0.6), (byte)(bg.G * 0.6), (byte)(bg.B * 0.7)), Color.FromArgb(0x50, bg.R, bg.G, bg.B), 90) });
                _uiHeading = new TextBlock { Text = UiHeading(), FontSize = 15, FontWeight = FontWeights.SemiBold, Margin = new Thickness(78, 128, 0, 0),
                                             HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top };
                _uiHeading.SetResourceReference(TextBlock.ForegroundProperty, "SubtleBrush");
                _uiDecor.Children.Add(_uiHeading);
                ScaleRow(0.86);
                Pin(GameList, 0, 132, HorizontalAlignment.Stretch);
                Pin(StylePanel, 78, 444);
                StyleTitle.FontSize = 34;
                StyleInfo.FontSize = 15;
                // The menu: the sidebar's list of labeled buttons on a solid panel, shown while it has the highlight.
                _sidebar!.Width = 272;
                Place(_sidebar, 0, 7);
                _sidebar.Background = new SolidColorBrush(Color.FromArgb(0xFA, (byte)(bg.R * 0.7 + 6), (byte)(bg.G * 0.7 + 8), (byte)(bg.B * 0.7 + 14)));
                _sidebar.BorderBrush = new SolidColorBrush(Color.FromArgb(0x26, 0xFF, 0xFF, 0xFF));
                _sidebar.BorderThickness = new Thickness(0, 0, 1, 0);
                _sidebar.Child = SidebarHeader(s);
                if (!Perf.Active) _sidebar.Effect = new DropShadowEffect { BlurRadius = 40, ShadowDepth = 0, Opacity = 0.6 };
                ButtonRow.Orientation = Orientation.Vertical;
                Pin(ButtonRow, 30, 96);
                Place(ButtonRow, 0, 7);
                Pin(_uiMenuTab, 0, 300);
                SetDrawer(_buttonIndex >= 0);
                break;
            }
            case "topshelf":
            {
                // Top Shelf: tabs centered at the top, the artwork across the top half, rounded icons in a row under it.
                ArtBehind(bg, left: 0.5, bottom: 0.32, top: 0.22, fadeTo: 0.6);
                ButtonRow.HorizontalAlignment = HorizontalAlignment.Center;
                ButtonRow.Margin = new Thickness(0, 16, 0, 0);
                Pin(StylePanel, 80, 222);
                StyleTitle.FontSize = 52;
                StyleTitle.MaxWidth = 760;
                StyleInfo.MaxWidth = 640;
                StyleInfo.TextWrapping = TextWrapping.Wrap;
                ScaleRow(0.52);
                Pin(GameList, 0, 392, HorizontalAlignment.Stretch);
                break;
            }
            case "orbit":
            {
                // Orbit: the covers on a turning ring; the game's details and the buttons centered under it.
                GameList.Visibility = Visibility.Hidden;
                _uiBoard.Visibility = Visibility.Visible;
                Pin(_uiBoard, 0, 92, HorizontalAlignment.Stretch, VerticalAlignment.Top, 0, 0);
                _uiBoard.Height = 384;
                Pin(StylePanel, 0, 482, HorizontalAlignment.Center);
                CenterDetails();
                StyleTitle.FontSize = 34;
                Pin(ButtonRow, 0, Math.Min(570, H - 72 - 60), HorizontalAlignment.Center);
                _uiNavScale = 0.72;
                var accent = (res["AccentBrush"] as SolidColorBrush)?.Color ?? Colors.SteelBlue;
                _uiDecor!.Visibility = Visibility.Visible;
                Place(_uiDecor, 0, 7);
                _uiDecor.Children.Add(new Ellipse { Width = 1060, Height = 300, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Top,
                                                    Margin = new Thickness(0, 140, 0, 0), Stroke = new SolidColorBrush(Color.FromArgb(0x38, accent.R, accent.G, accent.B)), StrokeThickness = 2,
                                                    Fill = new RadialGradientBrush(Color.FromArgb(0x26, accent.R, accent.G, accent.B), Color.FromArgb(0, accent.R, accent.G, accent.B)) });
                RenderBoard();
                break;
            }
            case "spatial":
            {
                // Spatial: a window of frosted glass floating over the blurred artwork; a glass dock of buttons under it.
                GameList.Visibility = Visibility.Hidden;
                _uiBoard.Visibility = Visibility.Visible;
                Pin(_uiBoard, 120, 104, HorizontalAlignment.Stretch, VerticalAlignment.Top, 120, 0);
                _uiBoard.Height = 404;
                Pin(ButtonRow, 0, Math.Min(546, H - 72 - 64), HorizontalAlignment.Center);
                _uiNavScale = 0.72;
                ShowPill(bg);
                _uiPill.Background = new SolidColorBrush(Color.FromArgb(0x30, 0xFF, 0xFF, 0xFF));
                _uiPill.BorderBrush = new SolidColorBrush(Color.FromArgb(0x60, 0xFF, 0xFF, 0xFF));
                RenderBoard();
                break;
            }
            case "stack":
            {
                // The deck of covers and the details beside it; the buttons centered under them.
                GameList.Visibility = Visibility.Hidden;
                StylePanel.Visibility = Visibility.Collapsed;
                _uiBoard.Visibility = Visibility.Visible;
                Pin(_uiBoard, 50, 100, HorizontalAlignment.Stretch, VerticalAlignment.Top, 50, 0);
                _uiBoard.Height = 420;
                Pin(ButtonRow, 0, 540, HorizontalAlignment.Center);
                _uiNavScale = 0.78;
                RenderBoard();
                break;
            }
            case "wall":
            {
                // Rows of covers filling the screen, the highlighted game's name over them, the buttons under them.
                GameList.Visibility = Visibility.Hidden;
                StylePanel.Visibility = Visibility.Collapsed;
                _uiBoard.Visibility = Visibility.Visible;
                Pin(_uiBoard, 50, 96, HorizontalAlignment.Stretch, VerticalAlignment.Top, 50, 0);
                _uiBoard.Height = 452;
                Pin(ButtonRow, 0, 562, HorizontalAlignment.Center);
                _uiNavScale = 0.7;
                RenderBoard();
                break;
            }
            case "bento":
            case "list":
            {
                // Card layouts with the buttons as tabs in the top bar (ApplyLayout has put them there).
                GameList.Visibility = Visibility.Hidden;
                StylePanel.Visibility = Visibility.Collapsed;
                _uiBoard.Visibility = Visibility.Visible;
                Pin(_uiBoard, 50, 104, HorizontalAlignment.Stretch, VerticalAlignment.Stretch, 50, 10);
                RenderBoard();
                break;
            }
            case "light":
            {
                // A big card, tiles beside it and white buttons under it, all in the light colors (Theme.Apply).
                GameList.Visibility = Visibility.Hidden;
                StylePanel.Visibility = Visibility.Collapsed;
                HeroImage.Visibility = Visibility.Hidden;
                HeroScrim.Visibility = Visibility.Collapsed;
                _uiBoard.Visibility = Visibility.Visible;
                Pin(_uiBoard, 60, 112, HorizontalAlignment.Stretch, VerticalAlignment.Top, 60, 0);
                _uiBoard.Height = 380;
                Pin(ButtonRow, 54, 520);
                _uiNavScale = 0.74;
                RenderBoard();
                break;
            }
        }
        if (id is not ("light" or "stack" or "wall" or "living" or "orbit" or "spatial")) _uiBoard.Height = double.NaN;
        if (id != "living") _uiBoard.ClipToBounds = false;
        if (UiCenterRow)
        {
            double k = GameList.LayoutTransform is ScaleTransform t ? t.ScaleX : _tileScale;
            _rowSide = Math.Max(RowSideMargin, RootGrid.Width / k / 2 - 135);
        }
        UpdateStyleTitle();
    }

    /// <summary>The game's artwork sharp behind everything, faded into the background from the left, the bottom and the top.</summary>
    private void ArtBehind(Color bg, double left, double bottom, double top, double fadeTo = 0.86)
    {
        HeroImage.Visibility = Visibility.Hidden;
        HeroScrim.Visibility = Visibility.Collapsed;
        _uiArt!.Visibility = Visibility.Visible;
        _uiArt.Opacity = 1;
        Place(_uiArt, 0, 7);
        _uiDecor!.Visibility = Visibility.Visible;
        Place(_uiDecor, 0, 7);
        _uiDecor.ClipToBounds = true;
        Color B(byte a) => Color.FromArgb(a, bg.R, bg.G, bg.B);
        _uiDecor.Children.Add(new Rectangle { Fill = new LinearGradientBrush(new GradientStopCollection { new(B(0xEC), 0), new(B(0x80), left * 0.55), new(B(0x00), left) }, 0) });
        _uiDecor.Children.Add(new Rectangle { Fill = new LinearGradientBrush(new GradientStopCollection { new(B(0x00), bottom), new(B(0xD8), fadeTo), new(B(0xF6), 1) }, 90) });
        _uiDecor.Children.Add(new Rectangle { Fill = new LinearGradientBrush(new GradientStopCollection { new(B(0xB0), 0), new(B(0x00), top) }, 90) });
        _ = ShowUiArtAsync();
    }

    /// <summary>Big Screen's heading over the posters: what the row is showing.</summary>
    private string UiHeading() => _mode == HomeView.Apps ? "APPS" : _mode == HomeView.Favorites ? "FAVORITES" : "RECENT GAMES";

    /// <summary>Big Screen: the menu slides in while it has the highlight and goes when it hasn't.</summary>
    private void SetDrawer(bool open)
    {
        if (UiId != "bigpicture" || _sidebar == null) return;
        _sidebar.Visibility = ButtonRow.Visibility = open ? Visibility.Visible : Visibility.Hidden;
        _uiMenuTab!.Visibility = open ? Visibility.Collapsed : Visibility.Visible;
        if (open && !Perf.Active && !Theme.ReduceMotion)
        {
            var slide = new TranslateTransform(-272, 0);
            _sidebar.RenderTransform = ButtonRow.RenderTransform = slide;
            slide.BeginAnimation(TranslateTransform.XProperty, new System.Windows.Media.Animation.DoubleAnimation(-272, 0, TimeSpan.FromMilliseconds(180))
            { EasingFunction = new System.Windows.Media.Animation.CubicEase { EasingMode = System.Windows.Media.Animation.EasingMode.EaseOut } });
        }
        else if (!open) _sidebar.RenderTransform = ButtonRow.RenderTransform = Transform.Identity;
    }

    /// <summary>Dashboard: a rounded card behind each pin, where the grid put it.</summary>
    private void PlacePins()
    {
        if (_uiPins is not { Visibility: Visibility.Visible }) return;
        _uiPins.Children.Clear();
        var shown = ButtonRow.Children.OfType<Button>().Where(b => b.Visibility == Visibility.Visible).ToList();
        if (shown.Count == 0) return;
        double k = ButtonRow.LayoutTransform is ScaleTransform t ? t.ScaleX : 1;
        double w = 200, h = 40; // SideButton's size, with its margin
        var circle = (Application.Current.Resources["CircleBrush"] as SolidColorBrush)?.Color ?? Color.FromRgb(0x40, 0x40, 0x46);
        for (int i = 0; i < shown.Count; i++)
        {
            var (row, col) = ButtonRow.Cell(i);
            var card = new Border { Width = w * k, Height = h * k, CornerRadius = new CornerRadius(8),
                                    Background = new SolidColorBrush(Color.FromArgb(0xC8, circle.R, circle.G, circle.B)) };
            Canvas.SetLeft(card, ButtonRow.Margin.Left + col * (w + ButtonRow.Gap) * k);
            Canvas.SetTop(card, ButtonRow.Margin.Top + row * (h + ButtonRow.Gap) * k);
            _uiPins.Children.Add(card);
        }
    }

    private void CenterDetails()
    {
        StylePanel.HorizontalAlignment = HorizontalAlignment.Center;
        StyleTitle.HorizontalAlignment = StyleInfo.HorizontalAlignment = HorizontalAlignment.Center;
        StyleTitle.TextAlignment = StyleInfo.TextAlignment = TextAlignment.Center;
        _kicker!.HorizontalAlignment = HorizontalAlignment.Center;
    }

    private void ShowPill(Color bg)
    {
        _uiPill!.Visibility = Visibility.Visible;
        _uiPill.Background = new SolidColorBrush(Color.FromArgb(0xC8, (byte)(bg.R * 0.7 + 10), (byte)(bg.G * 0.7 + 10), (byte)(bg.B * 0.7 + 14)));
        _uiPill.BorderBrush = new SolidColorBrush(Color.FromArgb(0x30, 0xFF, 0xFF, 0xFF));
        _uiPill.BorderThickness = new Thickness(1);
        _uiPill.Effect = Perf.Active ? null : new DropShadowEffect { BlurRadius = 26, ShadowDepth = 6, Opacity = 0.35 };
        SizeUiPill();
    }

    /// <summary>The floating pill behind the buttons (Hero Spotlight) follows their size.</summary>
    private void SizeUiPill()
    {
        if (_uiPill is not { Visibility: Visibility.Visible }) return;
        ButtonRow.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        var size = ButtonRow.DesiredSize;
        _uiPill.Width = size.Width + 36;
        _uiPill.Height = size.Height + 16;
        Pin(_uiPill, 0, ButtonRow.Margin.Top - 8, HorizontalAlignment.Center);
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
        SizeUiPill();
        PlacePins();
        // The highlighted button's name, under the buttons where there's room for it.
        if (UiId is "hero" or "coverflow" or "light" or "stack" or "wall")
        {
            ButtonRow.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            double below = ButtonRow.Margin.Top + ButtonRow.DesiredSize.Height + (UiId == "hero" ? 14 : 6);
            ButtonLabel.Visibility = Visibility.Visible;
            Pin(ButtonLabel, UiId == "light" ? ButtonRow.Margin.Left + 6 : 0, below, UiId == "light" ? HorizontalAlignment.Left : HorizontalAlignment.Center);
        }
        return true;
    }

    // ---------------------------------------------------------------- Coverflow: the covers turned toward the middle

    private void UpdateFlowPoses()
    {
        if (_uiApplied != "coverflow") return;
        int selected = GameList.SelectedIndex;
        for (int i = 0; i < GameList.Items.Count; i++)
        {
            if (GameList.ItemContainerGenerator.ContainerFromIndex(i) is not ListBoxItem container) continue;
            container.ApplyTemplate();
            if (container.Template?.FindName("TileBody", container) is not FrameworkElement body) continue;
            int d = i - selected;
            int far = Math.Min(Math.Abs(d), 3);
            Panel.SetZIndex(container, 50 - far);
            if (d == 0)
            {
                body.RenderTransform = Transform.Identity;
                body.Opacity = 1;
                continue;
            }
            var turn = new TransformGroup();
            turn.Children.Add(new ScaleTransform(0.84 - 0.05 * (far - 1), 0.9 - 0.04 * (far - 1)));
            turn.Children.Add(new SkewTransform(0, d < 0 ? 10 : -10));
            body.RenderTransform = turn;
            body.Opacity = 1 - 0.2 * far;
        }
    }

    private void ClearFlowPoses()
    {
        for (int i = 0; i < GameList.Items.Count; i++)
        {
            if (GameList.ItemContainerGenerator.ContainerFromIndex(i) is not ListBoxItem container) continue;
            Panel.SetZIndex(container, 0);
            if (container.Template?.FindName("TileBody", container) is FrameworkElement body) { body.RenderTransform = Transform.Identity; body.Opacity = 1; }
        }
        ApplyCoverStyle(); // the cover styles' own poses, if any
    }

    /// <summary>The selection moved (from OnHomeSelectionForLabs): the poses, the cards and the artwork follow.</summary>
    private void OnUiLayoutSelection()
    {
        if (!UiLayouts.Active) return;
        if (_uiApplied == "coverflow") UpdateFlowPoses();
        if (UiBoard) RenderBoard();
        if (UiArtLayout) _ = ShowUiArtAsync();
        if (_uiHeading != null) _uiHeading.Text = UiHeading();
    }

    // ---------------------------------------------------------------- sharp artwork (Diagonal Split and the big cards)

    private readonly Dictionary<string, ImageSource?> _uiArtCache = new();

    /// <summary>The game's wide artwork (SteamGridDB hero), sharp; its wide header or cover until then, or if there is none.</summary>
    private async Task<ImageSource?> UiArtAsync(Game item)
    {
        var game = item.Actual;
        ImageSource? fallback = game.HeaderCover ?? item.Cover;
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

    private string? _uiArtKey;

    private async Task ShowUiArtAsync()
    {
        if (_uiArt == null || GameList.SelectedItem is not Game item) return;
        string key = item.Actual.Key;
        if (key == _uiArtKey && _uiArt.Source != null) return;
        _uiArtKey = key;
        var picture = await UiArtAsync(item);
        if (_uiArtKey != key || !UiArtLayout) return;
        _uiArt.Source = picture;
        if (!Perf.Active && !Theme.ReduceMotion)
            _uiArt.BeginAnimation(OpacityProperty, new System.Windows.Media.Animation.DoubleAnimation(0.2, 1, TimeSpan.FromMilliseconds(320)));
    }

    // ---------------------------------------------------------------- card layouts: Bento Grid, Library List, Minimal Light

    private void RenderBoard()
    {
        if (_uiBoard == null || !UiBoard || _uiBoard.Visibility != Visibility.Visible) return;
        _uiBoard.Children.Clear();
        _uiBoard.RowDefinitions.Clear();
        _uiBoard.ColumnDefinitions.Clear();
        int count = _view.Count;
        if (count == 0) return;
        int sel = Math.Clamp(GameList.SelectedIndex, 0, count - 1);
        bool onGames = _buttonIndex < 0 && _topIndex < 0 && _footerIndex < 0;
        Game At(int i) => _view[(i % count + count) % count];
        bool light = UiId == "light";

        switch (UiId)
        {
            case "list":
            {
                _uiBoard.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(40, GridUnitType.Star) });
                _uiBoard.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(18) });
                _uiBoard.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(60, GridUnitType.Star) });
                var list = new StackPanel();
                var heading = Ui.Text(_mode == HomeView.Apps ? "APPS" : _mode == HomeView.Favorites ? "FAVORITES" : "RECENTLY PLAYED", 13, "SubtleBrush");
                heading.Margin = new Thickness(8, 0, 0, 10);
                list.Children.Add(heading);
                int shown = Math.Min(count, Math.Max(3, (int)((RootGrid.Height - 72 - 104 - 40) / 92)));
                int first = Math.Clamp(sel - 1, 0, Math.Max(0, count - shown));
                for (int i = first; i < first + shown && i < count; i++) list.Children.Add(ListRow(_view[i], i, i == sel, onGames));
                _uiBoard.Children.Add(list);
                var preview = BigCard(At(sel), sel, onGames, 24);
                Grid.SetColumn(preview, 2);
                _uiBoard.Children.Add(preview);
                break;
            }
            case "stack":
                RenderStack(sel, count, onGames);
                break;
            case "living":
                RenderLiving(sel, count, onGames);
                break;
            case "orbit":
                RenderOrbit(sel, count, onGames);
                break;
            case "spatial":
                RenderSpatial(sel, count, onGames);
                break;
            case "wall":
                RenderWall(sel, count, onGames);
                break;
            default: // bento, light
            {
                _uiBoard.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(light ? 66 : 52, GridUnitType.Star) });
                _uiBoard.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(light ? 22 : 16) });
                _uiBoard.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(light ? 34 : 48, GridUnitType.Star) });
                var big = BigCard(At(sel), sel, onGames, light ? 26 : 18);
                _uiBoard.Children.Add(big);
                var side = new Grid();
                Grid.SetColumn(side, 2);
                double gap = light ? 18 : 14;
                side.RowDefinitions.Add(new RowDefinition());
                side.RowDefinitions.Add(new RowDefinition { Height = new GridLength(gap) });
                side.RowDefinitions.Add(new RowDefinition());
                side.ColumnDefinitions.Add(new ColumnDefinition());
                side.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(gap) });
                side.ColumnDefinitions.Add(new ColumnDefinition());
                // The next games after the highlighted one (Minimal Light: one wide across the top, two under it).
                var cells = light ? new[] { (0, 0, 3), (2, 0, 1), (2, 2, 1) } : new[] { (0, 0, 1), (0, 2, 1), (2, 0, 1), (2, 2, 1) };
                for (int n = 0; n < cells.Length && n + 1 < count; n++)
                {
                    int index = (sel + 1 + n) % count;
                    var (row, col, span) = cells[n];
                    var tile = SmallCard(_view[index], index, wide: span > 1, light ? 22 : 14);
                    Grid.SetRow(tile, row);
                    Grid.SetColumn(tile, col);
                    Grid.SetColumnSpan(tile, span);
                    side.Children.Add(tile);
                }
                _uiBoard.Children.Add(side);
                break;
            }
        }
    }

    /// <summary>Card Stack: the highlighted cover in front, the next three fanned out behind it, the one before slipping away on the left.</summary>
    private void RenderStack(int sel, int count, bool ring)
    {
        Game At(int i) => _view[(i % count + count) % count];
        var deck = new Canvas { ClipToBounds = false };
        const double size = 320, x0 = 120, y0 = 46;
        void Put(FrameworkElement card, double x, double y, double s, double angle, double opacity)
        {
            card.Width = card.Height = s;
            card.RenderTransformOrigin = new Point(0.5, 1);
            card.RenderTransform = new RotateTransform(angle);
            card.Opacity = opacity;
            Canvas.SetLeft(card, x);
            Canvas.SetTop(card, y);
            deck.Children.Add(card);
        }
        if (count > 2) Put(SmallCard(At(sel - 1), (sel - 1 + count) % count, wide: false, 16), x0 - 96, y0 + 34, size * 0.8, -11, 0.32);
        for (int k = Math.Min(3, count - 1); k >= 1; k--)
            Put(SmallCard(At(sel + k), (sel + k) % count, wide: false, 16), x0 + k * 60, y0 + k * 6, size * (1 - 0.08 * k), 5 * k, 1 - 0.22 * k);
        var top = CoverCard(At(sel), sel, ring, 18);
        Put(top, x0 - (ring ? 9 : 0), y0 - (ring ? 9 : 0), size + (ring ? 18 : 0), 0, 1);
        _uiBoard!.Children.Add(deck);

        // The details beside the deck.
        var item = At(sel);
        var words = new StackPanel { Width = 500, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 30, 20) };
        if (IsLatest(item))
        {
            var kicker = new TextBlock { Text = "CONTINUE WHERE YOU LEFT OFF", FontSize = 14, Margin = new Thickness(2, 0, 0, 8) };
            kicker.SetResourceReference(TextBlock.ForegroundProperty, "AccentBrush");
            words.Children.Add(kicker);
        }
        var name = Ui.Text(item.Name, 48, "FgBrush");
        name.TextWrapping = TextWrapping.Wrap;
        name.TextTrimming = TextTrimming.CharacterEllipsis;
        name.MaxHeight = 136;
        words.Children.Add(NameOrLogo(name, item, 130, 460));
        if (item.InfoLine.Length > 0)
        {
            var info = Ui.Text(item.InfoLine, 16, "SubtleBrush");
            info.TextWrapping = TextWrapping.Wrap;
            info.Margin = new Thickness(2, 10, 0, 0);
            words.Children.Add(info);
        }
        var place = Ui.Text($"{sel + 1} of {count}", 14, "SubtleBrush");
        place.Margin = new Thickness(2, 16, 0, 0);
        place.Opacity = 0.8;
        words.Children.Add(place);
        _uiBoard.Children.Add(words);
    }

    // ---------------------------------------------------------------- Living Room, Orbit, Spatial (9.0.35)

    private static readonly HomeView[] LivingShelves = { HomeView.Games, HomeView.Favorites, HomeView.Apps };

    /// <summary>
    /// Living Room: three shelves, one per home view. The one you're on is the row itself, large, with the highlight;
    /// the others are smaller and dimmed, a preview of what's there (Up / Down, or a tap, moves to them).
    /// </summary>
    private void RenderLiving(int sel, int count, bool ring)
    {
        var shelves = new StackPanel();
        foreach (var view in LivingShelves)
        {
            bool active = view == _mode;
            string label = view == HomeView.Games ? "Your games" : view == HomeView.Favorites ? "Favorites" : "Apps";
            var heading = Ui.Text(label, active ? 17 : 14, active ? "FgBrush" : "SubtleBrush", bold: active);
            heading.Margin = new Thickness(4, active ? 4 : 10, 0, 8);
            shelves.Children.Add(heading);
            var row = new StackPanel { Orientation = Orientation.Horizontal };
            if (active)
            {
                const double size = 132;
                int fit = Math.Max(3, (int)((RootGrid.Width - 112 - 40) / (size + 14)));
                int first = Math.Clamp(sel - 1, 0, Math.Max(0, count - fit));
                for (int i = first; i < first + fit && i < count; i++)
                {
                    bool on = i == sel;
                    var card = on ? CoverCard(_view[i], i, ring, 14) : SmallCard(_view[i], i, wide: false, 14);
                    card.Width = card.Height = size + (on && ring ? 18 : 0);
                    card.Margin = new Thickness(on && ring ? -9 : 0, on && ring ? -9 : 0, on && ring ? 5 : 14, on && ring ? -9 : 0);
                    row.Children.Add(card);
                }
            }
            else
            {
                IEnumerable<Game> items = view switch
                {
                    HomeView.Favorites => AllGames.Where(g => g.IsFavorite && !g.OnWishlist),
                    HomeView.Apps => AllGames.Where(g => g.Kind == ItemKind.App),
                    _ => AllGames.Where(g => g.IsGame && !g.OnWishlist).OrderByDescending(g => g.RecentAt)
                };
                var list = items.Take(12).ToList();
                if (list.Count == 0)
                {
                    var none = Ui.Text(view == HomeView.Favorites ? "No favorites yet" : "Nothing here yet", 14, "SubtleBrush");
                    none.Margin = new Thickness(6, 0, 0, 0);
                    row.Children.Add(none);
                }
                foreach (var g in list)
                {
                    var art = new Border { Width = 74, Height = 74, CornerRadius = new CornerRadius(10), Margin = new Thickness(0, 0, 10, 0), Opacity = 0.55, Cursor = Cursors.Hand };
                    art.SetResourceReference(Border.BackgroundProperty, "TileBrush");
                    if (g.Cover != null) art.Background = new ImageBrush(g.Cover) { Stretch = Stretch.UniformToFill };
                    var target = view;
                    art.MouseLeftButtonUp += (_, e) => { e.Handled = true; if (_screens.Count == 0) { UiSound.Select(); SetButtonIndex(-1); SetMode(target); } };
                    art.TouchUp += (_, e) => { e.Handled = true; if (_screens.Count == 0) { SetButtonIndex(-1); SetMode(target); } };
                    row.Children.Add(art);
                }
            }
            shelves.Children.Add(row);
        }
        _uiBoard!.Children.Add(shelves);
    }

    /// <summary>Orbit: up to nine covers round an ellipse, the highlighted one at the front; nearer is bigger, brighter and on top.</summary>
    private void RenderOrbit(int sel, int count, bool ring)
    {
        var stage = new Canvas();
        int span = Math.Min(9, count);
        int from = -(span - 1) / 2, to = span / 2;
        double cx = RootGrid.Width / 2, cy = 150, rx = 470, ry = 112;
        double step = 2 * Math.PI / Math.Max(9, span);
        var placed = new List<(double Depth, FrameworkElement Card)>();
        for (int d = from; d <= to; d++)
        {
            int index = ((sel + d) % count + count) % count;
            double angle = d * step;
            double depth = (Math.Cos(angle) + 1) / 2; // 1 at the front, 0 at the back
            double size = 104 + 128 * depth;
            bool on = d == 0;
            var card = on ? CoverCard(_view[index], index, ring, 18) : SmallCard(_view[index], index, wide: false, 14);
            double grow = on && ring ? 9 : 0;
            card.Width = card.Height = size + 2 * grow;
            Canvas.SetLeft(card, cx + rx * Math.Sin(angle) - size / 2 - grow);
            Canvas.SetTop(card, cy + ry * Math.Cos(angle) - size / 2 - grow);
            card.Opacity = on ? 1 : 0.3 + 0.6 * depth;
            placed.Add((depth, card));
        }
        foreach (var (_, card) in placed.OrderBy(p => p.Depth)) stage.Children.Add(card);
        _uiBoard!.Children.Add(stage);
    }

    private const int SpatialColumns = 4;

    /// <summary>Spatial: a frosted glass window; covers four across on the left, the highlighted game's details on the right.</summary>
    private void RenderSpatial(int sel, int count, bool ring)
    {
        var glass = new Border
        {
            CornerRadius = new CornerRadius(34), Padding = new Thickness(30, 24, 30, 24), BorderThickness = new Thickness(1.2),
            Background = new LinearGradientBrush(Color.FromArgb(0x38, 0xFF, 0xFF, 0xFF), Color.FromArgb(0x14, 0xFF, 0xFF, 0xFF), 45),
            BorderBrush = new LinearGradientBrush(Color.FromArgb(0x80, 0xFF, 0xFF, 0xFF), Color.FromArgb(0x20, 0xFF, 0xFF, 0xFF), 45)
        };
        if (!Perf.Active) glass.Effect = new DropShadowEffect { BlurRadius = 40, ShadowDepth = 10, Opacity = 0.35 };
        var inside = new Grid();
        inside.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        inside.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(30) });
        inside.ColumnDefinitions.Add(new ColumnDefinition());
        const double tile = 128, stepXY = 144;
        int rows = (count + SpatialColumns - 1) / SpatialColumns;
        int first = Math.Clamp(sel / SpatialColumns - 1, 0, Math.Max(0, rows - 2));
        var grid = new Canvas { Width = SpatialColumns * stepXY - (stepXY - tile), Height = 2 * stepXY - (stepXY - tile) + 30, VerticalAlignment = VerticalAlignment.Top };
        var label = Ui.Text(_mode == HomeView.Apps ? "Apps" : _mode == HomeView.Favorites ? "Favorites" : "Library", 15, "SubtleBrush", bold: true);
        grid.Children.Add(label);
        for (int r = 0; r < 2; r++)
            for (int c = 0; c < SpatialColumns; c++)
            {
                int i = (first + r) * SpatialColumns + c;
                if (i >= count) break;
                bool on = i == sel;
                var card = on ? CoverCard(_view[i], i, ring, 22) : SmallCard(_view[i], i, wide: false, 22);
                double grow = on && ring ? 9 : 0;
                card.Width = card.Height = tile + 2 * grow;
                Canvas.SetLeft(card, c * stepXY - grow);
                Canvas.SetTop(card, 30 + r * stepXY - grow);
                grid.Children.Add(card);
            }
        inside.Children.Add(grid);
        var item = _view[sel];
        var words = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        if (IsLatest(item))
        {
            var kicker = new TextBlock { Text = "CONTINUE WHERE YOU LEFT OFF", FontSize = 13, Margin = new Thickness(2, 0, 0, 8) };
            kicker.SetResourceReference(TextBlock.ForegroundProperty, "AccentOnDarkBrush");
            words.Children.Add(kicker);
        }
        var name = new TextBlock { Text = item.Name, FontSize = 40, Foreground = Brushes.White, TextWrapping = TextWrapping.Wrap, MaxHeight = 110,
                                   TextTrimming = TextTrimming.CharacterEllipsis };
        words.Children.Add(NameOrLogo(name, item, 110, 380));
        if (item.InfoLine.Length > 0)
            words.Children.Add(new TextBlock { Text = item.InfoLine, FontSize = 15, Foreground = new SolidColorBrush(Color.FromArgb(0xD8, 0xFF, 0xFF, 0xFF)),
                                               TextWrapping = TextWrapping.Wrap, Margin = new Thickness(2, 10, 0, 0) });
        var place = new TextBlock { Text = $"{sel + 1} of {count}", FontSize = 13, Foreground = new SolidColorBrush(Color.FromArgb(0x99, 0xFF, 0xFF, 0xFF)), Margin = new Thickness(2, 14, 0, 0) };
        words.Children.Add(place);
        Grid.SetColumn(words, 2);
        inside.Children.Add(words);
        glass.Child = inside;
        _uiBoard!.Children.Add(glass);
    }

    /// <summary>Game Wall: covers in rows across the screen, three rows showing, the highlighted game's name over them.</summary>
    private const int WallColumns = 9;

    private void RenderWall(int sel, int count, bool ring)
    {
        const double tile = 116, step = 130;
        int rows = (count + WallColumns - 1) / WallColumns;
        int first = Math.Clamp(sel / WallColumns - 1, 0, Math.Max(0, rows - 3));
        var outer = new StackPanel();
        var item = _view[sel];
        var head = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(2, 0, 0, 14), Height = 44 };
        var name = Ui.Text(item.Name, 30, "FgBrush");
        name.VerticalAlignment = VerticalAlignment.Bottom;
        name.MaxWidth = 640;
        head.Children.Add(NameOrLogo(name, item, 44, 360));
        string info = IsLatest(item) ? "Continue where you left off  ·  " + item.InfoLine : item.InfoLine;
        if (info.Length > 0)
        {
            var line = Ui.Text(info, 15, "SubtleBrush");
            line.VerticalAlignment = VerticalAlignment.Bottom;
            line.Margin = new Thickness(18, 0, 0, 5);
            line.MaxWidth = 500;
            line.TextTrimming = TextTrimming.CharacterEllipsis;
            head.Children.Add(line);
        }
        outer.Children.Add(head);
        var wall = new Canvas { Width = WallColumns * step - (step - tile), Height = 3 * step - (step - tile), HorizontalAlignment = HorizontalAlignment.Center };
        for (int r = 0; r < 3; r++)
            for (int c = 0; c < WallColumns; c++)
            {
                int i = (first + r) * WallColumns + c;
                if (i >= count) break;
                bool on = i == sel;
                var card = on ? CoverCard(_view[i], i, ring, 12) : SmallCard(_view[i], i, wide: false, 12);
                double grow = on && ring ? 9 : 0;
                card.Width = card.Height = tile + 2 * grow;
                Canvas.SetLeft(card, c * step - grow);
                Canvas.SetTop(card, r * step - grow);
                if (!on && !ring) card.Opacity = 1;
                wall.Children.Add(card);
            }
        // More rows above or below: a hint of them at the edges.
        if (first > 0 || first + 3 < rows)
        {
            var more = Ui.Text((first > 0 ? "▲ " : "") + $"Row {sel / WallColumns + 1} of {rows}" + (first + 3 < rows ? " ▼" : ""), 13, "SubtleBrush");
            more.HorizontalAlignment = HorizontalAlignment.Right;
            more.Margin = new Thickness(0, -36, 6, 0);
            outer.Children.Add(more);
        }
        outer.Children.Add(wall);
        _uiBoard!.Children.Add(outer);
    }

    /// <summary>The highlighted game's square cover with the ring (Card Stack, Game Wall).</summary>
    private FrameworkElement CoverCard(Game item, int index, bool ring, double corner)
    {
        var art = new Border { CornerRadius = new CornerRadius(corner), ClipToBounds = true };
        art.SetResourceReference(Border.BackgroundProperty, "TileBrush");
        if (item.Cover != null) art.Background = new ImageBrush(item.Cover) { Stretch = Stretch.UniformToFill };
        else
        {
            var glyph = Ui.Glyph(item.IsActionTile ? item.TileGlyph : "\uE7FC", 60, "AccentBrush");
            glyph.HorizontalAlignment = HorizontalAlignment.Center;
            glyph.VerticalAlignment = VerticalAlignment.Center;
            art.Child = glyph;
        }
        return Card(art, item, index, ring, corner, big: true);
    }

    /// <summary>
    /// A game's name, or its logo in its place with Settings > Themes > "Game logos instead of names" on (the name shows
    /// until the logo arrives, and stays for games without one).
    /// </summary>
    private FrameworkElement NameOrLogo(TextBlock name, Game item, double logoHeight, double logoWidth)
    {
        var host = new Grid { HorizontalAlignment = name.HorizontalAlignment };
        host.Children.Add(name);
        if (!Settings.GameLogos || !item.Actual.IsGame) return host;
        var picture = new Image { MaxHeight = logoHeight, MaxWidth = logoWidth, Stretch = Stretch.Uniform, HorizontalAlignment = name.HorizontalAlignment,
                                  VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(0, 4, 0, 6) };
        if (!Perf.Active) picture.Effect = new DropShadowEffect { BlurRadius = 14, ShadowDepth = 0, Opacity = 0.55 };
        void Show(ImageSource? logo)
        {
            if (logo == null) return;
            picture.Source = logo;
            name.Visibility = Visibility.Collapsed;
            if (!host.Children.Contains(picture)) host.Children.Add(picture);
        }
        if (_logoCache.TryGetValue(item.Actual.Key, out var known)) Show(known);
        else _ = LogoAsync(item.Actual).ContinueWith(t => Show(t.Result), TaskScheduler.FromCurrentSynchronizationContext());
        return host;
    }

    private bool IsLatest(Game item)
    {
        var game = item.Actual;
        if (!game.IsGame) return false;
        var latest = AllGames.Where(g => g.IsGame).OrderByDescending(g => g.RecentAt).FirstOrDefault();
        return latest != null && latest.Key == game.Key;
    }

    /// <summary>The highlighted game, large: its artwork with "Continue where you left off", its name and details over it.</summary>
    private FrameworkElement BigCard(Game item, int index, bool ring, double corner)
    {
        var game = item.Actual;
        var art = new Border { CornerRadius = new CornerRadius(corner), ClipToBounds = true };
        art.SetResourceReference(Border.BackgroundProperty, "TileBrush");
        var start = game.HeaderCover ?? item.Cover;
        if (start != null) art.Background = new ImageBrush(start) { Stretch = Stretch.UniformToFill };
        var face = new Grid();
        face.Children.Add(art);
        if (item.IsActionTile)
        {
            var glyph = Ui.Glyph(item.TileGlyph, 90, "AccentBrush");
            glyph.HorizontalAlignment = HorizontalAlignment.Center;
            glyph.VerticalAlignment = VerticalAlignment.Center;
            face.Children.Add(glyph);
        }
        else
        {
            string key = game.Key;
            _ = FillArtAsync(art, item, key);
        }
        // The words, on a dark fade so they read over any artwork.
        var shade = new Border
        {
            CornerRadius = new CornerRadius(corner),
            Background = new LinearGradientBrush(new GradientStopCollection
            {
                new(Color.FromArgb(0x00, 0x08, 0x0A, 0x10), 0.35), new(Color.FromArgb(0xE8, 0x08, 0x0A, 0x10), 1)
            }, 90)
        };
        face.Children.Add(shade);
        var words = new StackPanel { VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(corner + 14, 0, 24, corner + 10) };
        var latest = AllGames.Where(g => g.IsGame).OrderByDescending(g => g.RecentAt).FirstOrDefault();
        if (game.IsGame && latest != null && latest.Key == game.Key)
        {
            var kicker = new TextBlock { Text = "CONTINUE WHERE YOU LEFT OFF", FontSize = 14, Margin = new Thickness(2, 0, 0, 6) };
            kicker.SetResourceReference(TextBlock.ForegroundProperty, "AccentOnDarkBrush");
            words.Children.Add(kicker);
        }
        words.Children.Add(NameOrLogo(new TextBlock { Text = item.Name, FontSize = 46, Foreground = Brushes.White, TextTrimming = TextTrimming.CharacterEllipsis,
                                                      Effect = new DropShadowEffect { BlurRadius = 12, ShadowDepth = 0, Opacity = 0.6 } }, item, 120, 460));
        if (item.InfoLine.Length > 0)
            words.Children.Add(new TextBlock { Text = item.InfoLine, FontSize = 16, Foreground = new SolidColorBrush(Color.FromArgb(0xE0, 0xFF, 0xFF, 0xFF)),
                                               Margin = new Thickness(2, 6, 0, 0), TextWrapping = TextWrapping.Wrap, MaxHeight = 46 });
        face.Children.Add(words);
        return Card(face, item, index, ring, corner, big: true);
    }

    private FrameworkElement SmallCard(Game item, int index, bool wide, double corner)
    {
        var art = new Border { CornerRadius = new CornerRadius(corner), ClipToBounds = true };
        art.SetResourceReference(Border.BackgroundProperty, "TileBrush");
        var picture = wide ? item.Actual.HeaderCover ?? item.Cover : item.Cover;
        if (picture != null) art.Background = new ImageBrush(picture) { Stretch = Stretch.UniformToFill, AlignmentY = AlignmentY.Top };
        else
        {
            var glyph = Ui.Glyph(item.IsActionTile ? item.TileGlyph : "\uE7FC", 44, "AccentBrush");
            glyph.HorizontalAlignment = HorizontalAlignment.Center;
            glyph.VerticalAlignment = VerticalAlignment.Center;
            art.Child = glyph;
        }
        return Card(art, item, index, ring: false, corner, big: false);
    }

    /// <summary>A card that can be clicked or tapped: once to highlight its game, again (or the big card) to start it.</summary>
    private FrameworkElement Card(UIElement face, Game item, int index, bool ring, double corner, bool big)
    {
        var host = new Border
        {
            Child = face, CornerRadius = new CornerRadius(corner + 5), Padding = new Thickness(ring ? 5 : 0), Cursor = Cursors.Hand,
            BorderThickness = new Thickness(ring ? 4 : 0), Background = Brushes.Transparent
        };
        if (ring) host.SetResourceReference(Border.BorderBrushProperty, "AccentBrush");
        if (!Perf.Active && UiId != "wall") face.Effect = new DropShadowEffect { BlurRadius = 24, ShadowDepth = 6, Opacity = UiId == "light" ? 0.22 : 0.4 };
        void Pick()
        {
            if (_screens.Count > 0) return;
            SetButtonIndex(-1);
            if (big || GameList.SelectedIndex == index) _ = ActivateAsync(item);
            else { UiSound.Select(); GameList.SelectedIndex = index; }
        }
        host.MouseLeftButtonUp += (_, e) => { e.Handled = true; Pick(); };
        host.TouchUp += (_, e) => { e.Handled = true; Pick(); };
        host.MouseRightButtonUp += (_, e) => { e.Handled = true; GameList.SelectedIndex = index; _ = OpenOptionsAsync(item); };
        return host;
    }

    private async Task FillArtAsync(Border art, Game item, string key)
    {
        var picture = await UiArtAsync(item);
        if (picture == null || (GameList.SelectedItem as Game)?.Actual.Key != key) return;
        art.Background = new ImageBrush(picture) { Stretch = Stretch.UniformToFill, AlignmentX = AlignmentX.Right };
    }

    /// <summary>Library List: one game per row, its cover, name and when it was last played.</summary>
    private FrameworkElement ListRow(Game item, int index, bool selected, bool ring)
    {
        var row = new Grid { Height = 78 };
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(78) });
        row.ColumnDefinitions.Add(new ColumnDefinition());
        var cover = new Border { Width = 70, Height = 70, CornerRadius = new CornerRadius(10), ClipToBounds = true, VerticalAlignment = VerticalAlignment.Center };
        cover.SetResourceReference(Border.BackgroundProperty, "TileBrush");
        if (item.Cover != null) cover.Background = new ImageBrush(item.Cover) { Stretch = Stretch.UniformToFill };
        else cover.Child = new TextBlock { Text = item.IsActionTile ? item.TileGlyph : "\uE7FC", FontFamily = Ui.IconFont, FontSize = 30,
                                           HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, Foreground = Brushes.White };
        row.Children.Add(cover);
        var words = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(16, 0, 8, 0) };
        words.Children.Add(Ui.Text(item.Name, 22, "FgBrush"));
        string sub = item.IsActionTile ? "" : item.Actual.IsRunning ? "Playing now" : item.InfoLine.Split('·', 2)[0].Trim();
        if (sub.Length > 0)
        {
            var subText = Ui.Text(sub, 14, "SubtleBrush");
            subText.Margin = new Thickness(0, 4, 0, 0);
            subText.TextTrimming = TextTrimming.CharacterEllipsis;
            words.Children.Add(subText);
        }
        Grid.SetColumn(words, 1);
        row.Children.Add(words);
        var host = new Border
        {
            Child = row, CornerRadius = new CornerRadius(16), Padding = new Thickness(8, 4, 8, 4), Margin = new Thickness(0, 0, 0, 10), Cursor = Cursors.Hand,
            BorderThickness = new Thickness(selected ? 3 : 0)
        };
        if (selected)
        {
            host.SetResourceReference(Border.BackgroundProperty, "CircleBrush");
            host.SetResourceReference(Border.BorderBrushProperty, ring ? "AccentBrush" : "SubtleBrush");
        }
        else host.Background = Brushes.Transparent;
        host.MouseLeftButtonUp += (_, e) =>
        {
            e.Handled = true;
            SetButtonIndex(-1);
            if (GameList.SelectedIndex == index) _ = ActivateAsync(item);
            else { UiSound.Select(); GameList.SelectedIndex = index; }
        };
        host.TouchUp += (_, e) => { e.Handled = true; GameList.SelectedIndex = index; };
        return host;
    }

    // ---------------------------------------------------------------- the controller

    /// <summary>
    /// The moves a UI layout changes (HandleHome calls this first; false leaves it to the usual handling):
    /// Diagonal Split's grid of buttons and its games at the bottom right, and Library List's games going up and down.
    /// </summary>
    private bool HandleUiLayoutNav(NavAction action, int viewButton)
    {
        if (!UiLayouts.Active) return false;
        string id = UiId;
        bool onGames = _buttonIndex < 0;

        if (id == "diagonal")
        {
            int n = _buttons.Length, cols = Math.Max(1, ButtonRow.Columns);
            if (!onGames && n > 0)
            {
                int i = Math.Clamp(_buttonIndex, 0, n - 1);
                var (row, col) = ButtonRow.Cell(i);
                switch (action)
                {
                    case NavAction.Left: if (col > 0) SetButtonIndex(i - 1); return true;
                    case NavAction.Right:
                        if (col < cols - 1 && i + 1 < n) SetButtonIndex(i + 1);
                        else SetButtonIndex(-1); // past the right edge: the games
                        return true;
                    case NavAction.Up:
                        if (row > 0) SetButtonIndex(i - cols);
                        else
                        {
                            SetButtonIndex(-1);
                            var icons = TopButtons();
                            if (icons.Count > 0) SetTopIndex(0);
                        }
                        return true;
                    case NavAction.Down:
                        if (i + cols < n) SetButtonIndex(i + cols);
                        else SetButtonIndex(-1); // below the grid: the games
                        return true;
                }
                return false;
            }
            if (onGames && n > 0)
            {
                switch (action)
                {
                    case NavAction.Up:
                        // Up from the games: the bottom row of buttons.
                        SetButtonIndex(Math.Min(n - 1, (ButtonRow.RowCount - 1) * cols));
                        return true;
                    case NavAction.Left when GameList.SelectedIndex <= 0:
                        SetButtonIndex(Math.Min(n - 1, Math.Max(0, (ButtonRow.RowCount - 1) * cols) + cols - 1));
                        return true;
                    case NavAction.Down:
                        if (FooterButtons().Count > 0) { _stopReturnIndex = -1; SetStopFocus(true); }
                        return true;
                }
            }
            return false;
        }

        if (id == "xbox")
        {
            // Dashboard: the pins are a grid under the games.
            int n = _buttons.Length, cols = Math.Max(1, ButtonRow.Columns);
            if (onGames)
            {
                if (action == NavAction.Down && n > 0) { SetButtonIndex(0); return true; }
                return false;
            }
            int i = Math.Clamp(_buttonIndex, 0, Math.Max(0, n - 1));
            var (row, col) = ButtonRow.Cell(i);
            switch (action)
            {
                case NavAction.Left: if (col > 0) SetButtonIndex(i - 1); return true;
                case NavAction.Right: if (col < cols - 1 && i + 1 < n) SetButtonIndex(i + 1); return true;
                case NavAction.Up:
                    SetButtonIndex(row > 0 ? i - cols : -1); // the top row: back to the games
                    return true;
                case NavAction.Down:
                    if (i + cols < n) SetButtonIndex(i + cols);
                    else if (row < ButtonRow.RowCount - 1) SetButtonIndex(n - 1);
                    else if (FooterButtons().Count > 0) { _stopReturnIndex = i; SetButtonIndex(-1); SetStopFocus(true); }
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

        if (id == "living" && onGames)
        {
            // Up / Down: the shelf above or below (your games, favorites, apps); past the top, the status icons; past the bottom, the footer.
            int at = Array.IndexOf(LivingShelves, _mode);
            if (action == NavAction.Up && at > 0) { UiSound.Page(); SetMode(LivingShelves[at - 1]); return true; }
            if (action == NavAction.Down && at >= 0 && at < LivingShelves.Length - 1) { UiSound.Page(); SetMode(LivingShelves[at + 1]); return true; }
            return false;
        }

        if (id == "spatial" && onGames)
        {
            int sel = GameList.SelectedIndex, n = _view.Count;
            switch (action)
            {
                case NavAction.Up when sel >= SpatialColumns: MoveSelection(-SpatialColumns); return true;
                case NavAction.Down when sel / SpatialColumns < (n - 1) / SpatialColumns:
                    GameList.SelectedIndex = Math.Min(n - 1, sel + SpatialColumns);
                    return true;
            }
            return false;
        }

        if (id == "wall" && onGames)
        {
            int sel = GameList.SelectedIndex, n = _view.Count;
            switch (action)
            {
                case NavAction.Up when sel >= WallColumns: MoveSelection(-WallColumns); return true; // the top row: on to the status icons
                case NavAction.Down when sel / WallColumns < (n - 1) / WallColumns:
                    GameList.SelectedIndex = Math.Min(n - 1, sel + WallColumns); // the bottom row: on to the buttons
                    return true;
            }
            return false;
        }

        if (id == "list" && onGames)
        {
            switch (action)
            {
                case NavAction.Up:
                    if (GameList.SelectedIndex > 0) MoveSelection(-1);
                    else SetButtonIndex(viewButton);
                    return true;
                case NavAction.Down:
                    if (GameList.SelectedIndex < _view.Count - 1) MoveSelection(+1);
                    else if (FooterButtons().Count > 0) { _stopReturnIndex = -1; SetStopFocus(true); }
                    return true;
                case NavAction.Left: MoveSelection(-4); return true;
                case NavAction.Right: MoveSelection(+4); return true;
            }
        }
        return false;
    }

    /// <summary>The card layouts show where the highlight is (the big card's ring goes when the buttons have it).</summary>
    private void UiFocusMoved()
    {
        if (UiBoard) RenderBoard();
        SetDrawer(_buttonIndex >= 0);
    }
}
