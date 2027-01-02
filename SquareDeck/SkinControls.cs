using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace SquareDeck;

/// <summary>
/// Draws a picture as a nine-slice frame (Advanced styles): the four corners stay their own size, the edges stretch
/// along their length and the middle fills the rest, so a small button or panel picture fits any size without its
/// border or corners stretching. <see cref="Slice"/> is in the picture's own pixels; <see cref="Scale"/> sets how big
/// those pixels are drawn. Pixel art is drawn with hard edges.
/// </summary>
public sealed class NineSlice : FrameworkElement
{
    public static readonly DependencyProperty SourceProperty = DependencyProperty.Register(nameof(Source), typeof(ImageSource), typeof(NineSlice),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender, (d, _) => { ((NineSlice)d).UpdateVisibility(); ((NineSlice)d).UpdateCorner(); }));
    public static readonly DependencyProperty SliceProperty = DependencyProperty.Register(nameof(Slice), typeof(Thickness), typeof(NineSlice),
        new FrameworkPropertyMetadata(new Thickness(0), FrameworkPropertyMetadataOptions.AffectsRender, (d, _) => ((NineSlice)d).UpdateCorner()));
    public static readonly DependencyProperty ScaleProperty = DependencyProperty.Register(nameof(Scale), typeof(double), typeof(NineSlice),
        new FrameworkPropertyMetadata(1.0, FrameworkPropertyMetadataOptions.AffectsRender, (d, _) => ((NineSlice)d).UpdateCorner()));
    public static readonly DependencyProperty PixelProperty = DependencyProperty.Register(nameof(Pixel), typeof(bool), typeof(NineSlice),
        new FrameworkPropertyMetadata(false, FrameworkPropertyMetadataOptions.AffectsRender,
            (d, e) => RenderOptions.SetBitmapScalingMode(d, (bool)e.NewValue ? BitmapScalingMode.NearestNeighbor : BitmapScalingMode.HighQuality)));

    public ImageSource? Source { get => (ImageSource?)GetValue(SourceProperty); set => SetValue(SourceProperty, value); }
    public Thickness Slice { get => (Thickness)GetValue(SliceProperty); set => SetValue(SliceProperty, value); }
    public double Scale { get => (double)GetValue(ScaleProperty); set => SetValue(ScaleProperty, value); }
    public bool Pixel { get => (bool)GetValue(PixelProperty); set => SetValue(PixelProperty, value); }

    /// <summary>The corners a button has in styles without a picture for it.</summary>
    public static readonly DependencyProperty PlainProperty = DependencyProperty.Register(nameof(Plain), typeof(CornerRadius), typeof(NineSlice),
        new FrameworkPropertyMetadata(new CornerRadius(0), (d, _) => ((NineSlice)d).UpdateCorner()));
    private static readonly DependencyPropertyKey CornerKey = DependencyProperty.RegisterReadOnly(nameof(Corner), typeof(CornerRadius), typeof(NineSlice),
        new FrameworkPropertyMetadata(new CornerRadius(0)));
    private static readonly DependencyPropertyKey OuterKey = DependencyProperty.RegisterReadOnly(nameof(Outer), typeof(CornerRadius), typeof(NineSlice),
        new FrameworkPropertyMetadata(new CornerRadius(3)));
    public static readonly DependencyProperty CornerProperty = CornerKey.DependencyProperty;
    public static readonly DependencyProperty OuterProperty = OuterKey.DependencyProperty;

    public CornerRadius Plain { get => (CornerRadius)GetValue(PlainProperty); set => SetValue(PlainProperty, value); }
    /// <summary>The corners for a highlight drawn along the button's edge: as rounded as its picture, or Plain without one.</summary>
    public CornerRadius Corner => (CornerRadius)GetValue(CornerProperty);
    /// <summary>The same for a highlight that runs 3 outside the button.</summary>
    public CornerRadius Outer => (CornerRadius)GetValue(OuterProperty);

    protected override void OnRenderSizeChanged(SizeChangedInfo sizeInfo)
    {
        base.OnRenderSizeChanged(sizeInfo);
        UpdateCorner();
    }

    private void UpdateCorner()
    {
        CornerRadius corner = Plain, outer = new(corner.TopLeft + 3, corner.TopRight + 3, corner.BottomRight + 3, corner.BottomLeft + 3);
        if (Source is BitmapSource picture && ActualWidth > 0 && ActualHeight > 0)
        {
            // As Draw sizes them: the picture's corners at its scale, smaller when the button is too small for its border.
            var s = Slice;
            double k = Math.Max(0.01, Scale);
            double fit = Math.Min(1, Math.Min(ActualWidth / Math.Max(1, (s.Left + s.Right) * k), ActualHeight / Math.Max(1, (s.Top + s.Bottom) * k)));
            double r = Math.Min(RoundnessOf(picture) * k * fit, Math.Min(ActualWidth, ActualHeight) / 2);
            // A border's corner is measured along the middle of its line.
            corner = new CornerRadius(r < 1 ? 0 : Math.Max(0, r - 1.5));
            outer = new CornerRadius(r < 1 ? 0 : r + 2);
        }
        if (Corner != corner) SetValue(CornerKey, corner);
        if (Outer != outer) SetValue(OuterKey, outer);
    }

    private static readonly ConditionalWeakTable<BitmapSource, object> Roundness = new();

    /// <summary>
    /// How rounded a picture's corners are, in its own pixels: measured from what's missing of its top left corner (a
    /// rounded corner leaves out a little over a fifth of the square it sits in).
    /// </summary>
    private static double RoundnessOf(BitmapSource picture) => (double)Roundness.GetValue(picture, p => Measure(p));

    private static object Measure(BitmapSource picture)
    {
        try
        {
            var bmp = picture.Format == PixelFormats.Bgra32 ? picture : new FormatConvertedBitmap(picture, PixelFormats.Bgra32, null, 0);
            int w = bmp.PixelWidth, h = bmp.PixelHeight, mx = w / 2, my = h / 2;
            if (mx < 1 || my < 1) return 0.0;
            var px = new byte[w * h * 4];
            bmp.CopyPixels(px, w * 4, 0);
            double A(int x, int y) => px[(y * w + x) * 4 + 3];
            // What counts as solid here: the strongest part of the middle line's left half (a button can be see-through).
            double solid = 0;
            for (int x = 0; x < mx; x++) solid = Math.Max(solid, A(x, my));
            if (solid < 8) return 0.0;
            // How much is empty before the button starts, along a line; the edge's own pixel counts for the part it lacks.
            double Lead(Func<int, double> at, int length)
            {
                double before = 0;
                for (int i = 0; i < length; i++)
                {
                    double a = Math.Min(1, at(i) / solid);
                    before += 1 - a;
                    if (a >= 0.5) break;
                }
                return before;
            }
            double left = Lead(x => A(x, my), mx), top = Lead(y => A(mx, y), my), missing = 0;
            for (int y = (int)Math.Round(top); y < my; y++) missing += Math.Max(0, Lead(x => A(x, y), mx) - left);
            double r = Math.Min(Math.Sqrt(missing / (1 - Math.PI / 4)), Math.Min(mx, my));
            return r < 0.75 ? 0.0 : r + Math.Min(left, top); // round the whole box, when the picture has a margin
        }
        catch (Exception) { return 0.0; }
    }

    public NineSlice()
    {
        IsHitTestVisible = false;
        SnapsToDevicePixels = true;
        Visibility = Visibility.Collapsed;
        RenderOptions.SetBitmapScalingMode(this, BitmapScalingMode.HighQuality);
    }

    private void UpdateVisibility() => Visibility = Source == null ? Visibility.Collapsed : Visibility.Visible;

    // The nine pieces of each picture, cut once and kept for as long as the picture is in use.
    private static readonly ConditionalWeakTable<BitmapSource, Dictionary<Thickness, BitmapSource[]>> Pieces = new();

    private static BitmapSource[]? Cut(BitmapSource bmp, Thickness s)
    {
        var byInsets = Pieces.GetOrCreateValue(bmp);
        lock (byInsets)
        {
            if (byInsets.TryGetValue(s, out var known)) return known;
            int w = bmp.PixelWidth, h = bmp.PixelHeight;
            int l = Math.Clamp((int)s.Left, 0, w), r = Math.Clamp((int)s.Right, 0, w - l), t = Math.Clamp((int)s.Top, 0, h), b = Math.Clamp((int)s.Bottom, 0, h - t);
            int[] xs = { 0, l, w - r, w }, ys = { 0, t, h - b, h };
            var parts = new BitmapSource[9];
            for (int row = 0; row < 3; row++)
                for (int col = 0; col < 3; col++)
                {
                    int x = xs[col], y = ys[row], pw = xs[col + 1] - x, ph = ys[row + 1] - y;
                    if (pw <= 0 || ph <= 0) continue;
                    var piece = new CroppedBitmap(bmp, new Int32Rect(x, y, pw, ph));
                    piece.Freeze();
                    parts[row * 3 + col] = piece;
                }
            byInsets[s] = parts;
            return parts;
        }
    }

    protected override void OnRender(DrawingContext dc)
    {
        if (Source is not BitmapSource bmp || ActualWidth <= 0 || ActualHeight <= 0) return;
        Draw(dc, bmp, Slice, Scale, ActualWidth, ActualHeight);
    }

    /// <summary>The same nine-slice picture as a drawing of the given size (for backgrounds painted by code).</summary>
    public static DrawingGroup Drawing(BitmapSource bmp, Thickness slice, double scale, double width, double height, bool pixel)
    {
        var group = new DrawingGroup();
        RenderOptions.SetBitmapScalingMode(group, pixel ? BitmapScalingMode.NearestNeighbor : BitmapScalingMode.HighQuality);
        using (var dc = group.Open()) Draw(dc, bmp, slice, scale, width, height);
        group.Freeze();
        return group;
    }

    private static void Draw(DrawingContext dc, BitmapSource bmp, Thickness s, double scale, double W, double H)
    {
        var parts = Cut(bmp, s);
        if (parts == null) return;
        double k = Math.Max(0.01, scale);
        // The border at its drawn size, made smaller as a whole when the box is too small for it (so a pill stays a pill).
        double L = s.Left * k, R = s.Right * k, T = s.Top * k, B = s.Bottom * k;
        double fit = Math.Min(1, Math.Min(W / Math.Max(1, L + R), H / Math.Max(1, T + B)));
        L *= fit; R *= fit; T *= fit; B *= fit;
        double[] xs = { 0, L, W - R, W }, ys = { 0, T, H - B, H };
        for (int row = 0; row < 3; row++)
            for (int col = 0; col < 3; col++)
            {
                var piece = parts[row * 3 + col];
                double w = xs[col + 1] - xs[col], h = ys[row + 1] - ys[row];
                if (piece == null || w <= 0 || h <= 0) continue;
                // A hair of overlap hides seams between pieces.
                dc.DrawImage(piece, new Rect(xs[col], ys[row], w + (col < 2 ? 0.5 : 0), h + (row < 2 ? 0.5 : 0)));
            }
    }
}

/// <summary>Pictures an Advanced style gives a home button in place of its symbol (set on the button, read by its template).</summary>
public static class SkinParts
{
    public static readonly DependencyProperty IconProperty = DependencyProperty.RegisterAttached("Icon", typeof(ImageSource), typeof(SkinParts),
        new FrameworkPropertyMetadata(null, (d, e) =>
        {
            d.SetValue(GlyphVisibilityProperty, e.NewValue == null ? Visibility.Visible : Visibility.Collapsed);
            d.SetValue(IconVisibilityProperty, e.NewValue == null ? Visibility.Collapsed : Visibility.Visible);
        }));
    public static readonly DependencyProperty IconVisibilityProperty = DependencyProperty.RegisterAttached("IconVisibility", typeof(Visibility), typeof(SkinParts),
        new FrameworkPropertyMetadata(Visibility.Collapsed));
    public static readonly DependencyProperty IconScalingProperty = DependencyProperty.RegisterAttached("IconScaling", typeof(BitmapScalingMode), typeof(SkinParts),
        new FrameworkPropertyMetadata(BitmapScalingMode.HighQuality));
    public static readonly DependencyProperty GlyphVisibilityProperty = DependencyProperty.RegisterAttached("GlyphVisibility", typeof(Visibility), typeof(SkinParts),
        new FrameworkPropertyMetadata(Visibility.Visible));

    public static ImageSource? GetIcon(DependencyObject d) => (ImageSource?)d.GetValue(IconProperty);
    public static void SetIcon(DependencyObject d, ImageSource? value) => d.SetValue(IconProperty, value);
    public static Visibility GetIconVisibility(DependencyObject d) => (Visibility)d.GetValue(IconVisibilityProperty);
    public static void SetIconVisibility(DependencyObject d, Visibility value) => d.SetValue(IconVisibilityProperty, value);
    public static BitmapScalingMode GetIconScaling(DependencyObject d) => (BitmapScalingMode)d.GetValue(IconScalingProperty);
    public static void SetIconScaling(DependencyObject d, BitmapScalingMode value) => d.SetValue(IconScalingProperty, value);
    public static Visibility GetGlyphVisibility(DependencyObject d) => (Visibility)d.GetValue(GlyphVisibilityProperty);
    public static void SetGlyphVisibility(DependencyObject d, Visibility value) => d.SetValue(GlyphVisibilityProperty, value);
}
