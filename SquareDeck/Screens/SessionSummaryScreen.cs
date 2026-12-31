using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using SquareDeck.Services;

namespace SquareDeck.Screens;

/// <summary>One time you played a game: when and how long, what was measured, and the screenshots taken during it.</summary>
public sealed class SessionSummaryScreen : ListScreen
{
    private readonly string _key, _name;
    private readonly DateTime _start;
    private readonly double _seconds;
    private List<string>? _shots;

    public SessionSummaryScreen(string key, string name, DateTime start, double seconds) : base("Session summary", "{Select}  Open      {Back}  Back")
    {
        _key = key;
        _name = name;
        _start = start;
        _seconds = seconds;
    }

    public override void OnShown()
    {
        base.OnShown();
        _ = LoadAsync();
    }

    /// <summary>Back from the viewer: some may have been deleted, or an edited copy added.</summary>
    public override void OnResumed()
    {
        base.OnResumed();
        _ = LoadAsync();
    }

    private async Task LoadAsync()
    {
        List<string> shots;
        try { shots = await Host.SessionShotsAsync(_key, _name, _start, _seconds); }
        catch (Exception) { shots = new(); }
        if (_shots != null && shots.SequenceEqual(_shots)) return;
        _shots = shots;
        if (Host.IsTop(this)) Rebuild();
    }

    protected override void Build()
    {
        var game = Host.AllGames.FirstOrDefault(g => g.Key == _key)?.Actual;

        // The game, when, how long and what was measured.
        var head = new DockPanel { Margin = new Thickness(4, 4, 4, 18) };
        var cover = new Border { Width = 132, Height = 132, CornerRadius = new CornerRadius(14), Margin = new Thickness(0, 0, 24, 0) };
        if (game?.Cover is { } art) cover.Background = new ImageBrush(art) { Stretch = Stretch.UniformToFill };
        else cover.SetResourceReference(Border.BackgroundProperty, "TileBrush");
        DockPanel.SetDock(cover, Dock.Left);
        head.Children.Add(cover);
        var words = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        var name = Ui.Text(_name, 28, "FgBrush", bold: true);
        Loc.SetKeep(name, true);
        words.Children.Add(name);
        var end = _start.AddSeconds(_seconds);
        words.Children.Add(Ui.Text($"{_start:dddd, MMMM d}  \u00B7  {_start:t} \u2013 {end:t}", 16, "SubtleBrush"));
        var facts = new WrapPanel { Margin = new Thickness(0, 12, 0, 0) };
        Chip("\uE823", PlaytimeStore.Format(_seconds) + " played");
        var measured = SessionLog.For(_key).FirstOrDefault(s => Math.Abs((s.Start - _start).TotalSeconds) < 5);
        if (measured != null) foreach (var fact in SessionLog.Facts(measured)) Chip("\uE9D9", fact);
        words.Children.Add(facts);
        head.Children.Add(words);
        Rows.Children.Add(head);

        AddHeader(_shots is { Count: > 0 } ? Loc.F("Screenshots ({0})", _shots.Count) : "Screenshots");
        if (_shots == null) AddNote("Looking for your screenshots\u2026");
        else if (_shots.Count == 0) AddNote("None from this session. Set one of the Ally's buttons to \u201CTake a screenshot\u201D, or use the in-game menu.");
        else
        {
            var wall = new WrapPanel { Margin = new Thickness(0, 4, 0, 14) };
            for (int i = 0; i < _shots.Count; i++) wall.Children.Add(Shot(_shots[i], i));
            Rows.Children.Add(wall);
        }

        AddHeader("More");
        if (game != null) AddRow("Open the game's page", null, "\uE7FC", click: () => Host.Push(new DetailsScreen(game)));
        AddRow("Your play time", null, "\uE823", click: () => Host.Push(new PlaytimeScreen()), subtitle: "This week, the charts and every game");

        void Chip(string glyph, string text)
        {
            var row = new StackPanel { Orientation = Orientation.Horizontal };
            var sign = Ui.Glyph(glyph, 14, "AccentBrush");
            sign.Margin = new Thickness(0, 0, 8, 0);
            sign.VerticalAlignment = VerticalAlignment.Center;
            row.Children.Add(sign);
            row.Children.Add(Ui.Text(text, 15, "FgBrush"));
            var pill = new Border { Child = row, CornerRadius = new CornerRadius(14), Padding = new Thickness(12, 5, 14, 6), Margin = new Thickness(0, 0, 8, 8) };
            pill.SetResourceReference(Border.BackgroundProperty, "TileBrush");
            facts.Children.Add(pill);
        }
    }

    private Button Shot(string path, int index)
    {
        const double W = 288, H = 162;
        var image = new Image { Stretch = Stretch.UniformToFill };
        var face = new Border { Width = W, Height = H, CornerRadius = new CornerRadius(10), Child = image, Clip = new RectangleGeometry(new Rect(0, 0, W, H), 10, 10) };
        face.SetResourceReference(Border.BackgroundProperty, "TileBrush");
        var tile = Ui.Tile(face);
        tile.ToolTip = Path.GetFileName(path);
        tile.Click += (_, _) => { if (_shots is { } all) Host.Push(new CaptureViewerScreen(all, index)); };
        _ = LoadPictureAsync();
        return tile;

        async Task LoadPictureAsync()
        {
            try { image.Source = await Task.Run(() => ImageLoader.FromFile(path, 420)); } catch (Exception) { }
        }
    }
}
