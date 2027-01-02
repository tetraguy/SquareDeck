using System.Windows;
using System.Windows.Media;
using SquareDeck.Services;

namespace SquareDeck.Screens;

/// <summary>The in-game menu's tabs: their order, which ones show, and the one it opens on (Settings, In-game menu).</summary>
public static class QuickMenuTabs
{
    /// <summary>Each tab's number (QuickMenuWindow builds them by it), name in the settings file, name and icon.</summary>
    public static readonly (int Id, string Key, string Name, string Glyph)[] All =
    {
        (0, "details", "Details", "\uE946"), (1, "game", "Game", "\uE7FC"), (2, "performance", "Performance", "\uEC4A"),
        (3, "settings", "Settings", "\uE9E9"), (4, "device", "Device", "\uE7F8"), (5, "spotify", "Spotify", "\uE8D6"),
    };

    /// <summary>Game and Performance can be moved but not taken out.</summary>
    public static bool AlwaysThere(string key) => key is "game" or "performance";

    public static (int Id, string Key, string Name, string Glyph) Of(string key) => All.FirstOrDefault(t => t.Key == key);

    /// <summary>Every tab in the order chosen, shown or not. One the saved order doesn't know goes at the end.</summary>
    public static List<string> Order(Settings s)
    {
        var order = (s.QuickMenuTabOrder ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries).Where(k => All.Any(t => t.Key == k)).Distinct().ToList();
        order.AddRange(All.Select(t => t.Key).Where(k => !order.Contains(k)));
        return order;
    }

    public static bool Shown(Settings s, string key) =>
        AlwaysThere(key) || (key == "spotify" ? s.QuickMenuSpotify : !(s.QuickMenuTabsOff ?? "").Split(',').Contains(key));

    public static void Show(Settings s, string key, bool on)
    {
        if (AlwaysThere(key)) return;
        if (key == "spotify") { s.QuickMenuSpotify = on; return; }
        var off = (s.QuickMenuTabsOff ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries).Where(k => k != key).ToList();
        if (!on) off.Add(key);
        s.QuickMenuTabsOff = string.Join(",", off);
    }

    /// <summary>The tab the menu opens on.</summary>
    public static int Start(Settings s)
    {
        string key = s.QuickMenuStart == "last" ? s.QuickMenuLastTab ?? "game" : s.QuickMenuStart ?? "game";
        return All.Any(t => t.Key == key) && Shown(s, key) ? Of(key).Id : 1;
    }

    public static string StartName(Settings s) => s.QuickMenuStart == "last" ? "Where you left it" : Of(s.QuickMenuStart ?? "game").Name ?? "Game";
}

/// <summary>Settings, In-game menu, Tabs: shows or hides each and moves it along.</summary>
public sealed class QuickMenuTabsScreen : ListScreen
{
    public QuickMenuTabsScreen() : base("In-game menu tabs") { }

    protected override void Build()
    {
        var s = Host.Settings;
        AddNote("Left to right, as the menu shows them. Choose a tab to move it or take it out. Game and Performance are always there.");
        int at = 0;
        foreach (string key in QuickMenuTabs.Order(s))
        {
            string k = key;
            bool on = QuickMenuTabs.Shown(s, k);
            AddRow(QuickMenuTabs.Of(k).Name, on ? (++at).ToString() : "Hidden", QuickMenuTabs.Of(k).Glyph, click: () => _ = ChangeAsync(k),
                subtitle: k == "spotify" ? "Your playlists and songs while you play. Needs Spotify Premium" : null);
        }
        AddRow("Back to the usual tabs", null, "\uE777", click: () =>
        {
            s.QuickMenuTabOrder = "";
            s.QuickMenuTabsOff = "";
            s.QuickMenuSpotify = true;
            s.Save();
            Rebuild();
        });
    }

    private async Task ChangeAsync(string key)
    {
        var s = Host.Settings;
        var order = QuickMenuTabs.Order(s);
        int at = order.IndexOf(key);
        bool on = QuickMenuTabs.Shown(s, key);
        var options = new List<(string Label, string Glyph, Action Run)>();
        void Move(int to) { order.RemoveAt(at); order.Insert(Math.Clamp(to, 0, order.Count), key); s.QuickMenuTabOrder = string.Join(",", order); }
        if (at > 0) options.Add(("Move earlier", "\uE76B", () => Move(at - 1)));
        if (at < order.Count - 1) options.Add(("Move later", "\uE76C", () => Move(at + 1)));
        if (at > 1) options.Add(("Make it the first", "\uE892", () => Move(0)));
        if (!QuickMenuTabs.AlwaysThere(key)) options.Add((on ? "Hide this tab" : "Show this tab", on ? "\uED1A" : "\uE7B3", () => QuickMenuTabs.Show(s, key, !on)));
        int choice = await Host.AskWithIconsAsync(QuickMenuTabs.Of(key).Name, null, options.Select(o => (o.Label, o.Glyph)).ToArray());
        if (choice < 0) return;
        options[choice].Run();
        s.Save();
        FocusLabel = QuickMenuTabs.Of(key).Name;
        Rebuild();
    }
}

/// <summary>A sun whose rays light up one after another as the screen gets brighter.</summary>
public sealed class SunIcon : FrameworkElement
{
    private double _level = -1;
    private Brush _ink = Brushes.White;

    public SunIcon(double size) { Width = Height = size; VerticalAlignment = VerticalAlignment.Center; IsHitTestVisible = false; }

    /// <param name="level">0 to 1.</param>
    public void Show(double level, Brush ink)
    {
        level = Math.Clamp(level, 0, 1);
        if (Math.Abs(level - _level) < 0.001 && Equals(ink, _ink)) return;
        _level = level;
        _ink = ink;
        InvalidateVisual();
    }

    protected override void OnRender(DrawingContext dc)
    {
        double c = Width / 2, core = Width * (0.15 + 0.06 * _level);
        dc.DrawEllipse(_level > 0.02 ? _ink : null, new Pen(_ink, Width * 0.07), new Point(c, c), core, core);
        const int rays = 8;
        double lit = _level * rays;
        for (int i = 0; i < rays; i++)
        {
            // Each ray grows in as its share of the brightness is reached; the ones to come show as faint stubs.
            double part = Math.Clamp(lit - i, 0, 1), a = (i * 45 - 90) * Math.PI / 180;
            double from = Width * 0.33, to = from + Width * (0.04 + 0.13 * part);
            dc.PushOpacity(part > 0 ? 0.45 + 0.55 * part : 0.25);
            dc.DrawLine(new Pen(_ink, Width * 0.08) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round },
                new Point(c + from * Math.Cos(a), c + from * Math.Sin(a)), new Point(c + to * Math.Cos(a), c + to * Math.Sin(a)));
            dc.Pop();
        }
    }
}
