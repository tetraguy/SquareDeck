using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Automation;

namespace SquareDeck.Services;

/// <summary>
/// 10.6.3: brings the window that is actually playing to the front (Multimedia > Now playing > "Open Microsoft
/// Edge"). Starting a browser from its Start menu entry only opens a new tab, so its open windows are looked through
/// instead: the one whose title has the track's name, or, when the track plays in a tab that isn't the one showing,
/// the window with a tab of that name (found through Windows' UI Automation, and switched to).
/// </summary>
public static class PlayerWindows
{
    private delegate bool EnumProc(IntPtr hwnd, IntPtr lParam);
    [DllImport("user32.dll")] private static extern bool EnumWindows(EnumProc callback, IntPtr lParam);
    [DllImport("user32.dll")] private static extern bool IsWindowVisible(IntPtr hwnd);
    [DllImport("user32.dll")] private static extern bool IsIconic(IntPtr hwnd);
    [DllImport("user32.dll")] private static extern bool ShowWindow(IntPtr hwnd, int command);
    [DllImport("user32.dll")] private static extern bool SetForegroundWindow(IntPtr hwnd);
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr hwnd, out uint processId);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetWindowText(IntPtr hwnd, StringBuilder text, int max);
    [DllImport("user32.dll")] private static extern int GetWindowTextLength(IntPtr hwnd);

    /// <summary>The program's open windows (visible, with a title), front to back.</summary>
    private static List<(IntPtr Handle, string Title)> WindowsOf(string program)
    {
        var ids = new HashSet<uint>();
        foreach (var p in Process.GetProcessesByName(program))
        {
            using (p) ids.Add((uint)p.Id);
        }
        var found = new List<(IntPtr, string)>();
        if (ids.Count == 0) return found;
        EnumWindows((hwnd, _) =>
        {
            if (!IsWindowVisible(hwnd)) return true;
            GetWindowThreadProcessId(hwnd, out uint pid);
            if (!ids.Contains(pid)) return true;
            int length = GetWindowTextLength(hwnd);
            if (length == 0) return true;
            var text = new StringBuilder(length + 1);
            GetWindowText(hwnd, text, text.Capacity);
            found.Add((hwnd, text.ToString()));
            return true;
        }, IntPtr.Zero);
        return found;
    }

    private static void Front(IntPtr hwnd)
    {
        const int Restore = 9;
        if (IsIconic(hwnd)) ShowWindow(hwnd, Restore);
        SetForegroundWindow(hwnd);
    }

    /// <summary>The window's tab named after the track, switched to. False when there's none (or the program has no tabs).</summary>
    private static bool SelectTab(IntPtr hwnd, string title)
    {
        try
        {
            var window = AutomationElement.FromHandle(hwnd);
            var tabs = window.FindAll(TreeScope.Descendants, new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.TabItem));
            foreach (AutomationElement tab in tabs)
            {
                string name = tab.Current.Name ?? "";
                if (name.IndexOf(title, StringComparison.OrdinalIgnoreCase) < 0) continue;
                if (tab.TryGetCurrentPattern(SelectionItemPattern.Pattern, out var select)) ((SelectionItemPattern)select).Select();
                else if (tab.TryGetCurrentPattern(InvokePattern.Pattern, out var invoke)) ((InvokePattern)invoke).Invoke();
                else continue;
                return true;
            }
        }
        catch (Exception) { }
        return false;
    }

    /// <summary>
    /// Brings the program's window that is playing <paramref name="title"/> to the front. With no window or tab of that
    /// name, the program's frontmost window comes forward instead (the player is in there somewhere). False when the
    /// program has no window at all.
    /// </summary>
    public static bool Focus(string program, string title)
    {
        var windows = WindowsOf(program);
        if (windows.Count == 0) return false;
        title = title.Trim();
        if (title.Length >= 2)
        {
            // The tab that's playing is the one showing in its window: the window's own title has the name.
            foreach (var (handle, text) in windows)
                if (text.IndexOf(title, StringComparison.OrdinalIgnoreCase) >= 0) { Front(handle); return true; }
            // It plays in a tab behind another one: find the tab and switch to it.
            foreach (var (handle, _) in windows)
                if (SelectTab(handle, title)) { Front(handle); return true; }
        }
        Front(windows[0].Handle);
        return true;
    }
}
