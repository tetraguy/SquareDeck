using Microsoft.Win32;

namespace SquareDeck.Services;

/// <summary>
/// The memory assigned to the Ally's graphics (VRAM: Auto, 4, 6, 8, 12 or 16 GB, depending on the model).
///
/// 10.6.3: where the AMD driver offers Variable Graphics Memory (the setting in AMD Software's Performance > Tuning),
/// SquareDeck changes it through the driver, the supported way (AmdAdlx.SetVramOption); the driver restarts the PC.
/// Where it doesn't, SquareDeck shows how much the graphics have now and takes you to where it's changed. It never
/// writes the setting to the firmware itself: the switch for it on the original Ally (ACPI 0x000600C1) isn't there on the Ally X and
/// Xbox Allys, the values for each size on those models aren't published, and some values of that switch are known
/// to leave the device unable to start (the Linux asus-armoury driver refuses them for that reason). It's changed in
/// Armoury Crate SE (Settings > Operating mode > GPU settings) or in the UEFI setup, and takes effect after a restart.
/// </summary>
public static class AllyVram
{
    public static readonly string[] Sizes = { "Auto", "4 GB", "6 GB", "8 GB", "12 GB", "16 GB" };

    /// <summary>
    /// The graphics memory Windows sees now, in GB (the graphics driver's own figure), or null if it can't be read.
    /// </summary>
    public static double? CurrentGb()
    {
        try
        {
            using var display = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Control\Class\{4d36e968-e325-11ce-bfc1-08002be10318}");
            if (display == null) return null;
            double best = 0;
            foreach (var name in display.GetSubKeyNames().Where(n => n.Length == 4 && n.All(char.IsDigit)))
            {
                using var adapter = display.OpenSubKey(name);
                if (adapter == null) continue;
                long bytes = adapter.GetValue("HardwareInformation.qwMemorySize") switch
                {
                    long l => l,
                    byte[] b when b.Length >= 8 => BitConverter.ToInt64(b, 0),
                    _ => adapter.GetValue("HardwareInformation.MemorySize") switch
                    {
                        int i => (uint)i,
                        byte[] b when b.Length >= 4 => BitConverter.ToUInt32(b, 0),
                        _ => 0
                    }
                };
                best = Math.Max(best, bytes / 1073741824.0);
            }
            return best > 0.2 ? Math.Round(best, 1) : null;
        }
        catch (Exception) { return null; }
    }

    public static string CurrentText() => CurrentGb() is double gb ? (gb % 1 == 0 ? $"{gb:0} GB" : $"{gb:0.#} GB") : "Unknown";

    private static AmdAdlx.VramChoices? _choices;
    private static bool _asked;

    /// <summary>What the AMD driver lets you choose (asked once, then kept), or null where it doesn't offer the setting.</summary>
    public static AmdAdlx.VramChoices? Choices()
    {
        if (!_asked) { _asked = true; try { _choices = AmdAdlx.VramOptions(); } catch (Exception) { _choices = null; } }
        return _choices;
    }

    public static bool CanChange => Choices() != null;

    /// <summary>"Auto" or "8 GB" for a choice.</summary>
    public static string Label(AmdAdlx.VramOption o) => o.Auto ? "Auto" : (o.Gb % 1 == 0 ? $"{o.Gb:0} GB" : $"{o.Gb:0.#} GB");

    /// <summary>The choice in use as the driver has it ("Auto", "8 GB"), or what Windows sees where the driver has no say.</summary>
    public static string SettingText() =>
        Choices() is { Current: >= 0 } c ? Label(c.Options[c.Current]) + (c.Options[c.Current].Auto && CurrentGb() is double gb ? $" ({gb:0.#} GB now)" : "") : CurrentText();

    /// <summary>
    /// The picker: Auto, 4, 6, 8 and 12 GB, as far as the driver offers them on this device (everything it offers
    /// when none of those are there), then a warning, then the change. The driver restarts the PC to apply it.
    /// </summary>
    public static async Task ChangeAsync(MainWindow host)
    {
        var c = Choices();
        if (c == null) return;
        var wanted = c.Options.Where(o => o.Auto || o.Gb is 4 or 6 or 8 or 12).GroupBy(Label).Select(g => g.First()).ToList();
        if (wanted.Count(o => !o.Auto) == 0) wanted = c.Options.GroupBy(Label).Select(g => g.First()).ToList();
        var now = c.Current >= 0 ? c.Options[c.Current] : null;
        int pick = await host.AskAsync("Graphics memory (VRAM)", "How much memory is set aside for the graphics. More helps texture-heavy games and leaves less for Windows and the game itself. The device restarts to apply it.",
            wanted.Select(o => (now != null && Label(o) == Label(now) ? "\u2713  " : "") + Label(o) + (o.Auto || o.LeftGb <= 0 ? "" : $"  \u00B7  {o.LeftGb:0.#} GB left for Windows")).ToArray());
        if (pick < 0) return;
        var chosen = wanted[pick];
        if (now != null && Label(chosen) == Label(now)) return;
        if (await host.AskAsync("Set graphics memory to " + Label(chosen) + "?", "The device restarts right away to apply it. Save what you're doing and close any game first.", "Cancel", "Set and restart") != 1) return;
        bool ok = await Task.Run(() => AmdAdlx.SetVramOption(chosen.Index));
        if (!ok) { host.ShowToast("GRAPHICS MEMORY", "Not changed", "The AMD driver didn't accept " + Label(chosen) + ". Try it in AMD Software or Armoury Crate SE.", "", "info"); return; }
        _asked = false; // read again after the restart (or if the driver holds off)
        host.ShowToast("GRAPHICS MEMORY", Label(chosen) + " after the restart", "The device restarts now.", "", "info", remember: false);
    }

    /// <summary>Restarts straight into the UEFI setup, where "UMA frame buffer size" is set (Windows asks first).</summary>
    public static Task<string> RestartToSetupAsync() => Maintenance.RunElevatedAsync("shutdown /r /fw /t 3");
}
