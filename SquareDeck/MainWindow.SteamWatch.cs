using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Threading;
using SquareDeck.Services;

namespace SquareDeck;

/// <summary>
/// Steam games installed or uninstalled while SquareDeck is open show up, or go, by themselves. Every few seconds the names
/// of Steam's own game files are compared with the last time, in every library folder; only when they differ are the games
/// read again, and just the new and removed ones change. (Not a Windows folder watch: that can keep an SD card from being
/// ejected, and doesn't always work on one.)
/// </summary>
public partial class MainWindow
{
    private readonly DispatcherTimer _steamWatch = new() { Interval = TimeSpan.FromSeconds(5) };
    private HashSet<int>? _steamSeen;               // the installed games' ids at the last look (null: not loaded yet)
    private readonly HashSet<int> _steamFresh = new(); // added while open, and still downloading
    private int _steamTries, _justInstalled;
    private bool _steamLooking;

    private void StartSteamWatch()
    {
        _steamWatch.Tick += (_, _) => _ = LookForSteamGamesAsync();
        Activated += (_, _) => _ = LookForSteamGamesAsync(); // back from Steam: straight away
        Closed += (_, _) => _steamWatch.Stop();
        _steamWatch.Start();
    }

    private async Task LookForSteamGamesAsync(bool asked = false)
    {
        if (_steamLooking || _steamSeen == null || (!asked && WokeWithin(20))) return; // an SD card's games are back a little after waking
        if (!IsActive && AllGames.Any(g => g.IsRunning)) return; // nothing extra while you play
        _steamLooking = true;
        try
        {
            var load = _loadCts;
            var ids = await Task.Run(SteamLibrary.InstalledIds);
            if (ids == null || load != _loadCts || _steamSeen is not { } seen || ids.SetEquals(seen)) return;
            if (seen.Any(id => !ids.Contains(id)))
            {
                // One is gone. Steam replaces these files while it writes them, so it's only gone if it still is in a moment.
                await Task.Delay(1500);
                ids = await Task.Run(SteamLibrary.InstalledIds);
                if (ids == null || ids.SetEquals(seen)) return;
            }
            var found = await Task.Run(SteamLibrary.GetInstalledGames);
            if (load != _loadCts || load == null) return; // the whole library was read again meanwhile

            var known = _steam.Select(g => g.AppId).ToHashSet();
            var added = found.Where(g => !known.Contains(g.AppId)).ToList();
            var gone = _steam.Where(g => !ids.Contains(g.AppId)).ToList();
            var held = gone.Where(g => g.IsRunning || QuickResume.IsSuspended(g.Key)).ToList(); // stays until it's closed
            gone = gone.Except(held).ToList();

            // A new file Steam hasn't finished writing: looked at again the next times (tools that aren't games stop there).
            var unread = ids.Where(id => !seen.Contains(id) && !known.Contains(id) && found.All(g => g.AppId != id)).ToList();
            var now = new HashSet<int>(ids);
            if (unread.Count > 0 && ++_steamTries < 12) now.ExceptWith(unread);
            else _steamTries = 0;
            now.UnionWith(held.Select(g => g.AppId));
            _steamSeen = now;
            if (added.Count == 0 && gone.Count == 0) return;

            TakeSavedChoices(added);
            foreach (var g in gone) { _steam.Remove(g); _steamFresh.Remove(g.AppId); }
            foreach (var g in added.Where(g => g.UpdateText.Length > 0)) _steamFresh.Add(g.AppId);
            var all = _steam.Concat(added).OrderByDescending(g => g.RecentAt).ThenBy(g => g.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
            _steam.Clear();
            _steam.AddRange(all);
            // An uninstalled one is a game you own and don't have installed again.
            if (gone.Count > 0 && _listsApplied && _lists.Owned.Count > 0) BuildNotInstalled(_lists.Owned.Select(o => (o.AppId, o.Name)));
            NotifyLibraryChanged();
            if (added.Count == 0) return;
            GeniePrep.NoteLibrary(AllGames);
            _ = WithSkeletons(LoadArtAsync(added, load.Token)); // their covers follow; looking goes on meanwhile
        }
        catch (OperationCanceledException) { }
        catch (Exception ex) { CrashLog.Write("Looking for new Steam games", ex); }
        finally { _steamLooking = false; }
    }

    /// <summary>The name and favorite you gave these games before, if any.</summary>
    private void TakeSavedChoices(IEnumerable<Game> games)
    {
        foreach (var g in games)
        {
            var o = Library.Find(g.Key);
            if (!string.IsNullOrWhiteSpace(o?.Title)) g.Name = o.Title;
            g.IsFavorite = o?.Favorite == true;
        }
    }
}
