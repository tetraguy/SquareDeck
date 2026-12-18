using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;

namespace SquareDeck;

/// <summary>
/// Keeps the launcher covering the whole screen. When the Windows touch keyboard docks, Windows shrinks the space it
/// gives maximized windows, so the launcher used to squash itself (and the whole UI scaled down) every time the
/// keyboard appeared. Now the keyboard just floats over the bottom of the screen and the launcher stays put.
/// </summary>
public partial class MainWindow
{
    private const int WM_GETMINMAXINFO = 0x0024, WM_WINDOWPOSCHANGING = 0x0046;
    private const uint SWP_NOSIZE = 0x0001, SWP_NOMOVE = 0x0002;
    private const uint MONITOR_DEFAULTTONEAREST = 2;

    [StructLayout(LayoutKind.Sequential)] private struct POINT { public int X, Y; }
    [StructLayout(LayoutKind.Sequential)] private struct RECT { public int Left, Top, Right, Bottom; }
    [StructLayout(LayoutKind.Sequential)]
    private struct MINMAXINFO { public POINT Reserved, MaxSize, MaxPosition, MinTrackSize, MaxTrackSize; }
    [StructLayout(LayoutKind.Sequential)]
    private struct WINDOWPOS { public IntPtr Hwnd, After; public int X, Y, Cx, Cy; public uint Flags; }
    [StructLayout(LayoutKind.Sequential)]
    private struct MONITORINFO { public int Size; public RECT Monitor, Work; public uint Flags; }

    [DllImport("user32.dll")] private static extern IntPtr MonitorFromWindow(IntPtr hwnd, uint flags);
    [DllImport("user32.dll")] private static extern bool GetMonitorInfo(IntPtr monitor, ref MONITORINFO info);
    [DllImport("user32.dll")] private static extern bool IsIconic(IntPtr hwnd);
    [DllImport("dwmapi.dll")] private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);

    private const int DWMWA_WINDOW_CORNER_PREFERENCE = 33, DWMWA_BORDER_COLOR = 34;
    private const int DWMWCP_DEFAULT = 0, DWMWCP_DONOTROUND = 1;
    private const int DWMWA_COLOR_DEFAULT = unchecked((int)0xFFFFFFFF), DWMWA_COLOR_NONE = unchecked((int)0xFFFFFFFE);

    /// <summary>
    /// Windows 11 draws a thin light outline and rounds the corners of every window it doesn't treat as truly maximized,
    /// which showed as a white line down the left and along the bottom of the full-screen launcher. Full screen turns
    /// both off; a normal window gets them back. Older Windows ignores these settings.
    /// </summary>
    private void UpdateWindowFrame()
    {
        try
        {
            var hwnd = new WindowInteropHelper(this).Handle;
            if (hwnd == IntPtr.Zero) return;
            bool full = WindowStyle == WindowStyle.None;
            int corner = full ? DWMWCP_DONOTROUND : DWMWCP_DEFAULT;
            int border = full ? DWMWA_COLOR_NONE : DWMWA_COLOR_DEFAULT;
            DwmSetWindowAttribute(hwnd, DWMWA_WINDOW_CORNER_PREFERENCE, ref corner, sizeof(int));
            DwmSetWindowAttribute(hwnd, DWMWA_BORDER_COLOR, ref border, sizeof(int));
        }
        catch (Exception) { }
    }

    private void InitFullscreenGuard()
    {
        SourceInitialized += (_, _) =>
        {
            if (PresentationSource.FromVisual(this) is HwndSource source) source.AddHook(FullscreenHook);
            UpdateWindowFrame();
        };
        StateChanged += (_, _) => UpdateWindowFrame();
    }

    private bool Fullscreen => WindowStyle == WindowStyle.None && WindowState == WindowState.Maximized;

    private static bool MonitorRect(IntPtr hwnd, out RECT monitor)
    {
        var info = new MONITORINFO { Size = Marshal.SizeOf<MONITORINFO>() };
        bool ok = GetMonitorInfo(MonitorFromWindow(hwnd, MONITOR_DEFAULTTONEAREST), ref info);
        monitor = info.Monitor;
        return ok;
    }

    private bool _closeAsking;

    /// <summary>
    /// Alt+F4 (or Close from the taskbar) asks first: it's easy to press by accident, and it used to close SquareDeck
    /// on the spot. Power > Exit SquareDeck, updates and restarts don't come this way and close as before.
    /// </summary>
    private async void ConfirmCloseAsync()
    {
        if (_closeAsking || _exiting) return;
        _closeAsking = true;
        try
        {
            try { if (WindowState == WindowState.Minimized) WindowState = WindowState.Normal; Activate(); } catch (Exception) { }
            int held = SquareDeck.Services.QuickResume.Count;
            string note = held == 0 ? "SquareDeck will close and go back to Windows."
                : held == 1 ? "SquareDeck will close. Your suspended game stays suspended, and SquareDeck will remember it when it's opened again."
                : $"SquareDeck will close. Your {held} suspended games stay suspended, and SquareDeck will remember them when it's opened again.";
            int choice = await AskAsync("Exit SquareDeck?", note, "Exit SquareDeck", "Cancel");
            if (choice == 0) await ExitToDesktopAsync();
        }
        catch (Exception) { }
        finally { _closeAsking = false; }
    }

    private IntPtr FullscreenHook(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        try
        {
            // WM_SYSCOMMAND, SC_CLOSE: Alt+F4, the taskbar's Close window, the window menu.
            if (msg == 0x0112 && ((long)wParam & 0xFFF0) == 0xF060 && !_exiting)
            {
                handled = true;
                Dispatcher.BeginInvoke(new Action(ConfirmCloseAsync));
                return IntPtr.Zero;
            }
            if (msg == WM_GETMINMAXINFO && WindowStyle == WindowStyle.None && MonitorRect(hwnd, out var m))
            {
                // "Maximized" means the whole monitor, not the space left over by the taskbar or a docked keyboard.
                var info = Marshal.PtrToStructure<MINMAXINFO>(lParam);
                info.MaxPosition = new POINT { X = 0, Y = 0 };
                info.MaxSize = new POINT { X = m.Right - m.Left, Y = m.Bottom - m.Top };
                info.MaxTrackSize = info.MaxSize;
                Marshal.StructureToPtr(info, lParam, false);
                handled = true;
            }
            else if (msg == WM_WINDOWPOSCHANGING && Fullscreen && !IsIconic(hwnd) && MonitorRect(hwnd, out var r))
            {
                // Anything that tries to shrink or move the full-screen launcher is put back.
                var pos = Marshal.PtrToStructure<WINDOWPOS>(lParam);
                if ((pos.Flags & SWP_NOSIZE) == 0 || (pos.Flags & SWP_NOMOVE) == 0)
                {
                    pos.X = r.Left;
                    pos.Y = r.Top;
                    pos.Cx = r.Right - r.Left;
                    pos.Cy = r.Bottom - r.Top;
                    pos.Flags &= ~(SWP_NOSIZE | SWP_NOMOVE);
                    Marshal.StructureToPtr(pos, lParam, false);
                }
            }
        }
        catch (Exception) { }
        return IntPtr.Zero;
    }
}
