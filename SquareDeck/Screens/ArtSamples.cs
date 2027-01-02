using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using SquareDeck.Services;

namespace SquareDeck.Screens;

/// <summary>
/// The pictures for Game art and Game art size: a little Home made of the games in your library, newest first, in the
/// shape and size of that choice, with the first one's artwork behind it. A game without art (or an empty library) gets
/// a plain colored tile.
/// </summary>
public static class ArtSamples
{
    private static readonly Dictionary<string, ImageSource?> Kept = new(); // art read for these pictures, by file kind, game
    private static readonly SemaphoreSlim Gate = new(3);

    private static readonly Color[] Plain =
    {
        Color.FromRgb(0x3B, 0x82, 0xF6), Color.FromRgb(0xE8, 0x45, 0x3C), Color.FromRgb(0x2E, 0xB8, 0x72), Color.FromRgb(0xF2, 0xA1, 0x00), Color.FromRgb(0x7B, 0x5B, 0xD6)
    };

    /// <summary>The shape Home has now: "tall", "wide" or "square".</summary>
    public static string ShapeNow => Game.Wide ? "wide" : Game.Portrait ? "tall" : "square";

    /// <param name="shape">"square", "tall", "wide", or "style" for the one this layout has by itself.</param>
    /// <param name="scale">1 for the standard size.</param>
    public static FrameworkElement Draw(string shape, double scale, double width = PreviewPickerScreen.W, double height = PreviewPickerScreen.H)
    {
        if (shape is not ("square" or "tall" or "wide"))
            shape = UiLayouts.TallByDefault ? "tall" : UiLayouts.WideByDefault ? "wide" : "square";
        var (w, h) = shape switch { "tall" => (54.0, 81.0), "wide" => (106.0, 50.0), _ => (66.0, 66.0) };
        w = Math.Round(w * scale);
        h = Math.Round(h * scale);
        double gap = Math.Max(7, Math.Round(8 * scale));

        var games = new List<Game>();
        try
        {
            if (Application.Current.MainWindow is MainWindow main)
                games = main.AllGames.Where(g => g.IsGame).OrderByDescending(g => g.Cover != null || g.PortraitCover != null || g.HeaderCover != null)
                    .ThenByDescending(g => g.RecentAt).Take(12).ToList();
        }
        catch (Exception) { }

        var scene = new Grid { Width = width, Height = height, ClipToBounds = true, IsHitTestVisible = false };
        if (games.Count > 0)
        {
            var behind = new Image { Stretch = Stretch.UniformToFill, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, Opacity = 0.55 };
            scene.Children.Add(behind);
            Show(games[0], "hero", image => behind.Source = image);
            // Into the page's own color towards the covers, so they stand out.
            var back = (Application.Current.Resources["BgBrush"] as SolidColorBrush)?.Color ?? Colors.Black;
            scene.Children.Add(new Border
            {
                Background = new LinearGradientBrush(new GradientStopCollection
                {
                    new(Color.FromArgb(0x30, back.R, back.G, back.B), 0), new(Color.FromArgb(0xB0, back.R, back.G, back.B), 0.6), new(Color.FromArgb(0xF4, back.R, back.G, back.B), 1)
                }, 90)
            });
        }

        const double Ring = 3, Space = 3;
        var row = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Left };
        int count = Math.Min(14, (int)Math.Ceiling(width / (w + gap)) + 1);
        for (int i = 0; i < count; i++)
        {
            var c = Plain[i % Plain.Length];
            var tile = new Border
            {
                Width = w, Height = h, CornerRadius = new CornerRadius(5),
                Background = new LinearGradientBrush(c, Color.FromRgb((byte)(c.R / 3), (byte)(c.G / 3), (byte)(c.B / 3)), 60)
            };
            if (games.Count > 0 && (i < games.Count || games.Count >= 5))
            {
                var game = games[i % games.Count];
                Show(game, shape, image =>
                {
                    var brush = new ImageBrush(image) { Stretch = Stretch.UniformToFill };
                    RenderOptions.SetBitmapScalingMode(brush, BitmapScalingMode.HighQuality);
                    tile.Background = brush;
                });
            }
            if (i == 0)
            {
                // The highlighted one, with the ring around it as on Home.
                var ring = new Border { Child = tile, BorderThickness = new Thickness(Ring), Padding = new Thickness(Space), CornerRadius = new CornerRadius(5 + Ring + Space), Margin = new Thickness(0, 0, gap - Space, 0) };
                ring.SetResourceReference(Border.BorderBrushProperty, "AccentBrush");
                row.Children.Add(ring);
            }
            else
            {
                tile.Margin = new Thickness(0, Ring + Space, gap, Ring + Space);
                tile.Opacity = 0.92;
                row.Children.Add(tile);
            }
        }

        var lines = new StackPanel { VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(14, 12, 0, 0) };
        lines.Children.Add(row);
        if (games.Count > 0 && h < height - 62)
        {
            var name = new TextBlock { Text = games[0].Name, FontSize = 12, FontWeight = FontWeights.SemiBold, Margin = new Thickness(Ring + Space, 4, 0, 0), MaxWidth = width - 40, TextTrimming = TextTrimming.CharacterEllipsis, HorizontalAlignment = HorizontalAlignment.Left };
            name.SetResourceReference(TextBlock.ForegroundProperty, "FgBrush");
            Loc.SetKeep(name, true);
            lines.Children.Add(name);
        }
        // On a canvas: the row runs off the right edge, as Home's does, instead of being squeezed.
        var middle = new Grid { Height = height };
        middle.Children.Add(lines);
        var free = new Canvas();
        free.Children.Add(middle);
        scene.Children.Add(free);
        return scene;
    }

    /// <summary>A game's art in a shape ("hero": its wide artwork, softened). Straight away when it's at hand, otherwise once it's read.</summary>
    private static async void Show(Game game, string kind, Action<ImageSource> use)
    {
        try
        {
            var ready = kind switch { "tall" => game.PortraitCover, "wide" => game.HeaderCover, "square" => game.Cover, _ => null };
            string key = kind + "|" + game.Key;
            if (ready == null && Kept.TryGetValue(key, out var kept)) ready = kept;
            if (ready != null) { use(ready); return; }
            // The art in another shape stands in meanwhile, cut to fit.
            var other = game.Cover ?? game.PortraitCover ?? game.HeaderCover;
            if (other != null && kind != "hero") use(other);
            if (kind == "square" || Kept.ContainsKey(key)) return; // looked for already: there is none
            string apiKey = (Application.Current.MainWindow as MainWindow)?.Settings.SteamGridDbApiKey ?? "";
            await Gate.WaitAsync();
            ImageSource? found;
            try
            {
                found = await Task.Run(async () =>
                {
                    using var client = new SteamGridDbClient(apiKey);
                    using var limit = new CancellationTokenSource(TimeSpan.FromSeconds(20));
                    var path = kind switch
                    {
                        "tall" => await client.GetPortraitAsync(game, limit.Token),
                        "wide" => await client.GetHeaderAsync(game, limit.Token),
                        _ => await client.GetHeroAsync(game, limit.Token)
                    };
                    var image = path == null ? null : ImageLoader.FromFile(path, kind == "hero" ? 480 : 320);
                    return kind == "hero" && image != null ? ImageLoader.Blurred(image, 14) ?? image : image;
                });
            }
            finally { Gate.Release(); }
            if (Kept.Count > 120) Kept.Clear();
            Kept[key] = found;
            if (found != null) use(found);
        }
        catch (Exception) { } // offline, or the art can't be read: what's there stays
    }
}
