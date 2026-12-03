using System.IO;
using System.Runtime.InteropServices;
using System.Text.Json;

namespace SquareDeck.Services;

/// <summary>
/// 9.4.3, Experimental "Quick Resume": a game can be frozen instead of closed, so another one can start, and picked up
/// later exactly where it was, without starting it again. Its processes are suspended and their memory handed to
/// Windows (EmptyWorkingSet), which writes it out to the page file and frees the RAM for the next game; resuming
/// unfreezes it and Windows reads the memory back as the game touches it. It lasts through sleep, not a restart.
///
/// The idea, and how it's done (NtSuspendProcess + EmptyWorkingSet, keeping memory free for the next game, telling a
/// thawed game that devices changed so it finds the controller again, dropping a game's always-on-top first, staying
/// away from games with anti-cheat), come from Scarlett by Hussein Eltarras (MIT; github.com/Eltarras/scarlett).
/// </summary>
public static class QuickResume
{
    public const string Lab = "quickresume";
    public static bool On => Labs.On(Lab);

    /// <summary>Memory Windows should still be able to promise when a game starts (big games commit 8 to 10 GB).</summary>
    public const long ReserveBytes = 10L << 30;

    public sealed class Entry
    {
        public string Key { get; set; } = "";
        public string Name { get; set; } = "";
        public DateTime At { get; set; }
        public List<int> Pids { get; set; } = new();
        public List<long> Starts { get; set; } = new();
        public long CommitBytes { get; set; }
        public long FreedBytes { get; set; }
    }

    public static event Action? Changed;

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
        try { Labs.Put("qr.list", JsonSerializer.Serialize(List)); } catch (Exception) { }
        Changed?.Invoke();
    }

    public static IReadOnlyList<Entry> Games => List;
    public static bool IsSuspended(string key) => List.Any(e => e.Key == key);

    /// <summary>Drops games whose processes have gone (closed elsewhere, crashed, or Windows restarted). True if any went.</summary>
    public static bool Prune()
    {
        int before = List.Count;
        var seen = new HashSet<string>();
        List.RemoveAll(e => !seen.Add(e.Key) || !AnyAlive(e));
        if (List.Count == before) return false;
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

    /// <summary>Freezes the game's processes and pages them out. Returns an error to show, or null when it worked.</summary>
    public static string? Suspend(Game game, IReadOnlyList<int> pids)
    {
        if (Blocker(game) is string why) return why;
        if (IsSuspended(game.Key)) return null;
        if (pids.Count == 0) return "The game isn't running";
        Prune();

        // A fullscreen game often keeps its window always on top; frozen, it couldn't let go and would stay over SquareDeck.
        foreach (var h in WindowsOf(pids, visibleOnly: true))
            if ((GetWindowLong(h, -20 /*GWL_EXSTYLE*/) & 0x8 /*WS_EX_TOPMOST*/) != 0)
                SetWindowPos(h, (IntPtr)(-2) /*HWND_NOTOPMOST*/, 0, 0, 0, 0, 0x0001 | 0x0002 | 0x0010 | 0x4000);
        Thread.Sleep(150);

        var entry = new Entry { Key = game.Key, Name = game.Name, At = DateTime.Now };
        long before = 0, after = 0;
        foreach (int pid in pids)
        {
            var h = OpenProcess(SuspendResume | QueryInformation | SetQuota, false, pid);
            if (h == IntPtr.Zero) continue;
            try
            {
                before += WorkingSet(h);
                entry.CommitBytes += Commit(h);
                if (NtSuspendProcess(h) < 0) continue;
                EmptyWorkingSet(h); // to Windows' lists, then out to the page file
                after += WorkingSet(h);
                entry.Pids.Add(pid);
                entry.Starts.Add(StartTicks(pid));
            }
            finally { CloseHandle(h); }
        }
        if (entry.Pids.Count == 0) return "Windows didn't let SquareDeck freeze it (Store games and protected games can't be)";
        entry.FreedBytes = Math.Max(0, before - after);
        List.Add(entry);
        Save();
        return null;
    }

    /// <summary>Unfreezes a game (it leaves Quick Resume). Its windows are told devices changed, so it finds the controller.</summary>
    public static Entry? Thaw(string key)
    {
        var entry = List.FirstOrDefault(e => e.Key == key);
        if (entry == null) return null;
        Unfreeze(entry);
        NudgeDevices(entry);
        List.Remove(entry);
        Save();
        return entry;
    }

    /// <summary>After thawing: waits (up to 25 s) for the game's window to answer again, so it can be brought to the front.</summary>
    public static async Task WaitResponsiveAsync(Entry entry)
    {
        await Task.Run(() =>
        {
            foreach (var h in WindowsOf(entry.Pids, visibleOnly: false).Take(4))
                SendMessageTimeout(h, 0 /*WM_NULL*/, IntPtr.Zero, IntPtr.Zero, 0x0002 /*SMTO_ABORTIFHUNG*/, 25000, out _);
        });
    }

    /// <summary>
    /// Memory Windows can still promise (bytes). Before a game starts: the oldest suspended games are thawed and asked to
    /// close (they save through their own exit) until <see cref="ReserveBytes"/> is free. Returns the names closed.
    /// </summary>
    public static List<string> MakeRoom()
    {
        var closed = new List<string>();
        Prune();
        if (List.Count == 0) return closed;
        long free = FreeCommit();
        foreach (var oldest in List.OrderBy(e => e.At).ToList())
        {
            if (free >= ReserveBytes) break;
            Unfreeze(oldest);
            foreach (var h in WindowsOf(oldest.Pids, visibleOnly: true)) PostMessage(h, 0x0010 /*WM_CLOSE*/, IntPtr.Zero, IntPtr.Zero);
            List.Remove(oldest);
            free += oldest.CommitBytes;
            closed.Add(oldest.Name);
        }
        if (closed.Count > 0) Save();
        return closed;
    }

    /// <summary>Forgets a game without touching it (it was closed by SquareDeck).</summary>
    public static void Forget(string key)
    {
        if (List.RemoveAll(e => e.Key == key) > 0) Save();
    }

    /// <summary>Lets every suspended game go (the experiment was turned off): they carry on running.</summary>
    public static void ThawAll()
    {
        foreach (var e in List.ToList()) { Unfreeze(e); NudgeDevices(e); }
        List.Clear();
        Save();
    }

    public static long FreeCommit()
    {
        var m = new MemoryStatus { Length = (uint)Marshal.SizeOf<MemoryStatus>() };
        return GlobalMemoryStatusEx(ref m) ? (long)m.AvailPageFile : long.MaxValue;
    }

    // ---------------------------------------------------------------- the processes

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
        foreach (var h in WindowsOf(entry.Pids, visibleOnly: false)) PostMessage(h, 0x0219 /*WM_DEVICECHANGE*/, (IntPtr)0x0007 /*DBT_DEVNODES_CHANGED*/, IntPtr.Zero);
        var pids = new HashSet<int>(entry.Pids);
        IntPtr child = IntPtr.Zero;
        while ((child = FindWindowEx((IntPtr)(-3) /*HWND_MESSAGE*/, child, null, null)) != IntPtr.Zero)
        {
            GetWindowThreadProcessId(child, out uint pid);
            if (pids.Contains((int)pid)) PostMessage(child, 0x0219, (IntPtr)0x0007, IntPtr.Zero);
        }
    }

    private static List<IntPtr> WindowsOf(IEnumerable<int> pids, bool visibleOnly)
    {
        var set = new HashSet<int>(pids);
        var found = new List<IntPtr>();
        EnumWindows((h, _) =>
        {
            GetWindowThreadProcessId(h, out uint pid);
            if (set.Contains((int)pid) && (!visibleOnly || IsWindowVisible(h))) found.Add(h);
            return true;
        }, IntPtr.Zero);
        return found;
    }

    private static bool AnyAlive(Entry e) => e.Pids.Where((p, i) => SameProcess(p, e.Starts.ElementAtOrDefault(i))).Any();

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
        try { return GetProcessTimes(h, out var created, out _, out _, out _) ? DateTime.FromFileTimeUtc(created).Ticks : 0; }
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
