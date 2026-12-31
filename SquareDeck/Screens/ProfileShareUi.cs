using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using SquareDeck.Services;

namespace SquareDeck.Screens;

/// <summary>Saving game profiles to a file and using them from one (ProfileShare): the questions and the answers.</summary>
internal static class ProfileShareUi
{
    /// <summary>One game's profile, to a file in a folder you choose.</summary>
    public static async Task ExportOneAsync(MainWindow host, Game game)
    {
        if (ProfileShare.Of(game, host.Library) is not { } profile) return;
        await SaveAsync(host, new[] { profile }, game.Name, game.Name + "'s profile exported");
    }

    /// <summary>Every game's profile, in one file.</summary>
    public static async Task ExportAllAsync(MainWindow host)
    {
        var all = Games(host).Select(g => ProfileShare.Of(g, host.Library)).Where(p => p != null).Select(p => p!).OrderBy(p => p.Name).ToList();
        if (all.Count == 0)
        {
            await host.AskAsync("No game profiles yet", "Give a game settings of its own first: highlight it, open its options (Y) and choose Game profile.", "OK");
            return;
        }
        await SaveAsync(host, all, "SquareDeck game profiles", all.Count == 1 ? "1 game profile exported" : all.Count + " game profiles exported");
    }

    private static async Task SaveAsync(MainWindow host, IReadOnlyList<SharedProfile> profiles, string name, string said)
    {
        var folder = await host.PickFolderAsync("Choose where to save it");
        if (folder == null) return;
        try
        {
            string path = await Task.Run(() => ProfileShare.Save(profiles, folder, name));
            UiSound.Select();
            host.ShowToast("GAME PROFILE", said, path, "", "success", remember: false);
        }
        catch (Exception ex) { await host.AskAsync("Couldn't export the profile", ex.Message, "OK"); }
    }

    private static List<Game> Games(MainWindow host) =>
        host.AllGames.Concat(host.NotInstalledGames).Where(g => g.IsGame).GroupBy(g => g.Key).Select(g => g.First()).ToList();

    private static async Task<ProfileFile?> OpenAsync(MainWindow host)
    {
        var path = await host.PickFileAsync("Choose a game profile", new[] { ProfileShare.Extension });
        if (path == null) return null;
        try { return await Task.Run(() => ProfileShare.Read(path)); }
        catch (Exception ex)
        {
            await host.AskAsync("Couldn't import the profile", ex.Message, "OK");
            return null;
        }
    }

    /// <summary>Said when a file comes from another kind of device: its power and light settings may not suit this one.</summary>
    private static string From(ProfileFile file)
    {
        string? here = Handheld.IsHandheld ? Handheld.DisplayName : null;
        return string.IsNullOrWhiteSpace(file.Device) || file.Device == here ? "" : " " + Loc.F("It was made on a {0}, so check the power settings afterwards.", file.Device);
    }

    /// <summary>A profile from a file, used for this game. True when it was.</summary>
    public static async Task<bool> ImportOneAsync(MainWindow host, Game game)
    {
        if (await OpenAsync(host) is not { } file) return false;
        var list = file.Profiles!;
        // A file with many: this game's own if it's there, else you choose.
        var chosen = list.Count == 1 ? list[0] : list.FirstOrDefault(p => ProfileShare.Match(p, new[] { game }) != null);
        if (chosen == null)
        {
            int pick = await host.AskAsync("Which profile?", Loc.F("This file has {0} profiles, but none for {1}.", list.Count, game.Name), list.Select(p => p.Name).ToArray());
            if (pick < 0) return false;
            chosen = list[pick];
        }
        bool other = ProfileShare.Match(chosen, new[] { game }) == null, replaces = ProfileShare.Of(game, host.Library) != null;
        string about = (other ? Loc.F("This profile was made for {0}.", chosen.Name) : Loc.F("This profile is for {0}.", game.Name))
                       + (replaces ? " " + Loc.T("It replaces the settings this game has now.") : "") + From(file);
        if (await host.AskAsync("Use this profile for " + game.Name + "?", about, "Use it", "Cancel") != 0) return false;

        var left = new HashSet<string>();
        var undo = await PutAsync(host, game, chosen, left);
        host.Library.Save();
        host.OfferUndo("Profile imported for " + game.Name, () => { undo(); host.Library.Save(); });
        await SayLeftAsync(host, left);
        return true;
    }

    /// <summary>Every profile in a file, each for its own game here.</summary>
    public static async Task ImportAllAsync(MainWindow host)
    {
        if (await OpenAsync(host) is not { } file) return;
        var games = Games(host);
        var found = new Dictionary<string, (Game Game, SharedProfile Profile)>();
        var missing = new List<string>();
        foreach (var p in file.Profiles!)
        {
            if (ProfileShare.Match(p, games) is { } game) found.TryAdd(game.Key, (game, p));
            else missing.Add(p.Name.Length > 0 ? p.Name : p.Key);
        }
        string without = missing.Count == 0 ? "" : " " + Loc.F("Not in your library, so left out: {0}.", string.Join(", ", missing.Take(6)) + (missing.Count > 6 ? "…" : ""));
        if (found.Count == 0)
        {
            await host.AskAsync("None of these games are here", Loc.T("The profiles in this file are for games that aren't in your library.") + without, "OK");
            return;
        }
        int replaces = found.Values.Count(x => ProfileShare.Of(x.Game, host.Library) != null);
        string about = Loc.F("Profiles in this file for games in your library: {0}.", found.Count) + without + From(file);
        bool onlyNew = false;
        if (replaces == 0)
        {
            if (await host.AskAsync("Import these game profiles?", about, "Import", "Cancel") != 0) return;
        }
        else
        {
            about += " " + Loc.F("Of those games, {0} already have a profile.", replaces);
            int choice = await host.AskAsync("Import these game profiles?", about, "Import and replace", "Only games without one", "Cancel");
            if (choice is not (0 or 1)) return;
            onlyNew = choice == 1;
        }
        var use = found.Values.Where(x => !onlyNew || ProfileShare.Of(x.Game, host.Library) == null).ToList();
        if (use.Count == 0) return;
        var left = new HashSet<string>();
        var undo = new List<Action>();
        foreach (var (game, profile) in use) undo.Add(await PutAsync(host, game, profile, left));
        host.Library.Save();
        host.OfferUndo(use.Count == 1 ? "1 game profile imported" : use.Count + " game profiles imported", () =>
        {
            foreach (var back in undo) back();
            host.Library.Save();
        });
        await SayLeftAsync(host, left);
    }

    /// <summary>Gives a game a profile from a file. What puts its old one back.</summary>
    private static async Task<Action> PutAsync(MainWindow host, Game game, SharedProfile from, HashSet<string> left)
    {
        var fitted = await ProfileShare.FitAsync(from.Profile!, left);
        var before = ProfileShare.Copy(host.Library.Find(game.Key)?.Profile);
        string capBefore = Eight.FpsChoice(game.Key);
        void Set(GameProfile? profile, string cap)
        {
            host.Library.For(game.Key).Profile = profile is null or { IsEmpty: true } ? null : profile;
            Eight.SetFpsChoice(game.Key, cap);
            AllyControl.ProfileChanged(game, host.Library.For(game.Key).Profile); // shows straight away if the game is running
        }
        Set(fitted, ProfileShare.Cap(from));
        return () => Set(before, capBefore);
    }

    private static async Task SayLeftAsync(MainWindow host, HashSet<string> left)
    {
        if (left.Count == 0) return;
        await host.AskAsync("Imported, with something left out", Loc.F("This PC doesn't have the same {0}, so that part was left as it is.", string.Join(", ", left.Select(x => Loc.T(x)))), "OK");
    }
}
