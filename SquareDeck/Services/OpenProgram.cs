using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;

namespace SquareDeck.Services;

/// <summary>
/// "Open a program" on a button: the program is brought to the front when it's already open, and only started when it
/// isn't. Kept as the action "program:(what to open)|(its name)", where what to open is a file or a Start menu app id.
/// </summary>
public static class OpenProgram
{
    public const string Prefix = "program:";

    public static string Action(string target, string name) => Prefix + target + "|" + name.Replace('|', ' ');

    public static bool Is(string? action) => action?.StartsWith(Prefix, StringComparison.Ordinal) == true;

    /// <summary>The program's name, from its action.</summary>
    public static string NameOf(string action)
    {
        int bar = action.LastIndexOf('|');
        return bar > 0 && bar < action.Length - 1 ? action[(bar + 1)..] : Path.GetFileNameWithoutExtension(TargetOf(action));
    }

    private static string TargetOf(string action)
    {
        int bar = action.LastIndexOf('|');
        return bar > 0 ? action[Prefix.Length..bar] : action[Prefix.Length..];
    }

    /// <summary>Brings the program forward, or starts it. Not for the interface thread. What happened: "front", "started" or "failed".</summary>
    public static string Run(string action)
    {
        string target = TargetOf(action);
        try
        {
            if (WindowOf(target) is { } window && window != IntPtr.Zero)
            {
                if (IsIconic(window)) ShowWindow(window, 9 /*restore*/);
                Raise(window);
                return "front";
            }
        }
        catch (Exception ex) { CrashLog.Write("Finding an open program", ex); }
        // Not open, or open with no window (in the tray): starting it is also how such a program is asked to show itself.
        if (Path.IsPathRooted(target) && !File.Exists(target)) return "failed";
        return InstalledApps.Launch(target) ? "started" : "failed";
    }

    /// <summary>The program's window, the one nearest the front when it has several.</summary>
    private static IntPtr WindowOf(string target)
    {
        string? exe = null, process = null;
        if (Path.IsPathRooted(target))
        {
            string ext = Path.GetExtension(target).ToLowerInvariant();
            if (ext == ".exe") exe = target;
            else if (ext == ".lnk")
            {
                var (file, arguments) = Shortcut(target);
                exe = file;
                // Apps that update themselves (Discord and the like) start through "Update.exe --processStart App.exe".
                int at = arguments.IndexOf("--processStart", StringComparison.OrdinalIgnoreCase);
                if (at >= 0) process = arguments[(at + 14)..].TrimStart(' ', '=').Split(' ')[0].Trim('"');
            }
            else return IntPtr.Zero; // a script or a web link: nothing to look for
        }
        else exe = KnownFolderPath(target);

        IntPtr found = IntPtr.Zero;
        EnumWindows((window, _) =>
        {
            if (!IsWindowVisible(window) || GetWindow(window, 4 /*owner*/) != IntPtr.Zero) return true;
            if ((GetWindowLongPtr(window, -20).ToInt64() & 0x80) != 0) return true; // a tool window
            if (GetWindowTextLength(window) == 0) return true;
            GetWindowThreadProcessId(window, out uint pid);
            if (pid == 0 || pid == Environment.ProcessId) return true;
            bool match = false;
            var (path, appId) = ProcessOf(pid);
            if (process != null) match = path != null && string.Equals(Path.GetFileName(path), process, StringComparison.OrdinalIgnoreCase);
            else if (exe != null && path != null) match = string.Equals(path, exe, StringComparison.OrdinalIgnoreCase);
            if (!match && !Path.IsPathRooted(target))
                match = string.Equals(appId, target, StringComparison.OrdinalIgnoreCase) || string.Equals(WindowAppId(window), target, StringComparison.OrdinalIgnoreCase);
            if (!match) return true;
            found = window;
            return false; // windows come front to back: the first is the one used last
        }, IntPtr.Zero);
        return found;
    }

    private static void Raise(IntPtr window)
    {
        // Windows only lets a background app change what's in front right after input: this borrows the front window's.
        IntPtr front = GetForegroundWindow();
        uint theirs = front == IntPtr.Zero ? 0 : GetWindowThreadProcessId(front, out _), mine = GetCurrentThreadId();
        bool joined = theirs != 0 && theirs != mine && AttachThreadInput(mine, theirs, true);
        try
        {
            BringWindowToTop(window);
            WindowActivator.Focus(window);
        }
        finally { if (joined) AttachThreadInput(mine, theirs, false); }
    }

    /// <summary>"{folder id}\Path\app.exe", as the Start menu names desktop programs, as a path on the drive.</summary>
    private static string? KnownFolderPath(string id)
    {
        if (!id.StartsWith('{')) return null;
        int end = id.IndexOf('}');
        if (end < 0 || !Guid.TryParse(id[..(end + 1)], out var folder)) return null;
        if (SHGetKnownFolderPath(ref folder, 0, IntPtr.Zero, out var text) != 0) return null;
        try { return Marshal.PtrToStringUni(text) + id[(end + 1)..]; }
        finally { Marshal.FreeCoTaskMem(text); }
    }

    private static (string? File, string Arguments) Shortcut(string link)
    {
        object? shell = null, item = null;
        try
        {
            var type = Type.GetTypeFromProgID("WScript.Shell");
            if (type == null) return (null, "");
            shell = Activator.CreateInstance(type);
            item = type.InvokeMember("CreateShortcut", System.Reflection.BindingFlags.InvokeMethod, null, shell, new object[] { link });
            if (item == null) return (null, "");
            string? Read(string name) => item.GetType().InvokeMember(name, System.Reflection.BindingFlags.GetProperty, null, item, null) as string;
            return (Read("TargetPath") is { Length: > 0 } file ? file : null, Read("Arguments") ?? "");
        }
        catch (Exception) { return (null, ""); }
        finally
        {
            if (item != null) Marshal.FinalReleaseComObject(item);
            if (shell != null) Marshal.FinalReleaseComObject(shell);
        }
    }

    private static (string? Path, string? AppId) ProcessOf(uint pid)
    {
        IntPtr handle = OpenProcess(0x1000 /*query limited information*/, false, pid);
        if (handle == IntPtr.Zero) return (null, null);
        try
        {
            var text = new StringBuilder(1024);
            uint size = (uint)text.Capacity;
            string? path = QueryFullProcessImageName(handle, 0, text, ref size) ? text.ToString() : null;
            var app = new StringBuilder(512);
            uint length = (uint)app.Capacity;
            return (path, GetApplicationUserModelId(handle, ref length, app) == 0 ? app.ToString() : null);
        }
        finally { CloseHandle(handle); }
    }

    /// <summary>The app id a window gives itself (Chrome, and apps that update themselves, do).</summary>
    private static string? WindowAppId(IntPtr window)
    {
        var id = new Guid("886D8EEB-8CF2-4446-8D02-CDBA1DBDCF99"); // IPropertyStore
        if (SHGetPropertyStoreForWindow(window, ref id, out var store) != 0 || store == null) return null;
        try
        {
            var key = new PropertyKey { Format = new Guid("9F4C2855-9F79-4B39-A8D0-E1D42DE1D5F3"), Id = 5 };
            if (store.GetValue(ref key, out var value) != 0) return null;
            try { return value.Type == 31 /*VT_LPWSTR*/ ? Marshal.PtrToStringUni(value.Pointer) : null; }
            finally { PropVariantClear(ref value); }
        }
        finally { Marshal.ReleaseComObject(store); }
    }

    [StructLayout(LayoutKind.Sequential, Pack = 4)] private struct PropertyKey { public Guid Format; public uint Id; }

    [StructLayout(LayoutKind.Sequential)]
    private struct PropVariant { public ushort Type, R1, R2, R3; public IntPtr Pointer, Pointer2; }

    [ComImport, Guid("886D8EEB-8CF2-4446-8D02-CDBA1DBDCF99"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IPropertyStore
    {
        [PreserveSig] int GetCount(out uint count);
        [PreserveSig] int GetAt(uint index, out PropertyKey key);
        [PreserveSig] int GetValue(ref PropertyKey key, out PropVariant value);
        [PreserveSig] int SetValue(ref PropertyKey key, ref PropVariant value);
        [PreserveSig] int Commit();
    }

    private delegate bool EachWindow(IntPtr window, IntPtr extra);

    [DllImport("user32.dll")] private static extern bool EnumWindows(EachWindow each, IntPtr extra);
    [DllImport("user32.dll")] private static extern bool IsWindowVisible(IntPtr window);
    [DllImport("user32.dll")] private static extern bool IsIconic(IntPtr window);
    [DllImport("user32.dll")] private static extern bool ShowWindow(IntPtr window, int how);
    [DllImport("user32.dll")] private static extern bool BringWindowToTop(IntPtr window);
    [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] private static extern IntPtr GetWindow(IntPtr window, uint which);
    [DllImport("user32.dll")] private static extern IntPtr GetWindowLongPtr(IntPtr window, int index);
    [DllImport("user32.dll")] private static extern int GetWindowTextLength(IntPtr window);
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr window, out uint pid);
    [DllImport("user32.dll")] private static extern bool AttachThreadInput(uint attach, uint to, bool on);
    [DllImport("kernel32.dll")] private static extern uint GetCurrentThreadId();
    [DllImport("kernel32.dll")] private static extern IntPtr OpenProcess(uint access, bool inherit, uint pid);
    [DllImport("kernel32.dll")] private static extern bool CloseHandle(IntPtr handle);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] private static extern bool QueryFullProcessImageName(IntPtr process, uint flags, StringBuilder text, ref uint size);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] private static extern int GetApplicationUserModelId(IntPtr process, ref uint length, StringBuilder id);
    [DllImport("shell32.dll")] private static extern int SHGetKnownFolderPath(ref Guid id, uint flags, IntPtr token, out IntPtr path);
    [DllImport("shell32.dll")] private static extern int SHGetPropertyStoreForWindow(IntPtr window, ref Guid id, out IPropertyStore? store);
    [DllImport("ole32.dll")] private static extern int PropVariantClear(ref PropVariant value);
}
