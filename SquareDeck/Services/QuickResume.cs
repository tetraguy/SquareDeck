using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text.Json;
using Microsoft.Win32;

namespace SquareDeck.Services;

/// <summary>
/// Quick Resume (Settings > Gaming > While playing > Allow suspend and resume): a game can be frozen instead of closed,
/// so another one can start, and picked up later exactly where it was, without starting it again. Its processes are
/// suspended and their memory handed to Windows (EmptyWorkingSet), which writes it out to the page file and frees the RAM
/// for the next game; resuming unfreezes it and Windows reads the memory back as the game touches it. It lasts through
/// sleep, not a restart.
///
/// The idea, and how it's done (NtSuspendProcess + EmptyWorkingSet, keeping memory free for the next game, telling a
/// thawed game that devices changed so it finds the controller again, dropping a game's always-on-top first, staying
/// away from games with anti-cheat), come from Scarlett by Hussein Eltarras (MIT; github.com/Eltarras/scarlett).
///
/// 10.0.1, made sturdier:
/// - All or nothing: if any of a game's processes can't be frozen, the ones already frozen are let go again, so a game is
///   never left half frozen (which hangs it).
/// - Never SquareDeck itself, a store's launcher, Windows' own processes or Game Bar, even if they run from the game's folder.
/// - The list is only changed on SquareDeck's own thread (the freezing itself runs in the background), under a lock.
/// - A game is gone when its main process is (not when every helper is): what's left of it is let go, never left frozen.
/// - The memory check counts the room a Windows-managed page file can still grow into, so games aren't closed for
///   nothing; and SquareDeck asks before closing any (MainWindow), instead of closing them on its own.
/// - Waiting for a resumed game to answer is capped, so a stuck game can't hold SquareDeck's "Resuming" screen.
/// </summary>
public static class QuickResume
{
    public const string Lab = "quickresume";
    public static bool On => Labs.On(Lab);

    /// <summary>Memory Windows should still be able to promise when a game starts (big games commit 8 to 10 GB).</summary>
    public const long ReserveBytes = 8L << 30;

    public sealed class Entry
    {
        public string Key { get; set; } = "";
        public string Name { get; set; } = "";
        public DateTime At { get; set; }
        public List<int> Pids { get; set; } = new();
        public List<long> Starts { get; set; } = new();
        /// <summary>10.0.1: the game's own process (its window, else the biggest): the game is gone when this is.</summary>
        public int MainPid { get; set; }
        public long CommitBytes { get; set; }
        public long FreedBytes { get; set; }
    }

    public static event Action? Changed;

    private static readonly object Gate = new();
    private static List<Entry>? _list;
    private static List<Entry> List
    {
        get
        {
            if (_list != null) return _list;
            try { _list = JsonSerializer.Deserialize<List<Entry>>(Labs.Get("qr.list", "[]")) ?? new(); }
            catch (Exception) { _list = new(); }
            return _list;
        }
    }

    private static void Save()
    {
        string json;
        lock (Gate) json = JsonSerializer.Serialize(List);
        try { Labs.Put("qr.list", json); } catch (Exception) { }
        try { Changed?.Invoke(); } catch (Exception) { }
    }

    /// <summary>A snapshot of the suspended games (safe to enumerate while the list changes).</summary>
    public static IReadOnlyList<Entry> Games { get { lock (Gate) return List.ToList(); } }
    public static int Count { get { lock (Gate) return List.Count; } }
    public static bool IsSuspended(string key) { lock (Gate) return List.Any(e => e.Key == key); }

    /// <summary>
    /// Drops games whose main process has gone (closed elsewhere, crashed, or Windows restarted), letting go of any helper
    /// still frozen. True if any went.
    /// </summary>
    public static bool Prune()
    {
        List<Entry> gone;
        lock (Gate)
        {
            var seen = new HashSet<string>();
            gone = List.Where(e => !seen.Add(e.Key) || !MainAlive(e)).ToList();
            if (gone.Count == 0) return false;
            foreach (var e in gone) List.Remove(e);
        }
        foreach (var e in gone) Unfreeze(e); // its helpers carry on (and end on their own) rather than staying frozen
        Save();
        return true;
    }

    /// <summary>Why this game can't be suspended, or null if it can.</summary>
    public static string? Blocker(Game game)
    {
        if (!game.IsGame) return "Only games can be suspended";
        // Looked up once per game (the widget asks every second or two).
        if (_blockers.TryGetValue(game.Key, out var known)) return known;
        return _blockers[game.Key] = FindBlocker(game);
    }

    private static readonly System.Collections.Concurrent.ConcurrentDictionary<string, string?> _blockers = new();

    private static string? FindBlocker(Game game)
    {
        var dir = game.InstallDir;
        if (!string.IsNullOrEmpty(dir) && Directory.Exists(dir))
        {
            try
            {
                foreach (var d in Directory.EnumerateDirectories(dir, "*", new EnumerationOptions { RecurseSubdirectories = true, MaxRecursionDepth = 2, IgnoreInaccessible = true }))
                {
                    var n = Path.GetFileName(d);
                    if (n.Contains("EasyAntiCheat", StringComparison.OrdinalIgnoreCase) || n.Contains("BattlEye", StringComparison.OrdinalIgnoreCase))
                        return "It uses anti-cheat, which can take a frozen game for tampering";
                }
            }
            catch (Exception) { }
        }
        return null;
    }

    /// <summary>Processes never frozen, whatever folder they run from: launchers, Windows, Game Bar and the like.</summary>
    private static readonly HashSet<string> NeverFreeze = new(StringComparer.OrdinalIgnoreCase)
    {
        "steam", "steamwebhelper", "steamservice", "gameoverlayui", "explorer", "dwm", "csrss", "winlogon", "svchost", "conhost",
        "EpicGamesLauncher", "EpicWebHelper", "GalaxyClient", "EADesktop", "EABackgroundService", "upc", "UbisoftConnect",
        "Battle.net", "XboxPcApp", "GameBar", "GameBarFTServer", "XboxGameBarWidgets", "RuntimeBroker", "ShellHost",
        "SquareDeck", "SquareDeck.Widget", "msedgewebview2", "AsusOptimization", "ArmouryCrate", "ArmouryCrateSE",
    };

    /// <summary>
    /// Freezes the game's processes and pages them out, in the background (nothing is added to the list here: hand the
    /// result to <see cref="Add"/> on SquareDeck's thread). All or nothing: on any failure the ones already frozen are let go.
    /// </summary>
    public static (Entry? Entry, string? Error) Freeze(Game game, IReadOnlyList<int> found)
    {
        if (Blocker(game) is string why) return (null, why);
        if (IsSuspended(game.Key)) return (null, "It's already suspended");
        int self = Environment.ProcessId;
        var pids = found.Distinct().Where(p => p != self && p > 4 && !NeverFreeze.Contains(NameOf(p))).ToList();
        if (pids.Count == 0) return (null, "The game isn't running");

        // A fullscreen game often keeps its window always on top; frozen, it couldn't let go and would stay over SquareDeck.
        var windows = WindowsOf(pids, visibleOnly: true);
        foreach (var h in windows)
            if ((GetWindowLong(h, -20 /*GWL_EXSTYLE*/) & 0x8 /*WS_EX_TOPMOST*/) != 0)
                SetWindowPos(h, (IntPtr)(-2) /*HWND_NOTOPMOST*/, 0, 0, 0, 0, 0x0001 | 0x0002 | 0x0010 | 0x4000);
        if (windows.Count > 0) Thread.Sleep(150);

        var entry = new Entry { Key = game.Key, Name = game.Name, At = DateTime.Now };
        long before = 0, after = 0, biggest = -1;
        int windowOwner = 0;
        if (windows.Count > 0) { GetWindowThreadProcessId(windows[0], out uint owner); windowOwner = (int)owner; }
        foreach (int pid in pids)
        {
            var h = OpenProcess(SuspendResume | QueryInformation | SetQuota, false, pid);
            if (h == IntPtr.Zero)
            {
                if (StartTicks(pid) == 0) continue; // ended meanwhile: nothing to freeze
                Rollback(entry);
                return (null, "Windows didn't let SquareDeck freeze all of it (Store games and protected games can't be suspended)");
            }
            try
            {
                long ws = WorkingSet(h);
                if (NtSuspendProcess(h) < 0)
                {
                    Rollback(entry);
                    return (null, "Windows didn't let SquareDeck freeze all of it, so it was left running");
                }
                entry.Pids.Add(pid);
                entry.Starts.Add(StartTicks(pid));
                before += ws;
                entry.CommitBytes += Commit(h);
                if (pid == windowOwner || (windowOwner == 0 && ws > biggest)) { biggest = ws; entry.MainPid = pid; }
            }
            finally { CloseHandle(h); }
        }
        if (entry.Pids.Count == 0) return (null, "The game isn't running");
        if (entry.MainPid == 0 || !entry.Pids.Contains(entry.MainPid)) entry.MainPid = entry.Pids[0];

        // Only once every process is frozen: hand their memory to Windows, which writes it out to the page file.
        foreach (int pid in entry.Pids)
        {
            var h = OpenProcess(QueryInformation | SetQuota, false, pid);
            if (h == IntPtr.Zero) continue;
            try { EmptyWorkingSet(h); after += WorkingSet(h); }
            finally { CloseHandle(h); }
        }
        entry.FreedBytes = Math.Max(0, before - after);
        return (entry, null);
    }

    /// <summary>Adds a frozen game to Quick Resume (on SquareDeck's thread, after <see cref="Freeze"/>).</summary>
    public static void Add(Entry entry)
    {
        lock (Gate)
        {
            List.RemoveAll(e => e.Key == entry.Key);
            List.Add(entry);
        }
        Save();
    }

    /// <summary>Unfreezes a game (it leaves Quick Resume). Its windows are told devices changed, so it finds the controller.</summary>
    public static Entry? Thaw(string key)
    {
        Entry? entry;
        lock (Gate)
        {
            entry = List.FirstOrDefault(e => e.Key == key);
            if (entry == null) return null;
            List.Remove(entry);
        }
        Unfreeze(entry);
        NudgeDevices(entry);
        Save();
        return entry;
    }

    /// <summary>
    /// After thawing: waits for the game's window to answer again (its memory comes back from the drive first), so it can
    /// be brought to the front. At most <paramref name="limit"/> in all; true if it answered.
    /// </summary>
    public static async Task<bool> WaitResponsiveAsync(Entry entry, TimeSpan limit)
    {
        var work = Task.Run(() =>
        {
            var main = WindowsOf(new[] { entry.MainPid }, visibleOnly: false).FirstOrDefault();
            if (main == IntPtr.Zero) main = WindowsOf(entry.Pids, visibleOnly: false).FirstOrDefault();
            if (main == IntPtr.Zero) return false;
            return SendMessageTimeout(main, 0 /*WM_NULL*/, IntPtr.Zero, IntPtr.Zero, 0x0002 /*SMTO_ABORTIFHUNG*/, (uint)limit.TotalMilliseconds, out _) != IntPtr.Zero;
        });
        var done = await Task.WhenAny(work, Task.Delay(limit + TimeSpan.FromSeconds(1)));
        return done == work && work.Result;
    }

    /// <summary>
    /// The suspended games that would have to close for the next game to have <see cref="ReserveBytes"/> of memory, oldest
    /// first (empty when there's room). Nothing is closed here: SquareDeck asks first. Call it on SquareDeck's thread.
    /// </summary>
    public static List<Entry> RoomNeeded()
    {
        Prune();
        var list = Games.OrderBy(e => e.At).ToList();
        var close = new List<Entry>();
        if (list.Count == 0) return close;
        long free = FreeCommit();
        foreach (var oldest in list)
        {
            if (free >= ReserveBytes) break;
            close.Add(oldest);
            free += oldest.CommitBytes;
        }
        return close; // all of them, if that's what it takes
    }

    /// <summary>Thaws suspended games and asks them to close (they save through their own exit).</summary>
    public static void CloseGames(IEnumerable<Entry> entries)
    {
        foreach (var e in entries.ToList())
        {
            if (Thaw(e.Key) is not { } thawed) continue;
            foreach (var h in WindowsOf(new[] { thawed.MainPid }, visibleOnly: true)) PostMessage(h, 0x0010 /*WM_CLOSE*/, IntPtr.Zero, IntPtr.Zero);
        }
    }

    /// <summary>Forgets a game without touching it (it was closed by SquareDeck).</summary>
    public static void Forget(string key)
    {
        bool removed;
        lock (Gate) removed = List.RemoveAll(e => e.Key == key) > 0;
        if (removed) Save();
    }

    /// <summary>Lets every suspended game go (turned off, or SquareDeck being removed): they carry on running.</summary>
    public static void ThawAll()
    {
        List<Entry> all;
        lock (Gate) { all = List.ToList(); List.Clear(); }
        foreach (var e in all) { Unfreeze(e); NudgeDevices(e); }
        Save();
    }

    /// <summary>
    /// Memory Windows can still promise (bytes). With a Windows-managed page file it can grow (up to three times the RAM
    /// and an eighth of the drive, keeping 2 GB of the drive free), so that room is counted too.
    /// </summary>
    public static long FreeCommit()
    {
        var m = new MemoryStatus { Length = (uint)Marshal.SizeOf<MemoryStatus>() };
        if (!GlobalMemoryStatusEx(ref m)) return long.MaxValue;
        long free = (long)m.AvailPageFile;
        try
        {
            if (PageFileManaged())
            {
                var drive = new DriveInfo(Path.GetPathRoot(Environment.SystemDirectory) ?? "C:\\");
                long ram = (long)m.TotalPhys;
                long fileNow = Math.Max(0, (long)m.TotalPageFile - ram);
                long fileMax = Math.Min(3 * ram, drive.TotalSize / 8);
                long growth = Math.Max(0, Math.Min(fileMax - fileNow, drive.AvailableFreeSpace - (2L << 30)));
                free += growth;
            }
        }
        catch (Exception) { }
        return free;
    }

    /// <summary>Windows manages the page file's size (the usual setting): "?:\pagefile.sys", or a file with no sizes / "0 0".</summary>
    private static bool PageFileManaged()
    {
        try
        {
            var value = Registry.GetValue(@"HKEY_LOCAL_MACHINE\SYSTEM\CurrentControlSet\Control\Session Manager\Memory Management", "PagingFiles", null);
            var lines = value as string[] ?? (value is string one ? new[] { one } : Array.Empty<string>());
            return lines.Any(l =>
            {
                var parts = l.Trim().Split(' ', StringSplitOptions.RemoveEmptyEntries);
                return parts.Length > 0 && (parts[0].StartsWith("?:") || parts.Length == 1 || (parts.Length >= 3 && parts[1] == "0" && parts[2] == "0"));
            });
        }
        catch (Exception) { return false; }
    }

    // ---------------------------------------------------------------- the processes

    private static void Rollback(Entry partial)
    {
        Unfreeze(partial);
        partial.Pids.Clear();
        partial.Starts.Clear();
    }

    private static void Unfreeze(Entry entry)
    {
        for (int i = 0; i < entry.Pids.Count; i++)
        {
            if (!SameProcess(entry.Pids[i], entry.Starts.ElementAtOrDefault(i))) continue;
            var h = OpenProcess(SuspendResume, false, entry.Pids[i]);
            if (h == IntPtr.Zero) continue;
            try { NtResumeProcess(h); }
            finally { CloseHandle(h); }
        }
    }

    /// <summary>The controller can drop and come back while a game is frozen (sleep); a frozen game misses the news.</summary>
    private static void NudgeDevices(Entry entry)
    {
        try
        {
            foreach (var h in WindowsOf(entry.Pids, visibleOnly: false)) PostMessage(h, 0x0219 /*WM_DEVICECHANGE*/, (IntPtr)0x0007 /*DBT_DEVNODES_CHANGED*/, IntPtr.Zero);
            var pids = new HashSet<int>(entry.Pids);
            IntPtr child = IntPtr.Zero;
            for (int guard = 0; guard < 4096 && (child = FindWindowEx((IntPtr)(-3) /*HWND_MESSAGE*/, child, null, null)) != IntPtr.Zero; guard++)
            {
                GetWindowThreadProcessId(child, out uint pid);
                if (pids.Contains((int)pid)) PostMessage(child, 0x0219, (IntPtr)0x0007, IntPtr.Zero);
            }
        }
        catch (Exception) { }
    }

    private static List<IntPtr> WindowsOf(IEnumerable<int> pids, bool visibleOnly)
    {
        var set = new HashSet<int>(pids);
        var found = new List<IntPtr>();
        try
        {
            EnumWindows((h, _) =>
            {
                GetWindowThreadProcessId(h, out uint pid);
                if (set.Contains((int)pid) && (!visibleOnly || IsWindowVisible(h))) found.Add(h);
                return true;
            }, IntPtr.Zero);
        }
        catch (Exception) { }
        return found;
    }

    private static string NameOf(int pid)
    {
        try { using var p = Process.GetProcessById(pid); return p.ProcessName; }
        catch (Exception) { return ""; }
    }

    private static bool MainAlive(Entry e)
    {
        int i = e.Pids.IndexOf(e.MainPid);
        if (i < 0) return e.Pids.Where((p, j) => SameProcess(p, e.Starts.ElementAtOrDefault(j))).Any(); // saved before 10.0.1
        return SameProcess(e.MainPid, e.Starts.ElementAtOrDefault(i));
    }

    private static bool SameProcess(int pid, long startTicks)
    {
        long now = StartTicks(pid);
        if (now == 0) return false;
        if (startTicks == 0) return true;
        return Math.Abs(now - startTicks) < TimeSpan.TicksPerSecond; // the same process, not a reused id
    }

    private static long StartTicks(int pid)
    {
        var h = OpenProcess(0x1000 /*PROCESS_QUERY_LIMITED_INFORMATION*/, false, pid);
        if (h == IntPtr.Zero) return 0;
        try
        {
            if (!GetProcessTimes(h, out var created, out var exited, out _, out _)) return 0;
            if (exited != 0) return 0; // a handle to a process that has ended
            return DateTime.FromFileTimeUtc(created).Ticks;
        }
        finally { CloseHandle(h); }
    }

    private static long WorkingSet(IntPtr h)
    {
        var c = new MemoryCounters { Cb = (uint)Marshal.SizeOf<MemoryCounters>() };
        return GetProcessMemoryInfo(h, ref c, c.Cb) ? (long)c.WorkingSetSize : 0;
    }

    private static long Commit(IntPtr h)
    {
        var c = new MemoryCounters { Cb = (uint)Marshal.SizeOf<MemoryCounters>() };
        return GetProcessMemoryInfo(h, ref c, c.Cb) ? (long)c.PagefileUsage : 0;
    }

    private const uint SuspendResume = 0x0800, QueryInformation = 0x0400, SetQuota = 0x0100;

    [StructLayout(LayoutKind.Sequential)]
    private struct MemoryCounters
    {
        public uint Cb, PageFaultCount;
        public UIntPtr PeakWorkingSetSize, WorkingSetSize, QuotaPeakPagedPoolUsage, QuotaPagedPoolUsage,
            QuotaPeakNonPagedPoolUsage, QuotaNonPagedPoolUsage, PagefileUsage, PeakPagefileUsage;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MemoryStatus
    {
        public uint Length, MemoryLoad;
        public ulong TotalPhys, AvailPhys, TotalPageFile, AvailPageFile, TotalVirtual, AvailVirtual, AvailExtendedVirtual;
    }

    private delegate bool EnumProc(IntPtr h, IntPtr l);
    [DllImport("user32.dll")] private static extern bool EnumWindows(EnumProc cb, IntPtr l);
    [DllImport("user32.dll")] private static extern bool IsWindowVisible(IntPtr h);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern IntPtr FindWindowEx(IntPtr parent, IntPtr after, string? cls, string? title);
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
    [DllImport("user32.dll")] private static extern bool PostMessage(IntPtr h, uint msg, IntPtr w, IntPtr l);
    [DllImport("user32.dll")] private static extern int GetWindowLong(IntPtr h, int index);
    [DllImport("user32.dll")] private static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int cx, int cy, uint flags);
    [DllImport("user32.dll")] private static extern IntPtr SendMessageTimeout(IntPtr h, uint msg, IntPtr w, IntPtr l, uint flags, uint timeout, out IntPtr result);
    [DllImport("ntdll.dll")] private static extern int NtSuspendProcess(IntPtr h);
    [DllImport("ntdll.dll")] private static extern int NtResumeProcess(IntPtr h);
    [DllImport("kernel32.dll", SetLastError = true)] private static extern IntPtr OpenProcess(uint access, bool inherit, int pid);
    [DllImport("kernel32.dll")] private static extern bool CloseHandle(IntPtr h);
    [DllImport("kernel32.dll")] private static extern bool GetProcessTimes(IntPtr h, out long created, out long exited, out long kernel, out long user);
    [DllImport("kernel32.dll", EntryPoint = "K32EmptyWorkingSet")] private static extern bool EmptyWorkingSet(IntPtr h);
    [DllImport("kernel32.dll", EntryPoint = "K32GetProcessMemoryInfo")] private static extern bool GetProcessMemoryInfo(IntPtr h, ref MemoryCounters c, uint cb);
    [DllImport("kernel32.dll")] private static extern bool GlobalMemoryStatusEx(ref MemoryStatus m);
}
