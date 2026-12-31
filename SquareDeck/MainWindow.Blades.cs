using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using SquareDeck.Services;

namespace SquareDeck;

/// <summary>
/// The "Blades" Home UI layout, after the sheets a games console's menu had in the 2000s (the arrangement only; no
/// names, logos, colors or sounds of theirs). Favorites, Games, Apps and the Game library are curved sheets stacked at
/// the sides (BladeArt.cs); left and right turn them. On the open one is a list of its games, up and down, with the
/// highlighted one's artwork, details and description beside it. Like the other layouts that draw the games
/// themselves (MainWindow.Stage.cs) it follows the hidden games row, so A, X, Y and B do what they always do.
/// </summary>
public partial class MainWindow
{
    private const double BladeTop = 92, BladeBottom = 640;
    private const double BladeListLeft = 186, BladeListWide = 440, BladeListTop = 160, BladeRowTall = 67;
    private const double BladeSideLeft = 652, BladeSideWide = 442;
    private const int BladeRows = 7;

    private Canvas? _bladeSheets;
    private TextBlock? _bladeTitle;
    private string _bladeDrawn = "";
    private int _bladeAt = -1;
    private int _bladeFirst; // the first game showing in the list

    /// <summary>The sheets, in order: the Home views whose buttons are shown, then the Game library (which opens its page).</summary>
    private List<(string Name, HomeView? View)> HomeBlades()
    {
        var list = new List<(string, HomeView?)>();
        if (FavoritesButton >= 0 || _mode == HomeView.Favorites) list.Add((Settings.HomeCollections ? "Collections" : "Favorites", HomeView.Favorites));
        list.Add(("Games", HomeView.Games));
        if (AppsButton >= 0 || _mode == HomeView.Apps) list.Add(("Apps", HomeView.Apps));
        list.Add(("Game library", null));
        return list;
    }

    private void BuildBlades()
    {
        _bladeSheets = new Canvas { Width = 1280, Height = 648, RenderTransform = new TranslateTransform() };
        _bladeDrawn = "";
        _bladeAt = -1;
        _bladeFirst = 0;
        StagePart(_bladeSheets, 0, 0);

        _bladeTitle = new TextBlock { FontSize = 27, FontWeight = FontWeights.SemiBold, IsHitTestVisible = false };
        _bladeTitle.SetResourceReference(TextBlock.ForegroundProperty, "FgBrush");
        StagePart(_bladeTitle, BladeListLeft + 2, BladeTop + 18, 20);
        _stageCount = new TextBlock { FontSize = 15, Width = 200, TextAlignment = TextAlignment.Right, IsHitTestVisible = false };
        _stageCount.SetResourceReference(TextBlock.ForegroundProperty, "SubtleBrush");
        Loc.SetKeep(_stageCount, true);
        StagePart(_stageCount, BladeSideLeft + BladeSideWide - 200, BladeTop + 29, 20);

        _stagePicture = new ImageBrush { Stretch = Stretch.UniformToFill, AlignmentY = AlignmentY.Top };
        var art = new Border { Width = BladeSideWide, Height = 214, CornerRadius = new CornerRadius(6), Background = new SolidColorBrush(Color.FromRgb(0x1C, 0x1F, 0x28)), IsHitTestVisible = false,
                               BorderBrush = new SolidColorBrush(Color.FromArgb(0x60, 0xFF, 0xFF, 0xFF)), BorderThickness = new Thickness(1.5), Child = new Border { CornerRadius = new CornerRadius(5), Background = _stagePicture } };
        _stageFrame = art;
        StagePart(art, BladeSideLeft, BladeListTop, 20);
        DrawHomeBlades(false);
    }

    /// <summary>The sheets for the view that's open, turned with a short slide; drawn only when something about them changed.</summary>
    private void DrawHomeBlades(bool animate)
    {
        if (_bladeSheets == null) return;
        var blades = HomeBlades();
        int open = Math.Max(0, blades.FindIndex(b => b.View == _mode));
        string look = string.Join("|", blades.Select(b => b.Name)) + open + BladeArt.Colors3;
        if (_bladeTitle != null) _bladeTitle.Text = blades[open].Name;
        if (look == _bladeDrawn) return;
        bool turned = _bladeAt >= 0 && _bladeAt != open;
        int from = open > _bladeAt ? 1 : -1;
        _bladeDrawn = look;
        _bladeAt = open;
        if (turned) _bladeFirst = 0;
        BladeArt.Draw(_bladeSheets, 1280, BladeTop, BladeBottom, 24, 46,
            blades.Select((b, i) => new BladeArt.Tab(b.Name, false, () => { if (_screens.Count == 0) TurnToBlade(i); })).ToList(), open);
        if (animate && turned && !Theme.ReduceMotion && !Perf.Active)
            ((TranslateTransform)_bladeSheets.RenderTransform).BeginAnimation(TranslateTransform.XProperty,
                new DoubleAnimation(from * 46, 0, TimeSpan.FromMilliseconds(260)) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } });
    }

    private void TurnToBlade(int index)
    {
        var blades = HomeBlades();
        if (index < 0 || index >= blades.Count) return;
        SetButtonIndex(-1);
        if (blades[index].View is not { } view)
        {
            UiSound.Page();
            Push(SquareDeck.Screens.Switch2LibraryScreen.Create());
        }
        else if (view != _mode)
        {
            UiSound.Page();
            SetMode(view);
        }
    }

    /// <summary>Keeps the highlighted game among the rows that show, scrolling no further than it has to.</summary>
    private void ScrollBlades(int selected, int count)
    {
        if (selected < _bladeFirst) _bladeFirst = selected;
        if (selected >= _bladeFirst + BladeRows) _bladeFirst = selected - BladeRows + 1;
        _bladeFirst = Math.Clamp(_bladeFirst, 0, Math.Max(0, count - BladeRows));
    }

    /// <summary>A line of the list: the cover small and square, the name, and where it's from and when it was last played.</summary>
    private FrameworkElement BladeRow(Game item, StageTile tile)
    {
        var row = new Grid { Width = BladeListWide, Height = BladeRowTall - 5, Background = Brushes.Transparent, Cursor = Cursors.Hand };
        var back = new Border { CornerRadius = new CornerRadius(5), Opacity = 0.16, IsHitTestVisible = false };
        back.SetResourceReference(Border.BackgroundProperty, "FgBrush");
        row.Children.Add(back);
        var lit = new Border { CornerRadius = new CornerRadius(5), BorderThickness = new Thickness(2.5), Opacity = 0, IsHitTestVisible = false };
        lit.SetResourceReference(Border.BorderBrushProperty, "AccentBrush");
        var glow = new Border { CornerRadius = new CornerRadius(4), Opacity = 0.34 };
        glow.SetResourceReference(Border.BackgroundProperty, "AccentBrush");
        lit.Child = glow;
        row.Children.Add(lit);

        var line = new DockPanel { Margin = new Thickness(7, 0, 12, 0), IsHitTestVisible = false };
        var picture = new Grid { Width = 48, Height = 48, Margin = new Thickness(0, 0, 12, 0), VerticalAlignment = VerticalAlignment.Center };
        picture.Children.Add(new Border { CornerRadius = new CornerRadius(4), Background = new SolidColorBrush(Color.FromRgb(0x24, 0x27, 0x30)) });
        Binding From(string path) => new(path) { Source = item, Mode = BindingMode.OneWay };
        if (item.IsActionTile)
            picture.Children.Add(new TextBlock { Text = item.TileGlyph, FontFamily = Ui.IconFont, FontSize = 22, Foreground = Brushes.White, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center });
        else if (item.UsesIcon)
        {
            var wash = new Border { CornerRadius = new CornerRadius(4) };
            wash.SetBinding(Border.BackgroundProperty, From(nameof(Game.TileBackground)));
            var icon = new Image { Stretch = Stretch.Uniform, Margin = new Thickness(7) };
            icon.SetBinding(Image.SourceProperty, From(nameof(Game.Cover)));
            picture.Children.Add(wash);
            picture.Children.Add(icon);
        }
        else
        {
            var cover = new ImageBrush { Stretch = Stretch.UniformToFill };
            BindingOperations.SetBinding(cover, ImageBrush.ImageSourceProperty, From(nameof(Game.Cover)));
            picture.Children.Add(new Border { CornerRadius = new CornerRadius(4), Background = cover });
        }
        DockPanel.SetDock(picture, Dock.Left);
        line.Children.Add(picture);

        var words = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        var name = new TextBlock { Text = item.Name, FontSize = 18, FontWeight = FontWeights.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis };
        name.SetResourceReference(TextBlock.ForegroundProperty, "FgBrush");
        if (!item.IsActionTile) Loc.SetKeep(name, true);
        words.Children.Add(name);
        var game = item.Actual;
        string about = item.IsActionTile ? "" : string.Join("  \u00B7  ", new[] { game.IsGame ? game.SourceName : "", PlayedWhen(item) }.Where(t => t.Length > 0));
        if (about.Length > 0)
        {
            var under = new TextBlock { Text = about, FontSize = 13.5, Margin = new Thickness(0, 2, 0, 0), Opacity = 0.75, TextTrimming = TextTrimming.CharacterEllipsis };
            under.SetResourceReference(TextBlock.ForegroundProperty, "FgBrush");
            Loc.SetKeep(under, true);
            words.Children.Add(under);
        }
        line.Children.Add(words);
        row.Children.Add(line);
        tile.Mark = lit;
        return row;
    }

    /// <summary>The details beside the list, under the artwork: the name, its details, its description and genres.</summary>
    private void ArrangeBlades()
    {
        EnsureDeskParts();
        Pin(StylePanel, BladeSideLeft, BladeListTop + 214 + 12, HorizontalAlignment.Left, VerticalAlignment.Top);
        StyleTitle.FontSize = 27;
        StyleTitle.MaxWidth = StyleInfo.MaxWidth = BladeSideWide;
        StyleTitle.TextWrapping = StyleInfo.TextWrapping = TextWrapping.Wrap;
        StyleTitle.MaxHeight = 72;
        StyleLogo.MaxHeight = 60;
        _deskAbout!.MaxHeight = 21 * 5 + 2;
        _deskAbout.MaxWidth = _deskTags!.MaxWidth = BladeSideWide;
        _actions!.Visibility = Visibility.Collapsed; // A plays, X and Y have the rest: left and right turn the sheets here
        _ = ShowDeskDetailsAsync();
    }

    /// <summary>Left and right turn the sheets, up and down go through the list. Above it are the round buttons, under it the footer.</summary>
    private bool BladesNav(NavAction action, int viewButton)
    {
        switch (action)
        {
            case NavAction.Left or NavAction.Right:
                TurnToBlade(Math.Max(0, HomeBlades().FindIndex(b => b.View == _mode)) + (action == NavAction.Right ? 1 : -1));
                return true;
            case NavAction.Up:
                if (GameList.SelectedIndex > 0) MoveSelection(-1); else SetButtonIndex(viewButton);
                return true;
            case NavAction.Down:
                if (GameList.SelectedIndex < _view.Count - 1) MoveSelection(+1);
                else if (FooterButtons().Count > 0) { _stopReturnIndex = -1; SetStopFocus(true); }
                return true;
        }
        return false;
    }
}
