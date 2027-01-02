using System.IO;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace SquareDeck.Services;

/// <summary>A copy of a game's saves.</summary>
public sealed record SaveCopy(string File, DateTime When, string Reason, bool Manual, int Files, long Size);

/// <summary>
/// A game's saves, from its options (Manage): where they are, copies of them, and putting a copy back. The places are
/// found by the ways games usually keep saves (Steam's own folder for the game, Unreal's Saved\SaveGames, the game's
/// folder in Documents, Saved Games or AppData), or chosen by you. Copies are ZIP files in SquareDeck's data folder.
/// </summary>
public static class GameSaves
{
    private const string InfoName = "squaredeck-saves.json";
    private const long MaxTotal = 2L * 1024 * 1024 * 1024;
    private const int KeepAutomatic = 10;
    private static readonly SemaphoreSlim Gate = new(1, 1);

    private sealed class Info
    {
        public string Game { get; set; } = "";
        public string Reason { get; set; } = "";
        public bool Manual { get; set; }
        public DateTime When { get; set; }
        public string Signature { get; set; } = "";
        public int Files { get; set; }
        public long Size { get; set; }
        public List<string> Places { get; set; } = new();
    }

    // ---------------------------------------------------------------- where they are

    private static string ChosenKey(Game game) => "savefolder." + game.Key;

    public static string? Chosen(Game game) => Labs.Get(ChosenKey(game)) is { Length: > 0 } folder ? folder : null;

    public static void Choose(Game game, string? folder) => Labs.Put(ChosenKey(game), folder ?? "");

    private static readonly Regex SaveName = new(@"^(save|saves|savegame|savegames|save games|saved games|savedata|save data|save_data|savefiles|savedgames|saveslots?)$", RegexOptions.IgnoreCase | RegexOptions.Compiled);

    /// <summary>The folders this game's saves are in. Looks through folders: not for the interface thread.</summary>
    public static List<string> Places(Game game)
    {
        if (Chosen(game) is { } chosen) return Directory.Exists(chosen) ? new() { chosen } : new();
        var found = new List<string>();
        void Add(string? folder)
        {
            if (string.IsNullOrEmpty(folder) || !Directory.Exists(folder)) return;
            string full = Path.GetFullPath(folder).TrimEnd(Path.DirectorySeparatorChar);
            if (found.Any(f => Within(full, f))) return;      // already in one that's there
            found.RemoveAll(f => Within(f, full));
            if (Directory.EnumerateFiles(full, "*", Deep(8)).Any()) found.Add(full);
        }

        if (game.IsSteam)
            try
            {
                if (SteamLibrary.FindSteamPath() is { } steam && SteamLibrary.GetAccountId() is { } account)
                    Add(Path.Combine(steam, "userdata", account.ToString(), game.AppId.ToString(), "remote"));
            }
            catch (Exception) { }

        string local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        // Unreal games keep them by the project's name, which is the folder beside "Engine" in the game's own folder.
        foreach (var project in UnrealProjects(game.InstallDir))
            Add(Path.Combine(local, project, "Saved", "SaveGames"));

        foreach (var folder in Labs.SettingsFoldersOf(game))
        {
            var inside = new List<string>();
            try { inside = Directory.EnumerateDirectories(folder, "*", Deep(4)).Where(d => SaveName.IsMatch(Path.GetFileName(d))).ToList(); } catch (Exception) { }
            if (inside.Count > 0) foreach (var d in inside) Add(d);
            else if (SizeUpTo(folder, 300L * 1024 * 1024)) Add(folder); // no folder named for saves: all of it, when it's small
        }
        if (!string.IsNullOrEmpty(game.InstallDir) && Directory.Exists(game.InstallDir))
            try { foreach (var d in Directory.EnumerateDirectories(game.InstallDir, "*", Deep(3)).Where(d => SaveName.IsMatch(Path.GetFileName(d))).Take(6)) Add(d); }
            catch (Exception) { }
        return found;
    }

    /// <summary>The project names in an Unreal game's folder (empty for other games).</summary>
    public static List<string> UnrealProjects(string? installDir)
    {
        var list = new List<string>();
        if (string.IsNullOrEmpty(installDir) || !Directory.Exists(installDir)) return list;
        try
        {
            foreach (var root in Directory.EnumerateDirectories(installDir).Prepend(installDir))
                foreach (var d in Directory.EnumerateDirectories(root))
                    if (!Path.GetFileName(d).Equals("Engine", StringComparison.OrdinalIgnoreCase) && Directory.Exists(Path.Combine(d, "Content", "Paks"))) list.Add(Path.GetFileName(d));
        }
        catch (Exception) { }
        return list.Distinct(StringComparer.OrdinalIgnoreCase).ToList();
    }

    private static EnumerationOptions Deep(int depth) => new() { RecurseSubdirectories = true, MaxRecursionDepth = depth, IgnoreInaccessible = true, AttributesToSkip = FileAttributes.ReparsePoint | FileAttributes.System };

    private static bool Within(string folder, string other) =>
        (folder + Path.DirectorySeparatorChar).StartsWith(other.TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);

    private static bool SizeUpTo(string folder, long most)
    {
        long size = 0;
        try { foreach (var f in new DirectoryInfo(folder).EnumerateFiles("*", Deep(12))) if ((size += f.Length) > most) return false; }
        catch (Exception) { return false; }
        return size > 0;
    }

    /// <summary>How many files a place holds, how big they are and when one last changed.</summary>
    public static (int Files, long Size, DateTime? Changed) Look(string folder)
    {
        int files = 0; long size = 0; DateTime? changed = null;
        try
        {
            foreach (var f in new DirectoryInfo(folder).EnumerateFiles("*", Deep(12)))
            {
                files++; size += f.Length;
                if (changed == null || f.LastWriteTime > changed) changed = f.LastWriteTime;
            }
        }
        catch (Exception) { }
        return (files, size, changed);
    }

    // ---------------------------------------------------------------- copies

    public static string FolderFor(Game game) =>
        Path.Combine(Settings.DataDir, "GameSaves", string.Concat(game.Key.Select(c => Path.GetInvalidFileNameChars().Contains(c) ? '_' : c)));

    private static List<(int Place, string Relative, FileInfo File)> Collect(List<string> places)
    {
        var list = new List<(int, string, FileInfo)>();
        for (int i = 0; i < places.Count; i++)
            foreach (var f in new DirectoryInfo(places[i]).EnumerateFiles("*", Deep(12)))
                list.Add((i, Path.GetRelativePath(places[i], f.FullName), f));
        return list;
    }

    private static string SignatureOf(List<(int Place, string Relative, FileInfo File)> files)
    {
        var text = new StringBuilder();
        foreach (var f in files.OrderBy(f => f.Place).ThenBy(f => f.Relative, StringComparer.OrdinalIgnoreCase))
            text.Append(f.Place).Append('/').Append(f.Relative).Append('|').Append(f.File.Length).Append('|').Append(f.File.LastWriteTimeUtc.Ticks).Append('\n');
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text.ToString())));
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

    /// <summary>The copies there are, the newest first.</summary>
    public static List<SaveCopy> List(Game game)
    {
        var list = new List<SaveCopy>();
        string folder = FolderFor(game);
        if (!Directory.Exists(folder)) return list;
        foreach (var file in Directory.EnumerateFiles(folder, "*.zip"))
            if (Read(file) is { } info) list.Add(new SaveCopy(file, info.When, info.Reason, info.Manual, info.Files, info.Size));
        return list.OrderByDescending(c => c.When).ToList();
    }

    /// <summary>Makes a copy. False when there's nothing to copy, or nothing changed since the newest one.</summary>
    public static async Task<bool> BackUpAsync(Game game)
    {
        await Gate.WaitAsync().ConfigureAwait(false);
        try { return await Task.Run(() => BackUp(game, Places(game), "Made by you", manual: true)).ConfigureAwait(false); }
        finally { Gate.Release(); }
    }

    private static bool BackUp(Game game, List<string> places, string reason, bool manual)
    {
        var files = Collect(places);
        if (files.Count == 0) return false;
        long size = files.Sum(f => f.File.Length);
        if (size > MaxTotal) throw new InvalidOperationException($"There's {SystemStats.Bytes(size)} there, which is more than saves take. Choose the folder that holds only the saves.");
        string signature = SignatureOf(files), folder = FolderFor(game);
        if (List(game).FirstOrDefault() is { } newest && Read(newest.File)?.Signature == signature) return false;

        Directory.CreateDirectory(folder);
        var info = new Info { Game = game.Name, Reason = reason, Manual = manual, When = DateTime.Now, Signature = signature, Files = files.Count, Size = size, Places = places };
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
        foreach (var old in List(game).Where(c => !c.Manual).Skip(KeepAutomatic))
            try { File.Delete(old.File); } catch (Exception) { }
        return true;
    }

    /// <summary>
    /// Puts a copy back in place of the saves there now, which are copied first. The copy is unpacked and checked before
    /// anything is touched.
    /// </summary>
    public static async Task RestoreAsync(Game game, SaveCopy copy)
    {
        await Gate.WaitAsync();
        try
        {
            await Task.Run(() =>
            {
                string temp = Path.Combine(Settings.DataDir, "GameSaves", "restoring-" + Guid.NewGuid().ToString("N"));
                try
                {
                    ZipFile.ExtractToDirectory(copy.File, temp); // reads every file, and refuses one that would land outside
                    var info = Read(copy.File) ?? throw new InvalidOperationException("This copy can't be read.");
                    var places = Places(game);
                    // Only into folders known to hold this game's saves now (an emptied or deleted one counts when a copy was made from it here).
                    var wanted = Directory.GetDirectories(temp).Select(d => (Folder: d, Index: int.TryParse(Path.GetFileName(d), out int n) ? n : -1)).Where(x => x.Index >= 0 && x.Index < info.Places.Count).ToList();
                    string user = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
                    bool Fine(string place) => places.Any(p => Within(place, p)) || (Within(place, user) && place.Length > user.Length + 1) ||
                        (!string.IsNullOrEmpty(game.InstallDir) && Within(place, game.InstallDir)) || (SteamLibrary.FindSteamPath() is { } steam && Within(place, Path.Combine(steam, "userdata")));
                    if (wanted.Count == 0 || wanted.Any(x => !Fine(info.Places[x.Index])))
                        throw new InvalidOperationException("This copy was made from other folders than the ones the saves are in now, so it wasn't put back. The copy is still there: open its folder to use it by hand.");

                    var targets = wanted.Select(x => info.Places[x.Index]).Where(Directory.Exists).ToList();
                    BackUp(game, targets, "Before putting back a copy", manual: false);
                    foreach (var (_, _, file) in Collect(targets)) file.Delete();
                    foreach (var (folder, index) in wanted)
                        foreach (var file in Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories))
                        {
                            string target = Path.Combine(info.Places[index], Path.GetRelativePath(folder, file));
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
