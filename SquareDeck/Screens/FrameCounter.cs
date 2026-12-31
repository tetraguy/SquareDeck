using System.Diagnostics;
using System.IO;
using System.IO.Pipes;
using System.Text;
using SquareDeck.Services;

namespace SquareDeck.Screens;

/// <summary>
/// Frames per second for the game in front, counted by SquareDeck itself from Windows' own graphics events
/// (<see cref="FrameTrace"/>): nothing else to install, no other program started.
///
/// Windows only lets an administrator read those events. So, set up once (one administrator prompt, Settings >
/// Performance overlay > Set up the frame counter), a Windows task starts a second, windowless SquareDeck with
/// administrator rights whenever the counter is wanted; it does nothing but count frames and pass them here, and
/// closes when SquareDeck stops listening. When SquareDeck itself may read them (run as administrator, or the
/// account is in "Performance Log Users"), it counts here and the task isn't needed.
/// </summary>
public static class FrameCounter
{
    public const string HelperArgument = "--frames";
    public const string TaskName = @"SquareDeck\FrameCounter";
    private const string PipeName = "SquareDeckFrames";
    private const int RecordSize = 13; // process (4), where it was seen (1), when (8)
    private const long Second = 10_000_000;

    private static readonly object Gate = new();
    /// <summary>One program's frames in one place: when each was shown, and the latest (so nothing has to walk the list to find it).</summary>
    private sealed class Track
    {
        public readonly Queue<long> Times = new();
        public long Last;
    }

    private static readonly Dictionary<(int Pid, byte Source), Track> Seen = new();
    private static int _users;
    private static FrameTrace? _own;
    private static CancellationTokenSource? _listen;
    private static volatile bool _helperConnected;
    private static DateTime _lastTry;
    private static int _starting;

    /// <summary>The process in front, counted first. When it isn't drawing (Game Bar open over the game, a launcher in
    /// front of its game), the busiest drawing process is counted instead, leaving out SquareDeck and Windows' own pieces.</summary>
    public static int TargetPid { get; set; }

    /// <summary>Always there now: the counter is part of SquareDeck.</summary>
    public static bool Available => true;

    /// <summary>Why there's no frame rate, for Settings: null while it's counting (or hasn't been asked to).</summary>
    public static string? Problem { get; private set; }

    /// <summary>What the overlay shows for FPS when there's no number.</summary>
    public static string Blank => !Ready ? "n/a" : "—";

    /// <summary>SquareDeck may read the frame rate itself: it runs as administrator, or the account is in "Performance Log Users".</summary>
    public static bool Permitted => PermittedOnce.Value;

    // 10.1.0: asked once (the overlay asks twice a second while FPS is blank, and who SquareDeck runs as never changes while it runs).
    private static readonly Lazy<bool> PermittedOnce = new(() =>
    {
        try
        {
            using var me = System.Security.Principal.WindowsIdentity.GetCurrent();
            var p = new System.Security.Principal.WindowsPrincipal(me);
            return p.IsInRole(System.Security.Principal.WindowsBuiltInRole.Administrator)
                || p.IsInRole(new System.Security.Principal.SecurityIdentifier("S-1-5-32-559"));
        }
        catch (Exception) { return false; }
    });

    private static string MarkerPath => Path.Combine(Settings.DataDir, "framecounter.txt");
    private static string ExePath => Environment.ProcessPath ?? "";

    /// <summary>
    /// The Windows task is set up, and the SquareDeck it starts is still there. That may be another copy than this one (the
    /// installed one while a build of your own runs, say): any copy counts frames the same way, so it isn't asked for again.
    /// </summary>
    public static bool SetUp
    {
        get
        {
            // 10.1.0: the file is looked at every few seconds at most, not on each of the overlay's refreshes.
            long tick = Environment.TickCount64;
            if (_setUpKnown is bool known && tick - _setUpAt < 5000) return known;
            bool setUp;
            try { setUp = File.Exists(MarkerPath) && File.ReadAllText(MarkerPath).Trim() is { Length: > 0 } exe && File.Exists(exe); }
            catch (Exception) { setUp = false; }
            _setUpKnown = setUp;
            _setUpAt = tick;
            return setUp;
        }
    }

    private static bool? _setUpKnown;
    private static long _setUpAt;

    /// <summary>The frame rate can be read: by SquareDeck itself, or through the task.</summary>
    public static bool Ready => Permitted || SetUp;

    // ---------------------------------------------------------------- the numbers

    private static void Add(int pid, byte source, long when)
    {
        lock (Gate)
        {
            if (!Seen.TryGetValue((pid, source), out var track))
            {
                if (Seen.Count > 96)
                    foreach (var stale in Seen.Where(e => e.Value.Times.Count == 0 || e.Value.Last < when - 5 * Second).Select(e => e.Key).ToList()) Seen.Remove(stale);
                Seen[(pid, source)] = track = new Track();
            }
            var q = track.Times;
            q.Enqueue(when);
            track.Last = when;
            while (q.Count > 0 && (q.Peek() < when - 3 * Second || q.Count > 2000)) q.Dequeue();
        }
    }

    private static readonly Dictionary<int, bool> Ignored = new();
    private static readonly string[] IgnoredNames =
    {
        "SquareDeck", "msedgewebview2", "GameBar", "GameBarFTServer", "XboxGameBarWidgets", "XboxPcAppFT", "explorer", "SearchHost",
        "StartMenuExperienceHost", "ShellExperienceHost", "TextInputHost", "dwm", "ApplicationFrameHost", "LockApp", "SquareDeck.Widget", "ally_fg",
    };

    private static bool IsIgnored(int pid)
    {
        if (pid == Environment.ProcessId || pid <= 4) return true;
        if (Ignored.TryGetValue(pid, out var known)) return known;
        bool ignore;
        try
        {
            using var p = Process.GetProcessById(pid);
            ignore = IgnoredNames.Any(n => p.ProcessName.Equals(n, StringComparison.OrdinalIgnoreCase));
        }
        catch (Exception) { ignore = true; }
        if (Ignored.Count > 500) Ignored.Clear();
        Ignored[pid] = ignore;
        return ignore;
    }

    /// <summary>
    /// The times between the counted program's frames over the last second or so, in milliseconds: the program in
    /// front if it's drawing, else the busiest one. A program can be seen in more than one place (its own Direct3D
    /// calls and the graphics kernel); the place with the most frames is used, never both added together.
    /// </summary>
    private static List<double> Counted(double seconds = 1.0)
    {
        // 10.1.0: the overlay, the widget and Auto TDP all ask within the same moment (FPS, then frame time): the last
        // second is worked out once for them, and the game's frames keep arriving meanwhile (this holds their lock).
        long tick = Environment.TickCount64;
        bool lastSecond = seconds == 1.0;
        if (lastSecond && _counted != null && tick - _countedAt < 150) return _counted;

        long now = DateTime.UtcNow.ToFileTimeUtc();
        Track? best = null;
        long bestFrom = 0;
        int bestCount = 0;
        bool bestIsTarget = false;
        foreach (var (key, track) in Seen)
        {
            var q = track.Times;
            if (q.Count < 3) continue;
            long last = track.Last;
            if (last < now - (long)(2.5 * Second)) continue; // it stopped drawing
            long from = last - (long)(seconds * Second);
            int count = 0;
            foreach (long t in q) if (t >= from) count++;
            if (count < 3) continue;
            bool target = TargetPid > 0 && key.Pid == TargetPid;
            if (!target && (bestIsTarget || IsIgnored(key.Pid))) continue;
            if ((target && !bestIsTarget) || count > bestCount)
            {
                best = track;
                bestFrom = from;
                bestCount = count;
                bestIsTarget = target;
            }
        }
        var times = new List<double>(bestCount);
        if (best != null)
        {
            long before = 0;
            foreach (long t in best.Times)
            {
                if (t < bestFrom) continue;
                if (before != 0 && t > before) times.Add((t - before) / 10000.0);
                before = t;
            }
        }
        if (lastSecond) { _counted = times; _countedAt = tick; }
        return times;
    }

    private static List<double>? _counted; // read only: Fps and FrameMs share it
    private static long _countedAt;

    /// <summary>Frames a second over the last second; null when there's nothing to count.</summary>
    public static double? Fps
    {
        get
        {
            lock (Gate)
            {
                var times = Counted();
                if (times.Count < 2) return null;
                double total = times.Sum();
                return total > 0 ? times.Count * 1000.0 / total : null;
            }
        }
    }

    /// <summary>The average time between frames over the last second, in milliseconds.</summary>
    public static double? FrameMs
    {
        get { lock (Gate) { var times = Counted(); return times.Count < 2 ? null : times.Average(); } }
    }

    /// <summary>The "1% low": the frame rate of the slowest hundredth of the frames over the last few seconds (stutter shows here first).</summary>
    public static double? Low
    {
        get
        {
            lock (Gate)
            {
                var times = Counted(3.0);
                if (times.Count < 20) return null;
                times.Sort();
                int worst = Math.Max(1, times.Count / 100);
                double ms = times.Skip(times.Count - worst).Average();
                return ms > 0 ? 1000.0 / ms : null;
            }
        }
    }

    // ---------------------------------------------------------------- starting and stopping

    public static void Start()
    {
        if (Interlocked.Increment(ref _users) > 1) return;
        Connect();
    }

    /// <summary>Tries again if nothing is counting (the helper closed, or it wasn't set up at first), at most every 10 seconds.</summary>
    public static void Retry()
    {
        if (_users <= 0 || _own is { Running: true } || _helperConnected) return;
        if (DateTime.UtcNow - _lastTry < TimeSpan.FromSeconds(10)) return;
        _ = Task.Run(Connect);
    }

    private static void Connect()
    {
        if (Interlocked.Exchange(ref _starting, 1) == 1) return;
        try
        {
            _lastTry = DateTime.UtcNow;
            if (_users <= 0 || _own is { Running: true } || _helperConnected) return;

            // Here, when Windows lets SquareDeck read the events itself.
            if (Permitted)
            {
                var trace = new FrameTrace(Add);
                int error = trace.Start();
                if (error == 0) { _own = trace; Problem = null; return; }
                if (!SetUp) { Problem = Explain(error); return; }
            }
            if (!SetUp && !FindTask()) { Problem = "The frame counter isn't set up yet"; return; }

            // Through the task: listen, then have Windows start the counting copy.
            if (_listen == null)
            {
                _listen = new CancellationTokenSource();
                var token = _listen.Token;
                _ = Task.Run(() => ListenAsync(token));
            }
            var (code, _) = ProcessUtil.RunAsync("schtasks.exe", $"/Run /TN \"{TaskName}\"").GetAwaiter().GetResult();
            if (code != 0)
            {
                // Only forgotten when the task is really gone: Windows can also refuse to start it for a moment.
                var (there, _) = ProcessUtil.RunAsync("schtasks.exe", $"/Query /TN \"{TaskName}\"").GetAwaiter().GetResult();
                if (there == 0) { Problem = "Windows didn't start the frame counter's task"; return; }
                try { File.Delete(MarkerPath); } catch (Exception) { }
                _setUpKnown = null;
                Problem = "The frame counter's Windows task is missing; set it up again";
            }
            else Problem = null;
        }
        catch (Exception ex) { Problem = ex.Message; }
        finally { Interlocked.Exchange(ref _starting, 0); }
    }

    private static readonly object LookGate = new();
    private static bool _lookedForTask;

    /// <summary>
    /// The note that it's set up is gone (SquareDeck's data was reset, say) but the Windows task may still be there:
    /// looked for once, and used when the SquareDeck it starts still exists.
    /// </summary>
    public static bool FindTask()
    {
        lock (LookGate) // asked by the overlay and by its switch at once: the second waits for the first one's answer
        {
            if (SetUp) return true;
            if (_lookedForTask) return false;
            _lookedForTask = true;
            return ReadTask();
        }
    }

    private static bool ReadTask()
    {
        try
        {
            var (code, xml) = ProcessUtil.RunAsync("schtasks.exe", $"/Query /TN \"{TaskName}\" /XML").GetAwaiter().GetResult();
            if (code != 0) return false;
            var found = System.Text.RegularExpressions.Regex.Match(xml, "<Command>(.*?)</Command>", System.Text.RegularExpressions.RegexOptions.Singleline);
            string exe = System.Net.WebUtility.HtmlDecode(found.Groups[1].Value).Trim();
            if (!found.Success || !File.Exists(exe)) return false;
            File.WriteAllText(MarkerPath, exe);
            _setUpKnown = null;
            return true;
        }
        catch (Exception) { return false; }
    }

    private static string Explain(int error) => error switch
    {
        5 => "Windows didn't allow the frame counter to start (it needs administrator rights)",
        1450 or 8 => "Windows has no room for another event trace right now; restarting the PC clears it",
        _ => "Windows couldn't start the frame counter (error " + error + ")",
    };

    /// <summary>Takes the frames the counting copy sends, for as long as the counter is wanted.</summary>
    private static async Task ListenAsync(CancellationToken token)
    {
        var buffer = new byte[RecordSize * 512];
        while (!token.IsCancellationRequested)
        {
            try
            {
                using var pipe = new NamedPipeServerStream(PipeName, PipeDirection.In, 1, PipeTransmissionMode.Byte, PipeOptions.Asynchronous);
                await pipe.WaitForConnectionAsync(token).ConfigureAwait(false);
                _helperConnected = true;
                int held = 0;
                while (!token.IsCancellationRequested)
                {
                    int n = await pipe.ReadAsync(buffer.AsMemory(held, buffer.Length - held), token).ConfigureAwait(false);
                    if (n == 0) break; // it closed
                    held += n;
                    int at = 0;
                    for (; held - at >= RecordSize; at += RecordSize)
                    {
                        int pid = BitConverter.ToInt32(buffer, at);
                        long when = BitConverter.ToInt64(buffer, at + 5);
                        if (pid > 0) Add(pid, buffer[at + 4], when);
                        else if (pid == -1) Problem = Explain((int)when); // it couldn't start counting
                    }
                    if (at > 0) { Buffer.BlockCopy(buffer, at, buffer, 0, held - at); held -= at; }
                }
            }
            catch (OperationCanceledException) { }
            catch (Exception) { try { await Task.Delay(1000, token).ConfigureAwait(false); } catch (Exception) { } }
            finally { _helperConnected = false; }
        }
    }

    public static void Stop()
    {
        if (Interlocked.Decrement(ref _users) > 0) return;
        _users = 0;
        _listen?.Cancel(); // the counting copy sees nobody listening and closes
        _listen = null;
        try { _own?.Stop(); } catch (Exception) { }
        _own = null;
        lock (Gate) { Seen.Clear(); _counted = null; }
    }

    // ---------------------------------------------------------------- setting up (once)

    /// <summary>
    /// Creates the Windows task that starts the counting copy with administrator rights (one administrator prompt).
    /// Null when it worked; the frame rate shows straight away.
    /// </summary>
    public static async Task<string?> SetUpAsync()
    {
        try
        {
            Directory.CreateDirectory(Settings.DataDir);
            string xml = Path.Combine(Settings.DataDir, "framecounter-task.xml");
            await File.WriteAllTextAsync(xml, TaskXml(), Encoding.Unicode);
            string said = await Maintenance.RunElevatedAsync($"schtasks.exe /Create /F /TN \"{TaskName}\" /XML \"{xml}\"");
            try { File.Delete(xml); } catch (Exception) { }
            var (code, _) = await ProcessUtil.RunAsync("schtasks.exe", $"/Query /TN \"{TaskName}\"");
            if (code != 0) return said.Length > 0 ? said : "Windows didn't create the task.";
            await File.WriteAllTextAsync(MarkerPath, ExePath);
            _setUpKnown = null;
            Problem = null;
            _lastTry = DateTime.MinValue;
            if (_users > 0) _ = Task.Run(Connect);
            return null;
        }
        catch (Exception ex) { return ex.Message; }
    }

    /// <summary>Removes the task (one administrator prompt). Null when it's gone.</summary>
    public static async Task<string?> RemoveAsync()
    {
        await Maintenance.RunElevatedAsync($"schtasks.exe /Delete /F /TN \"{TaskName}\"");
        var (code, _) = await ProcessUtil.RunAsync("schtasks.exe", $"/Query /TN \"{TaskName}\"");
        if (code == 0) return "Windows' administrator prompt was declined, so nothing was changed.";
        try { File.Delete(MarkerPath); } catch (Exception) { }
        _setUpKnown = null;
        return null;
    }

    private static string TaskXml()
    {
        string sid = System.Security.Principal.WindowsIdentity.GetCurrent().User?.Value ?? "";
        string exe = System.Security.SecurityElement.Escape(ExePath);
        // S4U: in the background as you, with administrator rights, no window. No time limit: it closes by itself.
        return $"""
            <?xml version="1.0" encoding="UTF-16"?>
            <Task version="1.2" xmlns="http://schemas.microsoft.com/windows/2004/02/mit/task">
              <RegistrationInfo><Description>SquareDeck: counts the frames games draw, for the performance overlay. Runs only while SquareDeck asks for it.</Description></RegistrationInfo>
              <Principals>
                <Principal id="Author"><UserId>{sid}</UserId><LogonType>S4U</LogonType><RunLevel>HighestAvailable</RunLevel></Principal>
              </Principals>
              <Settings>
                <MultipleInstancesPolicy>IgnoreNew</MultipleInstancesPolicy>
                <DisallowStartIfOnBatteries>false</DisallowStartIfOnBatteries>
                <StopIfGoingOnBatteries>false</StopIfGoingOnBatteries>
                <AllowHardTerminate>true</AllowHardTerminate>
                <StartWhenAvailable>false</StartWhenAvailable>
                <RunOnlyIfNetworkAvailable>false</RunOnlyIfNetworkAvailable>
                <IdleSettings><StopOnIdleEnd>false</StopOnIdleEnd><RestartOnIdle>false</RestartOnIdle></IdleSettings>
                <AllowStartOnDemand>true</AllowStartOnDemand>
                <Enabled>true</Enabled>
                <Hidden>false</Hidden>
                <RunOnlyIfIdle>false</RunOnlyIfIdle>
                <ExecutionTimeLimit>PT0S</ExecutionTimeLimit>
                <Priority>6</Priority>
              </Settings>
              <Actions Context="Author">
                <Exec><Command>{exe}</Command><Arguments>{HelperArgument}</Arguments></Exec>
              </Actions>
            </Task>
            """;
    }

    // ---------------------------------------------------------------- the counting copy (started by the task)

    /// <summary>
    /// SquareDeck started with --frames: no window, nothing loaded. It counts frames and sends them to the SquareDeck
    /// that's listening, with a sign of life every second, and closes as soon as nobody listens (SquareDeck closed, or
    /// turned the overlay off).
    /// </summary>
    public static void RunHelper()
    {
        FrameTrace? trace = null;
        try
        {
            using var pipe = new NamedPipeClientStream(".", PipeName, PipeDirection.Out);
            pipe.Connect(10000);
            var gate = new object();
            var pending = new MemoryStream();
            void Put(int pid, byte source, long when)
            {
                Span<byte> record = stackalloc byte[RecordSize];
                BitConverter.TryWriteBytes(record, pid);
                record[4] = source;
                BitConverter.TryWriteBytes(record[5..], when);
                lock (gate) { if (pending.Length < 1 << 20) pending.Write(record); }
            }
            trace = new FrameTrace(Put);
            int error = trace.Start();
            if (error != 0) Put(-1, 0, error);
            int quiet = 0;
            while (true)
            {
                Thread.Sleep(100);
                byte[] send;
                lock (gate)
                {
                    if (++quiet >= 10) { quiet = 0; Span<byte> alive = stackalloc byte[RecordSize]; pending.Write(alive); } // a sign of life
                    send = pending.ToArray();
                    pending.SetLength(0);
                }
                if (send.Length == 0) continue;
                pipe.Write(send, 0, send.Length); // throws once SquareDeck stops listening
                pipe.Flush();
                if (error != 0) break;
            }
        }
        catch (Exception) { }
        finally { try { trace?.Stop(); } catch (Exception) { } }
    }
}
