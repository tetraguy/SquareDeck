using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media;
using SquareDeck.Services;

namespace SquareDeck.Screens;

/// <summary>
/// The Blades design of <see cref="LayoutLibraryScreen"/>, to go with the Home layout of that name: every section of
/// the library is a curved sheet with its name up its edge (BladeArt.cs), three either side of the open one. Left and
/// right turn them. The open one has its games in a list, up and down, and the highlighted game's artwork, details,
/// description and Play beside it. Up from the first game goes to the line of buttons, down from there comes back.
/// </summary>
public sealed partial class LayoutLibraryScreen
{
    private const double BladeLeft = 204, BladeWide = 424, BladeTop = 122, BladeTall = 74, SideLeft = 656, SideWide = 420;
    private const int BladeRows = 7;
    private bool Blades => _id == "blades";

    private readonly Dictionary<string, ImageSource?> _bladeArt = new();
    private readonly Dictionary<string, string> _bladeAbout = new();

    private void StepBlades(NavAction action)
    {
        int n = _list.Count;
        int dx = action == NavAction.Left ? -1 : action == NavAction.Right ? 1 : 0;
        int dy = action == NavAction.Up ? -1 : action == NavAction.Down ? 1 : 0;
        if (_zone == "extras")
        {
            if (dx != 0)
            {
                int next = Math.Clamp(_extraAt + dx, 0, _extras.Count - 1);
                if (next == _extraAt) return;
                _extraAt = next;
            }
            else if (dy > 0) _zone = "games";
            else return;
            Redraw();
            return;
        }
        if (dx != 0)
        {
            int at = Math.Max(0, _sections.FindIndex(s => s.Id == _section)) + dx;
            if (at >= 0 && at < _sections.Count) SetSection(_sections[at].Id);
            return;
        }
        if (dy < 0 && _at <= 0)
        {
            if (_extras.Count == 0) return;
            _zone = "extras";
            Redraw();
            return;
        }
        int to = _at + dy;
        if (to < 0 || to >= n) return;
        _at = to;
        Render();
    }

    /// <summary>The sheets, the open section's name, the line of buttons and the hints.</summary>
    private void DrawBladesHead()
    {
        int at = Math.Max(0, _sections.FindIndex(s => s.Id == _section));
        int from = Math.Max(0, at - 3), to = Math.Min(_sections.Count - 1, at + 3);
        BladeArt.Draw(_back, W, 12, Foot - 8, 20, 42, _sections.Skip(from).Take(to - from + 1)
            .Select(s => new BladeArt.Tab(s.Name, s.Group is "Stores" or "Collections", () => SetSection(s.Id))).ToList(), at - from);

        Put(_head, Words(SectionName, 27, Res("FgBrush"), bold: true, width: 420, keep: _sections[at].Group is "Stores" or "Collections"), BladeLeft + 2, 28);
        _clock = Words(DateTime.Now.ToShortTimeString(), 18, Res("FgBrush"), keep: true);
        Put(_head, Slot(110, 30, _clock, HorizontalAlignment.Right), SideLeft + SideWide - 110, 30);
        Put(_head, Slot(320, 30, Fit(Words(CountLine, 14, Res("FgBrush"), keep: true), 320), HorizontalAlignment.Right), SideLeft + SideWide - 440, 30);
        if (_extras.Count > 0) Put(_head, Fit(ExtraChips(), SideLeft + SideWide - BladeLeft), BladeLeft, 76);

        var hints = new HintBar("{Select}  Play      {Details}  Show and sort      {Options}  Options      LB / RB  Section      LT / RT  Jump      {Back}  Back");
        Put(_head, Slot(W - 86, H - Foot, hints, HorizontalAlignment.Right), 30, Foot);
    }

    private static double BladeY(int place) => BladeTop + place * BladeTall;

    private void DrawBladeRows(int first)
    {
        for (int i = first; i < Math.Min(_list.Count, first + BladeRows); i++)
        {
            int index = i;
            var item = _list[i];
            var row = new Grid { Width = BladeWide, Height = BladeTall - 6, Background = Brushes.Transparent, Cursor = Cursors.Hand };
            row.Children.Add(new Border { CornerRadius = new CornerRadius(5), Background = Tint("FgBrush", 0x26) });
            var line = new DockPanel { Margin = new Thickness(8, 0, 12, 0) };
            var picture = new Grid { Width = 52, Height = 52, Margin = new Thickness(0, 0, 13, 0), VerticalAlignment = VerticalAlignment.Center };
            picture.Children.Add(new Border { CornerRadius = new CornerRadius(4), Background = new SolidColorBrush(Color.FromRgb(0x24, 0x27, 0x30)) });
            Binding From(string path) => new(path) { Source = item, Mode = BindingMode.OneWay };
            if (item.UsesIcon)
            {
                var icon = new Image { Stretch = Stretch.Uniform, Margin = new Thickness(7) };
                icon.SetBinding(Image.SourceProperty, From(nameof(Game.ShownCover)));
                picture.Children.Add(icon);
            }
            else
            {
                var cover = new ImageBrush { Stretch = Stretch.UniformToFill };
                BindingOperations.SetBinding(cover, ImageBrush.ImageSourceProperty, From(nameof(Game.ShownCover)));
                picture.Children.Add(new Border { CornerRadius = new CornerRadius(4), Background = cover });
            }
            DockPanel.SetDock(picture, Dock.Left);
            line.Children.Add(picture);
            var words = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            words.Children.Add(Words(item.Name, 18, Res("FgBrush"), bold: true, keep: true));
            var facts = Facts(item);
            facts.FontSize = 13.5;
            facts.Foreground = Res("FgBrush");
            facts.Opacity = 0.75;
            facts.Margin = new Thickness(0, 2, 0, 0);
            words.Children.Add(facts);
            line.Children.Add(words);
            row.Children.Add(line);
            row.MouseLeftButtonUp += (_, e) => { Tap(index); e.Handled = true; };
            Put(_tiles, row, BladeLeft, BladeY(i - first));
        }
        // More above or below the ones that show.
        if (first > 0) Put(_tiles, More("\uE70E"), BladeLeft + BladeWide + 5, BladeTop + 2);
        if (first + BladeRows < _list.Count) Put(_tiles, More("\uE70D"), BladeLeft + BladeWide + 5, BladeY(BladeRows) - 26);
    }

    private static TextBlock More(string glyph) =>
        new() { Text = glyph, FontFamily = Ui.IconFont, FontSize = 14, Foreground = Res("FgBrush"), Opacity = 0.8, IsHitTestVisible = false };

    private void DrawBladeInfo(Game g, int first)
    {
        if (_zone == "games")
            Put(_info, new Border { Width = BladeWide, Height = BladeTall - 6, CornerRadius = new CornerRadius(5), BorderThickness = new Thickness(2.5), BorderBrush = Res("AccentBrush"),
                                    Background = Tint("AccentBrush", 0x38), IsHitTestVisible = false }, BladeLeft, BladeY(_at - first));

        var actual = g.Actual;
        var brush = new ImageBrush { Stretch = Stretch.UniformToFill, AlignmentY = AlignmentY.Top };
        Put(_info, new Border { Width = SideWide, Height = 212, CornerRadius = new CornerRadius(6), Background = new SolidColorBrush(Color.FromRgb(0x1C, 0x1F, 0x28)), BorderThickness = new Thickness(1.5),
                                BorderBrush = new SolidColorBrush(Color.FromArgb(0x60, 0xFF, 0xFF, 0xFF)), Child = new Border { CornerRadius = new CornerRadius(5), Background = brush } }, SideLeft, BladeTop);
        var words = new StackPanel { Width = SideWide };
        var name = Words(g.Name, 25, Res("FgBrush"), bold: true, keep: true, wrap: true);
        name.MaxHeight = 68;
        words.Children.Add(name);
        var facts = Facts(g, SideWide);
        facts.Foreground = Res("FgBrush");
        facts.Opacity = 0.75;
        facts.Margin = new Thickness(0, 4, 0, 0);
        words.Children.Add(facts);
        var about = Words("", 15, Res("FgBrush"), keep: true, wrap: true);
        about.LineHeight = 21;
        about.MaxHeight = 21 * 5 + 2;
        about.Margin = new Thickness(0, 10, 0, 0);
        words.Children.Add(about);
        Put(_info, words, SideLeft, BladeTop + 212 + 12);
        Put(_info, PlayButton(g, 150), SideLeft, BladeY(BladeRows) - 6 - 46);

        brush.ImageSource = _bladeArt.GetValueOrDefault(actual.Key) ?? actual.HeaderCover ?? g.Cover;
        about.Text = _bladeAbout.GetValueOrDefault(actual.Key) ?? "";
        if (!_bladeArt.ContainsKey(actual.Key) || !_bladeAbout.ContainsKey(actual.Key)) _ = FillBladeAsync(g.Key, actual, brush, about);
    }

    /// <summary>The highlighted game's artwork and store description, a moment after the highlight settles on it; kept for next time.</summary>
    private async Task FillBladeAsync(string key, Game actual, ImageBrush picture, TextBlock about)
    {
        var ct = _cts.Token;
        bool Here() => _open && _key == key && !ct.IsCancellationRequested;
        try
        {
            await Task.Delay(180, ct);
            if (!Here()) return;
            if (!_bladeArt.ContainsKey(actual.Key))
            {
                ImageSource? art = null;
                try
                {
                    art = await Task.Run(async () =>
                    {
                        using var client = new SteamGridDbClient(Host.Settings.SteamGridDbApiKey);
                        var path = await client.GetHeroAsync(actual, ct);
                        return path == null ? null : ImageLoader.FromFile(path, 900);
                    }, ct);
                }
                catch (Exception) when (!ct.IsCancellationRequested) { }
                if (_bladeArt.Count > 60) _bladeArt.Clear();
                _bladeArt[actual.Key] = art;
                if (art != null && Here()) picture.ImageSource = art;
            }
            if (_bladeAbout.ContainsKey(actual.Key)) return;
            string text = "";
            if (actual.IsSteam && actual.AppId > 0)
            {
                if (!Here()) return; // moved on: nothing more is asked for
                text = (await Task.Run(() => SteamStoreClient.GetDetailsAsync(actual.AppId, ct), ct))?.Description ?? "";
            }
            _bladeAbout[actual.Key] = text;
            if (Here()) about.Text = text;
        }
        catch (Exception) { } // closed, or no internet: the page goes without them
    }
}
