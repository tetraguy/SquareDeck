using SquareDeck.Screens;
using SquareDeck.Services;

namespace SquareDeck;

/// <summary>
/// The tour: a short walk through SquareDeck in seven cards (Home, the library, a game's page, the quick menu and
/// the Game Bar widget, Settings, power, and making it yours). It's offered once when first-time setup finishes, and
/// can be taken again from Settings > Home > Take the tour. Each card has Next and Back; some have "Show me", which
/// opens the page it's about and picks the tour up again when you come back.
/// </summary>
public partial class MainWindow
{
    private sealed record TourStep(string Title, string Text, string? ShowLabel = null, Func<Screen>? Show = null);

    private TourStep[] TourSteps() => new[]
    {
        new TourStep("Home", "Your games sit in one row, most recent first. The buttons you can press are always named along the bottom of the screen, and they change with what's highlighted. " +
            "At the far right of the row is the Game library tile; above the row are your profile, notifications and Settings."),
        new TourStep("The library", "Every game from every store in one place: Steam, Epic Games, Xbox and the rest, plus anything you add yourself. " +
            "Sort and filter it, group games into collections, and hide the ones you don't want to see. The panel on the left can be folded away for more covers."),
        new TourStep("A game's page", "Details shows a game's artwork, play time, how long it takes to beat and its achievements. " +
            "Options is where its artwork is changed (with \"Search another game\" when the right art is under a different name) and where its game profile lives: " +
            "power limit, frame cap, lights and its own startup animation, used every time that game runs."),
        new TourStep("While you play", "The quick menu and the Xbox Game Bar widget are SquareDeck inside a game: power limit, frame cap, brightness, volume, " +
            "suspending a game to pick up later, and closing it. The widget's cards can be reordered and its power gauge has 15 looks.",
            "Show me the gauge looks", () => new PowerLookPickerScreen(() => { })),
        new TourStep("Settings", "Settings opens on a search box: type what you're after instead of hunting for it. The Home tab also has Device health, Power options and a shortcut to Windows' own Settings.",
            "Show me Settings", () => new SettingsScreen()),
        new TourStep("Power and sleep", "Power options holds the sleep animation, the screen, sleep and hibernate timers, and adaptive hibernation, " +
            "which hibernates a sleeping device sooner as the battery gets low so it isn't empty when you pick it up.",
            "Show me Power options", () => new PowerOptionsScreen()),
        new TourStep("Make it yours", "Looks has 30 UI styles, Home layouts, live wallpapers, startup animations and sounds. " +
            "Experimental has the companion, a little character that lives on Home. And if something ever looks wrong after a change, hold Shift (or LB + RB) while SquareDeck starts for safe mode."),
    };

    private bool _tourRunning;

    /// <summary>Runs the tour from its first card.</summary>
    public async Task RunTourAsync()
    {
        if (_tourRunning) return;
        _tourRunning = true;
        try
        {
            var steps = TourSteps();
            int at = 0;
            while (at >= 0 && at < steps.Length)
            {
                var step = steps[at];
                bool last = at == steps.Length - 1;
                var options = new List<string> { last ? "Finish" : "Next" };
                if (step.Show != null && step.ShowLabel != null) options.Add(step.ShowLabel);
                if (at > 0) options.Add("Back");
                if (!last) options.Add("End the tour");
                int pick = await AskAsync($"{step.Title}  ({at + 1} of {steps.Length})", step.Text, options.ToArray());
                if (pick < 0) return;
                string chosen = options[pick];
                if (chosen is "Next" or "Finish") at++;
                else if (chosen == "Back") at--;
                else if (chosen == "End the tour") return;
                else if (step.Show != null)
                {
                    // The page it's about, then the same card again once that page is closed.
                    var page = step.Show();
                    Push(page);
                    while (_screens.Contains(page)) await Task.Delay(250);
                }
            }
        }
        catch (Exception) { }
        finally { _tourRunning = false; }
    }

    /// <summary>First-time setup has just finished: offers the tour, once.</summary>
    public async void OfferTourAfterSetup()
    {
        try
        {
            if (Settings.TourOffered) return;
            Settings.TourOffered = true;
            Settings.Save();
            await Task.Delay(1200);
            int pick = await AskAsync("Take a quick tour?", "Seven short cards on where things are: Home, the library, a game's page, the widget, Settings and power. About a minute. It's also in Settings > Home, any time.",
                "Take the tour", "Not now");
            if (pick == 0) await RunTourAsync();
        }
        catch (Exception) { }
    }
}
