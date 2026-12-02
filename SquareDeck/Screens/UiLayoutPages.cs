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

    /// <summary>The width of the sections pane for this layout (Side Rail slimmer).</summary>
    public static double NavWidth(double asked) => !On ? asked : UiLayouts.Current switch
    {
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

        // Something drawn behind a pane (0 the sections, 2 the page), under its content, wherever the layout put that pane.
        void Behind(FrameworkElement e, int which)
        {
            e.IsHitTestVisible = false;
            UIElement pane = which == 0 ? left : page;
            Grid.SetColumn(e, Grid.GetColumn(pane));
            Grid.SetRow(e, Grid.GetRow(pane));
            // The sections across the top or bottom, or on the right: the panel hugs them instead of reaching off the left edge.
            if (which == 0 && left.Uid is "top" or "bottom" or "right") e.Margin = new Thickness(6, 2, 6, 2);
            shell.Children.Insert(0, e);
        }
        Border Panel(Color fill, CornerRadius corner, Thickness margin) =>
            new() { Background = new SolidColorBrush(fill), CornerRadius = corner, Margin = margin };

        switch (UiLayouts.Current)
        {
        }
    }
}
