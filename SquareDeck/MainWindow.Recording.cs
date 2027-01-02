using System.IO;
using System.Runtime.InteropServices;
using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;
using System.Windows.Threading;
using SquareDeck.Screens;
using SquareDeck.Services;

namespace SquareDeck;

/// <summary>
/// Recording the screen with SquareDeck itself (Services/ScreenRecorder.cs): started from the Game Bar widget, the in-game
/// menu, an Ally button set to "Start or stop recording" or the recording shortcut. A countdown shows first, then a small
/// counter with Pause and Stop, neither of them in the video. It's stopped from any of the same places, or from the counter.
/// The videos go with the other captures, named after the game.
/// </summary>
public partial class MainWindow
{
    // ================================================================ the choices

    public static readonly (string Id, string Name)[] RecordCombos =
    {
        ("view+rb", "View + RB"), ("view+lb", "View + LB"), ("view+y", "View + Y"), ("menu+rb", "Menu + RB"), ("l3+r3", "L3 + R3 (both sticks)"), ("lb+rb+menu", "LB + RB + Menu"), ("none", "None"),
    };

    public static readonly (string Id, string Name)[] RecordKeys =
    {
        ("ctrl+alt+r", "Ctrl + Alt + R"), ("ctrl+shift+f9", "Ctrl + Shift + F9"), ("alt+f10", "Alt + F10"), ("f8", "F8"), ("none", "None"),
    };

    public static readonly (string Id, string Name)[] RecordCounters =
    {
        ("topright", "Top right"), ("topleft", "Top left"), ("bottomright", "Bottom right"), ("bottomleft", "Bottom left"), ("off", "Hidden"),
    };

    public static readonly (string Id, string Name)[] RecordQualities =
    {
        ("standard", "1080p, 30 FPS"), ("high", "High, 60 FPS"), ("best", "Best, 60 FPS"),
    };

    public static readonly (string Id, string Name)[] RecordCountdowns = { ("3", "3 seconds"), ("5", "5 seconds"), ("10", "10 seconds") };

    private (string What, (string Id, string Name)[] Choices, string Now)[] RecordChoices() => new[]
    {
        ("combo", RecordCombos, Settings.RecordCombo), ("key", RecordKeys, Settings.RecordKey), ("counter", RecordCounters, Settings.RecordCounter),
        ("quality", RecordQualities, Settings.RecordQuality), ("countdown", RecordCountdowns, Settings.RecordCountdown.ToString()),
    };

    /// <summary>Changes one of the recording settings; null as the value goes to the next choice.</summary>
    public void SetRecording(string what, string? id)
    {
        var (found, choices, now) = RecordChoices().FirstOrDefault(c => c.What == what);
        if (found == null) return;
        int at = Array.FindIndex(choices, c => c.Id == (id ?? now));
        if (id != null && at < 0) return;
        string pick = id ?? choices[(at + 1) % choices.Length].Id;
        switch (what)
        {
            case "combo": Settings.RecordCombo = pick; break;
            case "key":
                Settings.RecordKey = pick;
                if (!ApplyRecordKey()) Note("Another app already uses that shortcut");
                break;
            case "counter": Settings.RecordCounter = pick; _recordOverlay?.Place(pick); break;
            case "quality": Settings.RecordQuality = pick; break;
            case "countdown": Settings.RecordCountdown = int.Parse(pick); break;
        }
        Settings.Save();
        WidgetBridge.Nudge();
    }

    // ================================================================ recording

    private ScreenRecorder? _recorder;
    private RecordingOverlay? _recordOverlay;
    private CancellationTokenSource? _recordCountdown;
    private DispatcherTimer? _recordTick;
    private Task? _recordStopping;
    private string _recordState = "off"; // "countdown", "on", "paused", "saving"
    private string _recordFile = "", _recordName = "", _recordKey = "";
    private int _recordGone;

    /// <summary>"off", "countdown", "on", "paused" or "saving".</summary>
    public string RecordState => _recordState;

    private void SetRecordState(string state)
    {
        _recordState = state;
        WidgetBridge.Nudge();
        _quickMenu?.RecordingChanged();
    }

    /// <summary>Starts a recording, or ends the one going on. During the countdown it calls it off.</summary>
    public void ToggleRecording(bool barOpen = false)
    {
        if (_recordState == "off") _ = StartRecordingAsync(barOpen);
        else if (_recordState == "countdown") _recordCountdown?.Cancel();
        else if (_recordState is "on" or "paused") _ = StopRecordingAsync();
    }

    private async Task StartRecordingAsync(bool barOpen)
    {
        if (_recordState != "off") return;
        SetRecordState("countdown");
        var cancel = _recordCountdown = new CancellationTokenSource();
        ScreenRecorder? recorder = null;
        Task? ready = null;
        string part = "";
        try
        {
            if (barOpen)
            {
                ToggleGameBar(); // Game Bar would be in the picture, and over the countdown
                await Task.Delay(600);
            }
            var game = AllGames.FirstOrDefault(g => g.IsRunning && g.IsGame)?.Actual;
            _recordName = IsActive ? "SquareDeck" : game?.OriginalName is { Length: > 0 } own ? own : game?.Name ?? FrontName();
            _recordKey = IsActive ? "" : game?.Key ?? "";
            _recordGone = 0;
            string folder = CapturesScreen.Folder;
            if (!await Task.Run(() => { Directory.CreateDirectory(folder); return ScreenRecorder.HasRoom(folder); }))
            {
                ScreenshotNotice.Show("Not recording", "There's less than 1 GB free on the disk", null, "\uE7BA");
                return;
            }
            _recordFile = ScreenGrab.FileFor(folder, _recordName, DateTime.Now, ".mp4");
            part = _recordFile + ".part";
            IntPtr monitor = RecordingOverlay.MonitorInFront();
            recorder = new ScreenRecorder(part, monitor, ScreenRecorder.For(Settings.RecordQuality));
            // Made ready while the countdown runs, so it starts exactly when it ends.
            ready = Task.Run(recorder.Open);

            _recordOverlay = new RecordingOverlay(monitor, () => ToggleRecording(), PauseRecording);
            _recordOverlay.Show();
            try
            {
                for (int n = Math.Clamp(Settings.RecordCountdown, 1, 10); n > 0; n--)
                {
                    _recordOverlay.Count(n);
                    UiSound.Move();
                    await Task.Delay(1000, cancel.Token);
                }
            }
            catch (OperationCanceledException) { }
            bool failed = false;
            try { await ready; }
            catch (Exception ex)
            {
                CrashLog.Write("Recorder", ex);
                failed = true;
            }
            if (failed || cancel.IsCancellationRequested)
            {
                _recordOverlay.Close();
                _recordOverlay = null;
                if (!failed) await Task.Run(recorder.Stop);
                Forget(part);
                if (failed && !cancel.IsCancellationRequested)
                {
                    // Something this device's graphics can't do this way: Game Bar has a try.
                    ScreenshotNotice.Show("SquareDeck couldn't record", "Xbox Game Bar records instead. Stop it there", null, "\uE7BA");
                    CaptureGame("IHKID_TOGGLE_GAME_RECORDING");
                }
                return;
            }
            recorder.Ended += () => Dispatcher.BeginInvoke(() => { if (_recorder == recorder) _ = StopRecordingAsync(); });
            _recorder = recorder;
            recorder.Begin();
            SetRecordState("on");
            _recordOverlay.Counter(Settings.RecordCounter);
            if (_recordTick == null)
            {
                _recordTick = new DispatcherTimer(DispatcherPriority.Normal) { Interval = TimeSpan.FromMilliseconds(500) };
                _recordTick.Tick += (_, _) => RecordTick();
            }
            _recordTick.Start();
            if (recorder.Problem != null) _ = StopRecordingAsync(); // ended before anyone was listening
        }
        catch (Exception ex)
        {
            CrashLog.Write("Recorder", ex);
            _recordOverlay?.Close();
            _recordOverlay = null;
            if (recorder != null && _recorder == null)
            {
                try { if (ready != null) await ready; await Task.Run(recorder.Stop); } catch (Exception) { }
                Forget(part);
            }
            ScreenshotNotice.Show("The recording didn't start", ex.Message, null, "\uE7BA");
        }
        finally
        {
            _recordCountdown = null;
            cancel.Dispose();
            if (_recordState == "countdown") SetRecordState("off");
        }
    }

    private static void Forget(string file)
    {
        _ = Task.Run(async () =>
        {
            for (int i = 0; i < 5; i++)
            {
                try { if (File.Exists(file)) File.Delete(file); return; }
                catch (Exception) { await Task.Delay(500); }
            }
        });
    }

    /// <summary>Pauses the recording, or goes on with it. What happens meanwhile isn't in the video.</summary>
    public void PauseRecording()
    {
        if (_recorder == null || _recordState is not ("on" or "paused")) return;
        if (_recordState == "on") { _recorder.Pause(); SetRecordState("paused"); }
        else { _recorder.Resume(); SetRecordState("on"); }
        _recordOverlay?.Time(_recorder.Length, _recorder.Paused);
    }

    private void RecordTick()
    {
        if (_recorder == null) { _recordTick?.Stop(); return; }
        _recordOverlay?.Time(_recorder.Length, _recorder.Paused);
        // The game was closed: so is its recording.
        if (_recordKey.Length == 0) return;
        bool gone = AllGames.FirstOrDefault(g => g.Key == _recordKey) is not { IsRunning: true };
        _recordGone = gone ? _recordGone + 1 : 0;
        if (_recordGone >= 4) _ = StopRecordingAsync();
    }

    /// <summary>Ends the recording and saves it. Fine to call when there's none.</summary>
    public Task StopRecordingAsync()
    {
        if (_recordState == "countdown") _recordCountdown?.Cancel();
        if (_recorder == null) return _recordStopping ?? Task.CompletedTask;
        return _recordStopping = FinishRecordingAsync();
    }

    private async Task FinishRecordingAsync()
    {
        var recorder = _recorder!;
        _recorder = null;
        _recordTick?.Stop();
        string file = _recordFile, name = _recordName;
        var length = recorder.Length;
        SetRecordState("saving");
        _recordOverlay?.Saving();
        try
        {
            bool saved = await Task.Run(() => FinishRecording(recorder, file));
            _recordOverlay?.Close();
            _recordOverlay = null;
            if (saved)
            {
                UiSound.Toast();
                ScreenshotNotice.Show(recorder.Problem is { } why ? Loc.T("Recording saved") + ": " + Loc.T(why) : "Recording saved", name + "  ·  " + RecordingOverlay.Clock(length), null, "\uE714", keep: true);
            }
            else ScreenshotNotice.Show("The recording wasn't saved", recorder.Problem ?? "Nothing was recorded", null, "\uE7BA");
        }
        catch (Exception ex)
        {
            CrashLog.Write("Recorder", ex);
            _recordOverlay?.Close();
            _recordOverlay = null;
            ScreenshotNotice.Show("The recording wasn't saved", ex.Message, null, "\uE7BA");
        }
        finally
        {
            _recordStopping = null;
            SetRecordState("off");
        }
    }

    private static bool FinishRecording(ScreenRecorder recorder, string file)
    {
        string part = file + ".part";
        if (!recorder.Stop())
        {
            Forget(part);
            return false;
        }
        File.Move(part, file);
        return true;
    }

    /// <summary>SquareDeck is closing: the recording is finished first, so the video isn't lost.</summary>
    private void EndRecordingNow()
    {
        _recordCountdown?.Cancel();
        if (_recorder is { } recorder)
        {
            _recorder = null;
            string file = _recordFile;
            try { Task.Run(() => FinishRecording(recorder, file)).Wait(8000); } catch (Exception ex) { CrashLog.Write("Recorder", ex); }
        }
        else if (_recordState == "saving")
            // Being finished on another thread already: the file takes its name there, or here if that part never runs.
            for (int i = 0; i < 80 && File.Exists(_recordFile + ".part"); i++) Thread.Sleep(100);
        try { _recordOverlay?.Close(); } catch (Exception) { }
        if (_recordKeyOn && _hotkeySource != null) try { UnregisterHotKey(_hotkeySource.Handle, RecordHotkeyId); } catch (Exception) { }
    }

    // ================================================================ the shortcut

    private const int RecordHotkeyId = 0x5147;
    private bool _recordKeyOn;
    private string _recordKeyIs = "none";

    /// <summary>Registers (or removes) the system-wide key that starts and stops a recording. False when another app has it.</summary>
    private bool ApplyRecordKey()
    {
        if (_hotkeySource == null) return true; // called again once the window exists
        if (_recordKeyOn && _recordKeyIs == Settings.RecordKey) return true;
        if (_recordKeyOn) try { UnregisterHotKey(_hotkeySource.Handle, RecordHotkeyId); } catch (Exception) { }
        _recordKeyOn = false;
        _recordKeyIs = Settings.RecordKey;
        const uint Alt = 1, Control = 2, Shift = 4, NoRepeat = 0x4000;
        (uint Modifiers, uint Key)? combo = Settings.RecordKey switch
        {
            "ctrl+alt+r" => (Control | Alt, 0x52),
            "ctrl+shift+f9" => (Control | Shift, 0x78),
            "alt+f10" => (Alt, 0x79),
            "f8" => (0, 0x77),
            _ => null
        };
        if (combo == null) return true;
        try { _recordKeyOn = RegisterHotKey(_hotkeySource.Handle, RecordHotkeyId, combo.Value.Modifiers | NoRepeat, combo.Value.Key); }
        catch (Exception) { }
        return _recordKeyOn;
    }

    /// <summary>The controller's recording shortcut: over a game or any other app, and anywhere while something is recorded.</summary>
    private void PollRecordCombo(bool inFront)
    {
        if (Settings.RecordCombo == "none" || inFront && _recordState == "off") { _gamepad.ForgetCombo(); return; }
        if (_gamepad.PollCombo(Settings.RecordCombo)) ToggleRecording();
    }

    // ================================================================ the widget and the in-game menu

    private JsonObject RecordingSnapshot()
    {
        var state = new JsonObject
        {
            ["state"] = _recordState,
            ["seconds"] = (int)(_recorder?.Length.TotalSeconds ?? 0),
        };
        var settings = new JsonArray();
        foreach (var (what, choices, now) in RecordChoices())
            settings.Add(new JsonObject { ["id"] = what, ["now"] = choices.FirstOrDefault(c => c.Id == now).Name ?? choices[0].Name });
        state["settings"] = settings;
        return state;
    }

    private bool RecordingRequest(string op, JsonObject request)
    {
        string? Str(string name) { try { return request[name]?.GetValue<string>(); } catch (Exception) { return null; } }
        bool bar = false;
        try { bar = request["bar"]?.GetValue<bool>() == true; } catch (Exception) { }
        switch (op)
        {
            case "record": ToggleRecording(bar); return true;
            case "recordpause":
                if (bar && _recordState == "paused") _ = ResumeAfterBarAsync();
                else PauseRecording();
                return true;
            case "recordset" when Str("what") is { } what: SetRecording(what, Str("id")); return true;
            default: return false;
        }
    }

    private async Task ResumeAfterBarAsync()
    {
        ToggleGameBar(); // not in the video
        await Task.Delay(600);
        if (_recordState == "paused") PauseRecording();
    }
}

/// <summary>
/// What shows over the game for a recording: the countdown in the middle, then the counter with Pause and Stop in a
/// corner. It never takes the focus from the game, and isn't in the video (or in screenshots).
/// </summary>
public sealed class RecordingOverlay : Window
{
    [DllImport("user32.dll")] private static extern int GetWindowLong(IntPtr window, int index);
    [DllImport("user32.dll")] private static extern int SetWindowLong(IntPtr window, int index, int value);
    [DllImport("user32.dll")] private static extern bool SetWindowDisplayAffinity(IntPtr window, uint affinity);
    [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] private static extern IntPtr MonitorFromWindow(IntPtr window, uint flags);
    [DllImport("user32.dll")] private static extern bool GetMonitorInfo(IntPtr monitor, ref MonitorInfo info);
    [StructLayout(LayoutKind.Sequential)] private struct MonitorInfo { public int Size, Left, Top, Right, Bottom, WorkLeft, WorkTop, WorkRight, WorkBottom; public uint Flags; }

    private static readonly Color Red = Color.FromRgb(0xF0, 0x3E, 0x4D), Amber = Color.FromRgb(0xFF, 0xB0, 0x3B);

    private readonly IntPtr _monitor;
    private readonly Action _stop, _pause;
    private string _corner = "center";
    private TextBlock? _number, _time, _pauseSign;
    private ScaleTransform? _numberSize;
    private Ellipse? _dot;
    private Border? _pill;
    private int _ticks;

    /// <summary>The screen the window in front is on.</summary>
    public static IntPtr MonitorInFront() => MonitorFromWindow(GetForegroundWindow(), 2);

    public static string Clock(TimeSpan t) => t.TotalHours >= 1 ? $"{(int)t.TotalHours}:{t.Minutes:00}:{t.Seconds:00}" : $"{t.Minutes:00}:{t.Seconds:00}";

    /// <summary>Keeps a window out of recordings and screenshots (or puts it back in them).</summary>
    public static void KeepOut(Window window, bool hide)
    {
        try
        {
            var handle = new WindowInteropHelper(window).Handle;
            if (handle != IntPtr.Zero) SetWindowDisplayAffinity(handle, hide ? 0x11u : 0);
        }
        catch (Exception) { }
    }

    public RecordingOverlay(IntPtr monitor, Action stop, Action pause)
    {
        (_monitor, _stop, _pause) = (monitor, stop, pause);
        WindowStyle = WindowStyle.None;
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        Topmost = true;
        ShowInTaskbar = false;
        ShowActivated = false;
        Focusable = false;
        ResizeMode = ResizeMode.NoResize;
        SizeToContent = SizeToContent.WidthAndHeight;
        Title = "SquareDeck recording";
        Left = Top = -4000; // placed once its size is known
        SourceInitialized += (_, _) =>
        {
            const int Style = -20, ToolWindow = 0x80, NoActivate = 0x08000000;
            var handle = new WindowInteropHelper(this).Handle;
            SetWindowLong(handle, Style, GetWindowLong(handle, Style) | ToolWindow | NoActivate);
            KeepOut(this, true);
            HwndSource.FromHwnd(handle)?.AddHook(Hook);
        };
        SizeChanged += (_, _) => Place(_corner);
    }

    /// <summary>A tap or click on it leaves the game in front.</summary>
    private static IntPtr Hook(IntPtr window, int message, IntPtr a, IntPtr b, ref bool handled)
    {
        if (message != 0x0021 /*WM_MOUSEACTIVATE*/) return IntPtr.Zero;
        handled = true;
        return new IntPtr(3); // not activated, and the click still counts
    }

    private static SolidColorBrush Solid(Color c) { var b = new SolidColorBrush(c); b.Freeze(); return b; }

    // ---------------------------------------------------------------- the countdown

    public void Count(int n)
    {
        if (_number == null)
        {
            _numberSize = new ScaleTransform(1, 1);
            _number = new TextBlock
            {
                FontSize = 92, FontWeight = FontWeights.Bold, Foreground = Brushes.White, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
                RenderTransform = _numberSize, RenderTransformOrigin = new Point(0.5, 0.5)
            };
            var face = new Grid { Width = 180, Height = 180 };
            face.Children.Add(new Ellipse { Fill = Solid(Color.FromArgb(0xD8, 0x12, 0x14, 0x1C)), Stroke = Solid(Red), StrokeThickness = 6 });
            face.Children.Add(_number);
            var words = new StackPanel { Cursor = Cursors.Hand, Margin = new Thickness(16) };
            words.Children.Add(face);
            words.Children.Add(new Border
            {
                Background = Solid(Color.FromArgb(0xD8, 0x12, 0x14, 0x1C)), CornerRadius = new CornerRadius(16), Padding = new Thickness(16, 7, 16, 8), Margin = new Thickness(0, 14, 0, 0), HorizontalAlignment = HorizontalAlignment.Center,
                Child = new TextBlock { Text = "Recording starts. Tap to cancel", FontSize = 15, FontWeight = FontWeights.SemiBold, Foreground = Brushes.White }
            });
            words.MouseLeftButtonUp += (_, e) => { e.Handled = true; _stop(); };
            Content = words;
        }
        _number.Text = n.ToString();
        if (!Theme.ReduceMotion && _numberSize != null)
        {
            var pop = new DoubleAnimation(1.35, 1, TimeSpan.FromMilliseconds(260)) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } };
            _numberSize.BeginAnimation(ScaleTransform.ScaleXProperty, pop);
            _numberSize.BeginAnimation(ScaleTransform.ScaleYProperty, pop);
        }
        WindowActivator.KeepOnTop(this);
    }

    // ---------------------------------------------------------------- the counter

    /// <summary>The countdown is over: the small counter, in its corner (or nothing, when it's hidden).</summary>
    public void Counter(string corner)
    {
        _number = null;
        _dot = new Ellipse { Width = 13, Height = 13, Fill = Solid(Red), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(6, 0, 10, 0) };
        _time = new TextBlock { Text = Clock(TimeSpan.Zero), FontSize = 18, FontWeight = FontWeights.SemiBold, Foreground = Brushes.White, MinWidth = 54, VerticalAlignment = VerticalAlignment.Center };
        Loc.SetKeep(_time, true);
        System.Windows.Documents.Typography.SetNumeralAlignment(_time, FontNumeralAlignment.Tabular); // the numbers don't move about as it counts
        _pauseSign = Sign("\uE769");
        var row = new StackPanel { Orientation = Orientation.Horizontal };
        row.Children.Add(_dot);
        row.Children.Add(_time);
        row.Children.Add(Button(_pauseSign, _pause, Color.FromArgb(0x30, 0xFF, 0xFF, 0xFF)));
        row.Children.Add(Button(Sign("\uE71A"), _stop, Color.FromArgb(0xE0, Red.R, Red.G, Red.B)));
        _pill = new Border
        {
            Child = row, CornerRadius = new CornerRadius(26), Padding = new Thickness(10, 5, 5, 5), Margin = new Thickness(14),
            Background = Solid(Color.FromArgb(0xE0, 0x12, 0x14, 0x1C)), BorderBrush = Solid(Color.FromArgb(0x40, 0xFF, 0xFF, 0xFF)), BorderThickness = new Thickness(1)
        };
        Content = _pill;
        Place(corner);
    }

    private static TextBlock Sign(string glyph) => new()
    {
        Text = glyph, FontFamily = Ui.IconFont, FontSize = 17, Foreground = Brushes.White, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center
    };

    private static Border Button(TextBlock sign, Action press, Color color)
    {
        var b = new Border { Child = sign, Width = 42, Height = 42, CornerRadius = new CornerRadius(21), Background = Solid(color), Margin = new Thickness(8, 0, 0, 0), Cursor = Cursors.Hand };
        b.MouseLeftButtonUp += (_, e) => { e.Handled = true; press(); };
        return b;
    }

    /// <summary>Called twice a second: the time, and the light going on and off. Nothing moves in between, so it costs the game next to nothing.</summary>
    public void Time(TimeSpan length, bool paused)
    {
        if (_time == null || _dot == null || _pill == null || _pauseSign == null) return;
        string text = Clock(length);
        if (_time.Text != text) _time.Text = text;
        _ticks++;
        _dot.Fill = Solid(paused ? Amber : Red);
        _dot.Opacity = paused || _ticks % 2 == 0 ? 1 : 0.25;
        _pauseSign.Text = paused ? "\uE768" : "\uE769";
        // Out of the way after a few seconds, unless it's paused.
        _pill.Opacity = paused || _ticks < 8 || IsMouseOver ? 1 : 0.6;
        if (_ticks % 6 == 0 && IsVisible) WindowActivator.KeepOnTop(this);
    }

    /// <summary>Stopped: the video is being finished.</summary>
    public void Saving()
    {
        if (_pill == null) return;
        _pill.Opacity = 1;
        _pill.Padding = new Thickness(18, 12, 18, 13);
        _pill.Child = new TextBlock { Text = "Saving…", FontSize = 16, FontWeight = FontWeights.SemiBold, Foreground = Brushes.White };
        _time = null;
    }

    public void Place(string corner)
    {
        if (_pill == null && corner != "center") return; // still counting down: it takes its corner afterwards
        _corner = corner;
        if (corner == "off") { if (IsVisible) Hide(); return; }
        if (_pill != null && !IsVisible) Show();
        try
        {
            var info = new MonitorInfo { Size = Marshal.SizeOf<MonitorInfo>() };
            var dpi = VisualTreeHelper.GetDpi(this);
            var area = GetMonitorInfo(_monitor, ref info)
                ? new Rect(info.Left / dpi.DpiScaleX, info.Top / dpi.DpiScaleY, (info.Right - info.Left) / dpi.DpiScaleX, (info.Bottom - info.Top) / dpi.DpiScaleY)
                : new Rect(0, 0, SystemParameters.PrimaryScreenWidth, SystemParameters.PrimaryScreenHeight);
            Left = corner == "center" ? area.Left + (area.Width - ActualWidth) / 2 : corner.EndsWith("left", StringComparison.Ordinal) ? area.Left : area.Right - ActualWidth;
            Top = corner == "center" ? area.Top + (area.Height - ActualHeight) / 2 : corner.StartsWith("top", StringComparison.Ordinal) ? area.Top : area.Bottom - ActualHeight;
        }
        catch (Exception) { }
    }
}
