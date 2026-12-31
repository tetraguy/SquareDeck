using System.IO;
using System.Text.Json;
using SquareDeck.Screens;
using SquareDeck.Services;

namespace SquareDeck;

/// <summary>
/// 9.2.7: SquareDeck opens where you left it: the same Home tab (Home, Favorites or Apps), the same game highlighted,
/// and the page you had open (a game's page, a Settings section, the Game library, Stores…). Only after it was closed
/// normally: after a crash, crash recovery offers the way back instead. Settings > Home screen > Starting and closing >
/// Open where you left off turns it off.
/// </summary>
public partial class MainWindow
{
    private sealed class Spot
    {
        public string Mode { get; set; } = "";
        public string Game { get; set; } = "";
        public string Page { get; set; } = "";   // "details", "settings", "type" or ""
        public string Arg { get; set; } = "";    // the game key, the Settings section, or the page's type
    }

    private static string SpotFile => Path.Combine(Settings.DataDir, "resume.json");
    private bool _lastRunUnclean;
    private bool _spotRestored, _spotSaved;
    private string? _spotGamePending;

    /// <summary>Pages that aren't brought back: setup, updates, pop-ups and the steps of starting a game.</summary>
    private static readonly string[] SpotSkip =
        { "Setup", "Onboarding", "Update", "Countdown", "Splash", "Boost", "Recompile", "Confirm", "BugReport", "Power", "Busy", "Welcome", "Viewer" };

    /// <summary>Called as SquareDeck closes.</summary>
    private void SaveSpot()
    {
        if (_spotSaved) return; // closing the window and the app ending both ask
        _spotSaved = true;
        try
        {
            if (!Settings.ResumeSpot) { File.Delete(SpotFile); return; }
            var spot = new Spot
            {
                Mode = _mode.ToString(),
                Game = (GameList.SelectedItem as Game)?.Actual is { OpensPage: false } g ? g.Key : ""
            };
            var top = _screens.LastOrDefault(x => !x.IsDialog);
            if (top is SettingsScreen settings) { spot.Page = "settings"; spot.Arg = settings.CurrentCategory ?? ""; }
            else if (top is DetailsScreen details) { spot.Page = "details"; spot.Arg = details.Game.Key; }
            else if (top != null && top.GetType().GetConstructor(Type.EmptyTypes) != null && !SpotSkip.Any(top.GetType().Name.Contains))
            {
                spot.Page = "type";
                spot.Arg = top.GetType().FullName ?? "";
            }
            Directory.CreateDirectory(Settings.DataDir);
            File.WriteAllText(SpotFile, JsonSerializer.Serialize(spot));
        }
        catch (Exception) { }
    }

    /// <summary>Once, when the games first show on Home (and again when the other stores' games arrive, for one of theirs).</summary>
    private void RestoreSpot()
    {
        if (_spotRestored && _spotGamePending == null) return;
        bool first = !_spotRestored;
        _spotRestored = true;
        Spot? spot = null;
        if (first)
        {
            if (_lastRunUnclean || !Settings.ResumeSpot || Settings.SetupDone != true) return;
            try { if (File.Exists(SpotFile)) spot = JsonSerializer.Deserialize<Spot>(File.ReadAllText(SpotFile)); } catch (Exception) { }
            if (spot == null) return;
            if (Enum.TryParse<HomeView>(spot.Mode, out var mode) && mode != _mode) SetMode(mode);
        }

        // The highlighted game (if it's on the row now).
        string key = first ? spot!.Game : _spotGamePending!;
        _spotGamePending = null;
        if (key.Length > 0)
        {
            if (_view.FirstOrDefault(x => x.Key == key || x.Target?.Key == key) is { } tile) { GameList.SelectedItem = tile; ScrollSelectionIntoView(); }
            else if (first) _spotGamePending = key; // maybe one of the other stores' games, still loading
        }
        if (!first) return;

        // The page, once the startup animation has cleared, if nothing else has opened meanwhile.
        var page = spot!;
        if (page.Page.Length == 0) return;
        var wait = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(Settings.StartupIntro ? 2400 : 250) };
        wait.Tick += (_, _) =>
        {
            if (_boot != null) { wait.Interval = TimeSpan.FromMilliseconds(250); return; } // still in front
            wait.Stop();
            if (_screens.Count > 0 || _backgroundMode) return;
            try
            {
                Screen? screen = page.Page switch
                {
                    "settings" => new SettingsScreen(page.Arg.Length > 0 ? page.Arg : null),
                    "details" => AllGames.FirstOrDefault(x => x.Key == page.Arg) is { } game ? new DetailsScreen(game) : null,
                    "type" => typeof(MainWindow).Assembly.GetType(page.Arg) is { } t && typeof(Screen).IsAssignableFrom(t) && t.GetConstructor(Type.EmptyTypes) != null
                        ? Activator.CreateInstance(t) as Screen : null,
                    _ => null
                };
                if (screen != null) Push(screen);
            }
            catch (Exception ex) { CrashLog.Write("Opening where you left off", ex); }
        };
        wait.Start();
    }
}
