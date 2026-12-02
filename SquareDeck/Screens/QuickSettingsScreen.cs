using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Microsoft.Win32;
using SquareDeck.Services;
using Windows.Devices.Radios;

namespace SquareDeck.Screens;

/// <summary>
/// Quick settings: a panel that slides in from the left (View button, Q, or the top-bar icon). The time and battery
/// at the top, a grid of tiles that light up in the highlight color when on (Wi-Fi, Bluetooth, airplane mode, night
/// light, mute, settings), sliders for volume, brightness and TDP, and the power menu at the bottom.
/// It follows the UI style's colors and corners.
/// </summary>
public sealed class QuickSettingsScreen : Screen
{
    private readonly Slider _volume, _brightness;
    private readonly TextBlock _volumeText, _brightnessText, _clock, _date, _battery, _batteryGlyph;
    private readonly Border _brightnessRow;
    private readonly System.Windows.Threading.DispatcherTimer _brightnessApply = new() { Interval = TimeSpan.FromMilliseconds(350) };
    private readonly System.Windows.Threading.DispatcherTimer _tick = new() { Interval = TimeSpan.FromSeconds(15) };
    private readonly QuickTile _wifiTile, _bluetoothTile, _airplaneTile, _nightTile, _muteTile;
    private readonly Border _sheet;
    private readonly string _side = "center";
    private bool? _wifi, _bluetooth;
    private bool _syncing;           // true while we set a slider ourselves, so that isn't treated as the user
    private bool _brightnessReady;

    public override bool IsDialog => true;

    /// <summary>Corners that suit the UI style: round, or nearly square for the sharp-cornered styles.</summary>
    internal static double Round(double usual) => Theme.TileCorner <= 4 ? Math.Min(usual, Theme.TileCorner + 2) : usual;

    public QuickSettingsScreen()
    {
        RumbleOnMove();
        var panel = new StackPanel();

        // ---- the time, the date, and the battery
        var top = new DockPanel { Margin = new Thickness(4, 0, 4, 18) };
        var batteryRow = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        _batteryGlyph = Ui.Glyph("\uE83F", 20, "FgBrush");
        _batteryGlyph.Margin = new Thickness(0, 0, 8, 0);
        _batteryGlyph.VerticalAlignment = VerticalAlignment.Center;
        _battery = Ui.Text("", 18, "FgBrush", bold: true);
        _battery.VerticalAlignment = VerticalAlignment.Center;
        batteryRow.Children.Add(_batteryGlyph);
        batteryRow.Children.Add(_battery);
        DockPanel.SetDock(batteryRow, Dock.Right);
        top.Children.Add(batteryRow);
        var when = new StackPanel();
        _clock = Ui.Text("", 40, "FgBrush", bold: true);
        _date = Ui.Text("", 15, "SubtleBrush");
        when.Children.Add(_clock);
        when.Children.Add(_date);
        top.Children.Add(when);
        panel.Children.Add(top);

        // ---- toggles
        var grid = new System.Windows.Controls.Primitives.UniformGrid { Columns = 3, Margin = new Thickness(-5, 0, -5, 0) };
        _wifiTile = new QuickTile("\uE701", "Wi-Fi");
        _wifiTile.Click += async (_, _) => { if (_wifi != null) await SetRadiosAsync(!_wifi.Value, null); };
        _wifiTile.Hold += () => Host.Push(new WifiScreen());
        _bluetoothTile = new QuickTile("\uE702", "Bluetooth");
        _bluetoothTile.Click += async (_, _) => { if (_bluetooth != null) await SetRadiosAsync(null, !_bluetooth.Value); };
        _bluetoothTile.Hold += () => Host.Push(new BluetoothScreen());
        _airplaneTile = new QuickTile("\uE709", "Airplane");
        _airplaneTile.Click += async (_, _) =>
        {
            // Windows has no public switch for its own airplane mode; this turns both radios off (or back on).
            bool anyOn = _wifi == true || _bluetooth == true;
            await SetRadiosAsync(!anyOn, !anyOn);
        };
        _nightTile = new QuickTile("\uE708", "Night light");
        _nightTile.Click += async (_, _) =>
        {
            if (NightLight.IsOn is bool on && NightLight.Set(!on))
            {
                await Task.Delay(300);
                ShowNight();
            }
            else ProcessUtil.Open("ms-settings:nightlight");
        };
        _muteTile = new QuickTile("\uE74F", "Mute");
        _muteTile.Click += (_, _) => { Audio.SetMute(!Audio.GetMute()); ShowAudio(); };
        var settings = new QuickTile("\uE713", "Settings");
        settings.Set(false, "All settings");
        settings.Click += (_, _) => { Host.Pop(this); Host.Push(new SettingsScreen()); };
        foreach (var t in new[] { _wifiTile, _bluetoothTile, _airplaneTile, _nightTile, _muteTile, settings }) grid.Children.Add(t);
        panel.Children.Add(grid);

        // ---- sliders
        var sliders = new StackPanel { Margin = new Thickness(0, 14, 0, 0) };
        var volumeRow = Ui.SliderRow("Volume", "\uE767", out _volume, out _volumeText);
        sliders.Children.Add(Slim(volumeRow));
        _brightnessRow = Slim(Ui.SliderRow("Brightness", "\uE706", out _brightness, out _brightnessText));
        _brightnessRow.Visibility = Visibility.Collapsed; // shown once we know the screen supports it
        sliders.Children.Add(_brightnessRow);
        // The last known level shows at once; LoadAsync corrects it once the current level is read.
        if (Brightness.Last is int lastLevel && Brightness.Supported != false)
        {
            _syncing = true;
            _brightness.Value = lastLevel;
            _syncing = false;
            _brightnessRow.Visibility = Visibility.Visible;
            _brightnessReady = true;
        }

        // TDP, when TDP control is set up and on: for now only (until the game closes, or the launcher restarts).
        if (TdpControl.Ready && TdpControl.Chip is { } chip)
        {
            var tdpRow = Ui.SliderRow("TDP", "\uEC4A", out var tdp, out var tdpText);
            tdp.Minimum = chip.Min;
            tdp.Maximum = chip.Max;
            tdp.SmallChange = 1;
            tdp.LargeChange = 5;
            tdp.IsSnapToTickEnabled = true;
            tdp.TickFrequency = 1;
            tdp.Value = TdpControl.EffectiveWatts;
            tdpText.Text = TdpControl.EffectiveWatts + " W";
            tdp.ValueChanged += (_, e) =>
            {
                int w = (int)Math.Round(e.NewValue);
                tdpText.Text = w + " W";
                TdpControl.SetSessionWatts(w);
            };
            sliders.Children.Add(Slim(tdpRow));
        }
        panel.Children.Add(sliders);

        // ---- power, along the bottom
        var power = new Button { Style = Ui.StyleOf("PanelButton"), HorizontalAlignment = HorizontalAlignment.Stretch, Margin = new Thickness(0, 16, 0, 0) };
        var powerRow = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center };
        powerRow.Children.Add(new TextBlock { Text = "\uE7E8", FontFamily = Ui.IconFont, FontSize = 16, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 1, 10, 0) });
        powerRow.Children.Add(new TextBlock { Text = "Power", VerticalAlignment = VerticalAlignment.Center });
        power.Content = powerRow;
        power.Click += (_, _) => { Host.Pop(this); _ = Host.PowerMenuAsync(); };
        panel.Children.Add(power);

        _volume.ValueChanged += (_, e) =>
        {
            _volumeText.Text = (int)e.NewValue + "%";
            if (!_syncing) Audio.SetVolume((int)e.NewValue);
        };
        _brightness.ValueChanged += (_, e) =>
        {
            _brightnessText.Text = (int)e.NewValue + "%";
            if (_syncing || !_brightnessReady) return;
            // Setting brightness is slow, so wait until the slider stops moving.
            _brightnessApply.Stop();
            _brightnessApply.Start();
        };
        _brightnessApply.Tick += async (_, _) =>
        {
            _brightnessApply.Stop();
            await Brightness.SetAsync((int)_brightness.Value);
        };
        _tick.Tick += (_, _) => ShowClock();

        // A sheet on the left, over the dimmed screen.
        _sheet = new Border
        {
            Width = 470, Padding = new Thickness(26, 24, 26, 24), Margin = new Thickness(18, 18, 0, 18),
            CornerRadius = new CornerRadius(Round(24)),
            HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top,
            Child = panel, RenderTransform = new System.Windows.Media.TranslateTransform(),
            Effect = Perf.Active ? null : new System.Windows.Media.Effects.DropShadowEffect { BlurRadius = 40, ShadowDepth = 0, Opacity = 0.45 }
        };
        _sheet.SetResourceReference(Border.BackgroundProperty, "DialogBrush");
        _sheet.SetResourceReference(Border.BorderBrushProperty, "PanelStroke");
        _sheet.SetResourceReference(Border.BorderThicknessProperty, "PanelStrokeThickness");
        // Where the sheet sits and how it's drawn follow the look: a drawer from the left (ubiquity), a panel down the
        // right like a console's guide (SquareDeck, X Dash), a sheet along the bottom (Orbit), or floating (the rest).
        _side = LookChrome.SheetSide(power: false);
        switch (_side)
        {
            case "bottom":
                break;
            default:
                // A full-height blade the same size as the Wi-Fi / Bluetooth blade on the home screen (520 wide), on
                // the side the look puts it (floating looks: the left).
                if (_side is not ("left" or "right")) _side = "left";
                _sheet.Width = 520;
                _sheet.Margin = new Thickness(0);
                _sheet.VerticalAlignment = VerticalAlignment.Stretch;
                _sheet.HorizontalAlignment = _side == "left" ? HorizontalAlignment.Left : HorizontalAlignment.Right;
                _sheet.Padding = new Thickness(30, 34, 30, 26);
                _sheet.CornerRadius = _side == "left" ? new CornerRadius(0, Round(26), Round(26), 0) : new CornerRadius(Round(26), 0, 0, Round(26));
                break;
        }
        switch (_side)
        {
            case "left":
            case "right":
                break;
            case "bottom":
                _sheet.Margin = new Thickness(0);
                _sheet.Width = 620;
                _sheet.HorizontalAlignment = HorizontalAlignment.Center;
                _sheet.VerticalAlignment = VerticalAlignment.Bottom;
                _sheet.Padding = new Thickness(36, 30, 36, 30);
                break;
        }
        LookChrome.StyleSheet(_sheet);
        SkinSheet(_sheet);
        if (Switch2Pages.SystemOn)
        {
            // Switch 2 style (Experimental): the sheet in the page color of the UI style, no outline; the sliders on
            // thin lines; Power as a plain row.
            Switch2Settings.ApplyColors(this);
            _sheet.Background = new System.Windows.Media.SolidColorBrush(Switch2Settings.Background);
            _sheet.BorderThickness = new Thickness(0);
            foreach (var row in sliders.Children.OfType<Border>())
            {
                row.Background = System.Windows.Media.Brushes.Transparent;
                row.CornerRadius = new CornerRadius(0);
                row.SetResourceReference(Border.BorderBrushProperty, "S2Line");
                row.BorderThickness = new Thickness(0, 0, 0, 1);
                row.Padding = new Thickness(6, 12, 6, 12);
            }
            power.Style = Switch2Settings.RowStyle;
            power.MinHeight = 56;
            power.HorizontalContentAlignment = HorizontalAlignment.Center;
        }
        var backdrop = new Grid { Background = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromArgb(0x70, 0, 0, 0)) };
        backdrop.Children.Add(_sheet);
        Content = backdrop;
    }

    /// <summary>The slider rows, a little tighter and rounder than on the settings pages.</summary>
    private static Border Slim(Border row)
    {
        row.CornerRadius = new CornerRadius(Round(16));
        row.Padding = new Thickness(14, 8, 14, 8);
        row.Margin = new Thickness(0, 4, 0, 4);
        if (row.Child is Grid g && g.ColumnDefinitions.Count > 1) g.ColumnDefinitions[1].Width = new GridLength(112);
        LookChrome.PaintFace(row, Array.Empty<TextBlock>(), on: false, focused: false);
        if (Ui.SkinBrush(row, "panel") is { } art) { row.Background = art; row.CornerRadius = new CornerRadius(0); } // an Advanced style's row artwork (it draws its own corners)
        return row;
    }

    /// <summary>
    /// An Advanced style's pop-up artwork behind a sheet or card (quick settings, the power menu), with room under
    /// a title bar when the artwork has one. Basic styles keep their plain background.
    /// </summary>
    internal static void SkinSheet(Border sheet)
    {
        if (Ui.SkinBrush(sheet, "dialog") is not { } art) return;
        sheet.Background = art;
        sheet.CornerRadius = new CornerRadius(0);
        sheet.BorderThickness = new Thickness(0);
        if (Skins.Current is { DialogPad: > 0 } titled)
            sheet.Padding = new Thickness(sheet.Padding.Left, sheet.Padding.Top + titled.DialogPad, sheet.Padding.Right, sheet.Padding.Bottom);
    }

    public override void OnShown()
    {
        ShowClock();
        ShowAudio();
        ShowNight();
        _tick.Start();
        _ = LoadAsync();
        if (!Theme.ReduceMotion && _sheet.RenderTransform is System.Windows.Media.TranslateTransform slide)
        {
            var ease = new System.Windows.Media.Animation.CubicEase { EasingMode = System.Windows.Media.Animation.EasingMode.EaseOut };
            bool edge = _side is "left" or "right" or "bottom";
            double from = _side switch { "left" => -(_sheet.Width + 20), "right" => _sheet.Width + 20, "bottom" => 420, _ => -80 };
            slide.BeginAnimation(_side == "bottom" ? System.Windows.Media.TranslateTransform.YProperty : System.Windows.Media.TranslateTransform.XProperty,
                new System.Windows.Media.Animation.DoubleAnimation(from, 0, TimeSpan.FromMilliseconds(edge ? 260 : 220)) { EasingFunction = ease });
            _sheet.BeginAnimation(OpacityProperty, new System.Windows.Media.Animation.DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(180)));
        }
    }

    public override void OnResumed()
    {
        _ = ShowRadiosAsync(); // back from the Wi-Fi or Bluetooth page
    }

    public override void OnClosed()
    {
        _brightnessApply.Stop();
        _tick.Stop();
    }

    public override void FocusDefault() => _wifiTile.Focus();

    private void ShowClock()
    {
        var now = DateTime.Now;
        _clock.Text = now.ToString("t");
        _date.Text = now.ToString("dddd, MMMM d");
        var battery = Battery.GetPercent();
        _battery.Text = battery == null ? "" : battery + "%";
        _batteryGlyph.Visibility = battery == null ? Visibility.Collapsed : Visibility.Visible;
        // Battery glyphs, from empty (E850) to nine tenths (E859), and full (E83F).
        if (battery is int b) _batteryGlyph.Text = b >= 100 ? "\uE83F" : ((char)(0xE850 + Math.Clamp(b / 10, 0, 9))).ToString();
        if (battery is <= 15) _battery.SetResourceReference(TextBlock.ForegroundProperty, "AccentBrush");
    }

    private void ShowNight()
    {
        bool? on = NightLight.IsOn;
        _nightTile.Set(on == true, on switch { true => "On", false => "Off", _ => "Settings" });
    }

    private void ShowAudio()
    {
        _syncing = true;
        var volume = Audio.GetVolume();
        _volume.IsEnabled = volume != null;
        _volume.Value = volume ?? 0;
        _volumeText.Text = volume == null ? "—" : volume + "%";
        bool muted = Audio.GetMute();
        _muteTile.Set(muted, muted ? "Sound off" : "Sound on");
        _syncing = false;
    }

    private async Task LoadAsync()
    {
        // Brightness first: the slider is what you see; the radios take longer to read.
        var brightness = await Brightness.GetAsync();
        if (brightness != null)
        {
            _syncing = true;
            _brightness.Value = brightness.Value;
            _syncing = false;
            _brightnessRow.Visibility = Visibility.Visible;
            _brightnessReady = true;
        }
        else
        {
            _brightnessRow.Visibility = Visibility.Collapsed;
            _brightnessReady = false;
        }
        await ShowRadiosAsync();
    }

    private async Task ShowRadiosAsync()
    {
        _wifi = await NetworkService.GetRadioStateAsync(RadioKind.WiFi);
        _bluetooth = await NetworkService.GetRadioStateAsync(RadioKind.Bluetooth);
        string wifiName = "On";
        if (_wifi == true)
        {
            try { if ((await NetworkService.GetStatusAsync()).WifiBars != null) wifiName = "Connected"; } catch (Exception) { }
        }
        _wifiTile.Set(_wifi == true, _wifi == null ? "Not available" : _wifi.Value ? wifiName : "Off");
        _bluetoothTile.Set(_bluetooth == true, _bluetooth == null ? "Not available" : _bluetooth.Value ? "On" : "Off");
        bool hasRadio = _wifi != null || _bluetooth != null;
        bool airplane = hasRadio && _wifi != true && _bluetooth != true;
        _airplaneTile.Set(airplane, !hasRadio ? "Not available" : airplane ? "On" : "Off");
    }

    private async Task SetRadiosAsync(bool? wifi, bool? bluetooth)
    {
        if (wifi != null && _wifi != null) await NetworkService.SetRadioAsync(RadioKind.WiFi, wifi.Value);
        if (bluetooth != null && _bluetooth != null) await NetworkService.SetRadioAsync(RadioKind.Bluetooth, bluetooth.Value);
        await ShowRadiosAsync();
    }

    public override bool OnAction(NavAction action)
    {
        // Y on a tile: its full page (Wi-Fi networks, Bluetooth devices).
        if (action == NavAction.Y && System.Windows.Input.Keyboard.FocusedElement is QuickTile { } tile) { tile.RaiseHold(); return true; }
        return false;
    }
}

/// <summary>
/// A quick-settings tile: an icon, a name and its state. Filled with the highlight color when on, quiet glass when
/// off, and it grows a little and gets a ring when highlighted.
/// </summary>
public sealed class QuickTile : Button
{
    private readonly Border _face;
    private readonly TextBlock _glyph, _label, _state;
    private readonly System.Windows.Media.ScaleTransform _scale = new(1, 1);
    private bool _on;

    /// <summary>Y on the tile (or a right click): its full settings page.</summary>
    public event Action? Hold;

    private readonly System.Windows.Media.Brush? _art;

    public QuickTile(string glyph, string label)
    {
        Style = Ui.StyleOf("BareButton");
        Focusable = true; // the bare style can't take the highlight by itself; the controller needs it to
        Margin = new Thickness(5);
        FocusVisualStyle = null;
        _glyph = new TextBlock { Text = glyph, FontFamily = Ui.IconFont, FontSize = 24, Margin = new Thickness(0, 0, 0, 10) };
        _label = Ui.Text(label, 16, bold: true);
        _label.TextTrimming = TextTrimming.CharacterEllipsis;
        _state = Ui.Text("", 13);
        _state.TextTrimming = TextTrimming.CharacterEllipsis;
        var stack = new StackPanel();
        stack.Children.Add(_glyph);
        stack.Children.Add(_label);
        stack.Children.Add(_state);
        _face = new Border
        {
            Height = 112, Padding = new Thickness(16, 14, 12, 12), CornerRadius = new CornerRadius(QuickSettingsScreen.Round(18)),
            BorderThickness = new Thickness(3), BorderBrush = System.Windows.Media.Brushes.Transparent, Child = stack,
            RenderTransformOrigin = new Point(0.5, 0.5), RenderTransform = _scale
        };
        Content = _face;
        _art = Ui.SkinBrush(_face, "button");
        Paint();
        GotKeyboardFocus += (_, _) => Highlight(true);
        LostKeyboardFocus += (_, _) => Highlight(false);
        MouseRightButtonUp += (_, e) => { e.Handled = true; RaiseHold(); };
    }

    internal void RaiseHold() => Hold?.Invoke();

    public void Set(bool on, string state)
    {
        _on = on;
        _state.Text = state;
        Paint();
    }

    private void Paint()
    {
        if (Switch2Pages.SystemOn)
        {
            // Switch 2 style (Experimental): a plain card; on, the symbol and state in blue; highlighted, the rimmed card.
            _face.SetResourceReference(Border.BackgroundProperty, "S2Card");
            _face.CornerRadius = new CornerRadius(14);
            if (IsKeyboardFocused) { _face.SetResourceReference(Border.BorderBrushProperty, "S2Rim"); _face.SetResourceReference(EffectProperty, "S2Glow"); }
            else { _face.BorderBrush = System.Windows.Media.Brushes.Transparent; _face.Effect = null; }
            _glyph.SetResourceReference(TextBlock.ForegroundProperty, _on ? "AccentBrush" : "SubtleBrush");
            _label.SetResourceReference(TextBlock.ForegroundProperty, "FgBrush");
            _label.FontWeight = FontWeights.Normal;
            _state.SetResourceReference(TextBlock.ForegroundProperty, _on ? "AccentBrush" : "SubtleBrush");
            _state.Opacity = 1;
            return;
        }
        if (LookChrome.PaintFace(_face, new[] { _glyph, _label, _state }, _on, IsKeyboardFocused))
        {
            _state.Opacity = 0.8;
            return;
        }
        if (_on) { Ui.SkinCorners(_face, false); _face.SetResourceReference(Border.BackgroundProperty, "AccentBrush"); }
        else Ui.SkinFill(_face, _art, "CircleBrush"); // an Advanced style's button artwork when off
        string fore = _on ? "BgBrush" : "FgBrush";
        _glyph.SetResourceReference(TextBlock.ForegroundProperty, fore);
        _label.SetResourceReference(TextBlock.ForegroundProperty, fore);
        _state.SetResourceReference(TextBlock.ForegroundProperty, _on ? "BgBrush" : "SubtleBrush");
        _state.Opacity = _on ? 0.8 : 1;
    }

    private void Highlight(bool on)
    {
        if (Switch2Pages.SystemOn) Paint();
        else if (LookChrome.Design.Rows != "card") Paint();
        else if (on) _face.SetResourceReference(Border.BorderBrushProperty, _on ? "FgBrush" : "AccentBrush");
        else _face.BorderBrush = System.Windows.Media.Brushes.Transparent;
        double to = on && !Theme.ReduceMotion ? 1.04 : 1;
        _scale.BeginAnimation(System.Windows.Media.ScaleTransform.ScaleXProperty, new System.Windows.Media.Animation.DoubleAnimation(to, TimeSpan.FromMilliseconds(120)));
        _scale.BeginAnimation(System.Windows.Media.ScaleTransform.ScaleYProperty, new System.Windows.Media.Animation.DoubleAnimation(to, TimeSpan.FromMilliseconds(120)));
    }
}
