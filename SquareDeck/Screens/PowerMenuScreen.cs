using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Microsoft.Win32;
using SquareDeck.Services;
using Windows.Devices.Radios;

namespace SquareDeck.Screens;

/// <summary>
/// The power menu: big round buttons in a row (lock, sleep, hibernate, restart, shut down, exit to the desktop) under
/// your profile picture, name and the battery. Restart and shut down ask on the button itself: the first press turns
/// it red and says "Press again", the second does it. A running game is named as a warning first.
///
/// 10.9.9: drawn like the in-game menu (MenuLook): the glass sheet, each option a card that glows when chosen, Restart
/// and Shut down in red while they wait for the second press, and the button hints along the bottom.
/// </summary>
public sealed class PowerMenuScreen : Screen
{
    private readonly TaskCompletionSource<int> _done = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly List<(Button Button, Border Circle, TextBlock Label, string Name, bool Confirm)> _items = new();
    private readonly List<TextBlock> _glyphs = new();
    private readonly List<System.Windows.Media.Brush?> _arts = new();
    /// <summary>How the look lays the options out: in a row (the usual) or as a list (drawers and console menus).</summary>
    /// <summary>A list of options: the menu is a drawer that slides in from the right edge (in every look).</summary>
    private readonly bool _list = true;

    /// <summary>Experimental: Switch 2 style. The options as flat rows with the rimmed highlight, in the UI style's colors.</summary>
    private readonly bool _s2 = Switch2Pages.SystemOn;
    private readonly string _side = "right";
    private readonly TextBlock _hint = Ui.Text("", 15, "SubtleBrush");
    private int _armed = -1;
    private int _choice = -1;

    public override bool IsDialog => true;

    /// <summary>Index of the chosen action (0 lock … 5 exit), or -1 for cancelled.</summary>
    public Task<int> Result => _done.Task;

    public PowerMenuScreen(string? warning)
    {
        RumbleOnMove();
        var panel = new StackPanel { HorizontalAlignment = HorizontalAlignment.Center };

        // Who and how much battery, above the buttons.
        var who = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 0, 0, 30) };
        var name = Ui.Text(UserName.Display, 26, "FgBrush", bold: true);
        name.VerticalAlignment = VerticalAlignment.Center;
        if (Skins.Current?.TitleText is { } titleText) name.Foreground = titleText; // it sits on the pop-up art's title bar
        who.Children.Add(name);
        if (Battery.GetPercent() is int battery)
        {
            var pill = new Border { CornerRadius = new CornerRadius(QuickSettingsScreen.Round(14)), Padding = new Thickness(12, 4, 14, 5), Margin = new Thickness(16, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
            pill.SetResourceReference(Border.BackgroundProperty, "CircleBrush");
            var row = new StackPanel { Orientation = Orientation.Horizontal };
            var g = Ui.Glyph(battery >= 100 ? "\uE83F" : ((char)(0xE850 + Math.Clamp(battery / 10, 0, 9))).ToString(), 15, "FgBrush");
            g.Margin = new Thickness(0, 1, 8, 0);
            row.Children.Add(g);
            row.Children.Add(Ui.Text(battery + "%", 15, "FgBrush", bold: true));
            pill.Child = row;
            who.Children.Add(pill);
        }
        // (No name or battery here: just the options.)

        // A heading in the look's way for the drawers and console menus.
        if (_list)
        {
            var heading = Looks.Current.Id == "ubiquity" ? Ui.Text(LookChrome.Spaced("Power"), 26, "FgBrush") : Ui.Text("Power", 30, "FgBrush");
            heading.FontWeight = FontWeights.SemiBold;
            heading.FontSize = 26;
            heading.Margin = new Thickness(4, 0, 0, 18);
            panel.Children.Insert(0, heading);
            panel.HorizontalAlignment = HorizontalAlignment.Stretch;
            who.HorizontalAlignment = HorizontalAlignment.Left;
            who.Margin = new Thickness(4, 0, 0, 22);
        }
        var buttons = new StackPanel { Orientation = _list ? Orientation.Vertical : Orientation.Horizontal, HorizontalAlignment = _list ? HorizontalAlignment.Stretch : HorizontalAlignment.Center };
        Add(buttons, "\uE72E", "Lock", false);
        Add(buttons, "\uE708", "Sleep", false);
        Add(buttons, "\uEC46", "Hibernate", false);
        Add(buttons, "\uE777", "Restart", true);
        Add(buttons, "\uE7E8", "Shut down", true);
        Add(buttons, "\uE8FC", "Exit", false);
        panel.Children.Add(buttons);

        _hint.HorizontalAlignment = _list ? HorizontalAlignment.Left : HorizontalAlignment.Center;
        _hint.Margin = new Thickness(_list ? 4 : 0, 26, 0, 0);
        _hint.TextAlignment = _list ? TextAlignment.Left : TextAlignment.Center;
        if (_list) _hint.MaxWidth = 420;
        _hint.TextWrapping = TextWrapping.Wrap;
        _hint.MaxWidth = 760;
        _hint.FontSize = 13;
        _hint.MinHeight = 34;
        _hint.Margin = new Thickness(4, 18, 4, 0);
        panel.Children.Add(_hint);
        panel.Children.Add(new HintBar("{Select}  Choose      {Back}  Back") { HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 14, 0, 0) });
        if (warning != null)
        {
            var warn = new Border { CornerRadius = new CornerRadius(QuickSettingsScreen.Round(14)), Padding = new Thickness(18, 10, 18, 11), Margin = new Thickness(0, 18, 0, 0), HorizontalAlignment = HorizontalAlignment.Center };
            warn.SetResourceReference(Border.BackgroundProperty, "CircleBrush");
            var row = new StackPanel { Orientation = Orientation.Horizontal };
            var g = Ui.Glyph("\uE7BA", 16, "AccentBrush");
            g.Margin = new Thickness(0, 1, 10, 0);
            row.Children.Add(g);
            row.Children.Add(Ui.Text(warning, 15, "FgBrush"));
            warn.Child = row;
            panel.Children.Add(warn);
        }

        var card = new Border
        {
            Padding = new Thickness(48, 40, 48, 38), CornerRadius = new CornerRadius(QuickSettingsScreen.Round(30)),
            HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, Child = panel,
            RenderTransformOrigin = new Point(0.5, 0.5),
            Effect = Perf.Active ? null : new System.Windows.Media.Effects.DropShadowEffect { BlurRadius = 50, ShadowDepth = 0, Opacity = 0.5 }
        };
        card.SetResourceReference(Border.BackgroundProperty, "DialogBrush");
        card.SetResourceReference(Border.BorderBrushProperty, "PanelStroke");
        card.SetResourceReference(Border.BorderThicknessProperty, "PanelStrokeThickness");
        LookChrome.StyleSheet(card);
        QuickSettingsScreen.SkinSheet(card);
        if (_s2)
        {
            Switch2Settings.ApplyColors(this);
            card.Background = new System.Windows.Media.SolidColorBrush(Switch2Settings.Background);
            card.BorderThickness = new Thickness(0);
            card.CornerRadius = new CornerRadius(_side == "center" ? 18 : 0);
        }
        switch (_side)
        {
            case "left":
            case "right":
                // A drawer the full height of the screen, in from its edge.
                card.HorizontalAlignment = _side == "left" ? HorizontalAlignment.Left : HorizontalAlignment.Right;
                card.VerticalAlignment = VerticalAlignment.Stretch;
                card.Width = 520;
                card.Padding = new Thickness(40, 70, 36, 40);
                card.CornerRadius = _side == "left" ? new CornerRadius(0, QuickSettingsScreen.Round(26), QuickSettingsScreen.Round(26), 0)
                                                    : new CornerRadius(QuickSettingsScreen.Round(26), 0, 0, QuickSettingsScreen.Round(26));
                if (!Theme.ReduceMotion) SlideIn(card, _side == "left" ? -540 : 540, vertical: false);
                break;
            case "bottom":
                // A sheet along the bottom with the options in a row.
                card.HorizontalAlignment = HorizontalAlignment.Stretch;
                card.VerticalAlignment = VerticalAlignment.Bottom;
                card.Margin = new Thickness(60, 0, 60, 0);
                card.Padding = new Thickness(48, 34, 48, 40);
                if (!Theme.ReduceMotion) SlideIn(card, 460, vertical: true);
                break;
        }
        if (_list && _side == "center") card.Width = 560;
        if (!Theme.ReduceMotion && _side == "center")
        {
            var scale = new System.Windows.Media.ScaleTransform(0.94, 0.94);
            card.RenderTransform = scale;
            var ease = new System.Windows.Media.Animation.CubicEase { EasingMode = System.Windows.Media.Animation.EasingMode.EaseOut };
            scale.BeginAnimation(System.Windows.Media.ScaleTransform.ScaleXProperty, new System.Windows.Media.Animation.DoubleAnimation(0.94, 1, TimeSpan.FromMilliseconds(200)) { EasingFunction = ease });
            scale.BeginAnimation(System.Windows.Media.ScaleTransform.ScaleYProperty, new System.Windows.Media.Animation.DoubleAnimation(0.94, 1, TimeSpan.FromMilliseconds(200)) { EasingFunction = ease });
            card.BeginAnimation(OpacityProperty, new System.Windows.Media.Animation.DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(160)));
        }
        // 10.9.9: the in-game menu's sheet.
        if (_side is "left" or "right") MenuLook.StyleSheet(card, _side == "right");
        var backdrop = new Grid { Background = _side is "left" or "right" ? MenuLook.Scrim(_side == "right") : new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromArgb(0xB0, 0, 0, 0)) };
        backdrop.Children.Add(card);
        Content = backdrop;
    }

    private static void SlideIn(Border card, double from, bool vertical)
    {
        var move = new System.Windows.Media.TranslateTransform();
        card.RenderTransform = move;
        var ease = new System.Windows.Media.Animation.CubicEase { EasingMode = System.Windows.Media.Animation.EasingMode.EaseOut };
        move.BeginAnimation(vertical ? System.Windows.Media.TranslateTransform.YProperty : System.Windows.Media.TranslateTransform.XProperty,
            new System.Windows.Media.Animation.DoubleAnimation(from, 0, TimeSpan.FromMilliseconds(260)) { EasingFunction = ease });
        card.BeginAnimation(OpacityProperty, new System.Windows.Media.Animation.DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(180)));
    }

    private void Add(Panel row, string glyph, string name, bool confirm)
    {
        int index = _items.Count;
        string look = Looks.Current.Id;
        var glyphText = new TextBlock { Text = glyph, FontFamily = Ui.IconFont, FontSize = _list ? 24 : 34, VerticalAlignment = VerticalAlignment.Center };
        glyphText.SetResourceReference(TextBlock.ForegroundProperty, "FgBrush");
        TextBlock label;
        Border circle;
        FrameworkElement content;
        if (_list)
        {
            // A row: the symbol, then the name.
            label = Ui.Text(name, 20, "FgBrush");
            label.VerticalAlignment = VerticalAlignment.Center;
            var line = new StackPanel { Orientation = Orientation.Horizontal };
            glyphText.Width = 34;
            glyphText.Margin = new Thickness(0, 0, 18, 0);
            line.Children.Add(glyphText);
            line.Children.Add(label);
            circle = new Border { Height = 64, Padding = new Thickness(20, 0, 20, 0), CornerRadius = new CornerRadius(18), BorderThickness = new Thickness(1), BorderBrush = System.Windows.Media.Brushes.Transparent, Child = line };
            content = circle;
        }
        else
        {
            // A round button (the usual), or a square tile in the looks with square shapes.
            double size = look is "orbit" ? 88 : 96;
            glyphText.HorizontalAlignment = HorizontalAlignment.Center;
            circle = new Border
            {
                Width = look is "aniki" or "solaris" ? 108 : size, Height = look is "aniki" or "solaris" ? 108 : size,
                CornerRadius = new CornerRadius(QuickSettingsScreen.Round(size / 2)),
                BorderThickness = new Thickness(3), BorderBrush = System.Windows.Media.Brushes.Transparent, Child = glyphText
            };
            circle.SetResourceReference(Border.BackgroundProperty, "CircleBrush");
            label = Ui.Text(name, 15, "FgBrush", bold: look is not ("orbit" or "aniki"));
            label.HorizontalAlignment = HorizontalAlignment.Center;
            label.Margin = new Thickness(0, 12, 0, 0);
            if (look == "solaris") label.Text = name.ToUpperInvariant();
            var stack = new StackPanel { Width = look is "aniki" or "solaris" ? 132 : 128 };
            stack.Children.Add(circle);
            stack.Children.Add(label);
            content = stack;
        }
        double grow = _list ? 1.02 : 1.08;
        var scale = new System.Windows.Media.ScaleTransform(1, 1);
        var button = new Button
        {
            Style = Ui.StyleOf("BareButton"), Focusable = true, Content = content, FocusVisualStyle = null,
            Margin = _list ? new Thickness(0, 5, 0, 5) : new Thickness(6, 0, 6, 0),
            HorizontalContentAlignment = HorizontalAlignment.Stretch, HorizontalAlignment = _list ? HorizontalAlignment.Stretch : HorizontalAlignment.Center,
            RenderTransformOrigin = new Point(0.5, 0.4), RenderTransform = scale
        };
        button.GotKeyboardFocus += (_, _) =>
        {
            if (_armed >= 0 && _armed != index) Disarm();
            Paint(index, focused: true);
            _hint.Text = Describe(index);
            if (!Theme.ReduceMotion)
            {
                scale.BeginAnimation(System.Windows.Media.ScaleTransform.ScaleXProperty, new System.Windows.Media.Animation.DoubleAnimation(grow, TimeSpan.FromMilliseconds(120)));
                scale.BeginAnimation(System.Windows.Media.ScaleTransform.ScaleYProperty, new System.Windows.Media.Animation.DoubleAnimation(grow, TimeSpan.FromMilliseconds(120)));
            }
        };
        button.LostKeyboardFocus += (_, _) =>
        {
            Paint(index, focused: false);
            scale.BeginAnimation(System.Windows.Media.ScaleTransform.ScaleXProperty, new System.Windows.Media.Animation.DoubleAnimation(1, TimeSpan.FromMilliseconds(120)));
            scale.BeginAnimation(System.Windows.Media.ScaleTransform.ScaleYProperty, new System.Windows.Media.Animation.DoubleAnimation(1, TimeSpan.FromMilliseconds(120)));
        };
        button.Click += (_, _) => Choose(index);
        row.Children.Add(button);
        _arts.Add(Ui.SkinBrush(circle, _list ? "panel" : "button")); // an Advanced style's artwork for the tile
        _items.Add((button, circle, label, name, confirm));
        _glyphs.Add(glyphText);
        Paint(index, focused: false);
    }

    private static string Describe(int index) => index switch
    {
        0 => "Lock the PC. Everything stays open.",
        1 => "Low power, back in a moment. Games stay where they are.",
        2 => "Saves everything to the drive and turns off. Uses no battery.",
        3 => "Restart the PC.",
        4 => "Turn the PC off.",
        _ => "Close SquareDeck and go to the Windows desktop."
    };

    private void Paint(int index, bool focused)
    {
        var (_, circle, label, name, _) = _items[index];
        var glyph = _glyphs[index];
        bool armed = index == _armed;
        string shown = Looks.Current.Id == "solaris" && !_list ? name.ToUpperInvariant() : name;
        if (_list)
        {
            // 10.9.9: the in-game menu's cards.
            label.Text = armed ? name + "?" : shown;
            label.FontSize = 17;
            label.FontWeight = FontWeights.SemiBold;
            MenuLook.PaintCard(circle, focused || armed, armed: armed, danger: _items[index].Confirm && focused, glyph: glyph, label: label);
            return;
        }
        if (armed)
        {
            Ui.SkinCorners(circle, false);
            circle.Background = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(0xD9, 0x3B, 0x3B));
            glyph.Foreground = System.Windows.Media.Brushes.White;
            label.Text = "Press again";
            if (_list) label.Foreground = System.Windows.Media.Brushes.White;
            return;
        }
        label.Text = shown;
        if (_s2)
        {
            // A flat row: plain, or the rimmed card when highlighted.
            circle.CornerRadius = new CornerRadius(10);
            if (focused)
            {
                circle.SetResourceReference(Border.BackgroundProperty, "S2Card");
                circle.SetResourceReference(Border.BorderBrushProperty, "S2Rim");
                circle.SetResourceReference(EffectProperty, "S2Glow");
            }
            else { circle.Background = System.Windows.Media.Brushes.Transparent; circle.BorderBrush = System.Windows.Media.Brushes.Transparent; circle.Effect = null; }
            glyph.SetResourceReference(TextBlock.ForegroundProperty, "FgBrush");
            label.SetResourceReference(TextBlock.ForegroundProperty, "FgBrush");
            return;
        }
        bool round = !_list && Looks.Current.Id is not ("aniki" or "solaris");
        // The look's own way: in a list the highlight paints the whole row; in a row of buttons it lights the button.
        var texts = _list ? new[] { glyph, label } : new[] { glyph };
        if (LookChrome.PaintFace(circle, texts, on: focused && Looks.Current.Id is "orbit" or "solaris" && !_list, focused, round))
        {
            if (!_list) label.SetResourceReference(TextBlock.ForegroundProperty, "FgBrush");
            return;
        }
        if (focused) { Ui.SkinCorners(circle, false); circle.SetResourceReference(Border.BackgroundProperty, "AccentBrush"); }
        else Ui.SkinFill(circle, index < _arts.Count ? _arts[index] : null, "CircleBrush");
        glyph.SetResourceReference(TextBlock.ForegroundProperty, focused ? "BgBrush" : "FgBrush");
        if (focused) circle.SetResourceReference(Border.BorderBrushProperty, "FgBrush");
        else circle.BorderBrush = System.Windows.Media.Brushes.Transparent;
    }

    private void Disarm()
    {
        int was = _armed;
        _armed = -1;
        if (was >= 0) Paint(was, _items[was].Button.IsKeyboardFocused);
    }

    private void Choose(int index)
    {
        if (_items[index].Confirm && _armed != index)
        {
            // Restart and shut down: one more press to be sure.
            _armed = index;
            Paint(index, focused: true);
            _hint.Text = $"Press A again to {_items[index].Name.ToLowerInvariant()}. Move away or press B to cancel.";
            UiSound.Error();
            return;
        }
        _choice = index;
        Host.Pop(this);
    }

    public override bool OnAction(NavAction action)
    {
        if (action == NavAction.Back && _armed >= 0)
        {
            Disarm();
            _hint.Text = "";
            return true;
        }
        return false;
    }

    public override void FocusDefault() => _items[1].Button.Focus(); // Sleep, the one used most on a handheld

    public override void OnClosed() => _done.TrySetResult(_choice);
}
