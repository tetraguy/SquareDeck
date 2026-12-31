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
/// 10.5.0, UI layouts that draw the games themselves instead of using the games row: Wheel (a list of names with
/// the highlighted game's artwork beside it), Magazine (its name very large, a tall cover, and a numbered index) and
/// Timeline (covers hung on a line by when they were last played). (Crate was a fourth; removed.) Then
/// four more: Marquee (wide banners down the left), Shelf (spines on a shelf, the
/// highlighted game pulled out), Cartridge (a screen with a row of cartridges under it) and Cascade (covers stepping
/// away up and to the right). As in Katana and
/// Dashboard the games row is still there, hidden, and these follow its highlight; only the games around the highlighted one are drawn. The name, details and Play / More are the usual
/// details panel, placed by each layout.
/// </summary>
public partial class MainWindow
{
    private sealed class StageTile
    {
        public Game Item = null!;
        public FrameworkElement Root = null!;
        public ScaleTransform Size = new(1, 1);
        public TranslateTransform Shift = new();
        public UIElement? Mark;      // what shows only on the highlighted one (a ring, an underline)
        public UIElement? Alt;       // what shows on the others instead (Shelf's spine), or a shade over them (Cascade)
        public TextBlock? Label;
    }

    private Canvas? _stage;
    private readonly Dictionary<Game, StageTile> _stageTiles = new();
    private readonly List<UIElement> _stageParts = new();
    private int _stageAt = -1;
    private string _stageFor = "";

    private static bool IsStageLayout(string id) => id is "wheel" or "magazine" or "timeline" or "marquee" or "shelf" or "cartridge" or "cascade" or "blades";

    // Parts of one layout or another.
    private ImageBrush? _stagePicture;      // Wheel's and Cartridge's artwork, Magazine's cover
    private FrameworkElement? _stageFrame;  // what holds it
    private TextBlock? _stageCount;         // Magazine: "03 / 24"
    private string? _stageArtKey;

    private void EnsureStage()
    {
        if (_stage != null) return;
        _stage = new Canvas { ClipToBounds = true, Visibility = Visibility.Collapsed, Background = Brushes.Transparent };
        Place(_stage, 0, 6);
        RootGrid.Children.Insert(RootGrid.Children.IndexOf(_uiDecor!) + 1, _stage);
        _stage.MouseWheel += (_, e) =>
        {
            e.Handled = true;
            if (_screens.Count > 0) return;
            SetButtonIndex(-1);
            MoveSelection(e.Delta < 0 ? +1 : -1);
        };
    }

    private void HideStage()
    {
        if (_stage == null) return;
        _stage.Visibility = Visibility.Collapsed;
        _stage.Children.Clear();
        _stageTiles.Clear();
        _stageParts.Clear();
        _stagePicture = null;
        _stageFrame = null;
        _stageCount = null;
        _bladeSheets = null;
        _bladeTitle = null;
        _stageAt = -1;
        _stageFor = "";
        _stageArtKey = null;
    }

    private void StagePart(UIElement e, double left, double top, int z = 0)
    {
        Canvas.SetLeft(e, left);
        Canvas.SetTop(e, top);
        Panel.SetZIndex(e, z);
        _stage!.Children.Add(e);
        _stageParts.Add(e);
    }

    private static Brush Accent => Application.Current.Resources["AccentBrush"] as Brush ?? Brushes.DeepSkyBlue;

    /// <summary>The parts of this layout that stay put (made when the layout is applied).</summary>
    private void BuildStage(string id)
    {
        EnsureStage();
        if (_stageFor == id)
        {
            _stage!.Visibility = Visibility.Visible;
            if (id == "blades") DrawHomeBlades(false); // another style or highlight color: the sheets take it on
            return;
        }
        HideStage();
        _stageFor = id;
        _stage!.Visibility = Visibility.Visible;
        switch (id)
        {
            case "blades": BuildBlades(); break;
            case "wheel":
            {
                // A mark beside the highlighted name, and the game's artwork to the right.
                var bar = new Border { Width = 5, Height = 92, CornerRadius = new CornerRadius(3), Background = Accent, IsHitTestVisible = false };
                StagePart(bar, 44, WheelLine - 46);
                _stagePicture = new ImageBrush { Stretch = Stretch.UniformToFill, AlignmentY = AlignmentY.Top };
                var art = new Border { Width = 740, Height = 380, CornerRadius = new CornerRadius(10), Background = new SolidColorBrush(Color.FromRgb(0x1C, 0x1F, 0x28)), IsHitTestVisible = false,
                                       Child = new Border { CornerRadius = new CornerRadius(10), Background = _stagePicture } };
                _stageFrame = art;
                StagePart(art, 500, 92);
                break;
            }
            case "magazine":
            {
                // "03 / 24" over the name; a tall cover on the right with a block of the highlight color behind it.
                _stageCount = new TextBlock { FontSize = 15, FontWeight = FontWeights.Bold, Foreground = Accent, IsHitTestVisible = false };
                Loc.SetKeep(_stageCount, true);
                StagePart(_stageCount, 66, 98);
                StagePart(new Border { Width = 300, Height = 440, Background = Accent, IsHitTestVisible = false }, 898, 110);
                _stagePicture = new ImageBrush { Stretch = Stretch.UniformToFill };
                var cover = new Border { Width = 300, Height = 440, Background = new SolidColorBrush(Color.FromRgb(0x24, 0x27, 0x30)), IsHitTestVisible = false,
                                         Child = new Border { Background = _stagePicture } };
                _stageFrame = cover;
                StagePart(cover, 880, 92, 1);
                break;
            }
            case "timeline":
            {
                var line = new Rectangle { Width = 1280, Height = 2, Fill = new SolidColorBrush(Color.FromArgb(0x50, 0xFF, 0xFF, 0xFF)), IsHitTestVisible = false };
                StagePart(line, 0, TimelineFoot + 14 + 22 + 4);
                break;
            }
            case "shelf":
            {
                // The board the games stand on, and its shadow.
                StagePart(new Border { Width = 1200, Height = 16, CornerRadius = new CornerRadius(3), Background = new SolidColorBrush(Color.FromRgb(0x5A, 0x46, 0x32)), IsHitTestVisible = false }, 40, ShelfFoot);
                StagePart(new Border { Width = 1200, Height = 8, Background = new SolidColorBrush(Color.FromArgb(0x55, 0, 0, 0)), IsHitTestVisible = false }, 40, ShelfFoot + 16);
                break;
            }
            case "cartridge":
            {
                // An old television showing the game's artwork, and the slot the cartridges sit in.
                _stagePicture = new ImageBrush { Stretch = Stretch.UniformToFill, AlignmentY = AlignmentY.Top };
                var screen = new Border { CornerRadius = new CornerRadius(10), Background = new SolidColorBrush(Color.FromRgb(0x10, 0x12, 0x18)),
                                          Child = new Border { CornerRadius = new CornerRadius(10), Background = _stagePicture } };
                var set = new Border { Width = 540, Height = 250, CornerRadius = new CornerRadius(22), Background = new SolidColorBrush(Color.FromRgb(0x05, 0x06, 0x0A)),
                                       BorderBrush = new SolidColorBrush(Color.FromRgb(0x2B, 0x30, 0x3B)), BorderThickness = new Thickness(6), Padding = new Thickness(14),
                                       Child = screen, IsHitTestVisible = false };
                _stageFrame = screen;
                StagePart(set, 80, 88);
                StagePart(new Border { Width = 1160, Height = 26, CornerRadius = new CornerRadius(6), Background = new SolidColorBrush(Color.FromRgb(0x2B, 0x30, 0x3B)), IsHitTestVisible = false }, 60, CartridgeTop + 160, 2000);
                break;
            }
        }
    }

    private const double ShelfFoot = 446;      // where the games stand on the shelf
    private const double CartridgeTop = 420;   // the top of a cartridge in its slot

    private const double WheelLine = 316;    // the middle of the highlighted game's logo
    private const double WheelTall = 100;    // how tall that logo may be

    private async Task ShowWheelLogoAsync(Game item, TextBlock name, Image logo)
    {
        if (!item.Actual.IsGame) return;
        try
        {
            var picture = await LogoAsync(item.Actual);
            if (picture == null) return;
            logo.Source = picture;
            logo.Visibility = Visibility.Visible;
            name.Visibility = Visibility.Collapsed;
        }
        catch (Exception) { }
    }
    private const double TimelineFoot = 362; // where the covers stand

    private static void StageGo(IAnimatable on, DependencyProperty what, double to, bool animate, int ms = 320)
    {
        if (animate) on.BeginAnimation(what, new DoubleAnimation(to, TimeSpan.FromMilliseconds(ms)) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } });
        else { on.BeginAnimation(what, null); ((DependencyObject)on).SetValue(what, to); }
    }

    /// <summary>Everything in its place for the highlighted game (sliding there when the highlight moved a little).</summary>
    private void StageSync(bool animate = true)
    {
        string id = _uiApplied;
        if (!IsStageLayout(id) || _stage == null || _stageFor != id) return;
        int count = _view.Count, selected = GameList.SelectedIndex;
        if (id == "blades")
        {
            DrawHomeBlades(true);
            if (selected >= 0) ScrollBlades(selected, count);
        }
        if (count == 0 || selected < 0)
        {
            foreach (var old in _stageTiles.Values) _stage.Children.Remove(old.Root);
            _stageTiles.Clear();
            _stageAt = -1;
            if (_stageCount != null) _stageCount.Text = "";
            if (_stageFrame != null) _stageFrame.Visibility = Visibility.Hidden;
            return;
        }
        if (_stageFrame != null) _stageFrame.Visibility = Visibility.Visible;
        bool move = animate && _stageAt >= 0 && Math.Abs(selected - _stageAt) <= 4 && !Theme.ReduceMotion && !Perf.Active;
        var (before, after) = id switch
        {
            "wheel" => (4, 4), "magazine" => (3, 8), "marquee" => (3, 3), "shelf" => (5, 20), "blades" => (BladeRows, BladeRows),
            "cartridge" => (5, 5), "cascade" => (2, 10), _ => (2, 9)
        };
        int from = Math.Max(0, selected - before), to = Math.Min(count - 1, selected + after);
        var keep = new HashSet<Game>();
        for (int i = from; i <= to; i++)
        {
            var item = _view[i];
            if (!keep.Add(item)) continue;
            bool made = !_stageTiles.TryGetValue(item, out var tile);
            if (made)
            {
                tile = MakeStageTile(id, item);
                _stageTiles[item] = tile;
                _stage.Children.Add(tile.Root);
                PlaceStageTile(id, tile, i, move ? _stageAt : selected, false); // comes in from where it was
            }
            PlaceStageTile(id, tile!, i, selected, move);
        }
        foreach (var gone in _stageTiles.Keys.Where(k => !keep.Contains(k)).ToList())
        {
            _stage.Children.Remove(_stageTiles[gone].Root);
            _stageTiles.Remove(gone);
        }
        _stageAt = selected;

        var now = _view[selected];
        if (_stageCount != null) _stageCount.Text = $"{selected + 1:00}  /  {count:00}";
        if (id == "magazine" && _stagePicture != null)
            BindingOperations.SetBinding(_stagePicture, ImageBrush.ImageSourceProperty, new Binding(nameof(Game.TileImage)) { Source = now, Mode = BindingMode.OneWay });
        if (id is "wheel" or "cartridge" or "blades") _ = ShowWheelArtAsync();
    }

    private void PlaceStageTile(string id, StageTile tile, int index, int selected, bool animate)
    {
        int d = index - selected;
        double left, top, scale = 1, see = 1;
        int z = 100;
        switch (id)
        {
            case "blades":
            {
                int slot = index - _bladeFirst;
                left = BladeListLeft;
                top = BladeListTop + slot * BladeRowTall;
                see = slot is >= 0 and < BladeRows ? 1 : 0;
                break;
            }
            case "wheel":
            {
                // The names above and below get smaller and fainter; the fifth away is gone.
                double[] away = { 0, 94, 160, 214, 256 };
                double[] size = { 1, 0.68, 0.54, 0.44, 0.36 };
                double[] show = { 1, 0.8, 0.55, 0.32, 0 };
                int n = Math.Min(4, Math.Abs(d));
                left = 64;
                top = WheelLine + Math.Sign(d) * away[n] - WheelTall / 2;
                scale = size[n];
                see = show[n];
                break;
            }
            case "magazine":
            {
                // The index along the bottom: the highlighted entry is the third when there are entries before it.
                int slot = d + Math.Min(selected, 2);
                left = 64 + slot * 196;
                top = 588;
                see = d == 0 ? 1 : slot < 0 ? 0 : 0.6;
                if (tile.Label != null) tile.Label.Text = $"{index + 1:00}";
                break;
            }
            case "marquee":
            {
                // Banners down the left: the highlighted one larger, one above it, the rest under it.
                left = 56;
                top = d < 0 ? 96 + (d + 1) * 154 : d == 0 ? 250 : 460 + (d - 1) * 154;
                scale = d == 0 ? 1.4 : 1;
                see = d < -1 || d > 1 ? 0 : d == 0 ? 1 : 0.6;
                z = d == 0 ? 1000 : 100;
                break;
            }
            case "shelf":
            {
                // Spines side by side; the highlighted game is pulled out a little, showing its whole cover.
                double open = 70 + Math.Min(selected, 3) * 52 + 18;
                left = d < 0 ? open - 18 + d * 52 : d == 0 ? open : open + 220 + 18 + (d - 1) * 52;
                top = ShelfFoot - 326 - (d == 0 ? 20 : 0);
                see = left < -60 || left > 1290 ? 0 : 1;
                z = d == 0 ? 1000 : 100;
                if (tile.Mark != null) tile.Mark.IsHitTestVisible = d == 0;
                break;
            }
            case "cartridge":
            {
                // A row in the slot, the highlighted one in the middle, lifted out.
                left = 574 + d * 154;
                top = CartridgeTop - (d == 0 ? 38 : 0);
                see = Math.Abs(d) > 4 ? 0 : 1;
                z = d == 0 ? 1000 : 100;
                break;
            }
            case "cascade":
            {
                // The highlighted cover large at the left; the others step away up and to the right, each darker.
                if (d < 0) { left = -320; top = 96; see = 0; }
                else if (d == 0) { left = 150; top = 96; }
                else { left = 440 + (d - 1) * 98; top = 240 - (d - 1) * 24; scale = 0.63; see = d > 8 ? 0 : 1; }
                z = 1000 - Math.Abs(d);
                if (tile.Alt != null) StageGo(tile.Alt, OpacityProperty, d <= 0 ? 0 : Math.Min(0.62, 0.1 * d), animate);
                break;
            }
            default: // timeline
            {
                // The highlighted cover is first and larger; the others follow, and the ones passed leave to the left.
                const double wide = 130, grown = 1.46, gap = 30;
                left = d < 0 ? 56 + d * (wide + gap) - 60 : d == 0 ? 56 : 56 + wide * grown + gap + (d - 1) * (wide + gap);
                top = TimelineFoot - 184;
                scale = d == 0 ? grown : 1;
                see = d < 0 ? 0 : 1;
                StageGo(tile.Shift, TranslateTransform.XProperty, d == 0 ? wide * (grown - 1) / 2 : 0, animate);
                break;
            }
        }
        Panel.SetZIndex(tile.Root, z);
        StageGo(tile.Root, Canvas.LeftProperty, left, animate);
        StageGo(tile.Root, Canvas.TopProperty, top, animate);
        StageGo(tile.Size, ScaleTransform.ScaleXProperty, scale, animate);
        StageGo(tile.Size, ScaleTransform.ScaleYProperty, scale, animate);
        StageGo(tile.Root, OpacityProperty, see, animate);
        tile.Root.IsHitTestVisible = see > 0;
        if (tile.Mark != null) StageGo(tile.Mark, OpacityProperty, d == 0 ? 1 : 0, animate);
        if (tile.Alt != null && id == "shelf") StageGo(tile.Alt, OpacityProperty, d == 0 ? 0 : 1, animate);
    }

    /// <summary>A game's cover, or what stands for one: an app's icon on its color, a page tile's symbol and name.</summary>
    private static Grid CoverFace(Game item, double radius)
    {
        var face = new Grid();
        face.Children.Add(new Border { CornerRadius = new CornerRadius(radius), Background = new SolidColorBrush(Color.FromRgb(0x24, 0x27, 0x30)) });
        Binding From(string path) => new(path) { Source = item, Mode = BindingMode.OneWay };
        if (item.IsActionTile)
        {
            var words = new StackPanel { VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center };
            words.Children.Add(new TextBlock { Text = item.TileGlyph, FontFamily = Ui.IconFont, FontSize = 40, Foreground = Brushes.White, HorizontalAlignment = HorizontalAlignment.Center });
            words.Children.Add(new TextBlock { Text = item.Name, FontSize = 15, FontWeight = FontWeights.SemiBold, Foreground = Brushes.White, TextWrapping = TextWrapping.Wrap,
                                               TextAlignment = TextAlignment.Center, Margin = new Thickness(8, 10, 8, 0) });
            face.Children.Add(words);
        }
        else if (item.UsesIcon)
        {
            var wash = new Border { CornerRadius = new CornerRadius(radius) };
            wash.SetBinding(Border.BackgroundProperty, From(nameof(Game.TileBackground)));
            var icon = new Image { Stretch = Stretch.Uniform, Margin = new Thickness(26), MaxWidth = 110, MaxHeight = 110 };
            icon.SetBinding(Image.SourceProperty, From(nameof(Game.Cover)));
            face.Children.Add(wash);
            face.Children.Add(icon);
        }
        else
        {
            var name = new TextBlock { Text = item.Name, FontSize = 15, FontWeight = FontWeights.SemiBold, Foreground = Brushes.White, TextWrapping = TextWrapping.Wrap,
                                       TextAlignment = TextAlignment.Center, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(10) };
            Loc.SetKeep(name, true);
            face.Children.Add(name);
            var picture = new ImageBrush { Stretch = Stretch.UniformToFill };
            BindingOperations.SetBinding(picture, ImageBrush.ImageSourceProperty, From(nameof(Game.TileImage)));
            face.Children.Add(new Border { CornerRadius = new CornerRadius(radius), Background = picture });
        }
        return face;
    }

    /// <summary>"Today", "Yesterday", the day, "Last week", the month or the year: when the game was last played.</summary>
    private static string PlayedWhen(Game item)
    {
        var game = item.Actual;
        if (!game.IsGame && !game.IsApp) return "";
        var at = game.RecentAt;
        if (at <= DateTime.MinValue.AddYears(1)) return Loc.T("Not played yet");
        var local = at.Kind == DateTimeKind.Utc ? at.ToLocalTime() : at;
        int days = (DateTime.Now.Date - local.Date).Days;
        if (days <= 0) return Loc.T("Today");
        if (days == 1) return Loc.T("Yesterday");
        if (days < 7) return local.ToString("dddd");
        if (days < 14) return Loc.T("Last week");
        return local.Year == DateTime.Now.Year ? local.ToString("MMMM") : local.Year.ToString();
    }

    private StageTile MakeStageTile(string id, Game item)
    {
        var tile = new StageTile { Item = item };
        switch (id)
        {
            case "blades": tile.Root = BladeRow(item, tile); break;
            case "wheel":
            {
                // The game's logo (its name until the logo has loaded, and for a game or page that has none).
                var name = new TextBlock { Text = item.Name, FontSize = 44, FontWeight = FontWeights.SemiBold, MaxWidth = 425, TextTrimming = TextTrimming.CharacterEllipsis,
                                           HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Center };
                name.SetResourceReference(TextBlock.ForegroundProperty, "FgBrush");
                Loc.SetKeep(name, true);
                var logo = new Image { MaxWidth = 425, MaxHeight = WheelTall, Stretch = Stretch.Uniform, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Center,
                                       Visibility = Visibility.Collapsed, Effect = new DropShadowEffect { BlurRadius = 10, ShadowDepth = 0, Opacity = 0.55 } };
                var entry = new Grid { Width = 425, Height = WheelTall, RenderTransformOrigin = new Point(0, 0.5), RenderTransform = tile.Size, Cursor = Cursors.Hand, Background = Brushes.Transparent };
                entry.Children.Add(name);
                entry.Children.Add(logo);
                tile.Root = entry;
                _ = ShowWheelLogoAsync(item, name, logo);
                break;
            }
            case "magazine":
            {
                var number = new TextBlock { FontSize = 12, FontWeight = FontWeights.Bold, Foreground = Accent, VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(0, 0, 8, 1) };
                Loc.SetKeep(number, true);
                var name = new TextBlock { Text = item.Name, FontSize = 15, FontWeight = FontWeights.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis, MaxWidth = 150 };
                name.SetResourceReference(TextBlock.ForegroundProperty, "FgBrush");
                Loc.SetKeep(name, true);
                var words = new StackPanel { Orientation = Orientation.Horizontal };
                words.Children.Add(number);
                words.Children.Add(name);
                var under = new Border { Height = 3, Background = Accent, Margin = new Thickness(0, 6, 0, 0), Opacity = 0 };
                var entry = new StackPanel { Width = 180, Cursor = Cursors.Hand, Background = Brushes.Transparent };
                entry.Children.Add(words);
                entry.Children.Add(under);
                tile.Root = entry;
                tile.Label = number;
                tile.Mark = under;
                break;
            }
            case "marquee":
            {
                var banner = new Grid { Width = 300, Height = 140, RenderTransform = tile.Size, Cursor = Cursors.Hand, Background = Brushes.Transparent };
                banner.Children.Add(CoverFace(item, 8));
                var ring = new Border { CornerRadius = new CornerRadius(8), BorderBrush = Accent, BorderThickness = new Thickness(2.5), Opacity = 0, IsHitTestVisible = false };
                banner.Children.Add(ring);
                tile.Root = banner;
                tile.Mark = ring;
                break;
            }
            case "shelf":
            {
                // Its spine (a strip of its cover, darkened, with its logo up it) and, when it's pulled out, its whole cover.
                var strip = new ImageBrush { Stretch = Stretch.UniformToFill };
                BindingOperations.SetBinding(strip, ImageBrush.ImageSourceProperty, new Binding(nameof(Game.TileImage)) { Source = item, Mode = BindingMode.OneWay });
                var words = new TextBlock { Text = item.Name, FontSize = 15, FontWeight = FontWeights.SemiBold, Foreground = Brushes.White, MaxWidth = 270, TextTrimming = TextTrimming.CharacterEllipsis,
                                            LayoutTransform = new RotateTransform(-90), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
                                            Effect = new DropShadowEffect { BlurRadius = 6, ShadowDepth = 0, Opacity = 0.9 } };
                Loc.SetKeep(words, true);
                var spine = new Grid { Width = 46, Height = 300, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Bottom, Cursor = Cursors.Hand };
                spine.Children.Add(new Border { CornerRadius = new CornerRadius(3), Background = new SolidColorBrush(Color.FromRgb(0x2A, 0x2E, 0x38)) });
                spine.Children.Add(new Border { CornerRadius = new CornerRadius(3), Background = strip });
                spine.Children.Add(new Border { CornerRadius = new CornerRadius(3), Background = new SolidColorBrush(Color.FromArgb(0xC0, 0, 0, 0)) });
                // Its right edge a little darker still (as its own strip: a border on the layer above left that strip lighter).
                spine.Children.Add(new Border { Width = 3, HorizontalAlignment = HorizontalAlignment.Right, CornerRadius = new CornerRadius(0, 3, 3, 0), Background = new SolidColorBrush(Color.FromArgb(0x50, 0, 0, 0)) });
                spine.Children.Add(words);
                // The game's logo up the spine (its name until the logo has loaded, and for a game that has none).
                var mark = new Image { MaxWidth = 250, MaxHeight = 36, Stretch = Stretch.Uniform, LayoutTransform = new RotateTransform(-90), Visibility = Visibility.Collapsed,
                                       HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
                                       Effect = new DropShadowEffect { BlurRadius = 6, ShadowDepth = 0, Opacity = 0.9 } };
                spine.Children.Add(mark);
                _ = ShowWheelLogoAsync(item, words, mark);
                var whole = new Grid { Width = 220, Height = 326, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Bottom, Opacity = 0, Cursor = Cursors.Hand,
                                       Effect = new DropShadowEffect { BlurRadius = 26, ShadowDepth = 10, Direction = 270, Opacity = 0.5 } };
                whole.Children.Add(CoverFace(item, 4));
                whole.Children.Add(new Border { CornerRadius = new CornerRadius(4), BorderBrush = Accent, BorderThickness = new Thickness(3) });
                var slot = new Grid { Width = 220, Height = 326 };
                slot.Children.Add(spine);
                slot.Children.Add(whole);
                tile.Root = slot;
                tile.Mark = whole;
                tile.Alt = spine;
                break;
            }
            case "cartridge":
            {
                // A gray shell with the cover as its label, and the gold contacts under it.
                var label = new Grid { Height = 98, Margin = new Thickness(12, 12, 12, 0), VerticalAlignment = VerticalAlignment.Top };
                label.Children.Add(CoverFace(item, 4));
                var shell = new Grid { Width = 132, Height = 150 };
                shell.Children.Add(new Border { CornerRadius = new CornerRadius(10, 10, 4, 4), Background = new SolidColorBrush(Color.FromRgb(0x3A, 0x3F, 0x4A)) });
                shell.Children.Add(label);
                shell.Children.Add(new Border { Height = 4, Width = 70, CornerRadius = new CornerRadius(2), Background = new SolidColorBrush(Color.FromRgb(0x2A, 0x2E, 0x38)), VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(0, 0, 0, 16) });
                var ring = new Border { CornerRadius = new CornerRadius(10, 10, 4, 4), BorderBrush = Accent, BorderThickness = new Thickness(3), Opacity = 0, IsHitTestVisible = false };
                shell.Children.Add(ring);
                var cart = new StackPanel { Width = 132, Cursor = Cursors.Hand, Background = Brushes.Transparent };
                cart.Children.Add(shell);
                cart.Children.Add(new Border { Width = 96, Height = 14, Background = new SolidColorBrush(Color.FromRgb(0xC9, 0xA2, 0x27)) });
                tile.Root = cart;
                tile.Mark = ring;
                break;
            }
            case "cascade":
            {
                var card = new Grid { Width = 270, Height = 380, RenderTransform = tile.Size, Cursor = Cursors.Hand, Background = Brushes.Transparent,
                                      Effect = new DropShadowEffect { BlurRadius = 22, ShadowDepth = 12, Direction = 225, Opacity = 0.5 } };
                card.Children.Add(CoverFace(item, 8));
                var shade = new Border { CornerRadius = new CornerRadius(8), Background = Brushes.Black, Opacity = 0, IsHitTestVisible = false };
                card.Children.Add(shade);
                var ring = new Border { CornerRadius = new CornerRadius(8), BorderBrush = Accent, BorderThickness = new Thickness(3), Opacity = 0, IsHitTestVisible = false };
                card.Children.Add(ring);
                tile.Root = card;
                tile.Mark = ring;
                tile.Alt = shade;
                break;
            }
            default: // timeline
            {
                // The cover (it grows from where it stands), and under it a stem, a dot on the line, and when.
                var cover = new Grid { Width = 130, Height = 184, VerticalAlignment = VerticalAlignment.Top, RenderTransformOrigin = new Point(0, 1), RenderTransform = tile.Size };
                cover.Children.Add(CoverFace(item, 6));
                var ring = new Border { CornerRadius = new CornerRadius(6), BorderBrush = Accent, BorderThickness = new Thickness(3), Opacity = 0 };
                cover.Children.Add(ring);
                var tail = new StackPanel { HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 184 + 14, 0, 0), RenderTransform = tile.Shift };
                tail.Children.Add(new Rectangle { Width = 2, Height = 22, Fill = new SolidColorBrush(Color.FromArgb(0x66, 0xFF, 0xFF, 0xFF)), HorizontalAlignment = HorizontalAlignment.Center });
                tail.Children.Add(new Ellipse { Width = 10, Height = 10, Fill = Brushes.White, HorizontalAlignment = HorizontalAlignment.Center });
                var when = new TextBlock { Text = PlayedWhen(item), FontSize = 14, Margin = new Thickness(0, 10, 0, 0), HorizontalAlignment = HorizontalAlignment.Center };
                when.SetResourceReference(TextBlock.ForegroundProperty, "SubtleBrush");
                Loc.SetKeep(when, true);
                tail.Children.Add(when);
                var column = new Grid { Width = 130, Cursor = Cursors.Hand, Background = Brushes.Transparent };
                column.Children.Add(tail);
                column.Children.Add(cover);
                tile.Root = column;
                tile.Mark = ring;
                break;
            }
        }
        // A click or a tap: another game comes forward; the highlighted one starts (as A does).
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

    /// <summary>Wheel: the highlighted game's artwork, a moment after the highlight settles.</summary>
    private async Task ShowWheelArtAsync()
    {
        if (GameList.SelectedItem is not Game item || _stagePicture == null) return;
        string key = item.Actual.Key;
        if (key == _stageArtKey) return;
        _stageArtKey = key;
        try
        {
            await Task.Delay(140);
            if (_stageArtKey != key || _uiApplied is not ("wheel" or "cartridge" or "blades") || _stagePicture == null) return;
            var picture = await UiArtAsync(item);
            if (_stageArtKey != key || _uiApplied is not ("wheel" or "cartridge" or "blades") || _stagePicture == null) return;
            _stagePicture.ImageSource = picture;
            if (!Theme.ReduceMotion && !Perf.Active && _stageFrame is Border { Child: UIElement inner })
                inner.BeginAnimation(OpacityProperty, new DoubleAnimation(0.15, 1, TimeSpan.FromMilliseconds(300)));
        }
        catch (Exception) { }
    }
}
