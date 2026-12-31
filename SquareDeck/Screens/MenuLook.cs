using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Input;
using System.Windows.Media.Effects;
using SquareDeck.Services;

namespace SquareDeck.Screens;

/// <summary>
/// 10.9.9: the in-game menu's look (Screens/QuickMenuWindow.cs), shared so quick settings and the power menu match it:
/// a glass sheet in the UI style's colors with its art-free gradient, cards with a thin line that glow in the highlight
/// color when chosen, a tinted card and a light in the corner when on, red when a second press is waited for, and the
/// battery in a pill. Colors come from the Switch 2 palette (Switch2Settings), like the menu's.
/// </summary>
public static class MenuLook
{
    public static readonly Color Red = Color.FromRgb(0xE5, 0x48, 0x4D);
    public static readonly Color Green = Color.FromRgb(0x3D, 0xD6, 0x8C);

    public static Color Bg { get; private set; }
    public static Color Card { get; private set; }
    public static Color CardHi { get; private set; }
    public static Color Line { get; private set; }
    public static Color Text { get; private set; }
    public static Color Subtle { get; private set; }
    public static Color Off { get; private set; }
    public static Color Accent { get; private set; }

    private static DropShadowEffect? _glow, _glowRed;
    private static Color _glowFor;

    /// <summary>Reads the UI style's colors again (call before building a sheet).</summary>
    public static void Refresh()
    {
        Switch2Settings.Refresh();
        Bg = Switch2Settings.Background;
        Card = Switch2Settings.Card;
        Line = Switch2Settings.Line;
        Text = Switch2Settings.Text;
        Subtle = Switch2Settings.Subtle;
        Off = Switch2Settings.Off;
        Accent = Switch2Settings.Blue;
        CardHi = Mix(Card, Text, 0.07);
        if (_glow == null || _glowFor != Accent)
        {
            _glowFor = Accent;
            _glow = new DropShadowEffect { Color = Accent, BlurRadius = 22, ShadowDepth = 0, Opacity = 0.5 };
            _glow.Freeze();
            _glowRed = new DropShadowEffect { Color = Red, BlurRadius = 22, ShadowDepth = 0, Opacity = 0.55 };
            _glowRed.Freeze();
        }
    }

    public static SolidColorBrush Solid(Color c)
    {
        var b = new SolidColorBrush(c);
        b.Freeze();
        return b;
    }

    public static Color Mix(Color a, Color b, double t) =>
        Color.FromArgb(a.A, (byte)(a.R + (b.R - a.R) * t), (byte)(a.G + (b.G - a.G) * t), (byte)(a.B + (b.B - a.B) * t));

    public static Color Tint(Color c, byte alpha) => Color.FromArgb(alpha, c.R, c.G, c.B);

    /// <summary>The glow around a chosen card (made once, frozen).</summary>
    public static Effect? Glow(bool red = false) { if (_glow == null) Refresh(); return red ? _glowRed : _glow; }

    /// <summary>
    /// A sheet down one side of the screen, as the in-game menu is: the glass gradient, a line on its inner edge, round
    /// corners on the open side and a soft shadow.
    /// </summary>
    public static void StyleSheet(Border sheet, bool right)
    {
        Refresh();
        var glass = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(0, 1) };
        var top = Mix(Bg, Accent, 0.06);
        glass.GradientStops.Add(new GradientStop(Tint(top, 0xF0), 0));
        glass.GradientStops.Add(new GradientStop(Tint(Bg, 0xF6), 0.35));
        glass.GradientStops.Add(new GradientStop(Tint(Bg, 0xFA), 1));
        glass.Freeze();
        sheet.Background = glass;
        sheet.BorderBrush = Solid(Line);
        sheet.BorderThickness = right ? new Thickness(1, 0, 0, 0) : new Thickness(0, 0, 1, 0);
        sheet.CornerRadius = right ? new CornerRadius(28, 0, 0, 28) : new CornerRadius(0, 28, 28, 0);
        sheet.Effect = Perf.Active ? null : new DropShadowEffect { BlurRadius = 48, ShadowDepth = 0, Opacity = 0.6 };
    }

    /// <summary>A scrim behind a sheet: darker on the sheet's side, fading across the screen.</summary>
    public static Brush Scrim(bool right)
    {
        var scrim = new LinearGradientBrush { StartPoint = new Point(right ? 1 : 0, 0), EndPoint = new Point(right ? 0 : 1, 0) };
        scrim.GradientStops.Add(new GradientStop(Color.FromArgb(0xA8, 0, 0, 0), 0));
        scrim.GradientStops.Add(new GradientStop(Color.FromArgb(0x55, 0, 0, 0), 1));
        scrim.Freeze();
        return scrim;
    }

    /// <summary>
    /// Paints a card the menu's way. <paramref name="glyph"/> lights in the highlight color when on or chosen;
    /// <paramref name="dot"/> (if any) is the light in the corner of a switch.
    /// </summary>
    public static void PaintCard(Border box, bool focused, bool on = false, bool armed = false, bool danger = false,
        TextBlock? glyph = null, TextBlock? label = null, TextBlock? value = null, Border? dot = null, bool isSwitch = false)
    {
        if (_glow == null) Refresh();
        var accent = danger || armed ? Red : Accent;
        Color back = armed ? Tint(Red, 0x70)
            : on ? Tint(accent, focused ? (byte)0x55 : (byte)0x3A)
            : focused ? CardHi : Card;
        box.Background = Solid(back);
        box.BorderBrush = Solid(focused ? accent : Line);
        box.BorderThickness = new Thickness(focused ? 2 : 1);
        var glow = focused ? Glow(danger || armed) : null;
        if (!ReferenceEquals(box.Effect, glow)) box.Effect = glow;
        if (glyph != null) glyph.Foreground = Solid(on || focused ? accent : Subtle);
        if (label != null) label.Foreground = Solid(Text);
        if (value != null) value.Foreground = Solid(on && !armed ? accent : Subtle);
        if (dot != null)
        {
            dot.Visibility = isSwitch ? Visibility.Visible : Visibility.Collapsed;
            dot.Background = Solid(on ? accent : Off);
        }
    }

    /// <summary>The light in a switch's corner, as the menu's cards have.</summary>
    public static Border Dot() => new()
    {
        Width = 8, Height = 8, CornerRadius = new CornerRadius(4), HorizontalAlignment = HorizontalAlignment.Right,
        VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, 10, 10, 0), IsHitTestVisible = false,
    };

    /// <summary>Colors the battery pill: red when low, green when charging.</summary>
    public static void PaintBattery(Border pill, TextBlock glyph, TextBlock text, int? percent, bool plugged)
    {
        if (_glow == null) Refresh();
        bool low = percent is < 20 && !plugged;
        pill.Background = Solid(low ? Tint(Red, 0x40) : Card);
        glyph.Foreground = Solid(low ? Red : plugged ? Green : Text);
        text.Foreground = Solid(Text);
    }

    /// <summary>A small heading, as the menu's sections have (upper case, quiet).</summary>
    public static TextBlock Heading(string text) => new()
    {
        Text = text.ToUpperInvariant(), FontSize = 12, FontWeight = FontWeights.SemiBold, Foreground = Solid(Subtle),
        Margin = new Thickness(4, 16, 4, 10),
    };

    // ---------------------------------------------------------------- lists: rows as the menu's cards

    private static Style? _row;
    private static string _rowFor = "";

    /// <summary>A list row as one of the menu's cards: glows when chosen, a little lighter under the pointer.</summary>
    public static Style RowStyle
    {
        get
        {
            if (_glow == null) Refresh();
            string key = $"{Card}{CardHi}{Line}{Accent}";
            if (_row != null && _rowFor == key) return _row;
            var face = new FrameworkElementFactory(typeof(Border), "Face");
            face.SetValue(Border.CornerRadiusProperty, new CornerRadius(18));
            face.SetValue(Border.PaddingProperty, new Thickness(16, 10, 16, 10));
            face.SetValue(Border.BorderThicknessProperty, new Thickness(1));
            face.SetValue(Border.BorderBrushProperty, Solid(Line));
            face.SetValue(Border.BackgroundProperty, Solid(Card));
            face.SetValue(UIElement.SnapsToDevicePixelsProperty, true);
            var content = new FrameworkElementFactory(typeof(ContentPresenter));
            content.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
            content.SetValue(FrameworkElement.HorizontalAlignmentProperty, new TemplateBindingExtension(Control.HorizontalContentAlignmentProperty));
            face.AppendChild(content);
            var template = new ControlTemplate(typeof(Button)) { VisualTree = face };
            var hover = new Trigger { Property = UIElement.IsMouseOverProperty, Value = true };
            hover.Setters.Add(new Setter(Border.BackgroundProperty, Solid(CardHi), "Face"));
            var focus = new Trigger { Property = UIElement.IsKeyboardFocusedProperty, Value = true };
            focus.Setters.Add(new Setter(Border.BackgroundProperty, Solid(CardHi), "Face"));
            focus.Setters.Add(new Setter(Border.BorderBrushProperty, Solid(Accent), "Face"));
            focus.Setters.Add(new Setter(Border.BorderThicknessProperty, new Thickness(2), "Face"));
            focus.Setters.Add(new Setter(UIElement.EffectProperty, Glow(), "Face"));
            var off = new Trigger { Property = UIElement.IsEnabledProperty, Value = false };
            off.Setters.Add(new Setter(UIElement.OpacityProperty, 0.5));
            template.Triggers.Add(hover);
            template.Triggers.Add(focus);
            template.Triggers.Add(off);
            var style = new Style(typeof(Button));
            style.Setters.Add(new Setter(Control.TemplateProperty, template));
            style.Setters.Add(new Setter(FrameworkElement.FocusVisualStyleProperty, null));
            style.Setters.Add(new Setter(UIElement.FocusableProperty, true));
            style.Setters.Add(new Setter(Control.HorizontalContentAlignmentProperty, HorizontalAlignment.Stretch));
            style.Setters.Add(new Setter(FrameworkElement.MinHeightProperty, 64.0));
            style.Setters.Add(new Setter(FrameworkElement.CursorProperty, Cursors.Hand));
            style.Seal();
            _rowFor = key;
            return _row = style;
        }
    }

    /// <summary>
    /// Gives a list the menu's look: SquareDeck's rows (and the Switch 2 rows) become the menu's cards, with a gap
    /// between them, and section titles marked "s2title" become the menu's small headings.
    /// </summary>
    public static void Restyle(DependencyObject root, double rowHeight = 64)
    {
        var plain = Ui.StyleOf("RowButton");
        var s2 = Switch2Settings.RowStyle;
        foreach (var title in Descendants<TextBlock>(root).Where(t => t.Tag as string == "s2title").ToList())
            if (title.Parent is Panel panel)
            {
                int at = panel.Children.IndexOf(title);
                panel.Children.RemoveAt(at);
                panel.Children.Insert(at, Heading(title.Text));
            }
        var style = RowStyle;
        foreach (var button in Descendants<Button>(root).ToList())
        {
            if (ReferenceEquals(button.Style, style) || !(ReferenceEquals(button.Style, plain) || ReferenceEquals(button.Style, s2))) continue;
            button.Style = style;
            button.MinHeight = rowHeight;
            button.Margin = new Thickness(0, 5, 0, 5);
            button.Resources.Remove("RowCorner");
        }
    }

    /// <summary>Keeps a list that's filled again later in the menu's look (a moment after each change).</summary>
    public static void AutoRestyle(FrameworkElement root, double rowHeight = 64)
    {
        var soon = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(60) };
        soon.Tick += (_, _) => { soon.Stop(); Restyle(root, rowHeight); };
        root.LayoutUpdated += (_, _) => { if (!soon.IsEnabled) soon.Start(); };
        root.Unloaded += (_, _) => soon.Stop();
        Restyle(root, rowHeight);
    }

    private static IEnumerable<T> Descendants<T>(DependencyObject root) where T : DependencyObject
    {
        foreach (var child in LogicalTreeHelper.GetChildren(root).OfType<DependencyObject>())
        {
            if (child is T found) yield return found;
            foreach (var deeper in Descendants<T>(child)) yield return deeper;
        }
    }
}
