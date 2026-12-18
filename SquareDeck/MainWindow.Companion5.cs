using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using SquareDeck.Screens;
using SquareDeck.Services;

namespace SquareDeck;

/// <summary>
/// Fourteen more things the companion does on its own around the launcher: lifting weights, bowling, an umbrella in a
/// shower, keeping a ball up, a sandcastle, growing a flower, playing detective, a slice of pizza, a hula hoop, limbo,
/// a trumpet fanfare, archery, digging up treasure and a yoga stretch. Each has its own moves, props,
/// sounds and three things to say. They join the acts in MainWindow.Companion2 to 4 (same props and timing helpers).
/// </summary>
public partial class MainWindow
{
    private static double? CompanionFiveSeconds(string action) => action switch
    {
        "weights" => 3.4, "bowling" => 3.2, "umbrella" => 3.8, "keepieuppie" => 3.2, "sandcastle" => 3.9, "sprout" => 4, "detective" => 3.6,
        "pizza" => 3, "hula" => 3.2, "limbo" => 3.6, "trumpet" => 3.4, "archery" => 3.1, "treasure" => 4, "yoga" => 4,
        _ => null,
    };

    private static string? CompanionFiveMood(string? action) => action switch
    {
        "weights" or "limbo" => "worried",
        "bowling" or "treasure" or "keepieuppie" or "archery" => "cheer",
        "hula" or "trumpet" => "dance",
        "umbrella" or "sprout" or "detective" or "pizza" or "sandcastle" => "happy",
        "yoga" => "sleepy",
        _ => null,
    };

    private static string Pick(params string[] lines) => lines[Random.Shared.Next(lines.Length)];

    private static string? CompanionFiveSay(string action) => action switch
    {
        "weights" => Pick("One… two… that's enough.", "Leg day. Every day. I have no legs.", "Gotta stay in shape for all this standing around."),
        "bowling" => Pick("Strike! Did you see that?", "Stand back, professional at work.", "Ten pins, zero mercy."),
        "umbrella" => Pick("Forecast: cloudy with a chance of games.", "I knew I'd need this.", "Drip, drop. Cozy in here."),
        "keepieuppie" => Pick("Seven… eight… nine… don't distract me!", "Goooal! In my head, anyway.", "Keepie-uppie world record attempt."),
        "sandcastle" => Pick("My masterpiece! …Oh. The tide.", "A castle fit for a pixel king.", "Every castle needs a flag."),
        "sprout" => Pick("Grow, little one, grow!", "A bit of water, a bit of love.", "I'm cultivating a pixel garden."),
        "detective" => Pick("The case of the missing save file…", "Hmm. Footprints. Mine, probably.", "Elementary, my dear player."),
        "pizza" => Pick("Snack break! Nom nom.", "Extra cheese, zero regrets.", "I'd share, but it's already gone."),
        "hula" => Pick("Round and round and round!", "Look at these hips! I have hips?", "Hoop champion of the home screen."),
        "limbo" => Pick("How low can I go?", "My back… totally fine. Totally.", "Limbo champion, three years running."),
        "trumpet" => Pick("Ta-ta-ta-taaa!", "Your games, announced with style.", "I only know one song. It's a banger."),
        "archery" => Pick("Bullseye!", "Steady… steady… thwip!", "I never miss. Don't check the other targets."),
        "treasure" => Pick("X marks the spot!", "Shiny! Finders keepers.", "I knew something was buried under this tile."),
        "yoga" => Pick("Breathe in… breathe out…", "And hold. Hold. Okay that's long enough.", "Inner peace: loading."),
        _ => null,
    };

    /// <summary>The moves and props for these acts.</summary>
    private void CompanionFiveAnimate(string action)
    {
        if (_companionSprite == null) return;
        var sine = new SineEase { EasingMode = EasingMode.EaseInOut };
        switch (action)
        {
            case "weights":
            {
                // A barbell over its head: three shaky lifts, a squash on each, then it drops it with a thud.
                var bar = Prop("\u25CF\u2501\u2501\u25CF", "#8A94A6", 20, 18, 6, 3.1);
                bar?.BeginAnimation(Canvas.TopProperty, Keys((0, 30), (0.5, -12), (0.9, 24), (1.4, -14), (1.8, 24), (2.4, -18), (2.8, -18), (3.05, 80)));
                _companionScale.BeginAnimation(ScaleTransform.ScaleYProperty, Keys((0, 1), (0.5, 1.1), (0.9, 0.9), (1.4, 1.1), (1.8, 0.9), (2.4, 1.14), (2.8, 1.14), (3.1, 1)));
                _companionTurn.BeginAnimation(RotateTransform.AngleProperty, Keys((2.3, 0), (2.45, -4), (2.6, 4), (2.75, -4), (2.9, 0)));
                Later(1.6, () => Prop("\uD83D\uDCA7", "#7FB8FF", 13, 78, 12, 1, emoji: true));
                CompanionSounds.Effect("slide", 300);
                CompanionSounds.Effect("thud", 3050);
                break;
            }
            case "umbrella":
            {
                // A shower passes over: the umbrella goes up, drops fall around it, and it's shaken dry afterwards.
                var brolly = Prop("\u2602", "#FF6B8B", 40, 22, -34, 3.6);
                brolly?.BeginAnimation(Canvas.TopProperty, Keys((0, 10), (0.35, -34)));
                for (int i = 0; i < 9; i++)
                {
                    int n = i;
                    Later(0.4 + n * 0.3, () =>
                    {
                        double x = n % 2 == 0 ? -14 - Random.Shared.Next(24) : 92 + Random.Shared.Next(24);
                        var drop = Prop("\u2758", "#7FB8FF", 12, x, -30, 0.8);
                        drop?.BeginAnimation(Canvas.TopProperty, new DoubleAnimation(-30, 100, TimeSpan.FromSeconds(0.7)) { EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseIn } });
                    });
                }
                if (brolly != null)
                {
                    var shake = new RotateTransform();
                    brolly.RenderTransform = shake;
                    shake.BeginAnimation(RotateTransform.AngleProperty, Keys((3.0, 0), (3.1, -18), (3.2, 18), (3.3, -18), (3.4, 0)));
                }
                _companionScale.BeginAnimation(ScaleTransform.ScaleYProperty, Keys((0, 1), (0.3, 0.94), (3.0, 0.94), (3.3, 1)));
                break;
            }
            case "keepieuppie":
            {
                // Keepie-uppie: the ball goes up off its head four times, each a little higher, then it heads it away.
                var ball = Prop("\u26BD", "#FFFFFF", 22, 36, -8, 3.1, emoji: true);
                ball?.BeginAnimation(Canvas.TopProperty, Keys((0, -8), (0.3, -60), (0.6, -8), (0.95, -80), (1.3, -8), (1.7, -100), (2.1, -8), (2.5, -70), (3.0, -160)));
                ball?.BeginAnimation(Canvas.LeftProperty, Keys((2.1, 36), (3.0, -160)));
                _companionMove.BeginAnimation(TranslateTransform.YProperty, Keys((0.5, 0), (0.6, -8), (0.75, 0), (1.2, 0), (1.3, -8), (1.45, 0), (2.0, 0), (2.1, -12), (2.3, 0)));
                foreach (int ms in new[] { 600, 1300, 2100 }) CompanionSounds.Effect("pop", ms);
                _companionLook = -1; _companionLookUntil = DateTime.Now.AddSeconds(3);
                break;
            }
            case "sprout":
            {
                // Waters a seedling three times; it grows into a flower, and it jumps for joy.
                var can = Prop("\uD83D\uDEBF", "#8FD0FF", 22, 40, 20, 2.3, emoji: true);
                if (can != null)
                {
                    var pour = new RotateTransform();
                    can.RenderTransform = pour;
                    pour.BeginAnimation(RotateTransform.AngleProperty, Keys((0.2, 0), (0.5, 35), (0.9, 0), (1.1, 35), (1.5, 0), (1.7, 35), (2.1, 0)));
                }
                Prop("\uD83C\uDF31", "#6FD66F", 20, 92, 66, 2.3, emoji: true);
                foreach (double at in new[] { 0.5, 1.1, 1.7 })
                    Later(at, () => Prop("\u2234", "#7FB8FF", 14, 78, 44, 0.45)?.BeginAnimation(Canvas.TopProperty, new DoubleAnimation(44, 66, TimeSpan.FromSeconds(0.4))));
                Later(2.3, () =>
                {
                    var flower = Prop("\uD83C\uDF3B", "#FFD84D", 30, 88, 50, 1.6, emoji: true);
                    if (flower != null)
                    {
                        var grow = new ScaleTransform(0.3, 0.3);
                        flower.RenderTransform = grow;
                        var up = new DoubleAnimation(0.3, 1, TimeSpan.FromSeconds(0.45)) { EasingFunction = new BackEase { Amplitude = 0.7, EasingMode = EasingMode.EaseOut } };
                        grow.BeginAnimation(ScaleTransform.ScaleXProperty, up);
                        grow.BeginAnimation(ScaleTransform.ScaleYProperty, up);
                    }
                    CompanionSounds.Effect("chime");
                });
                _companionMove.BeginAnimation(TranslateTransform.YProperty, Keys((2.6, 0), (2.8, -22), (3.05, 0), (3.25, -14), (3.5, 0)));
                break;
            }
            case "detective":
            {
                // Magnifying glass out: it creeps left, peering, a footprint trail appears, then "!" as it finds something.
                var glass = Prop("\uD83D\uDD0D", "#FFFFFF", 24, 0, 30, 3.4, emoji: true);
                glass?.BeginAnimation(Canvas.LeftProperty, Keys((0, 0), (0.8, -14), (1.6, 6), (2.4, -14), (3.2, 0)));
                glass?.BeginAnimation(Canvas.TopProperty, Keys((0, 30), (0.8, 44), (1.6, 34), (2.4, 48), (3.2, 30)));
                _companionMove.BeginAnimation(TranslateTransform.XProperty, Keys((0, 0), (2.6, -60), (3.5, 0)));
                _companionTurn.BeginAnimation(RotateTransform.AngleProperty, Keys((0, 0), (0.4, -10), (2.6, -10), (2.9, 0)));
                for (int i = 0; i < 4; i++)
                {
                    int n = i;
                    Later(0.5 + n * 0.5, () => Prop("\u2022\u2022", "#AAB4C8", 11, 70 - n * 16, 88, 1.3));
                }
                Later(2.6, () => { Prop("!", "#FFD84D", 26, 40, -22, 0.8); CompanionSounds.Effect("ding"); });
                _companionLook = -1; _companionLookUntil = DateTime.Now.AddSeconds(2.8);
                break;
            }
            case "pizza":
            {
                // Three bites of a slice, the slice shrinking each time, then a happy wiggle.
                var slice = Prop("\uD83C\uDF55", "#FFB347", 28, 62, 26, 2.3, emoji: true);
                if (slice != null)
                {
                    var eaten = new ScaleTransform(1, 1);
                    slice.RenderTransform = eaten;
                    var bites = Keys((0.5, 1), (0.6, 0.72), (1.1, 0.72), (1.2, 0.46), (1.7, 0.46), (1.8, 0.2));
                    eaten.BeginAnimation(ScaleTransform.ScaleXProperty, bites);
                    eaten.BeginAnimation(ScaleTransform.ScaleYProperty, bites);
                    slice.BeginAnimation(Canvas.LeftProperty, Keys((0.4, 62), (0.55, 48), (0.7, 62), (1.0, 62), (1.15, 48), (1.3, 62), (1.6, 62), (1.75, 48), (1.9, 62)));
                }
                foreach (int ms in new[] { 550, 1150, 1750 }) CompanionSounds.Effect("crunch", ms);
                _companionScale.BeginAnimation(ScaleTransform.ScaleXProperty, Keys((0.5, 1), (0.6, 1.06), (0.8, 1), (1.1, 1), (1.2, 1.06), (1.4, 1), (1.7, 1), (1.8, 1.06), (2, 1)));
                _companionTurn.BeginAnimation(RotateTransform.AngleProperty, Keys((2.1, 0), (2.3, -8), (2.5, 8), (2.7, -8), (2.9, 0)));
                Later(2.2, () => Sparkles("\u2665", 3, "#FF6B8B", rise: true));
                break;
            }
            case "hula":
            {
                // A hoop round its middle, swinging side to side as it sways the other way.
                var hoop = Prop("\u25EF", "#FF8AD8", 46, 14, 24, 3.1);
                if (hoop != null)
                {
                    var flat = new ScaleTransform(1.3, 0.34);
                    hoop.RenderTransform = flat;
                    hoop.BeginAnimation(Canvas.LeftProperty, new DoubleAnimation(4, 26, TimeSpan.FromSeconds(0.28)) { AutoReverse = true, RepeatBehavior = new RepeatBehavior(5), EasingFunction = sine });
                    hoop.BeginAnimation(Canvas.TopProperty, Keys((0, 24), (2.8, 24), (3.05, 86)));
                }
                _companionMove.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(6, -6, TimeSpan.FromSeconds(0.28)) { AutoReverse = true, RepeatBehavior = new RepeatBehavior(5), EasingFunction = sine });
                _companionTurn.BeginAnimation(RotateTransform.AngleProperty, new DoubleAnimation(-5, 5, TimeSpan.FromSeconds(0.28)) { AutoReverse = true, RepeatBehavior = new RepeatBehavior(5), EasingFunction = sine });
                CompanionSounds.Effect("whoosh", 200);
                CompanionSounds.Effect("whoosh", 1300);
                break;
            }
            case "bowling":
            {
                // A wind-up, the ball rolls off to the left, the pins scatter, and it punches the air.
                var ball = Prop("\u25CF", "#5A6CFF", 24, 20, 62, 1.9);
                ball?.BeginAnimation(Canvas.LeftProperty, Keys((0, 44), (0.5, 62), (0.75, 20), (1.7, -190)));
                _companionTurn.BeginAnimation(RotateTransform.AngleProperty, Keys((0, 0), (0.5, 12), (0.8, -16), (1.2, 0)));
                _companionMove.BeginAnimation(TranslateTransform.XProperty, Keys((0.5, 0), (0.8, -14), (1.3, 0)));
                var pins = Prop("\uD83C\uDFB3", "#FFFFFF", 26, -210, 52, 2.6, emoji: true);
                if (pins != null)
                {
                    var knock = new RotateTransform();
                    pins.RenderTransform = knock;
                    knock.BeginAnimation(RotateTransform.AngleProperty, Keys((1.7, 0), (1.9, -80)));
                    pins.BeginAnimation(Canvas.LeftProperty, Keys((1.7, -210), (2.2, -250)));
                }
                CompanionSounds.Effect("slide", 750);
                CompanionSounds.Effect("clap", 1700);
                Later(1.75, () => Sparkles("\u2738", 5, "#FFD84D"));
                _companionMove.BeginAnimation(TranslateTransform.YProperty, Keys((1.9, 0), (2.1, -24), (2.4, 0), (2.6, -14), (2.9, 0)));
                _companionLook = -1; _companionLookUntil = DateTime.Now.AddSeconds(2.6);
                break;
            }
            case "sandcastle":
            {
                // Pats a sandcastle into shape, plants a flag, then a wave washes it away and it sighs.
                var castle = Prop("\uD83C\uDFF0", "#E8C98A", 30, 84, 50, 2.9, emoji: true);
                if (castle != null)
                {
                    var build = new ScaleTransform(0.3, 0.3);
                    castle.RenderTransform = build;
                    var grow = Keys((0, 0.3), (0.5, 0.55), (1.0, 0.8), (1.5, 1), (2.6, 1), (2.9, 0.2));
                    build.BeginAnimation(ScaleTransform.ScaleXProperty, grow);
                    build.BeginAnimation(ScaleTransform.ScaleYProperty, grow);
                }
                _companionMove.BeginAnimation(TranslateTransform.YProperty, Keys((0.2, 0), (0.35, 5), (0.5, 0), (0.7, 0), (0.85, 5), (1.0, 0), (1.2, 0), (1.35, 5), (1.5, 0)));
                foreach (int ms in new[] { 350, 850, 1350 }) CompanionSounds.Effect("pop", ms);
                Later(1.6, () => { Prop("\u2691", "#FF5A5A", 16, 96, 26, 1.1); CompanionSounds.Effect("ding"); });
                Later(2.4, () =>
                {
                    var wave = Prop("\uD83C\uDF0A", "#5AC8FA", 34, 150, 54, 1, emoji: true);
                    wave?.BeginAnimation(Canvas.LeftProperty, new DoubleAnimation(150, 60, TimeSpan.FromSeconds(0.8)) { EasingFunction = sine });
                    CompanionSounds.Effect("whoosh");
                });
                _companionScale.BeginAnimation(ScaleTransform.ScaleYProperty, Keys((3.0, 1), (3.3, 0.9), (3.7, 1)));
                break;
            }
            case "limbo":
            {
                // A bar at head height: it leans right back, shuffles under, and springs up on the other side.
                Prop("\u2503\u2501\u2501\u2501\u2501\u2503", "#FFD84D", 20, -64, 26, 3);
                _companionTurn.BeginAnimation(RotateTransform.AngleProperty, Keys((0, 0), (0.5, 38), (2.0, 38), (2.4, 0)));
                _companionScale.BeginAnimation(ScaleTransform.ScaleYProperty, Keys((0, 1), (0.5, 0.72), (2.0, 0.72), (2.4, 1.08), (2.7, 1)));
                _companionMove.BeginAnimation(TranslateTransform.XProperty, Keys((0.5, 0), (0.9, -22), (1.3, -44), (1.7, -66), (2.0, -84), (2.8, -84), (3.4, 0)));
                for (int i = 0; i < 4; i++) CompanionSounds.Effect("slide", 500 + i * 400);
                Later(2.4, () => { Sparkles("\u2605", 4, "#FFD84D"); CompanionSounds.Effect("chime"); });
                _companionLook = -1; _companionLookUntil = DateTime.Now.AddSeconds(2.8);
                break;
            }
            case "trumpet":
            {
                // A fanfare: three toots, each puffing it up and sending out a note, then a bow.
                var horn = Prop("\uD83C\uDFBA", "#FFD84D", 26, -6, 26, 2.6, emoji: true);
                horn?.BeginAnimation(Canvas.TopProperty, Keys((0, 40), (0.3, 26), (2.3, 26), (2.6, 44)));
                foreach (double at in new[] { 0.5, 1.1, 1.7 })
                    Later(at, () =>
                    {
                        var note = Prop(Random.Shared.Next(2) == 0 ? "\u266A" : "\u266B", "#FFD84D", 20, -26, 14, 0.9);
                        note?.BeginAnimation(Canvas.LeftProperty, new DoubleAnimation(-26, -90, TimeSpan.FromSeconds(0.8)));
                        note?.BeginAnimation(Canvas.TopProperty, new DoubleAnimation(14, -30, TimeSpan.FromSeconds(0.8)) { EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseOut } });
                        CompanionSounds.Effect("whistle");
                    });
                _companionScale.BeginAnimation(ScaleTransform.ScaleXProperty, Keys((0.5, 1), (0.6, 1.1), (0.9, 1), (1.1, 1), (1.2, 1.1), (1.5, 1), (1.7, 1), (1.8, 1.12), (2.2, 1)));
                _companionTurn.BeginAnimation(RotateTransform.AngleProperty, Keys((2.6, 0), (2.9, -22), (3.2, 0)));
                _companionLook = -1; _companionLookUntil = DateTime.Now.AddSeconds(2.6);
                break;
            }
            case "archery":
            {
                // Draws the bow, lets fly, and the arrow thuds into a target far to the left: bullseye.
                Prop("\uD83C\uDFAF", "#FFFFFF", 28, -220, 30, 3.2, emoji: true);
                var bow = Prop("\uD83C\uDFF9", "#C8A060", 26, 0, 26, 1.5, emoji: true);
                _companionTurn.BeginAnimation(RotateTransform.AngleProperty, Keys((0, 0), (0.6, 8), (1.2, 8), (1.35, -6), (1.7, 0)));
                _companionScale.BeginAnimation(ScaleTransform.ScaleXProperty, Keys((0, 1), (0.6, 0.93), (1.2, 0.93), (1.35, 1.05), (1.6, 1)));
                Later(1.25, () =>
                {
                    var arrow = Prop("\u2190", "#FFFFFF", 22, -8, 30, 0.9);
                    arrow?.BeginAnimation(Canvas.LeftProperty, new DoubleAnimation(-8, -196, TimeSpan.FromSeconds(0.4)) { EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseIn } });
                    CompanionSounds.Effect("whoosh");
                    CompanionSounds.Effect("thud", 400);
                });
                Later(1.7, () => Sparkles("\u2726", 5, "#FFD84D"));
                _companionMove.BeginAnimation(TranslateTransform.YProperty, Keys((1.8, 0), (2.0, -22), (2.3, 0), (2.5, -12), (2.8, 0)));
                _companionLook = -1; _companionLookUntil = DateTime.Now.AddSeconds(2.6);
                break;
            }
            case "treasure":
            {
                // Digs three times, dirt flying; a chest comes up, opens to a gem, and it cheers.
                var spade = Prop("\u26CF", "#C8A060", 24, 66, 44, 1.9, emoji: true);
                if (spade != null)
                {
                    var dig = new RotateTransform();
                    spade.RenderTransform = dig;
                    dig.BeginAnimation(RotateTransform.AngleProperty, Keys((0, 0), (0.25, 40), (0.5, 0), (0.75, 40), (1.0, 0), (1.25, 40), (1.5, 0)));
                }
                foreach (double at in new[] { 0.25, 0.75, 1.25 })
                    Later(at, () => { Sparkles("\u2234", 3, "#A0825A"); CompanionSounds.Effect("crunch"); });
                Later(1.9, () =>
                {
                    var chest = Prop("\uD83E\uDDF0", "#C8A060", 26, 86, 62, 2, emoji: true);
                    chest?.BeginAnimation(Canvas.TopProperty, new DoubleAnimation(84, 62, TimeSpan.FromSeconds(0.35)) { EasingFunction = new BackEase { Amplitude = 0.6, EasingMode = EasingMode.EaseOut } });
                });
                Later(2.5, () =>
                {
                    var gem = Prop("\uD83D\uDC8E", "#7FE0FF", 22, 90, 50, 1.4, emoji: true);
                    gem?.BeginAnimation(Canvas.TopProperty, new DoubleAnimation(50, 12, TimeSpan.FromSeconds(0.5)) { EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseOut } });
                    Sparkles("\u2726", 6, "#7FE0FF");
                    CompanionSounds.Effect("chime");
                });
                _companionMove.BeginAnimation(TranslateTransform.YProperty, Keys((0.25, 0), (0.35, 5), (0.5, 0), (0.75, 0), (0.85, 5), (1.0, 0), (1.25, 0), (1.35, 5), (1.5, 0), (2.6, 0), (2.8, -24), (3.1, 0), (3.3, -14), (3.6, 0)));
                break;
            }
            case "yoga":
            {
                // A long stretch up, a slow lean each way, and a calm breath out with an "om".
                _companionScale.BeginAnimation(ScaleTransform.ScaleYProperty, Keys((0, 1), (0.8, 1.2), (1.6, 1.2), (2.0, 1), (3.2, 1), (3.6, 0.92), (4, 1)));
                _companionScale.BeginAnimation(ScaleTransform.ScaleXProperty, Keys((0, 1), (0.8, 0.88), (1.6, 0.88), (2.0, 1)));
                _companionTurn.BeginAnimation(RotateTransform.AngleProperty, Keys((2.0, 0), (2.5, -14), (2.9, -14), (3.3, 14), (3.6, 14), (3.9, 0)));
                Later(0.9, () => Prop("\u0950", "#C3A6FF", 22, 36, -34, 1.6)?.BeginAnimation(Canvas.TopProperty, new DoubleAnimation(-34, -70, TimeSpan.FromSeconds(1.5))));
                Later(3.4, () => Sparkles("\u00B0", 3, "#FFFFFF", rise: true));
                CompanionSounds.Effect("yawn", 300);
                break;
            }
        }
    }

    /// <summary>Where these acts turn up: all of them on Home, a few that suit the page elsewhere.</summary>
    private static (string[] Idle, string[] Lines)? CompanionFiveFor(Screen? screen) => screen switch
    {
        null => (new[] { "weights", "bowling", "umbrella", "keepieuppie", "sandcastle", "sprout", "detective", "pizza", "hula", "limbo", "trumpet", "archery", "treasure", "yoga" },
            new[] { "I learned fourteen new tricks. Stick around, you'll see them all.", "Do I get paid in pixels? Asking for a friend.",
                    "Fun fact: I've never lost a staring contest with a loading bar.", "Pick a game. Any game. I'll act surprised." }),
        SettingsScreen => (new[] { "detective", "yoga" }, new[] { "Looking for a setting? I'm on the case." }),
        LibraryScreen or Switch2LibraryScreen => (new[] { "detective", "treasure", "archery" }, new[] { "There's treasure in this library. I can feel it." }),
        _ => (new[] { "trumpet", "yoga", "pizza" }, Array.Empty<string>()),
    };
}
