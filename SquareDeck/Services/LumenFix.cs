using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Net.Http;
using System.Security.Cryptography;

namespace SquareDeck.Services;

/// <summary>
/// "Unreal Engine 5 Lighting Fix" (a game's options, Manage): puts alxn1's d3d12-proxy (github.com/alxn1/d3d12-proxy,
/// MIT licence) beside the game's program. Unreal Engine 5 turns Lumen global illumination off on graphics built into
/// the processor; the proxy reports more graphics memory, so the game keeps it on. SquareDeck isn't part of that
/// project: the files are downloaded from its release page when you ask for them, and checked against the known release.
/// </summary>
public static class LumenFix
{
    public const string Page = "https://github.com/alxn1/d3d12-proxy";
    private const string Download = Page + "/releases/download/r0.0.4/d3d12-proxy.zip";
    private const string ZipHash = "43B656AFF9B98ECC054FDB274C32C995753072D48553C785E0917D3C976BD52D";
    private const string DllHash = "8B6CA9DA9BA801FAD6F226608159AE3782EB8954CDEC5B0F7CEA1C1338EB5D41";
    private const string Dll = "dxgi.dll", Ini = "dxgi_proxy.ini";
    private static readonly HttpClient Http = Net.Client(TimeSpan.FromMinutes(2), "SquareDeck");

    /// <param name="Folder">Where the game's program is, or null when it wasn't found.</param>
    /// <param name="Unreal">It's an Unreal Engine game.</param>
    /// <param name="Major">The engine's version when the program says (5), or 0.</param>
    /// <param name="AntiCheat">The anti-cheat that comes with the game, or null.</param>
    /// <param name="Installed">The fix is there.</param>
    /// <param name="Other">A dxgi.dll that isn't the fix is there (ReShade, OptiScaler and others use the same name).</param>
    public sealed record State(string? Folder, string Program, bool Unreal, int Major, string? AntiCheat, bool Installed, bool Other);

    /// <summary>Looks through the game's folder: not for the interface thread.</summary>
    public static State Look(Game game)
    {
        string root = game.InstallDir ?? "";
        if (root.Length == 0 || !Directory.Exists(root)) return new(null, "", false, 0, null, false, false);
        var deep = new EnumerationOptions { RecurseSubdirectories = true, MaxRecursionDepth = 6, IgnoreInaccessible = true };
        var programs = Directory.EnumerateFiles(root, "*.exe", deep).ToList();
        string Name(string p) => Path.GetFileName(p).ToLowerInvariant();
        bool InBinaries(string p) => Path.GetDirectoryName(p) is { } d && (d.EndsWith(@"Binaries\Win64", StringComparison.OrdinalIgnoreCase) || d.EndsWith(@"Binaries\WinGDK", StringComparison.OrdinalIgnoreCase));
        bool Engine(string p) => p.Contains(@"\Engine\", StringComparison.OrdinalIgnoreCase);
        long Size(string p) { try { return new FileInfo(p).Length; } catch (Exception) { return 0; } }
        // The game itself: "…-Win64-Shipping.exe", else the biggest in Binaries\Win64, else what SquareDeck starts.
        string? program = programs.Where(p => !Engine(p) && Name(p).EndsWith("-shipping.exe")).OrderByDescending(Size).FirstOrDefault()
            ?? programs.Where(p => !Engine(p) && InBinaries(p)).OrderByDescending(Size).FirstOrDefault();
        bool unreal = program != null || GameSaves.UnrealProjects(root).Count > 0;
        program ??= game.LaunchPath.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) && File.Exists(game.LaunchPath) ? game.LaunchPath : programs.Where(p => !Engine(p)).OrderByDescending(Size).FirstOrDefault();
        int major = 0;
        if (unreal && program != null)
            try
            {
                var v = FileVersionInfo.GetVersionInfo(program);
                var m = System.Text.RegularExpressions.Regex.Match(v.ProductVersion ?? "", @"UE(\d)");
                major = m.Success ? m.Groups[1].Value[0] - '0' : v.FileMajorPart is 4 or 5 ? v.FileMajorPart : 0;
            }
            catch (Exception) { }
        string? guard = null;
        try
        {
            foreach (var d in Directory.EnumerateDirectories(root, "*", new EnumerationOptions { RecurseSubdirectories = true, MaxRecursionDepth = 4, IgnoreInaccessible = true }))
            {
                string n = Path.GetFileName(d);
                if (n.Equals("EasyAntiCheat", StringComparison.OrdinalIgnoreCase)) { guard = "Easy Anti-Cheat"; break; }
                if (n.Equals("BattlEye", StringComparison.OrdinalIgnoreCase)) { guard = "BattlEye"; break; }
            }
        }
        catch (Exception) { }
        string? folder = program == null ? null : Path.GetDirectoryName(program);
        bool there = folder != null && File.Exists(Path.Combine(folder, Dll)), ours = there && HashOf(Path.Combine(folder!, Dll)) == DllHash;
        return new(folder, program == null ? "" : Path.GetFileName(program), unreal, major, guard, ours, there && !ours);
    }

    private static string HashOf(string file)
    {
        try { using var s = File.OpenRead(file); return Convert.ToHexString(SHA256.HashData(s)); } catch (Exception) { return ""; }
    }

    /// <summary>Downloads the release, checks it, and puts its two files beside the game's program.</summary>
    public static async Task InstallAsync(string folder)
    {
        byte[] data = await Http.GetByteArrayAsync(Download).ConfigureAwait(false);
        if (Convert.ToHexString(SHA256.HashData(data)) != ZipHash)
            throw new InvalidOperationException("The download isn't the release SquareDeck knows, so nothing was changed. You can look at the project's page yourself.");
        if (File.Exists(Path.Combine(folder, Dll)) && HashOf(Path.Combine(folder, Dll)) != DllHash)
            throw new InvalidOperationException("There's another dxgi.dll beside the game already.");
        using var zip = new ZipArchive(new MemoryStream(data), ZipArchiveMode.Read);
        foreach (var name in new[] { Ini, Dll }) // the settings first, so the library is never there without them
        {
            var entry = zip.GetEntry(name) ?? throw new InvalidOperationException("The download is missing " + name + ".");
            string target = Path.Combine(folder, name);
            if (name == Ini && File.Exists(target)) continue; // settings you've changed stay
            entry.ExtractToFile(target, overwrite: true);
        }
    }

    /// <summary>Takes the fix out again (only its own files).</summary>
    public static void Remove(string folder)
    {
        string dll = Path.Combine(folder, Dll), ini = Path.Combine(folder, Ini), log = Path.Combine(folder, "dxgi_proxy.log");
        if (File.Exists(dll) && HashOf(dll) == DllHash) File.Delete(dll);
        foreach (var f in new[] { ini, log }) if (File.Exists(f)) File.Delete(f);
    }
}
