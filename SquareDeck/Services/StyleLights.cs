using System.Windows.Media;

namespace SquareDeck.Services;

/// <summary>
/// Experimental "Lights match the UI style" (8.5.81): each UI style plays a light effect picked for it, in the style's
/// own colors (its highlight color, and its ring or palette color as the second). Nothing is written to your own light
/// settings, so turning it off puts back exactly what you had. Off while the lights are switched off, and while a game
/// profile plays its own lights.
/// </summary>
public static class StyleLights
{
    public const string Lab = "stylelights";

    /// <summary>Each ready-made style's effect and speed (slow, medium or fast).</summary>
    private static readonly Dictionary<string, (string Effect, string Speed)> Picks = new(StringComparer.Ordinal)
    {
        ["switch"] = ("gradientring", "medium"), ["frosted-dark"] = ("frost", "slow"), ["frosted-light"] = ("breathing", "slow"),
        ["sunset"] = ("sunset", "medium"), ["terminal"] = ("matrix", "medium"), ["pop"] = ("confetti", "medium"),
        ["retro"] = ("stacker", "medium"), ["aero"] = ("wave", "slow"), ["first-light"] = ("sunrise", "slow"), ["cloud-nine"] = ("duobreath", "slow"),
        ["geyser-steam"] = ("surf", "medium"), ["plague-doctor"] = ("candle", "medium"), ["plumbers-holiday"] = ("bricks", "medium"), ["emerald-skies"] = ("aurora", "medium"),
        ["pixel-woods"] = ("seasons", "medium"), ["lavender-fields"] = ("breathing", "slow"), ["the-view"] = ("sunrise", "medium"), ["blossom-night"] = ("sakura", "slow"),
        ["cozy-cabin"] = ("candle", "slow"), ["rewind"] = ("countdown", "medium"),
        // Advanced styles
        ["adv-meridian"] = ("clockhands", "medium"), ["adv-axiom"] = ("plasma", "slow"), ["adv-tropical-night"] = ("firefly", "medium"),
        ["adv-retro-windows"] = ("rgbquad", "slow"), ["adv-luna"] = ("rgbquad", "medium"), ["adv-cozy-place"] = ("candle", "slow"), ["adv-rog"] = ("breathing", "medium"), ["adv-leonida"] = ("sunset", "medium"),
        // Mythical styles
        ["myth-amberglow"] = ("embers", "slow"), ["our-sunset"] = ("sunset", "slow"), ["adv-ubuntu"] = ("breathing", "slow"), ["myth-sunset"] = ("sunset", "medium"), ["myth-tealsketch"] = ("drip", "slow"),
    };

    public static bool On => Labs.On(Lab);

    /// <summary>The effect for a style: yours from the style builder, its hand-picked one, or a gradient ring in its colors.</summary>
    public static (string Effect, string Speed) For(UiStyle style, Settings s)
    {
        var mine = s.CustomStyles.FirstOrDefault(c => c.Id == style.Id);
        if (mine != null && mine.Lights.Length > 0) return (mine.Lights, mine.LightSpeed.Length > 0 ? mine.LightSpeed : "medium");
        if (Picks.TryGetValue(style.Id, out var pick)) return pick;
        // A style of your own (or one added later) without a choice: built from its starting style's pick, else a ring in its colors.
        if (mine != null && Picks.TryGetValue(mine.BasedOn, out var from)) return from;
        return ("gradientring", "medium");
    }

    /// <summary>The style's second color: its highlight ring's other color, else its palette's text color.</summary>
    public static Color SecondColor(UiStyle style, Color accent, bool dark)
    {
        foreach (var hex in Enumerable.Reverse(style.RingColors ?? Array.Empty<string>())) // C# 14: array.Reverse() now reverses in place
            if (TryParse(hex, out var c) && Distance(c, accent) > 60) return c;
        var palette = dark ? style.Dark ?? style.Light : style.Light ?? style.Dark;
        if (palette != null)
            foreach (int i in new[] { 4, 3, 1 })
                if (palette.Length > i && TryParse(palette[i], out var c) && Distance(c, accent) > 60 && c.R + c.G + c.B > 90) return c;
        // Nothing different enough: a lighter shade of the highlight.
        return Color.FromRgb((byte)((accent.R + 255) / 2), (byte)((accent.G + 255) / 2), (byte)((accent.B + 255) / 2));
    }

    /// <summary>The name of the effect a style plays (for Settings).</summary>
    public static string NameFor(UiStyle style, Settings s)
    {
        var (fx, _) = For(style, s);
        return AllyControl.LightModes.FirstOrDefault(m => m.Id == fx).Name ?? fx;
    }

    private static bool TryParse(string? hex, out Color c)
    {
        c = default;
        try { if (string.IsNullOrWhiteSpace(hex)) return false; c = (Color)ColorConverter.ConvertFromString(hex); return true; }
        catch (FormatException) { return false; }
    }

    private static int Distance(Color a, Color b) => Math.Abs(a.R - b.R) + Math.Abs(a.G - b.G) + Math.Abs(a.B - b.B);

    /// <summary>Every ready-made style has a pick (checked by the self-test in Diagnostics, if run).</summary>
    public static IEnumerable<string> Missing() =>
        UiStyles.All.Concat(UiStyles.Advanced).Select(x => x.Id).Where(id => !Picks.ContainsKey(id)).Distinct();
}
