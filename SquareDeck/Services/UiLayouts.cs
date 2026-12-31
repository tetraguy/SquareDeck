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
        // 10.5.0: after the big-screen mode of PC game stores (the arrangement only; no names, logos or sounds of theirs).
        new("bigpicture", "Big Picture", "The game's artwork behind everything, sharp. A Recent Games row along the bottom: where you left off, large, then tall covers. The buttons under them, and your picture at the top right", "", ""),
        // 10.5.0: one game in the spotlight.
        new("spotlight", "Spotlight", "The highlighted game large in the middle of a row of tall covers, with its name, Play, favorite and More, and its details under it. The buttons sit in the top bar beside your picture", "", ""),
        // Inspired by console home screens (their arrangement only; no names, logos or sounds of theirs).
        // 10.5.0: like a launcher on a PC.
        new("desktop", "Desktop", "A sidebar with every button and its name, your picture, the clock, the status icons and search. Beside it the game's artwork with its logo, description, Play and the developer's screenshots, and a row of tall covers along the bottom", "", ""),
        // 10.5.0 (the id isn't "dashboard": a layout removed in 9.1.8 had that one)
        new("dashboard2", "Dashboard", "Tall covers standing on a curved floor of dark glass, each with its reflection: the highlighted one large at the left with a white glow, the others in a line going away to the right. Its name is under it. The buttons are small, at the top in the middle", "", ""),
        // 10.5.0 (MainWindow.Stage.cs)
        new("marquee", "Marquee", "Wide banners stacked down the left, the highlighted one larger, with the game's name, description and Play beside them. Up and down move through them", "", ""),
        new("shelf", "Shelf", "Your games as spines standing on a shelf, each with its name up it. The highlighted one is pulled out to show its whole cover, with its name and Play under the shelf", "", ""),
        new("cartridge", "Cartridge", "An old television showing the game's artwork with its name and Play beside it, and a row of cartridges under it: the highlighted one lifts out of the slot", "", ""),
        new("cascade", "Cascade", "The highlighted cover large at the left with its name and Play under it, and the others stepping away up and to the right, each a little darker", "", ""),
        new("wheel", "Wheel", "A list of your games' names down the left, the highlighted one large, with its artwork, details and Play beside it. Up and down move through the list", "", ""),
        new("magazine", "Magazine", "Like a magazine page: the game's name very large with its description and Play, a tall cover on the right, and a numbered index of your games along the bottom", "", ""),
        new("timeline", "Timeline", "Tall covers hung on a line by when you last played them: today, yesterday, last week. The highlighted one is first and larger, with its name and Play under the line", "", ""),
        // 10.5.0
        new("katana", "Katana", "Every game is a slanted blade. The highlighted one is open, with its artwork and its logo; the games after it are thin blades beside it, each with its logo along it. Moving along slides the next blade in over it. The buttons are small, at the top in the middle", "", ""),
        // Curved sheets (MainWindow.Blades.cs), after a console menu of the 2000s: the arrangement only.
        new("blades", "Blades", "Favorites, Games, Apps and the Game library as curved sheets stacked at the sides, with their names up the edges: left and right turn them. The open one has its games in a list, with the highlighted game's artwork, details and description beside it", "", ""),
        // 10.5.0
        new("deckstation", "DeckStation", "A row of small square covers under the top bar, the highlighted one larger with its name beside it. The game's artwork fills the screen, with its logo, details and Play at the bottom left. The buttons sit in the top bar beside your picture", "", ""),
    };

    // (10.5.0: Desktop is added to the list just above.)

    /// <summary>10.5.0: DeckStation's covers are squares unless you've chosen a shape yourself (Settings > Game art).</summary>
    public static bool SquareByDefault => Current is "deckstation" or "cartridge" or "blades";

    /// <summary>10.5.0: Big Picture's covers are tall grids unless you've chosen a shape yourself (Settings > Game art).</summary>
    public static bool TallByDefault => Current is "bigpicture" or "spotlight" or "desktop" or "dashboard2" or "timeline" or "magazine" or "shelf" or "cascade";

    /// <summary>10.5.0: Marquee's banners are the wide covers unless a shape has been chosen.</summary>
    public static bool WideByDefault => Current is "marquee";

    /// <summary>
    /// 9.1.14: Cinema shows the game's logo in
    /// its place by default. Turning "Game logos instead of names" off while one is in use keeps them as names in all of
    /// them; Classic follows the setting itself.
    /// </summary>
    public static bool LogosByDefault => Current is "cinema" or "deckstation" or "desktop" or "magazine" or "marquee" or "cartridge"; // 10.5.0: DeckStation shows the logo where the name would be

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
        // 10.8.1: the layouts built round the game's artwork (it fills the screen behind everything) now follow
        // "Hero background behind the home row", so choosing one turns that on: the layout starts as it's meant to
        // look, and the switch takes the artwork away again. Not over a live wallpaper, which shows instead.
        if (id is "cinema" or "bigpicture" or "deckstation" or "desktop" or "spotlight" && s.DynamicBackground.Length == 0 && !s.HeroBackgrounds)
        {
            s.HeroBackgrounds = true;
            s.Save();
        }
    }

    /// <summary>Whether the Game library and Settings take the layout's arrangement (on unless turned off on its page).</summary>
    public static bool PagesFollow
    {
        // 10.6.1: always off. A Home UI layout changes the home screen only; its switch was removed, and anyone who
        // had it on gets their own Game library layout and Settings view back.
        get => false;
        set { }
    }

    /// <summary>
    /// 10.6.1: the Game library's own designs (Settings > Themes > Library UI layout; Screens/LayoutLibrary.cs draws
    /// the two besides Default). "default" is the library SquareDeck has always had. Eleven more were tried and taken
    /// out again, and so was the switch that made the library follow the Home UI layout: the one picked is the one used.
    /// </summary>
    public static readonly (string Id, string Name, string About)[] LibraryDesigns =
    {
        ("default", "Default", "The library you know: the sections down the left, the games in a grid and the highlighted game's card on the right"),
        ("bigpicture", "Big Picture", "Sections as tabs, two rows of tall covers, and the highlighted game's name and Play along the bottom"),
        ("desktop", "Desktop", "The sections down a sidebar with their counts, and a grid of covers with their names beside it"),
        ("blades", "Blades", "Every section a curved sheet stacked at the sides, the open one with its games in a list and the highlighted game's artwork, description and Play beside it"),
    };

    /// <summary>The library design in use: the one picked (Default to start with, and for anyone who had a removed one).</summary>
    public static string LibraryDesign
    {
        get
        {
            string id = Labs.Get("uilayout.libchoice", "default");
            return LibraryDesigns.Any(d => d.Id == id) ? id : "default";
        }
        set => Labs.Put("uilayout.libchoice", value);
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
