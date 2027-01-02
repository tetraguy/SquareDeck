using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Windows.Media;

namespace SquareDeck;

public enum ItemKind { SteamGame, External, Custom, App, AddTile, LibraryTile, ContinueTile, MoreAppsTile, CollectionTile }

/// <summary>One tile on the home row: a Steam game, an added app, or the "Add app" tile.</summary>
public sealed class Game : INotifyPropertyChanged
{
    private string _name = "";
    private ImageSource? _cover;
    private int? _releaseYear;
    private bool _isFavorite;
    private bool _isRunning;
    private string _updateText = "";
    private bool _usesIcon;
    private Brush? _tileBackground;
    private Uri? _animatedCover;
    private string _subtitle = "";

    public ItemKind Kind { get; init; } = ItemKind.SteamGame;

    /// <summary>Steam app id (0 for apps).</summary>
    public int AppId { get; init; }

    /// <summary>Start-menu application id for an app, or the saved id of a custom game.</summary>
    public string LaunchId { get; init; } = "";

    /// <summary>What a custom or other-store game starts: a program, a link, or a shell:AppsFolder item.</summary>
    public string LaunchPath { get; init; } = "";

    /// <summary>Command-line arguments passed to <see cref="LaunchPath"/>, if any.</summary>
    public string? LaunchArgs { get; init; }

    /// <summary>Store a game from another launcher came from: "Epic", "GOG", "Xbox", "Battle.net", "Steam shortcut".</summary>
    public string Source { get; init; } = "";

    /// <summary>When the item was last played (or installed/added, if never played). Orders the home row.</summary>
    public DateTime RecentAt { get; set; }

    /// <summary>Name as Steam / Windows reports it, before any custom title.</summary>
    public string OriginalName { get; init; } = "";

    public string? InstallDir { get; init; }

    /// <summary>False for a Steam game that is owned but not installed on this PC.</summary>
    public bool IsInstalled { get; init; } = true;
    public DateTime? LastPlayed { get; init; }
    public long SizeOnDisk { get; set; }

    /// <summary>Stable key used for saved per-item settings and cache files.</summary>
    public string Key => Kind switch
    {
        ItemKind.SteamGame => "steam:" + AppId,
        ItemKind.App => "app:" + LaunchId,
        ItemKind.Custom => "custom:" + LaunchId,
        ItemKind.External => "ext:" + Source + ":" + LaunchId,
        ItemKind.LibraryTile => "library",
        ItemKind.ContinueTile => "continue",
        ItemKind.MoreAppsTile => "moreapps",
        ItemKind.CollectionTile => "collection:" + LaunchId,
        _ => "add"
    };

    public bool IsSteam => Kind == ItemKind.SteamGame;
    public bool IsCustom => Kind == ItemKind.Custom;
    public bool IsExternal => Kind == ItemKind.External;
    public bool IsGame => IsSteam || IsCustom || IsExternal;

    /// <summary>
    /// Not installed, and owned on more than one store (Steam, Epic, Xbox): the same game from the other stores, folded
    /// into this one tile so it shows once (9.0.11). Choosing it asks which store to install it from.
    /// </summary>
    public List<Game> OtherStores { get; } = new();

    /// <summary>How many stores the game is on (1 unless others were folded in).</summary>
    public int StoreCount => 1 + OtherStores.Count;

    /// <summary>Where the game comes from, for the library's filter.</summary>
    public string SourceName => IsSteam ? "Steam" : IsRecomp ? "Recomp Zone" : IsRetro ? "Retro Lounge" : IsCustom ? "Custom" : Source;

    /// <summary>A recomp added to Home from Recomp Zone (its id starts with "recomp-").</summary>
    public bool IsRecomp => IsCustom && LaunchId.StartsWith("recomp-", StringComparison.Ordinal);
    /// <summary>A game added to Home from Retro Lounge (its id starts with "retro-"): it starts in its emulator.</summary>
    public bool IsRetro => IsCustom && LaunchId.StartsWith("retro-", StringComparison.Ordinal);
    public bool IsApp => Kind == ItemKind.App;
    public bool IsAddTile => Kind == ItemKind.AddTile;
    public bool IsLibraryTile => Kind == ItemKind.LibraryTile;
    public bool IsMoreAppsTile => Kind == ItemKind.MoreAppsTile;
    /// <summary>One of your collections, in Home's Favorites row while it shows collections (LaunchId is the collection's; "" for "Manage collections").</summary>
    public bool IsCollectionTile => Kind == ItemKind.CollectionTile;
    /// <summary>The symbol of a collection without a picture.</summary>
    public string CollectionIcon { get; init; } = "";

    /// <summary>The wide "Continue playing" tile. It stands in for <see cref="Target"/>.</summary>
    public bool IsContinueTile => Kind == ItemKind.ContinueTile;

    /// <summary>The real game behind a "Continue playing" tile.</summary>
    public Game? Target { get; init; }

    /// <summary>This item, or the game it stands in for.</summary>
    public Game Actual => Target ?? this;

    /// <summary>Second line on the "Continue playing" tile, e.g. "Last played 2 hours ago".</summary>
    /// <summary>The game's logo on the "Continue where you left off" tile (its name is shown until it arrives, or without one).</summary>
    public ImageSource? ContinueLogo
    {
        get => _continueLogo;
        set { _continueLogo = value; Changed(); Changed(nameof(HasContinueLogo)); }
    }
    private ImageSource? _continueLogo;
    public bool HasContinueLogo => _continueLogo != null || _continueHasCapsule;

    /// <summary>The Continue banner shows the game's header capsule, which has its logo in the picture: neither the logo nor the name is drawn over it.</summary>
    public bool ContinueHasCapsule
    {
        get => _continueHasCapsule;
        set { if (_continueHasCapsule == value) return; _continueHasCapsule = value; Changed(); Changed(nameof(HasContinueLogo)); }
    }
    private bool _continueHasCapsule;

    /// <summary>10.6.3: true while the Continue tile's picture is the game's own wide art (its header capsule, or the hero art without one) (false: the cover standing in until it's found).</summary>
    public bool ContinueHasHero { get; set; }
    /// <summary>10.6.3: the hero art is being looked for now.</summary>
    public bool ContinueArtLoading { get; set; }
    /// <summary>10.6.3: the hero art was looked for and there is none (not asked again until the art is restored).</summary>
    public bool ContinueHeroTried { get; set; }

    /// <summary>The "Continue" tile's details line: total play time, achievements, status and the last note.</summary>
    public string ContinueDetail
    {
        get => Services.Loc.T(_continueDetail); // Shown through a binding, so translated here
        set { _continueDetail = value; Changed(); Changed(nameof(HasContinueDetail)); }
    }
    private string _continueDetail = "";
    public bool HasContinueDetail => _continueDetail.Length > 0;

    /// <summary>The "Continue" tile's progress (achievements unlocked, 0–1), or -1 for none.</summary>
    public double ContinueProgress
    {
        get => _continueProgress;
        set { _continueProgress = value; Changed(); Changed(nameof(HasContinueProgress)); Changed(nameof(ContinueProgressWidth)); }
    }
    private double _continueProgress = -1;
    public bool HasContinueProgress => _continueProgress >= 0;
    public double ContinueProgressWidth => Math.Max(6, 220 * Math.Clamp(_continueProgress, 0, 1));

    public string Subtitle
    {
        get => Services.Loc.T(_subtitle);
        set { _subtitle = value; Changed(); }
    }

    /// <summary>The subtitle as it was set (English), for comparing.</summary>
    public string SubtitleRaw => _subtitle;

    /// <summary>Width of the tile on the home row. Must match what MainWindow uses for scrolling.</summary>
    public double TileWidth => IsContinueTile && BannerFirst ? 540 : Wide ? WideWidth : Portrait ? PortraitWidth : IsContinueTile ? 540 : 270;

    /// <summary>10.5.0, Big Picture: "where you left off" stays the wide banner even when the other covers are tall.</summary>
    public static bool BannerFirst { get; set; }

    /// <summary>Home row in wide "header capsule" tiles (460×215 art), instead of square or tall ones.</summary>
    public static bool Wide { get; set; }
    public static double WideWidth { get; set; } = 560;

    private ImageSource? _headerCover;
    /// <summary>The wide header capsule art, for wide home tiles.</summary>
    public ImageSource? HeaderCover
    {
        get => _headerCover;
        set { _headerCover = value; Changed(); Changed(nameof(TileImage)); }
    }
    public bool HeaderTried { get; set; }

    /// <summary>
    /// Width of a poster tile: set by the style so the picture area inside the ring and gap is exactly 2:3. A fixed 180
    /// left it narrower than 2:3, so the sides of the tall art were cut off.
    /// </summary>
    public static double PortraitWidth { get; set; } = 180;

    /// <summary>Styles with tall poster-shaped (2:3) tiles instead of square ones (Waves, Desktop, Stage...).</summary>
    public static bool Portrait { get; set; }

    private ImageSource? _portraitCover;

    /// <summary>Tall (2:3) cover art from SteamGridDB, for the poster-shaped styles. Null until loaded.</summary>
    public ImageSource? PortraitCover
    {
        get => _portraitCover;
        set { _portraitCover = value; Changed(); Changed(nameof(TileImage)); Changed(nameof(ShownPortrait)); }
    }

    private (string Path, int Width)? _parkedCover, _parkedPortrait;

    /// <summary>
    /// Lets go of the cover pictures while a game is being played, remembering their files so they can be read back
    /// afterwards. Pictures that didn't come from a file (app icons) are small and stay.
    /// </summary>
    public void Park()
    {
        if (_cover != null && _parkedCover == null && Services.ImageLoader.OriginOf(_cover) is { } c) { _parkedCover = c; Cover = null; }
        if (_portraitCover != null && _parkedPortrait == null && Services.ImageLoader.OriginOf(_portraitCover) is { } p) { _parkedPortrait = p; PortraitCover = null; }
    }

    public bool Parked => _parkedCover != null || _parkedPortrait != null;

    /// <summary>The file the square cover was read from while it's put away (lean mode), to borrow it without bringing it back.</summary>
    public string? ParkedCoverFile => _parkedCover?.Path;
    /// <summary>The same for the tall cover: all a game has when the library shows tall covers.</summary>
    public string? ParkedPortraitFile => _parkedPortrait?.Path;

    /// <summary>Reads the parked pictures back in (off the interface thread) and puts them back on the tile.</summary>
    /// A picture that can't be read back (its file was replaced or deleted meanwhile) is left empty; the caller then
    /// loads that tile's art the usual way (see MainWindow.RestoreMissingArt).
    public async Task UnparkAsync()
    {
        var cover = _parkedCover;
        var portrait = _parkedPortrait;
        _parkedCover = _parkedPortrait = null;
        try
        {
            if (cover is { } c && _cover == null)
            {
                var image = await Task.Run(() => Services.ImageLoader.FromFile(c.Path, c.Width));
                // A file still busy (the game's own updates, antivirus, Steam writing art) can fail once: try again shortly.
                if (image == null) { await Task.Delay(500); image = await Task.Run(() => Services.ImageLoader.FromFile(c.Path, c.Width)); }
                if (_cover == null && image != null) Cover = image;
            }
            if (portrait is { } p && _portraitCover == null)
            {
                var image = await Task.Run(() => Services.ImageLoader.FromFile(p.Path, p.Width));
                if (image == null) { await Task.Delay(500); image = await Task.Run(() => Services.ImageLoader.FromFile(p.Path, p.Width)); }
                if (_portraitCover == null && image != null) PortraitCover = image;
                else if (image == null) PortraitTried = false; // looked for again
            }
        }
        catch (Exception)
        {
            // Not read back: leave it for MainWindow.RestoreMissingArt to load the usual way.
        }
    }

    /// <summary>True once the tall cover has been looked for (found or not), so it isn't asked for again.</summary>
    public bool PortraitTried { get; set; }

    /// <summary>The picture on the tile: the tall cover in poster styles (when there is one), otherwise the square one.</summary>
    public ImageSource? TileImage
    {
        get
        {
            // 10.6.3: the "Continue where you left off" banner always shows its own picture (the game's wide hero art),
            // never the tall or header cover the row's other tiles use (Big Picture showed the tall one, zoomed in).
            var image = IsContinueTile && ShowContinueFace ? Cover
                : Wide && _headerCover != null ? _headerCover : Portrait && _portraitCover != null ? _portraitCover : Cover;
            return CoverEffect != null && image != null ? CoverEffect(image, () => Changed(nameof(TileImage))) : image;
        }
    }

    /// <summary>Experimental "Cover art effect": changes how Home covers are drawn (null for none).</summary>
    public static Func<ImageSource, Action, ImageSource>? CoverEffect;

    /// <summary>The wide "Continue where you left off" face (not in poster styles: the tile is too narrow for it).</summary>
    public bool ShowContinueFace => IsContinueTile && (BannerFirst || (!Portrait && !Wide));

    /// <summary>The style changed between square and poster tiles.</summary>
    public void RefreshShape()
    {
        Changed(nameof(TileWidth));
        Changed(nameof(TileImage));
        Changed(nameof(ShowContinueFace));
    }

    /// <summary>Tiles that open a page instead of starting something.</summary>
    /// <remarks>A collection with a picture is drawn like a game's cover, so it only counts while it has none: see <see cref="OpensPage"/>.</remarks>
    public bool IsActionTile => IsAddTile || IsLibraryTile || IsMoreAppsTile || (IsCollectionTile && _cover == null);

    /// <summary>Opens something of SquareDeck's: no details, options or play button.</summary>
    public bool OpensPage => IsActionTile || IsCollectionTile;

    /// <summary>Icon drawn on an action tile.</summary>
    public string TileGlyph => IsAddTile ? "\uE710" : IsLibraryTile ? "\uE8F1" : IsMoreAppsTile ? "\uE712" : IsCollectionTile ? CollectionIcon : "";

    public string Name
    {
        get => _name;
        set { _name = value; Services.Loc.Protect(value); Changed(); Changed(nameof(TitleName)); } // Game names stay as they are
    }

    private ImageSource? _titleLogo;

    /// <summary>
    /// 9.0.35: the game's logo, shown in place of its name over the highlighted tile with Settings > Themes > "Game logos
    /// instead of names" on. Null shows the name.
    /// </summary>
    public ImageSource? TitleLogo
    {
        get => _titleLogo;
        set { if (ReferenceEquals(_titleLogo, value)) return; _titleLogo = value; Changed(); Changed(nameof(TitleName)); }
    }

    /// <summary>The name over the highlighted tile: empty while the logo stands in for it.</summary>
    /// <remarks>A collection's tile has its name on it, so it isn't repeated over the tile.</remarks>
    public string TitleName => _titleLogo != null || IsCollectionTile ? "" : _name;

    /// <summary>Square cover art. Null until loaded (or if none exists).</summary>
    private ImageSource? _dust;

    /// <summary>Experimental "Dusty tiles": dust over the cover of a game not played for months (null for none).</summary>
    public ImageSource? DustImage
    {
        get => _dust;
        set { if (!ReferenceEquals(_dust, value)) { _dust = value; Changed(); } }
    }

    public ImageSource? Cover
    {
        get => _cover;
        set { _cover = value; Changed(); Changed(nameof(TileImage)); Changed(nameof(ShownCover)); if (IsCollectionTile) Changed(nameof(IsActionTile)); }
    }

    /// <summary>The square cover as the game library shows it: with the "Cover art effect", when that's on.</summary>
    public ImageSource? ShownCover => CoverEffect != null && _cover != null ? CoverEffect(_cover, () => Changed(nameof(ShownCover))) : _cover;

    /// <summary>The tall cover, the same way.</summary>
    public ImageSource? ShownPortrait => CoverEffect != null && _portraitCover != null ? CoverEffect(_portraitCover, () => Changed(nameof(ShownPortrait))) : _portraitCover;

    public int? ReleaseYear
    {
        get => _releaseYear;
        set { _releaseYear = value; Changed(); Changed(nameof(InfoLine)); }
    }

    /// <summary>On the user's Steam wishlist (not owned).</summary>
    public bool OnWishlist { get; init; }

    /// <summary>Store price for a wishlist game, e.g. "$19.99" or "Free".</summary>
    public string Price { get; set; } = "";
    public int DiscountPercent { get; set; }

    public bool IsFavorite
    {
        get => _isFavorite;
        set { _isFavorite = value; Changed(); }
    }

    public bool IsRunning
    {
        get => _isRunning;
        set { if (_isRunning == value) return; _isRunning = value; Changed(); }
    }

    /// <summary>9.4.3: suspended in Quick Resume (a SUSPENDED badge on its tile; A resumes it).</summary>
    public bool IsSuspended
    {
        get => _isSuspended;
        set { if (_isSuspended == value) return; _isSuspended = value; Changed(); }
    }
    private bool _isSuspended;

    /// <summary>True for an app showing its own icon: drawn centered on a gradient instead of filling the tile.</summary>
    public bool UsesIcon
    {
        get => _usesIcon;
        set { if (_usesIcon == value) return; _usesIcon = value; Changed(); }
    }

    /// <summary>
    /// The icon is artwork from SteamGridDB, so it fills the whole tile like a cover. Icons taken from a
    /// program or app are small and stay centered on their color wash.
    /// </summary>
    public bool IconFills
    {
        get => _iconFills;
        set { if (_iconFills == value) return; _iconFills = value; Changed(); }
    }
    private bool _iconFills;

    /// <summary>
    /// The app's icon only exists at a small size (32–64 px), so it's drawn smaller rather than blown up and blurry.
    /// </summary>
    public bool IconIsSmall
    {
        get => _iconIsSmall;
        set { if (_iconIsSmall == value) return; _iconIsSmall = value; Changed(); }
    }
    private bool _iconIsSmall;

    /// <summary>Gradient behind an app icon, built from the icon's own colors.</summary>
    public Brush? TileBackground
    {
        get => _tileBackground;
        set { _tileBackground = value; Changed(); }
    }

    /// <summary>Animated cover (a short looping video file), set only while the tile is highlighted.</summary>
    public Uri? AnimatedCover
    {
        get => _animatedCover;
        set
        {
            if (_animatedCover == value) return;
            _animatedCover = value;
            Changed();
            Changed(nameof(HasAnimatedCover));
        }
    }

    public bool HasAnimatedCover => _animatedCover != null;

    /// <summary>The update text as it was set (English), for comparing.</summary>
    public string UpdateTextRaw => _updateText;

    /// <summary>"Update queued" / "Updating 40%" for Steam games; empty when up to date.</summary>
    public string UpdateText
    {
        get => Services.Loc.T(_updateText);
        set
        {
            if (_updateText == value) return;
            _updateText = value;
            Changed();
            Changed(nameof(HasUpdate));
            Changed(nameof(InfoLine));
        }
    }

    public bool HasUpdate => _updateText.Length > 0;

    public string InfoLine
    {
        get
        {
            if (IsAddTile) return "Add an installed app, or get one from the Microsoft Store";
            if (Target != null) return Target.InfoLine;
            if (IsLibraryTile) return "All installed games, with filters and categories";
            if (IsMoreAppsTile) return "Every app you have added";
            if (IsCollectionTile) return LaunchId.Length == 0 ? "Make, change and arrange your collections" : Subtitle;
            if (IsApp) return "App";
            if (IsRecomp) return "Recomp Zone";
            if (IsRetro) return "Retro Lounge";
            if (IsCustom) return "Custom game";
            if (!IsInstalled) return "Not installed";
            if (IsExternal) return Source;
            // The release year, last played date and size on disk used to follow here; taken off Home for now (8.5.15).
            // An update waiting is still shown.
            return HasUpdate ? UpdateText : "";
        }
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    private void Changed([CallerMemberName] string? prop = null) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(prop));
}
