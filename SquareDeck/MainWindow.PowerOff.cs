using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using SquareDeck.Services;

namespace SquareDeck;

/// <summary>
/// Restart, Shut down and Lock from SquareDeck's power menu: an animation plays first and ends looking like what Windows
/// shows next (black, with dots going around, or your lock screen picture), then the action runs. The picture stays
/// up until Windows takes over; if it never does (an app held the shutdown up and it was cancelled), it clears by itself.
/// With something else in front of SquareDeck the action runs straight away.
/// </summary>
public partial class MainWindow
{
    public static readonly (string Id, string Name, string About)[] PowerAnimations =
    {
        ("off", "Off", "Straight to Windows"),
        ("blend", "Blend into Windows", "The screen slowly turns black, like Windows' own"),
        ("fade", "Fade to black", "A slow fade"),
        ("crt", "Old TV switch-off", "The picture folds into a bright line, then a dot"),
        ("iris", "Closing circle", "A circle closes in on the middle of the screen"),
        ("blinds", "Blinds", "Bars close down the screen one after another"),
    };

    /// <summary>On from the start of one of these animations until the screen is back: buttons do nothing and the music fades.</summary>
    private bool _powerLeaving;

    private bool CanPlayPowerAnimation => IsActive && WindowState != WindowState.Minimized && _sleepCover == null;

    public async Task RestartOrShutDownAsync(bool restart)
    {
        if (_sleepStarting || _powerLeaving) return;
        await StopRecordingAsync(); // the video is saved first
        if (Settings.PowerAnimation != "off" && CanPlayPowerAnimation)
        {
            // Whatever goes wrong with the picture, the action itself still runs.
            try { await PlayPowerAnimationAsync(Settings.PowerAnimation, restart); }
            catch (Exception ex) { CrashLog.Write("Power animation", ex); }
            if (_sleepCover == null) _powerLeaving = false;
        }
        if (restart) Power.Restart(); else Power.ShutDown();
        LimitSleepCover(25);
    }

    public async Task LockAsync()
    {
        if (_sleepStarting || _powerLeaving) return;
        if (!Settings.LockAnimation || !CanPlayPowerAnimation) { Power.Lock(); return; }
        try { await PlayLockAnimationAsync(); }
        catch (Exception ex) { CrashLog.Write("Lock animation", ex); }
        if (_sleepCover == null) { Power.Lock(); return; }
        _lockCovering = true;
        _lockSeen = false;
        _lockedAt = DateTime.UtcNow;
        HookLock();
        Power.Lock();
        // The picture stays until you unlock. (It used to be taken away 2.5 seconds later, behind the lock screen, where
        // Windows doesn't draw SquareDeck: after unlocking, the last picture it had drawn was still on the screen.)
        await Task.Delay(6000);
        if (_lockCovering && !_lockSeen && IsActive) BackFromLock(); // it didn't lock (turned off by a policy, say)
    }

    private bool _lockCovering, _lockSeen, _lockHooked;
    private DateTime _lockedAt;

    /// <summary>Listens for the lock screen coming and going (once).</summary>
    private void HookLock()
    {
        if (_lockHooked) return;
        _lockHooked = true;
        Microsoft.Win32.SessionSwitchEventHandler heard = (_, e) =>
        {
            if (e.Reason == Microsoft.Win32.SessionSwitchReason.SessionLock) _lockSeen = true;
            else if (e.Reason == Microsoft.Win32.SessionSwitchReason.SessionUnlock) Dispatcher.BeginInvoke(() => { BackFromLock(); if (!_lockCovering) EndSleepCover(); DrawAfterWake("unlocked"); });
        };
        try
        {
            Microsoft.Win32.SystemEvents.SessionSwitch += heard;
            Closed += (_, _) => { try { Microsoft.Win32.SystemEvents.SessionSwitch -= heard; } catch (Exception) { } };
        }
        catch (Exception) { }
        // In case Windows doesn't say so: SquareDeck in front again means the same.
        Activated += (_, _) => { if (LockIsOver) BackFromLock(); };
    }

    /// <summary>The lock picture is still up, some time after locking: seen from SquareDeck itself, that's after the unlock.</summary>
    private bool LockIsOver => _lockCovering && DateTime.UtcNow - _lockedAt > TimeSpan.FromSeconds(1.5);

    /// <summary>Unlocked: the lock picture fades to where you were, and the whole window is drawn again.</summary>
    private async void BackFromLock()
    {
        if (!_lockCovering) return;
        _lockCovering = false;
        _lastInput = DateTime.UtcNow; // the time locked isn't idle time: no screen saver on the way in
        DrawAgain(fresh: true);
        EndSleepCover();
        // Windows can still be fading its lock screen out: again once that's over.
        await Task.Delay(500);
        DrawAgain(fresh: false);
        await Task.Delay(1000);
        DrawAgain(fresh: false);
    }

    [System.Runtime.InteropServices.DllImport("user32.dll")] private static extern bool InvalidateRect(IntPtr window, IntPtr area, bool erase);

    /// <summary>
    /// Has the whole window drawn and shown again, also when nothing in it changed. <paramref name="fresh"/>: on a new
    /// surface, since what Windows kept of the old one can be out of date after the lock screen.
    /// </summary>
    private void DrawAgain(bool fresh)
    {
        try
        {
            if (PresentationSource.FromVisual(this) is not System.Windows.Interop.HwndSource { CompositionTarget: { } target } source) return;
            if (fresh && !_gpuSaving)
            {
                target.RenderMode = System.Windows.Interop.RenderMode.SoftwareOnly;
                target.RenderMode = System.Windows.Interop.RenderMode.Default;
            }
            RootGrid.InvalidateVisual();
            InvalidateRect(source.Handle, IntPtr.Zero, false);
        }
        catch (Exception) { }
    }

    /// <summary>Settings: the list, then the chosen one is shown once. True when one was chosen.</summary>
    public async Task<bool> ChoosePowerAnimationAsync()
    {
        string now = Settings.PowerAnimation;
        int choice = await AskAsync("Restart and shut down animation",
            "Plays when you choose Restart or Shut down in SquareDeck, then Windows takes over. Picking one shows it once; nothing is restarted.",
            PowerAnimations.Select(a => (a.Id == now ? "\u2713  " : "") + a.Name + "  \u00B7  " + a.About).ToArray());
        if (choice < 0 || choice >= PowerAnimations.Length) return false;
        Settings.PowerAnimation = PowerAnimations[choice].Id;
        Settings.Save();
        if (Settings.PowerAnimation != "off") _ = PreviewAsync(() => PlayPowerAnimationAsync(Settings.PowerAnimation, restart: true));
        return true;
    }

    public Task PreviewLockAnimationAsync() => PreviewAsync(PlayLockAnimationAsync);

    private async Task PreviewAsync(Func<Task> play)
    {
        if (_sleepCover != null || _powerLeaving) return;
        try
        {
            await play();
            await Task.Delay(900);
        }
        catch (Exception ex) { CrashLog.Write("Power animation", ex); }
        finally { EndSleepCover(); }
    }

    private static DoubleAnimation Anim(double from, double to, double ms, double delay = 0, IEasingFunction? ease = null) =>
        new(from, to, TimeSpan.FromMilliseconds(ms)) { BeginTime = TimeSpan.FromMilliseconds(delay), EasingFunction = ease };

    private async Task PlayPowerAnimationAsync(string id, bool restart)
    {
        if (_sleepCover != null) return;
        _powerLeaving = true;
        UpdateMenuMusic(); // fades out along with the picture
        bool calm = Perf.Active || Theme.ReduceMotion;

        if (id != "blend")
        {
            await PlaySleepAnimationAsync(id, quick: false); // ends on black
        }
        else
        {
            _sleepCover = new Grid { ClipToBounds = true };
            IntroLayer.Children.Add(_sleepCover);
        }
        if (_sleepCover is not { } cover) return;

        // Black, as Windows' own "Restarting" and "Shutting down" screen.
        var color = new Rectangle { Fill = Brushes.Black, Opacity = 0 };
        cover.Children.Add(color);
        double turn = id == "blend" ? 1000 : 600;
        color.BeginAnimation(OpacityProperty, Anim(0, 1, turn, 0, new SineEase { EasingMode = EasingMode.EaseInOut }));

        var middle = new Grid { Width = 120, Height = 120, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        cover.Children.Add(middle);
        double at = turn * 0.45;

        // The option's own symbol first: Restart's turns once around, Shut down's swells and goes out.
        var spin = new RotateTransform();
        var size = new ScaleTransform(1, 1);
        var symbol = new TextBlock
        {
            Text = restart ? "\uE777" : "\uE7E8", FontFamily = Ui.IconFont, FontSize = 72, Foreground = Brushes.White, Opacity = 0,
            HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
            RenderTransformOrigin = new Point(0.5, 0.5), RenderTransform = new TransformGroup { Children = { size, spin } }
        };
        middle.Children.Add(symbol);
        var show = new DoubleAnimationUsingKeyFrames { BeginTime = TimeSpan.FromMilliseconds(at), Duration = TimeSpan.FromMilliseconds(1250) };
        show.KeyFrames.Add(new LinearDoubleKeyFrame(0, KeyTime.FromTimeSpan(TimeSpan.Zero)));
        show.KeyFrames.Add(new LinearDoubleKeyFrame(1, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(300))));
        show.KeyFrames.Add(new LinearDoubleKeyFrame(1, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(950))));
        show.KeyFrames.Add(new LinearDoubleKeyFrame(0, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(1250))));
        symbol.BeginAnimation(OpacityProperty, show);
        if (!calm)
        {
            var both = new CubicEase { EasingMode = EasingMode.EaseInOut };
            if (restart) spin.BeginAnimation(RotateTransform.AngleProperty, Anim(0, 360, 1000, at + 150, both));
            else
            {
                size.BeginAnimation(ScaleTransform.ScaleXProperty, Anim(1.25, 0.8, 1150, at, both));
                size.BeginAnimation(ScaleTransform.ScaleYProperty, Anim(1.25, 0.8, 1150, at, both));
            }
        }

        // Then Windows' own look, dots chasing each other around with the words under them, until the real one takes its place.
        double then = at + 1100;
        const int Dots = 6;
        for (int i = 0; i < Dots; i++)
        {
            var turnDot = new RotateTransform(i * -26);
            var dot = new Grid
            {
                Width = 62, Height = 62, Opacity = 0, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
                RenderTransformOrigin = new Point(0.5, 0.5), RenderTransform = turnDot,
                Children = { new Ellipse { Width = 6.5, Height = 6.5, Fill = Brushes.White, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Bottom } }
            };
            middle.Children.Add(dot);
            if (calm)
            {
                dot.BeginAnimation(OpacityProperty, Anim(0, 1, 350, then));
                continue;
            }
            // Twice around from the bottom, quick over the top and slow underneath; then out for a moment, and again.
            var begin = TimeSpan.FromMilliseconds(then + i * 130);
            var round = new Duration(TimeSpan.FromMilliseconds(4200));
            var path = new DoubleAnimationUsingKeyFrames { BeginTime = begin, Duration = round, RepeatBehavior = RepeatBehavior.Forever };
            var swing = new KeySpline(0.55, 0.3, 0.45, 0.7);
            path.KeyFrames.Add(new LinearDoubleKeyFrame(0, KeyTime.FromTimeSpan(TimeSpan.Zero)));
            path.KeyFrames.Add(new SplineDoubleKeyFrame(360, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(1600)), swing));
            path.KeyFrames.Add(new SplineDoubleKeyFrame(720, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(3200)), swing));
            turnDot.BeginAnimation(RotateTransform.AngleProperty, path);
            var seen = new DoubleAnimationUsingKeyFrames { BeginTime = begin, Duration = round, RepeatBehavior = RepeatBehavior.Forever };
            seen.KeyFrames.Add(new DiscreteDoubleKeyFrame(1, KeyTime.FromTimeSpan(TimeSpan.Zero)));
            seen.KeyFrames.Add(new DiscreteDoubleKeyFrame(0, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(3200))));
            dot.BeginAnimation(OpacityProperty, seen);
        }
        var words = new TextBlock
        {
            Text = Loc.T(restart ? "Restarting" : "Shutting down"), FontSize = 24, FontWeight = FontWeights.SemiBold, Foreground = Brushes.White, Opacity = 0,
            FontFamily = new FontFamily("Segoe UI Variable Display, Segoe UI"),
            HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, RenderTransform = new TranslateTransform(0, 68)
        };
        cover.Children.Add(words);
        words.BeginAnimation(OpacityProperty, Anim(0, 1, 350, then));
        await Task.Delay((int)then + 500);
    }

    /// <summary>Your lock screen picture comes down over SquareDeck and a padlock closes on it.</summary>
    private async Task PlayLockAnimationAsync()
    {
        if (_sleepCover != null) return;
        _powerLeaving = true;
        // Reading the picture mustn't hold the lock back: without it, a plain black sheet.
        var reading = Task.Run(LockPictureAsync);
        var picture = await Task.WhenAny(reading, Task.Delay(500)) == reading ? await reading : null;
        if (_sleepCover != null) return;

        double h = RootGrid.ActualHeight > 0 ? RootGrid.ActualHeight : 720;
        var cover = new Grid { ClipToBounds = true };
        _sleepCover = cover;
        IntroLayer.Children.Add(cover);
        bool calm = Perf.Active || Theme.ReduceMotion;

        var sheet = new Grid { Background = Brushes.Black };
        if (picture != null) sheet.Children.Add(new Image { Source = picture, Stretch = Stretch.UniformToFill, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center });
        cover.Children.Add(sheet);
        const double Down = 650;
        if (calm) sheet.BeginAnimation(OpacityProperty, Anim(0, 1, 400));
        else
        {
            var move = new TranslateTransform(0, -h);
            sheet.RenderTransform = move;
            move.BeginAnimation(TranslateTransform.YProperty, Anim(-h, 0, Down, 0, new CubicEase { EasingMode = EasingMode.EaseOut }));
        }

        TextBlock Padlock(string glyph) => new()
        {
            Text = glyph, FontFamily = Ui.IconFont, FontSize = 72, Foreground = Brushes.White, Opacity = 0,
            HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
            RenderTransformOrigin = new Point(0.5, 0.5),
            Effect = calm ? null : new System.Windows.Media.Effects.DropShadowEffect { BlurRadius = 20, ShadowDepth = 0, Opacity = 0.6 }
        };
        var open = Padlock("\uE785");
        var closed = Padlock("\uE72E");
        cover.Children.Add(open);
        cover.Children.Add(closed);
        open.BeginAnimation(OpacityProperty, Anim(0, 1, 220, 200));
        await Task.Delay((int)Down);
        open.BeginAnimation(OpacityProperty, null);
        open.Opacity = 0;
        closed.Opacity = 1;
        if (!calm)
        {
            var snap = new ScaleTransform(1.18, 1.18);
            closed.RenderTransform = snap;
            snap.BeginAnimation(ScaleTransform.ScaleXProperty, Anim(1.18, 1, 180));
            snap.BeginAnimation(ScaleTransform.ScaleYProperty, Anim(1.18, 1, 180));
        }
        await Task.Delay(320);
        closed.BeginAnimation(OpacityProperty, Anim(1, 0, 200));
        await Task.Delay(220);
    }

    private static async Task<BitmapSource?> LockPictureAsync()
    {
        try
        {
            using var stream = global::Windows.System.UserProfile.LockScreen.GetImageStream();
            if (stream == null || stream.Size == 0) return null;
            using var input = stream.AsStreamForRead();
            using var copy = new MemoryStream();
            await input.CopyToAsync(copy).ConfigureAwait(false);
            copy.Position = 0;
            var image = new BitmapImage();
            image.BeginInit();
            image.CacheOption = BitmapCacheOption.OnLoad;
            image.DecodePixelWidth = 1920;
            image.StreamSource = copy;
            image.EndInit();
            image.Freeze();
            return image;
        }
        catch (Exception) { return null; }
    }
}
