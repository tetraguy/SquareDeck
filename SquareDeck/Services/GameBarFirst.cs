using Microsoft.Win32;

namespace SquareDeck.Services;

/// <summary>
/// SquareDeck's widget as the first one in Xbox Game Bar's compact row, where Armoury Crate's Command Center or MSI's
/// Quick Settings sit on their own handhelds. Game Bar gives that place to the widget Windows names in
/// HKLM\SOFTWARE\Microsoft\Windows\CurrentVersion\GamingConfiguration > OEMGameBarWidget (the device maker's setting,
/// a package family name). Writing it takes an administrator, and Game Bar reads it as it starts. What was there before is kept
/// in Settings and put back when this is turned off.
/// </summary>
public static class GameBarFirst
{
    private const string KeyPath = @"SOFTWARE\Microsoft\Windows\CurrentVersion\GamingConfiguration";
    private const string ValueName = "OEMGameBarWidget";

    /// <summary>The widget Windows names now, or null when there's none.</summary>
    public static string? Current()
    {
        try
        {
            using var hklm = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64);
            using var key = hklm.OpenSubKey(KeyPath);
            return key?.GetValue(ValueName) as string is { Length: > 0 } v ? v : null;
        }
        catch (Exception) { return null; }
    }

    /// <summary>
    /// What Windows wants in that value for SquareDeck's widget: its package family name and nothing after it
    /// (SquareDeck.GameBarWidget_xft0hk5kzjbfy), or null when the widget isn't installed. Tested on the X20: with
    /// "!App" on the end Game Bar ignores it, so that is never added. A value written the old way doesn't count as
    /// ours being first, and turning the setting on writes it again correctly.
    /// </summary>
    public static string? OurId() => WidgetInstaller.FamilyName() is { Length: > 0 } family ? family : null;

    private static bool Ours(string? value) =>
        value != null && value.StartsWith(WidgetInstaller.PackageName + "_", StringComparison.OrdinalIgnoreCase);

    /// <summary>Whether SquareDeck's widget is the one named now.</summary>
    public static bool IsOurs() => OurId() is { } id && string.Equals(Current(), id, StringComparison.OrdinalIgnoreCase);

    /// <summary>On unless you chose otherwise: first by itself only when Armoury Crate isn't installed.</summary>
    public static bool Wanted(Settings s) => s.WidgetFirst ?? !ArmouryCrate.IsInstalled();

    /// <summary>
    /// Names SquareDeck's widget (on) or puts back what was there before (off). One administrator prompt. Game Bar is
    /// closed afterwards so it reads the change when it next opens. Null when it worked, else why not.
    /// </summary>
    public static async Task<string?> SetAsync(Settings s, bool on)
    {
        string? now = Current();
        string full = @"HKLM\" + KeyPath;
        string command;
        if (on)
        {
            if (OurId() is not { } id) return "The widget isn't installed yet.";
            if (string.Equals(now, id, StringComparison.OrdinalIgnoreCase)) return null;
            if (!Ours(now)) { s.WidgetFirstPrevious = now ?? ""; s.Save(); } // the device maker's own, for turning this off
            command = $"reg add \"{full}\" /v {ValueName} /t REG_SZ /d \"{id}\" /f /reg:64";
        }
        else
        {
            if (!Ours(now)) return null;
            string back = s.WidgetFirstPrevious;
            command = back.Length > 0 && !back.Contains('"')
                ? $"reg add \"{full}\" /v {ValueName} /t REG_SZ /d \"{back}\" /f /reg:64"
                : $"reg delete \"{full}\" /v {ValueName} /f /reg:64";
        }
        await Maintenance.RunElevatedAsync(command);
        bool done = await Task.Run(() => on ? IsOurs() : !Ours(Current()));
        if (!done) return "Windows' administrator prompt was declined, so nothing was changed.";
        await Task.Run(WidgetInstaller.CloseGameBar);
        return null;
    }
}
