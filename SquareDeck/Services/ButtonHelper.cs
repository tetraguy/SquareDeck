using Microsoft.Win32;

namespace SquareDeck.Services;

/// <summary>
/// Clears up after a removed feature: a small copy of SquareDeck used to start at sign-in and answer the ROG Ally's buttons
/// while SquareDeck was closed. On a PC where it was switched on, it's taken out of sign-in and a running one is closed.
/// </summary>
public static class ButtonHelper
{
    /// <summary>How that copy was started. Now it only clears up and closes, without opening SquareDeck.</summary>
    public const string Argument = "--buttons";

    private const string StopName = @"Local\SquareDeck.ButtonHelperStop";
    private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string RunValue = "SquareDeck.Buttons";

    public static void Forget()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(RunKey, writable: true);
            key?.DeleteValue(RunValue, throwOnMissingValue: false);
        }
        catch (Exception) { }
        Stop();
    }

    /// <summary>Closes a running one (it holds SquareDeck's files, so an update can't replace them).</summary>
    public static void Stop()
    {
        try
        {
            if (!EventWaitHandle.TryOpenExisting(StopName, out var stop)) return;
            stop.Set();
            stop.Dispose();
        }
        catch (Exception) { }
    }
}
