using System.IO;
using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using SquareDeck.Services;

namespace SquareDeck;

/// <summary>
/// SquareDeck's side of the Xbox Game Bar widget (Services/WidgetBridge.cs): what the widget is told, and what it may ask.
/// Everything here runs on the interface thread.
/// </summary>
public partial class MainWindow
{
    /// <summary>The quick buttons the widget may press (the same actions as the quick menu and the Ally's buttons).</summary>
    private int _brightRead;

    private static readonly HashSet<string> WidgetActions = new()
    {
        "perf", "refresh", "nightlight", "hdr", "dnd", "wifi", "bluetooth", "keyboard", "taskmanager", "lights", "padmouse",
        "playpause", "screenoff", "amdoverlay", "amdmetrics", "home", "mic", "desktop", "cpuboost", "ris", "chill", "ledlevel", "airplane",
    };

    private DateTime _widgetSlowAt = DateTime.MinValue;
    private bool? _widgetNight, _widgetHdr, _widgetRis, _widgetChill;
    private int? _widgetHz;
    private JsonArray? _widgetRates;

    private void StartWidgetBridge()
    {
        WidgetBridge.Snapshot = WidgetSnapshot;
        WidgetBridge.Handle = WidgetRequest;
        WidgetBridge.OnUi = work =>
        {
            try { return Dispatcher.Invoke(work, System.Windows.Threading.DispatcherPriority.Background); }
            catch (Exception) { return null; } // closing
        };
        if (Settings.GameBarWidget) WidgetBridge.Start();
        TdpControl.Changed += WidgetBridge.Nudge;

        // The widget package in the Widget folder next to SquareDeck (bundled by the installer): offered a little after
        // start when it isn't installed, and updated quietly when an older one is.
        _ = OfferWidgetAsync();
        _ = StartupHealthCheckAsync(); // Device health: a notice if something needs fixing
        RecompWatch.Start(this);       // Recomp Zone: saved coming-soon recomps that came out, automatic updates
        _ = ShowWhatsNewAsync();       // the new version's changes, once, after an update
    }

    private JsonObject WidgetSnapshot()
    {
        var s = Settings;
        var state = new JsonObject
        {
            ["version"] = Updater.Current.ToString(),
            ["device"] = Handheld.IsHandheld ? Handheld.DisplayName : Environment.MachineName,
            // You, in the widget's header: your name, and your profile picture (sent when the widget asks for this key).
            ["user"] = UserName.Display,
            ["avatar"] = s.Avatar + "|" + WidgetAccent(),
            ["accent"] = WidgetAccent(),
            ["background"] = s.WidgetBackground,
            ["quick"] = new JsonArray((WidgetPresetQuick() ?? RunningProfile()?.WidgetQuick ?? s.WidgetQuick ?? Settings.WidgetQuickTiles.Select(t => t.Id).ToList()).Select(x => (JsonNode)x).ToArray()),
            ["sections"] = new JsonArray((s.WidgetSections ?? new List<string>(Settings.WidgetSectionIds)).Select(x => (JsonNode)x).ToArray()),
        };

        // The game that's running: its name, how long it's been played, and whether it has its own power profile.
        // Its pictures go separately (WidgetArt), once per game, when the widget asks.
        if (AllGames.FirstOrDefault(g => g.IsRunning) is { } running)
        {
            var profile = Library.Find(running.Key)?.Profile;
            var game = new JsonObject
            {
                ["name"] = running.Name, ["key"] = running.Key,
                ["profile"] = OwnsPower(profile),
                ["hours"] = Math.Round(Playtime.TotalSeconds(running.Key) / 3600, 1),
                ["close"] = s.WidgetCloseGame,
                ["suspend"] = QuickResume.On && QuickResume.Blocker(running.Actual) == null, // 9.4.3
            };
            if (_sessionStart.TryGetValue(running.Key, out var started)) game["minutes"] = (int)(DateTime.Now - started).TotalMinutes;
            state["game"] = game;
        }
        else if (OpenCloudGame() is { } cloud)
        {
            // A cloud gaming service open in SquareDeck (Xbox Cloud Gaming, GeForce NOW…): shown like a game, with Close.
            state["game"] = new JsonObject
            {
                ["name"] = cloud.Service.Name, ["key"] = "cloud:" + cloud.Service.Id, ["profile"] = false, ["close"] = s.WidgetCloseGame,
                ["cloud"] = "Cloud gaming", ["minutes"] = (int)Math.Max(0, (DateTime.Now - cloud.OpenedAt).TotalMinutes),
            };
        }
        else if (s.WidgetCloseGame && WindowActivator.FrontApp() is { } front)
            state["game"] = new JsonObject { ["name"] = front.Title, ["key"] = "", ["profile"] = false, ["close"] = true, ["other"] = true };

        // A different game on the card than last time: its pictures go out by themselves a moment after this state,
        // instead of only when the widget asks (a widget that had shown the game before didn't ask a second time).
        string shownKey = "";
        try { shownKey = (state["game"] as JsonObject)?["key"]?.GetValue<string>() ?? ""; } catch (Exception) { }
        if (shownKey != _widgetGameShown)
        {
            _widgetGameShown = shownKey;
            if (shownKey.Length > 0) _ = PushWidgetArtSoonAsync(shownKey);
        }

        // Power (TDP): the range, four steps across it (as the quick menu has them) and what's in effect.
        var tdp = new JsonObject { ["ready"] = TdpControl.Ready, ["enabled"] = s.TdpEnabled, ["canApply"] = TdpControl.CanApply };
        if (TdpControl.Chip is { } chip)
        {
            var presets = PowerPresets.For(chip); // the same five as in a game's profile
            tdp["chip"] = chip.Name;
            tdp["min"] = chip.Min;
            tdp["max"] = chip.Max;
            // Four limits for a Game Bar widget from before the five presets, which shows nothing else.
            tdp["presets"] = new JsonArray(presets.Where(p => p.Id is not ("plus" or "ultra")).Select(p => (JsonNode)p.Watts).ToArray());
            tdp["profiles"] = new JsonArray(presets.Select(p => (JsonNode)new JsonObject { ["id"] = p.Id, ["name"] = p.Name, ["watts"] = p.Watts, ["boost"] = p.Boost }).ToArray());
            tdp["preset"] = TdpControl.CurrentPreset?.Id ?? "";
            tdp["watts"] = TdpControl.EffectiveWatts;
            tdp["session"] = TdpControl.SessionWatts != null;
            tdp["profile"] = OwnsPower(RunningProfile());
            tdp["method"] = TdpControl.MethodName(TdpControl.Method);
            tdp["result"] = TdpControl.LastResult;
        }
        state["tdp"] = tdp;

        if (Battery.GetPercent() is int battery) state["battery"] = battery;
        state["plugged"] = Battery.IsPluggedIn();
        state["saver"] = Battery.SaverOn();
        if (Battery.GetTimeRemaining() is { } left && !Battery.IsPluggedIn()) state["left"] = (int)left.TotalMinutes;
        // Plugged in: the same spot shows how long until it's full (beside the charging bolt).
        else if (Charging.Now(Settings.AllyChargeLimit) is { UntilFull: { } toFull }) state["left"] = Math.Max(1, (int)toFull.TotalMinutes);
        if (SquareDeck.Screens.FrameCounter.Fps is double fps) state["fps"] = Math.Round(fps);
        if (AsusAcpi.Available && AsusAcpi.FanRpm(AsusAcpi.CpuFan) is int fan) state["fan"] = fan;
        if (Audio.GetVolume() is int volume) state["volume"] = volume;
        state["muted"] = Audio.GetMute();
        // The real level, read every couple of seconds, so a change made elsewhere (Windows, the brightness keys,
        // adaptive brightness) shows on the widget's slider too.
        if (Brightness.Supported != false && ++_brightRead % 2 == 0) Brightness.Refresh();
        if (Brightness.Supported != false && Brightness.Last is int level) state["brightness"] = level;


        // The ROG Ally: its operating mode, fans, lights and controller mode.
        if (AllyControl.IsAlly)
        {
            var ally = new JsonObject
            {
                ["asus"] = AsusAcpi.Available, ["mode"] = s.AllyAsusMode, ["fan"] = s.AllyFan,
                ["lights"] = s.AllyLights is not ("" or "off"), ["mouse"] = AllyControl.MouseMode,
            };
            if (AsusAcpi.Available && AsusAcpi.FanRpm(AsusAcpi.CpuFan) is int rpm) ally["rpm"] = rpm;
            state["ally"] = ally;
        }

        // Things that are slower to read: every few seconds.
        if (DateTime.Now - _widgetSlowAt > TimeSpan.FromSeconds(4))
        {
            _widgetSlowAt = DateTime.Now;
            _ = RefreshWidgetRadiosAsync();
            try { _widgetNight = NightLight.IsOn; } catch (Exception) { _widgetNight = null; }
            try { _widgetHdr = Hdr.Get(); } catch (Exception) { _widgetHdr = null; }
            if (AdrenalineHook.HasAmdGraphics)
            {
                _widgetRis = AmdAdlx.ImageSharpening;
                _widgetChill = AmdAdlx.Chill;
            }
            try
            {
                var now = DisplaySettings.Current();
                _widgetHz = now?.RefreshRate;
                _widgetRates = now == null ? null : new JsonArray(DisplaySettings.All().Where(m => m.Width == now.Width && m.Height == now.Height)
                    .Select(m => m.RefreshRate).Distinct().OrderBy(r => r).Select(r => (JsonNode)r).ToArray());
            }
            catch (Exception) { _widgetHz = null; }
        }
        state["toggles"] = new JsonObject
        {
            ["perf"] = s.OsdEnabled, ["nightlight"] = _widgetNight, ["hdr"] = _widgetHdr, ["dnd"] = s.ToastsSuppressed,
            ["boost"] = s.PerformanceMode != "off",
            ["cpuboost"] = TdpControl.Ready ? TdpControl.EffectiveBoost : null,
            ["ris"] = _widgetRis, ["chill"] = _widgetChill,
        };
        AddWidgetRadioToggles((JsonObject)state["toggles"]!);
        // The Ally's light brightness, for the LED tile (off, or a percentage).
        if (AllyControl.IsAlly) state["toggles"]!["ledlevel"] = s.AllyLights is "" or "off" ? 0 : AllyControl.EffectivePercent(s);
        if (AllyControl.IsAlly) state["toggles"]!["ledscreen"] = s.AllyLights is not ("" or "off") && AllyControl.FollowsScreen(s);
        // What SquareDeck plays (Settings > Experimental > Media controls in the widget): read every second or two.
        if (Labs.On("widgetmedia"))
        {
            if (DateTime.Now - _widgetMediaAt > TimeSpan.FromSeconds(1.5)) { _widgetMediaAt = DateTime.Now; _ = RefreshWidgetMediaAsync(); }
            if (_widgetMedia != null) state["media"] = _widgetMedia.DeepClone();
        }
        if (_widgetHz is int hz) state["refresh"] = hz;
        if (_widgetRates != null) state["rates"] = _widgetRates.DeepClone();
        state["record"] = RecordingSnapshot();
        state["recordcard"] = (s.WidgetSections ?? new List<string>(Settings.WidgetSectionIds)).Contains("record");
        AddWidgetEight(state); // Experimental (8.1): the widget's new cards and their data
        return state;
    }

    private void WidgetRequest(string op, JsonObject request)
    {
        int? Int(string name) { try { return request[name]?.GetValue<int>(); } catch (Exception) { try { return (int?)request[name]?.GetValue<double>(); } catch (Exception) { return null; } } }
        string? Str(string name) { try { return request[name]?.GetValue<string>(); } catch (Exception) { return null; } }
        bool? Bool(string name) { try { return request[name]?.GetValue<bool>(); } catch (Exception) { return null; } }
        var s = Settings;
        if (RecordingRequest(op, request)) return; // the screen recorder
        if (WidgetEightRequest(op, request)) return; // Experimental (8.1)
        switch (op)
        {
            case "tdp" when Int("watts") is int watts && TdpControl.Ready:
                // With the game's own profile on, the widget edits that profile; otherwise it's a change for this session.
                if (RunningProfile() is { } own && OwnsPower(own))
                {
                    // Only the one in use now: battery and plugged in can each have their own.
                    if (own.TdpPluggedWatts > 0 && Battery.IsPluggedIn()) own.TdpPluggedWatts = TdpControl.Clamp(watts);
                    else own.TdpWatts = TdpControl.Clamp(watts);
                    Library.Save();
                    TdpControl.SetGame(own);
                    TdpControl.ClearSession();
                }
                else TdpControl.SetSessionWatts(watts);
                break;
            case "powerpreset" when Str("id") is { } presetId && TdpControl.Ready && TdpControl.Chip is { } presetChip
                                    && PowerPresets.For(presetChip).FirstOrDefault(x => x.Id == presetId) is { } preset:
                // As with the limit: a game with a power profile of its own has it changed (for battery or plugged in, whichever is in use).
                if (RunningProfile() is { } mine && OwnsPower(mine))
                {
                    if (mine.TdpPluggedWatts > 0 && Battery.IsPluggedIn()) (mine.TdpPluggedWatts, mine.CpuBoostPlugged, mine.PowerModePlugged) = (preset.Watts, preset.Boost, preset.PowerMode);
                    else (mine.TdpWatts, mine.CpuBoost, mine.PowerMode) = (preset.Watts, preset.Boost, preset.PowerMode);
                    Library.Save();
                    TdpControl.SetGame(mine);
                    TdpControl.ClearSession();
                }
                else TdpControl.SetSessionPreset(preset);
                break;
            case "gameprofile" when Bool("on") is bool on && AllGames.FirstOrDefault(g => g.IsRunning) is { } game && TdpControl.Ready:
            {
                // On: the game keeps its own TDP (what's in effect now), every time it starts. Off: back to your usual one.
                var profile = Library.For(game.Key).Profile ??= new GameProfile();
                // A preset is kept (or let go) whole: its CPU boost and power mode go with its limit.
                var kept = on ? TdpControl.CurrentPreset : null;
                bool wasPreset = TdpControl.Chip is { } c && PowerPresets.Match(PowerPresets.For(c), profile.TdpWatts, profile.CpuBoost, profile.PowerMode) != null;
                profile.TdpWatts = on ? TdpControl.Clamp(TdpControl.EffectiveWatts) : 0;
                if (kept != null) (profile.CpuBoost, profile.PowerMode) = (kept.Boost, kept.PowerMode);
                else if (!on && wasPreset) (profile.CpuBoost, profile.PowerMode) = (null, null);
                profile.TdpPluggedWatts = 0;
                profile.CpuBoostPlugged = null;
                profile.PowerModePlugged = null;
                Library.Save();
                TdpControl.SetGame(profile.HasPower ? profile : null);
                TdpControl.ClearSession();
                WidgetBridge.Note(on ? $"{game.Name} keeps {profile.TdpWatts} W" : "Back to your usual power");
                break;
            }
            case "media" when Str("cmd") is { } cmd && Labs.On("widgetmedia"):
                _ = WidgetMediaCommandAsync(cmd);
                break;
            case "mediaart" when Str("key") is { Length: > 0 } mediaKey && Labs.On("widgetmedia"):
                _ = SendWidgetMediaArtAsync(mediaKey);
                break;
            case "closegame":
                _ = CloseGameFromWidgetAsync(Bool("bar") == true);
                break;
            case "suspendgame": // 9.4.3, Quick Resume
                _ = SuspendFromWidgetAsync(Bool("bar") == true);
                break;
            case "art" when Str("key") is { Length: > 0 } key:
                _ = SendWidgetArtAsync(key);
                break;
            case "avatar":
                SendWidgetAvatar();
                break;
            case "tdpstep" when Int("delta") is int delta && TdpControl.Ready:
                TdpControl.SetSessionWatts(TdpControl.EffectiveWatts + Math.Clamp(delta, -10, 10));
                break;
            case "tdpreset" when TdpControl.Ready:
                TdpControl.ClearSession();
                WidgetBridge.Note(TdpControl.GameProfile != null ? "Back to the game's profile" : "Back to your usual limit");
                break;
            case "volume" when Int("value") is int v:
                Audio.SetVolume(Math.Clamp(v, 0, 100));
                if (v > 0 && Audio.GetMute()) Audio.SetMute(false);
                break;
            case "mute":
                Audio.SetMute(Bool("on") ?? !Audio.GetMute());
                break;
            case "brightness" when Int("value") is int b:
                _ = Brightness.SetAsync(Math.Clamp(b, 0, 100));
                break;
            case "asusmode" when Str("id") is { } mode && AllyControl.AsusModes.Any(m => m.Id == mode) && AsusAcpi.Available:
                s.AllyAsusMode = mode;
                s.Save();
                Task.Run(AllyControl.ApplyPower);
                WidgetBridge.Note("ASUS mode: " + AllyControl.AsusModes.First(m => m.Id == mode).Name);
                break;
            case "fan" when Str("id") is { } fan && AllyControl.FanCurves.Any(f => f.Id == fan) && AsusAcpi.Available:
                s.AllyFan = fan;
                s.Save();
                Task.Run(AllyControl.ApplyPower);
                WidgetBridge.Note("Fans: " + AllyControl.FanCurves.First(f => f.Id == fan).Name);
                break;
            case "refresh" when Int("hz") is int wanted:
                try
                {
                    if (DisplaySettings.Current() is { } now && now.RefreshRate != wanted)
                        WidgetBridge.Note(DisplaySettings.Apply(now with { RefreshRate = wanted }, keep: true) ? $"{wanted} Hz" : "Couldn't change the refresh rate");
                }
                catch (Exception) { WidgetBridge.Note("Couldn't change the refresh rate"); }
                _widgetSlowAt = DateTime.MinValue;
                break;
            case "action" when Str("id") is { } id && WidgetActions.Contains(id):
                RunAllyAction(id);
                _widgetSlowAt = DateTime.MinValue; // night light and HDR are read again at once
                break;
            case "open":
                RunAllyAction("home");
                break;
            case "profile":
                _ = OpenProfileFromWidgetAsync(Bool("bar") == true);
                break;
            case var radio when WidgetRadioOps.Contains(radio):
                WidgetRadioRequest(op, request);
                break;
            case "quicktiles" when request["ids"] is JsonArray ids:
            {
                // Edit in the widget's Quick card: which tiles show, in order (only ones the widget has).
                var known = Settings.WidgetQuickTiles.Select(t => t.Id).ToHashSet();
                var chosen = ids.Select(n => { try { return n?.GetValue<string>(); } catch (Exception) { return null; } })
                    .Where(x => x != null && known.Contains(x)).Select(x => x!).Distinct().ToList();
                // While a game with its own tiles runs, Edit changes that game's tiles; otherwise the usual ones.
                if (RunningProfile() is { WidgetQuick: not null } gameTiles) { gameTiles.WidgetQuick = chosen; Library.Save(); }
                else { s.WidgetQuick = chosen; s.Save(); }
                break;
            }
            case "power" when Str("id") is { } what && what is "lock" or "sleep" or "hibernate" or "restart" or "shutdown":
                // A moment first, so Game Bar can close before the PC locks, sleeps or turns off.
                _ = Task.Run(async () =>
                {
                    await Task.Delay(700);
                    Dispatcher.Invoke(() =>
                    {
                        switch (what)
                        {
                            case "lock": _ = LockAsync(); break;
                            case "sleep": _ = SleepAsync(); break;
                            case "hibernate": _ = SleepAsync(hibernate: true); break;
                            case "restart": _ = RestartOrShutDownAsync(restart: true); break;
                            case "shutdown": _ = RestartOrShutDownAsync(restart: false); break;
                        }
                    });
                });
                break;
        }
    }

    // ---------------------------------------------------------------- the widget's media row (experimental)

    private JsonObject? _widgetMedia;
    private DateTime _widgetMediaAt = DateTime.MinValue;
    private bool _widgetMediaBusy;
    private string _widgetMediaSource = "";
    private readonly Dictionary<string, JsonObject> _widgetMediaArt = new();

    /// <summary>
    /// What SquareDeck itself is playing, best first: its Spotify player, its music player, then a page of its own
    /// (YouTube Music, Apple Music and the rest play in SquareDeck's built-in browser, which Windows lists as SquareDeck).
    /// Music from other apps isn't SquareDeck's, so the widget's row stays hidden for it.
    /// </summary>
    private async Task RefreshWidgetMediaAsync()
    {
        if (_widgetMediaBusy) return;
        _widgetMediaBusy = true;
        try
        {
            JsonObject Make(string title, string artist, bool playing, string source) => new()
            {
                ["title"] = title, ["artist"] = artist, ["playing"] = playing, ["source"] = source,
                ["key"] = source + "|" + title + "|" + artist,
            };
            JsonObject? media = null;
            if (SpotifyPlayer.IsRunning && SpotifyPlayer.Track is { } song) media = Make(song.Title, song.Artist, SpotifyPlayer.IsPlaying, "spotify");
            else if (LocalMusic.Current is { } track) media = Make(track.Title, track.Artist, LocalMusic.IsPlaying, "local");
            else if (await MediaService.GetAsync(includeThumbnail: false) is { } now && now.Title.Length > 0 &&
                     (now.App.Contains("SquareDeck", StringComparison.OrdinalIgnoreCase) || now.App.Contains("WebView", StringComparison.OrdinalIgnoreCase)))
                media = Make(now.Title, now.Artist, now.IsPlaying, "page");
            _widgetMediaSource = media?["source"]?.GetValue<string>() ?? "";
            if (!JsonNode.DeepEquals(media, _widgetMedia)) { _widgetMedia = media; WidgetBridge.Nudge(); }
        }
        catch (Exception) { }
        finally { _widgetMediaBusy = false; }
    }

    private async Task WidgetMediaCommandAsync(string cmd)
    {
        switch (_widgetMediaSource, cmd)
        {
            case ("local", "toggle"): LocalMusic.TogglePlay(); break;
            case ("local", "next"): LocalMusic.Next(); break;
            case ("local", "previous"): LocalMusic.Previous(); break;
            case ("spotify", "toggle"): SpotifyPlayer.TogglePlay(); break;
            case (_, "toggle"): await MediaService.PlayPauseAsync(); break;
            case (_, "next"): await MediaService.NextAsync(); break;
            case (_, "previous"): await MediaService.PreviousAsync(); break;
        }
        await Task.Delay(350);
        _widgetMediaAt = DateTime.MinValue; // read again straight away
        await RefreshWidgetMediaAsync();
    }

    /// <summary>The cover art of what's playing, sent once per song when the widget asks.</summary>
    private async Task SendWidgetMediaArtAsync(string key)
    {
        if (_widgetMediaArt.TryGetValue(key, out var ready)) { WidgetBridge.Send(ready); return; }
        BitmapSource? art = null;
        try
        {
            if (key.StartsWith("spotify|") && SpotifyPlayer.Track?.ArtUrl is { Length: > 0 } url)
                art = await ImageLoader.FromUrlAsync(url, 320) as BitmapSource;
            else if (key.StartsWith("local|") && LocalMusic.Current is { } track && await LocalMusic.ArtAsync(track) is { Length: > 0 } bytes)
                art = ImageLoader.FromBytes(bytes, 320) as BitmapSource;
            else if (await MediaService.GetAsync(includeThumbnail: true) is { Thumbnail: { Length: > 0 } thumb })
                art = ImageLoader.FromBytes(thumb, 320) as BitmapSource;
        }
        catch (Exception) { }
        if (art is { IsFrozen: false } && art.CanFreeze) art = (BitmapSource)art.GetAsFrozen();
        var message = new JsonObject { ["type"] = "mediaart", ["key"] = key, ["art"] = await Task.Run(() => Encode(art, 240, jpeg: true)) };
        if (_widgetMediaArt.Count > 30) _widgetMediaArt.Clear();
        if (art != null) _widgetMediaArt[key] = message;
        WidgetBridge.Send(message);
    }

    /// <summary>The running game's own profile, if it has one.</summary>
    /// <summary>This profile sets the power limit in use now (on battery, or while plugged in).</summary>
    private static bool OwnsPower(GameProfile? p) => p is { TdpWatts: > 0 } || p is { TdpPluggedWatts: > 0 } && Battery.IsPluggedIn();

    private GameProfile? RunningProfile() =>
        AllGames.FirstOrDefault(g => g.IsRunning) is { } g ? Library.Find(g.Key)?.Profile : null;


    private string? _widgetColorKey, _widgetGameColor;

    /// <summary>The widget's highlight color, as Settings > Controller > Widget colors says.</summary>
    private string WidgetAccent()
    {
        static string Hex(Color c) => $"#{c.R:X2}{c.G:X2}{c.B:X2}";
        string style = Application.Current.Resources["AccentBrush"] is SolidColorBrush a ? Hex(Readable(a.Color)) : "#0AB9C9";
        switch (Settings.WidgetTheme)
        {
            case "style": return style;
            case "game":
                if (AllGames.FirstOrDefault(g => g.IsRunning) is not { } running) return style;
                if (_widgetColorKey != running.Key)
                {
                    _widgetColorKey = running.Key;
                    _widgetGameColor = null;
                    try { if (running.Cover is BitmapSource cover && ImageLoader.DominantColor(cover) is Color c) _widgetGameColor = Hex(Readable(c)); }
                    catch (Exception) { }
                }
                return _widgetGameColor ?? style;
            default: return "#0AB9C9";
        }
    }

    /// <summary>A color bright enough to read as a highlight on the widget's dark background.</summary>
    private static Color Readable(Color c)
    {
        double lum = (0.2126 * c.R + 0.7152 * c.G + 0.0722 * c.B) / 255;
        if (lum >= 0.45) return c;
        double mix = Math.Min(0.7, 0.45 - lum + 0.25);
        return Color.FromRgb((byte)(c.R + (255 - c.R) * mix), (byte)(c.G + (255 - c.G) * mix), (byte)(c.B + (255 - c.B) * mix));
    }

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern void keybd_event(byte key, byte scan, uint flags, UIntPtr extra);

    /// <summary>Win + G: closes Game Bar's overlay when it's open (the same keys that opened it).</summary>
    private static void ToggleGameBar()
    {
        const byte Win = 0x5B, G = 0x47;
        const uint Up = 0x2;
        keybd_event(Win, 0, 0, UIntPtr.Zero);
        keybd_event(G, 0, 0, UIntPtr.Zero);
        keybd_event(G, 0, Up, UIntPtr.Zero);
        keybd_event(Win, 0, Up, UIntPtr.Zero);
    }

    /// <summary>
    /// Close game, from the widget: like closing it from SquareDeck. Game Bar closes (when it's open, not just the widget
    /// pinned), SquareDeck comes forward over the game, and its "Closing software" animation plays while the game is
    /// stopped, then Home.
    /// </summary>
    private async Task CloseGameFromWidgetAsync(bool barOpen)
    {
        try
        {
            if (AllGames.FirstOrDefault(g => g.IsRunning) is { } running)
            {
                if (barOpen)
                {
                    ToggleGameBar();
                    await Task.Delay(450); // its overlay fades out
                }
                WindowActivator.ShowOnTop(this);
                await Task.Delay(120);
                await StopGameAsync(running, confirm: false);
            }
            else if (OpenCloudGame() is { } cloud)
            {
                // Leaves the cloud service, as its own Leave buttons do. The service is a page inside SquareDeck, so
                // SquareDeck is already the window in front: it's only activated, not forced on top (forcing it, with
                // Game Bar's input attached, while the page still had the keyboard, is what froze SquareDeck).
                if (barOpen)
                {
                    ToggleGameBar();
                    await Task.Delay(600); // its overlay fades out and gives the keyboard back
                }
                if (WindowState == WindowState.Minimized) WindowState = WindowState.Maximized;
                Activate();
                await Task.Delay(120);
                cloud.Exit();
            }
            else if (WindowActivator.FrontApp() is { } front) await WindowActivator.CloseAppAsync(front);
        }
        catch (Exception ex) { CrashLog.Write("Widget close game", ex); }
    }

    /// <summary>
    /// Your picture tapped in the widget: Game Bar closes (when it's open), SquareDeck comes forward and opens your profile
    /// page (Settings' profile). A game that's running keeps running behind it.
    /// </summary>
    private async Task OpenProfileFromWidgetAsync(bool barOpen)
    {
        try
        {
            if (barOpen)
            {
                ToggleGameBar();
                await Task.Delay(450); // its overlay fades out
            }
            WindowActivator.BringToFront(this);
            if (_screens.LastOrDefault() is not SquareDeck.Screens.ProfileScreen)
            {
                while (_screens.Count > 0) Pop(_screens[0]);
                Push(new SquareDeck.Screens.ProfileScreen());
            }
        }
        catch (Exception ex) { CrashLog.Write("Widget open profile", ex); }
    }

    /// <summary>The cloud gaming service open in SquareDeck right now, if any.</summary>
    private SquareDeck.Screens.CloudGameScreen? OpenCloudGame() => _screens.OfType<SquareDeck.Screens.CloudGameScreen>().LastOrDefault();

    private readonly Dictionary<string, JsonObject> _widgetArt = new();

    /// <summary>
    /// The running game's pictures for the widget's game card: its icon and a wide picture behind it (the hero, else the
    /// cover), small, as text. The widget can't read SquareDeck's picture folder from its sandbox, so they go down the pipe.
    /// </summary>
    private async Task SendWidgetArtAsync(string key)
    {
        if (_widgetArt.TryGetValue(key, out var ready)) { WidgetBridge.Send(ready); return; }
        if (key.StartsWith("cloud:", StringComparison.Ordinal))
        {
            // A cloud service: its logo (CloudLogos\<id>.png) as the icon and behind the card.
            string file = System.IO.Path.Combine(AppContext.BaseDirectory, "CloudLogos", key[6..] + ".png");
            var logo = System.IO.File.Exists(file) ? ImageLoader.FromFile(file, 512) as BitmapSource : null;
            if (logo == null) return;
            if (!logo.IsFrozen && logo.CanFreeze) logo = (BitmapSource)logo.GetAsFrozen();
            var cloudArt = new JsonObject { ["type"] = "art", ["key"] = key, ["icon"] = Encode(logo, 128, jpeg: false), ["hero"] = Encode(logo, 640, jpeg: true) };
            _widgetArt[key] = cloudArt;
            WidgetBridge.Send(cloudArt);
            return;
        }
        if (AllGames.FirstOrDefault(g => g.Key == key) is not { } game) return;
        // One answer at a time for a game: the widget asks again every few seconds until a picture arrives, and each
        // ask used to start its own download of the same files while SquareDeck is slowed down behind the game. Those
        // ran into each other (a file read while another ask was still writing it), which left the card without art.
        if (!_widgetArtBusy.Add(key)) return;
        try { await SendGameArtAsync(game, key); }
        catch (Exception ex) { CrashLog.Write("Widget art", ex); }
        finally { _widgetArtBusy.Remove(key); }
    }

    private readonly HashSet<string> _widgetArtBusy = new();
    private string _widgetGameShown = "";

    /// <summary>The card's pictures, sent unasked shortly after the game appears on it (the widget must know the game first).</summary>
    private async Task PushWidgetArtSoonAsync(string key)
    {
        try
        {
            // Twice: straight after the state that names the game, and once more in case that one was still on its way.
            foreach (int wait in new[] { 1500, 6000 })
            {
                await Task.Delay(wait);
                if (_widgetGameShown != key) return;
                await SendWidgetArtAsync(key);
            }
        }
        catch (Exception ex) { CrashLog.Write("Widget art", ex); }
    }

    /// <summary>A picture file read off the interface thread; a file still being written is tried once more.</summary>
    private static BitmapSource? ReadArt(string? file, int width)
    {
        if (string.IsNullOrEmpty(file) || !System.IO.File.Exists(file)) return null;
        var image = ImageLoader.FromFile(file, width) as BitmapSource;
        if (image == null) { Thread.Sleep(400); image = ImageLoader.FromFile(file, width) as BitmapSource; }
        return image;
    }

    private async Task SendGameArtAsync(Game game, string key)
    {
        BitmapSource? cover = game.Cover as BitmapSource ?? game.PortraitCover as BitmapSource;
        if (cover is { IsFrozen: false } && cover.CanFreeze) cover = (BitmapSource)cover.GetAsFrozen();
        // 9.3.0: a cover still downloading can't be frozen, and it can't be read off this thread either: read the file.
        if (cover is { IsFrozen: false }) cover = null;
        // Behind a game, lean mode puts the covers away to save memory, so the cover can be missing just when the widget
        // asks: read it from its file instead (the one it was put away from, a cover of your own, or the saved one).
        // Every file the cover could be in, in turn: the one it was put away from (square, then tall: with tall covers in
        // the library that's the only one there is), a cover of your own, then the saved one (Steam's, or by name for
        // a game from anywhere else, which used to be missed).
        var coverFiles = new List<string?>
        {
            game.ParkedCoverFile, game.ParkedPortraitFile, CustomCoverPath(game),
            game.IsSteam ? SteamGridDbClient.FindCachedCover(game.AppId) : null, SteamGridDbClient.FindCachedCoverByName(game.Key),
        };
        coverFiles.RemoveAll(f => string.IsNullOrEmpty(f) || SteamGridDbClient.IsIconFile(f!));
        string apiKey = Settings.SteamGridDbApiKey;

        // First what's on this PC already, sent straight away: behind a game SquareDeck runs at low priority, and the
        // look-up online below can take a long while (or never finish), which used to hold back the whole answer.
        BitmapSource? localIcon = null;
        var first = await Task.Run(() =>
        {
            string? iconText = Encode(cover, 128, jpeg: false), heroText = Encode(cover, 640, jpeg: true);
            if (iconText == null && heroText == null)
            {
                // No cover in memory, or one that couldn't be turned into a picture to send: its files, in turn.
                cover = null;
                foreach (var file in coverFiles)
                {
                    if (ReadArt(file, 640) is not { } read) continue;
                    iconText = Encode(read, 128, jpeg: false);
                    heroText = Encode(read, 640, jpeg: true);
                    if (iconText == null && heroText == null) continue;
                    cover = read;
                    break;
                }
            }
            if (iconText == null)
            {
                localIcon = LocalWidgetIcon(game); // Steam's own icon for the game, else the program's
                iconText = Encode(localIcon, 128, jpeg: false);
            }
            return new JsonObject { ["type"] = "art", ["key"] = key, ["icon"] = iconText, ["hero"] = heroText };
        });
        bool sentFirst = first["icon"] != null || first["hero"] != null;
        if (sentFirst) WidgetBridge.Send(first);

        // Then the game's own icon and wide picture (saved ones are read from disk; new ones are looked up), each with
        // its own time limit so a slow icon doesn't cost the wide picture.
        var art = await Task.Run(async () =>
        {
            BitmapSource? icon = null, hero = null;
            using var client = new SteamGridDbClient(apiKey);
            try
            {
                using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(25));
                if (await client.GetIconAsync(game, cts.Token) is { } iconPath) icon = ReadArt(iconPath, 128);
            }
            catch (Exception) { }
            try
            {
                using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(25));
                if (await client.GetHeroAsync(game, cts.Token) is { } heroPath) hero = ReadArt(heroPath, 720);
            }
            catch (Exception) { }
            if (icon == null && hero == null) return null;
            return new JsonObject
            {
                ["type"] = "art", ["key"] = key,
                ["icon"] = Encode(icon ?? cover ?? localIcon, 128, jpeg: false),
                ["hero"] = Encode(hero ?? cover, 640, jpeg: true),
            };
        });
        var best = art ?? first;
        // Kept for next time only when it has a picture: an empty answer (offline, nothing found yet) is asked for again.
        if (best["icon"] != null || best["hero"] != null)
        {
            if (_widgetArt.Count > 20) _widgetArt.Clear();
            _widgetArt[key] = best;
        }
        if (art != null || !sentFirst) WidgetBridge.Send(best);
    }

    /// <summary>The game's icon from what's on this PC: Steam's own copies first, then the program's icon.</summary>
    private static BitmapSource? LocalWidgetIcon(Game game)
    {
        try
        {
            if (game.IsSteam && SteamLibrary.FindSteamPath() is string steam)
            {
                string cache = System.IO.Path.Combine(steam, "appcache", "librarycache");
                foreach (var name in new[] { game.AppId + "_icon.jpg", game.AppId + "_library_600x900.jpg", game.AppId + "_header.jpg" })
                {
                    string file = System.IO.Path.Combine(cache, name);
                    if (System.IO.File.Exists(file) && ImageLoader.FromFile(file, 256) is BitmapSource found) return found;
                }
                // Newer Steam keeps them in a folder per game.
                string folder = System.IO.Path.Combine(cache, game.AppId.ToString());
                if (System.IO.Directory.Exists(folder))
                    foreach (var pick in new[] { "library_600x900.jpg", "header.jpg" })
                        foreach (var file in System.IO.Directory.EnumerateFiles(folder, pick, System.IO.SearchOption.AllDirectories))
                            if (ImageLoader.FromFile(file, 256) is BitmapSource found) return found;
            }
            if ((game.LaunchPath.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) && System.IO.File.Exists(game.LaunchPath))
                || game.LaunchPath.StartsWith(@"shell:AppsFolder\", StringComparison.OrdinalIgnoreCase))
                return ShellThumb.Get(game.LaunchPath, 256);
        }
        catch (Exception) { }
        return null;
    }

    /// <summary>Your profile picture, drawn as on Home (a preset, your own picture or your Steam one), for the widget's header.</summary>
    private void SendWidgetAvatar()
    {
        try
        {
            const int size = 128;
            var face = Avatars.Build(Settings.Avatar, size);
            face.Measure(new Size(size, size));
            face.Arrange(new Rect(0, 0, size, size));
            face.UpdateLayout();
            var bitmap = new RenderTargetBitmap(size, size, 96, 96, PixelFormats.Pbgra32);
            bitmap.Render(face);
            bitmap.Freeze();
            WidgetBridge.Send(new JsonObject
            {
                ["type"] = "avatar", ["key"] = Settings.Avatar + "|" + WidgetAccent(), ["image"] = Encode(bitmap, size, jpeg: false),
            });
        }
        catch (Exception ex) { CrashLog.Write("Widget avatar", ex); }
    }

    private static string? Encode(BitmapSource? source, int width, bool jpeg)
    {
        if (source == null) return null;
        try
        {
            BitmapSource image = source;
            if (source.PixelWidth > width)
            {
                double scale = width / (double)source.PixelWidth;
                image = new TransformedBitmap(source, new ScaleTransform(scale, scale));
            }
            BitmapEncoder encoder = jpeg ? new JpegBitmapEncoder { QualityLevel = 82 } : new PngBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(image));
            using var stream = new MemoryStream();
            encoder.Save(stream);
            return Convert.ToBase64String(stream.ToArray());
        }
        catch (Exception) { return null; }
    }

    private bool _widgetOffered;

    /// <summary>The Game Bar widget is the in-game menu chosen, rather than SquareDeck's quick menu.</summary>
    private bool WidgetChosen => Settings.InGameMenu != "squaredeck";

    /// <summary>
    /// The start-up offer: if the widget isn't installed, asks whether to install it now, later (asked again next
    /// time) or never (and says where to find it in Settings). Waits until no game is running and SquareDeck is in front.
    /// </summary>
    private async Task OfferWidgetAsync()
    {
        await Task.Delay(TimeSpan.FromSeconds(15));
        // An older widget than the one SquareDeck ships with: the update is required (the two talk to each other).
        var installed = await Task.Run(WidgetInstaller.InstalledVersion);
        var bundled = await Task.Run(WidgetInstaller.Find);
        if (installed != null && bundled != null && installed < bundled.Version)
        {
            await WaitForQuietAsync();
            await RequireWidgetUpdateAsync(installed, bundled);
            return;
        }
        if (installed != null) await AutoWidgetFirstAsync(afterInstall: false);

        // The widget is only offered to someone who chose it as the in-game menu (setup, or Settings > In-game menu).
        if (!WidgetChosen || !Settings.GameBarWidget || Settings.WidgetPromptIgnored || _widgetOffered) return;
        if (await Task.Run(WidgetInstaller.Missing) == null) return;
        await WaitForQuietAsync();
        // Setup may have been open in the meantime: the choice made there counts.
        var package = await Task.Run(WidgetInstaller.Missing);
        if (package == null || !WidgetChosen || _widgetOffered) return;
        _widgetOffered = true;
        int choice = await AskAsync("Install the Game Bar widget?",
            "SquareDeck comes with a widget for Xbox Game Bar (Win + G, or the Xbox button): the TDP, sound, brightness, the game's own power profile, " +
            "the ROG Ally's modes and quick toggles while you play. It isn't installed yet. The first time, Windows asks an administrator to trust it.",
            "Install", "Later", "Don't ask again");
        if (choice == 0) await InstallWidgetWithScreenAsync(package, update: false);
        else if (choice == 2)
        {
            Settings.WidgetPromptIgnored = true;
            Settings.Save();
            await AskAsync("Game Bar widget", "SquareDeck won't ask again. To install it later, go to Settings > In-game menu and widget > Install the widget.", "OK");
        }
        // Later (or B): asked again the next time SquareDeck starts.
    }

    /// <summary>Waits until no game is running, SquareDeck is in front, and no setup or other question is open.</summary>
    private async Task WaitForQuietAsync()
    {
        while (AllGames.Any(g => g.IsRunning) || !IsActive || _screens.Any(s => s is SquareDeck.Screens.OnboardingScreen) || _screens.Count > 0 && _screens[^1].IsDialog)
            await Task.Delay(TimeSpan.FromSeconds(10));
    }

    /// <summary>
    /// The required widget update: a pop-up B can't close, with only Update. If the update fails (an administrator
    /// prompt declined, say), it says why and offers to try again, or to be asked again next time SquareDeck starts, so a
    /// failure can never lock the launcher.
    /// </summary>
    private async Task RequireWidgetUpdateAsync(Version installed, WidgetInstaller.Package bundled)
    {
        await AskMandatoryAsync("Game Bar widget update",
            $"A required update for SquareDeck's Game Bar widget is ready: version {bundled.Version} (you have {installed}). " +
            "This version of SquareDeck needs it, so the widget and the launcher keep working together.", "Update now");
        // The install screen shows each step, and after a failure offers Try again or "Ask me next time".
        await InstallWidgetWithScreenAsync(bundled, update: true, mandatory: true);
    }

    /// <summary>Installs or updates the widget on the step-by-step install screen; the result once it closes.</summary>
    public async Task<(bool Ok, string Message)> InstallWidgetWithScreenAsync(WidgetInstaller.Package package, bool update, bool mandatory = false)
    {
        var screen = new SquareDeck.Screens.WidgetInstallScreen(package, update, mandatory);
        Push(screen);
        var result = await screen.Result;
        if (result.Ok) await AutoWidgetFirstAsync(afterInstall: true);
        return result;
    }

    /// <summary>
    /// SquareDeck's widget first in Game Bar's compact row, by itself: when Armoury Crate isn't installed (or you turned
    /// this on) and another widget, or none, holds the place. Right after the widget installs it just does it (Windows
    /// asks an administrator); at start it asks first, once, so the administrator prompt doesn't come out of nowhere.
    /// </summary>
    private async Task AutoWidgetFirstAsync(bool afterInstall)
    {
        try
        {
            if (!Settings.GameBarWidget || Settings.WidgetFirst == false) return;
            if (!afterInstall && (Settings.WidgetFirstTried || !WidgetChosen)) return;
            var (id, ours, wanted) = await Task.Run(() => (GameBarFirst.OurId(), GameBarFirst.IsOurs(), GameBarFirst.Wanted(Settings)));
            if (id == null || ours || !wanted) return;
            Settings.WidgetFirstTried = true;
            Settings.Save();
            if (!afterInstall)
            {
                await WaitForQuietAsync();
                int choice = await AskAsync("Put SquareDeck first in Game Bar?",
                    "Game Bar's compact row starts with one widget, the one the device names. SquareDeck's widget can take that place, " +
                    "so it's the first one there. Windows asks an administrator. You can change it in Settings > In-game menu and widget.",
                    "Yes", "Not now");
                if (choice != 0) return;
            }
            if (await GameBarFirst.SetAsync(Settings, true) == null)
                ShowToast("GAME BAR", "SquareDeck is the first widget", "Open Game Bar to see it", "", "info", remember: false);
        }
        catch (Exception ex) { CrashLog.Write("Widget first", ex); }
    }
}
