using System.Runtime.InteropServices;

namespace SquareDeck.Services;

/// <summary>
/// Inputs the launcher understands. X and Y are the "Details" and "Options" actions; which physical
/// button triggers each of the four face actions is set by <see cref="Hints.Map"/>.
/// </summary>
public enum NavAction { Left, Right, Up, Down, Accept, Back, X, Y, Start, View, LB, RB, LT, RT }

/// <summary>Minimal XInput: d-pad / left stick with hold-to-repeat, face buttons, and rumble.</summary>
public sealed class Gamepad
{
    [StructLayout(LayoutKind.Sequential)]
    private struct XInputGamepad
    {
        public ushort Buttons;
        public byte LeftTrigger, RightTrigger;
        public short ThumbLX, ThumbLY, ThumbRX, ThumbRY;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct XInputState
    {
        public uint PacketNumber;
        public XInputGamepad Gamepad;
        public uint Reserved; // the extended call below writes four extra bytes
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct XInputBattery
    {
        public byte Type, Level;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct XInputVibration
    {
        public ushort LeftMotor, RightMotor;
    }

    [DllImport("xinput1_4.dll")]
    private static extern uint XInputGetState(uint index, out XInputState state);

    [DllImport("xinput1_4.dll")]
    private static extern uint XInputSetState(uint index, ref XInputVibration vibration);

    // Same as XInputGetState but also reports the Guide button. Exported by number only.
    [DllImport("xinput1_4.dll", EntryPoint = "#100")]
    private static extern uint XInputGetStateEx(uint index, out XInputState state);

    [DllImport("xinput1_4.dll")]
    private static extern uint XInputGetBatteryInformation(uint index, byte deviceType, out XInputBattery battery);

    private const ushort DpadUp = 0x0001, DpadDown = 0x0002, DpadLeft = 0x0004, DpadRight = 0x0008;
    private const ushort StartButton = 0x0010, ViewButton = 0x0020, LeftShoulder = 0x0100, RightShoulder = 0x0200;
    private const ushort Guide = 0x0400, A = 0x1000, B = 0x2000, X = 0x4000, Y = 0x8000;
    /// <summary>How far a stick must move to count as a direction in SquareDeck (49% by default; Experimental > Stick check changes it).</summary>
    public static short StickThreshold { get; set; } = 16000;

    // Holding a direction: a short pause, then steady steps that speed up the longer it's held (long lists and rows).
    // Accessibility (Settings > Accessibility > Holding a direction): "normal", "slow" (a longer pause, slower steps
    // that don't speed up) or "off" (one step per press).
    public static string RepeatPace { get; set; } = "normal";
    private static bool Slow => RepeatPace == "slow";
    private static TimeSpan FirstRepeat => TimeSpan.FromMilliseconds(Slow ? 650 : 320);
    private static TimeSpan NextRepeat => TimeSpan.FromMilliseconds(Slow ? 260 : 85);
    private static TimeSpan FastRepeat => TimeSpan.FromMilliseconds(Slow ? 260 : 55);
    private const int RepeatsBeforeFast = 8;
    private int _repeats;

    // Asking an empty controller slot is slow in XInput (it looks for the device each time), and it was done for all
    // four slots sixty times a second on the interface's thread. Empty slots are looked at again once a second.
    private readonly DateTime[] _emptyUntil = new DateTime[4];
    private static readonly TimeSpan EmptyRecheck = TimeSpan.FromSeconds(1);

    private bool _available = true;
    private uint _index;
    private ushort _previous;
    private NavAction? _heldDirection;
    private bool _waitForNeutral;
    private DateTime _nextRepeatAt;
    private int _rumbleToken;
    private bool _extended = true;
    private bool _leftTriggerHeld, _rightTriggerHeld;

    /// <summary>Right stick up/down from the last poll, -1 (down) to 1 (up); 0 inside the dead zone.</summary>
    public double RightStickY { get; private set; }

    /// <summary>Right stick sideways, -1 to 1 (0 inside the dead zone). Used as a mouse in the browser.</summary>
    public double RightStickX { get; private set; }

    /// <summary>True while the right stick is pressed in (R3).</summary>
    public bool RightStickPressed { get; private set; }

    /// <summary>Everything a controller reports, for the controller test page.</summary>
    public readonly record struct RawState(bool Connected, ushort Buttons, byte LeftTrigger, byte RightTrigger,
        short LeftX, short LeftY, short RightX, short RightY);

    /// <summary>Current state of the first connected controller.</summary>
    public RawState GetRaw()
    {
        if (!_available) return default;
        try
        {
            for (uint i = 0; i < 4; i++)
            {
                if (GetState(i, out var state) != 0) continue;
                var p = state.Gamepad;
                return new RawState(true, p.Buttons, p.LeftTrigger, p.RightTrigger, p.ThumbLX, p.ThumbLY, p.ThumbRX, p.ThumbRY);
            }
        }
        catch (Exception) { }
        return default;
    }
    private bool _summonHeld;
    private bool _guideDown, _guideSpoiled;

    private const uint NotConnected = 1167;

    // What the sampler (below) last read. While it runs, only its thread asks the controllers: just after waking from sleep
    // they're connected again, XInput can take seconds to answer, and asking from the window's thread froze SquareDeck.
    private readonly object _statesLock = new();
    private readonly XInputState[] _states = new XInputState[4];
    private readonly uint[] _results = { NotConnected, NotConnected, NotConnected, NotConnected };
    private long _sampledAt, _batteryAt;
    private string? _batteryText;

    private uint GetState(uint index, out XInputState state)
    {
        if (index < 4)
            lock (_statesLock)
                if (_sampledAt != 0)
                {
                    // Not answered for half a second: nothing counts as held.
                    bool stale = Environment.TickCount64 - _sampledAt > 500;
                    state = stale ? default : _states[index];
                    return stale ? NotConnected : _results[index];
                }
        return AskState(index, out state);
    }

    private uint AskState(uint index, out XInputState state)
    {
        var now = DateTime.UtcNow;
        if (index < 4 && now < _emptyUntil[index]) { state = default; return NotConnected; }
        uint result = NotConnected;
        bool done = false;
        if (_extended)
        {
            try { result = XInputGetStateEx(index, out state); done = true; }
            catch (EntryPointNotFoundException) { _extended = false; state = default; }
        }
        else state = default;
        if (!done) result = XInputGetState(index, out state);
        if (index < 4) _emptyUntil[index] = result == NotConnected ? now + EmptyRecheck : DateTime.MinValue;
        return result;
    }

    private static ushort Mask(char button) => button switch { 'A' => A, 'B' => B, 'X' => X, _ => Y };

    // ---------------------------------------------------------------- 9.0.38: presses between polls aren't lost

    // XInput only says what's held at the moment it's asked. Poll runs on the UI thread's timer (every 16 ms, 50 ms
    // while resting), and while the UI is busy (a Settings section being drawn) the timer runs late: a quick tap of B
    // could start and end between two polls and never be seen ("the back button sometimes doesn't work"). A small
    // background thread samples the buttons every 8 ms on its own and keeps every press it sees until Poll takes it.
    private readonly object _latchLock = new();
    private ushort _latched, _samplePrevious;
    private Thread? _sampler;

    /// <summary>Starts the background sampler (once; it stops with the app).</summary>
    public void StartSampler()
    {
        if (_sampler != null || !_available) return;
        _sampler = new Thread(SampleLoop) { IsBackground = true, Name = "SquareDeck controller sampler", Priority = ThreadPriority.AboveNormal };
        _sampler.Start();
    }

    /// <summary>Whether SquareDeck is the one being used (in front): sample fast; otherwise slowly (presses are thrown away then anyway).</summary>
    public bool Fast { get; set; } = true;

    private void SampleLoop()
    {
        while (_available)
        {
            try
            {
                ushort buttons = 0;
                int first = -1;
                for (uint i = 0; i < 4; i++)
                {
                    uint result = AskState(i, out var state); // (empty slots are only asked once a second)
                    lock (_statesLock) { _states[i] = state; _results[i] = result; }
                    if (result != 0) continue;
                    if (first < 0) first = (int)i;
                    var pad = state.Gamepad;
                    buttons |= pad.Buttons;
                    if (pad.ThumbLX < -StickThreshold) buttons |= DpadLeft;
                    if (pad.ThumbLX > StickThreshold) buttons |= DpadRight;
                    if (pad.ThumbLY > StickThreshold) buttons |= DpadUp;
                    if (pad.ThumbLY < -StickThreshold) buttons |= DpadDown;
                }
                ushort down = (ushort)(buttons & ~_samplePrevious);
                _samplePrevious = buttons;
                if (down != 0) lock (_latchLock) _latched |= down;
                lock (_statesLock) _sampledAt = Environment.TickCount64;
                if (Environment.TickCount64 - _batteryAt >= 5000)
                {
                    _batteryAt = Environment.TickCount64;
                    Volatile.Write(ref _batteryText, first < 0 ? null : ReadBattery((uint)first));
                }
            }
            catch (DllNotFoundException) { _available = false; }
            catch (Exception) { }
            Thread.Sleep(Fast ? 8 : 30);
        }
    }

    /// <summary>The presses the sampler saw since the last call (and forgets them).</summary>
    private ushort TakeLatched()
    {
        lock (_latchLock)
        {
            ushort l = _latched;
            _latched = 0;
            return l;
        }
    }

    /// <summary>Call on a timer. Returns actions triggered since the last poll.</summary>
    public IReadOnlyList<NavAction> Poll()
    {
        var actions = new List<NavAction>();
        if (!_available) return actions;

        ushort buttons = 0;
        bool leftTrigger = false, rightTrigger = false;
        RightStickY = 0;
        RightStickX = 0;
        RightStickPressed = false;
        try
        {
            // Every connected controller counts, not just the first: while a game runs, Steam (or another tool) can
            // add a virtual controller in front of the real one, and the first slot may then never move.
            bool found = false;
            for (uint i = 0; i < 4; i++)
            {
                if (GetState(i, out var state) != 0) continue;
                var pad = state.Gamepad;
                buttons |= pad.Buttons;
                leftTrigger |= pad.LeftTrigger > 120;
                rightTrigger |= pad.RightTrigger > 120;
                if (RightStickY == 0 && Math.Abs((int)pad.ThumbRY) > 9000) RightStickY = pad.ThumbRY / 32767.0;
                if (RightStickX == 0 && Math.Abs((int)pad.ThumbRX) > 9000) RightStickX = pad.ThumbRX / 32767.0;
                RightStickPressed |= (pad.Buttons & 0x0080) != 0;
                if (pad.ThumbLX < -StickThreshold) buttons |= DpadLeft;
                if (pad.ThumbLX > StickThreshold) buttons |= DpadRight;
                if (pad.ThumbLY > StickThreshold) buttons |= DpadUp;
                if (pad.ThumbLY < -StickThreshold) buttons |= DpadDown;
                if (!found || pad.Buttons != 0) _index = i; // the one being used (for rumble and the battery)
                found = true;
            }
        }
        catch (Exception e) when (e is DllNotFoundException or EntryPointNotFoundException)
        {
            _available = false;
            return actions;
        }

        // Pressed since the last poll: held now and not before, or tapped and let go in between (seen by the sampler).
        ushort latched = TakeLatched();
        ushort pressed = (ushort)((buttons | latched) & ~_previous);
        _previous = buttons;

        // Face buttons follow the user's mapping (Settings > Controller buttons).
        if ((pressed & Mask(Hints.Select)) != 0) actions.Add(NavAction.Accept);
        if ((pressed & Mask(Hints.Back)) != 0) actions.Add(NavAction.Back);
        if ((pressed & Mask(Hints.Details)) != 0) actions.Add(NavAction.X);
        if ((pressed & Mask(Hints.Options)) != 0) actions.Add(NavAction.Y);
        if ((pressed & StartButton) != 0) actions.Add(NavAction.Start);
        if ((pressed & ViewButton) != 0) actions.Add(NavAction.View);
        if ((pressed & LeftShoulder) != 0) actions.Add(NavAction.LB);
        if ((pressed & RightShoulder) != 0) actions.Add(NavAction.RB);

        // Triggers are analog, so treat a firm squeeze as a press.
        if (leftTrigger && !_leftTriggerHeld) actions.Add(NavAction.LT);
        if (rightTrigger && !_rightTriggerHeld) actions.Add(NavAction.RT);
        _leftTriggerHeld = leftTrigger;
        _rightTriggerHeld = rightTrigger;

        NavAction? direction =
            (buttons & DpadLeft) != 0 ? NavAction.Left :
            (buttons & DpadRight) != 0 ? NavAction.Right :
            (buttons & DpadUp) != 0 ? NavAction.Up :
            (buttons & DpadDown) != 0 ? NavAction.Down : null;

        var now = DateTime.UtcNow;
        if (direction == null && !_waitForNeutral && _heldDirection == null)
        {
            // A quick tap of the d-pad (or flick of the stick), already let go: one move.
            NavAction? tapped =
                (pressed & DpadLeft) != 0 ? NavAction.Left :
                (pressed & DpadRight) != 0 ? NavAction.Right :
                (pressed & DpadUp) != 0 ? NavAction.Up :
                (pressed & DpadDown) != 0 ? NavAction.Down : null;
            if (tapped != null) actions.Add(tapped.Value);
        }
        if (direction == null)
        {
            _heldDirection = null;
            _waitForNeutral = false;
        }
        else if (_waitForNeutral)
        {
            // Direction was already held when we regained focus; ignore until released.
        }
        else if (direction != _heldDirection)
        {
            _heldDirection = direction;
            _repeats = 0;
            _nextRepeatAt = now + FirstRepeat;
            actions.Add(direction.Value);
        }
        else if (RepeatPace != "off" && now >= _nextRepeatAt)
        {
            _repeats++;
            _nextRepeatAt = now + (_repeats >= RepeatsBeforeFast ? FastRepeat : NextRepeat);
            actions.Add(direction.Value);
        }

        return actions;
    }

    /// <summary>Forget held buttons, e.g. after the window was in the background.</summary>
    public void Reset()
    {
        _previous = 0xFFFF; // treat everything as already held so nothing fires on return
        TakeLatched();      // and nothing pressed meanwhile (over a game) counts either
        _heldDirection = null;
        _waitForNeutral = true;
        _leftTriggerHeld = _rightTriggerHeld = true;
        RightStickY = 0;
    }

    /// <summary>
    /// For use while the launcher is in the background: true once each time the Guide button,
    /// or View and Menu together, is pressed.
    /// </summary>
    /// <summary>"default" (Guide, or View + Menu), "guide", "view+menu", "l3+r3" or "lb+rb+view".</summary>
    public string SummonCombo { get; set; } = "default";

    /// <summary>True when the summon shortcut is the Guide button on its own (not a combination).</summary>
    private bool GuideSummons => SummonCombo is "guide" or "default";

    private bool SummonHeld(ushort b)
    {
        const ushort LeftStick = 0x0040, RightStick = 0x0080;
        bool Both(ushort x, ushort y) => (b & x) != 0 && (b & y) != 0;
        return SummonCombo switch
        {
            "guide" => false, // handled on release, see PollSummon
            "view+menu" => Both(StartButton, ViewButton),
            "l3+r3" => Both(LeftStick, RightStick),
            "lb+rb+view" => Both(LeftShoulder, RightShoulder) && (b & ViewButton) != 0,
            _ => Both(StartButton, ViewButton)
        };
    }

    private DateTime? _comboSince;
    private bool _comboFired;

    /// <summary>
    /// True once when exactly these buttons ("view+rb", "l3+r3"…) have been held together for half a second: long enough
    /// not to happen by accident in a game, and never as part of a bigger combination.
    /// </summary>
    public bool PollCombo(string combo)
    {
        const ushort LeftStick = 0x0040, RightStick = 0x0080;
        ushort want = combo switch
        {
            "view+rb" => ViewButton | RightShoulder,
            "view+lb" => ViewButton | LeftShoulder,
            "view+y" => ViewButton | Y,
            "menu+rb" => StartButton | RightShoulder,
            "l3+r3" => LeftStick | RightStick,
            "lb+rb+menu" => LeftShoulder | RightShoulder | StartButton,
            _ => 0
        };
        if (want == 0 || !_available) { ForgetCombo(); return false; }
        ushort held = 0;
        try
        {
            for (uint i = 0; i < 4; i++)
                if (GetState(i, out var state) == 0) held |= state.Gamepad.Buttons;
        }
        catch (Exception e) when (e is DllNotFoundException or EntryPointNotFoundException)
        {
            _available = false;
            return false;
        }
        if (held != want) { ForgetCombo(); return false; }
        _comboSince ??= DateTime.UtcNow;
        if (_comboFired || DateTime.UtcNow - _comboSince < TimeSpan.FromMilliseconds(500)) return false;
        _comboFired = true; // once, until they're let go
        return true;
    }

    public void ForgetCombo() { _comboSince = null; _comboFired = false; }

    public bool PollSummon()
    {
        if (!_available) return false;
        bool held = false, guideTap = false;
        try
        {
            ushort b = 0;
            bool trigger = false, any = false;
            for (uint i = 0; i < 4; i++)
            {
                if (GetState(i, out var state) != 0) continue;
                b |= state.Gamepad.Buttons;
                trigger |= state.Gamepad.LeftTrigger > 120 || state.Gamepad.RightTrigger > 120;
                any = true;
            }
            if (any)
            {
                held = SummonHeld(b);
                guideTap = GuideTapped(b, trigger);
            }
        }
        catch (Exception e) when (e is DllNotFoundException or EntryPointNotFoundException)
        {
            _available = false;
            return false;
        }

        bool fired = held && !_summonHeld;
        _summonHeld = held;
        return fired || guideTap;
    }

    /// <summary>
    /// The Guide button counts only when pressed and released on its own. Held with another button it is one of
    /// Windows' Game Bar shortcuts (Guide + Y takes a screenshot, Guide + X records...), and opening the quick menu
    /// there put SquareDeck in front of the game, so the capture was named "SquareDeck" instead of the game.
    /// </summary>
    private bool GuideTapped(ushort b, bool trigger)
    {
        if (!GuideSummons) { _guideDown = false; return false; }
        bool guide = (b & Guide) != 0;
        if (guide)
        {
            if (!_guideDown) { _guideDown = true; _guideSpoiled = false; }
            if ((b & ~Guide) != 0 || trigger) _guideSpoiled = true; // another button with it: Game Bar's, not ours
            return false;
        }
        if (!_guideDown) return false;
        _guideDown = false;
        return !_guideSpoiled;
    }

    /// <summary>Battery of the first connected controller: "Wired", "Full", "Medium", "Low", "Empty", or null.</summary>
    public string? GetBattery()
    {
        if (!_available) return null;
        if (_sampler != null) return Volatile.Read(ref _batteryText); // read by the sampler every few seconds
        try
        {
            for (uint i = 0; i < 4; i++)
                if (GetState(i, out _) == 0) return ReadBattery(i);
        }
        catch (Exception) { }
        return null;
    }

    private static string? ReadBattery(uint index)
    {
        if (XInputGetBatteryInformation(index, 0, out var battery) != 0) return null;
        return battery.Type switch
        {
            1 => "Wired",
            2 or 3 => battery.Level switch { 0 => "Empty", 1 => "Low", 2 => "Medium", _ => "Full" },
            _ => null
        };
    }

    /// <summary>
    /// A pattern of taps on each motor separately: the left one is the heavy, low rumble, the right one the light, quick
    /// buzz. Each step is (left %, right %, milliseconds); 0 and 0 is a pause. Strength is scaled like <see cref="Pulse"/>.
    /// </summary>
    /// <remarks>
    /// 9.2.5: timed away from the screen's own thread. The motors were switched off by the same thread that builds
    /// pages, so whenever a page took a while to open (a game's details, a long list) the rumble kept going until the
    /// page had finished loading.
    /// </remarks>
    public void Taps(int percent, params (int Left, int Right, int Ms)[] steps)
    {
        if (!_available || percent <= 0 || steps.Length == 0) return;
        double level = Math.Clamp(percent, 1, 100) / 100.0;
        ushort Scale(int p) => (ushort)(65535 * Math.Clamp(p, 0, 100) / 100.0 * level * level * 0.75);
        int token = Interlocked.Increment(ref _rumbleToken);
        uint index = _index;
        _ = Task.Run(async () =>
        {
            try
            {
                foreach (var (left, right, ms) in steps)
                {
                    NoteRumble(Math.Max(left, right) / 100.0 * level, ms);
                    var v = new XInputVibration { LeftMotor = Scale(left), RightMotor = Scale(right) };
                    XInputSetState(index, ref v);
                    await Task.Delay(ms).ConfigureAwait(false);
                    if (token != Volatile.Read(ref _rumbleToken)) return; // a newer pulse owns the motors now
                }
                var off = new XInputVibration();
                XInputSetState(index, ref off);
            }
            catch (Exception)
            {
                _available = false;
            }
        });
    }

    private static double _rumbleLevel;
    private static long _rumbleUntil;

    private static void NoteRumble(double level, int milliseconds)
    {
        Volatile.Write(ref _rumbleLevel, Math.Clamp(level, 0, 1));
        Volatile.Write(ref _rumbleUntil, Environment.TickCount64 + Math.Max(milliseconds, 60));
    }

    /// <summary>10.1.0: how hard SquareDeck itself is shaking the controller right now, 0 to 1 (the Earthquake lights follow it).</summary>
    public static double RumbleNow => Environment.TickCount64 <= Volatile.Read(ref _rumbleUntil) ? Volatile.Read(ref _rumbleLevel) : 0;

    /// <summary>A short, light rumble on the controller last seen by <see cref="Poll"/>.</summary>
    /// <param name="percent">Strength, 1 to 100.</param>
    public void Pulse(int milliseconds = 45, int percent = 60)
    {
        if (!_available || percent <= 0) return;
        // Squared so the low end of the slider is gentle; 60 lands on the original strength.
        double level = Math.Clamp(percent, 1, 100) / 100.0;
        ushort strength = (ushort)(65535 * level * level * 0.6);
        NoteRumble(level, milliseconds);
        int token = Interlocked.Increment(ref _rumbleToken);
        uint index = _index;
        // Timed away from the screen's own thread (see Taps): a busy page can't hold the motors on.
        _ = Task.Run(async () =>
        {
            try
            {
                var on = new XInputVibration { LeftMotor = strength, RightMotor = strength };
                XInputSetState(index, ref on);
                await Task.Delay(milliseconds).ConfigureAwait(false);
                if (token != Volatile.Read(ref _rumbleToken)) return; // a newer pulse owns the motors now
                var off = new XInputVibration();
                XInputSetState(index, ref off);
            }
            catch (Exception)
            {
                _available = false;
            }
        });
    }
}
