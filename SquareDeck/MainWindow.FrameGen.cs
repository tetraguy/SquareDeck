using System;
using System.Threading.Tasks;
using System.Windows;
using SquareDeck.Services;

namespace SquareDeck;

/// <summary>NPU frame generation (Services/FrameGen.cs): getting it the first time it's turned on, and saying when it couldn't run.</summary>
public partial class MainWindow
{
    private bool _frameGenHooked;
    private string _frameGenSaid = "";

    private void UpdateFrameGen(Game? running)
    {
        if (!_frameGenHooked)
        {
            _frameGenHooked = true;
            FrameGen.Failed += why => Dispatcher.BeginInvoke(new Action(() =>
            {
                if (why == _frameGenSaid) return; // once, not at every game
                _frameGenSaid = why;
                ShowToast("FRAME GENERATION", "Frame generation isn't running", why, "", "warning");
            }));
        }
        FrameGen.SetRunning(running, running == null ? null : Library.Find(running.Key)?.Profile, Settings);
    }

    private bool _checkingFrameGen;

    /// <summary>
    /// Every 12 hours, with "Check for updates automatically" on and Ally FrameGen downloaded: whether it has a newer
    /// version. Then a notification says so, once for each version; choosing it opens the question below.
    /// </summary>
    private async Task WatchFrameGenUpdateAsync()
    {
        if (_checkingFrameGen || !Settings.AutoUpdateCheck || DateTime.UtcNow - Settings.LastFrameGenCheck < UpdateCheckEvery) return;
        _checkingFrameGen = true;
        try
        {
            if (!await Task.Run(() => FrameGen.Installed)) return;
            var newer = await Task.Run(FrameGen.NewerAsync);
            Settings.LastFrameGenCheck = DateTime.UtcNow;
            Settings.Save();
            if (newer == null || newer.Version == Settings.FrameGenTold || newer.Version == Settings.FrameGenSkipped) return;
            // Said once you're here to see it: not over the startup animation, setup or a game.
            while (IntroLayer.Children.Count > 0 || !IsActive || AllGames.Any(g => g.IsRunning) || _screens.Any(s => s is SquareDeck.Screens.OnboardingScreen))
                await Task.Delay(2000);
            Settings.FrameGenTold = newer.Version;
            Settings.Save();
            ShowToast("FRAME GENERATION", Loc.F("Ally FrameGen {0} is available", newer.Version),
                Loc.F("You have {0}. Select this to update it", FrameGen.InstalledVersion ?? "?"), "", "framegen");
        }
        catch (Exception) { } // no internet, or GitHub is busy: looked for again later
        finally { _checkingFrameGen = false; }
    }

    /// <summary>From the notification or Settings: looks for a newer Ally FrameGen and offers it. True when it was updated.</summary>
    public async Task<bool> OfferFrameGenUpdateAsync()
    {
        FrameGen.Release? newer = null;
        bool reached = true;
        await RunBusyAsync("Checking for a newer Ally FrameGen", async () =>
        {
            try { newer = await Task.Run(FrameGen.NewerAsync); }
            catch (Exception) { reached = false; }
        });
        if (!reached)
        {
            await AskAsync("Couldn't check for updates", "GitHub couldn't be reached. Check the internet connection and try again.", "OK");
            return false;
        }
        string? here = FrameGen.InstalledVersion;
        if (newer == null)
        {
            await AskAsync("Ally FrameGen", here == null ? "It isn't on this PC. Turn on NPU frame generation in Settings to download it." : Loc.F("Version {0} is the newest one.", here), "OK");
            return false;
        }
        int choice = await AskWithIconsAsync(Loc.F("Update Ally FrameGen to {0}?", newer.Version),
            Loc.F("You have version {0}. SquareDeck downloads the new one from its GitHub page and checks it before it replaces yours. It's a new program that changes quickly, so a new version can behave differently.", here ?? "?"),
            ("Update now", "\uE896"), ("See what's new", "\uE774"), ("Skip this version", "\uE711"), ("Later", "\uE823"));
        if (choice == 1) { Push(new SquareDeck.Screens.BrowserScreen("https://github.com/sdil87/ally-fg/releases/tag/v" + newer.Version)); return false; }
        if (choice == 2) { Settings.FrameGenSkipped = newer.Version; Settings.Save(); return false; }
        if (choice != 0) return false;
        if (FrameGen.Running && await AskAsync("Frame generation is running", "It closes for the update and starts again with the game a few seconds later.", "Update anyway", "Cancel") != 0) return false;
        string? error = null;
        await RunBusyAsync("Updating Ally FrameGen", async () => error = await FrameGen.InstallAsync(newer));
        if (error != null)
        {
            await AskAsync("Ally FrameGen wasn't updated", error, "OK");
            return false;
        }
        _frameGenSaid = "";
        ShowToast("FRAME GENERATION", "Ally FrameGen is updated", Loc.F("Version {0} is used from your next game on", newer.Version), "", "success", remember: false);
        return true;
    }

    /// <summary>
    /// Before it's turned on, in Settings or for a game: downloaded if it isn't here yet (asked first), and its controller
    /// shortcut kept clear of SquareDeck's. False when it shouldn't be turned on after all.
    /// </summary>
    public async Task<bool> EnsureFrameGenAsync()
    {
        if (!FrameGen.Possible)
        {
            await AskAsync("NPU frame generation", "It needs Windows 11 and an AMD processor with an XDNA 2 NPU, like the ROG Xbox Ally X's.", "OK");
            return false;
        }
        if (!FrameGen.Installed)
        {
            bool npu = await Task.Run(FrameGen.NpuFound);
            string about = "This uses Ally FrameGen, a free and very new program by sdil87 (not made by SquareDeck or ASUS). SquareDeck downloads it " +
                           "from its GitHub page (9 MB), runs it while you play and closes it with the game. It draws over the screen and puts nothing into the game, " +
                           "but check an online game's rules on overlays first.";
            if (!npu) about = "SquareDeck didn't find Windows' part for AMD's NPU on this PC, so this may not work. Windows Update and AMD's NPU driver bring it.\n\n" + about;
            if (await AskAsync("Turn on NPU frame generation?", about, npu ? "Download and turn on" : "Try it anyway", "Cancel") != 0) return false;
            string? error = null;
            await RunBusyAsync("Downloading Ally FrameGen", async () => error = await FrameGen.InstallAsync());
            if (error != null)
            {
                await AskAsync("Ally FrameGen wasn't installed", error, "OK");
                return false;
            }
        }
        if (Settings.SummonCombo is "default" or "view+menu")
        {
            int choice = await AskAsync("View + Menu opens two things",
                "Ally FrameGen opens its own menu with View + Menu, which also brings up SquareDeck. Use only the Guide (Xbox) button for SquareDeck instead? " +
                "You can change it in Settings > In-game menu and widget.", "Use the Guide button", "Keep both");
            if (choice == 0)
            {
                Settings.SummonCombo = "guide";
                Settings.Save();
                ApplySettings();
            }
        }
        return true;
    }
}
