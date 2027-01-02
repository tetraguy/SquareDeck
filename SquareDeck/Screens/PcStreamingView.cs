using System.Windows;
using System.Windows.Controls;
using SquareDeck.Services;

namespace SquareDeck.Screens;

/// <summary>
/// 10.6.3: the Multimedia page's "PC streaming" section: ASUS GlideX (from the Microsoft Store). Installed: a button
/// opens it, over SquareDeck (it's its own app; it can't be shown inside). Not installed: a button opens its page in
/// the Microsoft Store. Whether it's installed is looked up each time the section is opened.
/// </summary>
public sealed class PcStreamingView : Grid
{
    /// <summary>GlideX in the Microsoft Store.</summary>
    public const string StoreId = "9PLH2SV1DVK5";
    public const string StoreLink = "https://apps.microsoft.com/detail/9PLH2SV1DVK5?hl=en-us&gl=US&ocid=pdpshare";

    private readonly Screen _page;
    private readonly Button _action;
    private readonly TextBlock _state;
    private string? _appId;     // GlideX's Start menu id once found (null: not installed, or not looked up yet)
    private bool _looked;

    public PcStreamingView(Screen page)
    {
        _page = page;
        var body = new StackPanel { MaxWidth = 760, HorizontalAlignment = HorizontalAlignment.Left };
        // GlideX's own logo (StoreLogos\glidex.png), as DeckTube has its badge.
        string logo = System.IO.Path.Combine(AppContext.BaseDirectory, "StoreLogos", "glidex.png");
        if (System.IO.File.Exists(logo) && ImageLoader.FromFile(logo, 264) is { } picture)
            body.Children.Add(new Border
            {
                Width = 112, Height = 112, CornerRadius = new CornerRadius(Math.Max(Theme.TileCorner * 1.5, 18)), ClipToBounds = true,
                HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 0, 0, 20),
                Background = new System.Windows.Media.ImageBrush(picture) { Stretch = System.Windows.Media.Stretch.UniformToFill }
            });
        var title = Ui.Text("PC streaming", 32, "FgBrush", bold: true);
        title.Margin = new Thickness(0, 0, 0, 6);
        Loc.SetKeep(title, false);
        body.Children.Add(title);
        var about = Ui.Text("ASUS GlideX connects this device with your other screens: mirror or extend the screen to a PC, phone or tablet, " +
                            "show another device's screen here, and control one device from another.", 16, "SubtleBrush");
        about.TextWrapping = TextWrapping.Wrap;
        about.TextTrimming = TextTrimming.None;
        about.LineHeight = 23;
        body.Children.Add(about);
        _state = Ui.Text("Looking for GlideX\u2026", 15, "SubtleBrush");
        _state.Margin = new Thickness(0, 18, 0, 0);
        _state.TextWrapping = TextWrapping.Wrap;
        body.Children.Add(_state);
        _action = Ui.PanelButton("\uE8A7", "Open GlideX");
        _action.HorizontalAlignment = HorizontalAlignment.Left;
        _action.Margin = new Thickness(0, 14, 0, 0);
        _action.Click += (_, _) => Act();
        body.Children.Add(_action);
        var again = Ui.PanelButton("\uE72C", "Check again");
        again.HorizontalAlignment = HorizontalAlignment.Left;
        again.Margin = new Thickness(0, 10, 0, 0);
        again.Click += (_, _) => { UiSound.Select(); _ = RefreshAsync(); };
        body.Children.Add(again);
        var note = Ui.Text("GlideX is ASUS's own app, so it opens in its own window on top of SquareDeck. Come back with the Home button, " +
                           "or close GlideX when you're done.", 15, "SubtleBrush");
        note.TextWrapping = TextWrapping.Wrap;
        note.TextTrimming = TextTrimming.None;
        note.LineHeight = 22;
        note.Margin = new Thickness(0, 22, 0, 0);
        body.Children.Add(note);
        BuildMoonlight(body);
        Children.Add(new ScrollViewer { Content = body, VerticalScrollBarVisibility = ScrollBarVisibility.Hidden, PanningMode = PanningMode.VerticalFirst, Focusable = false });
        Show();
    }

    // ---------------------------------------------------------------- Moonlight

    private readonly StackPanel _moon = new();
    private string? _moonExe;
    private bool _moonBusy;

    private static TextBlock Words(string text, double size, double top)
    {
        var t = Ui.Text(text, size, "SubtleBrush");
        t.TextWrapping = TextWrapping.Wrap;
        t.TextTrimming = TextTrimming.None;
        t.LineHeight = size * 1.45;
        t.Margin = new Thickness(0, top, 0, 0);
        return t;
    }

    private void BuildMoonlight(StackPanel body)
    {
        var line = new Border { Height = 1, Margin = new Thickness(0, 30, 0, 26), Opacity = 0.35 };
        line.SetResourceReference(Border.BackgroundProperty, "SubtleBrush");
        body.Children.Add(line);
        var title = Ui.Text("Moonlight", 32, "FgBrush", bold: true);
        Loc.SetKeep(title, true);
        body.Children.Add(title);
        body.Children.Add(Words("Play the games on your own PC from here, over your network. Moonlight is a free app of its own; the PC you play from needs Sunshine, which is free too.", 16, 6));
        body.Children.Add(_moon);
        _moonExe = Moonlight.Find();
        ShowMoonlight();
    }

    private Button MoonButton(string glyph, string label, Action act)
    {
        var b = Ui.PanelButton(glyph, label);
        b.HorizontalAlignment = HorizontalAlignment.Left;
        b.Margin = new Thickness(0, 10, 0, 0);
        b.Click += (_, _) => { UiSound.Select(); act(); };
        _moon.Children.Add(b);
        return b;
    }

    private void ShowMoonlight()
    {
        bool had = _moon.IsKeyboardFocusWithin;
        _moon.Children.Clear();
        Button first;
        if (_moonExe is not { } exe)
        {
            _moon.Children.Add(Words("Moonlight isn't installed yet.", 15, 14));
            first = MoonButton("\uE896", "Install Moonlight", () => _ = InstallMoonlightAsync());
        }
        else
        {
            var pcs = _page.Host.Settings.MoonlightPcs;
            _moon.Children.Add(Words(pcs.Count == 0 ? "Moonlight is installed. Add the PC you want to play from." : "Choose a PC to see what it can play.", 15, 14));
            first = null!;
            foreach (var pc in pcs.ToList())
            {
                string name = pc;
                var b = MoonButton("\uE7F4", name, () => _ = PlayFromAsync(name));
                first ??= b;
            }
            var add = MoonButton("\uE710", "Add a PC", () => _ = AddPcAsync());
            first ??= add;
            MoonButton("\uE8A7", "Open Moonlight", () =>
            {
                if (!ProcessUtil.Start(exe)) _page.Host.ShowToast("PC STREAMING", "Moonlight didn't open", "Try it from the Start menu.", "\uE7F4", "info", remember: false);
            });
            _moon.Children.Add(Words("Leave a stream with Start + Select + LB + RB on the controller, or Ctrl + Alt + Shift + Q.", 15, 16));
        }
        if (had) _page.Host.FocusSoon(first);
    }

    private async Task InstallMoonlightAsync()
    {
        var host = _page.Host;
        if (AppInstalls.Current is { } other) { host.Push(new AppInstallScreen(other)); return; }
        if (await host.AskAsync("Install Moonlight?", "It's downloaded with the Windows Package Manager. Windows may ask for your permission.", "Install", "Cancel") != 0) return;
        var job = new AppInstallJob { Name = "Moonlight" };
        job.Chosen = index =>
        {
            if (job.Phase == InstallPhase.Failed && index == 0) ProcessUtil.Open(Moonlight.DownloadPage);
            else if (job.Phase == InstallPhase.Done && index == 0) _ = AddPcAsync();
            return Task.CompletedTask;
        };
        host.Push(new AppInstallScreen(job));
        await AppInstalls.RunAsync(host, job, async j =>
        {
            bool ok;
            try { ok = await Task.Run(() => Moonlight.InstallAsync(j)); }
            catch (OperationCanceledException) { throw; }
            catch (Exception) { ok = false; }
            // What counts is whether it's there (one that was installed already is reported as an error).
            if (Moonlight.Find() != null)
            {
                j.EndText = "Next, add the PC you want to play from.";
                j.EndButtons = new[] { ("\uE710", "Add a PC"), ("\uE73E", "Later") };
                return InstallPhase.Done;
            }
            j.EndText = ok ? "Its installer finished, but Moonlight wasn't found." : "The Windows Package Manager didn't complete the install.";
            j.EndButtons = new[] { ("\uE774", "Open the download page"), ("\uE711", "Close") };
            return InstallPhase.Failed;
        });
        _moonExe = Moonlight.Find();
        ShowMoonlight();
    }

    private async Task AddPcAsync()
    {
        var host = _page.Host;
        int go = await host.AskAsync("Get the other PC ready",
            "1. On the PC you want to play from, install Sunshine and set its user name and password.\n" +
            "2. Keep that PC on, on the same network as this device.\n" +
            "3. Continue here with its name or IP address.", "Continue", "Get Sunshine", "Cancel");
        if (go == 1) { ProcessUtil.Open("https://github.com/LizardByte/Sunshine/releases/latest"); return; }
        if (go != 0) return;
        var typed = await host.PromptAsync("Add a PC", "Its name or IP address, such as 192.168.1.20", "", "Continue");
        if (typed == null) return;
        if (Moonlight.CleanPc(typed) is not { } pc)
        {
            await host.AskAsync("That doesn't look like a PC's name", "Use its name or IP address, without spaces.", "OK");
            return;
        }
        if (!host.Settings.MoonlightPcs.Contains(pc, StringComparer.OrdinalIgnoreCase))
        {
            host.Settings.MoonlightPcs.Add(pc);
            host.Settings.Save();
        }
        ShowMoonlight();
        await PairAsync(pc);
    }

    private async Task PairAsync(string pc)
    {
        if ((_moonExe ??= Moonlight.Find()) is not { } exe) return;
        var host = _page.Host;
        string pin = Moonlight.NewPin();
        if (await host.AskAsync(Loc.F("Your PIN is {0}", pin),
                Loc.F("Moonlight opens next and waits. On the other PC, open Sunshine's PIN page and type the PIN there: {0}", Moonlight.PinPage(pc)),
                "Start pairing", "Later") != 0) return;
        if (!Moonlight.Pair(exe, pc, pin))
            host.ShowToast("PC STREAMING", "Moonlight didn't open", "Try it from the Start menu.", "\uE7F4", "info", remember: false);
    }

    private async Task PlayFromAsync(string pc)
    {
        if (_moonBusy || _moonExe is not { } exe) return;
        var host = _page.Host;
        _moonBusy = true;
        try
        {
            host.ShowToast("PC STREAMING", pc, "Asking what it can play\u2026", "\uE7F4", "info", remember: false);
            var apps = await Moonlight.AppsAsync(exe, pc);
            if (!host.IsTop(_page)) return; // moved on meanwhile
            if (apps == null)
            {
                int choice = await host.AskAsync(Loc.F("{0} didn't answer", pc), "Check that it's on and that Sunshine is running. If this device isn't paired with it yet, pair it now.",
                    "Pair now", "Stream its desktop", "Remove this PC", "Close");
                if (choice == 0) await PairAsync(pc);
                else if (choice == 1) Play("Desktop");
                else if (choice == 2) Remove();
                return;
            }
            var options = apps.Select(a => (a, "\uE768")).Append(("Pair again", "\uE72E")).Append(("Remove this PC", "\uE74D")).ToArray();
            int pick = await host.AskWithIconsAsync(pc, "What do you want to play?", options);
            if (pick < 0) return;
            if (pick < apps.Count) Play(apps[pick]);
            else if (pick == apps.Count) await PairAsync(pc);
            else Remove();
        }
        finally { _moonBusy = false; }

        void Play(string app)
        {
            if (!Moonlight.Stream(exe, pc, app)) host.ShowToast("PC STREAMING", "Moonlight didn't open", "Try it from the Start menu.", "\uE7F4", "info", remember: false);
        }
        void Remove()
        {
            host.Settings.MoonlightPcs.RemoveAll(p => p.Equals(pc, StringComparison.OrdinalIgnoreCase));
            host.Settings.Save();
            ShowMoonlight();
        }
    }

    public UIElement FirstFocus => _action;

    private void Show()
    {
        bool installed = _appId != null;
        if (_action.Content is StackPanel { Children.Count: 2 } line && line.Children[0] is TextBlock glyph && line.Children[1] is TextBlock label)
        {
            glyph.Text = installed ? "\uE8A7" : "\uE896";
            label.Text = Loc.T(installed ? "Open GlideX" : "Install GlideX");
        }
        _state.Text = Loc.T(!_looked ? "Looking for GlideX\u2026" : installed ? "GlideX is installed." : "GlideX isn't installed yet. It's free in the Microsoft Store.");
    }

    /// <summary>Looks GlideX up among the installed apps (the section was opened, or "Check again").</summary>
    public async Task RefreshAsync()
    {
        string? found = null;
        if (Moonlight.Find() is var moon && moon != _moonExe) { _moonExe = moon; ShowMoonlight(); }
        try
        {
            // The Start menu's own list: the id it gives starts the app whatever ASUS names the package.
            var output = await ProcessUtil.RunPowerShellAsync(
                "[Console]::OutputEncoding=[Text.Encoding]::UTF8; Get-StartApps | Where-Object { $_.Name -like '*GlideX*' } | Select-Object -First 1 -ExpandProperty AppID");
            found = output.Split('\n').Select(l => l.Trim()).FirstOrDefault(l => l.Length > 0 && !l.Contains(' '));
        }
        catch (Exception) { }
        _appId = found;
        _looked = true;
        Show();
    }

    private void Act()
    {
        UiSound.Select();
        if (_appId != null)
        {
            if (!InstalledApps.Launch(_appId))
                _page.Host.ShowToast("PC STREAMING", "GlideX didn't open", "Try it from the Start menu, then come back here.", "", "info", remember: false);
            return;
        }
        // Its page in the Microsoft Store app; the web page if the Store doesn't take it.
        if (!ProcessUtil.Open(StoreAccounts.StoreUri(StoreId))) ProcessUtil.Open(StoreLink);
        _page.Host.ShowToast("PC STREAMING", "GlideX in the Microsoft Store", "Install it there, then come back and choose Check again.", "", "download", remember: false);
    }
}
