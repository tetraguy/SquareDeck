using System;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using SquareDeck.Screens;
using SquareDeck.Services;

namespace SquareDeck;

/// <summary>
/// Making sure the picture really came back after sleep. Asking WPF doesn't say so: it can believe it draws while the
/// screen shows an old picture. So two dots in the bottom corners change shade and the screen itself is read: if neither
/// changed there, the picture is standing still. Then, one step at a time: the moving background is stopped and
/// everything drawn without the graphics card, the window is shown afresh, and as the last way out SquareDeck starts
/// again (never over a game, an install or a download, and at most once in ten minutes). Each step is in wake.log.
/// </summary>
public partial class MainWindow
{
    [DllImport("user32.dll", EntryPoint = "GetDC")] private static extern IntPtr ScreenDc(IntPtr window);
    [DllImport("user32.dll", EntryPoint = "ReleaseDC")] private static extern int ReleaseScreenDc(IntPtr window, IntPtr dc);
    [DllImport("gdi32.dll", EntryPoint = "GetPixel")] private static extern uint PixelAt(IntPtr dc, int x, int y);
    [DllImport("user32.dll", EntryPoint = "WindowFromPoint")] private static extern IntPtr WindowAt(ScreenPoint point);
    [DllImport("user32.dll", EntryPoint = "GetAncestor")] private static extern IntPtr AncestorOf(IntPtr window, uint which);
    [DllImport("user32.dll", EntryPoint = "ShowWindow")] private static extern bool ShowWindowAs(IntPtr window, int how);

    [StructLayout(LayoutKind.Sequential)] private struct ScreenPoint { public int X, Y; }

    private Border[]? _drawDots;
    private bool _drawTestWorks, _drawChecking, _videoOffForSleep;

    // ---------------------------------------------------------------- the moving background over a sleep

    /// <summary>
    /// The screen is going off: the moving background's video is put away. A video that was playing when the graphics
    /// card went to sleep can hold up everything WPF draws afterwards.
    /// </summary>
    private void PutVideoAwayForSleep()
    {
        try
        {
            if (_dynamicVideo == null) return;
            _videoOffForSleep = true;
            StopDynamicBackground();
            ApplyWallpaper();
        }
        catch (Exception) { }
    }

    private void BringVideoBackAfterSleep()
    {
        PutVideoAwayForSleep(); // in case the sleep itself wasn't heard
        if (!_videoOffForSleep) return;
        _videoOffForSleep = false;
        RetryDynamicSoon(TimeSpan.FromSeconds(8)); // once the graphics card has settled
    }

    // ---------------------------------------------------------------- is what's on the screen current?

    /// <summary>
    /// Changes two small dots and reads them off the screen. Live: at least one followed. Null when it can't be told
    /// (SquareDeck isn't in front, or something covers both corners). Frames: how often WPF drew meanwhile.
    /// </summary>
    private async Task<(bool? Live, int Frames)> PictureIsLiveAsync(int waitMs)
    {
        var handle = new WindowInteropHelper(this).Handle;
        if (handle == IntPtr.Zero || WindowState == WindowState.Minimized || FrontWindow() != handle) return (null, 0);
        if (_drawDots == null)
        {
            _drawDots = new[] { Dot(HorizontalAlignment.Left), Dot(HorizontalAlignment.Right) };
            foreach (var dot in _drawDots) RootGrid.Children.Add(dot);
        }
        int frames = 0;
        EventHandler drew = (_, _) => frames++;
        CompositionTarget.Rendering += drew;
        try
        {
            Shade(Colors.Black);
            await Task.Delay(waitMs);
            var dark = ReadDots(handle);
            Shade(Color.FromRgb(0x90, 0x90, 0x90));
            await Task.Delay(waitMs);
            var light = ReadDots(handle);
            if (FrontWindow() != handle) return (null, frames);
            bool? live = null;
            for (int i = 0; i < 2; i++)
                if (dark[i] is int a && light[i] is int b) live = live == true || Math.Abs(b - a) > 45;
            return (live, frames);
        }
        finally
        {
            CompositionTarget.Rendering -= drew;
            foreach (var dot in _drawDots) dot.Visibility = Visibility.Collapsed;
        }

        void Shade(Color color)
        {
            foreach (var dot in _drawDots!) { dot.Background = new SolidColorBrush(color); dot.Visibility = Visibility.Visible; }
        }
        static Border Dot(HorizontalAlignment side)
        {
            var dot = new Border { Width = 4, Height = 4, HorizontalAlignment = side, VerticalAlignment = VerticalAlignment.Bottom, IsHitTestVisible = false, Visibility = Visibility.Collapsed };
            Grid.SetRowSpan(dot, 50);
            Grid.SetColumnSpan(dot, 50);
            Panel.SetZIndex(dot, 100_000);
            return dot;
        }
    }

    /// <summary>How bright each dot is on the screen (0 to 255), null for one that another window covers.</summary>
    private int?[] ReadDots(IntPtr handle)
    {
        var read = new int?[2];
        IntPtr dc = ScreenDc(IntPtr.Zero);
        try
        {
            for (int i = 0; i < 2; i++)
            {
                if (!_drawDots![i].IsVisible) continue;
                var at = _drawDots[i].PointToScreen(new Point(2, 2));
                var point = new ScreenPoint { X = (int)at.X, Y = (int)at.Y };
                if (AncestorOf(WindowAt(point), 2) != handle) continue;
                uint color = PixelAt(dc, point.X, point.Y);
                if (color == 0xFFFFFFFF) continue;
                read[i] = (int)((color & 0xFF) + (color >> 8 & 0xFF) + (color >> 16 & 0xFF)) / 3;
            }
        }
        catch (Exception) { }
        finally { ReleaseScreenDc(IntPtr.Zero, dc); }
        return read;
    }

    /// <summary>Tries the test once while everything is fine: only where it works is its answer trusted after a sleep.</summary>
    private void LearnDrawTest()
    {
        int tries = 0;
        var later = new DispatcherTimer { Interval = TimeSpan.FromSeconds(20) };
        later.Tick += async (_, _) =>
        {
            if (_drawChecking || _boot != null || WokeWithin(60)) return;
            later.Stop();
            _drawChecking = true;
            try { _drawTestWorks = (await PictureIsLiveAsync(300)).Live == true; }
            catch (Exception) { }
            finally { _drawChecking = false; }
            if (!_drawTestWorks && ++tries < 6) later.Start();
        };
        later.Start();
    }

    // ---------------------------------------------------------------- after a wake

    /// <summary>Checks the screen once SquareDeck is in front again, and gets the picture moving if it stands still.</summary>
    private async void CheckPictureAfterWake()
    {
        if (_drawChecking) return;
        _drawChecking = true;
        try
        {
            await Task.Delay(2500); // the graphics card first
            (bool? Live, int Frames) seen = (null, 0);
            for (int i = 0; i < 20; i++) // up to a minute, while it's locked or something else is in front
            {
                seen = await PictureIsLiveAsync(350);
                if (seen.Live != null) break;
                await Task.Delay(2500);
            }
            if (seen.Live != false)
            {
                WakeLog($"The picture is {(seen.Live == true ? "live" : "covered, not checked")}, {seen.Frames} frames");
                return;
            }
            WakeLog($"The picture stands still, {seen.Frames} frames, test {(_drawTestWorks ? "works" : "not known to work")} here");

            // Without the video and without the graphics card.
            PutVideoAwayForSleep();
            _dynamicRetryTimer?.Stop();
            _videoOffForSleep = true; // it comes back once this is over
            _wakeDraw++; // DrawAfterWake's own rounds end here
            SetDrawing(software: true);
            TellWindowsAwake();
            await Task.Delay(700);
            seen = await PictureIsLiveAsync(600);
            WakeLog($"Drawn without the graphics card: {Said(seen.Live)}, {seen.Frames} frames");
            if (seen.Live != false) { LaterOnGraphicsCard(); return; }

            // The window afresh. Only while WPF still draws at all: hiding a window waits for that.
            if (seen.Frames > 2)
            {
                var handle = new WindowInteropHelper(this).Handle;
                ShowWindowAs(handle, 0);
                ShowWindowAs(handle, 5);
                WindowActivator.BringToFront(this);
                TellWindowsAwake();
                await Task.Delay(700);
                seen = await PictureIsLiveAsync(600);
                WakeLog($"Window shown afresh: {Said(seen.Live)}, {seen.Frames} frames");
                if (seen.Live != false) { LaterOnGraphicsCard(); return; }
            }
            StartAgainAfterWake();
        }
        catch (Exception ex) { CrashLog.Write("Picture after sleep", ex); }
        finally { _drawChecking = false; }

        static string Said(bool? live) => live switch { true => "live again", false => "still standing", _ => "covered" };
    }

    /// <summary>It draws again without the graphics card: back to it in a while, and checked once more.</summary>
    private async void LaterOnGraphicsCard()
    {
        await Task.Delay(TimeSpan.FromSeconds(20));
        SetDrawing(software: false);
        TellWindowsAwake();
        await Task.Delay(1000);
        if (_drawChecking) return;
        var seen = await PictureIsLiveAsync(400);
        WakeLog($"Back on the graphics card: {(seen.Live == false ? "still standing, staying without it" : "fine")}");
        if (seen.Live == false) { SetDrawing(software: true); TellWindowsAwake(); }
        else BringVideoBackAfterSleep();
    }

    /// <summary>Nothing else brought the picture back: a fresh SquareDeck does.</summary>
    private void StartAgainAfterWake()
    {
        string mark = Path.Combine(Settings.DataDir, "wake-restart.txt");
        string? not = !_drawTestWorks ? "the test isn't known to work here"
            : AnyGameRunning() ? "a game is running"
            : _screens.Exists(s => s is BusyScreen or UpdateDownloadScreen or AppInstallScreen) || AppInstalls.Current is { Phase: InstallPhase.Preparing or InstallPhase.Downloading or InstallPhase.Installing or InstallPhase.Finishing } ? "something is being installed or downloaded"
            : File.Exists(mark) && DateTime.UtcNow - File.GetLastWriteTimeUtc(mark) < TimeSpan.FromMinutes(10) ? "it did a moment ago"
            : null;
        if (not != null) { WakeLog("Not starting again: " + not); return; }
        try
        {
            File.WriteAllText(mark, DateTime.Now.ToString("s"));
            File.AppendAllText(Path.Combine(Settings.DataDir, "wake.log"), $"{DateTime.Now:yyyy-MM-dd HH:mm:ss}  Starting SquareDeck again\r\n");
            SaveEverything();
            SafeFile.Flush();
            if (Environment.ProcessPath is not string exe) return;
            using var next = Process.Start(new ProcessStartInfo(exe, App.RestartArgument) { UseShellExecute = true });
            if (next == null) return;
            // Closing the usual way waits for WPF's drawing, which is what hangs.
            using var me = Process.GetCurrentProcess();
            me.Kill();
        }
        catch (Exception ex) { CrashLog.Write("Starting again after sleep", ex); }
    }

    private bool AnyGameRunning() { foreach (var g in AllGames) if (g.IsRunning) return true; return false; }

    private void WakeLog(string text)
    {
        string line = $"{DateTime.Now:yyyy-MM-dd HH:mm:ss}  {text}\r\n";
        _ = Task.Run(() => { try { File.AppendAllText(Path.Combine(Settings.DataDir, "wake.log"), line); } catch (Exception) { } });
    }
}
