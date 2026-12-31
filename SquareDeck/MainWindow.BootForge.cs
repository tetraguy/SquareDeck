using System.Diagnostics;
using System.Globalization;
using System.Windows;
using System.Windows.Media;
using System.Windows.Threading;

namespace SquareDeck;

public partial class MainWindow
{
    /// <summary>
    /// The "Steel forge" startup animation: a wall of square steel plates powers up, light pulsing through its seams
    /// until it shakes, then the plates burst away from the light behind them. The logo's four corners slam together in
    /// its middle with a shower of sparks, its little square is punched in and the name stamped under it. Drawn in the
    /// style's colors and only from the time that has passed (see DeckIntro).
    /// </summary>
    private sealed class ForgeIntro : FrameworkElement
    {
        public const int TotalMs = 3500;
        private const double Slam = 2300, Side = 160, Cx = 640, Cy = 300;

        private readonly Color _accent;
        private Color _back = Colors.Black, _front = Colors.White;
        private readonly Stopwatch _time = new();
        private readonly DispatcherTimer _timer = new(DispatcherPriority.Render) { Interval = TimeSpan.FromMilliseconds(15) };
        private readonly (double X, double Y, double Far, int Id)[] _plates;
        private FormattedText? _square, _deck;

        public ForgeIntro(Color accent)
        {
            _accent = accent;
            Width = 1280;
            Height = 720;
            HorizontalAlignment = HorizontalAlignment.Center;
            VerticalAlignment = VerticalAlignment.Center;
            IsHitTestVisible = false;
            // The far ones first: the middle ones fly off over them.
            _plates = Enumerable.Range(0, 70).Select(i => (X: (i % 10 - 4.5) * Side, Y: (i / 10 - 3) * Side, Id: i))
                .Select(p => (p.X, p.Y, Far: Math.Sqrt(p.X * p.X + p.Y * p.Y), p.Id)).OrderByDescending(p => p.Far).ToArray();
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
        /// <summary>The same "random" number for the same two numbers, 0 to 1.</summary>
        private static double Rnd(double i, double k)
        {
            double x = Math.Sin(i * 127.1 + k * 311.7) * 43758.5453;
            return x - Math.Floor(x);
        }
        private static Color Mix(Color a, Color b, double k)
        {
            k = Clamp(k);
            return Color.FromRgb((byte)(a.R + (b.R - a.R) * k), (byte)(a.G + (b.G - a.G) * k), (byte)(a.B + (b.B - a.B) * k));
        }
        private static Color Clear(Color color, double opacity) => Color.FromArgb((byte)(Clamp(opacity) * 255), color.R, color.G, color.B);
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
        private static void Glow(DrawingContext dc, params (Color Color, double At)[] stops)
        {
            var brush = new RadialGradientBrush { MappingMode = BrushMappingMode.Absolute, Center = new Point(Cx, Cy), GradientOrigin = new Point(Cx, Cy), RadiusX = 860, RadiusY = 860 };
            foreach (var (color, at) in stops) brush.GradientStops.Add(new GradientStop(color, Clamp(at)));
            brush.Freeze();
            dc.DrawRectangle(brush, null, new Rect(-40, -40, 1360, 800));
        }

        protected override void OnRender(DrawingContext dc)
        {
            double t = Math.Min(_time.Elapsed.TotalMilliseconds, TotalMs);
            double charge = Part(t, 0, 1500), beat = Math.Floor(t / 33);
            double hit = t > Slam ? 14 * Math.Exp(-(t - Slam) / 110) : 0, tremble = t < 1650 ? 5 * Math.Pow(charge, 3) : 0;
            dc.PushClip(new RectangleGeometry(new Rect(0, 0, 1280, 720)));
            dc.PushTransform(new TranslateTransform((Rnd(beat, 5) - 0.5) * (hit + tremble), (Rnd(beat, 6) - 0.5) * (hit + tremble)));

            // The light behind the wall, and the pulses through its seams.
            double left = 1 - Part(t, 1750, 2450);
            if (left > 0)
            {
                double flood = Part(t, 1450, 1750), strong = 0.10 + 0.45 * charge * charge + 0.45 * flood;
                Glow(dc, (Clear(Mix(_accent, _front, 0.75 * flood + 0.25 * charge), strong * left), 0), (Clear(_accent, strong * 0.75 * left), 0.28 + 0.2 * flood), (Clear(_accent, (0.03 + 0.25 * flood) * left), 1));
                foreach (var (from, to) in new[] { (120, 900), (760, 1290), (1130, 1500) })
                {
                    double w = Part(t, from, to);
                    if (w is <= 0 or >= 1) continue;
                    double at = Out(w) * 0.9 + 0.05;
                    Glow(dc, (Clear(_accent, 0), at - 0.16), (Clear(Mix(_accent, _front, 0.5), 1 - w * 0.7), at), (Clear(_accent, 0), at + 0.04));
                }
            }

            foreach (var (px, py, far, id) in _plates)
            {
                double q = Part(t, 1500 + far * 0.42, 2150 + far * 0.42);
                if (q >= 1) continue;
                double e = q * q, shake = tremble * 0.5, half = Side / 2 - 2;
                double x = Cx + px * (1 + e * 3) + (Rnd(beat + id, 1) - 0.5) * shake, y = Cy + py * (1 + e * 3) + (Rnd(beat + id, 2) - 0.5) * shake - (far < 100 ? e * 500 : 0);
                double size = 1 + e * 1.7, reach = half * size * 1.5;
                if (x + reach < 0 || x - reach > 1280 || y + reach < 0 || y - reach > 720) continue;
                var place = new TransformGroup();
                if (e > 0)
                {
                    place.Children.Add(new ScaleTransform(size, size));
                    place.Children.Add(new RotateTransform(e * (Rnd(id, 3) - 0.5) * 3.4 * 180 / Math.PI));
                }
                place.Children.Add(new TranslateTransform(x, y));
                place.Freeze();
                dc.PushTransform(place);
                double seen = 1 - Part(q, 0.6, 1);
                if (seen < 1) dc.PushOpacity(seen);
                var steel = Mix(_back, _front, 0.085 + 0.05 * Rnd(id, 4));
                double near = Clamp(1 - far / 620) * charge;
                dc.DrawRoundedRectangle(Fill(steel), Line(Mix(Mix(steel, _front, 0.16), _accent, near * 0.75), 1, 2), new Rect(-half + 1, -half + 1, half * 2 - 2, half * 2 - 2), 9, 9);
                dc.DrawRoundedRectangle(Fill(Mix(steel, _back, 0.45)), null, new Rect(-half + 22, -half + 22, half * 2 - 44, half * 2 - 44), 6, 6);
                var bolt = Fill(Mix(steel, _front, 0.22));
                foreach (int bx in new[] { -1, 1 })
                    foreach (int by in new[] { -1, 1 })
                        dc.DrawEllipse(bolt, null, new Point(bx * (half - 12), by * (half - 12)), 3.4, 3.4);
                if (seen < 1) dc.Pop();
                dc.Pop();
            }

            // The logo's four corners, slammed together.
            const double r = 67.5, round = 16;
            double coming = Part(t, 1900, Slam), hot = t < Slam ? 0 : 1 - Part(t, Slam, Slam + 650);
            if (coming > 0)
            {
                double off = 430 * (1 - coming * coming * coming);
                for (int s = 3; s > 0 && hot > 0; s--)
                    dc.DrawRoundedRectangle(null, Line(_accent, 0.13 * hot, 15 + s * 16), new Rect(Cx - r, Cy - r, r * 2, r * 2), round, round);
                var pen = Line(t < Slam ? Mix(_back, _front, 0.62) : Mix(_accent, _front, hot * 0.9), coming * 3, 15);
                if (coming >= 1) dc.DrawRoundedRectangle(null, pen, new Rect(Cx - r, Cy - r, r * 2, r * 2), round, round);
                else
                {
                    var corner = new StreamGeometry();
                    using (var g = corner.Open())
                    {
                        g.BeginFigure(new Point(0, -r), false, false);
                        g.LineTo(new Point(r - round, -r), true, true);
                        g.ArcTo(new Point(r, -r + round), new Size(round, round), 0, false, SweepDirection.Clockwise, true, true);
                        g.LineTo(new Point(r, 0), true, true);
                    }
                    corner.Freeze();
                    for (int q = 0; q < 4; q++)
                    {
                        var turn = new TransformGroup { Children = { new TranslateTransform(off, -off), new RotateTransform(q * 90), new TranslateTransform(Cx, Cy) } };
                        turn.Freeze();
                        dc.PushTransform(turn);
                        dc.DrawGeometry(null, pen, corner);
                        dc.Pop();
                    }
                }
            }

            double age = (t - Slam) / 1000;
            if (age is > 0 and < 1.05)
                for (int i = 0; i < 64; i++)
                {
                    double life = 0.45 + Rnd(i, 7) * 0.6;
                    if (age > life) continue;
                    int side = i % 4;
                    double along = (Rnd(i, 8) - 0.5) * 140, speed = 260 + Rnd(i, 10) * 760;
                    double sx = side switch { 1 => 75, 3 => -75, _ => along }, sy = side switch { 0 => -75, 2 => 75, _ => along };
                    double angle = (side - 1) * Math.PI / 2 + (Rnd(i, 9) - 0.5) * 2.2;
                    Point Spark(double u) => new(Cx + sx + Math.Cos(angle) * speed * u * (1 - u * 0.35), Cy + sy + Math.Sin(angle) * speed * u * (1 - u * 0.35) + 620 * u * u);
                    dc.DrawLine(Line(Mix(_front, _accent, age / life * 1.4), 1 - age / life, 2.6), Spark(Math.Max(0, age - 0.035)), Spark(age));
                }

            double punch = Part(t, 2520, 2680);
            if (punch > 0)
            {
                double k = 1 + 2.2 * (1 - punch * punch), h = 17.3 * k;
                dc.DrawRoundedRectangle(Fill(Mix(_accent, _front, 0.8 * (1 - Part(t, 2680, 3050))), punch), null, new Rect(Cx + 23.2 - h, Cy + 23.2 - h, h * 2, h * 2), 3.7 * k, 3.7 * k);
            }

            double stamp = Part(t, 2720, 2900);
            if (stamp > 0)
            {
                FormattedText Text(string text) => new(text, CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
                    new Typeface(new FontFamily("Segoe UI"), FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal), 46, Fill(_front), 1.0);
                _square ??= Text("Square");
                _deck ??= Text("Deck");
                _deck.SetForegroundBrush(Fill(Mix(_accent, _front, 0.8 * (1 - Part(t, 2900, 3250)))));
                double k = 1 + 0.7 * (1 - stamp * stamp), from = -(_square.WidthIncludingTrailingWhitespace + _deck.WidthIncludingTrailingWhitespace) / 2;
                dc.PushTransform(new MatrixTransform(k, 0, 0, k, Cx, 455));
                dc.PushOpacity(stamp);
                dc.DrawText(_square, new Point(from, 15 - _square.Baseline));
                dc.DrawText(_deck, new Point(from + _square.WidthIncludingTrailingWhitespace, 15 - _deck.Baseline));
                dc.Pop();
                dc.Pop();
            }
            dc.Pop();
            dc.Pop();
        }
    }
}
