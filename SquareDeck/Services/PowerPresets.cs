namespace SquareDeck.Services;

/// <summary>One of the five performance presets, sized to this processor: its limit, CPU boost and Windows' power mode.</summary>
public sealed record PowerPreset(string Id, string Name, string Glyph, string Color, int Level, int Watts, bool Boost, string PowerMode, string About);

/// <summary>
/// The five performance presets of a game's profile, from the longest battery life to the most power. The three lower ones turn
/// CPU boost off: the processor then stays cooler and leaves more of a small limit to the graphics.
/// </summary>
public static class PowerPresets
{
    public static List<PowerPreset> For(TdpControl.ChipInfo chip)
    {
        int W(double share) => (int)Math.Round(chip.Min + (chip.Max - chip.Min) * share);
        return new()
        {
            new("saver", "Battery saver", "\uE863", "#4CC38A", 1, W(0.13), false, "efficiency", "Longest play time. Fine for indie, 2D and older games"),
            new("balanced", "Balanced", "\uE9E9", "#4D9DFF", 2, W(0.33), false, "balanced", "Smooth in most games, quiet and cool"),
            new("plus", "Balanced Plus", "\uE710", "#A78BFA", 3, W(0.43), false, "balanced", "A little more for bigger games, still easy on the battery"),
            new("performance", "Performance", "\uEC4A", "#F5A524", 4, W(0.67), true, "performance", "For demanding games. Uses the battery faster"),
            new("turbo", "Turbo", "\uE945", "#F2555A", 5, chip.Max, true, "performance", "Everything the device has. Best plugged in"),
        };
    }

    /// <summary>The preset these values are, or null when they're something else.</summary>
    public static PowerPreset? Match(List<PowerPreset> presets, int watts, bool? boost, string? mode) =>
        watts <= 0 ? null : presets.FirstOrDefault(p => p.Watts == TdpControl.Clamp(watts) && p.Boost == boost && p.PowerMode == mode);
}
