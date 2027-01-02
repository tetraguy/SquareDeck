using System.IO;
using System.Security.Principal;
using Microsoft.Win32;

namespace SquareDeck.Services;

/// <summary>The profile picture of the Windows account that's signed in.</summary>
public static class WindowsPicture
{
    /// <summary>The largest copy Windows keeps of it, or null when none was ever set (the grey figure doesn't count).</summary>
    public static string? Find()
    {
        try
        {
            using var me = WindowsIdentity.GetCurrent();
            if (me.User?.Value is not { Length: > 0 } sid) return null;

            // Where Windows notes each size it made of the picture.
            try
            {
                using var key = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\AccountPicture\Users\" + sid);
                if (key != null)
                    foreach (var size in new[] { 1080, 448, 424, 240, 208, 192, 96 })
                        if (key.GetValue("Image" + size) is string file && Own(file)) return file;
            }
            catch (Exception) { }

            // The folder those copies are in.
            string shared = Environment.GetEnvironmentVariable("PUBLIC") ?? @"C:\Users\Public";
            var folder = new DirectoryInfo(Path.Combine(shared, "AccountPictures", sid));
            return folder.Exists
                ? folder.EnumerateFiles().Where(f => Own(f.FullName)).OrderByDescending(f => f.LastWriteTimeUtc.Date).ThenByDescending(f => f.Length).FirstOrDefault()?.FullName
                : null;
        }
        catch (Exception) { return null; }
    }

    private static bool Own(string file) =>
        !file.Contains("User Account Pictures", StringComparison.OrdinalIgnoreCase) // Windows' stand-in pictures
        && Path.GetExtension(file).ToLowerInvariant() is ".jpg" or ".jpeg" or ".png" or ".bmp"
        && File.Exists(file);
}
