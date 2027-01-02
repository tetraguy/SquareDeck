using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Microsoft.Win32;
using SquareDeck.Services;
using Windows.Devices.Radios;

namespace SquareDeck.Screens;

// The Settings page, continued: the handheld's own section and its hardware (split out of SettingsScreens.cs in 9.2.7; same class).
public sealed partial class SettingsScreen
{
    // ---------------------------------------------------------------- <model> Specific Settings

    /// <summary>Where the TDP settings are: the handheld's own section on a handheld, Power and performance elsewhere.</summary>
    public static string TdpPlace => Handheld.IsHandheld ? Handheld.DisplayName : "Gaming";


    // ---------------------------------------------------------------- the handheld's own section
    //
    // One place for everything about this device, as a hub of groups (each opens on its own): Performance, Processor
    // tuning, Fans and temperature, Lights, Controller, Buttons, Battery, Screen, This device and Advanced: TDP and the
    // ASUS modes, fan curves, the RGB rings,
    // the controller's firmware settings (rumble strength, stick and trigger dead zones, M1 / M2, mouse mode), the
    // charge limit, and the screen's refresh rate and resolution.



    /// <summary>Saves a setting, applies it, and redraws.</summary>
    /// <summary>The X20's eight zones, each its own color, until OK; then the lights go back.</summary>
    private async Task TestEightZonesAsync()
    {
        LightFx.Stop();
        Color[] colors =
        {
            Color.FromRgb(255, 0, 0), Color.FromRgb(255, 110, 0), Color.FromRgb(255, 230, 0), Color.FromRgb(0, 230, 60),
            Color.FromRgb(0, 220, 255), Color.FromRgb(0, 60, 255), Color.FromRgb(170, 0, 255), Color.FromRgb(255, 255, 255),
        };
        bool ok = await Task.Run(() => AllyHid.TestX20Zones(colors));
        await Host.AskAsync("8-zone test", ok
            ? "Zones 1 to 8 are lit: red, orange, yellow, green, cyan, blue, purple, white. Note which LED shows which color (and if some stay dark), then choose OK to put your lights back."
            : "The controller didn't take the test.", "OK");
        AllyControl.ApplyLights(force: true);
    }

    private void AllySave(Action change, Action? apply = null)
    {
        change();
        Host.Settings.Save();
        apply?.Invoke();
        Rebuild();
    }

    private async void AllyPick<T>(string title, T[] options, Func<T, string> name, Action<T> store, Action? apply = null)
    {
        int choice = await Host.AskAsync(title, null, options.Select(name).ToArray());
        if (choice < 0 || choice >= options.Length) return;
        AllySave(() => store(options[choice]), apply);
    }

    /// <summary>The ROG Ally family's own hardware: fans, lights, the controller's firmware, buttons and battery care.</summary>
    private void BuildAllyHardware(Settings s)
    {
        bool acpi = AsusAcpi.Available;
        bool lights = AllyHid.HasLights;
        bool pad = AllyHid.HasController;

        // ---- Fans and temperature
        // 9.0.12: small groups, so each tab of the Armoury Crate style pages can take just the ones it shows.
        AddHeader("Display");
        AddFeaturePage("visualmodes", "Visual modes", "ASUS GameVisual screen modes and color temperature, with AMD's OLED Power Optimization handled");
        AddHeader("Processor cores");
        AddFeaturePage("cpucores", "CPU core configuration", "How many P-cores and E-cores are enabled (after a restart)");
        AddHeader("Corner logo");
        string rog = Ui.RogFooter;
        AddRow("ROG logo in the corner", rog switch { "auto" => "On", "white" => "White", "black" => "Black", _ => "Off" }, "\uE7FC", click: async () =>
        {
            string now = Ui.RogFooter;
            string Mark(string id, string name) => (now == id ? "\u2713 " : "") + name;
            int pick = await Host.AskAsync("ROG logo in the corner", "The ROG logo in the bottom-left corner, instead of the controller icon.",
                Mark("off", "Off (the controller icon)"), Mark("auto", "On, in the text color"), Mark("white", "White"), Mark("black", "Black"));
            if (pick < 0) return;
            Ui.RogFooter = pick switch { 1 => "auto", 2 => "white", 3 => "black", _ => "off" };
            Host.RefreshFooterIcon();
            Rebuild();
        }, subtitle: "On Home and the Switch 2 style pages. Black suits a white background or footer; \u201COn\u201D follows your UI style");

        AddHeader("Fans and temperature");
        var fan = AllyControl.FanCurves.FirstOrDefault(f => f.Id == s.AllyFan);
        AddRow("Fan curve", fan.Name ?? "Leave as it is", "\uE9CA",
            click: () => AllyPick("Fan curve", AllyControl.FanChoices, f => f.Name + (f.About.Length > 0 ? "  ·  " + f.About : ""), f => s.AllyFan = f.Id, () => Task.Run(AllyControl.ApplyPower)),
            subtitle: string.IsNullOrEmpty(fan.About) ? "How fast the fans spin as it warms up" : fan.About);
        AddFeaturePage("fancurve", "Custom fan curve", "Draw your own: the fan speed at each of eight temperatures, then pick Custom above");
        if (acpi)
        {
            var now = new List<string>();
            if (AsusAcpi.FanRpm(AsusAcpi.CpuFan) is int rpm) now.Add(rpm.ToString("N0") + " RPM");
            if (AsusAcpi.FanPercent() is int pct) now.Add(pct + "%");
            if (now.Count > 0) AddRow("Fans now", string.Join("  ·  ", now), "\uE72C", click: Rebuild, subtitle: "Select to refresh. My Device shows them live, with the temperature");
        }
        else AddNote("SquareDeck couldn't reach ASUS's firmware driver (ATKACPI, installed with Armoury Crate SE or the MyASUS drivers), so the operating mode, fans and charge limit can't be changed.");

        // ---- Graphics memory (VRAM). 10.6.3: changed here through the AMD driver where it offers Variable Graphics Memory
        // (the driver restarts the device); elsewhere shown here and changed in Armoury Crate SE or the UEFI setup.
        AddHeader("Graphics memory (VRAM)");
        if (AllyVram.CanChange)
            AddRow("Memory assigned to the graphics", AllyVram.SettingText(), "\uE7F4", click: async () => { await AllyVram.ChangeAsync(Host); if (Host.IsTop(this)) Rebuild(); },
                subtitle: "Auto, 4, 6, 8 or 12 GB. More helps texture-heavy games and leaves less for Windows. The device restarts to apply it");
        else
            AddRow("Assigned to the graphics now", AllyVram.CurrentText(), "\uE7F4", click: Rebuild,
                subtitle: "Auto, 4, 6, 8, 12 or 16 GB depending on the model. More helps texture-heavy games and leaves less for Windows");
        AddRow("Change it in Armoury Crate SE", null, "\uE8A7", click: () => ProcessUtil.Open("asusac://"),
            subtitle: "Settings > Operating mode > GPU settings > Memory assigned to GPU. It takes effect after a restart");
        AddRow("Restart into the UEFI setup", null, "\uE777", click: async () =>
            {
                if (await Host.AskAsync("Restart into the UEFI setup?", "Save what you're doing first. In the setup, look under Advanced for \"UMA frame buffer size\" (Auto, or a size in GB), then save and exit.", "Cancel", "Restart") != 1) return;
                var result = await AllyVram.RestartToSetupAsync();
                if (result.Contains("declined")) Host.ShowToast("ROG ALLY", "Not restarted", result, "", "info");
            },
            subtitle: "The same setting, before Windows starts. Windows asks first");
        AddNote(AllyVram.CanChange
            ? "Changed through the AMD driver, the same way AMD Software does it. The two rows above are the other places the same setting lives."
            : "The AMD driver on this device doesn't offer this setting to apps (it needs a recent Radeon driver and a processor AMD supports it on), so it's changed in Armoury Crate SE or the UEFI setup. SquareDeck doesn't write it to the firmware itself: a wrong value can stop the Ally from starting.");

        // ---- Lights
        AddHeader("Lights");
        if (!lights) AddNote("SquareDeck couldn't find the Ally's light controller. These settings apply once it's found.");
        if (AsusOptimization.Installed && !AsusOptimization.Enabled)
            AddRow("ASUS Optimization is off", "Switch on anyway", "\uE7BA", click: async () =>
            {
                var error = await AsusOptimization.SetEnabledAsync(true);
                if (error != null) await Host.AskAsync("ASUS Optimization", error, "OK");
                else { AllyControl.ApplyLights(force: true); AllyControl.ApplyXboxLight(force: true); }
                Rebuild();
            }, subtitle: "SquareDeck now introduces itself to the lights and buttons without it. If they still don't change, switch it back on. Windows asks for permission");
        if (s.AllyLights is not ("" or "off") && AllyControl.AwakeOff(s))
            AddNote("The lights are dark: \"Awake\" is off under When the lights are on (" + (Battery.IsPluggedIn() ? "plugged in" : "on battery") + "). Turn it on there, or choose the effect again.");
        if (AllyControl.DynamicLightingOn)
            AddRow("Windows' Dynamic Lighting is on", "Open", "\uE7BA", click: () => ProcessUtil.Open("ms-settings:personalization-lighting"),
                subtitle: "It takes over the Ally's lights, so SquareDeck's changes don't show. Turn off \"Use Dynamic Lighting on my devices\"");
        if (s.AllyLights.Length == 0) AddNote("The lights are left as they are. Choose an effect and SquareDeck takes them over.");
        var mode = AllyControl.LightModes.FirstOrDefault(m => m.Id == s.AllyLights);
        AddFeature("stylelights"); // out of Experimental in 8.5.102, off unless you turn it on
        AddRow("Effect", mode.Name ?? "Leave as it is", "\uE781", click: () => _ = ChooseLightEffectAsync(),
            subtitle: string.IsNullOrEmpty(mode.About) ? "The rings around the sticks" : mode.About);
        AddRow("Surprise me", null, "\uE8B1", click: () => AllySave(() =>
        {
            var (fx, one, two) = AllyControl.Surprise();
            s.AllyLights = fx; s.AllyLightColor = one; s.AllyLightColor2 = two;
        }, () => AllyControl.ApplyLights(force: true)), subtitle: "A random effect with two colors that go together. Press again for another");
        // 10.6.0: an animation on the stick lights when the charger is connected.
        AddRow("Animation when the charger is connected", OnOff(s.AllyChargeFx), "\uE83E", click: () => AllySave(() => s.AllyChargeFx = !s.AllyChargeFx),
            subtitle: s.AllyLights.Length == 0 ? "Needs an effect chosen above: SquareDeck leaves the lights alone until then"
                                               : "The stick lights play a short animation when you plug in the charger, then go back to your effect");
        if (s.AllyChargeFx)
        {
            var charge = LightFx.ChargeEffects.FirstOrDefault(e => e.Id == s.AllyChargeFxKind);
            AddRow("Charger animation", charge.Name ?? LightFx.ChargeEffects[0].Name, "\uE945", click: () => _ = ChooseChargeAnimationAsync(),
                subtitle: charge.About ?? LightFx.ChargeEffects[0].About);
        }
        if (LightFx.UsesColor(s.AllyLights) && s.AllyLights.Length > 0)
        {
            bool sticks = s.AllyLights == "sticks";
            AddRow(sticks ? "Left stick color" : "Color", AllyControlScreen.ColorName(s.AllyLightColor), "\uE790",
                click: () => Host.Push(new LedColorScreen(sticks ? "Left stick color" : "Light color", s.AllyLightColor,
                    hex => { s.AllyLightColor = hex; s.Save(); AllyControl.ApplyLights(force: true); })));
            if (LightFx.UsesSecondColor(s.AllyLights))
                AddRow(sticks ? "Right stick color" : "Second color", AllyControlScreen.ColorName(s.AllyLightColor2), "\uE790",
                    click: () => Host.Push(new LedColorScreen(sticks ? "Right stick color" : "Second light color", s.AllyLightColor2,
                        hex => { s.AllyLightColor2 = hex; s.Save(); AllyControl.ApplyLights(force: true); })));
        }
        if (LightFx.UsesSpeed(s.AllyLights))
            AddRow("Speed", AllyControl.Speeds.FirstOrDefault(x => x.Id == s.AllyLightSpeed).Name ?? "Medium", "\uE916",
                click: () => AllySave(() => s.AllyLightSpeed = s.AllyLightSpeed switch { "slow" => "medium", "medium" => "fast", _ => "slow" }, () => AllyControl.ApplyLights(force: true)));
        if (s.AllyLights is not ("" or "off"))
        {
            AddRow("Brightness", s.AllyLightSyncScreen ? "Same as the screen" : AllyControl.BrightnessPercent(s) + "%", "\uE706",
                click: () => AllyPick("Brightness", AllyControl.Brightness, b => b + "%", b => s.AllyLightPercent = b, () => AllyControl.ApplyLights(force: true)));
            AddRow("Match the screen brightness", OnOff(s.AllyLightSyncScreen), "\uE793",
                click: () => AllySave(() => s.AllyLightSyncScreen = !s.AllyLightSyncScreen, () => { Brightness.Prefetch(); AllyControl.ApplyLights(force: true); }),
                subtitle: "The thumbstick lights dim and brighten with the screen, instead of the brightness above");
            AddRow("Off while playing", OnOff(s.AllyLightsOffPlaying), "\uE768",
                click: () => AllySave(() => s.AllyLightsOffPlaying = !s.AllyLightsOffPlaying, () => AllyControl.ApplyLights(force: true)),
                subtitle: AllyControl.AutoGameLights(s) ? "Game lights are on, so they win: turn those off to use this" : "Saves a little battery; they come back when the game closes");
        }
        AddRow("Game lights while playing", OnOff(s.AllyGameLights), "\uE7FC",
            click: () => AllySave(() => s.AllyGameLights = !s.AllyGameLights, () => AllyControl.ApplyLights(force: true)),
            subtitle: s.AllyLights == "ambilight" ? "Ambilight is your effect, so the lights follow the screen while you play; this is for the other effects" : "The game's colors from its cover, or the effect in its game profile");
        AddRow("Flash the lights for notifications", OnOff(s.AllyNotifyFlash), "\uEA8F",
            click: () => AllySave(() => s.AllyNotifyFlash = !s.AllyNotifyFlash),
            subtitle: "A short flash when a notification pops up: a download finishing, an achievement");
        AddRow("Pulse red when the battery is low", OnOff(s.AllyLowBatteryFlash), "\uEBA0",
            click: () => AllySave(() => s.AllyLowBatteryFlash = !s.AllyLowBatteryFlash, () => AllyControl.ApplyLights(force: true)),
            subtitle: "At 15% or less, until you plug in");
        if (AllyHid.X20EightZones)
            AddRow("Test the 8 zones", null, "\uE9D9", click: () => _ = TestEightZonesAsync(),
                subtitle: "Lights the X20's eight zones in red, orange, yellow, green, cyan, blue, purple and white, so you can see which LED is which");
        AddRow("Lights react to achievements and downloads", OnOff(s.AllyLightReactions), "\uE7E8",
            click: () => AllySave(() => s.AllyLightReactions = !s.AllyLightReactions, () => AllyControl.ApplyLights(force: true)),
            subtitle: "A gold sweep when you unlock an achievement, a green pulse when a download or update finishes");
        if (s.AllyLights is not ("" or "off") && AsusOptimization.Running)
            AddNote("ASUS Optimization is running, and it can put its own light color back for a moment now and then (a flash over your effect). If you see that, turn the lights off in Armoury Crate SE, or switch the service off below.");

        // ---- When the lights may light (Armoury Crate SE's power states)
        AddHeader("When the lights are on");
        void Power(string label, bool on, Action flip, string subtitle) =>
            AddRow(label, OnOff(on), "\uE7E8", subtitle: subtitle,
                click: () => AllySave(() => { flip(); s.AllyLightPowerSet = true; }, () => { AllyControl.ApplyLightPower(force: true); AllyControl.ApplyLights(force: true); }));
        if (!s.AllyLightPowerSet) AddNote("Armoury Crate SE's settings apply until you change one here.");
        Power("Boot up and shut down", s.AllyLightBootShutdown, () => s.AllyLightBootShutdown = !s.AllyLightBootShutdown, "While it starts and while it turns off");
        Power("Awake, on battery", s.AllyLightAwakeBattery, () => s.AllyLightAwakeBattery = !s.AllyLightAwakeBattery, "While you use it unplugged");
        if (s.AllyLightAwakeBattery)
            AddRow("Off after a minute without input", OnOff(s.AllyLightBatteryIdleOff), "\uE916",
                click: () => AllySave(() => s.AllyLightBatteryIdleOff = !s.AllyLightBatteryIdleOff, () => AllyControl.ApplyLights(force: true)),
                subtitle: s.AllyLights is "" or "off" ? "On battery. Works with an effect chosen above" : "On battery: they come back the moment you touch it");
        Power("Awake, plugged in", s.AllyLightAwakePlugged, () => s.AllyLightAwakePlugged = !s.AllyLightAwakePlugged, "While it's charging or on the charger");
        Power("Sleep", s.AllyLightSleep, () => s.AllyLightSleep = !s.AllyLightSleep, "While it sleeps");

        // ---- The Xbox button's light (ROG Xbox Ally)
        if (AllyControl.HasXboxLight)
        {
            AddHeader("Xbox button light");
            var states = new[] { ("", "Leave as it is"), ("on", "On"), ("off", "Off") };
            AddRow("Light", states.FirstOrDefault(x => x.Item1 == s.AllyXboxLight).Item2 ?? "Leave as it is", "\uE7FC",
                click: () => AllyPick("Xbox button light", states, x => x.Item2, x => { s.AllyXboxLight = x.Item1; if (x.Item1 == "on") AllyControl.WakeLights(s); }, () => AllyControl.ApplyXboxLight(force: true)),
                subtitle: s.AllyXboxLight.Length == 0 ? "Armoury Crate SE (or the last setting) decides" : "The green glow in the Xbox button");
            if (s.AllyXboxLight == "on")
            {
                AddRow("Brightness", AllyControl.XboxLightLevelName(s.AllyXboxLightLevel), "\uE706",
                    click: () => AllyPick("Xbox button brightness", AllyControl.XboxLightLevels, l => l.Name, l => s.AllyXboxLightLevel = l.Level, () => AllyControl.ApplyXboxLight(force: true)),
                    subtitle: "Bright is how ASUS ships it");
                AddRow("Effect", s.AllyXboxLightBreathe ? "Breathing" : "Steady", "\uE790",
                    click: () => AllySave(() => s.AllyXboxLightBreathe = !s.AllyXboxLightBreathe, () => AllyControl.ApplyXboxLight(force: true)),
                    subtitle: "Steady, or a slow fade in and out");
                AddRow("Off while playing", OnOff(s.AllyXboxLightOffPlaying), "\uE768",
                    click: () => AllySave(() => s.AllyXboxLightOffPlaying = !s.AllyXboxLightOffPlaying, () => AllyControl.ApplyXboxLight(force: true)),
                    subtitle: "Keeps it out of the corner of your eye; it comes back when the game closes");
                AddRow("Breathe when the battery is low", OnOff(s.AllyXboxLightLowBattery), "\uE851",
                    click: () => AllySave(() => s.AllyXboxLightLowBattery = !s.AllyXboxLightLowBattery, () => AllyControl.ApplyXboxLight(force: true)),
                    subtitle: "At 15% or less, bright and breathing, until you plug in");
            }
        }

        // ---- Controller: the built-in controller's own firmware settings (they work in every game). 9.0.13: each side
        // on its own, as in Armoury Crate (the right side follows the left until it's changed).
        static int Right(int right, int left) => right < 0 ? left : right;
        int vibR = Right(s.AllyVibrationR, s.AllyVibration);
        int lsIn = s.AllyStickInner, lsOut = s.AllyStickOuter, rsIn = Right(s.AllyStickInnerR, s.AllyStickInner), rsOut = Right(s.AllyStickOuterR, s.AllyStickOuter);
        int ltIn = s.AllyTriggerInner, ltOut = s.AllyTriggerOuter, rtIn = Right(s.AllyTriggerInnerR, s.AllyTriggerInner), rtOut = Right(s.AllyTriggerOuterR, s.AllyTriggerOuter);
        void Tune(Action change) => AllySave(change, () => Task.Run(AllyControl.ApplyTuning));
        async Task Strength(string title, int value, Action<int> store)
        {
            var dialog = new SliderDialog(title, "How strongly this side of the built-in controller vibrates, in every game. ASUS's default is 100%.",
                "Strength", "\uE7FC", value, null, 0, 100, v => v == 0 ? "Off" : v + "%");
            Host.Push(dialog);
            int v = await dialog.Result;
            Tune(() => store(Math.Clamp(v, 0, 100)));
        }

        AddHeader("Vibration");
        if (!pad) AddNote("SquareDeck couldn't find the Ally's controller settings device. These settings apply once it's found.");
        AddRow("Left side vibration", s.AllyVibration == 0 ? "Off" : s.AllyVibration + "%", "\uE7FC",
            click: () => _ = Strength("Left side vibration", s.AllyVibration, v => { if (s.AllyVibrationR < 0) s.AllyVibrationR = s.AllyVibration; s.AllyVibration = v; }),
            subtitle: "The left motor's strength, for every game. SquareDeck's menu buzz is in Controller");
        AddRow("Right side vibration", vibR == 0 ? "Off" : vibR + "%", "\uE7FC",
            click: () => _ = Strength("Right side vibration", vibR, v => s.AllyVibrationR = v), subtitle: "The right motor's strength");

        void Stick(string name, bool left)
        {
            AddHeader(name);
            if (!pad) AddNote("SquareDeck couldn't find the Ally's controller settings device. These settings apply once it's found.");
            int inner = left ? lsIn : rsIn, outer = left ? lsOut : rsOut, adz = left ? s.AllyAdzL : s.AllyAdzR;
            var curve = AllyControl.ParseCurve(left ? s.AllyCurveL : s.AllyCurveR);
            string curveName = AllyControl.CurvePresets.FirstOrDefault(p => p.Curve.SequenceEqual(curve)).Name ?? "Custom";
            AddRow("Response curve", curveName.Split(':')[0], "\uE9D9", click: () => Host.Push(new ResponseCurveScreen(name, curve, c =>
            {
                Tune(() => { if (left) s.AllyCurveL = AllyControl.CurveText(c); else s.AllyCurveR = AllyControl.CurveText(c); });
            })), subtitle: "How much the game sees for each bit you push: straight, gentle in the middle for aiming, or quick for movement");
            AddRow("Dead zone", inner + "%", "\uE7FC", click: () => _ = PickPercentAsync(name + " dead zone",
                "How far the stick moves before anything happens. Raise it if the stick drifts on its own.", inner, 0, 50,
                v => { if (left) { KeepRightSticks(); s.AllyStickInner = v; } else s.AllyStickInnerR = v; }), subtitle: "0 to 50%. 0% is ASUS's default");
            AddRow("Reaches full at", outer + "%", "\uE7FC", click: () => _ = PickPercentAsync(name + " reaches full at",
                "How far the stick travels to count as pushed all the way. Lower it if it never quite reaches full.", outer, 60, 100,
                v => { if (left) { KeepRightSticks(); s.AllyStickOuter = v; } else s.AllyStickOuterR = v; }), subtitle: "100% is ASUS's default");
            AddRow("Anti-deadzone", adz + "%", "\uE7FC", click: () => _ = PickPercentAsync(name + " anti-deadzone",
                "The opposite of the dead zone: the game sees at least this much as soon as the stick moves past it. Turn it up for games with a big dead zone of their own.", adz, 0, 32,
                v => { if (left) s.AllyAdzL = v; else s.AllyAdzR = v; }), subtitle: "0 to 32%. 0% (off) is ASUS's default");
        }
        void KeepRightSticks()
        {
            // Changing the left stick for the first time: the right keeps what both had.
            if (s.AllyStickInnerR < 0) s.AllyStickInnerR = s.AllyStickInner;
            if (s.AllyStickOuterR < 0) s.AllyStickOuterR = s.AllyStickOuter;
        }
        Stick("Left Stick", true);
        Stick("Right Stick", false);
        AddHeader("Sticks");
        if (Labs.Feature("sticks") is not null && LabPage("sticks") is { } sticksPage)
            AddRow("Stick check", null, "\uE7FC", click: sticksPage, subtitle: "See exactly where each stick and trigger is, to set the dead zones");

        AddHeader("Triggers");
        if (!pad) AddNote("SquareDeck couldn't find the Ally's controller settings device. These settings apply once it's found.");
        void KeepRightTriggers()
        {
            if (s.AllyTriggerInnerR < 0) s.AllyTriggerInnerR = s.AllyTriggerInner;
            if (s.AllyTriggerOuterR < 0) s.AllyTriggerOuterR = s.AllyTriggerOuter;
        }
        AddRow("Left trigger starts at", ltIn + "%", "\uE7FC", click: () => _ = PickPercentAsync("Left trigger dead zone",
            "How far the trigger presses before it registers. Raise it for a hair trigger you brush by accident.", ltIn, 0, 50,
            v => { KeepRightTriggers(); s.AllyTriggerInner = v; }), subtitle: "0% is ASUS's default");
        AddRow("Left trigger full at", ltOut + "%", "\uE7FC", click: () => _ = PickPercentAsync("Left trigger full at",
            "How far the trigger presses to count as fully pressed. Lower it for a quicker full throttle or shot.", ltOut, 50, 100,
            v => { KeepRightTriggers(); s.AllyTriggerOuter = v; }), subtitle: "100% is ASUS's default");
        AddRow("Right trigger starts at", rtIn + "%", "\uE7FC", click: () => _ = PickPercentAsync("Right trigger dead zone",
            "How far the trigger presses before it registers.", rtIn, 0, 50, v => s.AllyTriggerInnerR = v), subtitle: "0% is ASUS's default");
        AddRow("Right trigger full at", rtOut + "%", "\uE7FC", click: () => _ = PickPercentAsync("Right trigger full at",
            "How far the trigger presses to count as fully pressed.", rtOut, 50, 100, v => s.AllyTriggerOuterR = v), subtitle: "100% is ASUS's default");
        AddRow("Mirror triggers", ltIn == rtIn && ltOut == rtOut ? "Matching" : "Copy left to right", "\uE8C8",
            click: () => Tune(() => { s.AllyTriggerInnerR = s.AllyTriggerInner; s.AllyTriggerOuterR = s.AllyTriggerOuter; }),
            subtitle: "The right trigger takes the left one's settings");

        AddHeader("Controller defaults");
        if (!AllyControl.IsDefault(AllyControl.TuningFor(s)))
            AddRow("Put the controller back to ASUS's defaults", null, "\uE777", click: () => Tune(() =>
            {
                s.AllyVibration = 100; s.AllyStickInner = 0; s.AllyStickOuter = 100; s.AllyTriggerInner = 0; s.AllyTriggerOuter = 100;
                s.AllyVibrationR = s.AllyStickInnerR = s.AllyStickOuterR = s.AllyTriggerInnerR = s.AllyTriggerOuterR = -1;
                s.AllyAdzL = s.AllyAdzR = 0; s.AllyCurveL = s.AllyCurveR = "";
            }), subtitle: "Vibration, dead zones, anti-deadzone and response curves, both sides");
        else AddNote("The vibration, sticks and triggers are at ASUS's defaults.");
        AddHeader("Desktop mode");
        AddRow("Mouse mode", OnOff(AllyControl.MouseMode), "\uE962",
            click: () => { if (!AllyControl.ToggleMouseMode()) Host.ShowToast("ROG ALLY", "Couldn't change the mode", "", "", "info"); Rebuild(); },
            subtitle: "The right stick moves the pointer and the triggers click, for the desktop. Game mode comes back when SquareDeck closes");
        AddHeader("External controller");
        AddRow("Switch off the built-in controller", null, "\uE7E8", click: async () =>
        {
            if (await Host.AskAsync("Switch off the built-in controller?",
                    "For when you play with another controller, so the Ally's own doesn't also count as a player. " +
                    "Make sure the other controller is connected: the touch screen still works, and the built-in controller comes back when SquareDeck closes or the Ally restarts.",
                    "Switch off", "Switch back on", "Cancel") is int pick and (0 or 1))
            {
                bool ok = AllyHid.SetBuiltInController(pick == 1);
                Host.ShowToast("ROG ALLY", ok ? (pick == 1 ? "Built-in controller on" : "Built-in controller off") : "Couldn't change the controller", "", "", "info");
            }
        }, subtitle: "When another controller is player one");

        // ---- Buttons
        // 9.2.7: every button setting right here, under the switch (grayed out while it's off), not on a page of its own.
        AddHeader("Button actions");
        AllyButtonRows.Build(this, Host);
        AddHeader("Back buttons");
        AddRow("M1 and M2 back buttons", s.AllyBackKeys ? "Usable" : "As ASUS set them", "\uE765", click: async () =>
        {
            if (!s.AllyBackKeys && await Host.AskAsync("Use the back buttons?",
                    "M1 and M2 will send the F18 and F17 keys, so you can give them actions in ROG Ally buttons (and games can bind them). " +
                    "This puts the controller's other buttons back to ASUS's defaults, undoing mappings made in Armoury Crate SE.",
                    "Use them", "Cancel") != 0) return;
            AllySave(() => s.AllyBackKeys = !s.AllyBackKeys, () => { Task.Run(AllyControl.ApplyController); Host.ApplyAllyButtons(); });
        }, subtitle: s.AllyBackKeys ? "Give them actions in ROG Ally buttons. Put back as ASUS ships them when SquareDeck closes" : "Turn on to give them actions");

        // ---- Battery care
        AddHeader("Battery care");
        AddRow("Stop charging at", s.AllyChargeLimit is > 0 and < 100 ? s.AllyChargeLimit + "%" : s.AllyChargeLimit == 100 ? "100%" : "Leave as it is", "\uEBB5",
            click: () => AllyPick("Stop charging at", AllyControl.ChargeLimits, l => l == 0 ? "Leave as it is" : l + "%", l => s.AllyChargeLimit = l, () => Task.Run(AllyControl.ApplyBattery)),
            subtitle: "80% is kinder to the battery when the Ally is mostly plugged in");
        if (s.AllyChargeLimit is > 0 and < 100)
            AddRow("Charge to 100% this once", AllyControl.ChargingFullOnce ? "Until SquareDeck restarts" : null, "\uE83E",
                click: () => { AllyControl.ChargeFullOnce(); Rebuild(); },
                subtitle: "For a long trip: charges fully now; the limit comes back next time SquareDeck starts");
        AddRow("Battery health", null, "\uE83F", click: () => Host.Push(new BatteryScreen()), subtitle: "Wear, charge cycles and how long a charge lasts");

        // ---- The startup sound (kept by the firmware, like the BIOS setting and Armoury Crate SE's)
        AddHeader("Starting up");
        if (AsusAcpi.BootSound is bool chime)
            AddRow("BIOS boot sound", chime ? "On" : "Off", "\uE767", click: async () =>
            {
                bool ok = await Task.Run(() => AsusAcpi.SetBootSound(!chime));
                if (!ok) await Host.AskAsync("BIOS boot sound", "The firmware didn't take the change. You can still change it in the BIOS or Armoury Crate SE.", "OK");
                Rebuild();
            }, subtitle: "The sound the Ally makes when it's turned on, before Windows starts. Off: it starts silently. The same setting as in the BIOS and Armoury Crate SE");
        else
            AddRow("BIOS boot sound", "Not available here", "\uE767", click: () => _ = Host.AskAsync("BIOS boot sound",
                "This device's firmware (or its ASUS driver) doesn't let apps change the boot sound. You can change it in the BIOS: turn the Ally off, then hold Volume Down while you turn it on.", "OK"),
                subtitle: "The sound the Ally makes when it's turned on, before Windows starts. Here it can only be changed in the BIOS");

        // ---- ASUS software: Armoury Crate SE (install or remove it with ASUS's own tools), and the ASUS Optimization service
        AddHeader("ASUS software");
        if (_armouryInstalled == null)
            _ = Task.Run(ArmouryCrate.IsInstalled).ContinueWith(r => Dispatcher.Invoke(() =>
            {
                _armouryInstalled = r.Result;
                // 9.0.38: filling in the answer leaves the highlight where it is (on the left, while moving through the sections).
                bool quiet = !Rows.IsKeyboardFocusWithin;
                if (quiet) SuppressAutoFocus = true;
                Rebuild();
                if (quiet) SuppressAutoFocus = false;
            }));
        AddRow(_armouryInstalled == true ? "Uninstall Armoury Crate SE" : "Install Armoury Crate SE",
            _armouryInstalled == null ? "Checking…" : _armouryInstalled == true ? "Installed" : "Not installed", _armouryInstalled == true ? "\uE74D" : "\uE896",
            click: () => _ = RunArmouryCrateToolAsync(uninstall: _armouryInstalled == true),
            subtitle: _armouryInstalled == true
                ? "Downloads ASUS's Armoury Crate Uninstall Tool and runs it (Windows asks for administrator permission)"
                : "Downloads ASUS's Armoury Crate installer and runs it (Windows asks for administrator permission)");
        if (_armouryInstalled != null)
            AddRow(_armouryInstalled == true ? "Reinstall Armoury Crate SE" : "Run ASUS's uninstall tool anyway", null, _armouryInstalled == true ? "\uE896" : "\uE74D",
                click: () => _ = RunArmouryCrateToolAsync(uninstall: _armouryInstalled != true),
                subtitle: _armouryInstalled == true ? "Runs ASUS's installer again, to repair or update it" : "Clears what's left of an earlier install (services, drivers)");
        if (AsusOptimization.Installed)
        {
            bool on = AsusOptimization.Enabled;
            AddRow("ASUS Optimization service", on ? (AsusOptimization.Running ? "On (running)" : "On") : "Off", "\uE912", click: async () =>
            {
                if (on && await Host.AskAsync("Switch off ASUS Optimization?",
                        "ASUS's background service handles the Ally's special buttons and puts back ASUS's own power limits, so it can take over " +
                        "the buttons SquareDeck maps and the TDP SquareDeck sets. Switching it off stops it and keeps it from starting with Windows. " +
                        "The Ally's lights also stop taking changes (the stick rings and the Xbox button), from SquareDeck and Armoury Crate SE alike. " +
                        "Armoury Crate SE's own button features need it; you can switch it back on here at any time. Windows will ask for permission.",
                        "Switch it off", "Cancel") != 0) return;
                Host.ShowToast("ROG ALLY", on ? "Switching off ASUS Optimization…" : "Switching on ASUS Optimization…", "", "", "info", remember: false);
                var error = await AsusOptimization.SetEnabledAsync(!on);
                if (error != null) await Host.AskAsync("ASUS Optimization", error, "OK");
                else
                {
                    Host.ShowToast("ROG ALLY", on ? "ASUS Optimization is off" : "ASUS Optimization is on",
                        on ? "SquareDeck's buttons and TDP won't be overridden" : "ASUS's own button features are back", "", "info", remember: false);
                    if (on && TdpControl.Ready) _ = TdpControl.ApplyAsync(quiet: true); // SquareDeck's limit, now that nothing puts ASUS's back
                    Host.ApplyAllyButtons();
                }
                Rebuild();
            }, subtitle: on ? "Switch off to stop it overriding SquareDeck's button mapping and TDP (the lights stop taking changes while it's off)" : "Off: SquareDeck's buttons and TDP aren't overridden, but the lights don't take changes. Select to switch it back on");
        }

        AddNote("The firmware and controller messages come from HandheldCompanion by Valkirie (github.com/Valkirie/HandheldCompanion). " +
                "Armoury Crate SE can change the same settings; if it's running, the last one to change something wins.");
    }

    private async Task PickPercentAsync(string title, string message, int value, int min, int max, Action<int> store)
    {
        var dialog = new SliderDialog(title, message, "Percent", "\uE7FC", Math.Clamp(value, min, max), null, min, max, v => v + "%");
        Host.Push(dialog);
        int v = await dialog.Result;
        AllySave(() => store(Math.Clamp(v, min, max)), () => Task.Run(AllyControl.ApplyTuning));
    }

    /// <summary>Picks a light effect and applies it straight away, saying whether the lights took it.</summary>
    private static readonly (string Id, string Name)[] WidgetThemes =
        { ("squaredeck", "SquareDeck teal"), ("style", "Match the UI style"), ("game", "Match the game") };

    public static readonly (string Id, string Name, string About)[] WidgetBackgrounds =
    {
        ("squaredeck", "SquareDeck", "The dark slate gradient"), ("glass", "Frosted glass", "See-through, so the game shows behind it"),
        ("oled", "True black", "Pure black: easiest on the battery with an OLED screen"), ("accent", "Highlight color", "A deep wash of the widget's color"),
        ("aurora", "Aurora", "Teal into violet"), ("sunset", "Sunset", "Magenta into amber"), ("game", "The game's art", "The running game's artwork, dimmed (SquareDeck's dark otherwise)"),
    };

    /// <summary>Adds and removes the widget's quick settings, one press each, until B.</summary>
    private async Task ChooseWidgetQuickAsync()
    {
        var s = Host.Settings;
        while (true)
        {
            var shown = s.WidgetQuick ?? Settings.WidgetQuickTiles.Select(t => t.Id).ToList();
            var options = Settings.WidgetQuickTiles.Select(t => (t.Name + (shown.Contains(t.Id) ? "  ·  shown" : ""), shown.Contains(t.Id) ? "\uE73E" : "\uE710")).ToArray();
            int pick = await Host.AskWithIconsAsync("Widget quick settings", "Select one to add it to the widget or take it off. B when you're done.", options);
            if (pick < 0 || pick >= Settings.WidgetQuickTiles.Length) break;
            var id = Settings.WidgetQuickTiles[pick].Id;
            var list = new List<string>(shown);
            if (!list.Remove(id)) list.Add(id);
            s.WidgetQuick = list;
            s.Save();
            WidgetBridge.Nudge();
        }
        Rebuild();
    }

    private async Task ChooseWidgetBackgroundAsync()
    {
        int pick = await Host.AskAsync("Widget background", "What's behind the widget's cards. It changes as soon as you choose.",
            WidgetBackgrounds.Select(b => b.Name + "  ·  " + b.About).ToArray());
        if (pick >= 0) Toggle(() => Host.Settings.WidgetBackground = WidgetBackgrounds[pick].Id);
        WidgetBridge.Nudge();
    }

    private static string WidgetThemeName(string? id) => WidgetThemes.FirstOrDefault(t => t.Id == id).Name ?? WidgetThemes[0].Name;

    private async Task ChooseWidgetThemeAsync()
    {
        int pick = await Host.AskAsync("Widget colors", "The widget's highlight color. With Match the game, it takes the colors of the game's artwork while one runs (your UI style's color otherwise).",
            WidgetThemes.Select(t => t.Name).ToArray());
        if (pick >= 0) Toggle(() => Host.Settings.WidgetTheme = WidgetThemes[pick].Id);
        WidgetBridge.Nudge();
    }

    private static readonly (string Id, string Name)[] WidgetCards =
        { ("game", "Game"), ("record", "Recording"), ("live", "Live"), ("ally", "ROG Ally"), ("launch", "Launch"), ("favorites", "Favorites"), ("resume", "Quick Resume"), ("quick", "Quick") };

    private static string WidgetCardsLabel(Settings s)
    {
        var on = WidgetCards.Where(c => s.WidgetSections?.Contains(c.Id) != false).Select(c => c.Name).ToList();
        return on.Count == 0 ? "Power only" : string.Join(", ", on);
    }

    private async Task ChooseWidgetCardsAsync()
    {
        var s = Host.Settings;
        s.WidgetSections ??= new List<string>(Settings.WidgetSectionIds);
        while (true)
        {
            var names = WidgetCards.Select(c => (s.WidgetSections.Contains(c.Id) ? "\u2713  " : "      ") + c.Name).ToArray();
            int pick = await Host.AskAsync("Widget cards", "Press a card to show or hide it. B when you're done.", names);
            if (pick < 0) break;
            string id = WidgetCards[pick].Id;
            if (!s.WidgetSections.Remove(id)) s.WidgetSections.Add(id);
            s.Save();
            WidgetBridge.Nudge();
        }
        Rebuild();
    }

    private static bool? _armouryInstalled;

    /// <summary>Downloads ASUS's Armoury Crate tool, unzips it and runs it, with a pop-up showing each step.</summary>
    private async Task RunArmouryCrateToolAsync(bool uninstall)
    {
        if (await Host.AskAsync(uninstall ? "Uninstall Armoury Crate SE?" : "Install Armoury Crate SE?",
                uninstall
                    ? "SquareDeck downloads ASUS's Armoury Crate Uninstall Tool from ASUS and runs it. It removes Armoury Crate SE and its services; SquareDeck's own controls keep working. Windows asks for administrator permission, and ASUS may ask you to restart."
                    : "SquareDeck downloads ASUS's Armoury Crate installer from ASUS and runs it. Windows asks for administrator permission; the installer then downloads and sets up Armoury Crate SE in its own window.",
                uninstall ? "Uninstall" : "Install", "Cancel") != 0) return;
        using var cts = new CancellationTokenSource();
        var screen = new ToolProgressScreen(uninstall ? "Uninstalling Armoury Crate SE" : "Installing Armoury Crate SE", () => { try { cts.Cancel(); } catch (ObjectDisposedException) { } });
        Host.Push(screen);
        string? error;
        try
        {
            var progress = new Progress<(ArmouryCrate.Stage Stage, string Detail, double? Fraction)>(p => screen.Report(p.Stage, p.Detail, p.Fraction));
            error = await ArmouryCrate.RunAsync(uninstall, progress, cts.Token);
        }
        catch (OperationCanceledException) { error = "Cancelled. Nothing was changed."; }
        catch (Exception ex) { error = ex.Message; }
        finally { Host.Pop(screen); }
        _armouryInstalled = null; // looked at again
        await Host.AskAsync(error == null ? (uninstall ? "ASUS's uninstall tool finished" : "ASUS's installer finished") : "Armoury Crate SE", error ??
            (uninstall ? "If ASUS asked for a restart, restart before setting things up again. SquareDeck's buttons, TDP and lights don't need Armoury Crate."
                       : "Armoury Crate SE should be in your Start menu. If its buttons fight with SquareDeck's, set them to do nothing in Armoury Crate SE."), "OK");
        Rebuild();
    }

    /// <summary>Installs (or updates) the Game Bar widget from the Widget folder next to SquareDeck.</summary>
    private async Task InstallWidgetAsync()
    {
        if (WidgetInstaller.Busy) return;
        if (WidgetInstaller.Find() is not { } package)
        {
            await Host.AskAsync("Xbox Game Bar widget", "There's no widget package in " + WidgetInstaller.Folder + ". The installer puts it there; for a build of your own, copy Visual Studio's AppPackages output into that folder.", "OK");
            return;
        }
        await Host.InstallWidgetWithScreenAsync(package, update: WidgetInstaller.InstalledVersion() != null);
        Rebuild();
    }

    /// <summary>10.6.0: which animation plays when the charger is connected. Each choice is shown on the lights once.</summary>
    private async Task ChooseChargeAnimationAsync()
    {
        var s = Host.Settings;
        var all = LightFx.ChargeEffects;
        int current = Math.Max(0, Array.FindIndex(all, e => e.Id == s.AllyChargeFxKind));
        await LightEffectPicker.AskAsync(this, "Charger animation", "Played once on the stick lights when the charger is connected.",
            all.Select(e => ((string?)e.Id, e.Id, e.Name, e.About)).ToArray(), current, AllyControl.FxInputs(s), choice =>
            {
                if (choice < 0 || choice >= all.Length) return Task.CompletedTask;
                s.AllyChargeFxKind = all[choice].Id;
                s.Save();
                LightFx.PlayCharge(s, all[choice].Id);
                return Task.CompletedTask;
            });
        Rebuild();
    }

    private async Task ChooseLightEffectAsync()
    {
        var s = Host.Settings;
        var modes = AllyControl.LightModes;
        int current = Array.FindIndex(modes, m => m.Id == s.AllyLights);
        // The list stays open: each choice is saved and shown on the lights straight away; B closes it.
        await LightEffectPicker.AskAsync(this, "Light effect", null, LightEffectPicker.AllEffects(), current, AllyControl.FxInputs(s), ApplyLightEffectAsync);
        Rebuild();
    }

    private async Task ApplyLightEffectAsync(int choice)
    {
        var s = Host.Settings;
        var modes = AllyControl.LightModes;
        if (choice < 0 || choice >= modes.Length) return;
        s.AllyLights = modes[choice].Id;
        bool woke = s.AllyLights is not ("" or "off") && AllyControl.WakeLights(s);
        s.Save();
        if (woke) Host.ShowToast("ROG ALLY", "\"Awake\" is back on", "It was off in When the lights are on, which kept the lights dark whatever the effect.", "", "info");
        if (s.AllyLights.Length == 0) return;
        if (!await AllyControl.ApplyLightsAsync(force: true))
            Host.ShowToast("ROG ALLY", "Couldn't reach the lights", "SquareDeck will keep trying. Armoury Crate SE may be holding them.", "", "info");
        else if (AllyControl.DynamicLightingOn)
            Host.ShowToast("ROG ALLY", "Windows' Dynamic Lighting is on", "It holds the Ally's lights. Turn it off in Settings > Personalization > Dynamic Lighting.", "", "info");
    }

    /// <summary>The built-in screen: refresh rate and resolution, kept after a restart.</summary>
    private void BuildHandheldScreen()
    {
        var now = DisplaySettings.Current();
        if (now == null) return;
        var modes = DisplaySettings.All();
        AddHeader("Screen");
        var rates = modes.Where(m => m.Width == now.Width && m.Height == now.Height).Select(m => m.RefreshRate).Distinct().OrderByDescending(r => r).ToArray();
        AddRow("Refresh rate", now.RefreshRate + " Hz", "\uE7F4", click: async () =>
        {
            if (rates.Length < 2) { await Host.AskAsync("Refresh rate", "This screen only offers " + now.RefreshRate + " Hz at this resolution.", "OK"); return; }
            int choice = await Host.AskAsync("Refresh rate", "Higher is smoother; lower saves battery.", rates.Select(r => r + " Hz").ToArray());
            if (choice < 0) return;
            if (!DisplaySettings.Apply(new DisplayMode(now.Width, now.Height, rates[choice]), keep: true))
                Host.ShowToast("SCREEN", "Couldn't change the refresh rate", "", "", "info");
            Rebuild();
        }, subtitle: rates.Length > 1 ? string.Join(" or ", rates.Select(r => r + " Hz")) + " on this screen" : null);
        var sizes = modes.Select(m => (m.Width, m.Height)).Distinct().Take(8).ToArray();
        AddRow("Resolution", now.Resolution, "\uE740", click: async () =>
        {
            int choice = await Host.AskAsync("Resolution", "Lower resolutions run games faster on battery. Windows keeps the change.",
                sizes.Select(z => $"{z.Width} × {z.Height}" + (z.Width == now.Width && z.Height == now.Height ? "  (now)" : "")).ToArray());
            if (choice < 0) return;
            var size = sizes[choice];
            int rate = modes.Where(m => m.Width == size.Width && m.Height == size.Height).Select(m => m.RefreshRate)
                            .OrderBy(r => Math.Abs(r - now.RefreshRate)).FirstOrDefault(now.RefreshRate);
            if (!DisplaySettings.Apply(new DisplayMode(size.Width, size.Height, rate), keep: true))
                Host.ShowToast("SCREEN", "Couldn't change the resolution", "", "", "info");
            Rebuild();
        });
        AddRow("Brightness, night light and more", null, "\uE706", click: () => Host.Push(new QuickSettingsScreen()), subtitle: "In quick settings");
    }

    private void SaveTdp()
    {
        Host.Settings.Save();
        TdpControl.UpdateReapplyTimer();
        _ = ApplyTdpAndRefreshAsync();
        Rebuild();
    }

    private async Task ApplyTdpAndRefreshAsync()
    {
        await TdpControl.ApplyAsync();
        if (IsLoaded) Rebuild();
    }

    private async Task PickWattsAsync(string title, string message, int watts, Action<int> chosen)
    {
        var chip = TdpControl.Chip;
        if (chip == null) return;
        // One watt for each press of left or right, so any limit can be set exactly.
        var dialog = new SliderDialog(title, message, "Watts", "\uE945", TdpControl.Clamp(watts), null, chip.Min, chip.Max, v => v + " W", step: 1);
        if (Switch2Pages.Applies(this)) dialog.UseSwitch2Look();
        Host.Push(dialog);
        chosen(TdpControl.Clamp(await dialog.Result));
    }

    private async Task TdpPresetAsync(Settings s)
    {
        var chip = TdpControl.Chip!;
        var presets = PowerPresets.For(chip); // the same five as in a game's profile and the in-game menu
        int choice = await Host.AskAsync("TDP preset", "Your usual limit and CPU boost, for everything without a profile of its own.",
            presets.Select(p => Loc.T(p.Name) + $"  \u00B7  {p.Watts} W  \u00B7  " + Loc.T(p.Boost ? "CPU boost on" : "CPU boost off")).ToArray());
        if (choice < 0) return;
        s.TdpWatts = presets[choice].Watts;
        s.CpuBoost = presets[choice].Boost;
        SaveTdp();
    }

    private async void SetUpTdp()
    {
        if (await Host.AskAsync("Set up TDP control?",
                (TdpControl.HasBundled ? "SquareDeck will install the copy of RyzenAdj that comes with it. " : "SquareDeck will download RyzenAdj from GitHub. ") +
                "Windows will ask for permission to install it with a " +
                "background task that applies your limits. Changing power limits is at your own risk; stay within your device's range.",
                "Set up", "Cancel") != 0) return;
        bool updating = TdpControl.Installed; // an update keeps the limit you chose
        Host.ShowToast("TDP control", "Setting up…", TdpControl.HasBundled ? "Installing RyzenAdj" : "Downloading RyzenAdj", "", "info");
        var error = await TdpControl.InstallAsync();
        if (error != null)
        {
            await Host.AskAsync("TDP control isn't set up", error, "OK");
        }
        else
        {
            Host.Settings.TdpEnabled = true;
            if (!updating) Host.Settings.TdpWatts = TdpControl.Chip?.Default ?? 15;
            Host.Settings.Save();
            await TdpControl.ApplyAsync();
            Host.ShowToast("TDP control", "Ready", TdpControl.LastResult, "", "info");
        }
        Rebuild();
    }
}
