using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Effects;

namespace SquareDeck.Services;

/// <summary>
/// One whole look for the launcher: colors, type, corners, the shape of the buttons, how big the tiles are,
/// how the game's artwork sits behind the home screen, and where things go on it. Pages pick up the colors,
/// type, corners and backdrop through the shared resources set in <see cref="UiStyles.ApplyResources"/>.
/// </summary>
public sealed record UiStyle
{
    public string Id { get; init; } = "";
    public string Name { get; init; } = "";
    public string Description { get; init; } = "";

    // Colors: background, text, secondary text, panels/rows, tiles, highlight ("" = the theme's own).
    // Null = the normal light/dark theme colors. Light is used when the theme is set to light (or always, with ForceLight).
    public string[]? Dark { get; init; }
    public string[]? Light { get; init; }
    public bool ForceLight { get; init; }
    public string Font { get; init; } = "Segoe UI";

    public double? TileCorner { get; init; }   // null = the corner setting in Themes
    public double RowCorner { get; init; } = 10;
    public double RingThickness { get; init; } = 4;
    public string Shadow { get; init; } = "soft"; // soft, hard (comic offset), none
    public bool Glow { get; init; }            // a soft glow in the highlight color around the selection
    public string[]? RingColors { get; init; }  // the highlight ring as a gradient (Switch); null = the highlight color
    public AdvancedSkin? Skin { get; init; }      // Advanced styles: their artwork (Skins\), drawn over the Switch layout
    public string? IconSkin { get; init; }        // a style of your own: another style's home button icons only (a Skins\ folder), when it has no artwork of its own
    public bool Legendary { get; init; }          // an Advanced style drawn by Claude, shown in Themes > Legendary instead of Advanced
    public bool Mythical { get; init; }           // the top tier: drawn by Claude with the richest artwork, shown in Themes > Mythical
    public string? Unlock { get; init; }          // an Unlockable style's goal ("hours:10", "achievements:100", "finished:10", "streak:7", "nights:5"); see StyleUnlocks
    public string? SkinVariant { get; init; }     // the color variant of that artwork in use (set from settings)
    public bool Glass { get; init; }           // frosted panels with a bright rim over blurred art
    public bool DarkGlass { get; init; }       // with Glass: smoked dark glass instead of white frost
    public bool LightGlass { get; init; }      // with Glass: bright milky glass with dark text
    public bool Gloss { get; init; }           // glossy, bubbly buttons with a shine across their top half (Aero)
    public string Wallpaper { get; init; } = "";
    // What the style comes with when it's chosen (Settings > Appearance > "Match wallpaper, sounds and music"):
    public string? Mode { get; init; }              // Windows-style theme it comes with: "light", "dark" or "oled" (null = worked out from its colors)
    public string Sounds { get; init; } = "classic";  // a built-in sound set, or "pack:(folder)" for a sound pack
    public string Music { get; init; } = "";          // menu music: "track:(name)", "pack:(folder)", or "" for none
    public string? NavSounds { get; init; }           // a sound set for moving the highlight (null = the same as Sounds)
    public string? TileAnimation { get; init; }       // how the selected game stands out (Motion.TileHighlights), or null to leave yours
    /// <summary>The game-start chime the style brings (an id from UiSound.LaunchChimes), or null to leave yours.</summary>
    public string? LaunchChime { get; init; }
    public string? Glyphs { get; init; }            // button pictures it comes with: "pixel", "default" or "oem" (the handheld's own, where it has a set); null = your own choice
    /// <summary>10.6.3: the startup animation the style brings (an id from MainWindow.BootAnimations, where it's offered), or null to leave yours.</summary>
    public string? Intro { get; init; }
    public string Moving { get; init; } = "";         // a moving background (a video in Backgrounds), or "" for none  // a built-in picture behind everything (shown sharp, even with Glass) unless you pick your own
    public string[]? Backdrop { get; init; }   // gradient colors (top to bottom) behind everything when there's no wallpaper
    public string? Stroke { get; init; }       // an outline on panels, rows and tiles ("accent" = the highlight color)
    public double StrokeWidth { get; init; } = 1;

    // Round buttons under the games.
    public string Buttons { get; init; } = "circle"; // circle, square, card (icon + name), tab (pill with name), small
    public double SquareCorner { get; init; } = -1;  // corner for "square" buttons; -1 = the row corner plus a little
    public bool OutlineButtons { get; init; }        // see-through buttons with only an outline
    public bool ButtonDock { get; init; }            // the buttons sit together on one frosted shelf
    public string ButtonLook { get; init; } = "";      // "" (the usual fill), accent (filled with the highlight color), neon (glowing rings)
    public string DockLook { get; init; } = "glass";  // the shelf: glass (frosted), solid, outline, glow
    public HorizontalAlignment ButtonsAlign { get; init; } = HorizontalAlignment.Center;

    // Home layout: the seven rows (top bar, games, info, buttons, button name, space, footer), the size of the
    // tiles (1 = 270), extra space between them, how much the selected one grows, and where the game's name goes.
    public double[] Rows { get; init; } = { 118, 326, 34, 100, 34, 0, 72 };
    public double TileScale { get; init; } = 1;
    public double TileGap { get; init; }
    public double SelectGrow { get; init; } = 1;
    public VerticalAlignment GamesAlign { get; init; } = VerticalAlignment.Stretch;
    public string Title { get; init; } = "above"; // above the tile, inside (on the tile), big (large, left), row (under the row), none
    public string RowHeader { get; init; } = "";
    public bool PlayPill { get; init; }
    public bool TitleLogo { get; init; }          // with Title = "big": the game's logo picture instead of its name

    // The highlighted game's artwork behind the home screen.
    public double HeroOpacity { get; init; } = 0.28;
    public double HeroBlur { get; init; } = 28;
    public string HeroScrim { get; init; } = "none"; // none, bottom, left
    public bool PageHero { get; init; }              // pages show it too, blurred

    // Whole-screen arrangements (see MainWindow.Layouts):
    //   classic  the rows above (Switch and most styles)
    //   hero     the game's logo, details and Play big at the top, the library row along the bottom (Waves, Xenon, Grids)
    //   toprow   small tiles right under the top bar, the game's name and Play large at the bottom left (Sphere)
    //   sidebar  a navigation sidebar on the left, the game and a "Recently played" row on the right (Desktop)
    //   stage    the selected game large in the middle, its name and buttons centered under it (Stage)
    public string Layout { get; init; } = "classic";
    public bool NavTabs { get; init; }              // the buttons become text tabs (and icons) in the top bar
    public bool TabPill { get; init; }              // with NavTabs: the current tab is a filled pill instead of underlined
    public bool Portrait { get; init; }             // tall 2:3 poster tiles with poster art, instead of square
    public bool Wide { get; init; }                 // wide 460×215 header-capsule tiles (Settings > Home screen > Game art)
    public string Actions { get; init; } = "";      // buttons for the selected game: "" none, "icons" (Play, …, ☆), "words" (Play, Add to favorites, More)
    public bool KeyHint { get; init; }              // with Actions: the Play button shows the A / Enter key
    public string Brand { get; init; } = "";        // sidebar heading
    public Point? GrowOrigin { get; init; }         // where the selected tile grows from (null = automatic)
    public bool TopBarFill { get; init; }           // a dark bar behind the top bar
    public string[]? PlayColors { get; init; }      // the Play button's fill (one color, or two for a gradient); null = the highlight color

    public string Footer { get; init; } = "line";    // line, bar (full width), pill (floating), none
    public string Overlay { get; init; } = "none";   // none, scanlines, grid, dots, halftone, carbon, vignette, paper, lcd, hud, notebook, cockpit, sheen
    public string Ambient { get; init; } = "";       // gentle animated decoration behind the home screen (see MainWindow.Ambient)
    public double PageScrim { get; init; } = 0.55;

    /// <summary>Styles that look best with artwork behind them switch it on when chosen.</summary>
    public bool WantsHero => HeroOpacity >= 0.6;

    /// <summary>The theme (Light / Dark / OLED) chosen with this style; null where it suits both.</summary>
    public string? ThemeMode => Mode ?? (ForceLight || (Light != null && Dark == null) ? "light" : Dark != null && Light == null ? "dark" : null);
}

public static class UiStyles
{
    /// <summary>
    /// The styles of the Switch look (Settings > Themes): Switch itself and the others, all keeping Switch's layout. Each draws the home
    /// screen, colors, corners, tiles and buttons its own way, and brings its own wallpaper, sounds and music. An id
    /// that's no longer here (the separate looks removed in 6.15, and the styles removed in 9.1.20) falls back to Switch.
    /// </summary>
    public static readonly UiStyle[] All =
    {
        new()
        {
            Id = "switch", Name = "Switch", Sounds = "pack:Switch 2 Sounds", Music = "track:Sweetness", Moving = "", // 9.0.25: the Switch 2 sounds throughout
            Description = "The original: round buttons and square tiles on a clean background, with a soft blue-to-pink gradient ring around what's highlighted.",
            RingColors = new[] { "#3F7CFF", "#7B6CFF", "#C46BE6", "#FF7FB5", "#55C8FF" },
            NavSounds = "pack:Switch 2 Sounds", // 9.0.3: moving around sounds like the Switch 2
        },
        new()
        {
            Id = "frosted-dark", Name = "Frosted Dark", Sounds = "deep", Music = "track:Waves", Moving = "Black Wave",
            Description = "Smoked glass: dark see-through panels with a thin bright rim, a floating shelf of buttons, cool white highlights.",
            Dark = new[] { "#06070A", "#F2F4F8", "#B3FFFFFF", "#80000000", "#66000000", "#BFE8FF" },
            Font = "file:Vislar-Thin.otf#Vislar#Vislar Thin", TileCorner = 26, RowCorner = 20, RingThickness = 3, Glow = true,
            Glass = true, DarkGlass = true, Buttons = "circle", ButtonDock = true, TileGap = 6, SelectGrow = 1.06,
            Rows = new double[] { 112, 330, 36, 112, 26, 0, 76 },
            HeroOpacity = 1, HeroBlur = 60, PageHero = true, Footer = "pill", PageScrim = 0.4
        },
        new()
        {
            Id = "frosted-light", Name = "Frosted Light", Sounds = "chime", Music = "track:Sun Rays", Moving = "", Wallpaper = "preset:6",
            Description = "Bright milky glass with dark text over soft pastel light: airy panels, a white shelf of buttons and a hint pill.",
            Light = new[] { "#E9EEF6", "#1B2233", "#556079", "#C8FFFFFF", "#A8FFFFFF", "#2F6BFF" }, ForceLight = true,
            Font = "file:Tindamare.ttf#Tindamare", TileCorner = 26, RowCorner = 20, RingThickness = 3, Glow = true,
            Glass = true, LightGlass = true, Buttons = "circle", ButtonDock = true, TileGap = 6, SelectGrow = 1.06,
            Rows = new double[] { 112, 330, 36, 112, 26, 0, 76 },
            HeroOpacity = 0.75, HeroBlur = 60, PageHero = true, Footer = "pill", PageScrim = 0.3
        },
        new()
        {
            Id = "sunset", Name = "Sunset Drive", Sounds = "pack:Dreamy SFX", Music = "track:Sun Rays", Moving = "",
            Description = "Synthwave dusk: a purple-to-orange sky, coral highlights with a soft glow and rounded shapes.",
            Dark = new[] { "#1A0B2E", "#FFF1F8", "#E0B4DD", "#33194F", "#2A1442", "#FF8A5B" },
            Backdrop = new[] { "#140726", "#3D1460", "#A12B6A", "#FF8C42" },
            Font = "file:Synth2-Thin.ttf#Synth#Synth Thin", TileCorner = 14, RowCorner = 14, RingThickness = 3, Glow = true,
            Buttons = "circle", TileGap = 6, SelectGrow = 1.08, HeroOpacity = 0.3, HeroBlur = 36, HeroScrim = "bottom", Footer = "none",
            Overlay = "vignette", Title = "row", Rows = new double[] { 104, 380, 46, 104, 0, 0, 52 }, TileScale = 0.82, GamesAlign = VerticalAlignment.Bottom
        },
        new()
        {
            Id = "terminal", Name = "Terminal", Sounds = "retro", Music = "track:Jumps", Moving = "",
            Description = "A green phosphor console: glowing text, scan lines, square edges and buttons as labelled commands.",
            Dark = new[] { "#020A04", "#7CFF9B", "#3FA35A", "#08190D", "#061309", "#39FF6A" },
            Font = "Cascadia Mono, Consolas", TileCorner = 2, RowCorner = 2, RingThickness = 2, Glow = true, Shadow = "none", Stroke = "accent",
            Buttons = "circle", Rows = new double[] { 118, 326, 34, 70, 0, 0, 60 },
            HeroOpacity = 0.12, HeroBlur = 4, Overlay = "scanlines", PageScrim = 0.75
        },
        new()
        {
            Id = "pop", Name = "Pop Art", Sounds = "arcade", Music = "track:Jumps", Moving = "",
            Description = "Comic-book bold: sunny yellow, thick black outlines, hard drop shadows and a halftone dot pattern.",
            Light = new[] { "#FFE24A", "#111111", "#3A3A3A", "#FFFFFF", "#FF6F91", "#1E4BFF" },
            ForceLight = true, Font = "Segoe UI Black, Segoe UI", TileCorner = 14, RowCorner = 14, RingThickness = 5,
            Shadow = "hard", Stroke = "#111111", StrokeWidth = 3, Buttons = "circle", TileGap = 8,
            HeroOpacity = 0, Overlay = "halftone"
        },
        new()
        {
            Id = "retro", Name = "Retro", Sounds = "retro", Music = "track:Jumps", Moving = "",
            Description = "An old amber monitor: scan lines, chunky square edges and typewriter type.",
            Dark = new[] { "#0B0A06", "#FFE7A8", "#B89C5C", "#1E1A0D", "#16130A", "#FFB000" },
            Font = "file:HomeVideo-Regular.ttf#Home Video", TileCorner = 2, RowCorner = 2, RingThickness = 4, Glow = true, Shadow = "none", Stroke = "accent", Buttons = "circle",
            HeroOpacity = 0.18, HeroBlur = 6, Overlay = "scanlines", PageScrim = 0.7
        },
        new()
        {
            Id = "aero", Name = "Aero", Mode = "light", Sounds = "bubble", Music = "track:Aero", Moving = "Aero",
            Description = "Frutiger Aero: glossy bubble buttons, milky glass, aqua highlights and a glowing aurora over water, with a bright, hopeful soundtrack.",
            Light = new[] { "#DDF3FF", "#06263F", "#2F6585", "#C4FFFFFF", "#9CFFFFFF", "#00A8E8" }, ForceLight = true,
            Font = "Segoe UI", TileCorner = 18, RowCorner = 18, RingThickness = 3, Glow = true,
            Glass = true, LightGlass = true, Gloss = true, Buttons = "circle", ButtonDock = true, TileGap = 6, SelectGrow = 1.07,
            Rows = new double[] { 108, 334, 40, 112, 26, 0, 74 }, Title = "row",
            HeroOpacity = 0, HeroBlur = 0, Footer = "pill", PageScrim = 0.35
        },

        // ---- 6.16: styles built round a wallpaper or moving background with matching colors, sounds and music
        new()
        {
            Id = "first-light", Name = "First Light", Sounds = "chime", Music = "track:Sun Rays", Moving = "City Dawn", Wallpaper = "",
            Description = "The city waking up: dusky plum shadows, warm apricot highlights and bright little chimes, like the first coffee of the day.",
            Dark = new[] { "#1A1420", "#FFF4EC", "#C9A99A", "#2A1E2B", "#251A26", "#FF9E6B" },
            Font = "Corbel, Segoe UI", TileCorner = 12, RowCorner = 12, RingThickness = 3, Buttons = "circle",
            HeroOpacity = 0, Footer = "line"
        },
        new()
        {
            Id = "cloud-nine", Name = "Cloud Nine", Sounds = "pack:Dreamy SFX", Music = "track:Relaxing", Moving = "Heaven", Wallpaper = "",
            Description = "Floating above the clouds: milky glass, periwinkle highlights, dreamy sound effects and music to drift off to.",
            Light = new[] { "#EEF4FF", "#1B2340", "#5D6A8C", "#C8FFFFFF", "#B0FFFFFF", "#6C8CFF" }, ForceLight = true,
            Font = "file:Dreamink_Cream_Ginger.ttf#Dreamink Cream Ginger", TileCorner = 20, RowCorner = 20, RingThickness = 3, Buttons = "circle",
            HeroOpacity = 0, Glass = true, LightGlass = true, Glow = true, Footer = "pill", PageScrim = 0.35
        },
        new()
        {
            Id = "geyser-steam", Name = "Geyser Steam", Sounds = "glass", Music = "track:Waves", Moving = "Yellowstone", Wallpaper = "",
            Description = "Steam rising over hot springs: mineral blues and stone greys, a turquoise spring highlight and clear glassy sounds.",
            Dark = new[] { "#10171A", "#EFF7F6", "#96ABA9", "#1B2629", "#172124", "#3FD0C9" },
            Font = "Sitka Heading, Georgia, Segoe UI", TileCorner = 12, RowCorner = 12, RingThickness = 3, Buttons = "circle",
            HeroOpacity = 0, Footer = "line"
        },
        new()
        {
            Id = "plague-doctor", Name = "Plague Doctor", Sounds = "deep", Music = "track:Es Vapour", Moving = "Plague", Wallpaper = "",
            Description = "A candlelit apothecary: soot and parchment, tarnished-brass highlights, thin airy type and low, eerie sounds.",
            Dark = new[] { "#0E0D0B", "#EDE6D6", "#A39A86", "#1E1C18", "#191714", "#C49A3A" },
            Font = "file:Vislar-Thin.otf#Vislar#Vislar Thin", /* 9.4.2: was ESSENTIALO */ TileCorner = 6, RowCorner = 6, RingThickness = 3, Buttons = "circle",
            HeroOpacity = 0, Overlay = "vignette", Footer = "line", Shadow = "none"
        },
        new()
        {
            Id = "plumbers-holiday", Name = "Plumber's Holiday", Sounds = "arcade", Music = "track:Sweetness", Moving = "Chill Mario", Wallpaper = "",
            Description = "A lazy day off for a famous plumber: night-sky navy, a bright red cap highlight, arcade coins and a sweet, relaxed tune.",
            Dark = new[] { "#0F1A33", "#FFF6E6", "#A9B5D4", "#1C2A4A", "#18243F", "#E52521" },
            Font = "file:Happy_Chicken.ttf#Happy Chicken", TileCorner = 14, RowCorner = 14, RingThickness = 3, Buttons = "circle",
            HeroOpacity = 0, Glow = true, Footer = "pill"
        },
        new()
        {
            Id = "emerald-skies", Name = "Emerald Skies", Sounds = "pack:Switch 2 Sounds", Music = "track:Jumps", Moving = "Emerald", Wallpaper = "",
            Description = "A pixel adventure by the sea: a great green dragon in a summer sky, crisp white and sky blue, an emerald highlight, cheerful console sounds and a bouncy tune.",
            Light = new[] { "#EEF7FF", "#10283A", "#4F6E84", "#FFFFFF", "#DDEBF7", "#1FA35A" }, ForceLight = true,
            Font = "file:Happy_Chicken.ttf#Happy Chicken", TileCorner = 18, RowCorner = 18, RingThickness = 3, Buttons = "circle",
            HeroOpacity = 0, Glyphs = "pixel", Footer = "pill", PageScrim = 0.4
        },
        new()
        {
            // 9.3.0: made around its own live wallpaper, a pixel-art sun going down over a crimson sea.
            Id = "our-sunset", Name = "Our Sunset", Sounds = "marimba", NavSounds = "tick", Music = "track:Waves", Moving = "Our Sunset", Wallpaper = "",
            Description = "The last few minutes of the day, just the two of us on the shore: a pixel sun sinking into a crimson sea, waves curling gold at your feet. Warm ember-dark cards, a sun-gold highlight that fades through orange to crimson, cream pixel type, pixel button pictures, the first stars blinking in the dusk above, soft marimba notes and the sound of the waves.",
            Dark = new[] { "#1A0507", "#FFE9C7", "#D49A7E", "#2E0B0E", "#260A0C", "#FFC93C" }, Mode = "dark",
            Font = "file:Jersey10-Regular.ttf#Jersey 10", TileCorner = 6, RowCorner = 8, RingThickness = 3, Buttons = "circle",
            RingColors = new[] { "#FFE36B", "#FFC93C", "#FF8A2A", "#E8352B", "#FFC93C" },
            HeroOpacity = 0, Glow = true, Footer = "line", Shadow = "hard", Glyphs = "pixel", Ambient = "pixelstars", Overlay = "vignette",
            PageScrim = 0.45, TileAnimation = "glow"
        },
        new()
        {
            Id = "pixel-woods", Mythical = true, /* moved from Legendary (8.5.101) */ Name = "Pixel Woods", Sounds = "retro", Music = "track:Ripples", Moving = "Pixel Forest", Wallpaper = "",
            Description = "Deep in a pixel forest: mossy greens and bark browns, a fern-green highlight, pixel lettering and button pictures, soft retro blips and gentle rippling music.",
            Dark = new[] { "#0C140C", "#EAF3E2", "#9DB28E", "#CC172416", "#CC121D12", "#8CD65A" },
            Font = "file:pixel-it-5x4.ttf#Pixel It! 5x4", TileCorner = 8, RowCorner = 8, RingThickness = 3, Buttons = "circle",
            HeroOpacity = 0, Glyphs = "pixel", Footer = "line", PageScrim = 0.55
        },
        new()
        {
            Id = "lavender-fields", Name = "Lavender Fields", Sounds = "chime", Music = "track:Sweetness", Moving = "", Wallpaper = "image:Lavender.jpg",
            Description = "Rows of lavender in Provence: soft lilac and white, a violet highlight, light chimes and a sweet melody.",
            Light = new[] { "#F5F0FB", "#2B2140", "#6F6488", "#FFFFFF", "#E9E0F5", "#8E6CEF" }, ForceLight = true,
            Font = "file:ForbiddenLove.otf#Forbidden Love", TileCorner = 18, RowCorner = 18, RingThickness = 3, Buttons = "circle",
            HeroOpacity = 0, Footer = "pill", PageScrim = 0.4, NavSounds = "pack:Purple Lavender Switches"
        },
        new()
        {
            Id = "the-view", Name = "The View", Sounds = "glass", Music = "track:Waves", Moving = "", Wallpaper = "image:The View.jpg",
            Description = "From the top of the hill: open-sky blues, a clear highlight, glassy sounds and waves in the distance.",
            Dark = new[] { "#0D1218", "#EEF3F8", "#96A5B5", "#19212B", "#151C25", "#6FC3FF" },
            Font = "Segoe UI Variable Display, Segoe UI", TileCorner = 14, RowCorner = 14, RingThickness = 3, Buttons = "circle",
            HeroOpacity = 0, Footer = "pill"
        },
        new()
        {
            Id = "blossom-night", Name = "Blossom Night", Sounds = "pack:Dreamy SFX", Music = "track:Sun Rays", TileAnimation = "heartbeat", Moving = "Fall Blossom", Wallpaper = "",
            Description = "Blossoms drifting under a starry sky: midnight blue and twilight violet, a petal-pink glow, an elegant serif, dreamy sounds and warm music.",
            Dark = new[] { "#0E1030", "#FDEFFF", "#B9A6D9", "#CC1C1A48", "#CC16163E", "#FF7AD9" },
            Font = "file:Against_Perfection_Serif_Personal_Use.ttf#Against Perfection Personal Use#Against Perfection Personal Use Serif", TileCorner = 18, RowCorner = 18, RingThickness = 3, Buttons = "circle",
            HeroOpacity = 0, Glow = true, Footer = "pill", PageScrim = 0.5
        },
        new()
        {
            Id = "cozy-cabin", Name = "Cozy Cabin", Sounds = "soft", Music = "track:Coffee Shop", NavSounds = "marimba", TileAnimation = "heartbeat", Moving = "", Wallpaper = "",
            Description = "Snowed in by the fire: warm walnut panels, soft lights drifting like embers, paper grain, a candle-gold highlight and café music.",
            Dark = new[] { "#1E140F", "#FFF3E6", "#D2B7A2", "#2E1F17", "#271A13", "#FFB648" },
            Font = "Constantia, Segoe UI", TileCorner = 18, RowCorner = 18, RingThickness = 3, Buttons = "circle",
            HeroOpacity = 0, Ambient = "bokeh", Overlay = "paper", Footer = "pill", Backdrop = new[] { "#3A2216", "#140C08" }, PageScrim = 0.55
        },
        new()
        {
            Id = "rewind", Name = "Rewind", Sounds = "pack:PSP Sounds", Music = "track:Recuerdos", Moving = "", Wallpaper = "",
            Description = "Press play: the deep blue of a VCR's screen, a worn tape rolling by with its counter running, scan lines, a white highlight and camcorder lettering.",
            Dark = new[] { "#0018A8", "#FFFFFF", "#B8C4FF", "#0A26C4", "#0820B8", "#FFFFFF" },
            Font = "file:HomeVideo-Regular.ttf#Home Video", TileCorner = 2, RowCorner = 4, RingThickness = 3, Buttons = "circle",
            HeroOpacity = 0, Ambient = "vhs", Overlay = "scanlines", Footer = "none", Shadow = "none", Backdrop = new[] { "#0022C8", "#000E78" }, PageScrim = 0.55
        },
    };

    /// <summary>
    /// Advanced styles (Settings > Themes > Advanced): the Switch layout dressed in a whole UI kit's artwork. Rows,
    /// buttons, chips, dialogs, the round buttons, switches, the mouse pointer and (in some) the home button icons are
    /// drawn with the kit's own pictures, with its own sounds and font. Some come in color variants.
    /// </summary>
    public static readonly UiStyle[] Advanced =
    {
        new()
        {
            Id = "adv-meridian", Mythical = true, /* moved from Legendary (8.5.101) */ Name = "Meridian", Sounds = "chime", NavSounds = "glass", Music = "track:Meditation", Moving = "", Wallpaper = "image:Meridian.jpg",
            Description = "A celestial atlas: midnight-blue cards framed in engraved gold, pop-ups with a ruled header and astrolabe corners, astrolabe rings for the Home buttons, switches that turn a new moon full, check boxes that light a star, gold line icons, a compass-needle pointer, and a hand-plotted star chart with constellations behind it all.",
            Dark = new[] { "#070D1F", "#F3E9D2", "#A9B3CF", "#101A36", "#0E1730", "#E8C27A" }, Mode = "dark",
            Font = "file:Marcellus-Regular.ttf#Marcellus", TileCorner = 8, RowCorner = 12, RingThickness = 3, Buttons = "circle",
            RingColors = new[] { "#E8C27A", "#FFF1C9", "#C9973F", "#FFE3A3", "#E8C27A" },
            HeroOpacity = 0, Glow = true, Footer = "line", Shadow = "soft", Ambient = "sparkle", Backdrop = new[] { "#0B1638", "#060B1E" }, PageScrim = 0.5,
            Skin = new AdvancedSkin("meridian"), TileAnimation = "float"
        },
        new()
        {
            Id = "adv-axiom", Name = "Axiom", Sounds = "retro", NavSounds = "arcade", Music = "track:The Axiom", Moving = "", Wallpaper = "image:Axiom.jpg",
            Description = "Inspired by Axiom Verge: pixel art in the dark of Sudra. Black-violet glass rows with a purple rim and a pink tick, the game's item boxes for buttons and home buttons (purple double rims, a pink notch), pop-ups under a crimson header bar, pink pixel switches and check boxes, pixel icons in lilac, pink and teal, a pixel pointer, a pixel font, scanlines and the occasional glitch over the alien stonework, and The Axiom playing.",
            Dark = new[] { "#07050D", "#E2DAFA", "#9A8CC8", "#1D1530", "#140E22", "#E8456A" }, Mode = "dark",
            Font = "file:PixelOperator16-Regular.ttf#Pixel Operator", TileCorner = 2, RowCorner = 2, RingThickness = 3, Buttons = "circle",
            RingColors = new[] { "#E8456A", "#FF86A8", "#5E489A", "#36D8C4", "#E8456A" },
            HeroOpacity = 0, Glow = true, Footer = "bar", Shadow = "hard", Ambient = "glitch", Overlay = "scanlines", Glyphs = "pixel",
            Backdrop = new[] { "#140A22", "#05030A" }, PageScrim = 0.5,
            Mythical = true, Skin = new AdvancedSkin("axiom"), TileAnimation = "lockon" // 8.5.54: the one Mythical style (the others moved to Legendary)
        },
        // 8.5.66+: Mythical styles made from the owner's UI kits (Illustrator files): each kit's own pieces, cut out and
        // emptied, with the few it doesn't have drawn to match. Like Axiom's art, the kits' pieces stay out of the public
        // repository (stock assets). Soft Touch and Blurred Tint were removed in 8.5.72.
        new()
        {
            Id = "myth-amberglow", Name = "Amber Glow", Mode = "dark", Sounds = "soft", NavSounds = "tick", Music = "track:Gaming Vibes", Moving = "",
            Wallpaper = "image:AmberGlow.jpg",
            Description = "Dark and soft, from a dark UI kit: the kit's raised charcoal tiles for rows and home cards, its raised buttons and card for pop-ups, its round knobs for home buttons, its own switches with the orange track, orange check squares, and thin orange line icons, on charcoal with a faint amber glow.",
            Light = new[] { "#212329", "#E4E5EA", "#7D808C", "#2A2C33", "#2E3038", "#F89A1C" },
            Dark = new[] { "#212329", "#E4E5EA", "#7D808C", "#2A2C33", "#2E3038", "#F89A1C" },
            Font = "file:Overpass-Regular.ttf#Overpass", TileCorner = 22, RowCorner = 20, RingThickness = 3, Buttons = "circle",
            RingColors = new[] { "#F89A1C", "#FFB64D", "#E07A00", "#FFB64D", "#F89A1C" },
            HeroOpacity = 0, Glow = true, Footer = "pill", Shadow = "soft",
            Backdrop = new[] { "#2A2C33", "#1B1C21" }, PageScrim = 0.4,
            Mythical = true, Skin = new AdvancedSkin("amberglow"), TileAnimation = "lockon"
        },
        new()
        {
            Id = "myth-sunset", Name = "Sunset Noir", Mode = "dark", Sounds = "soft", NavSounds = "tick", Music = "track:Sun Rays", Moving = "",
            Wallpaper = "image:SunsetNoir.jpg",
            Description = "Charcoal neumorphism with a sunset: raised charcoal cards, sunset-gradient pill buttons, charcoal rounded tiles for home buttons, a sunken track that fills with the orange-pink-purple gradient, the reference's stop-button square for checked boxes, sunset line icons, and a charcoal wallpaper with soft sunset glows.",
            Light = new[] { "#2B2B2B", "#F4F4F4", "#8E8E8E", "#2E2E2E", "#333333", "#F1557A" },
            Dark = new[] { "#2B2B2B", "#F4F4F4", "#8E8E8E", "#2E2E2E", "#333333", "#F1557A" },
            Font = "file:Montserrat-Regular.ttf#Montserrat", TileCorner = 26, RowCorner = 22, RingThickness = 3, Buttons = "circle",
            RingColors = new[] { "#FFA45B", "#F0487F", "#8E3FD1", "#F0487F", "#FFA45B" },
            HeroOpacity = 0, Glow = true, Footer = "pill", Shadow = "soft",
            Backdrop = new[] { "#303030", "#202020" }, PageScrim = 0.35,
            Mythical = true, Skin = new AdvancedSkin("sunset"), TileAnimation = "glow"
        },
        new()
        {
            Id = "myth-tealsketch", Name = "Teal Sketchbook", Mode = "light", Sounds = "bubble", NavSounds = "tick", Music = "track:Thinking of You", Moving = "",
            Wallpaper = "image:TealSketchbook.jpg",
            Description = "A teal sketchbook: inked aqua cards with corner hatching and the lavender offset shadow, a hand-drawn grey-lavender window with a teal title bar for pop-ups, inked teal buttons, a teal button-globe for home buttons, the ON/OFF block switch, inked check boxes, teal doodle icons with a darker half, and white paper with pencil dashes and stuck-on doodles.",
            Light = new[] { "#F4FBFB", "#1E2A2A", "#5E7676", "#BFF3EC", "#D7F7F2", "#3E9C92" },
            Dark = new[] { "#F4FBFB", "#1E2A2A", "#5E7676", "#BFF3EC", "#D7F7F2", "#3E9C92" },
            Font = "file:ArchitectsDaughter-Regular.ttf#Architects Daughter", TileCorner = 6, RowCorner = 4, RingThickness = 3, Buttons = "circle",
            RingColors = new[] { "#3E9C92", "#5EC4B6", "#8ED9CF", "#5EC4B6", "#3E9C92" },
            HeroOpacity = 0, Glow = false, Footer = "line", Shadow = "hard",
            Backdrop = new[] { "#F7FCFC", "#E6F5F3" }, PageScrim = 0.2,
            Mythical = true, Skin = new AdvancedSkin("tealsketch"), TileAnimation = "jelly"
        },
        new()
        {
            Id = "adv-tropical-night", Name = "Tropical Night", Sounds = "pack:Northleaf UI", Music = "track:Relaxing", Moving = "Pixel Forest", Wallpaper = "",
            Description = "Gold on near-black under a jungle moon: leaf-cornered panels with 1-pixel gold outlines, moss-green switches and gold checkboxes, in its own pixel font.",
            Dark = new[] { "#0B120E", "#F2E6C4", "#A9B39A", "#13201A", "#101A15", "#E2B653" },
            Font = "file:Jersey10-Regular.ttf#Jersey 10", TileCorner = 4, RowCorner = 6, RingThickness = 2, Buttons = "circle",
            HeroOpacity = 0, Ambient = "leaves", Overlay = "vignette", Footer = "line", Backdrop = new[] { "#0F1C16", "#060B08" },
            Mythical = true, Skin = new AdvancedSkin("tropical"), TileAnimation = "steady"
        },
        new()
        {
            // 9.3.0: back, with Yaru's full-color app icons (ubuntu/yaru, CC BY-SA 4.0) on the Home buttons.
            Id = "adv-ubuntu", Name = "Ubuntu", Sounds = "glass", NavSounds = "tick", Music = "track:Relaxing", Moving = "", Wallpaper = "image:Ubuntu.jpg",
            Description = "In the spirit of Ubuntu's GNOME desktop with the Yaru theme: dark grey cards and buttons, pop-ups with a header bar and window buttons, orange switches and check boxes, Yaru's colorful app icons on the Home buttons (the Ubuntu logo for Home), the Ubuntu font, and an aubergine-to-orange wallpaper.",
            Dark = new[] { "#1E1E1E", "#F7F7F7", "#B4B4B4", "#303030", "#2A2A2A", "#E95420" }, Mode = "dark",
            Font = "file:Ubuntu-Regular.ttf#Ubuntu", TileCorner = 12, RowCorner = 12, RingThickness = 3, Buttons = "circle",
            RingColors = new[] { "#E95420", "#F7A07A", "#77216F", "#F7A07A", "#E95420" },
            HeroOpacity = 0, Glow = false, Footer = "bar", Shadow = "soft",
            Backdrop = new[] { "#2C001E", "#5E2750" }, PageScrim = 0.4,
            Mythical = true, Skin = new AdvancedSkin("ubuntu"), TileAnimation = "steady"
        },
        new()
        {
            Id = "adv-retro-windows", Name = "Retro Windows", Sounds = "pack:Windows XP", Music = "track:Recuerdos", Moving = "", Wallpaper = "",
            Description = "Like a 90s desktop: beveled gray windows and buttons, a navy title bar on pop-ups, square checkboxes for switches and a gray taskbar, on a teal desktop seen through an old CRT.",
            Light = new[] { "#C0C0C0", "#000000", "#3A3A3A", "#D4D0C8", "#BDBDBD", "#000080" }, ForceLight = true,
            Font = "file:WindowsXPLike.otf#WindowsXPlike A", /* 10.7.0: the "Windows XP" font (it was "Windows 2000") */ TileCorner = 0, RowCorner = 0, RingThickness = 2, Buttons = "circle",
            HeroOpacity = 0, Footer = "taskbar", Shadow = "none", Backdrop = new[] { "#008080", "#008080" }, PageScrim = 0.2,
            Ambient = "vhs", Overlay = "scanlines",
            Mythical = true, Skin = new AdvancedSkin("retrowin"), TileAnimation = "steady", NavSounds = "pack:Windows XP"
        },
        new()
        {
            Id = "adv-luna", Name = "Luna XP", Sounds = "pack:Windows XP", Music = "track:Windows XP Installation", Moving = "", Wallpaper = "image:Bliss.jpg",
            Description = "Early-2000s desktop: cream XP buttons with blue edges, blue title bars on pop-ups, glossy blue round buttons with classic icons, green check boxes for switches and that green hill.",
            Light = new[] { "#ECE9D8", "#000000", "#3D3D3D", "#FFFFFF", "#D6DFF7", "#316AC5" }, ForceLight = true,
            Font = "file:WindowsXPLike.otf#WindowsXPlike A", TileCorner = 4, RowCorner = 4, RingThickness = 3, Buttons = "circle",
            HeroOpacity = 0, Footer = "bar", Shadow = "soft", Backdrop = new[] { "#5A8DE8", "#2E63C9" }, PageScrim = 0.35,
            Mythical = true, Skin = new AdvancedSkin("luna"), TileAnimation = "steady", NavSounds = "pack:Windows XP"
        },
        new()
        {
            Id = "adv-cozy-place", Name = "Cozy Place", Sounds = "pack:Essential UI Soft", Music = "track:Sweetness", Moving = "Gamer Den", Wallpaper = "",
            Description = "A pixel travel journal in a cozy room: cream note-card buttons with a folded corner, tan rows, pop-ups on a book page, dark leather home buttons with little pixel icons, and a pixel pointer.",
            Light = new[] { "#F6E3C4", "#432828", "#7A5A4A", "#FFE7C2", "#E8B778", "#B55C60" }, ForceLight = true,
            Font = "file:PixelOperator16-Regular.ttf#Pixel Operator", TileCorner = 4, RowCorner = 4, RingThickness = 3, Buttons = "circle",
            HeroOpacity = 0, Footer = "bar", Shadow = "hard", Backdrop = new[] { "#B55C60", "#8E3F45" }, PageScrim = 0.35, Glyphs = "pixel",
            Overlay = "paper", Mythical = true, Skin = new AdvancedSkin("cozyplace"), TileAnimation = "jelly", NavSounds = "pack:Essential UI Soft"
        },
        new()
        {
            // 10.6.3: a tribute to the ROG brand, over the "ROG City of Gamers" live wallpaper. On an Ally it brings the
            // handheld's own button pictures and the Armoury Crate startup animation (where that video is).
            Id = "adv-rog", Name = "Republic of Gamers", Sounds = "pack:Cyberpunk 2077 UI", NavSounds = "pack:Cyberpunk 2077 UI", Music = "track:Cyberpunk Chill", Moving = "ROG City", Wallpaper = "",
            Description = "A tribute to ASUS Republic of Gamers: cyberpunk red on black over the pixel-art City of Gamers. Smoked black rows and cards with cut corners and red ticks, red-rimmed buttons, pop-ups under a red header bar with hazard stripes, hexagon home buttons with a broken red rim, hexagon switches and check boxes, a red pointer and squared-off lettering. On an Ally it brings the handheld's own button pictures and the Armoury Crate startup animation.",
            Dark = new[] { "#08050C", "#FFFFFF", "#C9A9B0", "#150B12", "#1B0D15", "#F53341" }, Mode = "dark",
            // 10.7.0: ASUS's own ROG lettering where its file is (it stays out of the public repo and the releases, see
            // Settings > Fonts); Chakra Petch, as before, where it isn't.
            Font = System.IO.File.Exists(System.IO.Path.Combine(AppFonts.Folder, "ROG_Fonts_v1.5_Regular.otf"))
                ? "file:ROG_Fonts_v1.5_Regular.otf#ROG Fonts v1.5" : "file:ChakraPetch-Regular.ttf#Chakra Petch",
            TileCorner = 2, RowCorner = 4, RingThickness = 3, Buttons = "circle",
            RingColors = new[] { "#F53341", "#FF7A85", "#7A1422", "#FF2E88", "#F53341" },
            HeroOpacity = 0, Glow = true, Footer = "bar", Shadow = "hard", Overlay = "scanlines",
            Backdrop = new[] { "#1A0612", "#050308" }, PageScrim = 0.6,
            Glyphs = "oem", Intro = "armoury",
            Mythical = true, Skin = new AdvancedSkin("rog"), TileAnimation = "lockon"
        },
        new()
        {
            // 10.6.3: sunset, palms and neon, over the "Leonida" live wallpaper.
            Id = "adv-leonida", Name = "Leonida", Sounds = "soft", NavSounds = "tick", Music = "track:Es Vapour", Moving = "Leonida", Wallpaper = "",
            Description = "Sunset over Leonida, in the spirit of Grand Theft Auto: purple-to-orange skies, palm trees and neon. Home buttons are sunset tiles with palm silhouettes and a glowing peach rim, rows are deep plum glass edged in pink and orange, pop-ups sit under a sunset header with a striped sun, and the switches and check boxes light up in the same sunset, over a live collage wallpaper.",
            Dark = new[] { "#140A24", "#FFFFFF", "#EBC3DC", "#24123A", "#2C1646", "#FF7A8A" }, Mode = "dark",
            Font = "file:Outfit-Regular.ttf#Outfit", TileCorner = 10, RowCorner = 12, RingThickness = 3, Buttons = "circle",
            RingColors = new[] { "#FF60AA", "#FFCE96", "#F7A05C", "#8E3FC4", "#FF60AA" },
            HeroOpacity = 0, Glow = true, Footer = "bar", Shadow = "soft", Overlay = "vignette",
            Backdrop = new[] { "#58268C", "#F7A05C" }, PageScrim = 0.68,
            Mythical = true, Skin = new AdvancedSkin("leonida"), TileAnimation = "glow"
        },
    };

    public static UiStyle Current { get; private set; } = All[0];

    /// <summary>Styles you made yourself (Settings > Themes > Your styles), built from settings by MyStyles.Load.</summary>
    public static IReadOnlyList<UiStyle> Custom { get; private set; } = Array.Empty<UiStyle>();

    public static void SetCustom(IReadOnlyList<UiStyle> styles) => Custom = styles;

    /// <summary>The style with this id (yours too). Styles from older versions map to their nearest replacement.</summary>
    public static UiStyle Find(string? id) =>
        MyStyles.IsCustom(id) ? Custom.FirstOrDefault(s => s.Id == id) ?? All[0]
        : All.FirstOrDefault(s => s.Id == Upgrade(id)) ?? Advanced.FirstOrDefault(s => s.Id == id) ?? All[0];

    /// <summary>Whether there's a style with this id (a style of yours that was deleted isn't).</summary>
    public static bool Exists(string? id) =>
        MyStyles.IsCustom(id) ? Custom.Any(s => s.Id == id) : All.Any(s => s.Id == Upgrade(id)) || Advanced.Any(s => s.Id == id);

    /// <summary>Whether a style is one of the Advanced ones (Settings > Themes > Advanced).</summary>
    public static bool IsAdvanced(string? id) => Advanced.Any(s => s.Id == id);

    /// <summary>Whether a style is one of the Mythical ones (the top tier, drawn by Claude: Settings > Themes > Mythical).</summary>
    public static bool IsMythical(string? id) => All.Any(s => s.Id == id && s.Mythical) || Advanced.Any(s => s.Id == id && s.Mythical);

    /// <summary>The plain (non-kit) styles that are still Legendary (Pixel Woods moved to Mythical in 8.5.101).</summary>
    public static IEnumerable<UiStyle> LegendaryBasics => All.Where(s => !s.Mythical);

    // The Mythical order everywhere they're listed (8.5.100): these first, in this order, then the rest as they're
    // declared.
    private static readonly string[] MythicalFirst = { "adv-rog", /* 10.6.3: first of them, so second after Switch wherever every style is listed */ "adv-axiom", "pixel-woods", "adv-meridian", "myth-tealsketch", "myth-amberglow" };
    private static readonly string[] MythicalLast = Array.Empty<string>();

    /// <summary>10.6.3: a list of every style with Republic of Gamers moved to right after Switch (first, where Switch isn't in it).</summary>
    public static List<UiStyle> SwitchThenRog(IEnumerable<UiStyle> styles)
    {
        var list = styles.ToList();
        int rog = list.FindIndex(s => s.Id == "adv-rog");
        if (rog < 0) return list;
        var style = list[rog];
        list.RemoveAt(rog);
        list.Insert(list.FindIndex(s => s.Id == "switch") + 1, style);
        return list;
    }

    /// <summary>The Mythical styles in the order they're shown.</summary>
    public static List<UiStyle> MythicalInOrder() => All.Concat(Advanced).Where(s => s.Mythical).OrderBy(s =>
    {
        int first = Array.IndexOf(MythicalFirst, s.Id);
        if (first >= 0) return first;
        int last = Array.IndexOf(MythicalLast, s.Id);
        return last >= 0 ? 10_000 + last : 100; // OrderBy keeps the declared order among the rest
    }).ToList();

    /// <summary>
    /// How many styles come with SquareDeck (Basic plus Advanced), counted from the lists themselves, so text that
    /// mentions the number (Settings, the Themes page) stays right as styles are added. Your own styles aren't counted.
    /// </summary>
    public static int ReadyMadeCount => All.Length + Advanced.Length;

    public static string Upgrade(string? id) => id switch
    {
        "glass" => "frosted-dark",
        "ps5" => "switch",
        "xbox" => "switch",
        null or "" => "switch",
        _ => id
    };

    public static void Select(string? id) => Current = Find(id);

    public static readonly (string Id, string Name, string About)[] TileArts =
    {
        ("style", "Default", "SquareDeck's standard look"),
        ("square", "Square", "The square cover"),
        ("tall", "Tall grid", "Tall 2:3 poster art"),
        ("wide", "Rectangle", "The wide header capsule (460×215)"),
    };

    public static readonly (string Id, string Name, string About)[] TileSizes =
    {
        ("style", "Default", "Small in most layouts; the standard size in Big Picture, and large in DeckStation"),
        ("small", "Small", "More games on screen"),
        ("medium", "Medium", "The usual size"),
        ("large", "Large", "Bigger art, fewer on screen"),
        ("custom", "Custom", "Your own size: a slider with a preview"),
    };

    /// <summary>9.1.1: how much bigger or smaller the game art is drawn (Settings > Game art size), 1 for the standard size.</summary>
    public static double ArtSize(Settings settings) => ArtSize(settings.TileSize, settings.TileSizeCustom);

    /// <summary>The same for a size that isn't in use (the pictures in Game art size).</summary>
    public static double ArtSize(string? size, int custom) => size switch
    {
        "small" => 0.82, "large" => 1.16, "custom" => Math.Clamp(custom, 60, 150) / 100.0,
        // 10.6.0: "Default" is small, except in Big Picture, whose row is made for the standard size, and DeckStation,
        // whose row of small covers is large.
        "style" or "" or null => UiLayouts.Current switch { "bigpicture" => 1.0, "deckstation" => 1.16, _ => 0.82 },
        _ => 1.0
    };

    /// <summary>The game art size in use (see <see cref="ArtSize"/>): the UI layouts size their covers and cards by it too.</summary>
    public static double ArtScale { get; private set; } = 1.0;

    /// <summary>
    /// Your own choices laid over the UI style: the font, and the game art's shape and size. "style" keeps the
    /// style's own. (Choices for the home buttons, their shelf and the footer were removed in 6.4.1.)
    /// </summary>
    public static void ApplyOverrides(Settings settings)
    {
        var s = Current;
        // An Advanced style's color variant, and the highlight color that goes with it.
        if (s.Skin is { Variants.Length: > 0 } skin)
        {
            settings.SkinVariants.TryGetValue(s.Id, out var chosen);
            var variant = skin.Variants.FirstOrDefault(v => v.Id == chosen);
            if (variant.Id == null) variant = skin.Variants[0];
            s = s with { SkinVariant = variant.Id };
            if (s.Dark is { } dark) { var d = (string[])dark.Clone(); d[5] = variant.Accent; s = s with { Dark = d }; }
            if (s.Light is { } light) { var l = (string[])light.Clone(); l[5] = variant.Accent; s = s with { Light = l }; }
        }
        if (settings.UiFont is { Length: > 0 } font && font != "style") s = s with { Font = font };
        s = settings.TileArt switch
        {
            "square" => s with { Portrait = false, Wide = false },
            "tall" => s with { Portrait = true, Wide = false },
            "wide" => s with { Portrait = false, Wide = true },
            // 10.5.0: a layout's own default shape (Big Picture and Spotlight: tall; DeckStation: square).
            _ => UiLayouts.TallByDefault ? s with { Portrait = true, Wide = false }
                : UiLayouts.SquareByDefault ? s with { Portrait = false, Wide = false }
                : UiLayouts.WideByDefault ? s with { Portrait = false, Wide = true } : s
        };
        // Wide tiles are about twice as wide, so they're drawn smaller to keep a few on screen.
        ArtScale = ArtSize(settings);
        double size = ArtScale * (s.Wide ? 0.66 : 1.0);
        if (Math.Abs(size - 1) > 0.001) s = s with { TileScale = s.TileScale * size };
        Current = s;
    }

    /// <summary>The colors for this style on the current theme, or null to keep the theme's own.</summary>
    public static string[]? PaletteFor(UiStyle style, bool dark) =>
        style.ForceLight ? style.Light : !dark && style.Light != null ? style.Light : style.Dark ?? (dark ? null : style.Light);

    /// <summary>A colorful backdrop for Frosted when there's no wallpaper or moving background to see through.</summary>
    public static Brush GlassBackdrop(UiStyle? style = null)
    {
        var st = style ?? Current;
        if (st.LightGlass)
        {
            // Soft pastel light behind bright glass.
            var light = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(1, 1) };
            light.GradientStops.Add(new GradientStop(Color.FromRgb(0xC9, 0xE2, 0xFF), 0));
            light.GradientStops.Add(new GradientStop(Color.FromRgb(0xE8, 0xD8, 0xFF), 0.5));
            light.GradientStops.Add(new GradientStop(Color.FromRgb(0xFF, 0xDD, 0xE4), 1));
            light.Freeze();
            return light;
        }
        if (st.DarkGlass)
        {
            // Darker and moodier behind smoked glass.
            var dark = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(1, 1) };
            dark.GradientStops.Add(new GradientStop(Color.FromRgb(0x05, 0x0A, 0x18), 0));
            dark.GradientStops.Add(new GradientStop(Color.FromRgb(0x14, 0x2C, 0x52), 0.45));
            dark.GradientStops.Add(new GradientStop(Color.FromRgb(0x3A, 0x1E, 0x5C), 0.8));
            dark.GradientStops.Add(new GradientStop(Color.FromRgb(0x0A, 0x0A, 0x12), 1));
            dark.Freeze();
            return dark;
        }
        var brush = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(1, 1) };
        brush.GradientStops.Add(new GradientStop(Color.FromRgb(0x10, 0x3B, 0x73), 0));
        brush.GradientStops.Add(new GradientStop(Color.FromRgb(0x2E, 0x8B, 0xC0), 0.35));
        brush.GradientStops.Add(new GradientStop(Color.FromRgb(0x8E, 0x5B, 0xD9), 0.7));
        brush.GradientStops.Add(new GradientStop(Color.FromRgb(0xF2, 0x8C, 0xB6), 1));
        brush.Freeze();
        return brush;
    }

    /// <summary>Smoked glass (Frosted Dark): dark and see-through, a touch lighter at the top.</summary>
    public static Brush SmokeBrush(byte top, byte bottom)
    {
        var brush = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(0, 1) };
        brush.GradientStops.Add(new GradientStop(Color.FromArgb(top, 0x1C, 0x1F, 0x27), 0));
        brush.GradientStops.Add(new GradientStop(Color.FromArgb(bottom, 0x06, 0x07, 0x0A), 1));
        brush.Freeze();
        return brush;
    }

    /// <summary>A glass shelf or pill for this style (the buttons' shelf, the hints' pill, previews).</summary>
    public static Brush ShelfBrush(UiStyle s) => s.DarkGlass ? SmokeBrush(0x9A, 0x70) : s.LightGlass ? FrostBrush(0xA0, 0x70) : FrostBrush(0x3A, 0x16);

    /// <summary>The bright rim along the edge of glass panels.</summary>
    public static Brush RimBrush(UiStyle s) => s.DarkGlass ? FrostBrush(0x66, 0x10) : s.LightGlass ? FrostBrush(0xFF, 0x90) : FrostBrush(0xB0, 0x30);

    /// <summary>What shows behind everything when there's no wallpaper or moving background: glass colors, a style's own gradient, or nothing.</summary>
    public static Brush? Backdrop(UiStyle s)
    {
        if (s.Wallpaper.Length > 0 && Theme.WallpaperBrush(s.Wallpaper) is { } picture) return picture;
        if (s.Glass) return GlassBackdrop(s);
        if (s.Backdrop is not { Length: > 1 } colors) return null;
        var brush = new LinearGradientBrush { StartPoint = new Point(0.5, 0), EndPoint = new Point(0.5, 1) };
        for (int i = 0; i < colors.Length; i++)
            if (Theme.TryParseArgb(colors[i], out var c)) brush.GradientStops.Add(new GradientStop(c, (double)i / (colors.Length - 1)));
        brush.Freeze();
        return brush;
    }

    /// <summary>Frosted glass: brighter at the top like light catching it, fading toward the bottom.</summary>
    public static Brush FrostBrush(byte top, byte bottom)
    {
        var brush = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(0, 1) };
        brush.GradientStops.Add(new GradientStop(Color.FromArgb(top, 0xFF, 0xFF, 0xFF), 0));
        brush.GradientStops.Add(new GradientStop(Color.FromArgb(bottom, 0xFF, 0xFF, 0xFF), 1));
        brush.Freeze();
        return brush;
    }

    /// <summary>How visible the highlighted game's name over its tile is: only in the Classic layout, in styles that put it there.</summary>
    public static double TitleOverTile(UiStyle s) => s.Title == "above" && !UiLayouts.Active ? 1.0 : 0.0;

    /// <summary>
    /// The shared resources every page and the home screen read: corners, edges, button shape, shadows and glow.
    /// Called after the theme colors are set, since some of these are built from them.
    /// </summary>
    public static void ApplyResources()
    {
        var s = Current;
        var res = Application.Current.Resources;
        Color accent = (res["AccentBrush"] as SolidColorBrush)?.Color ?? Colors.White;
        res["RingBrush"] = RingBrush(s, accent);
        Brush bg = res["BgBrush"] as Brush ?? Brushes.Black;

        // Frosted panels catch the light at the top edge.
        if (s.Glass)
        {
            res["CircleBrush"] = s.DarkGlass ? SmokeBrush(0x8C, 0x60) : s.LightGlass ? FrostBrush(0xD0, 0x98) : FrostBrush(0x48, 0x1C);
            res["TileBrush"] = s.DarkGlass ? SmokeBrush(0x70, 0x4C) : s.LightGlass ? FrostBrush(0xB0, 0x78) : FrostBrush(0x38, 0x14);
        }
        Brush circle = res["CircleBrush"] as Brush ?? Brushes.Gray;

        // The shape that rounds the home tiles' corners must be solid, or the cover art shows through it faintly.
        res["TileMaskBrush"] = s.Glass
            ? Frozen(new SolidColorBrush(s.DarkGlass ? Color.FromRgb(0x14, 0x16, 0x1C) : s.LightGlass ? Color.FromRgb(0xE2, 0xE8, 0xF2) : Color.FromRgb(0x4A, 0x55, 0x72)))
            : res["TileBrush"] is SolidColorBrush { Color.A: < 255 } see ? Frozen(new SolidColorBrush(Color.FromRgb(see.Color.R, see.Color.G, see.Color.B)))
            : res["TileBrush"];

        res["RowCorner"] = new CornerRadius(s.RowCorner);
        // Accessibility's thicker highlight ring: well over the style's own, so the selected item is easy to find.
        double ringWidth = Theme.ThickRing ? Math.Max(7, s.RingThickness * 1.8) : s.RingThickness;
        res["RingThickness"] = new Thickness(ringWidth);
        res["TileRingMargin"] = new Thickness(s.TileGap);
        res["TileInnerMargin"] = new Thickness(s.TileGap + ringWidth + 4);
        // A UI layout names the game in its own place: over the tile too, it ran into the label above the row.
        res["TileTitleOpacity"] = TitleOverTile(s);
        res["TileNameOpacity"] = s.Title == "inside" ? 1.0 : 0.0;

        Brush stroke = Brushes.Transparent;
        double strokeWidth = 0;
        if (s.Glass)
        {
            // A bright rim along the top, fading out down the sides.
            stroke = s.DarkGlass ? FrostBrush(0x5A, 0x0E) : s.LightGlass ? FrostBrush(0xFF, 0x80) : FrostBrush(0xA0, 0x24);
            strokeWidth = 1.2;
        }
        else if (s.Stroke == "accent")
        {
            stroke = Frozen(new SolidColorBrush(Color.FromArgb(0x60, accent.R, accent.G, accent.B)));
            strokeWidth = s.StrokeWidth;
        }
        else if (s.Stroke != null && Theme.TryParseArgb(s.Stroke, out var strokeColor))
        {
            stroke = Frozen(new SolidColorBrush(strokeColor));
            strokeWidth = s.StrokeWidth;
        }
        res["PanelStroke"] = stroke;
        res["PanelStrokeThickness"] = new Thickness(strokeWidth);

        // Dialogs and pop-ups: a little see-through when frosted.
        if (s.Glass && bg is SolidColorBrush solid)
            res["DialogBrush"] = Frozen(new SolidColorBrush(Color.FromArgb((byte)(s.DarkGlass ? 0xEC : 0xE0), solid.Color.R, solid.Color.G, solid.Color.B)));
        else res["DialogBrush"] = bg;

        Effect? Shadow(double soft, double depth, double opacity) => s.Shadow switch
        {
            "hard" => Frozen(new DropShadowEffect { BlurRadius = 0, ShadowDepth = 6, Direction = 315, Opacity = 1, Color = Colors.Black }),
            "none" => null,
            _ => s.Glass ? Frozen(new DropShadowEffect { BlurRadius = 24, ShadowDepth = 6, Opacity = 0.28 })
                         : Frozen(new DropShadowEffect { BlurRadius = soft, ShadowDepth = depth, Opacity = opacity })
        };
        res["TileShadow"] = Perf.Active ? null : Shadow(8, 2, 0.22);
        res["RingGlow"] = s.Glow && !Perf.Active ? Frozen(new DropShadowEffect
        {
            Color = s.Glass && !s.LightGlass ? Colors.White : accent, BlurRadius = s.Glass ? 20 : 24, ShadowDepth = 0, Opacity = s.Glass ? 0.65 : 0.9
        }) : null;
        if (!Theme.HighContrast && HighlightEffects.GlowFor(accent) is (true, var glow)) res["RingGlow"] = glow;
        res["ButtonShadow"] = Perf.Active ? null : s.Glow && !s.Glass ? Frozen(new DropShadowEffect { Color = accent, BlurRadius = 14, ShadowDepth = 0, Opacity = 0.45 })
                            : s.OutlineButtons || s.ButtonDock ? null : Shadow(6, 1, 0.18);

        // The round buttons: size, corner, icon size, and whether the name shows on the button.
        double square = s.SquareCorner >= 0 ? s.SquareCorner : s.RowCorner + 4;
        var (w, h, corner, icon, label, margin, orientation) = s.Buttons switch
        {
            "card" => (100.0, 86.0, Math.Max(4, s.RowCorner + 4), 26.0, true, 6.0, Orientation.Vertical),
            "tab" => (152.0, 46.0, 23.0, 16.0, true, 3.0, Orientation.Horizontal), // room for "Web browser"
            "square" => (88.0, 88.0, square, 30.0, false, 6.0, Orientation.Vertical),
            "small" => (70.0, 70.0, 35.0, 24.0, false, 8.0, Orientation.Vertical),
            "large" => (116.0, 116.0, 58.0, 38.0, false, 6.0, Orientation.Vertical),
            "soft" => (92.0, 92.0, 32.0, 30.0, false, 6.0, Orientation.Vertical),
            "wide" => (134.0, 82.0, Math.Max(8, s.RowCorner + 6), 26.0, true, 5.0, Orientation.Vertical),
            _ => s.ButtonDock ? (84.0, 84.0, 42.0, 28.0, false, 4.0, Orientation.Vertical) : (96.0, 96.0, 48.0, 32.0, false, 6.0, Orientation.Vertical)
        };
        res["RoundWidth"] = w;
        res["RoundLabelMax"] = s.Buttons is "tab" or "wide" ? 104.0 : 76.0;
        res["RoundHeight"] = h;
        res["RoundCorner"] = new CornerRadius(corner);
        res["RoundInnerCorner"] = new CornerRadius(Math.Max(0, corner - 9));
        res["RoundIconSize"] = icon;
        res["RoundLabelVisibility"] = label ? Visibility.Visible : Visibility.Collapsed;
        res["RoundOrientation"] = orientation;
        res["RoundMargin"] = new Thickness(margin, 0, margin, 0);
        res["RoundFill"] = s.Buttons == "tab" ? Frozen(new SolidColorBrush(Color.FromArgb(0x30, 0xFF, 0xFF, 0xFF)))
                         : s.OutlineButtons ? Brushes.Transparent
                         : s.ButtonDock ? (s.DarkGlass ? SmokeBrush(0x70, 0x50) : s.LightGlass ? FrostBrush(0xE0, 0xB0) : FrostBrush(0x30, 0x10))
                         : circle;
        if (s.OutlineButtons) res["PanelStrokeThickness"] = new Thickness(Math.Max(1, strokeWidth));
        // Accent circles: filled with the highlight color. Neon rings: an outline that glows in it.
        if (s.ButtonLook == "accent")
        {
            res["RoundFill"] = Frozen(new SolidColorBrush(Color.FromArgb(0xE6, accent.R, accent.G, accent.B)));
            res["ButtonShadow"] = Perf.Active ? null : Frozen(new DropShadowEffect { Color = accent, BlurRadius = 16, ShadowDepth = 2, Opacity = 0.5 });
        }
        else if (s.ButtonLook == "neon")
        {
            res["RoundFill"] = Frozen(new SolidColorBrush(Color.FromArgb(0x30, 0x00, 0x00, 0x00)));
            res["PanelStrokeThickness"] = new Thickness(2);
            res["ButtonShadow"] = Perf.Active ? null : Frozen(new DropShadowEffect { Color = accent, BlurRadius = 18, ShadowDepth = 0, Opacity = 0.95 });
        }

        // Advanced styles: their artwork for rows, buttons, dialogs and the round buttons.
        Skins.Apply(s, res, circle);
        if (Skins.Current?.Round != null) { res["RoundFill"] = Brushes.Transparent; res["ButtonShadow"] = null; }
        // A square (or slightly rounded) button picture gets a highlight ring of the same shape, not a circle around it.
        if (Skins.Current is { Round: not null, RoundCorner: >= 0 } shaped)
        {
            double picture = w - 18;
            double ring = shaped.RoundCorner <= 0 ? 2 : shaped.RoundCorner * picture + 7;
            res["RoundCorner"] = new CornerRadius(ring);
            res["RoundInnerCorner"] = new CornerRadius(Math.Max(0, ring - 9));
        }

        // Glossy buttons: a bright shine over the top half that ends in a crisp line, like polished plastic.
        res["GlossVisibility"] = s.Gloss ? Visibility.Visible : Visibility.Collapsed;
        if (s.Gloss)
        {
            var shine = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(0, 1) };
            shine.GradientStops.Add(new GradientStop(Color.FromArgb(0xD8, 0xFF, 0xFF, 0xFF), 0));
            shine.GradientStops.Add(new GradientStop(Color.FromArgb(0x50, 0xFF, 0xFF, 0xFF), 0.46));
            shine.GradientStops.Add(new GradientStop(Color.FromArgb(0x00, 0xFF, 0xFF, 0xFF), 0.5));
            shine.GradientStops.Add(new GradientStop(Color.FromArgb(0x00, 0xFF, 0xFF, 0xFF), 0.8));
            shine.GradientStops.Add(new GradientStop(Color.FromArgb(0x40, accent.R, accent.G, accent.B), 1));
            res["GlossBrush"] = Frozen(shine);
        }
    }

    /// <summary>
    /// The highlight ring: a gradient that slowly turns (Switch, like the Switch 2's), or the plain highlight color.
    /// A highlight color you picked yourself replaces the gradient.
    /// </summary>
    /// <summary>Puts the ring back in step with the highlight color (after it changes on its own, such as the game's color).</summary>
    public static void RefreshRing(bool gradient)
    {
        var res = Application.Current.Resources;
        Color accent = (res["AccentBrush"] as SolidColorBrush)?.Color ?? Colors.White;
        res["RingBrush"] = RingBrush(Current, accent, gradient);
        if (!Theme.HighContrast && HighlightEffects.GlowFor(accent) is (true, var glow)) res["RingGlow"] = glow;
        (Application.Current.MainWindow as MainWindow)?.RefreshHomeRing();
    }

    private static Brush RingBrush(UiStyle s, Color accent, bool gradient = true)
    {
        if (HighlightEffects.Active && !Theme.HighContrast) return HighlightEffects.Build(accent);
        if (!gradient || s.RingColors is not { Length: > 1 } colors || Theme.UserAccent) return Frozen(new SolidColorBrush(accent));
        var brush = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(1, 1) };
        for (int i = 0; i < colors.Length; i++)
            if (Theme.TryParseArgb(colors[i], out var c)) brush.GradientStops.Add(new GradientStop(c, (double)i / (colors.Length - 1)));
        if (Theme.ReduceMotion || Perf.Active) return Frozen(brush);
        // The colors drift around the ring.
        var turn = new RotateTransform(0, 0.5, 0.5);
        brush.RelativeTransform = turn;
        turn.BeginAnimation(RotateTransform.AngleProperty, new System.Windows.Media.Animation.DoubleAnimation(0, 360, TimeSpan.FromSeconds(6))
        { RepeatBehavior = System.Windows.Media.Animation.RepeatBehavior.Forever });
        return brush;
    }

    private static T Frozen<T>(T freezable) where T : Freezable
    {
        freezable.Freeze();
        return freezable;
    }

    private static DrawingBrush Tiled(Drawing drawing, double size)
    {
        var brush = new DrawingBrush(drawing)
        {
            TileMode = TileMode.Tile, Viewport = new Rect(0, 0, size, size), ViewportUnits = BrushMappingMode.Absolute,
            Viewbox = new Rect(0, 0, size, size), ViewboxUnits = BrushMappingMode.Absolute
        };
        brush.Freeze();
        return brush;
    }

    /// <summary>The pattern laid over everything (scan lines, grid, dots, carbon weave, vignette), or null for none.</summary>
    public static Brush? OverlayBrush(UiStyle style)
    {
        switch (style.Overlay)
        {
            case "scanlines":
            {
                var line = new GeometryDrawing(new SolidColorBrush(Color.FromArgb(0x38, 0, 0, 0)), null, new RectangleGeometry(new Rect(0, 0, 4, 1)));
                var brush = new DrawingBrush(line)
                {
                    TileMode = TileMode.Tile, Viewport = new Rect(0, 0, 4, 3), ViewportUnits = BrushMappingMode.Absolute,
                    Viewbox = new Rect(0, 0, 4, 3), ViewboxUnits = BrushMappingMode.Absolute
                };
                brush.Freeze();
                return brush;
            }
            case "grid":
            {
                var pen = new Pen(new SolidColorBrush(Color.FromArgb(0x14, 0x00, 0xE5, 0xFF)), 1);
                var group = new GeometryGroup();
                group.Children.Add(new LineGeometry(new Point(0, 0), new Point(48, 0)));
                group.Children.Add(new LineGeometry(new Point(0, 0), new Point(0, 48)));
                return Tiled(new GeometryDrawing(null, pen, group), 48);
            }
            case "dots":
            case "halftone":
            {
                // A small dot in each cell: white on black (Dot Matrix) or black on yellow (Pop Art halftone).
                bool light = style.Overlay == "dots";
                double size = light ? 10 : 8;
                var fill = new SolidColorBrush(light ? Color.FromArgb(0x16, 0xFF, 0xFF, 0xFF) : Color.FromArgb(0x1C, 0, 0, 0));
                var drawings = new DrawingGroup();
                drawings.Children.Add(new GeometryDrawing(Brushes.Transparent, null, new RectangleGeometry(new Rect(0, 0, size, size))));
                drawings.Children.Add(new GeometryDrawing(fill, null, new EllipseGeometry(new Point(size / 2, size / 2), light ? 1.1 : 1.6, light ? 1.1 : 1.6)));
                return Tiled(drawings, size);
            }
            case "blueprint":
            {
                // A fine grid with a heavier line every fifth square, like drafting paper.
                var minor = new Pen(new SolidColorBrush(Color.FromArgb(0x16, 0xFF, 0xFF, 0xFF)), 1);
                var major = new Pen(new SolidColorBrush(Color.FromArgb(0x30, 0xFF, 0xFF, 0xFF)), 1);
                var drawings = new DrawingGroup();
                drawings.Children.Add(new GeometryDrawing(Brushes.Transparent, null, new RectangleGeometry(new Rect(0, 0, 80, 80))));
                for (int i = 1; i < 5; i++)
                {
                    drawings.Children.Add(new GeometryDrawing(null, minor, new LineGeometry(new Point(i * 16, 0), new Point(i * 16, 80))));
                    drawings.Children.Add(new GeometryDrawing(null, minor, new LineGeometry(new Point(0, i * 16), new Point(80, i * 16))));
                }
                drawings.Children.Add(new GeometryDrawing(null, major, new LineGeometry(new Point(0, 0), new Point(80, 0))));
                drawings.Children.Add(new GeometryDrawing(null, major, new LineGeometry(new Point(0, 0), new Point(0, 80))));
                return Tiled(drawings, 80);
            }
            case "carbon":
            {
                // A woven twill: two shades in a checker of slanted bars.
                var drawings = new DrawingGroup();
                var dark = new SolidColorBrush(Color.FromArgb(0x26, 0, 0, 0));
                var light = new SolidColorBrush(Color.FromArgb(0x0C, 0xFF, 0xFF, 0xFF));
                drawings.Children.Add(new GeometryDrawing(Brushes.Transparent, null, new RectangleGeometry(new Rect(0, 0, 8, 8))));
                drawings.Children.Add(new GeometryDrawing(dark, null, new RectangleGeometry(new Rect(0, 0, 4, 4))));
                drawings.Children.Add(new GeometryDrawing(dark, null, new RectangleGeometry(new Rect(4, 4, 4, 4))));
                drawings.Children.Add(new GeometryDrawing(light, null, new RectangleGeometry(new Rect(4, 0, 4, 2))));
                drawings.Children.Add(new GeometryDrawing(light, null, new RectangleGeometry(new Rect(0, 4, 4, 2))));
                return Tiled(drawings, 8);
            }
            case "waves":
            {
                // Soft flowing lines across the screen.
                var group = new DrawingGroup();
                group.Children.Add(new GeometryDrawing(Brushes.Transparent, null, new RectangleGeometry(new Rect(0, 0, 1280, 720))));
                for (int i = 0; i < 7; i++)
                {
                    var figure = new PathFigure { StartPoint = new Point(-20, 470 + i * 26) };
                    for (int x = 0; x <= 1300; x += 20)
                        figure.Segments.Add(new LineSegment(new Point(x, 470 + i * 26 + Math.Sin(x / 170.0 + i * 0.6) * (34 + i * 5)), true));
                    var pen = new Pen(new SolidColorBrush(Color.FromArgb((byte)(0x22 - i * 3), 0xFF, 0xFF, 0xFF)), 1.4);
                    group.Children.Add(new GeometryDrawing(null, pen, new PathGeometry(new[] { figure })));
                }
                var brush = new DrawingBrush(group) { Stretch = Stretch.Fill };
                brush.Freeze();
                return brush;
            }
            case "paper":
            {
                // Paper grain: tiny speckles, plus a sketched double border around the whole screen.
                var group = new DrawingGroup();
                group.Children.Add(new GeometryDrawing(Brushes.Transparent, null, new RectangleGeometry(new Rect(0, 0, 1280, 720))));
                var random = new Random(7);
                var speck = new SolidColorBrush(Color.FromArgb(0x18, 0x40, 0x2A, 0x10));
                var specks = new GeometryGroup();
                for (int i = 0; i < 900; i++) specks.Children.Add(new EllipseGeometry(new Point(random.NextDouble() * 1280, random.NextDouble() * 720), 0.6 + random.NextDouble(), 0.6 + random.NextDouble()));
                group.Children.Add(new GeometryDrawing(speck, null, specks));
                var ink = new Pen(new SolidColorBrush(Color.FromArgb(0x70, 0x3B, 0x2A, 0x1A)), 1.6);
                for (int k = 0; k < 2; k++)
                {
                    var f = new PathFigure { StartPoint = new Point(14 + k * 5, 16 + k * 4), IsClosed = true };
                    foreach (var (x, y) in new[] { (1266 - k * 4, 13 + k * 5), (1268 - k * 5, 704 - k * 4), (12 + k * 4, 706 - k * 5) })
                        f.Segments.Add(new LineSegment(new Point(x + random.NextDouble() * 2, y + random.NextDouble() * 2), true));
                    group.Children.Add(new GeometryDrawing(null, ink, new PathGeometry(new[] { f })));
                }
                var paper = new DrawingBrush(group) { Stretch = Stretch.Fill };
                paper.Freeze();
                return paper;
            }
            case "lcd":
            {
                // The pixel grid of a small LCD: faint dark lines between every 4px "pixel".
                var pen = new Pen(new SolidColorBrush(Color.FromArgb(0x16, 0x23, 0x2A, 0x1C)), 1);
                var g = new GeometryGroup();
                g.Children.Add(new LineGeometry(new Point(0, 0), new Point(4, 0)));
                g.Children.Add(new LineGeometry(new Point(0, 0), new Point(0, 4)));
                return Tiled(new GeometryDrawing(null, pen, g), 4);
            }
            case "hud":
            {
                // Corner brackets around the screen and a faint 32px grid, like a targeting display.
                var group = new DrawingGroup();
                group.Children.Add(new GeometryDrawing(Brushes.Transparent, null, new RectangleGeometry(new Rect(0, 0, 1280, 720))));
                var grid = new Pen(new SolidColorBrush(Color.FromArgb(0x0C, 0xB5, 0xC9, 0x4A)), 1);
                for (int x = 0; x <= 1280; x += 32) group.Children.Add(new GeometryDrawing(null, grid, new LineGeometry(new Point(x, 0), new Point(x, 720))));
                for (int y = 0; y <= 720; y += 32) group.Children.Add(new GeometryDrawing(null, grid, new LineGeometry(new Point(0, y), new Point(1280, y))));
                var bracket = new Pen(new SolidColorBrush(Color.FromArgb(0x90, 0xB5, 0xC9, 0x4A)), 2);
                foreach (var (cx, cy, dx, dy) in new[] { (12.0, 12.0, 1, 1), (1268.0, 12.0, -1, 1), (12.0, 708.0, 1, -1), (1268.0, 708.0, -1, -1) })
                {
                    var f = new PathFigure { StartPoint = new Point(cx, cy + dy * 40) };
                    f.Segments.Add(new LineSegment(new Point(cx, cy), true));
                    f.Segments.Add(new LineSegment(new Point(cx + dx * 40, cy), true));
                    group.Children.Add(new GeometryDrawing(null, bracket, new PathGeometry(new[] { f })));
                }
                var hud = new DrawingBrush(group) { Stretch = Stretch.Fill };
                hud.Freeze();
                return hud;
            }
            case "notebook":
            {
                // Ruled journal lines with a red margin line on the left.
                var group = new DrawingGroup();
                group.Children.Add(new GeometryDrawing(Brushes.Transparent, null, new RectangleGeometry(new Rect(0, 0, 1280, 720))));
                var rule = new Pen(new SolidColorBrush(Color.FromArgb(0x1C, 0x2F, 0x5A, 0x8A)), 1);
                for (int y = 60; y < 720; y += 30) group.Children.Add(new GeometryDrawing(null, rule, new LineGeometry(new Point(0, y), new Point(1280, y))));
                group.Children.Add(new GeometryDrawing(null, new Pen(new SolidColorBrush(Color.FromArgb(0x30, 0xC0, 0x40, 0x40)), 1.4), new LineGeometry(new Point(72, 0), new Point(72, 720))));
                var notebook = new DrawingBrush(group) { Stretch = Stretch.Fill };
                notebook.Freeze();
                return notebook;
            }
            case "cockpit":
            {
                // Instrument rings in the corners and orbital ellipses across the middle.
                var group = new DrawingGroup();
                group.Children.Add(new GeometryDrawing(Brushes.Transparent, null, new RectangleGeometry(new Rect(0, 0, 1280, 720))));
                var faint = new Pen(new SolidColorBrush(Color.FromArgb(0x1A, 0x3F, 0xE0, 0xFF)), 1);
                var tick = new Pen(new SolidColorBrush(Color.FromArgb(0x30, 0x3F, 0xE0, 0xFF)), 1.5);
                foreach (var c in new[] { new Point(-40, 760), new Point(1320, 760) })
                    for (int r = 120; r <= 300; r += 60) group.Children.Add(new GeometryDrawing(null, r == 300 ? tick : faint, new EllipseGeometry(c, r, r)));
                group.Children.Add(new GeometryDrawing(null, faint, new EllipseGeometry(new Point(640, 330), 600, 150)));
                group.Children.Add(new GeometryDrawing(null, faint, new EllipseGeometry(new Point(640, 330), 450, 100)));
                var cockpit = new DrawingBrush(group) { Stretch = Stretch.Fill };
                cockpit.Freeze();
                return cockpit;
            }
            case "sheen":
            {
                // A soft iridescent wash across the screen, like light on a soap bubble.
                var sheen = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(1, 1) };
                sheen.GradientStops.Add(new GradientStop(Color.FromArgb(0x1A, 0x7F, 0xD6, 0xFF), 0));
                sheen.GradientStops.Add(new GradientStop(Color.FromArgb(0x00, 0xFF, 0xFF, 0xFF), 0.35));
                sheen.GradientStops.Add(new GradientStop(Color.FromArgb(0x16, 0xFF, 0x9A, 0xD5), 0.65));
                sheen.GradientStops.Add(new GradientStop(Color.FromArgb(0x10, 0xFF, 0xE3, 0xA3), 1));
                sheen.Freeze();
                return sheen;
            }
            case "vignette":
            {
                var brush = new RadialGradientBrush { RadiusX = 0.75, RadiusY = 0.85 };
                brush.GradientStops.Add(new GradientStop(Color.FromArgb(0, 0, 0, 0), 0.55));
                brush.GradientStops.Add(new GradientStop(Color.FromArgb(0xA8, 0, 0, 0), 1));
                brush.Freeze();
                return brush;
            }
            default:
                return null;
        }
    }
}
