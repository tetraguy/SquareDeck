using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;
using System.Windows.Threading;
using SquareDeck.Services;

namespace SquareDeck;

/// <summary>
/// 10.7.0: the sleep animation. Going to sleep (or hibernating) from SquareDeck plays the chosen animation first, ending
/// on a black screen, then the device sleeps; waking takes the black away. Chosen in Settings > Look and feel >
/// Starting and closing.
///
/// The hardware power button: Windows puts the device to sleep itself and only tells apps on PCs with classic sleep
/// (S3), giving them about two seconds, so a short version plays there. On handhelds with Modern Standby (the ROG
/// Ally among them) Windows turns the screen off before any app is told, so nothing can be drawn first.
/// </summary>
public partial class MainWindow
{
    public static readonly (string Id, string Name, string About)[] SleepAnimations =
    {
        ("off", "Off", "The screen just turns off"),
        ("fade", "Fade to black", "A slow fade"),
        ("crt", "Old TV switch-off", "The picture folds into a bright line, then a dot"),
        ("iris", "Closing circle", "A circle closes in on the middle of the screen"),
        ("lids", "Sleepy eyes", "The screen blinks slowly, then closes"),
        ("blinds", "Blinds", "Bars close down the screen one after another"),
        ("zzz", "Drifting off", "A moon and floating Zs as the screen dims"),
    };

    private Grid? _sleepCover;
    private bool _sleepStarting;
    private DispatcherTimer? _sleepCoverLimit;

    /// <summary>
    /// Sleep (or hibernate) from SquareDeck: the animation when SquareDeck is what's on the screen, then the device
    /// sleeps. With adaptive hibernation on and the battery nearly empty, a sleep becomes a hibernate.
    /// </summary>
    public async Task SleepAsync(bool hibernate = false)
    {
        if (_sleepStarting) return;
        _sleepStarting = true;
        try
        {
            await StopRecordingAsync(); // saved before the device sleeps
            if (!hibernate && AdaptiveHibernate.HibernateNow(Settings)) hibernate = true;
            if (Settings.SleepAnimation != "off" && IsActive && WindowState != WindowState.Minimized)
                await PlaySleepAnimationAsync(Settings.SleepAnimation, quick: false);
            bool deep = hibernate;
            // Off the UI thread: the call only comes back once the device has woken.
            // It comes back once the device has woken (straight away on some handhelds, whose screen then turns off a
            // moment later), and a little after that the black left by the animation goes.
            _ = Task.Run(() => { if (deep) Power.Hibernate(); else Power.Sleep(); })
                .ContinueWith(_ => Dispatcher.BeginInvoke(async () => { await Task.Delay(1500); EndSleepCover(); }));
            // If it never slept (Windows refused), the black clears by itself.
            LimitSleepCover();
        }
        finally { _sleepStarting = false; }
    }

    private bool _sleepHooked;

    /// <summary>Listens for Windows going to sleep by itself and waking (once, at startup).</summary>
    private void HookSleepAnimation()
    {
        if (_sleepHooked) return;
        _sleepHooked = true;
        try { Microsoft.Win32.SystemEvents.PowerModeChanged += OnSleepPowerMode; } catch (Exception) { return; }
        HookWakeDrawing();
        Closed += (_, _) => { try { Microsoft.Win32.SystemEvents.PowerModeChanged -= OnSleepPowerMode; } catch (Exception) { } };
    }

    private void OnSleepPowerMode(object? sender, Microsoft.Win32.PowerModeChangedEventArgs e)
    {
        if (e.Mode == Microsoft.Win32.PowerModes.Suspend)
        {
            Dispatcher.BeginInvoke(PutVideoAwayForSleep);
            Dispatcher.BeginInvoke(() => { _ = StopRecordingAsync(); });
            if (Settings.SleepAnimation == "off" || _sleepCover != null || _sleepStarting) return;
            // Windows waits (about two seconds at most) for this to return before it sleeps: long enough for the
            // short animation to be seen. Only on PCs with classic sleep; Modern Standby never comes here.
            if (!Dispatcher.CheckAccess())
            {
                Dispatcher.BeginInvoke(SleepAnimationOnSuspend);
                System.Threading.Thread.Sleep(850);
                return;
            }
            // Told on the window's own thread: it has to keep drawing meanwhile. (Waiting here held the animation back
            // until the device woke, and it then played over the screen.)
            SleepAnimationOnSuspend();
            if (_sleepCover == null) return;
            try
            {
                var frame = new DispatcherFrame();
                var done = new DispatcherTimer(DispatcherPriority.Send) { Interval = TimeSpan.FromMilliseconds(850) };
                done.Tick += (_, _) => { done.Stop(); frame.Continue = false; };
                done.Start();
                Dispatcher.PushFrame(frame);
            }
            catch (InvalidOperationException) { }
        }
        else if (e.Mode == Microsoft.Win32.PowerModes.Resume) Dispatcher.BeginInvoke(() => { OnWoke(); if (!_lockCovering) EndSleepCover(); }); // locked: when it's unlocked
    }

    private void LimitSleepCover(double seconds = 12)
    {
        if (_sleepCover == null) return;
        _sleepCoverLimit?.Stop();
        _sleepCoverLimit = new DispatcherTimer { Interval = TimeSpan.FromSeconds(seconds) };
        _sleepCoverLimit.Tick += (_, _) => EndSleepCover();
        _sleepCoverLimit.Start();
    }

    /// <summary>The device woke (or the screen came back on): the black left by the sleep animation fades away.</summary>
    private void EndSleepCover()
    {
        _sleepCoverLimit?.Stop();
        _sleepCoverLimit = null;
        if (_powerLeaving) { _powerLeaving = false; UpdateMenuMusic(); }
        if (_sleepCover is not { } cover) return;
        _sleepCover = null;
        _lockCovering = false;
        // Gone for certain shortly after, even if the fade isn't played (Windows stops drawing behind its lock screen).
        var sure = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(900) };
        sure.Tick += (_, _) => { sure.Stop(); IntroLayer.Children.Remove(cover); };
        sure.Start();
        var fade = new DoubleAnimation(1, 0, TimeSpan.FromMilliseconds(350));
        fade.Completed += (_, _) => IntroLayer.Children.Remove(cover);
        cover.BeginAnimation(OpacityProperty, fade);
    }

    /// <summary>Windows is about to sleep on its own (the power button, the lid, the idle timer) on a PC with classic sleep: a short version.</summary>
    private void SleepAnimationOnSuspend()
    {
        if (_sleepStarting || _sleepCover != null || Settings.SleepAnimation == "off" || !IsActive) return;
        _ = PlaySleepAnimationAsync(Settings.SleepAnimation, quick: true);
        LimitSleepCover(); // gone on waking (the time asleep counts), even if the wake itself isn't heard
    }

    /// <summary>Settings: shows the animation, then brings the screen back.</summary>
    public async Task PreviewSleepAnimationAsync(string id)
    {
        if (id == "off" || _sleepCover != null) return;
        await PlaySleepAnimationAsync(id, quick: false);
        await Task.Delay(450);
        EndSleepCover();
    }

    /// <summary>Plays one animation over everything, ending on black. <paramref name="quick"/>: in under a second.</summary>
    private async Task PlaySleepAnimationAsync(string id, bool quick)
    {
        if (_sleepCover != null) return;
        double w = RootGrid.ActualWidth > 0 ? RootGrid.ActualWidth : 1280, h = RootGrid.ActualHeight > 0 ? RootGrid.ActualHeight : 720;
        var cover = new Grid { ClipToBounds = true };
        var black = new Rectangle { Fill = Brushes.Black, Opacity = 0 };
        _sleepCover = cover;
        IntroLayer.Children.Add(cover);
        if (Perf.Active || Theme.ReduceMotion || SleepAnimations.All(a => a.Id != id)) id = "fade";
        double speed = quick ? 0.55 : 1.0;
        int Ms(double ms) => (int)(ms * speed);
        DoubleAnimation To(double from, double to, double ms, double delay = 0, IEasingFunction? ease = null) =>
            new(from, to, TimeSpan.FromMilliseconds(Ms(ms))) { BeginTime = TimeSpan.FromMilliseconds(Ms(delay)), EasingFunction = ease };
        var easeIn = new CubicEase { EasingMode = EasingMode.EaseIn };
        var easeOut = new CubicEase { EasingMode = EasingMode.EaseOut };
        int total;

        switch (id)
        {
            case "crt":
            {
                // The picture is squeezed to a line by black from above and below, the line pulls in to a dot, the dot goes out.
                var top = new Rectangle { Fill = Brushes.Black, VerticalAlignment = VerticalAlignment.Top, Height = 0 };
                var bottom = new Rectangle { Fill = Brushes.Black, VerticalAlignment = VerticalAlignment.Bottom, Height = 0 };
                var line = new Rectangle
                {
                    Fill = Brushes.White, Height = 4, VerticalAlignment = VerticalAlignment.Center, Opacity = 0,
                    RenderTransformOrigin = new Point(0.5, 0.5), RenderTransform = new ScaleTransform(1, 1),
                    Effect = new System.Windows.Media.Effects.DropShadowEffect { Color = Colors.White, BlurRadius = 24, ShadowDepth = 0, Opacity = 0.9 }
                };
                cover.Children.Add(top);
                cover.Children.Add(bottom);
                cover.Children.Add(black);
                cover.Children.Add(line);
                top.BeginAnimation(HeightProperty, To(0, h / 2 - 2, 300, 0, easeIn));
                bottom.BeginAnimation(HeightProperty, To(0, h / 2 - 2, 300, 0, easeIn));
                black.BeginAnimation(OpacityProperty, To(0, 1, 60, 300));          // behind the line once the picture is gone
                ((ScaleTransform)line.RenderTransform).BeginAnimation(ScaleTransform.ScaleXProperty, To(1, 0.006, 280, 340, easeIn));
                var seq = new DoubleAnimationUsingKeyFrames { Duration = TimeSpan.FromMilliseconds(Ms(920)) };
                seq.KeyFrames.Add(new DiscreteDoubleKeyFrame(0, KeyTime.FromTimeSpan(TimeSpan.Zero)));
                seq.KeyFrames.Add(new LinearDoubleKeyFrame(0, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(Ms(140)))));
                seq.KeyFrames.Add(new LinearDoubleKeyFrame(1, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(Ms(300)))));
                seq.KeyFrames.Add(new LinearDoubleKeyFrame(1, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(Ms(660)))));
                seq.KeyFrames.Add(new LinearDoubleKeyFrame(0, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(Ms(920)))));
                line.BeginAnimation(OpacityProperty, seq);
                total = Ms(940);
                break;
            }
            case "iris":
            {
                // Black everywhere but a circle, which closes on the middle.
                double far = Math.Sqrt(w * w + h * h) / 2 + 4;
                var hole = new EllipseGeometry(new Point(w / 2, h / 2), far, far);
                var shape = new System.Windows.Shapes.Path
                {
                    Fill = Brushes.Black,
                    Data = new CombinedGeometry(GeometryCombineMode.Exclude, new RectangleGeometry(new Rect(-2, -2, w + 4, h + 4)), hole)
                };
                cover.Children.Add(shape);
                cover.Children.Add(black);
                hole.BeginAnimation(EllipseGeometry.RadiusXProperty, To(far, 0, 760, 0, easeIn));
                hole.BeginAnimation(EllipseGeometry.RadiusYProperty, To(far, 0, 760, 0, easeIn));
                black.BeginAnimation(OpacityProperty, To(0, 1, 40, 760));
                total = Ms(820);
                break;
            }
            case "lids":
            {
                // Two blinks, each lower than the last, then closed.
                var top = new Rectangle { Fill = Brushes.Black, VerticalAlignment = VerticalAlignment.Top, Height = 0 };
                var bottom = new Rectangle { Fill = Brushes.Black, VerticalAlignment = VerticalAlignment.Bottom, Height = 0 };
                cover.Children.Add(top);
                cover.Children.Add(bottom);
                cover.Children.Add(black);
                DoubleAnimationUsingKeyFrames Blink()
                {
                    var a = new DoubleAnimationUsingKeyFrames { Duration = TimeSpan.FromMilliseconds(Ms(1300)) };
                    void At(double ms, double share) => a.KeyFrames.Add(new EasingDoubleKeyFrame(h * share, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(Ms(ms))), new SineEase { EasingMode = EasingMode.EaseInOut }));
                    At(0, 0); At(260, 0.34); At(480, 0.08); At(800, 0.44); At(980, 0.2); At(1300, 0.51);
                    return a;
                }
                top.BeginAnimation(HeightProperty, Blink());
                bottom.BeginAnimation(HeightProperty, Blink());
                black.BeginAnimation(OpacityProperty, To(0, 1, 40, 1290));
                total = Ms(1340);
                break;
            }
            case "blinds":
            {
                const int bars = 9;
                double each = h / bars;
                for (int i = 0; i < bars; i++)
                {
                    var bar = new Rectangle
                    {
                        Fill = Brushes.Black, Height = each + 1, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, i * each, 0, 0),
                        RenderTransformOrigin = new Point(0.5, 0), RenderTransform = new ScaleTransform(1, 0)
                    };
                    cover.Children.Add(bar);
                    ((ScaleTransform)bar.RenderTransform).BeginAnimation(ScaleTransform.ScaleYProperty, To(0, 1, 360, i * 55, easeOut));
                }
                cover.Children.Add(black);
                black.BeginAnimation(OpacityProperty, To(0, 1, 40, 360 + bars * 55));
                total = Ms(420 + bars * 55);
                break;
            }
            case "zzz":
            {
                cover.Children.Add(black);
                black.BeginAnimation(OpacityProperty, To(0, 1, 1250, 0, easeIn));
                var moon = new TextBlock
                {
                    Text = "\uE708", FontFamily = new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets"), FontSize = 96, Foreground = Brushes.White, Opacity = 0,
                    HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center
                };
                cover.Children.Add(moon);
                var glow = new DoubleAnimationUsingKeyFrames { Duration = TimeSpan.FromMilliseconds(Ms(1500)) };
                glow.KeyFrames.Add(new LinearDoubleKeyFrame(0, KeyTime.FromTimeSpan(TimeSpan.Zero)));
                glow.KeyFrames.Add(new LinearDoubleKeyFrame(0.95, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(Ms(450)))));
                glow.KeyFrames.Add(new LinearDoubleKeyFrame(0.95, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(Ms(1100)))));
                glow.KeyFrames.Add(new LinearDoubleKeyFrame(0, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(Ms(1500)))));
                moon.BeginAnimation(OpacityProperty, glow);
                for (int i = 0; i < 3; i++)
                {
                    var move = new TranslateTransform(70 + i * 34, -30 - i * 26);
                    var z = new TextBlock
                    {
                        Text = "Z", FontSize = 30 + i * 12, FontWeight = FontWeights.Bold, Foreground = Brushes.White, Opacity = 0,
                        HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, RenderTransform = move
                    };
                    cover.Children.Add(z);
                    var show = new DoubleAnimationUsingKeyFrames { Duration = TimeSpan.FromMilliseconds(Ms(1500)) };
                    show.KeyFrames.Add(new LinearDoubleKeyFrame(0, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(Ms(250 + i * 220)))));
                    show.KeyFrames.Add(new LinearDoubleKeyFrame(0.9, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(Ms(500 + i * 220)))));
                    show.KeyFrames.Add(new LinearDoubleKeyFrame(0, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(Ms(1500)))));
                    z.BeginAnimation(OpacityProperty, show);
                    move.BeginAnimation(TranslateTransform.YProperty, To(-30 - i * 26, -70 - i * 34, 1250, 250 + i * 220, easeOut));
                }
                total = Ms(1540);
                break;
            }
            default: // fade
                cover.Children.Add(black);
                black.BeginAnimation(OpacityProperty, To(0, 1, 700));
                total = Ms(740);
                break;
        }
        await Task.Delay(total);
        // Whatever the animation, it ends as plain black (nothing left moving while the device sleeps).
        if (ReferenceEquals(_sleepCover, cover))
        {
            cover.Children.Clear();
            cover.Background = Brushes.Black;
        }
    }
}
