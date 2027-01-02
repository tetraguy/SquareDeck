using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Shapes;
using System.Windows.Threading;
using SquareDeck.Services;

namespace SquareDeck.Screens;

// Thirteen more animations for the splash while a game starts (Settings > Gaming > Splash animation): vault, coin,
// comet, curtain, vinyl, radar, fireworks, rain, blinds, planets, countdown, aurora and bubbles. They're listed in
// LaunchSplashScreen.Styles with the first nineteen; this file only draws them.
public sealed partial class LaunchSplashScreen
{
    private static readonly EasingMode Out = EasingMode.EaseOut;

    /// <summary>The classic arrival: the cover pops in (after a wait, for styles that uncover it), then breathes.</summary>
    private static void PopIn(ScaleTransform scale, double delayMs = 0, double from = 0.85)
    {
        var pop = new DoubleAnimation(from, 1, Ms(420)) { BeginTime = TimeSpan.FromMilliseconds(delayMs), EasingFunction = new BackEase { Amplitude = 0.4, EasingMode = Out } };
        pop.Completed += (_, _) => Breathe(scale);
        Both(scale, pop);
    }

    /// <summary>A layer of no size in the middle of the screen, behind the cover: things on it are placed from the cover's center.</summary>
    private static Canvas Behind(Grid root)
    {
        var layer = new Canvas { Width = 0, Height = 0, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, IsHitTestVisible = false };
        root.Children.Insert(Math.Min(2, root.Children.Count), layer);
        return layer;
    }

    /// <summary>Runs <paramref name="tick"/> every so often while the splash is on screen.</summary>
    private void Every(double ms, Action tick)
    {
        var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(ms) };
        timer.Tick += (_, _) => tick();
        Loaded += (_, _) => timer.Start();
        Unloaded += (_, _) => timer.Stop();
    }

    private static DoubleAnimation Fade(double from, double to, double ms, double delayMs = 0) =>
        new(from, to, Ms(ms)) { BeginTime = TimeSpan.FromMilliseconds(delayMs) };

    /// <summary>Draws one of the newer styles. False when <see cref="_style"/> isn't one of them.</summary>
    private bool AnimateMore(Grid root, Grid fx, Border cover, ScaleTransform scale, TextBlock name, Color accent)
    {
        var sine = new SineEase { EasingMode = EasingMode.EaseInOut };
        var stage = cover.Parent as Grid; // the 300 x 300 box the cover sits in: what's added to it lies over the cover
        switch (_style)
        {
            case "vault":
            {
                // Two steel doors cover the game; the lock wheel turns, then they slide apart.
                if (stage != null)
                {
                    var doors = new Grid { IsHitTestVisible = false, Clip = new RectangleGeometry(new Rect(0, 0, 300, 300), 22, 22) };
                    Border Door(bool left)
                    {
                        var steel = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(1, 1) };
                        steel.GradientStops.Add(new GradientStop(Color.FromRgb(0x5A, 0x61, 0x6E), 0));
                        steel.GradientStops.Add(new GradientStop(Color.FromRgb(0x2B, 0x2F, 0x38), 0.5));
                        steel.GradientStops.Add(new GradientStop(Color.FromRgb(0x46, 0x4C, 0x58), 1));
                        return new Border
                        {
                            Width = 150, HorizontalAlignment = left ? HorizontalAlignment.Left : HorizontalAlignment.Right, Background = steel,
                            BorderBrush = new SolidColorBrush(Color.FromRgb(0x14, 0x16, 0x1B)), BorderThickness = new Thickness(left ? 0 : 1.5, 0, left ? 1.5 : 0, 0),
                            RenderTransform = new TranslateTransform()
                        };
                    }
                    var leftDoor = Door(true);
                    var rightDoor = Door(false);
                    doors.Children.Add(leftDoor);
                    doors.Children.Add(rightDoor);
                    var wheel = new Grid { Width = 92, Height = 92, RenderTransformOrigin = new Point(0.5, 0.5) };
                    var wheelTurn = new RotateTransform();
                    wheel.RenderTransform = wheelTurn;
                    var lit = new SolidColorBrush(accent);
                    wheel.Children.Add(new Ellipse { Stroke = lit, StrokeThickness = 7 });
                    for (int i = 0; i < 4; i++)
                        wheel.Children.Add(new Rectangle { Width = 6, Height = 86, Fill = lit, RadiusX = 3, RadiusY = 3, RenderTransformOrigin = new Point(0.5, 0.5), RenderTransform = new RotateTransform(i * 45) });
                    wheel.Children.Add(new Ellipse { Width = 24, Height = 24, Fill = lit });
                    doors.Children.Add(wheel);
                    stage.Children.Add(doors);
                    wheelTurn.BeginAnimation(RotateTransform.AngleProperty, new DoubleAnimation(0, 270, Ms(900)) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseInOut } });
                    wheel.BeginAnimation(OpacityProperty, Fade(1, 0, 200, 900));
                    var open = new CubicEase { EasingMode = EasingMode.EaseInOut };
                    leftDoor.RenderTransform.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(0, -160, Ms(800)) { BeginTime = TimeSpan.FromMilliseconds(1000), EasingFunction = open });
                    rightDoor.RenderTransform.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(0, 160, Ms(800)) { BeginTime = TimeSpan.FromMilliseconds(1000), EasingFunction = open });
                }
                PopIn(scale, 1100, 0.94);
                return true;
            }
            case "coin":
            {
                // Arcade: "INSERT COIN" blinks over the cover, a coin drops into it, the cover jumps and player one is ready.
                var gold = Color.FromRgb(255, 205, 60);
                var edge = new SolidColorBrush(Color.FromRgb(176, 118, 14));
                var coin = new Grid { Width = 64, Height = 64, VerticalAlignment = VerticalAlignment.Top, HorizontalAlignment = HorizontalAlignment.Center, IsHitTestVisible = false, RenderTransformOrigin = new Point(0.5, 0.5) };
                coin.Children.Add(new Ellipse { Fill = new SolidColorBrush(gold), Stroke = edge, StrokeThickness = 4 });
                coin.Children.Add(new TextBlock { Text = "1", FontSize = 34, FontWeight = FontWeights.Black, Foreground = edge, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center });
                var flip = new ScaleTransform(1, 1);
                var drop = new TranslateTransform(0, -560);
                coin.RenderTransform = new TransformGroup { Children = { flip, drop } };
                (stage ?? fx).Children.Add(coin);
                flip.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(1, -1, Ms(140)) { AutoReverse = true, RepeatBehavior = RepeatBehavior.Forever });
                drop.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(-560, 118, Ms(750)) { BeginTime = TimeSpan.FromMilliseconds(500), EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseIn } });
                coin.BeginAnimation(OpacityProperty, Fade(1, 0, 120, 1250));

                var sign = new TextBlock
                {
                    Text = "INSERT COIN", FontFamily = new FontFamily("Consolas"), FontSize = 24, FontWeight = FontWeights.Bold, Foreground = new SolidColorBrush(gold),
                    HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(-200, -52, -200, 0), IsHitTestVisible = false
                };
                fx.Children.Add(sign);
                var blink = new DoubleAnimationUsingKeyFrames { RepeatBehavior = new RepeatBehavior(3), Duration = Ms(420) };
                blink.KeyFrames.Add(new DiscreteDoubleKeyFrame(1, KeyTime.FromTimeSpan(TimeSpan.Zero)));
                blink.KeyFrames.Add(new DiscreteDoubleKeyFrame(0.15, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(250))));
                blink.Completed += (_, _) => { sign.Text = "PLAYER 1  \u2022  READY!"; sign.Foreground = new SolidColorBrush(accent); sign.BeginAnimation(OpacityProperty, null); sign.Opacity = 1; };
                sign.BeginAnimation(OpacityProperty, blink);

                // The cover is dim until the coin lands, then jumps.
                cover.Opacity = 0.45;
                cover.BeginAnimation(OpacityProperty, Fade(0.45, 1, 160, 1250));
                var jump = new DoubleAnimationUsingKeyFrames { BeginTime = TimeSpan.FromMilliseconds(1250) };
                foreach (var (ms, v) in new[] { (0, 1.0), (110, 1.12), (260, 0.97), (380, 1.0) })
                    jump.KeyFrames.Add(new EasingDoubleKeyFrame(v, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(ms)), new SineEase { EasingMode = Out }));
                jump.Completed += (_, _) => Breathe(scale);
                Both(scale, jump);
                return true;
            }
            case "comet":
            {
                // A comet streaks in from the top-left and strikes where the cover is: a shockwave, sparks, and the cover lands.
                var tail = new LinearGradientBrush { StartPoint = new Point(0, 0.5), EndPoint = new Point(1, 0.5) };
                tail.GradientStops.Add(new GradientStop(Color.FromArgb(0, accent.R, accent.G, accent.B), 0));
                tail.GradientStops.Add(new GradientStop(Color.FromArgb(0xCC, accent.R, accent.G, accent.B), 0.8));
                tail.GradientStops.Add(new GradientStop(Colors.White, 1));
                // 520 wide with its head (the right-hand end) on the cover's center; turned and moved about the head.
                var comet = new Grid { Width = 520, Height = 16, Margin = new Thickness(-520, 0, 0, 0), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, IsHitTestVisible = false, RenderTransformOrigin = new Point(1, 0.5) };
                comet.Children.Add(new Rectangle { RadiusX = 8, RadiusY = 8, Fill = tail });
                comet.Children.Add(new Ellipse { Width = 28, Height = 28, Fill = Brushes.White, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, -6, -10, -6),
                    Effect = Perf.Active ? null : new DropShadowEffect { Color = accent, BlurRadius = 30, ShadowDepth = 0, Opacity = 1 } });
                var fly = new TranslateTransform(-1000, -560);
                comet.RenderTransform = new TransformGroup { Children = { new RotateTransform(29.2), fly } };
                fx.Children.Add(comet);
                var dive = new QuadraticEase { EasingMode = EasingMode.EaseIn };
                fly.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(-1000, 0, Ms(650)) { EasingFunction = dive });
                fly.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(-560, 0, Ms(650)) { EasingFunction = dive });
                comet.BeginAnimation(OpacityProperty, Fade(1, 0, 180, 640));

                var wave = new Ellipse { Width = 300, Height = 300, Stroke = new SolidColorBrush(accent), StrokeThickness = 5, Opacity = 0, IsHitTestVisible = false, RenderTransformOrigin = new Point(0.5, 0.5) };
                var waveSize = new ScaleTransform(0.3, 0.3);
                wave.RenderTransform = waveSize;
                fx.Children.Add(wave);
                Both(waveSize, new DoubleAnimation(0.3, 2.8, Ms(900)) { BeginTime = TimeSpan.FromMilliseconds(650), EasingFunction = new CubicEase { EasingMode = Out } });
                wave.BeginAnimation(OpacityProperty, Fade(0.9, 0, 900, 650));

                var sparks = new Canvas { Width = 0, Height = 0, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, IsHitTestVisible = false };
                fx.Children.Add(sparks);
                int count = Perf.Active ? 10 : 18;
                for (int i = 0; i < count; i++)
                {
                    double a = i * 2 * Math.PI / count + Random.Shared.NextDouble() * 0.3, far = 230 + Random.Shared.Next(160);
                    var spark = new Ellipse { Width = 6, Height = 6, Fill = i % 3 == 0 ? Brushes.White : new SolidColorBrush(accent), Opacity = 0 };
                    sparks.Children.Add(spark);
                    var begin = TimeSpan.FromMilliseconds(650);
                    spark.BeginAnimation(Canvas.LeftProperty, new DoubleAnimation(0, Math.Cos(a) * far, Ms(800)) { BeginTime = begin, EasingFunction = new CubicEase { EasingMode = Out } });
                    spark.BeginAnimation(Canvas.TopProperty, new DoubleAnimation(0, Math.Sin(a) * far, Ms(800)) { BeginTime = begin, EasingFunction = new CubicEase { EasingMode = Out } });
                    spark.BeginAnimation(OpacityProperty, Fade(1, 0, 800, 650));
                }
                cover.Opacity = 0;
                cover.BeginAnimation(OpacityProperty, Fade(0, 1, 120, 630));
                var land = new DoubleAnimation(0.5, 1, Ms(700)) { BeginTime = TimeSpan.FromMilliseconds(630), EasingFunction = new ElasticEase { Oscillations = 2, Springiness = 5, EasingMode = Out } };
                land.Completed += (_, _) => Breathe(scale);
                Both(scale, land);
                return true;
            }
            case "curtain":
            {
                // Theater: red curtains across the whole screen draw back to each side, and the show begins.
                var drapes = new Grid { IsHitTestVisible = false };
                drapes.ColumnDefinitions.Add(new ColumnDefinition());
                drapes.ColumnDefinitions.Add(new ColumnDefinition());
                var ease = new CubicEase { EasingMode = EasingMode.EaseInOut };
                for (int side = 0; side < 2; side++)
                {
                    // Folds: light and dark reds across the cloth, which bunch up as it's drawn aside.
                    var cloth = new LinearGradientBrush { StartPoint = new Point(0, 0.5), EndPoint = new Point(1, 0.5) };
                    for (int f = 0; f <= 12; f++)
                        cloth.GradientStops.Add(new GradientStop(f % 2 == 0 ? Color.FromRgb(0x8E, 0x10, 0x1C) : Color.FromRgb(0x4C, 0x06, 0x0E), f / 12.0));
                    var gather = new ScaleTransform(1, 1);
                    var drape = new Border { Background = cloth, RenderTransformOrigin = new Point(side == 0 ? 0 : 1, 0.5), RenderTransform = gather };
                    Grid.SetColumn(drape, side);
                    drapes.Children.Add(drape);
                    gather.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(1, 0.07, Ms(1200)) { BeginTime = TimeSpan.FromMilliseconds(400), EasingFunction = ease });
                }
                var rail = new Border { Height = 44, VerticalAlignment = VerticalAlignment.Top, Background = new SolidColorBrush(Color.FromRgb(0x3A, 0x04, 0x0A)),
                    BorderBrush = new SolidColorBrush(Color.FromRgb(0xE2, 0xB6, 0x4A)), BorderThickness = new Thickness(0, 0, 0, 3) };
                Grid.SetColumnSpan(rail, 2);
                drapes.Children.Add(rail);
                root.Children.Add(drapes);
                Panel.SetZIndex(drapes, 8);
                PopIn(scale, 900);
                return true;
            }
            case "vinyl":
            {
                // A record slides out from behind the cover like a sleeve and spins, notes drifting up from it.
                var disc = new Grid { Width = 284, Height = 284, IsHitTestVisible = false, RenderTransformOrigin = new Point(0.5, 0.5) };
                var black = new RadialGradientBrush();
                black.GradientStops.Add(new GradientStop(Color.FromRgb(0x2A, 0x2A, 0x2E), 0));
                black.GradientStops.Add(new GradientStop(Color.FromRgb(0x0C, 0x0C, 0x0E), 0.6));
                black.GradientStops.Add(new GradientStop(Color.FromRgb(0x1E, 0x1E, 0x22), 1));
                disc.Children.Add(new Ellipse { Fill = black });
                foreach (double groove in new[] { 256.0, 224, 192, 160, 128 })
                    disc.Children.Add(new Ellipse { Width = groove, Height = groove, Stroke = new SolidColorBrush(Color.FromArgb(0x26, 0xFF, 0xFF, 0xFF)), StrokeThickness = 1 });
                // A glint that shows it turning.
                disc.Children.Add(new Ellipse { Width = 240, Height = 240, Stroke = new SolidColorBrush(Color.FromArgb(0x66, 0xFF, 0xFF, 0xFF)), StrokeThickness = 3, StrokeDashArray = new DoubleCollection { 16, 236 } });
                disc.Children.Add(new Ellipse { Width = 96, Height = 96, Fill = new SolidColorBrush(accent) });
                disc.Children.Add(new Ellipse { Width = 12, Height = 12, Fill = Brushes.Black });
                var spin = new RotateTransform();
                var slide = new TranslateTransform();
                disc.RenderTransform = new TransformGroup { Children = { spin, slide } };
                fx.Children.Add(disc);
                spin.BeginAnimation(RotateTransform.AngleProperty, new DoubleAnimation(0, 360, TimeSpan.FromSeconds(1.8)) { RepeatBehavior = RepeatBehavior.Forever });
                slide.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(0, 172, Ms(800)) { BeginTime = TimeSpan.FromMilliseconds(450), EasingFunction = new BackEase { Amplitude = 0.3, EasingMode = Out } });

                var notes = new Canvas { Width = 0, Height = 0, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, IsHitTestVisible = false };
                fx.Children.Add(notes);
                int sung = 0;
                Every(520, () =>
                {
                    if (++sung < 3) return; // once the record is out
                    var note = new TextBlock { Text = sung % 2 == 0 ? "\u266A" : "\u266B", FontSize = 26 + Random.Shared.Next(12), FontWeight = FontWeights.Bold, Foreground = new SolidColorBrush(accent) };
                    notes.Children.Add(note);
                    double x = 250 + Random.Shared.Next(70);
                    Canvas.SetLeft(note, x);
                    note.BeginAnimation(Canvas.LeftProperty, new DoubleAnimation(x, x + Random.Shared.Next(-30, 60), TimeSpan.FromSeconds(2.2)));
                    note.BeginAnimation(Canvas.TopProperty, new DoubleAnimation(-40, -260, TimeSpan.FromSeconds(2.2)) { EasingFunction = new QuadraticEase { EasingMode = Out } });
                    var gone = new DoubleAnimation(1, 0, TimeSpan.FromSeconds(2.2));
                    gone.Completed += (_, _) => notes.Children.Remove(note);
                    note.BeginAnimation(OpacityProperty, gone);
                });
                PopIn(scale);
                return true;
            }
            case "disc":
            {
                // The game as a disc: its cover printed across it, a clear hub, and light that stays put while it spins.
                const double size = 320;
                cover.Opacity = 0; // the disc stands in for it
                var disc = new Grid { Width = size, Height = size, Margin = new Thickness(-(size - 300) / 2), IsHitTestVisible = false, RenderTransformOrigin = new Point(0.5, 0.5) };
                var glow = new Ellipse { Width = size + 90, Height = size + 90, Margin = new Thickness(-(size + 90 - 300) / 2), IsHitTestVisible = false, Opacity = 0,
                    Fill = new RadialGradientBrush(new GradientStopCollection { new(Color.FromArgb(0xB0, accent.R, accent.G, accent.B), 0.55), new(Color.FromArgb(0, accent.R, accent.G, accent.B), 1) }) };
                fx.Children.Add(glow);
                disc.Children.Add(new Ellipse { Fill = new LinearGradientBrush(accent, Color.FromRgb((byte)(accent.R / 4), (byte)(accent.G / 4), (byte)(accent.B / 4)), 60) });
                var print = new ImageBrush { Stretch = Stretch.UniformToFill };
                System.Windows.Data.BindingOperations.SetBinding(print, ImageBrush.ImageSourceProperty, new System.Windows.Data.Binding(nameof(Game.Cover)) { Source = _game });
                disc.Children.Add(new Ellipse { Fill = print });
                disc.Children.Add(new Ellipse { Stroke = new SolidColorBrush(Color.FromArgb(0xC0, 255, 255, 255)), StrokeThickness = 2.5 });
                disc.Children.Add(new Ellipse { Margin = new Thickness(6), Stroke = new SolidColorBrush(Color.FromArgb(0x40, 255, 255, 255)), StrokeThickness = 1.5 });
                // The hub: a clear ring, then the hole.
                disc.Children.Add(new Ellipse { Width = 104, Height = 104, Fill = new SolidColorBrush(Color.FromArgb(0xC8, 0xD8, 0xDE, 0xE8)), Stroke = new SolidColorBrush(Color.FromArgb(0x90, 0, 0, 0)), StrokeThickness = 1 });
                disc.Children.Add(new Ellipse { Width = 78, Height = 78, Stroke = new SolidColorBrush(Color.FromArgb(0x70, 0x40, 0x48, 0x58)), StrokeThickness = 2 });
                disc.Children.Add(new Ellipse { Width = 42, Height = 42, Fill = new SolidColorBrush(Color.FromRgb(0x0C, 0x0E, 0x12)), Stroke = new SolidColorBrush(Color.FromArgb(0xA0, 255, 255, 255)), StrokeThickness = 1.5 });
                var turn = new RotateTransform();
                disc.RenderTransform = turn;

                // Two bands of light across it, as on the back of a disc; they don't turn with it.
                var shine = new Ellipse { Width = size, Height = size, Margin = new Thickness(-(size - 300) / 2), IsHitTestVisible = false };
                var light = new LinearGradientBrush { StartPoint = new Point(0.1, 0), EndPoint = new Point(0.9, 1) };
                foreach (var (at, alpha, tint) in new[] { (0.0, 0, Colors.White), (0.30, 0, Colors.White), (0.40, 0x58, Color.FromRgb(0xBF, 0xE8, 0xFF)), (0.47, 0x20, Color.FromRgb(0xE6, 0xC8, 0xFF)), (0.53, 0x62, Colors.White), (0.62, 0x1C, Color.FromRgb(0xFF, 0xE3, 0xB8)), (0.72, 0, Colors.White), (1.0, 0, Colors.White) })
                    light.GradientStops.Add(new GradientStop(Color.FromArgb((byte)alpha, tint.R, tint.G, tint.B), at));
                shine.Fill = light;

                var whole = new Grid { IsHitTestVisible = false, RenderTransformOrigin = new Point(0.5, 0.5) };
                // The shadow is under it, on a shape that doesn't turn: it's drawn once, not for every frame.
                whole.Children.Add(new Ellipse { Width = size - 4, Height = size - 4, Margin = new Thickness(-(size - 304) / 2), Fill = Brushes.Black, Effect = Perf.Active ? null : new DropShadowEffect { BlurRadius = 36, ShadowDepth = 10, Opacity = 0.55 } });
                var grow = new ScaleTransform(1, 1);
                var drop = new TranslateTransform(0, -620);
                whole.RenderTransform = new TransformGroup { Children = { grow, drop } };
                whole.Children.Add(disc);
                whole.Children.Add(shine);
                fx.Children.Add(whole);

                drop.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(-620, 0, Ms(760)) { EasingFunction = new BackEase { Amplitude = 0.35, EasingMode = Out } });
                // It lands, is pressed onto the spindle, then spins up and keeps going.
                var press = new DoubleAnimationUsingKeyFrames { BeginTime = TimeSpan.FromMilliseconds(760) };
                foreach (var (ms, v) in new[] { (0, 1.0), (130, 0.94), (300, 1.02), (420, 1.0) })
                    press.KeyFrames.Add(new EasingDoubleKeyFrame(v, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(ms)), new SineEase { EasingMode = Out }));
                Both(grow, press);
                var spinUp = new DoubleAnimation(0, 720, TimeSpan.FromSeconds(1.9)) { BeginTime = TimeSpan.FromMilliseconds(1050), EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseIn } };
                // (It ends at the speed the steady turning goes on at: twice 720 degrees over 1.9 seconds.)
                spinUp.Completed += (_, _) => turn.BeginAnimation(RotateTransform.AngleProperty, new DoubleAnimation(0, 360, TimeSpan.FromSeconds(0.475)) { RepeatBehavior = RepeatBehavior.Forever });
                turn.BeginAnimation(RotateTransform.AngleProperty, spinUp);
                glow.BeginAnimation(OpacityProperty, Fade(0, 0.9, 900, 1300));
                return true;
            }
            case "radar":
            {
                // A radar scope behind the cover: rings, a turning sweep, and blips that light as it passes.
                const double size = 620, half = size / 2;
                var scope = new Grid { Width = size, Height = size, Margin = new Thickness(-(size - 300) / 2), IsHitTestVisible = false, Opacity = 0 };
                var faint = new SolidColorBrush(Color.FromArgb(0x55, accent.R, accent.G, accent.B));
                foreach (double ring in new[] { size, size * 0.8, size * 0.6 })
                    scope.Children.Add(new Ellipse { Width = ring, Height = ring, Stroke = faint, StrokeThickness = 1.5 });
                scope.Children.Add(new Rectangle { Width = size, Height = 1.5, Fill = faint });
                scope.Children.Add(new Rectangle { Width = 1.5, Height = size, Fill = faint });
                var wedge = new StreamGeometry();
                using (var g = wedge.Open())
                {
                    g.BeginFigure(new Point(half, half), true, true);
                    g.LineTo(new Point(size, half), false, false);
                    double back = -55 * Math.PI / 180;
                    g.ArcTo(new Point(half + half * Math.Cos(back), half + half * Math.Sin(back)), new Size(half, half), 0, false, SweepDirection.Counterclockwise, false, false);
                }
                wedge.Freeze();
                var beam = new LinearGradientBrush { StartPoint = new Point(1, 0.5), EndPoint = new Point(0.6, 0) };
                beam.GradientStops.Add(new GradientStop(Color.FromArgb(0x88, accent.R, accent.G, accent.B), 0));
                beam.GradientStops.Add(new GradientStop(Color.FromArgb(0x00, accent.R, accent.G, accent.B), 1));
                var sweep = new System.Windows.Shapes.Path { Data = wedge, Fill = beam, Width = size, Height = size, RenderTransformOrigin = new Point(0.5, 0.5) };
                var turn = new RotateTransform();
                sweep.RenderTransform = turn;
                scope.Children.Add(sweep);
                const double lap = 2.6;
                turn.BeginAnimation(RotateTransform.AngleProperty, new DoubleAnimation(0, 360, TimeSpan.FromSeconds(lap)) { RepeatBehavior = RepeatBehavior.Forever });
                var blips = new Canvas { Width = 0, Height = 0, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
                scope.Children.Add(blips);
                for (int i = 0; i < 6; i++)
                {
                    // Outside the cover, and lit just as the sweep reaches its bearing.
                    double bearing = Random.Shared.NextDouble() * 360, far = 215 + Random.Shared.Next(80), a = bearing * Math.PI / 180;
                    var blip = new Ellipse { Width = 10, Height = 10, Fill = Brushes.White, Opacity = 0,
                        Effect = Perf.Active ? null : new DropShadowEffect { Color = accent, BlurRadius = 12, ShadowDepth = 0, Opacity = 1 } };
                    Canvas.SetLeft(blip, Math.Cos(a) * far - 5);
                    Canvas.SetTop(blip, Math.Sin(a) * far - 5);
                    blips.Children.Add(blip);
                    var ping = new DoubleAnimationUsingKeyFrames { RepeatBehavior = RepeatBehavior.Forever, Duration = TimeSpan.FromSeconds(lap), BeginTime = TimeSpan.FromSeconds(lap * bearing / 360) };
                    ping.KeyFrames.Add(new DiscreteDoubleKeyFrame(1, KeyTime.FromTimeSpan(TimeSpan.Zero)));
                    ping.KeyFrames.Add(new LinearDoubleKeyFrame(0, KeyTime.FromTimeSpan(TimeSpan.FromSeconds(lap * 0.7))));
                    blip.BeginAnimation(OpacityProperty, ping);
                }
                fx.Children.Add(scope);
                scope.BeginAnimation(OpacityProperty, Fade(0, 1, 500));
                PopIn(scale);
                return true;
            }
            case "fireworks":
            {
                // Fireworks go off around the cover for as long as the game takes to start.
                var night = Behind(root);
                Color[] colors = { accent, Color.FromRgb(255, 209, 64), Color.FromRgb(255, 92, 147), Color.FromRgb(0, 217, 192), Color.FromRgb(170, 120, 255), Colors.White };
                void Burst()
                {
                    // Anywhere on screen but behind the cover.
                    double x, y;
                    do { x = Random.Shared.Next(-560, 560); y = Random.Shared.Next(-300, 180); } while (Math.Abs(x) < 210 && Math.Abs(y) < 210);
                    var color = new SolidColorBrush(colors[Random.Shared.Next(colors.Length)]);
                    int count = Perf.Active ? 12 : 22;
                    double reach = 70 + Random.Shared.Next(70);
                    for (int i = 0; i < count; i++)
                    {
                        double a = i * 2 * Math.PI / count, far = reach * (0.75 + Random.Shared.NextDouble() * 0.4);
                        var spark = new Ellipse { Width = 5, Height = 5, Fill = color };
                        night.Children.Add(spark);
                        var span = Ms(950);
                        spark.BeginAnimation(Canvas.LeftProperty, new DoubleAnimation(x, x + Math.Cos(a) * far, span) { EasingFunction = new CubicEase { EasingMode = Out } });
                        spark.BeginAnimation(Canvas.TopProperty, new DoubleAnimation(y, y + Math.Sin(a) * far + 34, span) { EasingFunction = new QuadraticEase { EasingMode = Out } });
                        var gone = Fade(1, 0, 550, 400);
                        gone.Completed += (_, _) => night.Children.Remove(spark);
                        spark.BeginAnimation(OpacityProperty, gone);
                    }
                }
                Loaded += (_, _) => { Burst(); Burst(); };
                Every(Perf.Active ? 800 : 480, Burst);
                var pop = new DoubleAnimation(0.6, 1, Ms(650)) { EasingFunction = new ElasticEase { Oscillations = 2, Springiness = 5, EasingMode = Out } };
                pop.Completed += (_, _) => Breathe(scale);
                Both(scale, pop);
                return true;
            }
            case "rain":
            {
                // Digital rain: columns of code fall behind the cover in the highlight color.
                var rain = Behind(root);
                rain.Opacity = 0;
                const string glyphs = "01ABCDEF<>/{}[]#$%&*+=";
                int columns = Perf.Active ? 16 : 30;
                var ink = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(0, 1) };
                ink.GradientStops.Add(new GradientStop(Color.FromArgb(0, accent.R, accent.G, accent.B), 0));
                ink.GradientStops.Add(new GradientStop(accent, 0.85));
                ink.GradientStops.Add(new GradientStop(Colors.White, 1));
                ink.Freeze();
                for (int c = 0; c < columns; c++)
                {
                    var text = string.Join("\n", Enumerable.Range(0, 14).Select(_ => glyphs[Random.Shared.Next(glyphs.Length)]));
                    var stream = new TextBlock { Text = text, FontFamily = new FontFamily("Consolas"), FontSize = 18, LineHeight = 21, LineStackingStrategy = LineStackingStrategy.BlockLineHeight, Foreground = ink, Opacity = 0.45 + Random.Shared.NextDouble() * 0.5 };
                    Canvas.SetLeft(stream, (c - columns / 2.0) * (1360.0 / columns));
                    rain.Children.Add(stream);
                    double from = -720 - Random.Shared.Next(200);
                    stream.BeginAnimation(Canvas.TopProperty, new DoubleAnimation(from, 420, TimeSpan.FromSeconds(2.2 + Random.Shared.NextDouble() * 2.2)) { RepeatBehavior = RepeatBehavior.Forever, BeginTime = TimeSpan.FromSeconds(Random.Shared.NextDouble() * 1.6) });
                    Canvas.SetTop(stream, from);
                }
                rain.BeginAnimation(OpacityProperty, Fade(0, 0.9, 500));
                PopIn(scale);
                return true;
            }
            case "blinds":
            {
                // Window blinds over the cover turn open one slat after another, top to bottom.
                if (stage != null)
                {
                    var slats = new StackPanel { IsHitTestVisible = false, Clip = new RectangleGeometry(new Rect(0, 0, 300, 300), 22, 22) };
                    for (int i = 0; i < 10; i++)
                    {
                        var shade = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(0, 1) };
                        shade.GradientStops.Add(new GradientStop(Color.FromRgb(0x4A, 0x50, 0x5C), 0));
                        shade.GradientStops.Add(new GradientStop(Color.FromRgb(0x23, 0x27, 0x2F), 1));
                        var close = new ScaleTransform(1, 1);
                        var slat = new Border { Height = 30, Background = shade, BorderBrush = new SolidColorBrush(Color.FromArgb(0x60, accent.R, accent.G, accent.B)), BorderThickness = new Thickness(0, 0, 0, 1.5),
                            RenderTransformOrigin = new Point(0.5, 0), RenderTransform = close };
                        slats.Children.Add(slat);
                        close.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(1, 0, Ms(380)) { BeginTime = TimeSpan.FromMilliseconds(300 + i * 80), EasingFunction = new CubicEase { EasingMode = EasingMode.EaseIn } });
                    }
                    stage.Children.Add(slats);
                }
                PopIn(scale, 1300, 0.96);
                return true;
            }
            case "planets":
            {
                // A little solar system: planets circle the cover on tilted orbits, passing behind it, among a few stars.
                var space = new Canvas { Width = 0, Height = 0, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, IsHitTestVisible = false, Opacity = 0 };
                fx.Children.Add(space);
                for (int i = 0; i < (Perf.Active ? 14 : 34); i++)
                {
                    var star = new Ellipse { Width = 3, Height = 3, Fill = Brushes.White, Opacity = 0.25 + Random.Shared.NextDouble() * 0.6 };
                    Canvas.SetLeft(star, Random.Shared.Next(-620, 620));
                    Canvas.SetTop(star, Random.Shared.Next(-330, 330));
                    space.Children.Add(star);
                }
                var orbits = new[]
                {
                    (Rx: 250.0, Size: 20.0, Seconds: 4.2, Color: Color.FromRgb(255, 160, 80)),
                    (Rx: 330.0, Size: 34.0, Seconds: 6.6, Color: accent),
                    (Rx: 420.0, Size: 26.0, Seconds: 9.5, Color: Color.FromRgb(120, 200, 255)),
                    (Rx: 500.0, Size: 16.0, Seconds: 13.0, Color: Color.FromRgb(210, 170, 255)),
                };
                var planets = new List<Ellipse>();
                foreach (var o in orbits)
                {
                    var path = new Ellipse { Width = o.Rx * 2, Height = o.Rx * 0.7, Stroke = new SolidColorBrush(Color.FromArgb(0x30, 0xFF, 0xFF, 0xFF)), StrokeThickness = 1 };
                    Canvas.SetLeft(path, -o.Rx);
                    Canvas.SetTop(path, -o.Rx * 0.35);
                    space.Children.Add(path);
                    var globe = new RadialGradientBrush { GradientOrigin = new Point(0.3, 0.3) };
                    globe.GradientStops.Add(new GradientStop(Colors.White, 0));
                    globe.GradientStops.Add(new GradientStop(o.Color, 0.5));
                    globe.GradientStops.Add(new GradientStop(Color.FromRgb((byte)(o.Color.R / 3), (byte)(o.Color.G / 3), (byte)(o.Color.B / 3)), 1));
                    var planet = new Ellipse { Width = o.Size, Height = o.Size, Fill = globe };
                    space.Children.Add(planet);
                    planets.Add(planet);
                }
                var started = DateTime.UtcNow;
                void Place()
                {
                    double t = (DateTime.UtcNow - started).TotalSeconds;
                    for (int i = 0; i < orbits.Length; i++)
                    {
                        var o = orbits[i];
                        double a = t / o.Seconds * 2 * Math.PI + i * 1.7;
                        Canvas.SetLeft(planets[i], Math.Cos(a) * o.Rx - o.Size / 2);
                        Canvas.SetTop(planets[i], Math.Sin(a) * o.Rx * 0.35 - o.Size / 2);
                    }
                }
                Place();
                Every(33, Place);
                space.BeginAnimation(OpacityProperty, Fade(0, 1, 700));
                PopIn(scale);
                return true;
            }
            case "countdown":
            {
                // 3, 2, 1, GO! Each number lands big where the cover will be; then the cover bursts in.
                cover.Opacity = 0;
                var digit = new TextBlock { FontWeight = FontWeights.Black, Foreground = new SolidColorBrush(accent), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
                    Margin = new Thickness(-200, -60, -200, -60), TextAlignment = TextAlignment.Center, IsHitTestVisible = false, RenderTransformOrigin = new Point(0.5, 0.5),
                    Effect = Perf.Active ? null : new DropShadowEffect { Color = accent, BlurRadius = 30, ShadowDepth = 0, Opacity = 0.7 } };
                var digitSize = new ScaleTransform(1, 1);
                digit.RenderTransform = digitSize;
                (stage ?? fx).Children.Add(digit);
                string[] steps = { "3", "2", "1", "GO!" };
                int at = 0;
                void Show()
                {
                    digit.Text = steps[at];
                    digit.FontSize = at == 3 ? 150 : 230;
                    Both(digitSize, new DoubleAnimation(1.6, 0.85, Ms(540)) { EasingFunction = new CubicEase { EasingMode = Out } });
                    var flash = new DoubleAnimationUsingKeyFrames();
                    flash.KeyFrames.Add(new LinearDoubleKeyFrame(0, KeyTime.FromTimeSpan(TimeSpan.Zero)));
                    flash.KeyFrames.Add(new LinearDoubleKeyFrame(1, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(90))));
                    flash.KeyFrames.Add(new LinearDoubleKeyFrame(1, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(380))));
                    flash.KeyFrames.Add(new LinearDoubleKeyFrame(0, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(540))));
                    digit.BeginAnimation(OpacityProperty, flash);
                }
                var count = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(560) };
                count.Tick += (_, _) =>
                {
                    at++;
                    if (at < steps.Length) { Show(); return; }
                    count.Stop();
                    digit.Visibility = Visibility.Collapsed;
                    cover.BeginAnimation(OpacityProperty, Fade(0, 1, 160));
                    var burst = new DoubleAnimation(0.5, 1, Ms(650)) { EasingFunction = new ElasticEase { Oscillations = 2, Springiness = 5, EasingMode = Out } };
                    burst.Completed += (_, _) => Breathe(scale);
                    Both(scale, burst);
                };
                Unloaded += (_, _) => count.Stop();
                Show();
                count.Start();
                return true;
            }
            case "aurora":
            {
                // Northern lights: soft bands of green, blue and violet drift and stretch across the screen behind the cover.
                var lights = new Grid { IsHitTestVisible = false, Opacity = 0 };
                root.Children.Insert(Math.Min(2, root.Children.Count), lights);
                Color[] hues = { Color.FromRgb(60, 255, 170), Color.FromRgb(70, 160, 255), Color.FromRgb(190, 90, 255), accent };
                for (int i = 0; i < hues.Length; i++)
                {
                    var glow = new RadialGradientBrush();
                    glow.GradientStops.Add(new GradientStop(Color.FromArgb(0x78, hues[i].R, hues[i].G, hues[i].B), 0));
                    glow.GradientStops.Add(new GradientStop(Color.FromArgb(0, hues[i].R, hues[i].G, hues[i].B), 1));
                    var band = new Ellipse { Width = 980, Height = 340, Fill = glow, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, RenderTransformOrigin = new Point(0.5, 0.5) };
                    var stretch = new ScaleTransform(1, 1);
                    var drift = new TranslateTransform(-380 + i * 250, -150 + i * 70);
                    band.RenderTransform = new TransformGroup { Children = { stretch, new SkewTransform(-24 + i * 14, 0), drift } };
                    lights.Children.Add(band);
                    drift.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(drift.X, drift.X + (i % 2 == 0 ? 260 : -260), TimeSpan.FromSeconds(6 + i * 1.3)) { AutoReverse = true, RepeatBehavior = RepeatBehavior.Forever, EasingFunction = sine });
                    stretch.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(0.7, 1.35, TimeSpan.FromSeconds(3.6 + i * 0.9)) { AutoReverse = true, RepeatBehavior = RepeatBehavior.Forever, EasingFunction = sine });
                }
                lights.BeginAnimation(OpacityProperty, Fade(0, 1, 1400));
                cover.Opacity = 0;
                cover.BeginAnimation(OpacityProperty, Fade(0, 1, 900, 200));
                Breathe(scale, 1, 1.02, 3);
                return true;
            }
            case "bubbles":
            {
                // Underwater: bubbles rise all around, and the cover bobs gently as if floating.
                var water = Behind(root);
                void Bubble()
                {
                    double size = 10 + Random.Shared.Next(38), x = Random.Shared.Next(-640, 640);
                    var fill = new RadialGradientBrush { GradientOrigin = new Point(0.3, 0.3) };
                    fill.GradientStops.Add(new GradientStop(Color.FromArgb(0x60, 0xFF, 0xFF, 0xFF), 0));
                    fill.GradientStops.Add(new GradientStop(Color.FromArgb(0x10, accent.R, accent.G, accent.B), 1));
                    var sway = new TranslateTransform();
                    var bubble = new Ellipse { Width = size, Height = size, Fill = fill, Stroke = new SolidColorBrush(Color.FromArgb(0x90, 0xFF, 0xFF, 0xFF)), StrokeThickness = 1.2, RenderTransform = sway };
                    Canvas.SetLeft(bubble, x);
                    water.Children.Add(bubble);
                    var rise = new DoubleAnimation(430, -470, TimeSpan.FromSeconds(3 + Random.Shared.NextDouble() * 3));
                    rise.Completed += (_, _) => water.Children.Remove(bubble);
                    bubble.BeginAnimation(Canvas.TopProperty, rise);
                    sway.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(-16, 16, TimeSpan.FromSeconds(1 + Random.Shared.NextDouble())) { AutoReverse = true, RepeatBehavior = RepeatBehavior.Forever, EasingFunction = sine });
                }
                Loaded += (_, _) => { for (int i = 0; i < 6; i++) Bubble(); };
                Every(Perf.Active ? 340 : 170, Bubble);
                var bob = new TranslateTransform();
                cover.RenderTransform = new TransformGroup { Children = { scale, bob } };
                bob.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(-9, 9, TimeSpan.FromSeconds(1.9)) { AutoReverse = true, RepeatBehavior = RepeatBehavior.Forever, EasingFunction = sine });
                PopIn(scale);
                return true;
            }
        }
        return false;
    }
}
