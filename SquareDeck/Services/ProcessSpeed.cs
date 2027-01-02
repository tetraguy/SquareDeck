using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows.Media;

namespace SquareDeck.Services;

/// <summary>
/// How fast Windows lets SquareDeck run. Started by Xbox mode as its home app while the device is still starting, it can
/// be given the slow treatment meant for things in the background (the efficient cores, a low clock, low disk and memory
/// priority) and keep it for as long as it runs. What's on the screen should never have that, so it's asked for in full.
/// </summary>
public static class ProcessSpeed
{
    /// <summary>What Windows had given SquareDeck when it started, for startup.log.</summary>
    public static string AtStart { get; private set; } = "";

    /// <summary>On the screen: the ordinary speed, whatever Windows thought.</summary>
    public static void Full(bool first = false)
    {
        if (first) AtStart = Describe();
        try
        {
            using var me = Process.GetCurrentProcess();
            if (me.PriorityClass != ProcessPriorityClass.Normal) me.PriorityClass = ProcessPriorityClass.Normal;
        }
        catch (Exception) { }
        try
        {
            IntPtr self = GetCurrentProcess();
            var throttling = new Throttling { Version = 1, Control = ExecutionSpeed | TimerResolution, State = 0 };
            SetProcessInformation(self, ProcessPowerThrottling, ref throttling, Marshal.SizeOf<Throttling>());
            int normal = 2, memory = 5;
            NtSetInformationProcess(self, IoPriority, ref normal, sizeof(int));
            SetProcessInformation(self, ProcessMemoryPriority, ref memory, sizeof(int));
        }
        catch (Exception) { }
    }

    /// <summary>Behind a game: Windows decides again.</summary>
    public static void Auto()
    {
        try
        {
            var throttling = new Throttling { Version = 1 };
            SetProcessInformation(GetCurrentProcess(), ProcessPowerThrottling, ref throttling, Marshal.SizeOf<Throttling>());
        }
        catch (Exception) { }
    }

    /// <summary>Priority, throttling, disk and memory priority, and whether WPF has the graphics card (tier 2) or not (tier 0).</summary>
    public static string Describe()
    {
        string text = "";
        try
        {
            using var me = Process.GetCurrentProcess();
            text = "priority=" + me.PriorityClass;
            IntPtr self = GetCurrentProcess();
            var throttling = new Throttling { Version = 1 };
            if (GetProcessInformation(self, ProcessPowerThrottling, ref throttling, Marshal.SizeOf<Throttling>())) text += $"  throttling={throttling.Control}/{throttling.State}";
            if (NtQueryInformationProcess(self, IoPriority, out int io, sizeof(int), IntPtr.Zero) >= 0) text += "  disk=" + io;
            int memory = 0;
            if (GetProcessInformation(self, ProcessMemoryPriority, ref memory, sizeof(int))) text += "  memory=" + memory;
        }
        catch (Exception) { }
        try { text += "  tier=" + (RenderCapability.Tier >> 16); } catch (Exception) { }
        return text;
    }

    private const int ProcessMemoryPriority = 0, ProcessPowerThrottling = 4, IoPriority = 33;
    private const uint ExecutionSpeed = 1, TimerResolution = 4;

    [StructLayout(LayoutKind.Sequential)] private struct Throttling { public uint Version, Control, State; }

    [DllImport("kernel32.dll")] private static extern IntPtr GetCurrentProcess();
    [DllImport("kernel32.dll")] private static extern bool SetProcessInformation(IntPtr process, int what, ref Throttling value, int size);
    [DllImport("kernel32.dll")] private static extern bool SetProcessInformation(IntPtr process, int what, ref int value, int size);
    [DllImport("kernel32.dll")] private static extern bool GetProcessInformation(IntPtr process, int what, ref Throttling value, int size);
    [DllImport("kernel32.dll")] private static extern bool GetProcessInformation(IntPtr process, int what, ref int value, int size);
    [DllImport("ntdll.dll")] private static extern int NtSetInformationProcess(IntPtr process, int what, ref int value, int size);
    [DllImport("ntdll.dll")] private static extern int NtQueryInformationProcess(IntPtr process, int what, out int value, int size, IntPtr needed);
}
