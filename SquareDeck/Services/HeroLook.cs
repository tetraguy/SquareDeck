using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;

namespace SquareDeck.Services;

/// <summary>
/// "Customize the hero artwork" (Settings > Look and feel > Artwork): the shape, size and place of the highlighted game's
/// artwork behind Home, which edges fade out and how far, its corners, blur and strength. Off, nothing here is used and
/// each style and layout shows the artwork its own way.
/// </summary>
public static class HeroLook
{
    /// <summary>Its aspect ratio (0: the screen's own).</summary>
    public static readonly (string Id, string Name, double Ratio)[] Shapes =
    {
        ("fill", "Fill the screen", 0), ("banner", "Banner, the whole picture (3:1)", 96.0 / 31), ("21:9", "Ultrawide (21:9)", 21.0 / 9),
        ("16:9", "Widescreen (16:9)", 16.0 / 9), ("4:3", "Classic (4:3)", 4.0 / 3), ("1:1", "Square (1:1)", 1),
    };

    /// <summary>Where it sits, as parts of the free space to its left and above it.</summary>
    public static readonly (string Id, string Name, double X, double Y)[] Spots =
    {
        ("center", "Center", 0.5, 0.5), ("top", "Top", 0.5, 0), ("bottom", "Bottom", 0.5, 1), ("left", "Left", 0, 0.5), ("right", "Right", 1, 0.5),
        ("topleft", "Top left", 0, 0), ("topright", "Top right", 1, 0), ("bottomleft", "Bottom left", 0, 1), ("bottomright", "Bottom right", 1, 1),
    };

    /// <summary>Which part of the picture is kept when the shape is narrower than it.</summary>
    public static readonly (string Id, string Name)[] Parts = { ("left", "The left side"), ("middle", "The middle"), ("right", "The right side") };

    public static readonly (string Id, string Name)[] Fades =
    {
        ("none", "No fade"), ("all", "All edges"), ("bottom", "Bottom"), ("top", "Top"), ("left", "Left"), ("right", "Right"),
        ("sides", "Left and right"), ("topbottom", "Top and bottom"), ("leftbottom", "Left and bottom"), ("rightbottom", "Right and bottom"), ("round", "Round, from the middle"),
    };

    public static readonly (string Id, string Name)[] FadeSizes =
        { ("10", "Short"), ("20", "Medium"), ("30", "Long"), ("40", "Very long"), ("50", "To the middle") };

    public static readonly (string Id, string Name)[] Corners = { ("0", "Square"), ("12", "Slightly rounded"), ("24", "Rounded"), ("48", "Very rounded") };

    public static readonly (string Id, string Name)[] Blurs = { ("-1", "Same as the style"), ("0", "No blur"), ("12", "Soft"), ("28", "Medium"), ("60", "Strong") };

    public static readonly (string Id, string Name)[] Strengths =
        new[] { ("-1", "Same as the style") }.Concat(new[] { 20, 30, 40, 50, 60, 70, 80, 90, 100 }.Select(n => (n.ToString(), n + "%"))).ToArray();

    public static readonly (string Id, string Name)[] Sizes = new[] { 100, 90, 80, 70, 60, 50, 40 }.Select(n => (n.ToString(), n + "%")).ToArray();

    public static string NameOf((string Id, string Name)[] list, string id) => list.FirstOrDefault(x => x.Id == id).Name ?? list[0].Name;

    /// <summary>How blurred it is: the choice made, else the style's.</summary>
    public static double Blur(Settings s, double style) => s.HeroCustom && s.HeroSoftness >= 0 ? s.HeroSoftness : style;

    /// <summary>How strong it is (0 to 1): the choice made, else the style's.</summary>
    public static double Strength(Settings s, double style) => s.HeroCustom && s.HeroStrength >= 0 ? Math.Clamp(s.HeroStrength / 100.0, 0.05, 1) : style;

    public static HorizontalAlignment Part(Settings s) =>
        s.HeroPart switch { "left" => HorizontalAlignment.Left, "right" => HorizontalAlignment.Right, _ => HorizontalAlignment.Center };

    /// <summary>Where it goes in a space this big: as large as its shape allows at 100%, then its size and place.</summary>
    public static Rect Place(Settings s, double width, double height)
    {
        double ratio = Shapes.FirstOrDefault(x => x.Id == s.HeroShape).Ratio, size = Math.Clamp(s.HeroSize, 20, 100) / 100.0;
        double w = ratio <= 0 ? width : Math.Min(width, height * ratio), h = ratio <= 0 ? height : w / ratio;
        w = Math.Round(w * size);
        h = Math.Round(h * size);
        var spot = Spots.FirstOrDefault(x => x.Id == s.HeroSpot);
        if (spot.Id == null) spot = Spots[0];
        return new Rect(Math.Round((width - w) * spot.X), Math.Round((height - h) * spot.Y), w, h);
    }

    /// <summary>Shapes what holds the picture: size, place, corners and fades.</summary>
    public static void Shape(FrameworkElement holder, Settings s, Rect at, double scale = 1)
    {
        holder.HorizontalAlignment = HorizontalAlignment.Left;
        holder.VerticalAlignment = VerticalAlignment.Top;
        holder.Width = at.Width;
        holder.Height = at.Height;
        holder.Margin = new Thickness(at.X, at.Y, 0, 0);
        double corner = Math.Max(0, s.HeroCorners) * scale;
        var clip = new RectangleGeometry(new Rect(0, 0, at.Width, at.Height), corner, corner);
        clip.Freeze();
        holder.Clip = clip;
        holder.OpacityMask = Mask(s.HeroFade, s.HeroFadeSize);
    }

    private static (string Key, Brush Brush)? _mask;

    /// <summary>
    /// The fades as one small picture, stretched over the artwork: any mix of edges in a single step for the graphics card.
    /// It makes the artwork itself see-through, so your wallpaper shows behind the faded parts.
    /// </summary>
    private static Brush? Mask(string fade, int size)
    {
        if (fade is "none" or "" || Fades.All(f => f.Id != fade)) return null;
        size = Math.Clamp(size, 5, 50);
        string key = fade + size;
        if (_mask is { } made && made.Key == key) return made.Brush;

        bool all = fade == "all";
        bool top = all || fade is "top" or "topbottom", bottom = all || fade is "bottom" or "topbottom" or "leftbottom" or "rightbottom";
        bool left = all || fade is "left" or "sides" or "leftbottom", right = all || fade is "right" or "sides" or "rightbottom";
        double f = size / 100.0;
        static double Ease(double t) { t = Math.Clamp(t, 0, 1); return t * t * (3 - 2 * t); }

        const int W = 160, H = 90;
        var pixels = new byte[W * H * 4];
        for (int y = 0; y < H; y++)
            for (int x = 0; x < W; x++)
            {
                double u = x / (double)(W - 1), v = y / (double)(H - 1), a = 1;
                if (fade == "round") a = Ease((1 - Math.Sqrt((2 * u - 1) * (2 * u - 1) + (2 * v - 1) * (2 * v - 1))) / (2 * f));
                if (left) a *= Ease(u / f);
                if (right) a *= Ease((1 - u) / f);
                if (top) a *= Ease(v / f);
                if (bottom) a *= Ease((1 - v) / f);
                byte b = (byte)Math.Round(a * 255);
                int i = (y * W + x) * 4;
                pixels[i] = pixels[i + 1] = pixels[i + 2] = pixels[i + 3] = b;
            }
        var picture = BitmapSource.Create(W, H, 96, 96, PixelFormats.Pbgra32, null, pixels, W * 4);
        picture.Freeze();
        var brush = new ImageBrush(picture) { Stretch = Stretch.Fill };
        brush.Freeze();
        _mask = (key, brush);
        return brush;
    }

    /// <summary>A small Home screen with the artwork as it's set now, for Settings.</summary>
    public static FrameworkElement Preview(Settings s, double screenHeight, double styleBlur, double styleStrength)
    {
        const double W = 480;
        double k = W / 1280, h = Math.Round(Math.Clamp(screenHeight, 720, 900) * k);
        var screen = new Grid { Width = W, Height = h, Clip = new RectangleGeometry(new Rect(0, 0, W, h), 14, 14) };
        var back = new Border();
        back.SetResourceReference(Border.BackgroundProperty, "BgBrush");
        screen.Children.Add(back);

        var holder = new Grid { Opacity = Strength(s, styleStrength) };
        var at = Place(s, W, h);
        Shape(holder, s, at, k);
        double blur = Blur(s, styleBlur) * k;
        if (Theme.CurrentHero is { } hero)
            holder.Children.Add(new Image
            {
                Source = hero, Stretch = Stretch.UniformToFill, HorizontalAlignment = Part(s), VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(blur > 0 ? -40 * k : 0), Effect = blur > 0 ? new BlurEffect { Radius = blur } : null,
            });
        else
            holder.Children.Add(new Rectangle { Fill = new LinearGradientBrush(Color.FromRgb(0x3B, 0x82, 0xC4), Color.FromRgb(0xC4, 0x5A, 0x7E), 20) });
        screen.Children.Add(holder);

        var row = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(34, 0, 0, 0) };
        for (int i = 0; i < 5; i++)
        {
            var tile = new Border { Width = 84, Height = 84, CornerRadius = new CornerRadius(6), Margin = new Thickness(0, 0, 8, 0), BorderThickness = new Thickness(i == 0 ? 2 : 0) };
            tile.SetResourceReference(Border.BackgroundProperty, "TileBrush");
            tile.SetResourceReference(Border.BorderBrushProperty, "AccentBrush");
            row.Children.Add(tile);
        }
        screen.Children.Add(row);
        var edge = new Border { BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(14) };
        edge.SetResourceReference(Border.BorderBrushProperty, "PanelStroke");
        screen.Children.Add(edge);
        screen.HorizontalAlignment = HorizontalAlignment.Left;
        screen.Margin = new Thickness(12, 8, 0, 14);
        screen.IsHitTestVisible = false;
        return screen;
    }
}
