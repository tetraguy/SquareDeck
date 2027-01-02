using System.IO;
using System.Net.Http;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace SquareDeck.Services;

/// <summary>Decodes images into frozen bitmaps that can be handed to the UI from any thread.</summary>
public static class ImageLoader
{
    private static readonly HttpClient Http = CreateClient();

    private static HttpClient CreateClient()
    {
        var c = Net.Client(TimeSpan.FromSeconds(30));
        c.DefaultRequestHeaders.UserAgent.ParseAdd("SquareDeck/1.1");
        return c;
    }

    /// <summary>The widest any picture is decoded (a 4K screenshot is shown at 2560 pixels; nobody can tell on a TV).</summary>
    public const int MaxDecodeWidth = 2560;

    /// <summary>Where each picture decoded from a file came from, so it can be let go and decoded again later.</summary>
    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<ImageSource, Tuple<string, int>> Origins = new();

    /// <summary>The file (and decode width) a picture was read from, if it came from one.</summary>
    public static (string Path, int Width)? OriginOf(ImageSource? image) =>
        image != null && Origins.TryGetValue(image, out var o) ? (o.Item1, o.Item2) : null;

    // Pictures already decoded and still in use somewhere (9.0.1): a cover on Home and the same cover in the library, a
    // style's wallpaper in its preview and on its card, are decoded once and shared (they're frozen, so that's safe).
    // Only weak references are kept, so this never holds a picture in memory by itself; a file that has changed since
    // (its time or size) is decoded again.
    private static readonly object RecentGate = new();
    private static readonly Dictionary<string, (DateTime Stamp, long Size, WeakReference<ImageSource> Image)> Recent = new(StringComparer.OrdinalIgnoreCase);
    private static int _recentAdds;

    public static ImageSource? FromFile(string path, int decodeWidth)
    {
        try
        {
            var info = new FileInfo(path);
            if (!info.Exists) return null;
            DateTime stamp = info.LastWriteTimeUtc;
            long size = info.Length;
            string key = decodeWidth + "|" + path;
            lock (RecentGate)
            {
                if (Recent.TryGetValue(key, out var known) && known.Stamp == stamp && known.Size == size && known.Image.TryGetTarget(out var alive))
                    return alive;
            }
            var image = FromBytes(File.ReadAllBytes(path), decodeWidth);
            if (image != null)
            {
                Origins.AddOrUpdate(image, Tuple.Create(path, decodeWidth));
                lock (RecentGate)
                {
                    Recent[key] = (stamp, size, new WeakReference<ImageSource>(image));
                    // Now and then, forget the entries whose pictures are gone.
                    if (++_recentAdds % 256 == 0)
                        foreach (var gone in Recent.Where(r => !r.Value.Image.TryGetTarget(out _)).Select(r => r.Key).ToList()) Recent.Remove(gone);
                }
            }
            return image;
        }
        catch (Exception)
        {
            return null;
        }
    }

    public static ImageSource? FromBytes(byte[] data, int decodeWidth)
    {
        try
        {
            // Windows icon files hold several sizes; use the largest instead of whichever comes first.
            if (data.Length > 6 && data[0] == 0 && data[1] == 0 && data[2] == 1 && data[3] == 0)
            {
                using var icoStream = new MemoryStream(data);
                var decoder = new IconBitmapDecoder(icoStream, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad);
                var best = decoder.Frames.OrderByDescending(f => f.PixelWidth).FirstOrDefault();
                if (best != null)
                {
                    best.Freeze();
                    return best;
                }
            }

            using var ms = new MemoryStream(data);
            // Every decoded picture sits in memory (and in video memory once drawn), so decode no larger than
            // asked for, never larger than the picture itself, and never more than MaxDecodeWidth across.
            int width = decodeWidth > 0 ? Math.Min(decodeWidth, MaxDecodeWidth) : MaxDecodeWidth;
            try
            {
                var probe = BitmapFrame.Create(ms, BitmapCreateOptions.DelayCreation | BitmapCreateOptions.IgnoreColorProfile, BitmapCacheOption.None);
                if (probe.PixelWidth > 0) width = Math.Min(width, probe.PixelWidth);
            }
            catch (Exception) { }
            ms.Position = 0;
            var bmp = new BitmapImage();
            bmp.BeginInit();
            bmp.CacheOption = BitmapCacheOption.OnLoad;
            bmp.CreateOptions = BitmapCreateOptions.IgnoreColorProfile;
            bmp.DecodePixelWidth = width;
            bmp.StreamSource = ms;
            bmp.EndInit();
            bmp.Freeze();
            return bmp;
        }
        catch (Exception)
        {
            return null;
        }
    }

    /// <summary>
    /// A blurred copy of a picture, made once, for showing stretched behind the interface. A live blur over the whole
    /// screen is redone by the graphics card whenever anything in front of it moves; this costs nothing after it's
    /// made. The picture is shrunk (it's blurry anyway, so the detail isn't missed) and softened with three box blurs,
    /// which together look like the smooth blur Windows draws. <paramref name="radius"/> is in screen pixels at
    /// <paramref name="shownWidth"/> wide.
    /// </summary>
    public static BitmapSource? Blurred(ImageSource? image, double radius, double shownWidth = 1400)
    {
        if (image is not BitmapSource source || radius <= 0 || source.PixelWidth < 2 || source.PixelHeight < 2) return null;
        try
        {
            const int Box = 2; // three passes of a 5-pixel box: about a 2.45-pixel Gaussian in the small copy
            double scale = Math.Max(1, radius / 3.0 / 2.45);
            int width = Math.Clamp((int)Math.Round(shownWidth / scale), 16, source.PixelWidth);
            double f = (double)width / source.PixelWidth;
            BitmapSource small = Math.Abs(f - 1) < 0.001 ? source : new TransformedBitmap(source, new ScaleTransform(f, f));
            var pbgra = new FormatConvertedBitmap(small, PixelFormats.Pbgra32, null, 0);
            int w = pbgra.PixelWidth, h = pbgra.PixelHeight;
            if (w < 2 || h < 2) return null;
            var a = new byte[w * h * 4];
            pbgra.CopyPixels(a, w * 4, 0);
            var b = new byte[a.Length];
            for (int pass = 0; pass < 3; pass++)
            {
                BoxBlur(a, b, w, h, Box, horizontal: true);
                BoxBlur(b, a, w, h, Box, horizontal: false);
            }
            var result = BitmapSource.Create(w, h, 96, 96, PixelFormats.Pbgra32, null, a, w * 4);
            result.Freeze();
            return result;
        }
        catch (Exception)
        {
            return null;
        }
    }

    /// <summary>One pass of a box blur along rows or columns, with the edge pixels repeated past the edge.</summary>
    private static void BoxBlur(byte[] from, byte[] to, int w, int h, int r, bool horizontal)
    {
        int lines = horizontal ? h : w, length = horizontal ? w : h;
        int span = r * 2 + 1;
        for (int line = 0; line < lines; line++)
        {
            int Index(int i) => horizontal ? (line * w + Math.Clamp(i, 0, length - 1)) * 4 : (Math.Clamp(i, 0, length - 1) * w + line) * 4;
            int s0 = 0, s1 = 0, s2 = 0, s3 = 0;
            for (int i = -r; i <= r; i++)
            {
                int k = Index(i);
                s0 += from[k]; s1 += from[k + 1]; s2 += from[k + 2]; s3 += from[k + 3];
            }
            for (int i = 0; i < length; i++)
            {
                int o = Index(i);
                to[o] = (byte)(s0 / span); to[o + 1] = (byte)(s1 / span); to[o + 2] = (byte)(s2 / span); to[o + 3] = (byte)(s3 / span);
                int add = Index(i + r + 1), drop = Index(i - r);
                s0 += from[add] - from[drop]; s1 += from[add + 1] - from[drop + 1];
                s2 += from[add + 2] - from[drop + 2]; s3 += from[add + 3] - from[drop + 3];
            }
        }
    }

    /// <summary>
    /// The most characteristic color of an image: an average that lets colorful pixels count for more
    /// than grays. Null when the image has no real color. Safe on a background thread.
    /// </summary>
    public static Color? DominantColor(BitmapSource image)
    {
        try
        {
            var bgra = new FormatConvertedBitmap(image, PixelFormats.Bgra32, null, 0);
            int w = bgra.PixelWidth, h = bgra.PixelHeight, stride = w * 4;
            var px = new byte[stride * h];
            bgra.CopyPixels(px, stride, 0);

            double r = 0, g = 0, b = 0, weight = 0;
            int step = Math.Max(1, Math.Max(w, h) / 64);
            for (int y = 0; y < h; y += step)
            {
                for (int x = 0; x < w; x += step)
                {
                    int i = y * stride + x * 4;
                    if (px[i + 3] < 128) continue;
                    int max = Math.Max(px[i], Math.Max(px[i + 1], px[i + 2]));
                    int min = Math.Min(px[i], Math.Min(px[i + 1], px[i + 2]));
                    double saturation = max == 0 ? 0 : (max - min) / (double)max;
                    double wgt = saturation * saturation;
                    if (wgt < 0.02) continue;
                    b += px[i] * wgt; g += px[i + 1] * wgt; r += px[i + 2] * wgt;
                    weight += wgt;
                }
            }
            return weight > 1 ? Color.FromRgb((byte)(r / weight), (byte)(g / weight), (byte)(b / weight)) : null;
        }
        catch (Exception)
        {
            return null; // unreadable pixel format
        }
    }

    /// <summary>
    /// A diagonal gradient in the icon's own dominant color, for the tile behind an app icon.
    /// Safe to call from a background thread (the brush is frozen).
    /// </summary>
    public static Brush GradientFrom(BitmapSource icon)
    {
        // Neutral blue-gray for colorless (black / white / gray) icons.
        Color main = DominantColor(icon) ?? Color.FromRgb(0x4A, 0x55, 0x68);

        static Color Mix(Color c, Color with, double amount) => Color.FromRgb(
            (byte)(c.R + (with.R - c.R) * amount),
            (byte)(c.G + (with.G - c.G) * amount),
            (byte)(c.B + (with.B - c.B) * amount));

        // Lighter top-left to darker bottom-right; kept dark enough that any icon stands out on it.
        var brush = new LinearGradientBrush(
            Mix(Mix(main, Colors.Black, 0.25), Colors.White, 0.12),
            Mix(main, Colors.Black, 0.68),
            new System.Windows.Point(0, 0), new System.Windows.Point(1, 1));
        brush.Freeze();
        return brush;
    }

    /// <summary>
    /// A wide, soft gradient in an icon's own colors, for behind the page while an app is highlighted: its main color and
    /// the next one that stands apart from it. Safe on a background thread (the picture is frozen).
    /// </summary>
    public static BitmapSource WashFrom(BitmapSource icon)
    {
        var (first, second) = TwoColors(icon);
        const int w = 480, h = 270;
        var px = new byte[w * h * 4];
        var noise = new Random(7);
        static double Ease(double t) { t = Math.Clamp(t, 0, 1); return t * t * (3 - 2 * t); }
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                double u = x / (double)w, v = y / (double)h;
                double side = Ease(u * 0.75 + v * 0.45 - 0.08);                                      // the first color top left, the second bottom right
                double glow = Ease(1 - Math.Sqrt(Math.Pow((u - 0.72) * 1.25, 2) + Math.Pow(v - 0.28, 2)) / 0.75); // a soft light, upper right
                double dark = 0.34 + 0.34 * glow - 0.16 * Ease(v);
                double grain = noise.NextDouble() * 1.6 - 0.8;                                       // so the shades don't show as bands
                int i = (y * w + x) * 4;
                byte Mix(byte a, byte b) => (byte)Math.Clamp((a + (b - a) * side) * dark + 255 * 0.05 * glow + grain, 0, 255);
                px[i] = Mix(first.B, second.B);
                px[i + 1] = Mix(first.G, second.G);
                px[i + 2] = Mix(first.R, second.R);
                px[i + 3] = 255;
            }
        var picture = BitmapSource.Create(w, h, 96, 96, PixelFormats.Bgra32, null, px, w * 4);
        picture.Freeze();
        return picture;
    }

    /// <summary>The two strongest colors of an icon, by hue (shades of the one when it only has one; blue-gray when it has none).</summary>
    private static (Color First, Color Second) TwoColors(BitmapSource image)
    {
        var plain = Color.FromRgb(0x5B, 0x6B, 0x86);
        try
        {
            var bgra = new FormatConvertedBitmap(image, PixelFormats.Bgra32, null, 0);
            int w = bgra.PixelWidth, h = bgra.PixelHeight, stride = w * 4, step = Math.Max(1, Math.Max(w, h) / 64);
            var px = new byte[stride * h];
            bgra.CopyPixels(px, stride, 0);
            var sums = new double[12, 4]; // red, green, blue and weight, for each twelfth of the color wheel
            for (int y = 0; y < h; y += step)
                for (int x = 0; x < w; x += step)
                {
                    int i = y * stride + x * 4;
                    if (px[i + 3] < 128) continue;
                    double b = px[i], g = px[i + 1], r = px[i + 2], max = Math.Max(r, Math.Max(g, b)), min = Math.Min(r, Math.Min(g, b)), range = max - min;
                    if (max < 30 || range / Math.Max(1, max) < 0.18) continue;
                    double hue = max == r ? (g - b) / range : max == g ? 2 + (b - r) / range : 4 + (r - g) / range;
                    int slot = (int)Math.Floor(((hue + 6) % 6) * 2) % 12;
                    double weight = range / max * (max / 255);
                    sums[slot, 0] += r * weight; sums[slot, 1] += g * weight; sums[slot, 2] += b * weight; sums[slot, 3] += weight;
                }
            Color At(int s) => Color.FromRgb((byte)(sums[s, 0] / sums[s, 3]), (byte)(sums[s, 1] / sums[s, 3]), (byte)(sums[s, 2] / sums[s, 3]));
            var order = Enumerable.Range(0, 12).Where(s => sums[s, 3] > 1).OrderByDescending(s => sums[s, 3]).ToList();
            if (order.Count == 0) return (plain, Color.FromRgb(0x2E, 0x36, 0x48));
            int top = order[0];
            int other = order.Skip(1).FirstOrDefault(s => Math.Min(Math.Abs(s - top), 12 - Math.Abs(s - top)) >= 2 && sums[s, 3] > sums[top, 3] * 0.12, -1);
            var main = At(top);
            return (main, other >= 0 ? At(other) : Color.FromRgb((byte)(main.R * 0.45), (byte)(main.G * 0.45), (byte)(main.B * 0.55)));
        }
        catch (Exception) { return (plain, Color.FromRgb(0x2E, 0x36, 0x48)); }
    }

    public static async Task<ImageSource?> FromUrlAsync(string url, int decodeWidth, CancellationToken ct = default)
    {
        try
        {
            var data = await BytesAsync(url).WaitAsync(ct).ConfigureAwait(false);
            return data == null ? null : FromBytes(data, decodeWidth);
        }
        catch (Exception)
        {
            return null;
        }
    }

    // ---- 9.2.7: pictures from the web are kept on disk for a week, so pages (a game's screenshots, achievement icons,
    // news pictures) show them straight away the next time. Trimmed with the rest of the downloaded art.

    public static string WebDir => Path.Combine(Settings.DataDir, "webimg");
    private static readonly TimeSpan WebKeep = TimeSpan.FromDays(7);
    private static readonly System.Collections.Concurrent.ConcurrentDictionary<string, Lazy<Task<byte[]?>>> Downloads = new();

    private static string? WebFile(string url)
    {
        if (!url.StartsWith("http", StringComparison.OrdinalIgnoreCase)) return null;
        var hash = Convert.ToHexString(System.Security.Cryptography.SHA1.HashData(System.Text.Encoding.UTF8.GetBytes(url)));
        return Path.Combine(WebDir, hash + ".img");
    }

    /// <summary>Downloads a picture into the kept pictures (if it isn't there already), for a page about to open.</summary>
    public static async Task WarmAsync(string url)
    {
        try
        {
            var file = WebFile(url);
            if (file != null && File.Exists(file) && DateTime.UtcNow - File.GetLastWriteTimeUtc(file) < WebKeep) return;
            await BytesAsync(url).ConfigureAwait(false);
        }
        catch (Exception) { }
    }

    /// <summary>A picture's bytes: the kept copy when it's recent, otherwise downloaded (once, however many ask) and kept.</summary>
    private static Task<byte[]?> BytesAsync(string url)
    {
        var file = WebFile(url);
        if (file != null)
        {
            try
            {
                if (File.Exists(file) && DateTime.UtcNow - File.GetLastWriteTimeUtc(file) < WebKeep)
                    return Task.FromResult<byte[]?>(File.ReadAllBytes(file));
            }
            catch (Exception) { }
        }
        return Downloads.GetOrAdd(url, k => new Lazy<Task<byte[]?>>(() => Task.Run(async () =>
        {
            try
            {
                var data = await Http.GetByteArrayAsync(url).ConfigureAwait(false);
                if (file != null && data.Length > 0)
                {
                    try
                    {
                        Directory.CreateDirectory(WebDir);
                        var temp = file + ".tmp";
                        await File.WriteAllBytesAsync(temp, data).ConfigureAwait(false);
                        File.Move(temp, file, overwrite: true);
                    }
                    catch (Exception) { }
                }
                return data;
            }
            catch (Exception)
            {
                // Offline: an older copy is better than nothing.
                try { return file != null && File.Exists(file) ? File.ReadAllBytes(file) : null; }
                catch (Exception) { return null; }
            }
            finally { Downloads.TryRemove(url, out _); }
        }))).Value;
    }
}
