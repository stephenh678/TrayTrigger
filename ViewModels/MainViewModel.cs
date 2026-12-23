using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using Microsoft.Win32;
using TrayTrigger.Models;
using TrayTrigger.Services;
using TrayTrigger.Views;

namespace TrayTrigger.ViewModels;

public enum NavSection
{
    Library,
    Settings,
    About,
    System,
    Tools,
    /// <summary>Activity &amp; History, from the bell at the bottom of the sidebar. Last, so the
    /// values before it keep their numbers.</summary>
    Activity,
    /// <summary>Play Stats, in the sidebar. After Activity, so the values before it keep their numbers.</summary>
    PlayStats
}

public enum AboutSubSection
{
    Overview,
    KeyFeatures,
    Feedback,
    HelpTopics
}

public partial class MainViewModel : ViewModelBase
{
    private readonly StorageService _storageService;
    private readonly ShortcutService _shortcutService;
    private readonly IconExtractorService _iconExtractorService;
    private readonly SteamScannerService _steamScannerService;
    private readonly GogScannerService _gogScannerService;
    private readonly EaScannerService _eaScannerService;
    private readonly EpicScannerService _epicScannerService;
    private readonly UbisoftScannerService _ubisoftScannerService;
    private readonly XboxScannerService _xboxScannerService;
    private readonly BattleNetScannerService _battleNetScannerService;
    private readonly RockstarScannerService _rockstarScannerService;
    private readonly AmazonScannerService _amazonScannerService;
    private readonly ProcessLauncherService _launcherService;
    private readonly HotkeyManager _hotkeyManager;
    private readonly StartupManager _startupManager;
    private readonly TrayPromotionService _trayPromotionService;
    private readonly FolderScannerService _folderScannerService;
    private readonly SystemInfoService _systemInfoService = new();
    private readonly SystemTweaksService _systemTweaksService;

    public SystemViewModel SystemVM { get; }
    /// <summary>Activity &amp; History. Uses <see cref="ActivityService.Current"/>, or a history kept
    /// only in memory when there is none (a capture or test run).</summary>
    public ActivityViewModel ActivityVM { get; }

    /// <summary>The library's card for a game by name (as Activity & History names it), or null if it has gone.</summary>
    private GameCardViewModel? FindGameCard(string name) =>
        Library.Games.FirstOrDefault(card => string.Equals(card.Name, name, StringComparison.OrdinalIgnoreCase));
    public SettingsViewModel SettingsVM { get; }
    public UpdateCoordinator Update { get; }
    public LibraryViewModel Library { get; }
    public ImportCoordinator Import { get; }

    // Navigation state
    private NavSection _currentSection = NavSection.Library;
    private bool _isSidebarExpanded = false;

    private AppSettings _settings;
    private readonly SteamSearchService _steamSearchService = new();
    private readonly SteamMetadataService _steamMetadataService = new();

    // --- Forwarded to LibraryViewModel ---
    public ObservableCollection<GameCardViewModel> Games => Library.Games;
    public ObservableCollection<string> Categories => Library.Categories;
    public ObservableCollection<CategoryTabItem> CategoryTabs => Library.CategoryTabs;
    public ObservableCollection<CategoryTabItem> CollectionTabs => Library.CollectionTabs;
    public bool HasCollections => Library.HasCollections;
    public ICommand BatchCollectionsCommand => Library.BatchCollectionsCommand;
    public ObservableCollection<string> SortOptions => Library.SortOptions;
    public ICollectionView FilteredGames => Library.FilteredGames;
    // The library empty states bind this; without it the first-run and "No favorites yet" panels never show.
    public bool HasAnyGames => Library.HasAnyGames;

    public AppSettings Settings => _settings;
    public IconExtractorService IconExtractorService => _iconExtractorService;
    public StorageService StorageService => _storageService;
    public event Action? LibraryUpdated;
    public event Action? RequestMinimizeToTray;
    public event Action? RequestExitApplication;
    public event Action<string, string>? RequestTrayNotification;

    /// <summary>Shows a tray balloon (title + message) via the App's tray icon.</summary>
    public void NotifyTray(string title, string message) => RequestTrayNotification?.Invoke(title, message);

    public MainViewModel(
        StorageService storageService,
        AppSettings settings,
        ShortcutService shortcutService,
        IconExtractorService iconExtractorService,
        SteamScannerService steamScannerService,
        GogScannerService gogScannerService,
        EaScannerService eaScannerService,
        EpicScannerService epicScannerService,
        UbisoftScannerService ubisoftScannerService,
        XboxScannerService xboxScannerService,
        BattleNetScannerService battleNetScannerService,
        ProcessLauncherService launcherService,
        HotkeyManager hotkeyManager,
        StartupManager startupManager,
        TrayPromotionService trayPromotionService,
        FolderScannerService? folderScannerService = null,
        RockstarScannerService? rockstarScannerService = null,
        AmazonScannerService? amazonScannerService = null,
        bool holdPosters = false)
    {
        _rockstarScannerService = rockstarScannerService ?? new RockstarScannerService();
        _amazonScannerService = amazonScannerService ?? new AmazonScannerService();
        _storageService = storageService;
        _shortcutService = shortcutService;
        _iconExtractorService = iconExtractorService;
        _steamScannerService = steamScannerService;
        _gogScannerService = gogScannerService;
        _eaScannerService = eaScannerService;
        _epicScannerService = epicScannerService;
        _ubisoftScannerService = ubisoftScannerService;
        _xboxScannerService = xboxScannerService;
        _battleNetScannerService = battleNetScannerService;
        _launcherService = launcherService;
        _hotkeyManager = hotkeyManager;
        _startupManager = startupManager;
        _trayPromotionService = trayPromotionService;
        _folderScannerService = folderScannerService ?? new FolderScannerService();

        _settings = settings;
        _settings.LibraryViewMode = SettingsViewModel.NormalizeViewMode(_settings.LibraryViewMode);
        _isSidebarExpanded = false; // Left panel is collapsed at startup per user preference

        Update = new UpdateCoordinator(
            _storageService,
            _settings,
            onStatusChanged: () => SettingsVM?.NotifyUpdateStatusChanged(),
            onTrayNotification: (title, message) => RequestTrayNotification?.Invoke(title, message)
        );

        Library = new LibraryViewModel(
            _storageService,
            _iconExtractorService,
            _launcherService,
            _hotkeyManager,
            _steamMetadataService,
            _steamSearchService,
            _settings,
            getUseVerticalPosterArt: () => SettingsVM?.UseVerticalPosterArt ?? false,
            getSteamGridDbApiKeyOrNull: () => SettingsVM?.SteamGridDbApiKeyOrNull,
            getRawgApiKeyOrNull: () => SettingsVM?.RawgApiKeyOrNull
        );

        // Tools: saved program shortcuts with their own file, categories and launcher. See ToolsViewModel.
        Tools = new ToolsViewModel(_storageService, _iconExtractorService, _shortcutService, new ToolLauncherService(), _xboxScannerService, _settings);

        Import = new ImportCoordinator(
            Library,
            _shortcutService,
            _iconExtractorService,
            _folderScannerService,
            _steamScannerService,
            _gogScannerService,
            _eaScannerService,
            _epicScannerService,
            _ubisoftScannerService,
            _xboxScannerService,
            _battleNetScannerService,
            _steamSearchService,
            _steamMetadataService,
            _storageService,
            _settings,
            getSteamGridDbApiKeyOrNull: () => SettingsVM?.SteamGridDbApiKeyOrNull,
            rockstarScannerService: _rockstarScannerService,
            amazonScannerService: _amazonScannerService
        );

        // Runs before SettingsVM is constructed so its initial Scan Locations list already
        // reflects any newly-detected Steam libraries, rather than needing a manual refresh.
        Import.SyncSteamScanLocationsOnStartup();

        SettingsVM = new SettingsViewModel(
            _settings,
            _storageService,
            _startupManager,
            _trayPromotionService,
            _steamScannerService,
            onTrayMenuSettingChanged: () => Library.NotifyLibraryUpdated(),
            onPosterArtSettingChanged: () => Library.NotifyAllCardsPosterArtChanged(),
            onHotkeySettingChanged: UpdateHotkeys,
            onRequestEnrichLibrary: retryForRawg => Import.EnrichLibraryAsync(retryForRawg),
            onRequestRefreshAllPosters: progress => Import.RefreshAllPostersAsync(progress),
            onRequestRefreshAllInfo: progress => Import.RefreshAllGameInfoAsync(progress),
            onRequestOpenScanForGames: () => Import.ScanForGamesAsync().LogFailures("ScanForGames"),
            onCheckForUpdates: () => Update.CheckForUpdatesAsync(true),
            getUpdateStatusText: () => Update.UpdateStatusBadgeText,
            getPlatformGameCount: Library.CountPlatformGames,
            removePlatformGames: Library.RemovePlatformGames,
            // SystemVM is constructed a few lines below; the closure resolves it at call time.
            onProfileTweaksReset: () =>
            {
                SystemVM?.RefreshProfileTweakToggles();
                SystemVM?.RefreshCheckCards();
            }
        );

        // Backup & Restore: a backup is taken from disk, so the library is written first (tools are
        // written on every change already), and a restore waits for no game to be running.
        SettingsVM.FlushData = () => Library.SaveGamesOnly("BackUp", "SettingsViewModel");
        SettingsVM.RunningGameName = () => _launcherService.GetActiveSessions().FirstOrDefault()?.Game.Name;

        WireDialogs();
        // Game Details' Settings tab: the editor is built here, where settings and the System page are known.
        Library.CreateGameEditor = CreateGameEditViewModel;
        Library.GameEdited += card =>
        {
            card.RefreshProperties();
            RebuildCategories();
            SaveLibrary();
            UpdateHotkeys();
            FilteredGames.Refresh();
        };
        Library.CollectionRenamed += (oldName, newName) => Tools.RenameCollection(oldName, newName);
        Library.CollectionDeleted += name => Tools.DeleteCollection(name);
        Tools.GetCollectionNames = () => Library.CollectionNames();
        Tools.IsInFullscreenMode = () => IsFullScreenLibrary;
        Library.RequestMinimizeToTray += () => RequestMinimizeToTray?.Invoke();
        Library.LibraryUpdated += () => LibraryUpdated?.Invoke();
        Tools.ShowLaunchNotice = Library.ShowLaunchNotice;
        Tools.HideLaunchNotice = () => Library.IsLaunchToastVisible = false;
        // The full-screen Library's Apps tab: the tools shown in full screen, A to Z, narrowed by the Library's search box.
        // Looked at again on every change to the tools (Show in Full Screen, an edit, an add or a removal).
        FullScreenTools = new System.Windows.Data.ListCollectionView(Tools.Tools)
        {
            Filter = o => o is ToolCardViewModel t && ToolCatalog.IsInFullScreen(t.Tool) && ToolCatalog.MatchesSearch(t.Tool, Library.SearchText),
        };
        FullScreenTools.SortDescriptions.Add(new System.ComponentModel.SortDescription(nameof(ToolCardViewModel.Name), System.ComponentModel.ListSortDirection.Ascending));
        FullScreenToolShowcase = new ToolShowcaseViewModel(FullScreenTools, fullScreen: true)
        {
            OpenDetails = card => Tools.OpenDetails(card, FullScreenToolShowcase!),
        };
        Tools.ShowcaseOnScreen = () => IsFullScreenLibrary
            ? (Library.IsAppsTabSelected ? FullScreenToolShowcase : null)
            : (CurrentSection == NavSection.Tools && Tools.IsShowcaseView ? Tools.Showcase : null);
        Tools.ToolUsed += () => FullScreenTools.Refresh();
        Tools.IconsLoaded += () => LibraryUpdated?.Invoke();
        Tools.Tools.CollectionChanged += (_, _) => UpdateFullScreenTools();
        Library.PropertyChanged += (_, e) => { if (e.PropertyName == nameof(LibraryViewModel.SearchText)) FullScreenTools.Refresh(); };
        Tools.ToolsChanged += () =>
        {
            UpdateHotkeys();
            UpdateFullScreenTools();
            LibraryUpdated?.Invoke();
        };
        // Settings > General "Enable Tools" (and Reset to Defaults, which raises every property).
        SettingsVM.PropertyChanged += (s, e) =>
        {
            if (string.IsNullOrEmpty(e.PropertyName) || e.PropertyName == nameof(SettingsViewModel.EnableTools))
            {
                OnToolsEnabledChanged();
            }
            // Settings > Launchers "Show category tabs" (and Reset to Defaults): the tab row follows.
            if (string.IsNullOrEmpty(e.PropertyName) || e.PropertyName == nameof(SettingsViewModel.ShowCategoryTabs))
            {
                Library.RebuildCategories();
            }
        };


        // XAML binds these forwarded property names (SearchText, StatusMessage, TotalGameCount,
        // CanRefreshAllPosters, etc.) against MainViewModel directly - relay Library's/Import's
        // own notifications so those bindings still refresh, the same way SettingsVM's view-mode
        // properties are relayed above.
        Library.PropertyChanged += (s, e) => OnPropertyChanged(e.PropertyName);
        Import.PropertyChanged += (s, e) => OnPropertyChanged(e.PropertyName);
        // The same for the update status the About page binds (UpdateStatusBrush, UpdateStatusIcon, ...).
        Update.PropertyChanged += (s, e) => OnPropertyChanged(e.PropertyName);

        // Lets import/scan completion messages fall back to the floating toast whenever the
        // Library status bar isn't the section on screen (see LibraryViewModel.AnnounceImportResult).
        Library.IsLibraryVisible = () => CurrentSection == NavSection.Library;

        // The tweaks service records what it found on the machine before applying a tweak (prior
        // power plan, prior visual-effects state) into settings so "Put Back" is exact.
        _systemTweaksService = new SystemTweaksService(() => _settings, () => _storageService.SaveSettings(_settings, source: "SystemTweaksService.TweakApplied"));
        // The Settings DLSS card counts and restores games, which only the library knows.
        SettingsVM.Dlss = new DlssSettingsViewModel(_systemTweaksService,
            () => Library.DlssOverrideGameCount, () => Library.RestoreAllDlssOverrides());
        SystemVM = new SystemViewModel(_systemInfoService, _systemTweaksService, _settings, _storageService);
        ActivityVM = new ActivityViewModel(
            ActivityService.Current ?? new ActivityService(_storageService.BaseDirectory, readOnly: true),
            isOnScreen: () => CurrentSection == NavSection.Activity && IsWindowActive?.Invoke() == true,
            settings: _settings,
            saveSettings: () => _storageService.SaveSettings(_settings, source: "ActivityViewModel.Retention"));
        ActivityVM.CanOpenGameNamed = name => FindGameCard(name) != null;
        Library.RequestShowActivity += game =>
        {
            // The same as Activity's "Show only this game": the game's name in the search box, on the tab that lists everything.
            ActivityVM.Tab = ActivityTab.All;
            ActivityVM.SearchText = game;
            CurrentSection = NavSection.Activity;
        };
        ActivityVM.OpenGameNamed = name =>
        {
            if (FindGameCard(name) is { } card) OpenEditGame(card);
        };
        // Play Stats reads the sessions the launcher records; a capture or test run gets one kept in memory.
        PlayStatsVM = new PlayStatsViewModel(
            PlaySessionLog.Current ?? new PlaySessionLog(_storageService.BaseDirectory, readOnly: true),
            library: () => Library.Games.ToList(),
            openGame: card => OpenGameDetails(card));
        Library.RequestShowPlayStats += gameId =>
        {
            CurrentSection = NavSection.PlayStats;
            PlayStatsVM.ShowGameAllTime(gameId);
        };
        Library.PlayStatsHasSessions = () => PlayStatsVM.HasRecordedSessions;
        // Game Details' Open PC Checks: System's PC Checks tab, on Stutter Check.
        Library.RequestShowPcChecks += () =>
        {
            CurrentSection = NavSection.System;
            ShowSystemCardRequested?.Invoke("Stutter Check");
        };
        // A snapshot taken on the UI thread; the per-drive count then runs off it.
        SystemVM.GetLibraryGames = () => Library.Games.Select(card => card.Game).ToList();

        // Navigation Commands
        ToggleSidebarCommand = new RelayCommand(() => IsSidebarExpanded = !IsSidebarExpanded);
        SelectLibraryCommand = new RelayCommand(() => CurrentSection = NavSection.Library);
        SelectSystemCommand = new RelayCommand(() => CurrentSection = NavSection.System);
        SelectToolsCommand = new RelayCommand(() =>
        {
            if (IsToolsEnabled) CurrentSection = NavSection.Tools;
        });
        SelectSettingsCommand = new RelayCommand(() => CurrentSection = NavSection.Settings);
        OpenDiagnosticsSettingsCommand = new RelayCommand(() =>
        {
            SettingsVM.SelectedTab = SettingsCategoryTab.Diagnostics;
            CurrentSection = NavSection.Settings;
            ShowSettingsCardRequested?.Invoke(DiagnosticsCardTitle);
        });
        OpenLibrarySettingsCommand = new RelayCommand(() =>
        {
            SettingsVM.SelectedTab = SettingsCategoryTab.Library;
            CurrentSection = NavSection.Settings;
            ShowSettingsCardRequested?.Invoke(ArtSourcesCardTitle);
        });
        SelectAboutCommand = new RelayCommand(() => CurrentSection = NavSection.About);
        SelectActivityCommand = new RelayCommand(() => CurrentSection = NavSection.Activity);
        SelectPlayStatsCommand = new RelayCommand(() => CurrentSection = NavSection.PlayStats);
        GoToAboutTabCommand = new RelayCommand(tab =>
        {
            if (tab is AboutSubSection target) CurrentAboutSection = target;
        });
        SelectAboutOverviewTabCommand = new RelayCommand(() => CurrentAboutSection = AboutSubSection.Overview);
        SelectAboutKeyFeaturesTabCommand = new RelayCommand(() => CurrentAboutSection = AboutSubSection.KeyFeatures);
        SelectAboutFeedbackTabCommand = new RelayCommand(() => CurrentAboutSection = AboutSubSection.Feedback);
        SelectAboutHelpTopicsTabCommand = new RelayCommand(() => CurrentAboutSection = AboutSubSection.HelpTopics);
        ShowHotkeySettingsCommand = new RelayCommand(() =>
        {
            SettingsVM.SelectedTab = SettingsCategoryTab.Controls;
            CurrentSection = NavSection.Settings;
            ShowSettingsCardRequested?.Invoke(HotkeysCardTitle);
        });
        OpenGitHubCommand = new RelayCommand(() =>
            ShellOpen.Open($"https://github.com/{UpdateService.Repository}", "Main", "the GitHub page"));
        // The Bug Report form itself, with the two versions it asks for already in it.
        OpenBugReportCommand = new RelayCommand(() =>
            ShellOpen.Open(FeedbackLinks.BugReport(), "Main", "GitHub's bug report page"));
        CopySystemInfoCommand = new RelayCommand(() =>
        {
            try
            {
                Clipboard.SetText(BuildDiagnosticReport());
                ReportDiagnosticsStatus("Diagnostic report copied to the clipboard.");
            }
            catch (Exception ex)
            {
                LoggingService.Error("Main", "Failed to copy the diagnostic report to the clipboard", ex);
                ReportDiagnosticsStatus("Couldn't copy the diagnostic report. The log has the details.", problem: true);
            }
        });
        SaveDiagnosticReportCommand = new RelayCommand(() =>
        {
            try
            {
                var dialog = new Microsoft.Win32.SaveFileDialog
                {
                    Title = "Save Diagnostic Report",
                    FileName = $"TrayTrigger-diagnostics-{DateTime.Now:yyyyMMdd-HHmm}.md",
                    Filter = "Markdown (*.md)|*.md|Text (*.txt)|*.txt",
                    DefaultExt = ".md"
                };
                if (FileDialogCloak.Show(dialog) != true) return;
                System.IO.File.WriteAllText(dialog.FileName, BuildDiagnosticReport());
                ReportDiagnosticsStatus($"Diagnostic report saved to {dialog.FileName}");
            }
            catch (Exception ex)
            {
                LoggingService.Error("Main", "Failed to save the diagnostic report", ex);
                ReportDiagnosticsStatus("Couldn't save the diagnostic report. The log has the details.", problem: true);
            }
        });
        ExitApplicationCommand = new RelayCommand(PromptExitApplication);
        ShowWhatsNewCommand = new RelayCommand(() => DialogHost.Current.ShowWhatsNew(null, afterUpdate: false));

        OpenSettingsCommand = new RelayCommand(OpenSettings);
        OpenTaskbarSettingsCommand = new RelayCommand(TrayPromotionService.OpenWindowsTaskbarSettings);

        _launcherService.GameUpdated += Library.OnGameUpdatedFromLauncher;
        _launcherService.SessionStarted += Library.OnSessionStarted;
        _launcherService.SessionEnded += Library.OnSessionEnded;
        _launcherService.SessionSuspendChanged += Library.OnSessionSuspendChanged;
        // A launch that needs the user after it was dispatched (Battle.net couldn't find the game's
        // launch code, or the game never started) - raised on a background thread.
        // With the window out of sight the launch popup carries it; otherwise the tray does.
        _launcherService.LaunchNotice += (game, message) =>
            System.Windows.Application.Current?.Dispatcher.BeginInvoke(() =>
            {
                if (Library.LaunchPopup?.TryShowNotice(LaunchTarget.ForGame(game), message) == true) return;
                NotifyTray("TrayTrigger", message);
            });
        _hotkeyManager.GameHotkeyTriggered += Library.OnGameHotkeyTriggered;
        // All launch hotkeys are registered here, from every section that has them.
        Library.RefreshHotkeys = UpdateHotkeys;
        _hotkeyManager.ToolHotkeyTriggered += id =>
        {
            if (_settings.EnableTools) Tools.OnHotkeyTriggered(id);
        };
        // Loaded before the library, so the first hotkey registration already knows every tool.
        Tools.Load();

        // Started in the tray: no poster is read until the window first opens.
        if (holdPosters) Library.HoldPosters();
        Library.LoadLibrary();
        Import.EnrichLibraryAsync().LogFailures("Library");
        // Steam details saved before tags and age ratings get both, 50 games a call, for Game Details and Smart Search.
        if (_settings.MetadataRefreshInterval != MetadataRefreshInterval.Never)
        {
            var steamIds = Library.Games.Select(c => c.Game.SteamAppId).OfType<string>().ToList();
            Task.Run(() => SteamMetadataService.CatchUpStoreItemsAsync(steamIds)).LogFailures("SteamMetadata");
        }

        if (_settings.AutoScanForGamesOnStartup)
        {
            Import.ScanForGamesAsync(silent: true).LogFailures("ScanForGames");
        }

        if (_storageService.SettingsLoadWarning != null || _storageService.GamesLoadWarning != null || _storageService.ToolsLoadWarning != null)
        {
            string warning = string.Join(" ", new[] { _storageService.SettingsLoadWarning, _storageService.GamesLoadWarning, _storageService.ToolsLoadWarning?.Trim() }
                .Where(w => w != null));
            // Said once in the dialog; kept in Activity & History too, where a report can find it.
            RecordDataFileProblem("Your settings file couldn't be read", _storageService.SettingsLoadWarning, "settings");
            RecordDataFileProblem("Your game library file couldn't be read", _storageService.GamesLoadWarning, "games");
            RecordDataFileProblem("Your tools file couldn't be read", _storageService.ToolsLoadWarning, "tools");
            DialogHost.Current.ShowWarning(null, "Data File Recovered", warning);
        }

        Update.StartBackgroundChecks();
    }

    /// <summary>The Activity &amp; History group for a data file that couldn't be read. The startup
    /// dialog has already said so, so these aren't notified again.</summary>
    public const string DataFileActivityKeyPrefix = "storage.unreadable|";

    private static void RecordDataFileProblem(string text, string? warning, string file)
    {
        if (warning == null) return;
        ActivityService.Add(ActivityLevel.Problem, text, detail: warning.Trim(), groupKey: DataFileActivityKeyPrefix + file);
    }

    // --- NAVIGATION PROPERTIES ---
    public ICommand SelectSystemCommand { get; }

    private bool _isFullScreenLibrary;
    private ICommand? _toggleFullScreenLibrary;

    /// <summary>
    /// The full-screen Library, for a TV or a handheld: the window fills the screen and shows only the games, as Extra
    /// Large posters, and the controller is read (MainWindow.FullScreen, GamepadNavigator). Turned on from the tray, the
    /// Library's full-screen button, F11, the controller's View button or "--fullscreen" ("--couch"); going to another page leaves it.
    /// Not saved: TrayTrigger always starts in its window.
    /// </summary>
    public bool IsFullScreenLibrary
    {
        get => _isFullScreenLibrary;
        set
        {
            if (_isFullScreenLibrary == value) return;
            if (value) CurrentSection = NavSection.Library;
            _isFullScreenLibrary = value;
            Library.Showcase.IsFullScreen = value;
            UpdateFullScreenTools();
            if (value) FullScreenToolShowcase?.StartOver();
            OnPropertyChanged();
        }
    }

    /// <summary>The tools the full-screen Library's Apps tab shows (Show in Full Screen), A to Z.</summary>
    public System.Windows.Data.ListCollectionView FullScreenTools { get; }

    /// <summary>The full-screen Library's Apps tab: <see cref="FullScreenTools"/> as a showcase, most recently opened first.</summary>
    public ToolShowcaseViewModel FullScreenToolShowcase { get; }

    /// <summary>
    /// The Apps tab is in the full-screen Library while Tools is on and at least one tool shows in full screen; the search
    /// box doesn't take it away. Not in the window: the Tools page is there.
    /// </summary>
    private void UpdateFullScreenTools()
    {
        FullScreenTools.Refresh();
        Library.ShowAppsTab = IsFullScreenLibrary && _settings.EnableTools && Tools.Tools.Any(t => ToolCatalog.IsInFullScreen(t.Tool));
    }

    public ICommand ToggleFullScreenLibraryCommand => _toggleFullScreenLibrary ??= new RelayCommand(() => IsFullScreenLibrary = !IsFullScreenLibrary);

    public NavSection CurrentSection
    {
        get => _currentSection;
        set
        {
            if (_currentSection != value)
            {
                var prev = _currentSection;
                _currentSection = value;
                // Another page is a desktop page: the full-screen Library is left for it.
                if (_isFullScreenLibrary && value != NavSection.Library) IsFullScreenLibrary = false;
                OnPropertyChanged();
                OnPropertyChanged(nameof(IsLibraryView));
                OnPropertyChanged(nameof(IsSystemView));
                OnPropertyChanged(nameof(IsSettingsView));
                OnPropertyChanged(nameof(IsAboutView));
                OnPropertyChanged(nameof(IsToolsView));
                OnPropertyChanged(nameof(IsActivityView));
                OnPropertyChanged(nameof(IsPlayStatsView));
                if (_currentSection == NavSection.Activity) ActivityVM.MarkViewed();
                if (_currentSection == NavSection.PlayStats) PlayStatsVM.OnShown();
                if (_currentSection == NavSection.About) { RefreshThisInstall(); RefreshKeyFeatures(); }
                if (_currentSection == NavSection.Tools) Tools.RecheckMissingInBackground().LogFailures("Tools");

                if (_currentSection == NavSection.System)
                {
                    SystemVM.StartTelemetry();
                    // Stutter Check loads the specs and the tweaks as part of its run, so when it is
                    // due (no result yet, or a stale one, and no game running) it is the one load.
                    bool gameRunning = _launcherService.GetActiveSessions().Count > 0;
                    if (SystemViewModel.ShouldRunStutterCheck(SystemVM.LastStutterRunUtc, DateTime.UtcNow, gameRunning, SystemViewModel.StutterCheckMaxAge))
                    {
                        SystemVM.RunStutterCheckIfDueAsync(gameRunning).LogFailures("StutterCheck");
                    }
                    else
                    {
                        if (!SystemVM.HasSpecs)
                        {
                            SystemVM.LoadHardwareSpecsAsync().LogFailures("System");
                        }
                        if (SystemVM.TotalTweakCount == 0)
                        {
                            SystemVM.LoadTweaksAsync().LogFailures("System");
                        }
                    }
                }
                else if (prev == NavSection.System)
                {
                    SystemVM.StopTelemetry();
                }

                if (_currentSection == NavSection.Settings)
                {
                    SettingsVM.ReconcileStartWithWindows();
                }

                if (_currentSection == NavSection.Settings) RefreshLaunchHotkeys();

                ResetPageOnLeave(prev);
            }
        }
    }

    /// <summary>Raised after a searchable page has been left and reset, so the window can send it back to the top.</summary>
    public event Action<NavSection>? PageLeft;

    /// <summary>
    /// A page with a search or filter is left as a clean one: no text in the box. Settings, About and System
    /// (the pages with tabs) also go back to their first tab (About: All) and, the window's part, scroll to the top. A search or filter
    /// is a quick lookup, so it doesn't wait for you; coming back by the sidebar opens the page afresh. A link
    /// that sends you to a page sets its text after this, as it comes in. The category tab, sort and view
    /// mode are settings you chose, not a lookup, and stay.
    /// </summary>
    private void ResetPageOnLeave(NavSection page)
    {
        switch (page)
        {
            case NavSection.Settings:
                SettingsVM.SettingsSearchText = string.Empty;
                SettingsVM.SelectedTab = SettingsCategoryTab.General;
                break;
            case NavSection.About:
                AboutSearchText = string.Empty;
                CurrentAboutSection = AboutSubSection.Overview;
                break;
            case NavSection.System:
                SystemVM.SystemSearchText = string.Empty;
                SystemVM.CurrentSubSection = SystemSubSection.HardwareSpecs;
                break;
            case NavSection.Library:
                if (SearchText.Length > 0) SearchText = string.Empty;
                return;
            case NavSection.Tools:
                if (Tools.SearchText.Length > 0) Tools.SearchText = string.Empty;
                return;
            case NavSection.Activity:
                if (ActivityVM.SearchText.Length > 0) ActivityVM.SearchText = string.Empty;
                return;
            case NavSection.PlayStats:
                // The range you chose stays; the period goes back to today's when you return (PlayStatsViewModel.OnShown).
                break;
            default:
                return;
        }
        PageLeft?.Invoke(page);
    }

    public bool IsLibraryView => CurrentSection == NavSection.Library;
    public bool IsSystemView => CurrentSection == NavSection.System;
    public bool IsSettingsView => CurrentSection == NavSection.Settings;
    public bool IsAboutView => CurrentSection == NavSection.About;
    public bool IsToolsView => CurrentSection == NavSection.Tools;
    public bool IsActivityView => CurrentSection == NavSection.Activity;
    public ICommand SelectActivityCommand { get; }
    public bool IsPlayStatsView => CurrentSection == NavSection.PlayStats;
    public ICommand SelectPlayStatsCommand { get; }
    /// <summary>Play Stats: how much you played and what. See <see cref="PlayStatsViewModel"/>.</summary>
    public PlayStatsViewModel PlayStatsVM { get; }
    /// <summary>Whether the main window is visible and in front. Set by App; Activity &amp; History
    /// treats what arrives while it's on screen as seen.</summary>
    public Func<bool>? IsWindowActive { get; set; }
    /// <summary>Settings > General "Enable Tools": the sidebar button, the page, and (with its own option) the tray submenu.</summary>
    public bool IsToolsEnabled => _settings.EnableTools;
    public ToolsViewModel Tools { get; }
    public ICommand SelectToolsCommand { get; }

    private void OnToolsEnabledChanged()
    {
        OnPropertyChanged(nameof(IsToolsEnabled));
        UpdateFullScreenTools();
        if (!IsToolsEnabled && CurrentSection == NavSection.Tools)
        {
            CurrentSection = NavSection.Library;
        }
        UpdateHotkeys();
        LibraryUpdated?.Invoke();
    }

    public bool IsSidebarExpanded
    {
        get => _isSidebarExpanded;
        set
        {
            if (_isSidebarExpanded != value)
            {
                _isSidebarExpanded = value;
                _settings.IsSidebarExpanded = value;
                OnPropertyChanged();
                OnPropertyChanged(nameof(SidebarWidth));
                OnPropertyChanged(nameof(SidebarToggleName));
                OnPropertyChanged(nameof(SidebarToggleChevron));
                SettingsVM.AutoSaveSettings();
            }
        }
    }

    public double SidebarWidth => IsSidebarExpanded ? 190 : 60;
    public string SidebarToggleName => IsSidebarExpanded ? "Collapse Sidebar" : "Expand Sidebar";
    public string SidebarToggleChevron => IsSidebarExpanded ? Glyphs.ChevronLeft : Glyphs.ChevronRight;

    public ICommand ToggleSidebarCommand { get; }
    public ICommand SelectLibraryCommand { get; }
    public ICommand SelectSettingsCommand { get; }
    public ICommand OpenDiagnosticsSettingsCommand { get; }
    /// <summary>Settings › Library &amp; Art, where the SteamGridDB and RAWG keys are entered.</summary>
    public ICommand OpenLibrarySettingsCommand { get; }
    public ICommand SelectAboutCommand { get; }

    /// <summary>About > Overview environment strip: the real runtime this build is on.</summary>
    public string RuntimeDisplay => $".NET {Environment.Version.Major}.{Environment.Version.Minor} · {System.Runtime.InteropServices.RuntimeInformation.ProcessArchitecture}";

    /// <summary>About > Overview environment strip: "Windows 11 Pro 24H2 (build 26200)". Read
    /// synchronously from the registry so it is right on first paint, unlike the async telemetry.
    /// Windows 11 still reports ProductName "Windows 10 ..." there, hence the build-number fix-up.</summary>
    public string OsDisplay
    {
        get
        {
            try
            {
                using var key = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion");
                string product = key?.GetValue("ProductName") as string ?? "Windows";
                string display = key?.GetValue("DisplayVersion") as string ?? "";
                string build = key?.GetValue("CurrentBuild") as string ?? "";
                if (int.TryParse(build, out int b) && b >= 22000) product = product.Replace("Windows 10", "Windows 11");
                return $"{product} {display} (build {build})".Replace("  ", " ").Trim();
            }
            catch (Exception ex)
            {
                LoggingService.Swallowed("Diagnostics", ex, "reading the Windows version");
                return Environment.OSVersion.VersionString;
            }
        }
    }

    /// <summary>Search results take About to a card's tab (see Views/CardSearch); on All the card is already on screen.</summary>
    public ICommand GoToAboutTabCommand { get; }
    public ICommand SelectAboutOverviewTabCommand { get; }
    public ICommand SelectAboutKeyFeaturesTabCommand { get; }
    public ICommand SelectAboutFeedbackTabCommand { get; }
    public ICommand SelectAboutHelpTopicsTabCommand { get; }
    /// <summary>Settings > Controls on the card that holds TrayTrigger's own hotkeys, not just its tab.</summary>
    public ICommand ShowHotkeySettingsCommand { get; }

    /// <summary>The heading of the Settings > Controls card with the window, tray menu, suspend and last-played hotkeys (Views/SettingsView.xaml).</summary>
    public const string HotkeysCardTitle = "Hotkeys";

    /// <summary>The heading of the first card on Settings > Diagnostics &amp; Storage, which About's "Open Diagnostics &amp; Storage" shows.</summary>
    public const string DiagnosticsCardTitle = "Diagnostic Logging & Traces";

    /// <summary>The heading of the Settings card with the SteamGridDB and RAWG keys, which the keys reminder's "Open Settings" shows.</summary>
    public const string ArtSourcesCardTitle = "Art & Info Sources";

    /// <summary>Asks the window to show the Settings card with this heading, outlined, as choosing it in Search everything does.</summary>
    public event Action<string>? ShowSettingsCardRequested;
    public ICommand OpenGitHubCommand { get; }
    public ICommand OpenBugReportCommand { get; }
    public ICommand CopySystemInfoCommand { get; }

    /// <summary>The report buttons are on About and on Settings > Diagnostics &amp; Storage, and
    /// each page has its own status line: say it on both, so whichever is showing has it.</summary>
    private void ReportDiagnosticsStatus(string message, bool problem = false)
    {
        if (problem)
        {
            Library.ShowProblem(message);
            SettingsVM.ShowProblem(message);
            return;
        }
        Library.StatusMessage = message;
        SettingsVM.StatusMessage = message;
    }
    public ICommand SaveDiagnosticReportCommand { get; }

    /// <summary>
    /// Everything a bug report needs, from the app's own state plus a machine probe - see
    /// <see cref="DiagnosticReportService"/>. Tweak state is read live, which costs a registry
    /// walk; fine for a button press.
    /// </summary>
    private string BuildDiagnosticReport()
    {
        var launchers = new List<DiagnosticReportService.LauncherStatus>
        {
            new("Steam", _settings.SteamIntegrationEnabled, Try(() => _steamScannerService.GetSteamInstallPath() != null)),
            new("GOG Galaxy", _settings.GogIntegrationEnabled, Try(() => _gogScannerService.GetGalaxyClientPath() != null)),
            new("EA app", _settings.EaIntegrationEnabled, Try(() => _eaScannerService.IsEaAppInstalled())),
            new("Epic Games", _settings.EpicIntegrationEnabled, Try(() => _epicScannerService.IsEpicLauncherInstalled())),
            new("Ubisoft Connect", _settings.UbisoftIntegrationEnabled, Try(() => _ubisoftScannerService.IsUbisoftConnectInstalled())),
            new("Xbox / PC Game Pass", _settings.XboxIntegrationEnabled, null),
            new("Battle.net", _settings.BattleNetIntegrationEnabled, Try(() => _battleNetScannerService.IsClientInstalled())),
            new("Rockstar Games Launcher", _settings.RockstarIntegrationEnabled, Try(() => _rockstarScannerService.IsRockstarLauncherInstalled())),
            new("Amazon Games", _settings.AmazonIntegrationEnabled, Try(() => _amazonScannerService.IsAmazonGamesInstalled())),
            new("itch.io", _settings.ItchIntegrationEnabled, Try(() => ItchScannerService.IsItchAppInstalled())),
        };

        var sessions = _launcherService.GetActiveSessions()
            .Select(s => new DiagnosticReportService.SessionStatus(s.Game.Name, s.PlatformLabel, s.GameStarted))
            .ToList();

        IReadOnlyList<string>? appliedTweaks = null;
        try
        {
            appliedTweaks = _systemTweaksService.GetAllTweaks()
                .Where(t => t.IsOptimal && !t.IsInformational)
                .Select(t => t.Name)
                .ToList();
        }
        catch (Exception ex)
        {
            LoggingService.Verbose("Main", $"Tweak state unavailable for the diagnostic report: {ex.Message}");
        }

        bool startedMinimized = Environment.GetCommandLineArgs().Any(a => a.Equals("--minimized", StringComparison.OrdinalIgnoreCase));

        return DiagnosticReportService.Build(new DiagnosticReportService.Inputs
        {
            Settings = _settings,
            Games = Games.Select(g => g.Game).ToList(),
            Launchers = launchers,
            Sessions = sessions,
            AppliedTweaks = appliedTweaks,
            StutterCheck = SystemVM.StutterReportLines,
            GamingCheck = SystemVM.GamingReportLines,
            TrayPromotionStatus = SettingsVM.TrayPromotionStatus,
            DataDirectory = _storageService.BaseDirectory,
            CacheDirectory = _storageService.LocalCacheDirectory,
            LogPath = LoggingService.LogFilePath,
            AppVersion = UpdateService.CurrentVersionDisplay,
            StartedMinimized = startedMinimized
        });

        static bool? Try(Func<bool> probe)
        {
            try { return probe(); } catch (Exception ex) { LoggingService.Swallowed("Diagnostics", ex, "probing for a launcher"); return null; }
        }
    }
    public ICommand CheckForUpdatesCommand => Update.CheckForUpdatesCommand;
    public ICommand ExitApplicationCommand { get; }
    public ICommand ShowWhatsNewCommand { get; }

    // --- ABOUT SUB-SECTIONS ---
    // Opens on Overview: one tab at a time, as Settings and System do.
    private AboutSubSection _currentAboutSection = AboutSubSection.Overview;
    public AboutSubSection CurrentAboutSection
    {
        get => _currentAboutSection;
        set
        {
            if (_currentAboutSection != value)
            {
                _currentAboutSection = value;
                OnPropertyChanged();
                OnPropertyChanged(nameof(IsAboutOverviewTab));
                OnPropertyChanged(nameof(IsAboutKeyFeaturesTab));
                OnPropertyChanged(nameof(IsAboutFeedbackTab));
                OnPropertyChanged(nameof(IsAboutHelpTopicsTab));
                OnPropertyChanged(nameof(ShowAboutOverviewSection));
                OnPropertyChanged(nameof(ShowAboutKeyFeaturesSection));
                OnPropertyChanged(nameof(ShowNewFeaturesSection));
                if (IsAboutKeyFeaturesTab) RefreshKeyFeatures();
                OnPropertyChanged(nameof(ShowAboutFeedbackSection));
                OnPropertyChanged(nameof(ShowAboutHelpTopicsSection));
            }
        }
    }

    private string _aboutSearchText = string.Empty;
    /// <summary>
    /// The About page's card search (see Views/CardSearch). Like Settings' search, it searches the
    /// selected tab and stays as you switch tabs.
    /// </summary>
    public string AboutSearchText
    {
        get => _aboutSearchText;
        set => SetProperty(ref _aboutSearchText, value ?? string.Empty);
    }

    public bool IsAboutOverviewTab => CurrentAboutSection == AboutSubSection.Overview;
    public bool IsAboutKeyFeaturesTab => CurrentAboutSection == AboutSubSection.KeyFeatures;
    public bool IsAboutFeedbackTab => CurrentAboutSection == AboutSubSection.Feedback;
    public bool IsAboutHelpTopicsTab => CurrentAboutSection == AboutSubSection.HelpTopics;

    public bool ShowAboutOverviewSection => CurrentAboutSection == AboutSubSection.Overview;
    public bool ShowAboutKeyFeaturesSection => CurrentAboutSection == AboutSubSection.KeyFeatures;
    public bool ShowAboutFeedbackSection => CurrentAboutSection == AboutSubSection.Feedback;
    public bool ShowAboutHelpTopicsSection => CurrentAboutSection == AboutSubSection.HelpTopics;

    // --- APPLICATION VERSION & UPDATES (forwarded to UpdateCoordinator) ---

    public string AppVersionDisplay => Update.AppVersionDisplay;

    /// <summary>About tab's "Help Topics" card: every embedded help topic, grouped by section.</summary>
    public IReadOnlyList<HelpTopicGroup> HelpTopicIndex { get; } = HelpContentService.GetIndex();

    public string UpdateStatusBadgeText => Update.UpdateStatusBadgeText;

    public string UpdateStatusIcon => Update.UpdateStatusIcon;
    public Brush UpdateStatusBrush => Update.UpdateStatusBrush;
    public Task CheckForUpdatesAsync(bool interactive) => Update.CheckForUpdatesAsync(interactive);

    // --- LIBRARY & SEARCH PROPERTIES (forwarded to LibraryViewModel) ---
    public string SearchText
    {
        get => Library.SearchText;
        set => Library.SearchText = value;
    }

    public string SelectedCategory
    {
        get => Library.SelectedCategory;
        set => Library.SelectedCategory = value;
    }

    public string SelectedSortOption
    {
        get => Library.SelectedSortOption;
        set => Library.SelectedSortOption = value;
    }

    public bool IsUndoToastVisible
    {
        get => Library.IsUndoToastVisible;
        set => Library.IsUndoToastVisible = value;
    }

    public string UndoToastMessage
    {
        get => Library.UndoToastMessage;
        set => Library.UndoToastMessage = value;
    }

    /// <summary>The Undo toast's icon: a bin after a removal, copy after Copy Settings.</summary>
    public string UndoToastGlyph => Library.UndoToastGlyph;

    public bool IsLaunchToastVisible
    {
        get => Library.IsLaunchToastVisible;
        set => Library.IsLaunchToastVisible = value;
    }

    public string LaunchToastMessage
    {
        get => Library.LaunchToastMessage;
        set => Library.LaunchToastMessage = value;
    }

    public string LaunchToastIcon => Library.LaunchToastIcon;

    public string StatusMessage
    {
        get => Library.StatusMessage;
        set => Library.StatusMessage = value;
    }

    /// <summary>The Library status line says something didn't happen (relayed from Library.PropertyChanged).</summary>
    public bool StatusIsProblem => Library.StatusIsProblem;

    public int TotalGameCount => Library.TotalGameCount;
    public string TotalGameCountDisplay => Library.TotalGameCountDisplay;

    public ICommand AddGameCommand => Import.AddGameCommand;
    public ICommand AddFolderCommand => Import.AddFolderCommand;
    public ICommand OpenScanForGamesCommand => Import.OpenScanForGamesCommand;
    public ICommand RefreshAllPostersCommand => Import.RefreshAllPostersCommand;
    public ICommand OpenSettingsCommand { get; }
    public ICommand OpenTaskbarSettingsCommand { get; }
    public ICommand RefreshCategoriesCommand => Library.RefreshCategoriesCommand;
    public ICommand UndoRemoveCommand => Library.UndoRemoveCommand;
    public ICommand DismissUndoToastCommand => Library.DismissUndoToastCommand;
    public ICommand DismissLaunchToastCommand => Library.DismissLaunchToastCommand;

    // Multi-select / batch editing - see LibraryViewModel. Property change notifications are
    // relayed generically from Library.PropertyChanged above.
    public bool HasSelection => Library.HasSelection;
    public int SelectedCount => Library.SelectedCount;
    public string SelectionSummary => Library.SelectionSummary;
    public string SelectionHint => Library.SelectionHint;
    public bool BatchAllFavorite => Library.BatchAllFavorite;
    public bool BatchAllHidden => Library.BatchAllHidden;
    public string BatchFavoriteLabel => Library.BatchFavoriteLabel;
    public string BatchHideLabel => Library.BatchHideLabel;
    public void ClearSelection() => Library.ClearSelection();
    public ICommand SelectAllCommand => Library.SelectAllCommand;
    public ICommand ClearSelectionCommand => Library.ClearSelectionCommand;
    public ICommand BatchFavoriteCommand => Library.BatchFavoriteCommand;
    public ICommand BatchHideCommand => Library.BatchHideCommand;
    public ICommand BatchChangeCategoryCommand => Library.BatchChangeCategoryCommand;
    public ICommand BatchRemoveCommand => Library.BatchRemoveCommand;
    public ICommand BatchSetProfileCommand => Library.BatchSetProfileCommand;
    public ICommand BatchRefreshMetadataCommand => Library.BatchRefreshMetadataCommand;
    public bool BatchProfileIsOff => Library.BatchProfileIsOff;
    public bool BatchProfileIsOptimized => Library.BatchProfileIsOptimized;
    public bool BatchProfileIsAggressive => Library.BatchProfileIsAggressive;
    public ICommand BatchCopySettingsCommand => Library.BatchCopySettingsCommand;
    public ICommand BatchResetSettingsCommand => Library.BatchResetSettingsCommand;
    public ICommand BatchRunAsAdminCommand => Library.BatchRunAsAdminCommand;
    public ICommand BatchCloseLauncherCommand => Library.BatchCloseLauncherCommand;
    public ICommand BatchSetCpuAffinityCommand => Library.BatchSetCpuAffinityCommand;
    public bool BatchAllRunAsAdmin => Library.BatchAllRunAsAdmin;
    public bool BatchAllCloseLauncher => Library.BatchAllCloseLauncher;
    public ICommand BatchDlssOverrideCommand => Library.BatchDlssOverrideCommand;
    public bool BatchAllDlssOverrideOn => Library.BatchAllDlssOverrideOn;
    /// <summary>Hides the batch menu's DLSS Override on a PC with no NVIDIA driver, as the
    /// single-game menu hides its own.</summary>
    public bool HasNvidiaDriver => GameCardViewModel.NvidiaDriverPresent;
    public bool BatchCpuAffinityIsDefault => Library.BatchCpuAffinityIsDefault;
    public bool BatchCpuAffinityIsAuto => Library.BatchCpuAffinityIsAuto;
    public bool BatchCpuAffinityIsPerformanceCores => Library.BatchCpuAffinityIsPerformanceCores;
    public bool BatchCpuAffinityIsVCache => Library.BatchCpuAffinityIsVCache;
    public bool BatchCpuAffinityIsFrequency => Library.BatchCpuAffinityIsFrequency;
    public bool BatchCpuAffinityIsOneCcd => Library.BatchCpuAffinityIsOneCcd;

    /// <summary>
    /// Which CPU Cores items the batch menu shows on this PC. The submenu is hidden on a CPU with
    /// nothing to choose, where every item would be a no-op. See <see cref="CpuCoreMenu"/>.
    /// </summary>
    public CpuCoreMenu CpuCores => CpuCoreMenu.ForThisPc;

    public void LoadLibrary() => Library.LoadLibrary();
    public GameCardViewModel CreateCardViewModel(GameEntry game, bool deferHeavyInit = false) => Library.CreateCardViewModel(game, deferHeavyInit);
    public void OpenGameDetails(GameCardViewModel card) => Library.OpenGameDetails(card);
    // Two overloads rather than one optional parameter: this one is passed as an Action<GameCardViewModel> (a method group).
    public void LaunchGame(GameCardViewModel card) => Library.LaunchGame(card);
    public void LaunchGame(GameCardViewModel card, bool withoutChanges) => Library.LaunchGame(card, withoutChanges);
    public void RelocateGame(GameCardViewModel card) => Library.RelocateGame(card);
    public void ChangeGameIcon(GameCardViewModel card) => Library.ChangeGameIcon(card);
    public void ChangeGameCover(GameCardViewModel card) => Library.ChangeGameCover(card);
    public void EditSteamAppId(GameCardViewModel card) => Library.EditSteamAppId(card);
    public Task UpdateGameSteamAppIdAsync(GameCardViewModel card, string? newAppId) => Library.UpdateGameSteamAppIdAsync(card, newAppId);
    public Task RefreshGameMetadataAsync(GameCardViewModel card) => Library.RefreshGameMetadataAsync(card);
    public void ApplyRename(GameCardViewModel card, string newName) => Library.ApplyRename(card, newName);
    public void ApplyCategory(GameCardViewModel card, string newCategory) => Library.ApplyCategory(card, newCategory);
    public void ApplyCategoryToMany(List<GameCardViewModel> cards, string newCategory) => Library.ApplyCategoryToMany(cards, newCategory);
    public void SelectAllVisible() => Library.SelectAllVisible();
    public void SetCardSelected(GameCardViewModel card, bool selected) => Library.SetCardSelected(card, selected);
    public void DeleteGame(GameCardViewModel card) => Library.DeleteGame(card);
    public void UndoRemove() => Library.UndoRemove();
    /// <summary>Ends the Library's and Tools' undo windows now, as when they lapse: the removed games' cached files go.</summary>
    public void FinalizePendingRemoval()
    {
        Library.FinalizePendingRemoval();
        Tools.FinalizePendingRemoval();
    }

    // --- Forwarded to ImportCoordinator ---
    public bool IsRefreshingAllPosters => Import.IsRefreshingAllPosters;
    public bool CanRefreshAllPosters => Import.CanRefreshAllPosters;
    public Task RefreshAllPostersAsync(IProgress<string>? progress = null) => Import.RefreshAllPostersAsync(progress);
    public Task EnrichLibraryAsync() => Import.EnrichLibraryAsync();
    /// <summary>A drop while the Tools page is showing adds tools, never games.</summary>
    public void HandleFileDrop(string[] files)
    {
        if (CurrentSection == NavSection.Tools && IsToolsEnabled)
        {
            Tools.HandleDrop(files);
            return;
        }
        Import.HandleFileDrop(files);
    }
    public Task HandleFileDropAsync(string[] files)
    {
        if (CurrentSection == NavSection.Tools && IsToolsEnabled)
        {
            Tools.HandleDrop(files);
            return Task.CompletedTask;
        }
        return Import.HandleFileDropAsync(files);
    }
    public Task ProcessFolderAddBatchAsync(List<string> folderPaths) => Import.ProcessFolderAddBatchAsync(folderPaths);
    public void ProcessFolderAdd(string folderPath) => Import.ProcessFolderAdd(folderPath);
    public Task ProcessFolderAddAsync(string folderPath) => Import.ProcessFolderAddAsync(folderPath);
    public void ImportBatchGames(List<GameCandidate> candidates) => Import.ImportBatchGames(candidates);
    public Task ImportBatchGamesAsync(List<GameCandidate> candidates) => Import.ImportBatchGamesAsync(candidates);
    public void AddCandidate(GameCandidate candidate) => Import.AddCandidate(candidate);
    public Task AddCandidateAsync(GameCandidate candidate) => Import.AddCandidateAsync(candidate);
    public void ImportSteamGames(List<DiscoveredSteamGame> discoveredGames) => Import.ImportSteamGames(discoveredGames);
    public Task ImportSteamGamesAsync(List<DiscoveredSteamGame> discoveredGames) => Import.ImportSteamGamesAsync(discoveredGames);
    public void ImportGogGames(List<DiscoveredGogGame> discoveredGames) => Import.ImportGogGames(discoveredGames);
    public Task ImportGogGamesAsync(List<DiscoveredGogGame> discoveredGames) => Import.ImportGogGamesAsync(discoveredGames);
    public void ImportEaGames(List<DiscoveredEaGame> discoveredGames) => Import.ImportEaGames(discoveredGames);
    public Task ImportEaGamesAsync(List<DiscoveredEaGame> discoveredGames) => Import.ImportEaGamesAsync(discoveredGames);
    public void ImportEpicGames(List<DiscoveredEpicGame> discoveredGames) => Import.ImportEpicGames(discoveredGames);
    public Task ImportEpicGamesAsync(List<DiscoveredEpicGame> discoveredGames) => Import.ImportEpicGamesAsync(discoveredGames);
    public void ImportUbisoftGames(List<DiscoveredUbisoftGame> discoveredGames) => Import.ImportUbisoftGames(discoveredGames);
    public Task ImportUbisoftGamesAsync(List<DiscoveredUbisoftGame> discoveredGames) => Import.ImportUbisoftGamesAsync(discoveredGames);
    public void ImportXboxGames(List<DiscoveredXboxGame> discoveredGames) => Import.ImportXboxGames(discoveredGames);
    public Task ImportXboxGamesAsync(List<DiscoveredXboxGame> discoveredGames) => Import.ImportXboxGamesAsync(discoveredGames);
    public void ImportBattleNetGames(List<DiscoveredBattleNetGame> discoveredGames) => Import.ImportBattleNetGames(discoveredGames);
    public Task ImportBattleNetGamesAsync(List<DiscoveredBattleNetGame> discoveredGames) => Import.ImportBattleNetGamesAsync(discoveredGames);    public Task ImportScanResultsAsync(List<DiscoveredSteamGame> steamGames, List<DiscoveredGogGame> gogGames, List<DiscoveredEaGame> eaGames, List<DiscoveredEpicGame> epicGames, List<DiscoveredUbisoftGame> ubisoftGames, List<DiscoveredXboxGame> xboxGames, List<DiscoveredBattleNetGame> battleNetGames, List<DiscoveredRockstarGame> rockstarGames, List<DiscoveredAmazonGame> amazonGames, List<DiscoveredItchGame> itchGames, List<GameCandidate> folderCandidates) => Import.ImportScanResultsAsync(steamGames, gogGames, eaGames, epicGames, ubisoftGames, xboxGames, battleNetGames, rockstarGames, amazonGames, itchGames, folderCandidates);
    public bool IsScanLocation(string path) => Import.IsScanLocation(path);

    public void IgnoreGamePath(string exePath, string name)
    {
        Import.IgnoreGamePath(exePath, name);
        // Import mutates the same AppSettings.IgnoredGamePaths list SettingsVM displays in its
        // own management list - see the matching comment on AddManualScanLocationIfNew above.
        SettingsVM.RefreshIgnoredGamePaths();
    }

    /// <summary>Ignores a folder-scan candidate by platform ID when it resolved to a launcher
    /// game, by exe path otherwise - see ImportCoordinator.IgnoreCandidate.</summary>
    public void IgnoreCandidate(GameCandidate candidate)
    {
        Import.IgnoreCandidate(candidate);
        SettingsVM.RefreshIgnoredGamePaths();
    }

    public void IgnoreSteamGame(string appId, string name)
    {
        Import.IgnoreSteamGame(appId, name);
        SettingsVM.RefreshIgnoredGamePaths();
    }

    public void IgnoreGogGame(string gameId, string name)
    {
        Import.IgnoreGogGame(gameId, name);
        SettingsVM.RefreshIgnoredGamePaths();
    }

    public void IgnoreEaGame(string contentId, string name)
    {
        Import.IgnoreEaGame(contentId, name);
        SettingsVM.RefreshIgnoredGamePaths();
    }

    public void IgnoreEpicGame(string appName, string name)
    {
        Import.IgnoreEpicGame(appName, name);
        SettingsVM.RefreshIgnoredGamePaths();
    }

    public void IgnoreUbisoftGame(string gameId, string name)
    {
        Import.IgnoreUbisoftGame(gameId, name);
        SettingsVM.RefreshIgnoredGamePaths();
    }

    public void IgnoreXboxGame(string aumid, string name)
    {
        Import.IgnoreXboxGame(aumid, name);
        SettingsVM.RefreshIgnoredGamePaths();
    }

    public void IgnoreBattleNetGame(string uid, string name)
    {
        Import.IgnoreBattleNetGame(uid, name);
        SettingsVM.RefreshIgnoredGamePaths();
    }

    public void IgnoreRockstarGame(string gameId, string name)
    {
        Import.IgnoreRockstarGame(gameId, name);
        SettingsVM.RefreshIgnoredGamePaths();
    }

    public void IgnoreAmazonGame(string gameId, string name)
    {
        Import.IgnoreAmazonGame(gameId, name);
        SettingsVM.RefreshIgnoredGamePaths();
    }

    public void IgnoreItchGame(string gameId, string name)
    {
        Import.IgnoreItchGame(gameId, name);
        SettingsVM.RefreshIgnoredGamePaths();
    }

    public void AddManualScanLocationIfNew(string path)
    {
        Import.AddManualScanLocationIfNew(path);
        // Import mutates the same AppSettings.ScanLocations list SettingsVM displays, but
        // SettingsVM's own ObservableCollection only refreshes itself - it has no way to know
        // about a change made from outside it, so it has to be told explicitly here.
        SettingsVM.RefreshScanLocations();
    }

    private void PromptExitApplication()
    {
        Window? owner = WindowHelper.ActiveOwner();
        var choice = DialogHost.Current.PromptExitAction(owner);

        if (choice == DialogResultOption.Primary)
        {
            RequestExitApplication?.Invoke();
        }
        else if (choice == DialogResultOption.Secondary)
        {
            RequestMinimizeToTray?.Invoke();
        }
    }

    private void OpenSettings()
    {
        CurrentSection = NavSection.Settings;
    }

    /// <summary>
    /// The editor for one game, as Game Details' Settings tab hosts it. Built here because it needs what
    /// only the main view model holds: the settings, the scripts folder, and the System page's tweaks.
    /// </summary>
    public GameEditViewModel CreateGameEditViewModel(GameEntry game) => new(
        game,
        Categories,
        _iconExtractorService,
        steamGridDbApiKey: SettingsVM.SteamGridDbApiKeyOrNull,
        minConfidence: _settings.OnlineMatchConfidenceThreshold,
        scriptsEnabled: _settings.EnableGameScripts,
        scriptDefaults: _settings.ScriptDefaults,
        scriptLibrary: new ScriptLibraryService(_storageService.BaseDirectory),
        profileTweaks: SystemVM.EnabledTweaksFor,
        // A DLSS apply changes the driver there and then, so its record must reach disk there and then
        // too - not on Save Changes, which the player may never press.
        persistLibrary: () => Library.SaveGamesOnly(),
        // The Enable scripts switch in the Scripts notice: the Settings switch itself, saved and set up at once.
        setScriptsEnabled: on => SettingsVM.EnableGameScripts = on,
        // Collections live on the games; the library adds and removes them so its tabs and the tools limited to one follow.
        knownCollections: Library.CollectionNames(),
        validateNewCollection: Library.ValidateNewCollectionName,
        validateNewCategory: Library.ValidateNewCategoryName,
        applyCollections: (g, add, remove) =>
        {
            var card = Library.Games.FirstOrDefault(c => ReferenceEquals(c.Game, g));
            if (card != null) Library.ApplyCollections([card], add, remove);
            else g.Collections = (g.Collections ?? new List<string>())
                .Where(c => !remove.Contains(c, StringComparer.OrdinalIgnoreCase))
                .Concat(add).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        });

    // --- Forwarded to LibraryViewModel ---
    public void SaveLibrary([CallerMemberName] string callerMember = "", [CallerFilePath] string callerFile = "") => Library.SaveLibrary(callerMember, callerFile);
    /// <summary>Registers the window hotkey and every launch hotkey. The single place registration happens.</summary>
    /// <remarks>Tool hotkeys register only while Tools is on. While it is off they stay reserved, so a
    /// game can't take one and break it when Tools comes back; one that still fails is reported on the Tools page.</remarks>
    public void UpdateHotkeys()
    {
        bool toolsOn = _settings.EnableTools;
        var failed = _hotkeyManager.RegisterHotkeys(
            _settings.GlobalManageHotkey,
            toolsOn ? Library.HotkeyBindings.Concat(Tools.HotkeyBindings) : Library.HotkeyBindings,
            reserved: toolsOn ? null : Tools.HotkeyBindings,
            trayMenuHotkeyStr: _settings.TrayMenuHotkey,
            suspendHotkeyStr: _settings.SuspendGameHotkey,
            lastPlayedHotkeyStr: _settings.LaunchLastPlayedHotkey);

        var failedTools = failed.Where(b => b.Kind == HotkeyOwnerKind.Tool).ToList();
        Tools.SetInactiveHotkeys(failedTools.Select(b => b.OwnerId).ToHashSet());
        string? warning = failedTools.Count switch
        {
            0 => null,
            1 => $"The hotkey {failedTools[0].Hotkey} for \"{failedTools[0].OwnerName}\" isn't active: it's already in use.",
            _ => $"{failedTools.Count} tool hotkeys aren't active: they're already in use."
        };
        if (warning != null)
        {
            Tools.ShowProblem(warning);
        }
        else if (_toolHotkeyWarning != null && Tools.StatusMessage == _toolHotkeyWarning)
        {
            // The clash is gone: don't leave the old warning on the Tools page.
            Tools.StatusMessage = string.Empty;
        }
        _toolHotkeyWarning = warning;

        _inactiveHotkeyOwners = failed.Select(b => b.OwnerId).ToHashSet();
        // Opening Settings rebuilds the list; only a change made from its own links (an editor) needs it now.
        if (CurrentSection == NavSection.Settings) RefreshLaunchHotkeys();
    }

    /// <summary>The owners whose launch hotkey Windows refused at the last registration, so Settings > Controls can say which don't work.</summary>
    private HashSet<string> _inactiveHotkeyOwners = [];

    /// <summary>Settings > Controls: every game's and tool's hotkey, each opening its editor. Tool hotkeys are left out while Tools is off, as they aren't registered then.</summary>
    public ObservableCollection<LaunchHotkeyRow> LaunchHotkeys { get; } = [];
    public bool HasLaunchHotkeys => LaunchHotkeys.Count > 0;

    private void RefreshLaunchHotkeys()
    {
        // Only those with a hotkey get a command: this runs on every library change, and most games have none.
        var items = Library.Games
            .Where(g => !string.IsNullOrWhiteSpace(g.Game.Hotkey))
            .Select(g => (HotkeyBinding.ForGame(g.Game), (ICommand)new RelayCommand(() => Library.ShowGameHotkey(g))))
            .Concat(_settings.EnableTools
                ? Tools.Tools
                    .Where(t => !string.IsNullOrWhiteSpace(t.Tool.Hotkey))
                    .Select(t => (ToolCatalog.HotkeyBindingFor(t.Tool), (ICommand)new RelayCommand(() => Tools.Edit(t, showHotkey: true))))
                : []);
        var rows = LaunchHotkeyRow.Build(items, _inactiveHotkeyOwners);
        LaunchHotkeys.Clear();
        foreach (var row in rows) LaunchHotkeys.Add(row);
        OnPropertyChanged(nameof(HasLaunchHotkeys));
    }

    /// <summary>The tool hotkey warning last put on the Tools status bar, so it can be cleared once it no longer applies.</summary>
    private string? _toolHotkeyWarning;
    public void RebuildCategories() => Library.RebuildCategories();
    public void RebuildCategoryTabs() => Library.RebuildCategoryTabs();
    public void SelectCategoryTab(string category) => Library.SelectCategoryTab(category);
}
