using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Microsoft.Win32;
using SquareDeck.Services;
using Windows.Devices.Radios;

namespace SquareDeck.Screens;

/// <summary>Name, serial number, hardware, display and storage of this PC.</summary>
public sealed class DeviceInfoScreen : ListScreen
{
    private DeviceInfo? _info;
    private bool _loaded;

    public DeviceInfoScreen() : base("Device information", "{Back}  Back") { }

    public override void OnShown()
    {
        Rebuild();
        _ = LoadAsync();
    }

    private async Task LoadAsync()
    {
        _info = await Task.Run(DeviceInfo.LoadAsync);
        _loaded = true;
        Rebuild();
    }

    private void Fact(string label, string? value, string glyph)
    {
        if (!string.IsNullOrWhiteSpace(value)) AddRow(label, value.Trim(), glyph);
    }

    private static string Gigabytes(long bytes) => $"{bytes / 1024d / 1024d / 1024d:0.#} GB";

    protected override void Build()
    {
        AddHeader("Device");
        Fact("Device name", Environment.MachineName, "\uE7F8");
        if (!_loaded) AddNote("Reading hardware details…");
        if (_info != null)
        {
            Fact("Manufacturer", _info.Manufacturer, "\uE7F8");
            Fact("Model", _info.Model, "\uE7F8");
            Fact("Serial number", _info.Serial, "\uE8EC");

            AddHeader("Hardware");
            Fact("Processor", _info.Cpu, "\uE950");
            if (_info.Cores > 0) Fact("Cores / threads", $"{_info.Cores} / {_info.Threads}", "\uE950");
            if (_info.MemoryBytes > 0) Fact("Memory", Gigabytes(_info.MemoryBytes), "\uE950");
            Fact("Graphics", _info.Gpu, "\uE7F4");
        }
        else if (_loaded)
        {
            AddNote("Windows didn't return the hardware details.");
        }

        AddHeader("Display");
        if (_info is { Width: > 0, Height: > 0 })
        {
            Fact("Resolution", $"{_info.Width} × {_info.Height}", "\uE7F4");
            if (_info.RefreshRate > 0) Fact("Refresh rate", _info.RefreshRate + " Hz", "\uE7F4");
        }
        var dpi = System.Windows.Media.VisualTreeHelper.GetDpi(Host);
        Fact("Scaling", $"{dpi.DpiScaleX * 100:0}%", "\uE7F4");

        AddHeader("Storage");
        try
        {
            foreach (var drive in DriveInfo.GetDrives())
            {
                if (drive.DriveType != DriveType.Fixed || !drive.IsReady) continue;
                Fact("Drive " + drive.Name.TrimEnd('\\'),
                    $"{Gigabytes(drive.AvailableFreeSpace)} free of {Gigabytes(drive.TotalSize)}", "\uEDA2");
            }
        }
        catch (Exception) { }

        AddHeader("System");
        if (_info != null)
        {
            Fact("Windows", (_info.Os + " (" + _info.OsVersion + ")").Trim(), "\uE770");
            Fact("BIOS version", _info.Bios, "\uE770");
        }
        Fact("Signed in as", Environment.UserName, "\uE77B");
        foreach (var ip in DeviceInfo.GetIpAddresses()) Fact("IP address", ip, "\uE774");

        AddHeader("Power");
        var battery = Battery.GetPercent();
        Fact("Battery", battery == null ? "No battery" : battery + "%", "\uE83F");
        Fact("Controller", Host.ControllerBattery ?? "Not connected", "\uE7FC");

        AddHeader("Launcher");
        // Press it five times for a surprise.
        AddRow("SquareDeck version", System.Reflection.Assembly.GetExecutingAssembly().GetName().Version?.ToString(3) ?? "", "\uE946",
            click: () => EasterEgg.Tap(Host));
    }
}

/// <summary>Choose which controller button does what in the launcher.</summary>
/// <summary>Settings > Controller > Pages LB / RB switch between: which pages, and in what order.</summary>
public sealed class PageOrderScreen : ListScreen
{
    public PageOrderScreen() : base("Pages LB / RB switch between",
        "{Select}  On / off      {Details}  Move up      {Options}  Move down      {Back}  Back") { }

    protected override void Build()
    {
        var s = Host.Settings;
        AddNote("LB goes left and RB goes right through these pages, in this order, and wraps around at the ends. " +
                "Pages that are off are skipped, but you can still open them from their buttons.");
        var order = MainWindow.PageOrderOf(s);
        for (int n = 0; n < order.Count; n++)
        {
            var page = MainWindow.CyclePages[order[n]];
            bool on = !s.PagesOff.Contains(page.Id);
            string? note = page.Id switch
            {
                "music" when !s.ShowMusicButton => "Its button is hidden, so it's skipped",
                "friends" when !s.ShowFriendsButton => "Its button is hidden, so it's skipped",
                _ => null
            };
            string id = page.Id;
            var row = AddRow($"{n + 1}.  {page.Name}", on ? "On" : "Off", page.Glyph, click: () => Toggle(id), subtitle: note);
            row.Tag = id;
        }
        AddHeader("Order");
        AddNote($"Highlight a page and press {Hints.KeyLabel("Details")} to move it up or {Hints.KeyLabel("Options")} to move it down.");
        AddRow("Back to the original order, all on", null, "\uE777", click: Reset);
    }

    public override bool OnAction(NavAction action)
    {
        if (action is NavAction.X or NavAction.Y && System.Windows.Input.Keyboard.FocusedElement is Button { Tag: string id })
        {
            Move(id, action == NavAction.X ? -1 : 1);
            return true;
        }
        return base.OnAction(action);
    }

    private void Toggle(string id)
    {
        var s = Host.Settings;
        if (!s.PagesOff.Remove(id))
        {
            // At least two pages stay on, or LB / RB would have nowhere to go.
            if (MainWindow.CyclePages.Count(p => !s.PagesOff.Contains(p.Id)) <= 2)
            {
                _ = Host.AskAsync("Keep at least two pages", "LB and RB need somewhere to go. Switch another page on first.", "OK");
                return;
            }
            s.PagesOff.Add(id);
        }
        Save();
    }

    private void Move(string id, int step)
    {
        var s = Host.Settings;
        var ids = MainWindow.PageOrderOf(s).Select(i => MainWindow.CyclePages[i].Id).ToList();
        int at = ids.IndexOf(id), to = at + step;
        if (at < 0 || to < 0 || to >= ids.Count) return;
        (ids[at], ids[to]) = (ids[to], ids[at]);
        s.PageOrder = ids;
        UiSound.Move();
        Save(focusId: id);
    }

    private void Reset()
    {
        Host.Settings.PageOrder = new();
        Host.Settings.PagesOff = new();
        Save();
    }

    private void Save(string? focusId = null)
    {
        Host.Settings.Save();
        Rebuild();
        // The moved page keeps the highlight (its row's name changes with its number).
        if (focusId != null && Rows.Children.OfType<Button>().FirstOrDefault(b => b.Tag as string == focusId) is { } row)
            FocusLater(row);
    }
}

public sealed class ControlsScreen : ListScreen
{
    private static readonly string[] Roles = { "Select / start", "Back", "Details", "Options" };

    public ControlsScreen() : base("Controller buttons") { }

    protected override void Build()
    {
        AddNote("These apply to the launcher only, not to games.");
        for (int i = 0; i < Roles.Length; i++)
        {
            int role = i;
            AddRow(Roles[i], Hints.ButtonName(Hints.Map[i]) + " button", "\uE7FC", click: () => Change(role));
        }
        AddHeader("Presets");
        AddRow("Bottom button selects, right button goes back", "Xbox and PlayStation habit", "\uE7FC", click: () => Apply("ABXY"));
        AddRow("Right button selects, bottom button goes back", "Nintendo habit", "\uE7FC", click: () => Apply("BAYX"));
        AddNote("The names shown for the buttons (Xbox, PlayStation or Switch) are chosen under Settings > Controller.");
    }

    private async void Change(int role)
    {
        int choice = await Host.AskAsync("Button for “" + Roles[role] + "”",
            "The action that used that button gets this one's old button.",
            "ABXY".Select(c => Hints.ButtonName(c)).ToArray());
        if (choice < 0) return;

        char wanted = "ABXY"[choice];
        var map = Hints.Map.ToCharArray();
        int other = Array.IndexOf(map, wanted);
        (map[role], map[other]) = (map[other], map[role]);
        Apply(new string(map));
    }

    private void Apply(string map)
    {
        Host.SetButtonMap(map);
        Rebuild();
    }
}
