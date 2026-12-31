using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Media.Media3D;
using System.Windows.Shapes;
using SquareDeck.Services;

namespace SquareDeck;

/// <summary>Five more startup animations: Light trace, Cube spin, Button combo, Old TV and Constellation.</summary>
public partial class MainWindow
{
    /// <summary>The logo's outline and its small square, as shapes, for a logo this big (the same numbers as BuildLogoMark).</summary>
    private static (Rect Outer, double OuterRadius, Rect Inner, double InnerRadius, double Line) LogoShape(double size)
    {
        double k = size / 120;
        return (new Rect(4.5 * k, 4.5 * k, 111 * k, 111 * k), 11.5 * k, new Rect(53 * k, 53 * k, 46 * k, 46 * k), 8 * k, 9 * k);
    }

    private static readonly Color BootNight = Color.FromRgb(0x07, 0x09, 0x12);

    /// <summary>Builds one of the five into the intro cover. False for an id it doesn't know.</summary>
    private static bool PlayFiveIntro(string style, Grid cover, StackPanel center, ref int total)
    {
        var easeOut = new CubicEase { EasingMode = EasingMode.EaseOut };
        var bounce = new BackEase { Amplitude = 0.5, EasingMode = EasingMode.EaseOut };
        var accent = AccentColor;
        var accentBrush = new SolidColorBrush(accent);
        accentBrush.Freeze();
        switch (style)
        {
            case "trace":
            {
                // A point of light runs around and draws the logo's outline behind it, then its small square, and both fill in.
                const double size = 150;
                cover.Background = new SolidColorBrush(BootNight);
                var (outer, outerRadius, inner, innerRadius, line) = LogoShape(size);
                var stage = new Grid { Width = size, Height = size, HorizontalAlignment = HorizontalAlignment.Center };
                var drawing = new Canvas { Width = size, Height = size };
                stage.Children.Add(drawing);

                void Draw(Rect at, double radius, double thick, int ms, int delay)
                {
                    var road = PathGeometry.CreateFromGeometry(new RectangleGeometry(at, radius, radius));
                    road.Freeze();
                    double length = 2 * (at.Width + at.Height) - 8 * radius + 2 * Math.PI * radius;
                    foreach (var (width, seen) in new[] { (thick * 2.6, 0.22), (thick, 1.0) }) // a soft glow, then the line
                    {
                        double dash = length / width + 0.5;
                        var stroke = new Path
                        {
                            Data = road, Stroke = accentBrush, StrokeThickness = width, Opacity = seen, StrokeDashArray = new DoubleCollection { dash, dash }, StrokeDashOffset = dash,
                        };
                        stroke.BeginAnimation(Shape.StrokeDashOffsetProperty, new DoubleAnimation(dash, 0, TimeSpan.FromMilliseconds(ms))
                            { BeginTime = TimeSpan.FromMilliseconds(delay), AccelerationRatio = 0.3, DecelerationRatio = 0.4 });
                        drawing.Children.Add(stroke);
                    }
                    // The light at the tip keeps the line's pace: the same road, time and easing.
                    var tip = new Ellipse
                    {
                        Width = 44, Height = 44, Opacity = 0, Margin = new Thickness(-22, -22, 0, 0),
                        Fill = new RadialGradientBrush(new GradientStopCollection { new(Colors.White, 0), new(Color.FromArgb(0xB0, accent.R, accent.G, accent.B), 0.28), new(Color.FromArgb(0, accent.R, accent.G, accent.B), 1) }),
                    };
                    var ride = new TranslateTransform();
                    tip.RenderTransform = ride;
                    foreach (var (property, source) in new[] { (TranslateTransform.XProperty, PathAnimationSource.X), (TranslateTransform.YProperty, PathAnimationSource.Y) })
                        ride.BeginAnimation(property, new DoubleAnimationUsingPath
                        {
                            PathGeometry = road, Source = source, Duration = TimeSpan.FromMilliseconds(ms), BeginTime = TimeSpan.FromMilliseconds(delay), AccelerationRatio = 0.3, DecelerationRatio = 0.4,
                        });
                    var shine = new DoubleAnimationUsingKeyFrames { BeginTime = TimeSpan.FromMilliseconds(delay) };
                    foreach (var (at2, v) in new[] { (0, 0.0), (60, 1.0), (ms - 60, 1.0), (ms + 180, 0.0) })
                        shine.KeyFrames.Add(new LinearDoubleKeyFrame(v, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(at2))));
                    tip.BeginAnimation(OpacityProperty, shine);
                    drawing.Children.Add(tip);
                }

                Draw(outer, outerRadius, line, 950, 100);
                Draw(inner, innerRadius, 3, 420, 900);
                var mark = BuildLogoMark(size);
                mark.Opacity = 0;
                mark.BeginAnimation(OpacityProperty, A(0, 1, 320, 1350));
                stage.Children.Add(mark);
                center.Children.Add(stage);
                var name = IntroName(44);
                name.Foreground = Brushes.White;
                name.Opacity = 0;
                name.BeginAnimation(OpacityProperty, A(0, 1, 400, 1350));
                center.Children.Add(name);
                total = 2000;
                return true;
            }
            case "cube":
            {
                // A cube with the logo on every side tumbles in from far away and stops with one side facing you.
                const double view = 340, size = 140;
                var (outer, outerRadius, inner, innerRadius, line) = LogoShape(1);
                var side = new DrawingGroup();
                side.Children.Add(new GeometryDrawing(new SolidColorBrush(Color.FromRgb((byte)(accent.R * 0.16 + 14), (byte)(accent.G * 0.16 + 14), (byte)(accent.B * 0.16 + 18))), null, new RectangleGeometry(new Rect(0, 0, 1, 1))));
                side.Children.Add(new GeometryDrawing(null, new Pen(accentBrush, line), new RectangleGeometry(outer, outerRadius, outerRadius)));
                side.Children.Add(new GeometryDrawing(accentBrush, null, new RectangleGeometry(inner, innerRadius, innerRadius)));
                var paint = new DrawingBrush(side) { Stretch = Stretch.Fill };
                paint.Freeze();

                // One side, facing the viewer; the other five are the same one turned.
                var mesh = new MeshGeometry3D
                {
                    Positions = new Point3DCollection { new(-0.5, 0.5, 0.5), new(-0.5, -0.5, 0.5), new(0.5, -0.5, 0.5), new(0.5, 0.5, 0.5) },
                    TextureCoordinates = new PointCollection { new(0, 0), new(0, 1), new(1, 1), new(1, 0) },
                    TriangleIndices = new Int32Collection { 0, 1, 2, 0, 2, 3 },
                };
                mesh.Freeze();
                var cube = new Model3DGroup();
                cube.Children.Add(new AmbientLight(Color.FromRgb(0x70, 0x70, 0x70)));
                cube.Children.Add(new DirectionalLight(Color.FromRgb(0x90, 0x90, 0x90), new Vector3D(-0.25, -0.35, -1)));
                var turning = new Model3DGroup();
                foreach (var (axis, angle) in new[] { (new Vector3D(0, 1, 0), 0.0), (new Vector3D(0, 1, 0), 90.0), (new Vector3D(0, 1, 0), 180.0), (new Vector3D(0, 1, 0), 270.0), (new Vector3D(1, 0, 0), 90.0), (new Vector3D(1, 0, 0), 270.0) })
                    turning.Children.Add(new GeometryModel3D(mesh, new DiffuseMaterial(paint)) { Transform = new RotateTransform3D(new AxisAngleRotation3D(axis, angle)) });
                var spin = new AxisAngleRotation3D(new Vector3D(0, 1, 0), -450);
                var tumble = new AxisAngleRotation3D(new Vector3D(1, 0, 0), 200);
                var far = new TranslateTransform3D(0, 0, -14);
                turning.Transform = new Transform3DGroup { Children = { new RotateTransform3D(spin), new RotateTransform3D(tumble), far } };
                cube.Children.Add(turning);
                // Seen from 4 away, the front side (at 0.5) is exactly as big as the logo that takes its place.
                double angleOfView = 2 * Math.Atan(view / size / 2 / 3.5) * 180 / Math.PI;
                var stage = new Viewport3D
                {
                    Width = view, Height = view, Margin = new Thickness(-(view - size) / 2), IsHitTestVisible = false,
                    Camera = new PerspectiveCamera(new Point3D(0, 0, 4), new Vector3D(0, 0, -1), new Vector3D(0, 1, 0), angleOfView),
                };
                stage.Children.Add(new ModelVisual3D { Content = cube });
                spin.BeginAnimation(AxisAngleRotation3D.AngleProperty, A(-450, 0, 1450, 0, easeOut));
                tumble.BeginAnimation(AxisAngleRotation3D.AngleProperty, A(200, 0, 1450, 0, easeOut));
                far.BeginAnimation(TranslateTransform3D.OffsetZProperty, A(-14, 0, 1300, 0, easeOut));

                var holder = new Grid { Width = size, Height = size, HorizontalAlignment = HorizontalAlignment.Center };
                holder.Children.Add(stage);
                var mark = BuildLogoMark(size);
                mark.Opacity = 0;
                mark.BeginAnimation(OpacityProperty, A(0, 1, 260, 1480));
                stage.BeginAnimation(OpacityProperty, A(1, 0, 360, 1560));
                holder.Children.Add(mark);
                center.Children.Add(holder);
                var name = IntroName();
                name.Opacity = 0;
                var rise = new TranslateTransform(0, 16);
                name.RenderTransform = rise;
                name.BeginAnimation(OpacityProperty, A(0, 1, 360, 1350));
                rise.BeginAnimation(TranslateTransform.YProperty, A(16, 0, 420, 1350, easeOut));
                center.Children.Add(name);
                total = 2000;
                return true;
            }
            case "combo":
            {
                // Four round buttons are pressed one after another, faster and faster, then rush together and become the logo.
                const double size = 130, away = 84, across = 70;
                var stage = new Grid { Width = size, Height = size, HorizontalAlignment = HorizontalAlignment.Center };
                var places = new[] { (Text: "A", X: 0.0, Y: 1.0), (Text: "B", X: 1.0, Y: 0.0), (Text: "Y", X: 0.0, Y: -1.0), (Text: "X", X: -1.0, Y: 0.0) };
                int[] pressed = { 250, 500, 700, 850 };
                const int together = 1080;
                for (int i = 0; i < places.Length; i++)
                {
                    var (text, x, y) = places[i];
                    var move = new TranslateTransform(x * away, y * away);
                    var press = new ScaleTransform(1, 1);
                    var ripple = new ScaleTransform(1, 1);
                    var ring = new Ellipse { Stroke = accentBrush, StrokeThickness = 3, Opacity = 0, RenderTransformOrigin = new Point(0.5, 0.5), RenderTransform = ripple };
                    var lit = new Ellipse { Fill = accentBrush, Opacity = 0 };
                    var back = new Ellipse();
                    back.SetResourceReference(Shape.FillProperty, "TileBrush");
                    var letter = new TextBlock { Text = text, FontSize = 30, FontWeight = FontWeights.Bold, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
                    letter.SetResourceReference(TextBlock.ForegroundProperty, "FgBrush");
                    var face = new Grid { RenderTransformOrigin = new Point(0.5, 0.5), RenderTransform = press, Children = { back, lit, letter } };
                    var button = new Grid { Width = across, Height = across, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, RenderTransform = move, Children = { ring, face } };
                    // They stand outside the logo's square: the grid that holds them doesn't clip.
                    stage.Children.Add(button);

                    button.Opacity = 0;
                    var seen = new DoubleAnimationUsingKeyFrames();
                    foreach (var (ms, v) in new[] { (0, 0.0), (180, 1.0), (together + 190, 1.0), (together + 260, 0.0) })
                        seen.KeyFrames.Add(new LinearDoubleKeyFrame(v, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(ms))));
                    button.BeginAnimation(OpacityProperty, seen);
                    var push = new DoubleAnimationUsingKeyFrames { BeginTime = TimeSpan.FromMilliseconds(pressed[i]) };
                    foreach (var (ms, v) in new[] { (0, 1.0), (60, 0.8), (200, 1.0) }) push.KeyFrames.Add(new LinearDoubleKeyFrame(v, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(ms))));
                    press.BeginAnimation(ScaleTransform.ScaleXProperty, push);
                    press.BeginAnimation(ScaleTransform.ScaleYProperty, push);
                    lit.BeginAnimation(OpacityProperty, A(0, 1, 70, pressed[i]));
                    ring.BeginAnimation(OpacityProperty, A(0.8, 0, 420, pressed[i]));
                    ripple.BeginAnimation(ScaleTransform.ScaleXProperty, A(1, 1.7, 420, pressed[i], easeOut));
                    ripple.BeginAnimation(ScaleTransform.ScaleYProperty, A(1, 1.7, 420, pressed[i], easeOut));
                    var rush = new BackEase { Amplitude = 0.4, EasingMode = EasingMode.EaseIn };
                    move.BeginAnimation(TranslateTransform.XProperty, A(x * away, 0, 260, together, rush));
                    move.BeginAnimation(TranslateTransform.YProperty, A(y * away, 0, 260, together, rush));
                }
                var mark = BuildLogoMark(size);
                var pop = new ScaleTransform(0.45, 0.45);
                mark.RenderTransformOrigin = new Point(0.5, 0.5);
                mark.RenderTransform = pop;
                mark.Opacity = 0;
                mark.BeginAnimation(OpacityProperty, A(0, 1, 90, together + 200));
                pop.BeginAnimation(ScaleTransform.ScaleXProperty, A(0.45, 1, 420, together + 200, bounce));
                pop.BeginAnimation(ScaleTransform.ScaleYProperty, A(0.45, 1, 420, together + 200, bounce));
                stage.Children.Add(mark);
                center.Children.Add(stage);
                var name = IntroName();
                name.Margin = new Thickness(0, 34, 0, 0);
                name.Opacity = 0;
                name.BeginAnimation(OpacityProperty, A(0, 1, 340, together + 380));
                center.Children.Add(name);
                total = 2000;
                return true;
            }
            case "tv":
            {
                // An old television switches on: a bright line across the dark, the picture opens from it, rolls once and settles.
                cover.Background = Brushes.Black;
                var open = new ScaleTransform(0, 0.005);
                var screen = new Grid { RenderTransformOrigin = new Point(0.5, 0.5), RenderTransform = open, ClipToBounds = true };
                screen.SetResourceReference(Panel.BackgroundProperty, "BgBrush");
                var roll = new TranslateTransform();
                var picture = new StackPanel { HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, RenderTransform = roll };
                picture.Children.Add(BuildLogoMark(130));
                picture.Children.Add(IntroName(44));
                screen.Children.Add(picture);
                var lines = new DrawingBrush(new GeometryDrawing(new SolidColorBrush(Color.FromArgb(0x30, 0, 0, 0)), null, new RectangleGeometry(new Rect(0, 0, 4, 2))))
                    { TileMode = TileMode.Tile, Viewport = new Rect(0, 0, 4, 4), ViewportUnits = BrushMappingMode.Absolute, Viewbox = new Rect(0, 0, 4, 4), ViewboxUnits = BrushMappingMode.Absolute };
                lines.Freeze();
                screen.Children.Add(new Rectangle { Fill = lines });
                screen.Children.Add(new Rectangle { Fill = new RadialGradientBrush(new GradientStopCollection { new(Color.FromArgb(0, 0, 0, 0), 0.55), new(Color.FromArgb(0x90, 0, 0, 0), 1) }) { RadiusX = 0.75, RadiusY = 0.75 } });
                var glare = new Rectangle { Fill = Brushes.White };
                screen.Children.Add(glare);
                cover.Children.Add(screen);

                open.BeginAnimation(ScaleTransform.ScaleXProperty, A(0, 1, 260, 80, easeOut));
                open.BeginAnimation(ScaleTransform.ScaleYProperty, A(0.005, 1, 300, 400, easeOut));
                glare.BeginAnimation(OpacityProperty, A(1, 0, 520, 480));
                var rolling = new DoubleAnimationUsingKeyFrames { BeginTime = TimeSpan.FromMilliseconds(520) };
                foreach (var (ms, v) in new[] { (0, 0.0), (210, -640.0) }) rolling.KeyFrames.Add(new LinearDoubleKeyFrame(v, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(ms))));
                rolling.KeyFrames.Add(new DiscreteDoubleKeyFrame(640, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(215))));
                rolling.KeyFrames.Add(new EasingDoubleKeyFrame(0, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(520)), bounce));
                roll.BeginAnimation(TranslateTransform.YProperty, rolling);
                total = 1700;
                return true;
            }
            case "stars":
            {
                // Stars come out over a night sky, lines join twelve of them into the logo, and it lights up.
                const double size = 160;
                cover.Background = new LinearGradientBrush(BootNight, Color.FromRgb(0x10, 0x16, 0x2C), 90);
                var random = new Random();
                var sky = new Canvas { IsHitTestVisible = false };
                const double wide = 1280, tall = 800;
                for (int i = 0; i < 70; i++)
                {
                    double d = 1 + random.NextDouble() * 2.4;
                    var star = new Ellipse { Width = d, Height = d, Fill = Brushes.White, Opacity = 0 };
                    Canvas.SetLeft(star, random.NextDouble() * wide);
                    Canvas.SetTop(star, random.NextDouble() * tall);
                    star.BeginAnimation(OpacityProperty, A(0, 0.25 + random.NextDouble() * 0.6, 500, random.Next(600)));
                    sky.Children.Add(star);
                }
                cover.Children.Add(sky);

                var (outer, _, inner, _, _) = LogoShape(size);
                var figure = new Canvas { Width = size, Height = size };
                var outside = new[] { outer.TopLeft, new Point(size / 2, outer.Top), outer.TopRight, new Point(outer.Right, size / 2), outer.BottomRight, new Point(size / 2, outer.Bottom), outer.BottomLeft, new Point(outer.Left, size / 2) };
                var inside = new[] { inner.TopLeft, inner.TopRight, inner.BottomRight, inner.BottomLeft };
                var joined = new SolidColorBrush(Color.FromArgb(0xC0, accent.R, accent.G, accent.B));
                joined.Freeze();
                void Join(Point[] points, int start, int step)
                {
                    for (int i = 0; i < points.Length; i++)
                    {
                        Point p = points[i], next = points[(i + 1) % points.Length];
                        var line = new Line { X1 = p.X, Y1 = p.Y, X2 = p.X, Y2 = p.Y, Stroke = joined, StrokeThickness = 2, Opacity = 0 };
                        int at = start + i * step;
                        line.BeginAnimation(OpacityProperty, A(0, 1, 40, at));
                        line.BeginAnimation(Line.X2Property, A(p.X, next.X, step + 60, at, easeOut));
                        line.BeginAnimation(Line.Y2Property, A(p.Y, next.Y, step + 60, at, easeOut));
                        figure.Children.Add(line);
                    }
                    foreach (var p in points)
                    {
                        var twinkle = new ScaleTransform(0, 0);
                        var star = new Ellipse
                        {
                            Width = 18, Height = 18, RenderTransformOrigin = new Point(0.5, 0.5), RenderTransform = twinkle,
                            Fill = new RadialGradientBrush(new GradientStopCollection { new(Colors.White, 0), new(Colors.White, 0.22), new(Color.FromArgb(0x70, accent.R, accent.G, accent.B), 0.4), new(Color.FromArgb(0, accent.R, accent.G, accent.B), 1) }),
                        };
                        Canvas.SetLeft(star, p.X - 9);
                        Canvas.SetTop(star, p.Y - 9);
                        int at = 100 + random.Next(300);
                        twinkle.BeginAnimation(ScaleTransform.ScaleXProperty, A(0, 1, 350, at, bounce));
                        twinkle.BeginAnimation(ScaleTransform.ScaleYProperty, A(0, 1, 350, at, bounce));
                        figure.Children.Add(star);
                    }
                }
                Join(outside, 500, 80);
                Join(inside, 1000, 80);

                var stage = new Grid { Width = size, Height = size, HorizontalAlignment = HorizontalAlignment.Center };
                stage.Children.Add(figure);
                var mark = BuildLogoMark(size);
                mark.Effect = Perf.Active ? null : new DropShadowEffect { Color = accent, BlurRadius = 36, ShadowDepth = 0, Opacity = 0.8 };
                mark.Opacity = 0;
                mark.BeginAnimation(OpacityProperty, A(0, 1, 420, 1420));
                stage.Children.Add(mark);
                center.Children.Add(stage);
                var name = IntroName(44);
                name.Foreground = Brushes.White;
                name.Opacity = 0;
                name.BeginAnimation(OpacityProperty, A(0, 1, 450, 1450));
                center.Children.Add(name);
                total = 2100;
                return true;
            }
        }
        return false;
    }
}
