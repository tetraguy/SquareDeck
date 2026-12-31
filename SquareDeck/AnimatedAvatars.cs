using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;
using SquareDeck.Services;

namespace SquareDeck;

/// <summary>
/// 9.4.1: animated profile pictures ("anim:N"), drawn in code on a 100×100 canvas and scaled to the size asked for.
/// They hold still with Reduce motion on.
/// </summary>
public static class AnimatedAvatars
{
    public static readonly (string Name, string Color)[] All =
    {
        ("Slime", "#22A06B"), ("Chomper", "#7B5BD6"), ("Ghost", "#334155"), ("Planet", "#1D4ED8"), ("Robot", "#0E7490"),
        ("Flame", "#B91C1C"), ("Cat", "#EA580C"), ("Rocket", "#1E1B4B"), ("Equalizer", "#9F1239"), ("Sunny", "#0284C7"),
    };

    private static bool Still => Theme.ReduceMotion;

    public static FrameworkElement Build(int index, double size)
    {
        index = Math.Clamp(index, 0, All.Length - 1);
        var grid = new Grid { Width = size, Height = size };
        grid.Children.Add(new Ellipse { Fill = Back(index) });
        var canvas = Draw(index);
        canvas.Clip = new EllipseGeometry(new Point(50, 50), 50, 50);
        grid.Children.Add(new Viewbox { Child = canvas, Stretch = Stretch.Uniform });
        var ring = new Ellipse { StrokeThickness = Math.Max(2, size / 28) };
        ring.SetResourceReference(Shape.StrokeProperty, "AccentBrush");
        grid.Children.Add(ring);
        return grid;
    }

    /// <summary>The same picture filling whatever it's put in, with no shape or ring of its own (AvatarShapes gives it one).</summary>
    public static FrameworkElement Fill(int index)
    {
        index = Math.Clamp(index, 0, All.Length - 1);
        var grid = new Grid();
        grid.Children.Add(new Rectangle { Fill = Back(index) });
        grid.Children.Add(new Viewbox { Child = Draw(index), Stretch = Stretch.UniformToFill, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center });
        return grid;
    }

    private static Brush Back(int index)
    {
        var c = (Color)ColorConverter.ConvertFromString(All[index].Color);
        return new LinearGradientBrush(Color.FromRgb((byte)Math.Min(255, c.R + 40), (byte)Math.Min(255, c.G + 40), (byte)Math.Min(255, c.B + 40)),
                                       Color.FromRgb((byte)(c.R * 0.55), (byte)(c.G * 0.55), (byte)(c.B * 0.55)), 45);
    }

    private static Canvas Draw(int index)
    {
        var canvas = new Canvas { Width = 100, Height = 100, ClipToBounds = true };
        switch (index)
        {
            case 0: Slime(canvas); break;
            case 1: Chomper(canvas); break;
            case 2: Ghost(canvas); break;
            case 3: Planet(canvas); break;
            case 4: Robot(canvas); break;
            case 5: Flame(canvas); break;
            case 6: Cat(canvas); break;
            case 7: Rocket(canvas); break;
            case 8: Equalizer(canvas); break;
            default: Sunny(canvas); break;
        }
        return canvas;
    }

    // ---------------------------------------------------------------- helpers

    private static T At<T>(T e, double x, double y) where T : UIElement { Canvas.SetLeft(e, x); Canvas.SetTop(e, y); return e; }
    private static SolidColorBrush B(string hex) => new((Color)ColorConverter.ConvertFromString(hex));
    private static Ellipse Dot(double w, double h, string hex) => new() { Width = w, Height = h, Fill = B(hex) };

    private static void Run(Animatable target, DependencyProperty property, AnimationTimeline animation)
    {
        if (Still) return;
        target.BeginAnimation(property, animation);
    }

    private static void Run(UIElement target, DependencyProperty property, AnimationTimeline animation)
    {
        if (Still) return;
        target.BeginAnimation(property, animation);
    }

    private static DoubleAnimation Swing(double from, double to, double seconds, IEasingFunction? ease = null) =>
        new(from, to, TimeSpan.FromSeconds(seconds)) { AutoReverse = true, RepeatBehavior = RepeatBehavior.Forever, EasingFunction = ease ?? new SineEase { EasingMode = EasingMode.EaseInOut } };

    private static DoubleAnimationUsingKeyFrames Keys(double seconds, params (double At, double Value)[] keys)
    {
        var a = new DoubleAnimationUsingKeyFrames { RepeatBehavior = RepeatBehavior.Forever, Duration = TimeSpan.FromSeconds(seconds) };
        foreach (var (at, value) in keys) a.KeyFrames.Add(new LinearDoubleKeyFrame(value, KeyTime.FromTimeSpan(TimeSpan.FromSeconds(at))));
        return a;
    }

    /// <summary>Eyes that blink every few seconds: two dots squashed flat for a moment.</summary>
    private static void Eyes(Canvas c, double x1, double x2, double y, double size, string hex = "#1F2937")
    {
        var blink = new ScaleTransform(1, 1, 0, size / 2);
        foreach (var x in new[] { x1, x2 })
        {
            var eye = At(Dot(size, size, hex), x, y);
            eye.RenderTransform = blink;
            c.Children.Add(eye);
        }
        Run(blink, ScaleTransform.ScaleYProperty, Keys(3.4, (0, 1), (3.0, 1), (3.1, 0.1), (3.2, 1), (3.4, 1)));
    }

    // ---------------------------------------------------------------- the pictures

    private static void Slime(Canvas c)
    {
        // A jelly blob that hops and squashes.
        var body = new Path { Fill = B("#7CF0B5"), Data = Geometry.Parse("M 20,78 C 18,50 32,30 50,30 C 68,30 82,50 80,78 Z"), Stroke = B("#0F5132"), StrokeThickness = 2 };
        var group = new Canvas { Width = 100, Height = 100 };
        group.Children.Add(body);
        group.Children.Add(At(new Ellipse { Width = 12, Height = 7, Fill = new SolidColorBrush(Color.FromArgb(0x99, 255, 255, 255)) }, 32, 40));
        Eyes(group, 38, 54, 50, 8, "#0F5132");
        group.Children.Add(At(new Path { Data = Geometry.Parse("M 0,0 Q 6,6 12,0"), Stroke = B("#0F5132"), StrokeThickness = 2 }, 44, 62));
        var squash = new ScaleTransform(1, 1, 50, 78);
        var hop = new TranslateTransform();
        group.RenderTransform = new TransformGroup { Children = { squash, hop } };
        c.Children.Add(At(new Ellipse { Width = 50, Height = 6, Fill = new SolidColorBrush(Color.FromArgb(0x40, 0, 0, 0)) }, 25, 78));
        c.Children.Add(group);
        Run(hop, TranslateTransform.YProperty, Keys(1.2, (0, 0), (0.15, 0), (0.5, -14), (0.85, 0), (1.2, 0)));
        Run(squash, ScaleTransform.ScaleYProperty, Keys(1.2, (0, 0.82), (0.15, 1.08), (0.5, 1), (0.85, 1.05), (0.95, 0.82), (1.2, 0.82)));
        Run(squash, ScaleTransform.ScaleXProperty, Keys(1.2, (0, 1.15), (0.15, 0.94), (0.5, 1), (0.85, 0.97), (0.95, 1.15), (1.2, 1.15)));
    }

    private static void Chomper(Canvas c)
    {
        // A round monster opening and closing its toothy mouth.
        c.Children.Add(At(Dot(66, 66, "#C4B5FD"), 17, 17));
        c.Children.Add(At(new Ellipse { Width = 22, Height = 22, Fill = Brushes.White, Stroke = B("#312E81"), StrokeThickness = 2 }, 39, 22));
        var pupil = At(Dot(9, 9, "#312E81"), 45.5, 30);
        c.Children.Add(pupil);
        var mouth = new Grid { Width = 40, Height = 18 };
        mouth.Children.Add(new Rectangle { RadiusX = 8, RadiusY = 8, Fill = B("#4C1D95") });
        mouth.Children.Add(new Path { Data = Geometry.Parse("M 4,0 L 8,6 L 12,0 L 16,6 L 20,0 L 24,6 L 28,0 L 32,6 L 36,0 Z"), Fill = Brushes.White, Stretch = Stretch.None });
        var open = new ScaleTransform(1, 1, 20, 0);
        mouth.RenderTransform = open;
        c.Children.Add(At(mouth, 30, 52));
        Run(open, ScaleTransform.ScaleYProperty, Keys(0.9, (0, 1), (0.3, 0.15), (0.45, 0.15), (0.9, 1)));
        var look = new TranslateTransform();
        pupil.RenderTransform = look;
        Run(look, TranslateTransform.XProperty, Keys(3, (0, 0), (0.8, -4), (1.6, -4), (2.2, 4), (3, 0)));
    }

    private static void Ghost(Canvas c)
    {
        // A friendly ghost floating up and down, its wavy hem rippling.
        var ghost = new Canvas { Width = 100, Height = 100 };
        var hem = new TranslateTransform();
        var body = new Path { Fill = Brushes.White, Data = Geometry.Parse("M 26,80 L 26,46 C 26,26 74,26 74,46 L 74,80 Q 68,72 62,80 Q 56,72 50,80 Q 44,72 38,80 Q 32,72 26,80 Z") };
        ghost.Children.Add(body);
        Eyes(ghost, 38, 54, 46, 8);
        ghost.Children.Add(At(new Ellipse { Width = 8, Height = 10, Fill = B("#1F2937") }, 46, 58));
        ghost.Children.Add(At(Dot(8, 4, "#FBCFE8"), 30, 56));
        ghost.Children.Add(At(Dot(8, 4, "#FBCFE8"), 62, 56));
        var floatUp = new TranslateTransform();
        var tilt = new RotateTransform(0, 50, 50);
        ghost.RenderTransform = new TransformGroup { Children = { tilt, floatUp } };
        c.Children.Add(ghost);
        Run(floatUp, TranslateTransform.YProperty, Swing(4, -6, 1.4));
        Run(tilt, RotateTransform.AngleProperty, Swing(-5, 5, 1.8));
    }

    private static void Planet(Canvas c)
    {
        // A ringed planet that wobbles, with a moon going round it and twinkling stars.
        foreach (var (x, y, s) in new[] { (14.0, 18.0, 3.0), (80, 14, 2), (84, 70, 3), (12, 74, 2), (60, 8, 2) })
        {
            var star = At(Dot(s, s, "#FFFFFF"), x, y);
            c.Children.Add(star);
            Run(star, UIElement.OpacityProperty, Swing(1, 0.2, 0.6 + x / 100));
        }
        var planet = new Canvas { Width = 100, Height = 100 };
        var p = At(new Ellipse { Width = 46, Height = 46, Fill = new LinearGradientBrush(Color.FromRgb(0xFD, 0xBA, 0x74), Color.FromRgb(0xEA, 0x58, 0x0C), 60) }, 27, 27);
        planet.Children.Add(p);
        planet.Children.Add(At(new Ellipse { Width = 80, Height = 20, Stroke = B("#FDE68A"), StrokeThickness = 4 }, 10, 40));
        planet.Children.Add(At(new Path { Data = Geometry.Parse("M 0,0 A 23,23 0 0 0 46,0"), Fill = new LinearGradientBrush(Color.FromRgb(0xFD, 0xBA, 0x74), Color.FromRgb(0xEA, 0x58, 0x0C), 60) }, 27, 50));
        var wobble = new RotateTransform(-14, 50, 50);
        planet.RenderTransform = wobble;
        c.Children.Add(planet);
        Run(wobble, RotateTransform.AngleProperty, Swing(-18, -8, 2.2));
        var moonHolder = new Canvas { Width = 100, Height = 100 };
        moonHolder.Children.Add(At(Dot(10, 10, "#E2E8F0"), 45, 4));
        var orbit = new RotateTransform(0, 50, 50);
        moonHolder.RenderTransform = orbit;
        c.Children.Add(moonHolder);
        Run(orbit, RotateTransform.AngleProperty, new DoubleAnimation(0, 360, TimeSpan.FromSeconds(4)) { RepeatBehavior = RepeatBehavior.Forever });
    }

    private static void Robot(Canvas c)
    {
        // A robot head: antenna light blinks, eyes scan left and right.
        c.Children.Add(At(new Rectangle { Width = 3, Height = 14, Fill = B("#94A3B8") }, 48.5, 14));
        var bulb = At(Dot(10, 10, "#F43F5E"), 45, 8);
        c.Children.Add(bulb);
        Run(bulb, UIElement.OpacityProperty, Keys(1, (0, 1), (0.5, 1), (0.55, 0.25), (1, 0.25)));
        c.Children.Add(At(new Rectangle { Width = 56, Height = 46, RadiusX = 10, RadiusY = 10, Fill = B("#CBD5E1"), Stroke = B("#475569"), StrokeThickness = 2 }, 22, 28));
        c.Children.Add(At(new Rectangle { Width = 8, Height = 16, RadiusX = 3, RadiusY = 3, Fill = B("#94A3B8") }, 15, 43));
        c.Children.Add(At(new Rectangle { Width = 8, Height = 16, RadiusX = 3, RadiusY = 3, Fill = B("#94A3B8") }, 77, 43));
        var visor = new Rectangle { Width = 42, Height = 14, RadiusX = 7, RadiusY = 7, Fill = B("#0F172A") };
        c.Children.Add(At(visor, 29, 36));
        var eyes = new Canvas { Width = 100, Height = 100 };
        eyes.Children.Add(At(Dot(7, 7, "#22D3EE"), 36, 39.5));
        eyes.Children.Add(At(Dot(7, 7, "#22D3EE"), 50, 39.5));
        var scan = new TranslateTransform();
        eyes.RenderTransform = scan;
        c.Children.Add(eyes);
        Run(scan, TranslateTransform.XProperty, Keys(2.4, (0, 0), (0.6, 6), (1.2, 6), (1.8, -0), (2.4, 0)));
        var grille = new Path { Data = Geometry.Parse("M 38,60 L 62,60 M 38,65 L 62,65"), Stroke = B("#475569"), StrokeThickness = 2 };
        c.Children.Add(grille);
    }

    private static void Flame(Canvas c)
    {
        // A little flame flickering, with sparks rising.
        var outer = new Path { Fill = new LinearGradientBrush(Color.FromRgb(0xFD, 0xE0, 0x47), Color.FromRgb(0xF9, 0x73, 0x16), 90),
                               Data = Geometry.Parse("M 50,14 C 58,32 76,40 72,62 C 70,76 60,84 50,84 C 40,84 30,76 28,62 C 26,48 40,42 42,30 C 46,38 48,42 50,14 Z") };
        var inner = new Path { Fill = B("#FEF3C7"), Data = Geometry.Parse("M 50,46 C 54,56 62,60 60,70 C 59,77 55,80 50,80 C 45,80 41,77 40,70 C 39,62 46,58 50,46 Z") };
        var flicker = new ScaleTransform(1, 1, 50, 84);
        var lean = new SkewTransform(0, 0, 50, 84);
        var flame = new Canvas { Width = 100, Height = 100, RenderTransform = new TransformGroup { Children = { flicker, lean } } };
        flame.Children.Add(outer);
        flame.Children.Add(inner);
        Eyes(flame, 43, 53, 64, 5, "#7C2D12");
        c.Children.Add(flame);
        Run(flicker, ScaleTransform.ScaleYProperty, Keys(0.8, (0, 1), (0.2, 1.08), (0.4, 0.95), (0.6, 1.05), (0.8, 1)));
        Run(lean, SkewTransform.AngleXProperty, Swing(-6, 6, 0.9));
        for (int i = 0; i < 3; i++)
        {
            var spark = At(Dot(4, 4, "#FDE047"), 36 + i * 13, 70);
            var rise = new TranslateTransform();
            spark.RenderTransform = rise;
            c.Children.Add(spark);
            var begin = TimeSpan.FromSeconds(i * 0.45);
            Run(rise, TranslateTransform.YProperty, new DoubleAnimation(0, -66, TimeSpan.FromSeconds(1.4)) { BeginTime = begin, RepeatBehavior = RepeatBehavior.Forever });
            Run(spark, UIElement.OpacityProperty, new DoubleAnimation(1, 0, TimeSpan.FromSeconds(1.4)) { BeginTime = begin, RepeatBehavior = RepeatBehavior.Forever });
        }
    }

    private static void Cat(Canvas c)
    {
        // A cat face: ears twitch, eyes blink, whiskers wiggle.
        var leftEar = new Path { Fill = B("#FDBA74"), Data = Geometry.Parse("M 22,44 L 28,14 L 46,32 Z") };
        var rightEar = new Path { Fill = B("#FDBA74"), Data = Geometry.Parse("M 78,44 L 72,14 L 54,32 Z") };
        var twitch = new RotateTransform(0, 34, 36);
        leftEar.RenderTransform = twitch;
        c.Children.Add(leftEar);
        c.Children.Add(rightEar);
        Run(twitch, RotateTransform.AngleProperty, Keys(2.6, (0, 0), (2.0, 0), (2.1, -14), (2.2, 0), (2.3, -10), (2.4, 0), (2.6, 0)));
        c.Children.Add(At(new Ellipse { Width = 60, Height = 52, Fill = B("#FDBA74") }, 20, 28));
        c.Children.Add(At(new Ellipse { Width = 30, Height = 20, Fill = B("#FFEDD5") }, 35, 54));
        Eyes(c, 34, 56, 44, 10, "#1F2937");
        c.Children.Add(At(new Path { Data = Geometry.Parse("M 0,0 L 6,0 L 3,4 Z"), Fill = B("#DB2777") }, 47, 56));
        c.Children.Add(At(new Path { Data = Geometry.Parse("M 0,0 Q 3,4 6,0 Q 9,4 12,0"), Stroke = B("#7C2D12"), StrokeThickness = 1.6 }, 44, 61));
        var whiskers = new Path { Data = Geometry.Parse("M 30,58 L 10,54 M 30,62 L 10,64 M 70,58 L 90,54 M 70,62 L 90,64"), Stroke = B("#7C2D12"), StrokeThickness = 1.4 };
        var wiggle = new TranslateTransform();
        whiskers.RenderTransform = wiggle;
        c.Children.Add(whiskers);
        Run(wiggle, TranslateTransform.YProperty, Swing(-1, 1, 0.35));
    }

    private static void Rocket(Canvas c)
    {
        // A rocket shaking as it flies, its flame flickering and stars streaming past.
        for (int i = 0; i < 6; i++)
        {
            var star = At(new Rectangle { Width = 2, Height = 8 + i % 3 * 4, Fill = Brushes.White, Opacity = 0.7 }, 10 + i * 15, -10);
            var fall = new TranslateTransform();
            star.RenderTransform = fall;
            c.Children.Add(star);
            Run(fall, TranslateTransform.YProperty, new DoubleAnimation(-10, 120, TimeSpan.FromSeconds(0.9 + i % 3 * 0.25)) { BeginTime = TimeSpan.FromSeconds(i * 0.17), RepeatBehavior = RepeatBehavior.Forever });
        }
        var rocket = new Canvas { Width = 100, Height = 100 };
        var flame = new Path { Fill = new LinearGradientBrush(Color.FromRgb(0xFD, 0xE0, 0x47), Color.FromRgb(0xF9, 0x73, 0x16), 90), Data = Geometry.Parse("M 42,70 Q 50,96 58,70 Z") };
        var flameSize = new ScaleTransform(1, 1, 50, 70);
        flame.RenderTransform = flameSize;
        rocket.Children.Add(flame);
        rocket.Children.Add(new Path { Fill = B("#DC2626"), Data = Geometry.Parse("M 38,58 L 28,74 L 40,70 Z M 62,58 L 72,74 L 60,70 Z") });
        rocket.Children.Add(new Path { Fill = B("#F1F5F9"), Stroke = B("#94A3B8"), StrokeThickness = 1.5, Data = Geometry.Parse("M 50,12 C 64,24 64,52 60,72 L 40,72 C 36,52 36,24 50,12 Z") });
        rocket.Children.Add(At(new Ellipse { Width = 12, Height = 12, Fill = B("#38BDF8"), Stroke = B("#475569"), StrokeThickness = 2 }, 44, 34));
        var shake = new TranslateTransform();
        rocket.RenderTransform = shake;
        c.Children.Add(rocket);
        Run(flameSize, ScaleTransform.ScaleYProperty, Swing(0.7, 1.15, 0.12));
        Run(shake, TranslateTransform.XProperty, Swing(-1.2, 1.2, 0.08, new PowerEase()));
        Run(shake, TranslateTransform.YProperty, Swing(2, -3, 1.2));
    }

    private static void Equalizer(Canvas c)
    {
        // Music bars dancing, under a bobbing note.
        string[] colors = { "#F472B6", "#FB923C", "#FACC15", "#4ADE80", "#38BDF8" };
        for (int i = 0; i < 5; i++)
        {
            var bar = new Rectangle { Width = 10, Height = 40, RadiusX = 3, RadiusY = 3, Fill = B(colors[i]) };
            var grow = new ScaleTransform(1, 0.5, 5, 40);
            bar.RenderTransform = grow;
            c.Children.Add(At(bar, 21 + i * 12, 38));
            var keys = new DoubleAnimationUsingKeyFrames { RepeatBehavior = RepeatBehavior.Forever, Duration = TimeSpan.FromSeconds(1.6) };
            var random = new Random(i * 7 + 3);
            for (int k = 0; k <= 8; k++) keys.KeyFrames.Add(new EasingDoubleKeyFrame(k == 8 ? 0.5 : 0.25 + random.NextDouble() * 0.75, KeyTime.FromTimeSpan(TimeSpan.FromSeconds(k * 0.2)), new SineEase()));
            Run(grow, ScaleTransform.ScaleYProperty, keys);
        }
        var note = new TextBlock { Text = "♪", FontSize = 22, Foreground = Brushes.White, FontWeight = FontWeights.Bold };
        var bob = new TranslateTransform();
        var tip = new RotateTransform(0, 8, 14);
        note.RenderTransform = new TransformGroup { Children = { tip, bob } };
        c.Children.Add(At(note, 42, 8));
        Run(bob, TranslateTransform.YProperty, Swing(0, -5, 0.6));
        Run(tip, RotateTransform.AngleProperty, Swing(-12, 12, 1.2));
    }

    private static void Sunny(Canvas c)
    {
        // A smiling sun with turning rays, and a cloud drifting by.
        var rays = new Canvas { Width = 100, Height = 100 };
        for (int i = 0; i < 12; i++)
        {
            var ray = new Rectangle { Width = 5, Height = 13, RadiusX = 2.5, RadiusY = 2.5, Fill = B("#FDE047"), RenderTransform = new RotateTransform(i * 30, 2.5, 38) };
            rays.Children.Add(At(ray, 47.5, 12));
        }
        var turn = new RotateTransform(0, 50, 50);
        rays.RenderTransform = turn;
        c.Children.Add(rays);
        Run(turn, RotateTransform.AngleProperty, new DoubleAnimation(0, 360, TimeSpan.FromSeconds(10)) { RepeatBehavior = RepeatBehavior.Forever });
        var face = At(new Ellipse { Width = 46, Height = 46, Fill = new RadialGradientBrush(Color.FromRgb(0xFE, 0xF0, 0x8A), Color.FromRgb(0xFA, 0xCC, 0x15)) }, 27, 27);
        c.Children.Add(face);
        Eyes(c, 40, 54, 44, 6, "#78350F");
        c.Children.Add(At(new Path { Data = Geometry.Parse("M 0,0 Q 7,8 14,0"), Stroke = B("#78350F"), StrokeThickness = 2.2, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round }, 43, 56));
        var cloud = new Canvas { Width = 40, Height = 20 };
        cloud.Children.Add(At(Dot(18, 14, "#F8FAFC"), 0, 6));
        cloud.Children.Add(At(Dot(20, 18, "#F8FAFC"), 10, 0));
        cloud.Children.Add(At(Dot(16, 12, "#F8FAFC"), 22, 8));
        var drift = new TranslateTransform();
        cloud.RenderTransform = drift;
        c.Children.Add(At(cloud, 0, 66));
        Run(drift, TranslateTransform.XProperty, new DoubleAnimation(-40, 110, TimeSpan.FromSeconds(6)) { RepeatBehavior = RepeatBehavior.Forever });
    }
}
