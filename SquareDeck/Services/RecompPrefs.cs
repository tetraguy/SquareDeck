using System.IO;
using System.Net.Http;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace SquareDeck.Services;

/// <summary>Recomp Zone's own choices, kept in %LocalAppData%\SquareDeck\Recomp\prefs.json.</summary>
public sealed class RecompPrefs
{
    /// <summary>Coming-soon recomps to be told about when they come out.</summary>
    public List<string> Saved { get; set; } = new();
    /// <summary>Recomps whose updates are paused: they stay on the version they're on.</summary>
    public List<string> Paused { get; set; } = new();
    /// <summary>Install updates by themselves, as soon as they're found.</summary>
    public bool AutoUpdate { get; set; }
    /// <summary>Recomps left out of automatic updates.</summary>
    public List<string> NoAutoUpdate { get; set; } = new();
    /// <summary>Leave ended and archived projects out of the Catalog.</summary>
    public bool HideEnded { get; set; }
    /// <summary>The console's label strip across the top of each cover, like the band on a game box.</summary>
    public bool CoverLabels { get; set; } = true;
    /// <summary>Where new recomps go; empty is SquareDeck's own folder.</summary>
    public string InstallRoot { get; set; } = "";
    /// <summary>Ask where each new recomp goes.</summary>
    public bool AskWhere { get; set; }
    /// <summary>Copy saves before updates, before uninstalling and after playing (Services/RecompSaves.cs).</summary>
    public bool BackUpSaves { get; set; } = true;
    /// <summary>Save folders the player chose, by recomp id.</summary>
    public Dictionary<string, string> SaveFolders { get; set; } = new();
    /// <summary>Game settings that are passed to the program when it starts: what was chosen, and the arguments that makes.</summary>
    public Dictionary<string, Dictionary<string, string>> ArgPicks { get; set; } = new();
    public Dictionary<string, List<string>> StartArgs { get; set; } = new();

    private static string FilePath => Path.Combine(RecompZone.Folder, "prefs.json");
    private static RecompPrefs? _current;

    public static RecompPrefs Current
    {
        get
        {
            if (_current != null) return _current;
            try { _current = File.Exists(FilePath) ? JsonSerializer.Deserialize<RecompPrefs>(File.ReadAllText(FilePath)) : null; }
            catch (Exception) { _current = null; }
            return _current ??= new RecompPrefs();
        }
    }

    public void Save()
    {
        try
        {
            Directory.CreateDirectory(RecompZone.Folder);
            SafeFile.WriteAllText(FilePath, JsonSerializer.Serialize(this, SafeFile.Indented));
        }
        catch (Exception) { }
    }

    public bool IsPaused(string id) => Paused.Contains(id);
    public bool AutoUpdates(string id) => AutoUpdate && !NoAutoUpdate.Contains(id) && !Paused.Contains(id);

    public static void Toggle(List<string> list, string id, bool on)
    {
        list.Remove(id);
        if (on) list.Add(id);
        Current.Save();
    }

    /// <summary>The folder new recomps go into: the chosen one, if its drive is still there.</summary>
    public string Root => InstallRoot.Length > 0 && Directory.Exists(Path.GetPathRoot(InstallRoot)) ? InstallRoot : RecompZone.GamesFolder;
}

/// <summary>One place on recomplauncher.com's weekly chart of the most played recomps.</summary>
public sealed record RecompTrend(string Id, int Rank, int Last, string Move);

/// <summary>Trending this week: the site's weekly chart (trending.json), kept for a few hours.</summary>
public static class RecompTrending
{
    private static string FilePath => Path.Combine(RecompZone.Folder, "trending.json");
    public static List<RecompTrend> Entries { get; private set; } = new();
    /// <summary>The chart's first week: nothing to compare with, so no up and down arrows.</summary>
    public static bool FirstWeek { get; private set; }

    public static async Task LoadAsync()
    {
        string? json = null;
        try
        {
            bool fresh = File.Exists(FilePath) && DateTime.Now - File.GetLastWriteTime(FilePath) < TimeSpan.FromHours(4);
            if (fresh) json = await File.ReadAllTextAsync(FilePath);
            else
            {
                try
                {
                    using var http = Net.Client(TimeSpan.FromSeconds(20));
                    http.DefaultRequestHeaders.UserAgent.ParseAdd("SquareDeck-RecompZone/1.0 (+https://github.com/tetraguy/SquareDeck)");
                    json = await http.GetStringAsync(RecompZone.Site + "/trending.json");
                    if (JsonNode.Parse(json)?["entries"] is JsonArray)
                    {
                        Directory.CreateDirectory(RecompZone.Folder);
                        await File.WriteAllTextAsync(FilePath, json);
                    }
                    else json = null;
                }
                catch (Exception) { }
                if (json == null && File.Exists(FilePath)) json = await File.ReadAllTextAsync(FilePath);
            }
            if (json == null) return;
            var root = JsonNode.Parse(json);
            FirstWeek = root?["first"] is JsonValue f && f.TryGetValue<bool>(out var first) && first;
            var list = new List<RecompTrend>();
            if (root?["entries"] is JsonArray entries)
                foreach (var e in entries.OfType<JsonObject>())
                {
                    string id = e["id"] is JsonValue iv && iv.TryGetValue<string>(out var s) ? s : "";
                    int rank = Num(e["rank"]), last = Num(e["last"]);
                    string move = e["move"] is JsonValue mv && mv.TryGetValue<string>(out var m) ? m : "";
                    if (id.Length > 0 && rank > 0) list.Add(new RecompTrend(id, rank, last, move));
                }
            Entries = list.OrderBy(t => t.Rank).ToList();
        }
        catch (Exception) { }
    }

    private static int Num(JsonNode? n) => n is JsonValue v ? (v.TryGetValue<int>(out var i) ? i : v.TryGetValue<double>(out var d) ? (int)d : v.TryGetValue<string>(out var s) && int.TryParse(s, out var p) ? p : 0) : 0;

    /// <summary>How it moved since last week, for the corner of its tile: "#3  ▲2", "#5  New".</summary>
    public static string Label(RecompTrend t)
    {
        string move = FirstWeek ? "" : t.Move switch
        {
            "up" when t.Last > t.Rank => "  ▲" + (t.Last - t.Rank),
            "down" when t.Last > 0 && t.Rank > t.Last => "  ▼" + (t.Rank - t.Last),
            "new" => "  New",
            "re" => "  Back",
            _ => ""
        };
        return "#" + t.Rank + move;
    }
}

/// <summary>
/// Works in the background while SquareDeck runs, not only inside Recomp Zone: tells you when a coming-soon recomp
/// you saved comes out, and installs updates by themselves when that's on. Every few hours.
/// </summary>
public static class RecompWatch
{
    private static System.Windows.Threading.DispatcherTimer? _timer;
    private static bool _busy;

    public static void Start(MainWindow host)
    {
        if (_timer != null) return;
        RecompDownloads.Host = host;
        _timer = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromHours(3) };
        _timer.Tick += async (_, _) => await RunAsync(host);
        _timer.Start();
        // A little after start-up, so it doesn't compete with the launcher's own loading.
        var first = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMinutes(2) };
        first.Tick += async (_, _) => { first.Stop(); await RunAsync(host); };
        first.Start();
    }

    public static async Task RunAsync(MainWindow host)
    {
        var prefs = RecompPrefs.Current;
        if (_busy || (prefs.Saved.Count == 0 && !prefs.AutoUpdate)) return;
        _busy = true;
        try
        {
            if (RecompZone.Games.Count == 0 || prefs.Saved.Count > 0) await RecompZone.LoadAsync();
            NotifyReleased(host);
            if (prefs.AutoUpdate) await RecompDownloads.CheckAsync();
        }
        catch (Exception) { }
        finally { _busy = false; }
    }

    /// <summary>Saved coming-soon recomps that are out now: a notification for each, once.</summary>
    public static void NotifyReleased(MainWindow host)
    {
        var prefs = RecompPrefs.Current;
        if (prefs.Saved.Count == 0 || RecompZone.Games.Count == 0) return;
        bool changed = false;
        foreach (var id in prefs.Saved.ToList())
        {
            var g = RecompZone.Find(id);
            if (g == null || g.Soon) continue;
            prefs.Saved.Remove(id);
            changed = true;
            host.ShowToast("Recomp Zone", g.Name + " is out", g.ForWindows ? "It's in the Catalog now, ready to install." : "It's out, but not for Windows yet.", "", "info");
        }
        if (changed) prefs.Save();
    }
}
