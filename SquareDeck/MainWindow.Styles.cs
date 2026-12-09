using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;
using SquareDeck.Services;

namespace SquareDeck;

/// <summary>Arranges the home screen for the chosen UI style (Settings > Appearance > UI style).</summary>
public partial class MainWindow
{
    private bool _tallLayout;
    private bool _styleHooked;

    /// <summary>Advanced styles with icons of their own (Glow, Hologram) draw them on the round buttons in place of the symbols.</summary>
    private void ApplySkinIcons()
    {
        var skin = Skins.Current;
        var scaling = skin?.IconPixel == true ? BitmapScalingMode.NearestNeighbor : BitmapScalingMode.HighQuality;
        foreach (var (button, name) in new (Button, string)[]
        {
            (HomeBtn, "home"), (FavBtn, "favorites"), (AppsBtn, "apps"), (CapturesBtn, "captures"), (MusicBtn, "music"),
            (FriendsBtn, "friends"), (PlaygroundBtn, "playground"), (NewsBtn, "news"), (BrowserBtn, "browser"), (ExplorerBtn, "explorer"),
            (MyDeviceBtn, "device"), (StoresBtn, "stores"), (SettingsBtn, "settings"), (PowerBtn, "power")
        })
        {
            SkinParts.SetIconScaling(button, scaling);
            bool has = skin != null && skin.Icons.TryGetValue(name, out var icon) && SetIcon(button, icon);
            if (!has) SkinParts.SetIcon(button, null);
            // A symbol the kit has no icon for takes the kit's icon color (Fatanzia's white), then goes back to its own.
            _glyphColors.TryAdd(button, button.ReadLocalValue(Button.ForegroundProperty));
            var own = _glyphColors[button];
            if (!has && skin?.GlyphColor is { } white) button.Foreground = white;
            else if (own is Brush brush) button.Foreground = brush;
            else button.SetResourceReference(Button.ForegroundProperty, "SubtleBrush"); // Settings and Power (Stores is yellow since 9.0.15)
        }

        static bool SetIcon(Button b, ImageSource icon) { SkinParts.SetIcon(b, icon); return true; }
    }

    private readonly Dictionary<Button, object> _glyphColors = new();

    /// <summary>Lays the home screen out for <see cref="UiStyles.Current"/>. Colors and shared resources are set by Theme.Apply.</summary>
    public void ApplyUiStyle()
    {
        var s = UiStyles.Current;
        if (!_styleHooked)
        {
            _styleHooked = true;
            // The big title follows the info line, which changes with the selection.
            DependencyPropertyDescriptor.FromProperty(TextBlock.TextProperty, typeof(TextBlock))
                .AddValueChanged(InfoText, (_, _) => UpdateStyleTitle());
        }

        try { FontFamily = AppFonts.Family(s.Font); }
        catch (Exception) { FontFamily = new FontFamily("Segoe UI"); }
        ApplyRowHeights();

        // Styles with a short top bar pull it up and shrink it a little, so it clears the games row.
        bool shortTop = s.Rows[0] < 100;
        TopBar.Margin = shortTop ? new Thickness(56, 10, 56, 0) : new Thickness(62, 34, 62, 0);
        TopBar.LayoutTransform = shortTop ? new ScaleTransform(0.82, 0.82) : Transform.Identity;

        // The games row: tile size, where it sits, how much the selected tile grows.
        Motion.GrowOrigin = s.GrowOrigin;
        _tileScale = FitTileScale(s);
        double scale = _tileScale;
        GameList.LayoutTransform = Math.Abs(scale - 1) < 0.001 ? Transform.Identity : new ScaleTransform(scale, scale);
        GameList.VerticalAlignment = s.GamesAlign;
        Motion.SelectGrow = s.SelectGrow;
        double rowLeft = RowSideMargin * scale + 8 * scale + s.TileGap * scale;

        RowHeader.Text = s.RowHeader;
        RowHeader.Visibility = s.RowHeader.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
        RowHeader.Margin = new Thickness(rowLeft, 0, 0, (270 + _rowPad.Bottom) * scale + 4);

        // The round buttons.
        bool left = s.ButtonsAlign == HorizontalAlignment.Left;
        ButtonRow.HorizontalAlignment = s.ButtonsAlign;
        ButtonRow.Margin = new Thickness(left ? 88 : 0, 0, 0, 0);
        ButtonLabel.HorizontalAlignment = s.ButtonsAlign;
        ButtonLabel.Margin = new Thickness(left ? 104 : 0, 0, 0, 2);
        ButtonLabel.Visibility = s.Buttons is "card" or "tab" or "wide" ? Visibility.Collapsed : Visibility.Visible;
        ApplySkinIcons();

        // Where the game's name goes.
        bool big = s.Title == "big", beside = s.Title == "row";
        StylePanel.Visibility = big || beside ? Visibility.Visible : Visibility.Collapsed;
        InfoText.Visibility = big || beside ? Visibility.Hidden : Visibility.Visible;
        StyleTitle.FontSize = big ? 54 : 20;
        StyleInfo.FontSize = big ? 18 : 13;
        StylePanel.VerticalAlignment = big ? VerticalAlignment.Bottom : VerticalAlignment.Top;
        StylePanel.Margin = big ? new Thickness(96, 0, 0, 14) : new Thickness(rowLeft, 4, 0, 0);
        StyleTitle.Effect = big && s.HeroOpacity > 0.3 ? new DropShadowEffect { BlurRadius = 16, ShadowDepth = 0, Opacity = 0.6 } : null;
        PlayPill.Visibility = s.PlayPill ? Visibility.Visible : Visibility.Collapsed;
        UpdateStyleTitle();

        // Artwork behind the home screen.
        HeroBlur.Radius = s.HeroBlur;
        // Performance mode: no live blur; the artwork is loaded tiny and stretched, which softens it for free.
        HeroImage.Effect = s.HeroBlur > 0 && !Perf.Active && !_heroPreBlurred ? HeroBlur : null;
        HeroImage.Margin = new Thickness(s.HeroBlur > 0 ? -40 : 0);
        HeroScrim.Fill = HeroScrimBrush(s);
        HeroScrim.Visibility = HeroScrim.Fill == null ? Visibility.Collapsed : Visibility.Visible;

        // Footer: a line, a full-width bar, a floating pill, or nothing.
        ApplyFooter(s);

        // One shelf behind all the buttons, sized to them: frosted, solid, outlined or glowing.
        FrostPanel(ButtonDock, s.ButtonDock);
        if (s.ButtonDock) DockLook(s.DockLook);
        if (s.ButtonDock)
        {
            ButtonRow.Margin = new Thickness(0);
            ButtonDock.Padding = new Thickness(0);
            ButtonDock.Width = double.NaN;
            ButtonRow.SizeChanged -= SizeDockToButtons;
            ButtonRow.SizeChanged += SizeDockToButtons;
            SizeDockToButtons(null, null);
        }

        // Gentle animated decoration behind the home screen (stars, radar, leaves...).
        ApplyAmbient(s);

        // Scan lines / grid over everything.
        StyleOverlay.Fill = UiStyles.OverlayBrush(s);
        StyleOverlay.Visibility = StyleOverlay.Fill == null ? Visibility.Collapsed : Visibility.Visible;

        // Glass looks through a heavily blurred wallpaper.
        // A style's own picture (Leonida) stays sharp on the home screen, with a light wash so text stays readable.
        bool picture = s.Wallpaper.Length > 0 && (Settings.Wallpaper.Length == 0 || Settings.Wallpaper == s.Wallpaper);
        bool blur = s.Glass && !picture;
        WallpaperLayer.Effect = blur && !Perf.Active ? new BlurEffect { Radius = 40, RenderingBias = RenderingBias.Performance } : null;
        WallpaperLayer.Margin = new Thickness(blur ? -60 : 0);
        WallpaperScrim.Opacity = picture ? 0.3 : s.Glass ? 0.12 : s.Backdrop != null && string.IsNullOrEmpty(Settings.Wallpaper) ? 0.1 : 0.4;

        // Fetch the artwork again at the size this style needs.
        _heroKey = null;
        if (Settings.HeroBackgrounds) _ = ShowHeroAsync((GameList.SelectedItem as Game)?.Actual);
        else ClearHero();
        ApplyLayout(s);
        UpdateButtonHighlight();
        UpdateLayerCaches();
        if (_dynamicVideo != null) ApplyDynamicBackground(); // keeps its lighter scrim
    }

    /// <summary>The style's row heights, a little taller at the top on 16:10 screens. Row 5 takes what's left.</summary>
    private void ApplyRowHeights()
    {
        var s = UiStyles.Current;
        var rows = (double[])s.Rows.Clone();
        // The game's name beside the row needs room for two lines (name and details), or the details get cut off.
        const double TitleRow = 60;
        if (s.Title == "row" && rows[2] < TitleRow)
        {
            rows[1] -= TitleRow - rows[2];
            rows[2] = TitleRow;
        }
        // 9.1.1: bigger game art (Settings > Game art size) gets a taller row in Classic: the free space at the bottom
        // first, then a little from the top bar. The buttons keep their place, so it grows as far as there's room.
        if (!UiLayouts.Active && UiStyles.ArtScale > 1.001 && s.Layout is not ("hero" or "sidebar"))
        {
            double want = rows[1] * (UiStyles.ArtScale - 1);
            double fixedRows = rows.Where((_, i) => i != 5).Sum() + (_tallLayout ? 24 + (s.Id == "switch" ? 22 : 0) : 0);
            double spare = Math.Max(0, RootGrid.Height - fixedRows - 4);
            double fromSpare = Math.Min(want, spare);
            double fromTop = Math.Clamp(Math.Min(want - fromSpare, rows[0] - 100), 0, want);
            rows[1] += fromSpare + fromTop;
            rows[0] -= fromTop;
        }
        for (int i = 0; i < 7 && i < RootGrid.RowDefinitions.Count; i++)
        {
            if (i == 5) { RootGrid.RowDefinitions[i].Height = new GridLength(1, GridUnitType.Star); continue; }
            double h = rows[i];
            if (_tallLayout && i == 0) h += 24;
            if (_tallLayout && s.Id == "switch" && i is 2 or 4) h += 11;
            RootGrid.RowDefinitions[i].Height = new GridLength(h);
        }
        _rowsNow = rows;
    }

    private double[] _rowsNow = new double[7];
    private double _tileScale = 1;
    private Thickness _rowPad;

    /// <summary>
    /// How big the tiles can be so the selected one, grown and with its ring and glow, still fits inside the games
    /// row. (The row clips anything past its edges, which cut off the bottom of the highlighted tile.) Also works out
    /// the space kept above and below the tiles for that.
    /// </summary>
    private double FitTileScale(UiStyle s)
    {
        double grow = Math.Max(s.SelectGrow, Motion.HighlightGrow > 1 ? 1.08 : 1.0);
        var origin = s.GrowOrigin ?? (grow > 1.1 ? new Point(0.5, 0.92) : new Point(0.5, 0.5));
        double extra = 270 * (grow - 1);
        // How far the ring's glow reaches past the tile. The ring is drawn inside the tile's gap, its glow spreads about
        // its blur radius beyond that, and all of it grows with the tile. (A fixed 18 used to cut the glow off in
        // styles with a strong glow, tiles close together and a big grow: Steam, Waves, Xenon, Grids and others.)
        double glow = s.Glow && !Perf.Active ? (s.Glass ? 20 : 24) : 0;
        double Ring = Math.Max(18, (glow + s.RingThickness - s.TileGap) * grow + 8);
        double top = Math.Max(0, extra * origin.Y + Ring - 48); // the name area above each tile is free room
        double bottom = extra * (1 - origin.Y) + Ring;
        _rowPad = new Thickness(0, top, 0, bottom);
        // The list's own frame has a fixed 1-pixel padding at the top and bottom (whatever its Padding says). Leaving it
        // out made each tile 2 pixels shorter than its 48 + 270, so the bottom of the ring was clipped (Switch and the
        // other styles where the row is filled exactly). Plus a little for rounding on scaled screens.
        const double ListChrome = 2 + 2;
        double needed = top + 318 + bottom + ListChrome;
        double tall = _tallLayout ? 24 : 0;
        double available = s.Layout is "hero" or "sidebar"
            ? RootGrid.Height - _rowsNow.Where((_, i) => i != 5).Sum() - tall // the row along the bottom takes what's left
            : _rowsNow[1];
        return Math.Max(0.3, Math.Min(s.TileScale, available / needed));
    }

    /// <summary>A frosted rounded panel (Frosted style), or hidden.</summary>
    private static void FrostPanel(Border panel, bool on)
    {
        panel.Visibility = on ? Visibility.Visible : Visibility.Collapsed;
        if (!on) return;
        panel.Background = UiStyles.ShelfBrush(UiStyles.Current);
        panel.BorderBrush = UiStyles.RimBrush(UiStyles.Current);
        panel.BorderThickness = new Thickness(1.2);
        panel.Effect = new DropShadowEffect { BlurRadius = 30, ShadowDepth = 8, Opacity = 0.3 };
    }

    /// <summary>A 90s taskbar: battleship grey with a white raised top edge.</summary>
    private static Brush Taskbar()
    {
        var b = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(0, 1), MappingMode = BrushMappingMode.Absolute };
        b.EndPoint = new Point(0, 72);
        b.GradientStops.Add(new GradientStop(Color.FromRgb(0xDF, 0xDF, 0xDF), 0));
        b.GradientStops.Add(new GradientStop(Colors.White, 1.0 / 72));
        b.GradientStops.Add(new GradientStop(Colors.White, 3.0 / 72));
        b.GradientStops.Add(new GradientStop(Color.FromRgb(0xC0, 0xC0, 0xC0), 3.0 / 72));
        b.GradientStops.Add(new GradientStop(Color.FromRgb(0xC0, 0xC0, 0xC0), 1));
        b.Freeze();
        return b;
    }

    private void ApplyFooter(UiStyle s)
    {
        var accent = (Application.Current.Resources["AccentBrush"] as SolidColorBrush)?.Color ?? Colors.White;
        bool lineLike = s.Footer is "line" or "neonline";
        FooterLine.Visibility = lineLike ? Visibility.Visible : Visibility.Collapsed;
        FooterLine.Height = s.Footer == "neonline" ? 2 : 1;
        FooterLine.Effect = null;
        if (s.Footer == "neonline")
        {
            FooterLine.Fill = new SolidColorBrush(accent);
            FooterLine.Effect = Perf.Active ? null : new DropShadowEffect { Color = accent, BlurRadius = 14, ShadowDepth = 0, Opacity = 1 };
        }
        else FooterLine.SetResourceReference(System.Windows.Shapes.Shape.FillProperty, "FgBrush");

        bool floating = s.Footer is "pill" or "outlinepill" or "floatbar";
        FooterGrid.Margin = s.Footer is "bar" or "glassbar" or "taskbar" or "fade" or "accentbar" ? new Thickness(0)
                          : floating ? new Thickness(40, 8, 40, 12) : new Thickness(30, 0, 30, 0);
        FooterGrid.Background = s.Footer switch
        {
            // Dark text on a light style needs a light bar to be read.
            "bar" => Theme.CurrentIsDark ? new SolidColorBrush(Color.FromArgb(0xF2, 0x0A, 0x0D, 0x12)) : new SolidColorBrush(Color.FromArgb(0xF2, 0xEE, 0xEE, 0xEE)),
            "glassbar" => UiStyles.ShelfBrush(s),
            "taskbar" => Taskbar(),
            "accentbar" => new SolidColorBrush(Color.FromArgb(0xE0, accent.R, accent.G, accent.B)),
            "fade" => FadeUp(),
            _ => null
        };

        // The floating panel behind the hints: frosted (pill), an outline, or a solid rounded bar.
        FrostPanel(FooterPill, floating);
        FooterPill.CornerRadius = new CornerRadius(s.Footer == "floatbar" ? 16 : 26);
        if (s.Footer == "outlinepill")
        {
            FooterPill.Background = Brushes.Transparent;
            FooterPill.BorderBrush = new SolidColorBrush(Color.FromArgb(0xB0, accent.R, accent.G, accent.B));
            FooterPill.BorderThickness = new Thickness(2);
            FooterPill.Effect = null;
        }
        else if (s.Footer == "floatbar")
        {
            FooterPill.SetResourceReference(Border.BackgroundProperty, "DialogBrush");
            FooterPill.SetResourceReference(Border.BorderBrushProperty, "PanelStroke");
            FooterPill.BorderThickness = new Thickness(1);
            FooterPill.Effect = Perf.Active ? null : new DropShadowEffect { BlurRadius = 26, ShadowDepth = 6, Opacity = 0.45 };
        }
    }

    /// <summary>Clear at the top of the footer, darkening toward the bottom edge.</summary>
    private static Brush FadeUp()
    {
        var b = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(0, 1) };
        b.GradientStops.Add(new GradientStop(Color.FromArgb(0x00, 0, 0, 0), 0));
        b.GradientStops.Add(new GradientStop(Color.FromArgb(0xA0, 0, 0, 0), 0.7));
        b.GradientStops.Add(new GradientStop(Color.FromArgb(0xD0, 0, 0, 0), 1));
        b.Freeze();
        return b;
    }

    private void DockLook(string look)
    {
        var accent = (Application.Current.Resources["AccentBrush"] as SolidColorBrush)?.Color ?? Colors.White;
        ButtonDock.CornerRadius = new CornerRadius(look is "bevel" ? 4 : look is "sticker" ? 22 : look is "underline" ? 0 : 50);
        switch (look)
        {
            case "smoke":
                ButtonDock.Background = new SolidColorBrush(Color.FromArgb(0xA8, 0x0C, 0x0E, 0x14));
                ButtonDock.BorderBrush = new SolidColorBrush(Color.FromArgb(0x40, 0xFF, 0xFF, 0xFF));
                ButtonDock.BorderThickness = new Thickness(1);
                ButtonDock.Effect = Perf.Active ? null : new DropShadowEffect { BlurRadius = 28, ShadowDepth = 6, Opacity = 0.45 };
                break;
            case "gradient":
            {
                var fade = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(1, 1) };
                fade.GradientStops.Add(new GradientStop(Color.FromArgb(0xC0, accent.R, accent.G, accent.B), 0));
                fade.GradientStops.Add(new GradientStop(Color.FromArgb(0x30, accent.R, accent.G, accent.B), 1));
                ButtonDock.Background = fade;
                ButtonDock.BorderBrush = new SolidColorBrush(Color.FromArgb(0x60, 0xFF, 0xFF, 0xFF));
                ButtonDock.BorderThickness = new Thickness(1);
                ButtonDock.Effect = Perf.Active ? null : new DropShadowEffect { Color = accent, BlurRadius = 24, ShadowDepth = 4, Opacity = 0.4 };
                break;
            }
            case "bevel":
                ButtonDock.Background = new SolidColorBrush(Color.FromRgb(0xC0, 0xC0, 0xC0));
                ButtonDock.BorderBrush = new LinearGradientBrush(Colors.White, Color.FromRgb(0x40, 0x40, 0x40), 45);
                ButtonDock.BorderThickness = new Thickness(3);
                ButtonDock.Effect = null;
                break;
            case "underline":
                ButtonDock.Background = Brushes.Transparent;
                ButtonDock.BorderBrush = new SolidColorBrush(accent);
                ButtonDock.BorderThickness = new Thickness(0, 0, 0, 4);
                ButtonDock.Effect = null;
                break;
            case "sticker":
                ButtonDock.Background = new SolidColorBrush(Color.FromRgb(0xFB, 0xF7, 0xEE));
                ButtonDock.BorderBrush = new SolidColorBrush(Color.FromRgb(0x1A, 0x1A, 0x1A));
                ButtonDock.BorderThickness = new Thickness(2.5);
                ButtonDock.Effect = Perf.Active ? null : new DropShadowEffect { BlurRadius = 0, ShadowDepth = 7, Direction = 315, Opacity = 0.9, Color = Colors.Black };
                break;
            case "solid":
                ButtonDock.SetResourceReference(Border.BackgroundProperty, "DialogBrush");
                ButtonDock.SetResourceReference(Border.BorderBrushProperty, "PanelStroke");
                ButtonDock.BorderThickness = new Thickness(1);
                ButtonDock.Effect = Perf.Active ? null : new DropShadowEffect { BlurRadius = 24, ShadowDepth = 6, Opacity = 0.35 };
                break;
            case "outline":
                ButtonDock.Background = Brushes.Transparent;
                ButtonDock.BorderBrush = new SolidColorBrush(Color.FromArgb(0x90, accent.R, accent.G, accent.B));
                ButtonDock.BorderThickness = new Thickness(2);
                ButtonDock.Effect = null;
                break;
            case "glow":
                ButtonDock.Background = new SolidColorBrush(Color.FromArgb(0xB0, 0x08, 0x08, 0x10));
                ButtonDock.BorderBrush = new SolidColorBrush(accent);
                ButtonDock.BorderThickness = new Thickness(1.5);
                ButtonDock.Effect = Perf.Active ? null : new DropShadowEffect { Color = accent, BlurRadius = 26, ShadowDepth = 0, Opacity = 0.75 };
                break;
            // glass: FrostPanel already did it
        }
    }

    private void SizeDockToButtons(object? sender, SizeChangedEventArgs? e)
    {
        if (!UiStyles.Current.ButtonDock) return;
        double k = ButtonRow.LayoutTransform is ScaleTransform t ? t.ScaleX : 1;
        // Sized to the buttons themselves, not to the row they sit in: the row is often much taller than the buttons
        // (the shelf came out far too tall in some styles and ran off the bottom of its row).
        double width = 0, tallest = 0;
        foreach (UIElement child in ButtonRow.Children)
        {
            if (child.Visibility == Visibility.Collapsed) continue;
            child.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            var m = (child as FrameworkElement)?.Margin ?? new Thickness();
            width += child.DesiredSize.Width;
            tallest = Math.Max(tallest, child.DesiredSize.Height - m.Top - m.Bottom);
        }
        if (width <= 0 || tallest <= 0) return;
        ButtonDock.Width = width * k + 28;
        // A little taller below than above, so the dot under the current view (Home, Favorites, Apps) sits inside it.
        double rowHeight = Grid.GetRow(ButtonRow) < RootGrid.RowDefinitions.Count ? RootGrid.RowDefinitions[Grid.GetRow(ButtonRow)].ActualHeight : 0;
        double height = tallest * k + 26;
        if (rowHeight > 0) height = Math.Min(height, rowHeight + 6);
        ButtonDock.Height = height;
        ButtonDock.Margin = new Thickness(0, 6, 0, 0);
    }

    private static Brush? HeroScrimBrush(UiStyle s)
    {
        var bg = (Application.Current.Resources["BgBrush"] as SolidColorBrush)?.Color ?? Colors.Black;
        Color A(byte alpha) => Color.FromArgb(alpha, bg.R, bg.G, bg.B);
        switch (s.HeroScrim)
        {
            case "bottom":
            {
                var brush = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(0, 1) };
                brush.GradientStops.Add(new GradientStop(A(0x40), 0));
                brush.GradientStops.Add(new GradientStop(A(0x00), 0.22));
                brush.GradientStops.Add(new GradientStop(A(0x10), 0.45));
                brush.GradientStops.Add(new GradientStop(A(0xC8), 0.8));
                brush.GradientStops.Add(new GradientStop(A(0xF2), 1));
                return brush;
            }
            case "left":
            {
                var brush = new LinearGradientBrush { StartPoint = new Point(0, 0.3), EndPoint = new Point(1, 0.7) };
                brush.GradientStops.Add(new GradientStop(A(0xD8), 0));
                brush.GradientStops.Add(new GradientStop(A(0x70), 0.38));
                brush.GradientStops.Add(new GradientStop(A(0x00), 0.7));
                return brush;
            }
            default:
                return null;
        }
    }

    /// <summary>The big title (PlayStation) or the line beside the row (Steam): the highlighted game's name and details.</summary>
    private void UpdateStyleTitle()
    {
        if (StylePanel.Visibility != Visibility.Visible) return;
        var game = GameList.SelectedItem as Game;
        StyleTitle.Text = game?.Name ?? "";
        FitTitleToRoom(); // Cinema: a long name shrinks to fit beside the buttons
        _ = ShowStyleLogoAsync(game);
        StyleInfo.Text = InfoText.Text;
        PlayPill.Visibility = UiStyles.Current.PlayPill && game != null && !game.IsActionTile ? Visibility.Visible : Visibility.Collapsed;
        if (PlayPill.Child is TextBlock label) label.Text = game?.IsRunning == true || game?.Actual.IsSuspended == true ? "Resume" : game?.IsGame == true ? "Play Game" : "Open"; // 9.4.3: suspended too
        UpdateLayoutDetails();
    }

    private readonly Dictionary<string, ImageSource?> _logoCache = new();

    /// <summary>A game's logo from SteamGridDB (null if it has none), fetched once and kept.</summary>
    internal async Task<ImageSource?> LogoAsync(Game actual)
    {
        if (_logoCache.TryGetValue(actual.Key, out var known)) return known;
        ImageSource? logo;
        try
        {
            logo = await Task.Run(async () =>
            {
                using var client = new SteamGridDbClient(Settings.SteamGridDbApiKey);
                var path = await client.GetLogoAsync(actual, CancellationToken.None);
                return path == null ? null : (ImageSource?)ImageLoader.FromFile(path, 900);
            });
        }
        catch (Exception) { logo = null; }
        _logoCache[actual.Key] = logo;
        return logo;
    }

    /// <summary>
    /// 9.0.35: Settings > Themes > "Game logos instead of names": the highlighted tile's name (Classic), the big title and
    /// the card layouts' names show the game's logo; turned off, the names come back.
    /// </summary>
    public void ApplyGameLogos()
    {
        foreach (var g in _view) g.TitleLogo = null;
        _logoKey = null;
        UpdateStyleTitle();
        _ = UpdateTileLogoAsync();
    }

    /// <summary>The logo over the highlighted tile in place of its name (only the highlighted tile shows its name).</summary>
    private async Task UpdateTileLogoAsync()
    {
        if (!UiLayouts.TileLogos || GameList.SelectedItem is not Game item || !item.Actual.IsGame) return;
        var logo = await LogoAsync(item.Actual);
        if (UiLayouts.TileLogos && ReferenceEquals(GameList.SelectedItem, item)) item.TitleLogo = logo;
    }
    private string? _logoKey;

    /// <summary>After a tall grid, hero or logo was picked for a game: shows the new one wherever it is on screen.</summary>
    public void RefreshArt(Game item, string kind)
    {
        var selected = GameList.SelectedItem as Game;
        switch (kind)
        {
            case "heroes":
                _heroKey = null;
                if (selected != null) _ = ShowHeroAsync(selected.Actual);
                break;
            case "headers":
                // The wide art on home tiles (Rectangle) and in the library's Rectangle view.
                foreach (var g in _view.Where(g => g.Actual.Key == item.Key).Append(item).Append(item.Actual).Distinct())
                {
                    g.HeaderCover = null;
                    g.HeaderTried = false;
                }
                Screens.LibraryScreen.ForgetArt();
                StartPortraits();
                break;
            case "logos":
                _logoCache.Remove(item.Key);
                _logoKey = null;
                _ = ShowStyleLogoAsync(selected);
                break;
            default:
                foreach (var g in _view.Where(g => g.Actual.Key == item.Key).Append(item).Distinct())
                {
                    g.PortraitCover = null;
                    g.PortraitTried = false;
                }
                StartPortraits();
                break;
        }
        ArtChanged(item.Actual);
    }

    /// <summary>
    /// One of a game's pictures was changed in its options: everything that keeps a copy of the old one drops it and
    /// shows the new one now (the artwork behind Home in every layout, the "continue where you left off" banner, the
    /// library's pictures, the Game Bar widget's game card), instead of at the next start.
    /// </summary>
    /// <summary>The banner's pictures again, after one that's still being looked for has finished (it would be the old one).</summary>
    private async Task ReloadContinueArtAsync(Game tile)
    {
        for (int i = 0; i < 40 && tile.ContinueArtLoading; i++) await Task.Delay(250);
        if (!ReferenceEquals(tile, _continueTile)) return;
        tile.ContinueHasHero = false;
        tile.ContinueHeroTried = false;
        await LoadContinueArtAsync(tile);
    }

    private void ArtChanged(Game game)
    {
        string key = game.Key;
        _uiArtCache.Remove(key);
        _logoCache.Remove(key);
        _widgetArt.Remove(key);
        Screens.LibraryScreen.ForgetArt();
        foreach (var g in _view.Where(g => g.Actual.Key == key).Append(game).Distinct().ToList())
        {
            if (ReferenceEquals(g, _continueTile)) continue;
            g.HeaderCover = null; g.HeaderTried = false;
            g.PortraitCover = null; g.PortraitTried = false;
        }
        StartPortraits();
        // The banner: the game's new cover stands in, and its wide picture is looked for again.
        if (_continueTile is { Target: { } target } tile && target.Key == key)
        {
            tile.Cover = target.Cover;
            tile.ContinueHasHero = false;
            tile.ContinueHeroTried = false;
            tile.ContinueLogo = null; // a new logo is looked for too (the old one used to stay once it was there)
            if (!_lean) _ = ReloadContinueArtAsync(tile);
        }
        if (GameList.SelectedItem is Game selected && selected.Actual.Key == key)
        {
            _heroKey = null;
            if (Settings.HeroBackgrounds) _ = ShowHeroAsync(selected.Actual);
            _uiArtKey = null;
            RefreshUiArt();
            _logoKey = null;
            _ = ShowStyleLogoAsync(selected);
        }
    }

    /// <summary>Cinema: the game's logo (from SteamGridDB) in place of its name. The name shows until it arrives, or if there is none.</summary>
    private async Task ShowStyleLogoAsync(Game? game)
    {
        var actual = game?.Actual;
        if (!(UiStyles.Current.TitleLogo || UiLayouts.LogosOn(Settings)) || actual == null || !actual.IsGame) // Console Home and Settings > Themes: the logo
        {
            _logoKey = null;
            StyleLogo.Visibility = Visibility.Collapsed;
            StyleTitle.Visibility = Visibility.Visible;
            return;
        }
        string key = actual.Key;
        if (key == _logoKey) return;
        _logoKey = key;

        if (!_logoCache.TryGetValue(key, out var logo))
        {
            StyleLogo.Visibility = Visibility.Collapsed;
            StyleTitle.Visibility = Visibility.Visible;
            logo = await LogoAsync(actual);
            if (_logoKey != key) return; // the highlight moved on meanwhile
        }

        logo = TrimmedLogo(key, logo);
        StyleLogo.Source = logo;
        SizeLogo(logo);
        StyleLogo.Visibility = logo != null ? Visibility.Visible : Visibility.Collapsed;
        StyleTitle.Visibility = logo != null ? Visibility.Collapsed : Visibility.Visible;
        if (logo != null && !Theme.ReduceMotion)
            StyleLogo.BeginAnimation(OpacityProperty, new System.Windows.Media.Animation.DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(350)));
    }

    private readonly Dictionary<string, ImageSource?> _trimmedLogos = new();

    /// <summary>
    /// 9.2.6: the logo with its empty (see-through) border cut away, so every logo is sized by what's actually drawn.
    /// Some logo files carry a wide clear margin, which made them look much smaller than others.
    /// </summary>
    private ImageSource? TrimmedLogo(string key, ImageSource? logo)
    {
        if (logo is not BitmapSource bmp) return logo;
        if (_trimmedLogos.TryGetValue(key, out var done) && done != null) return done;
        ImageSource result = logo;
        try
        {
            var src = bmp.Format == PixelFormats.Bgra32 || bmp.Format == PixelFormats.Pbgra32 ? bmp : new FormatConvertedBitmap(bmp, PixelFormats.Bgra32, null, 0);
            int w = src.PixelWidth, h = src.PixelHeight, stride = w * 4;
            var px = new byte[stride * h];
            src.CopyPixels(px, stride, 0);
            int left = w, right = -1, top = h, bottom = -1;
            for (int y = 0; y < h; y++)
            {
                int row = y * stride;
                for (int x = 0; x < w; x++)
                    if (px[row + x * 4 + 3] > 24)
                    {
                        if (x < left) left = x;
                        if (x > right) right = x;
                        if (y < top) top = y;
                        if (y > bottom) bottom = y;
                    }
            }
            if (right >= left && bottom >= top && (left > 2 || top > 2 || right < w - 3 || bottom < h - 3))
            {
                var crop = new CroppedBitmap(bmp, new Int32Rect(left, top, right - left + 1, bottom - top + 1));
                crop.Freeze();
                result = crop;
            }
        }
        catch (Exception) { result = logo; }
        _trimmedLogos[key] = result;
        return result;
    }

    /// <summary>
    /// 9.2.6: every game's logo takes up about the same room on Home. A wide, flat logo and a tall, stacked one used to
    /// fill the box their own way (one by its width, the other by its height), so some looked twice the size of others.
    /// Now each gets the same area, shaped to its own proportions, inside the layout's largest width and height.
    /// </summary>
    private void SizeLogo(ImageSource? logo)
    {
        if (logo == null || logo.Width <= 0 || logo.Height <= 0) { StyleLogo.ClearValue(WidthProperty); StyleLogo.ClearValue(HeightProperty); return; }
        double maxW = double.IsInfinity(StyleLogo.MaxWidth) ? 560 : StyleLogo.MaxWidth;
        double maxH = double.IsInfinity(StyleLogo.MaxHeight) ? 150 : StyleLogo.MaxHeight;
        double aspect = logo.Width / logo.Height;
        double area = maxH * maxH * 2.4 * 0.78; // a logo about 2.4 times as wide as tall fills most of the height
        double h = Math.Sqrt(area / aspect), w = h * aspect;
        double fit = Math.Min(1, Math.Min(maxW / w, maxH / h));
        StyleLogo.Width = Math.Round(w * fit);
        StyleLogo.Height = Math.Round(h * fit);
    }

    /// <param name="keepMusic">Leaves the menu music as it is.</param>
    /// <param name="preview">A style gallery preview: its music plays too (even with style matching off, 8.5.99), but its lock screen isn't set.</param>
    public void UseStyle(UiStyle style, bool keepMusic = false, bool preview = false)
    {
        var s = Settings;
        // Only with the Classic layout (the style schedule, the gallery and everything else included): see UiLayouts.StylesLocked.
        if (UiLayouts.StylesLocked && !string.Equals(style.Id, s.UiStyle, StringComparison.OrdinalIgnoreCase)) return;
        var leaving = UiStyles.Find(s.UiStyle);
        s.UiStyle = style.Id;
        Labs.StyleChanged(style.Id); // cover and tile effects kept to some styles (8.5.81)
        if (CoverStyles.On) Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Loaded, new Action(ApplyCoverStyle)); // the new style's corners and colors
        // 10.8.3: the Switch style starts out with the game's artwork behind the home row, like the others (it used to
        // turn it off). A live wallpaper or a wallpaper still takes its place, below.
        if ((style.Id == "switch") != (leaving.Id == "switch")) s.HeroBackgrounds = true;
        s.DarkTheme = Theme.ShouldBeDark(s); // each style other than Switch has its own light or dark
        // 9.2.6: a style with a live wallpaper starts it with Light blur (it can be changed on the Moving background page).
        if (style.Moving.Length > 0) s.DynamicBlur = StyleBlur;
        // A style of your own always brings everything you chose for it.
        var mine = s.CustomStyles.FirstOrDefault(c => c.Id == style.Id);
        if (mine != null) MyStyles.ApplyExtras(s, mine);
        else if (s.StyleMatching || MyStyles.IsCustom(leaving.Id))
        {
            // Its own sound for moving around (most ready-made styles use one set for everything), and how its selected game stands out.
            s.NavSoundSet = style.NavSounds ?? "";
            if (style.TileAnimation != null) s.TileHighlight = style.TileAnimation;
            else if (leaving.TileAnimation != null && s.TileHighlight == leaving.TileAnimation) s.TileHighlight = "pulse";
            // Switch's own highlight is the Switch 2 gradient; leaving Switch with it unchanged goes back to the new style's own ring.
            if (style.Id == "switch") { s.HighlightEffect = HighlightEffects.SwitchEffect; s.HighlightColors = HighlightEffects.SwitchColors; }
            else if (leaving.Id == "switch" && HighlightEffects.IsSwitchDefault(s)) { s.HighlightEffect = ""; s.HighlightColors = "palette:accent"; }
        }
        if (s.StyleMatching || mine != null)
        {
            // Its button pictures (the pixel styles bring pixel-art buttons); leaving such a style goes back to plain.
            // 10.6.3: "oem" (Republic of Gamers) only where the handheld has its own set; elsewhere yours stay.
            if (style.Glyphs != null && (style.Glyphs != "oem" || OemGlyphs.Available)) s.GlyphLook = style.Glyphs;
            else if (leaving.Glyphs is { } left && left != "oem" && s.GlyphLook == left) s.GlyphLook = OemGlyphs.Available ? "oem" : "text"; // 9.4.1: the handheld's own, on one
            // 10.6.3: its startup animation (Republic of Gamers: Armoury Crate's, where that video is); leaving puts the usual one back.
            if (style.Intro != null && BootAnimations.Any(b => b.Id == style.Intro)) s.BootAnimation = style.Intro;
            else if (leaving.Intro != null && style.Intro == null && s.BootAnimation == leaving.Intro) s.BootAnimation = "logo";
            Hints.SetLook(s.GlyphLook);
            s.AccentColor = "";             // the style's own highlight color
            s.ThemePalette = style.Id == "switch" ? "steel" : ""; // and its own colors (Switch's own is the Steel color theme)
            s.Wallpaper = style.Wallpaper;  // its picture, gradient or none (its own backdrop shows then)
            // Its own theme (light, dark or OLED) comes with it automatically (Theme.EffectiveMode); your choice for
            // Switch is kept for when you go back to it.
            s.SoundSet = style.Sounds;
            if (!keepMusic) s.MenuMusic = style.Music;
            UiSound.Configure(s);
            if (style.LaunchChime != null)
            {
                s.LaunchChime = style.LaunchChime;
                UiSound.SetLaunchChime(s.LaunchChime, s.LaunchChimeFile);
            }
            UseDynamicBackground(style.Moving);
        }
        else if (style.Wallpaper.Length > 0) s.Wallpaper = style.Wallpaper; // a style built around its own picture
        // A preview lets you hear the style's own music either way (the gallery puts yours back unless you take it with the style).
        if (preview && !keepMusic && !(s.StyleMatching || mine != null)) s.MenuMusic = style.Music;
        // 9.1.21: a style with its own live wallpaper always brings it (style matching or not), and the game artwork
        // behind Home goes off so the wallpaper is what you see.
        if (style.Moving.Length > 0)
        {
            if (s.DynamicBackground != style.Moving) UseDynamicBackground(style.Moving);
            s.HeroBackgrounds = false;
        }
        // Styles built around the game's artwork show it, unless a moving background has taken its place.
        else if (style.WantsHero && s.DynamicBackground.Length == 0) s.HeroBackgrounds = true;
        // 9.3.0: a style that brings a wallpaper (and no live wallpaper of its own): the wallpaper is what you see, so the
        // live wallpaper and the game artwork behind the home row go off.
        if (s.Wallpaper.Length > 0 && style.Moving.Length == 0)
        {
            if (s.DynamicBackground.Length > 0) UseDynamicBackground("");
            s.HeroBackgrounds = false;
        }
        s.Save();
        ApplyLook();
        // Animations, button pictures and music the style may have changed take effect now, not at the next start.
        ApplySettings();
        if (mine != null && !keepMusic && !preview) _ = ApplyStyleLockScreenAsync(mine); // not for a gallery preview
    }

    /// <summary>
    /// The style gallery put every setting back after previews (8.5.92): the sounds, button pictures, moving background,
    /// look and settings follow, and the experiments that changed with the styles (kept to one style) catch up.
    /// </summary>
    public void ReapplyAfterPreview(IEnumerable<string> labsChanged)
    {
        var s = Settings;
        UiSound.Configure(s);
        UiSound.SetLaunchChime(s.LaunchChime, s.LaunchChimeFile);
        Hints.SetLook(s.GlyphLook);
        ApplyDynamicBackground();
        ApplyLook();
        ApplySettings();
        foreach (var id in labsChanged) Labs.Refire(id);
        if (CoverStyles.On) Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Loaded, new Action(ApplyCoverStyle));
    }

    /// <summary>Puts a style's lock screen picture on the Windows lock screen, if it has one.</summary>
    private async Task ApplyStyleLockScreenAsync(CustomStyle style)
    {
        if (MyStyles.LockScreenFile(style) is not { } file) return;
        if (!await Screens.LockScreenScreen.SetQuietlyAsync(file, Settings))
            ShowToast("Themes", "Lock screen not changed", "Windows didn't allow it. Settings > Windows lock screen can set it with permission.", "", "info", remember: false);
    }

    private void PlayPill_Click(object sender, MouseButtonEventArgs e)
    {
        if (GameList.SelectedItem is Game game) _ = ActivateAsync(game);
    }
}
