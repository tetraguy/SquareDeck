using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;
using SquareDeck.Services;

namespace SquareDeck.Screens;

/// <summary>
/// 9.2.6: the top of a game's profile, drawn like the card at the top of the game's details page: its cover, its name
/// with "Game profile" over it, a line about what the profile does, and chips for what it changes, all over the game's
/// artwork softly blurred under the card color.
/// </summary>
public sealed partial class GameProfileScreen
{
    private Border? _card;
    private Grid? _cardArt;
    private Image? _cardArtImage;
    private WrapPanel? _chips;
    private bool _artAsked;

    /// <summary>The page's title: the game's name, with the controller icon, as on its details page.</summary>
    private static string TitleFor(Game game) => game.Name; // the whole name: it scrolls when too long

    private void AddProfileCard(GameProfile p)
    {
        _card ??= BuildCard();
        FillChips(p);
        Rows.Children.Add(_card);
        if (_artAsked) return;
        _artAsked = true;
        _ = LoadArtAsync();
        if (_game.IsGame) _ = ShowTitleLogoAsync(FindLogoAsync(), _game.Name);
    }

    /// <summary>The game's logo (the one you chose, or SteamGridDB's), or null when it has none.</summary>
    private Task<ImageSource?> FindLogoAsync()
    {
        var key = Host.Settings.SteamGridDbApiKey;
        return Task.Run(async () =>
        {
            using var client = new SteamGridDbClient(key);
            var path = await client.GetLogoAsync(_game, CancellationToken.None);
            return path == null ? null : (ImageSource?)ImageLoader.FromFile(path, 920);
        });
    }

    private Border BuildCard()
    {
        const double size = 132;
        double radius = GameCard.Round(10);
        var cover = new Border
        {
            Width = size, Height = size, CornerRadius = new CornerRadius(radius), ClipToBounds = true, VerticalAlignment = VerticalAlignment.Center,
            Effect = Perf.Active ? null : new DropShadowEffect { BlurRadius = 24, ShadowDepth = 5, Opacity = 0.5 }
        };
        cover.SetResourceReference(Border.BackgroundProperty, "S2Line");
        if (_game.Cover != null)
            cover.Child = new Image
            {
                Source = _game.Cover, Stretch = Stretch.UniformToFill,
                Clip = new RectangleGeometry(new Rect(0, 0, size, size), radius, radius)
            };
        else cover.Child = Ui.Glyph("\uE7FC", 44, "SubtleBrush");

        var kicker = Ui.Text("GAME PROFILE", 14, "AccentBrush");
        kicker.FontWeight = FontWeights.SemiBold;
        var name = Ui.Text(_game.Name, 30, "FgBrush");
        name.TextTrimming = TextTrimming.CharacterEllipsis;
        name.Margin = new Thickness(0, 4, 0, 0);
        var about = Ui.Text("Set once, used every time you play: these are switched on as the game starts and put back when it closes. "
                            + "Anything on “Don't change” is left alone.", 15, "SubtleBrush");
        about.TextWrapping = TextWrapping.Wrap;
        about.TextTrimming = TextTrimming.None;
        about.LineHeight = 21;
        about.Margin = new Thickness(0, 8, 0, 0);
        _chips = new WrapPanel { Margin = new Thickness(0, 12, 0, -6) };

        var text = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(24, 0, 0, 0) };
        text.Children.Add(kicker);
        text.Children.Add(name);
        text.Children.Add(about);
        text.Children.Add(_chips);

        var content = new Grid();
        content.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        content.ColumnDefinitions.Add(new ColumnDefinition());
        content.Children.Add(cover);
        Grid.SetColumn(text, 1);
        content.Children.Add(text);

        // The artwork behind, blurred, with the card color over it (heavier on the left, where the text is).
        _cardArtImage = new Image
        {
            Stretch = Stretch.UniformToFill, Margin = new Thickness(-48),
            Effect = Perf.Active ? null : new BlurEffect { Radius = 30, KernelType = KernelType.Gaussian }
        };
        RenderOptions.SetBitmapScalingMode(_cardArtImage, BitmapScalingMode.HighQuality);
        _cardArt = new Grid { Opacity = 0, IsHitTestVisible = false, CacheMode = new BitmapCache(0.6) };
        _cardArt.Children.Add(_cardArtImage);
        var c = Switch2Settings.Card;
        var wash = new LinearGradientBrush { StartPoint = new Point(0, 0.5), EndPoint = new Point(1, 0.5) };
        wash.GradientStops.Add(new GradientStop(Color.FromArgb(0xD0, c.R, c.G, c.B), 0));
        wash.GradientStops.Add(new GradientStop(Color.FromArgb(0xA0, c.R, c.G, c.B), 0.55));
        wash.GradientStops.Add(new GradientStop(Color.FromArgb(0x70, c.R, c.G, c.B), 1));
        _cardArt.Children.Add(new Border { Background = wash });

        var layers = new Grid();
        layers.SizeChanged += (_, e) => layers.Clip = new RectangleGeometry(new Rect(0, 0, e.NewSize.Width, e.NewSize.Height), 16, 16);
        layers.Children.Add(_cardArt);
        layers.Children.Add(new Border { Padding = new Thickness(24, 22, 24, 22), Child = content });

        var card = new Border
        {
            CornerRadius = new CornerRadius(16), BorderThickness = new Thickness(1), Margin = new Thickness(6, 10, 6, 14), Child = layers,
            Background = new SolidColorBrush(c)
        };
        card.SetResourceReference(Border.BorderBrushProperty, "S2Line");
        return card;
    }

    /// <summary>A chip for each thing the profile changes, or one saying it changes nothing yet.</summary>
    private void FillChips(GameProfile p)
    {
        if (_chips == null) return;
        _chips.Children.Clear();
        var set = new List<(string Glyph, string Text)>();
        if (p.Width > 0) set.Add(("\uE7F4", $"{p.Width} × {p.Height}"));
        if (p.RefreshRate > 0) set.Add(("\uE7F4", p.RefreshRate + " Hz"));
        if (p.Hdr is bool hdr) set.Add(("\uE706", hdr ? "HDR on" : "HDR off"));
        if (p.TdpWatts > 0) set.Add(("\uE83F", TdpControl.Clamp(p.TdpWatts) + " W"));
        if (p.TdpPluggedWatts > 0) set.Add(("\uEBB5", TdpControl.Clamp(p.TdpPluggedWatts) + " W plugged in"));
        if (p.CpuBoost is bool boost) set.Add(("\uE9F5", (p.CpuBoostPlugged ?? boost) != boost ? boost ? "CPU boost on battery" : "CPU boost plugged in" : boost ? "CPU boost on" : "CPU boost off"));
        else if (p.CpuBoostPlugged is bool charging) set.Add(("\uE9F5", charging ? "CPU boost on when plugged in" : "CPU boost off when plugged in"));
        if (p.PerformanceBoost is bool free) set.Add(("\uE945", free ? "Performance Boost on" : "Performance Boost off"));
        if (p.FrameGen is bool frames) set.Add(("\uE916", frames ? "Frame generation on" : "Frame generation off"));
        if (p.PowerPlanName != null) set.Add(("\uE945", p.PowerPlanName));
        if (p.AudioDeviceName != null) set.Add(("\uE767", p.AudioDeviceName));
        if (p.Lights != null) set.Add(("\uE781", "Own lights"));
        if (p.Eq != null) set.Add(("\uE9E9", "Own EQ"));
        if (p.FanCurve != null) set.Add(("\uE9CA", "Own fan curve"));
        if (set.Count == 0) set.Add(("\uE946", "Nothing changed yet: the game plays with your everyday settings"));
        foreach (var (glyph, label) in set.Take(8)) _chips.Children.Add(Chip(glyph, label));
        if (set.Count > 8) _chips.Children.Add(Chip("\uE712", $"+{set.Count - 8} more"));
    }

    private static Border Chip(string glyph, string text)
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal };
        var icon = Ui.Glyph(glyph, 14, "AccentBrush");
        icon.VerticalAlignment = VerticalAlignment.Center;
        icon.Margin = new Thickness(0, 0, 8, 0);
        row.Children.Add(icon);
        var label = Ui.Text(text, 15, "FgBrush");
        label.VerticalAlignment = VerticalAlignment.Center;
        row.Children.Add(label);
        var chip = new Border
        {
            CornerRadius = new CornerRadius(15), Padding = new Thickness(12, 5, 14, 6), Margin = new Thickness(0, 0, 8, 8), Child = row,
            Background = new SolidColorBrush(Color.FromArgb(0x55, 0, 0, 0))
        };
        return chip;
    }

    /// <summary>The game's hero artwork (as on its details page), or its cover when there's none.</summary>
    private async Task LoadArtAsync()
    {
        ImageSource? picture = null;
        if (_game.IsGame)
        {
            try
            {
                var key = Host.Settings.SteamGridDbApiKey;
                picture = await Task.Run(async () =>
                {
                    using var client = new SteamGridDbClient(key);
                    var path = await client.GetHeroAsync(_game, CancellationToken.None);
                    return path == null ? null : ImageLoader.FromFile(path, 640);
                });
            }
            catch (Exception) { }
        }
        picture ??= _game.Cover;
        if (picture == null || _cardArt == null || _cardArtImage == null) return;
        // Shrunk first, so the blur is smooth and cheap.
        if (picture is BitmapSource b && b.PixelWidth > 200)
        {
            try
            {
                double scale = 200.0 / b.PixelWidth;
                var small = new TransformedBitmap(b, new ScaleTransform(scale, scale));
                small.Freeze();
                picture = small;
            }
            catch (Exception) { }
        }
        _cardArtImage.Source = picture;
        if (!Theme.ReduceMotion)
            _cardArt.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(400)) { FillBehavior = FillBehavior.Stop });
        _cardArt.Opacity = 1;
    }
}
