using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Microsoft.Win32;
using SquareDeck.Services;
using Windows.Devices.Radios;

namespace SquareDeck.Screens;

/// <summary>Color of the selection ring and the highlighted game's title.</summary>
public sealed class AccentScreen : GridScreen
{
    public AccentScreen() : base("Highlight color")
    {
        AddTile(GlyphBox(120, 120, "\uE777"), "Default", 120, () => Pick(""));

        // Highlight effects: the ring in your own colors, moving.
        var effects = new System.Windows.Media.LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(1, 1) };
        foreach (var (hex, at) in new[] { ("#FF2BD6", 0.0), ("#7A2BFF", 0.5), ("#22D3EE", 1.0) })
            effects.GradientStops.Add(new System.Windows.Media.GradientStop((System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString(hex), at));
        var effectsTile = new Border
        {
            Width = 120, Height = 120, BorderThickness = new Thickness(6), BorderBrush = effects, CornerRadius = new CornerRadius(14),
            Child = Ui.Glyph("\uE945", 40, "FgBrush")
        };
        ((TextBlock)effectsTile.Child).HorizontalAlignment = HorizontalAlignment.Center;
        ((TextBlock)effectsTile.Child).VerticalAlignment = VerticalAlignment.Center;
        AddTile(effectsTile, HighlightEffects.Active ? "Effects (on)" : "Effects\u2026", 120, () => Host.Push(new HighlightEffectsScreen()));

        // Whatever accent color is set in Windows' own Personalization settings.
        var system = Theme.SystemAccent();
        var windows = new Border
        {
            Width = 120, Height = 120, BorderThickness = new Thickness(1),
            Background = system is System.Windows.Media.Color c ? new System.Windows.Media.SolidColorBrush(c) : null,
            Child = Ui.Glyph("\uE770", 40, "BgBrush")
        };
        windows.SetResourceReference(Border.BorderBrushProperty, "SubtleBrush");
        ((TextBlock)windows.Child).HorizontalAlignment = HorizontalAlignment.Center;
        ((TextBlock)windows.Child).VerticalAlignment = VerticalAlignment.Center;
        AddTile(windows, "Follow Windows", 120, () => Pick("system"));

        foreach (var (name, hex) in Theme.AccentChoices)
        {
            Theme.TryParseColor(hex, out var color);
            var swatch = new Border
            {
                Width = 120,
                Height = 120,
                Background = new System.Windows.Media.SolidColorBrush(color),
                BorderThickness = new Thickness(1)
            };
            swatch.SetResourceReference(Border.BorderBrushProperty, "SubtleBrush");
            AddTile(swatch, name, 120, () => Pick(hex));
        }

        // A rainbow tile for "any color you like".
        var rainbow = new System.Windows.Media.LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(1, 1) };
        var stops = new[] { "#FF3B30", "#FF9500", "#FFCC00", "#34C759", "#00C7BE", "#007AFF", "#AF52DE" };
        for (int i = 0; i < stops.Length; i++)
            rainbow.GradientStops.Add(new System.Windows.Media.GradientStop(
                (System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString(stops[i]), i / 6.0));
        AddTile(new Border { Width = 120, Height = 120, Background = rainbow }, "Custom\u2026", 120, Custom);
    }

    private void Pick(string hex)
    {
        Host.Settings.AccentColor = hex;
        Host.Settings.Save();
        Theme.Apply(Host.Settings);
        Host.Pop(this);
    }

    private void Custom()
    {
        // Start the picker on the color in use now.
        var start = (Application.Current.Resources["AccentBrush"] as System.Windows.Media.SolidColorBrush)?.Color
                    ?? System.Windows.Media.Color.FromRgb(0x20, 0xE0, 0xD0);
        Host.Push(new ColorPickerScreen(start, Pick)); // Pick closes this page, and the picker with it
    }
}

/// <summary>
/// Highlight effects: the selection ring drawn in your own colors, still or moving (spin, flow, stripes, shimmer,
/// comet, color cycle, breathe, heartbeat, neon flicker), with speed and glow.
/// </summary>
public sealed class HighlightEffectsScreen : ListScreen
{
    public HighlightEffectsScreen() : base("Highlight effects") { }

    private static System.Windows.Media.Color Accent =>
        (Application.Current.Resources["AccentBrush"] as System.Windows.Media.SolidColorBrush)?.Color ?? System.Windows.Media.Color.FromRgb(0x20, 0xE0, 0xD0);

    protected override void Build()
    {
        var s = Host.Settings;
        string effect = HighlightEffects.Effect;
        AddPreview(effect);

        AddRow("Effect", HighlightEffects.All.FirstOrDefault(e => e.Id == effect).Name ?? "None", "\uE945",
            click: () => Host.Push(new HighlightChoiceScreen("Effect", HighlightEffects.All, effect, id => { s.HighlightEffect = id; Apply(); })),
            subtitle: HighlightEffects.All.FirstOrDefault(e => e.Id == effect).About);
        if (effect.Length == 0)
        {
            AddNote("Choose an effect to draw the highlight in your own colors, standing still or moving.");
            return;
        }

        AddHeader("Colors");
        string palette = HighlightEffects.PaletteId;
        var sets = HighlightEffects.Palettes.Select(p => (p.Id, p.Name, p.Id == "accent" ? "Shades of the highlight color, so it follows the color you pick" : string.Join("  ", p.Colors))).ToArray();
        AddRow("Color set", palette.Length == 0 ? "Your own" : HighlightEffects.Palettes.FirstOrDefault(p => p.Id == palette).Name ?? "Highlight color", "\uE790",
            click: () => Host.Push(new HighlightChoiceScreen("Color set", sets, palette, id => { s.HighlightColors = "palette:" + id; Apply(); })),
            subtitle: "A ready-made set. Changing any color below makes it your own");
        var hexes = HighlightEffects.Hexes(Accent);
        for (int i = 0; i < hexes.Count; i++)
        {
            int index = i;
            AddRow($"Color {i + 1}", hexes[i], icon: Swatch(hexes[i]), click: () => EditColor(hexes, index));
        }
        if (hexes.Count < 8)
            AddRow("Add a color", null, "\uE710", click: () => { hexes.Add(hexes[^1]); EditColor(hexes, hexes.Count - 1); });
        if (hexes.Count > 2)
            AddRow("Remove the last color", null, "\uE738", click: () => { hexes.RemoveAt(hexes.Count - 1); Save(hexes); });
        AddRow("Reverse the colors", null, "\uE8AB", click: () => { hexes.Reverse(); Save(hexes); });

        AddHeader("Movement and glow");
        AddRow("Speed", HighlightEffects.Speeds.First(x => x.Id == HighlightEffects.Speed).Name, "\uEC4A",
            click: () => _ = PickAsync("Speed", HighlightEffects.Speeds, v => s.HighlightSpeed = v));
        AddRow("Glow", HighlightEffects.Glows.First(x => x.Id == HighlightEffects.Glow).Name, "\uE706",
            click: () => _ = PickAsync("Glow", HighlightEffects.Glows, v => s.HighlightGlow = v),
            subtitle: "A soft light around the highlight, in its first color");
        AddNote(Theme.ReduceMotion || Perf.Active
            ? "Reduce motion or Performance mode is on, so the colors are shown standing still."
            : "Shown on the highlighted game on Home and on every highlighted row and button. A high-contrast theme uses its own highlight instead.");
    }

    /// <summary>A sample ring with the effect, its glow and the word Preview.</summary>
    private void AddPreview(string effect)
    {
        var ring = new Border
        {
            Width = 520, Height = 110, CornerRadius = new CornerRadius(16), BorderThickness = new Thickness(5), Margin = new Thickness(0, 6, 0, 18),
            HorizontalAlignment = HorizontalAlignment.Center,
            BorderBrush = effect.Length > 0 ? HighlightEffects.Build(effect, Accent) : new System.Windows.Media.SolidColorBrush(Accent),
            Child = Ui.Text("Preview", 22, "FgBrush", bold: true)
        };
        ((TextBlock)ring.Child).HorizontalAlignment = HorizontalAlignment.Center;
        ((TextBlock)ring.Child).VerticalAlignment = VerticalAlignment.Center;
        if (HighlightEffects.GlowFor(Accent) is (true, var glow)) ring.Effect = glow;
        else ring.SetResourceReference(UIElement.EffectProperty, "RingGlow");
        Rows.Children.Add(ring);
    }

    private static Image Swatch(string hex)
    {
        Theme.TryParseColor(hex, out var color);
        var drawing = new System.Windows.Media.GeometryDrawing(new System.Windows.Media.SolidColorBrush(color),
            new System.Windows.Media.Pen(System.Windows.Media.Brushes.White, 1.5), new System.Windows.Media.RectangleGeometry(new Rect(0, 0, 28, 28), 7, 7));
        return new Image { Source = new System.Windows.Media.DrawingImage(drawing), Width = 28, Height = 28 };
    }

    private void EditColor(List<string> hexes, int index)
    {
        Theme.TryParseColor(hexes[index], out var start);
        ColorPickerScreen? picker = null;
        picker = new ColorPickerScreen(start, hex =>
        {
            hexes[index] = hex;
            if (picker != null) Host.Pop(picker);
            Save(hexes);
        });
        Host.Push(picker);
    }

    private void Save(List<string> hexes)
    {
        Host.Settings.HighlightColors = string.Join(",", hexes);
        Apply();
    }

    private async Task PickAsync(string title, (string Id, string Name)[] options, Action<string> set)
    {
        int choice = await Host.AskAsync(title, null, options.Select(o => o.Name).ToArray());
        if (choice < 0) return;
        set(options[choice].Id);
        Apply();
    }

    private void Apply()
    {
        var s = Host.Settings;
        s.Save();
        HighlightEffects.Load(s);
        UiStyles.ApplyResources();
        UiStyles.RefreshRing(gradient: true);
        Rebuild();
    }
}

/// <summary>A list to choose one thing from, each with a line about it; choosing goes back.</summary>
public sealed class HighlightChoiceScreen : ListScreen
{
    private readonly (string Id, string Name, string About)[] _items;
    private readonly string _current;
    private readonly Action<string> _chosen;

    public HighlightChoiceScreen(string title, (string Id, string Name, string About)[] items, string current, Action<string> chosen) : base(title)
    {
        _items = items; _current = current; _chosen = chosen;
    }

    protected override void Build()
    {
        foreach (var (id, name, about) in _items)
            AddRow(name, id == _current ? "In use" : null, id == _current ? "\uE73E" : "", subtitle: about, click: () =>
            {
                Host.Pop(this);
                _chosen(id);
            });
    }
}

public sealed class AvatarScreen : GridScreen
{
    public AvatarScreen() : base("Profile picture")
    {
        // Your own first: a picture from this PC, your Windows account's (when it has one), or your Steam avatar.
        AddTile(GlyphBox(104, 104, "\uE8B9"), "Choose image…", 104, Browse);
        if (WindowsPicture.Find() is string windows && ImageLoader.FromFile(windows, 240) is { } account)
        {
            var face = new System.Windows.Shapes.Ellipse
            {
                Width = 104, Height = 104,
                Fill = new System.Windows.Media.ImageBrush(account) { Stretch = System.Windows.Media.Stretch.UniformToFill }
            };
            AddTile(face, "Windows picture", 104, () => Import(windows));
        }
        if (MainWindow.FindSteamAvatarFile() is string steam && ImageLoader.FromFile(steam, 240) is { } picture)
        {
            var face = new System.Windows.Shapes.Ellipse
            {
                Width = 104, Height = 104,
                Fill = new System.Windows.Media.ImageBrush(picture) { Stretch = System.Windows.Media.Stretch.UniformToFill }
            };
            AddTile(face, "Steam avatar", 104, () => Import(steam));
        }
        // 9.4.1: the animated pictures first among the built-in ones.
        {
            var heading = Ui.Text("Animated", 18, "FgBrush", bold: true);
            heading.Margin = new Thickness(4, 14, 0, 10);
            Body.Children.Add(heading);
            var row = new WrapPanel();
            Body.Children.Add(row);
            for (int i = 0; i < AnimatedAvatars.All.Length; i++)
            {
                string setting = "anim:" + i;
                AddTile(AnimatedAvatars.Build(i, 104), AnimatedAvatars.All[i].Name, 104, () => Pick(setting), into: row);
            }
        }
        // Then the built-in pictures, a row per group.
        foreach (var (group, from, count) in Avatars.Groups)
        {
            var heading = Ui.Text(group, 18, "FgBrush", bold: true);
            heading.Margin = new Thickness(4, 14, 0, 10);
            Body.Children.Add(heading);
            var row = new WrapPanel();
            Body.Children.Add(row);
            for (int i = from; i < from + count && i < Avatars.Presets.Length; i++)
            {
                string setting = "preset:" + i;
                var tile = AddTile(Avatars.Build(setting, 104), null, 104, () => Pick(setting), into: row);
            }
        }

    }

    private WrapPanel? _shapes;

    public override void OnShown()
    {
        base.OnShown();
        // The shape on Home, right under your own pictures.
        var heading = Ui.Text("Shape on Home", 18, "FgBrush", bold: true);
        heading.Margin = new Thickness(4, 14, 0, 10);
        _shapes = new WrapPanel();
        int at = Body.Children.IndexOf(Tiles) + 1;
        Body.Children.Insert(at, heading);
        Body.Children.Insert(at + 1, _shapes);
        FillShapes();
    }

    /// <summary>Your picture in each shape, the one in use marked.</summary>
    private void FillShapes(string? focus = null)
    {
        _shapes!.Children.Clear();
        var s = Host.Settings;
        foreach (var (id, name, _) in AvatarShapes.All)
        {
            string shape = id;
            var face = AvatarShapes.Build(s.Avatar, 76, shape);
            face.HorizontalAlignment = HorizontalAlignment.Center;
            face.Margin = new Thickness(0, 6, 0, 0);
            var tile = AddTile(face, (s.AvatarShape == shape ? "\u2713 " : "") + Loc.T(name), 120, () =>
            {
                s.AvatarShape = shape;
                s.Save();
                Host.ApplyAvatar();
                FillShapes(focus: shape);
            }, into: _shapes);
            if (shape == focus) FocusLater(tile);
        }
    }

    /// <summary>Copies a picture into the launcher's folder and uses it.</summary>
    private void Import(string file)
    {
        try
        {
            Directory.CreateDirectory(Settings.DataDir);
            foreach (var old in Directory.EnumerateFiles(Settings.DataDir, "avatar_*"))
            {
                try { File.Delete(old); } catch (IOException) { }
            }
            var dest = Path.Combine(Settings.DataDir, "avatar_" + DateTime.Now.Ticks + Path.GetExtension(file));
            File.Copy(file, dest, overwrite: true);
            Pick(dest);
        }
        catch (Exception ex)
        {
            _ = Host.AskAsync("Couldn't use that image", ex.Message, "OK");
        }
    }

    private void Pick(string setting)
    {
        Host.Settings.Avatar = setting;
        Host.Settings.Save();
        Host.ApplyAvatar();
        Host.Pop(this);
    }

    private async void Browse()
    {
        var picked = await Host.PickFileAsync("Choose a profile picture", new[] { ".png", ".jpg", ".jpeg", ".bmp", ".gif" });
        if (picked == null) return;
        try
        {
            Directory.CreateDirectory(Settings.DataDir);
            // New file name each time so the old picture is never served from a cache.
            foreach (var old in Directory.EnumerateFiles(Settings.DataDir, "avatar_*"))
            {
                try { File.Delete(old); } catch (IOException) { }
            }
            var dest = Path.Combine(Settings.DataDir,
                "avatar_" + DateTime.Now.Ticks + Path.GetExtension(picked));
            File.Copy(picked, dest, overwrite: true);
            Pick(dest);
        }
        catch (Exception ex)
        {
            _ = Host.AskAsync("Couldn't use that image", ex.Message, "OK");
        }
    }
}
