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
    private string UiNav => "round";

    /// <summary>Play, More and favorite under the game's details (Console Home did; removed in 9.2.5).</summary>
    private bool UiActions => false;

    /// <summary>Layouts that show the game's artwork sharp, in <see cref="_uiArt"/>.</summary>
    private bool UiArtLayout => _uiApplied is "cinema" && !UiLiveWallpaper;

    /// <summary>9.1.21: a live wallpaper is playing, so the layouts leave the game's artwork out and let it show.</summary>
    private bool UiLiveWallpaper => Settings.DynamicBackground.Length > 0;

    private (Brush, Color)? UiPlayFill() => null;

    /// <summary>The selected game sits in the middle of the row. None of the remaining layouts do (Coverflow and Arc Dock did).</summary>
    private bool UiCenterRow => false;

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
        _uiApplied = id;
        PlaceSearchBar(id); // 9.3.0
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
            case "cinema":
            {
                // The artwork fills the screen like a film poster; the name large at the left, the row of covers along the
                // bottom and the buttons just above it on the right. 9.2.5: the covers are the same ones, at the same size, as
                // in Classic (they were a smaller strip), so the two layouts read as one launcher.
                HeroImage.Visibility = Visibility.Hidden;
                HeroScrim.Visibility = Visibility.Collapsed;
                _uiArt!.Visibility = UiLiveWallpaper ? Visibility.Collapsed : Visibility.Visible;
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
        if (UiArtLayout) _ = ShowUiArtAsync();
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
        if (_uiApplied != "cinema" || ButtonRow.ActualWidth <= 0) return;
        double buttons = ButtonRow.RenderSize.Width;
        if (ButtonRow.LayoutTransform is ScaleTransform k) buttons *= k.ScaleX;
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

    // ---------------------------------------------------------------- sharp artwork (Cinema and Console Home)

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
