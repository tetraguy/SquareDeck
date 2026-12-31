using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using SquareDeck.Services;

namespace SquareDeck;

/// <summary>
/// The "Your game screenshots" screen saver: the pictures you've taken in games (Game Bar's Captures folder and
/// Steam's F12 screenshots), one after another in a random order with a slow push-in, each with its game's name.
/// With no screenshots yet, the game artwork slideshow plays instead.
/// </summary>
public partial class MainWindow
{
    private static readonly string[] SaverPictureTypes = { ".png", ".jpg", ".jpeg", ".bmp" };

    /// <summary>Every screenshot found, with the game it's of ("" when the file doesn't say). Newest 600.</summary>
    private List<(string Path, string Game)> FindSaverScreenshots()
    {
        var found = new List<(FileInfo File, string Game)>();
        try
        {
            string folder = SquareDeck.Screens.CapturesScreen.Folder;
            if (Directory.Exists(folder))
                foreach (var f in new DirectoryInfo(folder).EnumerateFiles("*", new EnumerationOptions { RecurseSubdirectories = true, IgnoreInaccessible = true, MaxRecursionDepth = 3 }).Take(4000))
                    if (SaverPictureTypes.Contains(f.Extension, StringComparer.OrdinalIgnoreCase) && f.Length > 20_000)
                        found.Add((f, SquareDeck.Screens.CapturesScreen.GameOf(f.Name)));
        }
        catch (Exception) { }
        try
        {
            if (SteamLibrary.FindSteamPath() is { } steam && Directory.Exists(Path.Combine(steam, "userdata")))
                foreach (var account in Directory.EnumerateDirectories(Path.Combine(steam, "userdata")))
                {
                    var remote = Path.Combine(account, "760", "remote");
                    if (!Directory.Exists(remote)) continue;
                    foreach (var app in Directory.EnumerateDirectories(remote))
                    {
                        var shots = Path.Combine(app, "screenshots");
                        if (!Directory.Exists(shots)) continue;
                        string game = int.TryParse(Path.GetFileName(app), out int id) ? AllGames.FirstOrDefault(g => g.IsSteam && g.AppId == id)?.Name ?? "" : "";
                        // Only the pictures themselves (the "thumbnails" folder beside them is left out).
                        foreach (var f in new DirectoryInfo(shots).EnumerateFiles())
                            if (SaverPictureTypes.Contains(f.Extension, StringComparer.OrdinalIgnoreCase)) found.Add((f, game));
                    }
                }
        }
        catch (Exception) { }
        return found.GroupBy(x => x.File.FullName, StringComparer.OrdinalIgnoreCase).Select(g => g.First())
            .OrderByDescending(x => x.File.LastWriteTimeUtc).Take(600).Select(x => (x.File.FullName, x.Game)).ToList();
    }

    private void BuildScreenshotSaver(Grid root, CancellationToken ct)
    {
        Image Layer()
        {
            var image = new Image { Stretch = Stretch.UniformToFill, Opacity = 0, RenderTransformOrigin = new Point(0.5, 0.5), RenderTransform = new ScaleTransform(1, 1) };
            root.Children.Add(image);
            return image;
        }
        var first = Layer();
        var second = Layer();
        var shade = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(0, 1) };
        shade.GradientStops.Add(new GradientStop(Color.FromArgb(0x30, 0, 0, 0), 0));
        shade.GradientStops.Add(new GradientStop(Color.FromArgb(0x00, 0, 0, 0), 0.5));
        shade.GradientStops.Add(new GradientStop(Color.FromArgb(0xA0, 0, 0, 0), 1));
        root.Children.Add(new System.Windows.Shapes.Rectangle { Fill = shade });
        var name = new TextBlock { FontSize = 34, FontWeight = FontWeights.SemiBold, Foreground = Brushes.White, TextTrimming = TextTrimming.CharacterEllipsis, MaxWidth = 900 };
        var when = new TextBlock { FontSize = 18, Foreground = Brushes.White, Opacity = 0.8, Margin = new Thickness(2, 2, 0, 0) };
        var caption = new StackPanel
        {
            HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(64, 0, 0, 60), Opacity = 0,
            Effect = new System.Windows.Media.Effects.DropShadowEffect { BlurRadius = 18, ShadowDepth = 0, Opacity = 0.8 }
        };
        caption.Children.Add(name);
        caption.Children.Add(when);
        root.Children.Add(caption);
        _ = RunScreenshotSaverAsync(root, first, second, caption, name, when, ct);
    }

    private async Task RunScreenshotSaverAsync(Grid root, Image first, Image second, StackPanel caption, TextBlock name, TextBlock when, CancellationToken ct)
    {
        try
        {
            var shots = await Task.Run(FindSaverScreenshots, ct);
            if (ct.IsCancellationRequested) return;
            if (shots.Count == 0)
            {
                // Nothing captured yet: the game artwork slideshow instead.
                root.Children.Clear();
                BuildHeroSaver(root, ct);
                return;
            }
            shots = shots.OrderBy(_ => Random.Shared.Next()).ToList();
            int index = 0, misses = 0;
            bool useFirst = true;
            var fade = TimeSpan.FromMilliseconds(Theme.ReduceMotion ? 1 : 1400);
            while (!ct.IsCancellationRequested)
            {
                if (misses > Math.Min(shots.Count, 25)) { root.Children.Clear(); BuildHeroSaver(root, ct); return; }
                var shot = shots[index++ % shots.Count];
                var (picture, taken) = await Task.Run(() =>
                {
                    try { return (File.Exists(shot.Path) ? ImageLoader.FromFile(shot.Path, 1920) : null, File.GetLastWriteTime(shot.Path)); }
                    catch (Exception) { return ((ImageSource?)null, DateTime.MinValue); }
                }, ct);
                if (ct.IsCancellationRequested) return;
                if (picture == null) { misses++; continue; }
                misses = 0;

                var incoming = useFirst ? first : second;
                var outgoing = useFirst ? second : first;
                useFirst = !useFirst;
                incoming.Source = picture;
                incoming.BeginAnimation(OpacityProperty, new DoubleAnimation(1, fade));
                outgoing.BeginAnimation(OpacityProperty, new DoubleAnimation(0, fade));
                if (!Theme.ReduceMotion && incoming.RenderTransform is ScaleTransform zoom)
                {
                    var drift = new DoubleAnimation(1, 1.07, TimeSpan.FromSeconds(12));
                    zoom.BeginAnimation(ScaleTransform.ScaleXProperty, drift);
                    zoom.BeginAnimation(ScaleTransform.ScaleYProperty, drift);
                }
                caption.BeginAnimation(OpacityProperty, null);
                caption.Opacity = 0;
                name.Text = shot.Game;
                name.Visibility = shot.Game.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
                when.Text = taken > DateTime.MinValue ? taken.ToString("MMMM d, yyyy") : "";
                caption.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, fade) { BeginTime = TimeSpan.FromMilliseconds(Theme.ReduceMotion ? 0 : 700) });

                await Task.Delay(TimeSpan.FromSeconds(10), ct);
            }
        }
        catch (OperationCanceledException) { }
        catch (Exception)
        {
            if (!ct.IsCancellationRequested) BuildGradientSaver(root);
        }
    }
}
