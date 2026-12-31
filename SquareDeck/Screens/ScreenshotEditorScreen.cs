using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using SquareDeck.Services;

namespace SquareDeck.Screens;

/// <summary>
/// Edits a screenshot: filters, light and color, crop, turn, the game's logo as a watermark, words and a border. The
/// picture is on the left and the choices on the right, one set at a time (LB / RB). Left and right change a slider, the
/// right stick moves the crop or the logo and LT / RT size it, Y shows the original, X takes back the last change and
/// Start saves. The result is always a copy: the screenshot itself is never changed.
/// </summary>
public sealed class ScreenshotEditorScreen : Screen
{
    private static readonly (string Id, string Glyph, string Name)[] Tabs =
    {
        ("filters", "\uE790", "Filters"), ("adjust", "\uE9E9", "Adjust"), ("crop", "\uE7A8", "Crop"), ("logo", "\uE734", "Logo"), ("extras", "\uE8D2", "Text and border"),
    };
    private const double PanelWide = 372;

    private readonly string _path;
    private readonly Game? _game;
    private readonly Action<string>? _saved;
    private readonly string _gameName, _date;

    private readonly Grid _area = new() { Margin = new Thickness(36, 84, 28, 74), ClipToBounds = false };
    private readonly Image _view = new() { Stretch = Stretch.Uniform };
    private readonly Canvas _over = new() { IsHitTestVisible = false };
    private readonly Image _ambient = new() { Stretch = Stretch.UniformToFill, Opacity = 0.4, Margin = new Thickness(-80) };
    private readonly System.Windows.Controls.Primitives.UniformGrid _tabs = new() { Rows = 1 }; // shares the panel's width, whatever it is
    private readonly TextBlock _tabName = Ui.Text("", 20, "FgBrush", bold: true);
    private readonly StackPanel _rows = new();
    private readonly Border _compare;
    private readonly HintBar _hints = new("");

    private BitmapSource? _source, _logo;
    private string _logoNote = "Looking for the game's logo\u2026";
    private PhotoLook _look = new();
    private readonly List<PhotoLook> _before = new();
    private string _lastChange = "";
    private DateTime _lastChangeAt;
    private string _tab = "filters";
    private bool _drawing, _again, _original, _changed, _closed, _dragging;
    private Point _dragFrom;
    private readonly List<Action> _refresh = new(); // each row's own look, after a change
    private readonly Dictionary<Button, Action<int>> _sliders = new();

    /// <param name="saved">Called with the finished copy's path.</param>
    public ScreenshotEditorScreen(string path, Game? game, Action<string>? saved = null)
    {
        _path = path;
        _game = game;
        _saved = saved;
        _gameName = game?.Name ?? CapturesScreen.GameOf(path);
        DateTime when;
        try { when = File.GetLastWriteTime(path); } catch (Exception) { when = DateTime.Now; }
        _date = when.ToString("d MMM yyyy");

        // The editor is dark whatever the theme, like the viewer it opens from.
        static SolidColorBrush Of(byte a, byte r, byte g, byte b) { var s = new SolidColorBrush(Color.FromArgb(a, r, g, b)); s.Freeze(); return s; }
        Resources["FgBrush"] = Brushes.White;
        Resources["SubtleBrush"] = Of(0xFF, 0xB4, 0xB8, 0xC2);
        Resources["CircleBrush"] = Of(0xFF, 0x2C, 0x2F, 0x38);
        Resources["TileBrush"] = Of(0xFF, 0x30, 0x33, 0x3D);
        Resources["SkinRowFill"] = Of(0xFF, 0x2C, 0x2F, 0x38);

        var root = new Grid { Background = Of(0xFF, 0x0C, 0x0D, 0x11), ClipToBounds = true };
        if (!Perf.Active) _ambient.Effect = new BlurEffect { Radius = 60 };
        root.Children.Add(_ambient);
        root.Children.Add(new Border { Background = Of(0x9A, 0, 0, 0) });

        var split = new Grid();
        split.ColumnDefinitions.Add(new ColumnDefinition());
        split.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(PanelWide) });
        root.Children.Add(split);

        // Left: the picture, with the crop's frame drawn over it.
        var title = Ui.Text("Edit screenshot", 24, "FgBrush", bold: true);
        title.Margin = new Thickness(36, 28, 0, 0);
        title.VerticalAlignment = VerticalAlignment.Top;
        split.Children.Add(title);
        RenderOptions.SetBitmapScalingMode(_view, BitmapScalingMode.HighQuality);
        _area.Children.Add(_view);
        _area.Children.Add(_over);
        _area.Background = Brushes.Transparent; // takes the finger or the mouse everywhere
        _area.SizeChanged += (_, _) => DrawFrame();
        _area.MouseLeftButtonDown += (_, e) => { _dragging = _tab is "crop" or "logo"; _dragFrom = e.GetPosition(_area); if (_dragging) _area.CaptureMouse(); };
        _area.MouseLeftButtonUp += (_, _) => { _dragging = false; _area.ReleaseMouseCapture(); };
        _area.MouseMove += (_, e) =>
        {
            if (!_dragging) return;
            var now = e.GetPosition(_area);
            MoveBy(now.X - _dragFrom.X, now.Y - _dragFrom.Y);
            _dragFrom = now;
        };
        split.Children.Add(_area);
        _compare = new Border
        {
            Child = new TextBlock { Text = "Original", FontSize = 15, FontWeight = FontWeights.SemiBold, Foreground = Brushes.White },
            Background = Of(0xD0, 0x16, 0x16, 0x1C), CornerRadius = new CornerRadius(14), Padding = new Thickness(14, 6, 14, 7), Margin = new Thickness(0, 28, 28, 0),
            HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top, Visibility = Visibility.Collapsed
        };
        split.Children.Add(_compare);
        _hints.HorizontalAlignment = HorizontalAlignment.Center;
        _hints.VerticalAlignment = VerticalAlignment.Bottom;
        _hints.Margin = new Thickness(0, 0, 0, 24);
        _hints.Opacity = 0.8;
        split.Children.Add(_hints);

        // Right: the sets, and the chosen one's rows.
        var panel = new DockPanel { Margin = new Thickness(18, 22, 18, 18) };
        DockPanel.SetDock(_tabs, Dock.Top);
        panel.Children.Add(_tabs);
        _tabName.Margin = new Thickness(6, 16, 0, 10);
        DockPanel.SetDock(_tabName, Dock.Top);
        panel.Children.Add(_tabName);
        var save = new Button { Style = Ui.StyleOf("AccentButton"), Content = "Save a copy", Margin = new Thickness(0, 12, 0, 0), HorizontalAlignment = HorizontalAlignment.Stretch };
        save.Click += (_, _) => _ = SaveAsync();
        DockPanel.SetDock(save, Dock.Bottom);
        panel.Children.Add(save);
        panel.Children.Add(new ScrollViewer { Content = _rows, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, PanningMode = PanningMode.VerticalOnly, Focusable = false });
        var side = new Border { Background = Of(0xE6, 0x17, 0x19, 0x20), BorderBrush = Of(0x30, 0xFF, 0xFF, 0xFF), BorderThickness = new Thickness(1, 0, 0, 0), Child = panel };
        Grid.SetColumn(side, 1);
        split.Children.Add(side);
        Content = root;
    }

    public override void OnShown()
    {
        BuildTabs();
        BuildRows();
        _ = LoadAsync();
        _ = LoadLogoAsync();
    }

    public override void OnClosed() => _closed = true;

    public override void FocusDefault() => (_rows.Children.OfType<Button>().FirstOrDefault() ?? _rows.FindDescendants<Button>().FirstOrDefault())?.Focus();

    private async Task LoadAsync()
    {
        try
        {
            // Big enough for the screen; the copy that's saved is made from the full picture.
            _source = await Task.Run(() =>
            {
                var full = PhotoEdit.Open(_path);
                double scale = Math.Min(1, 1500.0 / Math.Max(full.PixelWidth, full.PixelHeight));
                if (scale >= 1) return full;
                var small = new WriteableBitmap(new TransformedBitmap(full, new ScaleTransform(scale, scale)));
                small.Freeze();
                return (BitmapSource)small;
            });
        }
        catch (Exception ex)
        {
            await Host.AskAsync("Couldn't open the screenshot", ex.Message, "OK");
            Host.Pop(this);
            return;
        }
        if (_closed) return;
        _ambient.Source = _source;
        Draw();
        if (_tab == "filters") BuildRows(); // the filters' small pictures
    }

    private async Task LoadLogoAsync()
    {
        if (_game == null) _logoNote = "The screenshot's name doesn't match a game in your library, so its logo can't be found.";
        else
        {
            try { _logo = await CaptureViewerScreen.FindLogoAsync(Host, _game); } catch (Exception) { }
            _logoNote = _logo == null ? "No logo was found for " + _game.Name + "." : "";
        }
        if (!_closed && _tab == "logo") BuildRows();
    }

    // ---------------------------------------------------------------- changing something

    /// <summary>One change. Changes of the same kind right after each other (a slider being moved) count as one step back.</summary>
    private void Change(string what, Func<PhotoLook, PhotoLook> how)
    {
        var next = how(_look);
        if (next == _look) return;
        if (what != _lastChange || (DateTime.UtcNow - _lastChangeAt).TotalSeconds > 1.5)
        {
            _before.Add(_look);
            if (_before.Count > 60) _before.RemoveAt(0);
        }
        _lastChange = what;
        _lastChangeAt = DateTime.UtcNow;
        _look = next;
        _changed = true;
        SetOriginal(false);
        foreach (var r in _refresh) r();
        Draw();
    }

    private void Undo()
    {
        if (_before.Count == 0) return;
        _look = _before[^1];
        _before.RemoveAt(_before.Count - 1);
        _lastChange = "";
        if (_before.Count == 0) _changed = false;
        UiSound.Back();
        BuildRows();
        Draw();
    }

    private void SetOriginal(bool on)
    {
        _original = on;
        _compare.Visibility = on ? Visibility.Visible : Visibility.Collapsed;
    }

    /// <summary>Draws the picture again, off this thread; while one is being drawn only the newest choice is kept for after.</summary>
    private async void Draw()
    {
        _again = true;
        if (_drawing || _source == null) return;
        _drawing = true;
        try
        {
            while (_again && !_closed)
            {
                _again = false;
                var (source, look, logo, crop) = (_source, _original ? new PhotoLook() : _look, _logo, _tab == "crop" && !_original);
                _view.Source = await Task.Run(() => PhotoEdit.Render(source, look, logo, _gameName, _date, crop));
                DrawFrame();
            }
        }
        catch (Exception ex) { CrashLog.Write("Screenshot editor", ex); }
        finally { _drawing = false; }
    }

    /// <summary>Where the picture is inside its area.</summary>
    private Rect Shown()
    {
        if (_view.Source is not BitmapSource p || _area.ActualWidth <= 0 || _area.ActualHeight <= 0) return Rect.Empty;
        double k = Math.Min(_area.ActualWidth / p.PixelWidth, _area.ActualHeight / p.PixelHeight), w = p.PixelWidth * k, h = p.PixelHeight * k;
        return new Rect((_area.ActualWidth - w) / 2, (_area.ActualHeight - h) / 2, w, h);
    }

    /// <summary>The crop: what goes is darkened, what stays has a frame with its thirds.</summary>
    private void DrawFrame()
    {
        _over.Children.Clear();
        if (_tab != "crop" || _original || _look.Shape == "full" || Shown() is not { IsEmpty: false } all) return;
        var f = PhotoEdit.Frame(_look, all.Width, all.Height);
        f.Offset(all.X, all.Y);
        _over.Children.Add(new System.Windows.Shapes.Path
        {
            Fill = new SolidColorBrush(Color.FromArgb(0xA8, 0, 0, 0)),
            Data = new CombinedGeometry(GeometryCombineMode.Exclude, new RectangleGeometry(all), new RectangleGeometry(f))
        });
        for (int i = 1; i <= 2; i++)
        {
            var thin = new SolidColorBrush(Color.FromArgb(0x60, 0xFF, 0xFF, 0xFF));
            _over.Children.Add(new Line { X1 = f.X + f.Width * i / 3, X2 = f.X + f.Width * i / 3, Y1 = f.Y, Y2 = f.Bottom, Stroke = thin, StrokeThickness = 1 });
            _over.Children.Add(new Line { Y1 = f.Y + f.Height * i / 3, Y2 = f.Y + f.Height * i / 3, X1 = f.X, X2 = f.Right, Stroke = thin, StrokeThickness = 1 });
        }
        var edge = new Rectangle { Width = f.Width, Height = f.Height, StrokeThickness = 3 };
        edge.SetResourceReference(Shape.StrokeProperty, "AccentBrush");
        Canvas.SetLeft(edge, f.X);
        Canvas.SetTop(edge, f.Y);
        _over.Children.Add(edge);
    }

    /// <summary>Moves the crop's frame or the logo by this much of the screen.</summary>
    private void MoveBy(double dx, double dy)
    {
        var all = Shown();
        if (all.IsEmpty || _original) return;
        if (_tab == "crop" && _look.Shape != "full")
        {
            var f = PhotoEdit.Frame(_look, all.Width, all.Height);
            double roomX = all.Width - f.Width, roomY = all.Height - f.Height;
            Change("move", l => l with { X = roomX < 1 ? l.X : Math.Clamp(l.X + dx / roomX, 0, 1), Y = roomY < 1 ? l.Y : Math.Clamp(l.Y + dy / roomY, 0, 1) });
        }
        else if (_tab == "logo" && _look.Logo && _logo != null)
        {
            double wide = all.Width * (1 - _look.LogoSize / 100.0), tall = all.Height * 0.85;
            Change("logomove", l => l with { LogoX = Math.Clamp(l.LogoX + dx / Math.Max(40, wide), 0, 1), LogoY = Math.Clamp(l.LogoY + dy / Math.Max(40, tall), 0, 1) });
        }
    }

    private void Resize(int step)
    {
        if (_tab == "crop" && _look.Shape != "full")
            Change("size", l => l with { Size = Math.Clamp(l.Size + step, 10, 100), SizeTall = l.Shape == "free" ? Math.Clamp(l.SizeTall + step, 10, 100) : l.SizeTall });
        else if (_tab == "logo" && _look.Logo) Change("logosize", l => l with { LogoSize = Math.Clamp(l.LogoSize + step, 6, 80) });
        else if (_tab == "filters" && _look.Filter != "none") Change("strength", l => l with { Strength = Math.Clamp(l.Strength + step, 0, 100) });
    }

    // ---------------------------------------------------------------- input

    public override bool OnAction(NavAction action)
    {
        switch (action)
        {
            case NavAction.LB: GoTab(-1); return true;
            case NavAction.RB: GoTab(+1); return true;
            case NavAction.LT: Resize(-4); return true;
            case NavAction.RT: Resize(+4); return true;
            case NavAction.X: Undo(); return true;
            case NavAction.Y: SetOriginal(!_original); Draw(); return true;
            case NavAction.Start: _ = SaveAsync(); return true;
            case NavAction.Back: _ = LeaveAsync(); return true;
            case NavAction.Left or NavAction.Right when Keyboard.FocusedElement is Button b && _sliders.TryGetValue(b, out var slide):
                slide(action == NavAction.Right ? 1 : -1);
                return true;
        }
        return false;
    }

    public override bool OnRightStick(double x, double y, bool pressed)
    {
        if (_tab is not ("crop" or "logo")) return false;
        if (x != 0 || y != 0) MoveBy(x * Math.Abs(x) * 9, -y * Math.Abs(y) * 9);
        return true;
    }

    private void GoTab(int by)
    {
        int at = Array.FindIndex(Tabs, t => t.Id == _tab);
        OpenTab(Tabs[(at + by + Tabs.Length) % Tabs.Length].Id);
    }

    private void OpenTab(string id)
    {
        if (_tab == id) return;
        _tab = id;
        UiSound.Page();
        BuildTabs();
        BuildRows(fresh: true);
        Draw(); // the crop is chosen on the whole picture
    }

    private async Task LeaveAsync()
    {
        if (_changed && await Host.AskAsync("Leave without saving?", "The changes to this screenshot are lost. The screenshot itself stays as it is.", "Leave", "Keep editing") != 0) return;
        Host.Pop(this);
    }

    private bool _saving;

    private async Task SaveAsync()
    {
        if (_saving) return;
        if (!_changed) { await Host.AskAsync("Nothing changed yet", "Choose a filter, a crop or something else first.", "OK"); return; }
        int choice = await Host.AskAsync("Save the edited screenshot?", "It's saved as a copy next to the original.", "Save", "Save and share", "Keep editing");
        if (choice is not (0 or 1)) return;
        _saving = true;
        string? file = null, problem = null;
        var (look, logo) = (_look, _logo);
        await Host.RunBusyAsync("Saving your screenshot", async () =>
        {
            try { file = await Task.Run(() => PhotoEdit.SaveCopy(PhotoEdit.Render(PhotoEdit.Open(_path), look, logo, _gameName, _date), _path, CapturesScreen.Folder)); }
            catch (Exception ex) { problem = ex.Message; }
        });
        _saving = false;
        if (file == null) { await Host.AskAsync("Couldn't save the screenshot", problem ?? "Something went wrong.", "OK"); return; }
        var host = Host;
        host.Pop(this);
        _saved?.Invoke(file);
        host.ShowToast("SAVED", "Edited screenshot saved", System.IO.Path.GetFileName(file), "", "success", remember: false);
        if (choice == 1) host.Push(new ShareScreen(file));
    }

    // ---------------------------------------------------------------- the panel

    private void BuildTabs()
    {
        _tabs.Children.Clear();
        foreach (var (id, glyph, name) in Tabs)
        {
            bool here = id == _tab;
            var sign = Ui.Glyph(glyph, 20, here ? "OnAccentBrush" : "FgBrush");
            sign.HorizontalAlignment = HorizontalAlignment.Center;
            sign.VerticalAlignment = VerticalAlignment.Center;
            var face = new Border { Height = 46, CornerRadius = new CornerRadius(14), Child = sign };
            face.SetResourceReference(Border.BackgroundProperty, here ? "AccentBrush" : "CircleBrush");
            var b = new Button { Style = Ui.StyleOf("BareButton"), Content = face, Focusable = false, ToolTip = name };
            b.Click += (_, _) => OpenTab(id);
            _tabs.Children.Add(b);
        }
        _tabName.Text = Tabs.First(t => t.Id == _tab).Name;
        _hints.Template = _tab switch
        {
            "crop" => "Right stick  Move      LT RT  Size      ",
            "logo" => "Right stick  Move      LT RT  Size      ",
            "filters" => "LT RT  Strength      ",
            _ => ""
        } + "LB RB  Tools      {Options}  Compare      {Details}  Undo      Start  Save      {Back}  Back";
    }

    private void BuildRows(bool fresh = false)
    {
        var buttons = _rows.FindDescendants<Button>().ToList();
        int at = fresh ? 0 : Math.Max(0, buttons.FindIndex(b => b.IsKeyboardFocusWithin));
        bool had = buttons.Any(b => b.IsKeyboardFocusWithin) || fresh || buttons.Count == 0;
        _rows.Children.Clear();
        _refresh.Clear();
        _sliders.Clear();
        switch (_tab)
        {
            case "filters": FilterRows(); break;
            case "adjust":
                Slider("Brightness", -100, 100, 5, 0, l => l.Brightness, (l, v) => l with { Brightness = v });
                Slider("Contrast", -100, 100, 5, 0, l => l.Contrast, (l, v) => l with { Contrast = v });
                Slider("Color", -100, 100, 5, 0, l => l.Color, (l, v) => l with { Color = v });
                Slider("Warmth", -100, 100, 5, 0, l => l.Warmth, (l, v) => l with { Warmth = v });
                Slider("Sharpness", 0, 100, 5, 0, l => l.Sharpen, (l, v) => l with { Sharpen = v });
                Slider("Dark corners", 0, 100, 5, 0, l => l.Vignette, (l, v) => l with { Vignette = v });
                Choice("Reset these", "\uE777", () => Change("reset", l => l with { Brightness = 0, Contrast = 0, Color = 0, Warmth = 0, Sharpen = 0, Vignette = 0 }));
                break;
            case "crop":
                Pills(PhotoEdit.Shapes.Select(s => (s.Id, s.Name)), l => l.Shape, id => Change("shape", l => l with { Shape = id, Size = id == "full" ? 100 : l.Shape == "full" && id is "same" or "free" ? 80 : l.Size, SizeTall = id == "free" && l.SizeTall == 100 ? 80 : l.SizeTall }), rebuild: true);
                if (_look.Shape != "full")
                {
                    if (_look.Shape == "free")
                    {
                        Slider("Width", 10, 100, 2, 100, l => l.Size, (l, v) => l with { Size = v }, "%");
                        Slider("Height", 10, 100, 2, 100, l => l.SizeTall, (l, v) => l with { SizeTall = v }, "%");
                    }
                    else Slider("Size", 10, 100, 2, 100, l => l.Size, (l, v) => l with { Size = v }, "%");
                    Slider("Left and right", 0, 100, 2, 50, l => (int)Math.Round(l.X * 100), (l, v) => l with { X = v / 100.0 });
                    Slider("Up and down", 0, 100, 2, 50, l => (int)Math.Round(l.Y * 100), (l, v) => l with { Y = v / 100.0 });
                }
                Choice("Turn it", "\uE7AD", () => Change("turn" + _look.Turn, l => l with { Turn = (l.Turn + 90) % 360 }));
                Choice("Mirror it", "\uE8AB", () => Change("mirror" + _look.Mirror, l => l with { Mirror = !l.Mirror }), () => _look.Mirror);
                break;
            case "logo":
                if (_logo == null) { Note(_logoNote); break; }
                Choice("Show the game's logo", "\uE734", () => { Change("logo" + _look.Logo, l => l with { Logo = !l.Logo }); BuildRows(); }, () => _look.Logo);
                if (!_look.Logo) { Note("Puts the logo of " + _gameName + " on the screenshot, as a watermark."); break; }
                Slider("Size", 6, 80, 2, 22, l => l.LogoSize, (l, v) => l with { LogoSize = v }, "%");
                Slider("Visibility", 10, 100, 5, 100, l => l.LogoSeen, (l, v) => l with { LogoSeen = v }, "%");
                Pills(new[] { ("0,0", "Top left"), ("0.5,0", "Top"), ("1,0", "Top right"), ("0,1", "Bottom left"), ("0.5,1", "Bottom"), ("1,1", "Bottom right"), ("0.5,0.5", "Middle") },
                    l => FormattableString.Invariant($"{l.LogoX:0.##},{l.LogoY:0.##}"), id =>
                    {
                        var p = id.Split(',').Select(v => double.Parse(v, System.Globalization.CultureInfo.InvariantCulture)).ToArray();
                        Change("place" + id, l => l with { LogoX = p[0], LogoY = p[1] });
                    });
                break;
            case "extras":
                Heading("Text");
                Pills(new[] { ("none", "None"), ("game", "Game's name"), ("date", "Date"), ("both", "Both") }, l => l.Words, id => Change("words" + id, l => l with { Words = id }));
                Heading("Border");
                Pills(PhotoEdit.Borders, l => l.Border, id => Change("border" + id, l => l with { Border = id }));
                break;
        }
        foreach (var r in _refresh) r();
        var now = _rows.FindDescendants<Button>().ToList();
        if (!had) return;
        if (now.Count > 0) FocusLater(now[Math.Min(at, now.Count - 1)]);
        else FocusLater(this.FindDescendants<Button>().FirstOrDefault(b => b.Focusable)); // Save
    }

    private void Heading(string text)
    {
        var t = Ui.Text(text, 15, "SubtleBrush", bold: true);
        t.Margin = new Thickness(6, _rows.Children.Count == 0 ? 0 : 14, 0, 6);
        _rows.Children.Add(t);
    }

    private void Note(string text)
    {
        var t = Ui.Text(text, 15, "SubtleBrush");
        t.TextWrapping = TextWrapping.Wrap;
        t.Margin = new Thickness(6, 8, 6, 8);
        _rows.Children.Add(t);
    }

    /// <summary>The filters, each on a small copy of this screenshot.</summary>
    private void FilterRows()
    {
        var wall = new System.Windows.Controls.Primitives.UniformGrid { Columns = 2 };
        BitmapSource? tiny = null;
        if (_source is { } s)
        {
            double k = 300.0 / Math.Max(s.PixelWidth, s.PixelHeight);
            tiny = new WriteableBitmap(new TransformedBitmap(s, new ScaleTransform(k, k)));
            tiny.Freeze();
        }
        foreach (var (id, name) in PhotoEdit.Filters)
        {
            var face = new Border { Width = 138, Height = 78, CornerRadius = new CornerRadius(10), BorderThickness = new Thickness(3) };
            face.SetResourceReference(Border.BackgroundProperty, "TileBrush");
            if (tiny != null) _ = ShowAsync(face, tiny, id);
            var label = Ui.Text(name, 13, "FgBrush");
            label.HorizontalAlignment = HorizontalAlignment.Center;
            label.Margin = new Thickness(0, 5, 0, 0);
            var tile = Ui.Tile(new StackPanel { Children = { face, label } });
            tile.Margin = new Thickness(0, 0, 0, 4);
            tile.Click += (_, _) => Change("filter" + id, l => l with { Filter = id });
            wall.Children.Add(tile);
            _refresh.Add(() =>
            {
                if (_look.Filter == id) face.SetResourceReference(Border.BorderBrushProperty, "AccentBrush");
                else face.BorderBrush = Brushes.Transparent;
            });
        }
        _rows.Children.Add(wall);
        Slider("Strength", 0, 100, 5, 100, l => l.Strength, (l, v) => l with { Strength = v }, "%");

        static async Task ShowAsync(Border face, BitmapSource small, string filter)
        {
            try { face.Background = new ImageBrush(await Task.Run(() => PhotoEdit.Render(small, new PhotoLook { Filter = filter }, null, "", ""))) { Stretch = Stretch.UniformToFill }; }
            catch (Exception) { }
        }
    }

    private Button RowOf(UIElement content)
    {
        var b = new Button { Style = Ui.StyleOf("RowButton"), Content = content, HorizontalContentAlignment = HorizontalAlignment.Stretch, Margin = new Thickness(0, 0, 0, 6), Padding = new Thickness(16, 10, 16, 10) };
        _rows.Children.Add(b);
        return b;
    }

    private void Choice(string label, string glyph, Action click, Func<bool>? on = null)
    {
        var row = new DockPanel();
        var sign = Ui.Glyph(glyph, 18, "FgBrush");
        sign.Margin = new Thickness(0, 0, 12, 0);
        sign.VerticalAlignment = VerticalAlignment.Center;
        row.Children.Add(sign);
        if (on != null)
        {
            var state = Ui.Text("", 15, "AccentBrush", bold: true);
            state.VerticalAlignment = VerticalAlignment.Center;
            DockPanel.SetDock(state, Dock.Right);
            row.Children.Add(state);
            _refresh.Add(() => state.Text = on() ? "On" : "Off");
        }
        var words = Ui.Text(label, 16, "FgBrush");
        words.VerticalAlignment = VerticalAlignment.Center;
        row.Children.Add(words);
        RowOf(row).Click += (_, _) => click();
    }

    /// <summary>A value with its bar: left and right (or a finger on the bar) change it, A puts it back.</summary>
    private void Slider(string label, int least, int most, int step, int usual, Func<PhotoLook, int> read, Func<PhotoLook, int, PhotoLook> write, string unit = "")
    {
        var head = new DockPanel { Margin = new Thickness(0, 0, 0, 8) };
        var value = Ui.Text("", 15, "AccentBrush", bold: true);
        DockPanel.SetDock(value, Dock.Right);
        head.Children.Add(value);
        head.Children.Add(Ui.Text(label, 16, "FgBrush"));
        var track = new Grid { Height = 16, Background = Brushes.Transparent, Cursor = Cursors.Hand };
        var line = new Border { Height = 5, CornerRadius = new CornerRadius(2.5), VerticalAlignment = VerticalAlignment.Center };
        line.SetResourceReference(Border.BackgroundProperty, "TileBrush");
        line.BorderBrush = new SolidColorBrush(Color.FromArgb(0x40, 0xFF, 0xFF, 0xFF));
        line.BorderThickness = new Thickness(1);
        var fill = new Border { Height = 5, CornerRadius = new CornerRadius(2.5), VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Left };
        fill.SetResourceReference(Border.BackgroundProperty, "AccentBrush");
        var knob = new Ellipse { Width = 14, Height = 14, Fill = Brushes.White, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Center };
        track.Children.Add(line);
        track.Children.Add(fill);
        track.Children.Add(knob);
        var b = RowOf(new StackPanel { Children = { head, track } });

        void To(int v) => Change(_tab + label, l => write(l, Math.Clamp(v, least, most)));
        void Place()
        {
            int v = read(_look);
            value.Text = (least < 0 && v > 0 ? "+" : "") + v + unit;
            double w = track.ActualWidth;
            if (w <= 0) return;
            double At(double n) => (n - least) / (most - least) * w;
            double from = At(Math.Clamp(least < 0 ? 0 : least, least, most)), to = At(v);
            fill.Margin = new Thickness(Math.Min(from, to), 0, 0, 0);
            fill.Width = Math.Abs(to - from);
            knob.Margin = new Thickness(Math.Clamp(to - 7, 0, Math.Max(0, w - 14)), 0, 0, 0);
        }
        void Finger(MouseEventArgs e) => To((int)Math.Round((least + e.GetPosition(track).X / Math.Max(1, track.ActualWidth) * (most - least)) / step) * step);
        track.SizeChanged += (_, _) => Place();
        track.PreviewMouseLeftButtonDown += (_, e) => { track.CaptureMouse(); Finger(e); e.Handled = true; };
        track.PreviewMouseMove += (_, e) => { if (track.IsMouseCaptured) Finger(e); };
        track.PreviewMouseLeftButtonUp += (_, e) => { if (!track.IsMouseCaptured) return; track.ReleaseMouseCapture(); e.Handled = true; };
        b.Click += (_, _) => To(usual);
        _sliders[b] = by => { int was = read(_look); To(was + by * step); if (read(_look) != was) UiSound.Move(); };
        _refresh.Add(Place);
    }

    /// <summary>One of several, two in a row.</summary>
    private void Pills(IEnumerable<(string Id, string Name)> all, Func<PhotoLook, string> read, Action<string> pick, bool rebuild = false)
    {
        var wall = new System.Windows.Controls.Primitives.UniformGrid { Columns = 2, Margin = new Thickness(0, 0, 0, 8) };
        foreach (var (id, name) in all)
        {
            var words = Ui.Text(name, 15, "FgBrush");
            words.HorizontalAlignment = HorizontalAlignment.Center;
            var b = new Button { Style = Ui.StyleOf("RowButton"), Content = words, Margin = new Thickness(0, 0, 6, 6), Padding = new Thickness(8, 10, 8, 10), HorizontalContentAlignment = HorizontalAlignment.Center };
            b.Click += (_, _) => { pick(id); if (rebuild) BuildRows(); };
            wall.Children.Add(b);
            _refresh.Add(() =>
            {
                bool here = read(_look) == id;
                words.SetResourceReference(TextBlock.ForegroundProperty, here ? "AccentBrush" : "FgBrush");
                words.FontWeight = here ? FontWeights.Bold : FontWeights.Normal;
            });
        }
        _rows.Children.Add(wall);
    }
}
