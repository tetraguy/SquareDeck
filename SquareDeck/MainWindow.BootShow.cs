using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using SquareDeck.Services;

namespace SquareDeck;

/// <summary>The launcher's side of the startup animation that plays in front of it while it loads (BootShow.cs).</summary>
public partial class MainWindow
{
    /// <summary>The highlight color on the startup animation's own thread.</summary>
    [ThreadStatic] internal static Color? BootAccent;

    private BootShow? _boot;
    private Grid? _bootCover;
    private bool _bootReady;

    /// <summary>
    /// As the window is made: a cover goes over Home, so everything that waits for the startup animation waits for this
    /// one too, and Home isn't seen before it's handed over.
    /// </summary>
    private void JoinBootShow()
    {
        if (BootShow.Current is not { } show) return;
        _boot = show;
        _bootCover = new Grid();
        _bootCover.SetResourceReference(Panel.BackgroundProperty, "BgBrush");
        IntroLayer.Children.Add(_bootCover);
        show.HandOver += TakeOver;
    }

    /// <summary>The window is on screen, behind the animation.</summary>
    private void BootShowLoaded()
    {
        BootShow.Note("launcher window open");
        if (_boot == null) return;
        _boot.Cover(new WindowInteropHelper(this).Handle);
        if (!_boot.IsVideo) HoldMusicForStartup();
        // Whatever happens to the games, Home shows after this long.
        var limit = new DispatcherTimer { Interval = TimeSpan.FromSeconds(15) };
        limit.Tick += (_, _) => { limit.Stop(); BootShowReady(); };
        limit.Start();
    }

    /// <summary>The first games are on Home (or setup is about to open): the animation can leave once it has finished.</summary>
    private async void BootShowReady()
    {
        if (_bootReady) return;
        _bootReady = true;
        if (_boot == null) { BootShow.Note("games on Home"); BootShow.SaveNotes(); return; }
        // Drawn, and a moment for the covers kept on this PC.
        await SettledAsync();
        await Task.Delay(300);
        BootShow.Note("games on Home");
        _boot?.Ready();
    }

    /// <summary>Nothing more urgent left to do on this window, or a second and a half has gone by.</summary>
    private Task SettledAsync() => Task.WhenAny(Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ContextIdle).Task, Task.Delay(1500));

    /// <summary>The animation's last picture takes its place here, its window goes, and the picture fades to Home.</summary>
    private async void TakeOver(ImageSource? last)
    {
        if (_boot is not { } show || _bootCover is not { } cover) return;
        if (last != null) cover.Children.Add(new Image { Source = last, Stretch = Stretch.Fill });
        // Once this window has drawn it.
        await SettledAsync();
        await Task.Delay(60);
        show.Drop();
        await Task.Delay(40);
        BootShow.Note("animation done");
        BootShow.SaveNotes();
        void Gone()
        {
            IntroLayer.Children.Remove(cover);
            _bootCover = null;
            _boot = null;
            UpdateMenuMusic();
        }
        if (Theme.ReduceMotion) { Gone(); return; }
        var fade = new DoubleAnimation(1, 0, TimeSpan.FromMilliseconds(450));
        fade.Completed += (_, _) => Gone();
        cover.BeginAnimation(OpacityProperty, fade);
    }
}
