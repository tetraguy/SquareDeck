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
    public UiLayoutScreen() : base("UI layout") { }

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
                UiLayouts.Choose(l.Id);
                Host.ApplyLook();
                // Settings and other pages are laid out when they open: this page is rebuilt now, the rest follow when opened.
                Rebuild();
                FocusLater(Rows.Children.OfType<WrapPanel>().SelectMany(w => w.Children.OfType<Button>()).ElementAtOrDefault(Array.FindIndex(UiLayouts.All, x => x.Id == l.Id)));
            };
            if (chosen) focus = tile;
            wrap.Children.Add(tile);
        }
        Rows.Children.Add(wrap);

        AddHeader("Options");
        AddRow("Game library and Settings follow the layout", UiLayouts.PagesFollow ? "On" : "Off", "\uE8A9", click: () =>
        {
            UiLayouts.PagesFollow = !UiLayouts.PagesFollow;
            if (UiLayouts.PagesFollow) UiLayouts.LibraryFollows = true;
            Rebuild();
        }, subtitle: "Each layout comes with a library layout, a Settings view and page decorations to match. Off: they keep the ones you chose");
        var now = UiLayouts.CurrentLayout;
        if (now.Id != "classic" && UiLayouts.PagesFollow)
        {
            string lib = LibraryScreen.Layouts.FirstOrDefault(x => x.Id == now.Library).Name ?? now.Library;
            string set = SettingsScreen.Layouts.FirstOrDefault(x => x.Id == now.Settings).Name ?? now.Settings;
            AddNote($"{now.Name} uses the {lib} library layout and the {set} Settings view.");
        }
        AddNote("Colors, fonts, sounds and backgrounds still come from your UI style (Settings > Themes). Classic puts everything back where it always was.");
        if (focus != null) FocusLater(focus);
    }

    // ---------------------------------------------------------------- the little drawings

    private const double W = 236, H = 133;

    /// <summary>A small sketch of the layout's home screen, in the style's colors.</summary>
    internal static UIElement Preview(string id)
    {
        var c = new Canvas { Width = W, Height = H, ClipToBounds = true };
        bool light = id == "light";
        if (light) c.Background = new SolidColorBrush(Color.FromRgb(0xEE, 0xF0, 0xF4));
        Brush ink = light ? new SolidColorBrush(Color.FromRgb(0x1B, 0x1E, 0x24)) : Res("FgBrush");
        Brush panel = light ? Brushes.White : Res("CircleBrush");
        Brush accent = Res("AccentBrush");
        Brush faint = light ? new SolidColorBrush(Color.FromRgb(0xC9, 0xCE, 0xD8)) : Res("SubtleBrush");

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
        void Poly(Brush fill, double opacity, params double[] xy)
        {
            var p = new Polygon { Fill = fill, Opacity = opacity };
            for (int i = 0; i + 1 < xy.Length; i += 2) p.Points.Add(new Point(xy[i], xy[i + 1]));
            c.Children.Add(p);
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
            case "rail":
                Box(0, 0, 22, H - 18, panel, 0, null, 0.9);
                Dot(11, 10, 10, accent);
                for (int i = 0; i < 7; i++) Dot(11, 28 + i * 12, 6, i == 0 ? accent : faint);
                Box(W - 60, 7, 50, 5, faint, 2, null, 0.8);
                Box(34, 18, 60, 7, accent, 2);
                Art(34, 32, 30, 30); Art(68, 32, 52, 30, 3, true); Art(124, 32, 30, 30); Art(158, 32, 30, 30); Art(192, 32, 30, 30);
                Box(34, 72, 70, 5, ink, 2, null, 0.8); Box(34, 81, 50, 4, faint, 2);
                break;
            case "hero":
                Status();
                Box(16, 20, 40, 3, accent, 1); Box(16, 26, 92, 11, ink, 3); Box(16, 42, 64, 3, faint, 1);
                Art(16, 54, 32, 32, 3, true); Art(52, 58, 26, 26); Art(82, 58, 26, 26); Art(112, 58, 26, 26);
                Box(58, 95, 120, 14, panel, 7);
                Buttons(66, 102, 9, 8, 4.6);
                break;
            case "bento":
                Dot(12, 10, 10, accent);
                Box(22, 6, 22, 8, accent, 4); for (int i = 0; i < 7; i++) Dot(52 + i * 9, 10, 5, faint);
                Box(W - 60, 7, 50, 5, faint, 2, null, 0.8);
                Art(10, 22, 100, 88, 5, true); Box(16, 92, 44, 6, Brushes.White, 2, null, 0.9);
                Art(116, 22, 52, 42, 4); Art(172, 22, 54, 42, 4); Art(116, 68, 52, 42, 4); Box(172, 68, 54, 42, panel, 4);
                break;
            case "coverflow":
                Status();
                Poly(Gradient(), 0.55, 18, 28, 44, 32, 44, 62, 18, 66);
                Poly(Gradient(), 0.8, 50, 24, 80, 28, 80, 66, 50, 70);
                Poly(Gradient(), 0.8, 156, 28, 186, 24, 186, 70, 156, 66);
                Poly(Gradient(), 0.55, 192, 32, 218, 28, 218, 66, 192, 62);
                Art(88, 18, 60, 58, 3, true);
                Box(84, 82, 68, 6, accent, 2); Box(94, 91, 48, 3, faint, 1);
                Buttons(66, 103, 9, 8, 4.6);
                break;
            case "list":
                Dot(12, 10, 10, accent);
                Box(22, 6, 22, 8, accent, 4); for (int i = 0; i < 7; i++) Dot(52 + i * 9, 10, 5, faint);
                Box(W - 60, 7, 50, 5, faint, 2, null, 0.8);
                for (int i = 0; i < 4; i++)
                {
                    double y = 24 + i * 22;
                    Box(8, y, 82, 18, i == 0 ? panel : Brushes.Transparent, 4, i == 0 ? accent : null);
                    Art(11, y + 2, 14, 14, 2);
                    Box(30, y + 5, 40, 4, ink, 2, null, 0.85); Box(30, y + 11, 28, 3, faint, 1);
                }
                Art(98, 22, 128, 88, 6);
                Box(106, 92, 60, 7, Brushes.White, 2, null, 0.9);
                break;
            case "diagonal":
                Art(0, 0, W, H - 18, 0);
                Poly(Res("BgBrush"), 0.96, 0, 0, 104, 0, 76, H - 18, 0, H - 18);
                Dot(12, 10, 10, accent);
                Box(W - 66, 5, 58, 9, panel, 4, null, 0.85);
                Box(12, 26, 36, 3, accent, 1); Box(12, 32, 66, 10, accent, 3); Box(12, 47, 54, 3, faint, 1);
                for (int i = 0; i < 10; i++) Box(12 + (i % 5) * 13, 58 + (i / 5) * 13, 10, 10, panel, 3, i == 0 ? accent : null);
                Art(128, 78, 24, 24, 3, true); Art(156, 82, 20, 20); Art(180, 82, 20, 20); Art(204, 82, 20, 20);
                break;
            case "arc":
                Status();
                Box(88, 12, 60, 7, accent, 2);
                Art(36, 30, 38, 38); Art(82, 26, 72, 46, 3, true); Art(162, 30, 38, 38);
                for (int i = 0; i < 10; i++)
                {
                    double t = i / 9.0 * 2 - 1;
                    Dot(30 + i * 19.5, 92 + 16 * t * t, 9, panel, i == 0 ? accent : null);
                }
                break;
            case "light":
                Dot(12, 10, 10, accent);
                Box(W - 60, 7, 50, 5, faint, 2, null, 0.8);
                Art(10, 20, 140, 66, 7, true);
                Box(18, 70, 50, 6, Brushes.White, 2, null, 0.9);
                Art(156, 20, 70, 32, 6); Art(156, 56, 33, 30, 6); Art(193, 56, 33, 30, 6);
                Box(10, 92, 22, 9, ink, 5);
                for (int i = 0; i < 8; i++) Box(36 + i * 13, 92, 10, 9, Brushes.White, 5, faint);
                break;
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
            case "stack":
                Status();
                for (int k = 3; k >= 1; k--)
                {
                    var card = new Rectangle { Width = 58 - k * 4, Height = 58 - k * 4, RadiusX = 4, RadiusY = 4, Fill = Gradient(), Opacity = 1 - k * 0.2,
                                               RenderTransformOrigin = new Point(0.5, 1), RenderTransform = new RotateTransform(k * 6) };
                    Canvas.SetLeft(card, 34 + k * 12); Canvas.SetTop(card, 24 + k * 2); c.Children.Add(card);
                }
                Art(30, 22, 60, 60, 4, true);
                Box(128, 32, 40, 3, accent, 1); Box(128, 38, 84, 11, ink, 3); Box(128, 54, 66, 3, faint, 1); Box(128, 61, 30, 3, faint, 1, null, 0.6);
                Buttons(66, 100, 9, 8, 4.6);
                break;
            case "ps":
                Art(0, 0, W, H, 0);
                Box(0, 0, W * 0.6, H, Res("BgBrush"), 0, null, 0.55);
                Dot(12, 10, 10, accent);
                Box(24, 6, 24, 7, Brushes.White, 3, null, 0.9); Box(52, 7, 18, 5, faint, 2); Box(74, 7, 18, 5, faint, 2);
                Box(W - 60, 7, 50, 5, faint, 2, null, 0.8);
                Art(14, 22, 20, 20, 3, true); for (int i = 1; i < 8; i++) Art(16 + i * 21, 24, 16, 16);
                Box(14, 54, 70, 16, Brushes.White, 3, null, 0.9);
                Box(14, 74, 60, 3, faint, 1);
                Box(14, 84, 36, 11, Brushes.White, 5); Dot(58, 89.5, 11, panel); Dot(72, 89.5, 11, panel);
                break;
            case "xbox":
                Art(0, 0, W, 76, 0);
                Box(0, 40, W, 40, Res("BgBrush"), 0, null, 0.55);
                Status();
                Box(14, 22, 52, 6, ink, 2, null, 0.9);
                Art(14, 34, 52, 30, 3, true); for (int i = 0; i < 6; i++) Art(70 + i * 26, 37, 23, 27);
                for (int i = 0; i < 12; i++) Box(14 + (i % 6) * 35, 74 + (i / 6) * 13, 32, 10, panel, 2, i == 0 ? accent : null);
                break;
            case "bigpicture":
                Box(0, 0, W, 18, panel, 0, null, 0.7);
                Status();
                Box(14, 22, 44, 3, faint, 1);
                Art(14, 28, 34, 48, 3, true); for (int i = 1; i < 6; i++) Art(16 + i * 38, 30, 32, 44);
                Box(14, 82, 70, 7, ink, 2, null, 0.9); Box(14, 92, 50, 3, faint, 1);
                var play = new Rectangle { Width = 34, Height = 10, RadiusX = 5, RadiusY = 5, Fill = new SolidColorBrush(Color.FromRgb(0x60, 0xB0, 0x26)) };
                Canvas.SetLeft(play, 14); Canvas.SetTop(play, 98); c.Children.Add(play);
                Box(0, 40, 6, 30, panel, 3);
                break;
            case "topshelf":
                Art(0, 0, W, 70, 0);
                Box(0, 44, W, 30, Res("BgBrush"), 0, null, 0.5);
                Dot(12, 10, 10, accent);
                Box(84, 6, 22, 8, Brushes.White, 4, null, 0.9); for (int i = 0; i < 5; i++) Dot(116 + i * 9, 10, 5, faint);
                Box(W - 46, 7, 36, 5, faint, 2, null, 0.8);
                Box(14, 46, 80, 10, Brushes.White, 3, null, 0.95); Box(14, 60, 56, 3, faint, 1);
                Art(14, 76, 30, 30, 8, true); for (int i = 1; i < 7; i++) Art(16 + i * 33, 78, 27, 27, 7);
                break;
            case "living":
                Art(80, 0, W - 80, 64, 0);
                Box(80, 0, 80, 64, Res("BgBrush"), 0, null, 0.6);
                Box(0, 0, 22, H - 18, panel, 0, null, 0.9);
                Dot(11, 10, 10, accent);
                for (int i = 0; i < 7; i++) Dot(11, 28 + i * 12, 6, i == 0 ? accent : faint);
                Box(32, 18, 70, 9, ink, 3, null, 0.9); Box(32, 31, 50, 3, faint, 1);
                Box(32, 44, 34, 3, ink, 1, null, 0.8);
                Art(32, 50, 24, 24, 3, true); for (int i = 1; i < 7; i++) Art(32 + i * 28, 50, 24, 24);
                Box(32, 80, 26, 3, faint, 1);
                for (int i = 0; i < 9; i++) Box(32 + i * 20, 86, 16, 12, panel, 2, null, 0.6);
                break;
            case "orbit":
                Status();
                var ring = new Ellipse { Width = 196, Height = 56, Stroke = accent, StrokeThickness = 1, Opacity = 0.4 };
                Canvas.SetLeft(ring, 20); Canvas.SetTop(ring, 22); c.Children.Add(ring);
                foreach (var (x, y, s, o) in new[] { (36.0, 26.0, 18.0, 0.35), (186, 26, 18, 0.35), (58, 40, 26, 0.6), (154, 40, 26, 0.6) })
                    Box(x, y, s, s, Gradient(), 3, null, o);
                Art(90, 34, 54, 54, 4, true);
                Box(84, 92, 68, 6, accent, 2);
                Buttons(66, 106, 9, 7, 5);
                break;
            case "spatial":
                c.Background = new LinearGradientBrush(Color.FromRgb(0x2A, 0x34, 0x50), Color.FromRgb(0x50, 0x34, 0x58), 30);
                Status();
                Box(26, 18, 184, 76, Brushes.White, 12, Brushes.White, 0.16);
                for (int r = 0; r < 2; r++) for (int i = 0; i < 4; i++) Art(34 + i * 22, 30 + r * 24, 19, 19, 5, r == 0 && i == 0);
                Box(130, 40, 66, 8, Brushes.White, 3, null, 0.9); Box(130, 54, 48, 3, Brushes.White, 1, null, 0.5);
                Box(70, 100, 96, 12, Brushes.White, 6, Brushes.White, 0.2);
                for (int i = 0; i < 8; i++) Dot(78 + i * 11.4, 106, 7, Brushes.White);
                break;
            case "wall":
                Status();
                Box(14, 20, 60, 6, ink, 2, null, 0.85); Box(80, 22, 50, 3, faint, 1);
                for (int r = 0; r < 3; r++)
                    for (int i = 0; i < 9; i++)
                        Art(14 + i * 23.4, 32 + r * 20, 19, 17, 2, r == 0 && i == 0);
                Buttons(66, 103, 9, 8, 4.6);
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
