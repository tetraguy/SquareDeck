using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Shapes;
using System.Windows.Threading;
using SquareDeck.Services;

namespace SquareDeck.Screens;

/// <summary>
/// Installing an app: its icon fills with color from the bottom as it downloads, inside a ring that closes with it; then
/// the ring turns while the app's own installer works, and closes with a tick and a burst at the end. Under it: what's
/// happening, how much has arrived and how fast, and the steps. B puts it away and the install carries on.
/// </summary>
public sealed class AppInstallScreen : Screen
{
    private const double RingSize = 216, IconSize = 128;

    private readonly AppInstallJob _job;
    private readonly DispatcherTimer _look = new() { Interval = TimeSpan.FromMilliseconds(200) };
    private readonly Arc _arc = new() { Width = RingSize, Height = RingSize, Thickness = 9 };
    private readonly RotateTransform _turn = new();
    private readonly ScaleTransform _breathe = new(1, 1);
    private readonly Grid _stage = new() { Width = 320, Height = RingSize + 24, HorizontalAlignment = HorizontalAlignment.Center };
    private readonly Border _full;
    private readonly Border _level = new() { Height = 3, VerticalAlignment = VerticalAlignment.Bottom, Opacity = 0 };
    private readonly RectangleGeometry _shown = new(new Rect(0, IconSize, IconSize, IconSize));
    private readonly TextBlock _title = Ui.Text("", 26, "FgBrush", bold: true);
    private readonly TextBlock _state = Ui.Text("", 18, "FgBrush");
    private readonly TextBlock _detail = Ui.Text("", 15, "SubtleBrush");
    private readonly List<(InstallPhase Phase, Border Mark, TextBlock Sign, TextBlock Name)> _steps = new();
    private readonly StackPanel _buttons = new() { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 24, 0, 0) };
    private readonly bool _calm = Theme.ReduceMotion || Perf.Active;

    private InstallPhase? _phase;
    private bool? _turning;
    private double _fraction = -2;
    private string _buttonsFor = "";
    private DateTime _endedAt;

    public override bool IsDialog => true;

    public AppInstallScreen(AppInstallJob job)
    {
        _job = job;
        var panel = new StackPanel();

        // The icon twice: faint, and in full color showing only as far up as it has got.
        var icon = new Grid { Width = IconSize, Height = IconSize, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, RenderTransformOrigin = new Point(0.5, 0.5), RenderTransform = _breathe };
        var faint = Face();
        faint.Opacity = 0.22;
        _full = Face();
        _full.Clip = _shown;
        _level.SetResourceReference(Border.BackgroundProperty, "AccentBrush");
        _level.Margin = new Thickness(10, 0, 10, 0);
        icon.Children.Add(faint);
        icon.Children.Add(_full);
        icon.Children.Add(_level);

        _arc.HorizontalAlignment = HorizontalAlignment.Center;
        _arc.VerticalAlignment = VerticalAlignment.Center;
        _arc.RenderTransformOrigin = new Point(0.5, 0.5);
        _arc.RenderTransform = _turn;
        _arc.SetResourceReference(Arc.StrokeProperty, "AccentBrush");
        var track = new Ellipse { Width = RingSize, Height = RingSize, StrokeThickness = 9, Opacity = 0.18, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        track.SetResourceReference(Shape.StrokeProperty, "FgBrush");
        _stage.Children.Add(track);
        _stage.Children.Add(_arc);
        _stage.Children.Add(icon);
        panel.Children.Add(_stage);

        foreach (var words in new[] { _title, _state, _detail })
        {
            words.HorizontalAlignment = HorizontalAlignment.Center;
            words.TextAlignment = TextAlignment.Center;
            words.TextWrapping = TextWrapping.Wrap;
            panel.Children.Add(words);
        }
        _title.Text = job.Name;
        Loc.SetKeep(_title, true); // a name stays as it is
        _title.Margin = new Thickness(0, 16, 0, 0);
        _state.Margin = new Thickness(0, 6, 0, 0);
        _detail.Margin = new Thickness(0, 4, 0, 0);
        _detail.MinHeight = 21; // nothing moves when it's empty

        panel.Children.Add(StepLine());
        panel.Children.Add(_buttons);

        var box = new Border
        {
            Width = 620, Padding = new Thickness(36, 28, 36, 28), CornerRadius = new CornerRadius(22),
            Effect = Perf.Active ? null : new DropShadowEffect { BlurRadius = 40, ShadowDepth = 8, Opacity = 0.45 },
            HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, Child = panel
        };
        box.SetResourceReference(Border.BackgroundProperty, "DialogBrush");
        box.SetResourceReference(Border.BorderBrushProperty, "PanelStroke");
        box.SetResourceReference(Border.BorderThicknessProperty, "PanelStrokeThickness");
        var backdrop = new Grid { Background = new SolidColorBrush(Color.FromArgb(0xC0, 0, 0, 0)) };
        backdrop.Children.Add(Ui.SkinBox(box));
        Content = backdrop;

        _look.Tick += (_, _) => Refresh();
    }

    private Border Face()
    {
        var face = new Border { Width = IconSize, Height = IconSize, CornerRadius = new CornerRadius(26) };
        if (_job.Picture != null) face.Background = new ImageBrush(_job.Picture) { Stretch = Stretch.Uniform };
        else
        {
            face.SetResourceReference(Border.BackgroundProperty, "AccentBrush");
            var sign = Ui.Glyph("\uE719", 60, "OnAccentBrush");
            sign.HorizontalAlignment = HorizontalAlignment.Center;
            sign.VerticalAlignment = VerticalAlignment.Center;
            face.Child = sign;
        }
        return face;
    }

    /// <summary>Get ready, Download, Install: each with its number, and a tick once it's done.</summary>
    private UIElement StepLine()
    {
        var line = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 20, 0, 0) };
        var names = _job.FromMicrosoftStore
            ? new[] { (InstallPhase.Installing, "Download and install"), (InstallPhase.Finishing, "Finish") }
            : new[] { (InstallPhase.Preparing, "Get ready"), (InstallPhase.Downloading, "Download"), (InstallPhase.Installing, "Install"), (InstallPhase.Finishing, "Finish") };
        foreach (var (phase, name) in names)
        {
            if (_steps.Count > 0)
            {
                var join = new Border { Width = 22, Height = 2, Opacity = 0.25, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(10, 0, 10, 0) };
                join.SetResourceReference(Border.BackgroundProperty, "FgBrush");
                line.Children.Add(join);
            }
            var mark = new Border { Width = 24, Height = 24, CornerRadius = new CornerRadius(12), Margin = new Thickness(0, 0, 8, 0), VerticalAlignment = VerticalAlignment.Center };
            var sign = new TextBlock { FontSize = 12, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
            mark.Child = sign;
            var words = Ui.Text(name, 14, "SubtleBrush");
            words.VerticalAlignment = VerticalAlignment.Center;
            line.Children.Add(mark);
            line.Children.Add(words);
            _steps.Add((phase, mark, sign, words));
        }
        return line;
    }

    public override void OnShown()
    {
        _job.Watched = true;
        Refresh();
        _look.Start();
    }

    public override void OnResumed() { if (!_look.IsEnabled && _endedAt == default) _look.Start(); }

    public override void OnClosed()
    {
        _look.Stop();
        _job.Watched = false;
        Still();
        _breathe.BeginAnimation(ScaleTransform.ScaleXProperty, null);
        _breathe.BeginAnimation(ScaleTransform.ScaleYProperty, null);
    }

    public override void FocusDefault() => _buttons.Children.OfType<Button>().FirstOrDefault()?.Focus();

    // ---------------------------------------------------------------- what it shows

    private void Refresh()
    {
        var phase = _job.Phase;
        double fraction = _job.Fraction;
        bool changed = phase != _phase;
        _phase = phase;

        if (phase == InstallPhase.Cancelled) { _look.Stop(); Host.Pop(this); return; }

        _state.Text = phase switch
        {
            InstallPhase.Preparing => Loc.T("Getting ready\u2026"),
            InstallPhase.Downloading => fraction >= 0 ? Loc.F("Downloading \u00B7 {0}%", (int)Math.Floor(fraction * 100)) : Loc.T("Downloading\u2026"),
            InstallPhase.Installing => fraction >= 0 ? Loc.F("Installing \u00B7 {0}%", (int)Math.Floor(fraction * 100)) : Loc.T("Installing\u2026"),
            InstallPhase.Finishing => Loc.T("Finishing up\u2026"),
            InstallPhase.Done => Loc.T("Installed"),
            InstallPhase.Settling => Loc.T("Still setting up"),
            _ => Loc.T("It couldn't be installed")
        };
        _detail.Text = Detail(phase);

        if (changed) ShowSteps(phase);
        if (_job.Ended) { End(phase); return; }

        // The icon fills while something is counted; while the installer works it's whole.
        double level = phase is InstallPhase.Preparing ? 0 : phase == InstallPhase.Downloading || _job.FromMicrosoftStore && phase == InstallPhase.Installing ? Math.Max(0, fraction) : 1;
        if (fraction >= 0)
        {
            Still();
            if (Math.Abs(fraction - _fraction) > 0.001 || changed) Sweep(fraction);
        }
        else Turn();
        if (changed || Math.Abs(fraction - _fraction) > 0.001) Fill(level);
        _fraction = fraction;

        if (changed && !_calm)
        {
            // Its installer at work: the icon breathes.
            var slow = phase == InstallPhase.Installing && fraction < 0 || phase == InstallPhase.Finishing
                ? new DoubleAnimation(1, 1.05, TimeSpan.FromMilliseconds(1100)) { AutoReverse = true, RepeatBehavior = RepeatBehavior.Forever, EasingFunction = new SineEase { EasingMode = EasingMode.EaseInOut } }
                : null;
            _breathe.BeginAnimation(ScaleTransform.ScaleXProperty, slow);
            _breathe.BeginAnimation(ScaleTransform.ScaleYProperty, slow);
        }
        ShowButtons();
    }

    private string Detail(InstallPhase phase)
    {
        if (_job.Ended) return Loc.T(_job.EndText);
        if (phase == InstallPhase.Downloading && _job.TotalBytes > 0)
        {
            string text = Loc.F("{0} of {1}", Size(_job.DoneBytes), Size(_job.TotalBytes));
            if (_job.Speed > 1024)
            {
                double left = (_job.TotalBytes - _job.DoneBytes) / _job.Speed;
                text += "  \u00B7  " + Size(_job.Speed) + "/s";
                if (left >= 1) text += "  \u00B7  " + (left < 60 ? Loc.F("{0} s left", (int)Math.Ceiling(left)) : Loc.F("{0} min left", (int)Math.Ceiling(left / 60)));
            }
            return text;
        }
        if (phase == InstallPhase.Installing && !_job.FromMicrosoftStore) return Loc.T("Windows may ask for your permission");
        var so = DateTime.UtcNow - _job.Started;
        return so.TotalSeconds < 8 ? "" : Loc.F("{0} so far", $"{(int)so.TotalMinutes}:{so.Seconds:00}");
    }

    private static string Size(double bytes) => bytes >= 1 << 30 ? $"{bytes / (1 << 30):0.0} GB" : bytes >= 1 << 20 ? $"{bytes / (1 << 20):0.0} MB" : $"{bytes / 1024:0} KB";

    private void ShowSteps(InstallPhase phase)
    {
        if (phase is InstallPhase.Failed) return; // stays on the step it stopped at
        int number = 0;
        foreach (var (step, mark, sign, name) in _steps)
        {
            number++;
            bool done = step < phase, now = step == phase;
            sign.Text = done ? "\uE73E" : number.ToString();
            sign.FontFamily = done ? Ui.IconFont : new FontFamily("Segoe UI");
            mark.SetResourceReference(Border.BackgroundProperty, done || now ? "AccentBrush" : "CircleBrush");
            sign.SetResourceReference(TextBlock.ForegroundProperty, done || now ? "OnAccentBrush" : "SubtleBrush");
            name.SetResourceReference(TextBlock.ForegroundProperty, now ? "FgBrush" : "SubtleBrush");
            name.FontWeight = now ? FontWeights.SemiBold : FontWeights.Normal;
        }
    }

    // ---------------------------------------------------------------- the ring and the icon

    private void Sweep(double to)
    {
        if (_calm) { _arc.BeginAnimation(Arc.SweepProperty, null); _arc.Sweep = to; return; }
        _arc.BeginAnimation(Arc.SweepProperty, new DoubleAnimation(to, TimeSpan.FromMilliseconds(350)) { EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseOut } });
    }

    /// <summary>No telling how far: part of the ring goes around, growing and shrinking.</summary>
    private void Turn()
    {
        if (_turning == true) return;
        _turning = true;
        if (_calm) { Sweep(0.25); return; }
        _arc.BeginAnimation(Arc.SweepProperty, new DoubleAnimation(0.12, 0.62, TimeSpan.FromMilliseconds(1300)) { AutoReverse = true, RepeatBehavior = RepeatBehavior.Forever, EasingFunction = new SineEase { EasingMode = EasingMode.EaseInOut } });
        _turn.BeginAnimation(RotateTransform.AngleProperty, new DoubleAnimation(0, 360, TimeSpan.FromMilliseconds(1500)) { RepeatBehavior = RepeatBehavior.Forever });
    }

    private void Still()
    {
        if (_turning != true) return;
        _turning = false;
        _turn.BeginAnimation(RotateTransform.AngleProperty, null);
        double at = _arc.Sweep;
        _arc.BeginAnimation(Arc.SweepProperty, null);
        _arc.Sweep = at;
    }

    private void Fill(double level)
    {
        var to = new Rect(0, IconSize * (1 - level), IconSize, IconSize);
        bool line = level is > 0.02 and < 0.98;
        var up = new Thickness(10, 0, 10, IconSize * level - 1.5);
        if (_calm)
        {
            _shown.Rect = to;
            _level.Margin = up;
            _level.Opacity = line ? 0.9 : 0;
            return;
        }
        var time = TimeSpan.FromMilliseconds(level >= 1 ? 600 : 350);
        var ease = new QuadraticEase { EasingMode = EasingMode.EaseOut };
        _shown.BeginAnimation(RectangleGeometry.RectProperty, new RectAnimation(to, time) { EasingFunction = ease });
        _level.BeginAnimation(MarginProperty, new ThicknessAnimation(up, time) { EasingFunction = ease });
        _level.BeginAnimation(OpacityProperty, new DoubleAnimation(line ? 0.9 : 0, time));
    }

    // ---------------------------------------------------------------- the end

    private void End(InstallPhase phase)
    {
        if (_endedAt != default) return;
        _endedAt = DateTime.UtcNow;
        _look.Stop();
        Still();
        _breathe.BeginAnimation(ScaleTransform.ScaleXProperty, null);
        _breathe.BeginAnimation(ScaleTransform.ScaleYProperty, null);
        bool good = phase != InstallPhase.Failed;
        var color = new SolidColorBrush(good ? Color.FromRgb(0x2E, 0xB8, 0x72) : Color.FromRgb(0xE8, 0x45, 0x3C));
        color.Freeze();
        if (phase != InstallPhase.Settling) _arc.Stroke = color;
        Sweep(1);
        Fill(good ? 1 : 0);
        ShowButtons();

        if (phase != InstallPhase.Settling)
        {
            var badge = new Border
            {
                Width = 52, Height = 52, CornerRadius = new CornerRadius(26), Background = color, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(128, 128, 0, 0), RenderTransformOrigin = new Point(0.5, 0.5),
                Child = new TextBlock { Text = good ? "\uE73E" : "\uE711", FontFamily = Ui.IconFont, FontSize = 24, Foreground = Brushes.White, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center }
            };
            _stage.Children.Add(badge);
            if (!_calm)
            {
                var pop = new ScaleTransform(0, 0);
                badge.RenderTransform = pop;
                var spring = new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(420)) { BeginTime = TimeSpan.FromMilliseconds(250), EasingFunction = new BackEase { EasingMode = EasingMode.EaseOut, Amplitude = 0.7 } };
                pop.BeginAnimation(ScaleTransform.ScaleXProperty, spring);
                pop.BeginAnimation(ScaleTransform.ScaleYProperty, spring);
            }
        }
        if (!good) return;
        UiSound.Toast();
        if (phase == InstallPhase.Done && !_calm) Burst(color);
    }

    /// <summary>Dots fly out from the ring as it closes.</summary>
    private void Burst(Brush green)
    {
        const int Dots = 16;
        for (int i = 0; i < Dots; i++)
        {
            double angle = Math.PI * 2 * i / Dots, near = RingSize / 2, far = near + (i % 2 == 0 ? 44 : 28), size = i % 2 == 0 ? 9 : 6;
            var move = new TranslateTransform(Math.Cos(angle) * near, Math.Sin(angle) * near);
            var dot = new Ellipse { Width = size, Height = size, Opacity = 0, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, RenderTransform = move, IsHitTestVisible = false };
            if (i % 2 == 0) dot.Fill = green; else dot.SetResourceReference(Shape.FillProperty, "AccentBrush");
            _stage.Children.Add(dot);
            var begin = TimeSpan.FromMilliseconds(260);
            var time = TimeSpan.FromMilliseconds(750);
            var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
            move.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(Math.Cos(angle) * far, time) { BeginTime = begin, EasingFunction = ease });
            move.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(Math.Sin(angle) * far, time) { BeginTime = begin, EasingFunction = ease });
            dot.BeginAnimation(OpacityProperty, new DoubleAnimation(1, 0, time) { BeginTime = begin });
        }
    }

    // ---------------------------------------------------------------- buttons

    private void ShowButtons()
    {
        string wanted = _job.Ended ? "end" : _job.CanCancel ? "cancel" : "hide";
        if (wanted == _buttonsFor) return;
        _buttonsFor = wanted;
        _buttons.Children.Clear();
        if (_job.Ended)
            for (int i = 0; i < _job.EndButtons.Length; i++)
            {
                int index = i;
                Add(_job.EndButtons[i].Glyph, _job.EndButtons[i].Label, () => Choose(index));
            }
        else
        {
            Add("\uE73F", "Continue in the background", Hide);
            if (_job.CanCancel) Add("\uE711", "Cancel", _job.Cancel);
        }
        FocusLater(_buttons.Children.OfType<Button>().FirstOrDefault());

        void Add(string glyph, string label, Action click)
        {
            var b = Ui.PanelButton(glyph, label);
            b.Margin = new Thickness(6, 0, 6, 0);
            b.Click += (_, _) => click();
            _buttons.Children.Add(b);
        }
    }

    private void Hide() => Host.Pop(this);

    private void Choose(int index)
    {
        // A press meant for "Continue in the background" just as it ended isn't an answer.
        if (index >= 0 && (DateTime.UtcNow - _endedAt).TotalMilliseconds < 500) return;
        var chosen = _job.Chosen;
        Host.Pop(this);
        if (chosen != null) _ = RunAsync(chosen, index);
    }

    private static async Task RunAsync(Func<int, Task> chosen, int index)
    {
        try { await chosen(index); }
        catch (Exception ex) { CrashLog.Write("After an install", ex); }
    }

    public override bool OnAction(NavAction action)
    {
        if (action != NavAction.Back) return false;
        if (_job.Ended) Choose(-1); else Hide();
        return true;
    }

    /// <summary>Part of a circle from the top, clockwise: Sweep 0 is none of it, 1 all of it.</summary>
    private sealed class Arc : FrameworkElement
    {
        public static readonly DependencyProperty SweepProperty = DependencyProperty.Register(nameof(Sweep), typeof(double), typeof(Arc),
            new FrameworkPropertyMetadata(0d, FrameworkPropertyMetadataOptions.AffectsRender));
        public static readonly DependencyProperty StrokeProperty = DependencyProperty.Register(nameof(Stroke), typeof(Brush), typeof(Arc),
            new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

        public double Sweep { get => (double)GetValue(SweepProperty); set => SetValue(SweepProperty, value); }
        public Brush? Stroke { get => (Brush?)GetValue(StrokeProperty); set => SetValue(StrokeProperty, value); }
        public double Thickness { get; init; } = 8;

        protected override void OnRender(DrawingContext dc)
        {
            double sweep = Math.Clamp(Sweep, 0, 1), r = (Math.Min(Width, Height) - Thickness) / 2;
            if (sweep < 0.002 || r <= 0) return;
            var pen = new Pen(Stroke, Thickness) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
            var middle = new Point(Width / 2, Height / 2);
            if (sweep > 0.998) { dc.DrawEllipse(null, pen, middle, r, r); return; }
            double angle = sweep * Math.PI * 2;
            var shape = new StreamGeometry();
            using (var g = shape.Open())
            {
                g.BeginFigure(new Point(middle.X, middle.Y - r), false, false);
                g.ArcTo(new Point(middle.X + Math.Sin(angle) * r, middle.Y - Math.Cos(angle) * r), new Size(r, r), 0, sweep > 0.5, SweepDirection.Clockwise, true, false);
            }
            shape.Freeze();
            dc.DrawGeometry(null, pen, shape);
        }
    }
}
