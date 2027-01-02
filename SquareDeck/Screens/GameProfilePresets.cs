using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;
using System.Windows.Threading;
using SquareDeck.Services;

namespace SquareDeck.Screens;

/// <summary>
/// The performance presets at the top of a game's profile: a row of five for playing on battery and a row for playing
/// plugged in, from the least power to the most. A picks one; A on the one in use lets it go.
/// </summary>
public sealed partial class GameProfileScreen
{
    private readonly Dictionary<string, Button> _presetTiles = new(); // "battery:turbo"
    private TextBlock? _presetAbout;
    private bool _presetsFocused, _presetBusy;

    private void AddPerformance(GameProfile p)
    {
        _presetTiles.Clear();
        if (TdpControl.Chip is not { } chip) return;
        var presets = PowerPresets.For(chip);
        bool plugged = Battery.IsPluggedIn();

        var title = Ui.Text("Performance", 24, "FgBrush", bold: true);
        _presetAbout = Ui.Text("Pick how hard the device works in this game, on battery and plugged in.", 15, "SubtleBrush");
        _presetAbout.TextWrapping = TextWrapping.Wrap;
        _presetAbout.MinHeight = 22;
        _presetAbout.Margin = new Thickness(0, 4, 0, 0);

        var stack = new StackPanel();
        stack.Children.Add(title);
        stack.Children.Add(_presetAbout);
        stack.Children.Add(PresetRow(p, presets, forPlugged: false, now: !plugged));
        stack.Children.Add(PresetRow(p, presets, forPlugged: true, now: plugged));
        var card = new Border { CornerRadius = new CornerRadius(16), BorderThickness = new Thickness(1), Padding = new Thickness(22, 18, 22, 18), Margin = new Thickness(6, 0, 6, 14), Child = stack };
        card.SetResourceReference(Border.BackgroundProperty, "TileBrush");
        card.SetResourceReference(Border.BorderBrushProperty, "S2Line");
        Rows.Children.Add(card);

        // The page opens on them: on the preset in use for how the device is powered now, or the first one.
        if (_presetsFocused) return;
        _presetsFocused = true;
        var chosen = Chosen(p, presets, plugged);
        FocusPreset((plugged ? "plugged:" : "battery:") + (chosen?.Id ?? "saver"), top: true);
    }

    private static PowerPreset? Chosen(GameProfile p, List<PowerPreset> presets, bool forPlugged) => forPlugged
        ? PowerPresets.Match(presets, p.TdpPluggedWatts, p.CpuBoostPlugged ?? p.CpuBoost, p.PowerModePlugged ?? p.PowerMode)
        : PowerPresets.Match(presets, p.TdpWatts, p.CpuBoost, p.PowerMode);

    private FrameworkElement PresetRow(GameProfile p, List<PowerPreset> presets, bool forPlugged, bool now)
    {
        var chosen = Chosen(p, presets, forPlugged);
        int own = forPlugged ? p.TdpPluggedWatts : p.TdpWatts;
        var s = Host.Settings;
        int everyday = TdpControl.Clamp(forPlugged && s.TdpPluggedWatts > 0 ? s.TdpPluggedWatts : s.TdpWatts);

        // "On battery", whether that's how it's running now, and what's used, in words.
        var head = new DockPanel { Margin = new Thickness(2, 18, 2, 10), LastChildFill = false };
        var glyph = Ui.Glyph(forPlugged ? "\uEBB5" : "\uE83F", 20, "FgBrush");
        glyph.VerticalAlignment = VerticalAlignment.Center;
        glyph.Margin = new Thickness(0, 0, 10, 0);
        head.Children.Add(glyph);
        var name = Ui.Text(forPlugged ? "Plugged in" : "On battery", 17, "FgBrush", bold: true);
        name.VerticalAlignment = VerticalAlignment.Center;
        head.Children.Add(name);
        if (now)
        {
            var pill = new Border { CornerRadius = new CornerRadius(10), Padding = new Thickness(10, 2, 10, 3), Margin = new Thickness(12, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center, Child = Ui.Text("Now", 12, "BgBrush", bold: true) };
            pill.SetResourceReference(Border.BackgroundProperty, "AccentBrush");
            head.Children.Add(pill);
        }
        string state = chosen != null ? ""
            : own > 0 ? Loc.F("Your own: {0} W", TdpControl.Clamp(own))
            : forPlugged && p.TdpWatts > 0 ? Loc.T("Same as on battery")
            : TdpControl.Ready ? Loc.F("Your usual limit: {0} W", everyday) : Loc.T("Not changed");
        if (state.Length > 0)
        {
            var words = Ui.Text(state, 14, "SubtleBrush");
            words.VerticalAlignment = VerticalAlignment.Center;
            DockPanel.SetDock(words, Dock.Right);
            head.Children.Add(words);
        }

        var tiles = new UniformGrid { Rows = 1, Columns = presets.Count, Margin = new Thickness(-5, 0, -5, 0) };
        foreach (var preset in presets) tiles.Children.Add(PresetTile(preset, forPlugged, preset.Id == chosen?.Id));
        var row = new StackPanel();
        row.Children.Add(head);
        row.Children.Add(tiles);
        return row;
    }

    private Button PresetTile(PowerPreset preset, bool forPlugged, bool chosen)
    {
        var color = (Color)ColorConverter.ConvertFromString(preset.Color);
        var own = new SolidColorBrush(color);
        own.Freeze();
        SolidColorBrush Tint(byte alpha) { var b = new SolidColorBrush(Color.FromArgb(alpha, color.R, color.G, color.B)); b.Freeze(); return b; }

        var icon = Ui.Glyph(preset.Glyph, 22, "FgBrush");
        icon.Foreground = own;
        icon.HorizontalAlignment = HorizontalAlignment.Left;
        var top = new Grid();
        top.Children.Add(icon);
        if (chosen)
        {
            var check = new Border { Width = 22, Height = 22, CornerRadius = new CornerRadius(11), Background = own, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top };
            var mark = Ui.Glyph("\uE73E", 12, "FgBrush");
            mark.Foreground = Brushes.Black;
            mark.HorizontalAlignment = HorizontalAlignment.Center;
            mark.VerticalAlignment = VerticalAlignment.Center;
            check.Child = mark;
            top.Children.Add(check);
        }

        var name = Ui.Text(preset.Name, 16, "FgBrush", bold: true);
        name.TextTrimming = TextTrimming.CharacterEllipsis;
        name.Margin = new Thickness(0, 10, 0, 0);
        var watts = Ui.Text(preset.Watts + " W", 24, "FgBrush", bold: true);
        watts.Margin = new Thickness(0, 1, 0, 0);

        // A bar for each preset, filled up to this preset's place among them.
        var meter = new UniformGrid { Rows = 1, Columns = preset.Levels, Height = 5, Margin = new Thickness(-2, 8, -2, 0) };
        for (int i = 1; i <= preset.Levels; i++)
        {
            var bar = new Rectangle { RadiusX = 2.5, RadiusY = 2.5, Margin = new Thickness(2, 0, 2, 0) };
            if (i <= preset.Level) bar.Fill = own;
            else bar.SetResourceReference(Shape.FillProperty, "CircleBrush");
            meter.Children.Add(bar);
        }
        var boost = Ui.Text(preset.Boost ? "CPU boost on" : "CPU boost off", 12, "SubtleBrush");
        boost.Margin = new Thickness(0, 8, 0, 0);

        var content = new StackPanel();
        content.Children.Add(top);
        content.Children.Add(name);
        content.Children.Add(watts);
        content.Children.Add(meter);
        content.Children.Add(boost);

        var face = new Border { CornerRadius = new CornerRadius(14), Padding = new Thickness(14, 13, 14, 12), BorderThickness = new Thickness(2), Child = content };
        void Paint(bool focused)
        {
            if (chosen) face.Background = Tint(focused ? (byte)0x50 : (byte)0x34);
            else if (focused) face.Background = Tint(0x26);
            else face.SetResourceReference(Border.BackgroundProperty, "CircleBrush");
            if (focused) face.SetResourceReference(Border.BorderBrushProperty, "FgBrush");
            else face.BorderBrush = chosen ? own : Brushes.Transparent;
        }
        Paint(false);

        var scale = new ScaleTransform(1, 1);
        var button = new Button
        {
            Style = Ui.StyleOf("BareButton"), Focusable = true, FocusVisualStyle = null, Content = face, Margin = new Thickness(5, 0, 5, 0),
            HorizontalAlignment = HorizontalAlignment.Stretch, HorizontalContentAlignment = HorizontalAlignment.Stretch,
            RenderTransformOrigin = new Point(0.5, 0.5), RenderTransform = scale
        };
        System.Windows.Automation.AutomationProperties.SetName(button, $"{preset.Name}, {preset.Watts} W, " + (forPlugged ? "plugged in" : "on battery"));
        void Grow(double to)
        {
            if (Theme.ReduceMotion) return;
            var a = new DoubleAnimation(to, TimeSpan.FromMilliseconds(120));
            scale.BeginAnimation(ScaleTransform.ScaleXProperty, a);
            scale.BeginAnimation(ScaleTransform.ScaleYProperty, a);
        }
        button.GotKeyboardFocus += (_, _) =>
        {
            Paint(true);
            Grow(1.03);
            if (_presetAbout != null) _presetAbout.Text = Loc.T(preset.About) + ". " + Loc.T(chosen ? "In use: press again to stop using it." : preset.Boost ? "CPU boost is on." : "CPU boost is off.");
        };
        button.LostKeyboardFocus += (_, _) => { Paint(false); Grow(1); };
        button.Click += (_, _) => _ = UsePresetAsync(preset, forPlugged, chosen);
        _presetTiles[(forPlugged ? "plugged:" : "battery:") + preset.Id] = button;
        return button;
    }

    private async Task UsePresetAsync(PowerPreset preset, bool forPlugged, bool chosen)
    {
        if (_presetBusy) return;
        _presetBusy = true;
        string tile = (forPlugged ? "plugged:" : "battery:") + preset.Id;
        try
        {
            if (!chosen && !await TdpReadyAsync()) { FocusPreset(tile); return; }
            SetPreset(Profile, chosen ? null : preset, forPlugged);
            SuppressAutoFocus = true; // the highlight stays on the tile
            try { Saved(); }
            finally { SuppressAutoFocus = false; }
            UseNow();
        }
        finally { _presetBusy = false; }
        FocusPreset(tile);
    }

    private static void SetPreset(GameProfile p, PowerPreset? preset, bool forPlugged)
    {
        if (forPlugged) (p.TdpPluggedWatts, p.CpuBoostPlugged, p.PowerModePlugged) = (preset?.Watts ?? 0, preset?.Boost, preset?.PowerMode);
        else (p.TdpWatts, p.CpuBoost, p.PowerMode) = (preset?.Watts ?? 0, preset?.Boost, preset?.PowerMode);
    }

    /// <summary>The game is running: its new power settings take effect straight away.</summary>
    private void UseNow()
    {
        if (!_game.Actual.IsRunning || !TdpControl.Ready) return;
        TdpControl.SetGame(Host.Library.Find(_game.Key)?.Profile is { HasPower: true } p ? p : null);
        TdpControl.ClearSession();
    }

    /// <summary>The presets set a power limit, so TDP control has to be on: offers to turn it on.</summary>
    private async Task<bool> TdpReadyAsync()
    {
        if (TdpControl.Ready) return true;
        if (!TdpControl.CanApply)
        {
            await Host.AskAsync("TDP control isn't set up yet", "The presets change the power limit. Set up TDP control in Settings > " + SettingsScreen.TdpPlace + " first, then come back.", "OK");
            return false;
        }
        var s = Host.Settings;
        if (await Host.AskAsync("Turn on TDP control?",
                Loc.F("The presets change the power limit, so TDP control has to be on. Outside this game, SquareDeck then uses your usual limit: {0} W.", TdpControl.Clamp(s.TdpWatts)), "Turn it on", "Cancel") != 0) return false;
        s.TdpEnabled = true;
        s.Save();
        TdpControl.UpdateReapplyTimer();
        _ = TdpControl.ApplyAsync(quiet: true);
        return true;
    }

    private void FocusPreset(string tile, bool top = false) => Dispatcher.BeginInvoke(DispatcherPriority.ContextIdle, new Action(() =>
    {
        if (!Host.IsTop(this) || !_presetTiles.TryGetValue(tile, out var button)) return;
        button.Focus();
        if (top) RowsScroll.ScrollToTop();
    }));
}
