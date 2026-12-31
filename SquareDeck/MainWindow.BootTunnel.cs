using System.Diagnostics;
using System.Globalization;
using System.Windows;
using System.Windows.Media;
using System.Windows.Threading;

namespace SquareDeck;

public partial class MainWindow
{
    /// <summary>
    /// The "Square tunnel" startup animation: a dark flight down a winding tunnel of square frames, with light running
    /// along them and specks streaking by, towards a small glow at its end. It slows, straightens and stops there: the
    /// glow is the SquareDeck logo. Drawn in the style's colors and only from the time that has passed (see DeckIntro).
    /// </summary>
    private sealed class TunnelIntro : FrameworkElement
    {
        public const int TotalMs = 3800;
        private const int Frames = 20, Specks = 90;
        private const double Gap = 190, Focus = 600, End = (Frames - 1) * Gap + Focus + 400, Path = End - Focus;
        private const string Word = "SquareDeck";

        private readonly Color _accent;
        private Color _back = Colors.Black, _front = Colors.White;
        private readonly Stopwatch _time = new();
        private readonly DispatcherTimer _timer = new(DispatcherPriority.Render) { Interval = TimeSpan.FromMilliseconds(15) };
        private readonly (double Z, double Angle, double Radius, double Shade)[] _specks;
        private FormattedText[]? _letters;

        public TunnelIntro(Color accent)
        {
            _accent = accent;
            Width = 1280;
            Height = 720;
            HorizontalAlignment = HorizontalAlignment.Center;
            VerticalAlignment = VerticalAlignment.Center;
            IsHitTestVisible = false;
            var random = new Random(11);
            _specks = Enumerable.Range(0, Specks).Select(_ => (random.NextDouble() * (Path + 400), random.NextDouble() * Math.PI * 2, 240 + random.NextDouble() * 420, random.NextDouble())).ToArray();
            _timer.Tick += (_, _) =>
            {
                if (_time.ElapsedMilliseconds > TotalMs) _timer.Stop();
                InvalidateVisual();
            };
            Loaded += (_, _) =>
            {
                if (TryFindResource("BgBrush") is SolidColorBrush back) _back = back.Color;
                if (TryFindResource("FgBrush") is SolidColorBrush front) _front = front.Color;
                if (!_time.IsRunning) _time.Start();
                _timer.Start();
            };
            Unloaded += (_, _) => _timer.Stop();
        }

        private static double Clamp(double x) => Math.Clamp(x, 0, 1);
        private static double Part(double t, double from, double to) => Clamp((t - from) / (to - from));
        private static double Out(double x) => 1 - Math.Pow(1 - x, 3);
        private static double Back(double x) => 1 + 2.7 * Math.Pow(x - 1, 3) + 1.7 * Math.Pow(x - 1, 2);
        /// <summary>How far along the tunnel: gathering speed, then a long slowing down.</summary>
        private static double Fly(double x) => x < 0.55 ? 0.62 * Math.Pow(x / 0.55, 2.2) : 0.62 + 0.38 * (1 - Math.Pow(1 - (x - 0.55) / 0.45, 3));
        private static Color Mix(Color a, Color b, double k)
        {
            k = Clamp(k);
            return Color.FromRgb((byte)(a.R + (b.R - a.R) * k), (byte)(a.G + (b.G - a.G) * k), (byte)(a.B + (b.B - a.B) * k));
        }
        private static SolidColorBrush Fill(Color color, double opacity = 1)
        {
            var brush = new SolidColorBrush(color) { Opacity = Clamp(opacity) };
            brush.Freeze();
            return brush;
        }
        private static Pen Line(Color color, double opacity, double width)
        {
            var pen = new Pen(Fill(color, opacity), width);
            pen.Freeze();
            return pen;
        }

        protected override void OnRender(DrawingContext dc)
        {
            double t = Math.Min(_time.Elapsed.TotalMilliseconds, TotalMs);
            double x = Part(t, 0, 2650), at = Path * Fly(x), speed = Path * (Fly(Clamp(x + 0.012)) - Fly(Clamp(x - 0.012)));
            double calm = 1 - Part(t, 1500, 2650), lift = Out(Part(t, 0, 500));

            // The tunnel's middle at a distance: it winds, more the farther away, and straightens as it ends.
            Point Middle(double d, double sway = 1)
            {
                double far = Clamp((d - Focus) / 2600) * calm * sway;
                return new Point(640 + Math.Sin(d * 0.0011 + t * 0.0011) * 170 * far, 300 + 60 * calm + Math.Cos(d * 0.0009 + t * 0.0008) * 90 * far);
            }
            void Frame(double d, double size, double angle, Color color, double opacity, double wide, double sway = 1)
            {
                double k = Focus / d, r = size * k;
                if (r > 1500 || opacity <= 0.004) return;
                var m = Middle(d, sway);
                dc.PushTransform(new RotateTransform(angle * 180 / Math.PI, m.X, m.Y));
                dc.DrawRoundedRectangle(null, Line(color, opacity, Math.Max(0.8, wide * k)), new Rect(m.X - r, m.Y - r, r * 2, r * 2), r * 0.24, r * 0.24);
                dc.Pop();
            }

            double specksLeft = 0.55 * (1 - Part(t, 2300, 2700));
            if (specksLeft > 0)
                foreach (var (z, angle, radius, shade) in _specks)
                {
                    double d = ((z - at) % 3200 + 3200) % 3200 + 40;
                    if (at + d > End + 200) continue;
                    double next = d + Math.Max(6, speed * 1.6), k = Focus / d, q = Focus / next;
                    Point m = Middle(d), n = Middle(next);
                    dc.DrawLine(Line(Mix(_accent, _front, shade), lift * Clamp(d / 200) * Clamp(1.2 - d / 3000) * specksLeft, Math.Min(3, 1.1 * k + 0.4)),
                        new Point(m.X + Math.Cos(angle) * radius * k, m.Y + Math.Sin(angle) * radius * k),
                        new Point(n.X + Math.Cos(angle) * radius * q, n.Y + Math.Sin(angle) * radius * q));
                }

            double framesLeft = 1 - Part(t, 2350, 2700);
            for (int i = Frames - 1; i >= 0 && framesLeft > 0; i--)
            {
                double d = Focus * 0.5 + i * Gap + 300 - at;
                if (d < 30) continue;
                double wave = Math.Pow(0.5 + 0.5 * Math.Sin(i * 0.75 - t * 0.006), 3), fog = Clamp(1.15 - d / 3400) * Clamp((d - 30) / 140);
                Frame(d, 205, d * 0.00045 + t * 0.00018, Mix(Mix(_back, _accent, 0.55 + 0.45 * wave), _front, wave * 0.35), lift * fog * (0.35 + 0.65 * wave) * framesLeft, 9);
            }

            // The light at the end, which is the logo.
            double goal = End - at, turn = (goal - Focus) * 0.00045;
            for (int s = 3; s > 0; s--) Frame(goal, 67, turn, _accent, lift * 0.10 * (1 - Part(t, 2700, 3300)), 14 + s * 14, 0.35);
            Frame(goal, 67.5, turn, Mix(_accent, _front, 0.35 * (1 - Part(t, 2500, 3000))), lift, 15, 0.35);
            double ring = Part(t, 2600, 3250);
            if (ring is > 0 and < 1)
            {
                double r = 75 + Out(ring) * 900;
                dc.DrawRoundedRectangle(null, Line(_accent, 0.45 * (1 - ring), 2 + 26 * (1 - ring)), new Rect(640 - r, 300 - r, r * 2, r * 2), r * 0.24, r * 0.24);
            }
            double land = Part(t, 2560, 2900);
            if (land > 0)
            {
                double k = Back(land), r = Math.Max(0, 17.3 * k);
                dc.DrawRoundedRectangle(Fill(Mix(_accent, _front, 0.6 * (1 - Part(t, 2800, 3150))), land * 2), null, new Rect(640 + 23.2 * k - r, 300 + 23.2 * k - r, r * 2, r * 2), 3.7, 3.7);
            }

            // The name, drawing together from the middle out.
            if (t < 2700) return;
            _letters ??= Word.Select((c, i) => new FormattedText(c.ToString(), CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
                new Typeface(new FontFamily("Segoe UI"), FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal), 46, Fill(i > 5 ? _accent : _front), 1.0)).ToArray();
            double apart = 26 * (1 - Out(Part(t, 2700, 3450)));
            double left = 640 - (_letters.Sum(l => l.WidthIncludingTrailingWhitespace) + apart * (_letters.Length - 1)) / 2;
            for (int i = 0; i < _letters.Length; i++)
            {
                double later = Math.Abs(i - 4.5) * 40;
                dc.PushOpacity(Part(t, 2700 + later, 3150 + later));
                dc.DrawText(_letters[i], new Point(left, 470 - _letters[i].Baseline));
                dc.Pop();
                left += _letters[i].WidthIncludingTrailingWhitespace + apart;
            }
        }
    }
}
