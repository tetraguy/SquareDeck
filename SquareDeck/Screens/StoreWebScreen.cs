using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.Wpf;
using SquareDeck.Services;

namespace SquareDeck.Screens;

/// <summary>
/// A store site (Store > Deals and releases > Buy Steam Keys, and Nexus Mods) on a page of its own, in Microsoft Edge WebView2, made for
/// a controller. Its sign-in is kept in SquareDeck's own folder (apart from Edge and the built-in browser), so you stay
/// signed in. Sign-in and payment pages on other sites (PayPal, card checks) open here too, in the same page.
///
/// Leaving is always one press away: View closes it straight away, B goes back a page and closes it on the first one,
/// Y has Close at the top, and there's a Close button in the top corner for touch. It isn't kept running afterwards,
/// unless something is still downloading: then it carries on in the background and closes itself when it's done.
///
/// Downloads (mods from Nexus, usually) have their own manager instead of Edge's pop-up: they save to Downloads\(store),
/// the bottom bar shows how far along they are, Y > Downloads lists them (pause, resume, cancel), and opening a finished
/// one shows it in SquareDeck's own File Explorer.
///
/// Controls: d-pad moves between links and buttons, A chooses (or clicks at the pointer), the right stick moves a
/// pointer (press it to click), LT / RT scroll, LB / RB go back / forward, X types in the box that's highlighted.
/// </summary>
public sealed class StoreWebScreen : Screen
{
    /// <summary>The store's name, its page, and the icon on its tile.</summary>
    /// <param name="Manual">9.0.19: a handheld's manual page on ASUS's site: a PDF it links to opens in SquareDeck's own
    /// reader (which turns sideways) instead of downloading.</param>
    /// <param name="Wallpapers">MoeWalls: a video you download goes straight into Moving background's own videos, ready to use.</param>
    /// <param name="Pictures">4K Wallpapers: a picture you download goes straight into Wallpaper's downloaded pictures, ready to use.</param>
    /// <param name="Music">Chosic: a track you download goes straight into the launcher's background music, ready to play.</param>
    public sealed record KeyStore(string Name, string Url, string Glyph, bool Manual = false, bool Wallpapers = false, bool Pictures = false, bool Music = false, string Hosts = "");

    public static readonly KeyStore Loaded = new("Loaded", "https://www.loaded.com/pc/steam", "\uE8D7");

    /// <summary>Nexus Mods (Store > under Add more stores). Files download to the Downloads folder.</summary>
    public static readonly KeyStore NexusMods = new("Nexus Mods", "https://www.nexusmods.com/", "\uEA86");

    /// <summary>MoeWalls (Settings > Appearance > Moving background): live wallpapers, imported as they download.</summary>
    public static readonly KeyStore MoeWalls = new("MoeWalls", "https://moewalls.com/", "\uE91B", Wallpapers: true);

    /// <summary>4K Wallpapers (Settings > Appearance > Wallpaper): still wallpapers, added as they download.</summary>
    public static readonly KeyStore FourKWallpapers = new("4K Wallpapers", "https://4kwallpapers.com/", "\uE7F9", Pictures: true);

    /// <summary>
    /// 10.6.3: Official ROG Wallpapers (Settings > Appearance > Wallpaper), ASUS's own page: added as they download, the
    /// same as 4K Wallpapers. Its pictures come from other asus.com addresses, so those count as the site too.
    /// </summary>
    public static readonly KeyStore RogWallpapers = new("Official ROG Wallpapers", "https://rog.asus.com/wallpapers/", "\uE7F9", Pictures: true, Hosts: "asus.com");

    /// <summary>Chosic (Settings > Sound and music > Music on the launcher's screens): free background music, added as it downloads.</summary>
    public static readonly KeyStore Chosic = new("Chosic", "https://www.chosic.com/free-music/all/", "\uE8D6", Music: true);

    private static readonly string[] MusicTypes = { ".mp3", ".wav", ".wma", ".m4a", ".aac" };

    /// <summary>A sound file the launcher's background music can play.</summary>
    public static bool IsMusicFile(string path) => MusicTypes.Contains(Path.GetExtension(path).ToLowerInvariant());

    private static readonly string[] PictureTypes = { ".jpg", ".jpeg", ".png", ".bmp", ".gif", ".webp" };

    /// <summary>A picture file Wallpaper can show.</summary>
    public static bool IsWallpaperPicture(string path) => PictureTypes.Contains(Path.GetExtension(path).ToLowerInvariant());

    private static readonly string[] WallpaperVideoTypes = { ".mp4", ".m4v", ".webm", ".mov", ".wmv", ".mkv" };

    /// <summary>A video file Moving background can play.</summary>
    public static bool IsWallpaperVideo(string path) => WallpaperVideoTypes.Contains(Path.GetExtension(path).ToLowerInvariant());

    private static Task<CoreWebView2Environment>? _environment;

    // A store page still downloading after you left it, so opening the store again comes back to it.
    private static readonly Dictionary<string, StoreWebScreen> Parked = new();

    /// <summary>The store's page: the one still downloading in the background, or a new one.</summary>
    public static StoreWebScreen Open(KeyStore store) =>
        Parked.TryGetValue(store.Name, out var kept) && !kept._closed ? kept : new StoreWebScreen(store);

    /// <summary>Where this store's downloads go: Downloads\(store name).</summary>
    public static string FolderFor(KeyStore store) =>
        store.Wallpapers ? DynamicBackgroundScreen.UserFolder
        : store.Pictures ? WallpaperScreen.DownloadFolder
        : store.Music ? BackgroundMusic.UserDir
        : Path.Combine(Diagnostics.DownloadsFolder, store.Name);

    /// <summary>The store's own site (any of its subdomains), for keeping pop-up ads out of the wallpaper store.</summary>
    private bool IsOwnSite(Uri u)
    {
        if (!Uri.TryCreate(_store.Url, UriKind.Absolute, out var home)) return false;
        string h = home.Host.StartsWith("www.", StringComparison.OrdinalIgnoreCase) ? home.Host[4..] : home.Host;
        if (u.Host.Equals(h, StringComparison.OrdinalIgnoreCase) || u.Host.EndsWith("." + h, StringComparison.OrdinalIgnoreCase)) return true;
        foreach (var also in _store.Hosts.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            if (u.Host.Equals(also, StringComparison.OrdinalIgnoreCase) || u.Host.EndsWith("." + also, StringComparison.OrdinalIgnoreCase)) return true;
        return false;
    }

    /// <summary>
    /// 10.6.3: a wallpaper site showed the full picture as a page of its own instead of downloading it (the ROG site's
    /// Download can do that): it's saved into Wallpaper's downloaded pictures all the same, the page goes back to the
    /// list, and the usual "imported, apply it?" question follows.
    /// </summary>
    private async Task SaveShownPictureAsync()
    {
        if (_savingShown || _closed) return;
        _savingShown = true;
        try
        {
            var core = _web.CoreWebView2;
            if (core == null) return;
            string type = (await core.ExecuteScriptAsync("document.contentType || ''")).Trim('"');
            if (!type.StartsWith("image/", StringComparison.OrdinalIgnoreCase)) return;
            if (!Uri.TryCreate(core.Source, UriKind.Absolute, out var u) || u.Scheme != "https" || !IsOwnSite(u)) return;
            string name = string.Concat(Uri.UnescapeDataString(Path.GetFileName(u.AbsolutePath.TrimEnd('/'))).Split(Path.GetInvalidFileNameChars()));
            if (name.Length == 0) name = "wallpaper";
            if (!IsWallpaperPicture(name))
                name += type.Contains("png", StringComparison.OrdinalIgnoreCase) ? ".png" : type.Contains("webp", StringComparison.OrdinalIgnoreCase) ? ".webp" : ".jpg";
            string folder = FolderFor(_store);
            Directory.CreateDirectory(folder);
            string path = StoreDownloads.FreeName(folder, name);
            using var http = new System.Net.Http.HttpClient { Timeout = TimeSpan.FromMinutes(2) };
            http.DefaultRequestHeaders.UserAgent.ParseAdd("Mozilla/5.0 (Windows NT 10.0; Win64; x64) SquareDeck");
            byte[] bytes = await http.GetByteArrayAsync(u);
            if (bytes.Length < 20 * 1024) return; // an icon or a thumbnail, not a wallpaper
            await File.WriteAllBytesAsync(path + ".part", bytes);
            File.Move(path + ".part", path, true);
            if (_closed) return;
            if (_web.CanGoBack) _web.GoBack(); else core.Navigate(_store.Url);
            await WallpaperReadyAsync(path, live: false);
        }
        catch (Exception) { }
        finally { _savingShown = false; }
    }
    private bool _savingShown;

    /// <summary>
    /// 10.6.3: a wallpaper pack (.zip) from a picture site: its pictures are taken out into Wallpaper's downloaded
    /// pictures and the .zip is removed. Returns the pictures, biggest first.
    /// </summary>
    private static List<string> UnpackPictures(string zip)
    {
        var made = new List<(string Path, long Size)>();
        string folder = Path.GetDirectoryName(zip)!;
        using (var archive = System.IO.Compression.ZipFile.OpenRead(zip))
        {
            foreach (var entry in archive.Entries)
            {
                string name = string.Concat(Path.GetFileName(entry.FullName).Split(Path.GetInvalidFileNameChars()));
                if (name.Length == 0 || name.StartsWith('.') || !IsWallpaperPicture(name) || entry.Length < 20 * 1024 || entry.Length > 200L * 1024 * 1024) continue;
                if (made.Count >= 40) break;
                string path = StoreDownloads.FreeName(folder, name);
                System.IO.Compression.ZipFileExtensions.ExtractToFile(entry, path, false);
                made.Add((path, entry.Length));
            }
        }
        if (made.Count > 0) { try { File.Delete(zip); } catch (Exception) { } }
        return made.OrderByDescending(m => m.Size).Select(m => m.Path).ToList();
    }

    private async Task PackReadyAsync(string zip)
    {
        List<string> pictures;
        try { pictures = await Task.Run(() => UnpackPictures(zip)); }
        catch (Exception) { pictures = new List<string>(); }
        if (pictures.Count == 0)
        {
            Host.ShowToast(_store.Name.ToUpperInvariant(), Path.GetFileName(zip) + " downloaded", "No pictures were found in it. Y > Downloads to open it in File Explorer", "", "info", remember: false);
            return;
        }
        if (pictures.Count > 1)
            Host.ShowToast(_store.Name.ToUpperInvariant(), pictures.Count + " wallpapers added", "In Settings > Wallpaper > Downloaded", "", "info", remember: false);
        await WallpaperReadyAsync(pictures[0], live: false); // the biggest one is offered
    }

    private readonly TextBlock _downloadText = Ui.Text("", 14, "FgBrush");
    private readonly Border _downloadChip = new() { CornerRadius = new CornerRadius(14), Padding = new Thickness(14, 5, 16, 5), Visibility = Visibility.Collapsed,
        HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 18, 0) };
    private readonly System.Windows.Threading.DispatcherTimer _downloadTick = new() { Interval = TimeSpan.FromMilliseconds(500) };
    private bool _parked;

    private readonly KeyStore _store;
    private readonly WebView2 _web = new() { Visibility = Visibility.Hidden };
    private readonly TextBlock _title = Ui.Text("", 16, "SubtleBrush");
    private readonly TextBlock _status = Ui.Text("", 20, "SubtleBrush");
    private readonly Border _loading = new() { Height = 3, HorizontalAlignment = HorizontalAlignment.Left, Width = 0, VerticalAlignment = VerticalAlignment.Bottom };
    private bool _started, _ready, _closed;
    private double _moveX, _moveY;
    private bool _stickWasPressed;
    private DateTime _pointerMovedAt = DateTime.MinValue;

    private StoreWebScreen(KeyStore store)
    {
        _store = store;

        // Top bar: the store's icon and name, the page's title, and Close.
        var top = new Grid { Height = 58 };
        top.SetResourceReference(Panel.BackgroundProperty, "BgBrush");
        var left = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(22, 0, 0, 0) };
        // The store's own logo when SquareDeck has one (Nexus Mods), otherwise its icon.
        if (StoreLogos.For(store.Name) is { } logo)
            left.Children.Add(new Image { Source = logo, Width = 28, Height = 28, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 12, 0) });
        else
        {
            var glyph = Ui.Glyph(store.Glyph, 20, "AccentBrush");
            glyph.VerticalAlignment = VerticalAlignment.Center;
            glyph.Margin = new Thickness(0, 0, 12, 0);
            left.Children.Add(glyph);
        }
        var name = Ui.Text(store.Name, 20, "FgBrush", bold: true);
        name.VerticalAlignment = VerticalAlignment.Center;
        name.Margin = new Thickness(0, 0, 18, 0);
        left.Children.Add(name);
        _title.VerticalAlignment = VerticalAlignment.Center;
        _title.TextTrimming = TextTrimming.CharacterEllipsis;
        _title.MaxWidth = 760;
        left.Children.Add(_title);
        top.Children.Add(left);

        var closeRow = new StackPanel { Orientation = Orientation.Horizontal };
        var closeGlyph = Ui.Glyph("\uE711", 14, "FgBrush");
        closeGlyph.VerticalAlignment = VerticalAlignment.Center;
        closeGlyph.Margin = new Thickness(0, 0, 8, 0);
        closeRow.Children.Add(closeGlyph);
        closeRow.Children.Add(Ui.Text("Close", 15, "FgBrush", bold: true));
        var close = new Button
        {
            Style = Ui.StyleOf("PillButton"), Content = closeRow, Focusable = false, Padding = new Thickness(18, 8, 18, 8),
            HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 18, 0)
        };
        close.Click += (_, _) => Leave();
        top.Children.Add(close);
        _loading.SetResourceReference(Border.BackgroundProperty, "AccentBrush");
        top.Children.Add(_loading);

        var footer = new Grid { Height = 52 };
        footer.SetResourceReference(Panel.BackgroundProperty, "BgBrush");
        var hints = new HintBar("{Select}  Choose      {Details}  Type      LB RB  Back / forward      LT RT  Scroll      {Options}  Menu      {Back}  Back      View  Close")
        {
            VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center
        };
        footer.Children.Add(hints);
        // How the downloads are going, on the right of the bottom bar.
        var chipRow = new StackPanel { Orientation = Orientation.Horizontal };
        var chipGlyph = Ui.Glyph("\uE896", 14, "AccentBrush");
        chipGlyph.VerticalAlignment = VerticalAlignment.Center;
        chipGlyph.Margin = new Thickness(0, 0, 8, 0);
        chipRow.Children.Add(chipGlyph);
        _downloadText.VerticalAlignment = VerticalAlignment.Center;
        chipRow.Children.Add(_downloadText);
        _downloadChip.Child = chipRow;
        _downloadChip.SetResourceReference(Border.BackgroundProperty, "CircleBrush");
        footer.Children.Add(_downloadChip);
        _downloadTick.Tick += (_, _) => ShowDownloads();

        var page = new Grid();
        _status.HorizontalAlignment = HorizontalAlignment.Center;
        _status.VerticalAlignment = VerticalAlignment.Center;
        _status.TextWrapping = TextWrapping.Wrap;
        _status.TextAlignment = TextAlignment.Center;
        _status.MaxWidth = 760;
        _status.Text = "Opening " + store.Name + "…";
        page.Children.Add(_status);
        page.Children.Add(_web);

        var root = new Grid();
        root.SetResourceReference(Panel.BackgroundProperty, "BgBrush");
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        root.Children.Add(top);
        Grid.SetRow(page, 1);
        root.Children.Add(page);
        Grid.SetRow(footer, 2);
        root.Children.Add(footer);
        Content = root;
    }

    public override void OnShown()
    {
        _parked = false;
        Parked.Remove(_store.Name);
        ShowDownloads();
        if (_started) { Dispatcher.BeginInvoke(() => _web.Focus()); return; }
        _started = true;
        _ = StartAsync();
    }

    // The page is a window of its own and would cover any pop-up drawn over it (the menu, "downloaded and imported"),
    // so it steps aside for them and comes back when they close.
    public override void OnCovered() => _web.Visibility = Visibility.Hidden;

    public override void OnResumed()
    {
        if (_closed) return;
        if (_ready) _web.Visibility = Visibility.Visible;
        Dispatcher.BeginInvoke(() => _web.Focus(), System.Windows.Threading.DispatcherPriority.Input);
    }

    public override void OnClosed()
    {
        // Still downloading: it carries on in the background, and closes itself when the last download ends.
        if (StoreDownloads.Active(this) > 0)
        {
            _parked = true;
            Parked[_store.Name] = this;
            Host.ShowToast(_store.Name.ToUpperInvariant(), "Downloads carry on in the background", "Open " + _store.Name + " again to see them", "", "info", remember: false);
            base.OnClosed();
            return;
        }
        Shutdown();
        base.OnClosed();
    }

    /// <summary>Not kept running: the sign-in stays in its folder for next time.</summary>
    private void Shutdown()
    {
        if (_closed) return;
        _closed = true;
        _downloadTick.Stop();
        Parked.Remove(_store.Name);
        try { _web.Dispose(); } catch (Exception) { }
    }

    /// <summary>The bottom bar's download line, and closing a page left in the background once it's done.</summary>
    private void ShowDownloads()
    {
        var mine = StoreDownloads.All.Where(d => d.Owner == this).ToList();
        var active = mine.Where(d => d.IsActive).ToList();
        if (_parked && active.Count == 0) { Shutdown(); return; }
        if (active.Count > 0)
        {
            long got = active.Sum(d => d.Received), total = active.Sum(d => d.Total ?? 0);
            string pct = total > 0 ? $"{100.0 * got / total:0}%" : StoreDownloads.Size(got);
            _downloadText.Text = active.Count == 1 ? $"{Trim(active[0].Name)}  \u00B7  {pct}" : $"{active.Count} downloads  \u00B7  {pct}";
            _downloadChip.Visibility = Visibility.Visible;
            if (!_downloadTick.IsEnabled) _downloadTick.Start();
        }
        else
        {
            _downloadTick.Stop();
            var last = mine.LastOrDefault();
            _downloadChip.Visibility = last == null ? Visibility.Collapsed : Visibility.Visible;
            if (last != null) _downloadText.Text = last.State == StoreDownloads.Done ? $"{Trim(last.Name)} downloaded  \u00B7  Y > Downloads" : $"{Trim(last.Name)}: {last.State}";
        }
    }

    private static string Trim(string name) => name.Length > 34 ? name[..31] + "\u2026" : name;

    private async Task StartAsync()
    {
        try
        {
            _environment ??= CoreWebView2Environment.CreateAsync(null, Path.Combine(Settings.DataDir, "KeyStores"));
            await _web.EnsureCoreWebView2Async(await _environment);
            if (_closed) return;
            var core = _web.CoreWebView2;
            core.Settings.IsStatusBarEnabled = false;
            core.Settings.AreDevToolsEnabled = false;
            core.Settings.IsPasswordAutosaveEnabled = false;
            // 9.3.0: Gear Link talks to the controller through a helper on this PC (Edge asks to "access other apps and
            // services on this device"): allowed up front for ASUS's own Gear Link site only, so it just works.
            core.PermissionRequested += (_, e) =>
            {
                if (Uri.TryCreate(e.Uri, UriKind.Absolute, out var u) && u.Scheme == "https"
                    && u.Host.Equals("gearlink.asus.com", StringComparison.OrdinalIgnoreCase))
                {
                    e.State = CoreWebView2PermissionState.Allow;
                    e.Handled = true;
                }
            };
            // Pop-ups (PayPal, card checks, "sign in with Steam") open in this same page: no second window to get lost in.
            core.NewWindowRequested += (_, e) =>
            {
                e.Handled = true;
                if (!Uri.TryCreate(e.Uri, UriKind.Absolute, out var u) || u.Scheme is not ("https" or "http")) return;
                if ((_store.Wallpapers || _store.Pictures) && !IsOwnSite(u)) return; // pop-up ads on the wallpaper sites: not opened
                // The music site: its own pages, and a sound file wherever it's kept; other pop-ups are ads.
                if (_store.Music && !IsOwnSite(u) && !IsMusicFile(u.AbsolutePath)) return;
                core.Navigate(e.Uri);
            };
            // Links that would leave for another program (steam://, mailto:) aren't followed from inside the store, except
            // Nexus Mods' "Mod manager download" (nxm://), handed to the mod manager that's installed (Vortex, Mod Organizer).
            _web.NavigationStarting += (_, e) =>
            {
                if (!Uri.TryCreate(e.Uri, UriKind.Absolute, out var u) || u.Scheme is not ("https" or "http" or "about" or "data" or "blob"))
                {
                    e.Cancel = true;
                    if (u?.Scheme == "nxm")
                    {
                        bool opened = ProcessUtil.Open(e.Uri);
                        Host.ShowToast("NEXUS MODS", opened ? "Sent to your mod manager" : "No mod manager is installed",
                            opened ? "It downloads and installs there" : "Install Vortex or Mod Organizer 2, or use Manual download", "", "info", remember: false);
                    }
                    return;
                }
                if (_store.Manual && IsPdf(u)) { e.Cancel = true; _ = OpenPdfAsync(e.Uri); return; } // 9.0.19
                ShowLoading(true);
            };
            core.DocumentTitleChanged += (_, _) => _title.Text = core.DocumentTitle;
            // Downloads: SquareDeck's own manager instead of Edge's pop-up, into Downloads\(store).
            core.DownloadStarting += (_, e) =>
            {
                // 9.0.19: a manual's PDF opens in SquareDeck's reader instead.
                if (_store.Manual && Uri.TryCreate(e.DownloadOperation.Uri, UriKind.Absolute, out var pdf)
                    && (IsPdf(pdf) || e.ResultFilePath.EndsWith(".pdf", StringComparison.OrdinalIgnoreCase)))
                {
                    e.Cancel = true;
                    e.Handled = true;
                    _ = OpenPdfAsync(pdf.AbsoluteUri);
                    return;
                }
                try
                {
                    string folder = FolderFor(_store);
                    Directory.CreateDirectory(folder);
                    string file = Path.GetFileName(e.ResultFilePath);
                    // A wallpaper video sent without a file type still gets one, so Moving background lists it.
                    if (_store.Wallpapers && Path.GetExtension(file).Length == 0
                        && (e.DownloadOperation.MimeType ?? "").StartsWith("video/", StringComparison.OrdinalIgnoreCase))
                        file += (e.DownloadOperation.MimeType ?? "").Contains("webm", StringComparison.OrdinalIgnoreCase) ? ".webm" : ".mp4";
                    else if (_store.Music && Path.GetExtension(file).Length == 0
                        && (e.DownloadOperation.MimeType ?? "").StartsWith("audio/", StringComparison.OrdinalIgnoreCase))
                        file += (e.DownloadOperation.MimeType ?? "").Contains("wav", StringComparison.OrdinalIgnoreCase) ? ".wav" : ".mp3";
                    else if (_store.Pictures && Path.GetExtension(file).Length == 0
                        && (e.DownloadOperation.MimeType ?? "").StartsWith("image/", StringComparison.OrdinalIgnoreCase))
                        file += (e.DownloadOperation.MimeType ?? "").Contains("png", StringComparison.OrdinalIgnoreCase) ? ".png" : ".jpg";
                    e.ResultFilePath = StoreDownloads.FreeName(folder, file);
                    e.Handled = true; // no Edge download pop-up over the page
                    StoreDownloads.Track(this, _store, e.DownloadOperation, e.ResultFilePath, OnDownloadEnded);
                    UiSound.Select();
                    ShowDownloads();
                }
                catch (Exception) { }
            };
            await core.AddScriptToExecuteOnDocumentCreatedAsync(BrowserScreen.HelperScript);
            _web.NavigationCompleted += (_, _) =>
            {
                ShowLoading(false);
                if (_store.Pictures) _ = SaveShownPictureAsync(); // 10.6.3: a picture opened as a page is a download too
                if (_ready) return;
                _ready = true;
                _status.Visibility = Visibility.Collapsed;
                _web.Visibility = Visibility.Visible;
                _web.Focus();
            };
            _web.Source = new Uri(_store.Url);
        }
        catch (Exception ex)
        {
            _environment = null;
            _status.Text = _store.Name + " couldn't open. It needs the Microsoft Edge WebView2 Runtime, which comes with Windows 11.\n\n" + ex.Message;
        }
    }

    private void ShowLoading(bool on)
    {
        _loading.BeginAnimation(WidthProperty, null);
        if (!on) { _loading.Width = 0; return; }
        if (Theme.ReduceMotion) { _loading.Width = 240; return; }
        _loading.BeginAnimation(WidthProperty, new DoubleAnimation(0, 900, TimeSpan.FromSeconds(4)) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } });
    }

    private static bool IsPdf(Uri u) => u.AbsolutePath.EndsWith(".pdf", StringComparison.OrdinalIgnoreCase);

    private bool _openingPdf;

    /// <summary>
    /// 9.0.19: a manual's PDF: downloaded once into SquareDeck's Manuals folder (in its data folder, not shipped with it)
    /// and opened in the manual reader.
    /// </summary>
    private async Task OpenPdfAsync(string url)
    {
        if (_openingPdf) return;
        _openingPdf = true;
        ShowLoading(true);
        try
        {
            string folder = Path.Combine(Settings.DataDir, "Manuals");
            Directory.CreateDirectory(folder);
            string name = Path.GetFileName(new Uri(url).AbsolutePath);
            name = string.Concat(name.Split(Path.GetInvalidFileNameChars()));
            if (name.Length == 0) name = "manual";
            if (!name.EndsWith(".pdf", StringComparison.OrdinalIgnoreCase)) name += ".pdf";
            string path = Path.Combine(folder, name);
            if (!File.Exists(path) || new FileInfo(path).Length < 1024)
            {
                Host.ShowToast("USER MANUAL", "Downloading the manual…", "", "", "info", remember: false);
                using var http = new System.Net.Http.HttpClient { Timeout = TimeSpan.FromMinutes(2) };
                http.DefaultRequestHeaders.UserAgent.ParseAdd("Mozilla/5.0 (Windows NT 10.0; Win64; x64) SquareDeck");
                byte[] bytes = await http.GetByteArrayAsync(url);
                if (bytes.Length < 5 || bytes[0] != (byte)'%' || bytes[1] != (byte)'P' || bytes[2] != (byte)'D' || bytes[3] != (byte)'F')
                    throw new InvalidDataException("That link didn't give a PDF.");
                await File.WriteAllBytesAsync(path + ".part", bytes);
                File.Move(path + ".part", path, true);
            }
            if (_closed) return;
            Host.Push(new ManualScreen(_store.Name, path));
        }
        catch (Exception ex)
        {
            Host.ShowToast("USER MANUAL", "The manual couldn't be opened", ex.Message, "", "info", remember: false);
        }
        finally
        {
            _openingPdf = false;
            ShowLoading(false);
        }
    }

    private void Leave()
    {
        if (_closed) return;
        UiSound.Back();
        Host.Pop(this);
    }

    private async Task<string> Run(string script)
    {
        if (!_ready || _closed) return "";
        try
        {
            var json = await _web.ExecuteScriptAsync(script);
            return json.StartsWith('"') ? JsonSerializer.Deserialize<string>(json) ?? "" : json;
        }
        catch (Exception) { return ""; }
    }

    private Task<string> Sd(string call) =>
        Run("(function(){" + BrowserScreen.HelperScript + "; return window.__sd ? window.__sd." + call + " : '';})()");

    private bool PointerActive => DateTime.UtcNow - _pointerMovedAt < TimeSpan.FromSeconds(4);

    public override bool OnAction(NavAction action)
    {
        if (action == NavAction.View) { Leave(); return true; }
        if (!_ready) { if (action == NavAction.Back) { Leave(); return true; } return false; }
        if (action is NavAction.Up or NavAction.Down or NavAction.Left or NavAction.Right or NavAction.Accept && !_web.IsKeyboardFocusWithin) _web.Focus();
        switch (action)
        {
            case NavAction.Up: _ = Sd("move('up')"); _pointerMovedAt = DateTime.MinValue; return true;
            case NavAction.Down: _ = Sd("move('down')"); _pointerMovedAt = DateTime.MinValue; return true;
            case NavAction.Left: _ = Sd("move('left')"); _pointerMovedAt = DateTime.MinValue; return true;
            case NavAction.Right: _ = Sd("move('right')"); _pointerMovedAt = DateTime.MinValue; return true;
            case NavAction.Accept:
                if (PointerActive) MouseClick(); else _ = ClickAsync();
                return true;
            case NavAction.X: _ = TypeAsync(null); return true;
            case NavAction.LT: _ = Sd("scroll(-innerHeight*0.8)"); return true;
            case NavAction.RT: _ = Sd("scroll(innerHeight*0.8)"); return true;
            case NavAction.LB: if (_web.CanGoBack) _web.GoBack(); return true;
            case NavAction.RB: if (_web.CanGoForward) _web.GoForward(); return true;
            case NavAction.Y: _ = MenuAsync(); return true;
            case NavAction.Back:
                if (_web.CanGoBack) _web.GoBack(); else Leave();
                return true;
        }
        return false;
    }

    private async Task ClickAsync()
    {
        var result = await Sd("click()");
        if (result.StartsWith("text:", StringComparison.Ordinal)) await TypeAsync(result[5..]);
    }

    /// <summary>Types into the box that's highlighted: Windows' touch keyboard, or SquareDeck's own.</summary>
    private async Task TypeAsync(string? current)
    {
        if (TouchKeyboard.UseWindows)
        {
            _web.Focus();
            await TouchKeyboard.ShowAsync();
            return;
        }
        var typed = await Host.PromptAsync("Type here", null, current ?? "", "Enter");
        if (typed == null) return;
        await Sd("type(" + JsonSerializer.Serialize(typed) + ")");
    }

    private void OnDownloadEnded(StoreDownloads.Item item)
    {
        Dispatcher.BeginInvoke(() =>
        {
            ShowDownloads();
            if (item.State == StoreDownloads.Done && _store.Wallpapers && IsWallpaperVideo(item.Path))
                _ = WallpaperReadyAsync(item.Path, live: true);
            else if (item.State == StoreDownloads.Done && _store.Pictures && IsWallpaperPicture(item.Path))
                _ = WallpaperReadyAsync(item.Path, live: false);
            else if (item.State == StoreDownloads.Done && _store.Pictures && item.Path.EndsWith(".zip", StringComparison.OrdinalIgnoreCase))
                _ = PackReadyAsync(item.Path); // 10.6.3: a pack of wallpapers
            else if (item.State == StoreDownloads.Done && _store.Music && IsMusicFile(item.Path))
                _ = MusicReadyAsync(item.Path);
            else if (item.State == StoreDownloads.Done)
                Host.ShowToast(_store.Name.ToUpperInvariant(), item.Name + " downloaded", "Y > Downloads to open it in File Explorer", "", "info", remember: false);
            else if (item.State != "Cancelled")
                Host.ShowToast(_store.Name.ToUpperInvariant(), item.Name + " didn't finish", item.State, "", "info", remember: false);
        });
    }

    private bool _askingWallpaper;

    /// <summary>
    /// A wallpaper finished downloading: a live one is already among Moving background's own videos, a still one among
    /// Wallpaper's downloaded pictures. Use it now, or keep browsing for more. Left in the background, a notification
    /// says it was added instead of asking.
    /// </summary>
    private async Task WallpaperReadyAsync(string path, bool live)
    {
        string name = Path.GetFileNameWithoutExtension(path);
        UiSound.Select();
        if (_parked || _closed || _askingWallpaper || !ReferenceEquals(Host.TopScreen, this))
        {
            if (live) Host.ShowToast(_store.Name.ToUpperInvariant(), "Live wallpaper added", name + "  \u00B7  in Settings > Moving background > Your videos", "", "info", remember: false);
            else Host.ShowToast(_store.Name.ToUpperInvariant(), "Wallpaper added", name + "  \u00B7  in Settings > Wallpaper > Downloaded", "", "info", remember: false);
            return;
        }
        _askingWallpaper = true;
        try
        {
            int choice = live
                ? await Host.AskAsync("Live wallpaper downloaded and imported", name + "\nIt's in your live wallpapers now. Apply it, or keep downloading more?", "Apply it now", "Download more", "See my live wallpapers")
                : await Host.AskAsync("Wallpaper downloaded and imported", name + "\nIt's in your wallpapers now. Apply it, or keep downloading more?", "Apply it now", "Download more", "See my wallpapers");
            if (choice == 2) { Host.Pop(this); return; } // back to the picker it was opened from, with the new one in it
            if (choice == 0)
            {
                if (live)
                {
                    Host.UseDynamicBackground(path);
                    Host.ShowToast(_store.Name.ToUpperInvariant(), "Moving background changed", name, "", "info", remember: false);
                }
                else
                {
                    WallpaperScreen.Use(Host, path);
                    Host.ShowToast(_store.Name.ToUpperInvariant(), "Wallpaper changed", name, "", "info", remember: false);
                }
            }
        }
        finally
        {
            _askingWallpaper = false;
            if (!_closed) _web.Focus();
        }
    }

    /// <summary>
    /// A track finished downloading: it's already among the launcher's background music. Play it now, keep downloading,
    /// or go back to Settings. Left in the background, a notification says it was added instead of asking.
    /// </summary>
    private async Task MusicReadyAsync(string path)
    {
        string name = Path.GetFileNameWithoutExtension(path);
        UiSound.Select();
        if (_parked || _closed || _askingWallpaper || !ReferenceEquals(Host.TopScreen, this))
        {
            Host.ShowToast(_store.Name.ToUpperInvariant(), "Music added", name + "  \u00B7  in Settings > Sound and music > Music on the launcher's screens", "", "info", remember: false);
            return;
        }
        _askingWallpaper = true;
        try
        {
            int choice = await Host.AskAsync("Music downloaded and imported", name + "\nIt's in your background music now. Use it, or keep downloading more?", "Use it now", "Download more", "Back to Settings");
            if (choice == 0) UseMusic(path);
            if (choice == 2) Host.Pop(this);
        }
        finally
        {
            _askingWallpaper = false;
            if (!_closed) _web.Focus();
        }
    }

    /// <summary>Makes a downloaded track the launcher's background music.</summary>
    private void UseMusic(string path)
    {
        Host.Settings.MenuMusic = "track:" + Path.GetFileNameWithoutExtension(path);
        Host.Settings.Save();
        Host.RestartMenuMusic();
        Host.ShowToast(_store.Name.ToUpperInvariant(), "Background music changed", Path.GetFileNameWithoutExtension(path) + "  \u00B7  it plays on SquareDeck's own screens", "", "info", remember: false);
    }

    private async Task MenuAsync()
    {
        int active = StoreDownloads.Active(this);
        var options = new List<(string Label, string Glyph, Action Run)>
        {
            ("Close " + _store.Name, "\uE711", Leave),
            (active > 0 ? $"Downloads  \u00B7  {active} in progress" : "Downloads", "\uE896", () => Host.Push(new StoreDownloadsScreen(_store))),
            (_store.Name + " home", "\uE80F", () => _web.CoreWebView2?.Navigate(_store.Url)),
            ("Reload", "\uE72C", () => _web.Reload()),
            ("Open in the web browser", "\uE774", () => { var url = _web.Source?.ToString() ?? _store.Url; Host.Pop(this); Host.Push(BrowserScreen.Open(Host, url)); }),
            ("Open the downloads folder", "\uE838", () => { Directory.CreateDirectory(FolderFor(_store)); Host.Push(new ExplorerScreen(FolderFor(_store))); }),
        };
        int choice = await Host.AskWithIconsAsync(_store.Name, _title.Text.Length > 0 ? _title.Text : null, options.Select(o => (o.Label, o.Glyph)).ToArray());
        if (choice >= 0) options[choice].Run();
    }

    public override bool OnRightStick(double x, double y, bool pressed)
    {
        if (pressed && !_stickWasPressed) MouseClick();
        _stickWasPressed = pressed;
        if (x == 0 && y == 0) { _moveX = _moveY = 0; return true; }
        _moveX += x * Math.Abs(x) * 22;
        _moveY += -y * Math.Abs(y) * 22;
        int dx = (int)_moveX, dy = (int)_moveY;
        _moveX -= dx;
        _moveY -= dy;
        if ((dx != 0 || dy != 0) && GetCursorPos(out var p))
        {
            SetCursorPos(p.X + dx, p.Y + dy);
            _pointerMovedAt = DateTime.UtcNow;
        }
        return true;
    }

    private void MouseClick()
    {
        if (!GetCursorPos(out _)) return;
        mouse_event(0x0002, 0, 0, 0, IntPtr.Zero);
        mouse_event(0x0004, 0, 0, 0, IntPtr.Zero);
        _pointerMovedAt = DateTime.UtcNow;
        UiSound.Select();
    }

    public override void FocusDefault() => _web.Focus();

    [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)]
    private struct NativePoint { public int X, Y; }

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern bool GetCursorPos(out NativePoint point);

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern bool SetCursorPos(int x, int y);

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern void mouse_event(uint flags, int dx, int dy, uint data, IntPtr extra);
}

/// <summary>
/// The store pages' downloads (StoreWebScreen): what's downloading, how far along, and what finished, for the bottom
/// bar and the Downloads page. Kept for as long as SquareDeck runs; files already in the folder are listed too.
/// </summary>
public static class StoreDownloads
{
    public const string Downloading = "Downloading", Paused = "Paused", Done = "Downloaded";

    public sealed class Item
    {
        public required StoreWebScreen Owner;
        public required StoreWebScreen.KeyStore Store;
        public required CoreWebView2DownloadOperation Operation;
        public required string Path;
        public string Name => System.IO.Path.GetFileName(Path);
        public long Received;
        public long? Total;
        public string State = Downloading;
        public DateTime Started = DateTime.Now;
        public bool IsActive => State is Downloading or Paused;
    }

    public static readonly List<Item> All = new();

    /// <summary>Something changed (progress, finished, cancelled): the Downloads page redraws.</summary>
    public static event Action? Changed;

    public static int Active(StoreWebScreen owner) => All.Count(d => d.Owner == owner && d.IsActive);

    public static void Track(StoreWebScreen owner, StoreWebScreen.KeyStore store, CoreWebView2DownloadOperation op, string path, Action<Item> ended)
    {
        var item = new Item { Owner = owner, Store = store, Operation = op, Path = path, Total = op.TotalBytesToReceive is ulong t && t > 0 ? (long)t : null };
        All.Add(item);
        op.BytesReceivedChanged += (_, _) =>
        {
            item.Received = op.BytesReceived;
            if (op.TotalBytesToReceive is ulong total && total > 0) item.Total = (long)total;
            Changed?.Invoke();
        };
        op.StateChanged += (_, _) =>
        {
            switch (op.State)
            {
                case CoreWebView2DownloadState.InProgress: item.State = op.CanResume && op.InterruptReason != CoreWebView2DownloadInterruptReason.None ? Paused : Downloading; break;
                case CoreWebView2DownloadState.Completed: item.State = Done; item.Received = item.Total ?? item.Received; ended(item); break;
                case CoreWebView2DownloadState.Interrupted:
                    item.State = op.InterruptReason == CoreWebView2DownloadInterruptReason.UserCanceled ? "Cancelled" : "Stopped (" + op.InterruptReason + ")";
                    ended(item);
                    break;
            }
            Changed?.Invoke();
        };
        Changed?.Invoke();
    }

    public static void Pause(Item d) { try { d.Operation.Pause(); d.State = Paused; } catch (Exception) { } Changed?.Invoke(); }
    public static void Resume(Item d) { try { d.Operation.Resume(); d.State = Downloading; } catch (Exception) { } Changed?.Invoke(); }
    public static void Cancel(Item d) { try { d.Operation.Cancel(); } catch (Exception) { } }

    /// <summary>"file.zip", or "file (2).zip" when that's taken.</summary>
    public static string FreeName(string folder, string name)
    {
        if (string.IsNullOrWhiteSpace(name)) name = "download";
        string path = System.IO.Path.Combine(folder, name);
        string stem = System.IO.Path.GetFileNameWithoutExtension(name), ext = System.IO.Path.GetExtension(name);
        for (int i = 2; File.Exists(path) || All.Any(d => d.IsActive && string.Equals(d.Path, path, StringComparison.OrdinalIgnoreCase)); i++)
            path = System.IO.Path.Combine(folder, $"{stem} ({i}){ext}");
        return path;
    }

    public static string Size(long bytes) => bytes switch
    {
        >= 1L << 30 => $"{bytes / (double)(1L << 30):0.0} GB",
        >= 1L << 20 => $"{bytes / (double)(1L << 20):0.0} MB",
        >= 1L << 10 => $"{bytes / 1024.0:0} KB",
        _ => $"{bytes} B",
    };
}

/// <summary>
/// A store's downloads (StoreWebScreen > Y > Downloads): this session's, with progress, pause, resume and cancel,
/// then the files already in its folder. Opening a finished one shows it in SquareDeck's File Explorer.
/// </summary>
public sealed class StoreDownloadsScreen : ListScreen
{
    private readonly StoreWebScreen.KeyStore _store;
    private readonly System.Windows.Threading.DispatcherTimer _redraw = new() { Interval = TimeSpan.FromMilliseconds(700) };
    private bool _dirty;

    public StoreDownloadsScreen(StoreWebScreen.KeyStore store) : base(store.Name + " downloads")
    {
        _store = store;
        _redraw.Tick += (_, _) => { if (_dirty) { _dirty = false; Rebuild(); } };
    }

    private void OnChanged() => _dirty = true;

    public override void OnShown()
    {
        StoreDownloads.Changed -= OnChanged;
        StoreDownloads.Changed += OnChanged;
        _redraw.Start();
        base.OnShown();
    }

    public override void OnClosed()
    {
        StoreDownloads.Changed -= OnChanged;
        _redraw.Stop();
        base.OnClosed();
    }

    protected override void Build()
    {
        string folder = StoreWebScreen.FolderFor(_store);
        AddRow("Open the downloads folder", null, "\uE838", click: () => { Directory.CreateDirectory(folder); Host.Push(new ExplorerScreen(folder)); },
            subtitle: folder);

        var session = StoreDownloads.All.Where(d => d.Store == _store).Reverse().ToList();
        if (session.Count > 0)
        {
            AddHeader("This time");
            foreach (var d in session)
            {
                var item = d;
                string value = item.State switch
                {
                    StoreDownloads.Downloading => item.Total is long t && t > 0 ? $"{100.0 * item.Received / t:0}%" : StoreDownloads.Size(item.Received),
                    StoreDownloads.Done => "Downloaded",
                    _ => item.State,
                };
                string sub = item.Total is long total && total > 0 ? $"{StoreDownloads.Size(item.Received)} of {StoreDownloads.Size(total)}" : StoreDownloads.Size(item.Received);
                AddRow(item.Name, value, item.State == StoreDownloads.Done ? "\uE73E" : "\uE896", click: () => _ = ChooseAsync(item), subtitle: sub);
            }
        }

        var shown = session.Select(d => d.Path).ToHashSet(StringComparer.OrdinalIgnoreCase);
        List<FileInfo> files = new();
        try { if (Directory.Exists(folder)) files = new DirectoryInfo(folder).GetFiles().Where(f => !shown.Contains(f.FullName)).OrderByDescending(f => f.LastWriteTime).Take(60).ToList(); }
        catch (Exception) { }
        if (files.Count > 0)
        {
            AddHeader("In the folder");
            foreach (var f in files)
            {
                var file = f;
                AddRow(file.Name, StoreDownloads.Size(file.Length), "\uE8A5", click: () => OpenInExplorer(file.FullName),
                    subtitle: file.LastWriteTime.ToString("g"));
            }
        }
        if (session.Count == 0 && files.Count == 0)
            AddNote("Nothing downloaded yet. Files you download on " + _store.Name + " show up here, and open in SquareDeck's File Explorer.");
    }

    private void OpenInExplorer(string path)
    {
        if (!File.Exists(path)) { Rebuild(); return; }
        Host.Push(new ExplorerScreen(Path.GetDirectoryName(path)) { SelectPath = path });
    }

    private async Task ChooseAsync(StoreDownloads.Item d)
    {
        var options = new List<(string Label, string Glyph, Action Run)>();
        if (d.State == StoreDownloads.Done)
        {
            if (_store.Wallpapers && StoreWebScreen.IsWallpaperVideo(d.Path) && File.Exists(d.Path))
                options.Add(("Use as the moving background", "\uE91B", () => Host.UseDynamicBackground(d.Path)));
            if (_store.Music && StoreWebScreen.IsMusicFile(d.Path) && File.Exists(d.Path))
                options.Add(("Use as the background music", "\uE8D6", () =>
                {
                    Host.Settings.MenuMusic = "track:" + Path.GetFileNameWithoutExtension(d.Path);
                    Host.Settings.Save();
                    Host.RestartMenuMusic();
                }));
            if (_store.Pictures && StoreWebScreen.IsWallpaperPicture(d.Path) && File.Exists(d.Path))
                options.Add(("Use as the wallpaper", "\uE7F9", () => WallpaperScreen.Use(Host, d.Path)));
            options.Add(("Open in File Explorer", "\uE838", () => OpenInExplorer(d.Path)));
            options.Add(("Open", "\uE8A5", () => ProcessUtil.OpenOutside(d.Path)));
        }
        if (d.State == StoreDownloads.Downloading && d.Operation.CanResume) options.Add(("Pause", "\uE769", () => StoreDownloads.Pause(d)));
        if (d.State == StoreDownloads.Paused) options.Add(("Resume", "\uE768", () => StoreDownloads.Resume(d)));
        if (d.IsActive) options.Add(("Cancel the download", "\uE711", () => StoreDownloads.Cancel(d)));
        if (options.Count == 0) { OpenInExplorer(d.Path); return; }
        int choice = await Host.AskWithIconsAsync(d.Name, d.State, options.Select(o => (o.Label, o.Glyph)).ToArray());
        if (choice >= 0) options[choice].Run();
    }
}
