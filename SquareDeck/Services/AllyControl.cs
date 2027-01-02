using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace SquareDeck.Services;

/// <summary>
/// Applies Settings > ROG Ally: the lights (with SquareDeck's own effects: accent color, battery level, the selected
/// game's colors, a low-battery pulse, off while playing), the ASUS operating mode, fan curves, the charge limit and
/// the controller (back-button keys, mouse mode, built-in controller). The hardware side is in AllyHardware.cs.
/// </summary>
public static class AllyControl
{
    public static readonly (string Id, string Name, string About)[] LightModes =
    {
        // Off first, then Ambilight (the one most people come here for), then the rest.
        ("off", "Off", ""),
        ("ambilight", "Ambilight", "The sticks take the colors on screen beside them, as you play"),
        // 10.1.0: its two colors are its own (your colors stay as they are for the other effects).
        ("switch", "Switch", "Neon blue on the left stick, neon red on the right"),
        // 10.1.0: shakes when the controller does. SquareDeck's own vibration is followed exactly; a game's can't be read
        // by another app on Windows, so in a game it follows the hits in the game's sound, which is when games rumble.
        ("earthquake", "Earthquake", "Your color, shaking with the rumble: SquareDeck's own vibration, and the hits and explosions in your game"),
        ("", "Leave as it is", "Armoury Crate SE (or the last setting) decides"),
        ("solid", "One color", ""),
        ("breathing", "Breathing", "Fades between your two colors"),
        ("rainbow", "Rainbow", "Cycles through every color"),
        ("wheel", "Color wheel", "Colors spin around the sticks"),
        ("sticks", "A color per stick", "Your first color on the left stick, the second on the right"),
        ("accent", "SquareDeck's accent color", "Follows the theme, and the game's color when that's on"),
        ("battery", "Battery level", "Green when full through amber to red; breathes while charging"),
        ("game", "The selected game's colors", "Picked from the cover of the game you're on"),
        // 8.5.47: played by SquareDeck on the four zones of the rings.
        ("strobe", "Strobe", "Quick flashes of your color"),
        ("heartbeat", "Heartbeat", "A double beat of your color, then a rest"),
        ("candle", "Candlelight", "A warm, flickering glow, a little different on each side"),
        ("police", "Police lights", "Red flashes on the left, blue on the right"),
        ("ocean", "Ocean", "Blues and teals drifting like water"),
        ("aurora", "Aurora", "Greens, cyan and purple moving slowly across the sticks"),
        ("sunset", "Sunset", "Orange, pink and purple, glowing gently"),
        ("comet", "Comet", "A bright point of your color running round both sticks"),
        ("swap", "Color swap", "Your two colors trade sticks, back and forth"),
        ("temperature", "Processor temperature", "Blue when cool through green and amber to red when hot"),
        // 8.5.58: ideas from the Colores plugin, written for SquareDeck.
        ("gradient", "Gradient", "Your two colors blended across both sticks, left to right"),
        ("wave", "Wave", "Your two colors rolling across the sticks like a wave"),
        ("cycle", "Color cycle", "Your colors and the accent moving round the zones together"),
        ("spiral", "Spiral", "Each ring spins with shifting colors, the sticks turning opposite ways"),
        ("lava", "Lava", "Molten reds, oranges and gold bubbling slowly"),
        ("galaxy", "Galaxy", "Deep purples and blues, with a star flaring now and then"),
        ("sparkle", "Sparkle", "Your color, with quick twinkles of your second color"),
        ("ripple", "Ripple", "A ring of your color spreading out from the middle of each stick"),
        ("cpu", "Processor load", "Green when idle through amber to red when busy, breathing faster as it works"),
        ("clock", "Time of day", "Night blue, sunrise orange, daylight, sunset red and dusk purple, through the day"),
        // 8.5.61: drawn LED by LED for the ROG Xbox Ally X20's eight zones (on the other Allys, shown on their four).
        ("orbit", "Orbit", "A point of your color circling each ring, the sticks turning opposite ways"),
        ("twin", "Twin chase", "Your two colors chasing each other round both rings"),
        ("dualspin", "Dual spin", "Your first color spinning round the left stick, your second round the right"),
        ("figure8", "Figure eight", "A light tracing a figure eight through both rings"),
        ("snake", "Snake", "A three-light snake slithering round one ring, then the other"),
        ("radar", "Radar sweep", "A sweep of your color with a fading trail, round and round"),
        ("pulsering", "Pulse ring", "A wave of brightness running round both rings"),
        ("fillup", "Loading bar", "The rings fill up LED by LED, hold, then empty"),
        ("pinwheel", "Pinwheel", "Your two colors alternating LED by LED, turning"),
        ("yinyang", "Yin and yang", "Each ring half one color and half the other, turning slowly"),
        ("gradientring", "Gradient ring", "Your two colors blended round each ring, drifting"),
        ("rainbowring", "Rainbow ring", "The whole rainbow round each ring, turning"),
        ("vortex", "Vortex", "Rainbows spinning opposite ways, speeding up and slowing down"),
        ("lightbar", "Beacons", "Rotating beacons: red round the left stick, blue round the right"),
        ("candy", "Candy stripes", "Red and white stripes marching round the rings"),
        ("fire", "Fire", "Flames: the lower LEDs burn bright, the upper ones flicker"),
        ("rain", "Rain", "Drops landing on top of the rings and running down"),
        ("matrix", "Digital rain", "Green code flickering LED by LED"),
        ("fireworks", "Fireworks", "Bursts of color popping on random LEDs and fading"),
        ("confetti", "Confetti", "Random colors scattered over the LEDs, never the same twice"),
        ("eyes", "Watching eyes", "Two eyes glancing around together, blinking now and then"),
        ("metronome", "Metronome", "A tick at the top of the left ring, then the right, back and forth"),
        ("batteryring", "Battery gauge", "The charge across all eight LEDs in the battery's color; the next one breathes while charging"),
        ("cpuring", "Processor gauge", "How busy the processor is, filling the LEDs from green to red"),
        // 8.5.62: 25 more for the eight zones.
        ("lighthouse", "Lighthouse", "A warm beam sweeping slowly round both rings, with a long afterglow"),
        ("bounce", "Bouncing ball", "A ball of your color bouncing from one stick over to the other"),
        ("pingpong", "Ping-pong", "A rally between the sticks: each ring flashes your second color as it hits"),
        ("heartring", "Rising heartbeat", "A heartbeat climbing each ring from the bottom LEDs to the top"),
        ("sonar", "Sonar", "A ping of your color, fading out to the far LEDs, then silence"),
        ("hourglass", "Hourglass", "Sand running from the upper LEDs into the lower ones, then turned over"),
        ("traffic", "Traffic light", "Green, a blinking amber, then red, round and round"),
        ("thunderstorm", "Thunderstorm", "Dark storm clouds with lightning cracking across now and then"),
        ("embers", "Embers", "A dying fire: deep red, with embers glowing up here and there"),
        ("tide", "Tide", "The sea rising over the lower LEDs to the upper ones, and going out"),
        ("aurorawave", "Northern lights", "Greens, blues and purples rippling LED by LED"),
        ("disco", "Disco", "Every LED a bold color, all changing on the beat"),
        ("alternator", "Alternating flash", "Quick flashes jumping between the sticks: your first color, then your second"),
        ("spectrum", "Music meter", "Bars bouncing on each stick, green at the bottom, red when they peak"),
        ("dna", "Double helix", "Your two colors twisting round the rings like two strands"),
        ("sunrise", "Sunrise", "Night blue, then an orange glow climbing the rings into daylight, and back"),
        ("neon", "Neon sign", "Pink on the left, cyan on the right, buzzing and sometimes dropping out"),
        ("rgbquad", "RGB carousel", "Red, green, blue and white, one per LED, turning round each ring"),
        ("countdown", "Countdown", "Eight lights going out one by one, then a flash"),
        ("wormholes", "Wormholes", "Two swirling holes: orange on the left stick, blue on the right"),
        ("jellyfish", "Jellyfish", "A soft glow pulsing at the top of each ring, its tentacles trailing down"),
        ("plasma", "Plasma", "Smooth, shifting colors flowing over every LED"),
        ("sos", "Morse SOS", "Three short, three long, three short, in your color"),
        ("carousel", "Merry-go-round", "Pastel lights going round and bobbing up and down"),
        ("kaleidoscope", "Kaleidoscope", "The two rings mirroring each other, colors folding and changing"),
        // 8.5.63: 25 more.
        ("pendulum", "Pendulum", "A light of your color swinging along each ring, slowing at the ends"),
        ("glitch", "Glitch", "Your color, with LEDs glitching to your second color, white or off for a split second"),
        ("cometrain", "Comet shower", "Little comets falling from the top of the rings to the bottom"),
        ("firefly", "Fireflies", "Soft yellow-green glows rising and fading at random, like a summer night"),
        ("blobs", "Lava lamp", "Warm blobs drifting slowly up and down each ring"),
        ("duobreath", "Breathing duet", "The left stick breathes your first color, the right your second, taking turns"),
        ("starfield", "Starry night", "Stars of different brightness twinkling on deep blue"),
        ("seasons", "Four seasons", "Spring green, summer gold, autumn orange and winter white, turning round"),
        ("candles", "Two candles", "A flickering candle on each stick: a warm flame on top, a glow below"),
        ("amberbeacon", "Amber beacon", "An amber flash spinning fast round both rings, like a roadworks light"),
        ("toxic", "Radioactive", "Toxic green, glowing and bubbling"),
        ("frost", "Frost", "Pale ice blues, with glints of white catching the light"),
        ("sakura", "Cherry blossom", "Soft pinks, with white petals drifting down the rings"),
        ("surf", "Surf", "A wave building from the bottom, breaking white at the top, washing back"),
        ("heat", "Heat map", "Each LED drifting between cold blue and hot red"),
        ("dice", "Dice roll", "The LEDs tumble, then settle on a number from one to six"),
        ("spinner", "Loading spinner", "A bright arc of your color racing round each ring"),
        ("bricks", "Brick breaker", "A ball knocking out the lit LEDs one by one, then the wall rebuilds"),
        ("stacker", "Block stacker", "Colored blocks stacking from the bottom LEDs up, then the rows clear"),
        ("stereo", "Stereo meter", "Left and right levels bouncing on their own sticks, green to red"),
        ("chameleon", "Chameleon", "Shifting between SquareDeck's accent color and the selected game's color"),
        ("constellation", "Constellations", "Stars joining up into little shapes, then fading"),
        ("meteor", "Meteor", "Now and then a meteor streaking from the left stick to the right"),
        ("drip", "Dripping", "Drops of your color forming at the top of each ring and running down"),
        ("nebula", "Nebula", "Pinks and purples swirling round the rings, with the odd star"),
        // 8.5.81: 25 more.
        ("tesla", "Tesla coil", "Violet sparks crackling and jumping between the LEDs"),
        ("chomper", "Chomper", "A yellow chomper eating its way round each ring, a ghost close behind"),
        ("prism", "Prism", "A beam of white crossing from the left stick and splitting into a rainbow on the right"),
        ("clockhands", "Clock hands", "The real time: the hour hand on the left ring, the minute hand on the right"),
        ("biolum", "Bioluminescence", "Dark waves rolling across, waking blue-green glows as they pass"),
        ("signals", "Turn signals", "Amber blinkers: left, right, then hazards"),
        ("typewriter", "Typewriter", "The LEDs typed in one by one, then a ding and back to the start"),
        ("supernova", "Supernova", "A star swelling red and orange, bursting white, then fading through blue and violet"),
        ("goldenhour", "Golden hour", "Late-afternoon light, drifting slowly between amber and rose"),
        ("volcano", "Volcano", "A dark red rumble, then an orange eruption shooting up the rings"),
        ("scanner", "Scanner", "A line of your color sweeping back and forth across both sticks, with a fading tail"),
        ("ghost", "Ghost", "A pale light appearing out of the dark, drifting and vanishing"),
        ("snowfall", "Snowfall", "White flakes drifting slowly down the rings on a night-blue sky"),
        ("tornado", "Tornado", "A grey swirl spinning faster and faster, then winding down"),
        ("gears", "Gears", "Two cogs meshing: the rings turning opposite ways in your two colors"),
        ("rainbowbreath", "Rainbow breath", "Slow breaths, each one a new color"),
        ("peacock", "Peacock", "Teal, green, blue and gold, shimmering like a peacock's tail"),
        ("moodring", "Mood ring", "Warms up over the session: calm blue, green, amber, red, then purple after four hours"),
        ("focustimer", "Focus timer", "A 25-minute timer filling the LEDs in your color, then a five-minute green break"),
        ("holiday", "Holiday lights", "A string of red, green and gold bulbs twinkling and stepping along"),
        ("current", "Electric current", "A crackling pulse of your color racing from the left stick to the right"),
        ("quasar", "Quasar", "Two opposite beams of blue-white light turning round a violet core"),
        ("magnet", "Magnets", "Your two colors pulled together, meeting with a flash, then pushed apart"),
        ("vinyl", "Record player", "A dark disc in your color with a glint of light going round at record speed"),
        ("ufo", "UFO", "Colored lights circling on top, a green tractor beam pulsing below"),
        // 9.0.3: a special one that follows you.
        ("interactive", "Interactive", "Special: each ring lights up where you point its stick, in your colors (left stick, first color; right stick, second), with a soft trail as you turn it"),
    };

    /// <summary>"Surprise me": a random gradient-style effect with two colors that go together.</summary>
    public static (string Mode, string One, string Two) Surprise()
    {
        var rnd = new Random();
        string[] modes = { "gradient", "wave", "cycle", "sparkle", "ripple", "breathing", "swap",
                           "twin", "dualspin", "figure8", "pinwheel", "yinyang", "gradientring", "orbit" };
        double h = rnd.NextDouble() * 360, gap = 90 + rnd.NextDouble() * 120; // two hues far enough apart to read
        string Hex(Color c) => $"#{c.R:X2}{c.G:X2}{c.B:X2}";
        return (modes[rnd.Next(modes.Length)], Hex(LightFx.Hue(h)), Hex(LightFx.Hue(h + gap)));
    }

    public static readonly (string Hex, string Name)[] Palette =
    {
        ("#FF0033", "ROG red"), ("#FF6A00", "Orange"), ("#FFC400", "Amber"), ("#FFFF33", "Yellow"), ("#7CFF00", "Lime"),
        ("#00E05A", "Green"), ("#00D9C0", "Teal"), ("#00E5FF", "Cyan"), ("#00A0FF", "Blue"), ("#3D5AFE", "Indigo"),
        ("#9B30FF", "Purple"), ("#FF00D4", "Magenta"), ("#FF5C93", "Pink"), ("#FFFFFF", "White"), ("#107C10", "Xbox green"),
    };

    public static readonly (string Id, string Name)[] Speeds = { ("slow", "Slow"), ("medium", "Medium"), ("fast", "Fast") };

    /// <summary>The brightness levels, in percent.</summary>
    public static readonly int[] Brightness = { 2, 5, 10, 30, 60, 100 }; // 9.3.0: 2% for a barely-there glow

    /// <summary>The saved brightness, snapped to one of the four levels.</summary>
    public static int BrightnessPercent(Settings s) =>
        Brightness.OrderBy(b => Math.Abs(b - s.AllyLightPercent)).First();

    /// <summary>
    /// 9.4.1: the brightness in use now: the running game's own (its profile) while it plays, else Settings'. Changing
    /// the brightness from the quick menu while playing sets this game's aside until it closes.
    /// </summary>
    public static int EffectivePercent(Settings s) =>
        _playing && !_gameBrightnessSkipped && _runningProfile?.LightPercent is int lp
            ? Brightness.OrderBy(b => Math.Abs(b - lp)).First()
            : ScreenSynced(s) ?? BrightnessPercent(s);

    /// <summary>The lights follow the screen's brightness now: it's on, and the running game's own brightness isn't used instead.</summary>
    public static bool FollowsScreen(Settings s) =>
        s.AllyLightSyncScreen && !(_playing && !_gameBrightnessSkipped && _runningProfile?.LightPercent != null);

    /// <summary>
    /// 10.6.3: "Match the screen brightness": the screen's level in steps of 5 (never under 5, so the rings stay
    /// visible), or null when it's off or the screen's brightness can't be read.
    /// </summary>
    public static int? ScreenSynced(Settings s) =>
        s.AllyLightSyncScreen && SquareDeck.Services.Brightness.Last is int screen
            ? Math.Clamp((int)Math.Round(screen / 5.0) * 5, 5, 100)
            : null;
    private static int _syncTicks;

    /// <summary>The quick menu's brightness button was used while playing: Settings' brightness wins until the game closes.</summary>
    public static void SkipGameBrightness() { if (_playing) _gameBrightnessSkipped = true; }
    private static bool _gameBrightnessSkipped;

    /// <summary>
    /// A color at a brightness. The Ally's own brightness has only three steps (HandheldCompanion: 0–3), so the
    /// percentages are made by dimming the color itself, with the rings at full brightness.
    /// </summary>
    private static Color Dim(Color c, int percent)
    {
        // A channel that's on stays at least 1, so very low levels (5%) keep the color's hue instead of dropping a part.
        static byte Part(byte v, int percent) => v == 0 ? (byte)0 : (byte)Math.Max(1, Math.Round(v * percent / 100.0));
        return Color.FromRgb(Part(c.R, percent), Part(c.G, percent), Part(c.B, percent));
    }

    /// <summary>For the effects the Ally colors by itself (rainbow, wheel): the nearest of its own three steps.</summary>
    private static int HardwareLevel(int percent) => percent switch { <= 30 => 1, <= 60 => 2, _ => 3 };

    public static readonly (string Id, string Name, int Mode)[] AsusModes =
    {
        ("", "Leave as it is", -1), ("silent", "Silent", AsusAcpi.ModeSilent),
        ("performance", "Performance", AsusAcpi.ModePerformance), ("turbo", "Turbo", AsusAcpi.ModeTurbo),
    };

    /// <summary>Fan curves: the firmware's temperature points (58–98 °C) with SquareDeck's duties.</summary>
    public static readonly (string Id, string Name, string About, byte[]? Duties)[] FanCurves =
    {
        ("", "Leave as it is", "The ASUS mode decides", null),
        ("quiet", "Quiet", "Stays silent until it's warm; runs hotter", new byte[] { 0, 6, 12, 18, 26, 34, 42, 62 }),
        ("balanced", "Balanced", "ASUS's own curve", new byte[] { 8, 17, 22, 26, 34, 41, 48, 69 }),
        ("cool", "Cool", "Spins up earlier to keep it cooler", new byte[] { 20, 28, 35, 42, 50, 60, 70, 90 }),
        ("max", "Full speed", "Loud, coolest; for long sessions plugged in", new byte[] { 70, 75, 80, 85, 90, 95, 99, 99 }),
        ("custom", "Custom", "Your own curve (Custom fan curve, under Fans and temperature)", null),
    };

    /// <summary>The curves to offer: Custom only while its Experimental feature is on.</summary>
    public static (string Id, string Name, string About, byte[]? Duties)[] FanChoices =>
        FanCurves.Where(f => f.Id != "custom" || Labs.On("fancurve")).ToArray();

    /// <summary>The custom curve: 8 temperatures (°C), then 8 fan speeds (%), saved under Labs "fan.custom".</summary>
    public static byte[] CustomCurve
    {
        get
        {
            var parts = Labs.Get("fan.custom").Split(',');
            if (parts.Length == 16 && parts.All(p => byte.TryParse(p, out _))) return parts.Select(byte.Parse).ToArray();
            var c = new byte[16];
            Array.Copy(AsusAcpi.DefaultCpuCurve, c, 8);
            Array.Copy(FanCurves.First(f => f.Id == "balanced").Duties!, 0, c, 8, 8);
            return c;
        }
        set => Labs.Put("fan.custom", string.Join(",", value));
    }

    public static readonly int[] ChargeLimits = { 0, 60, 70, 80, 90, 100 };

    private static Settings? _settings;
    private static readonly DispatcherTimer Ticker = new() { Interval = TimeSpan.FromSeconds(30) };
    private static bool _playing, _lowFlash, _fullOnce, _mouse;
    /// <summary>A game is running (for gyro aiming, which only aims in games unless told otherwise).</summary>
    public static bool Playing => _playing;
    private static Color? _gameColor;
    private static string _lastLights = "";

    private static bool? _isAlly;
    private static bool _wasPlugged = Battery.IsPluggedIn();

    /// <summary>This is an ROG Ally (recognized, chosen in Settings, or its button device is there). Checked once.</summary>
    public static bool IsAlly => AllyButtons.ModelOverride.Length > 0 || (_isAlly ??= AllyButtons.Model.Length > 0 || AllyButtons.IsSupported);

    public static bool MouseMode => _mouse;

    public static void Init(Settings settings)
    {
        _settings = settings;
        if (!IsAlly) return;
        Ticker.Tick += (_, _) => Tick();
        Ticker.Start();
        Microsoft.Win32.SystemEvents.PowerModeChanged += OnPowerModeChanged;
        IdleTicker.Tick += (_, _) => IdleTick();
        IdleTicker.Start();
        // Off the window's thread: opening the drivers can take a moment.
        Task.Run(() =>
        {
            try { AllyHid.EnsureAwake(); ApplyPower(); ApplyBattery(); ApplyController(); } catch (Exception) { }
        });
        ApplyLights(force: true);
    }

    /// <summary>When SquareDeck closes: the built-in controller back on, game mode, M1/M2 as ASUS ships them.</summary>
    public static void Shutdown()
    {
        if (_settings == null) return;
        try
        {
            AllyHid.SetBuiltInController(true);
            if (_settings.AllyBackKeys || _mouse) AllyHid.ConfigureController(backKeys: false, mouse: false);
        }
        catch (Exception) { }
    }

    // ================================================================ power, fans, battery

    public static void ApplyPower()
    {
        var s = _settings;
        if (s == null || !AsusAcpi.Available) return;
        var mode = AsusModes.FirstOrDefault(m => m.Id == s.AllyAsusMode);
        if (mode.Mode >= 0) AsusAcpi.SetMode(mode.Mode);
        // The running game's profile may have a fan curve of its own.
        string fanId = (_playing ? _runningProfile?.FanCurve : null) ?? s.AllyFan;
        var fan = FanCurves.FirstOrDefault(f => f.Id == fanId);
        if (fan.Id == "custom" && !Labs.On("fancurve")) fan = default;
        if (fan.Id == "custom")
        {
            AsusAcpi.SetFanCurve(CustomCurve);
            _fanTouched = true;
        }
        else if (fan.Duties != null)
        {
            var curve = new byte[16];
            Array.Copy(AsusAcpi.DefaultCpuCurve, curve, 8); // the temperatures
            Array.Copy(fan.Duties, 0, curve, 8, 8);
            AsusAcpi.SetFanCurve(curve);
        }
        else if (_fanTouched) AsusAcpi.ResetFanCurves();
        if (fan.Id != "custom") _fanTouched = fan.Duties != null;
        // A new ASUS mode puts the firmware's own power limits back: re-apply SquareDeck's TDP after it.
        if (mode.Mode >= 0 && TdpControl.Ready)
            System.Windows.Application.Current?.Dispatcher.BeginInvoke(new Action(() => _ = TdpControl.ApplyAsync(quiet: true)));
    }

    private static bool _fanTouched;

    public static void ApplyBattery()
    {
        var s = _settings;
        if (s == null || !AsusAcpi.Available) return;
        if (_fullOnce) { AsusAcpi.SetChargeLimit(100); return; }
        if (s.AllyChargeLimit > 0) AsusAcpi.SetChargeLimit(s.AllyChargeLimit);
    }

    /// <summary>Charges to 100% this once (until SquareDeck restarts), for a long trip.</summary>
    public static void ChargeFullOnce()
    {
        _fullOnce = true;
        ApplyBattery();
    }

    public static bool ChargingFullOnce => _fullOnce;

    // ================================================================ controller

    public static void ApplyController()
    {
        var s = _settings;
        if (s == null) return;
        // Only touch the controller's layout when something here asks for it; it resets Armoury Crate's mappings.
        if (s.AllyBackKeys || _backKeysWereOn) AllyHid.ConfigureController(s.AllyBackKeys, _mouse);
        _backKeysWereOn = s.AllyBackKeys;
        ApplyTuning();
    }

    /// <summary>Whether the controller tuning differs from ASUS's defaults (or was changed this run, so it's sent back).</summary>
    private static bool _tuned;

    /// <summary>Rumble strength, the stick and trigger dead zones, anti-deadzone and response curves, into the controller's firmware.</summary>
    public static bool ApplyTuning()
    {
        var s = _settings;
        if (s == null) return false;
        var t = TuningFor(s, (_playing ? _runningProfile?.Vibration : null));
        bool custom = !IsDefault(t);
        if (!custom && !_tuned) return true; // nothing to change: leave the controller alone
        _tuned = custom;
        return AllyHid.SetTuning(t);
    }

    /// <summary>The tuning in settings (the running game's profile may set its own rumble strength, for both motors).</summary>
    public static AllyHid.Tuning TuningFor(Settings s, int? profileVibration = null)
    {
        static int R(int right, int left) => right < 0 ? left : right;
        int vl = profileVibration ?? s.AllyVibration, vr = profileVibration ?? R(s.AllyVibrationR, s.AllyVibration);
        return new AllyHid.Tuning((vl, vr),
            (s.AllyStickInner, s.AllyStickOuter), (R(s.AllyStickInnerR, s.AllyStickInner), R(s.AllyStickOuterR, s.AllyStickOuter)),
            (s.AllyTriggerInner, s.AllyTriggerOuter), (R(s.AllyTriggerInnerR, s.AllyTriggerInner), R(s.AllyTriggerOuterR, s.AllyTriggerOuter)),
            (s.AllyAdzL, s.AllyAdzR), ParseCurve(s.AllyCurveL), ParseCurve(s.AllyCurveR));
    }

    public static bool IsDefault(AllyHid.Tuning t) =>
        t.Vibration == (100, 100) && t.StickL == (0, 100) && t.StickR == (0, 100) && t.TriggerL == (0, 100) && t.TriggerR == (0, 100)
        && t.Adz == (0, 0) && t.CurveL.SequenceEqual(AllyHid.LinearCurve) && t.CurveR.SequenceEqual(AllyHid.LinearCurve);

    /// <summary>"20,20,40,40,60,60,99,99" as numbers (straight when empty or broken).</summary>
    public static int[] ParseCurve(string? text)
    {
        var parts = (text ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (parts.Length != 8 || parts.Any(p => !int.TryParse(p, out _))) return (int[])AllyHid.LinearCurve.Clone();
        return AllyHid.NormalizeCurve(parts.Select(int.Parse).ToArray());
    }

    public static string CurveText(int[] curve) => string.Join(",", AllyHid.NormalizeCurve(curve));

    /// <summary>Response curve presets, as Armoury Crate offers shapes: straight, gentle at first, quick at first, and steady aim.</summary>
    public static readonly (string Name, int[] Curve)[] CurvePresets =
    {
        ("Linear (default)", new[] { 20, 20, 40, 40, 60, 60, 99, 99 }),
        ("Precise: gentle near the middle", new[] { 25, 10, 50, 30, 75, 60, 99, 99 }),
        ("Aggressive: quick off the middle", new[] { 20, 35, 40, 60, 60, 80, 99, 99 }),
        ("Steady aim: slow middle, fast edge", new[] { 30, 15, 60, 40, 85, 75, 99, 99 }),
        ("Instant: full sooner", new[] { 15, 25, 35, 55, 55, 85, 80, 99 }),
    };

    private static bool _backKeysWereOn;

    private static string? _runningMode;
    private static bool? _modeBefore;

    /// <summary>
    /// 9.3.0: a game's profile can start it in gamepad mode or desktop (mouse) mode; when it closes (or the choice goes
    /// back to "leave it"), the mode you had before comes back.
    /// </summary>
    private static void ApplyGameControllerMode(string? want)
    {
        if (want == _runningMode) return;
        _runningMode = want;
        try
        {
            if (want is "gamepad" or "desktop")
            {
                _modeBefore ??= _mouse;
                bool mouse = want == "desktop";
                if (mouse != _mouse && AllyHid.SetMouseMode(mouse)) _mouse = mouse;
            }
            else if (_modeBefore is bool before)
            {
                if (before != _mouse && AllyHid.SetMouseMode(before)) _mouse = before;
                _modeBefore = null;
            }
        }
        catch (Exception) { }
    }

    public static bool ToggleMouseMode()
    {
        bool want = !_mouse;
        if (!AllyHid.SetMouseMode(want)) return false;
        _mouse = want;
        return true;
    }

    // ================================================================ lights

    private static AllyHid.AuraSpeed Speed => _settings?.AllyLightSpeed switch
    {
        "slow" => AllyHid.AuraSpeed.Slow,
        "fast" => AllyHid.AuraSpeed.Fast,
        _ => AllyHid.AuraSpeed.Medium
    };

    private static Color Parse(string hex, Color fallback) =>
        Theme.TryParseColor(hex, out var c) ? c : fallback;

    /// <summary>Makes a picked-from-art color bright enough to show on LEDs.</summary>
    private static Color Vivid(Color c)
    {
        double max = Math.Max(c.R, Math.Max(c.G, c.B));
        if (max < 1) return Color.FromRgb(255, 255, 255);
        double scale = 255 / max;
        return Color.FromRgb((byte)Math.Min(255, c.R * scale), (byte)Math.Min(255, c.G * scale), (byte)Math.Min(255, c.B * scale));
    }

    private static int _reacting;

    /// <summary>
    /// The lights react to something for a moment, then go back to their effect: "achievement" is a gold sweep round
    /// both sticks and a flash, "download" a green double pulse (a download, install or update has finished). Only with
    /// "Lights react" on, and while SquareDeck has the lights (not "leave as it is", off, or dark while idle).
    /// </summary>
    public static void React(string kind, bool notification = false)
    {
        var s = _settings;
        // A notification's flash has its own switch ("Flash the lights for notifications", off to start with).
        bool wanted = notification ? s?.AllyNotifyFlash == true : s?.AllyLightReactions == true;
        if (s == null || !IsAlly || !wanted || s.AllyLights is "" or "off" || _idleDark || _lowFlash) return;
        if (_playing && s.AllyLightsOffPlaying && !AutoGameLights(s) && _runningProfile?.Lights == null) return; // kept dark while playing
        if (Interlocked.Exchange(ref _reacting, 1) == 1) return;
        LightLog("react:" + kind, "lights reacting (Settings > Lights react to achievements and downloads)");
        _ = Task.Run(async () =>
        {
            try
            {
                LightFx.Stop();
                AllyHid.SetBrightness(3);
                var dark = Color.FromRgb(0, 0, 0);
                if (kind == "achievement")
                {
                    var gold = Color.FromRgb(0xFF, 0xC4, 0x20);
                    var dim = Color.FromRgb(0x40, 0x30, 0x08);
                    for (int lap = 0; lap < 2; lap++)
                        for (int z = 0; z < 4; z++)
                        {
                            var zones = new[] { dim, dim, dim, dim };
                            zones[z] = gold;
                            AllyHid.SetZonesLive(zones);
                            await Task.Delay(90);
                        }
                    for (int i = 0; i < 2; i++) { AllyHid.SetLive(gold); await Task.Delay(160); AllyHid.SetLive(dark); await Task.Delay(110); }
                    AllyHid.SetLive(gold);
                    await Task.Delay(500);
                }
                else
                {
                    var green = Color.FromRgb(0x20, 0xFF, 0x60);
                    for (int i = 0; i < 2; i++) { AllyHid.SetLive(green); await Task.Delay(380); AllyHid.SetLive(dark); await Task.Delay(220); }
                }
            }
            catch (Exception) { }
            finally
            {
                Interlocked.Exchange(ref _reacting, 0);
                _lastLights = "";
                ApplyLights(force: true); // back to the effect
            }
        });
    }

    /// <summary>The battery level's color (for the effect picker's preview).</summary>
    public static Color BatteryColorFor(int percent) => BatteryColor(percent);

    /// <summary>What an effect needs to be drawn (for the effect picker's preview, and SquareDeck's own effects).</summary>
    public static LightFx.Inputs FxInputs(Settings s, Color? one = null, Color? two = null, Color? game = null) => new(
        one ?? Parse(s.AllyLightColor, Color.FromRgb(255, 0, 51)), two ?? Parse(s.AllyLightColor2, Color.FromRgb(0, 160, 255)),
        LightFx.SpeedFactor(s.AllyLightSpeed), Vivid(CurrentAccent() ?? Color.FromRgb(0, 160, 255)), game ?? _gameColor ?? Color.FromRgb(255, 0, 51),
        Battery.GetPercent() ?? 100, Battery.IsPluggedIn(), AsusAcpi.Temperature(AsusAcpi.CpuTemp));

    private static Color BatteryColor(int percent)
    {
        // Red (0%) → amber (50%) → green (100%).
        double t = Math.Clamp(percent / 100.0, 0, 1);
        byte r = (byte)(t < 0.5 ? 255 : 255 * (1 - t) * 2);
        byte g = (byte)(t < 0.5 ? 255 * t * 2 : 255);
        return Color.FromRgb(r, g, 0);
    }

    /// <summary>
    /// "Game lights while playing" is on and has something to do: not when the everyday effect is Ambilight, which
    /// already takes its colors from the game on screen. An effect chosen in a game's own profile is separate, and
    /// still used.
    /// </summary>
    public static bool AutoGameLights(Settings s) => s.AllyGameLights && s.AllyLights != "ambilight";

    /// <summary>Applies the light setting. Repeated identical requests are skipped unless forced.</summary>
    public static void ApplyLights(bool force = false) => _ = ApplyLightsAsync(force);

    /// <summary>Applies the light setting; true when the lights took it (or there was nothing to change).</summary>
    public static Task<bool> ApplyLightsAsync(bool force = false)
    {
        var s = _settings;
        if (s == null || !IsAlly) return Task.FromResult(false);
        if (LightFx.ProgressHold) return Task.FromResult(true); // 9.3.5: an update is showing its progress on them
        // Not forced from here: re-sending the power mask (and the Xbox button) on every forced refresh could make the
        // controller show its own saved effect for a moment, a bright flash over SquareDeck's (8.5.62). They're sent
        // when they change, and forced by their own settings.
        ApplyLightPower();
        ApplyXboxLight();
        string mode = s.AllyLights;
        int? battery = Battery.GetPercent();
        bool plugged = Battery.IsPluggedIn();
        _lowFlash = s.AllyLowBatteryFlash && battery is int b && b <= 15 && !plugged;

        var one = Parse(s.AllyLightColor, Color.FromRgb(255, 0, 51));
        var two = Parse(s.AllyLightColor2, Color.FromRgb(0, 160, 255));
        Color? gameColor = _gameColor;
        // Game lights: while a game runs, its profile's effect (its own colors by default).
        // 9.2.5: a light effect chosen in the game's own profile is used even with "Game lights while playing" off (that
        // switch is for the automatic cover color; it used to make a profile's own choice do nothing).
        // With Ambilight as the everyday effect, the automatic cover color stands down: the sticks follow the screen
        // while you play, which is the point of Ambilight (the cover color used to take over the moment a game started).
        bool gameLights = _playing && _running != null && (AutoGameLights(s) || _runningProfile?.Lights != null);
        if (gameLights)
        {
            var p = _runningProfile;
            string chosen = p?.Lights ?? "game";
            if (chosen != "everyday")
            {
                mode = chosen;
                if (p?.LightColor is string c1) one = Parse(c1, one);
                if (p?.LightColor2 is string c2) two = Parse(c2, two);
                gameColor = _runningColor ?? one;
            }
        }
        // Experimental "Lights match the UI style": the style's own effect and colors (your own settings stay as they are,
        // so turning it off brings them back). Not while the lights are off, or while a game profile plays its own.
        string speedName = s.AllyLightSpeed;
        if (StyleLights.On && !gameLights && mode != "off")
        {
            var style = UiStyles.Current;
            (mode, speedName) = StyleLights.For(style, s);
            one = Vivid(CurrentAccent() ?? one);
            two = StyleLights.SecondColor(style, one, Theme.CurrentIsDark);
        }
        string key;
        Func<bool> apply;
        if (_lowFlash)
        {
            key = "lowflash";
            apply = () => AllyHid.SetBrightness(3) & AllyHid.SetLights(AllyHid.AuraMode.Breathing, Color.FromRgb(255, 0, 0), Color.FromRgb(0, 0, 0), AllyHid.AuraSpeed.Fast);
        }
        else if (_idleDark)
        {
            key = "idle";
            apply = () => AllyHid.SetBrightness(0);
        }
        else if (mode.Length == 0) { _lastLights = ""; LightFx.Stop(); return Task.FromResult(true); } // leave them alone
        else if (mode == "off" || (_playing && s.AllyLightsOffPlaying && !gameLights))
        {
            key = "off";
            apply = () => AllyHid.SetBrightness(0);
        }
        else
        {
            int pct = EffectivePercent(s);
            var speed = speedName switch { "slow" => AllyHid.AuraSpeed.Slow, "fast" => AllyHid.AuraSpeed.Fast, _ => AllyHid.AuraSpeed.Medium };
            // Colors chosen here are dimmed to the percentage with the rings at full; rainbow and wheel use the
            // Ally's own nearest step.
            Color D(Color c) => Dim(c, pct);
            switch (mode)
            {
                case "solid": key = $"solid{one}{pct}"; apply = () => Lights(3, AllyHid.AuraMode.Solid, D(one), D(one), speed); break;
                case "breathing": key = $"breath{one}{two}{speed}{pct}"; apply = () => Lights(3, AllyHid.AuraMode.Breathing, D(one), D(two), speed); break;
                case "rainbow": key = $"rainbow{speed}{pct}"; apply = () => Lights(HardwareLevel(pct), AllyHid.AuraMode.Rainbow, one, one, speed); break;
                case "wheel": key = $"wheel{speed}{pct}"; apply = () => Lights(HardwareLevel(pct), AllyHid.AuraMode.Wheel, one, one, speed); break;
                case "sticks": key = $"sticks{one}{two}{pct}"; apply = () => AllyHid.SetBrightness(3) & AllyHid.SetSticks(D(one), D(two)); break;
                case "switch": key = $"switch{pct}"; apply = () => AllyHid.SetBrightness(3) & AllyHid.SetSticks(D(LightFx.SwitchBlue), D(LightFx.SwitchRed)); break;
                case "accent":
                    var accent = Vivid(CurrentAccent() ?? one);
                    key = $"accent{accent}{pct}";
                    apply = () => Lights(3, AllyHid.AuraMode.Solid, D(accent), D(accent), speed);
                    break;
                case "battery":
                    var color = BatteryColor(battery ?? 100);
                    key = $"battery{color}{plugged}{pct}";
                    apply = plugged
                        ? () => Lights(3, AllyHid.AuraMode.Breathing, D(color), Color.FromRgb(0, 0, 0), AllyHid.AuraSpeed.Slow)
                        : () => Lights(3, AllyHid.AuraMode.Solid, D(color), D(color), speed);
                    break;
                case "game":
                    var game = gameColor ?? one;
                    key = $"game{game}{pct}";
                    apply = () => Lights(3, AllyHid.AuraMode.Solid, D(game), D(game), speed);
                    break;
                case var fx when LightFx.IsSoftware(fx):
                    // Played by SquareDeck, frame by frame (the rings at full, the colors dimmed to the percentage).
                    var inputs = FxInputs(s, one, two, gameColor) with { Speed = LightFx.SpeedFactor(speedName) };
                    key = $"fx{fx}{one}{two}{speedName}{pct}";
                    apply = () => { bool ok = AllyHid.SetBrightness(3); LightFx.Play(fx, inputs, pct); return ok; };
                    break;
                default: return Task.FromResult(false);
            }
        }
        if (!force && key == _lastLights) return Task.FromResult(true);
        _lastLights = key;
        if (!key.StartsWith("fx", StringComparison.Ordinal)) LightFx.Stop(); // the Ally's own effect (or dark) takes over
        return Task.Run(async () =>
        {
            try
            {
                AllyHid.EnsureAwake(); // without ASUS Optimization, the lights only listen after an introduction
                if (apply()) { if (force) LightLog(key, "ok"); return true; }
                // The light device may have been missed (or reconnected): look again and try once more.
                AllyHid.Rescan();
                await Task.Delay(400);
                if (apply()) { LightLog(key, "ok on the second try"); return true; }
                LightLog(key, "failed: " + AllyHid.Describe());
            }
            catch (Exception ex) { LightLog(key, "error: " + ex.Message); }
            if (_lastLights == key) _lastLights = ""; // so the next tick tries again
            return false;
        });
    }

    /// <summary>SquareDeck's accent color right now (the theme's, or the game's when that's on).</summary>
    private static Color? CurrentAccent()
    {
        var app = System.Windows.Application.Current;
        if (app == null) return null;
        if (app.Dispatcher.CheckAccess()) return (app.Resources["AccentBrush"] as SolidColorBrush)?.Color;
        return app.Dispatcher.Invoke(() => (app.Resources["AccentBrush"] as SolidColorBrush)?.Color);
    }

    private static bool Lights(int level, AllyHid.AuraMode mode, Color one, Color two, AllyHid.AuraSpeed speed)
    {
        bool bright = AllyHid.SetBrightness(level);
        return AllyHid.SetLights(mode, one, two, speed) && bright;
    }

    /// <summary>
    /// The lights are being turned on: if "When the lights are on" has "awake" switched off for how the Ally is powered
    /// right now, the rings (and the Xbox button) would stay dark whatever effect is chosen, so "awake" goes back on,
    /// on battery and plugged in. True when it changed (to say so).
    /// </summary>
    public static bool WakeLights(Settings s)
    {
        if (!s.AllyLightPowerSet) return false;
        if (Battery.IsPluggedIn() ? s.AllyLightAwakePlugged : s.AllyLightAwakeBattery) return false;
        s.AllyLightAwakeBattery = true;
        s.AllyLightAwakePlugged = true;
        return true;
    }

    /// <summary>"Awake" is off for how the Ally is powered now, so the lights stay dark while it's in use.</summary>
    public static bool AwakeOff(Settings s) => s.AllyLightPowerSet && !(Battery.IsPluggedIn() ? s.AllyLightAwakePlugged : s.AllyLightAwakeBattery);

    /// <summary>On or off from a button or the quick menu: off, or back to the chosen effect (one color if none).</summary>
    public static bool ToggleLights()
    {
        var s = _settings!;
        if (s.AllyLights is "" or "off")
        {
            s.AllyLights = s.AllyLightsLastOn.Length > 0 ? s.AllyLightsLastOn : "solid";
            WakeLights(s);
        }
        else
        {
            s.AllyLightsLastOn = s.AllyLights;
            s.AllyLights = "off";
        }
        s.Save();
        ApplyLights(force: true);
        return s.AllyLights != "off";
    }

    /// <summary>
    /// Windows 11's Dynamic Lighting ("Use Dynamic Lighting on my devices"): while it's on, Windows drives the Ally's
    /// rings itself and other apps' writes don't show.
    /// </summary>
    public static bool DynamicLightingOn
    {
        get
        {
            try
            {
                using var key = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Lighting");
                return key?.GetValue("AmbientLightingEnabled") is int on && on != 0;
            }
            catch (Exception) { return false; }
        }
    }

    /// <summary>What the lights were sent and how it went, in lights.log (kept short) for when they don't change.</summary>
    private static void LightLog(string key, string result)
    {
        try
        {
            string path = System.IO.Path.Combine(Settings.DataDir, "lights.log");
            var info = new System.IO.FileInfo(path);
            if (info.Exists && info.Length > 64 * 1024) info.Delete();
            string extra = (DynamicLightingOn ? "  (Windows Dynamic Lighting is on)" : "")
                + (AsusOptimization.Installed && !AsusOptimization.Enabled ? "  (ASUS Optimization is off: SquareDeck introduces itself to the lights)" : "");
            System.IO.File.AppendAllText(path, $"{DateTime.Now:yyyy-MM-dd HH:mm:ss}  {key}  {result}{extra}{Environment.NewLine}");
        }
        catch (Exception) { }
    }

    private static Game? _running;
    private static GameProfile? _runningProfile;
    private static string _runningKey = "";
    private static Color? _runningColor;

    /// <summary>A game started or closed (for "off while playing").</summary>
    public static void SetPlaying(bool playing) => SetRunning(playing ? _running : null, _runningProfile);

    /// <summary>
    /// The game that's running (null when none) and its profile, checked every second or two: game lights follow it.
    /// Its cover's main color is worked out once per game.
    /// </summary>
    public static async void SetRunning(Game? game, GameProfile? profile)
    {
        if (_settings == null || !IsAlly) return;
        string key = game == null ? "" : game.Key + "|" + profile?.Lights + "|" + profile?.LightColor + "|" + profile?.LightColor2 + "|" + profile?.LightPercent + "|" + profile?.VisualMode + "|" + profile?.VisualTemperature;
        bool playing = game != null;
        ApplyGameControllerMode(playing ? profile?.ControllerMode : null);
        if (key == _runningKey && playing == _playing) return;
        bool newGame = game?.Key != _running?.Key;
        if (newGame || !playing) _gameBrightnessSkipped = false;
        // The game's own fan curve, rumble or Xbox light (or back to Settings' when it closes): applied when they change.
        string hardwareKey = playing ? profile?.FanCurve + "|" + profile?.Vibration + "|" + profile?.XboxLightOff : "";
        bool hardwareChanged = hardwareKey != _runningHardware;
        _runningHardware = hardwareKey;
        _runningKey = key;
        _running = game;
        _runningProfile = profile;
        _playing = playing;
        LightFx.InGame = playing;
        ApplyGameVisual(playing ? profile : null);
        if (newGame)
        {
            _runningColor = null;
            if (game?.Actual.Cover is BitmapSource cover)
            {
                ApplyLights(); // straight away with the fallback color, then with the cover's
                try
                {
                    var c = await Task.Run(() => ImageLoader.DominantColor(cover));
                    if (_running?.Key != game.Key) return; // another game since
                    _runningColor = c is Color found ? Vivid(found) : null;
                }
                catch (Exception) { }
            }
        }
        ApplyLights();
        if (hardwareChanged)
        {
            ApplyXboxLight(force: true);
            _ = Task.Run(() => { try { ApplyPower(); ApplyTuning(); } catch (Exception) { } });
        }
    }

    private static string _runningHardware = "";
    private static string _runningVisual = "";
    private static bool _visualTouched;

    /// <summary>
    /// The running game's screen mode (its profile's GameVisual mode and color temperature), or your usual one back
    /// when the game closes. Only when it changes, and never saved as your usual mode.
    /// </summary>
    private static void ApplyGameVisual(GameProfile? profile)
    {
        string key = profile is { VisualMode: not null } || profile is { VisualTemperature: not null } ? profile.VisualMode + "|" + profile.VisualTemperature : "";
        if (key == _runningVisual) return;
        _runningVisual = key;
        if (!VisualModes.Available) return;
        if (key.Length > 0)
        {
            int mode = profile!.VisualMode ?? VisualModes.SavedMode, temp = profile.VisualTemperature ?? VisualModes.SavedTemperature;
            _visualTouched = true;
            _ = Task.Run(() => VisualModes.ApplyAsync(mode, temp, remember: false));
        }
        else if (_visualTouched)
        {
            _visualTouched = false;
            _ = Task.Run(() => VisualModes.ApplyAsync(VisualModes.SavedMode, VisualModes.SavedTemperature, remember: false));
        }
    }

    /// <summary>Applies a game profile's light effect now, while its game runs (after editing the profile).</summary>
    public static void ProfileChanged(Game game, GameProfile? profile)
    {
        if (_running?.Key == game.Key) SetRunning(_running, profile);
    }

    /// <summary>The highlighted game changed (for "the selected game's colors").</summary>
    public static async void ShowGame(Game? game)
    {
        if (_settings?.AllyLights != "game") return;
        try
        {
            Color? color = null;
            if (game?.Cover is BitmapSource cover) color = await Task.Run(() => ImageLoader.DominantColor(cover));
            _gameColor = color is Color c ? Vivid(c) : null;
            ApplyLights();
        }
        catch (Exception) { }
    }

    /// <summary>The theme's accent changed (for "SquareDeck's accent color").</summary>
    public static void AccentChanged()
    {
        if (_settings?.AllyLights == "accent" || StyleLights.On) ApplyLights(); // and a new style's own lights
    }

    // ================================================================ the Xbox button's light

    /// <summary>Only the ROG Xbox Allys have the Xbox button (the commands were checked on the X20).</summary>
    public static bool HasXboxLight => AllyButtons.IsXboxAlly;

    public static readonly (int Level, string Name)[] XboxLightLevels = { (1, "Dim"), (2, "Medium"), (3, "Bright") };

    public static string XboxLightLevelName(int level) =>
        XboxLightLevels.FirstOrDefault(l => l.Level == Math.Clamp(level, 1, 3)).Name ?? "Bright";

    private static string _lastXbox = "";

    /// <summary>
    /// Applies the Xbox button's light settings; repeated identical requests are skipped unless forced. On or off is
    /// kept by the controller; brightness and breathing are re-sent after sleep (the controller forgets them).
    /// </summary>
    public static void ApplyXboxLight(bool force = false)
    {
        var s = _settings;
        if (s == null || !HasXboxLight) return;
        if (s.AllyXboxLight.Length == 0) { _lastXbox = ""; return; } // leave it alone (Armoury Crate SE decides)
        bool on = s.AllyXboxLight == "on";
        bool low = s.AllyXboxLightLowBattery && Battery.GetPercent() is int b && b <= 15 && !Battery.IsPluggedIn();
        bool dark = _playing && (_runningProfile?.XboxLightOff ?? s.AllyXboxLightOffPlaying) && !low;
        int level = dark ? 0 : low ? 3 : Math.Clamp(s.AllyXboxLightLevel, 1, 3);
        bool breathe = !dark && (low || s.AllyXboxLightBreathe);
        ApplyLightPower(force); // on or off is a bit in the lights' power mask
        if (!on) { _lastXbox = "off"; return; }
        string key = $"on{level}{breathe}";
        if (!force && key == _lastXbox) return;
        _lastXbox = key;
        Task.Run(async () =>
        {
            bool Send() => AllyHid.SetXboxLightLevel(level, breathe);
            try
            {
                if (Send()) return;
                AllyHid.Rescan();
                await Task.Delay(400);
                if (Send()) return;
            }
            catch (Exception) { }
            if (_lastXbox == key) _lastXbox = ""; // the next tick tries again
        });
    }

    // ================================================================ when the lights may light (Armoury Crate's power states)

    private static string _lastPower = "";

    /// <summary>
    /// The lights' power mask from Settings > ROG Ally: boot up and shut down, awake (on battery or plugged in, as
    /// SquareDeck re-sends it when the power source changes), sleep, and the Xbox button's glow. Sent only once
    /// something here (or the Xbox button light) has been chosen, so Armoury Crate SE's own setting otherwise stays.
    /// </summary>
    public static AllyHid.LightPower PowerMask(Settings s)
    {
        var mask = (AllyHid.LightPower)0;
        if (s.AllyLightBootShutdown) mask |= AllyHid.LightPower.Boot | AllyHid.LightPower.Shutdown;
        if (Battery.IsPluggedIn() ? s.AllyLightAwakePlugged : s.AllyLightAwakeBattery) mask |= AllyHid.LightPower.Awake;
        if (s.AllyLightSleep) mask |= AllyHid.LightPower.Sleep;
        // The Xbox button glows unless it was switched off (ASUS ships it on).
        if (HasXboxLight && s.AllyXboxLight != "off") mask |= AllyHid.LightPower.XboxButton;
        return mask;
    }

    public static void ApplyLightPower(bool force = false)
    {
        var s = _settings;
        if (s == null || !IsAlly) return;
        // Also while SquareDeck runs an effect: if the mask the controller keeps has "awake" off (from Armoury Crate SE,
        // or an earlier setting), the rings stay dark whatever effect is sent.
        if (!s.AllyLightPowerSet && s.AllyXboxLight.Length == 0 && s.AllyLights is "" or "off") { _lastPower = ""; return; }
        var mask = PowerMask(s);
        string key = ((byte)mask).ToString();
        if (!force && key == _lastPower) return;
        bool xboxBack = _lastPower.Length > 0 && byte.TryParse(_lastPower, out var was) && (was & 0x10) == 0 && mask.HasFlag(AllyHid.LightPower.XboxButton);
        _lastPower = key;
        Task.Run(async () =>
        {
            try
            {
                bool ok = AllyHid.SetLightPower(mask);
                if (!ok) { AllyHid.Rescan(); await Task.Delay(400); ok = AllyHid.SetLightPower(mask); }
                if (!ok && _lastPower == key) _lastPower = "";
                // The Xbox button relit: its brightness and effect again, and the rings' color (as Armoury Crate does).
                if (ok && xboxBack) { _lastXbox = ""; ApplyXboxLight(); }
            }
            catch (Exception) { if (_lastPower == key) _lastPower = ""; }
        });
    }

    // ---------------------------------------------------------------- off after a minute without input, on battery

    private static readonly DispatcherTimer IdleTicker = new() { Interval = TimeSpan.FromSeconds(2) };
    private static bool _idleDark;
    private static readonly uint[] PadPackets = new uint[4];
    private static DateTime _lastPadInput = DateTime.UtcNow;

    [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)]
    private struct LastInputInfo { public uint Size; public uint Time; }

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern bool GetLastInputInfo(ref LastInputInfo info);

    [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)]
    private struct PadState { public uint Packet; public ushort Buttons; public byte L, R; public short LX, LY, RX, RY; }

    [System.Runtime.InteropServices.DllImport("xinput1_4.dll", EntryPoint = "XInputGetState")]
    private static extern uint XInputGetState(uint index, out PadState state);

    /// <summary>Seconds since the last touch, key, mouse move or controller input.</summary>
    private static double IdleSeconds()
    {
        try
        {
            for (uint i = 0; i < 4; i++)
                if (XInputGetState(i, out var pad) == 0 && pad.Packet != PadPackets[i]) { PadPackets[i] = pad.Packet; _lastPadInput = DateTime.UtcNow; }
        }
        catch (Exception) { }
        double sincePad = (DateTime.UtcNow - _lastPadInput).TotalSeconds;
        var info = new LastInputInfo { Size = (uint)System.Runtime.InteropServices.Marshal.SizeOf<LastInputInfo>() };
        double other = GetLastInputInfo(ref info) ? unchecked((uint)Environment.TickCount - info.Time) / 1000.0 : sincePad;
        return Math.Min(sincePad, other);
    }

    private static bool _idleAsking;

    private static async void IdleTick()
    {
        var s = _settings;
        if (s != null && s.AllyLightSyncScreen && s.AllyLights is not ("" or "off"))
        {
            // The screen's brightness can change outside SquareDeck (Windows, the Game Bar, a hardware key): read it
            // every 2 seconds when that's a cheap call, every 10 when it has to go through PowerShell.
            if (SquareDeck.Services.Brightness.ReadsDirect || ++_syncTicks % 5 == 0) SquareDeck.Services.Brightness.Refresh();
            ApplyLights(); // only writes to the controller when the level has changed
        }
        // Only over an effect SquareDeck set ("leave as it is" has no brightness to come back to).
        bool want = s != null && s.AllyLightBatteryIdleOff && s.AllyLights is not ("" or "off") && !Battery.IsPluggedIn();
        if (want)
        {
            if (_idleAsking) return;
            _idleAsking = true;
            try { want = await Task.Run(IdleSeconds) >= 60; } // off the window's thread: controllers answer slowly after sleep
            finally { _idleAsking = false; }
        }
        if (want == _idleDark) return;
        _idleDark = want;
        ApplyLights(force: true); // dark now, or back the moment you touch it
    }

    /// <summary>After sleep the controller comes back with the light at its defaults: put SquareDeck's back.</summary>
    private static void OnPowerModeChanged(object? sender, Microsoft.Win32.PowerModeChangedEventArgs e)
    {
        // Plugged in or unplugged: "awake" may differ between the two.
        if (e.Mode == Microsoft.Win32.PowerModes.StatusChange)
        {
            ApplyLightPower();
            // 10.6.0: the charger was just connected: its animation plays once (the lights go back to your effect after).
            bool plugged = Battery.IsPluggedIn(), was = _wasPlugged;
            _wasPlugged = plugged;
            if (plugged && !was && _settings is { AllyChargeFx: true, AllyLights.Length: > 0 } s) LightFx.PlayCharge(s, s.AllyChargeFxKind ?? "");
            else ApplyLights();
            return;
        }
        if (e.Mode != Microsoft.Win32.PowerModes.Resume) return;
        Task.Run(async () =>
        {
            // Give the controller a moment to start: a report sent too early is taken and then overwritten.
            await Task.Delay(TimeSpan.FromSeconds(3));
            AllyHid.Rescan();
            AllyHid.EnsureAwake(); // the controller forgets the introduction while asleep
            ApplyLightPower(force: true);
            ApplyXboxLight(force: true);
            await Task.Delay(TimeSpan.FromSeconds(5));
            ApplyXboxLight(force: true);
        });
    }

    private static void Tick()
    {
        if (_settings == null) return;
        // Battery level and low-battery pulse follow the battery; the rest only re-applies when something changed.
        ApplyLights();
    }

    // ================================================================ quick buttons

    /// <summary>Silent → Performance → Turbo → Silent. Returns the new mode's name.</summary>
    public static string NextAsusMode()
    {
        var s = _settings!;
        s.AllyAsusMode = s.AllyAsusMode switch { "silent" => "performance", "performance" => "turbo", _ => "silent" };
        s.Save();
        Task.Run(ApplyPower);
        return AsusModes.First(m => m.Id == s.AllyAsusMode).Name;
    }

    /// <summary>Quiet → Balanced → Cool → Full speed → Quiet. Returns the new curve's name.</summary>
    public static string NextFan()
    {
        var s = _settings!;
        s.AllyFan = s.AllyFan switch { "quiet" => "balanced", "balanced" => "cool", "cool" => "max", _ => "quiet" };
        s.Save();
        Task.Run(ApplyPower);
        return FanCurves.First(f => f.Id == s.AllyFan).Name;
    }
}
