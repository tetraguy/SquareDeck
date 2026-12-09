using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using SquareDeck.Services;

namespace SquareDeck;

/// <summary>
/// 10.5.0, the "Katana" UI layout: every game is a slanted blade. The highlighted one is open, showing its artwork
/// with its logo at the bottom; the games after it are thin blades beside it, each in its cover's color with its logo
/// along the blade. Moving along slides the next blade in over the open one, like blades crossing.
/// The games row itself is still there, hidden, so the selection, A / X / Y, the music and everything else that follows
/// the highlighted game work as in every other layout. Only the blades around the highlighted game exist at a time.
/// </summary>
public partial class MainWindow
{
    private sealed class Blade
    {
        public Game Item = null!;
        public Grid Root = null!;
        public Rectangle Fill = null!, Art = null!;
        public ImageBrush ArtBrush = null!;
        public Grid Open = null!, Mark = null!, Strip = null!;
        public Image OpenLogo = null!, StripLogo = null!;
        public TextBlock OpenName = null!, StripName = null!;
        public int Index;
        public bool Tinted, ArtShown, ArtAsked;
    }

    private const double KatanaHeight = 720;   // the whole screen: the artwork carries on behind the footer
    private const double KatanaFooter = 648;   // where the footer's line is
    private const double KatanaLean = 117;     // how far a blade's top is to the right of its bottom
    private const double KatanaStrip = 104;    // a closed blade
    private const double KatanaOpen = 730;     // the open one
    private const double KatanaStart = 20;     // where the open blade's bottom left corner is
    private const double KatanaWide = 1500;    // every blade is this wide; the next one lies over it
    private static readonly double KatanaAngle = Math.Atan(KatanaLean / KatanaHeight) * 180 / Math.PI;

    private Canvas? _katana;
    private Grid? _katanaFrost;
    private Rectangle? _katanaFrostTint;
    private Rectangle? _katanaLine;
    private Ellipse? _katanaDot;
    private readonly Dictionary<Game, Blade> _blades = new();
    private int _katanaAt = -1;

    private void EnsureKatana()
    {
        if (_katana != null) return;
        _katana = new Canvas { ClipToBounds = true, Visibility = Visibility.Collapsed };
        Place(_katana, 0, 7);
        RootGrid.Children.Insert(RootGrid.Children.IndexOf(_uiDecor!) + 1, _katana);
        // 10.6.0: the footer is frosted glass over the blades: what is behind it, blurred, under a dark tint, so the
        // hints read and the artwork doesn't run sharp to the bottom edge. (It's a picture of the blades themselves,
        // so it follows them as they slide.) In performance mode it's the tint alone.
        _katanaFrost = new Grid { ClipToBounds = true, Visibility = Visibility.Collapsed, IsHitTestVisible = false };
        Place(_katanaFrost, 6);
        if (!Perf.Active)
        {
            double tall = KatanaHeight - KatanaFooter;
            var behind = new VisualBrush(_katana) { ViewboxUnits = BrushMappingMode.Absolute, Viewbox = new Rect(0, KatanaFooter - 30, 1280, tall + 30), Stretch = Stretch.Fill };
            _katanaFrost.Children.Add(new Rectangle { Margin = new Thickness(-30, -30, -30, -30), Fill = behind,
                                                      Effect = new BlurEffect { Radius = 26, KernelType = KernelType.Gaussian, RenderingBias = RenderingBias.Performance } });
        }
        _katanaFrostTint = new Rectangle();
        _katanaFrost.Children.Add(_katanaFrostTint);
        RootGrid.Children.Insert(RootGrid.Children.IndexOf(_katana) + 1, _katanaFrost);
        _katana.MouseWheel += (_, e) =>
        {
            e.Handled = true;
            if (_screens.Count > 0) return;
            SetButtonIndex(-1);
            MoveSelection(e.Delta < 0 ? +1 : -1);
        };
        // Where you are in the row: a line under the blades with a dot on it.
        _katanaLine = new Rectangle { Width = 1236, Height = 1.5, Fill = new SolidColorBrush(Color.FromArgb(0x70, 0xFF, 0xFF, 0xFF)), IsHitTestVisible = false };
        Canvas.SetLeft(_katanaLine, 22);
        Canvas.SetTop(_katanaLine, KatanaFooter - 4);
        _katanaDot = new Ellipse { Width = 7, Height = 7, IsHitTestVisible = false };
        _katanaDot.SetResourceReference(Shape.FillProperty, "AccentOnDarkBrush");
        Canvas.SetTop(_katanaDot, KatanaFooter - 6.75);
        Canvas.SetLeft(_katanaDot, 22);
        Panel.SetZIndex(_katanaLine, 100000);
        Panel.SetZIndex(_katanaDot, 100001);
        _katana.Children.Add(_katanaLine);
        _katana.Children.Add(_katanaDot);
    }

    /// <summary>Leaving Katana: the blades go (they're made again around the highlighted game when it comes back).</summary>
    private void HideKatana()
    {
        if (_katana == null) return;
        _katana.Visibility = Visibility.Collapsed;
        if (_katanaFrost != null) _katanaFrost.Visibility = Visibility.Collapsed;
        foreach (var blade in _blades.Values) _katana.Children.Remove(blade.Root);
        _blades.Clear();
        _katanaAt = -1;
    }

    /// <summary>Where a blade's bottom left corner is when the game at <paramref name="selected"/> is the open one.</summary>
    private static double KatanaLeft(int index, int selected) =>
        index < selected ? KatanaStart - KatanaStrip * (selected - index)
        : index == selected ? KatanaStart
        : KatanaStart + KatanaOpen + (index - selected - 1) * KatanaStrip;

    /// <summary>
    /// Puts every blade where it belongs for the highlighted game, sliding there when the highlight moved a little
    /// (set straight there after a jump, a new list, or with animations turned off).
    /// </summary>
    private void KatanaSync(bool animate = true)
    {
        if (_uiApplied != "katana" || _katana == null) return;
        int count = _view.Count, selected = GameList.SelectedIndex;
        if (count == 0 || selected < 0)
        {
            foreach (var old in _blades.Values) _katana.Children.Remove(old.Root);
            _blades.Clear();
            _katanaAt = -1;
            _katanaLine!.Visibility = _katanaDot!.Visibility = Visibility.Collapsed;
            return;
        }
        bool move = animate && _katanaAt >= 0 && Math.Abs(selected - _katanaAt) <= 4 && !Theme.ReduceMotion && !Perf.Active;
        int from = Math.Max(0, selected - 3), to = Math.Min(count - 1, selected + 8);
        var keep = new HashSet<Game>();
        for (int i = from; i <= to; i++)
        {
            var item = _view[i];
            if (!keep.Add(item)) continue;
            if (!_blades.TryGetValue(item, out var blade))
            {
                blade = MakeBlade(item);
                _blades[item] = blade;
                _katana.Children.Add(blade.Root);
                Canvas.SetLeft(blade.Root, KatanaLeft(i, move ? _katanaAt : selected)); // comes in from where it was
                _ = FillBladeAsync(blade);
            }
            else if (!blade.Tinted) _ = TintBladeAsync(blade);
            blade.Index = i;
            Panel.SetZIndex(blade.Root, i); // each blade lies over the one before it
            double left = KatanaLeft(i, selected);
            if (move)
            {
                // The blades further along take a little longer, so they fan in one after another.
                var slide = new DoubleAnimation(left, TimeSpan.FromMilliseconds(380 + 34 * Math.Clamp(i - selected, 0, 6)))
                    { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } };
                blade.Root.BeginAnimation(Canvas.LeftProperty, slide);
            }
            else
            {
                blade.Root.BeginAnimation(Canvas.LeftProperty, null);
                Canvas.SetLeft(blade.Root, left);
            }
            // A blade that has been passed keeps its artwork (the next one slides over it); only its logo goes.
            Fade(blade.Open, i <= selected ? 1 : 0, move);
            Fade(blade.Mark, i == selected ? 1 : 0, move);
            Fade(blade.Strip, i > selected ? 1 : 0, move);
        }
        foreach (var gone in _blades.Keys.Where(k => !keep.Contains(k)).ToList())
        {
            _katana.Children.Remove(_blades[gone].Root);
            _blades.Remove(gone);
        }
        _katanaAt = selected;

        _katanaLine!.Visibility = _katanaDot!.Visibility = count > 1 ? Visibility.Visible : Visibility.Collapsed;
        double dot = 22 + (count > 1 ? (double)selected / (count - 1) : 0) * (1236 - 7);
        if (move) _katanaDot.BeginAnimation(Canvas.LeftProperty, new DoubleAnimation(dot, TimeSpan.FromMilliseconds(300)) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } });
        else { _katanaDot.BeginAnimation(Canvas.LeftProperty, null); Canvas.SetLeft(_katanaDot, dot); }
        _ = ShowKatanaArtAsync();
    }

    private static void Fade(UIElement e, double to, bool animate)
    {
        if (animate) e.BeginAnimation(OpacityProperty, new DoubleAnimation(to, TimeSpan.FromMilliseconds(to > 0 ? 320 : 180)));
        else { e.BeginAnimation(OpacityProperty, null); e.Opacity = to; }
    }

    // Until a cover's own color is known (and for tiles with no cover).
    private static readonly Color[] KatanaColors =
    {
        Color.FromRgb(0x2A, 0x2C, 0x6E), Color.FromRgb(0x5A, 0x34, 0x58), Color.FromRgb(0x2E, 0x33, 0x38),
        Color.FromRgb(0x2B, 0x3E, 0x50), Color.FromRgb(0x5C, 0x45, 0x2C), Color.FromRgb(0x23, 0x4F, 0x4A),
    };

    private static Brush KatanaFill(Color c)
    {
        // Muted and dark, so a white logo reads on it; a little lighter at the top.
        Color Mix(double k) => Color.FromRgb((byte)Math.Min(255, c.R * k + 8), (byte)Math.Min(255, c.G * k + 8), (byte)Math.Min(255, c.B * k + 12));
        var brush = new LinearGradientBrush(Mix(0.72), Mix(0.42), 90);
        brush.Freeze();
        return brush;
    }

    private Blade MakeBlade(Game item)
    {
        var blade = new Blade { Item = item };
        // The blade leans: the outside is slanted (and cuts everything to its shape), the inside is slanted back, so
        // the artwork and the logos in it are upright.
        blade.Root = new Grid { Width = KatanaWide, Height = KatanaHeight, ClipToBounds = true, Background = Brushes.Transparent, Cursor = Cursors.Hand,
                                RenderTransformOrigin = new Point(0, 1), RenderTransform = new SkewTransform(-KatanaAngle, 0) };
        var inside = new Grid { Width = KatanaWide, Height = KatanaHeight, HorizontalAlignment = HorizontalAlignment.Left,
                                RenderTransformOrigin = new Point(0, 1), RenderTransform = new SkewTransform(KatanaAngle, 0) };
        string key = item.Actual.Key;
        int pick = 0;
        foreach (char ch in key) pick = (pick * 31 + ch) & 0xFFFF;
        blade.Fill = new Rectangle { Fill = KatanaFill(KatanaColors[pick % KatanaColors.Length]) };
        inside.Children.Add(blade.Fill);

        // Open: the artwork, shaded at the bottom, and the logo (the name until there is one) over it.
        double openWide = KatanaOpen + KatanaLean + 6;
        blade.Open = new Grid { Opacity = 0, IsHitTestVisible = false };
        blade.ArtBrush = new ImageBrush { Stretch = Stretch.UniformToFill, AlignmentX = AlignmentX.Center, AlignmentY = AlignmentY.Top };
        blade.Art = new Rectangle { Width = openWide, HorizontalAlignment = HorizontalAlignment.Left, Fill = blade.ArtBrush, Opacity = 0 };
        var shade = new Rectangle { Width = openWide, HorizontalAlignment = HorizontalAlignment.Left,
            Fill = new LinearGradientBrush(new GradientStopCollection { new(Color.FromArgb(0x00, 0, 0, 0), 0.45), new(Color.FromArgb(0xA0, 0, 0, 0), 0.86), new(Color.FromArgb(0xD0, 0, 0, 0), 1) }, 90) };
        var glow = new DropShadowEffect { BlurRadius = 18, ShadowDepth = 0, Opacity = 0.7 };
        blade.OpenLogo = new Image { MaxWidth = 360, MaxHeight = 130, Stretch = Stretch.Uniform, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Bottom,
                                     Margin = new Thickness(104, 0, 0, 156), Effect = glow, Visibility = Visibility.Collapsed };
        blade.OpenName = new TextBlock { Text = item.Name, FontSize = 42, FontWeight = FontWeights.Bold, Foreground = Brushes.White, MaxWidth = 560, TextWrapping = TextWrapping.Wrap,
                                         TextTrimming = TextTrimming.CharacterEllipsis, MaxHeight = 120, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Bottom,
                                         Margin = new Thickness(104, 0, 0, 156), Effect = glow };
        Loc.SetKeep(blade.OpenName, true);
        blade.Open.Children.Add(blade.Art);
        blade.Open.Children.Add(shade);
        blade.Mark = new Grid { Opacity = 0, IsHitTestVisible = false };
        blade.Mark.Children.Add(blade.OpenLogo);
        blade.Mark.Children.Add(blade.OpenName);
        inside.Children.Add(blade.Open);
        inside.Children.Add(blade.Mark);

        // Closed: the logo (or the name) along the blade, a little below the middle.
        const double long_ = 250, thick = 84;
        double y = KatanaHeight * 0.56, x = KatanaStrip / 2 + (KatanaHeight - y) * KatanaLean / KatanaHeight;
        blade.Strip = new Grid { Width = long_, Height = thick, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top, IsHitTestVisible = false,
                                 Margin = new Thickness(x - long_ / 2, y - thick / 2, 0, 0), RenderTransformOrigin = new Point(0.5, 0.5),
                                 RenderTransform = new RotateTransform(-(90 - KatanaAngle)), Opacity = 0 };
        blade.StripLogo = new Image { MaxWidth = 230, MaxHeight = 66, Stretch = Stretch.Uniform, Visibility = Visibility.Collapsed,
                                      Effect = new DropShadowEffect { BlurRadius = 8, ShadowDepth = 0, Opacity = 0.5 } };
        blade.StripName = new TextBlock { Text = item.Name, FontSize = 21, FontWeight = FontWeights.SemiBold, Foreground = Brushes.White, MaxWidth = 240,
                                          TextTrimming = TextTrimming.CharacterEllipsis, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        Loc.SetKeep(blade.StripName, true);
        blade.Strip.Children.Add(blade.StripLogo);
        blade.Strip.Children.Add(blade.StripName);
        inside.Children.Add(blade.Strip);

        blade.Root.Children.Add(inside);
        // The blade's edge: a dark line with a thin bright one beside it.
        blade.Root.Children.Add(new Rectangle { Width = 5, HorizontalAlignment = HorizontalAlignment.Left, Fill = new SolidColorBrush(Color.FromRgb(0x0A, 0x0A, 0x0E)), IsHitTestVisible = false });
        blade.Root.Children.Add(new Rectangle { Width = 1, Margin = new Thickness(5, 0, 0, 0), HorizontalAlignment = HorizontalAlignment.Left, Fill = new SolidColorBrush(Color.FromArgb(0x30, 0xFF, 0xFF, 0xFF)), IsHitTestVisible = false });

        // A click or a tap: a closed blade opens; the open one starts (as A does).
        blade.Root.MouseLeftButtonUp += (_, e) =>
        {
            e.Handled = true;
            if (_screens.Count > 0) return;
            SetButtonIndex(-1);
            int at = _view.IndexOf(blade.Item);
            if (at < 0) return;
            if (GameList.SelectedIndex != at) GameList.SelectedIndex = at;
            else _ = ActivateAsync(blade.Item);
        };
        return blade;
    }

    private async Task FillBladeAsync(Blade blade)
    {
        _ = TintBladeAsync(blade);
        var actual = blade.Item.Actual;
        if (!actual.IsGame) return;
        try
        {
            var logo = await LogoAsync(actual);
            if (logo == null || !_blades.ContainsKey(blade.Item)) return;
            blade.OpenLogo.Source = blade.StripLogo.Source = logo;
            blade.OpenLogo.Visibility = blade.StripLogo.Visibility = Visibility.Visible;
            blade.OpenName.Visibility = blade.StripName.Visibility = Visibility.Collapsed;
        }
        catch (Exception) { }
    }

    /// <summary>The blade takes its cover's main color, once the cover has loaded.</summary>
    private async Task TintBladeAsync(Blade blade)
    {
        if (blade.Tinted) return;
        if ((blade.Item.Actual.Cover ?? blade.Item.Cover) is not BitmapSource { IsFrozen: true } cover) return;
        blade.Tinted = true;
        try
        {
            var color = await Task.Run(() => ImageLoader.DominantColor(cover));
            if (color is { } c) blade.Fill.Fill = KatanaFill(c);
        }
        catch (Exception) { }
    }

    /// <summary>The open blade's artwork, a moment after the highlight settles there (so passing by asks for nothing).</summary>
    private async Task ShowKatanaArtAsync()
    {
        if (GameList.SelectedItem is not Game item || !_blades.TryGetValue(item, out var blade) || blade.ArtShown || blade.ArtAsked) return;
        try
        {
            await Task.Delay(160);
            if (_uiApplied != "katana" || !ReferenceEquals(GameList.SelectedItem, item) || !_blades.ContainsKey(item) || blade.ArtAsked) return;
            blade.ArtAsked = true;
            var picture = await UiArtAsync(item);
            blade.ArtAsked = false;
            if (picture == null || !_blades.ContainsKey(item)) return;
            blade.ArtBrush.ImageSource = picture;
            blade.ArtShown = true;
            Fade(blade.Art, 1, !Theme.ReduceMotion && !Perf.Active);
        }
        catch (Exception) { blade.ArtAsked = false; }
    }
}
