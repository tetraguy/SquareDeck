namespace SquareDeck.Services;

/// <summary>One of the performance presets, sized to this processor: its limit, CPU boost and Windows' power mode.</summary>
public sealed record PowerPreset(string Id, string Name, string Glyph, string Color, int Level, int Watts, bool Boost, string PowerMode, string About)
{
    /// <summary>How many presets this processor has: <see cref="Level"/> is the place among them.</summary>
    public int Levels { get; init; } = 5;
}

/// <summary>
/// The performance presets of a game's profile, from the longest battery life to the most power. All but the top two turn
/// CPU boost off: the processor then stays cooler and leaves more of a small limit to the graphics.
/// </summary>
public static class PowerPresets
{
    private const int UltraWatts = 6;

    public static List<PowerPreset> For(TdpControl.ChipInfo chip)
    {
        int W(double share) => (int)Math.Round(chip.Min + (chip.Max - chip.Min) * share);
        var all = new List<PowerPreset>
        {
            new("saver", "Battery saver", "\uE863", "#4CC38A", 1, W(0.13), false, "efficiency", "Longest play time. Fine for indie, 2D and older games"),
            new("balanced", "Balanced", "\uE9E9", "#4D9DFF", 2, W(0.33), false, "balanced", "Smooth in most games, quiet and cool"),
            new("plus", "Balanced Plus", "\uE710", "#A78BFA", 3, W(0.43), false, "balanced", "A little more for bigger games, still easy on the battery"),
            new("performance", "Performance", "\uEC4A", "#F5A524", 4, W(0.67), true, "performance", "For demanding games. Uses the battery faster"),
            new("turbo", "Turbo", "\uE945", "#F2555A", 5, chip.Max, true, "performance", "Everything the device has. Best plugged in"),
        };
        // 6 W, for the very lightest games: where the processor goes that low, and Battery saver isn't as low already.
        if (chip.Min <= UltraWatts && all[0].Watts > UltraWatts)
            all.Insert(0, new("ultra", "Ultra saver", "\uEC0A", "#2DD4BF", 1, UltraWatts, false, "efficiency", "For the lightest games, video and retro. Bigger games will be slow"));
        return all.Select((p, i) => p with { Level = i + 1, Levels = all.Count }).ToList();
    }

    /// <summary>The preset these values are, or null when they're something else.</summary>
    public static PowerPreset? Match(List<PowerPreset> presets, int watts, bool? boost, string? mode) =>
        watts <= 0 ? null : presets.FirstOrDefault(p => p.Watts == TdpControl.Clamp(watts) && p.Boost == boost && p.PowerMode == mode);
}
