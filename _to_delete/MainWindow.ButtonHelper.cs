using SquareDeck.Services;

namespace SquareDeck;

public partial class MainWindow
{
    /// <summary>
    /// SquareDeck was started by the buttons' helper (Services/ButtonHelper.cs) for something only SquareDeck can do:
    /// the button's action is carried out once the launcher has settled.
    /// </summary>
    public async void RunButtonActionWhenReady(string action)
    {
        try
        {
            await Task.Delay(TimeSpan.FromSeconds(3.5));
            if (_screens.Any(s => s is SquareDeck.Screens.OnboardingScreen)) return; // not over the first-time setup
            RunAllyAction(action);
        }
        catch (Exception ex) { CrashLog.Write("Button action " + action, ex); }
    }
}
