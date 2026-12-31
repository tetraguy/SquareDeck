using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using SquareDeck.Services;

namespace SquareDeck.Screens;

/// <summary>
/// Experimental "UI layout" (9.0.30): pick how the whole app is arranged. Each layout is a card with a small drawing of
/// its home screen; A switches to it straight away (Home changes behind this page), B leaves.
/// </summary>
public sealed class UiLayoutScreen : ListScreen
{
    public UiLayoutScreen() : base("Home UI layout") { } // 10.6.1: named for what it changes

    protected override void Build()
    {
        string current = UiLayouts.Current;
        AddHeader("Layouts");
        var wrap = new WrapPanel { HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 4, 0, 8) };
        Button? focus = null;
        foreach (var layout in UiLayouts.All)
        {
            var l = layout;
            bool chosen = l.Id == current;
            var face = new StackPanel { Width = 236, Margin = new Thickness(10) };
            var frame = new Border { Width = 236, Height = 133, CornerRadius = new CornerRadius(10), ClipToBounds = true, Child = Preview(l.Id) };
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
            nameRow.Children.Add(Ui.Text(l.Name, 18, chosen ? "AccentBrush" : "FgBrush", bold: true));
            face.Children.Add(nameRow);
            var about = Ui.Text(l.About, 12, "SubtleBrush");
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
                if (l.Id == UiLayouts.Current) return;
                UiSound.Select();
                UiLayouts.Choose(l.Id, Host.Settings);
                Host.ApplyLook();
                // Settings and other pages are laid out when they open: this page is rebuilt now, the rest follow when opened.
                Rebuild();
                FocusLater(Rows.Children.OfType<WrapPanel>().SelectMany(w => w.Children.OfType<Button>()).ElementAtOrDefault(Array.FindIndex(UiLayouts.All, x => x.Id == l.Id)));
            };
            if (chosen) focus = tile;
            wrap.Children.Add(tile);
        }
        Rows.Children.Add(wrap);

        if (UiLayouts.StylesLocked) AddNote("With this layout, SquareDeck keeps the Switch style: UI styles can be changed with the Classic layout only, so a style can't break the layout's look.");
        // 10.6.1: the "Game library and Settings follow the layout" switch is gone: a Home UI layout changes Home only.
        AddNote("Colors, fonts, sounds and backgrounds still come from your UI style (Settings > Themes). Classic puts everything back where it always was. The Game library has its own choice: Library UI layout, the next row in Settings.");
        if (focus != null) FocusLater(focus);
    }

    // ---------------------------------------------------------------- the little drawings

    private const double W = 236, H = 133;

    /// <summary>A small sketch of the layout's home screen, in the style's colors.</summary>
    internal static UIElement Preview(string id)
    {
        var c = new Canvas { Width = W, Height = H, ClipToBounds = true };
        Brush ink = Res("FgBrush");
        Brush panel = Res("CircleBrush");
        Brush accent = Res("AccentBrush");
        Brush faint = Res("SubtleBrush");

        void Box(double x, double y, double w, double h, Brush fill, double r = 3, Brush? stroke = null, double opacity = 1)
        {
            var b = new Rectangle { Width = w, Height = h, RadiusX = r, RadiusY = r, Fill = fill, Opacity = opacity };
            if (stroke != null) { b.Stroke = stroke; b.StrokeThickness = 1.8; }
            Canvas.SetLeft(b, x); Canvas.SetTop(b, y); c.Children.Add(b);
        }
        void Dot(double x, double y, double d, Brush fill, Brush? stroke = null)
        {
            var e = new Ellipse { Width = d, Height = d, Fill = fill };
            if (stroke != null) { e.Stroke = stroke; e.StrokeThickness = 1.5; }
            Canvas.SetLeft(e, x - d / 2); Canvas.SetTop(e, y - d / 2); c.Children.Add(e);
        }
        void Art(double x, double y, double w, double h, double r = 3, bool ring = false) =>
            Box(x, y, w, h, Gradient(), r, ring ? accent : null);
        void Footer()
        {
            Box(10, H - 18, W - 20, 1, faint, 0, null, 0.6);
            Dot(18, H - 9, 7, faint);
            Box(28, H - 12, 30, 6, panel, 3);
            Box(W - 62, H - 12, 52, 6, faint, 3, null, 0.6);
        }
        void Status(double avatarX = 12)
        {
            Dot(avatarX, 10, 10, accent);
            Box(W - 60, 7, 50, 5, faint, 2, null, 0.8);
        }
        void Buttons(double x, double y, int n, double d, double gap, bool first = true)
        {
            for (int i = 0; i < n; i++) Dot(x + i * (d + gap) + d / 2, y, d, panel, i == 0 && first ? accent : null);
        }

        switch (id)
        {
            case "cinema":
                Art(0, 0, W, H, 0);
                Box(0, 0, W * 0.62, H, Res("BgBrush"), 0, null, 0.55);
                Box(0, H - 52, W, 52, Res("BgBrush"), 0, null, 0.6);
                Dot(12, 10, 10, accent);
                Box(W - 60, 7, 50, 5, faint, 2, null, 0.8);
                Box(14, 46, 40, 3, accent, 1); Box(14, 52, 104, 14, Brushes.White, 3, null, 0.95); Box(14, 70, 70, 3, faint, 1);
                Buttons(132, 82, 8, 7, 4);
                Art(14, 92, 20, 20, 3, true); for (int i = 1; i < 8; i++) Art(14 + i * 24, 94, 18, 18);
                break;
            case "blades":
                Status(); Buttons(22, 11, 8, 7, 3.5);
                BladeArt.Sketch(c, W, H, library: false, Gradient);
                break;
            case "wheel":
                Status(); Buttons(22, 11, 8, 7, 3.5);
                for (int i = 0; i < 7; i++)
                {
                    int away = Math.Abs(i - 3);
                    Box(14, 30 + i * 11.5 - (away == 0 ? 2 : 0), away == 0 ? 62 : 50 - away * 6, away == 0 ? 8 : 4, away == 0 ? Brushes.White : faint, 1.5, null, away == 0 ? 0.95 : 0.85 - away * 0.18);
                }
                Box(9, 60.5, 2, 12, accent, 1);
                Art(92, 24, 132, 60, 3);
                Box(92, 90, 60, 5, Brushes.White, 1.5, null, 0.9); Box(92, 99, 44, 3, faint, 1);
                Box(190, 90, 34, 10, accent, 5);
                break;
            case "magazine":
                Status(); Buttons(22, 11, 8, 7, 3.5);
                Box(14, 28, 26, 3, accent, 1);
                Box(14, 36, 104, 13, Brushes.White, 2, null, 0.95); Box(14, 52, 72, 13, Brushes.White, 2, null, 0.95);
                Box(14, 71, 96, 3, faint, 1); Box(14, 77, 84, 3, faint, 1);
                Box(14, 86, 34, 10, accent, 5); Dot(56, 91, 10, panel);
                Box(171, 27, 54, 78, accent, 0); Art(166, 22, 54, 78, 0);
                for (int i = 0; i < 6; i++) Box(14 + i * 36, 104, 28, 3, i == 2 ? Brushes.White : faint, 1, null, i == 2 ? 0.95 : 0.7);
                Box(86, 109, 28, 1.5, accent, 0);
                break;
            case "timeline":
                Status(); Buttons(22, 11, 8, 7, 3.5);
                Box(0, 77, W, 1, faint, 0, null, 0.6);
                Art(12, 22, 30, 44, 2, true); Box(26.5, 68, 1, 7, faint, 0); Dot(27, 77.5, 5, accent);
                for (int i = 0; i < 7; i++)
                {
                    double tx = 52 + i * 27;
                    Art(tx, 36, 21, 30, 2); Box(tx + 10, 68, 1, 7, faint, 0); Dot(tx + 10.5, 77.5, 3.5, Brushes.White);
                    Box(tx + 2, 83, 17, 2.5, faint, 1, null, 0.7);
                }
                Box(12, 83, 24, 3, Brushes.White, 1, null, 0.9);
                Box(12, 94, 60, 6, Brushes.White, 1.5, null, 0.95); Box(12, 104, 34, 8, accent, 4);
                break;
            case "marquee":
                Status(); Buttons(22, 11, 8, 7, 3.5);
                Art(12, 24, 62, 20, 2); Art(12, 48, 88, 30, 2, true); Art(12, 82, 62, 20, 2);
                Box(112, 36, 100, 12, Brushes.White, 2, null, 0.95); Box(112, 54, 92, 3, faint, 1); Box(112, 60, 78, 3, faint, 1);
                Box(112, 72, 36, 10, accent, 5); Dot(156, 77, 10, panel);
                break;
            case "shelf":
                Status(); Buttons(22, 11, 8, 7, 3.5);
                for (int i = 0; i < 3; i++) Box(14 + i * 10, 34, 8, 50, i % 2 == 0 ? accent : panel, 1, null, 0.85);
                Art(48, 24, 42, 60, 1, true);
                for (int i = 0; i < 12; i++) Box(96 + i * 10, 34, 8, 50, i % 3 == 0 ? accent : panel, 1, null, 0.85);
                Box(8, 84, W - 16, 3, faint, 1);
                Box(14, 93, 60, 6, Brushes.White, 1.5, null, 0.95); Box(14, 103, 34, 8, accent, 4);
                break;
            case "cartridge":
                Status(); Buttons(22, 11, 8, 7, 3.5);
                Box(14, 22, 96, 46, Res("BgBrush"), 5, faint); Art(19, 26, 86, 38, 2);
                Box(120, 26, 80, 9, Brushes.White, 2, null, 0.95); Box(120, 40, 60, 3, faint, 1); Box(120, 50, 36, 10, accent, 5);
                for (int i = 0; i < 7; i++) { double cy = i == 3 ? 72 : 78; Box(22 + i * 28, cy, 22, 26, panel, 2, i == 3 ? accent : null); Art(25 + i * 28, cy + 3, 16, 14, 1); }
                Box(10, 104, W - 20, 5, faint, 2, null, 0.7);
                break;
            case "cascade":
                Status(); Buttons(22, 11, 8, 7, 3.5);
                for (int i = 7; i >= 0; i--) Box(84 + i * 18, 54 - i * 4.5, 31, 44, i % 2 == 0 ? accent : panel, 2, null, Math.Max(0.35, 0.95 - i * 0.08));
                Art(28, 22, 48, 68, 2, true);
                Box(28, 95, 60, 6, Brushes.White, 1.5, null, 0.95); Box(28, 104, 34, 8, accent, 4);
                break;
            case "dashboard2":
            {
                // Tall covers on a curved white floor, going away to the right.
                double floor = H - 20;
                Art(0, 0, W, floor, 0);
                var ground = new Ellipse { Width = W * 2.6, Height = 160, Fill = Brushes.White, Opacity = 0.92 };
                Canvas.SetLeft(ground, -W * 0.9); Canvas.SetTop(ground, 70); c.Children.Add(ground);
                Box(0, floor, W, 20, Res("BgBrush"), 0);
                Box(11, 37, 34, 54, Brushes.White, 2);
                Box(12.5, 38.5, 31, 51, panel, 1);
                double x = 54, w = 28, h = 46;
                for (int i = 0; i < 9; i++)
                {
                    Box(x, 66 - h / 2, w, h, i % 2 == 0 ? accent : panel, 1, null, 0.95);
                    x += w + (i == 0 ? 4 : 1); w *= 0.86; h *= 0.9;
                }
                Box(12, 97, 40, 4, Res("BgBrush"), 1, null, 0.8);
                Dot(10, 9, 9, accent);
                Buttons(W / 2 - 34, 9, 8, 6, 3);
                Box(W - 34, 7, 26, 4, faint, 2, null, 0.8);
                break;
            }
            case "katana":
            {
                // Slanted blades: the open one with its artwork, thin ones after it.
                double floor = H - 20, lean = 18;
                void BladeAt(double x, double w, Brush fill, double opacity = 1) =>
                    c.Children.Add(new Polygon { Fill = fill, Opacity = opacity, Stroke = Res("BgBrush"), StrokeThickness = 1.2,
                        Points = new PointCollection { new(x + lean, 0), new(x + w + lean, 0), new(x + w, floor), new(x, floor) } });
                Box(0, 0, W, floor, Brushes.Black, 0, null, 0.55);
                BladeAt(4, 132, Gradient());
                Box(22, floor - 26, 46, 9, Brushes.White, 2, null, 0.95); // its logo
                Brush[] blades = { accent, panel, faint, panel, accent };
                for (int i = 0; i < 5; i++)
                {
                    BladeAt(136 + i * 20, 20, blades[i], i % 2 == 0 ? 0.55 : 0.9);
                    Box(136 + i * 20 + 13, floor * 0.5, 3, 16, Brushes.White, 1, null, 0.85);
                }
                Dot(10, 9, 9, accent);
                Buttons(W / 2 - 34, 9, 8, 6, 3);
                Box(W - 34, 7, 26, 4, faint, 2, null, 0.8);
                break;
            }
            case "desktop":
                Art(48, 0, W - 48, H * 0.6, 0);
                Box(48, 0, (W - 48) * 0.5, H * 0.6, Res("BgBrush"), 0, null, 0.5);
                Box(0, 0, 48, H, panel, 0); // the sidebar: the name, your picture, the buttons with their names
                Box(6, 7, 8, 8, accent, 2); Box(17, 9, 24, 4, Brushes.White, 1, null, 0.9);
                Dot(11, 24, 9, accent);
                Box(5, 33, 38, 8, accent, 3, null, 0.5);
                for (int i = 0; i < 6; i++) { Dot(10, 37 + i * 10, 5, faint); Box(16, 35.5 + i * 10, 22, 3, faint, 1, null, 0.8); }
                Box(6, 100, 26, 3, faint, 1); Box(5, 106, 38, 7, Res("BgBrush"), 3, null, 0.8);
                Box(58, 20, 60, 10, Brushes.White, 3, null, 0.95); // the logo
                Box(58, 34, 80, 3, faint, 1); Box(58, 39, 70, 3, faint, 1);
                Box(58, 48, 34, 9, accent, 4); Dot(100, 52.5, 9, panel); Dot(113, 52.5, 9, panel);
                for (int i = 0; i < 4; i++) Art(W - 34, 6 + i * 17, 26, 14, 2); // screenshots
                Box(58, 68, 40, 4, Brushes.White, 1, null, 0.9);
                for (int i = 0; i < 6; i++) Art(58 + i * 29, 76, 25, 36);
                break;
            case "deckstation":
                Art(0, 0, W, H, 0);
                Box(0, 0, W * 0.5, H, Res("BgBrush"), 0, null, 0.5);
                Dot(12, 11, 11, accent); // your picture, then the buttons
                Buttons(22, 11, 8, 7, 3.5);
                Box(W - 60, 8, 50, 5, faint, 2, null, 0.8);
                Art(16, 22, 30, 30, 4, true); // the highlighted game, larger
                for (int i = 0; i < 8; i++) Art(50 + i * 22, 22, 19, 19, 3);
                Box(50, 46, 40, 3, Brushes.White, 1, null, 0.9); // its name beside it
                Box(16, 76, 70, 12, Brushes.White, 3, null, 0.95); // its logo
                Box(16, 92, 44, 3, faint, 1);
                Box(16, 99, 44, 10, panel, 5); Dot(70, 104, 10, panel);
                break;
            case "spotlight":
                Box(0, 0, W, H, Gradient(), 0, null, 0.35);
                Dot(12, 11, 11, accent); // your picture, then the buttons
                Buttons(22, 11, 8, 7, 3.5);
                Box(W - 60, 8, 50, 5, faint, 2, null, 0.8);
                Art(14, 28, 34, 50); Art(54, 28, 34, 50);
                Art(96, 22, 44, 62, 4, true); // the game in the spotlight
                Art(148, 28, 34, 50); Art(188, 28, 34, 50);
                Box(98, 88, 40, 5, Brushes.White, 2, null, 0.95); Box(108, 95, 20, 3, faint, 1);
                Box(78, 101, 30, 8, accent, 3); Box(111, 101, 30, 8, panel, 3); Box(144, 101, 16, 8, panel, 3);
                break;
            case "bigpicture":
                Art(0, 0, W, H, 0);
                Box(0, H * 0.42, W, H * 0.58, Res("BgBrush"), 0, null, 0.6);
                Box(W - 74, 8, 50, 5, faint, 2, null, 0.8);
                Dot(W - 12, 10, 10, accent); // your picture, at the right
                Box(8, 50, 46, 4, Brushes.White, 1, null, 0.9); // "Recent Games"
                Art(8, 58, 80, 40, 3, true); // where you left off
                for (int i = 0; i < 5; i++) Art(92 + i * 29, 58, 26, 40);
                Box(8, 102, 34, 4, Brushes.White, 1, null, 0.9); Box(8, 108, 50, 3, faint, 1);
                Buttons(74, 106, 9, 7, 3.5);
                break;
            default: // classic
                Status();
                Box(16, 20, 40, 4, accent, 1);
                Art(16, 28, 64, 42, 3, true); Art(84, 28, 42, 42); Art(130, 28, 42, 42); Art(176, 28, 42, 42);
                Buttons(48, 88, 10, 10, 4.5);
                break;
        }
        Footer();
        return c;
    }

    private static Brush Res(string key) => Application.Current?.Resources[key] as Brush ?? Brushes.Gray;

    /// <summary>Stands in for game artwork: a soft gradient from the highlight color.</summary>
    private static Brush Gradient()
    {
        var accent = (Application.Current?.Resources["AccentBrush"] as SolidColorBrush)?.Color ?? Colors.SteelBlue;
        var g = new LinearGradientBrush(Color.FromArgb(0xFF, (byte)(accent.R * 0.55), (byte)(accent.G * 0.55), (byte)(accent.B * 0.7)),
                                        Color.FromRgb(0x2A, 0x30, 0x40), 45);
        g.Freeze();
        return g;
    }
}
