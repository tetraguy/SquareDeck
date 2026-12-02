using System.Windows.Controls.Primitives;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using SquareDeck.Services;

namespace SquareDeck.Screens;

/// <summary>
/// 9.2.6: the game details page's "Your play time" section (how long, when, this week, sessions and the last eight
/// weeks), and opening the page straight at a section, which the Options menu's Your play time and Achievements use.
/// </summary>
public sealed partial class DetailsScreen
{
    internal const string PlaytimeTitle = "Your play time";
    private readonly StackPanel _playtime = new();

    /// <summary>The section to go to once the page is up ("Your play time", "Achievements"). Null: the top.</summary>
    public string? JumpTo { get; init; }

    private void BuildPlaytime()
    {
        _playtime.Children.Clear();
        if (!_game.IsGame) return;
        var store = Host.Playtime;
        string key = _game.Key;
        double ownSeconds = store.TotalSeconds(key);
        double steamMinutes = _game.IsSteam ? SteamLibrary.GetPlaytimeMinutes(_game.AppId) ?? 0 : 0;
        double totalSeconds = Math.Max(ownSeconds, steamMinutes * 60);
        var sessions = store.Sessions.Where(x => x.Key == key).ToList();
        var last = _game.LastPlayed ?? (_game.RecentAt.Year > 2000 ? _game.RecentAt : (DateTime?)null);
        if (last == null && sessions.Count > 0) last = sessions.Max(x => x.Start);

        var stack = new StackPanel();
        if (totalSeconds < 60 && sessions.Count == 0)
        {
            stack.Children.Add(Line("You haven't played it yet", 18, "FgBrush", bold: true));
            var hint = Line("Your time, sessions and weeks show up here once you play it from SquareDeck.", 14, wrap: true);
            hint.Margin = new Thickness(0, 6, 0, 0);
            stack.Children.Add(hint);
        }
        else
        {
            var facts = new WrapPanel();
            void Fact(string value, string label)
            {
                var cell = new StackPanel { Margin = new Thickness(0, 0, 40, 8), MinWidth = 110 };
                cell.Children.Add(Line(value, 26, "FgBrush", bold: true));
                cell.Children.Add(Line(label, 13));
                facts.Children.Add(cell);
            }
            Fact(Hours(totalSeconds), "Time played");
            if (last is DateTime played) Fact(Ui.Ago(played), "Last played");
            var today = DateTime.Today;
            var week = PlaytimeStore.WeekStart(today);
            double thisWeek = Enumerable.Range(0, 7).Sum(i => store.SecondsOn(key, week.AddDays(i)));
            Fact(thisWeek >= 60 ? Hours(thisWeek) : "None", "This week");
            if (sessions.Count > 0)
            {
                Fact(sessions.Count.ToString(), sessions.Count == 1 ? "Session" : "Sessions");
                Fact(Hours(sessions.Max(x => x.Seconds)), "Longest session");
            }
            stack.Children.Add(facts);

            // The last eight weeks, oldest on the left.
            var weeks = Enumerable.Range(0, 8).Select(w =>
            {
                var start = week.AddDays(-7 * (7 - w));
                return (Start: start, Seconds: Enumerable.Range(0, 7).Sum(i => store.SecondsOn(key, start.AddDays(i))));
            }).ToList();
            double most = weeks.Max(w => w.Seconds);
            if (most >= 60)
            {
                var chart = new UniformGrid { Rows = 1, Columns = weeks.Count, Margin = new Thickness(0, 14, 0, 0) };
                foreach (var (start, seconds) in weeks)
                {
                    var column = new StackPanel { Margin = new Thickness(4, 0, 4, 0) };
                    var room = new Grid { Height = 72 };
                    var bar = new Border
                    {
                        Height = seconds < 60 ? 3 : Math.Max(6, 72 * seconds / most), VerticalAlignment = VerticalAlignment.Bottom,
                        CornerRadius = new CornerRadius(4), Opacity = seconds < 60 ? 0.35 : 1
                    };
                    bar.SetResourceReference(Border.BackgroundProperty, seconds < 60 ? "CircleBrush" : "AccentBrush");
                    room.Children.Add(bar);
                    column.Children.Add(room);
                    var label = Line(start == week ? "This week" : start.ToString("MMM d"), 12);
                    label.HorizontalAlignment = HorizontalAlignment.Center;
                    label.Margin = new Thickness(0, 6, 0, 0);
                    column.Children.Add(label);
                    column.ToolTip = PlaytimeStore.Format(seconds);
                    chart.Children.Add(column);
                }
                stack.Children.Add(chart);
            }
            if (_game.IsSteam && steamMinutes * 60 > ownSeconds + 60)
            {
                var note = Line("Time played is Steam's total. Weeks and sessions count play started from SquareDeck.", 13, wrap: true);
                note.Margin = new Thickness(0, 12, 0, 0);
                stack.Children.Add(note);
            }
        }
        _playtime.Children.Add(SectionTitle(PlaytimeTitle));
        var card = Card(stack, new Thickness(22, 18, 22, 18));
        var button = CardButton(card, "playtime", () => Host.Push(new PlaytimeScreen()));
        button.HorizontalAlignment = HorizontalAlignment.Stretch;
        _playtime.Children.Add(button);
    }

    private static string Hours(double seconds) =>
        seconds < 3600 ? $"{Math.Max(1, seconds / 60):0} min" : $"{seconds / 3600:0.#} h";

    private readonly StackPanel _achSection = new();
    private string? _anchorName;
    private DateTime _anchorUntil;
    private bool _anchorHooked;

    /// <summary>
    /// Opened at Achievements: the heading and a "Loading" line are on the page from the start, so it opens right there,
    /// and the achievements fill in under the heading when they arrive.
    /// </summary>
    private void AddAchievementsStandIn()
    {
        if (JumpTo != "Achievements" || !_game.IsSteam || _achSection.Children.Count > 0) return;
        if (_s2)
        {
            var bar = new Grid { Tag = "s2header" };
            bar.Children.Add(Switch2Settings.Header("Achievements"));
            _achSection.Children.Add(bar);
        }
        else
        {
            var title = Ui.Text("Achievements", 22, "FgBrush", bold: true);
            title.Margin = new Thickness(2, 30, 0, 12);
            _achSection.Children.Add(title);
        }
        var loading = Line("Loading your achievements\u2026", 15);
        loading.Margin = new Thickness(2, 0, 0, 12);
        _achSection.Children.Add(loading);
        // Room under it, so the heading can sit at the top of the screen while the page is still short.
        _achSection.Children.Add(new Border { Height = 520 });
    }

    /// <summary>Goes to <see cref="JumpTo"/> as soon as the page is laid out (tried again briefly if it isn't yet).</summary>
    private void StartJump() { if (!string.IsNullOrEmpty(JumpTo)) StartJump(JumpTo); }

    /// <summary>From the Options menu opened on this page: there now, or as soon as that section has loaded.</summary>
    internal void ShowSection(string name) { if (!GoToSection(name)) StartJump(name); }

    private void StartJump(string name)
    {
        int tries = 0;
        var timer = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(60) };
        timer.Tick += (_, _) =>
        {
            if (++tries > 160 || GoToSection(name)) timer.Stop(); // up to about ten seconds
        };
        Unloaded += (_, _) => timer.Stop();
        Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Loaded, new Action(() =>
        {
            if (!GoToSection(name)) timer.Start();
        }));
    }

    /// <summary>Scrolls to the section with this heading and puts the highlight on its first item. False if it isn't there yet.</summary>
    internal bool GoToSection(string name)
    {
        try
        {
            if (FindHeading(name) is not { } head) return false;
            _scroll.ScrollToVerticalOffset(Math.Max(0, TopOf(head) - 10));
            Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Background, new Action(() => FirstFocusableAfter(head)?.Focus()));
            // The page keeps filling in above (screenshots, the description, news): hold the section in place for a few
            // seconds, until you move.
            _anchorName = name;
            _anchorUntil = DateTime.UtcNow.AddSeconds(8);
            if (!_anchorHooked)
            {
                _anchorHooked = true;
                _page.SizeChanged += (_, _) => KeepAnchor();
                PreviewMouseWheel += (_, _) => StopAnchor();
                PreviewMouseDown += (_, _) => StopAnchor();
                PreviewTouchDown += (_, _) => StopAnchor();
                PreviewKeyDown += (_, _) => StopAnchor();
            }
            return true;
        }
        catch (Exception) { return false; }
    }

    private void StopAnchor() => _anchorName = null;

    private void KeepAnchor()
    {
        if (_anchorName == null) return;
        if (DateTime.UtcNow > _anchorUntil) { _anchorName = null; return; }
        try
        {
            if (FindHeading(_anchorName) is not { } head) return;
            double to = Math.Max(0, TopOf(head) - 10);
            if (Math.Abs(_scroll.VerticalOffset - to) > 1) _scroll.ScrollToVerticalOffset(to);
        }
        catch (Exception) { }
    }

    private double TopOf(FrameworkElement head) => head.TransformToAncestor(_page).Transform(new Point(0, 0)).Y;

    /// <summary>The section heading with this name (the whole bar on Switch 2 pages), when it's on the page.</summary>
    private FrameworkElement? FindHeading(string name)
    {
        var heading = AllText(_page).FirstOrDefault(t => t.FontSize >= 18 && t.Text == name && _page.IsAncestorOf(t) && t.IsVisible);
        if (heading == null) return null;
        for (DependencyObject? p = heading; p != null && p != _page; p = LogicalTreeHelper.GetParent(p))
            if (p is FrameworkElement { Tag: "s2header" } bar) return bar;
        return heading;
    }
}
