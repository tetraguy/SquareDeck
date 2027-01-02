using System.Runtime.InteropServices;
using System.Threading;
using System.Windows;

namespace SquareDeck;

public partial class App : Application
{
    /// <summary>Started a second time: the copy already running brings itself to the front instead.</summary>
    public static readonly int ShowExistingMessage = RegisterWindowMessage("SquareDeck.ShowExisting");

    /// <summary>The Game Bar widget pressed "Start SquareDeck" while SquareDeck was already open.</summary>
    public static readonly int WidgetWakeMessage = RegisterWindowMessage("SquareDeck.WidgetWake");

    /// <summary>Passed when SquareDeck restarts itself, so the new copy waits for the old one to close.</summary>
    public const string RestartArgument = "--restart";

    private Mutex? _single;
    private bool _owns;

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int RegisterWindowMessage(string name);

    [DllImport("user32.dll")]
    private static extern bool PostMessage(IntPtr window, int message, IntPtr wParam, IntPtr lParam);

    [DllImport("user32.dll")]
    private static extern bool AllowSetForegroundWindow(int processId);

    public App()
    {
        // Touch: Windows' modern pointer input instead of the old tablet stack, for quicker, smoother touch scrolling.
        AppContext.SetSwitch("Switch.System.Windows.Input.Stylus.EnablePointerSupport", true);
        // Handhelds with Modern Standby can wake with WPF still believing there's no screen: it then draws nothing at all.
        AppContext.SetSwitch("Switch.System.Windows.Media.ShouldRenderEvenWhenNoDisplayDevicesAreAvailable", true);
    }

    /// <summary>Closes other SquareDeck processes older than this one; true if any were closed.</summary>
    private static bool ReplaceOlderCopies()
    {
        bool replaced = false;
        int me = Environment.ProcessId;
        var mine = SquareDeck.Services.Updater.Current;
        foreach (var p in System.Diagnostics.Process.GetProcessesByName("SquareDeck"))
        {
            try
            {
                if (p.Id == me || p.MainModule?.FileName is not { } path) continue;
                var info = System.Diagnostics.FileVersionInfo.GetVersionInfo(path);
                if (new Version(info.FileMajorPart, info.FileMinorPart, info.FileBuildPart) >= mine) continue;
                p.Kill();
                p.WaitForExit(5000);
                replaced = true;
            }
            catch (Exception) { } // another user's, or already gone
            finally { p.Dispose(); }
        }
        return replaced;
    }

    /// <summary>
    /// Where Windows asked SquareDeck to go when it started it: "library" (Game Bar's Library button, when SquareDeck is
    /// Xbox mode's home app), "home" (its Home button, or SquareDeck started again as the home app), or "" (nothing).
    /// </summary>
    public static string StartRequest { get; private set; } = "";

    /// <summary>
    /// Reads how SquareDeck was started: its command line, and (when Windows starts it as Xbox mode's home app) the
    /// activation Windows hands the package, each written to launches.log so what Game Bar sends can be checked.
    /// </summary>
    private static string ReadRequest(string[] args)
    {
        var seen = new List<string>(args);
        try
        {
            // Started as the packaged home app: Windows' own description of the start (a launch with arguments, or a link).
            var activated = global::Windows.ApplicationModel.AppInstance.GetActivatedEventArgs();
            if (activated != null)
            {
                seen.Add("kind=" + activated.Kind);
                if (activated is global::Windows.ApplicationModel.Activation.ILaunchActivatedEventArgs launch && !string.IsNullOrEmpty(launch.Arguments)) seen.Add("args=" + launch.Arguments);
                if (activated is global::Windows.ApplicationModel.Activation.IProtocolActivatedEventArgs link && link.Uri != null) seen.Add("uri=" + link.Uri);
            }
        }
        catch (Exception) { } // not started as a package
        string all = string.Join(" ", seen);
        try
        {
            string log = System.IO.Path.Combine(SquareDeck.Services.Settings.DataDir, "launches.log");
            System.IO.Directory.CreateDirectory(SquareDeck.Services.Settings.DataDir);
            var lines = System.IO.File.Exists(log) ? System.IO.File.ReadAllLines(log).TakeLast(40).ToList() : new List<string>();
            lines.Add($"{DateTime.Now:yyyy-MM-dd HH:mm:ss}  {(all.Length == 0 ? "(no arguments)" : all)}");
            System.IO.File.WriteAllLines(log, lines);
        }
        catch (Exception) { }
        if (all.Contains("library", StringComparison.OrdinalIgnoreCase)) return "library";
        if (all.Contains("background", StringComparison.OrdinalIgnoreCase) || all.Contains(RestartArgument)) return "";
        return SquareDeck.Services.HomeApp.IsHomeApp ? "home" : "";
    }

    /// <summary>
    /// The widget step of an update (started by the update screen once the new SquareDeck is installed): when the
    /// widget is installed and the new SquareDeck brings a newer one, it's updated now, so both are done in one go
    /// instead of a pop-up asking later. Each step is written to <paramref name="statusFile"/> for the update screen
    /// ("step|id|percent|detail"), then the outcome: "ok|version", "skip" or "fail|why". A widget that isn't installed
    /// is left alone (installing it for the first time is still offered, since it asks an administrator).
    /// </summary>
    private void RunWidgetUpdate(string? statusFile)
    {
        ShutdownMode = ShutdownMode.OnExplicitShutdown;
        void Write(string line)
        {
            if (string.IsNullOrEmpty(statusFile)) return;
            try { System.IO.File.WriteAllText(statusFile, line); } catch (Exception) { }
        }
        _ = Task.Run(async () =>
        {
            try
            {
                var installed = SquareDeck.Services.WidgetInstaller.InstalledVersion();
                var package = SquareDeck.Services.WidgetInstaller.Find();
                if (package == null || installed == null || installed >= package.Version) Write("skip");
                else
                {
                    var progress = new InlineProgress<SquareDeck.Services.WidgetInstaller.Step>(s =>
                        Write($"step|{s.Id}|{(s.Percent ?? -1).ToString(System.Globalization.CultureInfo.InvariantCulture)}|{s.Detail}"));
                    var (ok, message) = await SquareDeck.Services.WidgetInstaller.InstallAsync(package, progress);
                    Write(ok ? "ok|" + package.Version : "fail|" + message.Replace('|', '/'));
                }
            }
            catch (Exception ex) { Write("fail|" + ex.Message.Replace('|', '/')); }
            Dispatcher.Invoke(Shutdown);
        });
    }

    /// <summary>Progress reported straight away on the reporting thread (there's no window to post it to).</summary>
    private sealed class InlineProgress<T> : IProgress<T>
    {
        private readonly Action<T> _report;
        public InlineProgress(Action<T> report) => _report = report;
        public void Report(T value) => _report(value);
    }

    /// <summary>Run by the updater after SquareDeck itself has installed: updates the Game Bar widget too, with no window.</summary>
    public const string WidgetUpdateArgument = "--update-widget";

    /// <summary>The Language setting, read straight from settings.json ("" when it isn't set or can't be read).</summary>
    private static string ReadLanguage()
    {
        try
        {
            string file = System.IO.Path.Combine(SquareDeck.Services.Settings.DataDir, "settings.json");
            if (!System.IO.File.Exists(file)) return "";
            using var doc = System.Text.Json.JsonDocument.Parse(System.IO.File.ReadAllText(file));
            return doc.RootElement.TryGetProperty("Language", out var v) && v.ValueKind == System.Text.Json.JsonValueKind.String ? v.GetString() ?? "" : "";
        }
        catch (Exception) { return ""; }
    }

    protected override void OnStartup(StartupEventArgs e)
    {
        // The frame counter's counting copy (started by its Windows task): no window, nothing else loaded.
        if (e.Args.Contains(SquareDeck.Screens.FrameCounter.HelperArgument))
        {
            SquareDeck.Screens.FrameCounter.RunHelper();
            Environment.Exit(0);
            return;
        }
        // Left in sign-in by an earlier version (it answered the buttons with SquareDeck closed): taken out, and nothing opens.
        if (e.Args.Contains(SquareDeck.Services.ButtonHelper.Argument))
        {
            SquareDeck.Services.ButtonHelper.Forget();
            Environment.Exit(0);
            return;
        }
        // 9.4.2: no tooltips anywhere (the little white boxes repeating a tile's name). ToolTip is still read as a
        // button's name in places (Home's footer hints), so only showing it is stopped.
        EventManager.RegisterClassHandler(typeof(FrameworkElement), FrameworkElement.ToolTipOpeningEvent,
            new System.Windows.Controls.ToolTipEventHandler((_, args) => args.Handled = true));
        int widgetAt = Array.IndexOf(e.Args, WidgetUpdateArgument);
        if (widgetAt >= 0)
        {
            RunWidgetUpdate(widgetAt + 1 < e.Args.Length ? e.Args[widgetAt + 1] : null);
            return;
        }
        SquareDeck.Services.ProcessSpeed.Full(first: true);
        StartRequest = ReadRequest(e.Args);
        // Only one SquareDeck at a time (per Windows user).
        _single = new Mutex(true, @"Local\SquareDeck.SingleInstance", out bool created);
        _owns = created;
        if (!created)
        {
            bool restarting = e.Args.Contains(RestartArgument);
            try { _owns = _single.WaitOne(restarting ? TimeSpan.FromSeconds(15) : TimeSpan.FromMilliseconds(800)); }
            catch (AbandonedMutexException) { _owns = true; } // the earlier copy crashed: take over
        }
        // A newer SquareDeck takes over from an older copy that's still open (after a rebuild or an update) instead of
        // handing over to it, so the newest build is always the one running.
        if (!_owns && ReplaceOlderCopies())
        {
            try { _owns = _single.WaitOne(TimeSpan.FromSeconds(10)); }
            catch (AbandonedMutexException) { _owns = true; }
        }
        // Started by the Game Bar widget (squaredeck:background): start out of the way, so the game stays in front.
        bool background = e.Args.Any(a => a.StartsWith("squaredeck:", StringComparison.OrdinalIgnoreCase) && a.Contains("background", StringComparison.OrdinalIgnoreCase));
        if (!_owns && background)
        {
            // Already running: it reopens its connection for the widget (and turns it on), and stays where it is.
            PostMessage((IntPtr)0xFFFF, WidgetWakeMessage, IntPtr.Zero, IntPtr.Zero);
            Shutdown();
            return;
        }
        if (!_owns)
        {
            // Let the running copy take the foreground, ask it to come forward, and leave.
            const int AnyProcess = -1;
            AllowSetForegroundWindow(AnyProcess);
            // 1: go Home, 2: open the Library (Game Bar's buttons in Xbox mode), 0: just come forward.
            PostMessage((IntPtr)0xFFFF, ShowExistingMessage, (IntPtr)(StartRequest == "library" ? 2 : StartRequest == "home" ? 1 : 0), IntPtr.Zero);
            Shutdown();
            return;
        }

        // The language (Windows' own, or the one chosen in Settings), before anything is shown.
        SquareDeck.Services.Loc.Init(ReadLanguage());

        // This copy stays: the library, play time and achievements start loading in the background now (9.0.1).
        SquareDeck.Services.StartupLoads.Begin();

        // Anything that goes wrong is written to crash.log. Errors on the interface thread are caught, so one
        // broken page or menu doesn't take the whole launcher down.
        DispatcherUnhandledException += (_, args) =>
        {
            SquareDeck.Services.CrashLog.Write("Interface", args.Exception);
            args.Handled = true;
        };
        AppDomain.CurrentDomain.UnhandledException += (_, args) =>
        {
            if (args.ExceptionObject is Exception ex) SquareDeck.Services.CrashLog.Write("Background", ex);
            if (args.IsTerminating) try { SquareDeck.Services.SafeFile.Flush(); } catch (Exception) { } // what was waiting to be saved
        };
        TaskScheduler.UnobservedTaskException += (_, args) =>
        {
            SquareDeck.Services.CrashLog.Write("Task", args.Exception);
            args.SetObserved();
        };

        base.OnStartup(e);
        SquareDeck.Services.Perf.CapFrameRate(SquareDeck.Services.StartupLoads.ReadSettings()); // must happen before any animation exists
        // The startup animation first, in a window of its own, while the launcher is made behind it.
        if (!background) BootShow.Start(SquareDeck.Services.StartupLoads.ReadSettings());
        // The squaredeck: link (the Game Bar widget's "Start SquareDeck"), registered at every start, so it points at
        // this copy even after SquareDeck moves, and whether or not the widget connection is on.
        SquareDeck.Services.WidgetBridge.RegisterProtocol();
        var window = new MainWindow();
        MainWindow = window;
        BootShow.Note("launcher made");
        window.Show();
        BootShow.Note("launcher shown");
        // Minimized straight after showing (WPF refuses to show a maximized window without activating it).
        if (background)
            window.Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Loaded, new Action(() => window.WindowState = WindowState.Minimized));
        // Started by Game Bar's Library button: the Library opens once the launcher has settled.
        else if (StartRequest == "library") window.GameBarGo("library", fresh: true);
        // Nothing of SquareDeck stays running once it's closed: the background copy an earlier version could start goes.
        _ = Task.Run(SquareDeck.Services.ButtonHelper.Forget);
    }

    protected override void OnExit(ExitEventArgs e)
    {
        if (_owns)
        {
            try { _single?.ReleaseMutex(); } catch (Exception) { }
        }
        _single?.Dispose();
        base.OnExit(e);
    }
}
