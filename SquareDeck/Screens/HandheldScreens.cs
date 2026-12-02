using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using System.Windows.Threading;
using Path = System.Windows.Shapes.Path;
using SquareDeck.Services;

namespace SquareDeck.Screens;

/// <summary>
/// My Device: the handheld at a glance, live, laid out as a dashboard. At the top, what it is (model, processor,
/// graphics, memory, Windows, BIOS) beside a ring showing the battery. Then round gauges for the processor, graphics,
/// temperature and fan, and cards for power (draw, battery health, pace, power limit, controller battery) and the
/// system (memory, each drive, display, network, sound, Windows, time on). Every card can be pressed to open the
/// settings it belongs to. Small graphs show the last two minutes.
/// </summary>
public sealed class MyDeviceScreen : ListScreen
{
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromSeconds(2) };
    private HardwareMonitor? _monitor;
    private readonly Dictionary<string, Card> _cards = new();
    private readonly Dictionary<string, Gauge> _gauges = new();
    private readonly Dictionary<string, List<double>> _history = new();
    private static readonly DateTime OpenedAt = DateTime.Now;
    private Gauge? _batteryRing;
    private TextBlock? _batteryState;
    private int _ticks;
    private (string Name, string Detail, int? Bars)? _network;

    private const double CardWidth = 219;

    private sealed class Card
    {
        public TextBlock Value = null!, Detail = null!;
        public Polyline? Graph;
        public Border? Bar, BarTrack;
    }

    private sealed class Gauge
    {
        public Path Arc = null!;
        public TextBlock Value = null!, Detail = null!;
        public double Size;
    }

    /// <summary>
    /// "Switch 2 style My Device": the sections down the left (Overview, Power, System, More) with the device and its
    /// battery under them, one section at a time on the right, cards in the card color with a thin line, bar-and-name
    /// headings and flat rows, all in the UI style's colors.
    /// </summary>
    private readonly bool _s2 = Labs.On("s2device");
    /// <summary>9.0.26: shown inside Settings (My Device, above Home): every section on one page, no chrome of its own.</summary>
    private readonly bool _embedded;
    private readonly StackPanel _s2Nav = new() { Margin = new Thickness(0, 6, 0, 10) };
    private readonly StackPanel _s2Under = new() { Margin = new Thickness(40, 0, 18, 14) };
    private string _section = "overview";
    private static readonly (string Id, string Name)[] S2Sections = { ("overview", "Overview"), ("power", "Power and battery"), ("system", "System"), ("more", "More settings") };

    public MyDeviceScreen() : this(false) { }

    /// <param name="embedded">9.0.26: for Settings' My Device section (see <see cref="Embed"/>).</param>
    internal MyDeviceScreen(bool embedded) : base("My Device")
    {
        _timer.Tick += (_, _) => Refresh();
        _embedded = embedded;
        if (embedded)
        {
            _s2 = true; // the Switch 2 cards and headings, like Settings around it
            Rows.Width = double.NaN;
            Rows.HorizontalAlignment = HorizontalAlignment.Stretch;
            Rows.Margin = new Thickness(0, 0, 0, 16);
            return;
        }
        if (!_s2) return;
        Rows.Width = double.NaN;
        Rows.HorizontalAlignment = HorizontalAlignment.Stretch;
        Rows.Margin = new Thickness(0, 0, 18, 24);
        // The list's scroller is still in the old body: take it out first (an element can only be in one place).
        (RowsScroll.Parent as Panel)?.Children.Remove(RowsScroll);
        if (RowsScroll.Parent is Decorator d) d.Child = null;
        (RowsScroll.Parent as ContentControl)?.SetValue(ContentControl.ContentProperty, null);
        ReplaceBody(Switch2Pages.Shell(_s2Nav, RowsScroll, _s2Under));
        UseSwitch2Chrome("My Device", Ui.HandheldGlyph);
        ApplyS2Cards();
    }

    /// <summary>The cards take the Switch 2 card color and line.</summary>
    private void ApplyS2Cards()
    {
        Switch2Settings.Refresh();
        var card = new SolidColorBrush(Switch2Settings.Card);
        card.Freeze();
        Resources["CircleBrush"] = card;
        Rows.Resources["CircleBrush"] = card; // also when the rows are shown inside Settings
    }

    /// <summary>
    /// 9.0.26: the whole page (Overview, Power and battery, System, More settings, one after another) as a panel for
    /// Settings to show on its right, kept up to date every two seconds until <see cref="StopEmbedded"/>. Rebuilt each
    /// time it's asked for; the focus is left where it is.
    /// </summary>
    internal FrameworkElement Embed(MainWindow host)
    {
        Host = host;
        if (RowsScroll.Content == Rows) RowsScroll.Content = null;
        (Rows.Parent as Panel)?.Children.Remove(Rows);
        ApplyS2Cards();
        _monitor ??= new HardwareMonitor();
        SuppressAutoFocus = true;
        Rebuild();
        SuppressAutoFocus = false;
        _timer.Start();
        return Rows;
    }

    /// <summary>9.0.26: Settings moved off My Device (or closed): stop reading the sensors.</summary>
    internal void StopEmbedded()
    {
        _timer.Stop();
        _monitor?.Dispose();
        _monitor = null;
    }

    private void BuildS2Nav()
    {
        _s2Nav.Children.Clear();
        foreach (var (id, name) in S2Sections)
        {
            var which = id;
            _s2Nav.Children.Add(Switch2Pages.NavItem(name, null, _section == id, () => ShowS2(which)));
        }
        _s2Under.Children.Clear();
        var name2 = Ui.Text(Handheld.DisplayName, 16, "FgBrush");
        name2.TextTrimming = TextTrimming.CharacterEllipsis;
        _s2Under.Children.Add(name2);
        var battery = Ui.Text("", 13, "SubtleBrush");
        _s2Under.Children.Add(battery);
        _s2Battery = battery;
    }

    private TextBlock? _s2Battery;

    private void ShowS2(string section)
    {
        _section = section;
        UiSound.Page();
        RebuildFromTop();
        Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(FocusDefault));
    }

    public override bool OnAction(NavAction action)
    {
        if (_s2 && action is NavAction.LT or NavAction.RT)
        {
            int i = Array.FindIndex(S2Sections, x => x.Id == _section);
            ShowS2(S2Sections[(i + (action == NavAction.RT ? 1 : -1) + S2Sections.Length) % S2Sections.Length].Id);
            return true;
        }
        return base.OnAction(action);
    }

    protected override void AfterBuild()
    {
        if (!_s2) return;
        Switch2Settings.Restyle(Rows);
        if (!_embedded) BuildS2Nav();
    }

    private bool _opened;

    public override void OnShown()
    {
        _monitor ??= new HardwareMonitor();
        // The first time it opens, start at the top: the list would otherwise put the highlight on its first row,
        // which is under "More" at the very bottom (the tiles above aren't rows), and scroll all the way down to it.
        bool first = !_opened;
        _opened = true;
        if (first) SuppressAutoFocus = true;
        base.OnShown();
        if (first)
        {
            SuppressAutoFocus = false;
            Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(() =>
            {
                RowsScroll.ScrollToTop();
                FocusDefault(); // the first tile (Processor), just under the device card
                Dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(() => RowsScroll.ScrollToTop()));
            }));
        }
        Refresh();
        _timer.Start();
    }

    public override void OnResumed()
    {
        if (_s2) { RefreshSwitch2Colors(); ApplyS2Cards(); }
        base.OnResumed();
        _timer.Start();
    }
    public override void OnCovered() { base.OnCovered(); _timer.Stop(); }

    public override void OnClosed()
    {
        _timer.Stop();
        _monitor?.Dispose();
        _monitor = null;
        base.OnClosed();
    }

    private static Color Accent => (Application.Current.Resources["AccentBrush"] as SolidColorBrush)?.Color ?? Colors.DeepSkyBlue;

    protected override void Build()
    {
        _cards.Clear();
        _gauges.Clear();
        _batteryRing = null;
        _batteryState = null;
        if (_s2) { BuildS2(); return; }
        Rows.Children.Add(Hero());

        Section("Live");
        var live = new WrapPanel();
        GaugeTile(live, "cpu", "\uE950", "Processor", () => Host.Push(new TaskManagerScreen()));
        GaugeTile(live, "gpu", "\uE7F4", "Graphics", () => Host.Push(new TaskManagerScreen()));
        GaugeTile(live, "temp", "\uE9CA", "Temperature", () => Host.Push(SettingsScreen.AllyPage("performance", "fans")));
        GaugeTile(live, "fans", "\uE9F5", "Fan", () => Host.Push(SettingsScreen.AllyPage("performance", "fans")));
        Rows.Children.Add(live);

        Section("Power");
        var power = new WrapPanel();
        CardTile(power, "draw", "\uE945", "Power draw", () => Host.Push(new BatteryScreen()), graph: true);
        CardTile(power, "health", "\uEBB5", "Battery health", () => Host.Push(new BatteryScreen()), bar: true);
        CardTile(power, "drain", "\uE8EF", "Battery pace", () => Host.Push(new BatteryScreen()));
        CardTile(power, "tdp", "\uEC4A", "Power limit", () => Host.Push(SettingsScreen.TdpPage()));
        CardTile(power, "pad", "\uE7FC", "Controller", () => Host.Push(new SettingsScreen("controller")));
        CardTile(power, "brightness", "\uE706", "Brightness", () => Host.Push(new QuickSettingsScreen()), bar: true);
        Rows.Children.Add(power);

        Section("System");
        var system = new WrapPanel();
        CardTile(system, "memory", "\uE964", "Memory", () => Host.Push(new TaskManagerScreen()), bar: true, graph: true);
        foreach (var drive in Drives())
        {
            var root = drive.RootDirectory.FullName;
            CardTile(system, "drive:" + drive.Name, "\uEDA2", "Storage  " + drive.Name.TrimEnd('\\'), () => Host.Push(new ExplorerScreen(root)), bar: true);
        }
        CardTile(system, "display", "\uE7F4", "Display", () => Host.Push(new SettingsScreen("look")));
        CardTile(system, "network", "\uE701", "Network", () => Host.Push(new SettingsScreen("connections")));
        CardTile(system, "sound", "\uE767", "Sound", () => Host.Push(new SettingsScreen("sound")), bar: true);
        CardTile(system, "windows", "\uE7F8", "Windows", () => Host.Push(new SettingsScreen("system")));
        CardTile(system, "uptime", "\uE823", "On for", () => Host.Push(new SettingsScreen("system")));
        Rows.Children.Add(system);

        AddHeader("More");
        AddRow(Handheld.DisplayName + " Specific Settings", null, Ui.HandheldGlyph, click: () => Host.Push(new SettingsScreen("handheld")),
            subtitle: "TDP limit, lights, power modes, fans, charge limit and more for this device");
        AddRow("Performance Boost and the overlay", null, "\uEC4A", click: () => Host.Push(new SettingsScreen("gaming")),
            subtitle: "Performance Boost, SquareDeck performance mode and the performance overlay, in Gaming");
        AddRow("Battery", null, "\uE83F", click: () => Host.Push(new BatteryScreen()), subtitle: "Battery saver, charging and usage");
        _ticks = 0;
        Refresh();
    }

    /// <summary>The Switch 2 style page: one section at a time (inside Settings, all of them one after another).</summary>
    private void BuildS2()
    {
        if (_embedded)
        {
            foreach (var (id, name) in S2Sections)
            {
                _section = id;
                var title = Switch2Pages.PageTitle(name, null);
                if (id != "overview" && title is FrameworkElement t) t.Margin = new Thickness(t.Margin.Left, 22, t.Margin.Right, t.Margin.Bottom);
                Rows.Children.Add(title);
                BuildS2Section();
            }
            _section = "overview";
            _ticks = 0;
            Refresh();
            return;
        }
        Rows.Children.Add(Switch2Pages.PageTitle(S2Sections.First(x => x.Id == _section).Name, null));
        BuildS2Section();
        _ticks = 0;
        Refresh();
    }

    private void BuildS2Section()
    {
        switch (_section)
        {
            case "overview":
            {
                var hero = Hero();
                if (hero is FrameworkElement fe) fe.Margin = new Thickness(6, 6, 6, 4);
                Rows.Children.Add(hero);
                Section("Live");
                var live = new WrapPanel();
                GaugeTile(live, "cpu", "\uE950", "Processor", () => Host.Push(new TaskManagerScreen()));
                GaugeTile(live, "gpu", "\uE7F4", "Graphics", () => Host.Push(new TaskManagerScreen()));
                GaugeTile(live, "temp", "\uE9CA", "Temperature", () => Host.Push(SettingsScreen.AllyPage("performance", "fans")));
                GaugeTile(live, "fans", "\uE9CA", "Fan", () => Host.Push(SettingsScreen.AllyPage("performance", "fans")));
                Rows.Children.Add(live);
                break;
            }
            case "power":
            {
                Section("Battery and power");
                var power = new WrapPanel();
                CardTile(power, "draw", "\uE945", "Power draw", () => Host.Push(new BatteryScreen()), graph: true);
                CardTile(power, "health", "\uE83F", "Battery health", () => Host.Push(new BatteryScreen()), bar: true);
                CardTile(power, "drain", "\uE916", "Battery pace", () => Host.Push(new BatteryScreen()));
                CardTile(power, "tdp", "\uE9F5", "Power limit", () => Host.Push(SettingsScreen.TdpPage()));
                Rows.Children.Add(power);
                Section("Controls");
                var controls = new WrapPanel();
                CardTile(controls, "pad", "\uE7FC", "Controller", () => Host.Push(new SettingsScreen("controller")));
                CardTile(controls, "brightness", "\uE706", "Brightness", () => Host.Push(new QuickSettingsScreen()), bar: true);
                Rows.Children.Add(controls);
                break;
            }
            case "system":
            {
                Section("Memory and storage");
                var storage = new WrapPanel();
                CardTile(storage, "memory", "\uE964", "Memory", () => Host.Push(new TaskManagerScreen()), bar: true, graph: true);
                foreach (var drive in Drives())
                {
                    var root = drive.RootDirectory.FullName;
                    CardTile(storage, "drive:" + drive.Name, "\uEDA2", "Storage  " + drive.Name.TrimEnd('\\'), () => Host.Push(new ExplorerScreen(root)), bar: true);
                }
                Rows.Children.Add(storage);
                Section("Screen, sound and network");
                var system = new WrapPanel();
                CardTile(system, "display", "\uE7F4", "Display", () => Host.Push(new SettingsScreen("look")));
                CardTile(system, "network", "\uE701", "Network", () => Host.Push(new SettingsScreen("connections")));
                CardTile(system, "sound", "\uE767", "Sound", () => Host.Push(new SettingsScreen("sound")), bar: true);
                Rows.Children.Add(system);
                Section("Windows");
                var windows = new WrapPanel();
                CardTile(windows, "windows", "\uE770", "Windows", () => Host.Push(new SettingsScreen("system")));
                CardTile(windows, "uptime", "\uE823", "On for", () => Host.Push(new SettingsScreen("system")));
                Rows.Children.Add(windows);
                break;
            }
            default:
                AddRow(Handheld.DisplayName + " Specific Settings", null, Ui.HandheldGlyph, click: () => Host.Push(new SettingsScreen("handheld")),
                    subtitle: "TDP limit, lights, power modes, fans, charge limit and more for this device");
                AddRow("Performance Boost and the overlay", null, "\uE945", click: () => Host.Push(new SettingsScreen("gaming")),
                    subtitle: "Performance Boost, SquareDeck performance mode and the performance overlay, in Gaming");
                AddRow("Battery", null, "\uE83F", click: () => Host.Push(new BatteryScreen()), subtitle: "Battery saver, charging and usage");
                break;
        }
    }

    private static IEnumerable<DriveInfo> Drives()
    {
        DriveInfo[] all;
        try { all = DriveInfo.GetDrives(); } catch (Exception) { yield break; }
        foreach (var d in all)
        {
            bool ok;
            try { ok = d.DriveType == DriveType.Fixed && d.IsReady && d.TotalSize > 0; } catch (Exception) { ok = false; }
            if (ok) yield return d;
        }
    }

    private void Section(string title)
    {
        if (_s2)
        {
            var header = Switch2Settings.Header(title);
            header.Margin = new Thickness(4, 18, 0, 8);
            Rows.Children.Add(header);
            return;
        }
        var t = Ui.Text(title.ToUpperInvariant(), 13, "SubtleBrush", bold: true);
        t.Margin = new Thickness(10, 22, 0, 4);
        Rows.Children.Add(t);
    }

    // ---------------------------------------------------------------- the top

    private UIElement Hero()
    {
        var a = Accent;
        var panel = new Border { CornerRadius = new CornerRadius(26), Padding = new Thickness(28, 24, 28, 24), Margin = new Thickness(8, 0, 8, 4), ClipToBounds = true };
        var bg = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(1, 1) };
        bg.GradientStops.Add(new GradientStop(Color.FromArgb(0x66, a.R, a.G, a.B), 0));
        bg.GradientStops.Add(new GradientStop(Color.FromArgb(0x14, a.R, a.G, a.B), 0.6));
        bg.GradientStops.Add(new GradientStop(Color.FromArgb(0x30, a.R, a.G, a.B), 1));
        panel.Background = bg;

        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        // 9.2.0: what's inside (processor, graphics, memory, Windows, BIOS) has a row of its own under the picture, across the
        // whole card. Beside the picture it had only the sliver left between it and the battery ring, and every chip (and
        // the device's name) was cut off after a couple of letters.
        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        var photo = DevicePhoto();
        if (photo != null) grid.Children.Add(photo);
        // A soft circle of light behind the battery ring.
        var halo = new Ellipse { Width = 360, Height = 360, Margin = new Thickness(0, -120, -140, -120), HorizontalAlignment = HorizontalAlignment.Right, IsHitTestVisible = false,
            Fill = new RadialGradientBrush(Color.FromArgb(0x40, a.R, a.G, a.B), Color.FromArgb(0, a.R, a.G, a.B)) };
        Grid.SetColumnSpan(halo, 3);
        grid.Children.Add(halo);

        var left = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        var top = new StackPanel { Orientation = Orientation.Horizontal };
        // The device's own picture stands in for the icon when there is one.
        if (photo == null)
        {
            var badge = new Border { Width = 64, Height = 64, CornerRadius = new CornerRadius(20), Margin = new Thickness(0, 0, 16, 0), Background = new SolidColorBrush(a) };
            var icon = Ui.Glyph(Ui.HandheldGlyph, 32, "BgBrush");
            icon.HorizontalAlignment = HorizontalAlignment.Center;
            icon.VerticalAlignment = VerticalAlignment.Center;
            badge.Child = icon;
            top.Children.Add(badge);
        }
        var names = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        var deviceName = Ui.Text(Handheld.DisplayName, 34, "FgBrush", bold: true);
        deviceName.TextTrimming = TextTrimming.CharacterEllipsis;
        names.Children.Add(deviceName);
        if (Handheld.Brand.Length > 0) names.Children.Add(Ui.Text(Handheld.Brand, 15, "SubtleBrush"));
        // (Beside the badge when there's no picture; on its own otherwise, so the name has the column's width to wrap in.)
        if (photo == null) { top.Children.Add(names); left.Children.Add(top); }
        else left.Children.Add(names);

        // What's inside, as chips.
        var chips = new WrapPanel { Margin = new Thickness(0, 12, 0, -8) };
        var info = Hardware.Info;
        void Chip(string glyph, string text)
        {
            if (string.IsNullOrWhiteSpace(text)) return;
            var row = new StackPanel { Orientation = Orientation.Horizontal };
            var g = Ui.Glyph(glyph, 13, "AccentBrush");
            g.Margin = new Thickness(0, 1, 7, 0);
            row.Children.Add(g);
            row.Children.Add(Ui.Text(text, 13, "FgBrush"));
            var chip = new Border { CornerRadius = new CornerRadius(14), Padding = new Thickness(12, 6, 12, 7), Margin = new Thickness(0, 0, 8, 8), Child = row };
            chip.Background = new SolidColorBrush(Color.FromArgb(0x26, 0xFF, 0xFF, 0xFF));
            chips.Children.Add(chip);
        }
        Chip("\uE950", info.CpuName + (info.Cores > 0 ? $"  ·  {info.Cores}C / {info.Threads}T" : ""));
        if (info.Gpus.Count > 0) Chip("\uE7F4", info.Gpus[0].Name);
        if (info.MemoryBytes > 0) Chip("\uE964", $"{info.MemoryBytes / 1073741824.0:0} GB {info.MemoryType}".Trim());
        Chip("\uE7F8", WindowsVersion());
        string bios = Bios("BIOSVersion");
        if (bios.Length > 0) Chip("\uE90F", "BIOS " + bios);
        Grid.SetRow(chips, 2);
        Grid.SetColumnSpan(chips, 3);
        grid.Children.Add(chips);
        // With a picture, the name has a line of its own under it, across the card (9.2.5: between the picture and the battery
        // ring there was room for three letters a line). Without one it stays beside the badge.
        if (photo != null)
        {
            left.Margin = new Thickness(0, 14, 0, 0);
            Grid.SetRow(left, 1);
            Grid.SetColumnSpan(left, 3);
        }
        else Grid.SetColumn(left, 1);
        grid.Children.Add(left);

        // The battery ring.
        var ringBox = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(24, 0, 0, 0) };
        _batteryRing = MakeGauge(170, 14, 34);
        ringBox.Children.Add(_batteryRing.Arc.Parent as UIElement);
        _batteryState = Ui.Text("", 14, "SubtleBrush");
        _batteryState.HorizontalAlignment = HorizontalAlignment.Center;
        _batteryState.Margin = new Thickness(0, 8, 0, 0);
        ringBox.Children.Add(_batteryState);
        Grid.SetColumn(ringBox, 2);
        grid.Children.Add(ringBox);

        panel.Child = grid;
        return panel;
    }

    /// <summary>
    /// The handheld itself (the right picture for the model), floating gently over a soft shadow, sliding in when the
    /// page opens. Null when SquareDeck has no picture of this device.
    /// </summary>
    internal static UIElement? DevicePhoto(double width = 380)
    {
        string? path = Handheld.ImagePath;
        if (path == null) return null;
        BitmapImage bmp;
        try
        {
            bmp = new BitmapImage();
            bmp.BeginInit();
            bmp.CacheOption = BitmapCacheOption.OnLoad;
            bmp.DecodePixelWidth = 760;
            bmp.UriSource = new Uri(path);
            bmp.EndInit();
            bmp.Freeze();
        }
        catch (Exception) { return null; }

        double height = width * bmp.PixelHeight / Math.Max(1, bmp.PixelWidth);
        var box = new Grid { Width = width, Margin = new Thickness(-6, -8, 26, -8), VerticalAlignment = VerticalAlignment.Center };
        var shadow = new Ellipse
        {
            Width = width * 0.78, Height = 26, VerticalAlignment = VerticalAlignment.Bottom, HorizontalAlignment = HorizontalAlignment.Center,
            Margin = new Thickness(0, 0, 0, -6), IsHitTestVisible = false,
            Fill = new RadialGradientBrush(Color.FromArgb(0x70, 0, 0, 0), Color.FromArgb(0, 0, 0, 0))
        };
        box.Children.Add(shadow);
        var image = new Image { Source = bmp, Width = width, Height = height, Stretch = Stretch.Uniform, Margin = new Thickness(0, 0, 0, 14) };
        RenderOptions.SetBitmapScalingMode(image, BitmapScalingMode.HighQuality);
        var lift = new TranslateTransform();
        image.RenderTransform = lift;
        box.Children.Add(image);

        // Slides up and fades in, then floats.
        box.Opacity = 0;
        var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
        box.Loaded += (_, _) =>
        {
            box.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(450)));
            var rise = new DoubleAnimation(28, 0, TimeSpan.FromMilliseconds(600)) { EasingFunction = ease };
            rise.Completed += (_, _) =>
            {
                var bob = new DoubleAnimation(0, -7, TimeSpan.FromSeconds(2.6))
                {
                    AutoReverse = true, RepeatBehavior = RepeatBehavior.Forever, EasingFunction = new SineEase { EasingMode = EasingMode.EaseInOut }
                };
                lift.BeginAnimation(TranslateTransform.YProperty, bob);
                var breathe = new DoubleAnimation(1, 0.82, TimeSpan.FromSeconds(2.6))
                {
                    AutoReverse = true, RepeatBehavior = RepeatBehavior.Forever, EasingFunction = new SineEase { EasingMode = EasingMode.EaseInOut }
                };
                shadow.BeginAnimation(FrameworkElement.WidthProperty, new DoubleAnimation(width * 0.78, width * 0.66, TimeSpan.FromSeconds(2.6))
                {
                    AutoReverse = true, RepeatBehavior = RepeatBehavior.Forever, EasingFunction = new SineEase { EasingMode = EasingMode.EaseInOut }
                });
                shadow.BeginAnimation(UIElement.OpacityProperty, breathe);
            };
            lift.BeginAnimation(TranslateTransform.YProperty, rise);
        };
        return box;
    }

    private static string Bios(string name)
    {
        try { return (Microsoft.Win32.Registry.GetValue(@"HKEY_LOCAL_MACHINE\HARDWARE\DESCRIPTION\System\BIOS", name, "") as string ?? "").Trim(); }
        catch (Exception) { return ""; }
    }

    private static string WindowsVersion()
    {
        try
        {
            const string key = @"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Windows NT\CurrentVersion";
            string display = Microsoft.Win32.Registry.GetValue(key, "DisplayVersion", "") as string ?? "";
            int build = Environment.OSVersion.Version.Build;
            return (build >= 22000 ? "Windows 11" : "Windows 10") + (display.Length > 0 ? " " + display : "");
        }
        catch (Exception) { return "Windows"; }
    }

    private static string WindowsBuild()
    {
        try
        {
            const string key = @"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Windows NT\CurrentVersion";
            var ubr = Microsoft.Win32.Registry.GetValue(key, "UBR", null);
            return "Build " + Environment.OSVersion.Version.Build + (ubr is int u ? "." + u : "");
        }
        catch (Exception) { return ""; }
    }

    // ---------------------------------------------------------------- gauges and cards

    /// <summary>A ring gauge: a faint track, an arc for the value (three quarters of a circle at full), and the value inside.</summary>
    private static Gauge MakeGauge(double size, double thickness, double fontSize)
    {
        var a = Accent;
        var grid = new Grid { Width = size, Height = size, HorizontalAlignment = HorizontalAlignment.Center };
        var track = new Path { StrokeThickness = thickness, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round,
            Stroke = new SolidColorBrush(Color.FromArgb(0x30, 0xFF, 0xFF, 0xFF)), Data = ArcData(size, thickness, 1) };
        var arc = new Path { StrokeThickness = thickness, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round };
        var stroke = new LinearGradientBrush(Color.FromArgb(0xFF, (byte)Math.Min(255, a.R + 60), (byte)Math.Min(255, a.G + 60), (byte)Math.Min(255, a.B + 60)), a, 45);
        arc.Stroke = stroke;
        grid.Children.Add(track);
        grid.Children.Add(arc);
        var center = new StackPanel { VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center };
        var value = Ui.Text("…", fontSize, "FgBrush", bold: true);
        value.HorizontalAlignment = HorizontalAlignment.Center;
        var detail = Ui.Text("", Math.Max(11, fontSize * 0.36), "SubtleBrush");
        detail.HorizontalAlignment = HorizontalAlignment.Center;
        center.Children.Add(value);
        center.Children.Add(detail);
        grid.Children.Add(center);
        return new Gauge { Arc = arc, Value = value, Detail = detail, Size = size };
    }

    private static Geometry ArcData(double size, double thickness, double part)
    {
        part = Math.Clamp(part, 0.0001, 1);
        double r = (size - thickness) / 2, cx = size / 2, cy = size / 2;
        double start = 135, sweep = 270 * part;
        Point At(double deg) => new(cx + r * Math.Cos(deg * Math.PI / 180), cy + r * Math.Sin(deg * Math.PI / 180));
        var figure = new PathFigure { StartPoint = At(start), IsClosed = false };
        figure.Segments.Add(new ArcSegment(At(start + sweep), new Size(r, r), 0, sweep > 180, SweepDirection.Clockwise, true));
        var geometry = new PathGeometry(new[] { figure });
        geometry.Freeze();
        return geometry;
    }

    private static void SetGauge(Gauge? g, double? part, string value, string detail)
    {
        if (g == null) return;
        g.Arc.Data = part is double p ? ArcData(g.Size, g.Arc.StrokeThickness, p) : null;
        g.Value.Text = value;
        g.Detail.Text = detail;
    }

    private static Border Face(UIElement content, double height)
    {
        var card = new Border { Width = CardWidth, Height = height, CornerRadius = new CornerRadius(20), Padding = new Thickness(16, 14, 16, 12), Child = content };
        card.SetResourceReference(Border.BackgroundProperty, "CircleBrush");
        if (Labs.On("s2device"))
        {
            card.CornerRadius = new CornerRadius(16);
            card.BorderThickness = new Thickness(1);
            card.SetResourceReference(Border.BorderBrushProperty, "S2Line");
        }
        return card;
    }

    private Button Pressable(Panel into, Border face, Action open)
    {
        Button tile;
        // The Switch 2 highlight: a rim round the card instead of the round tiles' glow.
        if (_s2) tile = new Button { Style = Switch2Pages.TileStyle, Content = face, Margin = new Thickness(0, 0, 6, 8) };
        else
        {
            tile = Ui.Tile(face);
            tile.Margin = new Thickness(0);
        }
        tile.Click += (_, _) => open();
        into.Children.Add(tile);
        return tile;
    }

    private void GaugeTile(Panel into, string id, string glyph, string title, Action open)
    {
        var stack = new StackPanel();
        var head = new StackPanel { Orientation = Orientation.Horizontal };
        var g = Ui.Glyph(glyph, 15, "AccentBrush");
        g.Margin = new Thickness(0, 2, 8, 0);
        head.Children.Add(g);
        head.Children.Add(Ui.Text(title, 14, "SubtleBrush"));
        stack.Children.Add(head);
        var gauge = MakeGauge(150, 12, 30);
        var host = (FrameworkElement)gauge.Arc.Parent;
        host.Margin = new Thickness(0, 10, 0, 0);
        stack.Children.Add(host);
        _gauges[id] = gauge;
        Pressable(into, Face(stack, 214), open);
    }

    private void CardTile(Panel into, string id, string glyph, string title, Action open, bool graph = false, bool bar = false)
    {
        var grid = new Grid();
        for (int i = 0; i < 4; i++) grid.RowDefinitions.Add(new RowDefinition { Height = i == 3 ? new GridLength(1, GridUnitType.Star) : GridLength.Auto });
        var head = new StackPanel { Orientation = Orientation.Horizontal };
        var g = Ui.Glyph(glyph, 15, "AccentBrush");
        g.Margin = new Thickness(0, 2, 8, 0);
        head.Children.Add(g);
        var titleText = Ui.Text(title, 14, "SubtleBrush");
        titleText.TextTrimming = TextTrimming.CharacterEllipsis;
        head.Children.Add(titleText);
        grid.Children.Add(head);
        var value = Ui.Text("…", 24, "FgBrush", bold: true);
        value.Margin = new Thickness(0, 6, 0, 0);
        value.TextTrimming = TextTrimming.CharacterEllipsis;
        Grid.SetRow(value, 1);
        grid.Children.Add(value);
        var detail = Ui.Text("", 12.5, "SubtleBrush");
        detail.TextTrimming = TextTrimming.CharacterEllipsis;
        Grid.SetRow(detail, 2);
        grid.Children.Add(detail);
        var card = new Card { Value = value, Detail = detail };
        var bottom = new StackPanel { VerticalAlignment = VerticalAlignment.Bottom };
        if (graph)
        {
            var line = new Polyline { StrokeThickness = 2, StrokeLineJoin = PenLineJoin.Round, Opacity = 0.85 };
            line.SetResourceReference(Shape.StrokeProperty, "AccentBrush");
            var canvas = new Canvas { Height = 24, ClipToBounds = true, Margin = new Thickness(0, 6, 0, 0) };
            canvas.Children.Add(line);
            bottom.Children.Add(canvas);
            card.Graph = line;
        }
        if (bar)
        {
            var track = new Border { Height = 6, CornerRadius = new CornerRadius(3), Margin = new Thickness(0, 8, 0, 0) };
            track.Background = new SolidColorBrush(Color.FromArgb(0x30, 0xFF, 0xFF, 0xFF));
            var fill = new Border { Height = 6, CornerRadius = new CornerRadius(3), HorizontalAlignment = HorizontalAlignment.Left, Width = 0 };
            fill.SetResourceReference(Border.BackgroundProperty, "AccentBrush");
            var holder = new Grid();
            holder.Children.Add(track);
            holder.Children.Add(fill);
            bottom.Children.Add(holder);
            card.Bar = fill;
            card.BarTrack = track;
        }
        Grid.SetRow(bottom, 3);
        grid.Children.Add(bottom);
        _cards[id] = card;
        Pressable(into, Face(grid, 150), open);
    }

    private void Set(string id, string value, string detail, double? graphValue = null, double? barPart = null)
    {
        if (!_cards.TryGetValue(id, out var c)) return;
        c.Value.Text = value;
        c.Detail.Text = detail;
        if (c.Bar != null) c.Bar.Width = Math.Max(barPart is double b && b > 0 ? 6 : 0, (CardWidth - 32) * Math.Clamp(barPart ?? 0, 0, 1));
        if (c.Graph == null || graphValue == null) return;
        if (!_history.TryGetValue(id, out var list)) _history[id] = list = new List<double>();
        list.Add(graphValue.Value);
        if (list.Count > 60) list.RemoveAt(0);
        double min = list.Min(), max = list.Max();
        if (max - min < 1) { min -= 1; max += 1; }
        double width = CardWidth - 32, height = 22;
        var points = new PointCollection();
        for (int i = 0; i < list.Count; i++)
            points.Add(new Point(width - (list.Count - 1 - i) * (width / 59), height - (list[i] - min) / (max - min) * height));
        c.Graph.Points = points;
    }

    private static string Duration(TimeSpan t) =>
        t.TotalHours >= 1 ? $"{(int)t.TotalHours} h {t.Minutes:00} min" : $"{Math.Max(1, t.Minutes)} min";

    private static string Gb(double bytes) => bytes >= 1099511627776 ? $"{bytes / 1099511627776.0:0.0} TB" : $"{bytes / 1073741824.0:0} GB";

    // ---------------------------------------------------------------- live values

    private void Refresh()
    {
        // Nothing on screen to fill in (the Switch 2 style's Overview has only the gauges and the battery ring, no cards).
        if (_cards.Count == 0 && _gauges.Count == 0 && _batteryRing == null && _s2Battery == null) return;
        _ticks++;
        try
        {
            var r = DeviceSensors.Read();
            var info = Hardware.Info;

            // Battery ring and power draw.
            double draw = Math.Abs(r.DrawWatts ?? 0);
            if (r.Percent is int p)
            {
                string state;
                if (r.Plugged) state = p >= 100 ? "Fully charged" : draw > 0.2 ? $"Charging  ·  {draw:0.0} W" : "Plugged in";
                else state = Battery.GetTimeRemaining() is { } left ? Duration(left) + " left" : "On battery";
                SetGauge(_batteryRing, p / 100.0, p + "%", r.Plugged ? "⚡ plugged in" : "battery");
                if (_batteryState != null) _batteryState.Text = state;
                if (_s2Battery != null) _s2Battery.Text = $"Battery {p}%  \u00B7  {state}";
                Set("draw", draw > 0.05 ? $"{draw:0.0} W" : "—", r.Plugged ? (draw > 0.2 ? "Going into the battery" : "From the charger") : "From the battery", draw > 0 ? draw : null);
            }
            else
            {
                SetGauge(_batteryRing, null, "AC", "no battery");
                if (_batteryState != null) _batteryState.Text = "Running on power";
                Set("draw", "—", "No battery to measure");
            }

            if (r.HealthPercent is double h)
                Set("health", $"{h:0}%", $"{r.FullWh:0.0} of {r.DesignWh:0.0} Wh when new", barPart: h / 100);
            else Set("health", "—", "Windows doesn't report it");

            if (r.Plugged) Set("drain", "Charging", "Measured once unplugged");
            else if (DeviceSensors.DrainPerHour() is double pace)
                Set("drain", $"{pace:0.0}% / h", pace > 0 ? $"≈ {Duration(TimeSpan.FromHours(100 / pace))} from full" : "");
            else Set("drain", "Measuring…", "Needs a few minutes on battery");

            // Gauges: processor, graphics, temperature, fan.
            if (_monitor != null)
            {
                var (cpu, mhz, gpu) = _monitor.Sample();
                SetGauge(_gauges.GetValueOrDefault("cpu"), cpu / 100, cpu is double c ? $"{c:0}%" : "—", mhz is int m ? $"{m / 1000.0:0.00} GHz" : $"{info.Cores} cores");
                SetGauge(_gauges.GetValueOrDefault("gpu"), gpu / 100, gpu is double g ? $"{g:0}%" : "—", info.Gpus.Count > 0 ? ShortGpu(info.Gpus[0].Name) : "");
            }
            if (r.CpuTemp is int t)
                SetGauge(_gauges.GetValueOrDefault("temp"), Math.Clamp((t - 30) / 70.0, 0, 1), t + "°", r.GpuTemp is int gt ? $"GPU {gt}°  ·  {r.TempSource}" : r.TempSource);
            else SetGauge(_gauges.GetValueOrDefault("temp"), null, "—", "not reported");
            if (r.CpuFanRpm is int f)
                SetGauge(_gauges.GetValueOrDefault("fans"), Math.Clamp(f / 6500.0, 0, 1), f == 0 ? "Off" : $"{f / 1000.0:0.0}k", f == 0 ? "not spinning" : r.GpuFanRpm is int gf ? $"RPM  ·  2nd {gf:N0}" : "RPM");
            else SetGauge(_gauges.GetValueOrDefault("fans"), null, "—", "not reported");

            // Power limit.
            if (TdpControl.Ready)
                Set("tdp", TdpControl.EffectiveWatts + " W", TdpControl.MethodName(TdpControl.Method) + (TdpControl.Chip is { } chip ? $"  ·  {chip.Min}–{chip.Max} W" : ""));
            else Set("tdp", TdpControl.CanApply ? "Off" : "—", TdpControl.CanApply ? "TDP control is off" : "Set up in Settings");

            // Controller battery (a wireless pad connected), and brightness.
            string? pad = Host.ControllerBattery;
            Set("pad", pad ?? "—", pad == null ? "No controller battery to read" : pad == "Wired" ? "Connected by cable or built in" : "Wireless controller battery");
            if (Brightness.Last is int light) Set("brightness", light + "%", "Built-in screen", barPart: light / 100.0);
            else Set("brightness", "—", Brightness.Supported == false ? "This screen doesn't allow it" : "Reading…");

            // Memory.
            if (Hardware.MemoryStatus() is { } mem)
            {
                double used = mem.Total - mem.Available;
                Set("memory", $"{used / 1073741824.0:0.0} / {mem.Total / 1073741824.0:0} GB",
                    (info.MemorySpeed > 0 ? $"{info.MemoryType} {info.MemorySpeed} MT/s  ·  " : "") + $"{used / mem.Total * 100:0}% used", used / mem.Total * 100, used / mem.Total);
            }

            // Drives (every few seconds is plenty).
            if (_ticks % 5 == 1)
                foreach (var d in Drives())
                {
                    try
                    {
                        double used = d.TotalSize - d.AvailableFreeSpace;
                        string label = string.IsNullOrWhiteSpace(d.VolumeLabel) ? d.DriveFormat : d.VolumeLabel;
                        Set("drive:" + d.Name, Gb(d.AvailableFreeSpace) + " free", $"of {Gb(d.TotalSize)}  ·  {label}", barPart: used / d.TotalSize);
                    }
                    catch (Exception) { }
                }

            // Display.
            if (DisplaySettings.Current() is { } mode)
            {
                double scale = 100;
                try { scale = VisualTreeHelper.GetDpi(this).DpiScaleX * 100; } catch (Exception) { }
                Set("display", $"{mode.Width} × {mode.Height}", $"{mode.RefreshRate} Hz  ·  {scale:0}% scale");
            }

            // Network (looked up in the background every ten seconds).
            if (_ticks % 5 == 1) _ = ReadNetworkAsync();
            if (_network is { } n) Set("network", n.Name, n.Detail, barPart: n.Bars is int b ? b / 5.0 : null);
            else Set("network", "…", "");

            // Sound.
            var volume = Audio.GetVolume();
            bool muted = Audio.GetMute();
            Set("sound", muted ? "Muted" : volume is int v ? v + "%" : "—", "Volume", barPart: muted ? 0 : (volume ?? 0) / 100.0);

            // Windows and time on.
            if (_ticks == 1) Set("windows", WindowsVersion().Replace("Windows ", "Win "), WindowsBuild());
            Set("uptime", Duration(TimeSpan.FromMilliseconds(Environment.TickCount64)), "SquareDeck open " + Duration(DateTime.Now - OpenedAt));
        }
        catch (Exception) { }
    }

    private static string ShortGpu(string name) =>
        name.Replace("(TM)", "").Replace("(R)", "").Replace("Graphics", "").Replace("AMD ", "").Replace("Intel ", "").Replace("NVIDIA ", "").Trim();

    /// <summary>The connection in use: Wi-Fi network name and signal, or the wired adapter; its address and speed.</summary>
    private async Task ReadNetworkAsync()
    {
        try
        {
            var found = await Task.Run(() =>
            {
                string name = "Offline", detail = "Not connected";
                int? bars = null;
                try
                {
                    var profile = global::Windows.Networking.Connectivity.NetworkInformation.GetInternetConnectionProfile();
                    if (profile != null)
                    {
                        name = profile.ProfileName;
                        if (profile.IsWlanConnectionProfile) bars = profile.GetSignalBars();
                    }
                }
                catch (Exception) { }
                foreach (var nic in System.Net.NetworkInformation.NetworkInterface.GetAllNetworkInterfaces())
                {
                    if (nic.OperationalStatus != System.Net.NetworkInformation.OperationalStatus.Up) continue;
                    if (nic.NetworkInterfaceType is System.Net.NetworkInformation.NetworkInterfaceType.Loopback or System.Net.NetworkInformation.NetworkInterfaceType.Tunnel) continue;
                    var props = nic.GetIPProperties();
                    if (props.GatewayAddresses.Count == 0) continue;
                    var v4 = props.UnicastAddresses.FirstOrDefault(u => u.Address.AddressFamily == System.Net.Sockets.AddressFamily.InterNetwork)?.Address.ToString();
                    bool wifi = nic.NetworkInterfaceType == System.Net.NetworkInformation.NetworkInterfaceType.Wireless80211;
                    string speed = nic.Speed > 0 ? (nic.Speed >= 1_000_000_000 ? $"{nic.Speed / 1e9:0.#} Gbps" : $"{nic.Speed / 1e6:0} Mbps") : "";
                    if (name == "Offline") name = wifi ? "Wi-Fi" : "Ethernet";
                    detail = string.Join("  ·  ", new[] { wifi ? "Wi-Fi" : "Wired", v4 ?? "", speed }.Where(x => x.Length > 0));
                    break;
                }
                return (name, detail, bars);
            });
            _network = found;
        }
        catch (Exception) { }
    }
}

/// <summary>The handhelds of one maker that SquareDeck recognizes, with each one's power range and what it can change.</summary>
public sealed class SupportedHandheldsScreen : ListScreen
{
    private readonly string _brand;

    public SupportedHandheldsScreen(string brand) : base(brand + " handhelds")
    {
        _brand = brand;
    }

    protected override void Build()
    {
        var current = Handheld.Current;
        AddNote("Recognized from the motherboard's maker and ASUS's board code. The power range is the device's own; SquareDeck keeps the TDP inside it.");
        foreach (var m in Handheld.Models.Where(x => x.Brand == _brand).GroupBy(x => x.Name).Select(g => g.First()))
        {
            bool mine = ReferenceEquals(m, current) || (current != null && current.Name == m.Name);
            AddRow(m.Name, $"{m.TdpMin}–{m.TdpMax} W", Ui.HandheldGlyph, click: () => { },
                subtitle: (mine ? "This device  \u00B7  " : "") + (m.Intel ? "Intel  \u00B7  " : "AMD  \u00B7  ") + Handheld.ControlsText(m));
        }
    }
}
