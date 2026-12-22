using System;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Threading.Tasks;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using TrayTrigger.Models;
using TrayTrigger.Services;

namespace TrayTrigger.ViewModels;

public partial class GameDetailsViewModel : ViewModelBase
{
    public event Action? RequestClose;

    /// <summary>Shown as the side panel (Fullscreen mode, and the Showcase view), not the dialog: its size isn't remembered.</summary>
    public bool ShownAsPanel { get; set; }

    /// <summary>The side panel opens already in place, with no slide: it follows LT/RT from the game before or after.</summary>
    public bool OpenInPlace { get; set; }

    /// <summary>The side panel's width in the Desktop window: the one remembered going in, the one dragged to coming out.</summary>
    public double? PanelWidth { get; set; }

    /// <summary>LT/RT closed the side panel to show the game before (-1) or after (1) it; 0 when it closed any other way.</summary>
    public int StepRequested { get; set; }

    /// <summary>Whether there is a game before (-1) or after (1) this one for LT/RT to go to; set by the Library.</summary>
    public Func<int, bool>? CanStep { get; set; }

    private readonly SteamMetadataService _steamMetadataService;
    private readonly SteamSearchService _steamSearchService;
    private readonly Action<GameEntry>? _launchAction;
    private readonly Action<GameEntry>? _deleteAction;
    private readonly Action<GameEntry>? _closeGameAction;
    private readonly Action<GameEntry>? _forceCloseAction;

    private readonly RawgService _rawgService = new();
    private readonly string? _rawgApiKey;
    private readonly double _minConfidenceForRawg;
    private readonly Action<GameEntry>? _saveGame;
    /// <summary>Settings › "Automatically categorize games from store genres" - applies to a
    /// RAWG genre exactly as it does to Steam's, only while the game is still Uncategorized.</summary>
    private readonly bool _autoCategorize;
    /// <summary>The library's SteamGridDB-by-name poster fetch: (game, preferred title, replace
    /// existing). Null in tests / when the library isn't wired.</summary>
    private readonly Func<GameEntry, string?, bool, Task>? _fetchPosterByName;

    private SteamAppDetails? _details;
    private RawgGameDetails? _rawgDetails;
    private MetadataSource _activeSource;
    private bool _rawgAttempted;
    private bool _isRawgLoading;
    private RawgLookupStatus _rawgStatus = RawgLookupStatus.Found;
    private bool _isLoading = true;
    private string? _errorMessage;
    private bool _isShowingRecommendedReqs;

    /// <summary>True while the RAWG source is the active view (see <see cref="MetadataSource"/>).</summary>
    public bool IsRawgActive => _activeSource == MetadataSource.Rawg;

    /// <summary>The toggle only appears when a RAWG key is configured - without one there is no
    /// second source to switch to.</summary>
    public bool CanToggleSource => !string.IsNullOrWhiteSpace(_rawgApiKey);

    public bool IsSteamActive => _activeSource == MetadataSource.Steam;

    /// <summary>"Data from RAWG" attribution link - shown (per RAWG's terms) whenever RAWG data is
    /// on screen. Targets the game's rawg.io page.</summary>
    public bool ShowRawgAttribution => IsRawgActive && _rawgDetails != null;
    public string RawgUrl => !string.IsNullOrWhiteSpace(_rawgDetails?.RawgPageUrl) ? _rawgDetails!.RawgPageUrl : "https://rawg.io";

    /// <summary>"Change Match" is offered for whichever source is showing (matched or not) once
    /// its fetch is done - a wrong pick is visible right there, so the fix lives right there. The
    /// Steam side needs nothing configured; the RAWG side needs the key.</summary>
    public bool CanChangeMatch => IsRawgActive ? (CanToggleSource && !IsRawgLoading) : !IsLoading;
    public string ChangeMatchToolTip => IsRawgActive
        ? "Search RAWG and pick the right entry for this game"
        : (string.IsNullOrWhiteSpace(Game.SteamAppId) ? "" : $"Matched to Steam App ID {Game.SteamAppId}. ")
          + "Search the Steam store and pick the right listing for this game";

    /// <summary>True while the RAWG lookup for this game is in flight (RAWG side only).</summary>
    public bool IsRawgLoading
    {
        get => _isRawgLoading;
        private set
        {
            if (_isRawgLoading != value)
            {
                _isRawgLoading = value;
                OnPropertyChanged();
                OnPropertyChanged(nameof(ShowLoading));
                OnPropertyChanged(nameof(CanChangeMatch));
            }
        }
    }

    /// <summary>Whichever source is active, is its fetch still running?</summary>
    public bool ShowLoading => IsRawgActive ? IsRawgLoading : IsLoading;
    public string LoadingMessage => IsRawgActive
        ? "Fetching game info from RAWG..."
        : "Fetching latest game details, specs & news from Steam...";

    /// <summary>A neutral, source-aware explanation for an empty RAWG side (no match, bad key,
    /// network), shown instead of the red Steam error banner. Null while loading or when data is
    /// showing.</summary>
    public string? RawgStatusMessage
    {
        get
        {
            if (!IsRawgActive || IsRawgLoading || _rawgDetails != null || !_rawgAttempted)
                return null;

            return _rawgStatus switch
            {
                RawgLookupStatus.Unauthorized => "RAWG rejected the API key. Check the key in Settings › Library & Art.",
                RawgLookupStatus.Failed => "Couldn't reach RAWG. Check your internet connection and try again.",
                _ => $"RAWG has no entry matching \"{RawgSearchName}\". Use Change Match to search RAWG yourself, or switch back to Steam.",
            };
        }
    }
    public bool HasRawgStatus => !string.IsNullOrWhiteSpace(RawgStatusMessage);

    public GameEntry Game { get; }
    /// <summary>The best-known title to search RAWG with: Steam's official name once Steam has
    /// resolved (it beats a folder-derived library name), else the library name. Keeps the two
    /// sources describing the same game after a Steam rematch.</summary>
    private string RawgSearchName => !string.IsNullOrWhiteSpace(_details?.Name) ? _details!.Name : Game.Name;

    // The header shows the game's name as the Library, the Showcase and Fullscreen mode show it: the player's own, not the
    // store's spelling (trademark signs and all). A name saved in Settings shows at once.
    public string GameTitle => Game.Name;

    public string PlaytimeDisplay => string.IsNullOrWhiteSpace(Game.PlaytimeDisplay) ? "0 min played" : Game.PlaytimeDisplay;
    public string LastPlayedDisplay => Game.LastPlayedDisplay;
    public string Category => Game.Category;
    public bool HasHotkey => !string.IsNullOrWhiteSpace(Game.Hotkey);
    public string? Hotkey => Game.Hotkey;

    public bool IsFavorite
    {
        get => Game.IsFavorite;
        set
        {
            if (Game.IsFavorite != value)
            {
                Game.IsFavorite = value;
                OnPropertyChanged();
                OnPropertyChanged(nameof(FavoriteButtonLabel));
            }
        }
    }

    /// <summary>The star button's accessible name, worded like the card menu's item.</summary>
    public string FavoriteButtonLabel => IsFavorite ? "Remove from Favorites" : "Add to Favorites";

    public ICommand ToggleFavoriteCommand { get; }

    public SteamAppDetails? Details
    {
        get => _details;
        internal set
        {
            if (_details != value)
            {
                _details = value;
                InvalidateCoverImageCache();
                OnPropertyChanged();
                OnPropertyChanged(nameof(GameTitle));
                OnPropertyChanged(nameof(HasDetails));
                OnPropertyChanged(nameof(Developers));
                OnPropertyChanged(nameof(Publishers));
                OnPropertyChanged(nameof(ReleaseDate));
                OnPropertyChanged(nameof(ShortDescription));
                OnPropertyChanged(nameof(DisplayCoverImage));
                OnPropertyChanged(nameof(AmbientImage));
                OnPropertyChanged(nameof(MetacriticScore));
                OnPropertyChanged(nameof(HasMetacritic));
                OnPropertyChanged(nameof(ReviewSummary));
                OnPropertyChanged(nameof(HasReviewSummary));
                OnPropertyChanged(nameof(HeroRatingChip));
                OnPropertyChanged(nameof(HasHeroRatingChip));
                NotifyRatingAndTags();
                OnPropertyChanged(nameof(DeveloperLabel));
                OnPropertyChanged(nameof(ShowPublisherRow));
                OnPropertyChanged(nameof(VisibleNews));
                OnPropertyChanged(nameof(WebsiteUrl));
                OnPropertyChanged(nameof(HasWebsite));
                OnPropertyChanged(nameof(ShowLinks));
                OnPropertyChanged(nameof(HasSteamDbPage));
                OnPropertyChanged(nameof(PlayModes));
                OnPropertyChanged(nameof(TagList));
                OnPropertyChanged(nameof(HasPlayModes));
                NotifyRatingAndTags();
                OnPropertyChanged(nameof(GenresDisplay));
                OnPropertyChanged(nameof(HasRequirements));
                NotifyRequirementsChanged();
                OnPropertyChanged(nameof(HasNews));
                OnPropertyChanged(nameof(NewsItems));
                OnPropertyChanged(nameof(StoreUrl));
                OnPropertyChanged(nameof(HasStoreUrl));
                OnPropertyChanged(nameof(ShowSteamStoreButton));
                OnPropertyChanged(nameof(LastUpdatedCaption));
                OnPropertyChanged(nameof(ShowFreshness));
                OnMediaDetailsChanged();
                // Steam may only have linked the game now: a banner looked for by name is looked for by id.
                if (value != null && _heroImage == null) LoadHeroAsync().LogFailures("GameDetails");
            }
        }
    }

    // ------------------------------------------------------------------ freshness

    /// <summary>How long a cached entry is trusted before the window re-fetches it behind the
    /// cached copy (Settings › Library &amp; Art › Refresh game info).</summary>
    private readonly MetadataRefreshInterval _refreshInterval;

    /// <summary>Set by "Refresh now" so the next Steam / RAWG load bypasses the cache and the
    /// freshness rule.</summary>
    private bool _forceSteamRefresh;
    private bool _forceRawgRefresh;

    /// <summary>Number of background re-fetches in flight while data is already on screen (the
    /// big loading state is only for an empty window). Drives the "Updating..." caption.</summary>
    private int _refreshingCount;
    public bool IsRefreshingNow => _refreshingCount > 0;

    private void BeginRefreshing()
    {
        _refreshingCount++;
        OnPropertyChanged(nameof(IsRefreshingNow));
        OnPropertyChanged(nameof(LastUpdatedCaption));
    }

    private void EndRefreshing()
    {
        _refreshingCount = Math.Max(0, _refreshingCount - 1);
        OnPropertyChanged(nameof(IsRefreshingNow));
        OnPropertyChanged(nameof(LastUpdatedCaption));
    }

    /// <summary>"Updated 3 hours ago" for the active source, or "Updating..." while a re-fetch
    /// is running behind the cached copy. Empty for an entry with no timestamp.</summary>
    public string LastUpdatedCaption
    {
        get
        {
            if (IsRefreshingNow)
                return "Updating...";
            var fetched = IsRawgActive ? (_rawgDetails?.FetchedUtc ?? default) : (_details?.FetchedUtc ?? default);
            return MetadataFreshness.Describe(fetched);
        }
    }

    /// <summary>The "Updated ... · Refresh" cluster is only meaningful once the active source has data.</summary>
    public bool ShowFreshness => HasDetails;

    public string RefreshNowToolTip => IsRawgActive
        ? "Fetch this game's info from RAWG again now"
        : "Fetch the latest details, reviews and news from Steam now";

    /// <summary>
    /// "Refresh now": re-fetches the active source regardless of the interval. Only the source
    /// on screen, so refreshing Steam news never triggers a RAWG name search (with its
    /// id/category/poster side effects) for a game the user hasn't looked at on RAWG.
    /// </summary>
    private async Task RefreshNowAsync()
    {
        if (IsRefreshingNow)
            return;

        if (IsRawgActive)
        {
            _forceRawgRefresh = true;
            _rawgAttempted = false;
            await EnsureRawgLoadedAsync();
        }
        else
        {
            _forceSteamRefresh = true;
            await LoadDetailsAsync();
        }
    }

    public bool IsLoading
    {
        get => _isLoading;
        internal set
        {
            if (_isLoading != value)
            {
                _isLoading = value;
                OnPropertyChanged();
                OnPropertyChanged(nameof(ShowLoading));
                OnPropertyChanged(nameof(CanChangeMatch));
                NotifyMediaState();
            }
        }
    }

    public string? ErrorMessage
    {
        get => _errorMessage;
        internal set
        {
            if (_errorMessage != value)
            {
                _errorMessage = value;
                OnPropertyChanged();
                OnPropertyChanged(nameof(HasError));
                NotifyMediaState();
            }
        }
    }

    // The Steam error banner only applies while Steam is the source on screen.
    public bool HasError => !IsRawgActive && !string.IsNullOrWhiteSpace(_errorMessage);
    public bool HasDetails => IsRawgActive ? _rawgDetails != null : (_details != null && !string.IsNullOrWhiteSpace(_details.Name));

    // Developer/Publisher/Release/Genres/Metacritic read from whichever source is active. Empty
    // fields collapse in the view (no more "Unknown Developer" / "TBA" placeholders).
    public string Developers => IsRawgActive ? (_rawgDetails?.Developer ?? string.Empty) : (_details?.Developers ?? string.Empty);
    public bool HasDevelopers => !string.IsNullOrWhiteSpace(Developers);
    public string Publishers => IsRawgActive ? (_rawgDetails?.Publisher ?? string.Empty) : (_details?.Publishers ?? string.Empty);
    public bool HasPublishers => !string.IsNullOrWhiteSpace(Publishers);
    public string ReleaseDate => IsRawgActive ? RawgService.FormatReleaseDate(_rawgDetails?.ReleaseDate) : (_details?.ReleaseDate ?? string.Empty);
    public bool HasReleaseDate => !string.IsNullOrWhiteSpace(ReleaseDate);

    private string _installDrive = "";
    /// <summary>"E: · NVMe SSD": the drive the game is installed on and its type. Empty until read,
    /// and for a game with no local folder.</summary>
    public string InstallDrive
    {
        get => _installDrive;
        private set
        {
            if (SetProperty(ref _installDrive, value))
            {
                OnPropertyChanged(nameof(HasInstallDrive));
                NotifyDiskRow();
            }
        }
    }
    public bool HasInstallDrive => InstallDrive.Length > 0;

    /// <summary>Reads the drive off the UI thread: the drive types come from WMI the first time.</summary>
    public async Task LoadInstallDriveAsync()
    {
        try
        {
            var game = Game;
            InstallDrive = await Task.Run(() => SystemInfoService.GameDriveDisplay(game)) ?? "";
        }
        catch (Exception ex)
        {
            LoggingService.Verbose("GameDetails", $"Couldn't read the install drive of '{Game.Name}': {ex.Message}");
        }
    }
    public string ShortDescription
    {
        get
        {
            string? text = IsRawgActive ? _rawgDetails?.Description : _details?.ShortDescription;
            return string.IsNullOrWhiteSpace(text) ? "No synopsis available for this title." : text;
        }
    }

    private bool _coverImageCached;
    private ImageSource? _cachedCoverImage;

    // DisplayCoverImage used to decode from disk (or start a fresh remote download) on every
    // read, and WPF reads bound properties often; cache the result and only recompute when the
    // underlying data actually changes (Details setter / the explicit sync-back in
    // LoadDetailsAsync both call this).
    private void InvalidateCoverImageCache()
    {
        _coverImageCached = false;
        _cachedCoverImage = null;
    }

    public ImageSource? DisplayCoverImage
    {
        get
        {
            if (_coverImageCached)
            {
                return _cachedCoverImage;
            }

            string? localPath = null;
            if (!string.IsNullOrWhiteSpace(_details?.CoverImagePath) && File.Exists(_details.CoverImagePath))
                localPath = _details.CoverImagePath;
            else if (!string.IsNullOrWhiteSpace(Game.CoverImagePath) && File.Exists(Game.CoverImagePath))
                localPath = Game.CoverImagePath;

            ImageSource? result = null;

            if (localPath != null)
            {
                result = IconExtractorService.LoadBitmapSafely(localPath, decodePixelWidth: 340);
            }
            else if (!string.IsNullOrWhiteSpace(_rawgDetails?.BackgroundImageUrl))
            {
                // No poster at all: RAWG's screenshot beats the bare icon tile (Stretch=Uniform
                // letterboxes it in the portrait frame). Never persisted as the game's cover.
                result = LoadRemoteImage(_rawgDetails!.BackgroundImageUrl);
            }
            else if (!string.IsNullOrWhiteSpace(Game.IconPath) && File.Exists(Game.IconPath))
            {
                result = IconExtractorService.LoadBitmapSafely(Game.IconPath, decodePixelWidth: 340);
            }
            else if (!string.IsNullOrWhiteSpace(_details?.HeaderImageUrl))
            {
                result = LoadRemoteImage(_details.HeaderImageUrl);
            }

            _cachedCoverImage = result;
            _coverImageCached = true;
            return result;
        }
    }

    public int? MetacriticScore => IsRawgActive ? _rawgDetails?.Metacritic : _details?.MetacriticScore;
    public bool HasMetacritic => MetacriticScore is > 0;

    // RAWG-only badge: the community rating (0-5) covers the many titles with no Metacritic score. The ESRB
    // rating, from either source, is the Details card's Rating row (GameDetailsViewModel.Overview.cs).
    public string RawgRatingDisplay => _rawgDetails?.Rating is double r && r > 0
        ? (_rawgDetails.RatingsCount > 0
            ? $"{r:0.0} / 5  ({_rawgDetails.RatingsCount:N0} ratings)"
            : $"{r:0.0} / 5")
        : string.Empty;
    public bool HasRawgRating => IsRawgActive && !string.IsNullOrWhiteSpace(RawgRatingDisplay);

    // Steam's own review summary and (further down) news/patch notes have no RAWG equivalent, so
    // they hide while RAWG is the active source.
    public string? ReviewSummary => _details?.ReviewSummary;
    public bool HasReviewSummary => !IsRawgActive && !string.IsNullOrWhiteSpace(_details?.ReviewSummary);

    // Play-mode chips: Steam's categories, or RAWG's tags mapped to the same wording.
    public System.Collections.Generic.List<string> PlayModes => IsRawgActive ? (_rawgDetails?.PlayModes ?? new()) : (_details?.PlayModes ?? new());
    public bool HasPlayModes => PlayModes.Count > 0;

    /// <summary>"Anti-cheat: X" tag, from what the game's last launch saw. Null when nothing was seen;
    /// detection can miss, so the page never says a game has none.</summary>
    public string? AntiCheatTag => string.IsNullOrWhiteSpace(Game.DetectedAntiCheat) ? null : $"Anti-cheat: {Game.DetectedAntiCheat}";

    /// <summary>The tag row: the play modes, then "HDR available" when Steam lists it, then the anti-cheat tag when
    /// there is one - the two about how the game runs on this PC, side by side, wherever Steam put HDR in its list.</summary>
    public System.Collections.Generic.List<string> TagList => BuildTagList(PlayModes, AntiCheatTag);

    internal static System.Collections.Generic.List<string> BuildTagList(System.Collections.Generic.IEnumerable<string> playModes, string? antiCheatTag)
    {
        static bool IsHdr(string tag) => string.Equals(tag, SteamMetadataService.HdrAvailableTag, StringComparison.OrdinalIgnoreCase);
        var tags = playModes.Where(t => !IsHdr(t)).ToList();
        tags.AddRange(playModes.Where(IsHdr).Take(1));
        if (antiCheatTag != null) tags.Add(antiCheatTag);
        return tags;
    }

    /// <summary>"Open the RAWG Page" - the RAWG counterpart of the Steam store links, shown while
    /// RAWG is the active source. Targets the game's own rawg.io page (the same as the
    /// attribution link), so it always lands on the page the data came from rather than on
    /// whichever storefront RAWG happens to list first.</summary>
    public bool HasRawgPage => ShowRawgAttribution;

    /// <summary>The Steam Store button follows the source switch, the way every other field in
    /// the header does, so the action row never carries two store buttons and never wraps.</summary>
    public bool ShowSteamStoreButton => HasStoreUrl && !IsRawgActive;

    /// <summary>The blurred hero backdrop. RAWG's screenshot gives real game atmosphere for a
    /// title with only an icon tile; otherwise the poster itself is blurred as before.</summary>
    public ImageSource? AmbientImage
    {
        get
        {
            if (IsRawgActive && !string.IsNullOrWhiteSpace(_rawgDetails?.BackgroundImageUrl))
            {
                // Kept per URL: this is re-read on every source toggle and refresh notification,
                // and each LoadRemoteImage is a new BitmapImage that rebinds the backdrop and can
                // start another download of the same screenshot.
                string url = _rawgDetails!.BackgroundImageUrl!;
                if (!string.Equals(_ambientImageUrl, url, StringComparison.Ordinal))
                {
                    _ambientImageUrl = url;
                    _ambientImage = LoadRemoteImage(url);
                }
                return _ambientImage ?? DisplayCoverImage;
            }
            return DisplayCoverImage;
        }
    }

    private string? _ambientImageUrl;
    private ImageSource? _ambientImage;

    private static ImageSource? LoadRemoteImage(string url)
    {
        try
        {
            var bmp = new BitmapImage();
            bmp.BeginInit();
            bmp.UriSource = new Uri(url, UriKind.Absolute);
            bmp.CacheOption = BitmapCacheOption.OnLoad;
            bmp.EndInit();
            // Remote sources load asynchronously; Freeze() would throw mid-download and this is
            // only ever bound on the UI thread.
            return bmp;
        }
        catch (Exception ex)
        {
            LoggingService.Swallowed("GameDetails", ex, "loading a remote image");
            return null;
        }
    }

    public string GenresDisplay
    {
        get
        {
            var genres = IsRawgActive ? _rawgDetails?.Genres : _details?.Genres;
            return genres != null && genres.Count > 0 ? string.Join(" • ", genres) : Game.Category;
        }
    }

    // PC requirements are a Steam-only field; hidden while RAWG is active.
    public bool HasRequirements => !IsRawgActive && (!string.IsNullOrWhiteSpace(_details?.PcRequirementsMin) || !string.IsNullOrWhiteSpace(_details?.PcRequirementsRec));

    public bool IsShowingRecommendedReqs
    {
        get => _isShowingRecommendedReqs;
        set
        {
            if (_isShowingRecommendedReqs != value)
            {
                _isShowingRecommendedReqs = value;
                NotifyRequirementsChanged();
            }
        }
    }

    public string CurrentRequirementsText
    {
        get
        {
            if (IsShowingRecommendedReqs)
            {
                return !string.IsNullOrWhiteSpace(_details?.PcRequirementsRec) 
                    ? _details.PcRequirementsRec 
                    : "Recommended specifications not specified by developer.";
            }
            return !string.IsNullOrWhiteSpace(_details?.PcRequirementsMin) 
                ? _details.PcRequirementsMin 
                : "Minimum specifications not specified by developer.";
        }
    }

    public System.Collections.Generic.List<SteamNewsItem> NewsItems => _details?.NewsItems ?? new();
    public bool HasNews => !IsRawgActive && NewsItems.Count > 0;

    public string StoreUrl => _details?.StoreUrl ?? (!string.IsNullOrWhiteSpace(Game.SteamAppId) ? $"https://store.steampowered.com/app/{Game.SteamAppId}" : string.Empty);

    /// <summary>True when there is a Steam listing to open. The button itself is gated by
    /// <see cref="ShowSteamStoreButton"/>, which also hides it while RAWG is showing, so the
    /// many GOG/EA/Epic/Ubisoft/local games with no Steam listing never show it at all.</summary>
    public bool HasStoreUrl => !string.IsNullOrWhiteSpace(StoreUrl);

    /// <summary>Steam's news hub for this app: every announcement and patch note, not just the latest 3.</summary>
    public string NewsHubUrl => !string.IsNullOrWhiteSpace(Game.SteamAppId) ? $"https://store.steampowered.com/news/app/{Game.SteamAppId}" : string.Empty;
    public bool HasNewsHub => !string.IsNullOrWhiteSpace(NewsHubUrl);

    /// <summary>The game's PCGamingWiki page (Steam App ID when it has one, otherwise a search
    /// for its name). Not tied to the Steam | RAWG switch: it is where to look for the PC fixes,
    /// whichever source is showing.</summary>
    public string? PcGamingWikiUrl => PcGamingWikiLink.For(Game.SteamAppId, Game.Name);
    public bool HasPcGamingWikiPage => PcGamingWikiUrl is not null;

    public ICommand OpenPcGamingWikiCommand { get; }

    /// <summary>An itch.io game's page on itch.io, from the receipt the itch app keeps (itch has no page address
    /// built from the game's id alone).</summary>
    public bool HasItchPage => Game.IsItchGame && Uri.TryCreate(Game.ItchUrl, UriKind.Absolute, out var uri) && uri.Scheme == Uri.UriSchemeHttps;

    public ICommand OpenItchPageCommand { get; }

    public ICommand LaunchGameCommand { get; }
    /// <summary>Play Without Changes, from the ... menu: the game starts once with none of its settings applied.</summary>
    public ICommand LaunchWithoutChangesCommand { get; }
    private readonly Action<GameEntry>? _launchWithoutChangesAction;
    public ICommand EditGameCommand { get; }
    public ICommand RemoveGameCommand { get; }

    /// <summary>
    /// A session is being tracked for this game (the card's PLAYING badge) as the dialog opens.
    /// Shows Close Game and Force Close beside Launch Game, the same two actions as the card's
    /// right-click menu (UX-14h, open since the 1.3.7 review as GD-4).
    /// </summary>
    public bool IsPlaying { get; }
    public ICommand CloseGameCommand { get; }
    public ICommand ForceCloseCommand { get; }
    public ICommand OpenStorePageCommand { get; }

    /// <summary>"Open in Steam" and so on: the launcher's own page for the game, where it keeps Verify, Repair and
    /// Uninstall (see <see cref="LauncherPages"/>). Null, which hides the item, for a game with no launcher or one
    /// whose launcher isn't installed. Read when the page opens.</summary>
    public string? OpenInLauncherLabel { get; private set; }
    public bool HasOpenInLauncher => OpenInLauncherLabel != null;
    public ICommand OpenInLauncherCommand { get; }

    /// <summary>Steam's own check of the game's files; Steam is the one launcher with a link for it.</summary>
    public bool CanVerifyFiles => Game.IsSteamGame && UrlProtocolHelper.IsValidSteamAppId(Game.SteamAppId);
    public ICommand VerifyFilesCommand { get; }

    /// <summary>The game's exe in Explorer, as the library card's Open File Location.</summary>
    public bool CanOpenFileLocation => GameFolder.CanOpen(Game);
    public ICommand OpenFileLocationCommand { get; }
    public ICommand OpenNewsUrlCommand { get; }
    public ICommand OpenNewsHubCommand { get; }
    public ICommand ShowMinReqsCommand { get; }
    public ICommand ShowRecReqsCommand { get; }
    public ICommand OpenRawgPageCommand { get; private set; } = null!;
    public ICommand RefreshNowCommand { get; private set; } = null!;
    /// <summary>The two halves of the Steam | RAWG segmented switch above the synopsis.</summary>
    public ICommand SelectSteamSourceCommand { get; private set; } = null!;
    public ICommand SelectRawgSourceCommand { get; private set; } = null!;
    /// <summary>Opens the title-search picker for the active source so a wrong or missing match
    /// can be chosen by hand.</summary>
    public ICommand ChangeMatchCommand { get; private set; } = null!;

    private readonly string? _steamGridDbApiKey;
    private readonly double _minConfidence;

    public GameDetailsViewModel(
        GameEntry game, 
        SteamMetadataService steamMetadataService,
        SteamSearchService steamSearchService,
        Action<GameEntry>? launchAction = null,
        Action<GameEntry>? deleteAction = null,
        string? steamGridDbApiKey = null,
        double minConfidence = SteamSearchService.DefaultMinConfidence,
        string? rawgApiKey = null,
        Action<GameEntry>? saveGame = null,
        bool autoCategorize = false,
        Func<GameEntry, string?, bool, Task>? fetchPosterByName = null,
        MetadataRefreshInterval refreshInterval = MetadataRefreshInterval.Every3Days,
        bool isPlaying = false,
        Action<GameEntry>? closeGameAction = null,
        Action<GameEntry>? forceCloseAction = null,
        GameEditHost? editHost = null,
        HeroArtService? heroArt = null,
        ActivityService? activity = null,
        Action? openActivityAction = null,
        Action<GameEntry>? launchWithoutChangesAction = null,
        Action? openPlayStatsAction = null,
        Action? openPcChecksAction = null)
    {
        _openPcChecksAction = openPcChecksAction;
        _openPlayStatsAction = openPlayStatsAction;
        _launchWithoutChangesAction = launchWithoutChangesAction;
        _activity = activity;
        _openActivityAction = openActivityAction;
        _editHost = editHost;
        _heroArt = heroArt;
        IsPlaying = isPlaying;
        _closeGameAction = closeGameAction;
        _forceCloseAction = forceCloseAction;
        _autoCategorize = autoCategorize;
        _refreshInterval = refreshInterval;
        _fetchPosterByName = fetchPosterByName;
        Game = game ?? throw new ArgumentNullException(nameof(game));
        _steamMetadataService = steamMetadataService ?? throw new ArgumentNullException(nameof(steamMetadataService));
        _steamSearchService = steamSearchService ?? throw new ArgumentNullException(nameof(steamSearchService));
        _launchAction = launchAction;
        _deleteAction = deleteAction;
        _steamGridDbApiKey = steamGridDbApiKey;
        _minConfidence = minConfidence;
        _minConfidenceForRawg = minConfidence;
        _rawgApiKey = rawgApiKey;
        _saveGame = saveGame;
        _activeSource = ResolveInitialSource();

        // If cached details are available, show them immediately so the dialog opens instantly
        if (!string.IsNullOrWhiteSpace(Game.SteamAppId) && SteamMetadataService.TryGetCached(Game.SteamAppId, out var cached))
        {
            _details = cached;
            _isLoading = false;
        }

        SelectSteamSourceCommand = new RelayCommand(() => SetSource(MetadataSource.Steam), () => CanToggleSource);
        SelectRawgSourceCommand = new RelayCommand(() => SetSource(MetadataSource.Rawg), () => CanToggleSource);
        ChangeMatchCommand = new RelayCommand(ChangeMatch, () => CanChangeMatch);
        OpenRawgPageCommand = new RelayCommand(() => ExecuteOpenUrl(RawgUrl));
        RefreshNowCommand = new AsyncRelayCommand(RefreshNowAsync, () => !IsRefreshingNow);
        ToggleFavoriteCommand = new RelayCommand(() => IsFavorite = !IsFavorite);
        LaunchGameCommand = new RelayCommand(ExecuteLaunch);
        LaunchWithoutChangesCommand = new RelayCommand(ExecuteLaunchWithoutChanges, () => _launchWithoutChangesAction != null);
        EditGameCommand = new RelayCommand(() => ShowSettings(), () => CanEdit);
        SelectTabCommand = new RelayCommand(p => { if (p is GameDetailsTab tab) SelectedTab = tab; else if (p is string name && Enum.TryParse(name, out GameDetailsTab parsed)) SelectedTab = parsed; });
        RemoveGameCommand = new RelayCommand(ExecuteRemove);
        CloseGameCommand = new RelayCommand(() => { if (!CanLeave()) return; RequestClose?.Invoke(); _closeGameAction?.Invoke(Game); }, () => IsPlaying);
        ForceCloseCommand = new RelayCommand(() => { if (!CanLeave()) return; RequestClose?.Invoke(); _forceCloseAction?.Invoke(Game); }, () => IsPlaying);
        OpenStorePageCommand = new RelayCommand(ExecuteOpenStorePage, () => !string.IsNullOrWhiteSpace(StoreUrl));
        OpenInLauncherLabel = LauncherPages.OpenLabel(Game);
        OpenInLauncherCommand = new RelayCommand(() => LauncherPages.Open(Game));
        VerifyFilesCommand = new RelayCommand(() => SteamScannerService.VerifyGameFiles(Game.SteamAppId!), () => CanVerifyFiles);
        OpenFileLocationCommand = new RelayCommand(() => GameFolder.Open(Game, "GameDetails"));
        OpenPcGamingWikiCommand = new RelayCommand(() => ExecuteOpenUrl(PcGamingWikiUrl), () => HasPcGamingWikiPage);
        OpenItchPageCommand = new RelayCommand(() => ExecuteOpenUrl(Game.ItchUrl), () => HasItchPage);
        OpenNewsUrlCommand = new RelayCommand(p => ExecuteOpenUrl(p as string));
        OpenNewsHubCommand = new RelayCommand(() => ExecuteOpenUrl(NewsHubUrl), () => HasNewsHub);
        ShowMinReqsCommand = new RelayCommand(() => IsShowingRecommendedReqs = false);
        ShowRecReqsCommand = new RelayCommand(() => IsShowingRecommendedReqs = true);

        // Paint from the cache (above), then re-fetch behind it only when the entry is older
        // than the configured refresh interval (or missing).
        LoadDetailsAsync().LogFailures("GameDetails");

        LoadHeroAsync().LogFailures("GameDetails");

        // When RAWG is the active source on open (a non-Steam game preferring it), fetch it too.
        if (IsRawgActive)
        {
            EnsureRawgLoadedAsync().LogFailures("GameDetails");
        }
    }

    /// <summary>The details source to show on open: the user's explicit per-game choice when set,
    /// otherwise automatic - RAWG for a game with no Steam App ID (when a RAWG key exists), Steam
    /// otherwise.</summary>
    private MetadataSource ResolveInitialSource()
        => ResolveSource(Game.PreferredMetadataSource, hasSteamAppId: !string.IsNullOrWhiteSpace(Game.SteamAppId),
                         rawgAvailable: !string.IsNullOrWhiteSpace(_rawgApiKey));

    /// <summary>Pure source-resolution rule (unit-tested): an explicit preference wins, except
    /// RAWG without a key falls back to Steam; Auto picks RAWG only for a game with no Steam App
    /// ID when a key exists.</summary>
    internal static MetadataSource ResolveSource(MetadataSource preferred, bool hasSteamAppId, bool rawgAvailable)
    {
        return preferred switch
        {
            MetadataSource.Steam => MetadataSource.Steam,
            MetadataSource.Rawg => rawgAvailable ? MetadataSource.Rawg : MetadataSource.Steam,
            _ => rawgAvailable && !hasSteamAppId ? MetadataSource.Rawg : MetadataSource.Steam,
        };
    }

    /// <summary>Switches the text source and remembers the explicit choice on the game so the
    /// window reopens to the same side. A no-op when already on that side.</summary>
    private void SetSource(MetadataSource source)
    {
        if (source == MetadataSource.Auto || _activeSource == source)
            return;

        _activeSource = source;
        if (Game.PreferredMetadataSource != source)
        {
            Game.PreferredMetadataSource = source;
            _saveGame?.Invoke(Game);
        }

        if (IsRawgActive)
        {
            EnsureRawgLoadedAsync().LogFailures("GameDetails");
        }

        RaiseSourceDependentChanged();
    }

    /// <summary>Routes "Change Match" to the picker for whichever source is on screen.</summary>
    private void ChangeMatch()
    {
        if (IsRawgActive)
            ChangeRawgMatch();
        else
            ChangeSteamMatch();
    }

    /// <summary>
    /// Lets the user pick the RAWG entry by hand from a live search (pre-filled with the game's
    /// name). Applies the pick immediately: remembers the id, drops the automatic guard for it,
    /// and reloads the RAWG side.
    /// </summary>
    private void ChangeRawgMatch()
    {
        if (string.IsNullOrWhiteSpace(_rawgApiKey))
            return;

        string key = _rawgApiKey;
        var hit = DialogHost.Current.PickMatch(
            "Change RAWG Match",
            $"Pick the RAWG entry for “{Game.Name}”. The choice is remembered for this game.",
            Game.Name,
            Game.RawgId > 0 ? Game.RawgId.ToString() : null,
            async (query, ct) =>
            {
                var (status, hits) = await _rawgService.SearchAsync(query, key, ct);
                string? empty = status switch
                {
                    RawgLookupStatus.Unauthorized => "RAWG rejected the API key. Check it in Settings › Library & Art.",
                    RawgLookupStatus.Failed => "Couldn't reach RAWG. Check your internet connection and try again.",
                    _ => null,
                };
                return new MatchPickerResult(
                    hits.Select(h => new MatchPickerHit(h.Id.ToString(), h.Name, h.Subtitle)).ToList(), empty);
            },
            attributionLabel: "Data from RAWG",
            attributionUrl: "https://rawg.io");

        if (hit == null || !int.TryParse(hit.Id, out int rawgId))
            return;

        Game.RawgId = rawgId;
        _saveGame?.Invoke(Game);
        LoggingService.Info("GameDetails", $"'{Game.Name}' manually matched to RAWG id {rawgId} ('{hit.Name}').");

        _rawgDetails = null;
        _rawgAttempted = false;
        _rawgManualPick = true;
        RaiseSourceDependentChanged();
        EnsureRawgLoadedAsync().LogFailures("GameDetails");
    }

    /// <summary>
    /// The Steam counterpart: a live Steam store search, pre-filled with the game's name. The
    /// pick becomes the game's Steam App ID - the same effect as "Fetch by ID" in Edit Game, so
    /// title/genre enrichment and poster art follow it (the wrong match's poster is replaced).
    /// Launch routing is untouched: a local exe stays a local exe.
    /// </summary>
    private void ChangeSteamMatch()
    {
        var hit = DialogHost.Current.PickMatch(
            "Change Steam Match",
            $"Pick the Steam store listing for “{Game.Name}”. Its details and poster art will be used for this game.",
            Game.Name,
            string.IsNullOrWhiteSpace(Game.SteamAppId) ? null : Game.SteamAppId,
            async (query, ct) =>
            {
                var matches = await _steamSearchService.SearchGamesAsync(query, ct);
                return new MatchPickerResult(
                    matches.Select(m => new MatchPickerHit(m.AppId, m.Name, $"App ID {m.AppId}")).ToList(),
                    null);
            });

        if (hit == null || string.IsNullOrWhiteSpace(hit.Id))
            return;

        string appId = hit.Id;
        if (appId == Game.SteamAppId)
            return;

        LoggingService.Info("GameDetails", $"'{Game.Name}' manually matched to Steam App ID {appId} ('{hit.Name}').");

        // A previously cached (possibly wrong) result for this id must not be served back.
        SteamMetadataService.InvalidateCache(appId);
        Game.SteamAppId = appId;
        // The banner behind the name is the old listing's until it is looked for again under the new App ID.
        LoadHeroAsync(replace: true).LogFailures("GameDetails");

        // The Steam listing is the game's identity, so the RAWG side must describe the same
        // game: drop the old RAWG match and let it re-resolve from the new Steam title.
        Game.RawgId = 0;
        _rawgDetails = null;
        _rawgAttempted = false;
        _saveGame?.Invoke(Game);

        Details = null;
        _replaceCoverOnNextLoad = true;
        _resyncRawgAfterSteamLoad = true;
        LoadDetailsAsync().LogFailures("GameDetails");
    }

    /// <summary>Set by a Steam rematch: once the new Steam title is known, re-resolve RAWG from
    /// it (if RAWG is enabled) so a later switch to RAWG shows the same game.</summary>
    private bool _resyncRawgAfterSteamLoad;

    /// <summary>Set by a RAWG rematch and consumed when its details arrive: re-resolve Steam from
    /// RAWG's title and replace (not just fill) the poster.</summary>
    private bool _rawgManualPick;

    /// <summary>
    /// Searches Steam for RAWG's title and, on a decisive hit (the same bar the automatic
    /// auto-link uses) that differs from the current App ID, adopts it: new details, new poster.
    /// Returns true when the Steam side changed.
    /// </summary>
    private async Task<bool> TryResyncSteamFromRawgAsync(string rawgTitle)
    {
        if (string.IsNullOrWhiteSpace(rawgTitle))
            return false;

        try
        {
            var match = await _steamSearchService.FindBestMatchAsync(rawgTitle, _minConfidence);
            if (match == null || string.IsNullOrWhiteSpace(match.AppId) || match.SimilarityScore < Math.Max(0.85, _minConfidence))
            {
                LoggingService.Verbose("GameDetails", $"No decisive Steam listing for RAWG title '{rawgTitle}' - Steam side left as is.");
                return false;
            }
            if (match.AppId == Game.SteamAppId)
                return false;

            LoggingService.Info("GameDetails", $"'{Game.Name}' Steam side re-linked to App ID {match.AppId} ('{match.Name}') from RAWG title '{rawgTitle}' (similarity {match.SimilarityScore:F2}).");
            SteamMetadataService.InvalidateCache(match.AppId);
            Game.SteamAppId = match.AppId;
            _saveGame?.Invoke(Game);
            LoadHeroAsync(replace: true).LogFailures("GameDetails");

            Details = null;
            _replaceCoverOnNextLoad = true;
            await LoadDetailsAsync();
            return true;
        }
        catch (Exception ex)
        {
            LoggingService.Warn("GameDetails", $"Steam resync from RAWG title '{rawgTitle}' failed: {ex.Message}");
            return false;
        }
    }

    /// <summary>Set by a manual Steam rematch so the next load replaces the poster instead of
    /// keeping whatever the wrong match downloaded.</summary>
    private bool _replaceCoverOnNextLoad;

    /// <summary>Bumped by every <see cref="LoadDetailsAsync"/>, so a load that a newer one (a
    /// rematch, Refresh) overtook while it waited on Steam can tell, and discard its answer.</summary>
    private int _steamLoadVersion;

    /// <summary>
    /// Loads RAWG metadata for this game once (by remembered id, else by name with the same
    /// similarity guard the Steam title match uses). A no-op without a key. The resolved RAWG id
    /// is persisted so reopening the window skips the search.
    /// </summary>
    private async Task EnsureRawgLoadedAsync()
    {
        if (_rawgAttempted || string.IsNullOrWhiteSpace(_rawgApiKey))
            return;

        _rawgAttempted = true;
        bool force = _forceRawgRefresh;
        _forceRawgRefresh = false;

        // Paint from the disk cache first, the way the Steam side does from its constructor.
        // Fresh enough: done. Stale: re-fetch behind the cached copy, keeping it on any failure.
        bool revalidating = false;
        if (!force && Game.RawgId > 0 && RawgService.TryGetCached(Game.RawgId, out var cachedRawg))
        {
            _rawgDetails = cachedRawg;
            _rawgStatus = RawgLookupStatus.Found;
            RaiseSourceDependentChanged();
            if (!MetadataFreshness.IsStale(cachedRawg.FetchedUtc, _refreshInterval))
                return;
            revalidating = true;
        }
        else if (force && _rawgDetails != null)
        {
            revalidating = true;
        }

        if (revalidating)
            BeginRefreshing();
        else
            IsRawgLoading = true;
        try
        {
            RawgLookupResult result;
            if (Game.RawgId > 0)
            {
                result = await _rawgService.GetByIdAsync(Game.RawgId, _rawgApiKey, forceRefresh: force || revalidating);
                if (result.Status == RawgLookupStatus.NoMatch)
                {
                    // The remembered id is gone from RAWG - forget it and fall through to a
                    // fresh name search.
                    Game.RawgId = 0;
                    result = await _rawgService.LookUpByNameAsync(RawgSearchName, _rawgApiKey, _minConfidenceForRawg);
                }
            }
            else
            {
                result = await _rawgService.LookUpByNameAsync(RawgSearchName, _rawgApiKey, _minConfidenceForRawg);
            }

            if (revalidating && result.Details == null)
            {
                // Offline / bad key / quota: the cached copy stays on screen, silently.
                LoggingService.Verbose("GameDetails", $"RAWG re-fetch for '{Game.Name}' returned {result.Status}; keeping the cached entry.");
                return;
            }

            _rawgStatus = result.Status;
            _rawgDetails = result.Details;

            if (result.Details is { } found)
            {
                bool changed = false;
                if (Game.RawgId != found.RawgId)
                {
                    Game.RawgId = found.RawgId;
                    changed = true;
                }

                // RAWG's genre fills the category the same way Steam's does - only while the
                // game is still Uncategorized (or on a platform placeholder), never overriding
                // a category the user or Steam already set.
                if (_autoCategorize && LibraryConstants.IsEnrichableCategory(Game) && !string.IsNullOrWhiteSpace(found.PrimaryGenre))
                {
                    Game.Category = found.PrimaryGenre;
                    changed = true;
                    OnPropertyChanged(nameof(Category));
                }

                if (changed)
                    _saveGame?.Invoke(Game);

                // The screenshot may now be the ambient backdrop / crisp fallback.
                InvalidateCoverImageCache();

                bool manualPick = _rawgManualPick;
                _rawgManualPick = false;

                // A hand-picked RAWG entry is a statement of which game this is, so the Steam
                // side re-resolves from RAWG's title - the mirror of a Steam rematch dropping
                // the RAWG match. Only a decisive Steam hit is applied.
                bool steamChanged = manualPick && await TryResyncSteamFromRawgAsync(found.Name);

                // Poster: Steam's own art wins when Steam matched; otherwise SteamGridDB by
                // RAWG's canonical title - replacing the old poster after a manual pick, only
                // filling a missing one after an automatic match.
                if (!steamChanged && string.IsNullOrWhiteSpace(Game.SteamAppId) && _fetchPosterByName != null)
                {
                    string? before = Game.CoverImagePath;
                    await _fetchPosterByName(Game, found.Name, manualPick);
                    if (Game.CoverImagePath != before)
                    {
                        _saveGame?.Invoke(Game);
                        InvalidateCoverImageCache();
                    }
                }
            }
        }
        catch (Exception ex)
        {
            LoggingService.Warn("GameDetails", $"RAWG load failed for '{Game.Name}': {ex.Message}");
            if (!revalidating)
                _rawgStatus = RawgLookupStatus.Failed;
        }
        finally
        {
            if (revalidating)
                EndRefreshing();
            else
                IsRawgLoading = false;
            RaiseSourceDependentChanged();
        }
    }

    /// <summary>Re-raises every property whose value depends on the active source (after a toggle
    /// or once RAWG data arrives).</summary>
    private void RaiseSourceDependentChanged()
    {
        foreach (var name in new[]
        {
            nameof(IsRawgActive), nameof(IsSteamActive),
            nameof(ShowRawgAttribution), nameof(RawgUrl),
            nameof(CanChangeMatch), nameof(ChangeMatchToolTip),
            nameof(ShowLoading), nameof(LoadingMessage), nameof(RawgStatusMessage), nameof(HasRawgStatus),
            nameof(HasDetails), nameof(GameTitle),
            nameof(Developers), nameof(HasDevelopers), nameof(Publishers), nameof(HasPublishers),
            nameof(ReleaseDate), nameof(HasReleaseDate), nameof(ShortDescription), nameof(GenresDisplay),
            nameof(MetacriticScore), nameof(HasMetacritic), nameof(RawgRatingDisplay), nameof(HasRawgRating),
            nameof(ReviewSummary), nameof(HasReviewSummary),
            nameof(PlayModes), nameof(HasPlayModes), nameof(TagList), nameof(TagChips), nameof(FeaturesLine), nameof(HasFeatures),
            nameof(HasRawgPage), nameof(ShowSteamStoreButton),
            nameof(LastUpdatedCaption), nameof(ShowFreshness), nameof(RefreshNowToolTip),
            nameof(DisplayCoverImage), nameof(AmbientImage), nameof(Category),
            nameof(HasRequirements), nameof(HasNews), nameof(NewsItems), nameof(VisibleNews),
            nameof(DeveloperLabel), nameof(ShowPublisherRow), nameof(HeroRatingChip), nameof(HasHeroRatingChip),
            nameof(WebsiteUrl), nameof(HasWebsite), nameof(ShowLinks), nameof(HasSteamDbPage),
            nameof(ErrorMessage), nameof(HasError),
        })
        {
            OnPropertyChanged(name);
        }
        NotifyRequirementsChanged();
        NotifyRatingAndTags();
    }

    public async Task LoadDetailsAsync()
    {
        int loadVersion = ++_steamLoadVersion;
        if (_details == null)
        {
            IsLoading = true;
        }
        ErrorMessage = null;

        try
        {
            string? targetAppId = Game.SteamAppId;

            // If game doesn't have an AppId yet, search Steam by name
            if (string.IsNullOrWhiteSpace(targetAppId))
            {
                var match = await _steamSearchService.FindBestMatchAsync(Game.Name, _minConfidence);
                if (loadVersion != _steamLoadVersion)
                    return;
                if (match != null && !string.IsNullOrWhiteSpace(match.AppId))
                {
                    targetAppId = match.AppId;

                    // Only persist the match onto the game entry when it clears the same
                    // "decisive" bar used elsewhere (GameNameExtractor); below that, use it
                    // to show details this once without silently binding a possibly-wrong
                    // AppId. See M-22.
                    if (match.SimilarityScore >= Math.Max(0.85, _minConfidence))
                    {
                        Game.SteamAppId = targetAppId;
                        LoggingService.Info("GameDetails", $"Auto-linked '{Game.Name}' to Steam App ID {targetAppId} (similarity {match.SimilarityScore:F2}).");
                    }
                    else
                    {
                        LoggingService.Verbose("GameDetails", $"Steam match for '{Game.Name}' (App ID {targetAppId}, similarity {match.SimilarityScore:F2}) below decisive threshold - showing details without persisting the link.");
                    }
                }
            }

            if (string.IsNullOrWhiteSpace(targetAppId))
            {
                // Set whichever side is showing: HasError hides it while RAWG is on screen, and switching to Steam then
                // shows it, rather than a blank Steam side.
                if (_details == null)
                {
                    ErrorMessage = CanToggleSource
                        ? "This game has no Steam store entry. Select RAWG above to show its info, or set its Steam App ID on the Settings tab."
                        : "This game has no Steam store entry. Enable RAWG in Settings › Library & Art to show info for non-Steam games, or set its Steam App ID on the Settings tab.";
                }
                IsLoading = false;
                return;
            }

            // Cached and still inside the refresh interval: nothing to fetch. "Refresh now"
            // and the rematch paths clear the cache or set the force flag to get past this.
            bool force = _forceSteamRefresh;
            _forceSteamRefresh = false;
            if (_details != null && !force && !MetadataFreshness.IsStale(_details.FetchedUtc, _refreshInterval) && !MetadataFreshness.IsOutdated(_details, _refreshInterval))
            {
                if (_resyncRawgAfterSteamLoad)
                {
                    _resyncRawgAfterSteamLoad = false;
                    if (CanToggleSource)
                        EnsureRawgLoadedAsync().LogFailures("GameDetails");
                }
                return;
            }

            // A stale entry on screen is re-fetched behind it (forceRefresh bypasses the
            // service cache); with nothing on screen the service serves its cache if it has one.
            bool revalidating = _details != null;
            if (revalidating)
            {
                BeginRefreshing();
                BeginSteamRevalidation();
            }
            bool noStoreData = false;
            SteamAppDetails? loaded;
            try
            {
                loaded = await _steamMetadataService.GetAppDetailsAsync(targetAppId, _steamGridDbApiKey, forceRefresh: force || revalidating, onNoStoreData: _ => noStoreData = true);
            }
            finally
            {
                if (revalidating)
                {
                    EndRefreshing();
                    EndSteamRevalidation();
                }
            }
            // A rematch or Refresh started a newer load while this one waited on Steam: that App
            // ID is the game's now, so this older answer must not replace it or use its flags.
            if (loadVersion != _steamLoadVersion)
                return;
            if (loaded != null)
            {
                Details = loaded;

                // A below-threshold name match is shown this once without being linked (see
                // above), so its poster and genre must not be written onto the game either.
                bool linked = string.Equals(Game.SteamAppId, targetAppId, StringComparison.OrdinalIgnoreCase);

                // Sync cover image back to game if missing or updated - or unconditionally after
                // a manual Steam rematch, where the old poster belongs to the wrong game.
                bool replaceCover = _replaceCoverOnNextLoad;
                _replaceCoverOnNextLoad = false;
                if (linked && !string.IsNullOrWhiteSpace(loaded.CoverImagePath) &&
                    (replaceCover || string.IsNullOrWhiteSpace(Game.CoverImagePath) || !File.Exists(Game.CoverImagePath)))
                {
                    Game.CoverImagePath = loaded.CoverImagePath;
                    // Found for the game, not chosen by the player.
                    Game.HasCustomPoster = false;
                    InvalidateCoverImageCache();
                    OnPropertyChanged(nameof(DisplayCoverImage));
                }

                // Auto-categorize under the same setting and rule as the library's enrichment pass.
                if (linked && _autoCategorize && LibraryConstants.IsEnrichableCategory(Game) &&
                    !string.IsNullOrWhiteSpace(loaded.PrimaryGenre))
                {
                    Game.Category = loaded.PrimaryGenre;
                }

                ErrorMessage = null;

                if (_resyncRawgAfterSteamLoad)
                {
                    _resyncRawgAfterSteamLoad = false;
                    if (CanToggleSource)
                        EnsureRawgLoadedAsync().LogFailures("GameDetails");
                }
                else if (_autoCategorize && CanToggleSource && LibraryConstants.IsEnrichableCategory(Game))
                {
                    // Steam listed no genre: let RAWG's fill the category in the background,
                    // the same as the library's enrichment pass does.
                    EnsureRawgLoadedAsync().LogFailures("GameDetails");
                }
            }
            else if (_details == null)
            {
                // No Steam store page for this App ID. RAWG can still categorise it.
                if (_activeSource == MetadataSource.Steam && _autoCategorize && CanToggleSource && LibraryConstants.IsEnrichableCategory(Game))
                    EnsureRawgLoadedAsync().LogFailures("GameDetails");

                // Distinguish a real "Steam has no store data for this AppId" (delisted /
                // region-locked) response from an actual transport/network failure.
                ErrorMessage = noStoreData
                    ? $"Steam has no store page for App ID {targetAppId}. It may have been delisted or is region-locked."
                    : $"Couldn't get Steam's details for App ID {targetAppId}. Check your internet connection and try again.";
            }
        }
        catch (Exception ex)
        {
            LoggingService.Warn("GameDetails", $"Error loading Steam details for '{Game.Name}': {ex.Message}");
            if (loadVersion == _steamLoadVersion && _details == null)
            {
                ErrorMessage = "Couldn't load Steam's details. The log has the details.";
            }
        }
        finally
        {
            // A superseded load leaves the spinner to the newer one still running.
            if (loadVersion == _steamLoadVersion)
                IsLoading = false;
        }
    }

    private void ExecuteLaunch()
    {
        if (!CanLeave()) return;
        RequestClose?.Invoke();
        _launchAction?.Invoke(Game);
    }

    private void ExecuteLaunchWithoutChanges()
    {
        if (!CanLeave()) return;
        RequestClose?.Invoke();
        _launchWithoutChangesAction?.Invoke(Game);
    }

    private void ExecuteRemove()
    {
        if (!CanLeave()) return;
        RequestClose?.Invoke();
        _deleteAction?.Invoke(Game);
    }

    private void ExecuteOpenStorePage()
    {
        if (!string.IsNullOrWhiteSpace(StoreUrl))
        {
            ExecuteOpenUrl(StoreUrl);
        }
    }

    private static void ExecuteOpenUrl(string? url)
    {
        if (string.IsNullOrWhiteSpace(url)) return;

        // This URL originates from Steam's public news/store APIs, not user input, but it's
        // still remote content. Restrict to http/https before shell-executing it so a
        // malformed or unexpected value can't be used to launch another URI handler or a
        // local file path.
        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri) ||
            (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps))
        {
            LoggingService.Warn("GameDetails", $"Refused to open URL with unexpected scheme: '{url}'");
            return;
        }

        ShellOpen.Open(uri.AbsoluteUri, "GameDetails", "the link");
    }
}
