using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Shapes;
using System.Windows.Threading;
using SquareDeck.Services;

namespace SquareDeck.Screens;

/// <summary>
/// Choosing the ROG Ally's light effect: the effects on the left, and on the right the two stick rings drawn with the
/// one that's highlighted playing, in your colors and at your speed, so you see how it will look before choosing it.
/// The preview is drawn from the same frames SquareDeck plays on the lights (LightFx).
/// </summary>
public sealed class LightEffectPicker : Screen
{
    private readonly TaskCompletionSource<int> _done = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly (string? Id, string Preview, string Name, string About)[] _options;
    private int _current;
    private readonly string _title;
    private readonly string? _message;
    private readonly LightFx.Inputs _inputs;
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromMilliseconds(33) };
    private readonly DateTime _started = DateTime.UtcNow;
    private readonly List<Button> _rows = new();
    private readonly Path[] _zones = new Path[8];
    private readonly Path[] _glows = new Path[8];
    private TextBlock? _name, _about;
    private string _preview = "";
    private bool _s2;

    public override bool IsDialog => true;

    /// <summary>The chosen option's index, or -1 when it was closed without choosing.</summary>
    public Task<int> Result => _done.Task;

    /// <param name="options">Each option: what's saved (Id), which effect its preview plays, its name and a line about it.</param>
    public LightEffectPicker(string title, string? message, (string? Id, string Preview, string Name, string About)[] options, int current, LightFx.Inputs inputs)
    {
        _title = title;
        _message = message;
        _options = options;
        _current = Math.Clamp(current, 0, Math.Max(0, options.Length - 1));
        _inputs = inputs;
        _timer.Tick += (_, _) => Draw();
        Build();
    }

    /// <summary>Opens the picker over <paramref name="owner"/> (in the Switch 2 look where that page has it) and waits for a choice.</summary>
    public static async Task<int> AskAsync(Screen owner, string title, string? message,
        (string? Id, string Preview, string Name, string About)[] options, int current, LightFx.Inputs inputs, Func<int, Task>? onPick = null)
    {
        // With onPick, choosing an effect applies it straight away and the list stays open (B closes it).
        var picker = new LightEffectPicker(title, message, options, current, inputs) { _onPick = onPick };
        if (Switch2Pages.Applies(owner)) picker.UseSwitch2Look();
        owner.Host.Push(picker);
        return await picker.Result;
    }

    /// <summary>Every effect, for Settings' own choice (its id is both what's saved and what the preview plays).</summary>
    public static (string? Id, string Preview, string Name, string About)[] AllEffects() =>
        AllyControl.LightModes.Select(m => ((string?)m.Id, m.Id, m.Name, m.About)).ToArray();

    /// <summary>Drawn like the Switch 2's pop-ups: a light card, flat rows on thin lines, a round mark on the one in use.</summary>
    public void UseSwitch2Look()
    {
        _s2 = true;
        Build();
    }

    private void Build()
    {
        if (_s2) Switch2Settings.ApplyColors(this);
        _rows.Clear();
        Brush Fg() => _s2 ? new SolidColorBrush(Switch2Settings.Text) : (Brush)FindResource("FgBrush");
        Brush Subtle() => _s2 ? new SolidColorBrush(Switch2Settings.Subtle) : (Brush)FindResource("SubtleBrush");

        var outer = new Grid();
        outer.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        var drawing = AllyDrawing.Find();
        outer.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(drawing != null ? 540 : 400) });

        // ---- the effects
        var left = new DockPanel { Margin = new Thickness(0, 0, 24, 0) };
        var heading = new StackPanel { Margin = new Thickness(4, 0, 0, 14) };
        heading.Children.Add(new TextBlock { Text = _title, FontSize = _s2 ? 22 : 26, Foreground = Fg(), FontWeight = _s2 ? FontWeights.Normal : FontWeights.SemiBold });
        if (!string.IsNullOrEmpty(_message))
            heading.Children.Add(new TextBlock { Text = _message, FontSize = 15, Foreground = Subtle(), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 6, 0, 0) });
        DockPanel.SetDock(heading, Dock.Top);
        left.Children.Add(heading);

        var list = new StackPanel();
        for (int i = 0; i < _options.Length; i++)
        {
            int index = i;
            var o = _options[i];
            var row = Ui.Row(o.Name, null, "", subtitle: null);
            if (_s2) { row.Style = Switch2Settings.RowStyle; row.Margin = new Thickness(0); }
            if (i == _current && row.Content is Grid g)
            {
                // The one in use: a round blue mark at the right.
                var ring = new Grid { Width = 26, Height = 26, Margin = new Thickness(12, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
                var mark = new Ellipse();
                mark.SetResourceReference(Shape.FillProperty, "AccentBrush");
                ring.Children.Add(mark);
                ring.Children.Add(new Ellipse { Width = 9, Height = 9, Fill = Brushes.White });
                Grid.SetColumn(ring, Math.Max(0, g.ColumnDefinitions.Count - 1));
                g.Children.Add(ring);
            }
            row.GotKeyboardFocus += (_, _) => Show(index);
            row.MouseEnter += (_, _) => Show(index);
            row.Click += (_, _) => Choose(index);
            _rows.Add(row);
            list.Children.Add(row);
        }
        var scroll = new ScrollViewer { Content = list, VerticalScrollBarVisibility = ScrollBarVisibility.Hidden, MaxHeight = 470 };
        left.Children.Add(scroll);
        outer.Children.Add(left);

        // ---- the preview: the front of the Ally with its two stick rings
        var preview = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        if (drawing != null)
        {
            // 10.6.0: on a ROG Ally, a drawing of this Ally (one for the Xbox Allys, one for the earlier ones) in the
            // page's text color, with a game on its screen and the effect playing in the ring around each stick.
            const double wide = 520;
            double k = wide / drawing.Width, tall = drawing.Height * k;
            var canvas = new Canvas { Width = wide, Height = tall, HorizontalAlignment = HorizontalAlignment.Center };
            var glass = new Border { Width = drawing.Screen.Width * k, Height = drawing.Screen.Height * k, CornerRadius = new CornerRadius(3),
                                     Background = new ImageBrush(drawing.Picture) { Stretch = Stretch.Fill } };
            Canvas.SetLeft(glass, drawing.Screen.X * k); Canvas.SetTop(glass, drawing.Screen.Y * k);
            canvas.Children.Add(glass);
            // A soft dark well under each ring, so the light reads on a light page too.
            foreach (var at in new[] { drawing.Left, drawing.Right })
            {
                var well = new Ellipse { Width = 66 * k, Height = 66 * k, Fill = new SolidColorBrush(Color.FromArgb(_s2 ? (byte)0xD0 : (byte)0x70, 0x0A, 0x0B, 0x0F)) };
                Canvas.SetLeft(well, (at.X - 33) * k); Canvas.SetTop(well, (at.Y - 33) * k);
                canvas.Children.Add(well);
            }
            AddStick(canvas, drawing.Left.X * k, drawing.Left.Y * k, 0, 28.5 * k, 8 * k, cap: false);
            AddStick(canvas, drawing.Right.X * k, drawing.Right.Y * k, 2, 28.5 * k, 8 * k, cap: false);
            // The drawing itself over them: its lines take the page's text color.
            var lines = new Rectangle { Width = wide, Height = tall, Fill = Fg(), IsHitTestVisible = false,
                                        OpacityMask = new ImageBrush(drawing.Lines) { Stretch = Stretch.Fill } };
            RenderOptions.SetBitmapScalingMode(lines, BitmapScalingMode.HighQuality);
            canvas.Children.Add(lines);
            preview.Children.Add(new Border { Padding = new Thickness(0, 26, 0, 22), Child = canvas });
        }
        else
        {
        var device = new Border
        {
            Height = 230, CornerRadius = new CornerRadius(60),
            Background = new LinearGradientBrush(Color.FromRgb(0x2A, 0x2D, 0x34), Color.FromRgb(0x14, 0x16, 0x1B), 90),
            BorderBrush = new SolidColorBrush(Color.FromArgb(0x40, 0xFF, 0xFF, 0xFF)), BorderThickness = new Thickness(1)
        };
        var canvas = new Canvas { Width = 380, Height = 230, ClipToBounds = false };
        // The screen between the sticks, dark.
        var screen = new Border { Width = 170, Height = 150, CornerRadius = new CornerRadius(8), Background = new SolidColorBrush(Color.FromRgb(0x08, 0x09, 0x0C)) };
        Canvas.SetLeft(screen, 105); Canvas.SetTop(screen, 40);
        canvas.Children.Add(screen);
        AddStick(canvas, 52, 82, 0);   // left stick: zones 0 (outer) and 1 (inner)
        AddStick(canvas, 328, 148, 2); // right stick (lower, as on the Ally): zones 2 (inner) and 3 (outer)
        device.Child = canvas;
        preview.Children.Add(device);
        }
        _name = new TextBlock { FontSize = 20, Foreground = Fg(), HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 16, 0, 4) };
        _about = new TextBlock { FontSize = 14, Foreground = Subtle(), TextWrapping = TextWrapping.Wrap, TextAlignment = TextAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center, MaxWidth = 360 };
        preview.Children.Add(_name);
        preview.Children.Add(_about);
        Grid.SetColumn(preview, 1);
        outer.Children.Add(preview);

        var box = new Border
        {
            Width = 1040, Padding = new Thickness(30, 26, 30, 24), Child = outer,
            HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center
        };
        if (_s2)
        {
            box.Background = new SolidColorBrush(Switch2Settings.Card);
            box.CornerRadius = new CornerRadius(16);
        }
        else
        {
            box.CornerRadius = new CornerRadius(8);
            box.SetResourceReference(Border.BackgroundProperty, "DialogBrush");
            box.SetResourceReference(Border.BorderBrushProperty, "PanelStroke");
            box.SetResourceReference(Border.BorderThicknessProperty, "PanelStrokeThickness");
        }
        var backdrop = new Grid { Background = new SolidColorBrush(Color.FromArgb(_s2 ? (byte)0x55 : (byte)0xA0, 0, 0, 0)) };
        backdrop.Children.Add(box);
        Content = backdrop;
        Show(_current);
    }

    /// <summary>A stick with its ring split in two halves (the outer and inner zone), with a soft glow behind each.</summary>
    private void AddStick(Canvas canvas, double cx, double cy, int firstZone, double R = 34, double Thick = 9, bool cap = true)
    {
        var top = new Ellipse { Width = 50, Height = 50, Fill = new RadialGradientBrush(Color.FromRgb(0x3A, 0x3E, 0x47), Color.FromRgb(0x18, 0x1A, 0x1F)) };
        Canvas.SetLeft(top, cx - 25); Canvas.SetTop(top, cy - 25);
        // Four LEDs a ring (as on the X20), clockwise from the lower left: lower left, upper left, upper right, lower
        // right. Zones 0-3 the left stick, 4-7 the right. On four-zone Allys each half ring shows its pair's colors.
        int first = firstZone == 0 ? 0 : 4;
        double[] centers = { 135, 225, 315, 45 }; // degrees, y pointing down
        for (int k = 0; k < 4; k++)
        {
            var arc = Quarter(cx, cy, R, centers[k]);
            var glow = new Path { Data = arc, StrokeThickness = Thick + (cap ? 10 : 7), Opacity = cap ? 0.55 : 0.7, Effect = new BlurEffect { Radius = cap ? 14 : 11 }, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round };
            var line = new Path { Data = arc, StrokeThickness = Thick, StrokeStartLineCap = PenLineCap.Flat, StrokeEndLineCap = PenLineCap.Flat };
            canvas.Children.Add(glow);
            canvas.Children.Add(line);
            _zones[first + k] = line;
            _glows[first + k] = glow;
        }
        if (cap) canvas.Children.Add(top);
    }

    /// <summary>A quarter of a ring centred on <paramref name="centerDeg"/>, with small gaps between quarters.</summary>
    private static Geometry Quarter(double cx, double cy, double r, double centerDeg)
    {
        double gap = 5, a0 = (centerDeg - 45 + gap) * Math.PI / 180, a1 = (centerDeg + 45 - gap) * Math.PI / 180;
        var figure = new PathFigure { StartPoint = new Point(cx + r * Math.Cos(a0), cy + r * Math.Sin(a0)), IsClosed = false };
        figure.Segments.Add(new ArcSegment(new Point(cx + r * Math.Cos(a1), cy + r * Math.Sin(a1)), new Size(r, r), 0, false, SweepDirection.Clockwise, true));
        var g = new PathGeometry();
        g.Figures.Add(figure);
        g.Freeze();
        return g;
    }

    private void Show(int index)
    {
        if (index < 0 || index >= _options.Length) return;
        _preview = _options[index].Preview;
        if (_name != null) _name.Text = _options[index].Name;
        if (_about != null) _about.Text = _options[index].About;
        Draw();
    }

    private void Draw()
    {
        double t = (DateTime.UtcNow - _started).TotalSeconds;
        var frame = LightFx.FrameForDevice(_preview, t, _inputs); // as this Ally shows it: eight LEDs on the X20, four zones elsewhere
        for (int z = 0; z < 8; z++)
        {
            if (_zones[z] == null) continue;
            var c = frame[z];
            // A dark zone still shows the ring itself, faintly.
            var shown = c.R + c.G + c.B < 30 ? Color.FromRgb(0x30, 0x33, 0x3A) : c;
            _zones[z].Stroke = new SolidColorBrush(shown);
            _glows[z].Stroke = new SolidColorBrush(c);
        }
    }

    private Func<int, Task>? _onPick;

    private void Choose(int index)
    {
        if (_onPick != null)
        {
            // Stays open: the choice is applied, the mark moves to it, and the highlight stays where it was.
            _current = index;
            Build();
            Show(index);
            if (index >= 0 && index < _rows.Count) Dispatcher.BeginInvoke(new Action(() => _rows[index].Focus()), System.Windows.Threading.DispatcherPriority.Input);
            try { _ = _onPick(index); } catch (Exception) { }
            return;
        }
        _done.TrySetResult(index);
        Host.Pop(this);
    }

    public override void OnShown() => _timer.Start();

    public override void FocusDefault()
    {
        if (_rows.Count > 0) _rows[Math.Clamp(_current, 0, _rows.Count - 1)].Focus();
    }

    public override void OnClosed()
    {
        _timer.Stop();
        _done.TrySetResult(-1);
    }
}

/// <summary>
/// 10.6.0: the drawings of the ROG Ally used when choosing a stick light effect (Devices\AllyFront*.png): one for the
/// Xbox Allys, one for the earlier Allys. Each is two pictures: the line drawing (white, used as a mask so it can take
/// any color) and the game shown on its screen. Where the sticks and the screen are is measured from the drawings.
/// Other handhelds, or an Ally without these files, get the plain drawn handheld instead.
/// </summary>
public sealed class AllyDrawing
{
    public ImageSource Lines { get; private init; } = null!;
    public ImageSource Picture { get; private init; } = null!;
    public double Width { get; private init; }
    public double Height { get; private init; }
    public Rect Screen { get; private init; }
    public Point Left { get; private init; }
    public Point Right { get; private init; }

    private static AllyDrawing? _xbox, _standard;

    public static AllyDrawing? Find()
    {
        if (!AllyControl.IsAlly) return null;
        return AllyButtons.IsXboxAlly
            ? _xbox ??= Load("AllyFront-Xbox", 723, 303, new Rect(174, 37, 375, 208), new Point(64, 85), new Point(605, 129))
            : _standard ??= Load("AllyFront", 723, 300, new Rect(174, 45, 369, 208), new Point(62, 69), new Point(619, 136));
    }

    private static ImageSource? Read(string file, int width)
    {
        try
        {
            using var stream = typeof(AllyDrawing).Assembly.GetManifestResourceStream("AllyDrawing." + file);
            if (stream != null)
            {
                using var bytes = new System.IO.MemoryStream();
                stream.CopyTo(bytes);
                if (ImageLoader.FromBytes(bytes.ToArray(), width) is { } built) return built;
            }
        }
        catch (Exception) { }
        string path = System.IO.Path.Combine(AppContext.BaseDirectory, "Devices", file);
        return System.IO.File.Exists(path) ? ImageLoader.FromFile(path, width) : null;
    }

    private static AllyDrawing? Load(string name, double width, double height, Rect screen, Point left, Point right)
    {
        try
        {
            // Built into the program (see the project file); the files in the Devices folder are used if they're not.
            var a = Read(name + "-Lines.png", 1446);
            var b = Read(name + "-Screen.png", 760);
            if (a == null || b == null) return null;
            return new AllyDrawing { Lines = a, Picture = b, Width = width, Height = height, Screen = screen, Left = left, Right = right };
        }
        catch (Exception) { return null; }
    }
}
