using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Microsoft.Win32;
using SquareDeck.Services;
using Windows.Devices.Radios;

namespace SquareDeck.Screens;

// The Settings page, continued: Accessibility, Themes, Look and feel and Home screen (split out of SettingsScreens.cs in 9.2.7; same class).
public sealed partial class SettingsScreen
{
    /// <summary>Accessibility, in its own section.</summary>
    private void BuildAccess(Settings s)
    {
        void Apply()
        {
            s.Save();
            Host.ApplyLook();
            Host.ApplySettings();
            Rebuild();
        }

        AddHeader("Seeing");
        AddRow("Text and control size", s.TextScale + "%", "\uE8D3", click: () =>
        {
            s.TextScale = TextSizes[(Array.IndexOf(TextSizes, s.TextScale) + 1) % TextSizes.Length];
            s.Save();
            Host.ApplyLook();
            Host.ApplySettings();
            Host.Pop(this);                          // pages take the new size when they open,
            Host.Push(new SettingsScreen("access")); // so reopen this one to show it straight away
        });
        AddNote("Makes text and buttons larger on every page. The home screen keeps its layout; its tiles are already large.");
        string contrast = s.ThemeMode switch { "hc-dark" => "White on black", "hc-light" => "Black on white", _ => "Off" };
        AddRow("High contrast", contrast, "\uE793", click: () =>
        {
            s.ThemeMode = s.ThemeMode switch { "hc-dark" => "hc-light", "hc-light" => "system", _ => "hc-dark" };
            s.DarkTheme = Theme.ShouldBeDark(s);
            Apply();
        });
        AddRow("Color filters (Windows)", glyph: "\uE790", click: () => ProcessUtil.Open("ms-settings:easeofaccess-colorfilter"));
        AddNote("Grayscale, inverted and color-blindness filters for the whole screen, games included. Win+Ctrl+C switches them on and off.");

        AddRow("Thicker highlight", OnOff(s.ThickFocusRing), "\uE7B3", click: () =>
        {
            s.ThickFocusRing = !s.ThickFocusRing;
            Apply();
        }, subtitle: "A bolder ring around whatever is selected, so it's easier to find");
        AddRow("Magnifier (Windows)", glyph: "\uE71E", click: () => ProcessUtil.Open("ms-settings:easeofaccess-magnifier"),
            subtitle: "Zoom into any part of the screen. Win+Plus starts it, Win+Esc stops it");
        AddRow("Mouse pointer size and color (Windows)", glyph: "\uE962", click: () => ProcessUtil.Open("ms-settings:easeofaccess-mousepointer"));
        AddRow("Font", glyph: "\uE8D2", click: () => Show("look", focusContent: true), subtitle: "Pick an easier-to-read font in Look and feel");

        AddHeader("Motion");
        AddRow("Reduce motion", OnOff(s.ReduceMotion), "\uE916", click: () =>
        {
            s.ReduceMotion = !s.ReduceMotion;
            Apply();
        });
        AddNote("Stops the pulsing highlight, page slides, fades, animated covers and the startup animation.");
        AddRow("Covers that tilt", Labs.On("tilt") ? "On" : "Off", "\uE8B4", click: () => ToggleLab("tilt", "Covers that tilt", Rebuild),
            subtitle: "Turn off if movement on screen makes you uncomfortable");

        AddHeader("Hearing");
        AddRow("Flash the screen for alerts", OnOff(s.VisualSounds), "\uE7E7", click: () =>
        {
            s.VisualSounds = !s.VisualSounds;
            s.Save();
            Rebuild();
            if (s.VisualSounds) UiSound.Toast(); // shows what it looks like
        }, subtitle: "The edge of the screen glows with notifications, and red for errors and low battery, even with sounds off");
        AddRow("Live captions (Windows)", glyph: "\uED1E", click: () => ProcessUtil.Open("ms-settings:easeofaccess-hearing"),
            subtitle: "Captions for any sound on the PC, games and videos included. Win+Ctrl+L turns them on");
        AddRow("Mono audio (Windows)", glyph: "\uE767", click: () => ProcessUtil.Open("ms-settings:easeofaccess-audio"),
            subtitle: "Both ears hear everything: for one earbud or hearing in one ear");
        AddRow("Interface sounds", glyph: "\uE767", click: () => Show("sound", focusContent: true), subtitle: "Turn them up, down or off in Sound and music");

        AddHeader("Controls and timing");
        string pace = s.NavRepeat switch { "slow" => "Slower", "off" => "Off (one step per press)", _ => "Normal" };
        AddRow("Holding a direction", pace, "\uE7FC", click: () =>
        {
            s.NavRepeat = s.NavRepeat switch { "normal" => "slow", "slow" => "off", _ => "normal" };
            Apply();
        }, subtitle: "How fast the highlight keeps moving while you hold the d-pad or a stick. Slower is easier to stop where you want");
        string toast = s.ToastSeconds switch { >= 15 => "15 seconds", >= 9 => "9 seconds", _ => "4½ seconds (usual)" };
        AddRow("Notifications stay on screen", toast, "\uE7E7", click: () =>
        {
            s.ToastSeconds = s.ToastSeconds switch { >= 15 => 0, >= 9 => 15, _ => 9 };
            s.Save();
            Rebuild();
        }, subtitle: "Longer gives more time to read them");
        AddRow("Swap A and B, or other buttons", glyph: "\uE765", click: () => Show("controller", focusContent: true),
            subtitle: "Which button selects and which goes back, in Controller");
        AddRow("Vibration", s.RumbleStrength > 0 ? s.RumbleStrength + "%" : "Off", "\uE7FC", click: () => Show("controller", focusContent: true),
            subtitle: "How strongly the controller buzzes, or off, in Controller");
        AddRow("On-screen keyboard and typing (Windows)", glyph: "\uE765", click: () => ProcessUtil.Open("ms-settings:easeofaccess-keyboard"),
            subtitle: "Sticky keys, filter keys and the on-screen keyboard");

        AddHeader("Reading aloud");
        AddRow("Narrator (Windows)", glyph: "\uE7BE", click: () => ProcessUtil.Open("ms-settings:easeofaccess-narrator"),
            subtitle: "Reads out what's on screen. Win+Ctrl+Enter turns it on and off");
    }

    private static string _lastCategory = "overview";


    /// <summary>
    /// Themes: the looks to choose from, each a complete design for SquareDeck (its home screen and every
    /// page). Switch is the only one for now; the theme engine is being built up a step at a time.
    /// </summary>
    private void BuildLooks(Settings s)
    {
        // Switch is SquareDeck's look; these are its ready-made styles (UiStyles.ReadyMadeCount counts them) (all with the Switch layout) and yours, each with a little picture of its home screen.
        if (!UiLayouts.StylesLocked) // 9.1.5: a style option, hidden with layouts other than Classic
        AddRow("Match theme, wallpaper, sounds and music to the style", OnOff(s.StyleMatching), "\uE790",
            click: async () =>
            {
                // 10.6.0: turning it off is asked about first (what one style brought can stay behind on the next).
                if (s.StyleMatching && await Host.AskAsync("Turn off style matching?", "With this off, choosing a UI style no longer brings its own theme, wallpaper, live wallpaper, sounds and music. Parts of the style you had before can stay behind on the next one, so the look and the sound may not match.", "Turn it off", "Keep it on") != 0) return;
                Toggle(() => s.StyleMatching = !s.StyleMatching);
            },
            subtitle: "Off keeps your own theme, wallpaper, sounds, music and highlight color when you change style");
        // 9.0.34: the layout is a row away from the styles too (its home is Settings > Home screen > Layout).
        if (UiLayouts.Available) // every UI style (9.1.16)
            AddRow("Home UI layout", UiLayouts.CurrentLayout.Name, "\uE8A1", click: () => Host.Push(new UiLayoutScreen()),
                subtitle: "How Home and the rest of SquareDeck are arranged, with any UI style; the style gives it its colors, fonts and sounds");
        // 10.6.1: the Game library's design.
        AddRow("Library UI layout", UiLayouts.LibraryDesigns.First(d => d.Id == UiLayouts.LibraryDesign).Name, "\uE8F1", click: () => Host.Push(new LibraryUiLayoutScreen()),
            subtitle: "How the Game library is arranged: Default, Big Picture or Desktop");
        // 9.4.2: from the old "Your looks": the color theme (the Switch style only; the others bring their own colors) and
        // the tile corners (any style: the style's own, or yours over it).
        if (UiStyles.Current.Id == "switch")
            AddRow("Color theme", Theme.Palettes.TryGetValue(s.ThemePalette, out var pal) ? pal.Name : "Standard", "\uE790",
                click: () => Host.Push(new ColorThemeScreen()), subtitle: "The background, text, button and tile colors");
        {
            var style = UiStyles.Current;
            bool styleHas = style.TileCorner != null;
            bool followsStyle = styleHas && !s.TileCornerOwn;
            string cornerName = followsStyle ? "Match the style" : Theme.CornerStyles.FirstOrDefault(c => c.Radius == s.TileCorner).Name ?? "Custom";
            AddRow("Tile corners", cornerName, "\uE7F4", click: async () =>
            {
                var options = new List<(string Name, int? Radius)>();
                if (styleHas) options.Add(("Match the style", null));
                options.AddRange(Theme.CornerStyles.Select(c => (c.Name, (int?)c.Radius)));
                int at = await Host.AskAsync("Tile corners", "The corners of the game tiles and the highlight around them.",
                    options.Select(o => ((o.Radius == null ? followsStyle : !followsStyle && o.Radius == s.TileCorner) ? "\u2713 " : "") + o.Name).ToArray());
                if (at < 0) return;
                if (options[at].Radius is int radius) { s.TileCorner = radius; s.TileCornerOwn = styleHas; }
                else s.TileCornerOwn = false;
                s.Save();
                Host.ApplyLook();
                UiSound.Select();
                Rebuild();
            }, subtitle: styleHas ? style.Name + " has its own corners; choose yours to use them instead" : null);
        }
        // 9.1.5: the styles only with the Classic layout; with any other, their options are hidden.
        if (UiLayouts.StylesLocked)
        {
            AddHeader("UI styles");
            AddNote(UiLayouts.StylesLockedNote);
            AddRow("Use the Classic layout", UiLayouts.CurrentLayout.Name, "\uE8A1", click: () =>
            {
                UiLayouts.Choose("classic", Host.Settings);
                Host.ApplyLook();
                UiSound.Select();
                Rebuild();
            }, subtitle: "Back to the layout SquareDeck has always had, so the styles can be changed");
            return;
        }
        // Basic: the styles drawn by SquareDeck (and yours). Advanced: styles made from UI kits, with their own
        // panels, buttons, switches, pointer and icons.
        // 9.0.29: Legendary and Mythical are one tab, Themes (every ready-made style: the Mythical ones first, then the Legendary).
        var tabList = new[] { ("themes", "Themes", "\uE771"), ("mine", "My own style", "\uE70F"), ("unlockable", "Unlockable", "\uE72E") }
            .Where(t => t.Item1 != "unlockable" || AnyUnlockable).ToArray();
        void GoTab(string tab)
        {
            if (_stylesTab == tab) return;
            _stylesTab = tab;
            UiSound.Select();
            Rebuild();
            FocusLater(Rows.Children.OfType<Panel>().SelectMany(p => p.Children.OfType<Button>()).FirstOrDefault(b => b.Tag as string == "active"));
        }
        if (_switch2)
        {
            // Switch 2 style: the four kinds as flat rows side by side, the one showing in the highlight color.
            var line = new System.Windows.Controls.Primitives.UniformGrid { Rows = 1, Columns = tabList.Length, Margin = new Thickness(0, 10, 0, 2) };
            foreach (var (id, label, _) in tabList)
            {
                string tab = id;
                var row = Switch2Pages.SettingRow(label, null, () => GoTab(tab));
                row.Tag = _stylesTab == id ? "active" : null;
                if (_stylesTab == id && row.Content is Grid g && g.Children.OfType<TextBlock>().FirstOrDefault() is { } t)
                    t.SetResourceReference(TextBlock.ForegroundProperty, "AccentBrush");
                line.Children.Add(row);
            }
            Rows.Children.Add(line);
        }
        var tabs = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 10, 0, 2) };
        foreach (var (id, label, glyph) in _switch2 ? Array.Empty<(string, string, string)>() : tabList)
        {
            var chip = new Button
            {
                Style = Ui.StyleOf("ChipButton"), Tag = _stylesTab == id ? "active" : null,
                Padding = new Thickness(16, 6, 16, 6), Margin = new Thickness(0, 0, 8, 0),
                Content = new StackPanel
                {
                    Orientation = Orientation.Horizontal,
                    Children =
                    {
                        new TextBlock { Text = glyph, FontFamily = Ui.IconFont, FontSize = 15, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 1, 8, 0) },
                        new TextBlock { Text = label, FontSize = 16, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center }
                    }
                }
            };
            string tab = id;
            chip.Click += (_, _) => GoTab(tab);
            tabs.Children.Add(chip);
        }
        if (!_switch2) Rows.Children.Add(tabs);
        const double W = 296;
        if (_stylesTab is not ("unlockable" or "mine") || (_stylesTab == "unlockable" && !AnyUnlockable)) _stylesTab = "themes"; // the old Basic, Advanced, Legendary and Mythical tabs
        if (StyleGalleryScreen.On && !_pictureList && _stylesTab == "themes")
        {
            // The style gallery (out of Experimental in 8.5.101): the styles are tried on the home screen itself;
            // the list of pictures is still here, one row away.
            AddRow("Open the style gallery", UiStyles.Current.Name, "\uE771", click: () => StyleGalleryScreen.Open(Host, "all"),
                subtitle: "Every style in a row on the home screen: A previews one for real, A again keeps it, B puts yours back");
            AddRow("Surprise me", null, "\uE8B1", subtitle: "Switch to a random style you're not using now", click: () =>
            {
                var others = ThemePool().Where(x => x.Id != s.UiStyle).ToList();
                if (others.Count > 0) UseSwitchStyle(others[Random.Shared.Next(others.Count)]);
            });
            AddRow("Style schedule", Labs.On("styleschedule") ? "On" : "Off", "\uE823", subtitle: "A different style for mornings and nights or weekends, or a random Advanced style each day",
                click: () => Host.Push(new StyleScheduleScreen()));
            return;
        }
        if (_pictureList && _stylesTab == "themes")
            AddRow("Back to the style gallery", null, "\uE771", subtitle: "Try the styles on the home screen itself",
                click: () => { _pictureList = false; UiSound.Select(); Rebuild(); });
        if (_stylesTab == "unlockable") { BuildAdvancedStyles(s, W, legendary: false, unlockable: true); return; }
        if (_stylesTab == "mine") { BuildMyStyles(s, W); return; }

        AddRow("Surprise me", null, "\uE8B1", subtitle: "Switch to a random style you're not using now", click: () =>
        {
            var others = ThemePool().Where(x => x.Id != s.UiStyle).ToList();
            if (others.Count > 0) UseSwitchStyle(others[Random.Shared.Next(others.Count)]);
        });
        // Right under Surprise me, so it's easy to find: the page with the schedule and its on/off switch.
        AddRow("Style schedule", Labs.On("styleschedule") ? "On" : "Off", "\uE823", subtitle: "A different style for mornings and nights or weekends, or a random Advanced style each day",
            click: () => Host.Push(new StyleScheduleScreen()));

        // 9.0.29: one Themes tab: the Mythical styles, then the Legendary ones below.
        BuildAdvancedStyles(s, W, legendary: false, mythical: true);

        // Legendary (8.1.48): the styles once called Basic, then the ones once called Advanced (dressed in UI kits).
        var kits = LegendaryKits.ToList();
        var currentStyle = UiStyles.Current;
        if (kits.Any(x => x.Id == currentStyle.Id) && currentStyle.Skin is { Variants.Length: > 1 } currentSkin)
        {
            AddHeader(currentStyle.Name);
            string chosen = currentSkin.Variants.FirstOrDefault(v => v.Id == currentStyle.SkinVariant).Name ?? currentSkin.Variants[0].Name;
            AddRow("Color", chosen, "\uE790", subtitle: "The kit's own color versions of its panels and buttons", click: async () =>
            {
                int pick = await Host.AskAsync("Color", null, currentSkin.Variants.Select(v => v.Name).ToArray());
                if (pick < 0) return;
                s.SkinVariants[currentStyle.Id] = currentSkin.Variants[pick].Id;
                s.Save();
                Host.ApplyLook();
                Rebuild();
            });
        }

        AddHeader("Legendary styles  ·  " + (UiStyles.LegendaryBasics.Count() + kits.Count));
        // Three to a row: the column is 1040 wide, and each card adds the tile's padding and ring plus a 10 gap.
        var shelf = new WrapPanel { Margin = new Thickness(0, 4, 0, 0) };
        foreach (var style in UiStyles.LegendaryBasics)
        {
            var st = style;
            bool inUse = st.Id == UiStyles.Current.Id;
            var tile = StyleCard(st, inUse, W);
            tile.Click += async (_, _) =>
            {
                // A style that comes in several colors and asks first (Spectrum): pick the color, then it's applied.
                if (st.Skin is { AskColor: true, Variants.Length: > 1 } colors)
                {
                    int pick = await Host.AskAsync(st.Name, "Which color would you like?", colors.Variants.Select(v => v.Name).ToArray());
                    if (pick < 0) return;
                    s.SkinVariants[st.Id] = colors.Variants[pick].Id;
                    s.Save();
                    if (inUse) { Host.ApplyLook(); Rebuild(); }
                    else UseSwitchStyle(st);
                    return;
                }
                if (inUse) { Host.ShowToast("Themes", st.Name + " is in use", "It's the style SquareDeck has now.", "", "info", remember: false); return; }
                UseSwitchStyle(st);
            };
            shelf.Children.Add(tile);
        }
        foreach (var style in kits)
        {
            var st = style;
            bool inUse = st.Id == currentStyle.Id;
            s.SkinVariants.TryGetValue(st.Id, out var variant);
            var tile = AdvancedCard(st, variant, inUse, W, null);
            tile.Click += (_, _) =>
            {
                if (inUse) { Host.ShowToast("Themes", st.Name + " is in use", "It's the style SquareDeck has now.", "", "info", remember: false); return; }
                UseSwitchStyle(st);
            };
            shelf.Children.Add(tile);
        }
        Rows.Children.Add(shelf);
        AddNote("Each style keeps the Switch layout and changes its colors, font, corners, buttons and artwork; many dress it in a " +
                "UI kit's own panels, buttons, pop-ups, switches, pointer and icons. With matching on, each also brings its own theme " +
                "(light, dark or OLED), wallpaper or moving background, interface sounds and music.");
        AddRow("Credits", null, "\uE946", subtitle: "The artists behind these kits, sounds and fonts", click: () => Host.Push(new CreditsScreen()));

        AddHeader("More");
        AddRow("Colors, wallpaper and more", null, "\uE790", click: () => Show("look", focusContent: true),
            subtitle: "Light or dark, color themes, the highlight color, wallpaper and the moving background");
        AddRow("Sounds and music", null, "\uE767", click: () => Show("sound", focusContent: true),
            subtitle: "Interface sounds and menu music");
    }

    /// <summary>
    /// My own style: make a style, import one, and the ones you've made. A style of your own can start from any
    /// ready-made style and take pieces from any other (Legendary or Mythical): its wallpaper or moving
    /// background, music, sounds, font and icons, plus the startup, closing and update animations.
    /// </summary>
    private void BuildMyStyles(Settings s, double W)
    {
        // Your own styles: make one, import one, and the ones you've made.
        AddHeader("My own style  \u00B7  " + s.CustomStyles.Count);
        var mine = new WrapPanel { Margin = new Thickness(0, 4, 0, 0) };
        mine.Children.Add(ActionCard("\uE710", "Create a style", "Start from any style, then remix: wallpapers, moving backgrounds, music, sounds, fonts and icons from Legendary and Mythical, plus animations", W, () => _ = CreateStyleAsync()));
        mine.Children.Add(ActionCard("\uE8B5", "Import a style", "Add a style someone shared with you (a " + MyStyles.Extension + " file)", W, () => _ = ImportStyleAsync()));
        foreach (var custom in s.CustomStyles.ToList())
        {
            var c = custom;
            var st = UiStyles.Find(c.Id);
            if (st.Id != c.Id) continue;
            var tile = StyleCard(st, st.Id == UiStyles.Current.Id || s.UiStyle == st.Id, W);
            tile.Click += (_, _) => _ = MyStyleMenuAsync(c);
            mine.Children.Add(tile);
        }
        Rows.Children.Add(mine);
        AddNote("Remix freely: a style of your own can start from any ready-made style and borrow pieces from any other, " +
                "Legendary or Mythical: its wallpaper or moving background, music, interface sounds, font and home button icons, " +
                "along with the startup, closing and update animations. Export one to share it, or import one someone shared with you.");
    }

    /// <summary>Which tab of Themes is showing: the Basic styles, the Advanced ones or the Legendary ones.</summary>
    private static bool _pictureList; // Themes showing the old list of pictures instead of the gallery row (8.5.101)
    /// <summary>9.1.20: no style is earned by playing any more, so the Unlockable tab shows only if one comes back.</summary>
    private static bool AnyUnlockable => UiStyles.Advanced.Any(x => x.Unlock != null);

    private static string _stylesTab = MyStyles.IsCustom(UiStyles.Current.Id) ? "mine" : UiStyles.Current.Unlock != null ? "unlockable" : "themes";

    /// <summary>9.0.29: every ready-made style in the Themes tab (Mythical and Legendary), for Surprise me.</summary>
    private IEnumerable<UiStyle> ThemePool() => UiStyles.MythicalInOrder().Concat(UiStyles.LegendaryBasics).Concat(LegendaryKits);

    /// <summary>
    /// The Advanced tab (styles made from UI kits, each with a color choice where the kit has several) or the Legendary
    /// tab (Advanced styles whose artwork was drawn from scratch by Claude). Both are UiStyles.Advanced, split by Legendary.
    /// </summary>
    /// <summary>The Legendary styles dressed in UI kits (once the Advanced tab).</summary>
    private static IEnumerable<UiStyle> LegendaryKits => UiStyles.Advanced.Where(x => !x.Mythical && x.Unlock == null);

    // Legendary is shuffled: a new order each time SquareDeck starts, the same while it runs (so the page doesn't jump about).
    private static readonly int ShuffleSeed = Environment.TickCount;
    private static int ShuffleKey(string id)
    {
        unchecked
        {
            int h = ShuffleSeed;
            foreach (char c in id) h = h * 31 + c;
            h ^= h >> 15; h *= (int)0x2C1B3C6D; h ^= h >> 12;
            return h;
        }
    }

    private void BuildAdvancedStyles(Settings s, double W, bool legendary, bool unlockable = false, bool mythical = false)
    {
        var current = UiStyles.Current;
        var list = unlockable ? UiStyles.Advanced.Where(x => x.Unlock != null).ToList()
                              : mythical ? UiStyles.MythicalInOrder()
                              : UiStyles.Advanced.Where(x => x.Legendary == legendary && !x.Mythical && x.Unlock == null).OrderBy(x => ShuffleKey(x.Id)).ToList();
        if (unlockable)
        {
            foreach (var st in StyleUnlocks.Update(Host.AllGames, Host.Playtime, Host.Achievements, Host.Library))
                Host.ShowToast("Themes", "New style unlocked: " + st.Name, "It's yours to use now.", "", "info");
        }
        if (list.Any(x => x.Id == current.Id) && current.Skin is { Variants.Length: > 1 } skin)
        {
            AddHeader(current.Name);
            string chosen = skin.Variants.FirstOrDefault(v => v.Id == current.SkinVariant).Name ?? skin.Variants[0].Name;
            AddRow("Color", chosen, "\uE790", subtitle: "The kit's own color versions of its panels and buttons", click: async () =>
            {
                int pick = await Host.AskAsync("Color", null, skin.Variants.Select(v => v.Name).ToArray());
                if (pick < 0) return;
                s.SkinVariants[current.Id] = skin.Variants[pick].Id;
                s.Save();
                Host.ApplyLook();
                Rebuild();
            });
        }

        AddHeader((unlockable ? $"Unlockable styles  ·  {list.Count(x => !StyleUnlocks.IsLocked(x))} of {list.Count} unlocked"
                   : mythical ? "Mythical styles  ·  " + list.Count
                   : legendary ? "Legendary styles  ·  " + list.Count : "Advanced styles  ·  " + list.Count));
        var shelf = new WrapPanel { Margin = new Thickness(0, 4, 0, 0) };
        foreach (var style in list)
        {
            var st = style;
            bool inUse = st.Id == current.Id;
            s.SkinVariants.TryGetValue(st.Id, out var variant);
            StyleUnlocks.Progress? progress = st.Unlock != null && StyleUnlocks.IsLocked(st)
                ? StyleUnlocks.Check(st, Host.AllGames, Host.Playtime, Host.Achievements, Host.Library) : null;
            var tile = AdvancedCard(st, variant, inUse, W, progress);
            tile.Click += (_, _) =>
            {
                if (progress is { } p) { UiSound.Back(); Host.ShowToast("Themes", st.Name + " is locked", p.Goal + "  (" + p.Have + ")", "", "info", remember: false); return; }
                if (inUse) { Host.ShowToast("Themes", st.Name + " is in use", "It's the style SquareDeck has now.", "", "info", remember: false); return; }
                UseSwitchStyle(st);
            };
            shelf.Children.Add(tile);
        }
        Rows.Children.Add(shelf);
        if (unlockable)
            AddNote("Unlockable styles are earned by playing: each one opens up when you reach its goal, and SquareDeck lets you know. " +
                    "They're Advanced styles with their own artwork, font, sounds and music.");
        else if (mythical)
            AddNote("Mythical styles are the top tier, drawn from scratch: each one a world of its own, down to the last detail. Their " +
                    "cards, buttons, pop-ups, switches, check boxes, pointer, icons and wallpaper share one idea, with a font, a highlight in its own " +
                    "colors, interface sounds, music and a moving touch on the home screen to match.");
        else if (legendary)
            AddNote("Legendary styles are drawn from scratch: every panel, button, pop-up, " +
                    "switch, check box, pointer, icon and wallpaper. They keep the Switch layout, and with matching on each brings its own " +
                    "theme, font, interface sounds and music.");
        else
            AddNote("Advanced styles keep the Switch layout and dress it in a UI kit's own artwork: panels, buttons, dialogs, " +
                    "switches, the mouse pointer and, for some, the round buttons' icons. With matching on, each brings its own theme, " +
                    "background, interface sounds and music.");
        AddRow("Credits", null, "\uE946", subtitle: "The artists behind these kits, sounds and fonts", click: () => Host.Push(new CreditsScreen()));
    }

    private static async Task ShowCardPictureAsync(Border holder, string path)
    {
        var image = await Task.Run(() => ImageLoader.FromFile(path, 680));
        if (image == null) return;
        holder.Background = new ImageBrush(image) { Stretch = Stretch.UniformToFill };
        if (Theme.ReduceMotion) holder.Opacity = 1;
        else holder.BeginAnimation(OpacityProperty, new System.Windows.Media.Animation.DoubleAnimation(1, TimeSpan.FromMilliseconds(140)));
    }

    /// <summary>An Advanced style's card: a picture of its artwork, its name in its own font, and its colors.</summary>
    internal static Button AdvancedCard(UiStyle st, string? variant, bool inUse, double W, StyleUnlocks.Progress? locked = null)
    {
        var card = new StackPanel { Width = W };
        var frame = new Grid { Width = W, Height = W * 191 / 340, ClipToBounds = true };
        var back = new Border { CornerRadius = new CornerRadius(10) };
        back.SetResourceReference(Border.BackgroundProperty, "CircleBrush");
        frame.Children.Add(back);
        if (st.Skin is { } skin)
        {
            string path = System.IO.Path.Combine(Services.Skins.FolderFor(skin, variant), "preview.jpg");
            // Decoded on a background thread and faded in (9.0.1): a tab of sixty cards used to decode sixty pictures
            // before the page could appear.
            var picture = new Border { CornerRadius = new CornerRadius(10), Opacity = 0 };
            frame.Children.Add(picture);
            _ = ShowCardPictureAsync(picture, path);
        }
        else
        {
            // A plain style moved into Mythical (Pixel Woods, 8.5.101) has no kit artwork: its little home screen instead.
            try { frame.Children.Add(new Border { CornerRadius = new CornerRadius(10), ClipToBounds = true, Child = new Viewbox { Stretch = Stretch.UniformToFill, Child = UiStyleScreen.Preview(st) } }); }
            catch (Exception) { }
        }
        if (st.Mythical)
        {
            // Mythical: a frame of the style's own highlight colors with a light sweeping round it, and a gem badge.
            var colors = (st.RingColors ?? new[] { "#F2C760", "#B36BFF", "#5CF2B0", "#F2C760" })
                .Select(c => (Color)ColorConverter.ConvertFromString(c)).ToArray();
            var rim = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(1, 1), MappingMode = BrushMappingMode.RelativeToBoundingBox };
            for (int i = 0; i < colors.Length; i++) rim.GradientStops.Add(new GradientStop(colors[i], i / (double)Math.Max(1, colors.Length - 1)));
            var spin = new RotateTransform(0, 0.5, 0.5);
            rim.RelativeTransform = spin;
            if (!Theme.ReduceMotion)
                spin.BeginAnimation(RotateTransform.AngleProperty, new System.Windows.Media.Animation.DoubleAnimation(0, 360, TimeSpan.FromSeconds(6)) { RepeatBehavior = System.Windows.Media.Animation.RepeatBehavior.Forever });
            frame.Children.Add(new Border { CornerRadius = new CornerRadius(10), BorderThickness = new Thickness(3), BorderBrush = rim });
            // 9.4.1: no "Mythical" badge any more (the tiers aren't used); the moving frame stays.
        }
        if (inUse)
        {
            var badgeText = new StackPanel { Orientation = Orientation.Horizontal };
            var tick = Ui.Glyph("\uE73E", 13, "BgBrush");
            tick.Margin = new Thickness(0, 1, 6, 0);
            badgeText.Children.Add(tick);
            badgeText.Children.Add(Ui.Text("In use", 13, "BgBrush", bold: true));
            var badge = new Border { CornerRadius = new CornerRadius(12), Padding = new Thickness(10, 4, 12, 5), Margin = new Thickness(0, 10, 10, 0),
                HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top, Child = badgeText };
            badge.SetResourceReference(Border.BackgroundProperty, "AccentBrush");
            frame.Children.Add(badge);
        }
        if (locked is { } lp)
        {
            // Locked: the picture dimmed, a lock, and how close it is.
            frame.Children.Add(new Border { CornerRadius = new CornerRadius(10), Background = new SolidColorBrush(Color.FromArgb(0xB0, 0x0C, 0x0E, 0x14)) });
            var center = new StackPanel { HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
            var lockIcon = Ui.Glyph("\uE72E", 34, "FgBrush");
            lockIcon.Foreground = Brushes.White;
            lockIcon.HorizontalAlignment = HorizontalAlignment.Center;
            center.Children.Add(lockIcon);
            var have = Ui.Text(lp.Have, 14, "FgBrush", bold: true);
            have.Foreground = Brushes.White;
            have.HorizontalAlignment = HorizontalAlignment.Center;
            have.Margin = new Thickness(0, 8, 0, 6);
            center.Children.Add(have);
            var track = new Border { Width = W * 0.6, Height = 6, CornerRadius = new CornerRadius(3), Background = new SolidColorBrush(Color.FromArgb(0x50, 0xFF, 0xFF, 0xFF)) };
            var fill = new Border { Width = Math.Max(6, W * 0.6 * lp.Fraction), Height = 6, CornerRadius = new CornerRadius(3), HorizontalAlignment = HorizontalAlignment.Left };
            fill.SetResourceReference(Border.BackgroundProperty, "AccentBrush");
            center.Children.Add(new Grid { Children = { track, fill }, Width = W * 0.6 });
            frame.Children.Add(center);
        }
        card.Children.Add(frame);
        var name = Ui.Text(st.Name, 18, "FgBrush", bold: true);
        name.Margin = new Thickness(4, 10, 0, 2);
        try { name.FontFamily = Services.AppFonts.Family(st.Font); } catch (Exception) { }
        card.Children.Add(name);
        string about = locked is { } goal ? "To unlock: " + goal.Goal + ". " + st.Description : st.Description;
        if (st.Skin is { Variants.Length: > 1 } many) about += " · " + many.Variants.Length + " colors";
        var text = Ui.Text(about, 13, "SubtleBrush");
        text.TextWrapping = TextWrapping.Wrap;
        text.TextTrimming = TextTrimming.None;
        text.Margin = new Thickness(4, 0, 4, 4);
        card.Children.Add(text);
        var tile = Ui.Tile(card);
        tile.Margin = new Thickness(0, 0, 10, 10);
        tile.VerticalAlignment = VerticalAlignment.Top;
        return tile;
    }

    /// <summary>A style's card: a little picture of its home screen, its name in its own font, and what it's like.</summary>
    internal static Button StyleCard(UiStyle st, bool inUse, double W)
    {
        var card = new StackPanel { Width = W };
        var frame = new Grid();
        frame.Children.Add(new Viewbox { Width = W, Stretch = Stretch.Uniform, Child = UiStyleScreen.Preview(st) });
        if (inUse)
        {
            // "In use" badge in the corner.
            var badgeText = new StackPanel { Orientation = Orientation.Horizontal };
            var tick = Ui.Glyph("\uE73E", 13, "BgBrush");
            tick.Margin = new Thickness(0, 1, 6, 0);
            badgeText.Children.Add(tick);
            badgeText.Children.Add(Ui.Text("In use", 13, "BgBrush", bold: true));
            var badge = new Border { CornerRadius = new CornerRadius(12), Padding = new Thickness(10, 4, 12, 5), Margin = new Thickness(0, 10, 10, 0),
                HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top, Child = badgeText };
            badge.SetResourceReference(Border.BackgroundProperty, "AccentBrush");
            frame.Children.Add(badge);
        }
        card.Children.Add(frame);
        var name = Ui.Text(st.Name, 18, "FgBrush", bold: true);
        name.Margin = new Thickness(4, 10, 0, 2);
        // The name is set in the style's own font, so the type is part of the preview.
        try { name.FontFamily = Services.AppFonts.Family(st.Font); } catch (Exception) { }
        card.Children.Add(name);
        var about = Ui.Text(st.Description, 13, "SubtleBrush");
        about.TextWrapping = TextWrapping.Wrap;
        about.TextTrimming = TextTrimming.None;
        about.Margin = new Thickness(4, 0, 4, 4);
        card.Children.Add(about);
        var tile = Ui.Tile(card);
        tile.Margin = new Thickness(0, 0, 10, 10);
        tile.VerticalAlignment = VerticalAlignment.Top;
        return tile;
    }

    /// <summary>A card that does something (Create a style, Import a style): an icon where the picture would be.</summary>
    private static Button ActionCard(string glyph, string title, string about, double W, Action click)
    {
        var card = new StackPanel { Width = W };
        var face = new Grid { Width = W, Height = W * 9 / 16 };
        var back = new Border { CornerRadius = new CornerRadius(12), BorderThickness = new Thickness(2) };
        back.SetResourceReference(Border.BackgroundProperty, "CircleBrush");
        back.SetResourceReference(Border.BorderBrushProperty, "AccentBrush");
        face.Children.Add(back);
        var icon = Ui.Glyph(glyph, 46, "AccentBrush");
        icon.HorizontalAlignment = HorizontalAlignment.Center;
        icon.VerticalAlignment = VerticalAlignment.Center;
        face.Children.Add(icon);
        card.Children.Add(face);
        var name = Ui.Text(title, 18, "FgBrush", bold: true);
        name.Margin = new Thickness(4, 10, 0, 2);
        card.Children.Add(name);
        var text = Ui.Text(about, 13, "SubtleBrush");
        text.TextWrapping = TextWrapping.Wrap;
        text.TextTrimming = TextTrimming.None;
        text.Margin = new Thickness(4, 0, 4, 4);
        card.Children.Add(text);
        var tile = Ui.Tile(card);
        tile.Margin = new Thickness(0, 0, 10, 10);
        tile.VerticalAlignment = VerticalAlignment.Top;
        tile.Click += (_, _) => click();
        return tile;
    }

    /// <summary>Create a style: start from Switch, the style in use, or any ready-made style, then the builder opens.</summary>
    private async Task CreateStyleAsync()
    {
        var s = Host.Settings;
        var current = UiStyles.Find(s.UiStyle);
        // A style of yours in use: start from what it was built on, with its choices.
        var currentMine = s.CustomStyles.FirstOrDefault(c => c.Id == current.Id);
        // With Switch in use, "Start from Switch" and "the style in use" would be the same choice: offered once.
        bool switchInUse = current.Id == UiStyles.All[0].Id;
        var options = new List<string> { switchInUse ? "Start from Switch (in use now)" : "Start from Switch" };
        if (!switchInUse) options.Add("Start from " + current.Name + " (in use now)");
        options.Add("Choose a ready-made style to start from…");
        options.Add("Cancel");
        int choice = await Host.AskAsync("Create a style", "Start from a ready-made style, then change anything you like. The picture of the home screen follows every change.",
            options.ToArray());
        if (choice < 0) return;
        if (switchInUse && choice >= 1) choice++; // the same numbering as with both offered
        string name = MyStyles.UniqueName(s, "My style");
        void Open(CustomStyle draft)
        {
            try { Host.Push(new StyleBuilderScreen(draft, isNew: true, saved: Rebuild)); }
            catch (Exception ex) { _ = Host.AskAsync("Couldn't open the style builder", ex.Message, "OK"); }
        }
        switch (choice)
        {
            case 0: Open(CustomStyle.From(UiStyles.All[0], s, name)); break;
            case 1:
                if (currentMine != null) { var copy = MyStyles.Duplicate(currentMine, name); Open(copy); }
                else Open(CustomStyle.From(current, s, name));
                break;
            case 2:
                var styles = MyStyles.Everything().Select(x => (x.Id, x.Name + "  \u00B7  " + MyStyles.TierOf(x), x.Description)).ToArray();
                PreviewPickerScreen? picker = null;
                picker = new PreviewPickerScreen("Start from", "Choose the style to build yours on: any Legendary or Mythical style.", styles, () => "",
                    id => new Viewbox { Width = PreviewPickerScreen.W, Height = PreviewPickerScreen.H, Stretch = Stretch.UniformToFill, Child = UiStyleScreen.Preview(UiStyles.Find(id)) },
                    id =>
                    {
                        Host.Pop(picker!);
                        Open(CustomStyle.From(UiStyles.Find(id), s, name));
                    });
                Host.Push(picker);
                break;
        }
    }

    private async Task ImportStyleAsync()
    {
        var file = await Host.PickFileAsync("Choose a SquareDeck style", new[] { MyStyles.Extension });
        if (file == null) return;
        try
        {
            var s = Host.Settings;
            var style = MyStyles.Import(file, s);
            s.CustomStyles.Insert(0, style);
            s.Save();
            MyStyles.Load(s);
            Rebuild();
            if (await Host.AskAsync(style.Name + " imported", "It's in Your styles now.", "Use it now", "Edit it first", "Later") is int c && c == 0)
                UseSwitchStyle(UiStyles.Find(style.Id));
            else if (c == 1) Host.Push(new StyleBuilderScreen(style.Copy(), isNew: false, saved: Rebuild));
        }
        catch (Exception ex)
        {
            await Host.AskAsync("Couldn't import the style", ex.Message, "OK");
        }
    }

    private async Task MyStyleMenuAsync(CustomStyle c)
    {
        var s = Host.Settings;
        bool inUse = s.UiStyle == c.Id;
        int choice = await Host.AskAsync(c.Name, "Your style, saved " + c.Saved.ToString("MMMM d, yyyy"),
            inUse ? "Use it again (reapply)" : "Use this style", "Edit", "Duplicate", "Export", "Rename", "Delete", "Cancel");
        switch (choice)
        {
            case 0: UseSwitchStyle(UiStyles.Find(c.Id)); break;
            case 1:
                try { Host.Push(new StyleBuilderScreen(c.Copy(), isNew: false, saved: Rebuild)); }
                catch (Exception ex) { await Host.AskAsync("Couldn't open the style builder", ex.Message, "OK"); }
                break;
            case 2:
                var copy = MyStyles.Duplicate(c, MyStyles.UniqueName(s, c.Name + " copy"));
                s.CustomStyles.Insert(s.CustomStyles.IndexOf(c) + 1, copy);
                s.Save();
                MyStyles.Load(s);
                Rebuild();
                break;
            case 3: await StyleBuilderScreen.ExportStyleAsync(Host, c); break;
            case 4:
                var name = await Host.PromptAsync("Rename", null, c.Name);
                if (string.IsNullOrWhiteSpace(name)) return;
                c.Name = MyStyles.UniqueName(s, name, c.Id);
                s.Save();
                MyStyles.Load(s);
                if (inUse) Host.ApplyLook();
                Rebuild();
                break;
            case 5:
                if (await Host.AskAsync("Delete " + c.Name + "?", "This can't be undone. Export it first if you might want it again.", "Delete", "Cancel") != 0) return;
                MyStyles.Delete(s, c);
                s.Save();
                MyStyles.Load(s);
                if (inUse) UseSwitchStyle(UiStyles.All[0]);
                else Rebuild();
                break;
        }
    }

    /// <summary>Uses a style and redraws this page in it.</summary>
    private void UseSwitchStyle(UiStyle style)
    {
        Host.UseStyle(style);
        UiSound.Select();
        Host.ShowToast("Themes", style.Name + " applied", Host.Settings.StyleMatching ? "With its colors, wallpaper, sounds and music" : "Your colors, wallpaper and sounds are kept", "", "info", remember: false);
        var fresh = new SettingsScreen("looks");
        Host.Push(fresh);
        Host.RemoveBelow(this);
    }

    private void BuildLook(Settings s)
    {
        // 9.2.6: everything that sets what's behind the launcher in one place: the wallpaper, the moving background, the
        // Wallpaper Engine import (was in Home screen) and the lock screen.
        AddHeader("Wallpaper and background");
        AddRow("Wallpaper", ThemeScreen.WallpaperLabel(s.Wallpaper), "\uE7F9", click: () => Host.Push(new WallpaperScreen()),
            subtitle: "SquareDeck's wallpapers, gradients or a picture of your own");
        AddRow("Moving background", s.DynamicBackground.Length == 0 ? "Off" : System.IO.Path.GetFileNameWithoutExtension(s.DynamicBackground),
            "\uE714", click: () => Host.Push(new DynamicBackgroundScreen()), subtitle: "Waves or blades in motion, with a blur level");
        AddFeature("wallpaperengine");
        // 10.7.0: Steam's startup movies, as the boot video or a moving background.
        AddRow("Steam startup movie import", null, "\uE714", click: () => Host.Push(new SteamMoviesScreen()),
            subtitle: "Use a Steam startup movie you have as SquareDeck's boot video or moving background");
        AddRow("Windows lock screen", glyph: "\uEE3F", click: () => Host.Push(new LockScreenScreen()),
            subtitle: "Use one of SquareDeck's wallpapers, or a picture of your own, when the device is locked");
        AddHeader("Colors");
        // Light, dark, OLED or following Windows: only the Switch style lets you choose; the others bring their own.
        if (UiStyles.Current.Id == "switch")
        AddRow("Theme", ThemeLabel(s.ThemeMode), "\uE793", click: () =>
        {
            // Light -> Dark -> OLED black -> Follow system -> Light
            s.ThemeMode = s.ThemeMode switch { "light" => "dark", "dark" => "oled", "oled" => "system", _ => "light" };
            s.DarkTheme = Theme.ShouldBeDark(s);
            Theme.Apply(s);
            s.Save();
            Rebuild();
        });
        AddRow("Highlight color", AccentLabel(s.AccentColor), "\uE790", click: () => Host.Push(new AccentScreen()));
        AddRow("Tint the highlight with the game's colors", OnOff(s.GameAccent), "\uE790", click: () =>
            Toggle(() => s.GameAccent = !s.GameAccent));

        // 9.4.2: "Your looks" (My themes, looks and wallpaper) is gone; its color theme and tile corners are in Themes.
        AddHeader("Profile");
        AddRow("Profile picture", glyph: "\uE77B", click: () => Host.Push(new AvatarScreen()));
        AddRow("Profile picture shape", AvatarShapes.NameOf(s.AvatarShape), "\uE7C5",
            click: () => Pick("Profile picture shape", AvatarShapes.All.Select(x => (x.Id, x.Name, "")).ToArray(), id => { s.AvatarShape = id; Host.ApplyAvatar(); }),
            subtitle: "How your picture is shown on Home. Profile picture shows each shape with your picture in it");

        AddHeader("Artwork");
        AddRow("Hero background behind the home row", OnOff(s.HeroBackgrounds), "\uEB9F", click: () =>
            Toggle(() => s.HeroBackgrounds = !s.HeroBackgrounds),
            subtitle: s.DynamicBackground.Length > 0 ? "Turned off while a moving background is on" : null);
        // 10.6.2: a slow zoom on that artwork, as in Steam Big Picture (off to start with).
        AddRow("Slowly zoom the hero background", OnOff(s.HeroZoom), "\uE8A3", click: () =>
            Toggle(() => { s.HeroZoom = !s.HeroZoom; Host.StartHeroZoom(); }),
            subtitle: "The game's artwork behind Home drifts in slowly, then rests. Off in performance mode");
        AddHeroLook(s);
        AddRow("Animated cover on the highlighted game", OnOff(s.AnimatedCovers), "\uE714", click: () =>
            Toggle(() => s.AnimatedCovers = !s.AnimatedCovers));
        AddRow("Color the game details page from the cover art", OnOff(s.DetailsGradient), "\uE790", click: () =>
            Toggle(() => s.DetailsGradient = !s.DetailsGradient));
        AddRow("Hero background behind the game details card", OnOff(s.DetailsCardHero), "\uEB9F", click: () =>
            Toggle(() => s.DetailsCardHero = !s.DetailsCardHero),
            subtitle: "The game's artwork, softly blurred, behind the Play and Favorite card on a game's page, behind the game card in the library and behind the game options pop-up (Y), instead of a plain color");

        AddHeader("Font");
        AddRow("Font", UiFonts.FirstOrDefault(f => f.Id == s.UiFont).Name ?? "Match the style", "\uE8D2",
            click: () => Preview("Font", "Used everywhere in SquareDeck. Each is shown in its own type; choose one to use it.", UiFonts, () => s.UiFont, PreviewPickerScreen.Font, id => s.UiFont = id),
            subtitle: $"Every UI style comes with its own font. Or pick one of {UiFonts.Length - 1} to use with every style");
        // A sample of the font in use, right here.
        Rows.Children.Add(PreviewPickerScreen.Font(s.UiFont));

        AddHeader("Top bar");
        // 10.1.0: the search bar's switch, here with the rest of the top bar (it was under Home touches).
        AddRow("Show the search bar", OnOff(MainWindow.HomeSearchBar), "\uE721", click: () =>
        {
            MainWindow.HomeSearchBar = !MainWindow.HomeSearchBar;
            Host.ApplySearchBar();
            Rebuild();
        }, subtitle: "A search icon beside your profile on Home that opens out into a search bar when highlighted. Start / Menu opens search either way");
        AddRow("Show the clock", OnOff(s.ShowClock), "\uE823", click: () => Toggle(() => s.ShowClock = !s.ShowClock));
        AddRow("Clock", (s.Clock24Hour ? "24-hour" : "12-hour") + (s.ClockSeconds ? ", seconds" : "") + (s.ClockDate ? ", date" : ""),
            "\uE823", click: ClockOptions);
        AddRow("Show battery percentage", OnOff(s.ShowBatteryPercent), "\uE83F", click: () =>
            Toggle(() => s.ShowBatteryPercent = !s.ShowBatteryPercent));
        AddRow("Battery icon", BatteryFace.Styles.FirstOrDefault(b => b.Id == s.BatteryIcon).Name ?? "Classic", "\uEBA7",
            click: () => Preview("Battery icon", "How the battery looks in the top bar. Each is shown at 80%, at 15% and while charging.", BatteryFace.Styles, () => s.BatteryIcon, BatteryFace.Sample, id => s.BatteryIcon = id),
            subtitle: "Shown on devices with a battery");
        AddRow("Headphone battery", OnOff(s.ShowHeadphoneBattery), "\uE7F6", click: () =>
            Toggle(() => s.ShowHeadphoneBattery = !s.ShowHeadphoneBattery), subtitle: "Beside the device's own battery, here and in the in-game menu, when Bluetooth headphones or earbuds are connected");

        AddHeader("Display");
        var displays = Monitors.List();
        var chosen = Monitors.Find(s.MainDisplay);
        AddRow("Main display for the launcher", chosen?.Label ?? (s.MainDisplay.Length > 0 ? "Not connected (using Windows' choice)" : "Windows decides"),
            "\uE7F4", click: ChooseDisplay);
        if (displays.Count < 2) AddNote("Only one display is connected right now. The choice is remembered for when another is plugged in (a TV or dock).");
        var night = NightLight.IsOn;
        AddRow("Night light (warmer colors, easier on the eyes)", night == null ? "Set in Windows" : OnOff(night.Value), "\uE708",
            click: ToggleNightLight);
        AddRow("Night light strength and schedule", glyph: "\uE713", click: () => ProcessUtil.Open("ms-settings:nightlight"));
        AddRow("Screen shape", s.AspectRatio switch { "16:10" => "16:10", "auto" => "Automatic (match the screen)", _ => "16:9" }, "\uE7F4",
            click: () => Toggle(() => s.AspectRatio = s.AspectRatio switch { "16:9" => "16:10", "16:10" => "auto", _ => "16:9" }));
        AddNote("16:10 fills handhelds and laptops with taller screens (1280 x 800, 1920 x 1200, 2560 x 1600) edge to edge " +
                "instead of leaving bars at the top and bottom.");

        // The Switch 2 style is the look everywhere now (no switches for it, or for the older Settings layouts).
        AddHeader("Unlockables");
        AddFeaturePage("unlockables", "Unlockables", "Highlight colors and companion outfits you earn by playing, and the ones still locked");

        AddHeader("Home touches");
        // 9.0.27: one choice for the icon in the bottom-left corner: the controller, your handheld, or (on a ROG Ally)
        // the ROG logo in the text color, white or black. The same ROG logo choice is also on the device's General page.
        {
            bool ally = AllyControl.IsAlly;
            string rog = ally ? Ui.RogFooter : "off";
            string current = rog != "off" ? "rog-" + rog : Labs.On("oemfooter") ? "handheld" : "controller";
            var choices = new List<(string Id, string Name)> { ("controller", "Controller icon"), ("handheld", "Your handheld (" + Handheld.DisplayName + ")") };
            if (ally) choices.AddRange(new[] { ("rog-auto", "ROG logo, in the text color"), ("rog-white", "ROG logo, white"), ("rog-black", "ROG logo, black (for light styles)") });
            if (!Handheld.IsHandheld) choices[1] = ("handheld", "Your handheld");
            AddRow("Corner icon", choices.FirstOrDefault(c => c.Id == current).Name ?? "Controller icon", "\uE7FC", click: async () =>
            {
                int at = await Host.AskAsync("Corner icon", "The icon in the bottom-left corner of Home and the Switch 2 style pages." +
                    (ally ? " The ROG logo in the text color turns dark on light styles by itself; black and white stay as they are." : ""),
                    choices.Select(c => (c.Id == current ? "\u2713 " : "") + c.Name).ToArray());
                if (at < 0) return;
                string pick = choices[at].Id;
                if (ally) Ui.RogFooter = pick.StartsWith("rog-") ? pick[4..] : "off";
                Labs.Set("oemfooter", pick == "handheld");
                Host.RefreshFooterIcon();
                Rebuild();
            }, subtitle: ally ? "The controller icon, a drawing of your handheld, or the ROG logo (white, black, or following your style)" : "The controller icon, or a drawing of your handheld");
        }
        // (10.1.0: the search bar's switch is with the rest of the top bar, in Look and feel > Top bar.)
        AddFeature("plxcontinue");
        if (Labs.On("plxcontinue"))
            AddRow("Pause the parallax while a game runs", OnOff(MainWindow.ParallaxPausesInGames), "\uE769",
                click: () => { MainWindow.ParallaxPausesInGames = !MainWindow.ParallaxPausesInGames; Rebuild(); },
                subtitle: "Stops reading the motion sensors and moving the art while you play, so the game gets that power. Back when the game closes");
    }

    internal static readonly (string Id, string Name)[] ButtonStyles =
        { ("grow", "Grow and glow"), ("lift", "Lift"), ("bounce", "Bounce"), ("pulse", "Pulse"), ("wiggle", "Wiggle") };
    internal static readonly (string Id, string Name)[] PageStyles =
        {
            ("slide", "Slide up"), ("slide-left", "Slide in from the side"), ("slide-down", "Drop down"), ("rise", "Rise"),
            ("fade", "Fade"), ("zoom", "Zoom"), ("pop", "Pop"), ("spring", "Spring"), ("drop", "Bounce"), ("flip", "Card flip"),
            ("swing", "Swing"), ("focus", "Come into focus"), ("none", "None")
        };
    private static readonly (string Id, string Name)[] TileStyles = Motion.TileHighlights;

    private async Task ChooseAsync((string Id, string Name)[] options, string title, string? message, Action<string> set)
    {
        int choice = await Host.AskAsync(title, message, options.Select(o => o.Name).ToArray());
        if (choice >= 0) Toggle(() => set(options[choice].Id));
    }

    private void BuildHome(Settings s)
    {
        // 9.2.5: the UI layout is chosen in Themes only (it was here as well).
        AddHeader("Home row and buttons");
        AddRow("Game art", UiStyles.TileArts.FirstOrDefault(x => x.Id == s.TileArt).Name ?? "Default", "\uE91B",
            click: () => Preview("Game art", "How games and apps look on the home row, in Favorites and in Apps. Choose one to use it.", UiStyles.TileArts,
                () => s.TileArt, id => PreviewPickerScreen.Art(id, s.TileSize), id => s.TileArt = id),
            subtitle: "Square, tall grid, or rectangle (header capsule)");
        AddRow("Game art size", s.TileSize == "custom" ? $"Custom ({Math.Clamp(s.TileSizeCustom, 60, 150)}%)" : UiStyles.TileSizes.FirstOrDefault(x => x.Id == s.TileSize).Name ?? "Default", "\uE740",
            click: () => Preview("Game art size", "How big the game art is on Home, in every Home UI layout. Choose one to use it; Custom lets you set your own with a slider.", UiStyles.TileSizes,
                () => s.TileSize, id => PreviewPickerScreen.Art(ArtSamples.ShapeNow, id, s.TileSizeCustom), id =>
                {
                    s.TileSize = id;
                    if (id == "custom") Dispatcher.BeginInvoke(new Action(ChooseCustomArtSize)); // 9.1.1: once the choice is in use
                }));
        AddRow("Continue where you left off", OnOff(s.ContinueTile), "\uE768", click: () =>
            Toggle(() => s.ContinueTile = !s.ContinueTile),
            subtitle: "Your last game as a large tile with its artwork, first on the home row");

        AddHeader("Buttons under the games");
        AddRow("Reorder the buttons", null, "\uE8CB", click: () => Host.Push(new HomeButtonOrderScreen()),
            subtitle: "Move any button to where you want it on the row, show or hide them, with a preview of the row as you go");
        AddRow("Multimedia button", OnOff(s.ShowMusicButton), "\uE8D6", click: () => Toggle(() => s.ShowMusicButton = !s.ShowMusicButton));
        AddRow("Friends button", OnOff(s.ShowFriendsButton), "\uE716", click: () => Toggle(() => s.ShowFriendsButton = !s.ShowFriendsButton));
        AddRow("Web browser button", OnOff(s.ShowBrowserButton), "\uE774", click: () => Toggle(() => s.ShowBrowserButton = !s.ShowBrowserButton));
        AddRow("Explorer (files) button", OnOff(s.ShowExplorerButton), "\uEC50", click: () => Toggle(() => s.ShowExplorerButton = !s.ShowExplorerButton));
        AddRow("News button", OnOff(s.ShowNewsButton), "\uE789", click: () => Toggle(() => s.ShowNewsButton = !s.ShowNewsButton),
            subtitle: "Game news, patches, announcements and sales");
        // 9.3.0: offered only while the companion is on; off until you turn it on.
        if (Labs.On("companion"))
            AddRow("Companion playground button", OnOff(s.ShowPlaygroundButton), "\uE76E", click: () => Toggle(() => s.ShowPlaygroundButton = !s.ShowPlaygroundButton),
                subtitle: "A button on Home that takes you to your companion's playground");
        AddNote("Home, Favorites, Apps, Captures, Stores, Settings and Power are always shown. The others are all on to start with, and each can be hidden here. " +
                "Hidden pages can still be opened from Settings, and My Device has its own section in Settings.");

        AddHeader("Animations");
        // Each opens a picker with a live preview of every choice: it plays while the choice is highlighted or hovered.
        AddRow("Home buttons", s.ButtonAnimations ? ButtonStyles.FirstOrDefault(b => b.Id == s.ButtonAnimationStyle).Name ?? "Grow and glow" : "Off",
            "\uE916", click: () => AnimationPicker(AnimationPreviews.Buttons, "Home button animation",
                "How the round buttons and top-bar icons react when highlighted (all of them spring when pressed). Highlight one to see it.",
                ButtonStyles.Append(("off", "Off")).ToArray(), () => s.ButtonAnimations ? s.ButtonAnimationStyle : "off",
                id => { s.ButtonAnimations = id != "off"; if (s.ButtonAnimations) s.ButtonAnimationStyle = id; }),
            subtitle: "Grow, lift, bounce, pulse or wiggle when highlighted");
        AddRow("Opening pages", PageStyles.FirstOrDefault(p => p.Id == s.PageTransition).Name ?? "Slide up", "\uE8A7",
            click: () => AnimationPicker(AnimationPreviews.Pages, "Opening pages", "How pages and pop-ups appear. Highlight one to see it.",
                PageStyles, () => s.PageTransition, v => s.PageTransition = v));
        AddRow("Selected game", TileStyles.FirstOrDefault(t => t.Id == s.TileHighlight).Name ?? "Pulsing ring", "\uE7FC",
            click: () => AnimationPicker(AnimationPreviews.Tiles, "Selected game", "How the highlighted game or app on the home row stands out. Highlight one to see it.",
                TileStyles, () => s.TileHighlight, v => s.TileHighlight = v),
            subtitle: "Fifteen highlight animations: pulse, grow, bounce, lift, wobble, breathe, tilt, glow, shake…");
        AddRow("Punch-in when opening", OnOff(s.PunchIn), "\uE8E1",
            click: () => AnimationPicker(AnimationPreviews.Punch, "Punch-in when opening", "A game or app is pressed in and punches forward as you open it. Highlight one to see it.",
                new[] { ("on", "On"), ("off", "Off") }, () => s.PunchIn ? "on" : "off", v => s.PunchIn = v == "on"),
            subtitle: "A game or app is pressed in and punches forward as you open it");
        AddNote("Startup and closing animations are further down. Reduce motion (Accessibility) turns all of these off.");

        AddHeader("Screen saver");
        AddRow("Screen saver", MainWindow.Screensavers.FirstOrDefault(x => x.Id == s.Screensaver).Name ?? "Off", "\uE7F4", click: async () =>
        {
            // 10.5.0: a list to choose from (it stepped to the next one each press).
            var all = MainWindow.Screensavers;
            int pick = await Host.AskWithIconsAsync("Screen saver", "What shows when the home screen has been left alone. Preview it now, below, shows the one you choose.",
                all.Select(x => (x.Id == s.Screensaver ? Loc.T(x.Name) + "  \u2713" : x.Name, MainWindow.ScreensaverGlyph(x.Id))).ToArray());
            if (pick >= 0 && all[pick].Id != s.Screensaver) Toggle(() => s.Screensaver = all[pick].Id);
        });
        // 10.1.0: its own time while plugged in, on a PC with a battery (one row, as before, on a desktop).
        bool hasBattery = Battery.GetPercent() != null;
        static string Minutes(int m) => m == 1 ? "1 minute" : Loc.F("{0} minutes", m);
        AddRow(hasBattery ? "Start after, on battery" : "Start after", Minutes(s.ScreensaverMinutes), "\uE823", click: () =>
        {
            int[] minutes = { 1, 2, 5, 10, 15, 30 };
            Toggle(() => s.ScreensaverMinutes = minutes[(Array.IndexOf(minutes, s.ScreensaverMinutes) + 1) % minutes.Length]);
        });
        if (hasBattery)
            AddRow("Start after, plugged in", s.ScreensaverPluggedMinutes > 0 ? Minutes(s.ScreensaverPluggedMinutes) : "Same as on battery", "\uE945", click: () =>
            {
                int[] minutes = { 0, 1, 2, 5, 10, 15, 30, 60 };
                Toggle(() => s.ScreensaverPluggedMinutes = minutes[(Array.IndexOf(minutes, s.ScreensaverPluggedMinutes) + 1) % minutes.Length]);
            });
        if (s.Screensaver != "off")
            AddRow("Preview it now", glyph: "\uE768", click: () =>
            {
                // Shown over the home screen: go back there first. Any button ends it.
                Host.Pop(Host.RootScreen ?? this);
                Host.StartScreensaver();
            });
        AddNote("It appears when the home screen has been left alone, never over a game. The slideshow shows wide artwork and " +
                "the logo of games in your library; the cover wall shows their covers. Black screen shows nothing at all, for an OLED screen.");

        AddHeader("Starting and closing");
        AddRow("Startup chime and animation", OnOff(s.StartupIntro), "\uE7E8", click: () =>
            Toggle(() => s.StartupIntro = !s.StartupIntro));
        AddRow("Startup animation", MainWindow.BootAnimations.FirstOrDefault(b => b.Id == s.BootAnimation).Name ?? "Logo pop", "\uE768",
            click: ChooseBootAnimation);
        AddRow("Welcome message", OnOff(s.WelcomeMessage), "\uE8BD",
            click: () => Toggle(() => s.WelcomeMessage = !s.WelcomeMessage),
            subtitle: $"\"{MainWindow.WelcomeLine(s)}\" slides out next to your profile picture at startup");
        if (s.WelcomeMessage)
            AddRow("Your own boot message", s.BootMessage.Trim().Length > 0 ? s.BootMessage.Trim() : "The usual greeting", "\uE70F", click: async () =>
            {
                var typed = await Host.PromptAsync("Your own boot message",
                    "Shown instead of the usual greeting. Put {name} where your name goes and {greeting} for \"Good morning\" and the like. Leave it empty for the usual one.",
                    s.BootMessage, "Save");
                if (typed == null) return;
                Toggle(() => s.BootMessage = typed.Trim().Length > 80 ? typed.Trim()[..80] : typed.Trim());
            }, subtitle: "For example: Ready to play, {name}?");
        AddRow("Shimmer while pictures load", OnOff(s.LoadingSkeletons), "\uE9F5", click: () => Toggle(() => s.LoadingSkeletons = !s.LoadingSkeletons),
            subtitle: "A soft sheen sweeps across covers and store pictures that are still on their way, instead of an empty tile");
        AddRow("Open where you left off", OnOff(s.ResumeSpot), "\uE7A7", click: () => Toggle(() => s.ResumeSpot = !s.ResumeSpot),
            subtitle: "The same Home tab, highlighted game and page as when SquareDeck was closed");
        if (s.WelcomeMessage) AddRow("Show the welcome message now", glyph: "\uE768", click: () => { if (Host.RootScreen is { } root) Host.Pop(root); Host.ShowWelcome(); },
            subtitle: "Goes back to the home screen and plays it");
        AddRow("Boot video", s.BootVideo.Length > 0 ? Path.GetFileName(s.BootVideo) : "Built-in animation", "\uE714", click: ChooseBootVideo);
        AddRow("Closing animation on Exit SquareDeck", OnOff(s.ExitAnimation), "\uE8FC", click: () =>
            Toggle(() => s.ExitAnimation = !s.ExitAnimation));
        AddRow("Closing animation style", MainWindow.ExitStyles.FirstOrDefault(x => x.Id == s.ExitStyle).Name ?? "Logo goodbye", "\uE8FC",
            click: ChooseExitStyle);
        // 10.7.0
        AddRow("Sleep animation", MainWindow.SleepAnimations.FirstOrDefault(x => x.Id == s.SleepAnimation).Name ?? "Old TV switch-off", "\uE708",
            click: ChooseSleepAnimation, subtitle: "Plays before the device sleeps or hibernates from SquareDeck's power menu");
        AddRow("Restart and shut down animation", MainWindow.PowerAnimations.FirstOrDefault(x => x.Id == s.PowerAnimation).Name ?? "Blend into Windows", "\uE777",
            click: async () => { if (await Host.ChoosePowerAnimationAsync()) Rebuild(); }, subtitle: "Plays first, then turns into Windows' own screen");
        AddRow("Lock animation", OnOff(s.LockAnimation), "\uE72E", click: () =>
        {
            Toggle(() => s.LockAnimation = !s.LockAnimation);
            if (s.LockAnimation) _ = Host.PreviewLockAnimationAsync();
        }, subtitle: "Your lock screen picture comes down over SquareDeck, then the PC locks");

        AddHeader("Covers and companion");
        AddFeature("coverstyle");
        AddFeature("coverdim");
        AddFeature("covereffect");
        AddFeature("tilt");
        if (Labs.On("tilt")) BuildTiltOptions();
        AddFeature("dust");
        AddFeature("companion");
        if (Labs.On("companion")) { AddFeature("updatecompanion"); AddFeature("companionplay"); } // 9.0.20: the playground
    }

    /// <summary>"Customize the hero artwork": its switch and, while it's on, a small Home as it looks now and every choice.</summary>
    private void AddHeroLook(Settings s)
    {
        if (!s.HeroBackgrounds) return;
        AddRow("Customize the hero artwork", OnOff(s.HeroCustom), "\uE771", click: () => Toggle(() => s.HeroCustom = !s.HeroCustom),
            subtitle: "Its shape, size, place, edge fades, corners, blur and strength, in place of the UI style's own look");
        if (!s.HeroCustom) return;
        var (height, blur, strength) = Host.HeroLookNow();
        Rows.Children.Add(HeroLook.Preview(s, height, blur, strength));

        void One(string title, string glyph, (string Id, string Name)[] list, string now, Action<string> set, string? about = null) =>
            AddRow(title, HeroLook.NameOf(list, now), glyph, subtitle: about,
                click: () => Pick(title, list.Select(x => (x.Id, (x.Id == now ? "\u2713 " : "") + Loc.T(x.Name), "")).ToArray(), set));

        One("Artwork shape", "\uE799", HeroLook.Shapes.Select(x => (x.Id, x.Name)).ToArray(), s.HeroShape, id => s.HeroShape = id, "Its aspect ratio. Most hero pictures are 3:1 banners, so the other shapes cut off some of the sides");
        One("Artwork size", "\uE740", HeroLook.Sizes, s.HeroSize.ToString(), id => s.HeroSize = int.Parse(id));
        One("Artwork position", "\uE7C2", HeroLook.Spots.Select(x => (x.Id, x.Name)).ToArray(), s.HeroSpot, id => s.HeroSpot = id);
        if (s.HeroShape != "banner")
            One("Part of the picture to keep", "\uE7A8", HeroLook.Parts, s.HeroPart, id => s.HeroPart = id);
        One("Edges that fade", "\uE8B2", HeroLook.Fades, s.HeroFade, id => s.HeroFade = id, "The artwork melts into the background, or your wallpaper, at these edges");
        if (s.HeroFade != "none")
            One("Fade length", "\uE7EA", HeroLook.FadeSizes, s.HeroFadeSize.ToString(), id => s.HeroFadeSize = int.Parse(id));
        One("Artwork corners", "\uE71A", HeroLook.Corners, s.HeroCorners.ToString(), id => s.HeroCorners = int.Parse(id), s.HeroFade is "all" or "round" ? "Hidden by the fade while every edge fades" : null);
        One("Artwork blur", "\uE727", HeroLook.Blurs, s.HeroSoftness.ToString(), id => s.HeroSoftness = int.Parse(id));
        One("Artwork strength", "\uE706", HeroLook.Strengths, s.HeroStrength.ToString(), id => s.HeroStrength = int.Parse(id), "How clearly it shows. Lower lets more of the background through");
        AddRow("Start over", null, "\uE72C", click: () => Toggle(() =>
        {
            var fresh = new Settings();
            (s.HeroShape, s.HeroSize, s.HeroSpot, s.HeroPart, s.HeroFade) = (fresh.HeroShape, fresh.HeroSize, fresh.HeroSpot, fresh.HeroPart, fresh.HeroFade);
            (s.HeroFadeSize, s.HeroCorners, s.HeroSoftness, s.HeroStrength) = (fresh.HeroFadeSize, fresh.HeroCorners, fresh.HeroSoftness, fresh.HeroStrength);
        }), subtitle: "Every choice above back to how it started");
        AddNote("Some Home layouts add shading of their own over the artwork so the game's name and buttons stay easy to read, and the Katana layout doesn't show it.");
    }
}
