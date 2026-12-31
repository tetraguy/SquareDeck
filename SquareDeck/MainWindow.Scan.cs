using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using SquareDeck.Services;

namespace SquareDeck;

/// <summary>The library's Scan button: looks for newly installed games in Steam and the other launchers, and says how many it found.</summary>
public partial class MainWindow
{
    private bool _externalLoaded; // the other launchers' games are in the library (false while the library is being read)
    private bool _scanning;

    public async Task ScanForNewGamesAsync()
    {
        if (_scanning) return;
        _scanning = true;
        try
        {
            var added = new List<Game>();
            bool finished = await RunCancellableBusyAsync("Looking for new games…", async ct =>
            {
                // Right after starting, the library may still be filling: those games aren't new ones.
                while (_steamSeen == null || !_externalLoaded) await Task.Delay(200, ct);
                var before = AllGames.Select(g => g.Key).ToHashSet();

                while (_steamLooking) await Task.Delay(100, ct); // a look of its own is under way
                await LookForSteamGamesAsync(asked: true);
                ct.ThrowIfCancellationRequested();
                await LookForOtherGamesAsync(ct);
                added = AllGames.Where(g => g.IsGame && !before.Contains(g.Key)).ToList();
            });
            if (!finished) return;

            if (added.Count == 0) { await AskAsync("No new games found", null, "OK"); return; }
            string title = added.Count == 1 ? Loc.T("1 new game found") : Loc.F("{0} new games found", added.Count);
            string names = string.Join("\n", added.Take(6).Select(g => g.Name));
            if (added.Count > 6) names += "\n" + Loc.F("and {0} more", added.Count - 6);
            await AskAsync(title, names, "OK");
        }
        catch (Exception ex)
        {
            CrashLog.Write("Scanning for new games", ex);
            await AskAsync("Couldn't scan for games", ex.Message, "OK");
        }
        finally { _scanning = false; }
    }

    /// <summary>Adds the other launchers' games that aren't in the library yet; the ones already there aren't touched.</summary>
    private async Task LookForOtherGamesAsync(CancellationToken ct)
    {
        if (!Settings.OtherStores || _loadCts is not { } load) return;
        var skip = Settings.DisabledStores.ToHashSet();
        var found = await Task.Run(() => ExternalStores.ScanAsync(ct, skip), ct);
        ct.ThrowIfCancellationRequested();
        if (load != _loadCts) return; // the whole library was read again meanwhile, these included

        var known = _external.Select(g => g.Key).ToHashSet();
        var added = found.Where(g => known.Add(g.Key)).ToList();
        if (added.Count == 0) return;
        TakeSavedPlay(added);
        _external.AddRange(added);
        NotifyLibraryChanged();
        GeniePrep.NoteLibrary(AllGames);
        _ = WithSkeletons(LoadExternalArtAsync(added, load.Token)); // their covers follow
    }
}
