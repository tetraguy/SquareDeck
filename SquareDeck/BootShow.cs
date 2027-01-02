using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using System.Windows.Threading;
using SquareDeck.Services;

namespace SquareDeck;

/// <summary>
/// The startup animation, shown first, while SquareDeck loads. It used to be part of the launcher's own window, so it
/// could only begin once that window had been built. Now it has a full-screen window and a thread of its own: it's on
/// screen and moving within a moment of starting, and the launcher is made behind it. It leaves when both are done: the
/// animation has played to its end (and stayed its second), and the first games are on Home. The last picture is then
/// handed to the launcher, which fades it away.
/// </summary>
public sealed class BootShow
{
    /// <summary>The one on screen now, or null.</summary>
    public static BootShow? Current { get; private set; }

    private readonly string _video;   // a video to play, or ""
    private readonly string _style;   // else the built-in animation
    private readonly Color _back, _front, _accent, _tile;
    private readonly Stopwatch _time = Stopwatch.StartNew();
    private readonly ManualResetEventSlim _shown = new(false);
    private readonly int _left, _top, _width, _height;
    private readonly double _tall;
    private volatile bool _late;

    // Its own thread's.
    private Dispatcher? _dispatcher;
    private HwndSource? _source;
    private Grid? _stage;
    private MediaElement? _player;
    private bool _played, _ready, _handing, _closed;

    /// <summary>The last picture, for the launcher to show in its place (null: it couldn't be taken). Raised on the launcher's thread.</summary>
    public event Action<ImageSource?>? HandOver;

    /// <summary>A video with its own sound (the startup chime isn't played over it).</summary>
    public bool IsVideo => _video.Length > 0;

    private BootShow(string video, string style, string aspect)
    {
        _video = video;
        _style = style;
        static Color Of(string key, Color otherwise) => (Application.Current.Resources[key] as SolidColorBrush)?.Color ?? otherwise;
        _back = Of("BgBrush", Colors.Black);
        _front = Of("FgBrush", Colors.White);
        _accent = Of("AccentBrush", Colors.DeepSkyBlue);
        _tile = Of("TileBrush", Colors.DimGray);
        _left = _top = 0;
        _width = Math.Max(1, GetSystemMetrics(0));
        _height = Math.Max(1, GetSystemMetrics(1));
        _tall = aspect == "16:10" || aspect == "auto" && (double)_width / _height < 1.68 ? 800 : 720; // as the launcher lays itself out (ApplyAspect)
    }

    /// <summary>
    /// Shows it, before the launcher's window is made. Null when there's nothing to show (turned off, or reduced motion
    /// without a video) or it couldn't be: the launcher then plays its startup animation itself, as before.
    /// </summary>
    public static BootShow? Start(Settings settings)
    {
        try
        {
            if (!settings.StartupIntro) return null;
            // The look first: the animation is drawn in its colors.
            Labs.Attach(settings);
            Theme.Apply(settings);
            string video = settings.BootVideo.Length > 0 && File.Exists(settings.BootVideo) ? settings.BootVideo
                : settings.BootAnimation == "armoury" && !Theme.ReduceMotion && File.Exists(MainWindow.ArmouryIntroPath) ? MainWindow.ArmouryIntroPath : "";
            if (video.Length == 0 && Theme.ReduceMotion) return null;
            // What the launcher keeps for all its windows is made here, on its own thread, before the other one uses it.
            System.Runtime.CompilerServices.RuntimeHelpers.RunClassConstructor(typeof(MainWindow).TypeHandle);

            var show = new BootShow(video, settings.BootAnimation, settings.AspectRatio);
            var thread = new Thread(show.Run) { IsBackground = true, Priority = ThreadPriority.AboveNormal, Name = "SquareDeck startup animation" };
            thread.SetApartmentState(ApartmentState.STA);
            thread.Start();
            // A busy device can take longer to get its first picture out. Once its window is made the launcher goes on, and
            // the animation shows as soon as it can. (It used to be given up after two and a half seconds.)
            bool shown = show._shown.Wait(2500) || show._source == null && show._shown.Wait(5000);
            if (show._source == null)
            {
                show._late = true; // if it still gets there, it goes again
                show.Drop();
                return null;
            }
            Current = show;
            Note(shown ? "animation on screen" : "animation on its way");
            if (!show.IsVideo)
            {
                UiSound.Configure(settings);
                UiSound.Startup();
            }
            return show;
        }
        catch (Exception ex)
        {
            CrashLog.Write("Startup animation", ex);
            return null;
        }
    }

    // ---------------------------------------------------------------- its own thread

    private void Run()
    {
        try
        {
            _dispatcher = Dispatcher.CurrentDispatcher;
            _dispatcher.UnhandledException += (_, args) =>
            {
                CrashLog.Write("Startup animation", args.Exception);
                args.Handled = true;
                _played = true;
                Leave();
            };
            Loc.Quiet = true;             // nothing here to translate, and its bookkeeping belongs to the launcher's thread
            MainWindow.BootAccent = _accent;

            const int Popup = unchecked((int)0x80000000), Visible = 0x10000000, Topmost = 0x8, ToolWindow = 0x80, NoActivate = 0x08000000;
            var parameters = new HwndSourceParameters("SquareDeck")
            {
                WindowStyle = Popup, ExtendedWindowStyle = Topmost | ToolWindow | NoActivate,
                PositionX = _left, PositionY = _top, Width = _width, Height = _height
            };
            _source = new HwndSource(parameters);
            _source.CompositionTarget!.BackgroundColor = IsVideo ? Colors.Black : _back;

            _stage = new Grid { Width = 1280, Height = _tall, ClipToBounds = true };
            var root = new Grid { Background = IsVideo ? Brushes.Black : new SolidColorBrush(_back), Cursor = System.Windows.Input.Cursors.None };
            TextOptions.SetTextFormattingMode(root, TextFormattingMode.Ideal);
            System.Windows.Documents.TextElement.SetFontFamily(root, new FontFamily("Segoe UI"));
            root.Resources["BgBrush"] = new SolidColorBrush(_back);
            root.Resources["FgBrush"] = new SolidColorBrush(_front);
            root.Resources["AccentBrush"] = new SolidColorBrush(_accent);
            root.Resources["TileBrush"] = new SolidColorBrush(_tile);
            root.Children.Add(new Viewbox { Stretch = Stretch.Uniform, Child = _stage });
            root.MouseDown += (_, _) => SkipHere();
            root.TouchDown += (_, _) => SkipHere();
            _source.RootVisual = root;

            if (IsVideo) PlayVideo();
            else
            {
                _stage.Children.Add(MainWindow.BuildIntro(_style, out int total));
                After(total + MainWindow.IntroHoldMs, Played);
            }
            if (_late) { CloseHere(); return; }
            ShowWindow(_source.Handle, 8 /*SW_SHOWNA*/);
            // On screen: the launcher can go on (its work would otherwise compete with this first picture).
            _dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(_shown.Set));
            // Never left in front of a launcher that doesn't get ready.
            After(60000, () => { _played = _ready = true; Leave(); });
            Dispatcher.Run();
        }
        catch (Exception ex)
        {
            CrashLog.Write("Startup animation", ex);
            CloseHere();
        }
        finally { _shown.Set(); }
    }

    private static void After(int ms, Action then)
    {
        var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(ms) };
        timer.Tick += (_, _) => { timer.Stop(); then(); };
        timer.Start();
    }

    private void PlayVideo()
    {
        _player = new MediaElement { LoadedBehavior = MediaState.Manual, UnloadedBehavior = MediaState.Close, Stretch = Stretch.Uniform, Source = new Uri(_video) };
        _player.MediaFailed += (_, _) => Played();
        _player.MediaEnded += (_, _) =>
        {
            try { _player.Pause(); } catch (Exception) { } // its last picture stays
            After(MainWindow.IntroHoldMs, Played);
        };
        _stage!.Children.Add(_player);
        _player.Play();
        After(30000, Played); // a long or stuck video doesn't hold the launcher
    }

    /// <summary>The animation is over. Still loading: a few dots say so.</summary>
    private void Played()
    {
        if (_played) return;
        _played = true;
        if (_ready) Leave();
        else After(600, () => { if (!_handing && !_closed) Waiting(); });
    }

    private void Waiting()
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(0, 0, 0, 64) };
        for (int i = 0; i < 3; i++)
        {
            var dot = new Ellipse { Width = 10, Height = 10, Margin = new Thickness(6), Fill = new SolidColorBrush(_accent), Opacity = 0.2 };
            if (Theme.ReduceMotion) dot.Opacity = 0.7;
            else dot.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0.2, 1, TimeSpan.FromMilliseconds(520)) { BeginTime = TimeSpan.FromMilliseconds(i * 170), AutoReverse = true, RepeatBehavior = RepeatBehavior.Forever });
            row.Children.Add(dot);
        }
        _waiting = row;
        _stage!.Children.Add(row);
    }

    private UIElement? _waiting;

    private void SkipHere()
    {
        if (_played) return;
        try { _player?.Stop(); } catch (Exception) { }
        Played();
    }

    /// <summary>Both are done: the last picture goes to the launcher, which says when it shows it.</summary>
    private void Leave()
    {
        if (!_played || !_ready || _handing || _closed) return;
        _handing = true;
        ImageSource? last = null;
        try
        {
            if (_waiting != null) _stage!.Children.Remove(_waiting);
            _stage!.UpdateLayout();
            double scale = Math.Clamp(_width / 1280.0, 1, 2);
            var picture = new RenderTargetBitmap((int)Math.Round(1280 * scale), (int)Math.Round(_tall * scale), 96 * scale, 96 * scale, PixelFormats.Pbgra32);
            picture.Render(_stage);
            picture.Freeze();
            last = picture;
        }
        catch (Exception ex) { CrashLog.Write("Startup animation", ex); }
        After(3000, CloseHere); // the launcher answers in a moment; if it doesn't, this still goes
        Application.Current?.Dispatcher.BeginInvoke(new Action(() =>
        {
            if (ReferenceEquals(Current, this)) Current = null;
            HandOver?.Invoke(last);
        }));
    }

    private void CloseHere()
    {
        if (_closed) return;
        _closed = true;
        try { _player?.Close(); } catch (Exception) { }
        try { _source?.Dispose(); } catch (Exception) { }
        _dispatcher?.BeginInvokeShutdown(DispatcherPriority.Normal);
    }

    // ---------------------------------------------------------------- from the launcher

    private void Post(Action what)
    {
        try { _dispatcher?.BeginInvoke(what); } catch (Exception) { }
    }

    /// <summary>The launcher is ready to be seen.</summary>
    public void Ready() => Post(() => { _ready = true; Leave(); });

    /// <summary>A button was pressed: the animation doesn't have to play to its end.</summary>
    public void Skip() => Post(SkipHere);

    /// <summary>The launcher shows the last picture now: this window can go.</summary>
    public void Drop() => Post(CloseHere);

    /// <summary>The launcher's window opened on another screen: this one moves over it.</summary>
    public void Cover(IntPtr window)
    {
        var info = new MonitorInfo { Size = Marshal.SizeOf<MonitorInfo>() };
        if (!GetMonitorInfo(MonitorFromWindow(window, 2), ref info)) return;
        var r = info.Monitor;
        Post(() =>
        {
            if (_source == null || _closed) return;
            const uint NoActivate = 0x10;
            SetWindowPos(_source.Handle, new IntPtr(-1), r.Left, r.Top, r.Right - r.Left, r.Bottom - r.Top, NoActivate);
        });
    }

    // ---------------------------------------------------------------- how long starting takes

    private static readonly List<string> Times = new();

    /// <summary>A step of starting up, with the time since SquareDeck was opened (startup.log keeps the last few starts).</summary>
    public static void Note(string step)
    {
        try
        {
            double seconds = (DateTime.Now - Process.GetCurrentProcess().StartTime).TotalSeconds;
            lock (Times) Times.Add($"{seconds,6:0.00} s  {step}");
        }
        catch (Exception) { }
    }

    public static void SaveNotes()
    {
        string speed = ProcessSpeed.Describe(); // asked here: part of it belongs to the interface's thread
        _ = Task.Run(() => SaveNotes(speed));
    }

    private static void SaveNotes(string speed)
    {
        try
        {
            string file = System.IO.Path.Combine(Settings.DataDir, "startup.log");
            List<string> now;
            lock (Times) { now = Times.ToList(); Times.Clear(); }
            if (now.Count == 0) return;
            var lines = File.Exists(file) ? File.ReadAllLines(file).TakeLast(260).ToList() : new List<string>();
            lines.Add($"{DateTime.Now:yyyy-MM-dd HH:mm:ss}  SquareDeck {Updater.Current}");
            lines.AddRange(now);
            lines.Add("   Given by Windows at first: " + ProcessSpeed.AtStart);
            lines.Add("   Now: " + speed);
            File.WriteAllLines(file, lines);
        }
        catch (Exception) { }
    }

    // ---------------------------------------------------------------- Windows

    [StructLayout(LayoutKind.Sequential)] private struct Area { public int Left, Top, Right, Bottom; }
    [StructLayout(LayoutKind.Sequential)] private struct MonitorInfo { public int Size; public Area Monitor, Work; public uint Flags; }
    [DllImport("user32.dll")] private static extern int GetSystemMetrics(int index);
    [DllImport("user32.dll")] private static extern bool ShowWindow(IntPtr window, int command);
    [DllImport("user32.dll")] private static extern IntPtr MonitorFromWindow(IntPtr window, uint flags);
    [DllImport("user32.dll")] private static extern bool GetMonitorInfo(IntPtr monitor, ref MonitorInfo info);
    [DllImport("user32.dll")] private static extern bool SetWindowPos(IntPtr window, IntPtr after, int x, int y, int width, int height, uint flags);
}
