using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using SquareDeck.Services;

namespace SquareDeck.Screens;

// "Similar in your library": at the bottom of a game's Details page, up to ten other games you own in the same genre,
// the ones you've played least first (the point is finding something else to play). Each opens its own Details page.
// Shown only when the game's genre is known and at least two others share it.
public sealed partial class DetailsScreen
{
    private readonly StackPanel _similar = new();

    private double Played(Game g)
    {
        try { return g.IsSteam ? SteamLibrary.GetPlaytimeMinutes(g.AppId) ?? 0 : Host.Playtime.TotalSeconds(g.Key) / 60; }
        catch (Exception) { return 0; }
    }

    private void AddSimilar()
    {
        try
        {
            if (!_game.IsGame) return;
            if (!_page.Children.Contains(_similar)) _page.Children.Add(_similar);
            _similar.Children.Clear();
            string? genre = GenreCache.Of(_game.Actual);
            if (string.IsNullOrEmpty(genre)) return;
            var others = Host.AllGames
                .Where(g => g.IsGame && g.Actual.Key != _game.Actual.Key && string.Equals(GenreCache.Of(g.Actual), genre, StringComparison.OrdinalIgnoreCase))
                .GroupBy(g => g.Actual.Key).Select(g => g.First())
                .OrderBy(g => Played(g.Actual)).ThenBy(g => g.Name, StringComparer.CurrentCultureIgnoreCase)
                .Take(10).ToList();
            if (others.Count < 2) return;
            var strip = new StackPanel { Orientation = Orientation.Horizontal };
            foreach (var other in others)
            {
                var game = other;
                var art = new Border { Width = 150, Height = 150, CornerRadius = new CornerRadius(10) };
                if (game.Cover != null) art.Background = new ImageBrush(game.Cover) { Stretch = Stretch.UniformToFill };
                else
                {
                    art.SetResourceReference(Border.BackgroundProperty, "TileBrush");
                    art.Child = new TextBlock { Text = game.Name.Length > 0 ? game.Name[..1].ToUpperInvariant() : "?", FontSize = 54, FontWeight = FontWeights.Bold, Opacity = 0.5,
                        HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
                }
                var name = Ui.Text(game.Name, 14, "FgBrush");
                name.Width = 150;
                name.TextTrimming = TextTrimming.CharacterEllipsis;
                name.Margin = new Thickness(2, 6, 0, 0);
                var card = new StackPanel();
                card.Children.Add(art);
                card.Children.Add(name);
                strip.Children.Add(CardButton(card, "similar:" + game.Actual.Key, () => Host.Push(new DetailsScreen(game.Actual))));
            }
            _similar.Children.Add(SectionTitle("Similar in your library"));
            var note = Ui.Text($"Other {genre.ToLowerInvariant()} games you own, least played first", 14, "SubtleBrush");
            note.Margin = new Thickness(2, -6, 0, 6);
            _similar.Children.Add(note);
            _similar.Children.Add(Strip(strip));
        }
        catch (Exception) { }
    }
}
