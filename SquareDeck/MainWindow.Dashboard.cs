using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Shapes;
using SquareDeck.Services;

namespace SquareDeck;

/// <summary>
/// 10.5.0, the "Dashboard" UI layout: tall covers standing on a curved floor of dark frosted glass. The highlighted one is large at the
/// left with a white glow; the ones after it stand in a line going away to the right, each smaller and narrower than
/// the one before. Moving along brings the next cover forward and sends the old one off to the left.
/// As in Katana, the games row is still there, hidden, and the covers follow its highlight; only the covers around the
/// highlighted game exist at a time.
/// </summary>
public partial class MainWindow
{
    private sealed class DashTile
    {
        public Game Item = null!;
        public Grid Root = null!;
        public ScaleTransform Size = null!;
        public Border Glow = null!, Edge = null!;
    }

    private const double DashWide = 184, DashTall = 288;  // the highlighted cover
    private const double DashLeft = 62, DashLine = 361;   // its left edge; the line every cover is centered on
    private const double DashFloor = 386;                 // the top of the floor

    private Canvas? _dash;
    private TextBlock? _dashName, _dashInfo;
    private Rectangle? _dashTint;

    /// <summary>The floor takes the style's background color: see-through at its far edge, nearly solid by the footer.</summary>
    private void TintDashFloor(Color bg)
    {
        if (_dashTint == null) return;
        Color C(byte a, double k) => Color.FromArgb(a, (byte)(bg.R * k + 6), (byte)(bg.G * k + 6), (byte)(bg.B * k + 9));
        var tint = new LinearGradientBrush { StartPoint = new Point(0, DashFloor / 720), EndPoint = new Point(0, 0.9) };
        tint.GradientStops.Add(new GradientStop(C(0x70, 0.9), 0));
        tint.GradientStops.Add(new GradientStop(C(0xB0, 0.75), 0.3));
        tint.GradientStops.Add(new GradientStop(C(0xF2, 0.5), 1));
        _dashTint.Fill = tint;
    }
    private readonly Dictionary<Game, DashTile> _dashTiles = new();
    private int _dashAt = -1;

    private void EnsureDashboard()
    {
        if (_dash != null) return;
        _dash = new Canvas { ClipToBounds = true, Visibility = Visibility.Collapsed, Background = Brushes.Transparent };
        Place(_dash, 0, 6);
        RootGrid.Children.Insert(RootGrid.Children.IndexOf(_uiDecor!) + 1, _dash);
        _dash.MouseWheel += (_, e) =>
        {
            e.Handled = true;
            if (_screens.Count > 0) return;
            SetButtonIndex(-1);
            MoveSelection(e.Delta < 0 ? +1 : -1);
        };

        // The floor: the top of a very wide ellipse, as dark frosted glass: the wallpaper again, blurred, under the
        // style's own background color (it was white, which fought with every style). Very wide, and highest right of
        // the middle: nearly level, a little lower at the left, so every cover's foot is on it.
        var shape = new EllipseGeometry(new Point(780, DashFloor + 450), 2600, 450);
        var floor = new Grid { Width = 1280, Height = 720, Clip = shape, IsHitTestVisible = false };
        if (!Perf.Active)
        {
            var frosted = new Rectangle { Margin = new Thickness(-40), Effect = new BlurEffect { Radius = 38, KernelType = KernelType.Gaussian, RenderingBias = RenderingBias.Performance } };
            frosted.SetBinding(Shape.FillProperty, new Binding(nameof(Shape.Fill)) { Source = WallpaperLayer, Mode = BindingMode.OneWay });
            floor.Children.Add(frosted);
        }
        _dashTint = new Rectangle();
        floor.Children.Add(_dashTint);
        _dash.Children.Add(floor);
        // A thin bright line along the floor's edge, where the light catches it.
        _dash.Children.Add(new System.Windows.Shapes.Path { Data = shape, Stroke = new SolidColorBrush(Color.FromArgb(0x48, 0xFF, 0xFF, 0xFF)), StrokeThickness = 1.5, IsHitTestVisible = false });

        // The highlighted game's name and details, on the floor under its cover.
        _dashName = new TextBlock { FontSize = 24, FontWeight = FontWeights.Bold,
                                    MaxWidth = 560, TextTrimming = TextTrimming.CharacterEllipsis, IsHitTestVisible = false };
        Loc.SetKeep(_dashName, true);
        _dashInfo = new TextBlock { FontSize = 14, MaxWidth = 560,
                                    TextTrimming = TextTrimming.CharacterEllipsis, IsHitTestVisible = false };
        _dashName.SetResourceReference(TextBlock.ForegroundProperty, "FgBrush");
        _dashInfo.SetResourceReference(TextBlock.ForegroundProperty, "SubtleBrush");
        Canvas.SetLeft(_dashName, DashLeft + 2);
        Canvas.SetTop(_dashName, DashLine + DashTall / 2 + 62);
        Canvas.SetLeft(_dashInfo, DashLeft + 3);
        Canvas.SetTop(_dashInfo, DashLine + DashTall / 2 + 94);
        Panel.SetZIndex(_dashName, 5000);
        Panel.SetZIndex(_dashInfo, 5000);
        _dash.Children.Add(_dashName);
        _dash.Children.Add(_dashInfo);
    }

    private void HideDashboard()
    {
        if (_dash == null) return;
        _dash.Visibility = Visibility.Collapsed;
        foreach (var tile in _dashTiles.Values) _dash.Children.Remove(tile.Root);
        _dashTiles.Clear();
        _dashAt = -1;
    }

    /// <summary>
    /// Where a cover stands, <paramref name="d"/> places after the highlighted one (0 is the highlighted one, negative
    /// ones have been passed and wait off the left edge): its left edge, its width and its height.
    /// </summary>
    private static (double Left, double Wide, double Tall) DashSlot(int d)
    {
        if (d < 0) return (-DashWide - 40 - 70 * (-d - 1), DashWide, DashTall);
        if (d == 0) return (DashLeft, DashWide, DashTall);
        // Going away: each is a little shorter, and narrower still (turned away from you), and they close up.
        double left = 295, wide = 157;
        for (int i = 1; i < d; i++)
        {
            left += wide + (i == 1 ? 22 : 2);
            wide *= 0.885;
        }
        return (left, wide, DashTall / (1 + 0.156 * d));
    }

    private void DashboardSync(bool animate = true)
    {
        if (_uiApplied != "dashboard2" || _dash == null) return;
        int count = _view.Count, selected = GameList.SelectedIndex;
        if (count == 0 || selected < 0)
        {
            foreach (var old in _dashTiles.Values) _dash.Children.Remove(old.Root);
            _dashTiles.Clear();
            _dashAt = -1;
            _dashName!.Text = _dashInfo!.Text = "";
            return;
        }
        bool move = animate && _dashAt >= 0 && Math.Abs(selected - _dashAt) <= 4 && !Theme.ReduceMotion && !Perf.Active;
        int from = Math.Max(0, selected - 2), to = Math.Min(count - 1, selected + 14);
        var keep = new HashSet<Game>();
        for (int i = from; i <= to; i++)
        {
            var item = _view[i];
            if (!keep.Add(item)) continue;
            bool made = !_dashTiles.TryGetValue(item, out var tile);
            if (made)
            {
                tile = MakeDashTile(item);
                _dashTiles[item] = tile;
                _dash.Children.Add(tile.Root);
            }
            int d = i - selected;
            if (made) PlaceDashTile(tile!, move ? i - _dashAt : d, false); // comes in from where it was
            PlaceDashTile(tile!, d, move);
            Panel.SetZIndex(tile!.Root, d == 0 ? 2000 : 1000 - Math.Abs(d));
        }
        foreach (var gone in _dashTiles.Keys.Where(k => !keep.Contains(k)).ToList())
        {
            _dash.Children.Remove(_dashTiles[gone].Root);
            _dashTiles.Remove(gone);
        }
        _dashAt = selected;
        var now = _view[selected];
        _dashName!.Text = now.Name;
        _dashInfo!.Text = now.InfoLine ?? "";
    }

    private static void PlaceDashTile(DashTile tile, int d, bool animate)
    {
        var (left, wide, tall) = DashSlot(d);
        double top = DashLine - tall / 2, sx = wide / DashWide, sy = tall / DashTall;
        double see = d < 0 ? 0 : 1; // solid all the way along (faded ones let the floor show through them)
        void Go(IAnimatable on, DependencyProperty what, double to)
        {
            if (animate) on.BeginAnimation(what, new DoubleAnimation(to, TimeSpan.FromMilliseconds(340)) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } });
            else { on.BeginAnimation(what, null); ((DependencyObject)on).SetValue(what, to); }
        }
        Go(tile.Root, Canvas.LeftProperty, left);
        Go(tile.Root, Canvas.TopProperty, top);
        Go(tile.Size, ScaleTransform.ScaleXProperty, sx);
        Go(tile.Size, ScaleTransform.ScaleYProperty, sy);
        Go(tile.Root, OpacityProperty, see);
        Go(tile.Glow, OpacityProperty, d == 0 ? 1 : 0);
        Go(tile.Edge, OpacityProperty, d == 0 ? 1 : 0);
    }

    private DashTile MakeDashTile(Game item)
    {
        var tile = new DashTile { Item = item, Size = new ScaleTransform(1, 1) };
        tile.Root = new Grid { Width = DashWide, Height = DashTall, RenderTransform = tile.Size, Cursor = Cursors.Hand, Background = Brushes.Transparent };
        // The white glow around the highlighted cover.
        // Where it stands: a soft shadow on the floor under its foot.
        var ground = new RadialGradientBrush();
        ground.GradientStops.Add(new GradientStop(Color.FromArgb(0x70, 0, 0, 0), 0));
        ground.GradientStops.Add(new GradientStop(Color.FromArgb(0x30, 0, 0, 0), 0.6));
        ground.GradientStops.Add(new GradientStop(Color.FromArgb(0x00, 0, 0, 0), 1));
        tile.Root.Children.Add(new Ellipse { Height = 26, Margin = new Thickness(-16, 0, -16, -13), VerticalAlignment = VerticalAlignment.Bottom, Fill = ground, IsHitTestVisible = false });
        tile.Glow = new Border { Background = Brushes.White, CornerRadius = new CornerRadius(5), Opacity = 0, IsHitTestVisible = false,
                                 Effect = new DropShadowEffect { Color = Colors.White, BlurRadius = 34, ShadowDepth = 0, Opacity = 1 } };
        tile.Root.Children.Add(tile.Glow);

        var face = new Border { CornerRadius = new CornerRadius(4), Background = new SolidColorBrush(Color.FromRgb(0x24, 0x27, 0x30)),
                                Effect = new DropShadowEffect { BlurRadius = 12, ShadowDepth = 3, Direction = 270, Opacity = 0.35 } };
        tile.Root.Children.Add(face);
        Binding From(string path) => new(path) { Source = item, Mode = BindingMode.OneWay };

        if (item.IsActionTile)
        {
            // "Game library" and the like: its symbol and its name.
            var words = new StackPanel { VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center };
            words.Children.Add(new TextBlock { Text = item.TileGlyph, FontFamily = Ui.IconFont, FontSize = 48, Foreground = Brushes.White, HorizontalAlignment = HorizontalAlignment.Center });
            words.Children.Add(new TextBlock { Text = item.Name, FontSize = 17, FontWeight = FontWeights.SemiBold, Foreground = Brushes.White, TextWrapping = TextWrapping.Wrap,
                                               TextAlignment = TextAlignment.Center, Margin = new Thickness(12, 14, 12, 0) });
            tile.Root.Children.Add(words);
        }
        else if (item.UsesIcon)
        {
            // An app: its icon on its own color.
            var wash = new Border { CornerRadius = new CornerRadius(4) };
            wash.SetBinding(Border.BackgroundProperty, From(nameof(Game.TileBackground)));
            var icon = new Image { Width = 104, Height = 104, Stretch = Stretch.Uniform };
            icon.SetBinding(Image.SourceProperty, From(nameof(Game.Cover)));
            tile.Root.Children.Add(wash);
            tile.Root.Children.Add(icon);
        }
        else
        {
            // Its name until its cover has loaded; then the cover, tall when there is a tall one.
            var name = new TextBlock { Text = item.Name, FontSize = 18, FontWeight = FontWeights.SemiBold, Foreground = Brushes.White, TextWrapping = TextWrapping.Wrap,
                                       TextAlignment = TextAlignment.Center, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(14) };
            Loc.SetKeep(name, true);
            tile.Root.Children.Add(name);
            var picture = new ImageBrush { Stretch = Stretch.UniformToFill };
            BindingOperations.SetBinding(picture, ImageBrush.ImageSourceProperty, From(nameof(Game.TileImage)));
            tile.Root.Children.Add(new Border { CornerRadius = new CornerRadius(4), Background = picture });

            // Its reflection in the floor: the foot of the cover upside down, fading away.
            var mirrored = new ImageBrush { Stretch = Stretch.UniformToFill, AlignmentY = AlignmentY.Bottom, RelativeTransform = new ScaleTransform(1, -1, 0.5, 0.5) };
            BindingOperations.SetBinding(mirrored, ImageBrush.ImageSourceProperty, From(nameof(Game.TileImage)));
            var fade = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(0, 1) };
            fade.GradientStops.Add(new GradientStop(Color.FromArgb(0x66, 0, 0, 0), 0));
            fade.GradientStops.Add(new GradientStop(Color.FromArgb(0x00, 0, 0, 0), 0.85));
            tile.Root.Children.Insert(0, new Border { Height = 96, Margin = new Thickness(0, 0, 0, -98), VerticalAlignment = VerticalAlignment.Bottom, Background = mirrored,
                                                    OpacityMask = fade, IsHitTestVisible = false });
        }
        tile.Edge = new Border { CornerRadius = new CornerRadius(4), BorderBrush = Brushes.White, BorderThickness = new Thickness(2.5), Opacity = 0, IsHitTestVisible = false };
        tile.Root.Children.Add(tile.Edge);

        // A click or a tap: a cover further along comes forward; the highlighted one starts (as A does).
        tile.Root.MouseLeftButtonUp += (_, e) =>
        {
            e.Handled = true;
            if (_screens.Count > 0) return;
            SetButtonIndex(-1);
            int at = _view.IndexOf(tile.Item);
            if (at < 0) return;
            if (GameList.SelectedIndex != at) GameList.SelectedIndex = at;
            else _ = ActivateAsync(tile.Item);
        };
        return tile;
    }
}
