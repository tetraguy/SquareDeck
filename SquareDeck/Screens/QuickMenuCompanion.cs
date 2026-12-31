using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using SquareDeck.Services;

namespace SquareDeck.Screens;

/// <summary>
/// The companion beside the in-game menu while you play (when it's on in Settings): it hops in next to the menu, waves,
/// says something about the game, the battery or the time, and carries on by itself: blinking, looking at the menu and at
/// the game, dancing to music, dozing while the game is paused. A tap gets a reaction. It never takes the highlight, and
/// it's only alive while the menu is open.
/// </summary>
public sealed class QuickMenuCompanion : Grid
{
    /// <summary>What it knows about the moment, from the menu.</summary>
    public readonly record struct Moment(string Game, int? Minutes, int? Battery, bool Plugged, bool Paused, bool Music, int? Hour);

    private const double Cell = 8; // 96 x 96
    private readonly Canvas _sprite = new() { Width = 12 * Cell, Height = 12 * Cell, RenderTransformOrigin = new Point(0.5, 1) };
    private readonly TranslateTransform _move = new();
    private readonly ScaleTransform _squash = new(1, 1);
    private readonly RotateTransform _turn = new();
    private readonly TextBlock _words = new() { FontSize = 15, FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap, MaxWidth = 230 };
    private readonly Border _bubble;
    private readonly DispatcherTimer _frames = new() { Interval = TimeSpan.FromMilliseconds(140) };
    private readonly Random _random = new();

    private Moment _now;
    private bool _menuOnRight, _open;
    private string _drawn = "", _act = "", _said = "";
    private DateTime _actUntil, _bubbleUntil, _nextAct;
    private int _tick;

    public QuickMenuCompanion()
    {
        Background = Brushes.Transparent;
        Cursor = Cursors.Hand;
        Visibility = Visibility.Collapsed;
        VerticalAlignment = VerticalAlignment.Bottom;
        _sprite.RenderTransform = new TransformGroup { Children = { _squash, _turn, _move } };
        _bubble = new Border
        {
            Child = _words, CornerRadius = new CornerRadius(16), Padding = new Thickness(15, 9, 15, 11), Margin = new Thickness(0, 0, 0, 14),
            BorderThickness = new Thickness(1), Opacity = 0, HorizontalAlignment = HorizontalAlignment.Left
        };
        var stack = new StackPanel();
        stack.Children.Add(_bubble);
        stack.Children.Add(_sprite);
        Children.Add(stack);
        _frames.Tick += (_, _) => Frame();
        MouseLeftButtonUp += (_, e) => { e.Handled = true; Poke(); };
    }

    /// <summary>The menu opened: it arrives at the menu's side, over the game.</summary>
    public void Arrive(Moment moment, double panelWidth, bool menuOnRight, Color card, Color line, Color text)
    {
        if (!Labs.On("companion")) { Visibility = Visibility.Collapsed; return; }
        _open = true;
        _now = moment;
        _menuOnRight = menuOnRight;
        _bubble.Background = new SolidColorBrush(Color.FromArgb(0xF2, card.R, card.G, card.B));
        _bubble.BorderBrush = new SolidColorBrush(line);
        _words.Foreground = new SolidColorBrush(text);
        HorizontalAlignment = menuOnRight ? HorizontalAlignment.Right : HorizontalAlignment.Left;
        Margin = menuOnRight ? new Thickness(0, 0, panelWidth + 26, 26) : new Thickness(panelWidth + 26, 0, 0, 26);
        _bubble.HorizontalAlignment = _sprite.HorizontalAlignment = menuOnRight ? HorizontalAlignment.Right : HorizontalAlignment.Left;
        Visibility = Visibility.Visible;
        _drawn = "";
        _tick = 0;
        _said = "";
        _nextAct = DateTime.UtcNow.AddSeconds(9 + _random.Next(6));
        Do("wave", 2.4);
        Frame();
        if (Theme.ReduceMotion) { BeginAnimation(OpacityProperty, null); Opacity = 1; _move.X = _move.Y = 0; }
        else
        {
            // Two hops out from behind the menu, once it has slid in.
            var wait = TimeSpan.FromMilliseconds(260);
            BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(140)) { BeginTime = wait, FillBehavior = FillBehavior.HoldEnd });
            Opacity = 0;
            _move.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(menuOnRight ? 120 : -120, 0, TimeSpan.FromMilliseconds(620)) { BeginTime = wait, EasingFunction = new SineEase { EasingMode = EasingMode.EaseOut } });
            Hop(2, 26, 310, wait);
        }
        Say(Hello(), 5.5);
        _frames.Start();
    }

    /// <summary>The menu is closing.</summary>
    public void Leave()
    {
        _open = false;
        _frames.Stop();
        _bubble.BeginAnimation(OpacityProperty, null);
        _bubble.Opacity = 0;
        if (Theme.ReduceMotion || Visibility != Visibility.Visible) { Visibility = Visibility.Collapsed; return; }
        var away = new DoubleAnimation(0, TimeSpan.FromMilliseconds(160));
        away.Completed += (_, _) => { if (!_open) Visibility = Visibility.Collapsed; };
        BeginAnimation(OpacityProperty, away);
    }

    /// <summary>The menu read the state again (every second).</summary>
    public void Refresh(Moment moment)
    {
        if (!_open) return;
        var before = _now;
        _now = moment;
        if (moment.Paused && !before.Paused) Say("Paused. I'll keep your spot.", 3.5);
        else if (!moment.Paused && before.Paused) { Say("And we're back!", 2.5); Do("cheer", 1.6); Hop(1, 18, 300); }
        else if (moment.Plugged && !before.Plugged) { Say("Mmm, power!", 2.5); Do("love", 1.8); }
        else if (moment.Battery is <= 15 && before.Battery is > 15 && !moment.Plugged) Say(Loc.F("{0}% left. Charger?", moment.Battery.Value), 4);
    }

    /// <summary>Another tab: a look over at it.</summary>
    public void Notice()
    {
        if (!_open || _act.Length > 0) return;
        Hop(1, 10, 220);
    }

    private void Poke()
    {
        string[] acts = { "love", "cheer", "spin", "wave" };
        string act = acts[_random.Next(acts.Length)];
        Do(act == "spin" ? "cheer" : act, 2);
        try { CompanionSounds.Pet(CompanionArt.SpeciesId); } catch (Exception) { }
        if (act == "spin" && !Theme.ReduceMotion)
            _turn.BeginAnimation(RotateTransform.AngleProperty, new DoubleAnimation(0, 360, TimeSpan.FromMilliseconds(650)) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseInOut }, FillBehavior = FillBehavior.Stop });
        Hop(1, 24, 340);
        Say(new[] { "Hehe!", "Go get them!", "That tickles.", "We make a good team.", "One more level?" }[_random.Next(5)], 2.6);
    }

    // ---------------------------------------------------------------- what it says

    private string Hello()
    {
        if (_now.Battery is <= 15 && !_now.Plugged) return Loc.F("{0}% left. Charger?", _now.Battery.Value);
        if (_now.Minutes is >= 120 && _random.Next(2) == 0) return Loc.F("{0} hours in! Time for a stretch?", _now.Minutes.Value / 60);
        if (_now.Hour is >= 0 and < 5) return "It's late... one more level?";
        var lines = new List<string> { "Need a hand?", "Taking a breather?", "You're doing great!", "I'll wait right here." };
        if (_now.Game.Length is > 0 and < 32) lines.Add(Loc.F("How's {0} going?", _now.Game));
        if (_now.Minutes is >= 5 and < 120) lines.Add(Loc.F("{0} minutes already!", _now.Minutes.Value));
        if (_now.Music) lines.Add("Ooh, I like this song.");
        return lines[_random.Next(lines.Count)];
    }

    private void Say(string text, double seconds)
    {
        text = Loc.T(text);
        _bubbleUntil = DateTime.UtcNow.AddSeconds(seconds);
        if (text == _said && _bubble.Opacity > 0) return;
        _said = text;
        _words.Text = text;
        Show(_bubble, 1);
    }

    private static void Show(UIElement what, double to)
    {
        if (Theme.ReduceMotion) { what.BeginAnimation(OpacityProperty, null); what.Opacity = to; }
        else what.BeginAnimation(OpacityProperty, new DoubleAnimation(to, TimeSpan.FromMilliseconds(180)));
    }

    // ---------------------------------------------------------------- moving

    private void Do(string act, double seconds)
    {
        _act = act;
        _actUntil = DateTime.UtcNow.AddSeconds(seconds);
    }

    private void Hop(int times, double high, double ms, TimeSpan wait = default)
    {
        if (Theme.ReduceMotion) return;
        var path = new DoubleAnimationUsingKeyFrames { BeginTime = wait, FillBehavior = FillBehavior.Stop };
        for (int i = 0; i < times; i++)
        {
            path.KeyFrames.Add(new EasingDoubleKeyFrame(-high / (i + 1), KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(ms * (i + 0.5)))) { EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseOut } });
            path.KeyFrames.Add(new EasingDoubleKeyFrame(0, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(ms * (i + 1)))) { EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseIn } });
        }
        _move.BeginAnimation(TranslateTransform.YProperty, path);
        _squash.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(0.86, 1, TimeSpan.FromMilliseconds(200)) { BeginTime = wait + TimeSpan.FromMilliseconds(ms * times), FillBehavior = FillBehavior.Stop });
    }

    private void Frame()
    {
        _tick++;
        var now = DateTime.UtcNow;
        if (_act.Length > 0 && now > _actUntil) _act = "";
        if (_bubbleUntil != default && now > _bubbleUntil) { _bubbleUntil = default; Show(_bubble, 0); }

        // Something of its own now and then.
        if (_act.Length == 0 && !_now.Paused && now > _nextAct)
        {
            _nextAct = now.AddSeconds(8 + _random.Next(9));
            switch (_random.Next(4))
            {
                case 0: Hop(2, 14, 260); break;
                case 1: Do("wave", 1.8); break;
                case 2: Do("cheer", 1.4); Hop(1, 16, 300); break;
                default: Do("look", 2.2); break;
            }
        }

        string mood = _act switch
        {
            "cheer" => "cheer", "love" => "love",
            _ => _now.Paused ? "sleepy" : _now.Battery is <= 10 && !_now.Plugged ? "worried" : _now.Music ? "dance" : "happy"
        };
        int towardMenu = _menuOnRight ? 1 : -1;
        int look = _act == "look" ? -towardMenu : _tick / 24 % 3 == 2 ? 0 : towardMenu; // mostly at the menu, sometimes at you, sometimes at the game
        bool blink = _tick % 26 == 0, wave = _act == "wave" && _tick / 2 % 2 == 0;
        if (_now.Music && _act.Length == 0 && !_now.Paused && !Theme.ReduceMotion) _turn.Angle = _tick / 3 % 2 == 0 ? -5 : 5;
        else _turn.Angle = 0;

        string looks = $"{mood}|{blink}|{look}|{wave}|{CompanionArt.SpeciesId}|{CompanionArt.ColorHex}|{Labs.Outfit}|{CompanionArt.Accessory}";
        if (looks == _drawn) return;
        _drawn = looks;
        CompanionArt.Draw(_sprite, CompanionArt.SpeciesId, CompanionArt.ColorHex, mood, blink, Labs.Outfit, look, wave, Cell);
    }
}
