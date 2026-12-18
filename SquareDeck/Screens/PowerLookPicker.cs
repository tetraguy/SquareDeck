using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using SquareDeck.Services;

namespace SquareDeck.Screens;

/// <summary>
/// Settings > Experimental > Widget: wattage look. Every look the Game Bar widget's Power card can take, each as a tile
/// with a small drawing of it (at 17 W of a 7 to 35 W range) so it can be picked by eye rather than from a list of names.
/// The drawings are sketches made here, in the highlight color; the widget draws the real thing.
/// </summary>
public sealed class PowerLookPickerScreen : GridScreen
{
    private const double W = 236, H = 116, F = 0.36; // the sketch's size, and how full it's drawn
    private readonly Action _changed;

    public PowerLookPickerScreen(Action changed) : base("Widget: wattage look", "{Select}  Use this look        {Back}  Back")
    {
        _changed = changed;
        var note = Ui.Text("How the TDP shows in the widget's Power card. The widget changes within a second.", 16, "SubtleBrush");
        note.TextWrapping = TextWrapping.Wrap;
        note.Margin = new Thickness(2, 0, 0, 16);
        Body.Children.Insert(0, note);
    }

    public override void OnShown() => Build(focus: true);

    private void Build(bool focus)
    {
        string now = Labs.Has("w.powerlook") ? Labs.Get("w.powerlook") : "mini";
        Tiles.Children.Clear();
        Button? current = null, first = null;
        foreach (var look in SettingsScreen.PowerLooks)
        {
            var id = look.Id;
            var box = new Border { Width = W, Height = H, CornerRadius = new CornerRadius(12), ClipToBounds = true, Child = Sketch(id) };
            box.SetResourceReference(Border.BackgroundProperty, "TileBrush");
            if (id == now)
            {
                box.BorderThickness = new Thickness(2);
                box.SetResourceReference(Border.BorderBrushProperty, "AccentBrush");
            }
            var tile = AddTile(box, (id == now ? "✓  " : "") + look.Name, W, () =>
            {
                Labs.Put("w.powerlook", id);
                if (!Labs.On("wpowerlook")) Labs.Set("wpowerlook", true);
                UiSound.Page();
                _changed();
                Build(focus: true);
            }, id);
            tile.ToolTip = look.About;
            first ??= tile;
            if (id == now) current = tile;
        }
        if (focus) Dispatcher.BeginInvoke(new Action(() => (current ?? first)?.Focus()), System.Windows.Threading.DispatcherPriority.Loaded);
    }

    // ---------------------------------------------------------------- the sketches

    private static Shape Fill(Shape s, bool accent, double opacity = 1)
    {
        s.SetResourceReference(Shape.FillProperty, accent ? "AccentBrush" : "FgBrush");
        s.Opacity = opacity;
        return s;
    }

    private static Shape Stroke(Shape s, bool accent, double thickness, double opacity = 1)
    {
        s.SetResourceReference(Shape.StrokeProperty, accent ? "AccentBrush" : "FgBrush");
        s.StrokeThickness = thickness;
        s.Opacity = opacity;
        return s;
    }

    private static void Put(Canvas c, UIElement e, double x, double y) { Canvas.SetLeft(e, x); Canvas.SetTop(e, y); c.Children.Add(e); }

    private static void Box(Canvas c, double x, double y, double w, double h, double r, bool accent, double opacity) =>
        Put(c, Fill(new Rectangle { Width = w, Height = h, RadiusX = r, RadiusY = r }, accent, opacity), x, y);

    private static void Dot(Canvas c, double cx, double cy, double d, bool accent, double opacity) =>
        Put(c, Fill(new Ellipse { Width = d, Height = d }, accent, opacity), cx - d / 2, cy - d / 2);

    private static void Words(Canvas c, string text, double x, double y, double width, double size, bool accent = false, double opacity = 1)
    {
        var t = new TextBlock { Text = text, FontSize = size, FontWeight = FontWeights.Bold, Width = width, TextAlignment = TextAlignment.Center, Opacity = opacity };
        t.SetResourceReference(TextBlock.ForegroundProperty, accent ? "AccentBrush" : "FgBrush");
        Put(c, t, x, y);
    }

    /// <summary>A round minus or plus button, as the widget has at each end of most looks.</summary>
    private static void Round(Canvas c, double cx, double cy, bool plus, double d = 26)
    {
        Dot(c, cx, cy, d, false, 0.14);
        Box(c, cx - 5, cy - 1, 10, 2, 1, false, 0.85);
        if (plus) Box(c, cx - 1, cy - 5, 2, 10, 1, false, 0.85);
    }

    /// <summary>Part of a circle: degrees clockwise from the top.</summary>
    private static Path Arc(double cx, double cy, double r, double from, double to)
    {
        Point At(double deg) { double a = deg * Math.PI / 180; return new Point(cx + r * Math.Sin(a), cy - r * Math.Cos(a)); }
        var figure = new PathFigure { StartPoint = At(from), IsClosed = false };
        figure.Segments.Add(new ArcSegment(At(to), new Size(r, r), 0, to - from > 180, SweepDirection.Clockwise, true));
        var geometry = new PathGeometry();
        geometry.Figures.Add(figure);
        return new Path { Data = geometry, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round };
    }

    private static void Ring(Canvas c, double cx, double cy, double r, double thickness, string? text, double size)
    {
        c.Children.Add(Stroke(Arc(cx, cy, r, -140, 140), false, thickness, 0.16));
        c.Children.Add(Stroke(Arc(cx, cy, r, -140, -140 + 280 * F), true, thickness));
        if (text != null) Words(c, text, cx - r, cy - size * 0.68, r * 2, size);
    }

    private static UIElement Sketch(string id)
    {
        var c = new Canvas { Width = W, Height = H, IsHitTestVisible = false };
        double mid = H / 2;
        switch (id)
        {
            case "bar":
                Round(c, 26, mid, false); Round(c, W - 26, mid, true);
                Box(c, 50, mid - 13, W - 100, 26, 13, false, 0.14);
                Box(c, 50, mid - 13, (W - 100) * F + 14, 26, 13, true, 0.85);
                Words(c, "17 W", 50, mid - 9, W - 100, 13);
                break;
            case "mini":
                Ring(c, 56, mid + 2, 34, 8, "17", 20);
                for (int i = 0; i < 4; i++) Box(c, 112 + i % 2 * 56, mid - 30 + i / 2 * 32, 50, 26, 8, i == 1, i == 1 ? 0.6 : 0.14);
                break;
            case "number":
                Round(c, 46, mid, false); Round(c, W - 46, mid, true);
                Words(c, "17 W", 60, mid - 19, W - 120, 28, accent: true);
                break;
            case "chips":
                for (int i = 0; i < 5; i++) Box(c, 12 + i * 43, mid - 14, 39, 28, 14, i == 1, i == 1 ? 0.6 : 0.14);
                Words(c, "15", 12, mid - 8, 39, 11, opacity: 0.8); Words(c, "17", 55, mid - 8, 39, 11); Words(c, "20", 98, mid - 8, 39, 11, opacity: 0.8);
                Words(c, "25", 141, mid - 8, 39, 11, opacity: 0.8); Words(c, "…", 184, mid - 10, 39, 12, opacity: 0.8);
                break;
            case "gauge":
            {
                double cx = W / 2, cy = H - 22, r = 62;
                c.Children.Add(Stroke(Arc(cx, cy, r, -90, 90), false, 11, 0.16));
                c.Children.Add(Stroke(Arc(cx, cy, r, -90, -90 + 180 * F), true, 11));
                double a = (-90 + 180 * F) * Math.PI / 180;
                c.Children.Add(Stroke(new Line { X1 = cx, Y1 = cy, X2 = cx + 44 * Math.Sin(a), Y2 = cy - 44 * Math.Cos(a), StrokeEndLineCap = PenLineCap.Round }, false, 3));
                Dot(c, cx, cy, 10, false, 1);
                Round(c, 22, H - 24, false, 22); Round(c, W - 22, H - 24, true, 22);
                break;
            }
            case "cells":
                for (int i = 0; i < 10; i++) Box(c, 14 + i * 21, 26, 18, 26, 4, i < 4, i < 4 ? 0.55 + i * 0.12 : 0.14);
                Round(c, 26, 84, false, 22); Round(c, W - 26, 84, true, 22);
                Words(c, "17 W", 50, 74, W - 100, 15, accent: true);
                break;
            case "stepper":
                Box(c, 14, mid - 28, 62, 56, 12, false, 0.14); Box(c, W - 76, mid - 28, 62, 56, 12, false, 0.14);
                Box(c, 38, mid - 1, 14, 3, 1, false, 0.9); Box(c, W - 52, mid - 1, 14, 3, 1, false, 0.9); Box(c, W - 46.5, mid - 6.5, 3, 14, 1, false, 0.9);
                Words(c, "17", 76, mid - 24, W - 152, 32, accent: true);
                Words(c, "watts", 76, mid + 14, W - 152, 10, opacity: 0.6);
                break;
            case "slider":
                Words(c, "17 W", 0, 22, W, 15, accent: true);
                Box(c, 30, 70, W - 60, 5, 2.5, false, 0.2);
                Box(c, 30, 70, (W - 60) * F, 5, 2.5, true, 1);
                Dot(c, 30 + (W - 60) * F, 72.5, 18, true, 1);
                Dot(c, 14, 72.5, 7, false, 0.5); Dot(c, W - 14, 72.5, 11, false, 0.5);
                break;
            case "ruler":
            {
                Round(c, 20, mid + 4, false, 22); Round(c, W - 20, mid + 4, true, 22);
                double x0 = 42, span = W - 84;
                for (int i = 0; i <= 28; i++)
                {
                    bool major = i % 5 == 3;
                    Box(c, x0 + span * i / 28 - 0.6, mid, 1.3, major ? 20 : 12, 0, false, major ? 0.8 : 0.45);
                }
                double px = x0 + span * F;
                c.Children.Add(Fill(new Polygon { Points = new PointCollection { new Point(px - 7, mid - 20), new Point(px + 7, mid - 20), new Point(px, mid - 4) } }, true));
                Words(c, "17 W", px + 8, mid - 24, 40, 11, accent: true);
                break;
            }
            case "ring":
                Round(c, 30, mid, false); Round(c, W - 30, mid, true);
                for (int i = 0; i < 24; i++)
                {
                    var seg = Arc(W / 2, mid, 42, i * 15 + 2.5, i * 15 + 12.5);
                    seg.StrokeStartLineCap = seg.StrokeEndLineCap = PenLineCap.Flat;
                    c.Children.Add(Stroke(seg, i < 9, 9, i < 9 ? 1 : 0.16));
                }
                Words(c, "17 W", W / 2 - 40, mid - 11, 80, 16);
                break;
            case "heat":
            {
                Round(c, 26, mid, false); Round(c, W - 26, mid, true);
                var heat = new LinearGradientBrush { StartPoint = new Point(0, 0.5), EndPoint = new Point(1, 0.5) };
                heat.GradientStops.Add(new GradientStop(Color.FromRgb(0x3F, 0xA9, 0xF5), 0));
                heat.GradientStops.Add(new GradientStop(Color.FromRgb(0x4C, 0xD9, 0x64), 0.35));
                heat.GradientStops.Add(new GradientStop(Color.FromRgb(0xFF, 0xB3, 0x00), 0.68));
                heat.GradientStops.Add(new GradientStop(Color.FromRgb(0xFF, 0x45, 0x3A), 1));
                double w = W - 100;
                Put(c, new Rectangle { Width = w, Height = 26, RadiusX = 13, RadiusY = 13, Fill = heat }, 50, mid - 13);
                var dark = new Rectangle { Width = w * (1 - F), Height = 26, Fill = new SolidColorBrush(Color.FromArgb(0xD8, 0x18, 0x1A, 0x1F)) };
                dark.Clip = new RectangleGeometry(new Rect(-13, 0, w * (1 - F) + 13, 26), 13, 13);
                Put(c, dark, 50 + w * F, mid - 13);
                var label = new TextBlock { Text = "17 W", FontSize = 13, FontWeight = FontWeights.Bold, Width = w, TextAlignment = TextAlignment.Center, Foreground = Brushes.White };
                Put(c, label, 50, mid - 9);
                break;
            }
            case "eq":
                for (int i = 0; i < 14; i++)
                {
                    double h = 12 + i * 34.0 / 13;
                    Box(c, 16 + i * 14.8, 64 - h, 11.5, h, 3, i < 5, i < 5 ? 0.55 + i * 0.1 : 0.14);
                }
                Round(c, 26, 90, false, 20); Round(c, W - 26, 90, true, 20);
                Words(c, "17 W", 50, 81, W - 100, 14, accent: true);
                break;
            case "zones":
            {
                string[] names = { "Quiet", "Balanced", "Turbo" };
                double w = (W - 32) / 3;
                for (int i = 0; i < 3; i++)
                {
                    Box(c, 14 + i * (w + 2), 24, w, 30, 8, i == 1, i == 1 ? 0.5 : 0.14);
                    Words(c, names[i], 14 + i * (w + 2), 32, w, 11, opacity: i == 1 ? 1 : 0.65);
                }
                Box(c, 14 + (W - 28) * F - 2, 20, 4, 38, 2, false, 1);
                Round(c, 26, 88, false, 20); Round(c, W - 26, 88, true, 20);
                Words(c, "17 W  ·  Balanced", 46, 80, W - 92, 12, accent: true);
                break;
            }
            case "tower":
                for (int i = 0; i < 8; i++) Box(c, 22, 88 - i * 11, 46, 8, 3, i < 3, i < 3 ? 0.6 + i * 0.15 : 0.14);
                Words(c, "17", 76, mid - 24, 84, 32, accent: true);
                Words(c, "watts", 76, mid + 14, 84, 10, opacity: 0.6);
                Box(c, W - 66, mid - 36, 46, 33, 10, false, 0.14); Box(c, W - 66, mid + 3, 46, 33, 10, false, 0.14);
                Box(c, W - 49, mid - 20.5, 12, 2.5, 1, false, 0.9); Box(c, W - 44.2, mid - 25.2, 2.5, 12, 1, false, 0.9);
                Box(c, W - 49, mid + 18.5, 12, 2.5, 1, false, 0.9);
                break;
            default: // "dial": the big dial over its four preset cards
                Ring(c, W / 2, 46, 36, 9, "17", 20);
                for (int i = 0; i < 4; i++) Box(c, 14 + i * 53, 92, 49, 16, 5, i == 1, i == 1 ? 0.6 : 0.14);
                break;
        }
        return c;
    }
}
