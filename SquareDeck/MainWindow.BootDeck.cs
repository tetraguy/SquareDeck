using System.Diagnostics;
using System.Globalization;
using System.Windows;
using System.Windows.Media;
using System.Windows.Threading;

namespace SquareDeck;

public partial class MainWindow
{
    /// <summary>
    /// The "Square deck" startup animation: seven square tiles drop into a stack, the stack springs open like a fan while
    /// it turns, then snaps flat towards you as the SquareDeck logo; its little square drops into place and the name
    /// comes up letter by letter. Drawn in the style's colors, all from the time that has passed, so a slow moment while
    /// SquareDeck loads never puts it out of step.
    /// </summary>
    private sealed class DeckIntro : FrameworkElement
    {
        public const int TotalMs = 3100;
        private const int Tiles = 7;
        private const string Word = "SquareDeck";

        private readonly Color _accent;
        private Color _back = Colors.Black, _front = Colors.White;
        private readonly Stopwatch _time = new();
        private readonly DispatcherTimer _timer = new(DispatcherPriority.Render) { Interval = TimeSpan.FromMilliseconds(15) };
        private FormattedText[]? _letters;

        public DeckIntro(Color accent)
        {
            _accent = accent;
            Width = 1280;
            Height = 720;
            HorizontalAlignment = HorizontalAlignment.Center;
            VerticalAlignment = VerticalAlignment.Center;
            IsHitTestVisible = false;
            _timer.Tick += (_, _) =>
            {
                if (_time.ElapsedMilliseconds > TotalMs) _timer.Stop();
                InvalidateVisual();
            };
            Loaded += (_, _) =>
            {
                // Found from where it's shown: the startup window has its own copies of the colors, on its own thread.
                if (TryFindResource("BgBrush") is SolidColorBrush back) _back = back.Color;
                if (TryFindResource("FgBrush") is SolidColorBrush front) _front = front.Color;
                if (!_time.IsRunning) _time.Start();
                _timer.Start();
            };
            Unloaded += (_, _) => _timer.Stop();
        }

        private static double Part(double t, double from, double to) => Math.Clamp((t - from) / (to - from), 0, 1);
        private static double InOut(double x) => x < 0.5 ? 4 * x * x * x : 1 - Math.Pow(-2 * x + 2, 3) / 2;
        private static double Out(double x) => 1 - Math.Pow(1 - x, 3);
        private static double Back(double x) => 1 + 2.7 * Math.Pow(x - 1, 3) + 1.7 * Math.Pow(x - 1, 2);
        /// <summary>How high something falling still is (1 to 0), with a small bounce at the end.</summary>
        private static double Fall(double x) => x < 0.7 ? 1 - Math.Pow(x / 0.7, 2) : 0.05 * Math.Sin((x - 0.7) / 0.3 * Math.PI);
        private static Color Mix(Color a, Color b, double k)
        {
            k = Math.Clamp(k, 0, 1);
            return Color.FromRgb((byte)(a.R + (b.R - a.R) * k), (byte)(a.G + (b.G - a.G) * k), (byte)(a.B + (b.B - a.B) * k));
        }
        private static SolidColorBrush Fill(Color color, double opacity = 1)
        {
            var brush = new SolidColorBrush(color) { Opacity = Math.Clamp(opacity, 0, 1) };
            brush.Freeze();
            return brush;
        }

        protected override void OnRender(DrawingContext dc)
        {
            double t = Math.Min(_time.Elapsed.TotalMilliseconds, TotalMs);
            double flat = InOut(Part(t, 1720, 2200)), turn = InOut(Part(t, 1050, 2200));
            double open = t < 1720 ? Back(Part(t, 1050, 1480)) : 1 - flat;
            double yaw = (35 + 10 * Part(t, 0, 1050)) * (1 - turn) + 360 * turn;
            double pitch = 62 * (1 - flat) * Math.PI / 180, cos = Math.Cos(pitch), sin = Math.Sin(pitch);
            double half = 100 - 25 * flat, middle = 300 + sin * 110;

            // A point on a tile (across, along, and how high it is), as seen on the screen.
            Point At(double u, double v, double h, double angle)
            {
                double a = angle * Math.PI / 180, x = u * Math.Cos(a) - v * Math.Sin(a), z = u * Math.Sin(a) + v * Math.Cos(a);
                double k = 1100 / (1100 - z * sin - h * cos);
                return new Point(640 + x * k, middle + (z * cos - h * sin) * k);
            }
            void Square(double cx, double cz, double r, double round, double h, double angle, Brush fill)
            {
                var shape = new StreamGeometry();
                using (var g = shape.Open())
                {
                    for (int q = 0; q < 4; q++)
                        for (int s = 0; s <= 5; s++)
                        {
                            double a = (q * 90 + s * 18) * Math.PI / 180;
                            var p = At(cx + (q is 0 or 3 ? 1 : -1) * (r - round) + Math.Cos(a) * round, cz + (q < 2 ? 1 : -1) * (r - round) + Math.Sin(a) * round, h, angle);
                            if (q == 0 && s == 0) g.BeginFigure(p, true, true); else g.LineTo(p, false, false);
                        }
                }
                shape.Freeze();
                dc.DrawGeometry(fill, null, shape);
            }

            double gap = (11 + 40 * open) * (1 - flat);
            for (int i = 0; i < Tiles; i++)
            {
                double x = Part(t, 60 + i * 95, 440 + i * 95);
                if (x <= 0) continue;
                double h = i * gap + Fall(x) * 620, angle = yaw + (i - (Tiles - 1) / 2.0) * 9 * open * (1 - flat);
                double lit = x >= 0.7 ? 0.54 * (1 - Part(t, 326 + i * 95, 620 + i * 95)) : 0; // it flashes as it lands
                var edge = Mix(Mix(_back, _accent, 0.4 + 0.6 * i / (Tiles - 1)), _front, lit);
                var face = Mix(_back, edge, 0.34 * (1 - (i == Tiles - 1 ? flat : 0)));
                dc.PushOpacity(Math.Min(1, x * 4));
                if (flat < 1)
                {
                    var side = Fill(Mix(edge, Colors.Black, 0.45));
                    for (int s = 10; s > 0; s -= 2) Square(0, 0, half, half * 0.24, h - s * (1 - flat), angle, side);
                }
                Square(0, 0, half, half * 0.24, h, angle, Fill(edge));
                Square(0, 0, half * 0.8, half * 0.12, h, angle, Fill(face));
                dc.Pop();
            }

            // The logo's little square drops in, and sends a ring out.
            double drop = Part(t, 2140, 2500);
            if (drop > 0)
                Square(half * 0.31, half * 0.31, half * 0.23, half * 0.05, Fall(drop) * 560, 0, Fill(Mix(_accent, _front, 0.6 * (1 - Part(t, 2390, 2750))), drop * 3));
            double ring = Part(t, 2392, 2950);
            if (ring is > 0 and < 1)
            {
                double r = 75 + Out(ring) * 170;
                var pen = new Pen(Fill(_accent, 0.7 * (1 - ring)), 5 * (1 - ring) + 1);
                pen.Freeze();
                dc.DrawRoundedRectangle(null, pen, new Rect(640 - r, 300 - r, r * 2, r * 2), r * 0.24, r * 0.24);
            }

            // The name.
            if (t < 2320) return;
            _letters ??= Word.Select((c, i) => new FormattedText(c.ToString(), CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
                new Typeface(new FontFamily("Segoe UI"), FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal), 46, Fill(i > 5 ? _accent : _front), 1.0)).ToArray();
            double left = 640 - _letters.Sum(l => l.WidthIncludingTrailingWhitespace) / 2;
            for (int i = 0; i < _letters.Length; i++)
            {
                double k = Part(t, 2320 + i * 38, 2640 + i * 38);
                dc.PushOpacity(k);
                dc.DrawText(_letters[i], new Point(left, 470 - _letters[i].Baseline + 26 * (1 - Back(k))));
                dc.Pop();
                left += _letters[i].WidthIncludingTrailingWhitespace;
            }
        }
    }
}
