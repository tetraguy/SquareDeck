namespace SquareDeck.Services;

/// <summary>
/// 10.1.0: AMD Software's graphics switches, from SquareDeck (Settings > Performance > GPU Settings), and a game's own
/// choice of them while it runs (its game profile). They're the driver's own settings, changed through AMD's library
/// the way AMD Software changes them (see <see cref="AmdAdlx"/>), so AMD Software and Armoury Crate show the same.
/// </summary>
public static class AmdGraphics
{
    public sealed record Feature(string Id, string Name, string About, string? LevelName = null, string? Level2Name = null, string Unit = "%");

    /// <summary>In the order AMD Software lists them.</summary>
    public static readonly Feature[] Features =
    {
        new("rsr", "Radeon Super Resolution (RSR)", "Upscaling done by the driver, for more frames: set the game to a lower resolution, full screen", "Sharpness"),
        new("afmf", "AMD Fluid Motion Frames", "Adds generated frames between the game's own, for smoother motion"),
        new("fsr", "AMD FSR Upscaling", "Upgrades supported games to the latest FSR upscaling"),
        new("antilag", "Radeon Anti-Lag", "Less delay between your input and the picture"),
        new("boost", "Radeon Boost", "Lowers the resolution while the picture moves fast, for more frames", "Minimum resolution"),
        new("chill", "Radeon Chill", "Lowers the frame rate while little is moving, to save power", "Idle FPS", "Peak FPS", " FPS"),
        new("sharpen", "Radeon Image Sharpening", "Brings back detail, at almost no cost", "Sharpness"),
    };

    public static Feature? Find(string id) => Features.FirstOrDefault(f => f.Id == id);

    private static string _appliedKey = "";
    private static readonly object Gate = new();

    /// <summary>
    /// The game that's running and its profile (null when none), checked every second or two. A game's own choices
    /// are set once as it starts (and again when its profile is edited); what each of those switches was before is
    /// kept, on disk too, and put back when the game closes.
    /// </summary>
    public static void SetRunning(Game? game, GameProfile? profile)
    {
        var wanted = game != null && profile?.Amd is { Count: > 0 } amd ? amd : null;
        string key = wanted == null ? "" : game!.Key + "|" + string.Join(";", wanted.OrderBy(p => p.Key).Select(p => p.Key + "=" + (p.Value ? 1 : 0)));
        if (key == _appliedKey) return;
        _appliedKey = key;
        var copy = wanted == null ? null : new Dictionary<string, bool>(wanted);
        _ = Task.Run(() =>
        {
            lock (Gate)
            {
                try
                {
                    Restore(); // the last game's, or this game's before its profile was edited
                    if (copy == null) return;
                    var before = new List<string>();
                    // What's turned off first: some of these can't run beside each other.
                    foreach (var (id, on) in copy.OrderBy(p => p.Value))
                    {
                        if (AmdAdlx.IsOn(id) is not bool now || now == on) continue;
                        if (AmdAdlx.SetOn(id, on)) before.Add(id + "=" + (now ? 1 : 0));
                    }
                    Labs.Put("amdbefore", string.Join(";", before));
                }
                catch (Exception) { }
            }
        });
    }

    /// <summary>Puts back what a game's profile changed. Also at start, for a SquareDeck that closed mid-game.</summary>
    public static void Restore()
    {
        string saved = Labs.Get("amdbefore");
        if (saved.Length == 0) return;
        Labs.Put("amdbefore", "");
        var before = saved.Split(';', StringSplitOptions.RemoveEmptyEntries).Select(p => p.Split('=')).Where(p => p.Length == 2).ToList();
        foreach (var p in before.OrderBy(p => p[1])) // again, off before on
            try { AmdAdlx.SetOn(p[0], p[1] == "1"); } catch (Exception) { }
    }

    /// <summary>The amounts to offer for a feature's level: its own steps when there are few, else about a dozen spread across its range, the one in use among them.</summary>
    public static int[] Choices((int Min, int Max, int Step, int Value) level)
    {
        int count = (level.Max - level.Min) / level.Step + 1;
        int every = level.Step * Math.Max(1, (int)Math.Ceiling(count / 12.0));
        var list = new SortedSet<int> { level.Min, level.Max, Math.Clamp(level.Value, level.Min, level.Max) };
        for (int v = level.Min; v <= level.Max; v += every) list.Add(v);
        return list.ToArray();
    }
}
