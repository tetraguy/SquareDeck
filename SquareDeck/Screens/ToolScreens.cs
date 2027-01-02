using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Threading;
using Microsoft.Win32;
using SquareDeck.Services;

namespace SquareDeck.Screens;

/// <summary>
/// A file (or folder) chooser that works with the controller: common places, drives, then folders
/// and matching files. B goes up a level.
/// </summary>
public sealed class FilePickerScreen : ListScreen
{
    private const int MaxEntries = 600;
    private static string? _lastFolder; // where the previous pick was made, for this run of the launcher

    private readonly TaskCompletionSource<string?> _done = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly string[]? _extensions; // null: choose a folder
    private readonly bool _orFolder;        // a file, or the folder it's in (with its own "Choose this folder" button)
    private string? _folder;                // null: showing the list of places
    private string? _result;

    public Task<string?> Result => _done.Task;

    /// <param name="extensions">File types to show, e.g. ".png". Null to choose a folder instead of a file.</param>
    /// <param name="orFolder">With file types: a folder can be chosen too ("Choose this folder").</param>
    public FilePickerScreen(string title, string[]? extensions, bool orFolder = false)
        : base(title, "{Select}  Open        {Back}  Up a level")
    {
        _extensions = extensions;
        _orFolder = orFolder && extensions != null;
        if (_lastFolder != null && Directory.Exists(_lastFolder)) _folder = _lastFolder;
    }

    public override void OnClosed() => _done.TrySetResult(_result);

    public override bool OnAction(NavAction action)
    {
        if (action != NavAction.Back || _folder == null) return false;
        GoTo(System.IO.Path.GetDirectoryName(_folder)); // null at a drive root: back to the places list
        return true;
    }

    private void GoTo(string? folder)
    {
        _folder = folder;
        RebuildFromTop();
    }

    private void Finish(string path)
    {
        _lastFolder = _extensions == null ? path : System.IO.Path.GetDirectoryName(path);
        _result = path;
        Host.Pop(this);
    }

    protected override void Build()
    {
        if (_folder == null)
        {
            BuildPlaces();
            return;
        }

        AddNote(_folder);
        if (_extensions != null)
            AddNote(_orFolder ? $"Select a file ({string.Join(", ", _extensions)}) to choose it, or choose this whole folder."
                              : $"Select a file ({string.Join(", ", _extensions)}) to choose it.");
        AddRow("Up a level", glyph: "\uE74A", click: () => GoTo(System.IO.Path.GetDirectoryName(_folder)));
        if (_extensions == null || _orFolder) AddRow("Choose this folder", glyph: "\uE73E", click: () => Finish(_folder));

        try
        {
            var info = new DirectoryInfo(_folder);
            int shown = 0;
            foreach (var dir in info.EnumerateDirectories().Where(Visible).OrderBy(d => d.Name, StringComparer.CurrentCultureIgnoreCase))
            {
                if (shown++ >= MaxEntries) break;
                var path = dir.FullName;
                AddRow(dir.Name, glyph: "\uE8B7", click: () => GoTo(path));
            }

            if (_extensions != null)
            {
                var files = info.EnumerateFiles()
                    .Where(f => Visible(f) && _extensions.Contains(f.Extension, StringComparer.OrdinalIgnoreCase))
                    .OrderBy(f => f.Name, StringComparer.CurrentCultureIgnoreCase);
                foreach (var file in files)
                {
                    if (shown++ >= MaxEntries) break;
                    var path = file.FullName;
                    AddRow(file.Name, $"{file.Length / 1024d / 1024d:0.#} MB", "\uE8A5", click: () => Finish(path));
                }
            }
            if (shown >= MaxEntries) AddNote("This folder has more items than can be listed here.");
        }
        catch (Exception)
        {
            AddNote("This folder can't be opened.");
        }
    }

    private static bool Visible(FileSystemInfo item) =>
        (item.Attributes & (FileAttributes.Hidden | FileAttributes.System)) == 0;

    private void BuildPlaces()
    {
        AddHeader("Places");
        var user = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        Place("Desktop", Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), "\uE8FC");
        Place("Downloads", System.IO.Path.Combine(user, "Downloads"), "\uE896");
        Place("Documents", Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "\uE8A5");
        Place("Pictures", Environment.GetFolderPath(Environment.SpecialFolder.MyPictures), "\uEB9F");
        Place("Videos", Environment.GetFolderPath(Environment.SpecialFolder.MyVideos), "\uE714");
        Place("Music", Environment.GetFolderPath(Environment.SpecialFolder.MyMusic), "\uE8D6");
        // Choosing a program: where programs and their shortcuts live, too.
        if (_extensions != null && _extensions.Any(e => e is ".exe" or ".lnk"))
        {
            Place("Start menu programs", Environment.GetFolderPath(Environment.SpecialFolder.CommonPrograms), "\uE8FC");
            Place("Your Start menu programs", Environment.GetFolderPath(Environment.SpecialFolder.Programs), "\uE8FC");
            Place("Program Files", Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "\uE8B7");
            Place("Program Files (x86)", Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), "\uE8B7");
        }

        AddHeader("Drives");
        try
        {
            foreach (var drive in DriveInfo.GetDrives().Where(d => d.IsReady))
            {
                var root = drive.RootDirectory.FullName;
                string label = drive.VolumeLabel.Length > 0 ? $"{drive.Name.TrimEnd('\\')}  {drive.VolumeLabel}" : drive.Name.TrimEnd('\\');
                AddRow(label, $"{drive.AvailableFreeSpace / 1024d / 1024d / 1024d:0.#} GB free", "\uEDA2", click: () => GoTo(root));
            }
        }
        catch (Exception) { }

        AddHeader("Other");
        AddRow("Use the Windows file window instead (mouse or touch)", glyph: "\uE8A7", click: UseWindowsDialog);
        if (_orFolder)
            AddRow("Use the Windows folder window instead (mouse or touch)", glyph: "\uE838", click: () =>
            {
                var folders = new OpenFolderDialog { Title = "Choose a folder" };
                if (folders.ShowDialog(Host) == true) Finish(folders.FolderName);
            });
    }

    private void Place(string name, string path, string glyph)
    {
        if (Directory.Exists(path)) AddRow(name, glyph: glyph, click: () => GoTo(path));
    }

    private void UseWindowsDialog()
    {
        if (_extensions == null)
        {
            var folders = new OpenFolderDialog { Title = "Choose a folder" };
            if (folders.ShowDialog(Host) == true) Finish(folders.FolderName);
            return;
        }
        var pattern = string.Join(";", _extensions.Select(e => "*" + e));
        var files = new OpenFileDialog { Title = "Choose a file", Filter = $"Matching files|{pattern}|All files|*.*" };
        if (files.ShowDialog(Host) == true) Finish(files.FileName);
    }
}

/// <summary>A dialog with one 0–100 slider.</summary>
public sealed class SliderDialog : Screen
{
    private readonly TaskCompletionSource<int> _done = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly Slider _slider;
    private readonly string _title, _message;
    private readonly int _min, _max;
    private readonly Func<int, string> _format;
    private readonly Grid _backdrop;
    private readonly Border? _previewHost;

    public override bool IsDialog => true;

    /// <summary>The value when the dialog closed.</summary>
    public Task<int> Result => _done.Task;

    /// <param name="step">How far one press of left or right moves it (5 unless given; 1 for watts).</param>
    /// <param name="preview">9.1.1: a picture of what the value looks like, redrawn as it moves (Game art size > Custom).</param>
    public SliderDialog(string title, string message, string label, string glyph, int value, Action<int>? changed = null,
                        int min = 0, int max = 100, Func<int, string>? format = null, int step = 5, Func<int, FrameworkElement>? preview = null)
    {
        format ??= v => v == 0 ? "Off" : v + "%";
        _title = title; _message = message; _min = min; _max = max; _format = format;
        var panel = new StackPanel();
        panel.Children.Add(Ui.Text(title, 26));
        var note = Ui.Text(message, 18, "SubtleBrush");
        note.TextWrapping = TextWrapping.Wrap;
        note.TextTrimming = TextTrimming.None;
        note.Margin = new Thickness(0, 12, 0, 16);
        panel.Children.Add(note);
        if (preview != null)
        {
            _previewHost = new Border { Height = 180, CornerRadius = new CornerRadius(12), ClipToBounds = true, Margin = new Thickness(0, 0, 0, 16), Child = preview(value) };
            _previewHost.SetResourceReference(Border.BackgroundProperty, "BgBrush");
            panel.Children.Add(_previewHost);
        }

        panel.Children.Add(Ui.SliderRow(label, glyph, out _slider, out var text));
        _slider.Minimum = min;
        _slider.Maximum = max;
        _slider.SmallChange = _slider.LargeChange = Math.Max(1, step);
        _slider.TickFrequency = Math.Max(1, step);
        _slider.IsSnapToTickEnabled = step == 1; // whole numbers when it moves one at a time
        _slider.Value = value;
        text.Text = format(value);
        _slider.ValueChanged += (_, e) =>
        {
            int v = (int)Math.Round(e.NewValue);
            text.Text = format(v);
            if (_previewHost != null && preview != null) _previewHost.Child = preview(v);
            changed?.Invoke(v);
        };

        var done = Ui.Row("Done");
        done.Click += (_, _) => Host.Pop(this);
        panel.Children.Add(done);

        var box = new Border
        {
            Width = 640, Padding = new Thickness(32), CornerRadius = new CornerRadius(6),
            HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, Child = panel
        };
        box.SetResourceReference(Border.BackgroundProperty, "DialogBrush");
        box.SetResourceReference(Border.BorderBrushProperty, "PanelStroke");
        box.SetResourceReference(Border.BorderThicknessProperty, "PanelStrokeThickness");
        _backdrop = new Grid { Background = new SolidColorBrush(Color.FromArgb(0xA0, 0, 0, 0)) };
        _backdrop.Children.Add(box);
        Content = _backdrop;
    }

    /// <summary>
    /// Drawn like the Switch 2's pop-ups: a light card, the value large in the middle, a track with the blue fill and a
    /// round white knob, the lowest and highest at its ends, and a Done row. The real slider sits on the track
    /// (invisible), so touch, a drag and left / right all work as before.
    /// </summary>
    public void UseSwitch2Look()
    {
        Switch2Settings.ApplyColors(this);
        var textColor = new SolidColorBrush(Switch2Settings.Text);
        var subtle = new SolidColorBrush(Switch2Settings.Subtle);
        var blue = new SolidColorBrush(Switch2Settings.Blue);

        var panel = new StackPanel();
        panel.Children.Add(new TextBlock { Text = _title, FontSize = 22, Foreground = textColor });
        var note = new TextBlock { Text = _message, FontSize = 16, Foreground = subtle, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 8, 0, 18) };
        panel.Children.Add(note);
        if (_previewHost != null)
        {
            (_previewHost.Parent as Panel)?.Children.Remove(_previewHost);
            panel.Children.Add(_previewHost);
        }

        var value = new TextBlock { Text = _format((int)Math.Round(_slider.Value)), FontSize = 46, FontWeight = FontWeights.SemiBold, Foreground = textColor, HorizontalAlignment = HorizontalAlignment.Center };
        panel.Children.Add(value);
        var how = new TextBlock { Text = "\u25C0  \u25B6   to change", FontSize = 14, Foreground = subtle, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 2, 0, 16) };
        panel.Children.Add(how);

        // The track: grey, the blue part up to the value, and the knob.
        const double Knob = 30;
        var track = new Grid { Height = 44 };
        var rail = new Border { Height = 8, CornerRadius = new CornerRadius(4), Background = new SolidColorBrush(Switch2Settings.Line), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(Knob / 2, 0, Knob / 2, 0) };
        var fill = new Border { Height = 8, CornerRadius = new CornerRadius(4), Background = blue, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(Knob / 2, 0, 0, 0) };
        var knobRing = new Ellipse { Width = Knob + 8, Height = Knob + 8, StrokeThickness = 3, Stroke = blue, Opacity = 0, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Center };
        var knob = new Ellipse
        {
            Width = Knob, Height = Knob, Fill = Brushes.White, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Center,
            Effect = new System.Windows.Media.Effects.DropShadowEffect { BlurRadius = 8, ShadowDepth = 1, Opacity = 0.35 }
        };
        track.Children.Add(rail);
        track.Children.Add(fill);
        track.Children.Add(knobRing);
        track.Children.Add(knob);

        // The real slider, on top and invisible: it takes the controller, touch and the mouse.
        if (_slider.Parent is Panel old) old.Children.Remove(_slider);
        Grid.SetColumn(_slider, 0);
        _slider.Opacity = 0.01;
        _slider.Margin = new Thickness(0);
        _slider.VerticalAlignment = VerticalAlignment.Stretch;
        track.Children.Add(_slider);

        void Place()
        {
            double width = track.ActualWidth - Knob;
            if (width <= 0) return;
            double t = _max > _min ? (_slider.Value - _min) / (_max - _min) : 0;
            double x = width * Math.Clamp(t, 0, 1);
            fill.Width = Math.Max(0, x);
            knob.Margin = new Thickness(x, 0, 0, 0);
            knobRing.Margin = new Thickness(x - 4, 0, 0, 0);
            value.Text = _format((int)Math.Round(_slider.Value));
        }
        track.SizeChanged += (_, _) => Place();
        _slider.ValueChanged += (_, _) => Place();
        _slider.GotKeyboardFocus += (_, _) => knobRing.Opacity = 1;
        _slider.LostKeyboardFocus += (_, _) => knobRing.Opacity = 0;
        panel.Children.Add(track);

        var ends = new Grid { Margin = new Thickness(0, 4, 0, 18) };
        ends.Children.Add(new TextBlock { Text = _format(_min), FontSize = 14, Foreground = subtle, HorizontalAlignment = HorizontalAlignment.Left });
        ends.Children.Add(new TextBlock { Text = _format(_max), FontSize = 14, Foreground = subtle, HorizontalAlignment = HorizontalAlignment.Right });
        panel.Children.Add(ends);

        var done = Ui.Row("Done");
        done.Style = Switch2Settings.RowStyle;
        done.Click += (_, _) => Host.Pop(this);
        panel.Children.Add(new Border { Height = 1, Background = new SolidColorBrush(Switch2Settings.Line) });
        panel.Children.Add(done);

        var box = new Border
        {
            Width = 620, Padding = new Thickness(30, 26, 30, 20), CornerRadius = new CornerRadius(16),
            Background = new SolidColorBrush(Switch2Settings.Card),
            HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, Child = panel
        };
        _backdrop.Background = new SolidColorBrush(Color.FromArgb(0x55, 0, 0, 0));
        _backdrop.Children.Clear();
        _backdrop.Children.Add(box);
        PageDesigns.PlaceDialog(box, _backdrop); // 9.1.2: the UI layout's pop-ups
        _s2Done = true;
    }

    private bool _s2Done;

    /// <summary>9.1.2: the Switch 2 look (and the UI layout's design) unless it already has it.</summary>
    public void UseSwitch2LookOnce() { if (!_s2Done) UseSwitch2Look(); }

    public override void FocusDefault() => _slider.Focus();

    public override void OnClosed() => _done.TrySetResult((int)Math.Round(_slider.Value));
}


/// <summary>PC settings to switch to while one game runs.</summary>
public sealed partial class GameProfileScreen : ListScreen
{
    private readonly Game _game;

    public GameProfileScreen(Game game) : base(TitleFor(game))
    {
        _game = game;
    }

    private GameProfile Profile => Host.Library.For(_game.Key).Profile ??= new GameProfile();

    protected override void Build()
    {
        var p = Host.Library.Find(_game.Key)?.Profile ?? new GameProfile();
        // 9.2.6: laid out like the game's details page: its card at the top, then the settings in groups.
        AddProfileCard(p);
        AddPerformance(p); // five presets, on battery and plugged in
        AddInsight(p);

        AddHeader("Display");
        AddRow("Resolution", p.Width > 0 ? $"{p.Width} × {p.Height}" : "Don't change", "\uE7F4", click: Resolution,
            subtitle: "Lower runs smoother and saves battery");
        AddRow("Refresh rate", p.RefreshRate > 0 ? p.RefreshRate + " Hz" : "Don't change", "\uE7F4", click: Refresh,
            subtitle: "Lower saves battery in slower-paced games");
        AddRow("HDR", p.Hdr switch { true => "On", false => "Off", _ => "Don't change" }, "\uE706", click: HdrChoice);

        AddHeader("Power");
        AddRow("Power plan", p.PowerPlanName ?? "Don't change", "\uE945", click: Plan);
        // TDP and the processor: only offered where TDP control can work (AMD handhelds).
        if (TdpControl.Chip is { } chip)
        {
            AddRow("TDP on battery", p.TdpWatts > 0 ? TdpControl.Clamp(p.TdpWatts) + " W" : "Default (" + TdpControl.Clamp(Host.Settings.TdpWatts) + " W)",
                "\uE83F", click: () => TdpChoice(plugged: false),
                subtitle: !TdpControl.Installed ? "Set up TDP control in Settings > " + SettingsScreen.TdpPlace + " first"
                        : !Host.Settings.TdpEnabled ? "TDP control is off in Settings" : null);
            var s = Host.Settings;
            int everydayPlugged = s.TdpPluggedWatts > 0 ? s.TdpPluggedWatts : s.TdpWatts;
            AddRow("TDP when plugged in", p.TdpPluggedWatts > 0 ? TdpControl.Clamp(p.TdpPluggedWatts) + " W"
                    : p.TdpWatts > 0 ? "Same as on battery (" + TdpControl.Clamp(p.TdpWatts) + " W)"
                    : "Default (" + TdpControl.Clamp(everydayPlugged) + " W)",
                "\uEBB5", click: () => TdpChoice(plugged: true));
            static string BoostName(bool? b) => b switch { true => "On", false => "Off", _ => "Default" };
            AddRow("CPU boost", p.CpuBoostPlugged is { } pb && pb != p.CpuBoost ? Loc.F("{0}, plugged in: {1}", BoostName(p.CpuBoost), BoostName(pb)) : BoostName(p.CpuBoost), "\uE9F5", click: BoostChoice);
            AddRow("Maximum CPU speed", p.MaxCpu > 0 ? (p.MaxCpu >= 100 ? "No limit" : p.MaxCpu + "%") : "Default", "\uEC48", click: CpuChoice);
            AddRow("CPU cores in use", p.CpuCores > 0 ? (p.CpuCores >= 100 ? "All cores" : p.CpuCores + "% of the cores")
                    : "Default (" + (Host.Settings.CpuCores >= 100 ? "all" : Host.Settings.CpuCores + "%") + ")", "\uE964", click: CoresChoice,
                subtitle: "Windows parks the rest while it runs. Half is plenty for older and indie games and saves battery");
            string modeName = p.PowerMode == null ? "Default" : TdpControl.PowerModeName(p.PowerMode);
            AddRow("Windows power mode", p.PowerModePlugged is { } pm && pm != p.PowerMode ? Loc.F("{0}, plugged in: {1}", modeName, TdpControl.PowerModeName(pm)) : modeName, "\uE83F", click: PowerModeChoice);
        }
        // The ROG Ally's lights while this game runs.
        if (AllyControl.IsAlly)
        {
            AddHeader("Lights (ROG Ally)");
            string effect = p.Lights switch
            {
                null => "Game color (default)",
                "everyday" => "Same as outside games",
                var id => AllyControl.LightModes.FirstOrDefault(m => m.Id == id).Name ?? id
            };
            AddRow("Light effect while playing", effect, "\uE781", click: LightsChoice,
                subtitle: p.Lights != null ? null
                        : AllyControl.AutoGameLights(Host.Settings) ? "The main color of the game's cover"
                        : "Game lights are off in Settings > ROG Ally controls, so the lights stay as they are. Choose an effect here to use it for this game anyway");
            string mode = p.Lights ?? "game";
            if (LightFx.UsesColor(mode) && mode.Length > 0)
            {
                string one = p.LightColor ?? Host.Settings.AllyLightColor, two = p.LightColor2 ?? Host.Settings.AllyLightColor2;
                AddRow(mode == "sticks" ? "Left stick color" : "Color", AllyControlScreen.ColorName(one), "\uE790",
                    click: () => Host.Push(new LedColorScreen("Light color – " + _game.Name, one, hex => { Profile.LightColor = hex; Saved(); })));
                if (LightFx.UsesSecondColor(mode))
                    AddRow(mode == "sticks" ? "Right stick color" : "Second color", AllyControlScreen.ColorName(two), "\uE790",
                        click: () => Host.Push(new LedColorScreen("Second light color – " + _game.Name, two, hex => { Profile.LightColor2 = hex; Saved(); })));
            }
            // 9.4.1: the brightness while playing; Settings' comes back when the game closes.
            AddRow("Light brightness while playing", p.LightPercent is int lp ? lp + "%" : "Default (" + AllyControl.BrightnessPercent(Host.Settings) + "%)", "\uE706", click: async () =>
            {
                int[] levels = new[] { -1 }.Concat(AllyControl.Brightness).ToArray();
                int choice = await Host.AskAsync("Light brightness while playing", "Used while " + _game.Name + " runs. Back to " + AllyControl.BrightnessPercent(Host.Settings) + "% when it closes.",
                    levels.Select(l => l < 0 ? "Default (Settings')" : l + "%").ToArray());
                if (choice < 0) return;
                Profile.LightPercent = levels[choice] < 0 ? null : levels[choice];
                Saved();
            });
        }
        // The sound while this game runs: where it plays, and SquareDeck EQ's preset.
        AddHeader("Sound");
        AddRow("Sound output", p.AudioDeviceName ?? "Don't change", "\uE767", click: Output);
        if (p.SpotifyUri != null || new SpotifyClient(Host.Settings).IsSignedIn)
        {
            AddRow("Spotify when it starts", p.SpotifyName ?? "Nothing", "\uE8D6", click: async () =>
            {
                void Pick() => Host.Push(new SpotifyPickScreen(_game.Name, Host.Settings, e => { Profile.SpotifyUri = e.Uri; Profile.SpotifyName = e.Name; Saved(); }));
                if (p.SpotifyUri == null) { Pick(); return; }
                int choice = await Host.AskAsync("Spotify when " + _game.Name + " starts", p.SpotifyName, "Choose something else", "Play nothing", "Cancel");
                if (choice == 0) Pick();
                else if (choice == 1) { Profile.SpotifyUri = Profile.SpotifyName = null; Profile.SpotifyShuffle = false; Saved(); }
            }, subtitle: "A song, an album or a playlist, played by SquareDeck. It stops when the game closes or is suspended. Needs Spotify Premium");
            if (p.SpotifyUri != null && !p.SpotifyUri.Contains(":track:"))
                AddRow("Shuffle it", p.SpotifyShuffle ? "On" : "Off", "\uE8B1", click: () => { Profile.SpotifyShuffle = !p.SpotifyShuffle; Saved(); });
        }
        if (SquareEq.On)
        {
            AddRow("EQ while playing", SquareEq.NameOf(p.Eq), "\uE9E9", click: EqChoice,
                subtitle: p.Eq == "auto" ? "Picked from the game's genre: " + SquareEq.Find(SquareEq.Suggest(GenreCache.Of(_game) ?? "", _game.Name)).Name
                        : p.Eq == null ? "The preset for the speakers or headphones in use" : SquareEq.Find(p.Eq).About);
        }
        // The ROG Ally's screen while this game runs: an ASUS GameVisual mode and color temperature.
        if (AllyControl.IsAlly)
        {
            AddHeader("Screen (ROG Ally)");
            var modes = VisualModes.Modes;
            var usual = modes.FirstOrDefault(m => m.Id == VisualModes.SavedMode) ?? modes[0];
            var chosen = p.VisualMode is int vm ? modes.FirstOrDefault(m => m.Id == vm) : null;
            string? needs = VisualModes.Available ? null : "Needs ASUS's display tool (it comes with the ASUS System Control Interface driver)";
            AddRow("Visual mode", chosen?.Name ?? "Default (" + usual.Name + ")", "\uE790", click: async () =>
            {
                int choice = await Host.AskAsync("Visual mode while playing", "ASUS GameVisual, applied when the game starts. Your usual mode comes back when it closes.",
                    modes.Select(m => (m.Id == p.VisualMode ? "\u2713 " : "") + m.Name + "  \u00B7  " + m.About).Prepend((p.VisualMode == null ? "\u2713 " : "") + "Default (" + usual.Name + ")").ToArray());
                if (choice < 0) return;
                Profile.VisualMode = choice == 0 ? null : modes[choice - 1].Id;
                Saved();
            }, subtitle: needs ?? "Racing, Scenery, RTS/RPG, FPS, Cinema, Vivid, Eyecare and more");
            var effective = chosen ?? usual;
            if (effective.UsesTemperature)
            {
                var temps = VisualModes.Temperatures;
                string tempName = p.VisualTemperature is int vt ? temps.FirstOrDefault(t => t.Value == vt).Name ?? vt.ToString()
                    : "Default (" + (temps.FirstOrDefault(t => t.Value == VisualModes.SavedTemperature).Name ?? "Neutral") + ")";
                AddRow("Color temperature", tempName, "\uE706", click: async () =>
                {
                    int choice = await Host.AskAsync("Color temperature while playing", null,
                        temps.Select(t => (t.Value == p.VisualTemperature ? "\u2713 " : "") + t.Name).Prepend((p.VisualTemperature == null ? "\u2713 " : "") + "Default (your usual)").ToArray());
                    if (choice < 0) return;
                    Profile.VisualTemperature = choice == 0 ? null : temps[choice - 1].Value;
                    Saved();
                }, subtitle: needs);
            }
        }
        // The Ally's fans, rumble and Xbox button light while this game runs.
        if (AllyControl.IsAlly)
        {
            AddHeader("While playing (ROG Ally)");
            AddRow("Fan curve", p.FanCurve == null ? "Default" : AllyControl.FanCurves.FirstOrDefault(f => f.Id == p.FanCurve).Name ?? p.FanCurve, "\uE9CA", click: async () =>
            {
                var curves = AllyControl.FanChoices.Where(f => f.Id.Length > 0).ToArray();
                int choice = await Host.AskAsync("Fan curve while playing", null, curves.Select(f => f.Name + "  \u00B7  " + f.About).Prepend("Default (Settings')").ToArray());
                if (choice < 0) return;
                Profile.FanCurve = choice == 0 ? null : curves[choice - 1].Id;
                Saved();
            }, subtitle: "Needs ASUS's firmware driver");
            AddRow("Rumble strength", p.Vibration is int v ? (v == 0 ? "Off" : v + "%") : "Default", "\uE877", click: async () =>
            {
                int[] levels = { -1, 0, 25, 50, 75, 100 };
                int choice = await Host.AskAsync("Rumble strength while playing", null, levels.Select(l => l < 0 ? "Default (Settings')" : l == 0 ? "Off" : l + "%").ToArray());
                if (choice < 0) return;
                Profile.Vibration = levels[choice] < 0 ? null : levels[choice];
                Saved();
            });
            // 9.3.0: some games play better with the controller as a mouse (desktop mode).
            AddRow("Controller mode", p.ControllerMode switch { "gamepad" => "Gamepad mode", "desktop" => "Desktop mode", _ => "Leave as it is" }, "\uE7FC", click: async () =>
            {
                int choice = await Host.AskAsync("Controller mode for this game",
                    "Gamepad mode: the controller works as a controller. Desktop mode: the sticks and buttons work as a mouse and keyboard, for games made for them. Your usual mode comes back when the game closes.",
                    (p.ControllerMode == null ? "\u2713 " : "") + "Leave as it is", (p.ControllerMode == "gamepad" ? "\u2713 " : "") + "Gamepad mode", (p.ControllerMode == "desktop" ? "\u2713 " : "") + "Desktop mode");
                if (choice < 0) return;
                Profile.ControllerMode = choice switch { 1 => "gamepad", 2 => "desktop", _ => null };
                Saved();
            }, subtitle: "Start this game with the controller as a controller, or as a mouse and keyboard");
            if (AllyControl.HasXboxLight)
                AddRow("Xbox button light", p.XboxLightOff switch { true => "Off while playing", false => "On while playing", _ => "Default" }, "\uE7FC", click: async () =>
                {
                    int choice = await Host.AskAsync("Xbox button light while playing", null, "Default (Settings')", "Off while playing", "On while playing");
                    if (choice < 0) return;
                    Profile.XboxLightOff = choice switch { 1 => true, 2 => false, _ => null };
                    Saved();
                });
        }
        // The Game Bar widget's quick tiles while this game runs.
        if (Host.Settings.GameBarWidget)
        {
            AddHeader("Game Bar widget");
            AddRow("Quick tiles of its own", p.WidgetQuick != null ? p.WidgetQuick.Count + " tiles" : "Off", "\uE8A9", click: () =>
            {
                Profile.WidgetQuick = Profile.WidgetQuick != null ? null
                    : new List<string>(Host.Settings.WidgetQuick ?? Settings.WidgetQuickTiles.Select(x => x.Id).ToList());
                Saved();
            }, subtitle: p.WidgetQuick != null ? "While it runs, Edit in the widget's Quick card changes this game's tiles" : "Starts from your usual tiles; change them with Edit in the widget while the game runs");
        }
        AddFrameGen(p);
        // AMD Adrenalin settings for this game (with Adrenaline Hook on, and AMD graphics).
        AddAmdGraphics(p);
        if (Host.Settings.ExperimentAdrenalineHook && AdrenalineHook.HasAmdGraphics) AddAmdSection(p);

        AddEightRows(); // Experimental (8.0): frame cap, launch options, scripts

        // 9.4.1: how this game starts: its own splash animation and chime (at the end of the profile).
        AddHeader("Game start");
        string splashName = p.LaunchAnimation switch
        {
            null => "Default (" + (Host.Settings.LaunchSplash ? Host.Settings.LaunchAnimation == "random" ? "Surprise me" : LaunchSplashScreen.Styles.FirstOrDefault(x => x.Id == Host.Settings.LaunchAnimation).Name ?? "Classic" : "Off") + ")",
            "none" => "No animation",
            "random" => "Surprise me",
            var id => LaunchSplashScreen.Styles.FirstOrDefault(x => x.Id == id).Name ?? id
        };
        if (_game.IsSteam)
        {
            var entry = Host.Library.For(_game.Key);
            bool usualDirect = Host.Settings.SteamDirectLaunch || entry.SteamDirect;
            bool direct = p.StartWith == "exe" || p.StartWith == null && usualDirect;
            AddRow("Start with", p.StartWith switch { "steam" => "Steam", "exe" => "The game's .exe", _ => "Default (" + (usualDirect ? "the game's .exe" : "Steam") + ")" }, "\uE768", click: async () =>
            {
                int choice = await Host.AskWithIconsAsync("Start " + _game.Name + " with", "Steam opens the game's own launcher when it has one. The .exe skips Steam's \"Launching\" window and, in many games, the launcher.",
                    ("Default (Settings')", "\uE713"), ("Steam", "\uE7FC"), ("The game's .exe", "\uE756"));
                if (choice < 0) return;
                Profile.StartWith = choice switch { 1 => "steam", 2 => "exe", _ => null };
                Saved();
            }, subtitle: "Choose Steam for a game that has to go through its own launcher");
            if (direct)
                AddRow("Program", SteamDirect.Describe(_game, entry), "\uE756", click: async () =>
                {
                    int choice = entry.SteamExe == null ? 0 : await Host.AskAsync("The game's program", null, "Choose the .exe", "Let SquareDeck find it", "Cancel");
                    if (choice == 1) entry.SteamExe = null;
                    else if (choice == 0 && await Host.PickFileAsync("Choose the game's program", new[] { ".exe" }) is string file) entry.SteamExe = file;
                    else return;
                    Saved();
                }, subtitle: "What starts. Change it if the wrong window opens");
        }
        AddRow("Performance Boost", p.PerformanceBoost switch { true => "On", false => "Off", _ => "Default (" + (Host.Settings.PerformanceBoost ? "On" : "Off") + ")" }, "\uE945", click: PerformanceBoostChoice,
            subtitle: "Frees memory before this game starts, with the boost animation. Runs once, even when it's also on in Settings");
        AddRow("Startup animation", splashName, "\uE768", click: async () =>
        {
            var ids = new List<string?> { null, "none" };
            ids.AddRange(LaunchSplashScreen.Styles.Select(x => (string?)x.Id));
            ids.Add("random");
            var names = new List<string> { "Default (Settings')", "No animation" };
            names.AddRange(LaunchSplashScreen.Styles.Select(x => x.Name + "  —  " + x.About));
            names.Add("Surprise me  —  a different one each time");
            int choice = await Host.AskAsync("Startup animation", "Plays while " + _game.Name + " starts. Pick one to see it.", names.ToArray());
            if (choice < 0) return;
            Profile.LaunchAnimation = ids[choice];
            Saved();
            if (ids[choice] is { } style && style != "none") Host.Push(LaunchSplashScreen.Preview(style));
        });
        var chimes = UiSound.LaunchChimes.Where(c => c.Id != "custom" || Host.Settings.LaunchChimeFile.Length > 0).ToList();
        string chimeName = p.LaunchChime == null ? "Default (" + (UiSound.LaunchChimes.FirstOrDefault(c => c.Id == Host.Settings.LaunchChime).Name ?? "Rise") + ")"
                         : UiSound.LaunchChimes.FirstOrDefault(c => c.Id == p.LaunchChime).Name ?? p.LaunchChime;
        AddRow("Startup sound", chimeName, "\uE767", click: async () =>
        {
            var names = new[] { "Default (Settings')" }.Concat(chimes.Select(c => c.Name)).ToArray();
            int choice = await Host.AskAsync("Startup sound", "Plays as " + _game.Name + " starts.", names);
            if (choice < 0) return;
            Profile.LaunchChime = choice == 0 ? null : chimes[choice - 1].Id;
            Saved();
            if (Profile.LaunchChime is { } id && id != "off") UiSound.PreviewChime(id);
        });

        AddHeader("Import and export");
        if (ProfileShare.Of(_game, Host.Library) != null)
            AddRow("Export this profile", null, "\uEDE1", click: () => _ = ProfileShareUi.ExportOneAsync(Host, _game),
                subtitle: "Saves this game's settings as a file, to keep, share or use on another device. Launch options and scripts aren't included");
        AddRow("Import a profile", null, "\uE8B5", click: async () => { if (await ProfileShareUi.ImportOneAsync(Host, _game)) Rebuild(); },
            subtitle: "Uses the settings from a .sdprofile file for this game");

        if (!p.IsEmpty) AddRow("Clear this profile", glyph: "\uE74D", click: () => { Host.Library.For(_game.Key).Profile = null; Saved(); });
    }

    /// <summary>
    /// Battery and performance from the game's sessions, a suggested starting point (Battery saver, Balanced or
    /// Performance, sized to this processor), and "Best battery" (a quarter less power and the lower refresh rate).
    /// </summary>
    private void AddInsight(GameProfile p)
    {
        AddHeader("Battery and performance");
        var i = SessionLog.Insight(_game.Key);
        if (i == null) AddRow("No sessions yet", null, "\uE9D9", subtitle: "Play it for a few minutes: battery use, power, frame rate and temperature are noted");
        else
        {
            var facts = new List<string> { $"{i.Sessions} {(i.Sessions == 1 ? "session" : "sessions")}" };
            if (i.Fps is double fps) facts.Add($"{fps:0} FPS");
            if (i.Temp is double temp) facts.Add($"{temp:0} \u00B0C" + (i.MaxTemp is int max ? $" (peak {max})" : ""));
            AddRow(SessionLog.BatteryText(i) is { } battery ? char.ToUpper(battery[0]) + battery[1..] : "Battery life: play it unplugged for 10 minutes to know",
                null, "\uE859", click: () => Host.Push(new GameSessionsScreen(_game.Key, _game.Name)), subtitle: string.Join("  \u00B7  ", facts));
        }
        if (TdpControl.Chip is not { } chip) return;
        var presets = ProfileAdvisor.Presets(chip);
        var (suggestId, why) = ProfileAdvisor.Suggest(_game.Key);
        var suggested = presets.First(x => x.Id == suggestId);
        AddRow("Suggested settings", suggested.Name, "\uE945", click: async () =>
        {
            var names = presets.Select(x => (x.Id == suggestId ? "\u2605 " : "") + x.Name + $"  \u00B7  {x.Watts} W" + (x.RefreshRate > 0 ? $", {x.RefreshRate} Hz" : "") + "  \u00B7  " + x.About).ToArray();
            int choice = await Host.AskAsync("Suggested for " + _game.Name, why, names);
            if (choice < 0) return;
            ApplyPreset(presets[choice].Name, presets[choice].Watts, presets[choice].RefreshRate);
        }, subtitle: why);
        AddRow("Best battery for this game", null, "\uE863", click: () =>
        {
            var (watts, hz) = ProfileAdvisor.BestBattery(_game.Key, chip);
            ApplyPreset("Best battery", watts, hz);
        }, subtitle: "A quarter less power than it has been using, and the lower refresh rate. You can undo it");
    }

    /// <summary>Sets the TDP on battery (and the refresh rate, when given), with Undo for a minute.</summary>
    private void ApplyPreset(string name, int watts, int refresh)
    {
        int oldWatts = Profile.TdpWatts, oldRefresh = Profile.RefreshRate, oldWidth = Profile.Width, oldHeight = Profile.Height;
        Profile.TdpWatts = TdpControl.Clamp(watts);
        if (refresh > 0) Profile.RefreshRate = refresh;
        Saved();
        var key = _game.Key;
        Host.OfferUndo($"{name} for {_game.Name}", () =>
        {
            var o = Host.Library.For(key).Profile ??= new GameProfile();
            o.TdpWatts = oldWatts; o.RefreshRate = oldRefresh; o.Width = oldWidth; o.Height = oldHeight;
            Host.Library.Save();
        });
        Host.ShowToast("GAME PROFILE", $"{name}: {Profile.TdpWatts} W" + (refresh > 0 ? $", {refresh} Hz" : ""), _game.Name, "", "info", remember: false);
    }

    /// <summary>Experimental "SquareDeck EQ": the preset while this game runs.</summary>
    private async void EqChoice()
    {
        var presets = SquareEq.All.ToList();
        string match = SquareEq.Find(SquareEq.Suggest(GenreCache.Of(_game) ?? "", _game.Name)).Name;
        var names = new List<string> { "Same as outside games", "Match the game (" + match + ")" };
        names.AddRange(presets.Select(x => x.Name));
        int c = await Host.AskAsync("EQ while playing", "Used while " + _game.Name + " runs. Your usual EQ comes back when it closes.", names.ToArray());
        if (c < 0) return;
        Profile.Eq = c == 0 ? null : c == 1 ? "auto" : presets[c - 2].Id;
        Saved();
        if (_game.IsRunning) SquareEq.SetRunning(_game, Profile);
    }

    private void Saved()
    {
        var o = Host.Library.For(_game.Key);
        if (o.Profile is { IsEmpty: true }) o.Profile = null;
        Host.Library.Save();
        AllyControl.ProfileChanged(_game, o.Profile); // shows straight away if the game is running
        Rebuild();
    }

    /// <summary>
    /// 10.1.0: AMD's graphics switches while this game runs: each on, off, or left as it is. What they were comes back
    /// when the game closes. Only on a PC whose AMD driver answers, and only the ones it has.
    /// </summary>
    private void AddAmdGraphics(GameProfile p)
    {
        if (!AmdAdlx.Available) return;
        var here = AmdGraphics.Features.Where(f => AmdAdlx.IsOn(f.Id) != null).ToList();
        if (here.Count == 0) return;
        AddHeader("AMD graphics while playing");
        foreach (var feature in here)
        {
            var f = feature;
            bool? own = p.Amd != null && p.Amd.TryGetValue(f.Id, out var v) ? v : null;
            AddRow(f.Name, own == null ? "Don't change" : own.Value ? "On" : "Off", "\uE7F4", click: async () =>
            {
                int choice = await Host.AskAsync(f.Name, Loc.F("While {0} runs. It goes back to how it was when the game closes.", _game.Name), "Don't change", "On", "Off");
                if (choice < 0) return;
                var amd = Profile.Amd ?? new Dictionary<string, bool>();
                if (choice == 0) amd.Remove(f.Id); else amd[f.Id] = choice == 1;
                Profile.Amd = amd.Count > 0 ? amd : null;
                Saved();
            }, subtitle: f.About);
        }
    }

    /// <summary>
    /// The game's entry in AMD Software: its Adrenalin switches, what AMD Software recorded about playing it, and the
    /// metrics overlay while it runs. Steam games are usually in AMD Software already; others can be added from here.
    /// </summary>
    private void AddAmdSection(GameProfile p)
    {
        AddHeader("AMD Adrenalin");
        var entry = AdrenalineHook.FindFor(_game);
        if (entry == null)
        {
            AddRow("Add to AMD Software", "Not in AMD Software", "\uE710", click: async () =>
            {
                Host.ShowToast("ADRENALINE HOOK", "Adding " + _game.Name + "…", "", "", "info");
                var added = await AdrenalineHook.AddGameAsync(_game);
                if (added == null)
                {
                    int pick = await Host.AskAsync("Couldn't find its program", "SquareDeck couldn't tell which program runs " + _game.Name + ". Choose it?", "Choose…", "Cancel");
                    if (pick == 0)
                    {
                        var dialog = new Microsoft.Win32.OpenFileDialog { Title = "Choose " + _game.Name + "'s program", Filter = "Programs (*.exe)|*.exe", CheckFileExists = true,
                            InitialDirectory = !string.IsNullOrEmpty(_game.InstallDir) && System.IO.Directory.Exists(_game.InstallDir) ? _game.InstallDir : null };
                        if (dialog.ShowDialog() == true) AdrenalineHook.Add(new[] { new HookCandidate(_game.Name, dialog.FileName, dialog.FileName, "Manual") });
                    }
                }
                Host.ShowToast("ADRENALINE HOOK", AdrenalineHook.FindFor(_game) != null ? _game.Name + " is in AMD Software" : "Not added",
                    AdrenalineHook.ClosedForChange ? "AMD Software was closed to save it" : "", "", "info");
                Rebuild();
            }, subtitle: _game.IsSteam ? "AMD Software usually adds Steam games by itself; it hasn't found this one yet"
                                       : "So AMD Software's per-game settings work for it");
        }
        else
        {
            // What AMD Software has recorded about playing it.
            var facts = new List<string>();
            if (entry.PlayedMinutes > 0) facts.Add(AdrenalineGameScreen.Played(entry.PlayedMinutes));
            if (entry.AverageFps > 0) facts.Add($"average {entry.AverageFps:0} FPS");
            if (entry.Percentile95Ms > 0) facts.Add($"95% of frames under {entry.Percentile95Ms:0.0} ms");
            AddNote("In AMD Software as \u201C" + entry.Title + "\u201D" + (entry.SteamId > 0 ? " (added by AMD Software from Steam)" : "") +
                    (facts.Count > 0 ? ". AMD Software recorded: " + string.Join(", ", facts) + "." : "."));
            var sw = AdrenalineHook.Switches(entry.Guid);
            if (sw != null)
            {
                string key = entry.Guid;
                void Change(Func<AdrenalineHook.GameSwitches, AdrenalineHook.GameSwitches> edit)
                {
                    var now = AdrenalineHook.Switches(key);
                    if (now == null) return;
                    bool ok = AdrenalineHook.SetSwitches(key, edit(now));
                    Host.ShowToast("AMD ADRENALIN", ok ? "Saved for " + _game.Name : "Couldn't save", AdrenalineHook.ClosedForChange ? "AMD Software was closed to save it" : "", "", "info");
                    Rebuild();
                }
                static string OnOff(bool on) => on ? "On" : "Off";
                AddRow("Radeon Super Resolution", OnOff(sw.Upscaling), "\uE740", click: () => Change(x => x with { Upscaling = !x.Upscaling }),
                    subtitle: "Upscaling for when the game runs below the screen's resolution");
                if (sw.Upscaling)
                    AddRow("Sharpness", sw.Sharpness + "%", "\uE7B3", click: async () =>
                    {
                        var dialog = new SliderDialog("Sharpness – " + _game.Name, "How much Radeon Super Resolution sharpens the picture.", "Sharpness", "\uE7B3",
                            sw.Sharpness, null, 0, 100, v => v + "%");
                        Host.Push(dialog);
                        int value = await dialog.Result;
                        Change(x => x with { Sharpness = value });
                    });
                AddRow("Fluid Motion Frames", OnOff(sw.FrameGen), "\uE916", click: () => Change(x => x with { FrameGen = !x.FrameGen }),
                    subtitle: "AMD's frame generation, for smoother motion");
                if (sw.FrameGen)
                    AddRow("Frame generation mode", sw.FrameGenMode == 1 ? "Performance" : "Quality", "\uE9E9",
                        click: () => Change(x => x with { FrameGenMode = x.FrameGenMode == 1 ? 0 : 1 }));
                AddRow("Force FreeSync", OnOff(sw.FreeSync), "\uE7F4", click: () => Change(x => x with { FreeSync = !x.FreeSync }));
            }
            AddRow("Performance metrics while playing", p.AmdMetricsOverlay ? "On" : "Off", "\uE9D9", click: () =>
            {
                Profile.AmdMetricsOverlay = !Profile.AmdMetricsOverlay;
                Saved();
            }, subtitle: "AMD Software's FPS and temperature overlay shows by itself when " + _game.Name + " starts, and goes when it closes");
            var e = entry;
            AddRow("More in Adrenaline Hook", null, "\uE768", click: () => Host.Push(new AdrenalineGameScreen(e.Title, e.ExePath, e.Guid)),
                subtitle: "Favorite and hidden in AMD Software, its folder, removing it");
        }
    }

    private async void LightsChoice()
    {
        // The game's color first (the default), then the same as outside games, then every effect.
        var s = Host.Settings;
        var options = new List<(string? Id, string Preview, string Name, string About)>
        {
            (null, "game", "Game color (default)", "The main color of the game's cover"),
            ("everyday", s.AllyLights, "Same as outside games", "Whatever the lights do outside games"),
        };
        options.AddRange(AllyControl.LightModes.Where(m => m.Id is not ("" or "game")).Select(m => ((string?)m.Id, m.Id, m.Name, m.About)));
        int current = options.FindIndex(o => o.Id == Profile.Lights);
        Color Hex(string hex, Color fallback) { try { return (Color)ColorConverter.ConvertFromString(hex); } catch (Exception) { return fallback; } }
        var inputs = AllyControl.FxInputs(s, Hex(Profile.LightColor ?? s.AllyLightColor, Colors.Red), Hex(Profile.LightColor2 ?? s.AllyLightColor2, Colors.DodgerBlue));
        int choice = await LightEffectPicker.AskAsync(this, "Light effect while playing", "Used while " + _game.Name + " runs, with game lights on.",
            options.ToArray(), Math.Max(0, current), inputs);
        if (choice < 0 || choice >= options.Count) return;
        Profile.Lights = options[choice].Id;
        if (options[choice].Id is not { } id || !LightFx.UsesColor(id)) { Profile.LightColor = null; Profile.LightColor2 = null; }
        Saved();
    }

    private async void Resolution()
    {
        var sizes = DisplaySettings.All().Select(m => (m.Width, m.Height)).Distinct().Take(12).ToList();
        var labels = sizes.Select(s => $"{s.Width} × {s.Height}").Prepend("Don't change").ToArray();
        int choice = await Host.AskAsync("Resolution while playing", null, labels);
        if (choice < 0) return;
        (Profile.Width, Profile.Height) = choice == 0 ? (0, 0) : sizes[choice - 1];
        Saved();
    }

    private async void Refresh()
    {
        var rates = DisplaySettings.All().Select(m => m.RefreshRate).Distinct().OrderByDescending(r => r).Take(10).ToList();
        int choice = await Host.AskAsync("Refresh rate while playing",
            "If the display doesn't support the rate at the chosen resolution, it is left as it is.",
            rates.Select(r => r + " Hz").Prepend("Don't change").ToArray());
        if (choice < 0) return;
        Profile.RefreshRate = choice == 0 ? 0 : rates[choice - 1];
        Saved();
    }

    private async void HdrChoice()
    {
        if (Hdr.Get() == null)
        {
            await Host.AskAsync("HDR isn't available", "Windows reports that this display doesn't support HDR.", "OK");
            return;
        }
        int choice = await Host.AskAsync("HDR while playing", null, "Don't change", "On", "Off");
        if (choice < 0) return;
        Profile.Hdr = choice switch { 1 => true, 2 => false, _ => null };
        Saved();
    }

    private async void Plan()
    {
        var plans = await PowerSettings.GetPlansAsync();
        int choice = await Host.AskAsync("Power plan while playing", null, plans.Select(p => p.Name).Prepend("Don't change").ToArray());
        if (choice < 0) return;
        (Profile.PowerPlanId, Profile.PowerPlanName) = choice == 0 ? (null, null) : (plans[choice - 1].Id, plans[choice - 1].Name);
        Saved();
    }

    private async void TdpChoice(bool plugged)
    {
        var chip = TdpControl.Chip;
        if (chip == null) return;
        string when = plugged ? "when plugged in" : "on battery";
        int choice = await Host.AskAsync("TDP " + when, plugged ? "Used while the charger is connected." : "Used while running on battery.",
            plugged ? "Same as on battery" : "Default", "Choose a limit…");
        if (choice < 0) return;
        if (choice == 0)
        {
            if (plugged) Profile.TdpPluggedWatts = 0; else Profile.TdpWatts = 0;
            Saved();
            return;
        }
        var s = Host.Settings;
        int start = plugged ? (Profile.TdpPluggedWatts > 0 ? Profile.TdpPluggedWatts : s.TdpPluggedWatts > 0 ? s.TdpPluggedWatts : chip.Max)
                            : (Profile.TdpWatts > 0 ? Profile.TdpWatts : s.TdpWatts);
        var dialog = new SliderDialog("TDP " + when + " – " + _game.Name, "Applied while the game runs and put back when it closes.",
            "Watts", "\uE945", TdpControl.Clamp(start), null, chip.Min, chip.Max, v => v + " W", step: 1);
        if (Switch2Pages.Applies(this)) dialog.UseSwitch2Look();
        Host.Push(dialog);
        int watts = TdpControl.Clamp(await dialog.Result);
        if (plugged) Profile.TdpPluggedWatts = watts; else Profile.TdpWatts = watts;
        Saved();
    }

    /// <summary>NPU frame generation for this game: Settings' choice, or its own, and how many frames.</summary>
    private void AddFrameGen(GameProfile p)
    {
        if (!FrameGen.Possible || !_game.IsGame) return;
        var s = Host.Settings;
        AddHeader("NPU frame generation");
        string? guard = QuickResume.Blocker(_game) != null ? "This game has anti-cheat: online, an overlay like this could be against its rules" : null;
        AddRow("NPU frame generation", p.FrameGen switch { true => "On", false => "Off", _ => "Default (" + (s.FrameGen && guard == null ? "On" : "Off") + ")" }, "\uE916", click: async () =>
        {
            int choice = await Host.AskAsync("NPU frame generation for this game", "Extra frames between the game's own, worked out on the AMD NPU. Default follows Settings.", "Default", "On", "Off");
            if (choice < 0) return;
            if (choice == 1 && !await Host.EnsureFrameGenAsync()) return;
            Profile.FrameGen = choice switch { 1 => true, 2 => false, _ => null };
            Saved();
        }, subtitle: guard ?? "For smoother motion. The game needs to be in borderless or windowed mode");
        if (!FrameGen.Wanted(s, p)) return;
        AddRow("Frames", p.FrameGenMode == null ? "Default (" + FrameGen.ModeName(s.FrameGenMode) + ")" : FrameGen.ModeName(p.FrameGenMode), "\uE9E9", click: async () =>
        {
            int choice = await Host.AskAsync("Frames", null, FrameGen.Modes.Select(m => m.Name).Prepend("Default (Settings')").ToArray());
            if (choice < 0) return;
            Profile.FrameGenMode = choice == 0 ? null : FrameGen.Modes[choice - 1].Id;
            Saved();
        });
    }

    private async void PerformanceBoostChoice()
    {
        int choice = await Host.AskAsync("Performance Boost for this game", "Frees memory before the game starts. Default follows Settings.", "Default", "On", "Off");
        if (choice < 0) return;
        Profile.PerformanceBoost = choice switch { 1 => true, 2 => false, _ => null };
        Saved();
    }

    private async void BoostChoice()
    {
        int choice = await Host.AskAsync("CPU boost while playing", null, "Default", "On", "Off");
        if (choice < 0) return;
        Profile.CpuBoost = choice switch { 1 => true, 2 => false, _ => null };
        Profile.CpuBoostPlugged = null; // the same however it's powered
        Saved();
        UseNow();
    }

    private async void CpuChoice()
    {
        int[] caps = { 0, 100, 90, 80, 70, 60, 50 };
        int choice = await Host.AskAsync("Maximum CPU speed while playing", null, caps.Select(c => c == 0 ? "Default" : c >= 100 ? "No limit" : c + "%").ToArray());
        if (choice < 0) return;
        Profile.MaxCpu = caps[choice];
        Saved();
    }

    private async void CoresChoice()
    {
        int[] shares = { 0, 100, 75, 50, 25 };
        int choice = await Host.AskAsync("CPU cores in use while playing",
            "Windows parks the rest while the game runs, and your usual setting comes back when it closes. Demanding games want all of them.",
            shares.Select(c => (c == Profile.CpuCores ? "\u2713 " : "") + (c == 0 ? "Default (Settings')" : c >= 100 ? "All cores" : c + "% of the cores")).ToArray());
        if (choice < 0) return;
        Profile.CpuCores = shares[choice];
        Saved();
    }

    private async void PowerModeChoice()
    {
        var modes = TdpControl.WindowsPowerModes.Skip(1).ToArray(); // "Don't change" is "Default" here
        int choice = await Host.AskAsync("Windows power mode while playing", null, modes.Select(m => m.Name).Prepend("Default").ToArray());
        if (choice < 0) return;
        Profile.PowerMode = choice == 0 ? null : modes[choice - 1].Id;
        Profile.PowerModePlugged = null;
        Saved();
        UseNow();
    }

    private async void Output()
    {
        var outputs = await Task.Run(Audio.GetOutputs);
        int choice = await Host.AskAsync("Sound output while playing", null, outputs.Select(o => o.Name).Prepend("Don't change").ToArray());
        if (choice < 0) return;
        (Profile.AudioDeviceId, Profile.AudioDeviceName) = choice == 0 ? (null, null) : (outputs[choice - 1].Id, outputs[choice - 1].Name);
        Saved();
    }
}

/// <summary>One game's achievements, straight from the Y menu.</summary>
public sealed class GameAchievementsScreen : ListScreen
{
    private readonly Game _game;
    private readonly CancellationTokenSource _cts = new();
    private List<Achievement>? _list;
    private string? _note = "Loading achievements…";

    public GameAchievementsScreen(Game game) : base("Achievements – " + game.Name, "{Back}  Back")
    {
        _game = game;
    }

    public override void OnShown()
    {
        Rebuild();
        _ = LoadAsync();
    }

    public override void OnClosed() => _cts.Cancel();

    private async Task LoadAsync()
    {
        var ct = _cts.Token;
        try
        {
            var mine = await Task.Run(() => SteamStoreClient.GetAchievementsAsync(_game.AppId, ct), ct);
            if (mine != null)
            {
                _list = mine.OrderByDescending(a => a.Unlocked == true).ToList();
                _note = $"{mine.Count(a => a.Unlocked == true)} of {mine.Count} unlocked";
                if (Host.Achievements.NoteProgress(_game.AppId, mine)) Host.Achievements.Save();
            }
            else
            {
                var details = await Task.Run(() => SteamStoreClient.GetDetailsAsync(_game.AppId, ct), ct);
                _list = details?.HighlightedAchievements ?? new();
                _note = _list.Count == 0
                    ? "This game has no achievements, or Steam couldn't be reached."
                    : $"Showing {_list.Count} of {details!.AchievementTotal}. Set “Game details” to Public in your Steam " +
                      "profile's privacy settings to see them all and which ones you have.";
            }
        }
        catch (OperationCanceledException) { return; }
        if (Host.IsTop(this)) Rebuild();
    }

    protected override void Build()
    {
        if (_note != null) AddNote(_note);
        if (_list == null) return;
        foreach (var a in _list.Take(200))
        {
            var icon = new Image();
            if (a.Icon.Length > 0) _ = LoadAsync(icon, a.Icon);
            var achievement = a;
            bool guide = Labs.On("guides") && a.Unlocked != true;
            var row = AddRow(a.Description.Length > 0 ? a.Name + "  –  " + a.Description : a.Name,
                a.Unlocked switch { true => "Unlocked ✓", false => guide ? "How to get this" : "Locked", _ => guide ? "How to get this" : null }, icon: icon,
                click: guide ? () => ProcessUtil.Open(Labs.GuideSearch(_game, achievement.Name)) : null);
            if (a.Unlocked == false) row.Opacity = 0.6;
        }
    }

    private static async Task LoadAsync(Image view, string url) =>
        view.Source = await Task.Run(() => ImageLoader.FromUrlAsync(url, 64));
}


/// <summary>Ping, download and upload speed.</summary>
public sealed class SpeedTestScreen : ListScreen
{
    private readonly CancellationTokenSource _cts = new();
    private string _ping = "–", _down = "–", _up = "–";
    private string? _status;
    private bool _running;

    public SpeedTestScreen() : base("Network speed test") { }

    public override void OnClosed() => _cts.Cancel();

    protected override void Build()
    {
        AddRow(_running ? "Testing…" : "Start test", glyph: "\uE768", click: () => _ = RunAsync());
        if (_status != null) AddNote(_status);
        AddHeader("Results");
        AddRow("Ping", _ping, "\uE916");
        AddRow("Download", _down, "\uE896");
        AddRow("Upload", _up, "\uE898");
        AddNote("Measured against public speed-test servers (Cloudflare first, with others as a fallback). " +
                "The test can use a few hundred MB on a fast connection, so avoid it on a metered one.");
    }

    private async Task RunAsync()
    {
        if (_running) return;
        _running = true;
        var ct = _cts.Token;
        try
        {
            _ping = _down = _up = "…";
            _status = "Measuring ping…";
            Rebuild();
            var ping = await SpeedTest.PingAsync();
            _ping = ping == null ? "No reply" : $"{ping:0} ms";

            _status = "Measuring download speed…";
            Rebuild();
            var down = await Task.Run(() => SpeedTest.DownloadAsync(ct), ct);
            _down = down == null ? "No test server answered" : $"{down:0.#} Mbps";

            _status = "Measuring upload speed…";
            Rebuild();
            var up = await Task.Run(() => SpeedTest.UploadAsync(ct), ct);
            _up = up == null ? "Not available" : $"{up:0.#} Mbps";
            _status = null;
        }
        catch (OperationCanceledException) { return; }
        finally { _running = false; }
        if (Host.IsTop(this)) Rebuild();
    }
}

/// <summary>Live picture of the controller: sticks, triggers and every button, plus a rumble test.</summary>
public sealed class ControllerTestScreen : Screen
{
    private static readonly (string Label, ushort Mask)[] ButtonMap =
    {
        ("A", 0x1000), ("B", 0x2000), ("X", 0x4000), ("Y", 0x8000), ("LB", 0x0100), ("RB", 0x0200),
        ("View", 0x0020), ("Menu", 0x0010), ("L3", 0x0040), ("R3", 0x0080),
        ("Up", 0x0001), ("Down", 0x0002), ("Left", 0x0004), ("Right", 0x0008), ("Guide", 0x0400)
    };

    private const double StickSize = 150;

    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromMilliseconds(33) };
    private readonly Ellipse _leftDot = Dot(), _rightDot = Dot();
    private readonly Border _leftTrigger = Bar(), _rightTrigger = Bar();
    private readonly Dictionary<ushort, Border> _chips = new();
    private readonly TextBlock _status = Ui.Text("", 18, "SubtleBrush");
    private readonly Button _first;

    public ControllerTestScreen()
    {
        var sticks = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 6, 0, 0) };
        sticks.Children.Add(TriggerColumn("LT", _leftTrigger));
        sticks.Children.Add(StickPad("Left stick", _leftDot));
        sticks.Children.Add(StickPad("Right stick", _rightDot));
        sticks.Children.Add(TriggerColumn("RT", _rightTrigger));

        var chips = new WrapPanel { Margin = new Thickness(0, 18, 0, 0), MaxWidth = 760, HorizontalAlignment = HorizontalAlignment.Left };
        foreach (var (label, mask) in ButtonMap)
        {
            var chip = new Border
            {
                MinWidth = 62, Height = 40, CornerRadius = new CornerRadius(20), Margin = new Thickness(0, 0, 8, 8),
                Padding = new Thickness(12, 0, 12, 0), BorderThickness = new Thickness(2),
                Child = new TextBlock { Text = label, FontSize = 16, FontWeight = FontWeights.SemiBold,
                    HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center }
            };
            ((TextBlock)chip.Child).SetResourceReference(TextBlock.ForegroundProperty, "FgBrush");
            chip.SetResourceReference(Border.BorderBrushProperty, "SubtleBrush");
            _chips[mask] = chip;
            chips.Children.Add(chip);
        }

        var actions = new StackPanel { Width = 420, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 10, 0, 0) };
        _first = Ui.Row("Rumble test: light", glyph: "\uE7FC");
        _first.Click += (_, _) => Host.RumbleTest(35);
        actions.Children.Add(_first);
        var strong = Ui.Row("Rumble test: strong", glyph: "\uE7FC");
        strong.Click += (_, _) => Host.RumbleTest(100);
        actions.Children.Add(strong);

        var body = new StackPanel();
        body.Children.Add(_status);
        body.Children.Add(sticks);
        body.Children.Add(chips);
        body.Children.Add(actions);
        SetPage("Controller test", body, "{Back}  Back  (it lights up here too)");
        if (Switch2Pages.PcPage(this)) UseSwitch2Cards("Controller test", Switch2Pages.PcGlyph(this));

        _timer.Tick += (_, _) => Refresh();
    }

    private static Ellipse Dot()
    {
        var dot = new Ellipse { Width = 26, Height = 26 };
        dot.SetResourceReference(Shape.FillProperty, "AccentBrush");
        return dot;
    }

    private static Border Bar()
    {
        var bar = new Border { Width = 26, Height = 0, VerticalAlignment = VerticalAlignment.Bottom, CornerRadius = new CornerRadius(4) };
        bar.SetResourceReference(Border.BackgroundProperty, "AccentBrush");
        return bar;
    }

    private static FrameworkElement StickPad(string label, Ellipse dot)
    {
        var ring = new Ellipse { Width = StickSize, Height = StickSize, StrokeThickness = 3 };
        ring.SetResourceReference(Shape.StrokeProperty, "SubtleBrush");
        ring.SetResourceReference(Shape.FillProperty, "CircleBrush");
        var canvas = new Canvas { Width = StickSize, Height = StickSize };
        canvas.Children.Add(ring);
        canvas.Children.Add(dot);
        var caption = Ui.Text(label, 15, "SubtleBrush");
        caption.HorizontalAlignment = HorizontalAlignment.Center;
        caption.Margin = new Thickness(0, 6, 0, 0);
        var stack = new StackPanel { Margin = new Thickness(18, 0, 18, 0) };
        stack.Children.Add(canvas);
        stack.Children.Add(caption);
        return stack;
    }

    private static FrameworkElement TriggerColumn(string label, Border bar)
    {
        var track = new Grid { Width = 26, Height = StickSize };
        var back = new Border { CornerRadius = new CornerRadius(4) };
        back.SetResourceReference(Border.BackgroundProperty, "TileBrush");
        track.Children.Add(back);
        track.Children.Add(bar);
        var caption = Ui.Text(label, 15, "SubtleBrush");
        caption.HorizontalAlignment = HorizontalAlignment.Center;
        caption.Margin = new Thickness(0, 6, 0, 0);
        var stack = new StackPanel { Margin = new Thickness(10, 0, 10, 0) };
        stack.Children.Add(track);
        stack.Children.Add(caption);
        return stack;
    }

    public override void FocusDefault() => _first.Focus();

    public override void OnShown()
    {
        _timer.Start();
        Refresh();
    }

    public override void OnClosed() => _timer.Stop();

    // Nothing to read with SquareDeck in the background: the readout pauses.
    public override void OnAppRest(bool resting) { if (resting) _timer.Stop(); else if (Host.IsTop(this)) _timer.Start(); }

    private static void Place(Ellipse dot, short x, short y)
    {
        double half = StickSize / 2, reach = half - 16;
        Canvas.SetLeft(dot, half + x / 32767.0 * reach - dot.Width / 2);
        Canvas.SetTop(dot, half - y / 32767.0 * reach - dot.Height / 2);
    }

    private void Refresh()
    {
        var s = Host.PadState;
        _status.Text = s.Connected
            ? "Controller connected" + (Host.ControllerBattery is string b ? "  ·  battery: " + b : "")
            : "No controller detected. Connect one or press a button on it.";

        Place(_leftDot, s.LeftX, s.LeftY);
        Place(_rightDot, s.RightX, s.RightY);
        _leftTrigger.Height = s.LeftTrigger / 255.0 * StickSize;
        _rightTrigger.Height = s.RightTrigger / 255.0 * StickSize;

        foreach (var (mask, chip) in _chips)
        {
            if ((s.Buttons & mask) != 0) chip.SetResourceReference(Border.BackgroundProperty, "AccentBrush");
            else chip.Background = Brushes.Transparent;
        }
    }
}

/// <summary>The game stores installed on this PC, and a way to get the others.</summary>
public sealed class StoresScreen : GridScreen
{
    protected override bool UsesWeb => true; // 9.2.7: says so in the footer when offline
    /// <summary>ubiquity: the page is laid out like its home screen (see <see cref="BuildShowcase"/>).</summary>
    private readonly bool _cine = !Switch2Pages.On && Looks.Current.Id is "ubiquity" or "aniki" or "solaris" or "orbit";
    /// <summary>SquareDeck: labeled rows ("Stores", "More") with no big space at the top, like a handheld's library.</summary>
    private readonly bool _rows = !Switch2Pages.On && Looks.Current.Id == "deck";

    /// <summary>Experimental: Switch 2 style pages. Sections on the left, the stores as settings rows on the right.</summary>
    private readonly bool _s2 = Switch2Pages.On;
    private readonly StackPanel _s2Nav = new() { Margin = new Thickness(0, 6, 0, 10) };
    private readonly StackPanel _s2Rows = new() { Margin = new Thickness(0, 0, 18, 30) };
    private readonly ScrollViewer _s2Scroll = new()
    {
        VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
        PanningMode = PanningMode.VerticalOnly, Focusable = false
    };
    private double TileSize => _cine ? 150 : 170;
    private List<StoreApp> _all = new();
    private readonly WrapPanel _more = new();
    /// <summary>Free games, the wishlist and the release calendar: their own section, under the stores.</summary>
    private readonly WrapPanel _deals = new();
    private TextBlock? _dealsLabel;
    private readonly Image _heroImage = new() { Height = 150, MaxWidth = 300, Stretch = Stretch.Uniform, HorizontalAlignment = HorizontalAlignment.Left };
    private readonly TextBlock _heroGlyph = Ui.Glyph("", 110, "AccentBrush");
    private readonly TextBlock _heroName = Ui.Text("", 44, "FgBrush");
    private readonly TextBlock _heroAbout = Ui.Text("", 17, "SubtleBrush");

    public StoresScreen() : base("Stores", "{Select}  Open      {Back}  Back")
    {
        // 9.3.0: Hide or uninstall shows only on a store app (not Free games, Buy Steam Keys, the wishlist, Recomp Zone,
        // Retro Lounge, the cloud services and the rest, where Y does nothing).
        AddHandler(UIElement.GotKeyboardFocusEvent, new System.Windows.Input.KeyboardFocusChangedEventHandler((_, e) =>
            SetHints(e.NewFocus is Button { Tag: StoreApp } ? "{Select}  Open      {Options}  Hide or uninstall      {Back}  Back" : "{Select}  Open      {Back}  Back")));
        if (!_s2) return;
        _s2Scroll.Content = _s2Rows;
        ReplaceBody(Switch2Pages.Shell(_s2Nav, _s2Scroll, drawer: false, keepNav: true)); // 9.2.6: its sections stay open (no fold-away blade)
        UseSwitch2Chrome("Stores", "\uE719");
    }

    /// <summary>A store that was just installed: highlighted the next time this page fills in.</summary>
    internal static string? HighlightNext { get; set; }

    private StoreWatch? _watch;

    public override void OnShown() => _ = LoadAsync();

    public override void OnResumed()
    {
        if (_s2) RefreshSwitch2Colors();
        _ = LoadAsync(); // a store may just have been installed or removed
    }

    public override void OnClosed() => _watch?.Stop();

    private static string? NameOf(object? tag) => tag switch { StoreApp s => s.Name, string s => s, _ => null };

    private async Task LoadAsync()
    {
        _all = await Task.Run(Stores.Detect);
        // Installed or removed while this page is open (from its website, say): the page fills in again by itself.
        _watch ??= new StoreWatch(() => Host is { IsActive: true } && Host.IsTop(this), () => _ = LoadAsync());
        if (Host.IsOpen(this)) _watch.Showing(_all);
        string? highlight = HighlightNext ?? NameOf((System.Windows.Input.Keyboard.FocusedElement as Button)?.Tag);
        HighlightNext = null;
        Tiles.Children.Clear();
        _more.Children.Clear();
        _deals.Children.Clear();
        if (_cine || _rows) BuildShowcase();
        else if (!Body.Children.Contains(_deals))
        {
            // The plain grid: the stores, then their own section for deals and releases.
            _dealsLabel = Ui.Text("Deals and releases", 22, "FgBrush", bold: true);
            _dealsLabel.Margin = new Thickness(10, 26, 0, 10);
            Body.Children.Insert(Body.Children.IndexOf(Tiles) + 1, _dealsLabel);
            Body.Children.Insert(Body.Children.IndexOf(Tiles) + 2, _deals);
        }
        var hidden = Host.Settings.HiddenStores;

        // Recomp Zone first: native PC versions of classic games, made by fans.
        if (Labs.On("recomp"))
        {
            // Recomp Zone's own emblem (the SquareDeck mark in Recomp Zone's colors), or a plain icon without it.
            string emblem = System.IO.Path.Combine(AppContext.BaseDirectory, "RecompZone", "logo.png");
            FrameworkElement face = GlyphBox(TileSize, TileSize, "\uE7FC");
            if (System.IO.File.Exists(emblem) && ImageLoader.FromFile(emblem, (int)(TileSize * 2)) is { } picture)
            {
                var box = ImageBox(TileSize, TileSize, out var image);
                image.Source = picture;
                face = box;
            }
            AddTile(face, _cine ? null : "Recomp Zone", TileSize, () => Host.Push(new RecompZoneScreen()), "Recomp Zone");
        }

        // Retro Lounge beside it: emulators and your own classic games (it lives in the Library too).
        {
            FrameworkElement face = GlyphBox(TileSize, TileSize, "\uE7FC");
            if (RetroUi.Logo((int)(TileSize * 2)) is { } picture)
            {
                var box = ImageBox(TileSize, TileSize, out var image);
                image.Source = picture;
                face = box;
            }
            AddTile(face, _cine ? null : "Retro Lounge", TileSize, () => Host.Push(new RetroLoungeScreen()), "Retro Lounge");
        }

        foreach (var store in _all.Where(s => s.Installed && !hidden.Contains(s.Name)))
        {
            var s = store;
            var box = ImageBox(TileSize, TileSize, out var icon);
            icon.Stretch = Stretch.Uniform;
            icon.Margin = new Thickness(34);
            AddTile(box, _cine ? null : s.Name, TileSize, () => OpenStore(s), s);
            // The store's own logo where SquareDeck has one; otherwise its app icon on a gradient of its colors.
            // The store app's own square icon fills the tile (Ubisoft, Rockstar, Battle.net, EA, GOG).
            if (StoreLogos.AppTile(s.Name) is { } app) { icon.Source = app; icon.Margin = new Thickness(0); icon.Stretch = Stretch.UniformToFill; }
            else if (StoreLogos.For(s.Name) is { } logo) { icon.Source = logo; icon.Margin = new Thickness(28); }
            else _ = LoadIconAsync(icon, box, s);
        }

        // Cloud gaming services turned on in Settings, with their logos.
        foreach (var service in CloudService.All.Where(c => Host.Settings.CloudServices.Contains(c.Id)))
        {
            var cs = service;
            AddTile(cs.Face(TileSize, TileSize, _cine ? 2 : 18), _cine ? null : cs.Name, TileSize, () => Host.Push(new CloudGameScreen(cs)), cs.Name);
        }

        // Deals and releases, in their own section: free games, the wishlist and its prices, the release calendar.
        int onSale = Host.PriceWatch.Games.Count(g => g.OnSale);
        Panel? extras = _cine || _rows ? _more : null;
        double small = _cine ? 110 : TileSize;
        if (Labs.On("freegames"))
            AddTile(GlyphBox(small, small, "\uE719"), _cine ? null : "Free games", small, () => Host.Push(PlayPages.FreeGames()), "Free games", _deals);
        // Buy Steam Keys: a key store on a page of its own (StoreWebScreen), signed in and easy to leave.
        AddTile(GlyphBox(small, small, StoreWebScreen.Loaded.Glyph), _cine ? null : "Buy Steam Keys", small, () => Host.Push(StoreWebScreen.Open(StoreWebScreen.Loaded)), "Buy Steam Keys", _deals);
        string wish = onSale > 0 ? $"Wishlist · {onSale} on sale" : "Wishlist and sales";
        AddTile(GlyphBox(small, small, "\uE8EC"), _cine ? null : wish, small, () => Host.Push(new WishlistScreen()), wish, _deals);
        AddTile(GlyphBox(small, small, "\uE787"), _cine ? null : "Release calendar", small, () => Host.Push(new ReleaseCalendarScreen()), "Release calendar", _deals);
        var addMore = AddTile(GlyphBox(small, small, "\uE710"), _cine ? null : "Add more stores and Streaming Platforms", small, () => Host.Push(new AddStoresScreen()), "Add more stores and Streaming Platforms", extras);
        // A long name: on more than one line under its tile, rather than cut off.
        if (addMore.Content is StackPanel { Children: [_, TextBlock addName, ..] }) addName.TextWrapping = TextWrapping.Wrap;
        {
            // Nexus Mods' own logo (StoreLogos\nexus.png), or its icon without it.
            FrameworkElement face = GlyphBox(small, small, StoreWebScreen.NexusMods.Glyph);
            if (StoreLogos.For("Nexus Mods") is { } nexusLogo)
            {
                var box = ImageBox(small, small, out var image);
                image.Source = nexusLogo;
                image.Stretch = Stretch.Uniform;
                image.Margin = new Thickness(small * 0.16);
                face = box;
            }
            AddTile(face, _cine ? null : "Nexus Mods", small, () => Host.Push(StoreWebScreen.Open(StoreWebScreen.NexusMods)), "Nexus Mods", extras);
        }
        int hiddenInstalled = _all.Count(s => s.Installed && hidden.Contains(s.Name));
        if (hiddenInstalled > 0)
            AddTile(GlyphBox(small, small, "\uE7B3"), _cine ? null : $"Hidden stores ({hiddenInstalled})", small, () => _ = ShowHiddenAsync(), $"Hidden stores ({hiddenInstalled})", extras);
        if (_cine) HookShowcase();
        if (_s2) BuildSwitch2();
        // Back on the same tile, or on the store that was just installed.
        var tile = highlight == null ? null
            : new Panel[] { Tiles, _more, _deals, _s2Rows }.SelectMany(p => p.Children.OfType<Button>()).FirstOrDefault(b => NameOf(b.Tag) == highlight);
        if (tile != null && Host.IsTop(this)) FocusLater(tile);
        else FocusDefaultLater();
    }

    /// <summary>
    /// The Switch 2 layout. The tiles built above become settings rows, the same buttons (so choosing one and Y work as
    /// before): a small picture, the name, a line about it in gray and, for a store, "Installed" in blue. They're
    /// grouped under bar-and-name headings (Your stores, Cloud gaming, Deals and releases, More), listed on the left
    /// too: moving onto one there scrolls to it, choosing it goes to its first row.
    /// </summary>
    private void BuildSwitch2()
    {
        var cloudNames = new HashSet<string>(CloudService.All.Select(c => c.Name));
        var stores = Tiles.Children.OfType<Button>().Where(b => !(b.Tag is string n && cloudNames.Contains(n))).ToList();
        var cloud = Tiles.Children.OfType<Button>().Except(stores).ToList();
        var deals = _deals.Children.OfType<Button>().ToList();
        var more = _more.Children.OfType<Button>().ToList();
        // In the plain grid, Add more stores and Hidden stores sit with the stores: they belong under More here.
        foreach (var b in stores.Where(b => b.Tag is string n && (n == "Add more stores and Streaming Platforms" || n.StartsWith("Hidden stores"))).ToList()) { stores.Remove(b); more.Add(b); }
        foreach (var b in deals.Where(b => b.Tag is string n && (n == "Add more stores and Streaming Platforms" || n.StartsWith("Hidden stores"))).ToList()) { deals.Remove(b); more.Add(b); }
        Tiles.Children.Clear();
        _deals.Children.Clear();
        _more.Children.Clear();

        var focused = System.Windows.Input.Keyboard.FocusedElement as Button;
        _s2Rows.Children.Clear();
        _s2Nav.Children.Clear();
        _s2Rows.Children.Add(Switch2Pages.PageTitle("Stores", stores.Count(b => b.Tag is StoreApp) is int n && n > 0 ? (n == 1 ? "1 store installed" : $"{n} stores installed") : null));
        int group = 0;
        void Section(string name, List<Button> items)
        {
            if (items.Count == 0) return;
            var heading = Switch2Settings.Header(name);
            _s2Rows.Children.Add(heading);
            foreach (var b in items) _s2Rows.Children.Add(AsRow(b));
            if (group++ > 0 && name == "More") _s2Nav.Children.Add(Switch2Pages.NavLine());
            var first = items[0];
            var nav = Switch2Pages.NavItem(name, items.Count.ToString(), false, () => first.Focus());
            nav.GotKeyboardFocus += (_, _) =>
            {
                foreach (var other in _s2Nav.Children.OfType<Button>()) other.Tag = ReferenceEquals(other, nav) ? "selected" : null;
                _s2Scroll.ScrollToVerticalOffset(Math.Max(0, heading.TranslatePoint(new Point(0, 0), _s2Rows).Y - 20));
            };
            // Moving through the rows marks their section on the left.
            foreach (var b in items)
                b.GotKeyboardFocus += (_, _) => { foreach (var other in _s2Nav.Children.OfType<Button>()) other.Tag = ReferenceEquals(other, nav) ? "selected" : null; };
            _s2Nav.Children.Add(nav);
        }
        Section("Your stores", stores);
        Section("Cloud gaming", cloud);
        Section("Deals and releases", deals);
        Section("More", more);
        if (_s2Nav.Children.OfType<Button>().FirstOrDefault() is { } top) top.Tag = "selected";
        if (focused != null && _s2Rows.Children.Contains(focused)) FocusLater(focused);
    }

    public override void FocusDefault()
    {
        if (_s2 && _s2Rows.Children.OfType<Button>().FirstOrDefault() is { } first) first.Focus();
        else base.FocusDefault();
    }

    /// <summary>A tile as a Switch 2 settings row: its picture small on the left, the name, a line about it, a value.</summary>
    private Button AsRow(Button tile)
    {
        if (tile.Content is not StackPanel stack || stack.Children.Count == 0) return tile;
        var picture = stack.Children[0];
        stack.Children.Clear();
        // The tile's picture made small: symbols drawn bigger first, so they don't shrink to nothing.
        if (picture is Border { Child: TextBlock glyph }) glyph.FontSize = 90;
        var small = new Viewbox { Width = 56, Height = 56, Stretch = Stretch.Uniform, Child = picture, VerticalAlignment = VerticalAlignment.Center };

        string name = tile.Tag switch { StoreApp s => s.Name, string s => s, _ => "" };
        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(76) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        small.HorizontalAlignment = HorizontalAlignment.Left;
        grid.Children.Add(small);
        var words = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 14, 0) };
        words.Children.Add(new TextBlock { Text = name.Split(" · ")[0], FontSize = 20, TextTrimming = TextTrimming.CharacterEllipsis });
        var about = Ui.Text(About(tile.Tag), 15, "SubtleBrush");
        about.TextTrimming = TextTrimming.CharacterEllipsis;
        about.Margin = new Thickness(0, 3, 0, 0);
        words.Children.Add(about);
        Grid.SetColumn(words, 1);
        grid.Children.Add(words);
        string value = tile.Tag switch
        {
            StoreApp => "Installed",
            "Recomp Zone" or "Retro Lounge" => "Built-in",
            string s when s.Contains(" · ") => s.Split(" · ")[1],
            _ => ""
        };
        if (value.Length > 0)
        {
            var v = Ui.Text(value, 19, "AccentBrush");
            v.VerticalAlignment = VerticalAlignment.Center;
            Grid.SetColumn(v, 2);
            grid.Children.Add(v);
        }
        tile.Content = grid;
        tile.Style = Switch2Settings.RowStyle;
        tile.MinHeight = 82;
        tile.Margin = new Thickness(0);
        tile.Width = double.NaN;
        return tile;
    }

    /// <summary>A line about a tile: what opening it does.</summary>
    private static string About(object? tag) => tag switch
    {
        StoreApp s => "Opens " + s.Name + "  ·  Y to hide or uninstall",
        string s when s.StartsWith("Wishlist") => "Prices and release days of the games you want",
        "Release calendar" => "What's coming out, day by day",
        "Free games" => "Games you can keep for free right now",
        "Buy Steam Keys" => "Cheaper Steam keys from Loaded, signed in on its own page",
        "Add more stores and Streaming Platforms" => "Install another game store or launcher",
        "Nexus Mods" => "Mods for your games, signed in on its own page",
        "Recomp Zone" => "Native PC versions of classic console games, rebuilt by fans",
        "Retro Lounge" => "Emulators and your own classic games in one place",
        string s when s.StartsWith("Hidden") => "Stores you've hidden from this page",
        string s => "Play " + s + " in the cloud",
        _ => ""
    };

    /// <summary>
    /// ubiquity's Stores page, laid out like its home screen: the store you're on large at the top left (its logo, its
    /// name in thin spaced capitals, a line about it), "S T O R E S" over a row of small square tiles, then
    /// "M O R E" over smaller ones for the wishlist, the release calendar and adding stores. No names under the tiles.
    /// </summary>
    private void BuildShowcase()
    {
        Body.Children.Clear();
        Body.Margin = new Thickness(40, 0, 0, 0);
        string look = Looks.Current.Id;
        var hero = new StackPanel { Margin = new Thickness(8, 10, 0, 34), Height = 300, Visibility = _cine ? Visibility.Visible : Visibility.Collapsed };
        var picture = new Grid { Height = 150, HorizontalAlignment = HorizontalAlignment.Left };
        _heroGlyph.HorizontalAlignment = HorizontalAlignment.Left;
        _heroGlyph.VerticalAlignment = VerticalAlignment.Center;
        _heroImage.Effect = new System.Windows.Media.Effects.DropShadowEffect { BlurRadius = 24, ShadowDepth = 0, Opacity = 0.6 };
        picture.Children.Add(_heroImage);
        picture.Children.Add(_heroGlyph);
        hero.Children.Add(picture);
        // The name in each look's type: thin spaced capitals (ubiquity), heavy (Aniki), light capitals (Solaris), light (Orbit).
        _heroName.FontWeight = look switch { "aniki" => FontWeights.Black, _ => FontWeights.Light };
        _heroName.FontSize = look switch { "aniki" => 56, "solaris" => 60, "orbit" => 50, _ => 44 };
        _heroName.Margin = new Thickness(0, 22, 0, 0);
        hero.Children.Add(_heroName);
        var line = new Border { Width = 64, Height = 2, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(2, 12, 0, 10),
                                Visibility = look == "ubiquity" ? Visibility.Visible : Visibility.Collapsed };
        line.SetResourceReference(Border.BackgroundProperty, "AccentBrush");
        hero.Children.Add(line);
        if (look != "ubiquity") _heroAbout.Margin = new Thickness(2, 10, 0, 0);
        _heroAbout.TextWrapping = TextWrapping.Wrap;
        _heroAbout.TextTrimming = TextTrimming.None;
        _heroAbout.MaxWidth = 720;
        hero.Children.Add(_heroAbout);
        Body.Children.Add(hero);

        TextBlock Label(string text)
        {
            var l = look switch
            {
                "ubiquity" => Ui.Text(LookChrome.Spaced(text), 14, "SubtleBrush"),
                "solaris" => Ui.Text(text.ToUpperInvariant(), 13, "AccentBrush", bold: true),
                "deck" => Ui.Text(text, 22, "FgBrush", bold: true),
                _ => Ui.Text(text, 20, "FgBrush", bold: look == "aniki")
            };
            if (look == "orbit") l.FontWeight = FontWeights.Light;
            l.Margin = new Thickness(10, 0, 0, look == "deck" ? 8 : 2);
            return l;
        }
        Body.Children.Add(Label("Stores"));
        Body.Children.Add(Tiles);
        var dealsLabel = Label("Deals and releases");
        dealsLabel.Margin = new Thickness(10, 18, 0, 2);
        Body.Children.Add(dealsLabel);
        Body.Children.Add(_deals);
        var moreLabel = Label("More");
        moreLabel.Margin = new Thickness(10, 18, 0, 2);
        Body.Children.Add(moreLabel);
        Body.Children.Add(_more);
    }

    /// <summary>Moving onto a tile shows it in the big space at the top.</summary>
    private void HookShowcase()
    {
        foreach (var tile in Tiles.Children.OfType<Button>().Concat(_deals.Children.OfType<Button>()).Concat(_more.Children.OfType<Button>()))
        {
            var t = tile;
            t.GotKeyboardFocus += (_, _) => ShowInHero(t);
        }
    }

    private void ShowInHero(Button tile)
    {
        // The tile's own picture (a store's logo) or its symbol (the wishlist, the calendar...).
        var image = FindChild<Image>(tile);
        var glyph = FindChild<TextBlock>(tile, g => Equals(g.FontFamily, Ui.IconFont));
        if (image?.Source != null && glyph == null)
        {
            _heroImage.Source = image.Source;
            _heroImage.Visibility = Visibility.Visible;
            _heroGlyph.Visibility = Visibility.Collapsed;
        }
        else
        {
            _heroGlyph.Text = glyph?.Text ?? "\uE719";
            _heroGlyph.Visibility = Visibility.Visible;
            _heroImage.Visibility = Visibility.Collapsed;
        }
        string name = tile.Tag switch { StoreApp s => s.Name, string s => s, _ => "" };
        string shown = name.Split(" · ")[0];
        _heroName.Text = Looks.Current.Id switch { "ubiquity" => LookChrome.Spaced(shown), "solaris" => shown.ToUpperInvariant(), _ => shown };
        _heroAbout.Text = tile.Tag switch
        {
            StoreApp s => $"Opens {s.Name}.  Press Y to hide it from this page or uninstall it.",
            string s when s.StartsWith("Wishlist") => s.Contains("on sale") ? s.Split(" · ")[1] + " from your wishlist. Prices and release days of the games you want." : "Prices and release days of the games you want.",
            "Release calendar" => "What's coming out, day by day.",
            "Free games" => "Games you can keep for free right now, from the stores' giveaways.",
            "Buy Steam Keys" => "Steam keys for less from Loaded, on a page of its own. Sign in once and stay signed in; View or B closes it.",
            "Add more stores and Streaming Platforms" => "Install another game store or launcher.",
            "Nexus Mods" => "Mods for your games from Nexus Mods, on a page of its own. Sign in once and stay signed in; View or B closes it.",
            "Recomp Zone" => "Native PC versions of classic console games, rebuilt by fans. Bring your own copy of the game.",
            "Retro Lounge" => "Emulators and your own classic games in one place: get the emulators your consoles need and play.",
            string s when s.StartsWith("Hidden") => "Stores you've hidden from this page. Pick one to show it again.",
            string s => "Play " + s + " in the cloud.",
            _ => ""
        };
    }

    private static T? FindChild<T>(DependencyObject root, Func<T, bool>? match = null) where T : DependencyObject
    {
        foreach (var child in LogicalTreeHelper.GetChildren(root).OfType<DependencyObject>())
        {
            if (child is T found && (match == null || match(found))) return found;
            if (FindChild(child, match) is { } deeper) return deeper;
        }
        return null;
    }

    public override bool OnAction(NavAction action)
    {
        if (action == NavAction.Y && System.Windows.Input.Keyboard.FocusedElement is Button { Tag: StoreApp store })
        {
            _ = OptionsAsync(store);
            return true;
        }
        return false;
    }

    /// <summary>
    /// Opens a store; with Experimental "Store opening animations" on, its opening animation plays until it's up
    /// (not for RecompLauncher, which is SquareDeck's own neighbour rather than a shop).
    /// </summary>
    private void OpenStore(StoreApp s)
    {
        if (StoreOpeningScreen.On && s.Name != RecompLauncher.Name) { Host.Push(new StoreOpeningScreen(s)); return; }
        if (!Stores.Open(s)) _ = Host.AskAsync("Couldn't open " + s.Name, "Its app didn't start.", "OK");
    }

    private async Task OptionsAsync(StoreApp store)
    {
        int choice = await Host.AskWithIconsAsync(store.Name, null,
            ("Open", "\uE8A7"), ("Hide from this page", "\uE7B3"), ("Uninstall from this PC", "\uE74D"), ("Cancel", "\uE711"));
        switch (choice)
        {
            case 0:
                OpenStore(store);
                break;
            case 1:
                if (!Host.Settings.HiddenStores.Contains(store.Name)) Host.Settings.HiddenStores.Add(store.Name);
                Host.Settings.Save();
                await LoadAsync();
                break;
            case 2:
                await UninstallAsync(store);
                break;
        }
    }

    private async Task UninstallAsync(StoreApp store)
    {
        if (await Host.AskAsync("Uninstall " + store.Name + "?",
                "Its own uninstaller may open and ask you to confirm. Games installed through it are usually removed with it, " +
                "or stop working until it is reinstalled.", "Cancel", "Uninstall") != 1) return;

        bool ok = false;
        await Host.RunBusyAsync("Uninstalling " + store.Name + "\u2026", async () => ok = await Stores.UninstallAsync(store));
        if (ok)
        {
            Host.Settings.HiddenStores.Remove(store.Name);
            Host.Settings.Save();
        }
        else if (await Host.AskAsync("Couldn't uninstall " + store.Name,
                     "The Windows Package Manager couldn't remove it, or the uninstall was cancelled. You can remove it from " +
                     "Windows Settings > Apps instead.", "Open Installed apps", "Close") == 0)
        {
            ProcessUtil.Open("ms-settings:appsfeatures");
        }
        await LoadAsync();
    }

    private async Task ShowHiddenAsync()
    {
        var hidden = _all.Where(s => s.Installed && Host.Settings.HiddenStores.Contains(s.Name)).ToList();
        if (hidden.Count == 0) return;
        int choice = await Host.AskAsync("Hidden stores", "Pick one to show it on this page again.",
            hidden.Select(s => "Show " + s.Name).Append("Show all").ToArray());
        if (choice < 0) return;
        if (choice == hidden.Count) Host.Settings.HiddenStores.Clear();
        else Host.Settings.HiddenStores.Remove(hidden[choice].Name);
        Host.Settings.Save();
        await LoadAsync();
    }

    /// <summary>The store app's own icon, on a gradient made from its colors.</summary>
    private static async Task LoadIconAsync(Image view, Border box, StoreApp store)
    {
        var (icon, gradient) = await Task.Run(() =>
        {
            var source = store.ExePath != null ? ShellThumb.Get(store.ExePath, 256)
                : store.OpenTarget != null && store.OpenTarget.StartsWith("shell:") ? ShellThumb.Get(store.OpenTarget, 256)
                : null;
            return (source, source == null ? null : ImageLoader.GradientFrom(source));
        });
        if (icon == null) return;
        view.Source = icon;
        box.Background = gradient;
    }
}

public sealed class AddStoresScreen : ListScreen
{
    private List<StoreApp>? _missing;
    private string? _busy;

    public AddStoresScreen() : base("Add more stores and Streaming Platforms") { }

    private StoreWatch? _watch;

    public override void OnShown()
    {
        Rebuild();
        _ = LoadAsync();
    }

    public override void OnClosed() => _watch?.Stop();

    /// <summary>Back from the install's progress: what's being installed, or what's left to install.</summary>
    public override void OnResumed()
    {
        base.OnResumed();
        if (_missing == null) return;
        Rebuild();
        _ = LoadAsync();
    }

    private async Task LoadAsync()
    {
        var all = await Task.Run(Stores.Detect);
        _missing = all.Where(s => !s.Installed).ToList();
        // One installed from its website leaves this list by itself.
        _watch ??= new StoreWatch(() => _busy == null && Host is { IsActive: true } && Host.IsTop(this), () => _ = LoadAsync());
        if (Host.IsOpen(this)) _watch.Showing(all);
        if (Host.IsTop(this)) Rebuild();
    }

    protected override void Build()
    {
        BuildCloud();
        AddHeader("Stores to install");
        if (AppInstalls.Current is { } job)
        {
            AddRow(Loc.F("Installing {0}\u2026", job.Name), "Show progress", "\uE896", click: () => { if (AppInstalls.Current is { } now) Host.Push(new AppInstallScreen(now)); else Rebuild(); });
            return;
        }
        if (_missing == null) { AddNote("Checking which stores are installed…"); return; }
        if (_missing.Count == 0) { AddNote("Every store this launcher knows about is already installed."); return; }

        AddNote("Choose a store to install it. Its games then appear in your library after the next rescan.");
        foreach (var store in _missing)
        {
            var s = store;
            // The store's app icon, else its logo (Epic Games, Xbox and Steam have a logo and no app icon: they used
            // to get the plain download glyph here).
            var picture = (StoreLogos.AppTile(s.Name) ?? StoreLogos.For(s.Name)) is { } app ? new Image { Source = app } : null;
            AddRow(s.Name, "Not installed", picture == null ? "\uE896" : null, picture, click: () => Install(s));
        }
    }

    /// <summary>Cloud gaming services: nothing to install, just switch each on to give it a tile on the Stores page.</summary>
    private void BuildCloud()
    {
        var settings = Host.Settings;
        AddHeader("Cloud gaming");
        AddNote("Play in the cloud with nothing to download. Each service you turn on gets a tile on the Stores page (these are the same switches as in Settings > Games).");
        foreach (var service in CloudService.All)
        {
            var cs = service;
            bool on = settings.CloudServices.Contains(cs.Id);
            AddRow(cs.Name, on ? "On" : "Off", "\uE753", click: () =>
            {
                if (!settings.CloudServices.Remove(cs.Id)) settings.CloudServices.Add(cs.Id);
                settings.Save();
                Rebuild();
            }, subtitle: cs.About);
        }
        AddRow("Picture filters", CloudFilterScreen.Summary(), "\uE7F4", click: () => Host.Push(new CloudFilterScreen()),
            subtitle: "CRT television, VHS tape, black and white, old film or late-night cable over a service's games");
    }

    private async void Install(StoreApp store)
    {
        bool github = store.Name == RecompLauncher.Name;
        int choice = await Host.AskAsync("Get " + store.Name,
            github ? "Download the newest x64 installer from its GitHub releases and run it, or open the releases page."
                   : "Install it here with the Windows Package Manager, or download the installer from its website.",
            "Install now", github ? "Open the releases page" : "Open the download page", "Cancel");
        if (choice == 1) { ProcessUtil.Open(store.DownloadUrl); return; }
        if (choice != 0) return;

        // Another one is being installed: that one is shown (Windows installs one at a time).
        if (AppInstalls.Current is { } other) { Host.Push(new AppInstallScreen(other)); return; }
        var host = Host;
        var job = new AppInstallJob { Name = store.Name, Picture = StoreLogos.AppTile(store.Name) ?? StoreLogos.For(store.Name), FromMicrosoftStore = store.Name == "Xbox" };
        StoreApp? there = null;
        job.Chosen = async index =>
        {
            if (job.Phase == InstallPhase.Failed)
            {
                if (index == 0) ProcessUtil.Open(store.DownloadUrl);
                return;
            }
            if (job.Phase != InstallPhase.Done) return;
            StoresScreen.HighlightNext = store.Name;
            if (host.IsTop(this)) host.Pop(this); // back to the Stores page, which fills in again
            if (index == 0 && there != null && !Stores.Open(there)) await host.AskAsync("Couldn't open " + store.Name, "Its app didn't start.", "OK");
        };
        _busy = store.Name;
        host.Push(new AppInstallScreen(job));
        await AppInstalls.RunAsync(host, job, async j =>
        {
            bool ok;
            try { ok = await Task.Run(() => Stores.InstallAsync(store, j)); }
            catch (OperationCanceledException) { throw; }
            catch (Exception) { ok = false; }
            // What counts is whether the store is there: some finish setting up after their installer has closed, and one
            // that was installed already is reported as an error.
            if (ok) j.To(InstallPhase.Finishing);
            try { there = await Task.Run(() => Stores.WaitForAsync(store.Name, TimeSpan.FromSeconds(ok ? 60 : 5))); }
            catch (Exception) { }
            if (there != null)
            {
                // Installing it means you want to see it, even if it was hidden from the Stores page before.
                if (host.Settings.HiddenStores.Remove(store.Name)) host.Settings.Save();
                j.EndText = "It's on the Stores page now, ready to open and sign in.";
                j.EndButtons = new[] { ("\uE8A7", "Open it now"), ("\uE719", "Go to Stores") };
                return InstallPhase.Done;
            }
            if (ok)
            {
                j.EndText = "Its installer finished, but the app isn't there yet. It shows on the Stores page by itself as soon as it is.";
                j.EndButtons = new[] { ("\uE73E", "OK") };
                return InstallPhase.Settling;
            }
            j.EndText = github ? "The download or the installer didn't finish." : "The Windows Package Manager didn't complete the install.";
            j.EndButtons = new[] { ("\uE774", "Open the download page"), ("\uE711", "Close") };
            return InstallPhase.Failed;
        });
        _busy = null;
        if (host.IsOpen(this)) await LoadAsync();
    }
}

/// <summary>Save everything personal to one file, and bring it back.</summary>
public sealed class BackupScreen : ListScreen
{
    public BackupScreen() : base("Backup and restore") { }

    protected override void Build()
    {
        var s = Host.Settings;
        AddNote("A backup holds your settings, collections, favorites, game profiles, notes, custom games, play time and achievements, " +
                "your companion and its playground, Retro Lounge's games list, styles, wallpapers and the covers you chose yourself. Downloaded artwork is left out because it can be fetched again. " +
                "You sign in to streaming services and stores again yourself. The file includes your API keys, so keep it private.");
        AddRow("Back up now…", glyph: "\uE74E", click: BackupNow);
        AddRow("Restore from a backup…", glyph: "\uE777", click: RestoreNow);
        if (File.Exists(Backup.UndoFile))
            AddRow("Undo the last restore", glyph: "\uE7A7", click: () => _ = RestoreAsync(Backup.UndoFile, "Undo the last restore?",
                "Your settings and library go back to how they were just before it, and the launcher restarts.", "Undo and restart"));

        AddHeader("Automatic");
        AddRow("Back up to a folder every time the launcher closes", s.BackupFolder.Length > 0 ? s.BackupFolder : "Off", "\uE8B7", click: ChooseAuto);
        AddNote("Pick a folder that syncs (OneDrive, Dropbox…) to keep a copy off this PC. One file is kept and replaced each time.");
    }

    private async void BackupNow()
    {
        int kind = await Host.AskAsync("Back up now", "Your own music, sound packs, moving backgrounds, startup videos and the game save copies SquareDeck keeps can make the file large.",
            "Without the large files", "With everything", "Cancel");
        if (kind is not (0 or 1)) return;
        var folder = await Host.PickFolderAsync("Where should the backup go?");
        if (folder == null) return;
        try
        {
            Host.SaveEverything();
            string path = "";
            await Host.RunBusyAsync("Backing up", () => Task.Run(() => path = Backup.Create(folder, large: kind == 1)));
            await Host.AskAsync("Backup saved", path, "OK");
        }
        catch (Exception ex)
        {
            await Host.AskAsync("The backup failed", ex.Message, "OK");
        }
    }

    private async void RestoreNow()
    {
        var file = await Host.PickFileAsync("Choose a backup file", new[] { ".zip" });
        if (file == null) return;
        await RestoreAsync(file, "Restore this backup?",
            "Your current settings, library changes and play time are replaced by the ones in the backup, " +
            "and the launcher restarts.", "Restore and restart");
    }

    private async Task RestoreAsync(string file, string title, string about, string yes)
    {
        if (await Host.AskAsync(title, about, "Cancel", yes) != 1) return;
        try
        {
            Host.SaveEverything();
            await Host.RunBusyAsync("Restoring", () => Task.Run(() => Backup.Restore(file)));
            Host.RestartWithoutSaving();
        }
        catch (Exception ex)
        {
            await Host.AskAsync("The restore failed", ex.Message, "OK");
        }
    }

    private async void ChooseAuto()
    {
        int choice = await Host.AskAsync("Automatic backup", null, "Choose a folder…", "Turn off", "Cancel");
        if (choice == 1) Host.Settings.BackupFolder = "";
        else if (choice == 0)
        {
            var folder = await Host.PickFolderAsync("Folder for automatic backups");
            if (folder == null) return;
            Host.Settings.BackupFolder = folder;
        }
        else return;
        Host.Settings.Save();
        Rebuild();
    }
}
