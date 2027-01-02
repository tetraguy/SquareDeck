using System;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Threading;
using SquareDeck.Services;

namespace SquareDeck;

/// <summary>
/// Drawing again after sleep. WPF stops putting a window on the screen while Windows sleeps or is locked, and starts
/// again when Windows tells the window that it woke or was unlocked. Handhelds with Modern Standby don't always send
/// that, or send it before the graphics card is back: SquareDeck then ran on (sounds, rumble) behind a picture that
/// never changed. So on waking, on the screen turning on, on unlocking and on the first press after any of them,
/// SquareDeck's windows are told themselves, and everything is drawn a few times while the device comes back.
/// </summary>
public partial class MainWindow
{
    [DllImport("user32.dll", EntryPoint = "SendMessageW")] private static extern IntPtr SendWindowMessage(IntPtr window, int message, IntPtr w, IntPtr l);
    [DllImport("user32.dll", EntryPoint = "GetForegroundWindow")] private static extern IntPtr FrontWindow();

    private int _wakeDraw;
    private bool _wakePressOwed;
    private DateTime _wakeDrawnAt = DateTime.MinValue;

    /// <summary>Hears the wake in every way there is (once, at startup; also with no companion on Home, whose nap used to be what asked for it).</summary>
    private void HookWakeDrawing()
    {
        HookLock();
        LearnDrawTest();
        if (new WindowInteropHelper(this).Handle != IntPtr.Zero) HookDisplayState();
        else SourceInitialized += (_, _) => HookDisplayState();
    }

    /// <summary>The device woke, its screen came on or it was unlocked: draws now and a few more times over the next ten seconds.</summary>
    private async void DrawAfterWake(string why)
    {
        if ((DateTime.UtcNow - _wakeDrawnAt).TotalSeconds is >= 0 and < 0.4) return; // told twice
        _wakeDrawnAt = DateTime.UtcNow;
        int turn = ++_wakeDraw; // a newer one takes over
        if (why != "press") _wakePressOwed = true;
        NoteWakeDraw(why);
        if (why != "press") BringVideoBackAfterSleep();
        CheckPictureAfterWake();
        try
        {
            // Only told, nothing made anew: with the graphics card still busy, each new surface can hold the window up for
            // seconds. When the picture really stands still, CheckPictureAfterWake makes one. And never drawn without the
            // card: a whole screen of blurs and shadows takes the processor seconds a picture.
            TellWindowsAwake();
            foreach (int wait in new[] { 500, 1000, 1500, 3000, 4000 })
            {
                await Task.Delay(wait);
                if (turn != _wakeDraw) return;
                TellWindowsAwake();
            }
        }
        catch (Exception ex) { CrashLog.Write("Drawing after sleep", ex); }
    }

    /// <summary>The first press since waking: the user is looking, so it's made sure that what they see is current.</summary>
    private void DrawAfterWakePress()
    {
        if (!_wakePressOwed || (DateTime.UtcNow - _wakeDrawnAt).TotalSeconds < 1.5) return;
        _wakePressOwed = false;
        if (_sleepCover != null && !_sleepStarting) EndSleepCover();
        DrawAfterWake("press");
    }

    /// <summary>Has WPF make the surface it draws on anew. Both changes happen before anything is drawn.</summary>
    private void FreshSurface()
    {
        try
        {
            if (_gpuSaving) return; // behind a game it draws without the graphics card anyway
            if (PresentationSource.FromVisual(this) is HwndSource { CompositionTarget: { } target })
            {
                target.RenderMode = RenderMode.SoftwareOnly;
                target.RenderMode = RenderMode.Default;
            }
        }
        catch (Exception) { }
    }

    /// <summary>Tells each of SquareDeck's windows that Windows is awake (and unlocked, when one of them is in front), and has it drawn whole.</summary>
    private void TellWindowsAwake()
    {
        const int PowerBroadcast = 0x0218, ResumeAutomatic = 0x12, SessionChange = 0x02B1, SessionUnlock = 8;
        IntPtr front = FrontWindow();
        int session = 0;
        try { using var me = System.Diagnostics.Process.GetCurrentProcess(); session = me.SessionId; } catch (Exception) { }
        foreach (Window window in Application.Current.Windows)
        {
            if (PresentationSource.FromVisual(window) is not HwndSource source || source.Handle == IntPtr.Zero || !window.IsVisible) continue;
            SendWindowMessage(source.Handle, PowerBroadcast, (IntPtr)ResumeAutomatic, IntPtr.Zero);
            // In front of everything means there's no lock screen.
            if (source.Handle == front) SendWindowMessage(source.Handle, SessionChange, (IntPtr)SessionUnlock, (IntPtr)session);
            InvalidateRect(source.Handle, IntPtr.Zero, false);
        }
        RootGrid.InvalidateVisual();
    }

    /// <summary>What WPF thought at that moment, in wake.log: it says whether this was why the picture stood still.</summary>
    private void NoteWakeDraw(string why)
    {
        string state = "";
        try
        {
            if (PresentationSource.FromVisual(this) is HwndSource { CompositionTarget: { } target })
                foreach (var name in new[] { "_isSuspended", "_isSessionDisconnected", "_needsRePresentOnWake", "_isRenderTargetEnabled", "_displayDevicesAvailable" })
                    if (typeof(HwndTarget).GetField(name, BindingFlags.Instance | BindingFlags.NonPublic)?.GetValue(target) is bool on) state += $"  {name.TrimStart('_')}={on}";
        }
        catch (Exception) { }
        string line = $"{DateTime.Now:yyyy-MM-dd HH:mm:ss}  Drawing again ({why}){state}  cover={_sleepCover != null}\r\n";
        _ = Task.Run(() => { try { File.AppendAllText(Path.Combine(Settings.DataDir, "wake.log"), line); } catch (Exception) { } });
    }
}
