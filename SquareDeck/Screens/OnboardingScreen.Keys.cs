using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using SquareDeck.Services;

namespace SquareDeck.Screens;

/// <summary>
/// First-time setup, "Your ROG Ally": with SquareDeck running the hardware, what the Ally's own buttons do. Each button
/// offers the functions that suit it (a press, a hold, a Mode + combination and a back button aren't used for the same
/// things), with every other one behind "More functions". The same bindings as Settings > ROG Ally buttons.
/// </summary>
public sealed partial class OnboardingScreen
{
    private string? _returnTo; // the card to land on when the list of functions closes

    /// <summary>
    /// The buttons this Ally has, by the names AllyButtons hears them as: the first two Allys have Command Center and
    /// Armoury Crate; the Xbox Allys have Library and Armoury Crate, which the X20 sends as "cc" and the others as "ac"
    /// (and there it's the Library button that can be held).
    /// </summary>
    private static List<(string Id, string Name)> SetupKeys() => AllyButtons.SwapsCodes
        ? new() { ("library", "Xbox Library button"), ("achold", "Xbox Library button, held"), ("ac", "Armoury Crate button") }
        : AllyButtons.IsXboxAlly
            ? new() { ("library", "Xbox Library button"), ("cc", "Armoury Crate button") }
            : new() { ("cc", "Command Center button"), ("ac", "Armoury Crate button"), ("achold", "Armoury Crate button, held") };

    private static List<(string Id, string Name)> SetupModeKeys() => AllyButtons.SwapsCodes
        ? new() { ("mode-library", "Mode + Xbox Library"), ("mode-achold", "Mode + Xbox Library, held"), ("mode-ac", "Mode + Armoury Crate") }
        : AllyButtons.IsXboxAlly
            ? new() { ("mode-library", "Mode + Xbox Library"), ("mode-cc", "Mode + Armoury Crate") }
            : new() { ("mode-cc", "Mode + Command Center"), ("mode-ac", "Mode + Armoury Crate"), ("mode-achold", "Mode + Armoury Crate, held") };

    /// <summary>The functions offered first for a button.</summary>
    private static string[] SuitsKey(string id) => id switch
    {
        "library" => new[] { "home", "widget", "taskswitcher", "gamebar", "desktop" },
        "ac" when !AllyButtons.IsXboxAlly => new[] { "home", "widget", "gamebar", "taskswitcher", "armourycrate" },
        "ac" or "cc" => new[] { "widget", "home", "gamebar", "commandcenter", "asusmode", "screenshot" },
        "achold" => new[] { "taskswitcher", "taskmanager", "desktop", "home", "record", "perf" },
        "m1" or "m2" => new[] { "screenshot", "keyboard", "padmouse", "record", "mic", "taskswitcher" },
        _ => new[] { "screenshot", "record", "keyboard", "taskswitcher", "asusmode", "fan", "lights", "padmouse", "mic", "nightlight" } // Mode +
    };

    private static Dictionary<string, string> SuggestedKeys() => AllyButtons.SwapsCodes
        ? new() { ["library"] = "home", ["achold"] = "taskswitcher", ["ac"] = "widget", ["mode-library"] = "keyboard", ["mode-achold"] = "desktop", ["mode-ac"] = "screenshot" }
        : AllyButtons.IsXboxAlly
            ? new() { ["library"] = "home", ["cc"] = "widget", ["mode-library"] = "taskswitcher", ["mode-cc"] = "screenshot" }
            : new() { ["ac"] = "home", ["cc"] = "widget", ["achold"] = "taskswitcher", ["mode-cc"] = "screenshot", ["mode-ac"] = "keyboard", ["mode-achold"] = "desktop" };

    private static string FunctionName(string? id) => string.IsNullOrEmpty(id) ? "Nothing"
        : id == "widget" ? "In-game menu" : AllyButtons.ActionName(id);

    private static string FunctionGlyph(string? id) => OpenProgram.Is(id) ? "\uE8A7" : id switch
    {
        "perf" => "\uE9D9", "program" => "\uE8A7",
        "home" => "\uE80F", "widget" => "\uE8A9", "taskswitcher" or "taskview" => "\uE7C4", "gamebar" or "commandcenter" => "\uE7FC", "armourycrate" => "\uE7F8",
        "keyboard" => "\uE765", "screenshot" => "\uE722", "record" => "\uE714", "mic" => "\uE720", "taskmanager" => "\uE9D9", "nightlight" => "\uE708",
        "desktop" => "\uE7F4", "lights" => "\uE781", "asusmode" => "\uE945", "fan" => "\uE9CA", "padmouse" => "\uE962", "amdoverlay" or "amdmetrics" => "\uE9D9",
        _ => "\uE711"
    };

    /// <summary>The section itself, under who runs the hardware.</summary>
    private void AddKeySetup(StackPanel body)
    {
        var s = Host.Settings;
        s.AllyBindings ??= AllyButtons.DefaultBindings();
        body.Children.Add(Section("What its buttons do"));
        body.Children.Add(Note("Choose a button, then what it should do. They work while SquareDeck is running, over games too."));

        var keys = Wrap();
        foreach (var (id, name) in SetupKeys()) keys.Children.Add(KeyCard(id, name));
        keys.Children.Add(KeyCard("m1", "M1 back button"));
        keys.Children.Add(KeyCard("m2", "M2 back button"));
        body.Children.Add(keys);

        body.Children.Add(Note("Hold Mode, the back button on the left, and press one of these:"));
        var mode = Wrap();
        foreach (var (id, name) in SetupModeKeys()) mode.Children.Add(KeyCard(id, name));
        body.Children.Add(mode);

        var row = new WrapPanel { Margin = new Thickness(0, 4, 0, 0) };
        var suggest = Ui.PanelButton("\uE734", "Use suggested functions");
        suggest.Tag = "keys:suggest";
        suggest.Margin = new Thickness(0, 0, 8, 8);
        suggest.Click += (_, _) =>
        {
            foreach (var (id, function) in SuggestedKeys()) s.AllyBindings[id] = function;
            KeysChanged();
        };
        row.Children.Add(suggest);
        if (s.AllyBindings.Values.Any(v => !string.IsNullOrEmpty(v)))
        {
            var clear = Ui.PanelButton("\uE777", "Clear them all");
            clear.Tag = "keys:clear";
            clear.Margin = new Thickness(0, 0, 8, 8);
            clear.Click += (_, _) =>
            {
                s.AllyBindings = AllyButtons.DefaultBindings();
                SetBackKeys(false);
                KeysChanged();
            };
            row.Children.Add(clear);
        }
        body.Children.Add(row);
        body.Children.Add(Note((AllyButtons.IsSupported ? "" : "SquareDeck can't find the button device right now, so these start working once it does. ") +
            "If Armoury Crate SE is installed it can answer the same press too: set the button to do nothing there. More, and a button test, in Settings > " + Handheld.DisplayName + "."));
    }

    /// <summary>One button: its name, and what it does now.</summary>
    private Button KeyCard(string id, string name)
    {
        Host.Settings.AllyBindings.TryGetValue(id, out var now);
        if (id is "m1" or "m2" && !Host.Settings.AllyBackKeys) now = ""; // left as ASUS set them
        bool set = !string.IsNullOrEmpty(now);
        var face = new Border { Width = 320, Height = 78, CornerRadius = new CornerRadius(18), Padding = new Thickness(14, 0, 14, 0), BorderThickness = new Thickness(2) };
        face.SetResourceReference(Border.BackgroundProperty, "TileBrush");
        face.SetResourceReference(Border.BorderBrushProperty, set ? "AccentBrush" : "PanelStroke");
        var line = new DockPanel { VerticalAlignment = VerticalAlignment.Center };
        var icon = new Border { Width = 44, Height = 44, CornerRadius = new CornerRadius(12), Margin = new Thickness(0, 0, 14, 0) };
        icon.SetResourceReference(Border.BackgroundProperty, set ? "AccentBrush" : "CircleBrush");
        var glyph = Ui.Glyph(set ? FunctionGlyph(now) : "\uE710", 20, set ? "BgBrush" : "FgBrush");
        glyph.HorizontalAlignment = HorizontalAlignment.Center;
        glyph.VerticalAlignment = VerticalAlignment.Center;
        icon.Child = glyph;
        DockPanel.SetDock(icon, Dock.Left);
        line.Children.Add(icon);
        var words = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        var title = Ui.Text(name, 14, "SubtleBrush");
        title.TextTrimming = TextTrimming.CharacterEllipsis;
        var does = Ui.Text(set ? FunctionName(now) : id is "m1" or "m2" ? "As ASUS set it" : "Nothing", 17, "FgBrush", bold: true);
        does.TextTrimming = TextTrimming.CharacterEllipsis;
        words.Children.Add(title);
        words.Children.Add(does);
        line.Children.Add(words);
        face.Child = line;
        var b = Ui.Tile(face);
        b.Margin = new Thickness(0, 0, 12, 12);
        b.Tag = "key:" + id;
        b.Click += (_, _) => _ = ChooseFunctionAsync(id, name, now ?? "");
        return b;
    }

    private async Task ChooseFunctionAsync(string id, string name, string now)
    {
        _returnTo = "key:" + id;
        try
        {
            var first = SuitsKey(id).ToList();
            if (now.Length > 0 && !first.Contains(now)) first.Insert(0, now);
            string Mark(string f) => (f == now ? "\u2713  " : "") + Loc.T(FunctionName(f));
            var options = first.Select(f => (Mark(f), FunctionGlyph(f))).ToList();
            options.Add((id is "m1" or "m2" ? "Leave it as ASUS set it" : Mark(""), "\uE711"));
            options.Add(("More functions\u2026", "\uE712"));
            int pick = await Host.AskWithIconsAsync(name, "What should this button do?", options.ToArray());
            if (pick < 0) return;
            string function = pick < first.Count ? first[pick] : "";
            if (pick == options.Count - 1)
            {
                var rest = AllyButtons.Actions.Select(a => a.Id).Where(a => a.Length > 0 && !first.Contains(a)).ToList();
                pick = await Host.AskWithIconsAsync(name, "What should this button do?", rest.Select(f => (Mark(f), FunctionGlyph(f))).ToArray());
                if (pick < 0) return;
                function = rest[pick];
            }
            if (await ProgramPickerScreen.FinishAsync(Host, function) is not { } finished) return;
            function = finished;
            if (id is "m1" or "m2" && function.Length > 0 && !Host.Settings.AllyBackKeys)
            {
                if (await Host.AskAsync("Use the back buttons?",
                        "M1 and M2 will send the F18 and F17 keys, so you can give them actions in ROG Ally buttons (and games can bind them). " +
                        "This puts the controller's other buttons back to ASUS's defaults, undoing mappings made in Armoury Crate SE.",
                        "Use them", "Cancel") != 0) return;
                // The other one had nothing chosen here, whatever was saved before.
                Host.Settings.AllyBindings[id == "m1" ? "m2" : "m1"] = "";
                SetBackKeys(true);
            }
            Host.Settings.AllyBindings[id] = function;
            if (id is "m1" or "m2" && new[] { "m1", "m2" }.All(k => !Host.Settings.AllyBindings.TryGetValue(k, out var v) || string.IsNullOrEmpty(v))) SetBackKeys(false);
            KeysChanged();
        }
        finally
        {
            // The page is drawn again as the list closes: the highlight comes back to this button.
            _ = Dispatcher.BeginInvoke(() => _returnTo = null, System.Windows.Threading.DispatcherPriority.ApplicationIdle);
        }
    }

    private void SetBackKeys(bool on)
    {
        if (Host.Settings.AllyBackKeys == on) return;
        Host.Settings.AllyBackKeys = on;
        Task.Run(AllyControl.ApplyController);
    }

    private void KeysChanged()
    {
        Host.Settings.Save();
        Host.ApplyAllyButtons();
        Go(_step, keep: true);
    }
}
