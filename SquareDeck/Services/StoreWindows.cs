using System.Diagnostics;
using System.Runtime.InteropServices;

namespace SquareDeck.Services;

/// <summary>
/// The store launchers' own windows (Steam, Epic Games, EA app, Ubisoft Connect, GOG Galaxy, Battle.net, Rockstar,
/// Amazon Games): whether one is showing, which is in front, and bringing one forward. Used while a game starts (a
/// sign-in or agreement window can be waiting behind SquareDeck), when a game never appears, and after a game closes
/// (its launcher often takes the front instead of SquareDeck).
/// </summary>
public static class StoreWindows
{
    private static readonly (string Store, string[] Programs)[] Launchers =
    {
        ("Steam", new[] { "steam", "steamwebhelper" }),
        ("Epic Games", new[] { "EpicGamesLauncher" }),
        ("EA app", new[] { "EADesktop", "EALauncher" }),
        ("Ubisoft Connect", new[] { "upc", "UbisoftConnect" }),
        ("GOG Galaxy", new[] { "GalaxyClient" }),
        ("Battle.net", new[] { "Battle.net" }),
        ("Rockstar Games Launcher", new[] { "Launcher", "SocialClubHelper" }),
        ("Amazon Games", new[] { "Amazon Games UI" }),
    };

    /// <summary>The launcher a game starts through, by the names above; null when it has none (or it can't be told).</summary>
    public static string? StoreOf(Game game)
    {
        if (game.IsSteam) return "Steam";
        string s = (game.Source ?? "").ToLowerInvariant();
        if (s.Contains("epic")) return "Epic Games";
        if (s.Contains("ubisoft") || s.Contains("uplay")) return "Ubisoft Connect";
        if (s.Contains("gog")) return "GOG Galaxy";
        if (s.Contains("battle")) return "Battle.net";
        if (s.Contains("rockstar")) return "Rockstar Games Launcher";
        if (s.Contains("amazon")) return "Amazon Games";
        if (s == "ea" || s.Contains("ea app") || s.Contains("origin") || s.StartsWith("ea ")) return "EA app";
        return null;
    }

    [DllImport("user32.dll")] private static extern bool EnumWindows(EnumProc callback, IntPtr lParam);
    [DllImport("user32.dll")] private static extern bool IsWindowVisible(IntPtr hWnd);
    [DllImport("user32.dll")] private static extern bool IsIconic(IntPtr hWnd);
    [DllImport("user32.dll")] private static extern int GetWindowTextLength(IntPtr hWnd);
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint processId);
    [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] private static extern bool SetForegroundWindow(IntPtr hWnd);
    [DllImport("user32.dll")] private static extern bool ShowWindow(IntPtr hWnd, int command);
    [DllImport("user32.dll")] private static extern bool GetWindowRect(IntPtr hWnd, out Rect rect);
    private delegate bool EnumProc(IntPtr hWnd, IntPtr lParam);
    [StructLayout(LayoutKind.Sequential)] private struct Rect { public int Left, Top, Right, Bottom; }

    private static HashSet<int> ProcessIds(string store)
    {
        var ids = new HashSet<int>();
        foreach (var launcher in Launchers)
        {
            if (launcher.Store != store) continue;
            foreach (var name in launcher.Programs)
            {
                try { foreach (var p in Process.GetProcessesByName(name)) { ids.Add(p.Id); p.Dispose(); } }
                catch (Exception) { }
            }
        }
        return ids;
    }

    /// <summary>True when the store's launcher is running at all.</summary>
    public static bool IsRunning(string store) => ProcessIds(store).Count > 0;

    /// <summary>The store's visible, titled window (not minimized, and big enough to be a real window), or zero.</summary>
    public static IntPtr VisibleWindow(string store)
    {
        var ids = ProcessIds(store);
        if (ids.Count == 0) return IntPtr.Zero;
        IntPtr found = IntPtr.Zero;
        try
        {
            EnumWindows((hWnd, _) =>
            {
                if (!IsWindowVisible(hWnd) || IsIconic(hWnd) || GetWindowTextLength(hWnd) == 0) return true;
                GetWindowThreadProcessId(hWnd, out uint pid);
                if (!ids.Contains((int)pid)) return true;
                if (!GetWindowRect(hWnd, out var r) || r.Right - r.Left < 200 || r.Bottom - r.Top < 120) return true;
                found = hWnd;
                return false;
            }, IntPtr.Zero);
        }
        catch (Exception) { }
        return found;
    }

    /// <summary>Brings the store's window to the front. False when it has none showing.</summary>
    public static bool Show(string store)
    {
        var window = VisibleWindow(store);
        if (window == IntPtr.Zero) return false;
        try { ShowWindow(window, 5); return SetForegroundWindow(window); }
        catch (Exception) { return false; }
    }

    /// <summary>The store whose launcher owns the window in front right now, or null.</summary>
    public static string? InFront()
    {
        try
        {
            var front = GetForegroundWindow();
            if (front == IntPtr.Zero) return null;
            GetWindowThreadProcessId(front, out uint pid);
            using var process = Process.GetProcessById((int)pid);
            string name = process.ProcessName;
            foreach (var launcher in Launchers)
                if (launcher.Programs.Any(p => p.Equals(name, StringComparison.OrdinalIgnoreCase))) return launcher.Store;
        }
        catch (Exception) { }
        return null;
    }
}
