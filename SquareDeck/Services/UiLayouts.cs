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

    /// <summary>
    /// 9.2.5: Side Rail and Console Home were removed; Classic and Cinema remain.
    /// 9.1.18: Big Screen was removed as well.
    /// 9.1.17: Hero Spotlight, Diagonal Split, Library List and Minimal were removed too; anyone using one is back on Classic.
    /// 9.1.8: fewer layouts, each made better: Classic, Cinema, Hero Spotlight, Side Rail, Diagonal Split, Library List,
    /// Minimal (white, dark or OLED), Console Home and Big Screen. The others (Bento Grid, Coverflow, Arc Dock, Card Stack,
    /// Dashboard, Top Shelf, Living Room, Orbit, Spatial, Game Wall) were removed; anyone using one is back on Classic.
    /// </summary>
    public static readonly UiLayout[] All =
    {
        new("classic", "Classic", "The layout you know: the games in a row, the round buttons under them", "", ""),
        new("cinema", "Cinema", "The game's artwork fills the screen like a film poster: its name large at the bottom, a slim row of covers under it and the buttons beside them", "spotlight", "drawer"),
        // Inspired by console home screens (their arrangement only; no names, logos or sounds of theirs).
    };

    /// <summary>
    /// 9.1.14: Cinema shows the game's logo in
    /// its place by default. Turning "Game logos instead of names" off while one is in use keeps them as names in all of
    /// them; Classic follows the setting itself.
    /// </summary>
    public static bool LogosByDefault => Current is "cinema";

    public static bool LayoutLogos
    {
        get => Labs.Get("uilayout.logos", "1") == "1";
        set => Labs.Put("uilayout.logos", value ? "1" : "0");
    }

    /// <summary>Whether game logos take the place of names now (the layout's default, or Settings > Themes).</summary>
    /// 9.4.2: Cinema's big title is always the game's logo, and the name over the highlighted tile is always the name (the
    /// logo is already on screen twice there). The "Game logos instead of names" setting is gone; Classic shows names.
    public static bool LogosOn(Settings s) => LogosByDefault;

    /// <summary>9.4.2: the name over the highlighted tile stays the game's name in every layout (no logo in its place).</summary>
    public static bool TileLogos => false;

    /// <summary>The layout in use (Settings > Home screen > UI layout; out of Experimental since 9.0.33, Classic to start with).</summary>
    /// <summary>
    /// 9.1.16: every UI layout works with every UI style (9.0.37 kept them to the Switch style). The layout arranges
    /// Home and the pages; the style still gives its colors, fonts, sounds, wallpaper and shapes.
    /// </summary>
    public static bool Available => true;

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

    /// <summary>
    /// 9.1.5 kept UI styles to the Classic layout; since 9.1.16 layouts and styles mix freely, so nothing is locked.
    /// (The checks stay where they were, for if a layout ever needs it again.)
    /// </summary>
    public static bool StylesLocked => false;

    public const string StylesLockedNote = "UI styles can be changed with the Classic layout only. The other layouts are made for the Switch style, and another style could break how they look. To change the style, go back to Classic first.";

    /// <summary>
    /// Switches the layout. 9.2.0: the logo-or-name choice follows it: Cinema turns game logos
    /// on, and going back to Classic turns them off so it shows the games' names. Either can be changed afterwards in
    /// Settings > Themes > "Game logos instead of names".
    /// </summary>
    public static void Choose(string id, Settings s)
    {
        id = All.Any(l => l.Id == id) ? id : "classic";
        bool changed = id != Current;
        Labs.Put("uilayout.id", id);
        if (!changed) return;
        // 9.4.2: logos follow the layout alone now (Cinema's big title), so there's nothing to switch here.
        // 9.4.2: a new layout starts with the Game library and Settings as they are; turn "follow the layout" on to change them.
        PagesFollow = false;
    }

    /// <summary>Whether the Game library and Settings take the layout's arrangement (on unless turned off on its page).</summary>
    public static bool PagesFollow
    {
        get => Labs.Get("uilayout.follow", "0") == "1"; // 9.4.2: off by default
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
}
