using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using SquareDeck.Services;

namespace SquareDeck;

/// <summary>
/// The profile picture on Home in the shape you choose (Settings > Look and feel > Profile): the same picture, your own, a
/// built-in one or an animated one, filling a round, square, wide or other shape, with the highlight color around it.
/// Other pages keep the round one, which their layouts are made for.
/// </summary>
public static class AvatarShapes
{
    /// <summary>Each shape, and how wide it is for its height.</summary>
    public static readonly (string Id, string Name, double Wide)[] All =
    {
        ("round", "Round", 1), ("rounded", "Rounded square", 1), ("square", "Square", 1), ("squircle", "Squircle", 1),
        ("rectangle", "Rectangle", 1.45), ("portrait", "Tall rectangle", 0.76), ("pill", "Pill", 1.5),
        ("hexagon", "Hexagon", 1), ("octagon", "Octagon", 1), ("diamond", "Diamond", 1), ("shield", "Shield", 0.92),
    };

    public static string NameOf(string id) => All.FirstOrDefault(x => x.Id == id).Name ?? All[0].Name;

    public static FrameworkElement Build(string setting, double height, string shape)
    {
        var chosen = All.FirstOrDefault(x => x.Id == shape);
        if (chosen.Id is null or "round") return Avatars.Build(setting, height);

        double w = Math.Round(height * chosen.Wide), h = height, line = Math.Max(2, height / 28);
        var face = new Grid { Width = w, Height = h, Clip = Outline(shape, new Rect(0, 0, w, h)) };
        if (setting.StartsWith("anim:", StringComparison.Ordinal))
            face.Children.Add(AnimatedAvatars.Fill(int.TryParse(setting[5..], out int moving) ? moving : 0));
        else if (!setting.StartsWith("preset:", StringComparison.Ordinal) && System.IO.File.Exists(setting) && ImageLoader.FromFile(setting, 256) is { } picture)
            face.Children.Add(new Rectangle { Fill = new ImageBrush(picture) { Stretch = Stretch.UniformToFill } });
        else
        {
            int index = 0;
            if (setting.StartsWith("preset:", StringComparison.Ordinal)) int.TryParse(setting[7..], out index);
            var (color, symbol) = Avatars.Presets[Math.Clamp(index, 0, Avatars.Presets.Length - 1)];
            face.Children.Add(new Rectangle { Fill = Avatars.Shade(color) });
            face.Children.Add(new TextBlock
            {
                Text = symbol, FontFamily = new FontFamily("Segoe UI Emoji, Segoe UI Symbol"), FontSize = Math.Min(w, h) * (shape == "diamond" ? 0.4 : 0.5),
                Foreground = Brushes.White, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
            });
        }
        var grid = new Grid { Width = w, Height = h };
        grid.Children.Add(face);
        // The line sits just inside the edge, so none of it is cut off.
        var ring = new Path { Data = Outline(shape, new Rect(line / 2, line / 2, w - line, h - line)), StrokeThickness = line, StrokeLineJoin = PenLineJoin.Round };
        ring.SetResourceReference(Shape.StrokeProperty, "AccentBrush");
        grid.Children.Add(ring);
        return grid;
    }

    private static Geometry Outline(string shape, Rect r)
    {
        Geometry Corners(params (double X, double Y)[] points)
        {
            var g = new StreamGeometry();
            using (var c = g.Open())
            {
                Point At((double X, double Y) p) => new(r.X + p.X * r.Width, r.Y + p.Y * r.Height);
                c.BeginFigure(At(points[0]), true, true);
                foreach (var p in points.Skip(1)) c.LineTo(At(p), true, true);
            }
            return g;
        }
        Geometry Round(double radius) => new RectangleGeometry(r, radius, radius);
        Geometry result;
        switch (shape)
        {
            case "square": result = Round(0); break;
            case "rounded": result = Round(r.Height * 0.22); break;
            case "rectangle" or "portrait": result = Round(r.Height * 0.13); break;
            case "pill": result = Round(r.Height / 2); break;
            case "hexagon": result = Corners((0.5, 0), (0.94, 0.25), (0.94, 0.75), (0.5, 1), (0.06, 0.75), (0.06, 0.25)); break;
            case "octagon": result = Corners((0.29, 0), (0.71, 0), (1, 0.29), (1, 0.71), (0.71, 1), (0.29, 1), (0, 0.71), (0, 0.29)); break;
            case "diamond": result = Corners((0.5, 0), (1, 0.5), (0.5, 1), (0, 0.5)); break;
            case "squircle":
            {
                // Sides that bulge a little and run into the corners without a straight part.
                var points = new (double, double)[72];
                for (int i = 0; i < points.Length; i++)
                {
                    double a = i * 2 * Math.PI / points.Length, x = Math.Cos(a), y = Math.Sin(a);
                    points[i] = (0.5 + 0.5 * Math.Sign(x) * Math.Pow(Math.Abs(x), 0.5), 0.5 + 0.5 * Math.Sign(y) * Math.Pow(Math.Abs(y), 0.5));
                }
                result = Corners(points);
                break;
            }
            case "shield":
            {
                Point P(double x, double y) => new(r.X + x * r.Width, r.Y + y * r.Height);
                var g = new StreamGeometry();
                using (var c = g.Open())
                {
                    c.BeginFigure(P(0.5, 0), true, true);
                    c.BezierTo(P(0.66, 0.09), P(0.83, 0.12), P(1, 0.12), true, true);
                    c.LineTo(P(1, 0.5), true, true);
                    c.BezierTo(P(1, 0.76), P(0.78, 0.91), P(0.5, 1), true, true);
                    c.BezierTo(P(0.22, 0.91), P(0, 0.76), P(0, 0.5), true, true);
                    c.LineTo(P(0, 0.12), true, true);
                    c.BezierTo(P(0.17, 0.12), P(0.34, 0.09), P(0.5, 0), true, true);
                }
                result = g;
                break;
            }
            default: result = new EllipseGeometry(r); break;
        }
        result.Freeze();
        return result;
    }
}
