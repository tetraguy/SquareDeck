using System.IO;
using System.Security.Cryptography;

namespace SquareDeck.Services;

/// <summary>
/// Moonlight (a free, separate app that plays games from another PC): found, installed with Windows' package manager and
/// told what to do with its own command line. The other PC needs a host program such as Sunshine.
/// </summary>
public static class Moonlight
{
    private const string WingetId = "MoonlightGameStreamingProject.Moonlight";
    public const string DownloadPage = "https://moonlight-stream.org/";

    /// <summary>Moonlight.exe, or null when it isn't installed.</summary>
    public static string? Find()
    {
        foreach (var root in new[] { Environment.SpecialFolder.ProgramFiles, Environment.SpecialFolder.ProgramFilesX86, Environment.SpecialFolder.LocalApplicationData })
            try
            {
                string folder = Environment.GetFolderPath(root);
                foreach (var file in new[] { Path.Combine(folder, "Moonlight Game Streaming", "Moonlight.exe"), Path.Combine(folder, "Programs", "Moonlight Game Streaming", "Moonlight.exe") })
                    if (File.Exists(file)) return file;
            }
            catch (Exception) { }
        return null;
    }

    public static Task<bool> InstallAsync(AppInstallJob job) =>
        job.WingetAsync($"install --id \"{WingetId}\" --exact --source winget --accept-package-agreements --accept-source-agreements --disable-interactivity");

    /// <summary>A PC's name or address as typed, or null when it can't be one (it goes on a command line).</summary>
    public static string? CleanPc(string? typed)
    {
        string pc = (typed ?? "").Trim();
        return pc.Length is > 0 and <= 120 && char.IsLetterOrDigit(pc[0]) | pc[0] == '[' && pc.All(c => char.IsAsciiLetterOrDigit(c) || c is '.' or '-' or '_' or ':' or '[' or ']') ? pc : null;
    }

    public static string NewPin() => RandomNumberGenerator.GetInt32(0, 10000).ToString("0000");

    /// <summary>Sunshine's own page for typing the PIN, on the other PC.</summary>
    public static string PinPage(string pc) => "https://" + (pc.Contains(':') && !pc.StartsWith('[') ? pc[..pc.LastIndexOf(':')] : pc) + ":47990/pin";

    /// <summary>Moonlight opens its window and waits until the PIN is typed on the other PC.</summary>
    public static bool Pair(string exe, string pc, string pin) => ProcessUtil.Start(exe, $"pair {pc} --pin {pin}");

    public static bool Stream(string exe, string pc, string app) => ProcessUtil.Start(exe, $"stream {pc} \"{app.Replace("\"", "").TrimEnd('\\')}\"");

    /// <summary>What the PC offers to play. Null when it didn't answer (off, or not paired).</summary>
    public static async Task<List<string>?> AppsAsync(string exe, string pc)
    {
        try
        {
            using var limit = new CancellationTokenSource(TimeSpan.FromSeconds(25));
            var (code, output) = await ProcessUtil.RunAsync(exe, "list " + pc, limit.Token).ConfigureAwait(false);
            var apps = output.Split('\n').Select(l => l.Trim()).Where(l => l.Length is > 0 and < 150).Distinct().ToList();
            return code == 0 && apps.Count > 0 ? apps : null;
        }
        catch (Exception) { return null; }
    }
}
