using System.IO;

namespace SquareDeck.Services;

/// <summary>
/// Mutes the device's own speakers while its screen is off (Settings > ROG Ally > Audio). Only what it muted itself is
/// turned back on, and which speakers those are is kept in a small file, so they come back even if SquareDeck was closed
/// or the battery ran out meanwhile.
/// </summary>
public static class QuietScreen
{
    private static readonly object Gate = new();
    private static volatile bool _off;
    private static string Note => Path.Combine(Settings.DataDir, "speakers-muted.txt");

    // Away from the interface's thread: just after waking, Windows' sound service can take seconds to answer.

    public static void ScreenOff(bool mute)
    {
        _off = true;
        if (mute) _ = Task.Run(Mute);
    }

    public static void ScreenOn()
    {
        _off = false;
        _ = Task.Run(async () =>
        {
            // The speakers themselves may take a moment to be back.
            for (int i = 0; i < 20 && !_off; i++)
            {
                if (Restore()) return;
                await Task.Delay(500);
            }
        });
    }

    /// <summary>SquareDeck is closing: the speakers aren't left muted.</summary>
    public static void Closing()
    {
        try { Task.Run(Restore).Wait(1500); } catch (Exception) { }
    }

    private static void Mute()
    {
        lock (Gate)
        {
            try
            {
                if (!_off || File.Exists(Note)) return; // on again already, or still muted from before
                if (Audio.SpeakersInUse() is not { } id) return;
                // Written first: should everything stop right here, they're still turned back on.
                File.WriteAllText(Note, id);
                if (Audio.SetMute(id, true) != false) File.Delete(Note); // muted by you already (or not reachable): left alone
            }
            catch (Exception ex) { CrashLog.Write("Muting the speakers", ex); }
        }
    }

    /// <summary>True when there's nothing left to turn back on.</summary>
    private static bool Restore()
    {
        lock (Gate)
        {
            try
            {
                if (!File.Exists(Note)) return true;
                if (Audio.SetMute(File.ReadAllText(Note).Trim(), false) == null) return false;
                File.Delete(Note);
                return true;
            }
            catch (Exception ex)
            {
                CrashLog.Write("Turning the speakers back on", ex);
                return false;
            }
        }
    }
}
