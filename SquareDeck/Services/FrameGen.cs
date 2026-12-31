using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Net.Http;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;

namespace SquareDeck.Services;

/// <summary>
/// Frame generation on the NPU: runs Ally FrameGen by sdil87 (MIT; github.com/sdil87/ally-fg) beside a game. It's a
/// program of its own that captures the screen and shows extra frames between the game's; nothing goes into the game.
/// None of it is part of SquareDeck: it's downloaded when it's first turned on (one version tried with SquareDeck, checked against its
/// checksum; a newer one is suggested and only fetched when you say so), started a little after a game starts and closed when the game closes.
/// </summary>
public static class FrameGen
{
    /// <summary>A version of it to download: where, and the checksum the download has to have.</summary>
    public sealed record Release(string Version, string Url, string Sha256);

    private const string Releases = "https://github.com/sdil87/ally-fg/releases/download/";

    /// <summary>The one downloaded the first time: its settings, window and menu are the ones used below.</summary>
    private static readonly Release Known = new("0.5.0", Releases + "v0.5.0/Ally-FrameGen-v0.5.0-win-x64.zip",
        "39f505170ec4eed383ac2589acb95b8c341372d455ed410e96ba85a78a8bcd4c");

    private const long MaxSize = 150_000_000, MaxUnpacked = 500_000_000;

    /// <summary>What's taken from the download, from its top folder only: the program, its parts and its papers. The model files change between versions.</summary>
    private static bool Takes(string name) => name is "ally_fg.exe" or "LICENSE" ||
        name.IndexOfAny(new[] { '/', '\\', ':' }) < 0 && Path.GetExtension(name).ToLowerInvariant() is ".dll" or ".onnx" or ".bin" or ".json" or ".md" or ".txt";

    private static bool Whole(string folder) => File.Exists(Path.Combine(folder, "ally_fg.exe")) && File.Exists(Path.Combine(folder, "onnxruntime.dll"))
        && Directory.EnumerateFiles(folder, "*.onnx").Any();

    // Its own names: the lock that keeps it to one copy, its window, and its tray menu's Quit.
    private const string LockName = @"Local\AllyFG_SingleInstance_v1", WindowClass = "Ally_FG_DX11_CLS";
    private const int QuitCommand = 103;

    /// <summary>Its modes: SquareDeck's id, its own number, and the name shown.</summary>
    public static readonly (string Id, int Number, string Name)[] Modes =
    {
        ("2x", 0, "2X"), ("3x", 1, "3X"), ("4x", 5, "4X"),
        ("a60", 6, "Aim for 60 FPS"), ("a72", 2, "Aim for 72 FPS"), ("a90", 3, "Aim for 90 FPS"), ("a120", 4, "Aim for 120 FPS"),
    };

    public static string ModeName(string? id) => Modes.FirstOrDefault(m => m.Id == id).Name ?? Modes[0].Name;

    private static string Folder => Path.Combine(Settings.DataDir, "AllyFrameGen");
    private static string Exe => Path.Combine(Folder, "ally_fg.exe");
    private static string Mark => Path.Combine(Folder, "version.txt");

    /// <summary>It's here, whole.</summary>
    public static bool Installed => InstalledVersion != null;

    /// <summary>The version that's here, or null when it isn't.</summary>
    public static string? InstalledVersion
    {
        get
        {
            try { return File.Exists(Mark) && Whole(Folder) && File.ReadAllText(Mark).Trim() is { Length: > 0 } v ? v : null; }
            catch (Exception) { return null; }
        }
    }

    /// <summary>Windows 11 with an AMD processor: the least it needs. Whether there's an NPU it can use is asked with <see cref="NpuFound"/>.</summary>
    public static bool Possible => OperatingSystem.IsWindowsVersionAtLeast(10, 0, 22000) && RuntimeInformation.OSArchitecture == Architecture.X64
        && (Environment.GetEnvironmentVariable("PROCESSOR_IDENTIFIER") ?? "").Contains("AMD", StringComparison.OrdinalIgnoreCase);

    /// <summary>Windows' part for AMD's NPU (it comes with Windows Update) is installed for this account.</summary>
    public static bool NpuFound()
    {
        try
        {
            return new Windows.Management.Deployment.PackageManager()
                .FindPackagesForUserWithPackageTypes(string.Empty, Windows.Management.Deployment.PackageTypes.Main | Windows.Management.Deployment.PackageTypes.Framework)
                .Any(p => p.Id.Name.Contains("WinML.AMD.NPU", StringComparison.OrdinalIgnoreCase));
        }
        catch (Exception) { return false; }
    }

    /// <summary>Why it didn't run last time; null when it did (or hasn't been needed yet).</summary>
    public static string? Problem { get; private set; }

    /// <summary>It's running beside a game now, started by SquareDeck.</summary>
    public static bool Running { get; private set; }

    /// <summary>It couldn't run: why. Raised off the screen's thread.</summary>
    public static event Action<string>? Failed;

    // ---------------------------------------------------------------- getting it

    private static readonly HttpClient Http = Net.Client(TimeSpan.FromMinutes(5), "SquareDeck");

    /// <summary>
    /// The newest version on its GitHub page when that's newer than the one here, else null. Test versions and its
    /// "runtime" packs don't count, and neither does one without a checksum to check the download with.
    /// </summary>
    public static async Task<Release?> NewerAsync()
    {
        if (InstalledVersion is not { } here || !System.Version.TryParse(here, out var mine)) return null;
        using var list = System.Text.Json.JsonDocument.Parse(await Http.GetStringAsync("https://api.github.com/repos/sdil87/ally-fg/releases?per_page=20").ConfigureAwait(false));
        Release? best = null;
        var newest = mine;
        foreach (var r in list.RootElement.EnumerateArray())
        {
            if (r.GetProperty("draft").GetBoolean() || r.GetProperty("prerelease").GetBoolean()) continue;
            string tag = r.GetProperty("tag_name").GetString() ?? "";
            if (!tag.StartsWith('v') || !System.Version.TryParse(tag[1..], out var version) || version <= newest) continue;
            string file = $"Ally-FrameGen-{tag}-win-x64.zip";
            string? sums = null;
            foreach (var a in r.GetProperty("assets").EnumerateArray())
            {
                string name = a.GetProperty("name").GetString() ?? "", url = a.GetProperty("browser_download_url").GetString() ?? "";
                if (!url.StartsWith(Releases + tag + "/", StringComparison.Ordinal)) continue;
                if (name == "SHA256SUMS.txt") sums = url;
                if (name != file) continue;
                string digest = a.TryGetProperty("digest", out var d) && d.ValueKind == System.Text.Json.JsonValueKind.String ? d.GetString() ?? "" : "";
                if (digest.StartsWith("sha256:", StringComparison.OrdinalIgnoreCase) && digest.Length == 71)
                {
                    best = new Release(tag[1..], url, digest[7..]);
                    newest = version;
                }
            }
            if (best?.Version == tag[1..] || sums == null) continue;
            // No checksum from GitHub itself: the author's own list, "<checksum>  <file>" on each line.
            var line = (await Http.GetStringAsync(sums).ConfigureAwait(false)).Split('\n').Select(l => l.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries))
                .FirstOrDefault(l => l.Length == 2 && l[1] == file && l[0].TrimStart('\uFEFF').Length == 64);
            if (line == null) continue;
            best = new Release(tag[1..], Releases + tag + "/" + file, line[0].TrimStart('\uFEFF'));
            newest = version;
        }
        return best;
    }

    /// <summary>
    /// Downloads it from its own GitHub page: the version tried with SquareDeck, or the newer one given. It's unpacked
    /// beside the one that's here and only takes its place once it's whole. Null when it's in, else what went wrong.
    /// </summary>
    public static async Task<string?> InstallAsync(Release? release = null)
    {
        release ??= Known;
        string zip = Path.Combine(Settings.DataDir, "allyframegen.zip"), fresh = Folder + ".new", old = Folder + ".old";
        try
        {
            Directory.CreateDirectory(Settings.DataDir);
            using (var response = await Http.GetAsync(release.Url, HttpCompletionOption.ResponseHeadersRead).ConfigureAwait(false))
            {
                response.EnsureSuccessStatusCode();
                await using var input = await response.Content.ReadAsStreamAsync().ConfigureAwait(false);
                await using var output = File.Create(zip);
                var buffer = new byte[1 << 16];
                long total = 0;
                int n;
                while ((n = await input.ReadAsync(buffer).ConfigureAwait(false)) > 0)
                {
                    if ((total += n) > MaxSize) return "The download isn't the file SquareDeck expected, so it wasn't installed.";
                    await output.WriteAsync(buffer.AsMemory(0, n)).ConfigureAwait(false);
                }
            }
            string actual;
            await using (var check = File.OpenRead(zip)) actual = Convert.ToHexString(await SHA256.HashDataAsync(check).ConfigureAwait(false));
            if (!actual.Equals(release.Sha256, StringComparison.OrdinalIgnoreCase)) return "The download isn't the file SquareDeck expected, so it wasn't installed.";

            return await Task.Run(() =>
            {
                if (Directory.Exists(fresh)) Directory.Delete(fresh, recursive: true);
                Directory.CreateDirectory(fresh);
                using (var archive = ZipFile.OpenRead(zip))
                {
                    var wanted = archive.Entries.Where(e => Takes(e.FullName)).ToList();
                    if (wanted.Sum(e => e.Length) > MaxUnpacked) return "The download isn't the file SquareDeck expected, so it wasn't installed.";
                    foreach (var entry in wanted) entry.ExtractToFile(Path.Combine(fresh, entry.FullName), overwrite: true);
                }
                if (!Whole(fresh)) return "The download is missing files it needs, so it wasn't installed.";
                File.WriteAllText(Path.Combine(fresh, "version.txt"), release.Version);
                lock (Gate)
                {
                    Close();
                    if (Directory.Exists(old)) Directory.Delete(old, recursive: true);
                    bool had = Directory.Exists(Folder);
                    if (had) Directory.Move(Folder, old);
                    try { Directory.Move(fresh, Folder); }
                    catch (Exception)
                    {
                        if (had && !Directory.Exists(Folder)) Directory.Move(old, Folder); // the one that was here stays
                        throw;
                    }
                    Problem = null;
                    _applied = "";
                }
                try { if (Directory.Exists(old)) Directory.Delete(old, recursive: true); } catch (Exception) { }
                return (string?)null;
            }).ConfigureAwait(false);
        }
        catch (Exception ex) { return ex.Message; }
        finally
        {
            try { File.Delete(zip); } catch (Exception) { }
            try { if (Directory.Exists(fresh)) Directory.Delete(fresh, recursive: true); } catch (Exception) { }
        }
    }

    /// <summary>Closes it and deletes its folder. Null when it's gone.</summary>
    public static Task<string?> RemoveAsync() => Task.Run(() =>
    {
        lock (Gate)
        {
            try
            {
                Close();
                _applied = "";
                Problem = null;
                ForgetStartup();
                if (Directory.Exists(Folder)) Directory.Delete(Folder, recursive: true);
                return (string?)null;
            }
            catch (Exception ex) { return ex.Message; }
        }
    });

    /// <summary>Its own menu can make it start with Windows (BOOT): that entry goes with it, if it's for this copy.</summary>
    private static void ForgetStartup()
    {
        try
        {
            using var run = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Run", writable: true);
            if (run?.GetValue("Ally_FG") is string starts && starts.Contains(Exe, StringComparison.OrdinalIgnoreCase)) run.DeleteValue("Ally_FG", throwOnMissingValue: false);
        }
        catch (Exception) { }
        try
        {
            // Newer versions use a scheduled task for it instead.
            const string Task = "AllyFrameGen_AutoStart";
            var (code, xml) = ProcessUtil.RunAsync("schtasks.exe", $"/Query /TN {Task} /XML").GetAwaiter().GetResult();
            if (code == 0 && xml.Contains(Exe, StringComparison.OrdinalIgnoreCase)) ProcessUtil.RunAsync("schtasks.exe", $"/Delete /TN {Task} /F").GetAwaiter().GetResult();
        }
        catch (Exception) { }
    }

    // ---------------------------------------------------------------- with a game

    private static readonly object Gate = new();
    private static volatile string _applied = "";
    private static int _turn;
    private static bool _tidied;
    private static Process? _process;

    /// <summary>On for this game: its profile's choice, or Settings'.</summary>
    public static bool Wanted(Settings s, GameProfile? profile) => profile?.FrameGen ?? s.FrameGen;

    /// <summary>
    /// The game that's running and its profile (null when none), checked every second or two. It starts once the game has
    /// had a few seconds to open, starts again when the choices for it change, and closes with the game.
    /// </summary>
    public static void SetRunning(Game? game, GameProfile? profile, Settings s)
    {
        bool on = game is { IsGame: true } && Wanted(s, profile) && !QuickResume.IsSuspended(game.Key); // nothing to add frames to while it's frozen
        string mode = profile?.FrameGenMode ?? s.FrameGenMode;
        string key = on ? $"{game!.Key}|{mode}|{s.FrameGenCounter}|{s.FrameGenGraph}|{profile?.FrameGen == true}" : "";
        if (!_tidied)
        {
            _tidied = true;
            if (key.Length == 0) _ = Task.Run(() => { if (Installed) lock (Gate) Close(); }); // one left behind by a SquareDeck that didn't close properly
        }
        if (key == _applied) return;
        bool sameGame = on && _applied.StartsWith(game!.Key + "|", StringComparison.Ordinal);
        _applied = key;
        int turn = Interlocked.Increment(ref _turn);
        bool counter = s.FrameGenCounter, graph = s.FrameGenGraph, chosen = profile?.FrameGen == true;
        _ = Task.Run(async () =>
        {
            try
            {
                lock (Gate) Close();
                if (!on) return;
                if (!Installed)
                {
                    Failed?.Invoke(Problem = "Ally FrameGen isn't on this PC yet. Turn frame generation off and on again to download it");
                    return;
                }
                // On for every game: games with anti-cheat are left out unless it's turned on in their own profile.
                if (!chosen && QuickResume.Blocker(game!) != null) return;
                await Task.Delay(sameGame ? 500 : 10000).ConfigureAwait(false);
                if (turn != Volatile.Read(ref _turn)) return; // the game closed, or something changed meanwhile
                string? problem;
                lock (Gate)
                {
                    if (turn != Volatile.Read(ref _turn)) return;
                    problem = Open(Modes.FirstOrDefault(m => m.Id == mode).Number, counter, graph);
                }
                problem ??= await WatchStartAsync(turn).ConfigureAwait(false);
                if (turn != Volatile.Read(ref _turn)) return;
                Problem = problem;
                if (problem != null) Failed?.Invoke(problem);
            }
            catch (Exception ex) { CrashLog.Write("Frame generation", ex); }
        });
    }

    /// <summary>SquareDeck is closing: it goes too, since nothing would close it after the game.</summary>
    public static void Shutdown()
    {
        Interlocked.Increment(ref _turn);
        if (!Installed) return;
        try { lock (Gate) Close(quick: true); } catch (Exception) { }
    }

    private static string? Open(int mode, bool counter, bool graph)
    {
        if (Mutex.TryOpenExisting(LockName, out var other))
        {
            other.Dispose();
            return "Ally FrameGen is already open, started by something else. Quit it from the tray and SquareDeck can run it";
        }
        // Its settings file, in its own words. What was picked in its own menu last time gives way to SquareDeck's choices.
        File.WriteAllText(Path.Combine(Folder, "ally_fg.cfg"), $"mode_idx={mode}\nshow_graph={(graph ? 1 : 0)}\nshow_fps={(counter ? 1 : 0)}\nuse_b1=0\n");
        try { File.Delete(Path.Combine(Folder, "ally_fg_profiles.ini")); } catch (Exception) { }
        try
        {
            _process = Process.Start(new ProcessStartInfo(Exe, "--mode " + mode) { WorkingDirectory = Folder, UseShellExecute = false, CreateNoWindow = true });
            if (_process == null) return "Windows didn't start it";
            Running = true;
            return null;
        }
        catch (Exception ex) { return "Windows didn't start it (" + ex.Message + ")"; }
    }

    /// <summary>
    /// Until its window is there. When it can't run it says so in a message box, which would wait unseen behind the game
    /// with no way to press OK: that's read, closed, and told by SquareDeck instead.
    /// </summary>
    private static async Task<string?> WatchStartAsync(int turn)
    {
        for (int i = 0; i < 90; i++)
        {
            await Task.Delay(1000).ConfigureAwait(false);
            if (turn != Volatile.Read(ref _turn)) return null;
            lock (Gate)
            {
                if (_process is not { } p) return null;
                if (p.HasExited)
                {
                    Close();
                    return "Ally FrameGen closed by itself while starting";
                }
                foreach (var window in WindowsOf(p.Id))
                {
                    string kind = ClassOf(window);
                    if (kind == WindowClass) return null;
                    if (kind != "#32770") continue;
                    string says = TextOf(window);
                    Close(quick: true);
                    return says.Contains("NPU Not Found", StringComparison.OrdinalIgnoreCase) || says.Contains("Startup Error", StringComparison.OrdinalIgnoreCase)
                        ? "It couldn't use this PC's AMD NPU. Windows Update and AMD's NPU driver bring what it needs"
                        : says.Length > 0 ? says : "Ally FrameGen couldn't start";
                }
            }
        }
        lock (Gate) Close(quick: true);
        return "Ally FrameGen took too long to start";
    }

    /// <summary>Asks it to quit the way its tray menu does, and ends it if it doesn't. Also one left behind by a SquareDeck that didn't close properly.</summary>
    private static void Close(bool quick = false)
    {
        var mine = new List<Process>();
        if (_process != null) mine.Add(_process);
        _process = null;
        Running = false;
        foreach (var p in Process.GetProcessesByName("ally_fg"))
        {
            bool ours = false;
            try { ours = mine.All(m => m.Id != p.Id) && string.Equals(p.MainModule?.FileName, Exe, StringComparison.OrdinalIgnoreCase); } catch (Exception) { }
            if (ours) mine.Add(p); else p.Dispose();
        }
        foreach (var p in mine)
        {
            try
            {
                if (!p.HasExited)
                {
                    foreach (var window in WindowsOf(p.Id).Where(w => ClassOf(w) == WindowClass)) PostMessage(window, 0x0111 /*WM_COMMAND*/, (IntPtr)QuitCommand, IntPtr.Zero);
                    if (!p.WaitForExit(quick ? 800 : 3000)) { p.Kill(); p.WaitForExit(1000); }
                }
            }
            catch (Exception) { }
            finally { p.Dispose(); }
        }
    }

    // ---------------------------------------------------------------- windows

    private static List<IntPtr> WindowsOf(int process)
    {
        var found = new List<IntPtr>();
        EnumWindows((h, _) =>
        {
            GetWindowThreadProcessId(h, out uint pid);
            if (pid == process) found.Add(h);
            return true;
        }, IntPtr.Zero);
        return found;
    }

    private static string ClassOf(IntPtr h) { var b = new StringBuilder(64); GetClassName(h, b, b.Capacity); return b.ToString(); }
    private static string TextOf(IntPtr h) { var b = new StringBuilder(256); GetWindowText(h, b, b.Capacity); return b.ToString().Trim(); }

    private delegate bool EnumProc(IntPtr h, IntPtr l);
    [DllImport("user32.dll")] private static extern bool EnumWindows(EnumProc callback, IntPtr l);
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetClassName(IntPtr h, StringBuilder text, int max);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetWindowText(IntPtr h, StringBuilder text, int max);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern bool PostMessage(IntPtr h, uint msg, IntPtr w, IntPtr l);
}
