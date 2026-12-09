using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;
using SquareDeck.Services;

namespace SquareDeck;

/// <summary>
/// 10.5.0: more screen savers (Settings > Themes > Screen saver): Starfield, Floating lights, Aurora, Cover wall and
/// Bouncing logo. Each fills the black page StartScreensaver made; the moving clock is drawn over them there.
/// (Clock and Black screen need nothing drawn here.) With Reduce motion on they're drawn still.
/// </summary>
public partial class MainWindow
{
    private static Color SaverAccent => (Application.Current.Resources["AccentBrush"] as SolidColorBrush)?.Color ?? Color.FromRgb(0x20, 0xE0, 0xD0);

    private double SaverHeight => RootGrid.Height > 0 ? RootGrid.Height : 720;

    /// <summary>Stars drifting past at three depths, the near ones larger and faster, a few of them twinkling.</summary>
    private void BuildStarfieldSaver(Grid root)
    {
        double w = 1280, h = SaverHeight;
        root.Children.Add(new Rectangle { Fill = new LinearGradientBrush(Color.FromRgb(0x02, 0x03, 0x0A), Color.FromRgb(0x08, 0x0C, 0x1E), 90) });
        var sky = new Canvas { ClipToBounds = true };
        root.Children.Add(sky);
        var random = Random.Shared;
        for (int i = 0; i < 130; i++)
        {
            int depth = i % 3; // 0 far, 2 near
            double size = 1 + depth * 0.9 + random.NextDouble() * 0.8;
            var star = new Ellipse { Width = size, Height = size, Fill = Brushes.White, Opacity = 0.35 + depth * 0.25 + random.NextDouble() * 0.15 };
            Canvas.SetTop(star, random.NextDouble() * h);
            double x = random.NextDouble() * w;
            Canvas.SetLeft(star, x);
            sky.Children.Add(star);
            if (Theme.ReduceMotion) continue;
            var time = TimeSpan.FromSeconds(150 - depth * 45 + random.NextDouble() * 20);
            // Right to left, forever; each star starts part of the way across.
            star.BeginAnimation(Canvas.LeftProperty, new DoubleAnimation(w + 6, -6, time)
                { RepeatBehavior = RepeatBehavior.Forever, BeginTime = TimeSpan.FromSeconds(-time.TotalSeconds * (1 - x / w)) });
            if (i % 6 == 0)
                star.BeginAnimation(OpacityProperty, new DoubleAnimation(star.Opacity, 0.12, TimeSpan.FromSeconds(1.5 + random.NextDouble() * 3))
                    { AutoReverse = true, RepeatBehavior = RepeatBehavior.Forever });
        }
    }

    /// <summary>Large soft circles of light in the highlight color and its neighbours, wandering slowly.</summary>
    private void BuildLightsSaver(Grid root)
    {
        double w = 1280, h = SaverHeight;
        var accent = SaverAccent;
        root.Children.Add(new Rectangle { Fill = new SolidColorBrush(Color.FromRgb(0x05, 0x06, 0x0C)) });
        var air = new Canvas { ClipToBounds = true };
        root.Children.Add(air);
        Color[] colors =
        {
            accent, Color.FromRgb(accent.B, accent.R, accent.G), Color.FromRgb(accent.G, accent.B, accent.R),
            Color.FromRgb(0xFF, 0x7A, 0xB6), Color.FromRgb(0x6C, 0x8C, 0xFF), Color.FromRgb(0xFF, 0xC8, 0x5A),
        };
        var random = Random.Shared;
        for (int i = 0; i < 16; i++)
        {
            double size = 150 + random.NextDouble() * 260;
            var c = colors[i % colors.Length];
            var glow = new RadialGradientBrush();
            glow.GradientStops.Add(new GradientStop(Color.FromArgb(0x70, c.R, c.G, c.B), 0));
            glow.GradientStops.Add(new GradientStop(Color.FromArgb(0x38, c.R, c.G, c.B), 0.55));
            glow.GradientStops.Add(new GradientStop(Color.FromArgb(0x00, c.R, c.G, c.B), 1));
            var light = new Ellipse { Width = size, Height = size, Fill = glow, Opacity = 0.55 + random.NextDouble() * 0.4 };
            double x = random.NextDouble() * w - size / 2, y = random.NextDouble() * h - size / 2;
            Canvas.SetLeft(light, x);
            Canvas.SetTop(light, y);
            air.Children.Add(light);
            if (Theme.ReduceMotion) continue;
            var ease = new SineEase { EasingMode = EasingMode.EaseInOut };
            light.BeginAnimation(Canvas.LeftProperty, new DoubleAnimation(x, random.NextDouble() * w - size / 2, TimeSpan.FromSeconds(22 + random.NextDouble() * 24))
                { AutoReverse = true, RepeatBehavior = RepeatBehavior.Forever, EasingFunction = ease });
            light.BeginAnimation(Canvas.TopProperty, new DoubleAnimation(y, random.NextDouble() * h - size / 2, TimeSpan.FromSeconds(18 + random.NextDouble() * 22))
                { AutoReverse = true, RepeatBehavior = RepeatBehavior.Forever, EasingFunction = ease });
            light.BeginAnimation(OpacityProperty, new DoubleAnimation(light.Opacity, 0.25, TimeSpan.FromSeconds(7 + random.NextDouble() * 9))
                { AutoReverse = true, RepeatBehavior = RepeatBehavior.Forever, EasingFunction = ease });
        }
    }

    /// <summary>Curtains of green, teal and violet light swaying over a night sky.</summary>
    private void BuildAuroraSaver(Grid root)
    {
        double w = 1280, h = SaverHeight;
        root.Children.Add(new Rectangle { Fill = new LinearGradientBrush(Color.FromRgb(0x02, 0x06, 0x14), Color.FromRgb(0x06, 0x10, 0x1C), 90) });
        var sky = new Canvas { ClipToBounds = true };
        root.Children.Add(sky);
        Color[] colors = { Color.FromRgb(0x3C, 0xF0, 0x9A), Color.FromRgb(0x2C, 0xD8, 0xD0), Color.FromRgb(0x8A, 0x5C, 0xF0), Color.FromRgb(0x4C, 0xE8, 0x70), Color.FromRgb(0xC0, 0x58, 0xE0) };
        var random = Random.Shared;
        for (int i = 0; i < colors.Length; i++)
        {
            var c = colors[i];
            // A curtain: bright along one edge, fading upward, soft at both ends.
            var down = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(0, 1) };
            down.GradientStops.Add(new GradientStop(Color.FromArgb(0x00, c.R, c.G, c.B), 0));
            down.GradientStops.Add(new GradientStop(Color.FromArgb(0x58, c.R, c.G, c.B), 0.62));
            down.GradientStops.Add(new GradientStop(Color.FromArgb(0x98, c.R, c.G, c.B), 0.8));
            down.GradientStops.Add(new GradientStop(Color.FromArgb(0x00, c.R, c.G, c.B), 1));
            var ends = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(1, 0) };
            ends.GradientStops.Add(new GradientStop(Colors.Transparent, 0));
            ends.GradientStops.Add(new GradientStop(Colors.White, 0.3));
            ends.GradientStops.Add(new GradientStop(Colors.White, 0.7));
            ends.GradientStops.Add(new GradientStop(Colors.Transparent, 1));
            double wide = w * (0.7 + random.NextDouble() * 0.5), tall = h * (0.45 + random.NextDouble() * 0.25);
            var skew = new SkewTransform(-18 + i * 9, 0);
            var move = new TranslateTransform();
            var curtain = new Rectangle { Width = wide, Height = tall, Fill = down, OpacityMask = ends, Opacity = 0.75,
                                          RenderTransformOrigin = new Point(0.5, 1), RenderTransform = new TransformGroup { Children = { skew, move } } };
            double x = -w * 0.2 + i * w * 0.2, y = h * 0.04 + i % 3 * h * 0.09;
            Canvas.SetLeft(curtain, x);
            Canvas.SetTop(curtain, y);
            sky.Children.Add(curtain);
            if (Theme.ReduceMotion) continue;
            var ease = new SineEase { EasingMode = EasingMode.EaseInOut };
            skew.BeginAnimation(SkewTransform.AngleXProperty, new DoubleAnimation(skew.AngleX, skew.AngleX + (i % 2 == 0 ? 22 : -22), TimeSpan.FromSeconds(13 + i * 3))
                { AutoReverse = true, RepeatBehavior = RepeatBehavior.Forever, EasingFunction = ease });
            move.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(-120, 160, TimeSpan.FromSeconds(26 + i * 5))
                { AutoReverse = true, RepeatBehavior = RepeatBehavior.Forever, EasingFunction = ease });
            curtain.BeginAnimation(OpacityProperty, new DoubleAnimation(0.75, 0.3, TimeSpan.FromSeconds(8 + i * 2.5))
                { AutoReverse = true, RepeatBehavior = RepeatBehavior.Forever, EasingFunction = ease });
        }
        // A few stars behind it.
        for (int i = 0; i < 50; i++)
        {
            var star = new Ellipse { Width = 1.6, Height = 1.6, Fill = Brushes.White, Opacity = 0.25 + random.NextDouble() * 0.4 };
            Canvas.SetLeft(star, random.NextDouble() * w);
            Canvas.SetTop(star, random.NextDouble() * h * 0.7);
            sky.Children.Insert(0, star);
        }
    }

    /// <summary>
    /// Your games' covers as a wall of three rows sliding slowly past one another, tilted a little and dimmed.
    /// Returns false when there are too few covers loaded to fill it (the gradient shows then).
    /// </summary>
    private bool BuildCoverWallSaver(Grid root)
    {
        var covers = AllGames.Where(g => g.IsGame && g.Cover != null).Select(g => g.Cover!).OrderBy(_ => Random.Shared.Next()).Take(36).ToList();
        if (covers.Count < 6) return false;
        double h = SaverHeight;
        const int rows = 3;
        const double gap = 10;
        double tile = (h * 1.25 - gap * (rows + 1)) / rows;
        var wall = new StackPanel { VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Left,
                                    RenderTransformOrigin = new Point(0.5, 0.5), RenderTransform = new RotateTransform(-7) };
        int perRow = Math.Max(8, (int)Math.Ceiling(1700 / (tile + gap)) + 1); // a row is always wider than the screen
        for (int r = 0; r < rows; r++)
        {
            var row = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, gap / 2, 0, gap / 2) };
            // Each row holds its covers twice over, so it can slide one full set along and start again unseen.
            for (int pass = 0; pass < 2; pass++)
                for (int i = 0; i < perRow; i++)
                    row.Children.Add(new Border { Width = tile, Height = tile, Margin = new Thickness(gap / 2, 0, gap / 2, 0), CornerRadius = new CornerRadius(10),
                                                  Background = new ImageBrush(covers[(r * perRow + i) % covers.Count]) { Stretch = Stretch.UniformToFill } });
            double set = perRow * (tile + gap);
            var slide = new TranslateTransform(r % 2 == 0 ? -200 : -200 - set, 0);
            row.RenderTransform = slide;
            if (!Theme.ReduceMotion)
                slide.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(r % 2 == 0 ? -200 : -200 - set, r % 2 == 0 ? -200 - set : -200, TimeSpan.FromSeconds(set / (14 + r * 5)))
                    { RepeatBehavior = RepeatBehavior.Forever });
            wall.Children.Add(row);
        }
        var holder = new Canvas { ClipToBounds = true };
        Canvas.SetTop(wall, -h * 0.125);
        holder.Children.Add(wall);
        root.Children.Add(holder);
        root.Children.Add(new Rectangle { Fill = new SolidColorBrush(Color.FromArgb(0x78, 0, 0, 0)) });
        return true;
    }

    /// <summary>SquareDeck's mark and name gliding across black, turning a new color every time they touch an edge.</summary>
    private void BuildBounceSaver(Grid root, CancellationToken ct)
    {
        double w = 1280, h = SaverHeight;
        var name = new TextBlock { Text = "SquareDeck", FontSize = 34, FontWeight = FontWeights.SemiBold, Margin = new Thickness(16, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
        Loc.SetKeep(name, true);
        var badge = new StackPanel { Orientation = Orientation.Horizontal };
        var mark = BuildLogoMark(64);
        badge.Children.Add(mark);
        badge.Children.Add(name);
        var air = new Canvas { ClipToBounds = true };
        air.Children.Add(badge);
        root.Children.Add(air);

        Color[] colors = { SaverAccent, Color.FromRgb(0xFF, 0x5A, 0x7A), Color.FromRgb(0xFF, 0xC8, 0x3C), Color.FromRgb(0x5A, 0xE0, 0x8C), Color.FromRgb(0x6C, 0x9C, 0xFF), Color.FromRgb(0xD0, 0x7C, 0xFF), Colors.White };
        int color = 0;
        void Paint()
        {
            var c = colors[color % colors.Length];
            var ink = new SolidColorBrush(c);
            name.Foreground = ink;
            mark.BorderBrush = ink;
            if (mark.Child is Border inner) inner.Background = ink;
            badge.Effect = new System.Windows.Media.Effects.DropShadowEffect { Color = c, BlurRadius = 26, ShadowDepth = 0, Opacity = 0.75 };
        }
        Paint();
        double x = 80 + Random.Shared.NextDouble() * 500, y = 60 + Random.Shared.NextDouble() * 300, dx = 62, dy = 44; // units a second
        Canvas.SetLeft(badge, x);
        Canvas.SetTop(badge, y);
        if (Theme.ReduceMotion) return;
        var last = DateTime.UtcNow;
        EventHandler? frame = null;
        frame = (_, _) =>
        {
            if (ct.IsCancellationRequested) { CompositionTarget.Rendering -= frame; return; }
            var now = DateTime.UtcNow;
            double dt = Math.Min(0.1, (now - last).TotalSeconds);
            last = now;
            double bw = badge.ActualWidth > 0 ? badge.ActualWidth : 280, bh = badge.ActualHeight > 0 ? badge.ActualHeight : 64;
            x += dx * dt;
            y += dy * dt;
            bool hit = false;
            if (x <= 0) { x = 0; dx = Math.Abs(dx); hit = true; }
            else if (x + bw >= w) { x = w - bw; dx = -Math.Abs(dx); hit = true; }
            if (y <= 0) { y = 0; dy = Math.Abs(dy); hit = true; }
            else if (y + bh >= h) { y = h - bh; dy = -Math.Abs(dy); hit = true; }
            if (hit) { color++; Paint(); }
            Canvas.SetLeft(badge, x);
            Canvas.SetTop(badge, y);
        };
        CompositionTarget.Rendering += frame;
    }
}
