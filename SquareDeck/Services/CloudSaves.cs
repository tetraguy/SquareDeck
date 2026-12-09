using System.IO;

namespace SquareDeck.Services;

/// <summary>
/// Whether a game's saves are kept in the cloud, as far as SquareDeck can tell without guessing. Steam: the game's
/// store page says whether it supports Steam Cloud, and Steam's own record on this PC (userdata\(account)\(game)\
/// remotecache.vdf) says whether saves from here have been synced and when it last touched them. Xbox app games sync
/// through the Xbox account. For other stores it depends on the game and nothing on the PC says, so nothing is shown.
/// </summary>
public static class CloudSaves
{
    /// <param name="Value">The short answer: "Steam Cloud", "This device only", "Xbox cloud".</param>
    /// <param name="Detail">The line under it.</param>
    /// <param name="Safe">False when the saves are only on this device.</param>
    public sealed record Status(string Value, string Detail, bool Safe);

    /// <summary>Steam's record of the game's cloud files on this PC: how many, and when Steam last updated it. Null when there's none.</summary>
    private static (int Files, DateTime When)? SteamRecord(int appId)
    {
        // 10.1.0: the details page asks more than once as it fills in; Steam's files are read once per half minute.
        lock (Known)
            if (Known.TryGetValue(appId, out var had) && Environment.TickCount64 - had.At < 30_000) return had.Record;
        var record = ReadSteamRecord(appId);
        lock (Known)
        {
            if (Known.Count > 200) Known.Clear();
            Known[appId] = (Environment.TickCount64, record);
        }
        return record;
    }

    private static readonly Dictionary<int, (long At, (int Files, DateTime When)? Record)> Known = new();

    private static (int Files, DateTime When)? ReadSteamRecord(int appId)
    {
        try
        {
            if (SteamLibrary.FindSteamPath() is not { } steam) return null;
            string userdata = Path.Combine(steam, "userdata");
            if (!Directory.Exists(userdata)) return null;
            (int, DateTime)? best = null;
            foreach (var account in Directory.EnumerateDirectories(userdata))
            {
                string file = Path.Combine(account, appId.ToString(), "remotecache.vdf");
                if (!File.Exists(file)) continue;
                var when = File.GetLastWriteTime(file);
                // Each saved file is a block with a "size" line.
                int files = File.ReadLines(file).Count(l => l.TrimStart().StartsWith("\"size\"", StringComparison.OrdinalIgnoreCase));
                if (best == null || when > best.Value.Item2) best = (files, when);
            }
            return best;
        }
        catch (Exception) { return null; }
    }

    /// <summary>What's known about the game's saves, or null when SquareDeck can't tell.</summary>
    public static Status? For(Game game, StoreDetails? details)
    {
        if (game.IsSteam)
        {
            var record = SteamRecord(game.AppId);
            if (record is { Files: > 0 } r)
                return new Status("Steam Cloud", $"{r.Files} {(r.Files == 1 ? "save file" : "save files")} kept by Steam  ·  last synced {Ui.Ago(r.When)}", true);
            if (details == null) return null; // the store page isn't known yet
            if (details.SteamCloud)
                return new Status("Steam Cloud", game.IsInstalled ? "Supported  ·  nothing synced from this PC yet" : "Your saves come back when you install it", true);
            return new Status("This device only", "No Steam Cloud for this game: its saves aren't backed up", false);
        }
        if (string.Equals(game.Source, "Xbox", StringComparison.OrdinalIgnoreCase))
            return new Status("Xbox cloud", "Saves sync through your Xbox account", true);
        return null;
    }
}
