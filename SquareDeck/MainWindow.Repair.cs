using System.Diagnostics;
using System.IO;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Media;
using Microsoft.Win32;
using SquareDeck.Services;

namespace SquareDeck;

/// <summary>
/// 9.4.0: Settings > Updates and data > Repair or uninstall SquareDeck.
/// Repair downloads the newest SquareDeck from GitHub and installs it again over this one (every file put back), keeping
/// your data or starting over. Uninstall removes SquareDeck the way Installed apps does (it's registered there), and
/// keeps your data or removes it too.
/// </summary>
public partial class MainWindow
{
    public async Task RepairOrUninstallAsync()
    {
        int what = await AskWithIconsAsync("Repair or uninstall SquareDeck",
            "Repair downloads SquareDeck from GitHub and installs it again, putting every file back.\n\n" +
            "Uninstall removes SquareDeck from this PC, the same way Installed apps in Windows does.",
            ("Repair", "\uE90F"), ("Uninstall", "\uE74D"), ("Cancel", "\uE711"));
        if (what == 0) await RepairAsync();
        else if (what == 1) await UninstallAsync();
    }

    // ---------------------------------------------------------------- repair

    private async Task RepairAsync()
    {
        int keep = await AskWithIconsAsync("Repair SquareDeck",
            "Keep your settings, play time, artwork and the rest, or start over as if SquareDeck were new? Your games are never touched.",
            ("Repair and keep my data", "\uE90F"), ("Repair and start over", "\uE72C"), ("Cancel", "\uE711"));
        if (keep is not (0 or 1)) return;
        bool startOver = keep == 1;

        ReleaseInfo? release = null;
        await RunBusyAsync("Looking for SquareDeck on GitHub", async () =>
        {
            try { release = await Updater.GetLatestAsync(CancellationToken.None); } catch (Exception) { }
        });
        if (release?.AssetUrl == null || release.AssetName == null || !release.AssetName.EndsWith(".msi", StringComparison.OrdinalIgnoreCase))
        {
            await AskAsync("Couldn't get SquareDeck", "SquareDeck's installer couldn't be found on GitHub. Check the connection and try again.", "OK");
            return;
        }
        if (startOver && await AskAsync("Start over?", "Everything SquareDeck has kept is erased after the download, and first-time setup runs again. This can't be undone.",
                "Cancel", "Repair and start over") != 1) return;

        var download = new Screens.UpdateDownloadScreen(release);
        Push(download);
        string? file = await download.Result;
        if (file == null)
        {
            if (download.Problem != null) await AskAsync("The download stopped", download.Problem, "OK");
            return;
        }

        bool sameVersion = release.Version != null && release.Version.Major == Updater.Current.Major && release.Version.Minor == Updater.Current.Minor
                           && Math.Max(0, release.Version.Build) == Math.Max(0, Updater.Current.Build);
        try
        {
            // Starting over: erased now, and nothing is saved again before SquareDeck closes.
            if (startOver) { _skipSaveOnClose = true; SafeFile.Discard(); EraseData(keepSoundPacks: false); }
            else SaveEverything();
            string Hex(string key, string fallback) => (Application.Current.Resources[key] as SolidColorBrush)?.Color.ToString() ?? fallback;
            // The same version: every file reinstalled (/fa). A newer one: installed over this one, which replaces it all.
            string ready = SilentUpdate.Start(file, release.Tag, Hex("BgBrush", "#FF0B0E14"), Hex("FgBrush", "#FFFFFFFF"), Hex("AccentBrush", "#FF2E9BFF"),
                Settings.RumbleStrength > 0 ? Settings.RumbleStrength / 100.0 : 0, Settings.UpdaterLook, Settings.UpdaterHaptic, repair: sameVersion);
            await RunBusyAsync("Starting the repair", async () =>
            {
                for (int i = 0; i < 100 && !File.Exists(ready); i++) await Task.Delay(100);
            });
            Close();
        }
        catch (Exception ex)
        {
            await AskAsync("The repair couldn't start", ex.Message, "OK");
        }
    }

    // ---------------------------------------------------------------- uninstall

    private async Task UninstallAsync()
    {
        var entry = SquareDeckUninstallEntry();
        if (entry == null)
        {
            await AskAsync("SquareDeck isn't listed as installed",
                "Windows has no installed copy of SquareDeck to remove (it may have been copied here rather than installed). Delete its folder to remove it.", "OK");
            return;
        }
        int data = await AskWithIconsAsync("Uninstall SquareDeck",
            "Keep what SquareDeck has kept (settings, play time, artwork, collections) in case you install it again, or remove all of it too? Your games are never touched.",
            ("Uninstall, keep my data", "\uE74E"), ("Uninstall and remove everything", "\uE74D"), ("Cancel", "\uE711"));
        if (data is not (0 or 1)) return;
        bool removeData = data == 1;
        if (await AskAsync("Uninstall SquareDeck?",
                "SquareDeck closes and Windows removes it (a Windows permission prompt may appear)." + (removeData ? " All of its data is deleted too. This can't be undone." : ""),
                "Cancel", "Uninstall") != 1) return;

        // Undo what lives outside SquareDeck's folders, so nothing points at it afterwards.
        try { if (Startup.ReplacesDesktop) Startup.ReplacesDesktop = false; } catch (Exception) { }
        try { if (Startup.RunAtSignIn) Startup.RunAtSignIn = false; } catch (Exception) { }
        ButtonHelper.Forget();
        try { if (Settings.ToastsSuppressed) DoNotDisturb.Set(false); } catch (Exception) { }
        try { QuickResume.ThawAll(); } catch (Exception) { } // 10.0.1: suspended games carry on; nothing could resume them after
        UnregisterSummonKey();
        if (!removeData) SaveEverything();

        // A small script waits for SquareDeck to close, runs Windows' own uninstall, then removes the data if asked.
        string command = entry.Value.Command;
        string script = Path.Combine(Path.GetTempPath(), "SquareDeck-uninstall.ps1");
        static string Q(string s) => s.Replace("'", "''");
        string run = entry.Value.ProductCode is { } code
            ? $"$p = Start-Process msiexec.exe -ArgumentList '/x {code} /qb /norestart' -Verb RunAs -Wait -PassThru"
            : $"$p = Start-Process cmd.exe -ArgumentList '/c \"{Q(command)}\"' -Verb RunAs -Wait -PassThru";
        string text = $$"""
$ErrorActionPreference = 'SilentlyContinue'
Wait-Process -Id {{Environment.ProcessId}} -Timeout 30
{{run}}
if ({{(removeData ? "$true" : "$false")}} -and $p -and $p.ExitCode -in 0, 3010) {
  Remove-Item -LiteralPath '{{Q(Settings.DataDir)}}' -Recurse -Force
}
Remove-Item -LiteralPath $MyInvocation.MyCommand.Path -Force
""";
        try
        {
            File.WriteAllText(script, text, new System.Text.UTF8Encoding(true));
            Process.Start(new ProcessStartInfo("powershell.exe", $"-NoProfile -ExecutionPolicy Bypass -WindowStyle Hidden -File \"{script}\"")
            { UseShellExecute = false, CreateNoWindow = true })?.Dispose();
        }
        catch (Exception ex)
        {
            await AskAsync("The uninstall couldn't start", ex.Message, "OK");
            return;
        }
        if (removeData) { _skipSaveOnClose = true; SafeFile.Discard(); }
        Close();
    }

    /// <summary>SquareDeck's entry in Installed apps: its uninstall command, and the Windows Installer product code when it's an MSI.</summary>
    private static (string Command, string? ProductCode)? SquareDeckUninstallEntry()
    {
        foreach (var hive in new[] { RegistryHive.CurrentUser, RegistryHive.LocalMachine })
            foreach (var view in new[] { RegistryView.Registry64, RegistryView.Registry32 })
            {
                try
                {
                    using var root = RegistryKey.OpenBaseKey(hive, view).OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall");
                    if (root == null) continue;
                    foreach (var name in root.GetSubKeyNames())
                    {
                        using var key = root.OpenSubKey(name);
                        if (key?.GetValue("DisplayName") is not string display) continue;
                        // SquareDeck itself, not its widget or anything else with the name in it.
                        if (!display.Equals("SquareDeck", StringComparison.OrdinalIgnoreCase) && !Regex.IsMatch(display, @"^SquareDeck(\s+\d|$)", RegexOptions.IgnoreCase)) continue;
                        string command = key.GetValue("UninstallString") as string ?? "";
                        string? code = Regex.Match(name, @"^\{[0-9A-Fa-f\-]{36}\}$").Success ? name
                            : Regex.Match(command, @"\{[0-9A-Fa-f\-]{36}\}") is { Success: true } m && command.Contains("msiexec", StringComparison.OrdinalIgnoreCase) ? m.Value : null;
                        if (command.Length == 0 && code == null) continue;
                        return (command, code);
                    }
                }
                catch (Exception) { }
            }
        return null;
    }

    /// <summary>Erases everything SquareDeck keeps in its data folder (as Reset everything does).</summary>
    private static void EraseData(bool keepSoundPacks)
    {
        try
        {
            foreach (var file in Directory.EnumerateFiles(Settings.DataDir))
                try { File.Delete(file); } catch (Exception) { }
            foreach (var folder in Directory.EnumerateDirectories(Settings.DataDir))
            {
                if (keepSoundPacks && string.Equals(Path.GetFileName(folder), "SoundPacks", StringComparison.OrdinalIgnoreCase)) continue;
                try { Directory.Delete(folder, true); } catch (Exception) { }
            }
        }
        catch (Exception) { }
    }
}
