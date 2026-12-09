using SquareDeck.Services;

namespace SquareDeck.Screens;

/// <summary>Experimental "Streaming service filters" (8.5.89): the look, how strong, and the extras.</summary>
public sealed class StreamFilterScreen : ListScreen
{
    public StreamFilterScreen() : base("Streaming service filters") { }

    protected override void Build()
    {
        string look = StreamFilters.Look;
        AddHeader("The look");
        foreach (var (id, name, about) in StreamFilters.Looks)
        {
            var chosen = id;
            AddRow(name, id == look ? "In use" : null, id == look ? "\uE73E" : "\uE7F4", subtitle: about,
                click: () => { Labs.Put("streamfx.look", chosen); UiSound.Select(); StreamFilters.Notify(); Rebuild(); });
        }
        AddHeader("Options");
        AddRow("Strength", StreamFilters.Strengths.FirstOrDefault(x => x.Id == StreamFilters.Strength).Name ?? "Normal", "\uE706", click: () =>
        {
            int at = Array.FindIndex(StreamFilters.Strengths, x => x.Id == StreamFilters.Strength);
            Labs.Put("streamfx.strength", StreamFilters.Strengths[(at + 1) % StreamFilters.Strengths.Length].Id);
            StreamFilters.Notify();
            Rebuild();
        }, subtitle: "From a hint of the old set to the full effect");
        AddRow("Switch on like an old TV", StreamFilters.SwitchOn ? "On" : "Off", "\uE7E8",
            click: () => { Labs.Put("streamfx.poweron", StreamFilters.SwitchOn ? "0" : "1"); StreamFilters.Notify(); Rebuild(); },
            subtitle: "A bright line opens up from the middle of the screen as the service opens");
        if (look == "vhs")
            AddRow("VCR text on screen", StreamFilters.VcrText ? "On" : "Off", "\uE714",
                click: () => { Labs.Put("streamfx.osd", StreamFilters.VcrText ? "0" : "1"); StreamFilters.Notify(); Rebuild(); },
                subtitle: "PLAY ▶ for a few seconds, SP in the corner and the date and time at the bottom");
        AddRow("Music services too", StreamFilters.OnMusic ? "On" : "Off", "\uE8D6",
            click: () => { Labs.Put("streamfx.music", StreamFilters.OnMusic ? "0" : "1"); StreamFilters.Notify(); Rebuild(); },
            subtitle: "YouTube Music, Apple Music, Pocket Casts and Pandora (off: video services only)");
        // 9.3.0: each service can have its own look, or none.
        AddHeader("Each service");
        var services = new List<(string Id, string Name)> { ("decktube", "DeckTube") };
        services.AddRange(StreamingService.All.Where(x => !x.Music || StreamFilters.OnMusic).Select(x => (x.Id, x.Name)));
        foreach (var (id, name) in services)
        {
            string own = StreamFilters.ServiceChoice(id);
            string shown = own == "" ? "Same as the rest" : own == "off" ? "Off" : StreamFilters.Looks.FirstOrDefault(l => l.Id == own).Name ?? "Same as the rest";
            AddRow(name, shown, "\uE714", click: async () =>
            {
                var choices = new List<(string Id, string Name)> { ("", "Same as the rest (" + (StreamFilters.Looks.FirstOrDefault(l => l.Id == StreamFilters.Look).Name ?? "CRT television") + ")"), ("off", "Off for " + name) };
                choices.AddRange(StreamFilters.Looks.Select(l => (l.Id, l.Name)));
                string now = StreamFilters.ServiceChoice(id);
                int pick = await Host.AskAsync(name, "The filter on " + name + ": the look above, none, or a look of its own.",
                    choices.Select(c => (c.Id == now ? "\u2713 " : "") + c.Name).ToArray());
                if (pick < 0) return;
                StreamFilters.SetServiceChoice(id, choices[pick].Id);
                Rebuild();
            });
        }

        AddNote("A service that's open in the background changes at once. It's drawn inside the page, so it covers the video in full screen too. " +
                "Strong looks blur a little more, which costs a little battery.");
    }
}

/// <summary>10.6.3: Settings > Games > Cloud gaming > Picture filters: a look for each cloud gaming service, or none.</summary>
public sealed class CloudFilterScreen : ListScreen
{
    public CloudFilterScreen() : base("Cloud gaming filters") { }

    /// <summary>What the settings row shows: how many services have a filter.</summary>
    public static string Summary()
    {
        int n = CloudService.All.Count(c => StreamFilters.CloudLook(c.Id).Length > 0);
        return n == 0 ? "None" : n == 1 ? "1 service" : n + " services";
    }

    protected override void Build()
    {
        AddHeader("Each service");
        foreach (var service in CloudService.All)
        {
            var cs = service;
            string own = StreamFilters.CloudLook(cs.Id);
            bool shown = Host.Settings.CloudServices.Contains(cs.Id);
            AddRow(cs.Name, own.Length == 0 ? "No filter" : StreamFilters.Looks.First(l => l.Id == own).Name, "\uE7F4", click: async () =>
            {
                var choices = new List<(string Id, string Name)> { ("", "No filter") };
                choices.AddRange(StreamFilters.Looks.Select(l => (l.Id, l.Name)));
                string now = StreamFilters.CloudLook(cs.Id);
                int pick = await Host.AskAsync(cs.Name, "The picture filter over games on " + cs.Name + ".",
                    choices.Select(c => (c.Id == now ? "\u2713 " : "") + c.Name).ToArray());
                if (pick < 0) return;
                StreamFilters.SetCloudLook(cs.Id, choices[pick].Id);
                UiSound.Select();
                Rebuild();
            }, subtitle: shown ? null : "Not on the Stores page yet: turn it on in Settings > Games > Cloud gaming");
        }

        AddHeader("Options");
        AddRow("Strength", StreamFilters.Strengths.FirstOrDefault(x => x.Id == StreamFilters.Strength).Name ?? "Normal", "\uE706", click: () =>
        {
            int at = Array.FindIndex(StreamFilters.Strengths, x => x.Id == StreamFilters.Strength);
            Labs.Put("streamfx.strength", StreamFilters.Strengths[(at + 1) % StreamFilters.Strengths.Length].Id);
            StreamFilters.Notify();
            Rebuild();
        }, subtitle: "From a hint of the old set to the full effect. Shared with the streaming service filters");
        AddRow("Switch on like an old TV", StreamFilters.SwitchOn ? "On" : "Off", "\uE7E8",
            click: () => { Labs.Put("streamfx.poweron", StreamFilters.SwitchOn ? "0" : "1"); StreamFilters.Notify(); Rebuild(); },
            subtitle: "A bright line opens up from the middle of the screen as the service opens");

        AddHeader("The looks");
        foreach (var (_, name, about) in StreamFilters.Looks) AddNote(name + ": " + about);
        AddNote("A cloud game that's open changes at once. The filter is drawn over the stream on this device, so it doesn't change " +
                "what the service sends, but strong looks blur a little more, which costs a little battery.");
    }
}
