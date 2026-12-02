using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using SquareDeck.Services;

namespace SquareDeck.Screens;

/// <summary>
/// Experimental "UI layout" (9.0.30): pick how the whole app is arranged. Each layout is a card with a small drawing of
/// its home screen; A switches to it straight away (Home changes behind this page), B leaves.
/// </summary>
public sealed class UiLayoutScreen : ListScreen
{
    public UiLayoutScreen() : base("UI layout") { }

    protected override void Build()
    {
        string current = UiLayouts.Current;
        AddHeader("Layouts");
        var wrap = new WrapPanel { HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 4, 0, 8) };
        Button? focus = null;
        foreach (var layout in UiLayouts.All)
        {
            var l = layout;
            bool chosen = l.Id == current;
            var face = new StackPanel { Width = 236, Margin = new Thickness(10) };
            var frame = new Border { Width = 236, Height = 133, CornerRadius = new CornerRadius(10), ClipToBounds = true, Child = Preview(l.Id) };
            frame.SetResourceReference(Border.BackgroundProperty, "BgBrush");
            frame.SetResourceReference(Border.BorderBrushProperty, chosen ? "AccentBrush" : "SubtleBrush");
            frame.BorderThickness = new Thickness(chosen ? 3 : 1);
            face.Children.Add(frame);
            var nameRow = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(2, 10, 0, 2) };
            if (chosen)
            {
                var tick = Ui.Glyph("\uE73E", 16, "AccentBrush");
                tick.Margin = new Thickness(0, 2, 8, 0);
                nameRow.Children.Add(tick);
            }
            nameRow.Children.Add(Ui.Text(l.Name, 18, chosen ? "AccentBrush" : "FgBrush", bold: true));
            face.Children.Add(nameRow);
            var about = Ui.Text(l.About, 12, "SubtleBrush");
            about.TextWrapping = TextWrapping.Wrap;
            about.Height = 50;
            about.TextTrimming = TextTrimming.CharacterEllipsis;
            about.Margin = new Thickness(2, 0, 0, 0);
            face.Children.Add(about);
            var card = new Border { Child = face, CornerRadius = new CornerRadius(Math.Max(Theme.TileCorner, 10)) };
            card.SetResourceReference(Border.BackgroundProperty, "CircleBrush");
            var tile = Ui.Tile(card);
            tile.Margin = new Thickness(6);
            tile.Click += (_, _) =>
            {
                if (l.Id == UiLayouts.Current) return;
                UiSound.Select();
                UiLayouts.Choose(l.Id, Host.Settings);
                Host.ApplyLook();
                // Settings and other pages are laid out when they open: this page is rebuilt now, the rest follow when opened.
                Rebuild();
                FocusLater(Rows.Children.OfType<WrapPanel>().SelectMany(w => w.Children.OfType<Button>()).ElementAtOrDefault(Array.FindIndex(UiLayouts.All, x => x.Id == l.Id)));
            };
            if (chosen) focus = tile;
            wrap.Children.Add(tile);
        }
        Rows.Children.Add(wrap);

        if (UiLayouts.StylesLocked) AddNote("With this layout, SquareDeck keeps the Switch style: UI styles can be changed with the Classic layout only, so a style can't break the layout's look.");
        AddHeader("Options");
        AddRow("Game library and Settings follow the layout", UiLayouts.PagesFollow ? "On" : "Off", "\uE8A9", click: () =>
        {
            UiLayouts.PagesFollow = !UiLayouts.PagesFollow;
            if (UiLayouts.PagesFollow) UiLayouts.LibraryFollows = true;
            Rebuild();
        }, subtitle: "Each layout comes with a library layout, a Settings view and page decorations to match. Off: they keep the ones you chose");
        var now = UiLayouts.CurrentLayout;
        if (now.Id != "classic" && UiLayouts.PagesFollow)
        {
            string lib = LibraryScreen.Layouts.FirstOrDefault(x => x.Id == now.Library).Name ?? now.Library;
            string set = SettingsScreen.Layouts.FirstOrDefault(x => x.Id == now.Settings).Name ?? now.Settings;
            AddNote($"{now.Name} uses the {lib} library layout and the {set} Settings view.");
        }
        AddNote("Colors, fonts, sounds and backgrounds still come from your UI style (Settings > Themes). Classic puts everything back where it always was.");
        if (focus != null) FocusLater(focus);
    }

    // ---------------------------------------------------------------- the little drawings

    private const double W = 236, H = 133;

    /// <summary>A small sketch of the layout's home screen, in the style's colors.</summary>
    internal static UIElement Preview(string id)
    {
        var c = new Canvas { Width = W, Height = H, ClipToBounds = true };
        Brush ink = Res("FgBrush");
        Brush panel = Res("CircleBrush");
        Brush accent = Res("AccentBrush");
        Brush faint = Res("SubtleBrush");

        void Box(double x, double y, double w, double h, Brush fill, double r = 3, Brush? stroke = null, double opacity = 1)
        {
            var b = new Rectangle { Width = w, Height = h, RadiusX = r, RadiusY = r, Fill = fill, Opacity = opacity };
            if (stroke != null) { b.Stroke = stroke; b.StrokeThickness = 1.8; }
            Canvas.SetLeft(b, x); Canvas.SetTop(b, y); c.Children.Add(b);
        }
        void Dot(double x, double y, double d, Brush fill, Brush? stroke = null)
        {
            var e = new Ellipse { Width = d, Height = d, Fill = fill };
            if (stroke != null) { e.Stroke = stroke; e.StrokeThickness = 1.5; }
            Canvas.SetLeft(e, x - d / 2); Canvas.SetTop(e, y - d / 2); c.Children.Add(e);
        }
        void Art(double x, double y, double w, double h, double r = 3, bool ring = false) =>
            Box(x, y, w, h, Gradient(), r, ring ? accent : null);
        void Footer()
        {
            Box(10, H - 18, W - 20, 1, faint, 0, null, 0.6);
            Dot(18, H - 9, 7, faint);
            Box(28, H - 12, 30, 6, panel, 3);
            Box(W - 62, H - 12, 52, 6, faint, 3, null, 0.6);
        }
        void Status(double avatarX = 12)
        {
            Dot(avatarX, 10, 10, accent);
            Box(W - 60, 7, 50, 5, faint, 2, null, 0.8);
        }
        void Buttons(double x, double y, int n, double d, double gap, bool first = true)
        {
            for (int i = 0; i < n; i++) Dot(x + i * (d + gap) + d / 2, y, d, panel, i == 0 && first ? accent : null);
        }

        switch (id)
        {
            case "cinema":
                Art(0, 0, W, H, 0);
                Box(0, 0, W * 0.62, H, Res("BgBrush"), 0, null, 0.55);
                Box(0, H - 52, W, 52, Res("BgBrush"), 0, null, 0.6);
                Dot(12, 10, 10, accent);
                Box(W - 60, 7, 50, 5, faint, 2, null, 0.8);
                Box(14, 46, 40, 3, accent, 1); Box(14, 52, 104, 14, Brushes.White, 3, null, 0.95); Box(14, 70, 70, 3, faint, 1);
                Buttons(132, 82, 8, 7, 4);
                Art(14, 92, 20, 20, 3, true); for (int i = 1; i < 8; i++) Art(14 + i * 24, 94, 18, 18);
                break;
            default: // classic
                Status();
                Box(16, 20, 40, 4, accent, 1);
                Art(16, 28, 64, 42, 3, true); Art(84, 28, 42, 42); Art(130, 28, 42, 42); Art(176, 28, 42, 42);
                Buttons(48, 88, 10, 10, 4.5);
                break;
        }
        Footer();
        return c;
    }

    private static Brush Res(string key) => Application.Current?.Resources[key] as Brush ?? Brushes.Gray;

    /// <summary>Stands in for game artwork: a soft gradient from the highlight color.</summary>
    private static Brush Gradient()
    {
        var accent = (Application.Current?.Resources["AccentBrush"] as SolidColorBrush)?.Color ?? Colors.SteelBlue;
        var g = new LinearGradientBrush(Color.FromArgb(0xFF, (byte)(accent.R * 0.55), (byte)(accent.G * 0.55), (byte)(accent.B * 0.7)),
                                        Color.FromRgb(0x2A, 0x30, 0x40), 45);
        g.Freeze();
        return g;
    }
}
