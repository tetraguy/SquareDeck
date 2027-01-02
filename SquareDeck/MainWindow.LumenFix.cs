using System;
using System.Threading.Tasks;
using SquareDeck.Services;

namespace SquareDeck;

/// <summary>A game's options, Manage: "Unreal Engine 5 Lighting Fix" (see LumenFix).</summary>
public partial class MainWindow
{
    private async Task LumenFixAsync(Game game)
    {
        const string title = "Unreal Engine 5 Lighting Fix";
        if (game.IsRunning) { await AskAsync(title, "Close the game first, then try again.", "OK"); return; }
        LumenFix.State? state = null;
        try { await RunBusyAsync("Looking at the game\u2026", async () => state = await Task.Run(() => LumenFix.Look(game))); }
        catch (Exception ex) { CrashLog.Write(title, ex); }
        if (state is not { Folder: { } folder }) { await AskAsync(title, "SquareDeck couldn't find the game's program in its folder.", "OK"); return; }

        if (state.Installed)
        {
            int now = await AskAsync(title, Loc.T("The fix is on for this game. Its files are in:") + "\n" + folder, "Remove the fix", "See the project", "Cancel");
            if (now == 1) { ProcessUtil.Open(LumenFix.Page); return; }
            if (now != 0) return;
            try { await Task.Run(() => LumenFix.Remove(folder)); ShowToast("GAME FIX", "Lighting fix removed", game.Name, "", "success", game: game, remember: false); }
            catch (Exception ex) { await AskAsync("Couldn't remove it", ex.Message, "OK"); }
            return;
        }
        if (state.Other)
        {
            await AskAsync(title, "There's already a dxgi.dll beside the game, from something else (ReShade, OptiScaler or a mod, for example). Only one can be there, so nothing was changed. Remove the other one first if you want this fix.", "OK");
            return;
        }

        string about = Loc.T("Only for Unreal Engine 5 games with a global illumination bug: on graphics built into the processor, like a handheld's, they turn Lumen lighting off and can look flat or too dark. It does nothing for other games.");
        about += "\n\n" + Loc.T("SquareDeck downloads two files from the d3d12-proxy project on GitHub and puts them next to the game's program. SquareDeck is not associated with that project. It can lower the frame rate, and you can remove it here.");
        if (!state.Unreal) about += "\n\n" + Loc.T("This doesn't look like an Unreal Engine game, so the fix probably won't help.");
        else if (state.Major == 4) about += "\n\n" + Loc.T("This game uses Unreal Engine 4, so the fix probably won't help.");
        about += "\n\n" + (state.AntiCheat is { } guard
            ? Loc.F("WARNING: this game comes with {0}. Files like these can stop it from starting, or get your account banned.", guard)
            : Loc.T("Don't use it with online games that have anti-cheat: it could get your account banned."));
        int pick = await AskAsync(title, about, "Download and apply", "See the project", "Cancel");
        if (pick == 1) { ProcessUtil.Open(LumenFix.Page); return; }
        if (pick != 0) return;
        try
        {
            await RunBusyAsync("Applying the lighting fix\u2026", () => LumenFix.InstallAsync(folder));
            await AskAsync("The lighting fix is on", Loc.F("It's next to {0}. Start the game to see the difference. If the game doesn't start or looks wrong, come back here and remove it.", state.Program), "OK");
        }
        catch (UnauthorizedAccessException) { await AskAsync("Couldn't apply the fix", "Windows doesn't let SquareDeck write in this game's folder. Nothing was changed.", "OK"); }
        catch (Exception ex)
        {
            CrashLog.Write(title, ex);
            await AskAsync("Couldn't apply the fix", ex.Message, "OK");
        }
    }
}
