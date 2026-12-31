using System.IO;
using System.Windows.Threading;
using Microsoft.Win32;

namespace SquareDeck.Services;

/// <summary>
/// Notices a game store that was just installed (or removed) while the Stores pages are open: after installing one here,
/// from its website, or with Windows. Looks every few seconds, only while its page is in front and SquareDeck is in use.
/// </summary>
public sealed class StoreWatch
{
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromSeconds(4) };
    private readonly Func<bool> _looking;
    private readonly Action _changed;
    private string? _known;
    private bool _busy;

    public StoreWatch(Func<bool> looking, Action changed)
    {
        _looking = looking;
        _changed = changed;
        _timer.Tick += async (_, _) => await LookAsync();
    }

    private static string KeyOf(IEnumerable<StoreApp> stores) => string.Join("|", stores.Where(s => s.Installed).Select(s => s.Name));

    /// <summary>What the page is showing now; the watch says when that's no longer so.</summary>
    public void Showing(IEnumerable<StoreApp> stores)
    {
        _known = KeyOf(stores);
        _timer.Start();
    }

    public void Stop() => _timer.Stop();

    private async Task LookAsync()
    {
        if (_busy || !_looking()) return;
        _busy = true;
        try
        {
            string now = KeyOf(await Task.Run(Stores.Detect));
            if (_known == null || now == _known || !_timer.IsEnabled || !_looking()) return;
            _known = now;
            _changed();
        }
        catch (Exception) { }
        finally { _busy = false; }
    }
}

/// <summary>Where Windows' list of installed programs says something is, for a store installed in a folder of your choice.</summary>
internal sealed class InstalledPrograms
{
    private List<(string Name, string? Folder, string? Icon)>? _all;

    /// <summary>One of these programs, in the folder of the installed program with this name. Null when it isn't there.</summary>
    public string? Find(string name, params string[] programs)
    {
        foreach (var (_, folder, icon) in (_all ??= Read()).Where(p => p.Name.Equals(name, StringComparison.OrdinalIgnoreCase)))
        {
            string? drawn = icon?.Split(',')[0].Trim().Trim('"');
            foreach (var dir in new[] { folder?.Trim().Trim('"'), string.IsNullOrEmpty(drawn) ? null : Path.GetDirectoryName(drawn) })
            {
                if (string.IsNullOrEmpty(dir)) continue;
                foreach (var program in programs)
                    if (Path.Combine(dir, program) is { } path && File.Exists(path)) return path;
            }
        }
        return null;
    }

    private static List<(string, string?, string?)> Read()
    {
        var list = new List<(string, string?, string?)>();
        foreach (var (hive, view) in new[] { (RegistryHive.LocalMachine, RegistryView.Registry32), (RegistryHive.LocalMachine, RegistryView.Registry64), (RegistryHive.CurrentUser, RegistryView.Registry64) })
        {
            try
            {
                using var top = RegistryKey.OpenBaseKey(hive, view);
                using var root = top.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall");
                if (root == null) continue;
                foreach (var id in root.GetSubKeyNames())
                {
                    try
                    {
                        using var key = root.OpenSubKey(id);
                        if (key?.GetValue("DisplayName") is string name) list.Add((name.Trim(), key.GetValue("InstallLocation") as string, key.GetValue("DisplayIcon") as string));
                    }
                    catch (Exception) { }
                }
            }
            catch (Exception) { }
        }
        return list;
    }
}
