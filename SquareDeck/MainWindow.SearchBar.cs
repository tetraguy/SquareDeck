using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using SquareDeck.Services;

namespace SquareDeck;

/// <summary>
/// 9.3.0: search on Home. A round magnifier beside your profile (and the page's name, in Classic) that opens out into a
/// search bar when the highlight (or the mouse) is on it, so the top stays tidy; it opens the same search as the Start /
/// Menu button. It's one of the top-bar stops (up from the games, then left
/// or right), and it hides itself where the top bar is busy (tabs on top). Settings > Looks > Home touches turns it off.
/// </summary>
public partial class MainWindow
{
    private Button? _searchBar;
    private TextBlock? _searchText;

    public static bool HomeSearchBar
    {
        get => Labs.Get("home.search", "1") == "1";
        set => Labs.Put("home.search", value ? "1" : "0");
    }

    private Button SearchBar => _searchBar ??= BuildSearchBar();

    private Button BuildSearchBar()
    {
        // The pill: a soft fill in the text color, a ring when the highlight is on it, the magnifier, the words, and the
        // Menu button's mark on the right as a reminder of the shortcut.
        var template = new ControlTemplate(typeof(Button));
        var root = new FrameworkElementFactory(typeof(Grid));
        var fill = new FrameworkElementFactory(typeof(Border));
        fill.SetValue(Border.CornerRadiusProperty, new CornerRadius(22));
        fill.SetResourceReference(Border.BackgroundProperty, "FgBrush");
        fill.SetValue(UIElement.OpacityProperty, 0.12);
        root.AppendChild(fill);
        var ring = new FrameworkElementFactory(typeof(Border), "Ring");
        ring.SetValue(Border.CornerRadiusProperty, new CornerRadius(22));
        ring.SetValue(Border.BorderThicknessProperty, new Thickness(3));
        ring.SetValue(Border.BorderBrushProperty, Brushes.Transparent);
        root.AppendChild(ring);
        var content = new FrameworkElementFactory(typeof(ContentPresenter));
        content.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
        root.AppendChild(content);
        template.VisualTree = root;
        var selected = new Trigger { Property = FrameworkElement.TagProperty, Value = "selected" };
        selected.Setters.Add(new Setter(Border.BorderBrushProperty, new DynamicResourceExtension("RingBrush"), "Ring"));
        template.Triggers.Add(selected);
        var hover = new Trigger { Property = UIElement.IsMouseOverProperty, Value = true };
        hover.Setters.Add(new Setter(Border.BorderBrushProperty, new DynamicResourceExtension("SubtleBrush"), "Ring"));
        template.Triggers.Add(hover);

        var line = new DockPanel { LastChildFill = true };
        var key = new Border { CornerRadius = new CornerRadius(6), BorderThickness = new Thickness(1.5), Padding = new Thickness(5, 1, 5, 2), Margin = new Thickness(10, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center, Opacity = 0.75 };
        key.SetResourceReference(Border.BorderBrushProperty, "SubtleBrush");
        var mark = new TextBlock { Text = "\uE700", FontFamily = Ui.IconFont, FontSize = 11 };
        mark.SetResourceReference(TextBlock.ForegroundProperty, "SubtleBrush");
        key.Child = mark;
        DockPanel.SetDock(key, Dock.Right);
        line.Children.Add(key);
        var glass = _searchGlass = new TextBlock { Text = "\uE721", FontFamily = Ui.IconFont, FontSize = 17, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 1, 10, 0) };
        glass.SetResourceReference(TextBlock.ForegroundProperty, "FgBrush");
        DockPanel.SetDock(glass, Dock.Left);
        line.Children.Add(glass);
        _searchText = new TextBlock { FontSize = 16, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis };
        _searchText.SetResourceReference(TextBlock.ForegroundProperty, "SubtleBrush");
        line.Children.Add(_searchText);

        _searchKey = key;
        var button = new Button { Template = template, Content = line, Height = 44, Width = Folded, Focusable = false, Cursor = System.Windows.Input.Cursors.Hand, VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Left, ToolTip = "Search", Margin = new Thickness(26, 0, 0, 0) };
        button.Click += (_, _) => Push(new SquareDeck.Screens.SearchScreen());
        button.MouseEnter += (_, _) => UpdateSearchBarOpen();
        button.MouseLeave += (_, _) => UpdateSearchBarOpen();
        // Beside your profile picture (and Classic's page name), so opening out pushes nothing else about.
        if (AvatarButton.Parent is Panel left) left.Children.Add(button);
        else TopBar.Children.Add(button);
        _searchOpen = true; // so the first update folds it
        return button;
    }

    /// <summary>After Settings turns it on or off.</summary>
    public void ApplySearchBar() => PlaceSearchBar(_uiApplied ?? "classic");

    private const double Folded = 44, Open = 320;
    private Border? _searchKey;
    private TextBlock? _searchGlass;
    private bool _searchOpen;

    /// <summary>Shown or not for this layout (called from ApplyUiLayout every time), folded to its icon.</summary>
    private void PlaceSearchBar(string layout)
    {
        var bar = SearchBar;
        bar.Visibility = HomeSearchBar && !TabsOnTop ? Visibility.Visible : Visibility.Collapsed;
        UpdateSearchBarText();
        UpdateSearchBarOpen();
    }

    /// <summary>Opens out into the bar while it's highlighted or under the mouse; just the magnifier otherwise.</summary>
    private void UpdateSearchBarOpen()
    {
        if (_searchBar == null || _searchText == null || _searchKey == null) return;
        bool desk = _topArranged == "desktop"; // 10.5.0: always open at the bottom of Desktop's sidebar
        bool open = desk || _searchBar.Tag as string == "selected" || _searchBar.IsMouseOver;
        if (open == _searchOpen) return;
        _searchOpen = open;
        _searchText.Visibility = _searchKey.Visibility = open ? Visibility.Visible : Visibility.Collapsed;
        // Folded, the magnifier sits in the middle of the circle (it was squeezed by the room kept for the words).
        if (_searchBar.Content is FrameworkElement line) line.Margin = open ? new Thickness(14, 0, 10, 0) : new Thickness(13, 0, 0, 0);
        if (_searchGlass != null) _searchGlass.Margin = open ? new Thickness(0, 1, 10, 0) : new Thickness(0, 1, 0, 0);
        double to = open ? (desk ? 200 : Open) : Folded;
        if (Settings.ReduceMotion) { _searchBar.BeginAnimation(WidthProperty, null); _searchBar.Width = to; return; }
        _searchBar.BeginAnimation(WidthProperty, new System.Windows.Media.Animation.DoubleAnimation(to, TimeSpan.FromMilliseconds(open ? 200 : 150))
        {
            EasingFunction = new System.Windows.Media.Animation.CubicEase { EasingMode = System.Windows.Media.Animation.EasingMode.EaseOut }
        });
    }

    private void UpdateSearchBarText()
    {
        if (_searchText != null) _searchText.Text = "Search games, apps and settings";
    }
}
