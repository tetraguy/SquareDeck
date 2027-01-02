using System.IO;
using System.Text.Json;

namespace SquareDeck.Services;

/// <summary>What the user changed about one tile.</summary>
public sealed class ItemOverride
{
    public string? Title { get; set; }
    public bool Favorite { get; set; }
    public bool Hidden { get; set; }
    public string? CoverPath { get; set; }

    /// <summary>User-defined group shown in the game library.</summary>
    public string? Category { get; set; }

    /// <summary>Tracked by the launcher for custom games (Steam tracks its own).</summary>
    public DateTime? LastPlayed { get; set; }

    /// <summary>Steam games started directly (Services/SteamDirect): the program chosen for it, and the one last seen running.</summary>
    public string? SteamExe { get; set; }
    public string? SteamExeSeen { get; set; }
    /// <summary>This Steam game starts directly from its own program even with "Start Steam games directly" off in Settings.</summary>
    public bool SteamDirect { get; set; }

    /// <summary>The user's own score, 1 to 5 stars. 0 means not rated.</summary>
    public int Rating { get; set; }

    /// <summary>"Playing", "Finished", "Dropped" or "Backlog"; null when not set.</summary>
    public string? Status { get; set; }

    public string? Notes { get; set; }

    /// <summary>PC settings applied while this game runs.</summary>
    public GameProfile? Profile { get; set; }
}

/// <summary>Display, power and sound settings to switch to when a game starts. Unset parts are left alone.</summary>
public sealed class GameProfile
{
    public int Width { get; set; }
    public int Height { get; set; }
    public int RefreshRate { get; set; }
    public bool? Hdr { get; set; }
    public string? PowerPlanId { get; set; }
    public string? PowerPlanName { get; set; }
    public string? AudioDeviceId { get; set; }
    public string? AudioDeviceName { get; set; }

    // TDP control for this game (0 / null = the default from Settings). TdpWatts is used on battery,
    // TdpPluggedWatts while the charger is connected (0 = the same as on battery).
    public int TdpWatts { get; set; }
    public int TdpPluggedWatts { get; set; }
    public bool? CpuBoost { get; set; }
    public int MaxCpu { get; set; }
    /// <summary>The share of the CPU's cores Windows may use while the game runs (25–100%; 0 = the default from Settings).</summary>
    public int CpuCores { get; set; }
    public string? PowerMode { get; set; }
    /// <summary>CPU boost and Windows' power mode while the charger is connected (null = the same as on battery).</summary>
    public bool? CpuBoostPlugged { get; set; }
    public string? PowerModePlugged { get; set; }

    public bool HasPower => CpuBoostPlugged != null || PowerModePlugged != null || TdpWatts > 0 || TdpPluggedWatts > 0 || CpuBoost != null || MaxCpu > 0 || CpuCores > 0 || PowerMode != null;

    // The ROG Ally's lights while this game runs (with game lights on in Settings > ROG Ally controls).
    // Null = the game's own color (from its cover); "everyday" = the same as outside games; else an effect id
    // from AllyControl.LightModes. The colors are for one color, breathing and a color per stick (null = the
    // colors from Settings).
    public string? Lights { get; set; }
    /// <summary>Experimental "SquareDeck EQ": the preset while this game runs (null = as outside games, "auto" = match the game).</summary>
    public string? Eq { get; set; }
    public string? LightColor { get; set; }
    public string? LightColor2 { get; set; }
    /// <summary>9.4.1, ROG Ally: the lights' brightness while this game runs (a percent from AllyControl.Brightness; null = Settings'). Put back when the game closes.</summary>
    public int? LightPercent { get; set; }
    /// <summary>9.4.1: the splash animation as this game starts (an id from LaunchSplashScreen.Styles, "random", or "none"; null = Settings').</summary>
    public string? LaunchAnimation { get; set; }
    /// <summary>9.4.1: the chime as this game starts (an id from UiSound.LaunchChimes; null = Settings').</summary>
    public string? LaunchChime { get; set; }
    /// <summary>Performance Boost (memory freed, with its animation) before this game starts: on or off for this game, whatever Settings says (null = Settings').</summary>
    public bool? PerformanceBoost { get; set; }
    /// <summary>How a Steam game starts: "steam" (through Steam, with the game's own launcher), "exe" (straight from its program), or null for Settings' choice.</summary>
    public string? StartWith { get; set; }
    /// <summary>What Spotify plays while this game runs (a Spotify address, or "squaredeck:liked"), its name, and mixed up or in order.</summary>
    public string? SpotifyUri { get; set; }
    public string? SpotifyName { get; set; }
    public bool SpotifyShuffle { get; set; }
    /// <summary>NPU frame generation while this game runs: on or off for this game, whatever Settings says (null = Settings').</summary>
    public bool? FrameGen { get; set; }
    /// <summary>Its mode for this game (an id from FrameGen.Modes; null = Settings').</summary>
    public string? FrameGenMode { get; set; }

    /// <summary>10.1.0: AMD's graphics switches while this game runs (an id from AmdGraphics.Features: on or off; not listed = left as it is). Put back when the game closes.</summary>
    public Dictionary<string, bool>? Amd { get; set; }

    /// <summary>Adrenaline Hook: AMD Software's performance metrics overlay shows while this game runs.</summary>
    public bool AmdMetricsOverlay { get; set; }

    // While this game runs, on the ROG Ally: a fan curve (an id from AllyControl.FanCurves; null = Settings'), rumble
    // strength (null = Settings'), and the Xbox button's light off (null = Settings').
    public string? FanCurve { get; set; }
    public int? Vibration { get; set; }
    public bool? XboxLightOff { get; set; }
    /// <summary>9.3.0, ROG Ally: start the game with the controller in gamepad mode or desktop (mouse) mode (null = leave it as it is). Put back when the game closes.</summary>
    public string? ControllerMode { get; set; }
    // The ROG Ally's screen while this game runs: an ASUS GameVisual mode (VisualModes.Modes' id; null = your usual
    // one) and its color temperature (null = your usual one). Put back when the game closes.
    public int? VisualMode { get; set; }
    public int? VisualTemperature { get; set; }
    /// <summary>The Game Bar widget's quick tiles while this game runs (null = the usual ones).</summary>
    public List<string>? WidgetQuick { get; set; }
    /// <summary>Left from Experimental "Game shaders" (removed in 9.2.5): kept so saved game profiles still load; nothing reads them.</summary>
    public string? Shader { get; set; }
    public int? ShaderAmount { get; set; }

    public bool IsEmpty => Width == 0 && RefreshRate == 0 && Hdr == null && PowerPlanId == null && AudioDeviceId == null && !HasPower
                           && Lights == null && LightColor == null && LightColor2 == null && LightPercent == null && LaunchAnimation == null && LaunchChime == null && PerformanceBoost == null && FrameGen == null && FrameGenMode == null && !AmdMetricsOverlay
                           && FanCurve == null && Vibration == null && XboxLightOff == null && ControllerMode == null && WidgetQuick == null
                           && VisualMode == null && VisualTemperature == null && Eq == null && Shader == null && ShaderAmount == null
                           && Amd is not { Count: > 0 } && StartWith == null && SpotifyUri == null;
}

/// <summary>A game the user added by hand: any program on the PC.</summary>
public sealed class CustomGame
{
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    public string Path { get; set; } = "";
    /// <summary>Launch options passed to the program (Edit information).</summary>
    public string? Arguments { get; set; }
    public int? ReleaseYear { get; set; }
    public DateTime AddedAt { get; set; }
}

/// <summary>An app the user added to the launcher.</summary>
public sealed class AppEntry
{
    public string Name { get; set; } = "";
    public string AppId { get; set; } = "";
}

/// <summary>A named group of games the user put together. A game can be in several.</summary>
public sealed class GameCollection
{
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";

    /// <summary>Segoe MDL2 glyph shown on the tile when there is no picture.</summary>
    public string Icon { get; set; } = "\uE8F1";

    /// <summary>Square picture for the tile; null to show the icon.</summary>
    public string? CoverPath { get; set; }

    /// <summary>Keys of the games in it.</summary>
    public List<string> Games { get; set; } = new();
}

/// <summary>Favorites, titles, covers, categories, collections, hidden games, custom games and added apps (library.json).</summary>
public sealed class LibraryStore
{
    public Dictionary<string, ItemOverride> Items { get; set; } = new();
    public List<AppEntry> Apps { get; set; } = new();
    public List<CustomGame> CustomGames { get; set; } = new();
    public List<GameCollection> Collections { get; set; } = new();

    private static string FilePath => Path.Combine(Settings.DataDir, "library.json");

    public static LibraryStore Load()
    {
        try
        {
            if (File.Exists(FilePath))
            {
                var store = JsonSerializer.Deserialize<LibraryStore>(File.ReadAllText(FilePath)) ?? new LibraryStore();
                // Lists missing from files written by older versions come back null.
                store.Items ??= new();
                store.Apps ??= new();
                store.CustomGames ??= new();
                store.Collections ??= new();
                foreach (var c in store.Collections) { c.Games ??= new(); c.Icon ??= "\uE8F1"; }
                return store;
            }
        }
        catch
        {
            // Unreadable file: start fresh rather than fail to launch.
        }
        return new LibraryStore();
    }

    public void Save()
    {
        try
        {
            SafeFile.WriteSoon(FilePath, () => JsonSerializer.Serialize(this, SafeFile.Indented)); // 9.0.1
        }
        catch
        {
        }
    }

    public ItemOverride? Find(string key) => Items.TryGetValue(key, out var o) ? o : null;

    public ItemOverride For(string key)
    {
        if (!Items.TryGetValue(key, out var o)) Items[key] = o = new ItemOverride();
        return o;
    }
}
