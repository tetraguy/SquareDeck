using System.IO;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace SquareDeck.Services;

/// <summary>One copy of a recomp's saves.</summary>
public sealed record RecompBackup(string File, DateTime When, string Reason, string Tag, bool Manual, int Files, long Size);

/// <summary>
/// Copies of a recomp's saves, each a zip in SquareDeck's own folder: made before an update, before uninstalling, after
/// playing and when asked. Where a recomp keeps its saves comes from Recomp Zone's list, or is a folder the player chose.
/// The newest ten automatic copies stay; the ones made by hand stay until they're deleted.
/// </summary>
public static class RecompSaves
{
    private const int KeepAutomatic = 10;
    private const long MaxFile = 64L << 20, MaxTotal = 1L << 30;
    private const string InfoName = "squaredeck.json";
    private static readonly SemaphoreSlim Gate = new(1, 1);
    private static readonly HashSet<string> NeverSaves = new(StringComparer.OrdinalIgnoreCase) { ".exe", ".dll", ".zip", ".7z", ".rar", ".iso", ".pdb", ".msi", ".pak", ".xci", ".nsp", ".rvz" };

    private sealed class Info
    {
        public string Reason { get; set; } = "";
        public string Tag { get; set; } = "";
        public bool Manual { get; set; }
        public DateTime When { get; set; }
        public string Signature { get; set; } = "";
        public int Files { get; set; }
        public long Size { get; set; }
        public List<string> Places { get; set; } = new();
    }

    /// <summary>One place saves are in: the folder files are kept relative to, and what to take from it.</summary>
    private sealed record Spot(string Template, string Base, string? Pattern);

    public static string FolderFor(string id) => Path.Combine(RecompZone.Folder, "Saves", string.Concat(id.Select(c => Path.GetInvalidFileNameChars().Contains(c) ? '_' : c)));

    /// <summary>The folder the player chose for this one, or null.</summary>
    public static string? ChosenFolder(string id) => RecompPrefs.Current.SaveFolders.GetValueOrDefault(id) is { Length: > 0 } f ? f : null;

    /// <summary>SquareDeck knows where this one saves.</summary>
    public static bool Known(RecompInstall install) => Spots(install).Count > 0;

    private static List<Spot> Spots(RecompInstall install)
    {
        if (ChosenFolder(install.Id) is { } chosen) return new() { new Spot(chosen, chosen, null) };
        var list = new List<Spot>();
        foreach (var template in install.Saves ?? new())
        {
            if (RecompPaths.Resolve(template, install) is not { } path) continue;
            string last = Path.GetFileName(path);
            if (last.Length == 0 || template.TrimEnd('/', '\\', ' ').EndsWith('}')) continue; // a whole place (the game's own folder), not its saves
            if (Path.GetDirectoryName(path)?.Contains('*') == true) continue; // only the last part may be a pattern
            if (last.Contains('*')) list.Add(new Spot(template, Path.GetDirectoryName(path)!, last));
            else if (Directory.Exists(path)) list.Add(new Spot(template, path, null));
            else if (File.Exists(path) || Path.HasExtension(last)) list.Add(new Spot(template, Path.GetDirectoryName(path)!, last));
            else list.Add(new Spot(template, path, null));
        }
        return list;
    }

    private static List<(int Place, string Relative, FileInfo File)> Collect(List<Spot> spots)
    {
        var found = new List<(int, string, FileInfo)>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        for (int i = 0; i < spots.Count; i++)
        {
            var spot = spots[i];
            if (!Directory.Exists(spot.Base)) continue;
            var options = new EnumerationOptions { RecurseSubdirectories = spot.Pattern == null, IgnoreInaccessible = true, AttributesToSkip = FileAttributes.ReparsePoint };
            foreach (var path in Directory.EnumerateFiles(spot.Base, spot.Pattern ?? "*", options))
            {
                var file = new FileInfo(path);
                string relative = Path.GetRelativePath(spot.Base, path);
                if (file.Length > MaxFile || NeverSaves.Contains(file.Extension)) continue;
                if (relative.Split(Path.DirectorySeparatorChar).SkipLast(1).Any(part => part.Equals("cache", StringComparison.OrdinalIgnoreCase))) continue;
                if (seen.Add(path)) found.Add((i, relative, file));
            }
        }
        return found;
    }

    private static string SignatureOf(List<(int Place, string Relative, FileInfo File)> files)
    {
        var text = new StringBuilder();
        foreach (var f in files.OrderBy(f => f.Place).ThenBy(f => f.Relative, StringComparer.OrdinalIgnoreCase))
            text.Append(f.Place).Append('/').Append(f.Relative).Append('|').Append(f.File.Length).Append('|').Append(f.File.LastWriteTimeUtc.Ticks).Append('\n');
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text.ToString())));
    }

    /// <summary>The copies there are, the newest first.</summary>
    public static List<RecompBackup> List(string id)
    {
        var list = new List<RecompBackup>();
        string folder = FolderFor(id);
        if (!Directory.Exists(folder)) return list;
        foreach (var file in Directory.EnumerateFiles(folder, "*.zip"))
            if (Read(file) is { } info) list.Add(new RecompBackup(file, info.When, info.Reason, info.Tag, info.Manual, info.Files, info.Size));
        return list.OrderByDescending(b => b.When).ToList();
    }

    private static Info? Read(string file)
    {
        try
        {
            using var zip = ZipFile.OpenRead(file);
            using var input = zip.GetEntry(InfoName)?.Open();
            return input == null ? null : JsonSerializer.Deserialize<Info>(input);
        }
        catch (Exception) { return null; }
    }

    /// <summary>Makes a copy. False when there's nothing to copy, or nothing changed since the newest one.</summary>
    public static async Task<bool> BackUpAsync(RecompInstall install, string reason, bool manual)
    {
        await Gate.WaitAsync().ConfigureAwait(false);
        try { return await Task.Run(() => BackUp(install, reason, manual)).ConfigureAwait(false); }
        finally { Gate.Release(); }
    }

    /// <summary>A copy made by SquareDeck itself: whatever goes wrong is only written down.</summary>
    public static async Task AutomaticAsync(RecompInstall install, string reason)
    {
        try { if (RecompPrefs.Current.BackUpSaves) await BackUpAsync(install, reason, manual: false).ConfigureAwait(false); }
        catch (Exception ex) { CrashLog.Write("Backing up saves of " + install.Name, ex); }
    }

    private static bool BackUp(RecompInstall install, string reason, bool manual)
    {
        var spots = Spots(install);
        var files = Collect(spots);
        if (files.Count == 0) return false;
        long size = files.Sum(f => f.File.Length);
        if (size > MaxTotal) throw new InvalidOperationException($"There's {SystemStats.Bytes(size)} there, which is more than saves take. Choose the folder that holds only the saves.");
        string signature = SignatureOf(files), folder = FolderFor(install.Id);
        var newest = List(install.Id).FirstOrDefault();
        if (newest != null && Read(newest.File)?.Signature == signature) return false;

        Directory.CreateDirectory(folder);
        var info = new Info { Reason = reason, Tag = install.Tag, Manual = manual, When = DateTime.Now, Signature = signature, Files = files.Count, Size = size, Places = spots.Select(s => s.Template).ToList() };
        string target = Path.Combine(folder, info.When.ToString("yyyy-MM-dd HH-mm-ss-fff", System.Globalization.CultureInfo.InvariantCulture) + ".zip"), temp = target + ".part";
        try
        {
            using (var zip = ZipFile.Open(temp, ZipArchiveMode.Create))
            {
                foreach (var (place, relative, file) in files)
                {
                    var entry = zip.CreateEntry(place + "/" + relative.Replace(Path.DirectorySeparatorChar, '/'), CompressionLevel.Fastest);
                    if (file.LastWriteTime.Year is >= 1980 and <= 2107) entry.LastWriteTime = file.LastWriteTime;
                    using var output = entry.Open();
                    using var input = new FileStream(file.FullName, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                    input.CopyTo(output);
                }
                using var note = zip.CreateEntry(InfoName).Open();
                JsonSerializer.Serialize(note, info);
            }
            File.Move(temp, target, overwrite: true);
        }
        finally { try { File.Delete(temp); } catch (Exception) { } }

        foreach (var old in List(install.Id).Where(b => !b.Manual).Skip(KeepAutomatic))
            try { File.Delete(old.File); } catch (Exception) { }
        return true;
    }

    /// <summary>
    /// Puts a copy back in place of the saves there now, which are copied first. The copy is unpacked and checked before
    /// anything is touched.
    /// </summary>
    public static async Task RestoreAsync(RecompInstall install, RecompBackup backup)
    {
        if (await Task.Run(() => RecompPaths.IsRunning(install))) throw new InvalidOperationException("Close the game first.");
        await Gate.WaitAsync();
        try
        {
            await Task.Run(() =>
            {
                string temp = Path.Combine(RecompZone.Folder, "Saves", "restoring-" + Guid.NewGuid().ToString("N"));
                try
                {
                    ZipFile.ExtractToDirectory(backup.File, temp); // reads every file, and refuses one that would land outside
                    var spots = Spots(install);
                    if (spots.Count == 0) throw new InvalidOperationException("SquareDeck doesn't know where this one keeps its saves. Choose its save folder first.");
                    var wanted = Directory.GetDirectories(temp).Select(d => (Folder: d, Index: int.TryParse(Path.GetFileName(d), out int n) ? n : -1)).Where(x => x.Index >= 0).ToList();
                    if (wanted.Count == 0 || wanted.Any(x => x.Index >= spots.Count))
                        throw new InvalidOperationException("This copy was made from other folders than the ones the saves are in now, so it wasn't put back. The copy is still there: open its folder to use it by hand.");

                    BackUp(install, "Before putting back a copy", manual: false);
                    foreach (var (_, _, file) in Collect(spots)) file.Delete();
                    foreach (var (folder, index) in wanted)
                        foreach (var file in Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories))
                        {
                            string target = Path.Combine(spots[index].Base, Path.GetRelativePath(folder, file));
                            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
                            File.Copy(file, target, overwrite: true);
                        }
                }
                finally { try { if (Directory.Exists(temp)) Directory.Delete(temp, recursive: true); } catch (Exception) { } }
            });
        }
        finally { Gate.Release(); }
    }
}
