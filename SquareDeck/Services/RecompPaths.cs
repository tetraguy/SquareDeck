using System.IO;

namespace SquareDeck.Services;

/// <summary>
/// Places a recomp's setup information names ("{install}/saves", "{local}/Game/settings.ini"), as real paths on this PC.
/// The information comes from the web, so a path only counts when it stays inside the place it starts with.
/// </summary>
public static class RecompPaths
{
    private static readonly char Slash = Path.DirectorySeparatorChar;

    /// <summary>The full path, or null when the place isn't one SquareDeck knows or the path climbs out of it.</summary>
    public static string? Resolve(string template, RecompInstall install)
    {
        try
        {
            string text = template.Trim().Replace('/', Slash).Replace('\\', Slash);
            if (text.Length == 0) return null;
            string root, rest;
            if (text[0] == '{')
            {
                int end = text.IndexOf('}');
                if (end < 0) return null;
                string? place = Place(text[1..end].ToLowerInvariant(), install);
                if (place == null) return null;
                (root, rest) = (place, text[(end + 1)..]);
            }
            else if (text[0] == '%')
            {
                int end = text.IndexOf('%', 1);
                if (end < 0) return null;
                string? place = text[1..end].ToUpperInvariant() switch
                {
                    "APPDATA" => Place("appdata", install), "LOCALAPPDATA" => Place("local", install), "USERPROFILE" => Place("home", install), _ => null
                };
                if (place == null) return null;
                (root, rest) = (place, text[(end + 1)..]);
            }
            else if (Path.IsPathRooted(text)) return null;
            else (root, rest) = (install.Folder, text);

            root = Path.GetFullPath(root).TrimEnd(Slash);
            string full = Path.GetFullPath(Path.Combine(root, rest.TrimStart(Slash))).TrimEnd(Slash);
            return full.Equals(root, StringComparison.OrdinalIgnoreCase) || full.StartsWith(root + Slash, StringComparison.OrdinalIgnoreCase) ? full : null;
        }
        catch (Exception) { return null; }
    }

    private static string? Place(string name, RecompInstall install) => name switch
    {
        "install" => install.Folder,
        "data" => Path.Combine(install.Folder, "recompdata"),
        "local" => Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "config" or "appdata" => Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
        "documents" => Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),
        "home" => Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
        _ => null
    } is { Length: > 0 } path ? path : null;

    /// <summary>A program from the recomp's folder is running.</summary>
    public static bool IsRunning(RecompInstall install)
    {
        try
        {
            string prefix = Path.GetFullPath(install.Folder).TrimEnd(Slash) + Slash;
            return ProcessUtil.GetRunningImagePaths().Any(p => p.StartsWith(prefix, StringComparison.OrdinalIgnoreCase));
        }
        catch (Exception) { return false; }
    }
}
