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
/// screen shows an old picture. So two dots in the bottom corners change shade and the screen itself is read, which also
/// tells how long a change takes to get there. Slow isn't the same as standing still: while the device is busy waking,
/// it's left alone. If the picture does stand still, the window is shown afresh, and as the last way out SquareDeck starts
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
    /// Changes two small dots and watches for it on the screen. Live: at least one followed, after Ms. Null when it can't be
    /// told (SquareDeck isn't in front, or something covers both corners). Frames: how many WPF drew, a second.
    /// </summary>
    private async Task<(bool? Live, int Frames, int Ms)> PictureIsLiveAsync(int longestMs = 3000)
    {
        var handle = new WindowInteropHelper(this).Handle;
        if (handle == IntPtr.Zero || WindowState == WindowState.Minimized || FrontWindow() != handle) return (null, 0, 0);
        if (_drawDots == null)
        {
            _drawDots = new[] { Dot(HorizontalAlignment.Left), Dot(HorizontalAlignment.Right) };
            foreach (var dot in _drawDots) RootGrid.Children.Add(dot);
        }
        int frames = 0;
        var time = Stopwatch.StartNew();
        EventHandler drew = (_, _) => frames++;
        int Rate() => (int)(frames / Math.Max(0.1, time.Elapsed.TotalSeconds));
        CompositionTarget.Rendering += drew;
        try
        {
            Shade(Colors.Black);
            await Task.Delay(350);
            var dark = ReadDots(handle);
            Shade(Color.FromRgb(0x90, 0x90, 0x90));
            long from = time.ElapsedMilliseconds;
            bool? live = null;
            while (true)
            {
                await Task.Delay(40);
                int ms = (int)(time.ElapsedMilliseconds - from);
                if (FrontWindow() != handle) return (null, Rate(), ms);
                var light = ReadDots(handle);
                for (int i = 0; i < 2; i++)
                    if (dark[i] is int a && light[i] is int b) live = live == true || Math.Abs(b - a) > 45;
                if (live == true || live == null || ms >= longestMs) return (live, Rate(), ms);
            }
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
            try
            {
                var seen = await PictureIsLiveAsync();
                _drawTestWorks = seen.Live == true;
                if (seen.Live != null) WakeLog($"After starting: {(_drawTestWorks ? $"a change shows after {seen.Ms} ms" : "the test doesn't see a change")}, {seen.Frames} frames a second  {ProcessSpeed.Describe()}");
            }
            catch (Exception) { }
            finally { _drawChecking = false; }
            if (!_drawTestWorks && ++tries < 6) later.Start();
        };
        later.Start();
    }

    // ---------------------------------------------------------------- after a wake

    /// <summary>A change that takes this long to show, or so few frames, is a freeze to whoever is holding the device.</summary>
    private static bool TooSlow((bool? Live, int Frames, int Ms) seen) => seen.Live == true && (seen.Ms > 900 || seen.Frames < 8);

    /// <summary>
    /// Checks the screen once SquareDeck is in front again. A picture that's slow or stands still in the first half minute is
    /// nearly always the graphics card still waking, and comes back by itself: that's only noted. Starting SquareDeck again is
    /// for a picture that hasn't moved for a minute and a half (it used to happen after a few seconds, and took longer than waiting).
    /// </summary>
    private async void CheckPictureAfterWake()
    {
        if (_drawChecking) return;
        _drawChecking = true;
        try
        {
            await Task.Delay(1500); // the graphics card first
            var time = Stopwatch.StartNew();
            double? stillFrom = null;
            bool surface = false, afresh = false;
            int covered = 0, notes = 0;
            while (time.Elapsed.TotalSeconds < 150)
            {
                var seen = await PictureIsLiveAsync();
                double at = time.Elapsed.TotalSeconds;
                if (seen.Live == null)
                {
                    // Locked, or something else in front: up to a minute.
                    stillFrom = null;
                    if (++covered >= 20) { WakeLog("The picture is covered, not checked"); return; }
                    await Task.Delay(2500);
                    continue;
                }
                if (seen.Live == true && !TooSlow(seen))
                {
                    WakeLog($"The picture is live: a change shows after {seen.Ms} ms, {seen.Frames} frames a second" + (notes > 0 ? $", {at:0} s after the first look" : ""));
                    if (surface || afresh) BringVideoBackAfterSleep();
                    return;
                }
                if (notes++ < 12)
                    WakeLog($"The picture is {(seen.Live == true ? $"slow: a change shows after {seen.Ms} ms" : "standing still")}, {seen.Frames} frames a second");
                if (seen.Live == true) stillFrom = null;
                else
                {
                    stillFrom ??= at;
                    double still = at - stillFrom.Value;
                    if (still > 12 && !surface)
                    {
                        surface = true;
                        var took = Stopwatch.StartNew();
                        PutVideoAwayForSleep();
                        FreshSurface();
                        TellWindowsAwake();
                        WakeLog($"On a fresh surface, made in {took.ElapsedMilliseconds} ms");
                    }
                    // The window afresh. Only while WPF still draws at all: hiding a window waits for that.
                    else if (still > 40 && !afresh && _drawTestWorks && seen.Frames > 20)
                    {
                        afresh = true;
                        var took = Stopwatch.StartNew();
                        var handle = new WindowInteropHelper(this).Handle;
                        ShowWindowAs(handle, 0);
                        ShowWindowAs(handle, 5);
                        WindowActivator.BringToFront(this);
                        TellWindowsAwake();
                        WakeLog($"Window shown afresh in {took.ElapsedMilliseconds} ms");
                    }
                    else if (still > 90) { StartAgainAfterWake(); return; }
                }
                await Task.Delay(4000);
            }
            WakeLog("Still slow after two and a half minutes: left as it is");
        }
        catch (Exception ex) { CrashLog.Write("Picture after sleep", ex); }
        finally { _drawChecking = false; }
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
