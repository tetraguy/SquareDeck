using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Shapes;
using SquareDeck.Services;

namespace SquareDeck.Screens;

/// <summary>
/// Experimental "UI layout" on the pages with sections down the left (9.0.31): Stores, Captures, Multimedia, News,
/// Friends, the Switch 2 style library, installed apps, notes, the play pages and the rest drawn with
/// <see cref="Switch2Pages.Shell"/>. The sections stay on the left, so moving through a page with the controller is
/// exactly as before; what changes is how the two panes are drawn, to match the home screen's layout.
/// </summary>
internal static class UiLayoutPages
{
    public static bool On => UiLayouts.Active && UiLayouts.PagesFollow;

    /// <summary>The width of the sections pane for this layout (Side Rail and Game Wall slimmer, Library List wider).</summary>
    public static double NavWidth(double asked) => !On ? asked : UiLayouts.Current switch
    {
        "rail" or "wall" or "living" => Math.Min(asked, 222),
        "list" => Math.Max(asked, 300),
        _ => asked
    };

    /// <summary>Draws the two panes the layout's way: a panel, cards, a slanted pane, a half pill, glass and so on.</summary>
    public static void Dress(Grid shell, Grid left, Rectangle divider, UIElement page)
    {
        if (!On) return;
        var res = Application.Current.Resources;
        Color accent = (res["AccentBrush"] as SolidColorBrush)?.Color ?? Colors.SteelBlue;
        Color circle = (res["CircleBrush"] as SolidColorBrush)?.Color ?? Color.FromRgb(0x40, 0x40, 0x46);
        Color bg = (res["BgBrush"] as SolidColorBrush)?.Color ?? Colors.Black;
        Color A(Color c, byte alpha) => Color.FromArgb(alpha, c.R, c.G, c.B);

        // Something drawn behind a pane (column 0 the sections, column 2 the page), under its content.
        void Behind(FrameworkElement e, int column)
        {
            e.IsHitTestVisible = false;
            Grid.SetColumn(e, column);
            shell.Children.Insert(0, e);
        }
        Border Panel(Color fill, CornerRadius corner, Thickness margin) =>
            new() { Background = new SolidColorBrush(fill), CornerRadius = corner, Margin = margin };

        switch (UiLayouts.Current)
        {
            case "topshelf":
                // A soft rounded panel behind the sections, a band of the highlight color across the top of the page.
                Behind(Panel(A(circle, 0x70), new CornerRadius(26), new Thickness(-10, 0, 8, 10)), 0);
                Behind(new Border { Height = 140, VerticalAlignment = VerticalAlignment.Top, Background = new LinearGradientBrush(A(accent, 0x28), A(accent, 0), 90) }, 2);
                divider.Visibility = Visibility.Hidden;
                break;
            case "orbit":
                // A faint ring behind the page.
                Behind(new Ellipse { Width = 900, Height = 260, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Bottom,
                                     Margin = new Thickness(0, 0, 0, -60), Stroke = new SolidColorBrush(A(accent, 0x40)), StrokeThickness = 2,
                                     Fill = new RadialGradientBrush(A(accent, 0x1C), A(accent, 0)) }, 2);
                break;
            case "spatial":
                // Both panes as frosted glass.
                foreach (var col in new[] { 0, 2 })
                {
                    var pane = Panel(Color.FromArgb(0x22, 0xFF, 0xFF, 0xFF), new CornerRadius(28), col == 0 ? new Thickness(-10, 0, 8, 10) : new Thickness(-4, 0, 0, 10));
                    pane.BorderBrush = new SolidColorBrush(Color.FromArgb(0x44, 0xFF, 0xFF, 0xFF));
                    pane.BorderThickness = new Thickness(1);
                    Behind(pane, col);
                }
                divider.Visibility = Visibility.Hidden;
                break;
            case "living":
            case "rail":
                // A solid rail behind the sections, the accent bar at its edge.
                Behind(Panel(A(circle, 0xC8), new CornerRadius(0, 18, 18, 0), new Thickness(-26, -4, 6, 0)), 0);
                divider.Fill = new SolidColorBrush(A(accent, 0x90));
                divider.Width = 2;
                break;
            case "hero":
                // A glow from the top left of the page.
                Behind(new Ellipse { Width = 760, Height = 420, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top,
                                     Margin = new Thickness(-220, -200, 0, 0), Fill = new RadialGradientBrush(A(accent, 0x3C), A(accent, 0)) }, 2);
                break;
            case "bento":
            case "light":
                // Two cards side by side.
                Behind(Panel(A(circle, UiLayouts.Current == "light" ? (byte)0xFF : (byte)0x9C), new CornerRadius(22), new Thickness(-8, 0, 6, 10)), 0);
                Behind(Panel(A(circle, UiLayouts.Current == "light" ? (byte)0xB0 : (byte)0x48), new CornerRadius(22), new Thickness(-6, 0, 0, 10)), 2);
                divider.Visibility = Visibility.Hidden;
                left.Margin = new Thickness(6, 8, 0, 0);
                break;
            case "coverflow":
                // A floor of light under the page, a line that fades out at both ends between the panes.
                Behind(new Border { Height = 180, VerticalAlignment = VerticalAlignment.Bottom, Background = new LinearGradientBrush(A(accent, 0), A(accent, 0x22), 90) }, 2);
                divider.Fill = new LinearGradientBrush(new GradientStopCollection { new(A(accent, 0), 0), new(A(accent, 0xA0), 0.5), new(A(accent, 0), 1) }, 90);
                break;
            case "list":
                // A tab-like accent line between the panes.
                divider.Fill = new SolidColorBrush(accent);
                divider.Width = 3;
                divider.RadiusX = divider.RadiusY = 1.5;
                break;
            case "diagonal":
                // The sections on a slanted pane.
                Behind(new Polygon { Points = { new Point(0, 0), new Point(1, 0), new Point(0.86, 1), new Point(0, 1) }, Stretch = Stretch.Fill,
                                     Margin = new Thickness(-26, -4, -30, 0), Fill = new LinearGradientBrush(A(accent, 0x40), A(bg, 0xE0), 0) }, 0);
                divider.Visibility = Visibility.Hidden;
                break;
            case "arc":
                // The sections in a half pill, rounded on the page's side.
                Behind(Panel(A(circle, 0x8C), new CornerRadius(0, 60, 60, 0), new Thickness(-26, 10, 2, 16)), 0);
                divider.Visibility = Visibility.Hidden;
                break;
            case "cinema":
                // Frosted glass over the wallpaper or artwork.
                var glass = Panel(Color.FromArgb(0x70, 0, 0, 0), new CornerRadius(18), new Thickness(-10, 0, 8, 10));
                glass.BorderBrush = new SolidColorBrush(Color.FromArgb(0x30, 0xFF, 0xFF, 0xFF));
                glass.BorderThickness = new Thickness(1);
                Behind(glass, 0);
                divider.Visibility = Visibility.Hidden;
                break;
            case "stack":
                // The sections on a card with two more peeking out behind it, like a deck.
                for (int k = 2; k >= 0; k--)
                {
                    var card = Panel(A(circle, (byte)(0x9C - k * 0x26)), new CornerRadius(20), new Thickness(-8 + k * 10, 4 + k * 6, 10 - k * 10, 12 + k * 4));
                    if (k == 0 && !Perf.Active) card.Effect = new DropShadowEffect { BlurRadius = 18, ShadowDepth = 4, Opacity = 0.3 };
                    if (k > 0) card.RenderTransform = new RotateTransform(k * 1.6);
                    Behind(card, 0);
                }
                divider.Visibility = Visibility.Hidden;
                left.Margin = new Thickness(4, 10, 0, 0);
                break;
            case "ps":
                // No panel: the sections float over a soft glow, a thin line between them and the page.
                Behind(new Ellipse { Width = 900, Height = 520, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top,
                                     Margin = new Thickness(-300, -260, 0, 0), Fill = new RadialGradientBrush(A(accent, 0x30), A(accent, 0)) }, 2);
                divider.Fill = new SolidColorBrush(Color.FromArgb(0x40, 0xFF, 0xFF, 0xFF));
                break;
            case "xbox":
                // The sections on a dark, slightly see-through panel with square-ish corners.
                var xpanel = Panel(Color.FromArgb(0xA8, (byte)(bg.R * 0.6), (byte)(bg.G * 0.6), (byte)(bg.B * 0.6)), new CornerRadius(8), new Thickness(-10, 0, 8, 10));
                Behind(xpanel, 0);
                divider.Visibility = Visibility.Hidden;
                break;
            case "bigpicture":
                // A solid darker column, edge to edge, with the highlight color's line beside it.
                Behind(Panel(Color.FromArgb(0xF0, (byte)(bg.R * 0.7 + 6), (byte)(bg.G * 0.7 + 8), (byte)(bg.B * 0.7 + 14)), new CornerRadius(0), new Thickness(-26, -4, 6, -12)), 0);
                divider.Fill = new SolidColorBrush(A(accent, 0x80));
                divider.Margin = new Thickness(0, 0, 18, 0);
                break;
            case "wall":
                // A faint grid of squares behind the page, like the wall of covers.
                var tile = new DrawingBrush(new GeometryDrawing(new SolidColorBrush(A(accent, 0x14)), null, new RectangleGeometry(new Rect(0, 0, 40, 40), 6, 6)))
                {
                    TileMode = TileMode.Tile, Viewport = new Rect(0, 0, 52, 52), ViewportUnits = BrushMappingMode.Absolute, Viewbox = new Rect(0, 0, 52, 52),
                    ViewboxUnits = BrushMappingMode.Absolute
                };
                Behind(new Rectangle { Fill = tile, Opacity = 0.9 }, 2);
                break;
        }
    }
}
