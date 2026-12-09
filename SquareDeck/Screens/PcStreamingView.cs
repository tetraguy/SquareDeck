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
        Children.Add(body);
        Show();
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
