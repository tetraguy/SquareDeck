using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace SquareDeck.Services;

/// <summary>One game's profile in a file: which game it's for, the profile, and its frame rate cap (kept apart from the profile).</summary>
public sealed class SharedProfile
{
    public string Key { get; set; } = "";
    public string Name { get; set; } = "";
    public GameProfile? Profile { get; set; }
    public string? FrameCap { get; set; }
}

/// <summary>What a .sdprofile file holds: one game's profile, or many.</summary>
public sealed class ProfileFile
{
    public string App { get; set; } = "";
    public string Kind { get; set; } = "";
    public int Version { get; set; }
    /// <summary>The device it was made on, to say so when it's a different one here.</summary>
    public string? Device { get; set; }
    public List<SharedProfile>? Profiles { get; set; }
}

/// <summary>
/// Game profiles saved to a file and read back (a game's profile page, and Settings > Gaming > Game profiles). A file from
/// someone else can only set what a profile sets: launch options, scripts, environment variables and running as
/// administrator are never written to it or read from it.
/// </summary>
public static class ProfileShare
{
    public const string Extension = ".sdprofile";
    private const string AppName = "SquareDeck", KindName = "game-profiles";
    private const long MaxSize = 5_000_000;

    private static readonly JsonSerializerOptions Json = new() { WriteIndented = true, DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingDefault };

    /// <summary>What there is to save for a game; null when it has no profile (or cap) of its own.</summary>
    public static SharedProfile? Of(Game game, LibraryStore library)
    {
        var profile = library.Find(game.Key)?.Profile;
        string cap = Eight.FpsChoice(game.Key);
        if (profile is null or { IsEmpty: true } && cap.Length == 0) return null;
        return new SharedProfile { Key = game.Key, Name = game.Name, Profile = Copy(profile) ?? new GameProfile(), FrameCap = cap.Length > 0 ? cap : null };
    }

    public static GameProfile? Copy(GameProfile? p) => p == null ? null : JsonSerializer.Deserialize<GameProfile>(JsonSerializer.Serialize(p, Json), Json);

    /// <summary>Writes them to a new file in the folder (never over one that's there). Its path.</summary>
    public static string Save(IReadOnlyList<SharedProfile> profiles, string folder, string name)
    {
        string safe = string.Concat(name.Select(ch => Path.GetInvalidFileNameChars().Contains(ch) ? ' ' : ch)).Trim().TrimEnd('.');
        if (safe.Length == 0) safe = "Game profile";
        if (safe.Length > 100) safe = safe[..100].Trim();
        string path = Path.Combine(folder, safe + Extension);
        for (int i = 2; File.Exists(path); i++) path = Path.Combine(folder, $"{safe} ({i}){Extension}");
        File.WriteAllText(path, JsonSerializer.Serialize(new ProfileFile
        {
            App = AppName, Kind = KindName, Version = 1, Device = Handheld.IsHandheld ? Handheld.DisplayName : null, Profiles = profiles.ToList(),
        }, Json));
        return path;
    }

    /// <summary>Reads a file. Throws with a plain reason when it isn't one of these.</summary>
    public static ProfileFile Read(string path)
    {
        if (new FileInfo(path).Length > MaxSize) throw new InvalidDataException("This file is too big to be a game profile.");
        ProfileFile? file = null;
        try { file = JsonSerializer.Deserialize<ProfileFile>(File.ReadAllText(path), Json); }
        catch (JsonException) { }
        if (file == null || file.App != AppName || file.Kind != KindName) throw new InvalidDataException("This isn't a SquareDeck game profile.");
        if (file.Version > 1) throw new InvalidDataException("This file was made by a newer SquareDeck. Update SquareDeck to use it.");
        file.Profiles = (file.Profiles ?? new()).Where(p => p is { Profile: not null }).ToList();
        if (file.Profiles.Count == 0) throw new InvalidDataException("There are no game profiles in this file.");
        foreach (var p in file.Profiles) { p.Key ??= ""; p.Name ??= ""; }
        return file;
    }

    /// <summary>
    /// Makes a profile from a file fit this PC: numbers within what's possible here, and no power plan or sound output this PC
    /// doesn't have. What was left out is added to <paramref name="left"/>.
    /// </summary>
    public static async Task<GameProfile> FitAsync(GameProfile from, HashSet<string> left)
    {
        var p = Copy(from)!;
        static int Between(int v, int least, int most) => v <= 0 ? 0 : Math.Clamp(v, least, most);
        if (p.Width is < 640 or > 16384 || p.Height is < 360 or > 16384) p.Width = p.Height = 0;
        if (p.RefreshRate is < 20 or > 1000) p.RefreshRate = 0;
        p.TdpWatts = p.TdpWatts <= 0 ? 0 : TdpControl.Clamp(Math.Min(p.TdpWatts, 200));
        p.TdpPluggedWatts = p.TdpPluggedWatts <= 0 ? 0 : TdpControl.Clamp(Math.Min(p.TdpPluggedWatts, 200));
        p.MaxCpu = Between(p.MaxCpu, 20, 100);
        p.CpuCores = Between(p.CpuCores, 25, 100);
        if (p.LightPercent is int light) p.LightPercent = Math.Clamp(light, 0, 100);
        if (p.Vibration is int shake) p.Vibration = Math.Clamp(shake, 0, 100);
        if (p.StartWith is not (null or "steam" or "exe")) p.StartWith = null;
        if (p.SpotifyUri is { } music && music != "squaredeck:liked" && !music.StartsWith("spotify:", StringComparison.Ordinal)) p.SpotifyUri = p.SpotifyName = null;
        if (p.FrameGenMode != null && FrameGen.Modes.All(m => m.Id != p.FrameGenMode)) p.FrameGenMode = null;

        if (p.PowerPlanId != null)
        {
            var plans = await PowerSettings.GetPlansAsync();
            var plan = plans.FirstOrDefault(x => string.Equals(x.Id, p.PowerPlanId, StringComparison.OrdinalIgnoreCase));
            if (plan.Id == null && p.PowerPlanName != null) plan = plans.FirstOrDefault(x => string.Equals(x.Name, p.PowerPlanName, StringComparison.OrdinalIgnoreCase));
            if (plan.Id == null) left.Add("power plan");
            (p.PowerPlanId, p.PowerPlanName) = (plan.Id, plan.Id == null ? null : plan.Name);
        }
        if (p.AudioDeviceId != null)
        {
            var outputs = await Task.Run(Audio.GetOutputs);
            var output = outputs.FirstOrDefault(x => x.Id == p.AudioDeviceId);
            if (output.Id == null && p.AudioDeviceName != null) output = outputs.FirstOrDefault(x => string.Equals(x.Name, p.AudioDeviceName, StringComparison.OrdinalIgnoreCase));
            if (output.Id == null) left.Add("sound output");
            (p.AudioDeviceId, p.AudioDeviceName) = (output.Id, output.Id == null ? null : output.Name);
        }
        return p;
    }

    /// <summary>A cap this SquareDeck knows ("off" or a number of frames), or none.</summary>
    public static string Cap(SharedProfile p) => p.FrameCap == "off" || int.TryParse(p.FrameCap, out int fps) && Eight.FpsSteps.Contains(fps) ? p.FrameCap! : "";

    private static string Plain(string name) => string.Concat(name.Where(char.IsLetterOrDigit)).ToLowerInvariant();

    /// <summary>The game here a profile is for: the same game in the same store, else one with the same name.</summary>
    public static Game? Match(SharedProfile p, IReadOnlyList<Game> games)
    {
        string plain = Plain(p.Name);
        return games.FirstOrDefault(g => p.Key.Length > 0 && g.Key == p.Key && (g.IsSteam || Plain(g.Name) == plain))
            ?? (plain.Length > 0 ? games.FirstOrDefault(g => Plain(g.Name) == plain) : null);
    }
}
