using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using SquareDeck.Screens;
using SquareDeck.Services;

namespace SquareDeck;

/// <summary>
/// Screenshots taken by SquareDeck itself (an Ally button set to "Take a screenshot", the Ally's screenshot key or the
/// in-game menu): saved with the other captures, said in the bottom right corner over the game, and kept with the game's
/// session, so its summary can show them.
/// </summary>
public partial class MainWindow
{
    [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetWindowText(IntPtr window, StringBuilder text, int max);

    private bool _shooting;
    /// <summary>What was taken since SquareDeck started, with the game that was running ("" when none was).</summary>
    private readonly List<(string Key, string Path, DateTime At)> _shotsTaken = new();

    private async void TakeScreenshot()
    {
        if (_shooting) return; // the last one is still being read
        _shooting = true;
        try
        {
            var game = AllGames.FirstOrDefault(g => g.IsRunning && g.IsGame)?.Actual;
            string name = IsActive ? "SquareDeck" : game?.OriginalName is { Length: > 0 } own ? own : game?.Name ?? FrontName();
            string key = IsActive ? "" : game?.Key ?? "";
            var when = DateTime.Now;
            var picture = await Task.Run(ScreenGrab.Take);
            if (picture == null)
            {
                // Something Windows doesn't let anyone copy this way: Game Bar has a try.
                CaptureGame("IHKID_CAPTURE_GAME_SCREENSHOT");
                return;
            }
            UiSound.Toast();
            ScreenshotNotice.Show("Screenshot taken", name, picture);
            string path = await Task.Run(() => ScreenGrab.Save(picture, CapturesScreen.Folder, name, when));
            _shotsTaken.Add((key, path, when));
        }
        catch (Exception ex)
        {
            CrashLog.Write("Screenshot", ex);
            ScreenshotNotice.Show("The screenshot wasn't saved", ex.Message, null);
        }
        finally { _shooting = false; }
    }

    /// <summary>The name of the app in front, for a screenshot without one of your games running.</summary>
    private static string FrontName()
    {
        try
        {
            var title = new StringBuilder(200);
            GetWindowText(GetForegroundWindow(), title, title.Capacity);
            return title.ToString().Trim() is { Length: > 0 } t ? t : "Desktop";
        }
        catch (Exception) { return "Desktop"; }
    }

    // ---------------------------------------------------------------- with the session

    /// <summary>The screenshots of one session: SquareDeck's, and Game Bar's and Steam's of that game from the same time. Oldest first.</summary>
    public Task<List<string>> SessionShotsAsync(string key, string name, DateTime start, double seconds)
    {
        var from = start.AddSeconds(-5);
        var to = start.AddSeconds(seconds + 20);
        var mine = _shotsTaken.Where(s => s.At >= from && s.At <= to && (s.Key == key || s.Key.Length == 0 && CapturesScreen.GameOf(s.Path) != "SquareDeck")).Select(s => s.Path).ToList();
        var game = AllGames.FirstOrDefault(g => g.Key == key)?.Actual;
        return Task.Run(() =>
        {
            var all = new List<(string Path, DateTime At)>();
            foreach (var path in mine.Concat(game == null ? new List<string>() : GameCaptures.For(game, 400)).Distinct(StringComparer.OrdinalIgnoreCase))
                try
                {
                    if (!System.IO.File.Exists(path)) continue;
                    var at = System.IO.File.GetLastWriteTime(path);
                    if (at >= from && at <= to || mine.Contains(path)) all.Add((path, at));
                }
                catch (Exception) { }
            return all.OrderBy(a => a.At).Select(a => a.Path).ToList();
        });
    }

    /// <summary>Opens the summary of a game's session: the last one that ended by then. False when there's none on record.</summary>
    public bool OpenSessionSummary(string name, DateTime? by = null)
    {
        var limit = by?.AddMinutes(1) ?? DateTime.MaxValue;
        var session = Playtime.Sessions.Where(s => s.Name == name && s.Start.AddSeconds(s.Seconds) <= limit).OrderByDescending(s => s.Start).FirstOrDefault();
        if (session == null) return false;
        Push(new SessionSummaryScreen(session.Key, session.Name, session.Start, session.Seconds));
        return true;
    }
}

/// <summary>
/// "Screenshot taken", with the picture, in the bottom right corner over the game for a few seconds. It never takes the
/// focus or a click, and isn't in the next screenshot.
/// </summary>
public sealed class ScreenshotNotice : Window
{
    private static ScreenshotNotice? _current;

    [DllImport("user32.dll")] private static extern int GetWindowLong(IntPtr window, int index);
    [DllImport("user32.dll")] private static extern int SetWindowLong(IntPtr window, int index, int value);
    [DllImport("user32.dll")] private static extern bool SetWindowDisplayAffinity(IntPtr window, uint affinity);

    public static void Show(string title, string detail, BitmapSource? picture, string glyph = "\uE722", bool keep = false)
    {
        _current?.Close();
        _current = new ScreenshotNotice(title, detail, picture, glyph, keep);
        _current.Show();
    }

    private ScreenshotNotice(string title, string detail, BitmapSource? picture, string glyph, bool keep)
    {
        WindowStyle = WindowStyle.None;
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        Topmost = true;
        ShowInTaskbar = false;
        ShowActivated = false;
        IsHitTestVisible = false;
        ResizeMode = ResizeMode.NoResize;
        SizeToContent = SizeToContent.WidthAndHeight;
        Left = Top = -4000; // placed once its size is known

        var card = new StackPanel { Width = 260 };
        if (picture != null)
        {
            var small = new TransformedBitmap(picture, new ScaleTransform(520.0 / picture.PixelWidth, 520.0 / picture.PixelWidth));
            small.Freeze();
            double tall = Math.Clamp(260.0 * picture.PixelHeight / picture.PixelWidth, 90, 180);
            var view = new Border { Width = 260, Height = tall, Background = new ImageBrush(small) { Stretch = Stretch.UniformToFill }, CornerRadius = new CornerRadius(10) };
            var flash = new Border { Background = Brushes.White, CornerRadius = new CornerRadius(10), Opacity = 0 };
            view.Child = flash;
            card.Children.Add(view);
            if (!Theme.ReduceMotion) flash.BeginAnimation(OpacityProperty, new DoubleAnimation(0.9, 0, TimeSpan.FromMilliseconds(420)));
        }
        var row = new DockPanel { Margin = new Thickness(6, picture == null ? 4 : 10, 6, 4) };
        var sign = new TextBlock { Text = glyph, FontFamily = Ui.IconFont, FontSize = 22, Foreground = Brushes.White, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 12, 0) };
        DockPanel.SetDock(sign, Dock.Left);
        row.Children.Add(sign);
        var words = new StackPanel();
        words.Children.Add(new TextBlock { Text = title, FontSize = 16, FontWeight = FontWeights.SemiBold, Foreground = Brushes.White, TextTrimming = TextTrimming.CharacterEllipsis });
        var second = new TextBlock { Text = detail, FontSize = 13, Foreground = new SolidColorBrush(Color.FromRgb(0xCF, 0xD4, 0xDE)), TextTrimming = TextTrimming.CharacterEllipsis };
        if (picture != null || keep) Loc.SetKeep(second, true); // a game's name
        words.Children.Add(second);
        row.Children.Add(words);
        card.Children.Add(row);

        var slide = new TranslateTransform();
        Content = new Border
        {
            Child = card, Padding = new Thickness(8), Margin = new Thickness(12), CornerRadius = new CornerRadius(16), RenderTransform = slide,
            Background = new SolidColorBrush(Color.FromArgb(0xF0, 0x16, 0x19, 0x22)),
            BorderBrush = new SolidColorBrush(Color.FromArgb(0x50, 0xFF, 0xFF, 0xFF)), BorderThickness = new Thickness(1)
        };
        SourceInitialized += (_, _) =>
        {
            const int Style = -20, Transparent = 0x20, ToolWindow = 0x80, NoActivate = 0x08000000;
            var handle = new WindowInteropHelper(this).Handle;
            SetWindowLong(handle, Style, GetWindowLong(handle, Style) | Transparent | ToolWindow | NoActivate);
            try { SetWindowDisplayAffinity(handle, 0x11 /*not in screenshots or recordings*/); } catch (Exception) { }
        };
        Loaded += (_, _) =>
        {
            Left = SystemParameters.PrimaryScreenWidth - ActualWidth - 12;
            Top = SystemParameters.PrimaryScreenHeight - ActualHeight - 12;
            if (Theme.ReduceMotion) return;
            slide.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(80, 0, TimeSpan.FromMilliseconds(260)) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } });
        };
        var timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(3.2) };
        timer.Tick += (_, _) =>
        {
            timer.Stop();
            if (Theme.ReduceMotion) { Close(); return; }
            var away = new DoubleAnimation(1, 0, TimeSpan.FromMilliseconds(260));
            away.Completed += (_, _) => Close();
            BeginAnimation(OpacityProperty, away);
        };
        timer.Start();
        Closed += (_, _) => { timer.Stop(); if (_current == this) _current = null; };
    }
}
