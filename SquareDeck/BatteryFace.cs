using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using SquareDeck.Services;

namespace SquareDeck;

/// <summary>The battery in the top bar, in the look chosen in Settings (Top bar, Battery icon).</summary>
public static class BatteryFace
{
    public static readonly (string Id, string Name, string About)[] Styles =
    {
        ("classic", "Classic", "Windows' own battery"),
        ("circle", "Circle", "A ring that empties as it runs down"),
        ("circlenumber", "Circle with number", "The ring, with the percentage inside"),
        ("pill", "Pill", "A rounded pill with the percentage inside"),
        ("segments", "Segments", "Five blocks"),
        ("upright", "Upright", "A standing battery that fills from the bottom"),
        ("dots", "Dots", "Five dots"),
        ("bar", "Slim bar", "A thin line"),
        ("heart", "Heart", "A heart that drains, as in a game"),
    };

    /// <summary>The percentage is in the icon, so it isn't needed beside it.</summary>
    public static bool HasNumber(string style) => style is "pill" or "circlenumber";

    private static readonly Color Low = Color.FromRgb(0xF2, 0x55, 0x5A), Charge = Color.FromRgb(0x3F, 0xC9, 0x7C);

    /// <summary>Draws it. Under 20% it's red, charging it's green with a bolt.</summary>
    public static FrameworkElement Build(string style, int percent, bool charging)
    {
        percent = Math.Clamp(percent, 0, 100);
        double part = percent / 100.0;
        void Paint(FrameworkElement e, DependencyProperty what)
        {
            if (charging) e.SetValue(what, new SolidColorBrush(Charge));
            else if (percent < 20) e.SetValue(what, new SolidColorBrush(Low));
            else e.SetResourceReference(what, "FgBrush");
        }
        void Faint(FrameworkElement e, DependencyProperty what) => e.SetResourceReference(what, "FgBrush");
        TextBlock Bolt(double size) => Words("\uE945", size, Ui.IconFont);
        TextBlock Words(string text, double size, FontFamily? font = null)
        {
            var t = new TextBlock { Text = text, FontSize = size, FontWeight = font == null ? FontWeights.Bold : FontWeights.Normal, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
            if (font != null) t.FontFamily = font;
            t.SetResourceReference(TextBlock.ForegroundProperty, "FgBrush");
            return t;
        }

        switch (style)
        {
            case "circle":
            case "circlenumber":
            {
                double size = style == "circle" ? 26 : 34, line = style == "circle" ? 4 : 3.5;
                var ring = new Grid { Width = size, Height = size };
                var track = new Ellipse { StrokeThickness = line, Opacity = 0.22 };
                Faint(track, Shape.StrokeProperty);
                ring.Children.Add(track);
                var arc = new Path { StrokeThickness = line, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round, Data = Arc(size, line, part) };
                Paint(arc, Shape.StrokeProperty);
                ring.Children.Add(arc);
                if (charging && style == "circle") ring.Children.Add(Bolt(11));
                if (style == "circlenumber") ring.Children.Add(Words(percent.ToString(), percent == 100 ? 10.5 : 12.5));
                return ring;
            }
            case "pill":
            {
                const double w = 50, h = 25;
                var pill = new Grid { Width = w, Height = h, Clip = new RectangleGeometry(new Rect(0, 0, w, h), h / 2, h / 2) };
                var back = new Rectangle { Opacity = 0.25 };
                Faint(back, Shape.FillProperty);
                pill.Children.Add(back);
                var fill = new Rectangle { Width = Math.Max(6, w * part), HorizontalAlignment = HorizontalAlignment.Left, Opacity = charging || percent < 20 ? 0.9 : 0.55 };
                Paint(fill, Shape.FillProperty);
                pill.Children.Add(fill);
                var row = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
                if (charging) row.Children.Add(Bolt(10));
                row.Children.Add(Words(percent.ToString(), 14));
                pill.Children.Add(row);
                return pill;
            }
            case "segments":
            case "dots":
            {
                bool dots = style == "dots";
                var row = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
                int lit = percent == 0 ? 0 : Math.Clamp((int)Math.Ceiling(percent / 20.0), 1, 5);
                for (int i = 1; i <= 5; i++)
                {
                    var block = new Rectangle { Width = dots ? 7 : 6, Height = dots ? 7 : 18, RadiusX = dots ? 3.5 : 2, RadiusY = dots ? 3.5 : 2, Margin = new Thickness(1.5, 0, 1.5, 0), VerticalAlignment = VerticalAlignment.Center };
                    if (i <= lit) Paint(block, Shape.FillProperty);
                    else { Faint(block, Shape.FillProperty); block.Opacity = 0.25; }
                    row.Children.Add(block);
                }
                if (charging) { var bolt = Bolt(12); bolt.Margin = new Thickness(4, 0, 0, 0); row.Children.Add(bolt); }
                return row;
            }
            case "upright":
            {
                var cell = new Grid { Width = 17, Height = 30 };
                var cap = new Rectangle { Width = 7, Height = 4, RadiusX = 1.5, RadiusY = 1.5, VerticalAlignment = VerticalAlignment.Top, HorizontalAlignment = HorizontalAlignment.Center };
                Faint(cap, Shape.FillProperty);
                var shell = new Border { CornerRadius = new CornerRadius(4), BorderThickness = new Thickness(2), Margin = new Thickness(0, 3, 0, 0), Padding = new Thickness(2) };
                Faint(shell, Border.BorderBrushProperty);
                var level = new Rectangle { Height = Math.Max(2, 19 * part), RadiusX = 1.5, RadiusY = 1.5, VerticalAlignment = VerticalAlignment.Bottom };
                Paint(level, Shape.FillProperty);
                shell.Child = level;
                cell.Children.Add(cap);
                cell.Children.Add(shell);
                if (charging) { var bolt = Bolt(11); bolt.Margin = new Thickness(0, 3, 0, 0); cell.Children.Add(bolt); }
                return cell;
            }
            case "bar":
            {
                var line = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
                if (charging) { var bolt = Bolt(12); bolt.Margin = new Thickness(0, 0, 4, 0); line.Children.Add(bolt); }
                var bar = new Grid { Width = 46, Height = 6, VerticalAlignment = VerticalAlignment.Center };
                var track = new Rectangle { RadiusX = 3, RadiusY = 3, Opacity = 0.25 };
                Faint(track, Shape.FillProperty);
                var fill = new Rectangle { RadiusX = 3, RadiusY = 3, Width = Math.Max(6, 46 * part), HorizontalAlignment = HorizontalAlignment.Left };
                Paint(fill, Shape.FillProperty);
                bar.Children.Add(track);
                bar.Children.Add(fill);
                line.Children.Add(bar);
                return line;
            }
            case "heart":
            {
                const double w = 28, h = 26;
                var shape = Geometry.Parse("M 14,25 C 5,18 1,13 1,8 C 1,3.5 4.5,1 7.7,1 C 10.5,1 12.8,2.6 14,5 C 15.2,2.6 17.5,1 20.3,1 C 23.5,1 27,3.5 27,8 C 27,13 23,18 14,25 Z");
                var heart = new Grid { Width = w, Height = h };
                var empty = new Path { Data = shape, Opacity = 0.25 };
                Faint(empty, Shape.FillProperty);
                var full = new Path { Data = shape, Fill = new SolidColorBrush(charging ? Charge : Low), Clip = new RectangleGeometry(new Rect(0, 1 + 24 * (1 - part), w, 25)) };
                heart.Children.Add(empty);
                heart.Children.Add(full);
                if (charging) heart.Children.Add(Bolt(12));
                return heart;
            }
            default:
            {
                var t = new TextBlock { Text = Battery.Glyph(percent, charging), FontFamily = new FontFamily("Segoe MDL2 Assets"), FontSize = 30 };
                t.SetResourceReference(TextBlock.ForegroundProperty, "FgBrush");
                return t;
            }
        }
    }

    /// <summary>Part of a ring, from the top and clockwise.</summary>
    private static Geometry Arc(double size, double line, double part)
    {
        double r = (size - line) / 2, c = size / 2;
        if (part >= 0.995) return new EllipseGeometry(new Point(c, c), r, r);
        double a = Math.Max(0.02, part) * 2 * Math.PI;
        var figure = new PathFigure { StartPoint = new Point(c, c - r), IsClosed = false };
        figure.Segments.Add(new ArcSegment(new Point(c + r * Math.Sin(a), c - r * Math.Cos(a)), new Size(r, r), 0, part > 0.5, SweepDirection.Clockwise, true));
        return new PathGeometry(new[] { figure });
    }

    /// <summary>The look at three levels, for choosing it.</summary>
    public static FrameworkElement Sample(string style)
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        foreach (var (percent, charging) in new[] { (80, false), (15, false), (55, true) })
        {
            var face = Build(style, percent, charging);
            face.VerticalAlignment = VerticalAlignment.Center;
            face.Margin = new Thickness(13, 0, 13, 0);
            row.Children.Add(face);
        }
        row.LayoutTransform = new ScaleTransform(1.25, 1.25);
        return row;
    }
}
