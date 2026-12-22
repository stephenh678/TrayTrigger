using System.Text.Json.Serialization;
using TrayTrigger.Services;

namespace TrayTrigger.Models;

public class AppSettings
{
    /// <summary>
    /// Folders "Scan for Games" looks in for installed games - Steam library folders (auto-synced
    /// by <see cref="Services.ScanLocationService"/>) plus any the user added by hand. See
    /// <see cref="ScanLocation"/>.
    /// </summary>
    public List<ScanLocation> ScanLocations { get; set; } = new();
    /// <summary>Runs "Scan for Games" silently at startup - skips the "no scan locations" prompt if none are configured, and only surfaces the install prompt when it actually finds something.</summary>
    public bool AutoScanForGamesOnStartup { get; set; } = false;
    /// <summary>Executable paths permanently excluded from "Add Folder" and "Scan for Games" results. See <see cref="IgnoredGamePath"/>.</summary>
    public List<IgnoredGamePath> IgnoredGamePaths { get; set; } = new();

    /// <summary>
    /// The color theme: a built-in theme's name ("Dark", "Light", ...), "user:" and a theme file's name for
    /// one of the user's own, or "Auto" to follow Windows' light or dark mode. See docs/theming-plan.md.
    /// </summary>
    public string ThemeId { get; set; } = "Dark";

    /// <summary>Whether the theme's background picture is shown behind the pages. Off leaves the theme's plain background color.</summary>
    public bool ShowThemeBackground { get; set; } = true;

    /// <summary>How large the app's text is, in percent (100 is as designed), for every theme that does not set its own size. See <see cref="TrayTrigger.Services.AppTypography"/> for the range.</summary>
    public int TextSizePercent { get; set; } = 100;

    /// <summary>The font the app's text is set in; empty for the default (Segoe UI). See <see cref="TrayTrigger.Services.AppFonts"/>.</summary>
    public string FontName { get; set; } = string.Empty;

    public bool StartWithWindows { get; set; } = false;
    public bool StartMinimizedToTray { get; set; } = true;
    public bool GroupTrayMenuByCategory { get; set; } = true;
    public bool AlwaysShowTrayIcon { get; set; } = true;
    public bool SteamIntegrationEnabled { get; set; } = true;
    public bool GogIntegrationEnabled { get; set; } = true;
    public bool EaIntegrationEnabled { get; set; } = true;
    public bool EpicIntegrationEnabled { get; set; } = true;
    public bool UbisoftIntegrationEnabled { get; set; } = true;
    public bool XboxIntegrationEnabled { get; set; } = true;
    public bool BattleNetIntegrationEnabled { get; set; } = true;
    public bool RockstarIntegrationEnabled { get; set; } = true;
    public bool AmazonIntegrationEnabled { get; set; } = true;
    public bool ItchIntegrationEnabled { get; set; } = true;
    /// <summary>
    /// "Keep game launchers minimized when launching a game": each launcher's own start-quietly switch.
    /// Steam cold-starts with -silent, Epic gets its silent launch link, and GOG Galaxy starts with
    /// /launchViaAutostart. The EA app, Ubisoft Connect and the Rockstar Games Launcher have no such switch, and none is known for Amazon Games, so their windows are
    /// minimized while the game starts (ProcessLauncherService.LauncherWindows). Xbox launches never open the Xbox app, and Battle.net is left alone because
    /// its launch retries and Play-tab fallback need its window.
    /// </summary>
    public bool KeepLaunchersMinimized { get; set; } = true;
    public bool VerboseLoggingEnabled { get; set; } = false;
    /// <summary>Expanded on a new install, so the page names are visible from the start (UX-14i).
    /// Every settings.json since 1.0.0 stores this value, so existing users keep theirs.</summary>
    public bool IsSidebarExpanded { get; set; } = true;
    /// <summary>
    /// Last main-window placement (WPF device-independent units), captured while the window is
    /// in its Normal state and restored on the next launch. Null until the window has been shown
    /// once, in which case the XAML default size and CenterScreen apply. See MainWindow.
    /// </summary>
    public double? MainWindowLeft { get; set; }
    public double? MainWindowTop { get; set; }
    public double? MainWindowWidth { get; set; }
    public double? MainWindowHeight { get; set; }
    public bool MainWindowMaximized { get; set; } = false;
    /// <summary>
    /// The Game Details window's size (device-independent units) as the player last left it.
    /// Null until it has been resized once, in which case the XAML default size applies.
    /// Size only: the window is centered over the main window each time. See GameDetailsDialog.
    /// </summary>
    public double? GameDetailsWidth { get; set; }
    public double? GameDetailsHeight { get; set; }
    /// <summary>
    /// Game Details' side panel width in the Desktop window (the Showcase view), as the player last dragged it. Null
    /// until then: half the window. Fullscreen mode's panel doesn't use it.
    /// </summary>
    public double? GameDetailsPanelWidth { get; set; }

    /// <summary>The search drawer's width (Smart Search and Search everything), as last dragged by its left edge. Null until then: 500.</summary>
    public double? AskPanelWidth { get; set; }
    /// <summary>
    /// The size each dialog that can be resized was last left at, by name (see WindowSizeMemory). A window the player never
    /// resized has no entry, and opens at its own default size.
    /// </summary>
    public Dictionary<string, WindowSize> WindowSizes { get; set; } = new();
    /// <summary>Whether the theme editor's Live preview was out when it was last closed; it opens the same way.</summary>
    public bool ThemeEditPreviewOpen { get; set; }
    public string GlobalManageHotkey { get; set; } = "Ctrl+Alt+G";
    /// <summary>Opens the tray menu by the tray icon from anywhere, search box ready. Blank means none.
    /// A settings file from before it existed gets the default.</summary>
    public string TrayMenuHotkey { get; set; } = "Ctrl+Alt+T";
    /// <summary>Suspends the game in front (or the only one running), and resumes it when pressed
    /// again. Blank means none. A settings file from before 1.4.7 gets the default; a game or tool
    /// already on the combo keeps it (see HotkeyManager.RegisterHotkeys).</summary>
    public string SuspendGameHotkey { get; set; } = "Ctrl+Alt+P";
    /// <summary>Launches the game played most recently (or brings it forward if it is running). Blank
    /// means none. A settings file from before 1.7.8 gets the default; a game or tool already on the
    /// combo keeps it (see HotkeyManager.RegisterHotkeys).</summary>
    public string LaunchLastPlayedHotkey { get; set; } = "Ctrl+Alt+L";
    public string LastCategoryFilter { get; set; } = LibraryConstants.AllCategory;
    /// <summary>The Library's selected collection chip, kept across restarts; blank means All collections.</summary>
    public string LastCollectionFilter { get; set; } = string.Empty;
    /// <summary>Show the game categories (Action, RPG...) as tabs in the Library. Off keeps All, Favorites and Hidden; collections are unaffected.</summary>
    public bool ShowCategoryTabs { get; set; } = true;
    /// <summary>A game controller moves around the Library and Game Details while they are in front (Views.GamepadNavigator). Off by default.</summary>
    public bool ControllerNavigation { get; set; }
    /// <summary>A controller's presses in the Library, in either mode, make a sound (Services.ControllerSounds).</summary>
    public bool ControllerSounds { get; set; } = true;
    /// <summary>The categories' share of the Library's tab row when categories and collections can't both fit, set by dragging the divider between them.</summary>
    public double LibraryTabSplit { get; set; } = LibraryTabRowLayout.DefaultSplit;
    /// <summary>Details List column widths the user dragged away from their defaults, by column (DetailsListColumns).</summary>
    public Dictionary<string, double> DetailsColumnWidths { get; set; } = new();
    /// <summary>The Tools page List view's column widths the user moved from their defaults, by column (ToolListColumns).</summary>
    public Dictionary<string, double> ToolsColumnWidths { get; set; } = new();
    public string LastSortOption { get; set; } = "Name";
    /// <summary>The Library's sort runs the other way from <see cref="LastSortOption"/>'s own direction (Z to A, smallest first, ...).</summary>
    public bool LastSortReversed { get; set; }

    /// <summary>
    /// Ticked options in the library filter flyout ("launcher:steam", "status:neverplayed"), kept
    /// across restarts the same way the category tab and sort order are. Unlike those two, an
    /// active filter is not visible in the toolbar on its own, so the filter button carries a blue
    /// dot and the empty-library message offers to clear it - a saved filter must never look like
    /// a library that lost its games.
    /// </summary>
    public List<string> LibraryFilterKeys { get; set; } = new();
    /// <summary>Filter combinations the player named and saved from the library's filter flyout.</summary>
    public List<SavedFilter> SavedLibraryFilters { get; set; } = new();

    /// <summary>The Tools page's filter ticks, kept between runs as the library's are (<see cref="LibraryFilterKeys"/>).</summary>
    public List<string> ToolFilterKeys { get; set; } = new();

    /// <summary>Copy Settings' "Show only what's different", as the box was last left: on, the lines that would change;
    /// off, the other game's whole setup.</summary>
    public bool CopySettingsShowOnlyDifferent { get; set; } = true;

    /// <summary>Filters saved by name on the Tools page.</summary>
    public List<SavedFilter> SavedToolFilters { get; set; } = new();
    public bool ShowRecentInTray { get; set; } = true;
    public int MaxRecentInTray { get; set; } = 5;
    public string RecentTraySortOption { get; set; } = "Most Recently Played";
    public bool ShowFavoritesInTray { get; set; } = true;
    public int MaxFavoritesInTray { get; set; } = 5;
    public string FavoritesTraySortOption { get; set; } = "Alphabetical (A - Z)";
    public string TrayMenuSortOption { get; set; } = "Alphabetical (A - Z)";
    /// <summary>Game icons (or the launcher's logo when a game has none) beside each game in the tray menu.</summary>
    public bool ShowTrayMenuIcons { get; set; } = true;
    /// <summary>Tighter rows and smaller icons in the tray menu, for a long library. On by default
    /// from 1.5.0, for new installs and Reset to Defaults.</summary>
    public bool CompactTrayMenu { get; set; } = true;
    /// <summary>Left-click on the tray icon opens the game menu instead of showing or hiding the window. Double-click always opens the window.</summary>
    public bool TrayLeftClickOpensMenu { get; set; } = false;
    /// <summary>A small always-on-top popup near the tray while a game launches from a hotkey or the tray menu with
    /// the window hidden: the game, what it is waiting on, and any launch error. It never takes focus and closes
    /// once the game starts. Off: those launches show nothing, as before 1.4.3.</summary>
    public bool ShowLaunchPopup { get; set; } = true;
    /// <summary>With <see cref="ShowLaunchPopup"/> on, also show the popup for launches from the open window, in place
    /// of the in-window launch notice. Off: only while the window is out of sight, or about to hide because
    /// MinimizeOnGameLaunch is on.</summary>
    public bool ShowLaunchPopupOnEveryLaunch { get; set; } = false;
    public bool SearchOfficialTitleOnline { get; set; } = true;
    public double OnlineMatchConfidenceThreshold { get; set; } = 0.60;
    public bool AutoCategorizeFromSteam { get; set; } = true;
    /// <summary>
    /// With <see cref="AutoCategorizeFromSteam"/>: every genre the store lists becomes a category too, after the game's
    /// own, when a game is added or its metadata is refreshed. Off by default, as it puts most games on several tabs.
    /// </summary>
    public bool AddAllStoreGenres { get; set; }
    public bool UseVerticalPosterArt { get; set; } = true;
    public bool UseSteamGridDbArt { get; set; } = false;
    public string SteamGridDbApiKey { get; set; } = string.Empty;
    /// <summary>User's own RAWG (rawg.io) API key for non-Steam game metadata. Encrypted on disk
    /// like <see cref="SteamGridDbApiKey"/>.</summary>
    public string RawgApiKey { get; set; } = string.Empty;
    /// <summary>Enables the RAWG metadata source (the Steam/RAWG toggle in Game Details). Off by
    /// default, matching <see cref="UseSteamGridDbArt"/>: both are third-party services the user
    /// supplies their own key for, so neither is on until the user asks for it.</summary>
    public bool UseRawgMetadata { get; set; } = false;
    /// <summary>Back Up also saves Activity &amp; History. On by default; the tick beside Back Up changes it.</summary>
    public bool BackupIncludesActivity { get; set; } = true;
    /// <summary>Backs up on its own into Backups\Automatic in the data folder. Off until the player turns it on.</summary>
    public bool AutoBackupEnabled { get; set; } = false;
    /// <summary>Days between backups: 7, 14 or 30.</summary>
    public int AutoBackupEveryDays { get; set; } = 7;
    /// <summary>How many automatic backups are kept; older ones are deleted.</summary>
    public int AutoBackupKeep { get; set; } = 4;
    /// <summary>When the last backup of any kind finished (a manual one counts), so a manual backup resets the clock. Describes this PC.</summary>
    public DateTime? LastBackupUtc { get; set; }
    /// <summary>When the last automatic backup finished. Describes this PC.</summary>
    public DateTime? LastAutoBackupUtc { get; set; }
    /// <summary>Why the last automatic backup failed; empty after a success. Describes this PC.</summary>
    public string AutoBackupLastError { get; set; } = string.Empty;
    /// <summary>The local day (yyyy-MM-dd) the attempts below were counted on. Describes this PC.</summary>
    public string AutoBackupAttemptDay { get; set; } = string.Empty;
    /// <summary>Failed attempts on that day; three is the most, so a broken folder is not retried in a loop. Describes this PC.</summary>
    public int AutoBackupAttemptsToday { get; set; }
    /// <summary>How long cached Steam and RAWG details are trusted before the Game Details window
    /// re-fetches them in the background. See <see cref="Services.MetadataFreshness"/>.</summary>
    [JsonConverter(typeof(MetadataRefreshIntervalJsonConverter))]
    public MetadataRefreshInterval MetadataRefreshInterval { get; set; } = MetadataRefreshInterval.Every3Days;
    public string LibraryViewMode { get; set; } = "Poster Grid";
    /// <summary>The poster views (Poster Grid and Extra Large) show only the artwork until a card is
    /// pointed at, focused or right-clicked; then the art zooms within the card and the badges,
    /// title and playtime fade in. Off: every card shows them all the time, as before 1.4.7.
    /// Compact Icons and the Details List ignore it.</summary>
    public bool PosterDetailsOnHover { get; set; } = false;
    /// <summary>Which details stay on the card at rest while <see cref="PosterDetailsOnHover"/> is on.</summary>
    public PosterDetailsAtRest PosterDetailsAtRest { get; set; } = new();
    public bool MinimizeOnGameLaunch { get; set; } = true;
    /// <summary>
    /// The game-scripts feature switch. Shows the Pre-Launch &amp; Post-Exit Scripts card in Edit
    /// Game, and is also the runtime kill-switch: while off, no script runs for any game - not a
    /// game's own scripts, not the <see cref="ScriptDefaults"/> - even one that still has script
    /// paths configured (that game keeps showing the card, with a notice that its scripts are
    /// disabled). See <see cref="Services.GameScriptService"/>.
    /// On for a new install (1.6.1), so Edit Game shows the Scripts tab from the start: nothing
    /// runs until a script is chosen for a game. An existing settings.json keeps its own value.
    /// </summary>
    public bool EnableGameScripts { get; set; } = true;
    /// <summary>Scripts that run for every game without one of its own. See <see cref="Models.ScriptDefaults"/>.</summary>
    public ScriptDefaults ScriptDefaults { get; set; } = new();
    /// <summary>
    /// The Tools feature switch: a sidebar page of saved program shortcuts (DLSS Swapper, Vortex,
    /// Afterburner). On by default since 1.4.8, when tools gained "Start when I launch a game" and
    /// became part of playing rather than an extra, and switched on once for existing installs too
    /// (see <see cref="ApplyOneTimeUpgrades"/>). While off, the page, the tray submenu and tool
    /// hotkeys are gone, but tools.json is kept, so turning it back on restores every tool.
    /// </summary>
    public bool EnableTools { get; set; } = true;
    /// <summary>A "Tools" submenu in the tray menu, after the games. Off by default; only applies while <see cref="EnableTools"/> is on.</summary>
    public bool ShowToolsInTray { get; set; } = false;
    /// <summary>A search box as the first row of the tray menu (UX-16): type to filter games (and
    /// tools, when they are in the menu) by name or category; Enter launches the first match. On by
    /// default for new installs and existing users alike: a settings.json from before 1.4.6 has no
    /// value for it, so it takes this initializer.</summary>
    public bool ShowTraySearch { get; set; } = true;
    /// <summary>Order of the tray's Tools submenu. One of <see cref="Services.ToolCatalog.SortOptions"/>.</summary>
    public string ToolsTraySortOption { get; set; } = ToolCatalog.SortAlphabetical;
    /// <summary>Order of the Tools page, separate from the tray's. View state, like <see cref="LastSortOption"/>.</summary>
    public string ToolsSortOption { get; set; } = ToolCatalog.PageSortName;
    /// <summary>The Tools page's sort runs the other way from <see cref="ToolsSortOption"/>'s own direction, as <see cref="LastSortReversed"/> does the Library's.</summary>
    public bool ToolsSortReversed { get; set; }
    /// <summary>Tools page layout. One of <see cref="Services.ToolCatalog.ViewModes"/>.</summary>
    public string ToolsViewMode { get; set; } = ToolCatalog.ViewLargeIcons;
    /// <summary>The Tools page's selected category tab, kept across restarts like <see cref="LastCategoryFilter"/>.</summary>
    public string LastToolsCategoryTab { get; set; } = LibraryConstants.AllCategory;
    /// <summary>
    /// How far back Recent on the Activity &amp; History page goes, set by the Keep dropdown on the
    /// page: one of <see cref="Services.ActivityService.RetentionChoices"/> (30, 90 or 365 days), 90 by
    /// default. Any other value in a hand-edited settings.json reads as the default.
    /// </summary>
    public int ActivityRetentionDays { get; set; } = ActivityService.DefaultRetentionDays;
    /// <summary>
    /// What the Activity bell in the sidebar shows, set by the dropdown on the Activity &amp; History page: a count of
    /// everything new (true, the default), or only a red dot while a problem needs attention (false).
    /// </summary>
    public bool ActivityBellCountsAll { get; set; } = true;
    public bool AutoCheckForUpdates { get; set; } = true;
    public bool IncludePrereleaseUpdates { get; set; } = false;
    public bool HasSeenPerformanceProfileMigrationPrompt { get; set; } = false;
    /// <summary>Gates the one-time "Welcome to TrayTrigger" dialog to the first time the main
    /// window is actually shown on a fresh install - see MainWindow.MaybeShowWelcomePrompt.</summary>
    public bool HasSeenWelcomePrompt { get; set; } = false;
    /// <summary>How many times TrayTrigger has started (capture and test runs aside). The Library
    /// status bar's "Hotkey: ... to show or hide this window" hint retires after the first five;
    /// from then on the hotkey is in the tray icon's tooltip.</summary>
    public int SessionsStarted { get; set; } = 0;
    /// <summary>Gates the one-time 1.4.0 reminder that SteamGridDB poster art and RAWG game info
    /// are available - see MainWindow.MaybeShowMetadataSourcesReminder.</summary>
    public bool HasSeenMetadataSourcesReminder { get; set; } = false;
    /// <summary>One-time tray balloon shown the first time the window is hidden via its title-bar
    /// X, so a new user learns TrayTrigger is still running in the tray.</summary>
    public bool HasSeenTrayHideNotice { get; set; } = false;
    /// <summary>Set once 1.4.8's one-time "Tools on for everyone" has run on this settings file -
    /// see <see cref="ApplyOneTimeUpgrades"/>. After that, Tools stays however the user leaves it.</summary>
    public bool HasTurnedOnToolsFor148 { get; set; } = false;
    /// <summary>Set once 1.5.0's one-time "compact tray menu for everyone" has run on this settings
    /// file - see <see cref="ApplyOneTimeUpgrades"/>. Named while 1.5.0 was still 1.4.9; the name
    /// stays, since it is the key saved in settings.json.</summary>
    public bool HasTurnedOnCompactTrayFor149 { get; set; } = false;
    /// <summary>Set once 2.3.0's one-time "Smart Search on for everyone" has run on this settings
    /// file - see <see cref="ApplyOneTimeUpgrades"/>. After that, Smart Search stays however the user leaves it.</summary>
    public bool HasTurnedOnSmartSearchFor230 { get; set; } = false;

    /// <summary>
    /// The changes a release makes once to a settings file it finds, run at startup. Returns true
    /// when anything changed, so the caller saves. Each has its own flag, so each runs once and a
    /// user who changes the setting back afterwards keeps their choice.
    ///
    /// <para>1.4.8: Tools on. It had been off by default, so a saved "off" mostly meant nobody had
    /// chosen; since tools can now start with a game, the page is switched on once for everyone.</para>
    ///
    /// <para>1.5.0: compact tray menu on. It had been off by default, and every settings file saves
    /// the value, so a saved "off" is mostly the old default too.</para>
    ///
    /// <para>2.3.0: Smart Search on. Before 2.3.0 it was off by default (and only in betas), so a saved
    /// "off" is the old default; its models now come with TrayTrigger.</para>
    /// </summary>
    public bool ApplyOneTimeUpgrades()
    {
        bool changed = false;

        if (!HasTurnedOnToolsFor148)
        {
            HasTurnedOnToolsFor148 = true;
            bool wasOff = !EnableTools;
            EnableTools = true;
            LoggingService.Info("Settings", wasOff
                ? "1.4.8 upgrade: turned Tools on (it was off; Settings > General turns it off again)."
                : "1.4.8 upgrade: Tools was already on.");
            changed = true;
        }

        if (!HasTurnedOnCompactTrayFor149)
        {
            HasTurnedOnCompactTrayFor149 = true;
            bool wasOff = !CompactTrayMenu;
            CompactTrayMenu = true;
            LoggingService.Info("Settings", wasOff
                ? "1.5.0 upgrade: turned the compact tray menu on (it was off; Settings > Tray Menu turns it off again)."
                : "1.5.0 upgrade: the compact tray menu was already on.");
            changed = true;
        }

        if (!HasTurnedOnSmartSearchFor230)
        {
            HasTurnedOnSmartSearchFor230 = true;
            bool wasOff = !AskEnabled;
            AskEnabled = true;
            LoggingService.Info("Settings", wasOff
                ? "2.3.0 upgrade: turned Smart Search on (it was off; Settings > General turns it off again)."
                : "2.3.0 upgrade: Smart Search was already on.");
            changed = true;
        }

        return changed;
    }
    /// <summary>
    /// Gates the one-time "Game Launchers Found" prompt (see ImportCoordinator.ScanForGamesAsync)
    /// to the first time the user explicitly presses "Scan for Games" - set the moment that first
    /// press happens, before the prompt is even shown, so it never asks a second time regardless
    /// of what the user chooses.
    /// </summary>
    public bool HasSeenLauncherDetectionPrompt { get; set; } = false;
    public string? SkippedUpdateVersion { get; set; }

    /// <summary>The newest update already recorded in Activity &amp; History, so the daily check records each version once.</summary>
    public string? UpdateRecordedVersion { get; set; }

    // The newest NVIDIA driver the user's last "Check for Newer Driver" found, kept so the notice
    // is still there after a restart. Cleared once that driver (or a newer one) is installed.
    public string? NvidiaDriverGpu { get; set; }
    public string? NvidiaDriverVersion { get; set; }
    public string? NvidiaDriverReleased { get; set; }
    public string? NvidiaDriverUrl { get; set; }
    public System.DateTime? NvidiaDriverCheckedUtc { get; set; }
    public System.DateTime? RemindAfterUtc { get; set; }
    public bool CreateRestorePointBeforeTweaks { get; set; } = true;
    public OptimizedProfileTweakConfig OptimizedProfileTweaks { get; set; } = new();
    public AggressiveProfileTweakConfig AggressiveProfileTweaks { get; set; } = new();
    /// <summary>The Performance Profile a game gets when it's added to the library - by a scan, Add
    /// Game, Add Folder or a drop. Games already in the library keep their own. Set on the System
    /// page's Performance Profiles tab.</summary>
    public PerformanceProfileMode NewGameProfile { get; set; } = PerformanceProfileMode.Optimized;

    /// <summary>
    /// What a permanent System &amp; Performance tweak found on the machine before it was applied,
    /// keyed by tweak id (e.g. "power_plan" -> the previously active scheme GUID). "Revert to
    /// Default" restores this exact prior state instead of a hard-coded Windows default. Survives
    /// "Reset settings to defaults" on purpose: it describes the machine, not a preference.
    /// </summary>
    public Dictionary<string, string> TweakPriorState { get; set; } = new();

    /// <summary>
    /// The System &amp; Performance tweaks TrayTrigger itself switched to optimal, by id. One of these
    /// found back at standard - a Windows update, usually - is reported once in Activity &amp;
    /// History and dropped from here. Describes the machine, like <see cref="TweakPriorState"/>.
    /// </summary>
    public List<string> TweaksAppliedByTrayTrigger { get; set; } = new();

    /// <summary>The Stutter Check and Gaming Check checks turned off on the PC Checks tab, by check id. They don't run and aren't counted.</summary>
    public List<string> ChecksTurnedOff { get; set; } = new();

    /// <summary>"Notify me when a scan adds games": a toast as well as the Activity &amp; History
    /// entry, the startup scan included. The only notification setting.</summary>
    public bool NotifyWhenScanAddsGames { get; set; } = false;

    /// <summary>The version that last ran, so an update can be noted once in Activity &amp; History.</summary>
    public string LastRunVersion { get; set; } = string.Empty;

    /// <summary>"Show what's new after an update": the notes dialog, and the tray notification
    /// that offers it when TrayTrigger starts in the tray.</summary>
    public bool ShowWhatsNew { get; set; } = true;

    /// <summary>"Remember recent searches": Search everything (Ctrl+K) lists what you last chose while its box is empty.</summary>
    public bool RememberRecentSearches { get; set; } = true;

    /// <summary>"Use Smart Search" (on by default from 2.3.0): the Smart Search panel, opened by the sidebar's Search,
    /// replaces Search everything, and Ctrl+K and the tray search understand commands, questions and problems.</summary>
    public bool AskEnabled { get; set; } = true;


    /// <summary>
    /// "Learn and suggest": a line picked for wording Ask didn't know is remembered for next time, one quiet note on the
    /// Search button after a game or when a problem is recorded, and a list of what Ask didn't understand (on this PC only,
    /// for feedback if you choose).
    /// </summary>
    public bool AskLearning { get; set; } = true;

    /// <summary>Wording Ask learned on this PC: what was typed, and the phrase and line it meant. Backed up with settings.</summary>
    public List<AskLearnedPhrase> AskLearnedPhrases { get; set; } = [];

    /// <summary>How often each Ask line was chosen, so lines you use rise a little. Window state, not a preference.</summary>
    public Dictionary<string, int> AskUseCounts { get; set; } = [];

    /// <summary>What Search everything last opened, newest first: a kind, the key that finds it again, and its name as a fallback. Window state, not a preference, so Reset Settings leaves it.</summary>
    public List<RecentSearchChoice> RecentSearchChoices { get; set; } = [];

    /// <summary>The stable version (such as "1.6.2") whose notes an update has made due and the
    /// user has not been shown yet. Empty when nothing is waiting.</summary>
    public string WhatsNewPendingVersion { get; set; } = string.Empty;

    /// <summary>The stable version whose notes were last shown, so its betas and release don't repeat them.</summary>
    public string WhatsNewSeenVersion { get; set; } = string.Empty;
}

/// <summary>One thing chosen in Search everything, kept to be offered again. <c>Key</c> is a game's or tool's id, a card's heading, or empty for a page.</summary>
public class RecentSearchChoice
{
    public string Kind { get; set; } = string.Empty;
    public string Key { get; set; } = string.Empty;
    public string Title { get; set; } = string.Empty;
}
