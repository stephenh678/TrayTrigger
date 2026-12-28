using System;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Threading;
using Microsoft.Win32;
using TrayTrigger.Models;
using TrayTrigger.Services;
using TrayTrigger.Views;

namespace TrayTrigger.ViewModels;

public class CategoryTabItem : ViewModelBase
{
    public string Name { get; }
    public string DisplayName { get; }
    public bool IsFavoritesTab { get; }
    public bool IsHiddenTab { get; }

    private bool _isSelected;
    public bool IsSelected
    {
        get => _isSelected;
        set => SetProperty(ref _isSelected, value);
    }

    public ICommand SelectCommand { get; }

    public CategoryTabItem(string name, string displayName, bool isSelected, Action<string> onSelect)
    {
        Name = name;
        DisplayName = displayName;
        IsFavoritesTab = string.Equals(name, LibraryConstants.FavoritesCategory, StringComparison.OrdinalIgnoreCase);
        IsHiddenTab = string.Equals(name, LibraryConstants.HiddenCategory, StringComparison.OrdinalIgnoreCase);
        _isSelected = isSelected;
        SelectCommand = new RelayCommand(() => onSelect(Name));
    }

    /// <summary>Picks the tab before (-1) or after (+1) the selected one, stopping at either end. False when there is none that way.</summary>
    public static bool Step(IList<CategoryTabItem> tabs, int delta)
    {
        if (tabs.Count == 0) return false;
        int current = -1;
        for (int i = 0; i < tabs.Count; i++)
            if (tabs[i].IsSelected) { current = i; break; }
        int next = Math.Clamp(current + delta, 0, tabs.Count - 1);
        if (next == current) return false;
        tabs[next].SelectCommand.Execute(null);
        return true;
    }
}

/// <summary>
/// Owns the game library: CRUD, filtering, sorting, selection, and the undo-delete toast. Split
/// out of MainViewModel. <see cref="ImportCoordinator"/> depends on this class (to add
/// entries, check duplicates, and trigger the shared post-mutation refresh), not the other way
/// around.
/// </summary>
public partial class LibraryViewModel : StatusPageViewModel
{
    private readonly StorageService _storageService;
    private readonly IconExtractorService _iconExtractorService;
    private readonly ProcessLauncherService _launcherService;
    private readonly HotkeyManager _hotkeyManager;
    private readonly SteamMetadataService _steamMetadataService;
    private readonly SteamSearchService _steamSearchService;
    private readonly AppSettings _settings;
    private readonly Func<bool> _getUseVerticalPosterArt;
    private readonly Func<string?> _getSteamGridDbApiKeyOrNull;
    /// <summary>The RAWG key when the feature is enabled and a key is set, else null.</summary>
    private readonly Func<string?> _getRawgApiKeyOrNull;
    private readonly RawgService _rawgService = new();

    private string _searchText = string.Empty;
    private Services.SearchQuery _searchQuery = Services.SearchQuery.Parse(null);
    private bool _searchTypos;
    private string _selectedCategory = LibraryConstants.AllCategory;
    private string _selectedSortOption = SortAlphabetical;

    // Undo toast state
    private bool _isUndoToastVisible = false;
    private string _undoToastMessage = string.Empty;
    /// <summary>The games taken out by the most recent Remove (one, or a Select-mode batch) with
    /// their former positions, kept for the undo window. See <see cref="RemoveGames"/>.</summary>
    private readonly List<(GameEntry Game, int Index)> _lastRemoved = new();
    /// <summary>The undo window: 10 seconds, paused while the toast is hovered or focused.</summary>
    private readonly UndoTimer _undoTimer = new();

    // Launch toast state
    private bool _isLaunchToastVisible = false;
    private string _launchToastMessage = string.Empty;
    private DispatcherTimer? _launchToastTimer;

    /// <summary>Set by App: the popup a launch reports to while the window is out of sight. Null
    /// (tests, or before startup finishes) keeps the in-window toast and dialogs.</summary>
    public ILaunchPopup? LaunchPopup { get; set; }

    public ObservableCollection<GameCardViewModel> Games { get; } = new();
    public ObservableCollection<string> Categories { get; } = new();
    public ObservableCollection<CategoryTabItem> CategoryTabs { get; } = new();
    /// <summary>Favorites, then everything else, each most recently played first; never-played games
    /// last, alphabetically - "Last Played" within each half.</summary>
    public const string SortFavoritesFirstRecent = "Favorites First (Recent)";

    public ObservableCollection<string> SortOptions { get; } = new()
    {
        SortAlphabetical,
        SortCategory,
        SortLauncher,
        SortFavoritesFirst,
        SortFavoritesFirstRecent,
        SortMostRecentlyPlayed,
        SortCumulativePlaytime,
        SortLargestFirst,
        SortPerformanceProfile
    };
    public ICollectionView FilteredGames { get; }

    /// <summary>The Showcase view: the selected game's banner and a strip of posters (<see cref="ShowcaseViewModel"/>).</summary>
    public ShowcaseViewModel Showcase { get; }

    /// <summary>The toolbar's filter flyout - launcher, performance profile, and per-entry state.
    /// Runs on top of the category tabs and the search box, never instead of them.</summary>
    public LibraryFilterViewModel Filter { get; }

    /// <summary>
    /// True when the visible list is empty only because of the filter flyout - the library has
    /// games and the current tab and search would show some, but a tick box is hiding them. Drives
    /// the "clear filters" escape hatch in the empty state, so a filter saved from a previous run
    /// can never read as a library that lost its games.
    /// </summary>
    public bool IsEmptyBecauseOfFilters =>
        HasAnyGames && Filter.HasActiveFilters && !FilteredGames.Cast<object>().Any() && CountForFilterSummary().InView > 0;

    private void OnFilterChanged()
    {
        FilteredGames.Refresh();
        // A selection made under one filter must not be acted on invisibly under another.
        ClearSelection();
        _settings.LibraryFilterKeys = Filter.ActiveKeys();
        _storageService.SaveSettings(_settings);
        OnPropertyChanged(nameof(IsEmptyBecauseOfFilters));
    }

    /// <summary>Clears every filter tick - the empty state's escape hatch and the flyout's button.</summary>
    public void ClearFilters() => Filter.ClearAll();

    /// <summary>Edit Properties and the card menu's Edit: open the game's page on its Settings tab.</summary>
    public event Action<GameCardViewModel>? RequestEditGameDialog;

    /// <summary>Makes the editor Game Details' Settings tab hosts. Set by the main view model, which holds what an editor needs.</summary>
    public Func<GameEntry, GameEditViewModel>? CreateGameEditor { get; set; }

    /// <summary>The Settings tab saved a game: the library persists it, and everything that shows it refreshes.</summary>
    public event Action<GameCardViewModel>? GameEdited;
    /// <summary>Game Details' "See this game in Activity" was pressed: the window shows Activity &amp; History, narrowed to the game's name.</summary>
    public event Action<string>? RequestShowActivity;
    /// <summary>Game Details asked for Play Stats on this game (its id).</summary>
    public event Action<string>? RequestShowPlayStats;
    /// <summary>Game Details' Open PC Checks: the System page's PC Checks tab.</summary>
    public event Action? RequestShowPcChecks;
    /// <summary>Whether Play Stats has a page to show (a session recorded); without one, Game Details offers no way there.</summary>
    public Func<bool>? PlayStatsHasSessions { get; set; }
    public event Action<GameCardViewModel>? RequestQuickRename;
    public event Action<GameCardViewModel>? RequestQuickCategory;
    public event Action<GameCardViewModel>? RequestEditSteamAppId;
    /// <summary>Select mode's "Change Category": the window shows the category prompt for the
    /// given cards, then calls <see cref="ApplyCategoryToMany"/>.</summary>
    public event Action<List<GameCardViewModel>>? RequestBatchCategory;
    public event Action? RequestMinimizeToTray;
    public event Action? LibraryUpdated;

    public LibraryViewModel(
        StorageService storageService,
        IconExtractorService iconExtractorService,
        ProcessLauncherService launcherService,
        HotkeyManager hotkeyManager,
        SteamMetadataService steamMetadataService,
        SteamSearchService steamSearchService,
        AppSettings settings,
        Func<bool> getUseVerticalPosterArt,
        Func<string?> getSteamGridDbApiKeyOrNull,
        Func<string?>? getRawgApiKeyOrNull = null)
        : base("Library")
    {
        _getRawgApiKeyOrNull = getRawgApiKeyOrNull ?? (() => null);
        _storageService = storageService;
        _iconExtractorService = iconExtractorService;
        _launcherService = launcherService;
        _hotkeyManager = hotkeyManager;
        _steamMetadataService = steamMetadataService;
        _steamSearchService = steamSearchService;
        _settings = settings;
        _getUseVerticalPosterArt = getUseVerticalPosterArt;
        _getSteamGridDbApiKeyOrNull = getSteamGridDbApiKeyOrNull;

        (_selectedSortOption, _settings.LastSortReversed) = MigrateSortOption(_settings.LastSortOption, _settings.LastSortReversed);
        DetailsListColumns.Instance.Attach(_settings.DetailsColumnWidths, widths =>
        {
            _settings.DetailsColumnWidths = widths;
            _storageService.SaveSettings(_settings);
        });
        _settings.LastSortOption = _selectedSortOption;
        if (!string.IsNullOrWhiteSpace(_settings.LastCategoryFilter))
        {
            _selectedCategory = _settings.LastCategoryFilter;
        }
        _selectedCollection = _settings.LastCollectionFilter?.Trim() ?? string.Empty;

        Filter = new LibraryFilterViewModel(OnFilterChanged,
            saved: _settings.SavedLibraryFilters,
            onSavedChanged: filters =>
            {
                _settings.SavedLibraryFilters = filters.ToList();
                _storageService.SaveSettings(_settings);
            });
        Filter.RestoreKeys(_settings.LibraryFilterKeys);
        Filter.CountProvider = CountForFilterSummary;

        FilteredGames = CollectionViewSource.GetDefaultView(Games);
        FilteredGames.Filter = FilterGameItem;
        ApplySort();
        Showcase = new ShowcaseViewModel(this, game =>
            HeroArtService.Shared.GetHeroPathAsync(game, game.SteamAppId, _getSteamGridDbApiKeyOrNull(), _settings.OnlineMatchConfidenceThreshold)) { Playing = ClearSelection };
        ((System.Collections.Specialized.INotifyCollectionChanged)FilteredGames).CollectionChanged += (_, e) =>
        {
            if (e.Action == System.Collections.Specialized.NotifyCollectionChangedAction.Reset) DropUnseenSelection();
        };
        Games.CollectionChanged += (_, _) =>
        {
            OnPropertyChanged(nameof(HasAnyGames));
            OnPropertyChanged(nameof(TotalGameCountDisplay));
        };

        RefreshCategoriesCommand = new RelayCommand(RebuildCategories);
        UndoRemoveCommand = new RelayCommand(UndoRemove);
        // Dismiss ends the undo window, as Settings' and Tools' do: the removal is final from then on.
        DismissUndoToastCommand = new RelayCommand(FinalizePendingRemoval);
        DismissLaunchToastCommand = new RelayCommand(() => IsLaunchToastVisible = false);
    }

    // --- LIBRARY & SEARCH PROPERTIES ---
    public string SearchText
    {
        get => _searchText;
        set
        {
            _searchText = value;
            // Read once per change, not per card; a typo is allowed only when no game matches as typed (SearchQuery).
            _searchQuery = Services.SearchQuery.Parse(value);
            _searchTypos = _searchQuery.HasTypoWords && !Games.Any(c => _searchQuery.Matches(c.Name, SearchFieldsOf(c)));
            OnPropertyChanged();
            FilteredGames.Refresh();
            // A selection made under one filter must not be acted on invisibly under another.
            ClearSelection();
            OnPropertyChanged(nameof(IsEmptyBecauseOfFilters));
        }
    }

    public string SelectedCategory
    {
        get => _selectedCategory;
        set
        {
            if (_selectedCategory != value)
            {
                _selectedCategory = value;
                // The full-screen Apps tab isn't saved: TrayTrigger starts in its window, where there is no such tab.
                if (value != AppsTab) _settings.LastCategoryFilter = value;
                OnPropertyChanged();
                OnPropertyChanged(nameof(IsAppsTabSelected));
                ClearSelection();
                foreach (var tab in CategoryTabs)
                {
                    tab.IsSelected = string.Equals(tab.Name, value, StringComparison.OrdinalIgnoreCase);
                }
                FilteredGames.Refresh();
                OnPropertyChanged(nameof(IsEmptyBecauseOfFilters));
                _storageService.SaveSettings(_settings);
                LoggingService.Verbose("Settings", "Settings auto-saved.");
            }
        }
    }

    /// <summary>
    /// The full-screen Library's Apps tab, after the categories: the tools set to Show in Full Screen.
    /// Not a game category, so its key is one no category can be called.
    /// </summary>
    public const string AppsTab = "\u0001Apps";

    private bool _showAppsTab;
    /// <summary>
    /// Whether the Apps tab is there: set by the window's view model while the Library is full screen, Tools is on and
    /// a tool shows in full screen. Going, it takes the selection back to the category chosen before it.
    /// </summary>
    public bool ShowAppsTab
    {
        get => _showAppsTab;
        set
        {
            if (_showAppsTab == value) return;
            _showAppsTab = value;
            if (!value && IsAppsTabSelected)
            {
                string back = _settings.LastCategoryFilter;
                SelectedCategory = Categories.Any(c => string.Equals(c, back, StringComparison.OrdinalIgnoreCase)) ? back : LibraryConstants.AllCategory;
            }
            RebuildCategoryTabs();
        }
    }

    /// <summary>The Apps tab is the one selected: the games give way to the tools.</summary>
    public bool IsAppsTabSelected => SelectedCategory == AppsTab;

    public string SelectedSortOption
    {
        get => _selectedSortOption;
        set
        {
            if (_selectedSortOption != value)
            {
                _selectedSortOption = value;
                _settings.LastSortOption = value;
                // A different sort starts the way it reads most usefully; the arrow turns it round.
                _settings.LastSortReversed = false;
                _storageService.SaveSettings(_settings);
                OnPropertyChanged();
                ApplySort();
            }
        }
    }

    public bool IsUndoToastVisible
    {
        get => _isUndoToastVisible;
        set { _isUndoToastVisible = value; OnPropertyChanged(); }
    }

    public string UndoToastMessage
    {
        get => _undoToastMessage;
        set
        {
            if (_undoToastMessage != value) LoggingService.Shown("Undo toast", value);
            _undoToastMessage = value;
            OnPropertyChanged();
        }
    }

    public bool IsLaunchToastVisible
    {
        get => _isLaunchToastVisible;
        set { _isLaunchToastVisible = value; OnPropertyChanged(); }
    }

    public string LaunchToastMessage
    {
        get => _launchToastMessage;
        set { _launchToastMessage = value; OnPropertyChanged(); }
    }

    private string _launchToastIcon = Glyphs.Play;
    /// <summary>Segoe MDL2 glyph shown at the left of the floating toast: Play (E768) for a launch,
    /// Accept (E8FB) for an import result.</summary>
    public string LaunchToastIcon
    {
        get => _launchToastIcon;
        set { _launchToastIcon = value; OnPropertyChanged(); }
    }


    public int TotalGameCount => Games.Count;
    public string TotalGameCountDisplay => EnglishText.Count(Games.Count, "game");

    /// <summary>False only when the library itself is empty. Lets the view tell "add your first
    /// game" apart from "nothing matches this search or category tab".</summary>
    public bool HasAnyGames => Games.Count > 0;

    public ICommand RefreshCategoriesCommand { get; }
    public ICommand UndoRemoveCommand { get; }
    public ICommand DismissUndoToastCommand { get; }
    public ICommand DismissLaunchToastCommand { get; }

    /// <summary>
    /// Called by the composition root when a settings toggle affects the tray context menu
    /// (which reads library state from outside this class). Events can only be raised from their
    /// declaring class, hence this thin wrapper.
    /// </summary>
    public void NotifyLibraryUpdated()
    {
        _gamePaths = Games.Select(g => g.Game.ExecutablePath).Where(p => !string.IsNullOrWhiteSpace(p)).ToArray();
        LibraryUpdated?.Invoke();
    }

    private volatile string[] _gamePaths = [];
    /// <summary>Every game's executable or link as of the last load or save, readable on any thread
    /// (<see cref="DlssProbeService.LibraryGameProvider"/>).</summary>
    internal IReadOnlyList<string> GamePaths => _gamePaths;

    public void NotifyAllCardsPosterArtChanged()
    {
        foreach (var card in Games)
        {
            card.NotifyPosterArtChanged();
        }
    }

    /// <summary>
    /// Raises change notifications for TotalGameCount/TotalGameCountDisplay. Public so
    /// ImportCoordinator can call it after adding entries directly to <see cref="Games"/>.
    /// </summary>
    public void NotifyGameCountChanged()
    {
        OnPropertyChanged(nameof(TotalGameCount));
        OnPropertyChanged(nameof(TotalGameCountDisplay));
    }

    public void LoadLibrary()
    {
        Games.Clear();
        var rawGames = _storageService.LoadGames();

        foreach (var g in rawGames)
        {
            Games.Add(CreateCardViewModel(g, deferHeavyInit: true));
        }

        RecoverPendingRemoval();

        RebuildCategories();
        UpdateHotkeys();
        ApplySort();
        // Nothing to report: the status line stays empty rather than saying "Ready".
        StatusMessage = string.Empty;
        OnPropertyChanged(nameof(TotalGameCount));
        OnPropertyChanged(nameof(TotalGameCountDisplay));
        NotifyLibraryUpdated();

        LoadCardHeavyStateInBackground();
        CountInstallSizesInBackground();
    }

    /// <summary>
    /// Checks "missing" status and decodes icon/cover for every card off the UI thread, then
    /// applies the results in one dispatcher hop. Startup used to do this per-card, synchronously,
    /// inside the constructor loop above, so the window stayed hidden until every File.Exists and
    /// bitmap decode in the whole library finished.
    /// </summary>
    /// <param name="cards">The cards to load; every card in the library when null.</param>
    /// <summary>The most recent <see cref="LoadCardHeavyStateInBackground"/> run; completed once its
    /// results have been applied on the UI thread. The release screenshot waits on it.</summary>
    internal Task HeavyStateLoad { get; private set; } = Task.CompletedTask;

    /// <summary>The posters aren't read yet: TrayTrigger started in the tray and its window hasn't opened.</summary>
    internal bool PostersHeld { get; private set; }

    /// <summary>Called before <see cref="LoadLibrary"/> when no window will open: the posters wait for <see cref="ShowPostersAsync"/>.</summary>
    internal void HoldPosters() => PostersHeld = true;

    /// <summary>The window is opening: posters held since a start in the tray are read, off the UI thread. Nothing after the first time.</summary>
    internal Task ShowPostersAsync()
    {
        if (!PostersHeld) return Task.CompletedTask;
        PostersHeld = false;
        LoggingService.Verbose("Library", "The window opens for the first time: reading the posters.");
        return Task.WhenAll(Games.ToList().Select(card => card.RestoreCoverAsync()));
    }

    internal void LoadCardHeavyStateInBackground(IReadOnlyList<GameCardViewModel>? cards = null)
    {
        var cardsSnapshot = cards?.ToList() ?? Games.ToList();
        bool withCovers = !PostersHeld;
        if (!withCovers) foreach (var card in cardsSnapshot) card.HoldCover();
        HeavyStateLoad = Task.Run(() =>
        {
            // Once for the whole pass, before any card is asked: three launchers' registries and
            // manifest folders, not three per game.
            InstalledGameIndex.Current = InstalledGameIndex.Capture();

            var results = new System.Collections.Generic.List<(GameCardViewModel Card, GameAvailability Availability, System.Windows.Media.Imaging.BitmapImage? Icon, DateTime? IconWriteTimeUtc, System.Windows.Media.Imaging.BitmapImage? Cover, DateTime? CoverWriteTimeUtc)>();
            foreach (var card in cardsSnapshot)
            {
                var (availability, icon, iconWriteTimeUtc, cover, coverWriteTimeUtc) = card.ComputeHeavyState(withCovers);
                results.Add((card, availability, icon, iconWriteTimeUtc, cover, coverWriteTimeUtc));
            }

            Application.Current?.Dispatcher.Invoke(() =>
            {
                foreach (var (card, availability, icon, iconWriteTimeUtc, cover, coverWriteTimeUtc) in results)
                {
                    card.ApplyHeavyState(availability, icon, iconWriteTimeUtc, cover, coverWriteTimeUtc);
                }
                NoteAvailabilityChanges(results.Select(r => (r.Card, r.Availability)));

                // A saved "Executable missing" / "Not installed" tick was applied while every card
                // still read Available, so the filter has to run again now that it's known.
                if (Filter.HasActiveFilters)
                {
                    FilteredGames.Refresh();
                    OnPropertyChanged(nameof(IsEmptyBecauseOfFilters));
                }

                // The tray menu was built by LoadLibrary before any icon existed, and nothing else
                // rebuilds it until a launch or a library edit - so a user who starts minimized to
                // the tray saw the fallback glyph on every game. Its only subscriber is that rebuild.
                NotifyLibraryUpdated();
            });
        });
    }

    /// <summary>
    /// Notes in Activity &amp; History the games that stopped being installed, or came back, since
    /// TrayTrigger last looked - one line each way per pass. A game never checked before is only
    /// remembered, so the first run after an update doesn't list every game already uninstalled.
    /// On the UI thread, which owns the library.
    /// </summary>
    internal void NoteAvailabilityChanges(IEnumerable<(GameCardViewModel Card, GameAvailability Availability)> results)
    {
        var lost = new List<string>();
        var found = new List<string>();
        bool changed = false;
        foreach (var (card, availability) in results)
        {
            bool installed = availability == GameAvailability.Available;
            bool? was = card.Game.LastKnownInstalled;
            if (was == installed) continue;
            card.Game.LastKnownInstalled = installed;
            // A first value rides along with the next save; only a real change is worth a write.
            if (was == null) continue;
            changed = true;
            if (!card.Game.IsHidden) (installed ? found : lost).Add(card.Game.Name);
        }
        if (lost.Count > 0)
        {
            ActivityService.Add(ActivityLevel.Activity,
                lost.Count == 1 ? $"{lost[0]} is no longer installed" : $"{lost.Count} games are no longer installed",
                detail: $"{string.Join(", ", lost)}. They're kept in the library, greyed out, with their playtime and settings.");
        }
        if (found.Count > 0)
        {
            ActivityService.Add(ActivityLevel.Activity,
                found.Count == 1 ? $"{found[0]} is installed again" : $"{found.Count} games are installed again",
                detail: string.Join(", ", found));
        }
        if (changed) SaveGamesOnly();
    }

    /// <summary>
    /// Re-reads what each launcher has installed and re-marks every card from it, without touching
    /// icons or covers. Runs after a scan, which is when a game the user uninstalled since startup
    /// is most likely to be noticed - the scan is already the moment TrayTrigger goes and looks at
    /// what is on the PC, and it is what the startup option runs too.
    /// </summary>
    internal Task RefreshAvailabilityInBackground()
    {
        var cardsSnapshot = Games.ToList();
        return Task.Run(() =>
        {
            // Nobody awaits this, so an exception here would vanish as an unobserved task - and a
            // tester reporting "the tags never updated after a scan" would leave no evidence.
            try
            {
                InstalledGameIndex.Current = InstalledGameIndex.Capture();
                var results = cardsSnapshot.Select(card => (Card: card, Availability: card.ComputeAvailability())).ToList();

                Application.Current?.Dispatcher.Invoke(() =>
                {
                    foreach (var (card, availability) in results) card.Availability = availability;
                    NoteAvailabilityChanges(results.Select(r => (r.Card, r.Availability)));

                    if (Filter.HasActiveFilters)
                    {
                        FilteredGames.Refresh();
                        OnPropertyChanged(nameof(IsEmptyBecauseOfFilters));
                    }

                    // The tray menu greys these games out too, so it has to be rebuilt to follow them.
                    NotifyLibraryUpdated();
                });
            }
            catch (Exception ex)
            {
                LoggingService.Warn("InstallCheck", $"Re-checking what is installed after a scan failed, so the library's markers are unchanged: {ex.Message}");
            }
        });
    }

    public GameCardViewModel CreateCardViewModel(GameEntry game, bool deferHeavyInit = false)
    {
        var card = new GameCardViewModel(
            game,
            // The hover Play button sits in the middle of a card, so a Ctrl/Shift+click aimed at
            // the card can land on it: treat that as the selection gesture it was meant to be,
            // never as a launch. Ctrl+Enter is not that: it plays the game. While games are
            // multi-selected the Play buttons are hidden (a single-game action makes no sense
            // against a selection), and Ctrl+Enter does nothing. Tray and hotkey launches don't
            // come through here.
            onLaunch: card =>
            {
                var modifiers = Keyboard.IsKeyDown(Key.Enter) ? ModifierKeys.None : Keyboard.Modifiers;
                if (modifiers.HasFlag(ModifierKeys.Shift)) { OnCardRangeSelect(card); return; }
                if (modifiers.HasFlag(ModifierKeys.Control)) { OnCardToggleSelect(card); return; }
                if (!HasSelection) LaunchGame(card);
            },
            onEdit: card => RequestEditGameDialog?.Invoke(card),
            onDelete: DeleteGame,
            onRelocate: RelocateGame,
            onRename: card => RequestQuickRename?.Invoke(card),
            onChangeCategory: card => RequestQuickCategory?.Invoke(card),
            onChangeIcon: ChangeGameIcon,
            onChangeCover: ChangeGameCover,
            onViewDetails: c => OpenGameDetails(c),
            onChangeMatch: c => OpenGameDetails(c, openMatchPicker: true),
            onEditSteamAppId: EditSteamAppId,
            onRefreshMetadata: card => RefreshGameMetadataAsync(card).LogFailures("Library"),
            onToggleFavorite: ToggleFavorite,
            onToggleHidden: ToggleHidden,
            getUseVerticalPosterArt: () => _getUseVerticalPosterArt(),
            deferHeavyInit: deferHeavyInit,
            onCloseGame: CloseGame,
            onForceClose: ForceCloseGame,
            onToggleSuspend: ToggleSuspend,
            onRestoreSettings: RestoreSettingsNow,
            onPrimaryClick: OnCardPrimaryClick,
            onToggleSelect: OnCardToggleSelect,
            onRangeSelect: OnCardRangeSelect,
            // The quick settings change the game entry and nothing else, so this is the narrow
            // save - no settings.json rewrite for a menu tick.
            onQuickSettingChanged: _ =>
            {
                SaveGamesOnly();
                RefreshAfterQuickSetting();
            },
            onToggleDlssOverride: card => ToggleDlssOverrideAsync(card).LogFailures("Library"),
            onLaunchWithoutChanges: card => { if (!HasSelection) LaunchGame(card, withoutChanges: true); },
            onCreateShortcut: CreateGameShortcut,
            onChangeCollections: card => RequestCollections?.Invoke(new List<GameCardViewModel> { card }),
            onCopySettings: CopySettingsInto,
            onResetSettings: ResetSettingsOf
        );
        // Sessions outlive library reloads (a rescan while a game is running), so a fresh card
        // must pick up the live state rather than wait for the next SessionStarted event.
        card.IsPlaying = _launcherService.IsGamePlaying(game.Id);
        card.IsSuspended = _launcherService.IsGameSuspended(game.Id);
        return card;
    }

    /// <summary>Fired by ProcessLauncherService (background thread) when a game is suspended or resumed.</summary>
    public void OnSessionSuspendChanged(ActiveGameSession session)
    {
        bool suspended = session.IsSuspended;
        RunOnUiThread(() =>
        {
            var card = Games.FirstOrDefault(g => g.Id == session.GameId);
            if (card != null) card.IsSuspended = suspended;
        });
    }

    /// <summary>
    /// "Suspend Game" / "Resume Game" from a card's menu. Off the UI thread: it lists the game's
    /// processes and talks to the audio engine.
    /// </summary>
    private void ToggleSuspend(GameCardViewModel card)
    {
        string gameId = card.Game.Id;
        bool resume = card.IsSuspended;
        RunSessionCommand(card, () =>
        {
            var outcome = resume ? _launcherService.ResumeGame(gameId) : _launcherService.SuspendGame(gameId);
            return (outcome.Succeeded, outcome.Result == ProcessLauncherService.SuspendResult.Suspended
                ? $"{outcome.Message} Resume it from here or the tray menu."
                : outcome.Message);
        });
    }

    /// <summary>
    /// Runs a running game's command off the UI thread and says in the status bar what came of it. The card keeps it
    /// (<see cref="GameCardViewModel.SessionCommandSettled"/>), so Smart Search's reply waits for the same outcome.
    /// </summary>
    private void RunSessionCommand(GameCardViewModel card, Func<(bool Done, string Message)> command)
    {
        var running = Task.Run(() =>
        {
            var outcome = command();
            RunOnUiThread(() => StatusMessage = outcome.Message);
            return outcome;
        });
        card.SessionCommandSettled = running;
        running.LogFailures("Library");
    }

    /// <summary>Fired by ProcessLauncherService (background thread) when a tracked session starts.</summary>
    public void OnSessionStarted(ActiveGameSession session) => SetPlayingState(session.GameId, true);

    /// <summary>
    /// Fired by ProcessLauncherService (background thread) when a game closes and may have handed over to another
    /// program, or that program appears. Read when the UI gets to it, so a session that ended meanwhile stays ended.
    /// </summary>
    public void OnSessionClosedChanged(ActiveGameSession session) => RunOnUiThread(() =>
    {
        var card = Games.FirstOrDefault(g => g.Id == session.GameId);
        if (card != null) card.IsPlaying = _launcherService.IsGamePlaying(session.GameId);
    });

    /// <summary>Fired by ProcessLauncherService (background thread) when a tracked session ends.</summary>
    public void OnSessionEnded(ActiveGameSession session)
    {
        SetPlayingState(session.GameId, false);
        // A game can grow while it runs (saves, shader caches, an update it fetched itself): counted again once no game is running.
        CountInstallSizesInBackground();
    }

    private void SetPlayingState(string gameId, bool isPlaying)
    {
        RunOnUiThread(() =>
        {
            var card = Games.FirstOrDefault(g => g.Id == gameId);
            if (card != null) card.IsPlaying = isPlaying;
        });
    }

    /// <summary>
    /// "Close Game" from a card's menu or Game Details: asks the game to quit as its own close
    /// button would, and the session ends when it does. Off the UI thread, since it waits for the
    /// game and restoring a profile can involve an elevated Defender cmdlet.
    /// </summary>
    private void CloseGame(GameCardViewModel card)
    {
        StatusMessage = $"Closing \"{card.Name}\"...";
        string gameId = card.Game.Id;
        string name = card.Name;
        RunSessionCommand(card, () =>
        {
            var result = _launcherService.CloseGameNow(gameId);
            return (result is ProcessLauncherService.CloseGameResult.Closed or ProcessLauncherService.CloseGameResult.EndedBeforeStart, DescribeCloseGame(result, name));
        });
    }

    /// <summary>What Close Game did, for the status bar and the tray's notification.</summary>
    internal static string DescribeCloseGame(ProcessLauncherService.CloseGameResult result, string name) => result switch
    {
        ProcessLauncherService.CloseGameResult.Closed => $"Closed {name}; tweaks restored.",
        ProcessLauncherService.CloseGameResult.EndedBeforeStart => $"{name} hadn't started, so its session ended; tweaks restored.",
        ProcessLauncherService.CloseGameResult.StillRunning => $"{name} is still open - it may be asking to save or confirm. Close it there, or use Force Close. Tweaks are restored when it exits.",
        ProcessLauncherService.CloseGameResult.CouldNotAsk => $"Couldn't ask {name} to close. Close it yourself, or use Force Close. Tweaks are restored when it exits.",
        _ => $"{name} has no active session.",
    };

    /// <summary>"Force Close Game" from a card's menu or Game Details: confirms, kills the game, then
    /// ends the session. Off the UI thread, as above.</summary>
    private void ForceCloseGame(GameCardViewModel card)
    {
        bool confirmed = DialogHost.Current.Confirm(
            WindowHelper.ActiveOwner(),
            "Force Close Game",
            $"Force close \"{card.Name}\"?",
            "The game process will be killed immediately. Anything not saved in the game will be lost. TrayTrigger then restores the Performance Profile and runs the post-exit script.",
            confirmText: "Force Close",
            cancelText: "Cancel");
        if (confirmed) ForceCloseConfirmed(card);
    }

    /// <summary>Force Close once confirmed, in the dialog above or on Smart Search's card.</summary>
    internal void ForceCloseConfirmed(GameCardViewModel card)
    {
        StatusMessage = $"Force closing \"{card.Name}\"...";
        string gameId = card.Game.Id;
        string name = card.Name;
        RunSessionCommand(card, () =>
        {
            bool ended = _launcherService.EndSessionNow(gameId, forceCloseGame: true);
            return (ended, ended ? $"Force closed {name}; tweaks restored." : $"{name} has no active session.");
        });
    }

    /// <summary>"Put Back Settings Now": puts Windows back as it was and stops tracking, but leaves the
    /// game running. Off the UI thread, as above.</summary>
    private void RestoreSettingsNow(GameCardViewModel card)
    {
        StatusMessage = $"Putting back settings for \"{card.Name}\"...";
        string gameId = card.Game.Id;
        string name = card.Name;
        RunSessionCommand(card, () =>
        {
            bool ended = _launcherService.EndSessionNow(gameId, forceCloseGame: false);
            return (ended, ended ? $"Settings restored for {name}." : $"{name} has no active session.");
        });
    }

    /// <summary>
    /// Marshals to the UI thread without throwing when the dispatcher is already shutting down -
    /// launcher callbacks arrive from thread-pool threads and a game can exit during app shutdown.
    /// </summary>
    private static void RunOnUiThread(Action action)
    {
        var dispatcher = Application.Current?.Dispatcher;
        if (dispatcher == null || dispatcher.HasShutdownStarted) return;
        try
        {
            if (dispatcher.CheckAccess()) action();
            else dispatcher.Invoke(action);
        }
        catch (System.Threading.Tasks.TaskCanceledException) { /* the app is shutting down */ }
        catch (InvalidOperationException) { /* the app is shutting down */ }
    }

    /// <summary>Opens the game's Settings on its Launch tab, at the hotkey, outlined (About's list of hotkeys).</summary>
    public void ShowGameHotkey(GameCardViewModel card) =>
        OpenGameDetails(card, startOnSettings: true, showField: GameEditViewModel.EditField.LaunchHotkey);

    /// <summary>A game should take focus in the view on screen (LT/RT moved Game Details' side panel on to it).</summary>
    public event Action<GameCardViewModel>? GameFocusRequested;

    /// <summary>
    /// The game <paramref name="step"/> places before (-1) or after (1) <paramref name="card"/>, for LT/RT: along the
    /// Showcase's strip while the Showcase shows with the game on it (<paramref name="onStrip"/>), else in the Library's
    /// order, as the grid or list on screen has it. Null at either end.
    /// </summary>
    private GameCardViewModel? NeighbourOf(GameCardViewModel card, int step, out bool onStrip)
    {
        var strip = Showcase.IsShown ? Showcase.Strip.OfType<GameCardViewModel>().ToList() : null;
        onStrip = strip != null && strip.Contains(card);
        var games = onStrip ? strip! : FilteredGames.Cast<object>().OfType<GameCardViewModel>().ToList();
        int index = games.IndexOf(card);
        if (index < 0) return null;
        int to = index + step;
        return to >= 0 && to < games.Count ? games[to] : null;
    }

    /// <summary>
    /// Opens the details dialog for <paramref name="card"/>. With
    /// <paramref name="openMatchPicker"/> it goes straight into the Steam/RAWG match picker on
    /// arrival - that is the card context menu's "Change Match...", which exists so correcting a
    /// bad match doesn't take three steps. Routing between the two sources, and all the reload
    /// and poster-replacement bookkeeping a rematch triggers, stay in GameDetailsViewModel; there
    /// is no second copy of that logic at the library level.
    /// </summary>
    public void OpenGameDetails(GameCardViewModel card, bool openMatchPicker = false, bool startOnSettings = false,
        GameEditViewModel.EditField? showField = null, GameDetailsTab? startTab = null)
    {
        // LT/RT in the side panel: the game before or after opens in its place, until the panel is closed another way.
        var next = ShowGameDetailsOnce(card, openMatchPicker, startOnSettings, showField, openInPlace: false, startTab);
        while (next != null) next = ShowGameDetailsOnce(next, openMatchPicker: false, startOnSettings: false, showField: null, openInPlace: true);
    }

    /// <summary>Game Details for one game, until it closes; the game LT/RT moved its side panel on to, else null.</summary>
    private GameCardViewModel? ShowGameDetailsOnce(GameCardViewModel card, bool openMatchPicker, bool startOnSettings,
        GameEditViewModel.EditField? showField, bool openInPlace, GameDetailsTab? startTab = null)
    {
        bool requestedLaunch = false;
        bool requestedLaunchWithoutChanges = false;
        bool requestedDelete = false;
        bool requestedCloseGame = false;
        bool requestedForceClose = false;
        bool requestedActivity = false;
        bool requestedPlayStats = false;
        bool requestedPcChecks = false;

        var vm = new GameDetailsViewModel(
            card.Game,
            _steamMetadataService,
            _steamSearchService,
            launchAction: _ => requestedLaunch = true,
            deleteAction: _ => requestedDelete = true,
            steamGridDbApiKey: _getSteamGridDbApiKeyOrNull(),
            minConfidence: _settings.OnlineMatchConfidenceThreshold,
            rawgApiKey: _getRawgApiKeyOrNull(),
            saveGame: _ => SaveLibrary(),
            autoCategorize: _settings.AutoCategorizeFromSteam,
            fetchPosterByName: (game, preferredName, replace) => TryFetchGridArtByNameAsync(game, preferredName, replace),
            refreshInterval: _settings.MetadataRefreshInterval,
            isPlaying: card.IsPlaying,
            closeGameAction: _ => requestedCloseGame = true,
            forceCloseAction: _ => requestedForceClose = true,
            editHost: CreateGameEditor == null ? null : new GameEditHost(
                CreateGameEditor,
                // Save has written onto the game: the page stays open, and the library and its card follow at once.
                _ => GameEdited?.Invoke(card),
                () => _settings.EnableGameScripts,
                () => _settings.ScriptDefaults is { Enabled: true, HasAny: true },
                new CopySettingsHost(() => CreateCopySettings(card), (from, lines) => CopiedSettings(card, from, lines), UndoCopiedSettings,
                    owner => ResetSettings(card, owner)),
                problem => ShowProblem($"\"{card.Name}\": {problem}")),
            heroArt: HeroArtService.Shared,
            openActivityAction: () => requestedActivity = true,
            launchWithoutChangesAction: _ => requestedLaunchWithoutChanges = true,
            openPlayStatsAction: PlayStatsHasSessions?.Invoke() == false ? null : () => requestedPlayStats = true,
            openPcChecksAction: () => requestedPcChecks = true);
        if (startOnSettings) vm.ShowSettings(field: showField);
        else if (startTab is { } tab) vm.SelectedTab = tab;

        vm.OpenInPlace = openInPlace;
        vm.PanelWidth = _settings.GameDetailsPanelWidth;
        vm.CanStep = step => NeighbourOf(card, step, out _) != null;
        var size = DialogHost.Current.ShowGameDetails(vm, _settings.GameDetailsWidth, _settings.GameDetailsHeight, openMatchPicker);
        // The side panel's size follows the Library; the dialog's size, which the player sets, stays as it was.
        if (!vm.ShownAsPanel) RememberGameDetailsSize(size);
        else if (vm.PanelWidth != _settings.GameDetailsPanelWidth)
        {
            _settings.GameDetailsPanelWidth = vm.PanelWidth;
            _storageService.SaveSettings(_settings);
        }

        if (requestedLaunch)
        {
            LaunchGame(card);
        }
        else if (requestedLaunchWithoutChanges)
        {
            LaunchGame(card, withoutChanges: true);
        }
        else if (requestedDelete)
        {
            DeleteGame(card);
        }
        else if (requestedCloseGame)
        {
            card.CloseGameCommand.Execute(null);
        }
        else if (requestedForceClose)
        {
            card.ForceCloseCommand.Execute(null);
        }
        else if (requestedActivity)
        {
            RequestShowActivity?.Invoke(card.Name);
        }
        else if (requestedPlayStats)
        {
            RequestShowPlayStats?.Invoke(card.Game.Id);
        }
        else if (requestedPcChecks)
        {
            RequestShowPcChecks?.Invoke();
        }

        card.RefreshProperties();
        Showcase.RefreshBanner(card);
        RebuildCategories();
        SaveLibrary();

        // LT/RT in the side panel: the game before or after. The Library follows it, so closing the panel lands on that game;
        // not when the Showcase shows and the game isn't on its strip (there is no poster of it to go to).
        if (vm.StepRequested == 0 || NeighbourOf(card, vm.StepRequested, out bool onStrip) is not { } next) return null;
        if (onStrip) Showcase.Current = next;
        if (onStrip || !Showcase.IsShown) GameFocusRequested?.Invoke(next);
        return next;
    }

    /// <summary>
    /// How long a launch is held after its notice (in-window toast or launch popup) appears and
    /// before it is dispatched. A fast-launching game can take focus or go fullscreen within a few
    /// hundred ms of its process spawning, covering the notice before it is ever read. Raised from
    /// 0.8 s in 1.4.4; the planned Tools launcher uses the same value so both feel identical.
    /// </summary>
    internal static readonly TimeSpan LaunchDispatchDelay = TimeSpan.FromSeconds(2);

    /// <summary>How long the in-window launch toast stays up after the launch is dispatched.</summary>
    private static readonly TimeSpan LaunchToastAfterDispatch = TimeSpan.FromSeconds(2);

    private readonly HashSet<string> _launchesInFlight = new(StringComparer.Ordinal);

    public void ApplyRename(GameCardViewModel card, string newName)
    {
        if (string.IsNullOrWhiteSpace(newName)) return;

        string oldName = card.Name;
        card.Game.Name = newName.Trim();
        card.RefreshProperties();
        SaveLibrary();
        FilteredGames.Refresh();
        LoggingService.Info("Library", $"Renamed \"{oldName}\" to \"{card.Name}\".");
        StatusMessage = $"Renamed to \"{card.Name}\".";
    }

    /// <summary>A game's categories from Change Category (one game): the first, then any extras, in order.</summary>
    public void ApplyCategories(GameCardViewModel card, IReadOnlyList<string> categories)
    {
        string before = string.Join(", ", LibraryConstants.CategoriesOf(card.Game));
        LibraryConstants.SetCategories(card.Game, categories);
        string after = string.Join(", ", LibraryConstants.CategoriesOf(card.Game));
        if (before == after) return;
        card.RefreshProperties();
        RebuildCategories();
        SaveLibrary();
        FilteredGames.Refresh();
        LoggingService.Info("Library", $"'{card.Name}' categories changed: '{before}' -> '{after}'.");
        StatusMessage = $"Updated categories for \"{card.Name}\" to {after}.";
    }

    /// <summary>
    /// A name typed into Change Category: what is wrong with it, or null when it can be a category. A library view's
    /// name or a collection's is refused, so two tabs or chips never read as one thing.
    /// </summary>
    public string? ValidateNewCategoryName(string name)
    {
        name = name?.Trim() ?? string.Empty;
        if (name.Length == 0) return "Type a name for the category.";
        if (string.Equals(name, LibraryConstants.Uncategorized, StringComparison.OrdinalIgnoreCase))
            return "Remove every category to leave the game Uncategorized.";
        if (string.Equals(name, LibraryConstants.AllCategory, StringComparison.OrdinalIgnoreCase)
            || string.Equals(name, LibraryConstants.FavoritesCategory, StringComparison.OrdinalIgnoreCase)
            || string.Equals(name, LibraryConstants.HiddenCategory, StringComparison.OrdinalIgnoreCase))
            return $"\"{name}\" is a library tab. Pick a different name for the category.";
        if (CollectionNames().Any(c => string.Equals(c, name, StringComparison.OrdinalIgnoreCase)))
            return $"\"{name}\" is already a collection. Pick a different name for the category.";
        return null;
    }

    public void ApplyCategory(GameCardViewModel card, string newCategory)
    {
        string oldCategory = card.Category;
        // Kept with the extras, as ApplyCategoryToMany does (see there).
        LibraryConstants.SetCategories(card.Game, new[] { newCategory }.Concat(card.Game.ExtraCategories ?? new List<string>()));
        card.RefreshProperties();
        RebuildCategories();
        SaveLibrary();
        FilteredGames.Refresh();
        LoggingService.Info("Library", $"'{card.Name}' category changed: '{oldCategory}' -> '{card.Category}'.");
        StatusMessage = $"Updated category for \"{card.Name}\" to {card.Category}.";
    }

    /// <summary>
    /// Finds an existing library entry matching the given exe path or Steam AppId. Public so
    /// ImportCoordinator's drop/candidate pipelines can duplicate-check before adding.
    /// </summary>
    public GameCardViewModel? FindDuplicateGame(string? executablePath, string? steamAppId)
    {
        return Games.FirstOrDefault(g =>
            (!string.IsNullOrWhiteSpace(steamAppId) && string.Equals(g.Game.SteamAppId, steamAppId, StringComparison.OrdinalIgnoreCase)) ||
            (!string.IsNullOrWhiteSpace(executablePath) && string.Equals(g.Game.ExecutablePath, executablePath, StringComparison.OrdinalIgnoreCase)));
    }

    /// <summary>Keeps the size the player left the details window at, for the next one to open at.</summary>
    private void RememberGameDetailsSize((double Width, double Height)? size)
    {
        double? width = size?.Width, height = size?.Height;
        if (_settings.GameDetailsWidth == width && _settings.GameDetailsHeight == height) return;
        _settings.GameDetailsWidth = width;
        _settings.GameDetailsHeight = height;
        _storageService.SaveSettings(_settings);
    }

    public void SaveLibrary([CallerMemberName] string callerMember = "", [CallerFilePath] string callerFile = "")
    {
        _storageService.SaveGames(Games.Select(g => g.Game), callerMember, callerFile);
        _storageService.SaveSettings(_settings, callerMember, callerFile);
        NotifyLibraryUpdated();
    }

    /// <summary>
    /// Persists the library without touching settings.json. <see cref="SaveLibrary"/> writes both
    /// because the import paths that call it do change settings - scan locations, the one-time
    /// prompt flags - but a game starting or exiting changes only the game itself (LastPlayed,
    /// cumulative playtime). Writing settings there cost a full encrypt-and-replace twice per
    /// session for a file whose contents had not moved.
    /// </summary>
    public void SaveGamesOnly([CallerMemberName] string callerMember = "", [CallerFilePath] string callerFile = "")
    {
        _storageService.SaveGames(Games.Select(g => g.Game), callerMember, callerFile);
        NotifyLibraryUpdated();
    }

    /// <summary>Every game's launch hotkey, for the one place that registers all of TrayTrigger's hotkeys.</summary>
    public IEnumerable<HotkeyBinding> HotkeyBindings => Games.Select(g => HotkeyBinding.ForGame(g.Game));

    /// <summary>
    /// Set by MainViewModel, which registers games' and tools' hotkeys together. A library used on
    /// its own (the tests) leaves it null and registers its games directly.
    /// </summary>
    public Action? RefreshHotkeys { get; set; }

    public void UpdateHotkeys()
    {
        if (RefreshHotkeys != null)
        {
            RefreshHotkeys();
            return;
        }
        _hotkeyManager.RegisterHotkeys(_settings.GlobalManageHotkey, HotkeyBindings, trayMenuHotkeyStr: _settings.TrayMenuHotkey, lastPlayedHotkeyStr: _settings.LaunchLastPlayedHotkey);
    }

    /// <summary>The game launched most recently, or null when nothing has been played. A hidden game counts: it is still the last one played.</summary>
    public GameCardViewModel? LastPlayedGame() =>
        Games.Where(g => g.Game.LastPlayed.HasValue).OrderByDescending(g => g.Game.LastPlayed!.Value).FirstOrDefault();

    /// <summary>The launch-last-played hotkey: plays the most recent game, or brings it forward if it is already running.
    /// Returns false when nothing has been played yet.</summary>
    public bool LaunchLastPlayed()
    {
        var card = LastPlayedGame();
        if (card == null) return false;
        Application.Current?.Dispatcher.Invoke(() =>
        {
            LoggingService.Info("Library", $"Last-played hotkey launch for '{card.Name}'.");
            LaunchGame(card);
        });
        return true;
    }

    public void OnGameUpdatedFromLauncher(GameEntry game)
    {
        RunOnUiThread(() =>
        {
            var card = Games.FirstOrDefault(g => g.Id == game.Id);
            card?.RefreshProperties();
            SaveGamesOnly();
            ApplySort();
        });
    }

    public void OnGameHotkeyTriggered(string gameId)
    {
        Application.Current?.Dispatcher.Invoke(() =>
        {
            var card = Games.FirstOrDefault(g => g.Id == gameId);
            if (card != null)
            {
                LoggingService.Info("Library", $"Hotkey triggered launch for '{card.Name}'.");
                LaunchGame(card);
            }
            else
            {
                LoggingService.Warn("Library", $"Hotkey fired for unknown game id '{gameId}' - no matching card in library.");
            }
        });
    }

}
