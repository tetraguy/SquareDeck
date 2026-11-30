using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;

namespace SquareDeck.Services;

/// <summary>
/// 9.0.23, experimental: the MSI Claw A8 (Ryzen Z2 Extreme, board MS-1T8K).
///
/// Its two OEM buttons beside the screen (the MSI button, which opens MSI Center M, and the Quick Settings button) don't
/// reach Windows as keys or controller buttons: the firmware raises them as WMI events, class MSI_Event in root\WMI,
/// with the button in the low byte of MSIEvt (41 the MSI button, 88 Quick Settings, 42 and 49 long presses). SquareDeck
/// listens for those (through Windows' own WMI scripting object, on a thread of its own) and runs the action chosen for
/// each, from the same list as the ROG Ally's buttons.
///
/// MSI Center M acts on the MSI button too. Its server only opens MSI Center M when its launcher process isn't
/// running, so with "Take over the MSI button" on, SquareDeck pauses that launcher while it runs (nothing of MSI's is
/// changed or removed) and lets it go again when SquareDeck closes or the setting is turned off. Quick Settings is left
/// to MSI unless an action is chosen for it.
///
/// TDP goes through MSI's firmware (MSI_ACPI.Set_Data, the way MSI Center M sets its limits), which needs
/// administrator rights, so it's done by SquareDeck's TDP helper task (see Tdp.cs).
///
/// Protocol facts (event codes, WMI classes and indexes, MSI Center M's processes) are from the documentation of
/// Claw Control by mustafameh (MIT, github.com/mustafameh/claw-control); no code was copied.
/// </summary>
public static class MsiClaw
{
    /// <summary>The Claw's buttons, for Settings and the bindings.</summary>
    public static readonly (string Id, string Name)[] Buttons =
    {
        ("msi", "MSI button"), ("msihold", "MSI button (hold)"), ("qs", "Quick Settings button"), ("qshold", "Quick Settings button (hold)"),
    };

    /// <summary>The MSI button opens SquareDeck and its hold the task switcher; Quick Settings stays MSI's.</summary>
    public static Dictionary<string, string> DefaultBindings() => new()
    {
        ["msi"] = "home", ["msihold"] = "taskswitcher", ["qs"] = "", ["qshold"] = "",
    };

    /// <summary>The actions that make sense on the Claw (the Ally-only ones left out).</summary>
    public static IEnumerable<(string Id, string Name)> Actions =>
        AllyButtons.Actions.Where(a => a.Id is not ("armourycrate" or "lights" or "asusmode" or "fan" or "padmouse" or "commandcenter"))
            .Append(("msicenter", "MSI Center M"));

    public static bool IsClaw => Handheld.Vendor == HandheldVendor.Msi;

    /// <summary>A Claw button was pressed (raised on a background thread): the button's id, and the raw code.</summary>
    public static event Action<string, int>? Pressed;

    /// <summary>Listening for the buttons right now.</summary>
    public static bool Listening { get; private set; }

    /// <summary>Why the buttons can't be heard, when they can't ("" when fine).</summary>
    public static string Problem { get; private set; } = "";

    /// <summary>The last code the firmware sent (shown in Settings, to help with buttons this doesn't know yet).</summary>
    public static int LastCode { get; private set; } = -1;

    private static Thread? _thread;
    private static volatile bool _stop;

    /// <summary>Starts or stops listening.</summary>
    public static void Listen(bool on)
    {
        if (on == (_thread != null)) return;
        if (!on) { _stop = true; _thread = null; Listening = false; return; }
        _stop = false;
        _thread = new Thread(ListenLoop) { IsBackground = true, Name = "MSI Claw buttons" };
        _thread.SetApartmentState(ApartmentState.STA);
        _thread.Start();
    }

    private static void ListenLoop()
    {
        int failures = 0;
        while (!_stop)
        {
            try
            {
                var type = Type.GetTypeFromProgID("WbemScripting.SWbemLocator") ?? throw new NotSupportedException("WMI isn't available.");
                dynamic locator = Activator.CreateInstance(type)!;
                dynamic service = locator.ConnectServer(".", "root\\WMI");
                dynamic events = service.ExecNotificationQuery("SELECT * FROM MSI_Event");
                Listening = true;
                Problem = "";
                failures = 0;
                while (!_stop)
                {
                    dynamic evt;
                    try { evt = events.NextEvent(1000); }
                    catch (COMException ex) when ((uint)ex.HResult == 0x80043001) { continue; } // nothing within the second
                    int code;
                    try { code = (int)(Convert.ToUInt32(evt.Properties_.Item("MSIEvt").Value) & 0xFF); }
                    catch (Exception) { continue; }
                    LastCode = code;
                    string? id = code switch { 41 => "msi", 88 => "qs", 42 => "msihold", 49 => "qshold", _ => null };
                    if (id != null) Pressed?.Invoke(id, code);
                }
            }
            catch (Exception ex)
            {
                Listening = false;
                Problem = (uint)ex.HResult == 0x80041003 ? "Windows didn't allow listening to the Claw's buttons (access denied)"
                        : (uint)ex.HResult == 0x80041010 ? "This device doesn't send MSI's button events (no MSI_Event class)"
                        : "Couldn't listen to the Claw's buttons: " + ex.Message;
                // Try again a little later (WMI can be busy just after Windows starts); give up after a few tries.
                if (++failures >= 5) { _thread = null; return; }
                for (int i = 0; i < 20 && !_stop; i++) Thread.Sleep(500);
            }
        }
        Listening = false;
    }

    // ================================================================ taking the MSI button from MSI Center M

    [DllImport("ntdll.dll")] private static extern int NtSuspendProcess(IntPtr process);
    [DllImport("ntdll.dll")] private static extern int NtResumeProcess(IntPtr process);
    [DllImport("kernel32.dll", SetLastError = true)] private static extern IntPtr OpenProcess(uint access, bool inherit, int pid);
    [DllImport("kernel32.dll")] private static extern bool CloseHandle(IntPtr handle);
    private const uint PROCESS_SUSPEND_RESUME = 0x0800;

    private static readonly HashSet<int> Paused = new();
    private static System.Threading.Timer? _keeper;
    private static readonly Dictionary<int, DateTime> HiddenSince = new();

    /// <summary>Whether SquareDeck is keeping MSI Center M from answering the MSI button.</summary>
    public static bool TakingOver => _keeper != null;

    /// <summary>
    /// Pauses MSI Center M's launcher (so its server doesn't open MSI Center M on the MSI button) and keeps an idle,
    /// hidden MSI Center M from answering it, or lets everything go again.
    /// </summary>
    public static void TakeOver(bool on)
    {
        if (on == TakingOver) return;
        if (on) { _keeper = new System.Threading.Timer(_ => Keep(), null, 0, 2000); return; }
        _keeper?.Dispose();
        _keeper = null;
        ReleaseAll();
    }

    private static void Keep()
    {
        try
        {
            foreach (var p in Process.GetProcessesByName("MSI_Center_M_Launcher"))
                using (p)
                {
                    lock (Paused)
                    {
                        if (Paused.Contains(p.Id)) continue;
                        var h = OpenProcess(PROCESS_SUSPEND_RESUME, false, p.Id);
                        if (h == IntPtr.Zero) continue; // MSI's launcher runs as administrator and SquareDeck doesn't: nothing to do
                        try { if (NtSuspendProcess(h) >= 0) Paused.Add(p.Id); }
                        finally { CloseHandle(h); }
                    }
                }
            // MSI Center M itself stays running, hidden, after it's first used, with a listener of its own for the MSI
            // button: closed when it's had no window for a minute (when it's open on purpose it's left alone).
            var seen = new HashSet<int>();
            foreach (var p in Process.GetProcessesByName("MSI Center M"))
                using (p)
                {
                    seen.Add(p.Id);
                    if (p.MainWindowHandle != IntPtr.Zero) { HiddenSince.Remove(p.Id); continue; }
                    if (!HiddenSince.TryGetValue(p.Id, out var since)) { HiddenSince[p.Id] = DateTime.UtcNow; continue; }
                    if (DateTime.UtcNow - since > TimeSpan.FromSeconds(60)) { try { p.Kill(); } catch (Exception) { } }
                }
            foreach (var gone in HiddenSince.Keys.Where(k => !seen.Contains(k)).ToList()) HiddenSince.Remove(gone);
        }
        catch (Exception) { }
    }

    /// <summary>Lets MSI's launcher run again (called when SquareDeck closes, too).</summary>
    public static void ReleaseAll()
    {
        lock (Paused)
        {
            foreach (int pid in Paused)
            {
                var h = OpenProcess(PROCESS_SUSPEND_RESUME, false, pid);
                if (h == IntPtr.Zero) continue;
                try { NtResumeProcess(h); } finally { CloseHandle(h); }
            }
            Paused.Clear();
        }
    }

    /// <summary>Opens MSI Center M (for the "MSI Center M" action).</summary>
    public static void OpenMsiCenter()
    {
        try
        {
            // It's a Store app; its own protocol opens it, else the launcher's usual place.
            foreach (var path in new[]
            {
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), "MSI", "MSI Center M", "MSI Center M.exe"),
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "MSI", "MSI Center M", "MSI Center M.exe"),
            })
                if (File.Exists(path)) { Process.Start(new ProcessStartInfo(path) { UseShellExecute = true }); return; }
            Process.Start(new ProcessStartInfo("explorer.exe", "shell:AppsFolder") { UseShellExecute = true });
        }
        catch (Exception) { }
    }
}
