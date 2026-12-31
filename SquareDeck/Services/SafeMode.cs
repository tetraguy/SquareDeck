using System.IO;
using System.Runtime.InteropServices;

namespace SquareDeck.Services;

/// <summary>
/// Safe mode: hold Shift (or both bumpers, LB + RB) while SquareDeck starts, or start it with --safe, when a look or an
/// experiment has left it unusable. It starts with the default style, no wallpaper and no experiments. The settings as
/// they were are kept beside the settings file first, so the notice that follows can put them back.
/// </summary>
public static class SafeMode
{
    public const string Argument = "--safe";

    /// <summary>True when this start is a safe-mode one.</summary>
    public static bool Active { get; private set; }

    /// <summary>Where the settings from before safe mode were kept (null when they couldn't be).</summary>
    public static string? BackupFile { get; private set; }

    [DllImport("user32.dll")] private static extern short GetAsyncKeyState(int key);

    [StructLayout(LayoutKind.Sequential)]
    private struct PadState { public uint Packet; public ushort Buttons; public byte LeftTrigger, RightTrigger; public short Lx, Ly, Rx, Ry; }

    [DllImport("xinput1_4.dll", EntryPoint = "XInputGetState")] private static extern int XInputGetState(uint index, out PadState state);

    private static bool _looked;

    private static bool Asked()
    {
        try { if (Environment.GetCommandLineArgs().Any(a => a.Equals(Argument, StringComparison.OrdinalIgnoreCase))) return true; } catch (Exception) { }
        try { if ((GetAsyncKeyState(0x10) & 0x8000) != 0) return true; } catch (Exception) { } // Shift
        try
        {
            for (uint i = 0; i < 4; i++)
                if (XInputGetState(i, out var pad) == 0 && (pad.Buttons & 0x0300) == 0x0300) return true; // LB and RB together
        }
        catch (Exception) { }
        return false;
    }

    /// <summary>Called once with the settings as loaded: in safe mode, their looks and experiments go back to the defaults.</summary>
    public static Settings Apply(Settings s)
    {
        if (_looked) return s; // done already, before the startup animation
        _looked = true;
        try
        {
            if (!Asked()) return s;
            Active = true;
            try
            {
                string file = Path.Combine(Settings.DataDir, "settings.json");
                if (File.Exists(file))
                {
                    string backup = Path.Combine(Settings.DataDir, "settings.before-safe-mode.json");
                    File.Copy(file, backup, overwrite: true);
                    BackupFile = backup;
                }
            }
            catch (Exception) { }
            s.UiStyle = "switch";
            s.Wallpaper = "";
            s.DynamicBackground = "";
            s.Labs = new List<string>();
            s.StartupIntro = false;
        }
        catch (Exception) { }
        return s;
    }

    /// <summary>Puts the settings from before safe mode back (for the next start). False when they couldn't be.</summary>
    public static bool Restore()
    {
        try
        {
            if (BackupFile == null || !File.Exists(BackupFile)) return false;
            File.Copy(BackupFile, Path.Combine(Settings.DataDir, "settings.json"), overwrite: true);
            return true;
        }
        catch (Exception) { return false; }
    }
}
