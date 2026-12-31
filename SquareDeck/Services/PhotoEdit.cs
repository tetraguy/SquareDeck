using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace SquareDeck.Services;

/// <summary>Everything chosen in the screenshot editor. Never changed in place, so each step can be kept and gone back to.</summary>
public sealed record PhotoLook
{
    public string Filter { get; init; } = "none";
    public int Strength { get; init; } = 100;
    // -100 to 100, 0 is untouched (Vignette and Sharpen: 0 to 100).
    public int Brightness { get; init; }
    public int Contrast { get; init; }
    public int Color { get; init; }
    public int Warmth { get; init; }
    public int Vignette { get; init; }
    public int Sharpen { get; init; }

    public int Turn { get; init; }          // 0, 90, 180, 270
    public bool Mirror { get; init; }
    public string Shape { get; init; } = "full"; // an id from PhotoEdit.Shapes
    public int Size { get; init; } = 100;   // how much of the largest frame of that shape (or the width, with "free")
    public int SizeTall { get; init; } = 100; // the height, with "free"
    public double X { get; init; } = 0.5;   // where the frame is: 0 left or top, 1 right or bottom
    public double Y { get; init; } = 0.5;

    public bool Logo { get; init; }
    public int LogoSize { get; init; } = 22; // percent of the width
    public int LogoSeen { get; init; } = 100;
    public double LogoX { get; init; } = 1;
    public double LogoY { get; init; } = 1;

    public string Border { get; init; } = "none"; // an id from PhotoEdit.Borders
    public string Words { get; init; } = "none";  // none, game, date, both
}

/// <summary>Draws a screenshot with the editor's choices: turned, cropped, colored, then the logo, the words and the border.</summary>
public static class PhotoEdit
{
    public static readonly (string Id, string Name)[] Filters =
    {
        ("none", "Original"), ("vivid", "Vivid"), ("cinema", "Cinema"), ("golden", "Golden hour"), ("ice", "Ice"), ("noir", "Noir"),
        ("silver", "Silver"), ("faded", "Faded film"), ("sepia", "Sepia"), ("neon", "Neon night"), ("dream", "Dream"), ("handheld", "Old handheld"),
    };

    /// <summary>Crop shapes: width divided by height (0: the whole picture, -1: the picture's own, -2: free).</summary>
    public static readonly (string Id, string Name, double Ratio)[] Shapes =
    {
        ("full", "Whole picture", 0), ("same", "Same shape", -1), ("free", "Free", -2), ("16:9", "16:9 screen", 16 / 9.0), ("21:9", "21:9 cinema", 21 / 9.0),
        ("4:3", "4:3 classic", 4 / 3.0), ("1:1", "1:1 square", 1), ("4:5", "4:5 portrait", 0.8), ("9:16", "9:16 story", 9 / 16.0),
    };

    public static readonly (string Id, string Name)[] Borders =
    {
        ("none", "None"), ("white", "White"), ("black", "Black"), ("instant", "Instant photo"), ("bars", "Cinema bars"), ("round", "Rounded corners"),
    };

    /// <summary>The part that's kept, in the turned picture's own pixels.</summary>
    public static Rect Frame(PhotoLook look, double width, double height)
    {
        double ratio = Shapes.FirstOrDefault(s => s.Id == look.Shape).Ratio, w = width, h = height;
        if (ratio == 0) return new Rect(0, 0, width, height);
        if (ratio == -2)
        {
            w = width * look.Size / 100.0;
            h = height * look.SizeTall / 100.0;
        }
        else
        {
            if (ratio == -1) ratio = width / height;
            w = Math.Min(width, height * ratio) * look.Size / 100.0;
            h = w / ratio;
        }
        return new Rect((width - w) * look.X, (height - h) * look.Y, w, h);
    }

    /// <summary>
    /// The finished picture. <paramref name="cropping"/>: the whole picture, with the colors but without the crop, logo,
    /// words and border, for choosing the crop on. Runs on any thread; what it returns can be used on every one.
    /// </summary>
    public static BitmapSource Render(BitmapSource source, PhotoLook look, BitmapSource? logo, string game, string date, bool cropping = false)
    {
        BitmapSource picture = source;
        if (look.Turn != 0 || look.Mirror)
        {
            var turn = new TransformGroup();
            if (look.Mirror) turn.Children.Add(new ScaleTransform(-1, 1));
            if (look.Turn != 0) turn.Children.Add(new RotateTransform(look.Turn));
            turn.Freeze();
            picture = new TransformedBitmap(picture, turn);
        }
        if (!cropping && look.Shape != "full")
        {
            var f = Frame(look, picture.PixelWidth, picture.PixelHeight);
            int x = Math.Clamp((int)Math.Round(f.X), 0, picture.PixelWidth - 1), y = Math.Clamp((int)Math.Round(f.Y), 0, picture.PixelHeight - 1);
            int fw = Math.Clamp((int)Math.Round(f.Width), 1, picture.PixelWidth - x), fh = Math.Clamp((int)Math.Round(f.Height), 1, picture.PixelHeight - y);
            picture = new CroppedBitmap(picture, new Int32Rect(x, y, fw, fh));
        }
        var plain = new FormatConvertedBitmap(picture, PixelFormats.Bgr32, null, 0);
        int w = plain.PixelWidth, h = plain.PixelHeight;
        var pixels = new byte[w * h * 4];
        plain.CopyPixels(pixels, w * 4, 0);
        Paint(pixels, w, h, look);
        if (look.Sharpen > 0) pixels = Sharpened(pixels, w, h, look.Sharpen / 100.0);
        BitmapSource done = BitmapSource.Create(w, h, 96, 96, PixelFormats.Bgr32, null, pixels, w * 4);
        done.Freeze();
        if (cropping || (!(look.Logo && logo != null) && look.Border == "none" && look.Words == "none")) return done;
        return Finish(done, look, logo, game, date);
    }

    // ---------------------------------------------------------------- colors

    private static bool Untouched(PhotoLook l) =>
        (l.Filter == "none" || l.Strength == 0) && l.Brightness == 0 && l.Contrast == 0 && l.Color == 0 && l.Warmth == 0 && l.Vignette == 0;

    private static void Paint(byte[] pixels, int w, int h, PhotoLook look)
    {
        if (Untouched(look)) return;
        float light = (float)Math.Pow(2, look.Brightness / 100.0 * 0.9), contrast = look.Contrast >= 0 ? 1 + look.Contrast / 100f * 0.8f : 1 + look.Contrast / 100f * 0.6f;
        float color = 1 + look.Color / 100f, warm = look.Warmth / 100f * 0.16f, mix = look.Strength / 100f, dark = look.Vignette / 100f * 0.85f;
        var filter = FilterFor(look.Filter);
        // The old handheld draws in blocks: every pixel of one takes the color of its middle.
        int block = look.Filter == "handheld" && mix > 0 ? Math.Max(2, w / 240) : 0;
        var before = block > 0 ? (byte[])pixels.Clone() : pixels;
        double halfW = w / 2.0, halfH = h / 2.0;
        Parallel.For(0, h, y =>
        {
            int row = y * w * 4;
            double dy = (y - halfH) / halfH;
            for (int x = 0; x < w; x++)
            {
                int at = row + x * 4, from = at;
                if (block > 0) from = Math.Min(y / block * block + block / 2, h - 1) * w * 4 + Math.Min(x / block * block + block / 2, w - 1) * 4;
                float b = before[from] / 255f, g = before[from + 1] / 255f, r = before[from + 2] / 255f;
                if (light != 1) { r *= light; g *= light; b *= light; }
                if (contrast != 1) { r = (r - 0.5f) * contrast + 0.5f; g = (g - 0.5f) * contrast + 0.5f; b = (b - 0.5f) * contrast + 0.5f; }
                r += warm; g += warm * 0.25f; b -= warm;
                if (color != 1)
                {
                    float gray = 0.2126f * r + 0.7152f * g + 0.0722f * b;
                    r = gray + (r - gray) * color; g = gray + (g - gray) * color; b = gray + (b - gray) * color;
                }
                if (filter != null && mix > 0)
                {
                    float cr = Math.Clamp(r, 0, 1), cg = Math.Clamp(g, 0, 1), cb = Math.Clamp(b, 0, 1);
                    var (fr, fg, fb) = filter(cr, cg, cb);
                    r += (fr - r) * mix; g += (fg - g) * mix; b += (fb - b) * mix;
                }
                if (dark > 0)
                {
                    double dx = (x - halfW) / halfW, far = Math.Sqrt((dx * dx + dy * dy) / 2);
                    float t = (float)Math.Clamp((far - 0.35) / 0.65, 0, 1);
                    float shade = 1 - dark * t * t * (3 - 2 * t);
                    r *= shade; g *= shade; b *= shade;
                }
                pixels[at] = (byte)(Math.Clamp(b, 0, 1) * 255 + 0.5f);
                pixels[at + 1] = (byte)(Math.Clamp(g, 0, 1) * 255 + 0.5f);
                pixels[at + 2] = (byte)(Math.Clamp(r, 0, 1) * 255 + 0.5f);
            }
        });
    }

    private static float Gray(float r, float g, float b) => 0.2126f * r + 0.7152f * g + 0.0722f * b;
    private static float Curve(float v) => v * v * (3 - 2 * v); // deeper darks, brighter lights
    private static float Mix(float a, float b, float t) => a + (b - a) * t;

    private static Func<float, float, float, (float, float, float)>? FilterFor(string id) => id switch
    {
        "vivid" => (r, g, b) =>
        {
            float l = Gray(r, g, b);
            return (Mix(r, Curve(r), 0.35f) + (r - l) * 0.4f, Mix(g, Curve(g), 0.35f) + (g - l) * 0.4f, Mix(b, Curve(b), 0.35f) + (b - l) * 0.4f);
        },
        // Blue-green darks and orange lights.
        "cinema" => (r, g, b) =>
        {
            float l = Gray(r, g, b), d = 1 - l;
            r = Mix(r, Curve(r), 0.3f); g = Mix(g, Curve(g), 0.3f); b = Mix(b, Curve(b), 0.3f);
            return (r + 0.10f * l - 0.07f * d, g + 0.03f * l + 0.02f * d, b - 0.09f * l + 0.08f * d);
        },
        "golden" => (r, g, b) => (r * 1.10f + 0.05f, g * 1.02f + 0.02f, b * 0.80f),
        "ice" => (r, g, b) => (r * 0.86f, g * 0.99f + 0.01f, b * 1.10f + 0.05f),
        "noir" => (r, g, b) => { float l = Curve(Curve(Math.Clamp(0.4f * r + 0.45f * g + 0.15f * b, 0, 1))); return (l, l, l); },
        "silver" => (r, g, b) => { float l = Gray(r, g, b); l = Mix(l, Curve(l), 0.3f); return (l * 0.98f, l, l * 1.02f + 0.01f); },
        // Darks lifted to gray, colors a little washed out.
        "faded" => (r, g, b) =>
        {
            float l = Gray(r, g, b);
            r = Mix(r, l, 0.3f); g = Mix(g, l, 0.3f); b = Mix(b, l, 0.3f);
            return (0.12f + r * 0.84f, 0.10f + g * 0.82f, 0.13f + b * 0.74f);
        },
        "sepia" => (r, g, b) => (0.393f * r + 0.769f * g + 0.189f * b, 0.349f * r + 0.686f * g + 0.168f * b, 0.272f * r + 0.534f * g + 0.131f * b),
        // Purple darks, pink and cyan lights.
        "neon" => (r, g, b) =>
        {
            float l = Gray(r, g, b), s = 1.35f;
            r = l + (r - l) * s; g = l + (g - l) * s; b = l + (b - l) * s;
            return (r * 1.08f + 0.09f * (1 - l), g * 0.86f, b * 1.12f + 0.15f * (1 - l));
        },
        "dream" => (r, g, b) => (Mix(r, 1 - (1 - r) * (1 - r), 0.55f) * 0.96f + 0.05f, Mix(g, 1 - (1 - g) * (1 - g), 0.5f) * 0.95f + 0.04f, Mix(b, 1 - (1 - b) * (1 - b), 0.55f) * 0.95f + 0.07f),
        // Four greens.
        "handheld" => (r, g, b) => (int)Math.Clamp(Gray(r, g, b) * 4, 0, 3) switch
        {
            0 => (0.07f, 0.17f, 0.12f), 1 => (0.22f, 0.40f, 0.24f), 2 => (0.53f, 0.68f, 0.31f), _ => (0.80f, 0.87f, 0.55f)
        },
        _ => null
    };

    private static byte[] Sharpened(byte[] from, int w, int h, double amount)
    {
        var to = (byte[])from.Clone();
        float k = (float)(amount * 0.9);
        Parallel.For(1, Math.Max(1, h - 1), y =>
        {
            for (int x = 1; x < w - 1; x++)
                for (int c = 0; c < 3; c++)
                {
                    int at = (y * w + x) * 4 + c;
                    float around = (from[at - 4] + from[at + 4] + from[at - w * 4] + from[at + w * 4]) / 4f;
                    to[at] = (byte)Math.Clamp(from[at] + (from[at] - around) * k * 1.6f + 0.5f, 0, 255);
                }
        });
        return to;
    }

    // ---------------------------------------------------------------- the logo, the words and the border

    private static BitmapSource Finish(BitmapSource picture, PhotoLook look, BitmapSource? logo, string game, string date)
    {
        double w = picture.PixelWidth, h = picture.PixelHeight, small = Math.Min(w, h);
        double side = look.Border switch { "white" or "black" => Math.Round(small * 0.035), "instant" => Math.Round(small * 0.05), _ => 0 };
        double foot = look.Border == "instant" ? Math.Round(small * 0.17) : side;
        int fullW = (int)(w + side * 2), fullH = (int)(h + side + foot);
        var place = new Rect(side, side, w, h);
        double bar = look.Border == "bars" ? Math.Max(0, (h - w / 2.39) / 2) : 0;

        var visual = new DrawingVisual();
        RenderOptions.SetBitmapScalingMode(visual, BitmapScalingMode.HighQuality);
        using (var dc = visual.RenderOpen())
        {
            if (side > 0) dc.DrawRectangle(look.Border == "black" ? Brushes.Black : new SolidColorBrush(Color.FromRgb(0xFA, 0xF9, 0xF6)), null, new Rect(0, 0, fullW, fullH));
            if (look.Border == "round") dc.PushClip(new RectangleGeometry(place, small * 0.045, small * 0.045));
            dc.DrawImage(picture, place);
            if (bar > 0)
            {
                dc.DrawRectangle(Brushes.Black, null, new Rect(0, 0, w, bar));
                dc.DrawRectangle(Brushes.Black, null, new Rect(0, h - bar, w, bar));
            }

            string text = look.Words switch { "game" => game, "date" => date, "both" => game + "  \u00B7  " + date, _ => "" };
            var inside = new Rect(place.X, place.Y + bar, w, h - bar * 2); // between the bars
            double margin = small * 0.035;
            if (text.Length > 0)
            {
                bool onPaper = look.Border == "instant"; // written on the photo's white foot
                double size = small * (onPaper ? 0.05 : 0.032);
                var words = new FormattedText(text, System.Globalization.CultureInfo.CurrentCulture, FlowDirection.LeftToRight,
                    new Typeface(new FontFamily(onPaper ? "Segoe Print, Segoe UI" : "Segoe UI"), FontStyles.Normal, onPaper ? FontWeights.Normal : FontWeights.SemiBold, FontStretches.Normal),
                    size, onPaper ? new SolidColorBrush(Color.FromRgb(0x2A, 0x2A, 0x30)) : Brushes.White, 1) { MaxTextWidth = Math.Max(20, w - margin * 2), MaxLineCount = 1, Trimming = TextTrimming.CharacterEllipsis };
                if (onPaper) dc.DrawText(words, new Point(place.X + (w - words.Width) / 2, place.Bottom + (foot - words.Height) / 2));
                else
                {
                    // Bottom left; with the logo there too, bottom right.
                    bool right = look.Logo && logo != null && look.LogoX < 0.5 && look.LogoY > 0.6;
                    var at = new Point(right ? inside.Right - margin - words.Width : inside.X + margin, inside.Bottom - margin - words.Height);
                    var shadow = words.BuildGeometry(new Point(at.X + size * 0.06, at.Y + size * 0.06));
                    dc.DrawGeometry(new SolidColorBrush(Color.FromArgb(0x90, 0, 0, 0)), new Pen(new SolidColorBrush(Color.FromArgb(0x50, 0, 0, 0)), size * 0.12), shadow);
                    dc.DrawText(words, at);
                }
            }
            if (look.Logo && logo != null)
            {
                double lw = w * look.LogoSize / 100.0, lh = lw * logo.PixelHeight / Math.Max(1, logo.PixelWidth);
                if (lh > inside.Height * 0.6) { lh = inside.Height * 0.6; lw = lh * logo.PixelWidth / Math.Max(1, logo.PixelHeight); }
                double roomX = Math.Max(0, inside.Width - margin * 2 - lw), roomY = Math.Max(0, inside.Height - margin * 2 - lh);
                dc.PushOpacity(look.LogoSeen / 100.0);
                dc.DrawImage(logo, new Rect(inside.X + margin + roomX * look.LogoX, inside.Y + margin + roomY * look.LogoY, lw, lh));
                dc.Pop();
            }
            if (look.Border == "round") dc.Pop();
        }
        var target = new RenderTargetBitmap(fullW, fullH, 96, 96, PixelFormats.Pbgra32);
        target.Render(visual);
        target.Freeze();
        return target;
    }

    // ---------------------------------------------------------------- files

    public static BitmapSource Open(string path)
    {
        var picture = new BitmapImage();
        picture.BeginInit();
        picture.CacheOption = BitmapCacheOption.OnLoad;
        picture.CreateOptions = BitmapCreateOptions.IgnoreColorProfile;
        picture.UriSource = new Uri(path);
        picture.EndInit();
        picture.Freeze();
        return picture;
    }

    /// <summary>
    /// Saves a finished copy next to the original as "... (edited).png", dated a moment after it so the two stay together
    /// in the lists. Where that folder can't be written to, in Videos\Captures. Returns its path.
    /// </summary>
    public static string SaveCopy(BitmapSource picture, string original, string otherFolder)
    {
        string name = Path.GetFileNameWithoutExtension(original);
        DateTime when;
        try { when = File.GetLastWriteTime(original).AddSeconds(1); } catch (Exception) { when = DateTime.Now; }
        string Write(string folder)
        {
            Directory.CreateDirectory(folder);
            string file = Path.Combine(folder, name + " (edited).png");
            for (int n = 2; File.Exists(file); n++) file = Path.Combine(folder, $"{name} (edited {n}).png");
            var encoder = new PngBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(picture));
            try { using (var output = File.Create(file)) encoder.Save(output); }
            catch (Exception) { try { File.Delete(file); } catch (Exception) { } throw; }
            try { File.SetLastWriteTime(file, when); } catch (Exception) { }
            return file;
        }
        try { return Write(Path.GetDirectoryName(original)!); }
        catch (Exception ex) when (ex is UnauthorizedAccessException or IOException) { return Write(otherFolder); }
    }
}
