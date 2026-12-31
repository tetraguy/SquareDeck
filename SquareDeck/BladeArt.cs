using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using SquareDeck.Services;

namespace SquareDeck;

/// <summary>
/// The curved sheets of the "Blades" layouts (Home: MainWindow.Blades.cs, the Game library:
/// Screens/LayoutLibrary.Blades.cs): one sheet for each section, stacked at the two sides with its name up its edge,
/// and the open one in front across the middle. Drawn from the style's own colors, so it goes with any UI style.
/// </summary>
public static class BladeArt
{
    /// <summary>A section on the edge of a sheet. <paramref name="Keep"/>: a store's or collection's name, not translated.</summary>
    public sealed record Tab(string Name, bool Keep, Action Click);

    private static Color Res(string key, Color otherwise) => (Application.Current?.TryFindResource(key) as SolidColorBrush)?.Color ?? otherwise;
    private static Color Bg => Res("BgBrush", Color.FromRgb(0x14, 0x16, 0x1C));
    private static Color Fg => Res("FgBrush", Colors.White);
    private static Color Accent => Res("AccentBrush", Colors.DeepSkyBlue);

    private static Color Mix(Color a, Color b, double part) => Color.FromRgb(
        (byte)(a.R + (b.R - a.R) * part), (byte)(a.G + (b.G - a.G) * part), (byte)(a.B + (b.B - a.B) * part));

    /// <summary>What the sheets are drawn from now: they're drawn again when it changes (another style, theme or highlight color).</summary>
    public static string Colors3 => $"{Bg}{Fg}{Accent}";

    /// <summary>The open sheet: the highlight color, soft enough for the style's text to read on it.</summary>
    public static Brush Open()
    {
        // As much of the highlight color as still leaves the text easy to read (a bright yellow takes less than a green).
        static double Light(Color c)
        {
            static double One(byte v) { double x = v / 255.0; return x <= 0.03928 ? x / 12.92 : Math.Pow((x + 0.055) / 1.055, 2.4); }
            return 0.2126 * One(c.R) + 0.7152 * One(c.G) + 0.0722 * One(c.B);
        }
        double text = Light(Fg), much = 0.56;
        double Contrast(Color c) { double a = Light(c) + 0.05, b = text + 0.05; return Math.Max(a, b) / Math.Min(a, b); }
        while (much > 0.16 && Contrast(Mix(Bg, Accent, much)) < 4.6) much -= 0.04;
        var g = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(1, 1) };
        g.GradientStops.Add(new GradientStop(Mix(Bg, Accent, much), 0));
        g.GradientStops.Add(new GradientStop(Mix(Bg, Accent, much * 0.62), 0.45));
        g.GradientStops.Add(new GradientStop(Mix(Bg, Accent, much * 0.86), 0.7));
        g.GradientStops.Add(new GradientStop(Mix(Bg, Accent, much * 0.5), 1));
        g.Freeze();
        return g;
    }

    /// <summary>A closed sheet: a brushed gray of the style's own, lighter at its outer edge.</summary>
    private static Brush Closed(bool left, double from, double wide)
    {
        var g = new LinearGradientBrush { MappingMode = BrushMappingMode.Absolute, StartPoint = new Point(from, 0), EndPoint = new Point(from + (left ? wide : -wide), 0) };
        g.GradientStops.Add(new GradientStop(Mix(Bg, Fg, 0.34), 0));
        g.GradientStops.Add(new GradientStop(Mix(Bg, Fg, 0.20), 0.5));
        g.GradientStops.Add(new GradientStop(Mix(Bg, Fg, 0.11), 1));
        g.Freeze();
        return g;
    }

    /// <summary>
    /// One side of a sheet, from its bottom to its top: wide where the name is, drawing in under it with a curve, and
    /// out again a little at the foot. <paramref name="s"/> is 1 for a left side and -1 for a right one.
    /// </summary>
    private static string Side(double x, double top, double bottom, int s, double k, bool up)
    {
        string P(double dx, double y) => (x + s * dx * k).ToString("0.##", CultureInfo.InvariantCulture) + "," + y.ToString("0.##", CultureInfo.InvariantCulture);
        double name = top + 186 * k, slim = top + 262 * k, foot = bottom - 84 * k;
        return up
            ? $"L{P(14, bottom)} C{P(14, bottom - 30 * k)} {P(26, bottom - 50 * k)} {P(26, foot)} L{P(26, slim)} C{P(26, top + 226 * k)} {P(0, top + 226 * k)} {P(0, name)} L{P(0, top + 14 * k)} Q{P(0, top)} {P(14, top)}"
            : $"L{P(14, top)} Q{P(0, top)} {P(0, top + 14 * k)} L{P(0, name)} C{P(0, top + 226 * k)} {P(26, top + 226 * k)} {P(26, slim)} L{P(26, foot)} C{P(26, bottom - 50 * k)} {P(14, bottom - 30 * k)} {P(14, bottom)}";
    }

    /// <summary>A whole sheet between its two edges.</summary>
    public static Geometry Sheet(double left, double right, double top, double bottom, double k = 1)
    {
        string start = ((left + right) / 2).ToString("0.##", CultureInfo.InvariantCulture);
        string y0 = top.ToString("0.##", CultureInfo.InvariantCulture), y1 = bottom.ToString("0.##", CultureInfo.InvariantCulture);
        var g = Geometry.Parse($"M{start},{y0} {Side(right, top, bottom, -1, k, false)} L{start},{y1} {Side(left, top, bottom, 1, k, true)} Z");
        g.Freeze();
        return g;
    }

    /// <summary>
    /// The sheets, the furthest first and the open one last, over it all. The sections up to and with the open one have
    /// their names at the left; the ones after it, at the right.
    /// </summary>
    public static void Draw(Canvas on, double width, double top, double bottom, double margin, double step, IReadOnlyList<Tab> tabs, int open)
    {
        on.Children.Clear();
        if (tabs.Count == 0) return;
        open = Math.Clamp(open, 0, tabs.Count - 1);
        double Left(int i) => margin + i * step;
        double Right(int i) => width - margin - (tabs.Count - 1 - i) * step;

        void Put(Geometry shape, Brush fill, Action? click, double shadow)
        {
            // A soft dark edge toward the sheet behind it, rather than a blurred shadow (cheap to draw, and as clear).
            on.Children.Add(new Path { Data = shape, Fill = new SolidColorBrush(Color.FromArgb(0x50, 0, 0, 0)), RenderTransform = new TranslateTransform(shadow, 0), IsHitTestVisible = false });
            var sheet = new Path { Data = shape, Fill = fill, Stroke = new SolidColorBrush(Color.FromArgb(0x4C, Fg.R, Fg.G, Fg.B)), StrokeThickness = 1.4, IsHitTestVisible = click != null };
            if (click != null)
            {
                sheet.Cursor = Cursors.Hand;
                sheet.MouseLeftButtonUp += (_, e) => { click(); e.Handled = true; };
            }
            on.Children.Add(sheet);
        }

        for (int i = 0; i < open; i++) Put(Sheet(Left(i), width / 2 + 40, top + 2, bottom - 2), Closed(true, Left(i), step * 1.5), tabs[i].Click, -4);
        for (int i = tabs.Count - 1; i > open; i--) Put(Sheet(width / 2 - 40, Right(i), top + 2, bottom - 2), Closed(false, Right(i), step * 1.5), tabs[i].Click, 4);
        double l = Left(open), r = width - margin - (tabs.Count - 1 - open) * step;
        // Dark on both sides of the open sheet.
        var front = Sheet(l, r, top, bottom);
        on.Children.Add(new Path { Data = front, Fill = new SolidColorBrush(Color.FromArgb(0x50, 0, 0, 0)), RenderTransform = new TranslateTransform(-4, 0), IsHitTestVisible = false });
        Put(front, Open(), null, 4);

        for (int i = 0; i < tabs.Count; i++)
        {
            bool now = i == open;
            var name = new TextBlock { Text = tabs[i].Name, FontSize = 18, FontWeight = now ? FontWeights.SemiBold : FontWeights.Normal, MaxWidth = 158, TextTrimming = TextTrimming.CharacterEllipsis,
                                       LayoutTransform = new RotateTransform(90), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Top, Opacity = now ? 1 : 0.8 };
            name.SetResourceReference(TextBlock.ForegroundProperty, "FgBrush");
            if (tabs[i].Keep) Loc.SetKeep(name, true);
            var box = new Grid { Width = step, Height = 170, IsHitTestVisible = false };
            box.Children.Add(name);
            Canvas.SetLeft(box, i <= open ? Left(i) : Right(i) - step);
            Canvas.SetTop(box, top + 24);
            on.Children.Add(box);
        }
    }

    /// <summary>The small sketch for the pages where a layout is picked (<paramref name="library"/>: the library's).</summary>
    public static void Sketch(Canvas c, double w, double h, bool library, Func<Brush> picture)
    {
        const double k = 0.19;
        double top = library ? 4 : 17, bottom = h - 15;
        Brush fg = new SolidColorBrush(Fg), soft = new SolidColorBrush(Color.FromArgb(0x90, Fg.R, Fg.G, Fg.B)), row = new SolidColorBrush(Color.FromArgb(0x20, Fg.R, Fg.G, Fg.B));
        void Box(double x, double y, double bw, double bh, Brush fill, double r = 1)
        {
            var b = new Rectangle { Width = bw, Height = bh, RadiusX = r, RadiusY = r, Fill = fill };
            Canvas.SetLeft(b, x);
            Canvas.SetTop(b, y);
            c.Children.Add(b);
        }
        void One(double l, double r, Brush fill) =>
            c.Children.Add(new Path { Data = Sheet(l, r, top, bottom, k), Fill = fill, Stroke = new SolidColorBrush(Color.FromArgb(0x60, Fg.R, Fg.G, Fg.B)), StrokeThickness = 0.6 });
        One(5, w / 2 + 8, Closed(true, 5, 14));
        One(w / 2 - 8, w - 5, Closed(false, w - 5, 14));
        One(w / 2 - 8, w - 14, Closed(false, w - 14, 14));
        One(14, w - 23, Open());
        foreach (double x in new[] { 8.0, 17, w - 10, w - 19 }) Box(x, top + 8, 2.5, 20, x == 17 ? fg : soft);
        Box(34, top + 7, 42, 5, fg);
        double y0 = top + 19, tall = (bottom - y0 - 6) / 6;
        for (int i = 0; i < 6; i++)
        {
            Box(34, y0 + i * tall, 86, tall - 2, i == 1 ? new SolidColorBrush(Accent) : row);
            Box(36, y0 + i * tall + 1.5, tall - 5, tall - 5, picture());
            Box(36 + tall, y0 + i * tall + tall / 2 - 2.5, 34 + i * 7 % 18, 3, fg);
        }
        Box(128, y0, 76, 36, picture(), 2);
        Box(128, y0 + 41, 48, 4.5, fg);
        for (int i = 0; i < 3; i++) Box(128, y0 + 50 + i * 6, 72 - i * 12, 2.6, soft);
    }
}
