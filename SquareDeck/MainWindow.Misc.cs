using System.Collections.ObjectModel;
using System.IO;
using System.Net.Http;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using SquareDeck.Screens;
using SquareDeck.Services;

namespace SquareDeck;

// MainWindow, continued: the rest: clock, look, connections and other small parts (split out of MainWindow.xaml.cs in 9.2.7; same class).
public partial class MainWindow
{
    // ================================================================ misc

    /// <summary>Battery of the connected controller ("Full", "Low", "Wired"…), or null if there is none.</summary>
    public string? ControllerBattery => _gamepad.GetBattery();

    /// <summary>Re-applies settings that change what the home screen shows.</summary>
    public void ApplySettings()
    {
        Dispatcher.BeginInvoke(new Action(FitButtonRow), System.Windows.Threading.DispatcherPriority.Loaded); // buttons may have been shown or hidden
        _clockTimer.Interval = TimeSpan.FromSeconds(Settings.ClockSeconds ? 1 : 5);
        UpdateClock();
        _gamepad.SummonCombo = Settings.SummonCombo;
        try { Screens.PerfOverlay.Apply(Settings); } catch (Exception ex) { CrashLog.Write("Performance overlay", ex); }
        Motion.ButtonAnimations = Settings.ButtonAnimations;
        Motion.ButtonStyle = Settings.ButtonAnimationStyle;
        Motion.PageStyle = Settings.PageTransition;
        Motion.TileStyle = Settings.TileHighlight;
        Motion.PunchIn = Settings.PunchIn;
        TouchKeyboard.UseWindows = Settings.TouchKeyboard == "windows";
        ApplySummonKey();
        Hints.SetStyle(Settings.GlyphStyle);
        Hints.SetLook(Settings.GlyphLook);
        RefreshHomeButtons();
        ApplyAspect();
        UpdateMenuMusic();
        if (Theme.ReduceMotion) Motion.StopPulse(RingOf(GameList.SelectedItem));
        else Motion.StartPulse(RingOf(GameList.SelectedItem));
        if (GameList.SelectedItem != null)
            Motion.GrowTile(GameList.ItemContainerGenerator.ContainerFromItem(GameList.SelectedItem) as UIElement, true);
        _ = ApplyGameAccentAsync((GameList.SelectedItem as Game)?.Actual);
        if (!Settings.AnimatedCovers && _animatedGame != null)
        {
            _animatedGame.AnimatedCover = null;
            _animatedGame = null;
        }
        ApplyHeroLook(); // its shape, place and fades
        if (Settings.HeroBackgrounds) _ = ShowHeroAsync((GameList.SelectedItem as Game)?.Actual);
        else ClearHero();
        RefreshUiArt(); // 10.8.1: the layouts with artwork behind everything follow the same switch
        ApplyView(); // the "Continue playing" tile may have been switched on or off
    }

    /// <summary>For pages that changed something about a game (rating, status, notes).</summary>
    public void LibraryEdited() => NotifyLibraryChanged();

    /// <summary>Re-applies everything on the Themes page: colors, tile corners, sounds and wallpaper.</summary>
    public void ApplyLook()
    {
        Theme.Apply(Settings);
        UiSound.Configure(Settings);
        UpdateHomeRing(); // the ring brush follows the new highlight color
        ApplyWallpaper();
        ApplyUiStyle();
        ApplyGameLogos(); // a UI layout may show logos by default (9.1.14)
        UpdateMenuMusic();
        // Open pages take on the new wallpaper or artwork straight away (their colors and font follow on their own).
        foreach (var screen in _screens) screen.RefreshBackdrop();
    }

    private void ApplyWallpaper()
    {
        var brush = Theme.WallpaperBrush(Settings.Wallpaper) ?? UiStyles.Backdrop(UiStyles.Current);
        Theme.CurrentWallpaper = brush; // pages show the same wallpaper behind them
        WallpaperLayer.Fill = brush;
        // Blur (Settings > wallpaper), with the edges pushed off screen so they don't go soft. None in Performance mode.
        int blur = Perf.Active ? 0 : Math.Clamp(Settings.WallpaperBlur, 0, 100);
        WallpaperLayer.Effect = blur > 0 ? new System.Windows.Media.Effects.BlurEffect { Radius = blur, RenderingBias = System.Windows.Media.Effects.RenderingBias.Performance } : null;
        WallpaperLayer.Margin = new Thickness(-blur);
        WallpaperLayer.Visibility = WallpaperScrim.Visibility = brush == null ? Visibility.Collapsed : Visibility.Visible;
        if (_dynamicVideo != null) ApplyDynamicBackground(); // a moving background takes the wallpaper's place
    }

    public void SetButtonMap(string map)
    {
        if (!Hints.IsValidMap(map)) return;
        Settings.ButtonMap = map;
        Settings.Save();
        Hints.Map = map;
        ApplyHintLabels();
    }

    private void ApplyHintLabels()
    {
        Hints.NotifyChanged();
        UpdateHomeHints();
    }

    // ---------------------------------------------------------------- animated covers

    private async Task ShowAnimatedCoverAsync(Game? game)
    {
        if (!Settings.AnimatedCovers || Theme.ReduceMotion || Perf.Active || game == null || !game.IsGame || game.HasAnimatedCover) return;
        try
        {
            var path = await Task.Run(async () =>
            {
                using var client = new SteamGridDbClient(Settings.SteamGridDbApiKey);
                return await client.GetAnimatedCoverAsync(game, CancellationToken.None);
            });
            // Only if the highlight is still on this game.
            if (path == null || !ReferenceEquals(GameList.SelectedItem, game) || !Settings.AnimatedCovers) return;
            _animatedGame = game;
            game.AnimatedCover = new Uri(path);
        }
        catch (Exception)
        {
            // None available or offline: the still cover stays.
        }
    }

    private void Animated_SourceChanged(object? sender, System.Windows.Data.DataTransferEventArgs e)
    {
        if (sender is not MediaElement media) return;
        try
        {
            if (media.Source != null) media.Play();
            else media.Close();
        }
        catch (Exception) { }
    }

    private void Animated_Ended(object sender, RoutedEventArgs e)
    {
        if (sender is not MediaElement media) return;
        try
        {
            media.Position = TimeSpan.Zero; // loop
            media.Play();
        }
        catch (Exception) { }
    }

    private void Animated_Failed(object? sender, ExceptionRoutedEventArgs e)
    {
        // This PC can't play the clip (missing video codec): quietly go back to the still cover.
        if (sender is MediaElement { DataContext: Game game }) game.AnimatedCover = null;
    }

    // ---------------------------------------------------------------- startup intro

    /// <summary>The logo: an outlined tile with a solid one tucked into its corner.</summary>
    private static Border BuildLogoMark(double size)
    {
        double k = size / 120;
        var mark = new Border
        {
            Width = size, Height = size, CornerRadius = new CornerRadius(16 * k), BorderThickness = new Thickness(9 * k),
            HorizontalAlignment = HorizontalAlignment.Center
        };
        mark.SetResourceReference(Border.BorderBrushProperty, "AccentBrush");
        var inner = new Border
        {
            Width = 46 * k, Height = 46 * k, CornerRadius = new CornerRadius(8 * k),
            HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Bottom,
            Margin = new Thickness(0, 0, 12 * k, 12 * k)
        };
        inner.SetResourceReference(Border.BackgroundProperty, "AccentBrush");
        mark.Child = inner;
        return mark;
    }

    /// <summary>The built-in startup animations, by the name saved in settings.</summary>
    public static readonly (string Id, string Name)[] BootAnimations = new (string Id, string Name)[]
    {
        ("deck", "Square deck"), ("tunnel", "Square tunnel"), ("forge", "Steel forge"), // the first is the usual one
        ("logo", "Logo pop"), ("tiles", "Falling tiles"), ("sweep", "Color sweep"), ("rings", "Ripples"),
        ("typed", "Typed name"), ("zoom", "Zoom through"),
        ("glitch", "Glitch"), ("assemble", "Pixel assemble"), ("neon", "Neon sign"), ("liquid", "Liquid fill"), ("orbit", "Orbit"),
        ("blinds", "Blinds"), ("burst", "Particle burst"), ("hologram", "Hologram scan"), ("flip", "Card flip"), ("aurora", "Aurora"),
        ("trace", "Light trace"), ("cube", "Cube spin"), ("combo", "Button combo"), ("tv", "Old TV"), ("stars", "Constellation"),
        // 10.1.0: a video (Intros\ArmouryCrateOriginal.mp4). Only offered where the file is: it's ASUS's own, so it
        // isn't in the public repo or the releases.
        ("armoury", "Armoury Crate Original"),
        ("random", "Surprise me")
    }.Where(b => b.Id != "armoury" || System.IO.File.Exists(ArmouryIntroPath)).ToArray();

    /// <summary>Plays the chosen startup animation now, so it can be seen from Settings.</summary>
    public void PreviewIntro()
    {
        if (IntroLayer.Children.Count == 0) PlayIntro();
    }

    /// <summary>A given startup animation, played now (the style builder), without changing the setting.</summary>
    public void PreviewIntro(string style)
    {
        if (IntroLayer.Children.Count > 0) return;
        string was = Settings.BootAnimation;
        Settings.BootAnimation = style;
        try { PlayIntro(); }
        finally { Settings.BootAnimation = was; }
    }

    /// <summary>10.6.3: how long a finished startup animation stays before Home shows.</summary>
    internal const int IntroHoldMs = 1000;

    /// <summary>A short animation and chime over the home screen while it loads.</summary>
    private void PlayIntro()
    {
        if (TryPlayBootVideo()) return; // the user's own video replaces the built-in animation
        // "Armoury Crate Original": the video, with its own sound (the chime alone with reduced motion; "Logo pop" where the file is missing).
        if (Settings.BootAnimation == "armoury" && !Theme.ReduceMotion && PlayIntroVideo(ArmouryIntroPath)) return;
        UiSound.Startup();
        HoldMusicForStartup(); // the menu music starts once the startup sound has finished
        if (Theme.ReduceMotion) return; // chime only

        var cover = BuildIntro(Settings.BootAnimation, out int total);
        IntroLayer.Children.Add(cover);

        // 10.6.3: the finished animation stays for a second before Home shows (it used to fade away while the last of it
        // was still playing, with Home already coming through).
        var fade = new System.Windows.Media.Animation.DoubleAnimation(1, 0, TimeSpan.FromMilliseconds(450)) { BeginTime = TimeSpan.FromMilliseconds(total + IntroHoldMs) };
        fade.Completed += (_, _) => IntroLayer.Children.Remove(cover);
        cover.BeginAnimation(OpacityProperty, fade);
    }

    /// <summary>
    /// A built-in startup animation, already playing, and how long it takes. It belongs to no window, so the startup
    /// animation's own window (BootShow.cs) can show it from another thread.
    /// </summary>
    internal static Grid BuildIntro(string style, out int total)
    {
        static System.Windows.Media.Animation.DoubleAnimation Anim(double from, double to, int ms, int delayMs = 0,
            System.Windows.Media.Animation.IEasingFunction? ease = null) =>
            new(from, to, TimeSpan.FromMilliseconds(ms)) { BeginTime = TimeSpan.FromMilliseconds(delayMs), EasingFunction = ease };
        var easeOut = new System.Windows.Media.Animation.CubicEase { EasingMode = System.Windows.Media.Animation.EasingMode.EaseOut };
        var bounce = new System.Windows.Media.Animation.BackEase { Amplitude = 0.5, EasingMode = System.Windows.Media.Animation.EasingMode.EaseOut };

        TextBlock Name(double size = 40)
        {
            var t = new TextBlock
            {
                Text = "SquareDeck", FontSize = size, FontWeight = FontWeights.SemiBold,
                Margin = new Thickness(0, 26, 0, 0), HorizontalAlignment = HorizontalAlignment.Center
            };
            t.SetResourceReference(TextBlock.ForegroundProperty, "FgBrush");
            return t;
        }

        var cover = new Grid { ClipToBounds = true };
        cover.SetResourceReference(Panel.BackgroundProperty, "BgBrush");
        var center = new StackPanel { HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };

        if (style == "random")
        {
            var choices = BootAnimations.Where(b => b.Id is not ("random" or "armoury")).ToArray();
            style = choices[Random.Shared.Next(choices.Length)].Id;
        }

        total = 1500; // when the cover starts to fade
        if (style == "armoury") style = "logo"; // its video isn't here (or motion is reduced)
        if (style == "look") style = "logo"; // "From the look" (6.12 to 6.14): the looks it belonged to are gone
        if (PlayMoreIntro(style, cover, center, ref total)) style = "";
        switch (style)
        {
            case "":
                break;
            case "tiles":
            {
                // Five tiles drop into a row, one after another, like the home screen assembling itself.
                var row = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center };
                for (int i = 0; i < 5; i++)
                {
                    var drop = new TranslateTransform(0, -260);
                    var tile = new Border
                    {
                        Width = 74, Height = 74, Margin = new Thickness(7), CornerRadius = new CornerRadius(8),
                        RenderTransform = drop, Opacity = 0
                    };
                    tile.SetResourceReference(Border.BackgroundProperty, i == 2 ? "AccentBrush" : "TileBrush");
                    row.Children.Add(tile);
                    drop.BeginAnimation(TranslateTransform.YProperty, Anim(-260, 0, 480, i * 110, bounce));
                    tile.BeginAnimation(OpacityProperty, Anim(0, 1, 200, i * 110));
                }
                var name = Name();
                name.Opacity = 0;
                name.BeginAnimation(OpacityProperty, Anim(0, 1, 380, 800));
                center.Children.Add(row);
                center.Children.Add(name);
                total = 1900;
                break;
            }
            case "sweep":
            {
                // A band of the highlight color wipes across the screen and leaves the name behind it.
                var move = new TranslateTransform(-1500, 0);
                var band = new Border { Width = 1500, HorizontalAlignment = HorizontalAlignment.Left, RenderTransform = move };
                band.SetResourceReference(Border.BackgroundProperty, "AccentBrush");
                cover.Children.Add(band);
                move.BeginAnimation(TranslateTransform.XProperty, Anim(-1500, 1400, 1000, 100,
                    new System.Windows.Media.Animation.CubicEase { EasingMode = System.Windows.Media.Animation.EasingMode.EaseInOut }));
                var mark = BuildLogoMark(120);
                var name = Name();
                mark.Opacity = name.Opacity = 0;
                mark.BeginAnimation(OpacityProperty, Anim(0, 1, 300, 620));
                name.BeginAnimation(OpacityProperty, Anim(0, 1, 300, 760));
                center.Children.Add(mark);
                center.Children.Add(name);
                total = 1800;
                break;
            }
            case "rings":
            {
                // Ripples spread out from the logo.
                for (int i = 0; i < 3; i++)
                {
                    var grow = new ScaleTransform(0.2, 0.2);
                    var ring = new System.Windows.Shapes.Ellipse
                    {
                        Width = 520, Height = 520, StrokeThickness = 5, Opacity = 0,
                        HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
                        RenderTransformOrigin = new Point(0.5, 0.5), RenderTransform = grow
                    };
                    ring.SetResourceReference(System.Windows.Shapes.Shape.StrokeProperty, "AccentBrush");
                    cover.Children.Add(ring);
                    var spread = Anim(0.2, 1.7, 1200, i * 260, easeOut);
                    grow.BeginAnimation(ScaleTransform.ScaleXProperty, spread);
                    grow.BeginAnimation(ScaleTransform.ScaleYProperty, spread);
                    ring.BeginAnimation(OpacityProperty, Anim(0.75, 0, 1200, i * 260));
                }
                var mark = BuildLogoMark(120);
                var name = Name();
                center.Opacity = 0;
                center.BeginAnimation(OpacityProperty, Anim(0, 1, 420, 150));
                center.Children.Add(mark);
                center.Children.Add(name);
                total = 1800;
                break;
            }
            case "typed":
            {
                // The name is typed out one letter at a time, with a blinking cursor.
                const string word = "SquareDeck";
                var name = Name(54);
                name.Margin = new Thickness(0);
                name.Text = "";
                name.FontFamily = new FontFamily("Consolas, Cascadia Mono, Courier New");
                name.Width = 400; // fixed, so the text doesn't slide sideways as it grows
                name.TextAlignment = TextAlignment.Left;
                center.Children.Add(name);
                int shown = 0;
                var typing = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(95) };
                typing.Tick += (_, _) =>
                {
                    shown++;
                    bool done = shown >= word.Length;
                    name.Text = word[..Math.Min(shown, word.Length)] + (done && shown % 6 >= 3 ? "" : "_");
                    if (shown > word.Length + 8) typing.Stop();
                };
                typing.Start();
                total = 1700;
                break;
            }
            case "zoom":
            {
                // The logo rushes toward the viewer and the home screen appears through it.
                var grow = new ScaleTransform(0.4, 0.4);
                var mark = BuildLogoMark(120);
                mark.RenderTransformOrigin = new Point(0.5, 0.5);
                mark.RenderTransform = grow;
                center.Children.Add(mark);
                var settle = Anim(0.4, 1, 450, 0, bounce);
                grow.BeginAnimation(ScaleTransform.ScaleXProperty, settle);
                grow.BeginAnimation(ScaleTransform.ScaleYProperty, settle);
                var rush = Anim(1, 16, 520, 950, new System.Windows.Media.Animation.CubicEase { EasingMode = System.Windows.Media.Animation.EasingMode.EaseIn });
                var later = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(950) };
                later.Tick += (_, _) =>
                {
                    later.Stop();
                    grow.BeginAnimation(ScaleTransform.ScaleXProperty, new System.Windows.Media.Animation.DoubleAnimation(1, 16, TimeSpan.FromMilliseconds(520)) { EasingFunction = rush.EasingFunction });
                    grow.BeginAnimation(ScaleTransform.ScaleYProperty, new System.Windows.Media.Animation.DoubleAnimation(1, 16, TimeSpan.FromMilliseconds(520)) { EasingFunction = rush.EasingFunction });
                };
                later.Start();
                total = 1100;
                break;
            }
            default:
            {
                // The logo pops in with a small bounce.
                var scale = new ScaleTransform(0.6, 0.6);
                center.RenderTransformOrigin = new Point(0.5, 0.5);
                center.RenderTransform = scale;
                center.Opacity = 0;
                center.Children.Add(BuildLogoMark(120));
                center.Children.Add(Name());
                var pop = Anim(0.6, 1, 520, 0, bounce);
                scale.BeginAnimation(ScaleTransform.ScaleXProperty, pop);
                scale.BeginAnimation(ScaleTransform.ScaleYProperty, pop);
                center.BeginAnimation(OpacityProperty, Anim(0, 1, 380));
                break;
            }
        }

        cover.Children.Add(center);
        return cover;
    }

    // ---------------------------------------------------------------- hero background

    private void ClearHero()
    {
        _heroCts?.Cancel();
        _heroKey = null;
        Theme.CurrentHero = null;
        Theme.CurrentHeroSoft = null;
        HeroImage.BeginAnimation(OpacityProperty,
            new System.Windows.Media.Animation.DoubleAnimation(0, TimeSpan.FromMilliseconds(250)));
    }

    /// <summary>Fades in blurred SteamGridDB artwork for the highlighted game.</summary>
    private async Task ShowHeroAsync(Game? game)
    {
        if (Settings.HeroBackgrounds && game is { IsApp: true }) { await ShowAppWashAsync(game); return; }
        if (!Settings.HeroBackgrounds || game == null || !game.IsGame)
        {
            ClearHero();
            return;
        }
        if (game.Key == _heroKey) return;

        _heroCts?.Cancel();
        var cts = _heroCts = new CancellationTokenSource();
        var ct = cts.Token;
        _heroKey = game.Key;

        ImageSource? image = null;
        ImageSource? soft = null, pageSoft = null;
        try
        {
            var style = UiStyles.Current;
            double blur = HeroLook.Blur(Settings, style.HeroBlur);
            (image, soft, pageSoft) = await Task.Run(async () =>
            {
                using var client = new SteamGridDbClient(Settings.SteamGridDbApiKey);
                var path = await client.GetHeroAsync(game, ct);
                // Blurred styles only need a small decode; styles that show it sharp need the full width.
                // Performance mode loads blurred styles' artwork tiny instead of blurring it.
                int width = blur < 10 ? 1600 : Perf.Active ? 64 : 480;
                var picture = path == null ? null : ImageLoader.FromFile(path, width);
                if (picture == null || Perf.Active) return (picture, (ImageSource?)null, (ImageSource?)null);
                // Blurred here, once, rather than live by the graphics card on every frame (see ImageLoader.Blurred).
                ImageSource? home = blur >= 10 ? ImageLoader.Blurred(picture, blur) : null;
                ImageSource? page = style.PageHero ? ImageLoader.Blurred(picture, style.Glass ? 50 : 36) : null;
                return (picture, home, page);
            }, ct);
        }
        catch (Exception)
        {
            // No artwork, offline, or the highlight moved on.
        }
        if (ct.IsCancellationRequested) return;

        if (image == null)
        {
            HeroImage.BeginAnimation(OpacityProperty,
                new System.Windows.Media.Animation.DoubleAnimation(0, TimeSpan.FromMilliseconds(250)));
            return;
        }
        HeroImage.Source = soft ?? image;
        _heroPreBlurred = soft != null;
        // Already blurred: no live blur on top (styles with only a slight blur keep the live one).
        HeroImage.Effect = soft != null ? null : HeroLook.Blur(Settings, UiStyles.Current.HeroBlur) > 0 && !Perf.Active ? HeroBlur : null;
        UpdateLayerCaches();
        Theme.CurrentHero = image;
        Theme.CurrentHeroSoft = pageSoft;
        HeroImage.BeginAnimation(OpacityProperty,
            new System.Windows.Media.Animation.DoubleAnimation(0, HeroLook.Strength(Settings, UiStyles.Current.HeroOpacity), TimeSpan.FromMilliseconds(450)));
        StartHeroZoom();
    }

    /// <summary>An app is highlighted: a gradient in its icon's colors behind Home, where a game's artwork would be.</summary>
    private async Task ShowAppWashAsync(Game app)
    {
        if (app.Key == _heroKey) return;
        _heroCts?.Cancel();
        var ct = (_heroCts = new CancellationTokenSource()).Token;
        var wash = await AppWashAsync(app);
        if (ct.IsCancellationRequested) return;
        if (wash == null) { ClearHero(); return; } // its icon isn't loaded yet
        _heroKey = app.Key;
        HeroImage.Source = wash;
        _heroPreBlurred = true;
        HeroImage.Effect = null;
        UpdateLayerCaches();
        Theme.CurrentHero = null;
        Theme.CurrentHeroSoft = null;
        HeroImage.BeginAnimation(OpacityProperty,
            new System.Windows.Media.Animation.DoubleAnimation(0, HeroLook.Strength(Settings, UiStyles.Current.HeroOpacity), TimeSpan.FromMilliseconds(450)));
    }

    /// <summary>The gradient for an app, from its icon. Null while it has none.</summary>
    private static async Task<ImageSource?> AppWashAsync(Game app) =>
        app.Cover is System.Windows.Media.Imaging.BitmapSource { IsFrozen: true } icon ? await Task.Run(() => ImageLoader.WashFrom(icon)) : null;

    private ScaleTransform? _heroZoom;

    /// <summary>
    /// 10.6.2: "Slowly zoom the hero background" (Settings > Looks and feel > Artwork, off to start with). Each time a
    /// game's artwork arrives behind Home it starts at its normal size and drifts in by a tenth over 24 seconds, then
    /// rests there, the way Steam Big Picture does. The zoom is on the layer that holds the artwork (clipped by the
    /// window), so it adds to the tilt parallax, which moves the picture itself. Off, or in performance mode: no zoom.
    /// </summary>
    internal void StartHeroZoom()
    {
        StartUiArtZoom(); // the Home layouts' own artwork (it used to be left out, so the setting did nothing there)
        if (_heroHost == null) return;
        if (!Settings.HeroZoom || Perf.Active)
        {
            if (_heroZoom == null) return;
            _heroZoom.BeginAnimation(ScaleTransform.ScaleXProperty, null);
            _heroZoom.BeginAnimation(ScaleTransform.ScaleYProperty, null);
            _heroZoom.ScaleX = _heroZoom.ScaleY = 1;
            return;
        }
        if (_heroZoom == null)
        {
            _heroZoom = new ScaleTransform(1, 1);
            _heroHost.RenderTransformOrigin = new Point(0.5, 0.5);
            _heroHost.RenderTransform = _heroZoom;
        }
        var drift = new System.Windows.Media.Animation.DoubleAnimation(1.0, 1.10, TimeSpan.FromSeconds(24))
        {
            EasingFunction = new System.Windows.Media.Animation.SineEase { EasingMode = System.Windows.Media.Animation.EasingMode.EaseOut }
        };
        System.Windows.Media.Animation.Timeline.SetDesiredFrameRate(drift, 30); // a slow drift doesn't need more
        _heroZoom.BeginAnimation(ScaleTransform.ScaleXProperty, drift);
        _heroZoom.BeginAnimation(ScaleTransform.ScaleYProperty, drift);
    }

    /// <summary>Your picture in the top bar, in the shape chosen for Home (the button is as wide as the shape).</summary>
    public void ApplyAvatar()
    {
        var face = AvatarShapes.Build(Settings.Avatar, 58, Settings.AvatarShape);
        AvatarButton.Width = Math.Max(48, face.Width) + 12;
        AvatarButton.Content = face;
    }

    private void ToggleFullscreen()
    {
        if (WindowStyle == WindowStyle.None)
        {
            WindowStyle = WindowStyle.SingleBorderWindow;
            ResizeMode = ResizeMode.CanResize;
            WindowState = WindowState.Normal;
        }
        else
        {
            WindowState = WindowState.Normal; // must leave Maximized before removing the border
            WindowStyle = WindowStyle.None;
            // No resize frame in full screen: with one, Windows keeps an invisible 8-pixel border inside the window,
            // which pushed the edges of the interface off screen.
            ResizeMode = ResizeMode.NoResize;
            WindowState = WindowState.Maximized;
        }
        UpdateWindowFrame();
    }

    private void UpdateClock()
    {
        string time = Settings.Clock24Hour
            ? (Settings.ClockSeconds ? "H:mm:ss" : "H:mm")
            : (Settings.ClockSeconds ? "h:mm:ss tt" : "h:mm tt");
        ClockText.Text = DateTime.Now.ToString((Settings.ClockDate ? "ddd, MMM d    " : "") + time);
        ClockText.Visibility = Settings.ShowClock ? Visibility.Visible : Visibility.Collapsed;

        // "Follow system": pick up a Windows light/dark switch without a restart.
        if (Settings.ThemeMode == "system" && Theme.SystemIsDark() != Theme.CurrentIsDark) Theme.Apply(Settings);

        CheckPerformancePower(); // "on battery only" follows the cable
        var battery = Battery.GetPercent();
        BatteryButton.Visibility = battery == null ? Visibility.Collapsed : Visibility.Visible;
        if (battery != null)
        {
            bool pluggedIn = Battery.IsPluggedIn();
            // While charging: about how long until it's full (or at the charge limit), beside the percentage.
            var charging = pluggedIn && Settings.ShowBatteryPercent ? Charging.Now(Settings.AllyChargeLimit) : null;
            string left = charging is { UntilFull: { } untilFull } ? Charging.Short(untilFull) : "";
            // The looks with the percentage in the icon don't say it again beside it.
            BatteryText.Text = BatteryFace.HasNumber(Settings.BatteryIcon) ? left : battery + "%" + (left.Length > 0 ? " \u00B7 " + left : "");
            ShowBatteryIcon(battery.Value, pluggedIn);
            CheckBattery(battery.Value, pluggedIn);
        }
        BatteryText.Visibility = Settings.ShowBatteryPercent && BatteryText.Text.Length > 0 ? Visibility.Visible : Visibility.Collapsed;

        // Only wireless controllers have a level worth showing.
        var pad = ControllerBattery;
        bool wireless = pad != null && pad != "Wired";
        PadPanel.Visibility = wireless ? Visibility.Visible : Visibility.Collapsed;
        if (wireless) PadText.Text = pad;
    }

    private ContentControl? _batteryFace;
    private (string Style, int Percent, bool Charging) _batteryShown;

    /// <summary>The battery in the look chosen in Settings: Windows' own glyph, or one that's drawn (BatteryFace).</summary>
    private void ShowBatteryIcon(int percent, bool charging)
    {
        string style = Settings.BatteryIcon;
        bool drawn = style != "classic" && BatteryFace.Styles.Any(s => s.Id == style);
        BatteryIcon.Visibility = drawn ? Visibility.Collapsed : Visibility.Visible;
        if (!drawn)
        {
            if (_batteryFace != null) { _batteryFace.Content = null; _batteryShown = default; }
            BatteryIcon.Text = Battery.Glyph(percent, charging); // shows the charging bolt
            return;
        }
        if (_batteryFace == null)
        {
            if (BatteryIcon.Parent is not Panel row) return;
            _batteryFace = new ContentControl { Focusable = false, VerticalAlignment = VerticalAlignment.Center };
            row.Children.Insert(row.Children.IndexOf(BatteryIcon) + 1, _batteryFace);
        }
        if (_batteryShown == (style, percent, charging)) return;
        _batteryShown = (style, percent, charging);
        _batteryFace.Content = BatteryFace.Build(style, percent, charging);
    }

    private static T? FindChild<T>(DependencyObject parent) where T : DependencyObject
    {
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(parent); i++)
        {
            var child = VisualTreeHelper.GetChild(parent, i);
            if (child is T match) return match;
            if (FindChild<T>(child) is { } nested) return nested;
        }
        return null;
    }
}
