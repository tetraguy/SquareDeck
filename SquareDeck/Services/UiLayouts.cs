namespace SquareDeck.Services;

/// <summary>One whole-app layout (Settings > Home screen > UI layout, and the Layout step of setup).</summary>
/// <param name="Library">The Game library layout that goes with it (LibraryScreen.Layouts).</param>
/// <param name="Settings">The Settings view that goes with it (SettingsScreen.Layouts).</param>
public sealed record UiLayout(string Id, string Name, string About, string Library, string Settings);

/// <summary>
/// Experimental "UI layout" (9.0.30): the whole app arranged another way. Classic is the layout SquareDeck has always
/// had; each of the others moves the same pieces (your profile, the status icons, the games, the game's details, the
/// round buttons, the now-playing button and the button hints) somewhere else on Home, and the Game library, Settings
/// and the other pages follow with a matching arrangement. Colors, fonts and sounds still come from the UI style.
/// </summary>
public static class UiLayouts
{
    public const string Lab = "uilayout";

    public static readonly UiLayout[] All =
    {
        new("classic", "Classic", "The layout you know: the games in a row, the round buttons under them", "", ""),
        new("rail", "Side Rail", "The buttons in a slim rail down the left, your profile at the top of it; the games and their details to the right", "compact", "panes"),
        new("hero", "Hero Spotlight", "The game's name large at the top, smaller covers under it and the buttons in a floating pill", "spotlight", "drawer"),
        new("bento", "Bento Grid", "The highlighted game as a big card with the next ones in tiles beside it; the buttons are tabs in the top bar", "large", "tiles"),
        new("coverflow", "Coverflow", "The covers turned in 3D, the highlighted one big in the middle with its details under it", "posters", "column"),
        new("list", "Library List", "Your games as a list down the left and a large preview of the highlighted one; the buttons are tabs in the top bar", "focus", "wide"),
        new("diagonal", "Diagonal Split", "A slanted panel with the game's details and the buttons in a grid, its artwork filling the rest", "shelves", "drawer"),
        new("arc", "Arc Dock", "The games across the middle and the buttons curving along an arc at the bottom", "showcase", "column"),
        new("light", "Minimal Light", "Bright and airy: a big card, tiles beside it and white buttons, with the whole app in its light colors", "sidebar", "tiles"),
        // 9.0.31
        new("cinema", "Cinema", "The game's artwork fills the screen like a film poster: its name large at the bottom, a slim row of covers under it and the buttons beside them", "spotlight", "drawer"),
        new("stack", "Card Stack", "The highlighted cover in front of a fanned-out deck of the next games, its details beside it and the buttons under them", "large", "column"),
        // 9.0.32: inspired by the three big console home screens (their arrangement only; no names, logos or sounds of theirs).
        new("ps", "Console Home", "Inspired by the PlayStation 5 home: the buttons as tabs at the top left, a small row of game icons under them, the game's artwork filling the screen and its logo large with Play, More and favorite", "large", "column"),
        new("xbox", "Dashboard", "Inspired by the Xbox dashboard: the artwork across the top, a big row of tiles and the buttons as wide labeled pins in a grid under it", "compact", "panes"),
        new("bigpicture", "Big Screen", "Inspired by Steam's Big Picture mode: a row of tall game posters, the game's details with a green Play button under them, and the buttons in a menu that slides in from the left", "posters", "panes"),
        // 9.0.35: four more, from modern TV and console home screens.
        new("topshelf", "Top Shelf", "Inspired by Apple TV: the buttons as tabs centered at the top, the game's artwork sharp across the top half and a row of rounded icons under it", "showcase", "column"),
        new("living", "Living Room", "Inspired by Google TV and Netflix on a TV: a slim rail of buttons on the left and three shelves (your games, favorites, apps) under the game's artwork; Up and Down move between them", "shelves", "panes"),
        new("orbit", "Orbit", "Your covers ride round a 3D ring: the highlighted one big at the front, the rest shrinking away round the back as it turns", "posters", "column"),
        new("spatial", "Spatial", "Inspired by mixed-reality headsets: a floating window of frosted glass with your covers and the game's details, and the buttons in a glass dock under it", "large", "tiles"),
        new("wall", "Game Wall", "A wall of covers, three rows deep, to see lots of games at once: move up, down, left and right through it", "mini", "tiles"),
    };

    /// <summary>The layout in use (Settings > Home screen > UI layout; out of Experimental since 9.0.33, Classic to start with).</summary>
    /// <summary>
    /// 9.0.37: layouts are made for the Switch UI style. With any other style SquareDeck stays Classic and the layout
    /// settings are hidden, so a style's own design and a layout never clash. The layout you picked is kept for when
    /// you're back on Switch.
    /// </summary>
    public static bool Available => UiStyles.Current.Id == "switch";

    public static string Current
    {
        get
        {
            if (!Labs.On(Lab) || !Available) return "classic";
            string id = Labs.Get("uilayout.id", "classic");
            return All.Any(l => l.Id == id) ? id : "classic";
        }
    }

    public static UiLayout CurrentLayout => All.First(l => l.Id == Current);

    public static bool Active => Current != "classic";

    public static void Choose(string id) => Labs.Put("uilayout.id", All.Any(l => l.Id == id) ? id : "classic");

    /// <summary>Whether the Game library and Settings take the layout's arrangement (on unless turned off on its page).</summary>
    public static bool PagesFollow
    {
        get => Labs.Get("uilayout.follow", "1") == "1";
        set => Labs.Put("uilayout.follow", value ? "1" : "0");
    }

    /// <summary>Off once you pick a library layout yourself while a UI layout is in use (your pick wins).</summary>
    public static bool LibraryFollows
    {
        get => Labs.Get("uilayout.followlib", "1") == "1";
        set => Labs.Put("uilayout.followlib", value ? "1" : "0");
    }

    /// <summary>The Game library layout to use instead of the one chosen in Settings, or null.</summary>
    public static string? LibraryOverride => Active && PagesFollow && LibraryFollows && CurrentLayout.Library.Length > 0 ? CurrentLayout.Library : null;

    /// <summary>The Settings view to use instead of the usual one, or null.</summary>
    public static string? SettingsOverride => Active && PagesFollow && CurrentLayout.Settings.Length > 0 ? CurrentLayout.Settings : null;

    /// <summary>Minimal Light puts the whole app in its light colors, whatever the theme is set to.</summary>
    public static bool ForcesLight => Current == "light";
}
