using System.Runtime.InteropServices;
using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Threading;
using SquareDeck.Services;
using Ellipse = System.Windows.Shapes.Ellipse;

namespace SquareDeck.Screens;

/// <summary>
/// 9.0.21: SquareDeck's own in-game quick menu, the choice beside the Xbox Game Bar widget (Settings > Controller and
/// Game Bar widget > In-game menu). A window of its own, always on top, that slides in over whatever is in front (a
/// game, a cloud game, the desktop, any app) and slides away again, giving the focus back to it.
///
/// 10.9.7, reworked: a glass panel with the game's art behind its card, a sliding tab bar, cards that glow when chosen,
/// a line under the list that says what the chosen thing does, and button hints that follow it. New on the Game tab:
///   - Suspend (Quick Resume): the game is frozen and its memory freed, to pick up later exactly where it was.
///   - Quick Resume: the suspended games, each a press from resuming (swapping with the one running) or closing.
///   - Pause game: freezes the game only while the menu is open (or every time, from Device > This menu).
///   - Restart game, beside Close game.
/// Choices that can't be undone (close, restart, swap, power) ask for a second press, and B cancels that first.
/// 10.9.8: it vibrates like the rest of SquareDeck (MainWindow.QuickMenuRumble), under the same Controller settings.
///
/// Five tabs (LB / RB), opening on Game: Details (10.9.9: the running game's achievements, store details and your
/// screenshots of it, shown big right in the menu), Game, Performance (live readings, the TDP with the five presets and a per-game profile, the ASUS mode and
/// fans, the frame cap and refresh rate), Settings (volume, brightness, what's playing and your quick tiles) and Device
/// (battery, the lights, connections and the menu's own choices). After them, unless it's turned off, a Spotify tab
/// (QuickMenuWindow.Spotify.cs). It reads and changes everything through the same calls
/// as the Game Bar widget, so both always agree and do exactly the same things.
///
/// Controls: the d-pad (or left stick) moves, left / right also adjust sliders, A chooses, B or the summon buttons go
/// back to the game, X takes a screenshot, Y goes to SquareDeck, LT / RT scroll. Touch, the mouse and the keyboard work
/// too; tapping outside the panel goes back to the game.
/// </summary>
public sealed partial class QuickMenuWindow : Window
{
    private static readonly Color Red = Color.FromRgb(0xE5, 0x48, 0x4D);
    private static readonly Color Green = Color.FromRgb(0x3D, 0xD6, 0x8C);

    // ================================================================ the pieces a tab is made of

    private abstract class Item
    {
        public FrameworkElement View = null!;
        public virtual bool CanFocus => true;
        public virtual void SetFocus(bool on) { }
        public virtual bool Left() => false;
        public virtual bool Right() => false;
        public virtual void Accept() { }
        public virtual void Refresh() { }
        public virtual double FocusX => 0.5;
        public virtual void FocusNear(double x) { }
        /// <summary>What the chosen thing does, shown under the list.</summary>
        public virtual string? Tip => null;
        /// <summary>The button hints while it's chosen (null: the usual ones).</summary>
        public virtual string? Hints => null;
    }

    /// <summary>A heading, a note or a card that can't be chosen.</summary>
    private sealed class Static : Item
    {
        private readonly Action? _refresh;
        public Static(FrameworkElement view, Action? refresh = null) { View = view; _refresh = refresh; }
        public override bool CanFocus => false;
        public override void Refresh() => _refresh?.Invoke();
    }

    private sealed class Cell
    {
        public required Border Box;
        public required TextBlock Glyph, Label, Value;
        public required Border Dot;
        public required ScaleTransform Scale;
        public required Action Run { get; set; }
        public Func<bool?>? On;
        public Func<string?>? Text;
        /// <summary>Why it can't be chosen right now (null when it can): shown instead of running it.</summary>
        public Func<string?>? Blocked;
        public Func<string?>? Confirm;
        public string? Tip;
        public bool Danger, Primary, Bar;
        public double Weight = 1;
        public string BaseLabel = "";
        /// <summary>For a card whose icon and name say which of two modes is on: read each time it's drawn.</summary>
        public Func<(string Glyph, string Label)>? Face;
        public bool WasFocused;
    }

    /// <summary>One or more cards side by side; left and right move between them.</summary>
    private sealed class CellRow : Item
    {
        private readonly QuickMenuWindow _menu;
        public readonly List<Cell> Cells = new();
        private int _col;
        private bool _focused;

        public CellRow(QuickMenuWindow menu, IEnumerable<Cell> cells, double height, int columns = 0)
        {
            _menu = menu;
            Cells.AddRange(cells);
            var grid = new Grid { Margin = new Thickness(0, 0, 0, 10) };
            for (int i = 0; i < Cells.Count; i++)
            {
                var c = Cells[i];
                grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(c.Weight, GridUnitType.Star) });
                c.Box.Height = height;
                c.Box.Margin = new Thickness(i == 0 ? 0 : 5, 0, i == Cells.Count - 1 ? 0 : 5, 0);
                Grid.SetColumn(c.Box, i);
                int index = i;
                c.Box.MouseLeftButtonUp += (_, e) => { e.Handled = true; _menu.FocusItem(this); _col = index; Paint(); _menu.ShowTip(); Accept(); };
                grid.Children.Add(c.Box);
            }
            // A short last row keeps its cards the width of the rows above.
            for (int i = Cells.Count; i < columns; i++)
                grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            if (columns > Cells.Count && Cells.Count > 0) Cells[^1].Box.Margin = new Thickness(Cells.Count == 1 ? 0 : 5, 0, 5, 0);
            View = grid;
            Paint();
        }

        private Cell Chosen => Cells[Math.Clamp(_col, 0, Cells.Count - 1)];

        public override void SetFocus(bool on) { _focused = on; Paint(); }
        public override bool Left() { if (_col == 0) return false; _col--; _menu.Disarm(); Paint(); return true; }
        public override bool Right() { if (_col >= Cells.Count - 1) return false; _col++; _menu.Disarm(); Paint(); return true; }
        public override double FocusX => Cells.Count <= 1 ? 0.5 : (_col + 0.5) / Cells.Count;
        public override void FocusNear(double x) { _col = Math.Clamp((int)(x * Cells.Count), 0, Cells.Count - 1); Paint(); }
        public override string? Tip => Chosen.Blocked?.Invoke() ?? Chosen.Tip;
        public override string? Hints => ReferenceEquals(_menu._armed, Chosen) ? "{Select}  Confirm      {Back}  Cancel" : null;

        public override void Accept()
        {
            var c = Chosen;
            if (c.Blocked?.Invoke() is { } why)
            {
                Sound(UiSound.Error);
                _menu.ShowNote(why);
                return;
            }
            if (c.Confirm?.Invoke() is { } ask && !ReferenceEquals(_menu._armed, c))
            {
                _menu.Arm(c, ask);
                return;
            }
            _menu.Disarm();
            Sound(UiSound.Select); _menu._host.QuickMenuRumble("select");
            c.Run();
        }

        public override void Refresh() => Paint();

        public void Paint()
        {
            for (int i = 0; i < Cells.Count; i++)
            {
                var c = Cells[i];
                if (c.Face?.Invoke() is { } face)
                {
                    c.Glyph.Text = face.Glyph;
                    c.BaseLabel = face.Label;
                }
                bool on = c.On?.Invoke() == true;
                bool focus = _focused && i == _col;
                bool armed = ReferenceEquals(_menu._armed, c);
                bool blocked = c.Blocked?.Invoke() != null;
                var accent = c.Danger ? Red : _menu._accent;
                Color back = c.Primary ? (focus ? Lighten(_menu._accent, 0.12) : _menu._accent)
                    : armed ? Color.FromArgb(0x70, Red.R, Red.G, Red.B)
                    : on ? Color.FromArgb(focus ? (byte)0x55 : (byte)0x3A, accent.R, accent.G, accent.B)
                    : focus ? _menu._cardHi : _menu._card;
                c.Box.Background = Solid(back);
                c.Box.BorderBrush = Solid(focus ? (armed ? Red : c.Primary ? _menu._text : accent) : c.Primary ? Colors.Transparent : _menu._line);
                c.Box.BorderThickness = new Thickness(focus ? 2 : 1);
                var glow = !focus ? null : armed || c.Danger ? _menu._glowRed : _menu._glow;
                if (!ReferenceEquals(c.Box.Effect, glow)) c.Box.Effect = glow;
                c.Box.Opacity = blocked ? 0.5 : 1;
                var ink = c.Primary ? _menu._bg : _menu._text;
                c.Glyph.Foreground = Solid(c.Primary ? _menu._bg : on || focus ? accent : _menu._subtle);
                c.Label.Foreground = Solid(ink);
                c.Value.Foreground = Solid(c.Primary ? Color.FromArgb(0xC0, _menu._bg.R, _menu._bg.G, _menu._bg.B) : _menu._subtle);
                c.Label.Text = armed ? _menu._armedText ?? c.BaseLabel : c.BaseLabel;
                string? value = c.Text?.Invoke() ?? (c.On == null || !c.Bar ? null : c.On() switch { true => "On", false => "Off", _ => null });
                c.Value.Text = value ?? "";
                c.Value.Visibility = string.IsNullOrEmpty(value) ? Visibility.Collapsed : Visibility.Visible;
                // A toggle's light in the corner.
                c.Dot.Visibility = c.On?.Invoke() is bool ? Visibility.Visible : Visibility.Collapsed;
                c.Dot.Background = Solid(on ? accent : _menu._off);
                if (focus != c.WasFocused)
                {
                    c.WasFocused = focus;
                    double to = focus ? 1.03 : 1;
                    if (Theme.ReduceMotion) { c.Scale.ScaleX = c.Scale.ScaleY = to; }
                    else
                    {
                        var grow = new DoubleAnimation(to, TimeSpan.FromMilliseconds(140)) { EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseOut } };
                        c.Scale.BeginAnimation(ScaleTransform.ScaleXProperty, grow);
                        c.Scale.BeginAnimation(ScaleTransform.ScaleYProperty, grow);
                    }
                }
            }
        }
    }

    /// <summary>A slider: left and right change it, A does the slider's own extra (mute, for the volume).</summary>
    private sealed class SliderRow : Item
    {
        private readonly QuickMenuWindow _menu;
        private readonly Func<int?> _get;
        private readonly Action<int> _set;
        private readonly Func<int, string> _label;
        private readonly int _min, _max, _step;
        private readonly Action? _accept;
        private readonly string? _acceptName, _tip;
        private readonly Border _box, _fill, _track, _valuePill;
        private readonly Ellipse _thumb;
        private readonly TextBlock _value, _glyph, _title;
        private bool _focused;
        private int? _pending;
        private DateTime _pendingAt;
        private readonly Func<int, string>? _icon; // the icon for a value (the speaker's waves)
        private readonly SunIcon? _sun;            // or a sun with more rays the higher it is

        public SliderRow(QuickMenuWindow menu, string glyph, string name, int min, int max, int step, Func<int?> get, Action<int> set, Func<int, string> label,
            Action? accept = null, string? acceptName = null, string? tip = null, Func<int, string>? icon = null, bool sun = false)
        {
            _icon = icon;
            _menu = menu; _get = get; _set = set; _label = label; _min = min; _max = Math.Max(min + 1, max); _step = step;
            _accept = accept; _acceptName = acceptName; _tip = tip;
            _glyph = Glyph(glyph, 20);
            _glyph.Margin = new Thickness(0, 0, 12, 0);
            _title = Label(name, 16, bold: true);
            _value = Label("", 14, bold: true);
            _valuePill = new Border { Child = _value, CornerRadius = new CornerRadius(10), Padding = new Thickness(10, 3, 10, 4), HorizontalAlignment = HorizontalAlignment.Right };
            var top = new Grid();
            var left = new StackPanel { Orientation = Orientation.Horizontal };
            if (sun) left.Children.Add(_sun = new SunIcon(24) { Margin = new Thickness(-2, 0, 10, 0) });
            else left.Children.Add(_glyph);
            left.Children.Add(_title);
            top.Children.Add(left);
            top.Children.Add(_valuePill);
            _track = new Border { Height = 10, CornerRadius = new CornerRadius(5) };
            _fill = new Border { Height = 10, CornerRadius = new CornerRadius(5), HorizontalAlignment = HorizontalAlignment.Left, Width = 0 };
            _thumb = new Ellipse { Width = 20, Height = 20, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Center, Effect = new DropShadowEffect { BlurRadius = 8, ShadowDepth = 1, Opacity = 0.4 } };
            var bar = new Grid { Height = 22, Margin = new Thickness(0, 12, 0, 0) };
            bar.Children.Add(_track);
            bar.Children.Add(_fill);
            bar.Children.Add(_thumb);
            var stack = new StackPanel();
            stack.Children.Add(top);
            stack.Children.Add(bar);
            _box = new Border { Child = stack, CornerRadius = new CornerRadius(18), Padding = new Thickness(18, 14, 18, 14), Margin = new Thickness(0, 0, 0, 10), BorderThickness = new Thickness(1), Cursor = Cursors.Hand };
            void At(MouseEventArgs e)
            {
                double w = _track.ActualWidth;
                if (w <= 0) return;
                double x = e.GetPosition(_track).X / w;
                Commit((int)Math.Round(_min + Math.Clamp(x, 0, 1) * (_max - _min)));
            }
            _box.MouseLeftButtonDown += (_, e) => { e.Handled = true; _menu.FocusItem(this); _box.CaptureMouse(); At(e); };
            _box.MouseMove += (_, e) => { if (_box.IsMouseCaptured) At(e); };
            _box.MouseLeftButtonUp += (_, e) => { e.Handled = true; _box.ReleaseMouseCapture(); };
            _track.SizeChanged += (_, _) => Paint();
            View = _box;
            Paint();
        }

        private int Current => _pending is int p && DateTime.Now - _pendingAt < TimeSpan.FromSeconds(2) ? p : _get() ?? _min;

        private void Commit(int value)
        {
            value = Math.Clamp(value, _min, _max);
            if (value == Current && _pending != null) return;
            _pending = value;
            _pendingAt = DateTime.Now;
            _set(value);
            Sound(UiSound.Move); _menu._host.QuickMenuRumble("slider");
            Paint();
        }

        public override void SetFocus(bool on) { _focused = on; Paint(); }
        public override bool Left() { Commit(Current - _step); return true; }
        public override bool Right() { Commit(Current + _step); return true; }
        public override void Accept() { if (_accept != null) { Sound(UiSound.Select); _menu._host.QuickMenuRumble("select"); _accept(); } }
        public override void Refresh() => Paint();
        public override string? Tip => _tip;
        public override string? Hints => _acceptName != null ? $"◀▶  Adjust      {{Select}}  {_acceptName}      {{Back}}  Resume" : "◀▶  Adjust      {Back}  Resume";

        private void Paint()
        {
            int v = Current;
            _value.Text = _label(v);
            _box.Background = Solid(_focused ? _menu._cardHi : _menu._card);
            _box.BorderBrush = Solid(_focused ? _menu._accent : _menu._line);
            _box.BorderThickness = new Thickness(_focused ? 2 : 1);
            var glow = _focused ? _menu._glow : null;
            if (!ReferenceEquals(_box.Effect, glow)) _box.Effect = glow;
            _track.Background = Solid(_menu._off);
            _fill.Background = Solid(_menu._accent);
            _thumb.Fill = Solid(_focused ? _menu._text : Lighten(_menu._accent, 0.25));
            _valuePill.Background = Solid(_focused ? Color.FromArgb(0x40, _menu._accent.R, _menu._accent.G, _menu._accent.B) : _menu._off);
            _value.Foreground = Solid(_menu._text);
            _title.Foreground = Solid(_menu._text);
            double w = _track.ActualWidth;
            double part = (v - _min) / (double)(_max - _min);
            _fill.Width = w <= 0 ? 0 : Math.Max(10, w * part);
            _thumb.Margin = new Thickness(w <= 0 ? 0 : Math.Clamp(w * part - 10, 0, Math.Max(0, w - 20)), 0, 0, 0);
            _glyph.Foreground = Solid(_focused ? _menu._accent : _menu._subtle);
            if (_icon != null) _glyph.Text = _icon(v);
            _sun?.Show(part, Solid(_focused ? _menu._accent : _menu._subtle));
        }
    }

    // ================================================================ the window

    private readonly MainWindow _host;
    private readonly Grid _root = new();
    private readonly Border _scrim = new();
    private readonly Border _panel = new() { ClipToBounds = true };
    private readonly Border _shadow = new() { IsHitTestVisible = false };
    private readonly TranslateTransform _slide = new();
    private readonly StackPanel _items = new() { Margin = new Thickness(24, 4, 24, 24) };
    private readonly ScrollViewer _scroll;
    private readonly Grid _tabTrack = new();
    private readonly Grid _tabCells = new();
    private readonly Border _tabPill = new() { CornerRadius = new CornerRadius(16), HorizontalAlignment = HorizontalAlignment.Left };
    private readonly TranslateTransform _tabSlide = new();
    private readonly TextBlock _clock = Label("", 28, bold: true);
    private readonly TextBlock _date = Label("", 14);
    private readonly TextBlock _battery = Label("", 14, bold: true);
    private readonly TextBlock _batteryGlyph = Glyph("\uE83F", 18);
    private readonly TextBlock _wifiGlyph = Glyph("\uE701", 17);
    private readonly ContentControl _batteryFace = new() { Focusable = false, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 7, 0), Visibility = Visibility.Collapsed };
    private (string, int, bool) _batteryDrawn;
    private readonly TextBlock _phones = Label("", 14, bold: true), _phonesGlyph = Glyph("\uE7F6", 16);
    private readonly Border _phonesPill = new() { CornerRadius = new CornerRadius(14), Padding = new Thickness(10, 5, 12, 6), Margin = new Thickness(0, 0, 8, 0), Visibility = Visibility.Collapsed };
    private readonly Border _batteryPill = new() { CornerRadius = new CornerRadius(14), Padding = new Thickness(10, 5, 12, 6) };
    private readonly Border _closeButton = new() { Width = 38, Height = 38, CornerRadius = new CornerRadius(19), Margin = new Thickness(10, 0, 0, 0), Cursor = Cursors.Hand };
    private readonly TextBlock _tip = Label("", 13);
    private readonly HintBar _hints = new("");
    private readonly Border _footer = new() { BorderThickness = new Thickness(0, 1, 0, 0), Padding = new Thickness(24, 10, 24, 16) };
    private readonly TextBlock _note = Label("", 15, bold: true);
    private readonly Border _noteBox = new() { CornerRadius = new CornerRadius(18), Padding = new Thickness(18, 8, 18, 9), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(24, 0, 24, 112), Opacity = 0, IsHitTestVisible = false };
    private readonly DispatcherTimer _tick = new() { Interval = TimeSpan.FromSeconds(1) };
    private readonly DispatcherTimer _disarm = new() { Interval = TimeSpan.FromSeconds(4) };
    private readonly List<Item> _list = new();
    private readonly List<(int Id, string Key, string Name, string Glyph)> _tabs = new(); // the ones shown, in order (SetTabs)
    private const int GameTab = 1;
    private int _tab = GameTab, _focus = -1; // _tab is the tab's number in QuickMenuTabs, wherever it stands
    private int TabAt => Math.Max(0, _tabs.FindIndex(t => t.Id == _tab));
    private JsonObject _state = new();
    private string _shape = "";
    private IntPtr _previous;
    private DateTime _openedAt;
    private bool _closing;
    private Cell? _armed;
    private string? _armedText;
    private Color _accent, _card, _cardHi, _line, _text, _subtle, _off, _bg;
    private DropShadowEffect? _glow, _glowRed;
    private string? _shownTip, _shownHints;
    private readonly CpuMeter _cpu = new();
    private readonly GpuMeter _gpu = new();

    public bool IsOpen { get; private set; }

    public QuickMenuWindow(MainWindow host)
    {
        _host = host;
        WindowStyle = WindowStyle.None;
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        ResizeMode = ResizeMode.NoResize;
        ShowInTaskbar = false;
        Topmost = true;
        ShowActivated = true;
        Title = "SquareDeck quick menu";
        FontFamily = host.FontFamily;

        _scrim.MouseLeftButtonUp += (_, _) => CloseMenu();
        _root.Children.Add(_scrim);

        _scroll = new ScrollViewer { Content = _items, VerticalScrollBarVisibility = ScrollBarVisibility.Hidden, PanningMode = PanningMode.VerticalOnly, Focusable = false };
        var layout = new Grid();
        layout.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        layout.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        layout.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        layout.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

        // Top: the time, then the connection, the battery and a close button for touch.
        var header = new Grid { Margin = new Thickness(26, 22, 22, 12) };
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var time = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        time.Children.Add(_clock);
        time.Children.Add(_date);
        header.Children.Add(time);
        var status = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        _wifiGlyph.Margin = new Thickness(0, 0, 12, 0);
        status.Children.Add(_wifiGlyph);
        var batteryRow = new StackPanel { Orientation = Orientation.Horizontal };
        _batteryGlyph.Margin = new Thickness(0, 0, 6, 0);
        batteryRow.Children.Add(_batteryGlyph);
        batteryRow.Children.Add(_battery);
        batteryRow.Children.Insert(1, _batteryFace);
        _batteryPill.Child = batteryRow;
        var phonesRow = new StackPanel { Orientation = Orientation.Horizontal };
        _phonesGlyph.Margin = new Thickness(0, 0, 6, 0);
        phonesRow.Children.Add(_phonesGlyph);
        phonesRow.Children.Add(_phones);
        _phonesPill.Child = phonesRow;
        status.Children.Add(_phonesPill);
        status.Children.Add(_batteryPill);
        _closeButton.Child = new TextBlock { Text = "\uE711", FontFamily = IconFont, FontSize = 14, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        _closeButton.ToolTip = "Back to the game";
        _closeButton.MouseLeftButtonUp += (_, e) => { e.Handled = true; CloseMenu(); };
        status.Children.Add(_closeButton);
        Grid.SetColumn(status, 1);
        header.Children.Add(status);
        Grid.SetRow(header, 0);
        layout.Children.Add(header);

        // The tabs: a track with a pill that slides to the one chosen, LB and RB either side.
        var tabs = new Grid { Margin = new Thickness(18, 2, 18, 12) };
        tabs.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        tabs.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        tabs.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var lb = new HintBar("LB") { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 8, 0) };
        var rb = new HintBar("RB") { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 0, 0, 0) };
        var trackBox = new Border { CornerRadius = new CornerRadius(20), Padding = new Thickness(4), Child = _tabTrack };
        _tabPill.RenderTransform = _tabSlide;
        _tabTrack.Children.Add(_tabPill);
        _tabTrack.Children.Add(_tabCells);
        _tabTrack.SizeChanged += (_, _) => PlaceTabPill(animate: false);
        Grid.SetColumn(lb, 0);
        Grid.SetColumn(trackBox, 1);
        Grid.SetColumn(rb, 2);
        tabs.Children.Add(lb);
        tabs.Children.Add(trackBox);
        tabs.Children.Add(rb);
        Grid.SetRow(tabs, 1);
        layout.Children.Add(tabs);

        Grid.SetRow(_scroll, 2);
        layout.Children.Add(_scroll);

        // Bottom: what the chosen thing does, and the buttons.
        var foot = new StackPanel();
        _tip.TextWrapping = TextWrapping.Wrap;
        _tip.MinHeight = 34;
        _tip.Margin = new Thickness(2, 0, 2, 8);
        foot.Children.Add(_tip);
        _hints.HorizontalAlignment = HorizontalAlignment.Center;
        foot.Children.Add(_hints);
        _footer.Child = foot;
        Grid.SetRow(_footer, 3);
        layout.Children.Add(_footer);

        var inner = new Grid();
        inner.Children.Add(layout);
        _noteBox.Child = _note;
        _note.TextWrapping = TextWrapping.Wrap;
        _note.TextAlignment = TextAlignment.Center;
        inner.Children.Add(BuildPreview());
        inner.Children.Add(_noteBox);
        _panel.Child = inner;
        _panel.RenderTransform = _slide;
        _panel.MouseLeftButtonUp += (_, e) => e.Handled = true; // taps on the panel don't fall through to the scrim
        _shadow.RenderTransform = _slide;
        _root.Children.Add(_shadow);
        _root.Children.Add(_companion); // over the game, beside the panel
        _root.Children.Add(_panel);
        Content = _root;
        _trackBox = trackBox;

        _tick.Tick += (_, _) => RefreshState();
        _disarm.Tick += (_, _) => Disarm();
        SourceInitialized += (_, _) => SetToolWindow();
        WidgetBridge.Noted += text => Dispatcher.BeginInvoke(() => ShowNote(text));
        KeyDown += OnKey;
    }

    private readonly Border _trackBox;
    private readonly QuickMenuCompanion _companion = new();

    /// <summary>What the companion knows: the game, how long, the battery, paused or not, and music.</summary>
    private QuickMenuCompanion.Moment CompanionMoment() => new(Str("game.name") ?? "", Int("game.minutes"), Int("battery"), Bool("plugged") == true,
        _host.QuickMenuPaused, Bool("media.playing") == true, DateTime.Now.Hour);

    // ---------------------------------------------------------------- opening and closing

    /// <summary>Opens on the tab chosen in Settings (Game, another one, or the one it was left on), or on <paramref name="tab"/>.</summary>
    public void OpenMenu(int? tab = null)
    {
        if (IsOpen && !_closing) return;
        _closing = false;
        SetTabs();
        _tab = tab ?? QuickMenuTabs.Start(_host.Settings);
        if (_tabs.All(t => t.Id != _tab)) _tab = GameTab;
        _soundsOn = _host.Settings.QuickMenuSounds;
        HidePreview();
        _previous = WindowActivator.Foreground();
        _openedAt = DateTime.Now;
        Colorize();
        // The screen the game is on, whole.
        var area = ScreenOf(_previous);
        Left = area.Left; Top = area.Top; Width = area.Width; Height = area.Height;
        double width = Math.Min(600, Math.Max(440, area.Width * 0.42));
        _panel.Width = width;
        _shadow.Width = width;
        bool right = _host.Settings.QuickMenuSide == "right";
        _panel.HorizontalAlignment = right ? HorizontalAlignment.Right : HorizontalAlignment.Left;
        _shadow.HorizontalAlignment = _panel.HorizontalAlignment;
        _panel.CornerRadius = right ? new CornerRadius(28, 0, 0, 28) : new CornerRadius(0, 28, 28, 0);
        _shadow.CornerRadius = _panel.CornerRadius;
        _panel.BorderThickness = right ? new Thickness(1, 0, 0, 0) : new Thickness(0, 0, 1, 0);
        _state = SafeState();
        _shape = "";
        BuildTab(keepFocus: false);
        RefreshClock();
        bool takes = _host.Settings.QuickMenuFocus;
        SetNoActivate(!takes);
        RecordingOverlay.KeepOut(this, Recording);
        ShowActivated = takes;
        if (!IsVisible) Show();
        if (takes) WindowActivator.ShowOnTop(this); else WindowActivator.KeepOnTop(this);
        IsOpen = true;
        _gpu.Restart();
        _tick.Start();
        PlaceTabPill(animate: false);
        // Slides in from its side with a little settle; the scrim fades in behind.
        double from = right ? width : -width;
        if (Theme.ReduceMotion) { _slide.BeginAnimation(TranslateTransform.XProperty, null); _slide.X = 0; _scrim.Opacity = 1; }
        else
        {
            _slide.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(from, 0, TimeSpan.FromMilliseconds(340)) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } });
            _scrim.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(240)));
        }
        if (Node("game") != null) _companion.Arrive(CompanionMoment(), width, right, _card, _line, _text);
        else _companion.Visibility = Visibility.Collapsed; // it's there for the game
        Sound(UiSound.Select); _host.QuickMenuRumble("select");
        // Paused every time the menu opens (Device > This menu), when the game allows it.
        // Taking the focus isn't enough for every game: many read the controller whether they're in front or not. Held still
        // while the menu is open, they can't react to it, so this is on from the start (it can be turned off there).
        if (!_host.Settings.QuickMenuPauseSet)
        {
            _host.Settings.QuickMenuPauseSet = true;
            _host.Settings.QuickMenuPause = true;
            _host.Settings.Save();
        }
        if (_host.Settings.QuickMenuPause && takes) _ = PauseAsync(quiet: true);
    }

    /// <summary>Slides away; the game (or whatever was in front) gets the focus back unless <paramref name="restore"/> is false.</summary>
    public void CloseMenu(bool restore = true, Action? after = null)
    {
        if (!IsOpen || _closing) return;
        _closing = true;
        _tick.Stop();
        string left = QuickMenuTabs.All.First(t => t.Id == _tab).Key;
        if (_host.Settings.QuickMenuLastTab != left) { _host.Settings.QuickMenuLastTab = left; _host.Settings.Save(); }
        _companion.Leave();
        HidePreview();
        Disarm();
        _host.QuickMenuUnpause(); // a paused game carries on as the menu slides away
        void Done()
        {
            if (!_closing) return;
            _closing = false;
            IsOpen = false;
            Hide();
            if (restore && _host.Settings.QuickMenuFocus && _previous != IntPtr.Zero) WindowActivator.Focus(_previous);
            after?.Invoke();
        }
        if (Theme.ReduceMotion) { Done(); return; }
        bool right = _host.Settings.QuickMenuSide == "right";
        var slide = new DoubleAnimation(0, right ? _panel.Width : -_panel.Width, TimeSpan.FromMilliseconds(200)) { EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseIn } };
        slide.Completed += (_, _) => Done();
        _slide.BeginAnimation(TranslateTransform.XProperty, slide);
        _scrim.BeginAnimation(OpacityProperty, new DoubleAnimation(1, 0, TimeSpan.FromMilliseconds(200)));
        Sound(UiSound.Back);
    }

    /// <summary>Closes the menu, then does something once it's out of the way (a screenshot shouldn't show the menu).</summary>
    private void Then(Action what, int delayMs = 250, bool restore = true) =>
        CloseMenu(restore, () => Dispatcher.BeginInvoke(async () => { await Task.Delay(delayMs); what(); }));

    /// <summary>
    /// Like <see cref="Then"/>, for SquareDeck's own work that brings it forward (close, suspend, resume, restart).
    /// 11.0.0: SquareDeck is asked to come forward first, while the menu still has the focus (Windows refuses a window in
    /// the background that asks after the game is back in front), then the menu slides away over it.
    /// </summary>
    private void ThenHost(Func<Task> what)
    {
        if (!IsOpen || _closing) return;
        _ = what();
        CloseMenu(restore: false);
    }

    // ---------------------------------------------------------------- input

    /// <summary>A controller button (from SquareDeck's controller loop while the menu is open).</summary>
    public void OnAction(NavAction action)
    {
        if (!IsOpen || _closing) return;
        if (DateTime.Now - _openedAt < TimeSpan.FromMilliseconds(250)) return; // the buttons that opened it don't count
        if (_previewAt >= 0) { PreviewAction(action); return; }
        switch (action)
        {
            case NavAction.Up: Move(-1); break;
            case NavAction.Down: Move(1); break;
            case NavAction.Left: Current?.Left(); ShowTip(); break;
            case NavAction.Right: Current?.Right(); ShowTip(); break;
            case NavAction.Accept: Current?.Accept(); ShowTip(); break;
            case NavAction.LB: SwitchTab(-1); break;
            case NavAction.RB: SwitchTab(1); break;
            case NavAction.X: Then(() => _host.QuickMenuAction("screenshot"), 350); break;
            case NavAction.Y: Then(() => _host.QuickMenuAction("home"), 120, restore: false); break;
            case NavAction.LT: _scroll.ScrollToVerticalOffset(_scroll.VerticalOffset - 240); break;
            case NavAction.RT: _scroll.ScrollToVerticalOffset(_scroll.VerticalOffset + 240); break;
            case NavAction.Back when _armed != null: Disarm(); Sound(UiSound.Back); _host.QuickMenuRumble("back"); break; // B first cancels a "press again"
            case NavAction.Back when SpBack(): break; // out of an open playlist first
            case NavAction.Back or NavAction.Start or NavAction.View: _host.QuickMenuRumble("back"); CloseMenu(); break;
        }
    }

    private void OnKey(object sender, KeyEventArgs e)
    {
        NavAction? action = e.Key switch
        {
            Key.Up => NavAction.Up, Key.Down => NavAction.Down, Key.Left => NavAction.Left, Key.Right => NavAction.Right,
            Key.Enter or Key.Space => NavAction.Accept, Key.Escape or Key.Back => NavAction.Back,
            Key.PageUp or Key.Q => NavAction.LB, Key.PageDown or Key.E => NavAction.RB, _ => null,
        };
        if (action == null) return;
        e.Handled = true;
        OnAction(action.Value);
    }

    private Item? Current => _focus >= 0 && _focus < _list.Count ? _list[_focus] : null;

    private void Move(int delta)
    {
        if (_list.Count == 0) return;
        double x = Current?.FocusX ?? 0.5;
        int i = _focus;
        do { i += delta; } while (i >= 0 && i < _list.Count && !_list[i].CanFocus);
        if (i < 0 || i >= _list.Count) { if (delta < 0) _scroll.ScrollToTop(); else _scroll.ScrollToBottom(); return; }
        SetFocusIndex(i, x);
        Sound(UiSound.Move); _host.QuickMenuRumble("move");
    }

    private void SetFocusIndex(int index, double x = -1)
    {
        Disarm();
        Current?.SetFocus(false);
        _focus = index;
        if (Current is not { } item) return;
        if (x >= 0) item.FocusNear(x);
        item.SetFocus(true);
        item.View.BringIntoView(new Rect(0, -70, item.View.ActualWidth, item.View.ActualHeight + 140));
        ShowTip();
    }

    private void FocusItem(Item item)
    {
        int i = _list.IndexOf(item);
        if (i >= 0 && i != _focus) SetFocusIndex(i);
    }

    private void SwitchTab(int delta)
    {
        _tab = _tabs[((TabAt + delta) % _tabs.Count + _tabs.Count) % _tabs.Count].Id;
        Sound(UiSound.Page); _host.QuickMenuRumble("tab");
        _shape = "";
        BuildTab(keepFocus: false);
        _scroll.ScrollToTop();
        PlaceTabPill(animate: true);
        _companion.Notice();
        // The new tab's cards ease in.
        if (!Theme.ReduceMotion)
        {
            var shift = new TranslateTransform(delta > 0 ? 24 : -24, 0);
            _items.RenderTransform = shift;
            shift.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(0, TimeSpan.FromMilliseconds(220)) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } });
            _items.BeginAnimation(OpacityProperty, new DoubleAnimation(0.2, 1, TimeSpan.FromMilliseconds(200)));
        }
    }

    private void Arm(Cell cell, string text)
    {
        _armed = cell;
        _armedText = text;
        _disarm.Stop();
        _disarm.Start();
        Sound(UiSound.Move); _host.QuickMenuRumble("confirm");
        foreach (var row in _list.OfType<CellRow>()) row.Paint();
        ShowTip();
    }

    private void Disarm()
    {
        _disarm.Stop();
        if (_armed == null) return;
        _armed = null;
        _armedText = null;
        foreach (var row in _list.OfType<CellRow>()) row.Paint();
        ShowTip();
    }

    /// <summary>The line under the list and the button hints follow what's chosen.</summary>
    private void ShowTip()
    {
        var item = Current;
        string tip = item?.Tip ?? "";
        string hints = item?.Hints ?? "{Select}  Choose      {Details}  Screenshot      {Options}  SquareDeck      {Back}  " + (Node("game") != null ? "Resume" : "Close");
        if (tip != _shownTip) { _shownTip = tip; _tip.Text = tip; }
        if (hints != _shownHints) { _shownHints = hints; _hints.Template = hints; }
    }

    // ---------------------------------------------------------------- state

    private JsonObject SafeState()
    {
        try { return _host.QuickMenuState(); } catch (Exception) { return new JsonObject(); }
    }

    private void RefreshState()
    {
        if (!IsOpen) return;
        // The game took the focus back by itself (some do a moment later): the menu keeps it while it's open.
        // (Not while it's paused: a window that can't answer shouldn't be asked for anything, and it can't hear the controller.)
        if (!_closing && _host.Settings.QuickMenuFocus && !_host.QuickMenuPaused && !WindowActivator.IsInFront(this)) WindowActivator.ShowOnTop(this);
        _state = SafeState();
        _cpu.Sample();
        RefreshClock();
        _companion.Refresh(CompanionMoment());
        SpTick();
        // Something appeared or went (a game, music, a suspended game, a slider): the tab is laid out again, on the same spot.
        if (Shape() != _shape) { BuildTab(keepFocus: true); return; }
        foreach (var item in _list) item.Refresh();
        ShowTip();
    }

    private void RefreshClock()
    {
        _clock.Text = DateTime.Now.ToString("t");
        _date.Text = DateTime.Now.ToString("dddd, MMMM d");
        int? pct = Int("battery");
        bool plugged = Bool("plugged") == true;
        _battery.Text = pct is int p ? p + "%" : "";
        _batteryPill.Visibility = pct is int ? Visibility.Visible : Visibility.Collapsed;
        _batteryPill.ToolTip = Int("left") is int left ? (plugged ? $"Full in {left / 60} h {left % 60:00} min" : $"About {left / 60} h {left % 60:00} min left") : null;
        _batteryGlyph.Text = plugged ? "\uE83E" : pct is int b ? b switch { < 10 => "\uE850", < 30 => "\uE852", < 60 => "\uE855", < 90 => "\uE858", _ => "\uE83F" } : "\uE83F";
        var low = pct is < 20 && !plugged;
        _batteryGlyph.Foreground = Solid(low ? Red : plugged ? Green : _text);
        _batteryPill.Background = Solid(low ? Color.FromArgb(0x40, Red.R, Red.G, Red.B) : _card);
        // The battery look chosen in Settings (Top bar), here too.
        string style = _host.Settings.BatteryIcon;
        bool drawn = pct is int && style != "classic" && BatteryFace.Styles.Any(f => f.Id == style);
        _batteryGlyph.Visibility = drawn ? Visibility.Collapsed : Visibility.Visible;
        _batteryFace.Visibility = drawn ? Visibility.Visible : Visibility.Collapsed;
        bool inside = drawn && BatteryFace.HasNumber(style);
        _battery.Visibility = inside ? Visibility.Collapsed : Visibility.Visible;
        _batteryFace.Margin = new Thickness(0, 0, inside ? 0 : 7, 0);
        if (drawn && _batteryDrawn != (style, pct!.Value, plugged))
        {
            _batteryDrawn = (style, pct.Value, plugged);
            var face = BatteryFace.Build(style, pct.Value, plugged);
            face.LayoutTransform = new ScaleTransform(0.8, 0.8);
            _batteryFace.Content = face;
        }
        // Bluetooth headphones, beside it.
        var phones = _host.QuickMenuHeadphones();
        _phonesPill.Visibility = phones == null ? Visibility.Collapsed : Visibility.Visible;
        if (phones is { } on)
        {
            _phones.Text = on.Percent + "%";
            _phonesPill.ToolTip = $"{on.Name}: {on.Percent}% battery";
            _phonesPill.Background = Solid(on.Percent <= 15 ? Color.FromArgb(0x40, Red.R, Red.G, Red.B) : _card);
            _phones.Foreground = Solid(_text);
            _phonesGlyph.Foreground = Solid(on.Percent <= 15 ? Red : _text);
        }
        _wifiGlyph.Text = Bool("toggles.airplane") == true ? "\uE709" : "\uE701";
        _wifiGlyph.Foreground = Solid(Bool("toggles.wifi") == false && Bool("toggles.airplane") != true ? _off : _subtle);
    }

    private JsonNode? Node(string path)
    {
        JsonNode? n = _state;
        foreach (var part in path.Split('.')) { n = n is JsonObject o ? o[part] : null; if (n == null) return null; }
        return n;
    }

    private int? Int(string path) { try { return Node(path) is JsonValue v ? (v.TryGetValue<int>(out var i) ? i : v.TryGetValue<double>(out var d) ? (int)Math.Round(d) : null) : null; } catch (Exception) { return null; } }
    private bool? Bool(string path) { try { return Node(path) is JsonValue v && v.TryGetValue<bool>(out var b) ? b : null; } catch (Exception) { return null; } }
    private string? Str(string path) { try { return Node(path) is JsonValue v && v.TryGetValue<string>(out var s) ? s : null; } catch (Exception) { return null; } }

    private void Request(string op, JsonObject? args = null)
    {
        try { _host.QuickMenuRequest(op, args); } catch (Exception) { }
        // Read back soon, so the change shows.
        Dispatcher.BeginInvoke(async () => { await Task.Delay(450); RefreshState(); });
    }

    /// <summary>A game SquareDeck started is running (not a cloud game or another app in front).</summary>
    private bool LibraryGame => Str("game.key") is { Length: > 0 } key && !key.StartsWith("cloud:", StringComparison.Ordinal) && Bool("game.other") != true;

    private List<(string Key, string Name, DateTime At)> Suspended()
    {
        try { return _host.QuickMenuSuspendedGames(); } catch (Exception) { return new(); }
    }

    /// <summary>What decides a tab's layout; when it changes the tab is laid out again.</summary>
    private string Shape() => string.Join("|", _tab, Node("game") != null, Str("game.key"), Bool("tdp.ready"), Bool("tdp.profile"), Node("media") != null,
        Node("brightness") != null, Node("ally") != null, Node("fpscap") != null, (Node("rates") as JsonArray)?.Count, (Node("quick") as JsonArray)?.Count, Node("toggles.cpuboost") != null,
        _tab == GameTab ? string.Join(",", Suspended().Select(g => g.Key)) : "", _tab == 0 ? _detailsVersion : 0, SpShape(), Str("record.state"), StreamingScreen.Current?.InPip == true);

    // ---------------------------------------------------------------- the tabs

    private void BuildTab(bool keepFocus)
    {
        int keep = keepFocus ? _focus : -1;
        double x = Current?.FocusX ?? 0.5;
        Disarm();
        _list.Clear();
        _items.Children.Clear();
        _shape = Shape();
        try
        {
            switch (_tab)
            {
                case 0: BuildDetails(); break;
                case 1: BuildGame(); break;
                case 2: BuildPerformance(); break;
                case 3: BuildQuick(); break;
                case SpotifyTab: BuildSpotify(); break;
                default: BuildDevice(); break;
            }
        }
        catch (Exception) { }
        foreach (var item in _list) _items.Children.Add(item.View);
        PaintTabs();
        _focus = -1;
        int first = keep >= 0 && keep < _list.Count && _list[keep].CanFocus ? keep : _list.FindIndex(i => i.CanFocus);
        if (first >= 0) SetFocusIndex(first, keepFocus ? x : 0);
        else ShowTip();
    }

    private void PaintTabs()
    {
        _tabCells.Children.Clear();
        _tabCells.ColumnDefinitions.Clear();
        _trackBox.Background = Solid(_card);
        _tabPill.Background = Solid(_accent);
        _tabPill.Effect = new DropShadowEffect { Color = _accent, BlurRadius = 16, ShadowDepth = 0, Opacity = 0.5 };
        for (int i = 0; i < _tabs.Count; i++)
        {
            bool on = _tabs[i].Id == _tab;
            _tabCells.ColumnDefinitions.Add(new ColumnDefinition { Width = on ? GridLength.Auto : new GridLength(1, GridUnitType.Star) });
            var glyph = Glyph(_tabs[i].Glyph, 15);
            glyph.Foreground = Solid(on ? _bg : _subtle);
            var row = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center };
            row.Children.Add(glyph);
            if (on)
            {
                var name = Label(_tabs[i].Name, 13, bold: true);
                name.Foreground = Solid(_bg);
                name.Margin = new Thickness(7, 0, 0, 0);
                row.Children.Add(name);
            }
            var cell = new Border { Child = row, Padding = new Thickness(on ? 16 : 6, 8, on ? 16 : 6, 9), Background = Brushes.Transparent, Cursor = Cursors.Hand, ToolTip = _tabs[i].Name };
            int index = i;
            cell.MouseLeftButtonUp += (_, e) => { e.Handled = true; if (index != TabAt) SwitchTab(index - TabAt); };
            Grid.SetColumn(cell, i);
            _tabCells.Children.Add(cell);
        }
    }

    private void PlaceTabPill(bool animate)
    {
        // The pill sits under the chosen tab's column (laid out first, since the chosen one is as wide as its name).
        _tabCells.UpdateLayout();
        var cols = _tabCells.ColumnDefinitions;
        int at = TabAt;
        if (_tabTrack.ActualWidth <= 0 || cols.Count <= at) return;
        double width = cols[at].ActualWidth;
        double to = 0;
        for (int i = 0; i < at; i++) to += cols[i].ActualWidth;
        if (!animate || Theme.ReduceMotion || _tabPill.ActualWidth <= 0)
        {
            _tabPill.BeginAnimation(WidthProperty, null);
            _tabPill.Width = width;
            _tabSlide.BeginAnimation(TranslateTransform.XProperty, null);
            _tabSlide.X = to;
            return;
        }
        _tabPill.BeginAnimation(WidthProperty, new DoubleAnimation(width, TimeSpan.FromMilliseconds(260)) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } });
        _tabSlide.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(to, TimeSpan.FromMilliseconds(260)) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } });
    }

    private void Header(string text, string? trailing = null)
    {
        var grid = new Grid { Margin = new Thickness(4, 16, 4, 10) };
        var t = Label(text.ToUpperInvariant(), 12, bold: true);
        t.Foreground = Solid(_subtle);
        grid.Children.Add(t);
        if (trailing != null)
        {
            var r = Label(trailing, 12);
            r.Foreground = Solid(_subtle);
            r.HorizontalAlignment = HorizontalAlignment.Right;
            grid.Children.Add(r);
        }
        _list.Add(new Static(grid));
    }

    private void NoteText(string text)
    {
        var t = Label(text, 13);
        t.Foreground = Solid(_subtle);
        t.TextWrapping = TextWrapping.Wrap;
        t.Margin = new Thickness(4, 0, 4, 12);
        _list.Add(new Static(t));
    }

    /// <summary>
    /// A card. Tiles (<paramref name="bar"/> false) have the icon above the name, for grids; bars have it beside the name
    /// and the value under it, for wide buttons and lists.
    /// </summary>
    private Cell MakeCell(string glyph, string label, Action run, Func<bool?>? on = null, Func<string?>? text = null, string? confirm = null, bool danger = false,
        bool tall = false, bool bar = false, bool primary = false, string? tip = null, Func<string?>? blocked = null, double weight = 1, Func<string?>? confirmIf = null)
    {
        var g = Glyph(glyph, tall ? 26 : bar ? 20 : 21);
        var l = Label(label, tall ? 15 : bar ? 14 : 13, bold: true);
        l.TextWrapping = TextWrapping.Wrap;
        l.TextTrimming = TextTrimming.CharacterEllipsis;
        l.LineHeight = (tall ? 15 : bar ? 14 : 13) * 1.2;
        l.LineStackingStrategy = LineStackingStrategy.BlockLineHeight;
        l.MaxHeight = l.LineHeight * 2 + 1; // two lines at most
        var v = Label("", 12);
        v.TextTrimming = TextTrimming.CharacterEllipsis;
        var dot = new Border { Width = 8, Height = 8, CornerRadius = new CornerRadius(4), HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, 10, 10, 0), Visibility = Visibility.Collapsed };
        var holder = new Grid();
        if (bar)
        {
            var grid = new Grid { Margin = new Thickness(16, 0, 14, 0), VerticalAlignment = VerticalAlignment.Center };
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            g.Margin = new Thickness(0, 0, 12, 0);
            Grid.SetColumn(g, 0);
            grid.Children.Add(g);
            var words = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            words.Children.Add(l);
            words.Children.Add(v);
            Grid.SetColumn(words, 1);
            grid.Children.Add(words);
            holder.Children.Add(grid);
        }
        else
        {
            l.TextAlignment = TextAlignment.Center;
            l.HorizontalAlignment = HorizontalAlignment.Center;
            v.HorizontalAlignment = HorizontalAlignment.Center;
            g.HorizontalAlignment = HorizontalAlignment.Center;
            g.Margin = new Thickness(0, 0, 0, 5);
            var stack = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(6, 0, 6, 0) };
            stack.Children.Add(g);
            stack.Children.Add(l);
            stack.Children.Add(v);
            holder.Children.Add(stack);
        }
        holder.Children.Add(dot);
        var scale = new ScaleTransform(1, 1);
        var box = new Border { Child = holder, CornerRadius = new CornerRadius(18), RenderTransformOrigin = new Point(0.5, 0.5), RenderTransform = scale, Cursor = Cursors.Hand, SnapsToDevicePixels = true };
        return new Cell
        {
            Box = box, Glyph = g, Label = l, Value = v, Dot = dot, Scale = scale, Run = run, On = on, Text = text,
            Confirm = confirmIf ?? (confirm != null ? new Func<string?>(() => confirm) : null), Danger = danger, Primary = primary, Bar = bar, BaseLabel = label,
            Tip = tip, Blocked = blocked, Weight = weight,
        };
    }

    /// <summary>A square of a game's cover (or a controller when it has none).</summary>
    private Border Cover(string? key, double size, double radius)
    {
        var cover = new Border { Width = size, Height = size, CornerRadius = new CornerRadius(radius), Background = Solid(_off), HorizontalAlignment = HorizontalAlignment.Center };
        ImageSource? picture = null;
        try { if (!string.IsNullOrEmpty(key)) picture = _host.QuickMenuCover(key); } catch (Exception) { }
        if (picture != null) cover.Child = new Image { Source = picture, Stretch = Stretch.UniformToFill };
        else cover.Child = new TextBlock { Text = "\uE7FC", FontFamily = IconFont, FontSize = size * 0.38, Foreground = Solid(_subtle), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        cover.Clip = new RectangleGeometry(new Rect(0, 0, size, size), radius, radius);
        return cover;
    }

    /// <summary>A game in the Recently Played strip: its cover with the name under it.</summary>
    private Cell MakeGameCell(string key, string name)
    {
        var cell = MakeCell("\uE7FC", name, () => Then(() => _host.QuickMenuSwitchTo(key), 120, restore: false),
            tip: "Starts " + name + (LibraryGame ? ". SquareDeck asks before closing the game that's running." : "."));
        cell.Label.FontSize = 12;
        cell.Label.Margin = new Thickness(0, 6, 0, 0);
        cell.Glyph.Visibility = Visibility.Collapsed;
        if (cell.Box.Child is Grid holder && holder.Children.Count > 0 && holder.Children[0] is StackPanel stack) { stack.Margin = new Thickness(4, 0, 4, 0); stack.Children.Insert(0, Cover(key, 62, 12)); }
        return cell;
    }

    /// <summary>A suspended game: its cover, name and when it was suspended. A resumes it, swapping with a running game.</summary>
    private Cell MakeSuspendedCell(string key, string name, DateTime at)
    {
        bool swap = LibraryGame && Str("game.key") != key;
        var cell = MakeCell("\uE768", name, () => ThenHost(() => _host.QuickMenuResumeAsync(key)), bar: true, weight: 3.2,
            text: () => "Suspended " + Ago(at) + "  ·  " + (swap ? "Swap" : "Resume"),
            confirmIf: () => swap ? "Press A again to swap" : null,
            tip: swap ? $"Suspends {Trim(Str("game.name"), 28)} and picks up {name} where you left it." : $"Picks up {name} exactly where you left it.");
        if (cell.Box.Child is Grid holder && holder.Children.Count > 0 && holder.Children[0] is Grid row)
        {
            row.Margin = new Thickness(8, 0, 14, 0);
            row.Children.Remove(cell.Glyph);
            var cover = Cover(key, 52, 12);
            cover.Margin = new Thickness(0, 0, 12, 0);
            Grid.SetColumn(cover, 0);
            row.Children.Add(cover);
        }
        return cell;
    }

    private void Row(double height, params Cell[] cells) { if (cells.Length > 0) _list.Add(new CellRow(this, cells, height)); }

    private void Row(double height, int columns, Cell[] cells) { if (cells.Length > 0) _list.Add(new CellRow(this, cells, height, columns)); }

    /// <summary>Lays cells out in rows of <paramref name="per"/>.</summary>
    private void Rows(IEnumerable<Cell> cells, int per, double height)
    {
        var all = cells.ToList();
        for (int i = 0; i < all.Count; i += per) Row(height, all.Count > per ? per : 0, all.Skip(i).Take(per).ToArray());
    }

    // ---- Details (10.9.9): the running game's achievements, info and screenshots

    private string? _detailsKey;
    private int _detailsVersion;
    private CancellationTokenSource? _detailsCts;
    private StoreDetails? _store;
    private bool _storeDone, _achDone;
    private List<Achievement>? _achs;
    private List<string> _shots = new();
    private bool _shotsDone;

    /// <summary>Starts loading what the Details tab shows for this game (once per game); each part redraws the tab as it comes.</summary>
    private void EnsureDetails(Game game)
    {
        if (_detailsKey == game.Key) return;
        _detailsCts?.Cancel();
        var cts = _detailsCts = new CancellationTokenSource();
        _detailsKey = game.Key;
        _store = null; _achs = null; _shots = new();
        _storeDone = _achDone = _shotsDone = false;
        if (game.IsSteam) _achs = _host.QuickMenuCachedAchievements(game.AppId);
        void Arrived()
        {
            if (cts.IsCancellationRequested) return;
            _detailsVersion++;
            if (IsOpen && _tab == 0) BuildTab(keepFocus: true);
        }
        _ = Dispatcher.InvokeAsync(async () =>
        {
            try { _shots = await _host.QuickMenuShotsAsync(game, 60); } catch (Exception) { }
            _shotsDone = true;
            Arrived();
        });
        if (game.IsSteam)
        {
            _ = Dispatcher.InvokeAsync(async () =>
            {
                try { _store = await _host.QuickMenuStoreAsync(game.AppId, cts.Token); } catch (Exception) { }
                _storeDone = true;
                Arrived();
            });
            _ = Dispatcher.InvokeAsync(async () =>
            {
                try { if (await _host.QuickMenuAchievementsAsync(game.AppId, cts.Token) is { } fresh) _achs = fresh; } catch (Exception) { }
                _achDone = true;
                Arrived();
            });
        }
        else _storeDone = _achDone = true;
    }

    private void BuildDetails()
    {
        string? key = Str("game.key");
        var game = LibraryGame && key != null ? _host.QuickMenuGame(key) : null;
        if (game == null)
        {
            var empty = new Border { CornerRadius = new CornerRadius(22), Padding = new Thickness(20, 22, 20, 22), Background = Solid(_card), BorderBrush = Solid(_line), BorderThickness = new Thickness(1), Margin = new Thickness(0, 0, 0, 12) };
            var stack = new StackPanel();
            var g = Glyph("\uE946", 30);
            g.Foreground = Solid(_subtle);
            g.HorizontalAlignment = HorizontalAlignment.Left;
            stack.Children.Add(g);
            var t = Label("No game running", 19, bold: true);
            t.Margin = new Thickness(0, 10, 0, 4);
            stack.Children.Add(t);
            var n = Label("Start a game from SquareDeck to see its achievements, details and your screenshots of it here.", 13);
            n.Foreground = Solid(_subtle);
            n.TextWrapping = TextWrapping.Wrap;
            stack.Children.Add(n);
            empty.Child = stack;
            _list.Add(new Static(empty));
            return;
        }
        EnsureDetails(game);

        // The game: cover, name, who made it and when, and how long you've played.
        var card = new Border { CornerRadius = new CornerRadius(22), Padding = new Thickness(14), Margin = new Thickness(0, 0, 0, 12), Background = Solid(_card), BorderBrush = Solid(_line), BorderThickness = new Thickness(1) };
        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        var cover = Cover(key, 76, 14);
        cover.Margin = new Thickness(0, 0, 14, 0);
        grid.Children.Add(cover);
        var info = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        var name = Label(game.Name, 19, bold: true);
        name.TextTrimming = TextTrimming.CharacterEllipsis;
        info.Children.Add(Scrolling(name));
        var by = new List<string>();
        if (_store is { } st)
        {
            if (!string.IsNullOrWhiteSpace(st.Developers)) by.Add(Trim(st.Developers, 34));
            if (!string.IsNullOrWhiteSpace(st.ReleaseDate)) by.Add(st.ReleaseDate);
        }
        if (by.Count > 0)
        {
            var line = Label(string.Join("  ·  ", by), 12);
            line.Foreground = Solid(_subtle);
            line.TextTrimming = TextTrimming.CharacterEllipsis;
            line.Margin = new Thickness(0, 2, 0, 0);
            info.Children.Add(line);
        }
        var chips = new WrapPanel { Margin = new Thickness(0, 8, 0, 0) };
        void Chip(string glyph, string text)
        {
            var row = new StackPanel { Orientation = Orientation.Horizontal };
            var gl = Glyph(glyph, 12);
            gl.Foreground = Solid(_accent);
            gl.Margin = new Thickness(0, 0, 6, 0);
            row.Children.Add(gl);
            row.Children.Add(Label(text, 12, bold: true));
            chips.Children.Add(new Border { Child = row, CornerRadius = new CornerRadius(11), Padding = new Thickness(9, 4, 10, 5), Margin = new Thickness(0, 0, 6, 6), Background = Solid(_off) });
        }
        double hours = _host.QuickMenuHours(game.Key);
        if (hours > 0) Chip("\uE81C", hours < 1 ? $"{Math.Max(1, (int)(hours * 60))} min in all" : $"{hours:0.#} h in all");
        if (Int("game.minutes") is int m) Chip("\uE916", m < 60 ? $"{m} min now" : $"{m / 60} h {m % 60:00} min now");
        if (_store?.Metacritic is int mc) Chip("\uE734", "Metacritic " + mc);
        if (_store is { Genres: { Length: > 0 } genres }) Chip("\uE8EC", Trim(string.Join(", ", genres.Split(',').Select(x => x.Trim()).Take(2)), 26));
        info.Children.Add(chips);
        Grid.SetColumn(info, 1);
        grid.Children.Add(info);
        card.Child = grid;
        _list.Add(new Static(card));

        // What it's about, a few lines of it.
        if (_store is { Description: { Length: > 0 } about })
        {
            var t = Label(SteamStoreClient.CleanText(about), 13);
            t.Foreground = Solid(_subtle);
            t.TextWrapping = TextWrapping.Wrap;
            t.TextTrimming = TextTrimming.WordEllipsis;
            t.LineHeight = 18;
            t.LineStackingStrategy = LineStackingStrategy.BlockLineHeight;
            t.MaxHeight = 18 * 4;
            t.Margin = new Thickness(4, 0, 4, 6);
            _list.Add(new Static(t));
        }
        else if (game.IsSteam && !_storeDone) NoteText("Loading the game's details…");

        // Achievements: how far along, the ones unlocked lately, and what's next.
        if (game.IsSteam) BuildAchievements(game);

        // Your screenshots of it.
        BuildShots(game);

        Header("More");
        Row(70, MakeCell("\uE8A7", "Full details in SquareDeck", () => Then(() => _host.QuickMenuOpenDetails(game.Key), 120, restore: false), bar: true,
            text: () => "Play time, news, requirements…", tip: "Opens the game's page in SquareDeck. The game keeps running."));
    }

    private void BuildAchievements(Game game)
    {
        var all = _achs;
        int total = all?.Count ?? _store?.AchievementTotal ?? 0;
        int got = all?.Count(a => a.Unlocked == true) ?? 0;
        Header("Achievements", all != null && total > 0 ? $"{got} of {total}" : null);
        if (all == null)
        {
            NoteText(_achDone
                ? total > 0 ? "Your achievements show here when your Steam profile's game details are public." : "This game has no achievements."
                : "Loading your achievements…");
            return;
        }
        if (total == 0) { NoteText("This game has no achievements."); return; }

        // A bar for how far along.
        var track = new Border { Height = 8, CornerRadius = new CornerRadius(4), Background = Solid(_off) };
        var fill = new Border { Height = 8, CornerRadius = new CornerRadius(4), HorizontalAlignment = HorizontalAlignment.Left, Background = Solid(got == total ? Green : _accent) };
        var bar = new Grid { Margin = new Thickness(4, 0, 4, 12) };
        bar.Children.Add(track);
        bar.Children.Add(fill);
        track.SizeChanged += (_, e) => fill.Width = Math.Max(got > 0 ? 8 : 0, e.NewSize.Width * got / Math.Max(1, total));
        _list.Add(new Static(bar));

        // Unlocked lately: the ones SquareDeck saw happen (with when), else the unlocked ones Steam lists.
        var seen = _host.QuickMenuRecentUnlocks(game.AppId, 3);
        var icons = all.GroupBy(a => a.Name, StringComparer.OrdinalIgnoreCase).ToDictionary(g => g.Key, g => g.First().Icon, StringComparer.OrdinalIgnoreCase);
        var cells = new List<Cell>();
        if (seen.Count > 0)
        {
            foreach (var u in seen)
                cells.Add(AchievementCell(string.IsNullOrEmpty(u.Icon) ? icons.GetValueOrDefault(u.Name) : u.Icon, u.Name, u.Description, "Unlocked " + Ago(u.When), locked: false));
        }
        else
        {
            foreach (var a in all.Where(a => a.Unlocked == true).Take(3))
                cells.Add(AchievementCell(a.Icon, a.Name, a.Description, "Unlocked", locked: false));
        }
        if (cells.Count > 0)
        {
            Header(seen.Count > 0 ? "Recently unlocked" : "Unlocked");
            foreach (var c in cells) Row(68, c);
        }
        var next = all.Where(a => a.Unlocked == false).Take(2).ToList();
        if (next.Count > 0)
        {
            Header("Still to get");
            foreach (var a in next) Row(68, AchievementCell(a.Icon, a.Name, a.Description, "Locked", locked: true));
        }
        else if (got == total) NoteText("Every achievement unlocked. Nice work!");
    }

    /// <summary>An achievement: its icon, name and when; A shows what it's for.</summary>
    private Cell AchievementCell(string? icon, string name, string description, string when, bool locked)
    {
        string about = string.IsNullOrWhiteSpace(description) ? name : description;
        var cell = MakeCell(locked ? "\uE72E" : "\uE7C1", name, () => ShowNote(about), bar: true, text: () => when, tip: about);
        if (cell.Box.Child is Grid holder && holder.Children.Count > 0 && holder.Children[0] is Grid row)
        {
            row.Margin = new Thickness(10, 0, 14, 0);
            row.Children.Remove(cell.Glyph);
            var pic = new Border { Width = 44, Height = 44, CornerRadius = new CornerRadius(10), Background = Solid(_off), Margin = new Thickness(0, 0, 12, 0), Opacity = locked ? 0.45 : 1 };
            pic.Clip = new RectangleGeometry(new Rect(0, 0, 44, 44), 10, 10);
            pic.Child = new TextBlock { Text = locked ? "\uE72E" : "\uE7C1", FontFamily = IconFont, FontSize = 18, Foreground = Solid(_subtle), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
            Grid.SetColumn(pic, 0);
            row.Children.Add(pic);
            if (!string.IsNullOrEmpty(icon))
                _ = Dispatcher.InvokeAsync(async () =>
                {
                    var img = await ImageLoader.FromUrlAsync(icon, 88);
                    if (img != null) pic.Child = new Image { Source = img, Stretch = Stretch.UniformToFill };
                });
        }
        return cell;
    }

    private void BuildShots(Game game)
    {
        Header("Your screenshots", _shots.Count > 0 ? (_shots.Count >= 60 ? "60+" : _shots.Count.ToString()) : null);
        if (_shots.Count == 0)
        {
            NoteText(_shotsDone ? "No screenshots of this game yet. X takes one from anywhere in this menu." : "Looking for your screenshots…");
            return;
        }
        const int shown = 9;
        var cells = _shots.Take(shown).Select((path, i) => ShotCell(path, i)).ToList();
        if (_shots.Count > shown)
        {
            int more = _shots.Count - (shown - 1);
            cells[shown - 1] = MakeCell("\uE8B9", $"See all", () => Then(() => _host.QuickMenuOpenShots(_shots, 0), 120, restore: false),
                text: () => $"{more}+ more", tip: "Opens all your screenshots of this game in SquareDeck.");
        }
        Rows(cells, 3, 92);
    }

    /// <summary>A screenshot's thumbnail; A shows it big, here in the menu.</summary>
    private Cell ShotCell(string path, int index)
    {
        DateTime when = DateTime.MinValue;
        try { when = System.IO.File.GetLastWriteTime(path); } catch (Exception) { }
        var cell = MakeCell("\uE722", "", () => ShowPreview(index), tip: when == DateTime.MinValue ? "A shows it big." : "Taken " + when.ToString("MMM d, h:mm tt") + ". A shows it big.");
        var image = new Image { Stretch = Stretch.UniformToFill };
        var frame = new Border { CornerRadius = new CornerRadius(17), Child = image, Background = Solid(_off) };
        frame.SizeChanged += (_, e) => frame.Clip = new RectangleGeometry(new Rect(0, 0, e.NewSize.Width, e.NewSize.Height), 17, 17);
        (cell.Box.Child as Grid)?.Children.Remove(cell.Dot); // it moves to the new holder
        var holder = new Grid();
        holder.Children.Add(frame);
        holder.Children.Add(cell.Dot);
        cell.Box.Child = holder;
        cell.Box.Padding = new Thickness(2);
        _ = Dispatcher.InvokeAsync(async () =>
        {
            var pic = await Task.Run(() => ImageLoader.FromFile(path, 320));
            if (pic != null) image.Source = pic;
        });
        return cell;
    }

    // ---- the screenshot viewer, inside the menu

    private readonly Grid _preview = new() { Visibility = Visibility.Collapsed };
    private readonly Image _previewImage = new() { Stretch = Stretch.Uniform };
    private readonly TextBlock _previewCount = Label("", 14, bold: true);
    private readonly TextBlock _previewWhen = Label("", 12);
    private readonly HintBar _previewHints = new("◀▶  Previous / next      {Options}  Open in SquareDeck      {Back}  Back");
    private int _previewAt = -1;

    private Grid BuildPreview()
    {
        _preview.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        _preview.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        _preview.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        var top = new StackPanel { Margin = new Thickness(26, 24, 26, 12) };
        top.Children.Add(_previewCount);
        top.Children.Add(_previewWhen);
        _preview.Children.Add(top);
        var frame = new Border { CornerRadius = new CornerRadius(18), ClipToBounds = true, Margin = new Thickness(18, 0, 18, 0), Child = _previewImage, VerticalAlignment = VerticalAlignment.Center };
        Grid.SetRow(frame, 1);
        _preview.Children.Add(frame);
        _previewHints.HorizontalAlignment = HorizontalAlignment.Center;
        _previewHints.Margin = new Thickness(18, 12, 18, 20);
        Grid.SetRow(_previewHints, 2);
        _preview.Children.Add(_previewHints);
        // Touch: the left third goes back a picture, the right third forward, the middle closes it.
        _preview.MouseLeftButtonUp += (_, e) =>
        {
            e.Handled = true;
            double x = e.GetPosition(_preview).X / Math.Max(1, _preview.ActualWidth);
            PreviewAction(x < 0.33 ? NavAction.Left : x > 0.67 ? NavAction.Right : NavAction.Back);
        };
        return _preview;
    }

    private void ShowPreview(int index)
    {
        if (_shots.Count == 0) return;
        _preview.Background = Solid(Color.FromArgb(0xFA, _bg.R, _bg.G, _bg.B));
        _previewWhen.Foreground = Solid(_subtle);
        _previewCount.Foreground = Solid(_text);
        _preview.Visibility = Visibility.Visible;
        if (!Theme.ReduceMotion) _preview.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(160)));
        PreviewAt(index);
    }

    private void PreviewAt(int index)
    {
        _previewAt = Math.Clamp(index, 0, _shots.Count - 1);
        string path = _shots[_previewAt];
        _previewCount.Text = $"{_previewAt + 1} of {_shots.Count}";
        try { _previewWhen.Text = System.IO.File.GetLastWriteTime(path).ToString("dddd, MMMM d · h:mm tt"); } catch (Exception) { _previewWhen.Text = ""; }
        int at = _previewAt;
        _ = Dispatcher.InvokeAsync(async () =>
        {
            var pic = await Task.Run(() => ImageLoader.FromFile(path, 1280));
            if (_previewAt == at) _previewImage.Source = pic;
        });
    }

    private void HidePreview()
    {
        _previewAt = -1;
        _preview.Visibility = Visibility.Collapsed;
        _previewImage.Source = null;
    }

    private void PreviewAction(NavAction action)
    {
        switch (action)
        {
            case NavAction.Left or NavAction.LB when _previewAt > 0:
                PreviewAt(_previewAt - 1); Sound(UiSound.Move); _host.QuickMenuRumble("move"); break;
            case NavAction.Right or NavAction.RB when _previewAt < _shots.Count - 1:
                PreviewAt(_previewAt + 1); Sound(UiSound.Move); _host.QuickMenuRumble("move"); break;
            case NavAction.Y:
                int at = _previewAt;
                var shots = _shots;
                Then(() => _host.QuickMenuOpenShots(shots, at), 120, restore: false);
                break;
            case NavAction.Back or NavAction.Accept:
                HidePreview(); Sound(UiSound.Back); _host.QuickMenuRumble("back"); break;
            case NavAction.Start or NavAction.View:
                _host.QuickMenuRumble("back"); CloseMenu(); break;
        }
    }

    // ---- Game

    private void BuildGame()
    {
        string? key = Str("game.key");
        bool game = Node("game") != null, library = LibraryGame;
        var suspended = Suspended();

        // The game's card: its art blurred behind, the cover, the name and what's going on.
        var hero = new Grid { Margin = new Thickness(0, 0, 0, 14), Height = 116, ClipToBounds = true }; // fixed: the art fills it, it never sizes it
        var heroBack = new Border { CornerRadius = new CornerRadius(22), Background = Solid(_card), BorderBrush = Solid(_line), BorderThickness = new Thickness(1) };
        hero.Children.Add(heroBack);
        ImageSource? art = null;
        try { if (!string.IsNullOrEmpty(key)) art = _host.QuickMenuCover(key); } catch (Exception) { }
        if (art != null)
        {
            var blur = new Image { Source = art, Stretch = Stretch.UniformToFill, VerticalAlignment = VerticalAlignment.Center, Opacity = 0.42, Effect = new BlurEffect { Radius = 36, RenderingBias = RenderingBias.Performance } };
            var artHolder = new Border { CornerRadius = new CornerRadius(22), ClipToBounds = true, Child = blur, CacheMode = new BitmapCache() };
            hero.Children.Add(artHolder);
            hero.SizeChanged += (_, e) => artHolder.Clip = new RectangleGeometry(new Rect(0, 0, e.NewSize.Width, e.NewSize.Height), 22, 22);
            var fade = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(1, 0) };
            fade.GradientStops.Add(new GradientStop(Color.FromArgb(0x30, _card.R, _card.G, _card.B), 0));
            fade.GradientStops.Add(new GradientStop(Color.FromArgb(0xE0, _card.R, _card.G, _card.B), 1));
            hero.Children.Add(new Border { CornerRadius = new CornerRadius(22), Background = fade });
        }
        var content = new Grid { Margin = new Thickness(14), VerticalAlignment = VerticalAlignment.Center };
        content.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        content.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        var cover = Cover(key, 84, 14);
        cover.Margin = new Thickness(0, 0, 14, 0);
        var coverShadow = new Border { Child = cover, Effect = new DropShadowEffect { BlurRadius = 18, ShadowDepth = 3, Opacity = 0.5 } };
        Grid.SetColumn(coverShadow, 0);
        content.Children.Add(coverShadow);
        var info = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        var eyebrow = Label("", 11, bold: true);
        var name = Label(Str("game.name") ?? "No game running", 21, bold: true);
        name.Margin = new Thickness(0, 1, 0, 6);
        var chips = new WrapPanel();
        info.Children.Add(eyebrow);
        info.Children.Add(Scrolling(name));
        info.Children.Add(chips);
        Grid.SetColumn(info, 1);
        content.Children.Add(info);
        hero.Children.Add(content);
        void HeroChip(string glyph, string text, Color? tint = null)
        {
            var row = new StackPanel { Orientation = Orientation.Horizontal };
            var g = Glyph(glyph, 12);
            g.Foreground = Solid(tint ?? _accent);
            g.Margin = new Thickness(0, 0, 6, 0);
            row.Children.Add(g);
            var t = Label(text, 12, bold: true);
            t.Foreground = Solid(_text);
            row.Children.Add(t);
            chips.Children.Add(new Border { Child = row, CornerRadius = new CornerRadius(11), Padding = new Thickness(9, 4, 10, 5), Margin = new Thickness(0, 0, 6, 6), Background = Solid(Color.FromArgb(0x99, _bg.R, _bg.G, _bg.B)) });
        }
        void Hero()
        {
            bool paused = _host.QuickMenuPaused;
            eyebrow.Text = !game ? "QUICK MENU" : paused ? "PAUSED" : Str("game.cloud") is { } cloud ? cloud.ToUpperInvariant() : Bool("game.other") == true ? "IN FRONT NOW" : "NOW PLAYING";
            eyebrow.Foreground = Solid(paused ? _accent : game ? Green : _subtle);
            chips.Children.Clear();
            if (Int("game.minutes") is int m) HeroChip("\uE916", m < 60 ? $"{m} min" : $"{m / 60} h {m % 60:00} min");
            if (Node("game.hours") is JsonValue h && h.TryGetValue<double>(out var hours) && hours > 0) HeroChip("\uE81C", $"{hours:0.#} h in all");
            if (Int("fps") is int fps && !paused) HeroChip("\uE7F4", fps + " FPS");
            if (Int("tdp.watts") is int w && Bool("tdp.ready") == true) HeroChip("\uE945", w + " W" + (Bool("tdp.profile") == true ? " · profile" : ""));
            if (!game) HeroChip("\uE946", "Works over any app", _subtle);
        }
        Hero();
        _list.Add(new Static(hero, Hero));

        // The main choices, biggest first.
        // The running game comes to the front, whatever the menu was opened over. Asked for while the menu still has the
        // focus (Windows lets it hand that on), and once more when it has gone.
        void BackToGame()
        {
            if (!library) { CloseMenu(); return; }
            bool there = _host.QuickMenuBringGame();
            CloseMenu(restore: !there, () => { if (_host.QuickMenuBringGame()) return; if (there) WindowActivator.Focus(_previous); });
        }
        var resume = MakeCell("\uE768", game ? "Resume" : "Close menu", BackToGame, primary: true, tall: true, weight: 1.35,
            tip: library ? "Brings the game to the front." : game ? "Back to the game. B or the menu button do the same." : "Back to what you were doing.");
        if (library)
        {
            string? blocker() => !_host.QuickMenuQuickResumeOn ? null : _host.QuickMenuSuspendBlocker();
            var suspend = MakeCell("\uE769", "Suspend", () => ThenHost(() => _host.QuickMenuSuspendAsync()), tall: true,
                confirmIf: () => _host.QuickMenuQuickResumeOn ? null : "Turn on & suspend",
                blocked: () => blocker() is { } why ? "Can't suspend: " + why.TrimEnd('.') + "." : null,
                text: () => suspended.Count > 0 ? suspended.Count + " waiting" : null,
                tip: _host.QuickMenuQuickResumeOn
                    ? "Freezes the game and frees its memory, so you can play something else and pick it up later exactly where you left it."
                    : "Quick Resume is off. Pressing again turns it on and suspends this game, to pick up later exactly where you left it.");
            var close = MakeCell("\uE711", "Close", () => ThenHost(() => _host.QuickMenuCloseGameAsync()), tall: true, danger: true,
                confirm: "Close it?", blocked: () => Bool("game.close") == false ? "Closing games from the menu is off in Settings." : null,
                tip: "Quits the game. Anything you haven't saved is lost.");
            Row(104, resume, suspend, close);
        }
        else if (game && Bool("game.close") != false)
            Row(104, resume, MakeCell("\uE711", Bool("game.other") == true ? "Close app" : "Close", () => Then(() => Request("closegame", new JsonObject { ["bar"] = false }), 150, restore: false),
                tall: true, danger: true, confirm: "Close it?", tip: "Closes " + Trim(Str("game.name"), 40) + ". Anything not saved is lost."));
        else Row(104, resume, MakeCell("\uE80F", "SquareDeck", () => Then(() => _host.QuickMenuAction("home"), 120, restore: false), tall: true, tip: "Opens SquareDeck's Home."),
                 MakeCell("\uE8F1", "Library", () => Then(() => _host.QuickMenuOpenPage("library"), 120, restore: false), tall: true, tip: "Opens your library in SquareDeck."));

        if (library || game && Bool("game.close") != false) // otherwise they're beside Close menu, above
            Row(78, MakeCell("\uE80F", "SquareDeck", () => Then(() => _host.QuickMenuAction("home"), 120, restore: false), bar: true, text: () => "Home",
                    tip: "Opens SquareDeck over the game. The game keeps running."),
                MakeCell("\uE8F1", "Library", () => Then(() => _host.QuickMenuOpenPage("library"), 120, restore: false), bar: true, text: () => "All games",
                    tip: "Opens your library in SquareDeck. The game keeps running."));
        if (library)
            Row(78, MakeCell("\uE769", "Pause game", () => _ = TogglePauseAsync(), bar: true, on: () => _host.QuickMenuPaused,
                    blocked: () => _host.QuickMenuPauseBlocker() is { } why ? "Can't pause: " + why.TrimEnd('.') + "." : null,
                    tip: "Freezes the game while this menu is open, so it stops using power. It carries on when you close the menu."),
                MakeCell("\uE72C", "Restart", () => ThenHost(() => _host.QuickMenuRestartAsync()), bar: true, confirm: "Restart it?", text: () => "Start again",
                    tip: "Closes the game and starts it again. Anything you haven't saved is lost."));

        // Quick Resume: the suspended games.
        if (suspended.Count > 0)
        {
            Header("Quick Resume", suspended.Count + " suspended");
            foreach (var s in suspended)
            {
                string k = s.Key, n = s.Name;
                Row(72, MakeSuspendedCell(k, n, s.At),
                    MakeCell("\uE711", "Close", () => _ = CloseSuspendedHereAsync(k, n), danger: true, confirm: "Close?",
                        tip: "Closes " + n + " without leaving the menu. Press A again to confirm: anything you haven't saved is lost."));
            }
        }

        // 9.2.7: the last games you played, a press away.
        var recent = _host.QuickMenuRecentGames().Where(g => suspended.All(s => s.Key != g.Key)).Take(4).ToList();
        if (recent.Count > 0)
        {
            Header("Recently Played");
            Row(118, recent.Select(g => MakeGameCell(g.Key, g.Name)).ToArray());
        }
        // The apps opened last (off until turned on: Settings > In-game menu, or Device > This menu).
        if (_host.Settings.QuickMenuApps && _host.QuickMenuRecentApps() is { Count: > 0 } apps)
        {
            Header("Apps");
            Row(118, apps.Count < 4 ? 4 : 0, apps.Select(a =>
            {
                var cell = MakeGameCell(a.Key, a.Name);
                cell.Run = () => Then(() => _host.QuickMenuOpenApp(a.Key), 120, restore: false);
                cell.Tip = "Opens " + a.Name + ". The game keeps running.";
                return cell;
            }).ToArray());
        }

        // A streaming service in the small window: its remote.
        if (StreamingScreen.Current is { InPip: true } show)
        {
            var s = _host.Settings;
            Header("Picture in Picture", show.Service.Name);
            Row(84, MakeCell("\uE768", "Play / pause", () => show.PipToggle(), text: () => show.NowPlaying ? "Playing" : "Paused", tip: show.NowTitle.Length > 0 ? show.NowTitle : show.Service.Name),
                    MakeCell("\uE8A7", "Corner", () =>
                    {
                        s.StreamingPipCorner = StreamingPip.Corners[(Array.FindIndex(StreamingPip.Corners, c => c.Id == s.StreamingPipCorner) + 1) % StreamingPip.Corners.Length].Id;
                        s.Save();
                        show.PipPlace();
                        foreach (var item in _list) item.Refresh();
                    }, text: () => StreamingPip.Corners.FirstOrDefault(c => c.Id == s.StreamingPipCorner).Name, tip: "Moves it to the next corner."),
                    MakeCell("\uE740", "Size", () =>
                    {
                        s.StreamingPipSize = StreamingPip.Sizes[(Array.FindIndex(StreamingPip.Sizes, c => c.Id == s.StreamingPipSize) + 1) % StreamingPip.Sizes.Length].Id;
                        s.Save();
                        show.PipPlace();
                        foreach (var item in _list) item.Refresh();
                    }, text: () => StreamingPip.Sizes.FirstOrDefault(c => c.Id == s.StreamingPipSize).Name, tip: "Small, medium or large."),
                    MakeCell("\uE711", "Close", () => { show.PipClose(); RefreshState(); }, danger: true, tip: "Closes " + show.Service.Name + "."));
        }

        Header("Capture and tools");
        Row(84, MakeCell("\uE722", "Screenshot", () => Then(() => _host.QuickMenuAction("screenshot"), 350), tip: "Takes a screenshot once the menu is out of the way. X does it from anywhere in the menu."),
                RecordCell(),
                MakeCell("\uE765", "Keyboard", () => Then(() => _host.QuickMenuAction("keyboard"), 200), tip: "Opens the on-screen keyboard over the game."));
        if (Str("record.state") is "on" or "paused")
        {
            bool held = Str("record.state") == "paused";
            Row(72, MakeCell(held ? "\uE768" : "\uE769", held ? "Resume recording" : "Pause recording",
                () => { if (held) Then(() => Request("recordpause"), 350); else Request("recordpause"); }, bar: true, text: RecordTime,
                tip: held ? "Goes on with the recording once the menu is out of the way." : "What happens until you resume isn't in the video."));
        }
        Row(84, MakeCell("\uE9F5", "Task Manager", () => Then(() => _host.QuickMenuAction("taskmanager"), 150, restore: false), tip: "Opens Task Manager, for an app that's stuck."),
                MakeCell("\uE7C4", "Desktop", () => Then(() => _host.QuickMenuAction("desktop"), 150, restore: false), tip: "Shows the Windows desktop."),
                MakeCell("\uE8A9", "Game Bar", () => Then(() => _host.QuickMenuAction("gamebar"), 200), tip: "Opens the Xbox Game Bar."));

        Header("Power");
        Row(80, MakeCell("\uE708", "Sleep", () => Then(() => Request("power", new JsonObject { ["id"] = "sleep" }), 100, restore: false), confirm: "Sleep?", tip: "Puts the device to sleep. A suspended or running game is still there when it wakes."),
                MakeCell("\uE72E", "Lock", () => Then(() => Request("power", new JsonObject { ["id"] = "lock" }), 100, restore: false), confirm: "Lock?", tip: "Locks Windows."),
                MakeCell("\uE777", "Restart", () => Then(() => Request("power", new JsonObject { ["id"] = "restart" }), 100, restore: false), confirm: "Restart?", danger: true, tip: "Restarts Windows. Suspended games are closed."),
                MakeCell("\uE7E8", "Shut down", () => Then(() => Request("power", new JsonObject { ["id"] = "shutdown" }), 100, restore: false), confirm: "Shut down?", danger: true, tip: "Turns the device off. Suspended games are closed."));
    }

    /// <summary>
    /// 10.9.8: a suspended game's Close card, once confirmed here (press again): it's closed in the background and the
    /// menu stays open, its Quick Resume list one game shorter.
    /// </summary>
    private async Task CloseSuspendedHereAsync(string key, string name)
    {
        ShowNote("Closing " + Trim(name, 30) + "…");
        bool ok;
        try { ok = await _host.QuickMenuCloseSuspendedHereAsync(key); } catch (Exception) { ok = false; }
        if (!IsOpen) return;
        if (ok) { ShowNote(Trim(name, 30) + " closed"); }
        else { Sound(UiSound.Error); ShowNote("Couldn't close " + Trim(name, 30) + ". Try again in a moment."); }
        RefreshState(); // the list changes: the tab is laid out again, on the same spot
    }

    /// <summary>Pauses or lets go of the game, from the Pause game card.</summary>
    private async Task TogglePauseAsync()
    {
        if (_host.QuickMenuPaused) { _host.QuickMenuUnpause(); ShowNote("Game carries on"); }
        else await PauseAsync(quiet: false);
        foreach (var item in _list) item.Refresh();
        ShowTip();
    }

    private async Task PauseAsync(bool quiet)
    {
        bool ok;
        try { ok = await _host.QuickMenuPauseAsync(); } catch (Exception) { ok = false; }
        if (!IsOpen) { _host.QuickMenuUnpause(); return; } // closed while it was pausing
        if (ok) ShowNote("Game paused while the menu is open");
        else if (!quiet) ShowNote(_host.QuickMenuPauseBlocker() ?? "This game couldn't be paused");
        foreach (var item in _list) item.Refresh();
    }

    // ---- Performance

    private void BuildPerformance()
    {
        // Live readings, as tiles with big numbers.
        var stats = new UniformGrid3 { Wide = _panel.Width >= 520 };
        void Stats()
        {
            var tiles = new List<(string Glyph, string Value, string Name)>();
            if (Int("fps") is int fps) tiles.Add(("\uE7F4", fps.ToString(), "FPS"));
            if (_cpu.Percent is double cpu) tiles.Add(("\uE950", $"{cpu:0}%", "CPU"));
            _gpu.Sample(); // read while this tab is open only; the number is there from the next second
            if (_gpu.Known) tiles.Add(("\uE9D9", _gpu.Percent is double gpu ? $"{gpu:0}%" : "\u2026", "GPU"));
            if (_cpu.MemoryPercent is double mem) tiles.Add(("\uE964", $"{mem:0}%", "Memory"));
            if (Int("tdp.watts") is int w && Bool("tdp.ready") == true) tiles.Add(("\uE945", w + " W", "TDP"));
            if ((Int("ally.rpm") ?? Int("fan")) is int rpm) tiles.Add(("\uE9CA", rpm.ToString(), "Fan RPM"));
            if (Int("battery") is int bat) tiles.Add(("\uE83F", bat + "%", Bool("plugged") == true ? "Charging" : "Battery"));
            stats.Fill(tiles.Select(t => StatTile(t.Glyph, t.Value, t.Name)));
        }
        _cpu.Sample();
        Stats();
        _list.Add(new Static(stats.View, Stats));

        Header("Power limit (TDP)", Str("tdp.chip"));
        if (Bool("tdp.ready") == true && Int("tdp.min") is int min && Int("tdp.max") is int max)
        {
            _list.Add(new SliderRow(this, "\uE945", "TDP", min, max, 1, () => Int("tdp.watts"), w => Request("tdp", new JsonObject { ["watts"] = w }),
                w => w + " W" + (Bool("tdp.profile") == true ? "  ·  game profile" : Bool("tdp.session") == true ? "  ·  this session" : ""),
                tip: "How much power the processor may use. Lower lasts longer on battery; higher runs games faster."));
            // The presets of a game's profile: each sets the limit, CPU boost and Windows' power mode.
            if (TdpControl.Chip is { } presetChip)
                Rows(PowerPresets.For(presetChip).Select(p => MakeCell(p.Glyph, p.Name, () => Request("powerpreset", new JsonObject { ["id"] = p.Id }), on: () => Str("tdp.preset") == p.Id,
                    text: () => p.Watts + " W", tip: Loc.T(p.About) + ". " + Loc.T(p.Boost ? "CPU boost is on." : "CPU boost is off."))), 3, 84);
            var extra = new List<Cell>();
            if (LibraryGame)
                extra.Add(MakeCell("\uE74E", "Save for this game", () => Request("gameprofile", new JsonObject { ["on"] = Bool("tdp.profile") != true }), on: () => Bool("tdp.profile"), bar: true,
                    tip: "Remembers this power limit for " + Trim(Str("game.name"), 30) + ", and uses it every time it starts."));
            extra.Add(MakeCell("\uE777", "Back to usual", () => Request("tdpreset"), text: () => Bool("tdp.session") == true ? "Changed" : "Usual", bar: true,
                tip: "Goes back to your usual power limit, CPU boost and power mode."));
            Row(70, extra.ToArray());
        }
        else NoteText("TDP control isn't set up yet. It's in SquareDeck's Settings, under your device.");

        if (Bool("ally.asus") == true)
        {
            Header("Operating mode");
            Row(72, AllyControl.AsusModes.Select(m => MakeCell(m.Id switch { "silent" => "\uEC0A", "turbo" => "\uE945", _ => "\uEC4A" }, m.Name,
                () => Request("asusmode", new JsonObject { ["id"] = m.Id }), on: () => Str("ally.mode") == m.Id)).ToArray());
            Header("Fans");
            Rows(AllyControl.FanCurves.Select(f => MakeCell("\uE9CA", f.Name, () => Request("fan", new JsonObject { ["id"] = f.Id }), on: () => Str("ally.fan") == f.Id)), 4, 64);
        }

        if (Node("fpscap") != null && Bool("capok") != false)
        {
            Header("Frame rate cap");
            int[] caps = { 0, 30, 40, 45, 60, 90, 120 };
            Rows(caps.Select(c => MakeCell(c == 0 ? "\uE711" : "\uE916", c == 0 ? "Off" : c.ToString(), () => Request("fpscap", new JsonObject { ["value"] = c }), on: () => (Int("fpscap") ?? 0) == c,
                tip: c == 0 ? "No frame rate cap." : $"Caps games at {c} frames a second: smoother pacing, cooler and longer on battery.")), 4, 60);
        }

        if (Node("rates") is JsonArray { Count: > 1 } rates)
        {
            Header("Refresh rate");
            var hz = rates.Select(n => { try { return n?.GetValue<int>() ?? 0; } catch (Exception) { return 0; } }).Where(n => n > 0).ToList();
            Rows(hz.Select(r => MakeCell("\uE7F4", r + " Hz", () => Request("refresh", new JsonObject { ["hz"] = r }), on: () => Int("refresh") == r, tip: $"Sets the screen to {r} Hz.")), 4, 60);
        }

        Header("More");
        var toggles = new List<Cell> { MakeCell("\uE9D9", "Performance overlay", () => Request("action", new JsonObject { ["id"] = "perf" }), on: () => Bool("toggles.perf"), bar: true, tip: "Shows FPS, power and temperatures over the game.") };
        if (Node("toggles.cpuboost") != null) toggles.Add(MakeCell("\uE945", "CPU boost", () => Request("action", new JsonObject { ["id"] = "cpuboost" }), on: () => Bool("toggles.cpuboost"), bar: true, tip: "Lets the processor run above its base speed. Off saves power."));
        if (Node("toggles.chill") != null) toggles.Add(MakeCell("\uE9CA", "Radeon Chill", () => Request("action", new JsonObject { ["id"] = "chill" }), on: () => Bool("toggles.chill"), bar: true, tip: "Lowers the frame rate when little is moving, to save power."));
        if (Node("toggles.ris") != null) toggles.Add(MakeCell("\uE890", "Sharpening", () => Request("action", new JsonObject { ["id"] = "ris" }), on: () => Bool("toggles.ris"), bar: true, tip: "Radeon Image Sharpening: crisper pictures at lower resolutions."));
        Rows(toggles, 2, 70);
    }

    private Border StatTile(string glyph, string value, string name)
    {
        var g = Glyph(glyph, 14);
        g.Foreground = Solid(_accent);
        var n = Label(name.ToUpperInvariant(), 10, bold: true);
        n.Foreground = Solid(_subtle);
        n.Margin = new Thickness(6, 0, 0, 0);
        var top = new StackPanel { Orientation = Orientation.Horizontal };
        top.Children.Add(g);
        top.Children.Add(n);
        var v = Label(value, 22, bold: true);
        v.Margin = new Thickness(0, 4, 0, 0);
        var stack = new StackPanel();
        stack.Children.Add(top);
        stack.Children.Add(v);
        return new Border { Child = stack, CornerRadius = new CornerRadius(16), Padding = new Thickness(14, 10, 14, 10), Margin = new Thickness(0, 0, 8, 8), Background = Solid(_card), BorderBrush = Solid(_line), BorderThickness = new Thickness(1) };
    }

    /// <summary>Stat tiles three to a row.</summary>
    private sealed class UniformGrid3
    {
        public readonly System.Windows.Controls.Primitives.UniformGrid View = new() { Columns = 3, Margin = new Thickness(0, 0, -8, 4) };
        public bool Wide; // room for four tiles on a row
        public void Fill(IEnumerable<Border> tiles)
        {
            View.Children.Clear();
            foreach (var t in tiles) View.Children.Add(t);
            View.Columns = Wide && (View.Children.Count is 4 or 7 or 8) ? 4 : 3; // no tile left alone on a row
        }
    }

    // ---- Settings (quick settings)

    private static readonly Dictionary<string, string> TileGlyphs = new()
    {
        ["perf"] = "\uE9D9", ["refresh"] = "\uE7F4", ["nightlight"] = "\uE706", ["hdr"] = "\uE91B", ["dnd"] = "\uE708", ["playpause"] = "\uE768",
        ["wifi"] = "\uE701", ["bluetooth"] = "\uE702", ["keyboard"] = "\uE765", ["taskmanager"] = "\uE9F5", ["amdoverlay"] = "\uEC4A", ["screenoff"] = "\uE7E8",
        ["mic"] = "\uE720", ["desktop"] = "\uE7C4", ["amdmetrics"] = "\uE9D2", ["cpuboost"] = "\uE945", ["ris"] = "\uE890", ["chill"] = "\uE9CA",
        ["ledlevel"] = "\uE781", ["airplane"] = "\uE709", ["lights"] = "\uE781", ["padmouse"] = "\uE962",
    };

    private void BuildQuick()
    {
        _list.Add(new SliderRow(this, Bool("muted") == true ? "\uE74F" : "\uE767", "Volume", 0, 100, 5, () => Int("volume"), v => Request("volume", new JsonObject { ["value"] = v }),
            v => Bool("muted") == true ? "Muted" : v + "%", accept: () => Request("mute"), acceptName: "Mute", tip: "A mutes or unmutes the sound.",
            icon: v => Bool("muted") == true ? "\uE74F" : v switch { 0 => "\uE992", <= 33 => "\uE993", <= 66 => "\uE994", _ => "\uE995" }));
        if (Node("brightness") != null)
            _list.Add(new SliderRow(this, "\uE706", "Brightness", 0, 100, 5, () => Int("brightness"), v => Request("brightness", new JsonObject { ["value"] = v }), v => v + "%",
                tip: "A dimmer screen lasts longer on battery.", sun: true));

        if (Node("media") is JsonObject)
        {
            Header("Now playing");
            var card = new Border { CornerRadius = new CornerRadius(18), Padding = new Thickness(16, 12, 16, 12), Margin = new Thickness(0, 0, 0, 10), Background = Solid(_card), BorderBrush = Solid(_line), BorderThickness = new Thickness(1) };
            var row = new StackPanel { Orientation = Orientation.Horizontal };
            var note = Glyph("\uE8D6", 22);
            note.Foreground = Solid(_accent);
            note.Margin = new Thickness(0, 0, 14, 0);
            row.Children.Add(note);
            var title = Label("", 16, bold: true);
            title.TextTrimming = TextTrimming.CharacterEllipsis;
            var artist = Label("", 13);
            artist.Foreground = Solid(_subtle);
            var words = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            words.Children.Add(title);
            words.Children.Add(artist);
            row.Children.Add(words);
            card.Child = row;
            void Song() { title.Text = Str("media.title") ?? ""; artist.Text = Str("media.artist") ?? ""; }
            Song();
            _list.Add(new Static(card, Song));
            Row(64, MakeCell("\uE892", "Previous", () => Request("media", new JsonObject { ["cmd"] = "previous" })),
                    MakeCell("\uE768", "Play / pause", () => Request("media", new JsonObject { ["cmd"] = "toggle" }), text: () => Bool("media.playing") == true ? "Playing" : "Paused"),
                    MakeCell("\uE893", "Next", () => Request("media", new JsonObject { ["cmd"] = "next" })));
        }

        Header("Quick settings");
        var ids = (Node("quick") as JsonArray)?.Select(n => { try { return n?.GetValue<string>(); } catch (Exception) { return null; } }).Where(s => s != null).Select(s => s!).ToList()
                  ?? Settings.WidgetQuickTiles.Select(t => t.Id).ToList();
        var names = Settings.WidgetQuickTiles.ToDictionary(t => t.Id, t => t.Name);
        Rows(ids.Where(names.ContainsKey).Select(id => MakeCell(TileGlyphs.GetValueOrDefault(id, "\uE713"), names[id],
            () => Request("action", new JsonObject { ["id"] = id }), on: () => TileOn(id), text: () => TileText(id))), 3, 84);
        NoteText("The same tiles as the widget's Quick card: choose them in Settings > In-game menu and widget > Widget quick settings.");
        BuildRecordSettings();
    }

    // ---- recording (MainWindow.Recording.cs)

    private bool Recording => _host.RecordState != "off";

    private string? RecordTime() => Int("record.seconds") is int s ? RecordingOverlay.Clock(TimeSpan.FromSeconds(s)) : null;

    private Cell RecordCell()
    {
        string state = Str("record.state") ?? "off";
        return state switch
        {
            // Stopped from in here: the menu isn't in the video, and stays open.
            "on" or "paused" => MakeCell("\uE71A", "Stop recording", () => Request("record"), on: () => true, text: RecordTime, danger: true, tip: "Ends the recording and saves it with your captures."),
            "countdown" => MakeCell("\uE711", "Cancel recording", () => Request("record"), tip: "Calls the recording off before it starts."),
            "saving" => MakeCell("\uE74E", "Saving\u2026", () => { }, blocked: () => "The last recording is still being saved."),
            _ => MakeCell("\uE7C8", "Record", () => Then(() => _host.QuickMenuAction("record"), 350), tip: "Counts down, then records the game with SquareDeck's own recorder. The shortcuts are in the Settings tab."),
        };
    }

    /// <summary>A recording started, paused or ended: shown at once, and the menu stays out of the video.</summary>
    public void RecordingChanged()
    {
        RecordingOverlay.KeepOut(this, Recording);
        if (IsOpen && !_closing) Dispatcher.BeginInvoke(RefreshState);
    }

    private void BuildRecordSettings()
    {
        Header("Recording");
        Func<string?> Now(string id) => () =>
        {
            foreach (var n in Node("record.settings") as JsonArray ?? new JsonArray())
                try { if (n?["id"]?.GetValue<string>() == id) return n["now"]?.GetValue<string>(); } catch (Exception) { }
            return null;
        };
        Cell Choice(string id, string glyph, string name, string tip) =>
            MakeCell(glyph, name, () => Request("recordset", new JsonObject { ["what"] = id }), text: Now(id), bar: true, tip: tip);
        Row(72, Choice("combo", "\uE7FC", "Controller shortcut", "Hold these buttons for half a second over the game to start or stop recording. A goes to the next choice."),
                Choice("key", "\uE765", "Keyboard shortcut", "Starts or stops recording from a keyboard. A goes to the next choice."));
        Row(72, Choice("counter", "\uE7F4", "Counter", "Where the time, Pause and Stop show while recording. They aren't in the video."),
                Choice("countdown", "\uE916", "Countdown", "How long you have to get ready before it records."));
        Row(72, Choice("quality", "\uE714", "Quality", "High and Best record the screen's own resolution. Best makes files about twice as big."));
    }

    private bool? TileOn(string id) => id switch
    {
        "refresh" or "keyboard" or "taskmanager" or "screenoff" or "desktop" or "playpause" or "amdoverlay" or "amdmetrics" => null,
        "ledlevel" => Int("toggles.ledlevel") is int l ? l > 0 : null,
        _ => Bool("toggles." + id),
    };

    private string? TileText(string id) => id switch
    {
        "refresh" => Int("refresh") is int hz ? hz + " Hz" : null,
        "ledlevel" => Int("toggles.ledlevel") is int l ? (Bool("toggles.ledscreen") == true ? "Same as screen" : l > 0 ? l + "%" : "Off") : null,
        _ => null,
    };

    // ---- Device

    private void BuildDevice()
    {
        // The device and its battery, with a bar.
        var card = new Border { CornerRadius = new CornerRadius(22), Padding = new Thickness(18, 16, 18, 18), Margin = new Thickness(0, 0, 0, 12), Background = Solid(_card), BorderBrush = Solid(_line), BorderThickness = new Thickness(1) };
        var stack = new StackPanel();
        var device = Label(Str("device") ?? Handheld.DisplayName, 19, bold: true);
        var line = Label("", 13);
        line.Foreground = Solid(_subtle);
        line.TextWrapping = TextWrapping.Wrap;
        line.Margin = new Thickness(0, 2, 0, 12);
        var track = new Border { Height = 8, CornerRadius = new CornerRadius(4), Background = Solid(_off) };
        var fill = new Border { Height = 8, CornerRadius = new CornerRadius(4), HorizontalAlignment = HorizontalAlignment.Left };
        var meter = new Grid();
        meter.Children.Add(track);
        meter.Children.Add(fill);
        stack.Children.Add(device);
        stack.Children.Add(line);
        stack.Children.Add(meter);
        card.Child = stack;
        void Line()
        {
            var parts = new List<string>();
            if (Int("battery") is int b) parts.Add(b + "% battery");
            if (Bool("plugged") == true) parts.Add(Int("left") is int full ? $"full in {full / 60} h {full % 60:00} min" : "plugged in");
            else if (Int("left") is int left) parts.Add($"about {left / 60} h {left % 60:00} min left");
            if (Bool("saver") == true) parts.Add("battery saver on");
            line.Text = string.Join("  ·  ", parts);
            int pct = Int("battery") ?? 0;
            meter.Visibility = Int("battery") is int ? Visibility.Visible : Visibility.Collapsed;
            fill.Background = Solid(pct < 20 && Bool("plugged") != true ? Red : Bool("plugged") == true ? Green : _accent);
            double w = track.ActualWidth;
            fill.Width = w <= 0 ? 0 : Math.Max(8, w * pct / 100.0);
        }
        track.SizeChanged += (_, _) => Line();
        Line();
        _list.Add(new Static(card, Line));

        if (Node("ally") != null)
        {
            Header(Handheld.DisplayName);
            // The icon is the mode the controller is in now: a mouse, or a gamepad.
            var padMode = MakeCell("\uE7FC", "Gamepad mode", () => Request("action", new JsonObject { ["id"] = "padmouse" }), on: () => Bool("ally.mouse"),
                tip: "Switches the controller between gamepad mode and mouse mode, where it moves the pointer.");
            padMode.Face = () => Bool("ally.mouse") == true ? ("\uE962", "Mouse mode") : ("\uE7FC", "Gamepad mode");
            Row(80, MakeCell("\uE781", "Lights", () => Request("action", new JsonObject { ["id"] = "lights" }), on: () => Bool("ally.lights")),
                    padMode,
                    MakeCell("\uE713", "Settings", () => Then(() => _host.QuickMenuOpenPage("settings"), 120, restore: false), tip: "Opens SquareDeck's settings."));
        }

        Header("Connections");
        Row(80, MakeCell("\uE701", "Wi-Fi", () => Request("action", new JsonObject { ["id"] = "wifi" }), on: () => Bool("toggles.wifi")),
                MakeCell("\uE702", "Bluetooth", () => Request("action", new JsonObject { ["id"] = "bluetooth" }), on: () => Bool("toggles.bluetooth")),
                MakeCell("\uE709", "Airplane", () => Request("action", new JsonObject { ["id"] = "airplane" }), on: () => Bool("toggles.airplane")));
        Row(80, MakeCell("\uE708", "Do not disturb", () => Request("action", new JsonObject { ["id"] = "dnd" }), on: () => Bool("toggles.dnd"), tip: "Holds notifications back while you play."),
                MakeCell("\uE706", "Night light", () => Request("action", new JsonObject { ["id"] = "nightlight" }), on: () => Bool("toggles.nightlight"), tip: "Warmer colors, easier on the eyes at night."),
                MakeCell("\uE91B", "HDR", () => Request("action", new JsonObject { ["id"] = "hdr" }), on: () => Bool("toggles.hdr")));

        Header("This menu");
        var s = _host.Settings;
        // 10.9.9: the menu's own sounds and vibration while you move around in it.
        Row(72, MakeCell("\uE767", "Sounds", () => { s.QuickMenuSounds = !s.QuickMenuSounds; s.Save(); _soundsOn = s.QuickMenuSounds; if (_soundsOn) UiSound.Select(); },
                on: () => s.QuickMenuSounds, bar: true, tip: "The menu's sounds as you move, choose and go back. SquareDeck's own sounds follow Settings > Sound."),
            MakeCell("\uE7F8", "Vibration", () => { s.QuickMenuVibration = !s.QuickMenuVibration; s.Save(); if (s.QuickMenuVibration) _host.QuickMenuRumble("select"); },
                on: () => s.QuickMenuVibration, bar: true, tip: "The controller's taps and ticks in this menu. How strong they are follows Settings > Controller."));
        Row(72, MakeCell("\uE769", "Pause when opened", () => { s.QuickMenuPause = !s.QuickMenuPause; s.Save(); if (s.QuickMenuPause) _ = PauseAsync(quiet: true); else _host.QuickMenuUnpause(); },
                on: () => s.QuickMenuPause, bar: true, tip: "The game is held still while this menu is open, so only the menu reacts to the controller. Games with anti-cheat keep running."),
            MakeCell(s.QuickMenuSide == "right" ? "\uE76B" : "\uE76C", "Side", () =>
            {
                s.QuickMenuSide = s.QuickMenuSide == "right" ? "left" : "right";
                s.Save();
                CloseMenu(restore: false, () => Dispatcher.BeginInvoke(() => OpenMenu(tab: DeviceTab)));
            }, text: () => s.QuickMenuSide == "right" ? "Right" : "Left", bar: true, tip: "Which side of the screen the menu slides in from."));
        Row(72, MakeCell("\uE8BC", "Opens on", () =>
            {
                // Each press goes to the next: the tabs shown, then where it was left.
                var choices = _tabs.Select(t => t.Key).Append("last").ToList();
                s.QuickMenuStart = choices[(choices.IndexOf(s.QuickMenuStart) + 1) % choices.Count];
                s.Save();
                foreach (var item in _list) item.Refresh();
            }, text: () => QuickMenuTabs.StartName(s), bar: true, tip: "The tab this menu opens on: always the same one, or the one you left it on. Settings > In-game menu also moves and hides tabs."),
            MakeCell("\uE71D", "Apps", () => { s.QuickMenuApps = !s.QuickMenuApps; s.Save(); foreach (var item in _list) item.Refresh(); },
                on: () => s.QuickMenuApps, bar: true, tip: "The four apps you opened last, under Recently Played on the Game tab."));
        Row(72, MakeCell("\uE8D6", "Spotify tab", () =>
            {
                s.QuickMenuSpotify = !s.QuickMenuSpotify;
                s.Save();
                SetTabs();
                PaintTabs();
                PlaceTabPill(animate: false);
            }, on: () => s.QuickMenuSpotify, bar: true, tip: "The Spotify tab after this one: your playlists and songs, played by SquareDeck while you play."),
            MakeCell("\uE8A7", "Game Bar widget", () =>
            {
                s.InGameMenu = "widget";
                s.Save();
                Then(() => _host.OpenGameBarWidget(), 300);
            }, text: () => "Use it instead", bar: true, confirm: "Press A again to switch", tip: "The summon buttons open SquareDeck's Xbox Game Bar widget instead of this menu. Change it back in Settings > In-game menu and widget."));
    }

    // ---------------------------------------------------------------- looks

    private void Colorize()
    {
        Switch2Settings.Refresh();
        _bg = Switch2Settings.Background;
        _card = Switch2Settings.Card;
        _line = Switch2Settings.Line;
        _text = Switch2Settings.Text;
        _subtle = Switch2Settings.Subtle;
        _off = Switch2Settings.Off;
        _accent = Switch2Settings.Blue;
        _cardHi = Mix(_card, _text, 0.07);
        _glow = new DropShadowEffect { Color = _accent, BlurRadius = 22, ShadowDepth = 0, Opacity = 0.5 };
        _glow.Freeze();
        _glowRed = new DropShadowEffect { Color = Red, BlurRadius = 22, ShadowDepth = 0, Opacity = 0.55 };
        _glowRed.Freeze();
        Switch2Settings.ApplyColors(_root);
        // Glass: the panel is a little see-through, with a soft light at its top.
        var glass = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(0, 1) };
        glass.GradientStops.Add(new GradientStop(Color.FromArgb(0xF0, Mix(_bg, _accent, 0.06).R, Mix(_bg, _accent, 0.06).G, Mix(_bg, _accent, 0.06).B), 0));
        glass.GradientStops.Add(new GradientStop(Color.FromArgb(0xF6, _bg.R, _bg.G, _bg.B), 0.35));
        glass.GradientStops.Add(new GradientStop(Color.FromArgb(0xFA, _bg.R, _bg.G, _bg.B), 1));
        _panel.Background = glass;
        _panel.BorderBrush = Solid(_line);
        _panel.Effect = null;
        _shadow.Background = Solid(_bg);
        _shadow.Effect ??= new DropShadowEffect { BlurRadius = 48, ShadowDepth = 0, Opacity = 0.6 };
        var scrim = new LinearGradientBrush { StartPoint = new Point(_host.Settings.QuickMenuSide == "right" ? 1 : 0, 0), EndPoint = new Point(_host.Settings.QuickMenuSide == "right" ? 0 : 1, 0) };
        scrim.GradientStops.Add(new GradientStop(Color.FromArgb(0xA8, 0, 0, 0), 0));
        scrim.GradientStops.Add(new GradientStop(Color.FromArgb(0x55, 0, 0, 0), 1));
        _scrim.Background = scrim;
        foreach (var t in new[] { _clock, _battery }) t.Foreground = Solid(_text);
        _date.Foreground = Solid(_subtle);
        _tip.Foreground = Solid(_subtle);
        _footer.BorderBrush = Solid(_line);
        _footer.Background = Solid(Color.FromArgb(0x60, _card.R, _card.G, _card.B));
        _closeButton.Background = Solid(_card);
        if (_closeButton.Child is TextBlock x) x.Foreground = Solid(_text);
        _noteBox.Background = Solid(_accent);
        _noteBox.Effect = new DropShadowEffect { Color = _accent, BlurRadius = 20, ShadowDepth = 0, Opacity = 0.5 };
        _note.Foreground = Solid(_bg);
        Resources["FgBrush"] = Solid(_text);
        Resources["SubtleBrush"] = Solid(_subtle);
    }

    private void ShowNote(string text)
    {
        if (!IsOpen || string.IsNullOrWhiteSpace(text)) return;
        _note.Text = text;
        var show = new DoubleAnimationUsingKeyFrames();
        show.KeyFrames.Add(new LinearDoubleKeyFrame(1, KeyTime.FromTimeSpan(TimeSpan.FromSeconds(0.18))));
        show.KeyFrames.Add(new LinearDoubleKeyFrame(1, KeyTime.FromTimeSpan(TimeSpan.FromSeconds(2.6))));
        show.KeyFrames.Add(new LinearDoubleKeyFrame(0, KeyTime.FromTimeSpan(TimeSpan.FromSeconds(3.0))));
        _noteBox.BeginAnimation(OpacityProperty, show);
    }

    private static readonly FontFamily IconFont = new("Segoe Fluent Icons, Segoe MDL2 Assets");

    /// <summary>10.9.9: the menu's sounds follow its own switch (Device > This menu > Sounds).</summary>
    private static bool _soundsOn = true;
    private static void Sound(Action play) { if (_soundsOn) play(); }

    /// <summary>
    /// 10.9.9: a title too long for its card scrolls slowly to its end and back, with a rest at each end; one that fits
    /// stays still. Reduce motion keeps it still, cut with "…".
    /// </summary>
    private static FrameworkElement Scrolling(TextBlock text)
    {
        if (Theme.ReduceMotion) { text.TextTrimming = TextTrimming.CharacterEllipsis; return text; }
        text.TextTrimming = TextTrimming.None;
        text.TextWrapping = TextWrapping.NoWrap;
        var margin = text.Margin;
        text.Margin = new Thickness(0);
        var shift = new TranslateTransform();
        text.RenderTransform = shift;
        var canvas = new Canvas { ClipToBounds = true, Margin = margin, HorizontalAlignment = HorizontalAlignment.Stretch };
        canvas.Children.Add(text);
        void Fit()
        {
            text.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            canvas.Height = text.DesiredSize.Height;
            double over = text.DesiredSize.Width - canvas.ActualWidth;
            shift.BeginAnimation(TranslateTransform.XProperty, null);
            shift.X = 0;
            if (canvas.ActualWidth <= 0 || over <= 2) return;
            double travel = over + 6, seconds = Math.Max(1.5, travel / 38); // about 38 pixels a second
            var go = new DoubleAnimationUsingKeyFrames { RepeatBehavior = RepeatBehavior.Forever };
            go.KeyFrames.Add(new LinearDoubleKeyFrame(0, KeyTime.FromTimeSpan(TimeSpan.FromSeconds(1.6))));
            go.KeyFrames.Add(new EasingDoubleKeyFrame(-travel, KeyTime.FromTimeSpan(TimeSpan.FromSeconds(1.6 + seconds)), new SineEase { EasingMode = EasingMode.EaseInOut }));
            go.KeyFrames.Add(new LinearDoubleKeyFrame(-travel, KeyTime.FromTimeSpan(TimeSpan.FromSeconds(3.0 + seconds))));
            go.KeyFrames.Add(new EasingDoubleKeyFrame(0, KeyTime.FromTimeSpan(TimeSpan.FromSeconds(3.0 + seconds * 1.6)), new SineEase { EasingMode = EasingMode.EaseInOut }));
            shift.BeginAnimation(TranslateTransform.XProperty, go);
        }
        canvas.SizeChanged += (_, e) => { if (Math.Abs(e.NewSize.Width - e.PreviousSize.Width) > 0.5) Fit(); };
        canvas.Loaded += (_, _) => Fit();
        // A height before the first layout, so the card doesn't jump.
        text.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        canvas.Height = text.DesiredSize.Height;
        return canvas;
    }

    private static SolidColorBrush Solid(Color c)
    {
        var b = new SolidColorBrush(c);
        b.Freeze();
        return b;
    }

    private static Color Mix(Color a, Color b, double t) =>
        Color.FromArgb(a.A, (byte)(a.R + (b.R - a.R) * t), (byte)(a.G + (b.G - a.G) * t), (byte)(a.B + (b.B - a.B) * t));

    private static Color Lighten(Color c, double t) => Mix(c, Colors.White, t);

    private static TextBlock Glyph(string glyph, double size) => new() { Text = glyph, FontFamily = IconFont, FontSize = size, VerticalAlignment = VerticalAlignment.Center };

    private static TextBlock Label(string text, double size, bool bold = false)
    {
        var t = new TextBlock { Text = text, FontSize = size, FontWeight = bold ? FontWeights.SemiBold : FontWeights.Normal, VerticalAlignment = VerticalAlignment.Center };
        t.SetResourceReference(TextBlock.ForegroundProperty, "FgBrush");
        return t;
    }

    private static string Trim(string? text, int max) => text == null ? "" : text.Length > max ? text[..(max - 1)] + "…" : text;

    private static string Ago(DateTime at)
    {
        var span = DateTime.Now - at;
        if (span.TotalMinutes < 1) return "just now";
        if (span.TotalMinutes < 60) return $"{(int)span.TotalMinutes} min ago";
        if (span.TotalHours < 24) return $"{(int)span.TotalHours} h ago";
        return at.ToString("MMM d");
    }

    // ---------------------------------------------------------------- Windows plumbing

    [DllImport("user32.dll")] private static extern int GetWindowLong(IntPtr hwnd, int index);
    [DllImport("user32.dll")] private static extern int SetWindowLong(IntPtr hwnd, int index, int value);
    [DllImport("user32.dll")] private static extern IntPtr MonitorFromWindow(IntPtr hwnd, uint flags);
    [DllImport("user32.dll")] private static extern bool GetMonitorInfo(IntPtr monitor, ref MonitorInfo info);
    [StructLayout(LayoutKind.Sequential)] private struct RectI { public int Left, Top, Right, Bottom; }
    [StructLayout(LayoutKind.Sequential)] private struct MonitorInfo { public int Size; public RectI Monitor, Work; public uint Flags; }

    private const int GWL_EXSTYLE = -20, WS_EX_TOOLWINDOW = 0x80, WS_EX_NOACTIVATE = 0x08000000;

    /// <summary>Kept out of Alt+Tab and the taskbar.</summary>
    private void SetToolWindow()
    {
        var h = new WindowInteropHelper(this).Handle;
        if (h != IntPtr.Zero) SetWindowLong(h, GWL_EXSTYLE, GetWindowLong(h, GWL_EXSTYLE) | WS_EX_TOOLWINDOW);
    }

    /// <summary>With "takes the controller" off, the menu floats over the game without taking the focus.</summary>
    private void SetNoActivate(bool on)
    {
        var h = new WindowInteropHelper(this).EnsureHandle();
        int ex = GetWindowLong(h, GWL_EXSTYLE) | WS_EX_TOOLWINDOW;
        SetWindowLong(h, GWL_EXSTYLE, on ? ex | WS_EX_NOACTIVATE : ex & ~WS_EX_NOACTIVATE);
    }

    /// <summary>The screen the window in front is on (in WPF units), or the main screen.</summary>
    private Rect ScreenOf(IntPtr window)
    {
        try
        {
            var monitor = MonitorFromWindow(window != IntPtr.Zero ? window : new WindowInteropHelper(_host).Handle, 2);
            var info = new MonitorInfo { Size = Marshal.SizeOf<MonitorInfo>() };
            if (GetMonitorInfo(monitor, ref info))
            {
                var dpi = VisualTreeHelper.GetDpi(_host);
                return new Rect(info.Monitor.Left / dpi.DpiScaleX, info.Monitor.Top / dpi.DpiScaleY,
                    (info.Monitor.Right - info.Monitor.Left) / dpi.DpiScaleX, (info.Monitor.Bottom - info.Monitor.Top) / dpi.DpiScaleY);
            }
        }
        catch (Exception) { }
        return new Rect(0, 0, SystemParameters.PrimaryScreenWidth, SystemParameters.PrimaryScreenHeight);
    }

    /// <summary>Processor and memory use, read cheaply once a second while the menu is open.</summary>
    /// <summary>How busy the graphics chip is, as Task Manager's 3D graph shows it. Read away from the menu's own thread, about once a second.</summary>
    private sealed class GpuMeter
    {
        private HardwareMonitor? _monitor;
        private bool _busy, _skip;
        private int _missed;
        private DateTime _at;

        public double? Percent { get; private set; }

        /// <summary>False once Windows has turned out not to have this reading.</summary>
        public bool Known => Percent != null || _missed < 5;

        /// <summary>The menu opened: the last number is old, and the first new one would be the average since then.</summary>
        public void Restart() { Percent = null; _missed = 0; _skip = _monitor != null; _at = default; }

        public async void Sample()
        {
            if (_busy || DateTime.UtcNow - _at < TimeSpan.FromMilliseconds(700)) return;
            _busy = true;
            _at = DateTime.UtcNow;
            bool skip = _skip;
            _skip = false;
            try
            {
                double? use = await Task.Run(() => (_monitor ??= new HardwareMonitor(gpuOnly: true)).Sample().Gpu);
                if (skip || _skip) return;
                if (use is double u) { Percent = u; _missed = 0; } else _missed++;
            }
            catch (Exception) { _missed++; }
            finally { _busy = false; }
        }
    }

    private sealed class CpuMeter
    {
        [DllImport("kernel32.dll")] private static extern bool GetSystemTimes(out long idle, out long kernel, out long user);
        [DllImport("kernel32.dll")] private static extern bool GlobalMemoryStatusEx(ref MemoryStatus status);
        [StructLayout(LayoutKind.Sequential)]
        private struct MemoryStatus { public uint Length, MemoryLoad; public ulong TotalPhys, AvailPhys, TotalPageFile, AvailPageFile, TotalVirtual, AvailVirtual, AvailExtendedVirtual; }

        private long _idle, _kernel, _user;
        public double? Percent { get; private set; }
        public double? MemoryPercent { get; private set; }

        public void Sample()
        {
            try
            {
                if (GetSystemTimes(out var idle, out var kernel, out var user))
                {
                    long total = (kernel - _kernel) + (user - _user), idleDelta = idle - _idle;
                    if (_kernel != 0 && total > 0) Percent = Math.Clamp(100.0 * (total - idleDelta) / total, 0, 100);
                    (_idle, _kernel, _user) = (idle, kernel, user);
                }
                var mem = new MemoryStatus { Length = (uint)Marshal.SizeOf<MemoryStatus>() };
                if (GlobalMemoryStatusEx(ref mem)) MemoryPercent = mem.MemoryLoad;
            }
            catch (Exception) { }
        }
    }
}
