using SquareDeck.Services;

namespace SquareDeck.Screens;

/// <summary>
/// 9.2.7: the order of the Game Bar widget's cards (Power, Live, ROG Ally, Launch, Favorites and the rest), set here in
/// Settings. Select a card to move it up, down, to the top or to the bottom. It's the same order the widget's own card
/// editor sets (when a game has its own layout, that game keeps it).
/// </summary>
public sealed class WidgetOrderScreen : ListScreen
{
    private static readonly (string Id, string Name)[] Cards =
    {
        ("game", "Game"), ("media", "Now playing"), ("power", "Power"), ("live", "Live"), ("ally", "ROG Ally"),
        ("notes", "Game notes"), ("launch", "Launch"), ("favorites", "Favorites"), ("resume", "Quick Resume"), ("quick", "Quick"),
    };

    public WidgetOrderScreen() : base("Widget card order") { }

    /// <summary>The order now: the saved one, with any card it doesn't mention added in the usual place.</summary>
    private static List<string> Order()
    {
        var saved = Labs.Get("w.order").Split(',', StringSplitOptions.RemoveEmptyEntries).Where(id => Cards.Any(c => c.Id == id)).Distinct().ToList();
        foreach (var (id, _) in Cards)
            if (!saved.Contains(id))
            {
                // Put a card the saved order doesn't have after the one that comes before it normally.
                int usual = Array.FindIndex(Cards, c => c.Id == id);
                int after = usual == 0 ? -1 : saved.IndexOf(Cards[usual - 1].Id);
                saved.Insert(after + 1, id);
            }
        return saved;
    }

    private static string NameOf(string id) => Cards.FirstOrDefault(c => c.Id == id).Name ?? id;

    protected override void Build()
    {
        var order = Order();
        AddNote("Top to bottom, as the widget shows them. Select a card to move it. Hidden cards (Widget cards) keep their place for when they're shown.");
        for (int i = 0; i < order.Count; i++)
        {
            string id = order[i];
            AddRow(NameOf(id), (i + 1).ToString(), "\uE8FD", click: () => _ = MoveAsync(id));
        }
        AddRow("Back to the usual order", null, "\uE777", click: () =>
        {
            Labs.Put("w.order", "");
            WidgetBridge.Nudge();
            Rebuild();
        });
    }

    private async Task MoveAsync(string id)
    {
        var order = Order();
        int at = order.IndexOf(id);
        int choice = await Host.AskAsync(NameOf(id), null, "Move up", "Move down", "Move to the top", "Move to the bottom", "Cancel");
        int to = choice switch { 0 => at - 1, 1 => at + 1, 2 => 0, 3 => order.Count - 1, _ => at };
        to = Math.Clamp(to, 0, order.Count - 1);
        if (to == at) return;
        order.RemoveAt(at);
        order.Insert(to, id);
        Labs.Put("w.order", string.Join(",", order));
        WidgetBridge.Nudge(); // the widget takes the new order straight away
        FocusLabel = NameOf(id);
        Rebuild();
    }
}
