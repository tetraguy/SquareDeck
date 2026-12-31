using System;
using System.Linq;
using System.Threading.Tasks;
using SquareDeck.Services;

namespace SquareDeck;

/// <summary>Things got ready after SquareDeck starts, while nobody is using it, so they open straight away later.</summary>
public partial class MainWindow
{
    private async Task PrepareSearchAsync()
    {
        try
        {
            await Task.Delay(TimeSpan.FromSeconds(6)); // start-up first
            await Screens.SearchScreen.PrepareAsync(this, HomeIsQuiet);
        }
        catch (Exception ex) { CrashLog.Write("Getting search ready", ex); }
    }

    /// <summary>Home is showing with nothing over it, nothing was pressed for a moment, and no game is running.</summary>
    private bool HomeIsQuiet() =>
        IsActive && _screens.Count == 0 && IntroLayer.Children.Count == 0 && Settings.SetupDone == true && _bootVideo == null &&
        DateTime.UtcNow - _lastInput > TimeSpan.FromSeconds(1.5) && !AllGames.Any(g => g.IsRunning);
}
