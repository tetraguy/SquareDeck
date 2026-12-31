using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using SquareDeck.Services;

namespace SquareDeck.Screens;

/// <summary>
/// 10.6.1: Settings > Themes > Library UI layout. Every library design as a card with a small drawing of it: Default
/// (the library SquareDeck has always had), Big Picture, Desktop and Blades. A picks one.
/// </summary>
public sealed class LibraryUiLayoutScreen : ListScreen
{
    public LibraryUiLayoutScreen() : base("Library UI layout") { }

    protected override void Build()
    {
        string current = UiLayouts.LibraryDesign;
        AddHeader("Layouts");
        var wrap = new WrapPanel { HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 4, 0, 8) };
        Button? focus = null;
        foreach (var design in UiLayouts.LibraryDesigns)
        {
            var d = design;
            bool chosen = d.Id == current;
            var face = new StackPanel { Width = 236, Margin = new Thickness(10) };
            var frame = new Border { Width = 236, Height = 133, CornerRadius = new CornerRadius(10), ClipToBounds = true, Child = Preview(d.Id) };
            frame.SetResourceReference(Border.BackgroundProperty, "BgBrush");
            frame.SetResourceReference(Border.BorderBrushProperty, chosen ? "AccentBrush" : "SubtleBrush");
            frame.BorderThickness = new Thickness(chosen ? 3 : 1);
            face.Children.Add(frame);
            var nameRow = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(2, 10, 0, 2) };
            if (chosen)
            {
                var tick = Ui.Glyph("\uE73E", 16, "AccentBrush");
                tick.Margin = new Thickness(0, 2, 8, 0);
                nameRow.Children.Add(tick);
            }
            nameRow.Children.Add(Ui.Text(d.Name, 18, chosen ? "AccentBrush" : "FgBrush", bold: true));
            face.Children.Add(nameRow);
            var about = Ui.Text(d.About, 12, "SubtleBrush");
            about.TextWrapping = TextWrapping.Wrap;
            about.Height = 50;
            about.TextTrimming = TextTrimming.CharacterEllipsis;
            about.Margin = new Thickness(2, 0, 0, 0);
            face.Children.Add(about);
            var card = new Border { Child = face, CornerRadius = new CornerRadius(Math.Max(Theme.TileCorner, 10)) };
            card.SetResourceReference(Border.BackgroundProperty, "CircleBrush");
            var tile = Ui.Tile(card);
            tile.Margin = new Thickness(6);
            tile.Click += (_, _) =>
            {
                if (d.Id == UiLayouts.LibraryDesign) return;
                UiSound.Select();
                UiLayouts.LibraryDesign = d.Id;
                Rebuild();
                FocusLater(Rows.Children.OfType<WrapPanel>().SelectMany(w => w.Children.OfType<Button>()).ElementAtOrDefault(Array.FindIndex(UiLayouts.LibraryDesigns, x => x.Id == d.Id)));
            };
            if (chosen) focus = tile;
            wrap.Children.Add(tile);
        }
        Rows.Children.Add(wrap);
        AddNote("The Game library opens in the layout you pick here, with any Home UI layout.");
        if (focus != null) FocusLater(focus);
    }

    // ---------------------------------------------------------------- the little drawings

    private const double W = 236, H = 133;

    private static Brush Res(string key) => Application.Current?.Resources[key] as Brush ?? Brushes.Gray;

    /// <summary>Stands in for game artwork: a soft gradient from the highlight color.</summary>
    private static Brush Gradient()
    {
        var accent = (Application.Current?.Resources["AccentBrush"] as SolidColorBrush)?.Color ?? Colors.SteelBlue;
        var g = new LinearGradientBrush(Color.FromArgb(0xFF, (byte)(accent.R * 0.55), (byte)(accent.G * 0.55), (byte)(accent.B * 0.7)), Color.FromRgb(0x2A, 0x30, 0x40), 45);
        g.Freeze();
        return g;
    }

    /// <summary>A small sketch of the library design, in the style's colors.</summary>
    internal static UIElement Preview(string id)
    {
        var c = new Canvas { Width = W, Height = H, ClipToBounds = true };
        Brush panel = Res("CircleBrush"), accent = Res("AccentBrush"), faint = Res("SubtleBrush");
        Brush white = Brushes.White;

        void Box(double x, double y, double w, double h, Brush fill, double r = 2, Brush? stroke = null, double opacity = 1)
        {
            var b = new Rectangle { Width = w, Height = h, RadiusX = r, RadiusY = r, Fill = fill, Opacity = opacity };
            if (stroke != null) { b.Stroke = stroke; b.StrokeThickness = 1.8; }
            Canvas.SetLeft(b, x); Canvas.SetTop(b, y); c.Children.Add(b);
        }
        // A cover: every other one in the panel color, so a row of them reads as separate games.
        void Art(double x, double y, double w, double h, bool ring = false, int n = 0, double opacity = 1) =>
            Box(x, y, w, h, ring || n % 2 == 0 ? Gradient() : panel, 2, ring ? accent : null, opacity);
        void Footer(double left = 10)
        {
            Box(left, H - 14, W - left - 10, 1, faint, 0, null, 0.6);
            Box(W - 72, H - 9, 62, 4, faint, 2, null, 0.6);
        }
        void Head(bool title = true)
        {
            if (title) Box(10, 7, 46, 6, white, 2, null, 0.9);
            Box(W - 36, 8, 26, 4, faint, 2, null, 0.8);
        }
        void Tabs(double x, double y)
        {
            for (int i = 0; i < 4; i++) Box(x + i * 30, y, 24, 3.5, i == 0 ? white : faint, 1, null, i == 0 ? 0.95 : 0.7);
            Box(x, y + 6, 24, 1.5, accent, 0);
        }
        void NameAndPlay(double x, double y, double right)
        {
            Box(x, y, 60, 5, white, 1.5, null, 0.95);
            Box(x, y + 8, 40, 3, faint, 1);
            Box(right - 30, y, 30, 9, accent, 4.5);
        }

        switch (id)
        {
            case "default":
                // Title over a line, sections down the left, chips, a grid of tall covers and the game's card on the right.
                Box(14, 9, 8, 9, white, 1, null, 0.9); Box(26, 10, 44, 7, white, 2, null, 0.9);
                Box(8, 24, W - 16, 1, faint, 0, null, 0.6);
                Box(6, 37, 2, 9, accent, 1); Box(12, 39, 34, 4, accent, 1);
                for (int i = 1; i < 6; i++) Box(12, 39 + i * 11.5 + (i > 3 ? 6 : 0), 22 + (i * 7) % 16, 4, faint, 1, null, 0.85);
                Box(8, 108, 44, 3, panel, 1.5); Box(8, 108, 10, 3, accent, 1.5);
                Box(56, 30, 1, 86, faint, 0, null, 0.5);
                for (int i = 0; i < 5; i++) Box(62 + i * 20, 29, 17, 6, panel, 3);
                Box(63, 43, 22, 3.5, white, 1, null, 0.9);
                Art(62, 50, 21, 31, false, 0); Art(87, 50, 21, 31, false, 1); Art(112, 50, 21, 31, true);
                Box(62, 84, 14, 2.5, faint, 1); Box(87, 84, 18, 2.5, faint, 1); Box(112, 84, 18, 2.5, white, 1, null, 0.9);
                Art(62, 92, 21, 26, false, 2);
                Box(155, 33, 73, 84, panel, 5);
                Box(159, 37, 65, 26, Gradient(), 3);
                Box(159, 67, 30, 4, white, 1, null, 0.9);
                for (int i = 0; i < 6; i++) Box(159 + i % 3 * 22, 74 + i / 3 * 9, 20, 7, Res("BgBrush"), 1.5, null, 0.55);
                Box(159, 93, 65, 7, Res("BgBrush"), 2, null, 0.55); Box(161, 97, 14, 1.5, accent, 0);
                for (int i = 0; i < 3; i++) Box(159, 103 + i * 4.5, 26, 2.5, faint, 1, null, 0.7);
                Footer(8);
                break;

            case "blades": BladeArt.Sketch(c, W, H, library: true, Gradient); break;

            case "bigpicture":
                Head(); Tabs(12, 20);
                for (int i = 0; i < 16; i++) Art(12 + i % 8 * 27, 32 + i / 8 * 37, 23, 33, i == 2, i);
                NameAndPlay(12, 106, W - 12);
                Footer();
                break;

            case "desktop":
                Box(0, 0, 44, H, panel, 0, null, 0.6);
                Box(6, 8, 24, 5, white, 1.5, null, 0.9);
                Box(4, 20, 36, 8, faint, 2, null, 0.35);
                for (int i = 0; i < 4; i++) Box(7, 22.5 + i * 10, 20 + (i * 5) % 9, 3, i == 0 ? white : faint, 1, null, 0.9);
                Box(52, 9, 40, 6, white, 2, null, 0.9); Box(W - 46, 10, 36, 3.5, faint, 1.5);
                for (int i = 0; i < 12; i++)
                {
                    double x = 52 + i % 6 * 30, y = 22 + i / 6 * 44;
                    Art(x, y, 26, 34, i == 1, i); Box(x, y + 37, 16 + (i * 3) % 9, 2.5, faint, 1, null, 0.8);
                }
                Box(52, 108, 50, 4, white, 1.5, null, 0.95); Box(W - 40, 106, 30, 8, accent, 4);
                Footer(50);
                break;

        }
        return c;
    }
}
