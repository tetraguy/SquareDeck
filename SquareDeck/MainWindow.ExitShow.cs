using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using SquareDeck.Services;

namespace SquareDeck;

/// <summary>
/// More closing animations (the first ones are in MainWindow.More.cs). Most of them play with a picture of the screen as
/// it was when you chose Exit, and all of them end on plain black, over which SquareDeck closes.
/// </summary>
public partial class MainWindow
{
    /// <summary>What each closing animation looks like, for the lists they're chosen from.</summary>
    public static string ExitAbout(string id) => id switch
    {
        "logo" => "The logo says goodbye, then shrinks away",
        "fade" => "A short fade",
        "shrink" => "The screen pulls back and fades",
        "curtain" => "Two halves close from the top and bottom",
        "tv" => "The picture folds into a line, then a dot",
        "pack" => "The screen packs itself into the SquareDeck logo",
        "flip" => "The screen becomes a card, flips over and drops away",
        "disc" => "The screen turns into a spinning disc and slides out",
        "fall" => "The screen breaks into tiles that fall",
        "strips" => "Strips of the screen slide away, up and down",
        "vortex" => "The screen swirls into the middle",
        "pixels" => "The picture breaks up into bigger and bigger pixels",
        "squares" => "Squares in your highlight color close in",
        "warp" => "Streaks of light rush past",
        "doors" => "Two doors slide shut with a glowing seam",
        "iris" => "A circle closes in, waits a moment, then shuts",
        "sunset" => "The sun goes down and the stars come out",
        "random" => "A different one each time",
        _ => ""
    };

    private bool _exitShowing;

    /// <summary>Settings: the list, then the chosen one is shown once. True when one was chosen.</summary>
    public async Task<bool> ChooseExitAnimationAsync()
    {
        string now = Settings.ExitStyle;
        int choice = await AskAsync("Closing animation", "Plays when you choose Exit SquareDeck from the Power menu. Picking one shows it once; SquareDeck stays open.",
            ExitStyles.Select(x => (x.Id == now ? "\u2713  " : "") + x.Name + "  \u00B7  " + ExitAbout(x.Id)).ToArray());
        if (choice < 0 || choice >= ExitStyles.Length) return false;
        Settings.ExitStyle = ExitStyles[choice].Id;
        Settings.ExitAnimation = true;
        Settings.Save();
        _ = PreviewChosenExitAsync(ExitStyles[choice].Id);
        return true;
    }

    private async Task PreviewChosenExitAsync(string id)
    {
        await Task.Delay(300); // the list has closed by then, so it isn't in the picture
        await PreviewExitAsync(id);
    }

    /// <summary>Plays one of the animations in this file. False when <paramref name="id"/> isn't one of them.</summary>
    private async Task<bool> PlayExitShowAsync(string id)
    {
        if (id is not ("pack" or "flip" or "disc" or "fall" or "strips" or "vortex" or "pixels" or "squares" or "warp" or "doors" or "iris" or "sunset")) return false;
        double w = RootGrid.ActualWidth > 0 ? RootGrid.ActualWidth : 1280, h = RootGrid.ActualHeight > 0 ? RootGrid.ActualHeight : 720;
        var accent = (TryFindResource("AccentBrush") as SolidColorBrush)?.Color ?? Color.FromRgb(0x3B, 0x82, 0xF6);
        bool overScreen = id is "squares" or "doors" or "iris" or "sunset"; // these only cover the screen, no picture of it needed
        var shot = overScreen ? null : await ScreenForExitAsync(w, h);
        if (!overScreen && shot == null) return false; // no picture: the usual goodbye instead

        var cover = new Grid { ClipToBounds = true, Width = w, Height = h };
        if (!overScreen) cover.Background = Brushes.Black;
        IntroLayer.Children.Add(cover);

        var easeIn = new CubicEase { EasingMode = EasingMode.EaseIn };
        var easeOut = new CubicEase { EasingMode = EasingMode.EaseOut };
        var both = new CubicEase { EasingMode = EasingMode.EaseInOut };
        var middle = new Point(0.5, 0.5);

        Image Picture() => new() { Source = shot, Stretch = Stretch.Fill, Width = w, Height = h };

        static void Both(ScaleTransform scale, DoubleAnimation animation)
        {
            scale.BeginAnimation(ScaleTransform.ScaleXProperty, animation);
            scale.BeginAnimation(ScaleTransform.ScaleYProperty, animation);
        }

        // One piece of the picture, where it belongs on the screen.
        Rectangle Piece(double x, double y, double width, double height) => new()
        {
            Width = width, Height = height, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top,
            Margin = new Thickness(x, y, 0, 0), RenderTransformOrigin = middle,
            Fill = new ImageBrush(shot) { Viewbox = new Rect(x / w, y / h, width / w, height / h), Stretch = Stretch.Fill }
        };

        int total;
        switch (id)
        {
            case "pack":
            {
                // The middle of the screen shrinks into the small square of the logo, which then closes up.
                const double Mark = 240, Square = 46 * Mark / 120, Off = 32;
                var markSize = new ScaleTransform(1, 1);
                var mark = BuildLogoMark(Mark);
                mark.VerticalAlignment = VerticalAlignment.Center;
                mark.Opacity = 0;
                mark.RenderTransformOrigin = middle;
                mark.RenderTransform = markSize;
                var clip = new RectangleGeometry(new Rect(0, 0, w, h));
                var size = new ScaleTransform(1, 1);
                var move = new TranslateTransform();
                var picture = Picture();
                picture.Clip = clip;
                picture.RenderTransformOrigin = middle;
                picture.RenderTransform = new TransformGroup { Children = { size, move } };
                cover.Children.Add(mark);
                cover.Children.Add(picture);
                clip.BeginAnimation(RectangleGeometry.RectProperty, new RectAnimation(new Rect((w - h) / 2, 0, h, h), TimeSpan.FromMilliseconds(520)) { EasingFunction = both });
                Both(size, Anim(1, Square / h, 760, 60, both));
                move.BeginAnimation(TranslateTransform.XProperty, Anim(0, Off, 760, 60, both));
                move.BeginAnimation(TranslateTransform.YProperty, Anim(0, Off, 760, 60, both));
                mark.BeginAnimation(OpacityProperty, Anim(0, 1, 320, 480));
                picture.BeginAnimation(OpacityProperty, Anim(1, 0, 200, 840));
                Both(markSize, Anim(1, 0, 340, 1260, new BackEase { EasingMode = EasingMode.EaseIn, Amplitude = 0.5 }));
                total = 1640;
                break;
            }
            case "flip":
            {
                const double Small = 0.44;
                var wide = new ScaleTransform(1, 1);
                var turn = new RotateTransform();
                var drop = new TranslateTransform();
                var front = Picture();
                front.Clip = new RectangleGeometry(new Rect(0, 0, w, h), 40, 40);
                var back = new Border { CornerRadius = new CornerRadius(40), BorderThickness = new Thickness(14), Background = new SolidColorBrush(Color.FromRgb(0x18, 0x1A, 0x20)), BorderBrush = new SolidColorBrush(accent), Visibility = Visibility.Hidden };
                var logo = BuildLogoMark(260);
                logo.VerticalAlignment = VerticalAlignment.Center;
                back.Child = logo;
                var card = new Grid { RenderTransformOrigin = middle, RenderTransform = new TransformGroup { Children = { wide, turn, drop } } };
                card.Children.Add(front);
                card.Children.Add(back);
                cover.Children.Add(card);
                Both(wide, Anim(1, Small, 420, 0, both));
                await Task.Delay(480);
                wide.BeginAnimation(ScaleTransform.ScaleXProperty, Anim(Small, 0, 190, 0, easeIn));
                await Task.Delay(200);
                front.Visibility = Visibility.Hidden;
                back.Visibility = Visibility.Visible;
                wide.BeginAnimation(ScaleTransform.ScaleXProperty, Anim(0, Small, 220, 0, easeOut));
                turn.BeginAnimation(RotateTransform.AngleProperty, Anim(0, 14, 480, 560, easeIn));
                drop.BeginAnimation(TranslateTransform.YProperty, Anim(0, h * 0.95, 480, 560, easeIn));
                total = 1080;
                break;
            }
            case "disc":
            {
                // The picture is cut to a circle, gets a disc's hole, spins up and slides out to the right.
                double r = h * 0.36, far = Math.Sqrt(w * w + h * h) / 2 + 2;
                var clip = new EllipseGeometry(new Point(w / 2, h / 2), far, far);
                var picture = Picture();
                picture.Clip = clip;
                var spin = new RotateTransform();
                var slide = new TranslateTransform();
                var disc = new Grid { RenderTransformOrigin = middle, RenderTransform = new TransformGroup { Children = { spin, slide } } };
                disc.Children.Add(picture);
                Ellipse Ring(double radius, Brush? fill, Brush? edge, double line) => new()
                {
                    Width = radius * 2, Height = radius * 2, Fill = fill, Stroke = edge, StrokeThickness = line, Opacity = 0,
                    HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center
                };
                var light = new LinearGradientBrush(new GradientStopCollection
                {
                    new(Color.FromArgb(0x00, 255, 255, 255), 0.30), new(Color.FromArgb(0x60, 255, 255, 255), 0.48), new(Color.FromArgb(0x00, 255, 255, 255), 0.66)
                }, 35);
                foreach (var ring in new[]
                {
                    Ring(r, light, new SolidColorBrush(Color.FromArgb(0xB0, 255, 255, 255)), 3),
                    Ring(r * 0.30, new SolidColorBrush(Color.FromArgb(0x70, 255, 255, 255)), new SolidColorBrush(Color.FromArgb(0xC0, 255, 255, 255)), 2),
                    Ring(r * 0.11, Brushes.Black, null, 0)
                })
                {
                    disc.Children.Add(ring);
                    ring.BeginAnimation(OpacityProperty, Anim(0, 1, 220, 380));
                }
                cover.Children.Add(disc);
                clip.BeginAnimation(EllipseGeometry.RadiusXProperty, Anim(far, r, 480, 0, both));
                clip.BeginAnimation(EllipseGeometry.RadiusYProperty, Anim(far, r, 480, 0, both));
                spin.BeginAnimation(RotateTransform.AngleProperty, Anim(0, 900, 1250, 380, new QuadraticEase { EasingMode = EasingMode.EaseIn }));
                slide.BeginAnimation(TranslateTransform.XProperty, Anim(0, w / 2 + r + 20, 480, 1120, easeIn));
                total = 1640;
                break;
            }
            case "fall":
            {
                const int Across = 10;
                int down = (int)Math.Round(h / (w / Across));
                double tw = w / Across, th = h / down;
                for (int y = 0; y < down; y++)
                    for (int x = 0; x < Across; x++)
                    {
                        var piece = Piece(x * tw, y * th, tw, th);
                        var turn = new RotateTransform();
                        var drop = new TranslateTransform();
                        piece.RenderTransform = new TransformGroup { Children = { turn, drop } };
                        Panel.SetZIndex(piece, down - y);
                        cover.Children.Add(piece);
                        double wait = (down - 1 - y) * 75 + Random.Shared.Next(240);
                        drop.BeginAnimation(TranslateTransform.YProperty, Anim(0, h - y * th + tw, 640, wait, new QuadraticEase { EasingMode = EasingMode.EaseIn }));
                        drop.BeginAnimation(TranslateTransform.XProperty, Anim(0, Random.Shared.Next(-60, 61), 640, wait));
                        turn.BeginAnimation(RotateTransform.AngleProperty, Anim(0, Random.Shared.Next(-110, 111), 640, wait, easeIn));
                    }
                total = 640 + (down - 1) * 75 + 260;
                break;
            }
            case "strips":
            {
                const int Strips = 8;
                double sw = w / Strips;
                for (int i = 0; i < Strips; i++)
                {
                    var strip = Piece(i * sw, 0, sw, h);
                    var slide = new TranslateTransform();
                    strip.RenderTransform = slide;
                    cover.Children.Add(strip);
                    slide.BeginAnimation(TranslateTransform.YProperty, Anim(0, i % 2 == 0 ? -h - 2 : h + 2, 560, i * 55, both));
                }
                total = 560 + Strips * 55 + 20;
                break;
            }
            case "vortex":
            {
                var size = new ScaleTransform(1, 1);
                var turn = new RotateTransform();
                var picture = Picture();
                picture.Clip = new RectangleGeometry(new Rect(0, 0, w, h), 30, 30);
                picture.RenderTransformOrigin = middle;
                picture.RenderTransform = new TransformGroup { Children = { size, turn } };
                cover.Children.Add(picture);
                Both(size, Anim(1, 0, 950, 0, new QuadraticEase { EasingMode = EasingMode.EaseIn }));
                turn.BeginAnimation(RotateTransform.AngleProperty, Anim(0, 420, 950, 0, easeIn));
                total = 980;
                break;
            }
            case "pixels":
            {
                var picture = Picture();
                RenderOptions.SetBitmapScalingMode(picture, BitmapScalingMode.NearestNeighbor);
                var black = new Rectangle { Fill = Brushes.Black, Opacity = 0 };
                cover.Children.Add(picture);
                cover.Children.Add(black);
                var steps = new[] { 160, 96, 56, 32, 20, 12, 8 };
                black.BeginAnimation(OpacityProperty, Anim(0, 1, 420, (steps.Length - 3) * 110));
                BitmapSource from = shot!;
                foreach (int across in steps)
                {
                    var blocks = new TransformedBitmap(from, new ScaleTransform((double)across / from.PixelWidth, Math.Max(1, Math.Round(across * h / w)) / from.PixelHeight));
                    var kept = new CachedBitmap(blocks, BitmapCreateOptions.None, BitmapCacheOption.OnLoad);
                    kept.Freeze();
                    picture.Source = kept;
                    await Task.Delay(110);
                }
                total = 120;
                break;
            }
            case "squares":
            {
                // From the edges to the middle, in shades of the highlight color, each turning black a moment later.
                const int Across = 12;
                int down = (int)Math.Round(h / (w / Across));
                double tw = w / Across, th = h / down, last = 0;
                for (int y = 0; y < down; y++)
                    for (int x = 0; x < Across; x++)
                    {
                        int edge = Math.Min(Math.Min(x, Across - 1 - x), Math.Min(y, down - 1 - y));
                        double wait = edge * 120 + Random.Shared.Next(130), shade = 0.55 + Random.Shared.NextDouble() * 0.45;
                        var fill = new SolidColorBrush(Color.FromRgb((byte)(accent.R * shade), (byte)(accent.G * shade), (byte)(accent.B * shade)));
                        var size = new ScaleTransform(0, 0);
                        cover.Children.Add(new Rectangle
                        {
                            Width = tw + 1, Height = th + 1, Fill = fill, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top,
                            Margin = new Thickness(x * tw, y * th, 0, 0), RenderTransformOrigin = middle, RenderTransform = size
                        });
                        Both(size, Anim(0, 1, 260, wait, easeOut));
                        fill.BeginAnimation(SolidColorBrush.ColorProperty, new ColorAnimation(Colors.Black, TimeSpan.FromMilliseconds(320)) { BeginTime = TimeSpan.FromMilliseconds(wait + 300) });
                        last = Math.Max(last, wait + 620);
                    }
                total = (int)last + 30;
                break;
            }
            case "warp":
            {
                var size = new ScaleTransform(1, 1);
                var picture = Picture();
                picture.RenderTransformOrigin = middle;
                picture.RenderTransform = size;
                cover.Children.Add(picture);
                Both(size, Anim(1, 1.9, 620, 0, easeIn));
                picture.BeginAnimation(OpacityProperty, Anim(1, 0, 420, 160));
                double far = Math.Sqrt(w * w + h * h) / 2;
                for (int i = 0; i < 64; i++)
                {
                    var outward = new TranslateTransform();
                    var longer = new ScaleTransform(0.1, 1);
                    bool tinted = i % 3 == 0;
                    var streak = new Rectangle
                    {
                        Width = 220, Height = 1.5 + Random.Shared.NextDouble() * 2, RadiusX = 1.5, RadiusY = 1.5, Opacity = 0,
                        Fill = new SolidColorBrush(tinted ? accent : Color.FromRgb(0xE8, 0xF0, 0xFF)),
                        HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, RenderTransformOrigin = middle,
                        RenderTransform = new TransformGroup { Children = { longer, outward, new RotateTransform(Random.Shared.NextDouble() * 360) } }
                    };
                    cover.Children.Add(streak);
                    double wait = 120 + Random.Shared.Next(620);
                    streak.BeginAnimation(OpacityProperty, Anim(0, 0.9, 120, wait));
                    outward.BeginAnimation(TranslateTransform.XProperty, Anim(50 + Random.Shared.Next(90), far + 240, 520, wait, easeIn));
                    longer.BeginAnimation(ScaleTransform.ScaleXProperty, Anim(0.1, 1.5, 520, wait, easeIn));
                }
                total = 1290;
                break;
            }
            case "doors":
            {
                foreach (bool left in new[] { true, false })
                {
                    var slide = new TranslateTransform(left ? -w / 2 - 6 : w / 2 + 6, 0);
                    var dark = Color.FromRgb(0x17, 0x19, 0x1F);
                    var door = new Border
                    {
                        Width = w / 2 + 1, HorizontalAlignment = left ? HorizontalAlignment.Left : HorizontalAlignment.Right, RenderTransform = slide,
                        Background = new LinearGradientBrush(left ? Colors.Black : dark, left ? dark : Colors.Black, 0),
                        BorderBrush = new SolidColorBrush(accent), BorderThickness = left ? new Thickness(0, 0, 3, 0) : new Thickness(3, 0, 0, 0)
                    };
                    cover.Children.Add(door);
                    slide.BeginAnimation(TranslateTransform.XProperty, Anim(slide.X, 0, 620, 0, new BounceEase { EasingMode = EasingMode.EaseOut, Bounces = 1, Bounciness = 7 }));
                }
                var black = new Rectangle { Fill = Brushes.Black, Opacity = 0 };
                var seam = new Rectangle
                {
                    Width = 6, Height = h, Fill = new SolidColorBrush(Color.FromRgb((byte)((accent.R + 255) / 2), (byte)((accent.G + 255) / 2), (byte)((accent.B + 255) / 2))), Opacity = 0,
                    HorizontalAlignment = HorizontalAlignment.Center, RenderTransformOrigin = middle, RenderTransform = new ScaleTransform(1, 1),
                    Effect = new DropShadowEffect { Color = accent, BlurRadius = 40, ShadowDepth = 0, Opacity = 1 }
                };
                cover.Children.Add(black);
                cover.Children.Add(seam);
                seam.BeginAnimation(OpacityProperty, Anim(0, 1, 140, 560));
                black.BeginAnimation(OpacityProperty, Anim(0, 1, 340, 700));
                ((ScaleTransform)seam.RenderTransform).BeginAnimation(ScaleTransform.ScaleYProperty, Anim(1, 0, 420, 820, easeIn));
                total = 1270;
                break;
            }
            case "iris":
            {
                double far = Math.Sqrt(w * w + h * h) / 2 + 4;
                const double Pause = 96;
                var hole = new EllipseGeometry(new Point(w / 2, h / 2), far, far);
                cover.Children.Add(new Path
                {
                    Fill = Brushes.Black,
                    Data = new CombinedGeometry(GeometryCombineMode.Exclude, new RectangleGeometry(new Rect(-2, -2, w + 4, h + 4)), hole)
                });
                cover.Children.Add(new Path { Stroke = new SolidColorBrush(accent), StrokeThickness = 5, Data = hole });
                var close = new DoubleAnimationUsingKeyFrames { Duration = TimeSpan.FromMilliseconds(1180) };
                KeyTime At(double ms) => KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(ms));
                close.KeyFrames.Add(new LinearDoubleKeyFrame(far, At(0)));
                close.KeyFrames.Add(new EasingDoubleKeyFrame(Pause, At(640), easeOut));
                close.KeyFrames.Add(new LinearDoubleKeyFrame(Pause, At(880)));
                close.KeyFrames.Add(new EasingDoubleKeyFrame(0, At(1180), new BackEase { EasingMode = EasingMode.EaseIn, Amplitude = 0.6 }));
                hole.BeginAnimation(EllipseGeometry.RadiusXProperty, close);
                hole.BeginAnimation(EllipseGeometry.RadiusYProperty, close);
                total = 1190;
                break;
            }
            default: // sunset
            {
                var sky = new Rectangle
                {
                    Opacity = 0,
                    Fill = new LinearGradientBrush(new GradientStopCollection
                    {
                        new(Color.FromRgb(0x1B, 0x1B, 0x4B), 0), new(Color.FromRgb(0x7A, 0x2F, 0x7A), 0.45), new(Color.FromRgb(0xF0, 0x6A, 0x4B), 0.74), new(Color.FromRgb(0xFF, 0xC1, 0x6B), 0.84)
                    }, 90)
                };
                var fall = new TranslateTransform(0, h * 0.12);
                var sun = new Ellipse
                {
                    Width = 170, Height = 170, Opacity = 0, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, RenderTransform = fall,
                    Fill = new LinearGradientBrush(Color.FromRgb(0xFF, 0xF1, 0xB8), Color.FromRgb(0xFF, 0x8A, 0x4C), 90)
                };
                var ground = new Rectangle { Height = h * 0.16, VerticalAlignment = VerticalAlignment.Bottom, Fill = new SolidColorBrush(Color.FromRgb(0x14, 0x10, 0x26)), Opacity = 0 };
                var night = new Rectangle { Fill = Brushes.Black, Opacity = 0 };
                cover.Children.Add(sky);
                cover.Children.Add(sun);
                cover.Children.Add(ground);
                cover.Children.Add(night);
                foreach (UIElement part in new UIElement[] { sky, sun, ground }) part.BeginAnimation(OpacityProperty, Anim(0, 1, 380));
                fall.BeginAnimation(TranslateTransform.YProperty, Anim(h * 0.12, h * 0.5, 1250, 250, new SineEase { EasingMode = EasingMode.EaseInOut }));
                night.BeginAnimation(OpacityProperty, Anim(0, 1, 900, 850, new SineEase { EasingMode = EasingMode.EaseInOut }));
                for (int i = 0; i < 26; i++)
                {
                    double dot = 2 + Random.Shared.NextDouble() * 3;
                    var star = new Ellipse
                    {
                        Width = dot, Height = dot, Fill = Brushes.White, Opacity = 0, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top,
                        Margin = new Thickness(Random.Shared.NextDouble() * w, Random.Shared.NextDouble() * h * 0.6, 0, 0)
                    };
                    cover.Children.Add(star);
                    double wait = 950 + Random.Shared.Next(450);
                    var twinkle = new DoubleAnimationUsingKeyFrames { BeginTime = TimeSpan.FromMilliseconds(wait), Duration = TimeSpan.FromMilliseconds(2150 - wait) };
                    twinkle.KeyFrames.Add(new LinearDoubleKeyFrame(0, KeyTime.FromPercent(0)));
                    twinkle.KeyFrames.Add(new LinearDoubleKeyFrame(0.95, KeyTime.FromPercent(0.4)));
                    twinkle.KeyFrames.Add(new LinearDoubleKeyFrame(0, KeyTime.FromPercent(1)));
                    star.BeginAnimation(OpacityProperty, twinkle);
                }
                total = 2170;
                break;
            }
        }
        await Task.Delay(total);
        // Whatever it was, it ends as plain black.
        cover.Children.Clear();
        cover.Background = Brushes.Black;
        Background = Brushes.Black;
        return true;
    }

    /// <summary>
    /// What's on the screen now, cut to SquareDeck's own part of it: copied from the graphics card, so moving backgrounds
    /// and video are in it. When that takes too long or doesn't work, SquareDeck draws itself once more.
    /// </summary>
    private async Task<BitmapSource?> ScreenForExitAsync(double w, double h)
    {
        try
        {
            if (IsActive && WindowState == WindowState.Maximized)
            {
                Point corner = PointToScreen(new Point(0, 0)), end = PointToScreen(new Point(ActualWidth, ActualHeight));
                Point from = RootGrid.PointToScreen(new Point(0, 0)), to = RootGrid.PointToScreen(new Point(w, h));
                var taking = Task.Run(ScreenGrab.Take);
                if (await Task.WhenAny(taking, Task.Delay(450)) == taking && await taking is { } screen &&
                    Math.Abs(screen.PixelWidth - (end.X - corner.X)) <= 2 && Math.Abs(screen.PixelHeight - (end.Y - corner.Y)) <= 2)
                {
                    int x = Math.Max(0, (int)Math.Round(from.X - corner.X)), y = Math.Max(0, (int)Math.Round(from.Y - corner.Y));
                    int width = Math.Min(screen.PixelWidth - x, (int)Math.Round(to.X - from.X)), height = Math.Min(screen.PixelHeight - y, (int)Math.Round(to.Y - from.Y));
                    if (width > 10 && height > 10)
                    {
                        var cut = new CroppedBitmap(screen, new Int32Rect(x, y, width, height));
                        cut.Freeze();
                        return cut;
                    }
                }
            }
        }
        catch (Exception ex) { CrashLog.Write("Closing animation picture", ex); }
        try
        {
            var visual = new DrawingVisual();
            using (var draw = visual.RenderOpen())
            {
                var all = new Rect(0, 0, w, h);
                draw.DrawRectangle(Background, null, all);
                draw.DrawRectangle(new VisualBrush(RootGrid) { ViewboxUnits = BrushMappingMode.Absolute, Viewbox = all, Stretch = Stretch.Fill }, null, all);
            }
            var drawn = new RenderTargetBitmap((int)w, (int)h, 96, 96, PixelFormats.Pbgra32);
            drawn.Render(visual);
            drawn.Freeze();
            return drawn;
        }
        catch (Exception ex) { CrashLog.Write("Closing animation picture", ex); return null; }
    }
}
