using System.IO;
using SquareDeck.Services;

namespace SquareDeck.Screens;

/// <summary>
/// 10.7.0: Settings > Look and feel > Wallpaper and background > Steam startup movie import. Lists the startup movies
/// Steam has on this PC (its own in steamui\movies, and the ones from the Points Shop or added by hand in
/// config\uioverrides\movies) and copies the one you choose into SquareDeck, as its boot video or as a moving
/// background. Only movies Steam has already downloaded are here: more are downloaded in Steam itself (Big Picture >
/// Settings > Customization) or got in the Points Shop, and both are a row away.
/// </summary>
public sealed class SteamMoviesScreen : ListScreen
{
    public const string PointsShop = "https://store.steampowered.com/points/shop/c/startupmovie";
    private static readonly string[] Types = { ".webm", ".mp4", ".m4v", ".mov", ".mkv" };

    /// <summary>One movie: its file, a readable name and where Steam keeps it.</summary>
    public sealed record Movie(string File, string Name, bool Custom);

    private List<Movie>? _movies;
    private bool _steamFound = true;

    public SteamMoviesScreen() : base("Steam startup movies") { }

    /// <summary>SquareDeck's own copies of boot videos (in its data folder).</summary>
    public static string BootFolder => Path.Combine(Settings.DataDir, "bootvideos");

    /// <summary>The two folders Steam keeps startup movies in, for a Steam folder.</summary>
    public static (string BuiltIn, string Custom) Folders(string steam) =>
        (Path.Combine(steam, "steamui", "movies"), Path.Combine(steam, "config", "uioverrides", "movies"));

    /// <summary>Every startup movie Steam has on this PC: the ones you added or got from the Points Shop first, then Steam's own.</summary>
    public static List<Movie> Find(out bool steamFound)
    {
        var found = new List<Movie>();
        string? steam = SteamLibrary.FindSteamPath();
        steamFound = steam != null;
        if (steam == null) return found;
        var (builtIn, custom) = Folders(steam);
        foreach (var (folder, isCustom) in new[] { (custom, true), (builtIn, false) })
        {
            try
            {
                if (!Directory.Exists(folder)) continue;
                foreach (var file in Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories).OrderBy(f => f, StringComparer.OrdinalIgnoreCase))
                {
                    if (!Types.Contains(Path.GetExtension(file).ToLowerInvariant())) continue;
                    try { if (new FileInfo(file).Length < 20 * 1024) continue; } catch (Exception) { continue; } // an empty placeholder
                    found.Add(new Movie(file, Pretty(Path.GetFileNameWithoutExtension(file)), isCustom));
                }
            }
            catch (Exception) { }
        }
        return found;
    }

    /// <summary>"bigpicture_startup" to "Bigpicture startup".</summary>
    private static string Pretty(string name)
    {
        string text = name.Replace('_', ' ').Replace('-', ' ').Trim();
        while (text.Contains("  ")) text = text.Replace("  ", " ");
        return text.Length == 0 ? name : char.ToUpperInvariant(text[0]) + text[1..];
    }

    public override void OnShown() => Look();
    public override void OnResumed() { base.OnResumed(); Look(); } // back from Steam: there may be more now

    private void Look()
    {
        Rebuild();
        _ = Task.Run(() => { var list = Find(out bool steam); return (list, steam); })
            .ContinueWith(t => Dispatcher.BeginInvoke(() => { (_movies, _steamFound) = t.Result; if (Host.IsTop(this)) Rebuild(); }));
    }

    protected override void Build()
    {
        if (_movies == null) { AddNote("Looking for Steam's startup movies…"); return; }
        if (!_steamFound)
        {
            AddNote("Steam wasn't found on this PC. Its startup movies come with Steam, so install Steam first.");
            return;
        }
        var s = Host.Settings;
        AddHeader("On this PC");
        if (_movies.Count == 0)
            AddNote("Steam has no startup movies downloaded yet. Download the ones you own in Steam (below), then come back here.");
        foreach (var m in _movies)
        {
            var movie = m;
            bool boot = s.BootVideo.Length > 0 && string.Equals(s.BootVideo, BootCopy(m), StringComparison.OrdinalIgnoreCase);
            bool background = string.Equals(s.DynamicBackground, BackgroundCopy(m), StringComparison.OrdinalIgnoreCase);
            string? state = boot && background ? "Boot video and background" : boot ? "Boot video" : background ? "Moving background"
                : File.Exists(BootCopy(m)) || File.Exists(BackgroundCopy(m)) ? "Imported" : null;
            AddRow(m.Name, state, "\uE714", click: () => _ = ChooseAsync(movie),
                subtitle: m.Custom ? "From the Points Shop or added by you" : "Comes with Steam");
        }

        AddHeader("Get more");
        AddRow("Download the ones you own, in Steam", null, "\uE896", click: () =>
        {
            ProcessUtil.Open("steam://open/bigpicture");
            Host.ShowToast("STEAM", "Settings > Customization", "In Big Picture, choose a startup movie under Not Downloaded to download it, then come back here.", "", "info", remember: false);
        }, subtitle: "Opens Steam Big Picture. Go to Settings > Customization and pick a movie under Not Downloaded");
        AddRow("Get more in the Steam Points Shop", null, "\uE719", click: () => ProcessUtil.Open("steam://openurl/" + PointsShop),
            subtitle: "Opens the Points Shop's startup movies in Steam, where you're signed in");
        AddRow("Look again", null, "\uE72C", click: Look);

        AddNote("Importing copies the movie into SquareDeck, so it keeps working if Steam removes it. As the boot video it plays when SquareDeck opens " +
                "(Startup chime and intro must be on); as a moving background it loops behind Home.");
    }

    private static string SafeName(Movie m)
    {
        var safe = new string(m.Name.Select(c => Path.GetInvalidFileNameChars().Contains(c) ? ' ' : c).ToArray()).Trim();
        return (safe.Length == 0 ? "Steam movie" : safe) + Path.GetExtension(m.File);
    }
    private static string BootCopy(Movie m) => Path.Combine(BootFolder, SafeName(m));
    private static string BackgroundCopy(Movie m) => Path.Combine(DynamicBackgroundScreen.UserFolder, SafeName(m));

    private async Task ChooseAsync(Movie m)
    {
        int c = await Host.AskAsync(m.Name, "Import this Steam startup movie into SquareDeck.",
            "Use as the boot video", "Use as the moving background", "Just add to moving backgrounds", "Cancel");
        if (c is < 0 or > 2) return;
        string target = c == 0 ? BootCopy(m) : BackgroundCopy(m);
        string? problem = null;
        await Host.RunBusyAsync("Importing " + m.Name, () => Task.Run(() =>
        {
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(target)!);
                // Already there and the same size: it's the same movie, nothing to copy.
                if (!File.Exists(target) || new FileInfo(target).Length != new FileInfo(m.File).Length) File.Copy(m.File, target, true);
            }
            catch (Exception ex) { problem = ex.Message; }
        }));
        if (problem != null) { await Host.AskAsync("Couldn't import it", problem, "OK"); return; }
        var s = Host.Settings;
        if (c == 0)
        {
            s.BootVideo = target;
            bool wasOff = !s.StartupIntro;
            if (wasOff) s.StartupIntro = true; // the boot video only plays with it on
            s.Save();
            Host.ShowToast("BOOT VIDEO", m.Name, wasOff ? "It plays the next time SquareDeck opens. Startup chime and intro was turned on for it."
                : "It plays the next time SquareDeck opens. Any button skips it.", "", "success", remember: false);
        }
        else if (c == 1) Host.UseDynamicBackground(target);
        else Host.ShowToast("IMPORTED", m.Name, "It's in Settings > Moving background now", "", remember: false);
        Rebuild();
    }
}
