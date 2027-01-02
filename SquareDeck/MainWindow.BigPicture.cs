using System;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Threading;
using SquareDeck.Services;

namespace SquareDeck;

/// <summary>
/// Big Picture's caption: under the highlighted cover, its game's name and how long it has been played, with a green
/// play sign (a download sign when it isn't installed). It lines up with the cover's left edge and follows it as the row
/// glides. The space for it is kept between the covers and the round buttons, so the two never meet.
/// </summary>
public partial class MainWindow
{
    /// <summary>Big Picture's space from the bottom: the round buttons with their margin, a gap, then the caption.</summary>
    private const double BigButtonsBottom = 16, BigButtonsScale = 0.62, BigCaptionGap = 8, BigCaptionHeight = 48;

    /// <summary>Where the round buttons end, their highlight ring included: each UI style has its own button size.</summary>
    private double BigButtons => BigButtonsBottom + (ButtonRow.TryFindResource("RoundHeight") is double h && h > 0 ? h : 96) * BigButtonsScale;

    private StackPanel? _bigCaption, _bigPlayLine;
    private TextBlock? _bigName, _bigPlayed, _bigGlyph;
    private readonly TranslateTransform _bigMove = new();
    private int _bigTurn;

    /// <summary>How much the highlighted cover grows (1 when it doesn't).</summary>
    private static double BigGrow() => Theme.ReduceMotion ? 1 : Motion.SelectGrow > 1.001 ? Motion.SelectGrow : Motion.HighlightGrow;

    private static Point BigGrowFrom(double grow) => Motion.GrowOrigin ?? (grow > 1.1 ? new Point(0.5, 0.92) : new Point(0.5, 0.5));

    /// <summary>How far above the bottom the row sits, so the caption fits between the covers and the buttons.</summary>
    private double BigPictureBand(double k)
    {
        double grow = BigGrow();
        double grown = 318 * (grow - 1) * (1 - BigGrowFrom(grow).Y) * k; // how far the grown cover reaches down
        double free = Math.Max(0, _rowPad.Bottom * k - grown);           // what the row keeps empty under it already
        return Math.Max(BigButtons, BigButtons + BigCaptionGap + BigCaptionHeight + 4 - free);
    }

    private void EnsureBigCaption()
    {
        if (_bigCaption != null) return;
        _bigName = new TextBlock { FontSize = 20, FontWeight = FontWeights.Bold, TextTrimming = TextTrimming.CharacterEllipsis, TextWrapping = TextWrapping.NoWrap };
        _bigName.SetResourceReference(TextBlock.ForegroundProperty, "FgBrush");
        Loc.SetKeep(_bigName, true);
        _bigGlyph = new TextBlock { FontFamily = Ui.IconFont, FontSize = 12, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 1, 8, 0) };
        _bigPlayed = new TextBlock { FontSize = 14, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center };
        _bigPlayed.SetResourceReference(TextBlock.ForegroundProperty, "SubtleBrush");
        Loc.SetKeep(_bigPlayed, true); // already in the chosen language
        _bigPlayLine = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 1, 0, 0) };
        _bigPlayLine.Children.Add(_bigGlyph);
        _bigPlayLine.Children.Add(_bigPlayed);
        _bigCaption = new StackPanel { IsHitTestVisible = false, Visibility = Visibility.Collapsed, RenderTransform = _bigMove };
        _bigCaption.Children.Add(_bigName);
        _bigCaption.Children.Add(_bigPlayLine);
        // Over the covers and under the buttons, so pages and questions still open on top of it.
        RootGrid.Children.Insert(Math.Max(0, RootGrid.Children.IndexOf(ButtonRow)), _bigCaption);
        GameList.AddHandler(ScrollViewer.ScrollChangedEvent, new ScrollChangedEventHandler((_, _) => PlaceBigCaption()));
        RootGrid.SizeChanged += (_, _) => PlaceBigCaption();
    }

    private void HideBigCaption()
    {
        _bigTurn++;
        if (_bigCaption != null) _bigCaption.Visibility = Visibility.Collapsed;
    }

    /// <summary>The caption's words for the highlighted game, then its place.</summary>
    private void SyncBigCaption()
    {
        if (_uiApplied != "bigpicture") { HideBigCaption(); return; }
        EnsureBigCaption();
        int turn = ++_bigTurn;
        // "Game library" and the like have their name on the tile already.
        if (_view.Count == 0 || GameList.SelectedItem is not Game { OpensPage: false } item)
        {
            _bigCaption!.Visibility = Visibility.Collapsed;
            return;
        }
        var game = item.Actual;
        Pin(_bigCaption!, 0, 0, HorizontalAlignment.Left, VerticalAlignment.Bottom, 0, BigButtons + BigCaptionGap);
        _bigName!.Text = game.Name;
        _bigGlyph!.Text = game.IsInstalled ? "\uE768" : "\uE896";
        if (game.IsInstalled) _bigGlyph.Foreground = BigGreen;
        else _bigGlyph.SetResourceReference(TextBlock.ForegroundProperty, "SubtleBrush");
        double seconds = 0;
        try { seconds = Playtime.TotalSeconds(game.Key); } catch (Exception) { }
        ShowBigPlaytime(game, seconds, known: !game.IsSteam);
        _bigCaption!.Visibility = Visibility.Visible;
        PlaceBigCaption();
        // Once more when the row is laid out: right after the list changes, the new cover has no place yet.
        Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(PlaceBigCaption));
        if (game.IsSteam) _ = AddSteamPlaytimeAsync(game, seconds, turn);
    }

    private static readonly SolidColorBrush BigGreen = MakeBigGreen();

    private static SolidColorBrush MakeBigGreen()
    {
        var b = new SolidColorBrush(Color.FromRgb(0x5F, 0xC9, 0x3C));
        b.Freeze();
        return b;
    }

    /// <summary>Steam's own count covers play outside SquareDeck; its file is read away from the screen's thread.</summary>
    private async Task AddSteamPlaytimeAsync(Game game, double seconds, int turn)
    {
        int minutes = 0;
        try { minutes = await Task.Run(() => SteamLibrary.GetPlaytimeMinutes(game.AppId) ?? 0); } catch (Exception) { }
        if (turn == _bigTurn) ShowBigPlaytime(game, Math.Max(seconds, minutes * 60.0), known: true);
    }

    /// <param name="known">False while Steam's count is still being read: "no playtime yet" waits for it.</param>
    private void ShowBigPlaytime(Game game, double seconds, bool known)
    {
        double minutes = Math.Floor(seconds / 60);
        _bigPlayed!.Text = minutes >= 60 ? Loc.F("{0} HRS", (Math.Floor(minutes / 6) / 10).ToString("#,0.#"))
            : minutes >= 1 ? Loc.F("{0} MIN", minutes.ToString("0"))
            : known ? Loc.F("NO PLAYTIME YET") : "";
        // Hidden, not collapsed: the name stays at the same height. Apps only show a time once there is one.
        _bigPlayLine!.Visibility = game.IsGame || minutes >= 1 ? Visibility.Visible : Visibility.Hidden;
    }

    /// <summary>Lines the caption up with the highlighted cover's left edge, wherever the row has glided to.</summary>
    private void PlaceBigCaption()
    {
        if (_bigCaption is not { Visibility: Visibility.Visible } || _uiApplied != "bigpicture") return;
        if (GameList.SelectedItem is not Game item || GameList.ItemContainerGenerator.ContainerFromItem(item) is not FrameworkElement tile ||
            VisualTreeHelper.GetParent(tile) is not UIElement row || !tile.IsArrangeValid || !RootGrid.IsAncestorOf(row)) return;
        double k = (GameList.LayoutTransform as ScaleTransform)?.ScaleX ?? 1;
        double grow = BigGrow();
        double inner = GameList.TryFindResource("TileInnerMargin") is Thickness t ? t.Left : 8;
        // The tile's place in the row, not where its highlight animation has it this moment, so the words don't shake.
        double slot = LayoutInformation.GetLayoutSlot(tile).X;
        double x = row.TranslatePoint(new Point(slot, 0), RootGrid).X;
        double from = item.TileWidth * BigGrowFrom(grow).X;
        x += (from + (inner - from) * grow) * k;
        x = Math.Max(16, Math.Round(x));
        const double Longest = 620, Edge = 24;
        _bigName!.MaxWidth = Longest;
        _bigCaption.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        double need = Math.Ceiling(_bigCaption.DesiredSize.Width);
        // No room for the whole name to the right of here (a cover near the screen's edge): it ends where the cover ends
        // and runs out to the left instead, so it isn't cut short.
        bool leftward = x + need > RootGrid.ActualWidth - Edge;
        if (leftward)
        {
            double right = Math.Min(RootGrid.ActualWidth - Edge, x + (item.TileWidth - inner * 2) * grow * k);
            x = Math.Max(16, Math.Round(right - need));
        }
        _bigName.HorizontalAlignment = _bigPlayLine!.HorizontalAlignment = leftward ? HorizontalAlignment.Right : HorizontalAlignment.Left;
        _bigMove.X = x;
    }
}
