using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using SquareDeck.Services;

namespace SquareDeck.Screens;

/// <summary>
/// Picture in Picture for the streaming services (Settings, Multimedia; off from the start): a small window in a corner,
/// over whatever is in front, with the service's own page moved into it. It takes no focus and no clicks, so a game
/// keeps everything; the in-game menu plays, pauses, moves, resizes and closes it. A game in exclusive full screen covers
/// every window, this one too: borderless works.
/// </summary>
public sealed class StreamingPip : Window
{
    public static readonly (string Id, string Name)[] Corners = { ("top-right", "Top right"), ("bottom-right", "Bottom right"), ("bottom-left", "Bottom left"), ("top-left", "Top left") };
    public static readonly (string Id, string Name, double Share)[] Sizes = { ("small", "Small", 0.22), ("medium", "Medium", 0.30), ("large", "Large", 0.42) };

    private readonly Settings _s;
    private readonly Grid _host = new() { Background = Brushes.Black };
    private readonly DispatcherTimer _top = new() { Interval = TimeSpan.FromSeconds(2) };

    public StreamingPip(Settings s)
    {
        _s = s;
        Title = "SquareDeck Picture in Picture";
        WindowStyle = WindowStyle.None;
        ResizeMode = ResizeMode.NoResize;
        ShowInTaskbar = false;
        ShowActivated = false;
        Topmost = true;
        Focusable = false;
        Background = Brushes.Black;
        Content = _host;
        SourceInitialized += (_, _) =>
        {
            var handle = new WindowInteropHelper(this).Handle;
            SetWindowLong(handle, ExStyle, GetWindowLong(handle, ExStyle) | ToolWindow | NoActivate);
            EnableWindow(handle, false); // touches and clicks don't land in the page
        };
        _top.Tick += (_, _) => WindowActivator.KeepOnTop(this);
        Closed += (_, _) => _top.Stop();
        Place();
    }

    public void Take(UIElement page)
    {
        _host.Children.Add(page);
        _top.Start();
    }

    public void Release(UIElement page)
    {
        _top.Stop();
        _host.Children.Remove(page);
    }

    /// <summary>In its corner, at its size, 16:9.</summary>
    public void Place()
    {
        double share = Sizes.FirstOrDefault(z => z.Id == _s.StreamingPipSize).Share is > 0 and var x ? x : 0.30;
        double sw = SystemParameters.PrimaryScreenWidth, sh = SystemParameters.PrimaryScreenHeight, gap = 18;
        Width = Math.Round(sw * share);
        Height = Math.Round(Width * 9 / 16);
        Left = _s.StreamingPipCorner.EndsWith("left") ? gap : sw - Width - gap;
        Top = _s.StreamingPipCorner.StartsWith("bottom") ? sh - Height - gap : gap;
    }

    private const int ExStyle = -20, ToolWindow = 0x80, NoActivate = 0x08000000;
    [DllImport("user32.dll")] private static extern int GetWindowLong(IntPtr hwnd, int index);
    [DllImport("user32.dll")] private static extern int SetWindowLong(IntPtr hwnd, int index, int value);
    [DllImport("user32.dll")] private static extern bool EnableWindow(IntPtr hwnd, bool on);
}
