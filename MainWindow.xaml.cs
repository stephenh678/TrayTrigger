using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Windows;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using TrayTrigger.Models;
using TrayTrigger.Services;
using TrayTrigger.ViewModels;
using TrayTrigger.Views;
using TrayTrigger.Services.Theming;

namespace TrayTrigger;

public partial class MainWindow : Window
{
    private readonly MainViewModel _viewModel;
    private bool _isExplicitExit = false;
    private DateTime _lastPlayedLabelsDay = DateTime.MinValue;

    /// <summary>Re-reads each card's "Today, 6:47 PM" / "Yesterday" label once the calendar day has changed since it was last read.</summary>
    private void RefreshLastPlayedLabels()
    {
        var today = DateTime.Today;
        if (today == _lastPlayedLabelsDay) return;
        _lastPlayedLabelsDay = today;
        foreach (var card in _viewModel.Games) card.RefreshLastPlayedDisplay();
    }

    public MainWindow(MainViewModel viewModel)
    {
        InitializeComponent();
        _viewModel = viewModel;
        DataContext = _viewModel;

        // A searchable page that has been left (and reset to its All tab) is sent back to the top.
        _viewModel.PageLeft += page =>
        {
            switch (page)
            {
                case NavSection.Settings: SettingsPage.ScrollToTop(); break;
                case NavSection.About: AboutPage.ScrollToTop(); break;
                case NavSection.System: SystemPage.ScrollToTop(); break;
                case NavSection.PlayStats: PlayStatsPage.ScrollToTop(); break;
            }
        };

        _viewModel.ShowSettingsCardRequested += ShowSettingsCard;
        _viewModel.ShowSystemCardRequested += ShowSystemCard;
        SearchOverlay.Search = RunGlobalSearch;
        SearchOverlay.Spell = SpellSearch;
        AskPanel.Spell = SpellSearch;
        SearchOverlay.Chosen = ChooseGlobalHit;
        SearchOverlay.Recent = RecentGlobalGroups;
        SearchOverlay.ClearRecent = ClearRecentSearches;
        SearchOverlay.Acted = RememberChoice;
        SearchOverlay.Forget = ForgetRecentSearch;
        // A search left open when the window goes to the tray isn't there when it comes back.
        IsVisibleChanged += (_, _) => { if (!IsVisible) { SearchOverlay.Close(restoreFocus: false); AskPanel.Close(restoreFocus: false); } };
        InitializeAsk();

        // "Today" and "Yesterday" under a card are worked out when the card is built, so a window left
        // in the tray overnight would still say "Today". Re-read them when the window comes back or is
        // activated, and when the day changes while it is open.
        IsVisibleChanged += (_, _) => { if (IsVisible) RefreshLastPlayedLabels(); };
        Activated += (_, _) => RefreshLastPlayedLabels();
        var dayWatch = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMinutes(1) };
        dayWatch.Tick += (_, _) => RefreshLastPlayedLabels();
        dayWatch.Start();
        // A running timer is held by the dispatcher, and it holds this window: a window replaced after a failure must let go.
        Closed += (_, _) => dayWatch.Stop();

        // The theme's picture is held only while the window is on screen: loaded when it first shows, let go when it hides to the tray.
        IsVisibleChanged += (_, _) => ThemeService.Instance.WindowShown = IsVisible;

        try
        {
            var iconUri = new Uri("pack://application:,,,/TrayTrigger;component/Assets/app_icon.ico", UriKind.RelativeOrAbsolute);
            Icon = System.Windows.Media.Imaging.BitmapFrame.Create(iconUri);
        }
        catch (Exception ex) { LoggingService.Swallowed("MainWindow", ex, "loading the window icon"); }

        // Dark title bar is applied at SourceInitialized and the window stays cloaked
        // until its first frame renders, so the user never sees an unpainted white frame.
        WindowThemeService.PrepareForFirstShow(this);

        RestoreWindowPlacement();

        SourceInitialized += (s, e) =>
        {
            var handle = new System.Windows.Interop.WindowInteropHelper(this).Handle;
            LoggingService.Verbose("MainWindow", $"SourceInitialized. HWnd={handle}");
        };

        // Track placement continuously (in memory only) so whichever save runs last - the hide
        // in OnClosing, the tray "Exit", or the ProcessExit fallback - persists the final size.
        SizeChanged += (s, e) => CaptureWindowPlacement();
        LocationChanged += (s, e) => CaptureWindowPlacement();
        StateChanged += (s, e) => CaptureWindowPlacement();

        Loaded += (s, e) =>
        {
            LoggingService.Verbose("MainWindow", "Loaded.");
            if (SuppressOneTimePrompts) return;
            MaybeShowWelcomePrompt();
            MaybeShowPerformanceProfileMigrationPrompt();
            MaybeShowMetadataSourcesReminder();
            MaybeShowWhatsNew();
        };

        _viewModel.RequestMinimizeToTray += OnRequestMinimizeToTray;
        WireFullScreen();

        Closed += (s, e) =>
        {
            _viewModel.RequestMinimizeToTray -= OnRequestMinimizeToTray;
        };
    }

    public void MarkExplicitExit()
    {
        _isExplicitExit = true;
    }

    /// <summary>
    /// Skips the one-time prompts (Welcome, profile migration, metadata sources) when the window is
    /// shown for a capture or test run: a modal dialog would stop the run, and marking them seen
    /// would write settings.json from a process that must not.
    /// </summary>
    public bool SuppressOneTimePrompts { get; init; }

    /// <summary>
    /// Apply the placement saved by <see cref="CaptureWindowPlacement"/> before the window is
    /// first shown. Falls back to the XAML default size and CenterScreen when nothing has been
    /// saved yet, or when the saved rectangle no longer touches any monitor (a display was
    /// unplugged or the resolution changed), so the window can never come back off-screen.
    /// </summary>
    private void RestoreWindowPlacement()
    {
        var settings = _viewModel.SettingsVM.Settings;
        if (settings.MainWindowWidth is not double width || settings.MainWindowHeight is not double height ||
            settings.MainWindowLeft is not double left || settings.MainWindowTop is not double top)
        {
            return;
        }

        if (double.IsNaN(width) || double.IsNaN(height) || double.IsNaN(left) || double.IsNaN(top) ||
            width < MinWidth || height < MinHeight)
        {
            LoggingService.Warn("MainWindow", $"Ignoring invalid saved window placement {width}x{height} at ({left},{top}).");
            return;
        }

        // Require a usable slice of the window (enough to grab the title bar) to be inside the
        // virtual desktop; otherwise let CenterScreen place it.
        const double minVisible = 120;
        var saved = new Rect(left, top, width, height);
        var desktop = new Rect(SystemParameters.VirtualScreenLeft, SystemParameters.VirtualScreenTop,
                               SystemParameters.VirtualScreenWidth, SystemParameters.VirtualScreenHeight);
        var visible = Rect.Intersect(saved, desktop);
        if (visible.IsEmpty || visible.Width < minVisible || visible.Height < minVisible)
        {
            LoggingService.Info("MainWindow", $"Saved window placement {width}x{height} at ({left},{top}) is off-screen; using the default placement.");
            return;
        }

        WindowStartupLocation = WindowStartupLocation.Manual;
        Left = left;
        Top = top;
        Width = width;
        Height = height;
        if (settings.MainWindowMaximized)
        {
            WindowState = WindowState.Maximized;
        }
        LoggingService.Verbose("MainWindow", $"Restored window placement {width}x{height} at ({left},{top}), maximized={settings.MainWindowMaximized}.");
    }

    /// <summary>
    /// Copy the current placement into settings (no disk write). Only the Normal-state rectangle
    /// is recorded: a maximized or minimized window's Left/Top/Width/Height describe the
    /// maximized frame or an off-screen point, and RestoreBounds already holds the last Normal
    /// rectangle for those cases.
    /// </summary>
    private void CaptureWindowPlacement()
    {
        // Full screen is not a placement to keep: the window goes back to the one it had before.
        if (!IsLoaded || IsFullScreen) return;
        var settings = _viewModel.SettingsVM.Settings;

        if (WindowState == WindowState.Normal)
        {
            settings.MainWindowLeft = Left;
            settings.MainWindowTop = Top;
            settings.MainWindowWidth = ActualWidth;
            settings.MainWindowHeight = ActualHeight;
        }
        else if (WindowState == WindowState.Maximized && !RestoreBounds.IsEmpty)
        {
            settings.MainWindowLeft = RestoreBounds.Left;
            settings.MainWindowTop = RestoreBounds.Top;
            settings.MainWindowWidth = RestoreBounds.Width;
            settings.MainWindowHeight = RestoreBounds.Height;
        }

        // Minimized is transient (the window is about to be hidden or restored), so keep
        // whichever of Normal/Maximized it was minimized from.
        if (WindowState != WindowState.Minimized)
        {
            settings.MainWindowMaximized = WindowState == WindowState.Maximized;
        }
    }

    /// <summary>
    /// The "What's new" notes, once after an update (App.NoteVersionChange makes it pending), last
    /// among the one-time prompts. Marked seen as it opens, like the others, so it can't come back.
    /// </summary>
    private void MaybeShowWhatsNew()
    {
        var settingsVm = _viewModel.SettingsVM;
        var settings = settingsVm.Settings;
        if (string.IsNullOrEmpty(settings.WhatsNewPendingVersion)) return;

        bool show = settings.ShowWhatsNew;
        settings.WhatsNewPendingVersion = string.Empty;
        if (show) settings.WhatsNewSeenVersion = WhatsNewService.StableKey(UpdateService.CurrentSemVer);
        settingsVm.AutoSaveSettings();

        if (show) WhatsNewDialog.ShowFor(this, afterUpdate: true);
    }

    /// <summary>
    /// Shows the one-time "Welcome to TrayTrigger" dialog, first among the one-time prompts here
    /// so a brand-new user sees it before anything else. Gated like the other one-time prompts
    /// below - the first time the window is actually shown, not on every process start.
    /// </summary>
    private void MaybeShowWelcomePrompt()
    {
        var settingsVm = _viewModel.SettingsVM;
        if (settingsVm.Settings.HasSeenWelcomePrompt)
            return;

        settingsVm.Settings.HasSeenWelcomePrompt = true;
        // The Welcome's first step asks for the SteamGridDB and RAWG keys itself, so the reminder
        // for users upgrading from before they existed has nothing left to say on this PC.
        settingsVm.Settings.HasSeenMetadataSourcesReminder = true;
        settingsVm.AutoSaveSettings();

        var welcome = new WelcomeDialog(settingsVm) { Owner = this };
        welcome.ShowDialog();

        // "Scan for Games" straight from the welcome: the single most useful first step for
        // anyone with a launcher installed, so it shouldn't need a second hunt for the button.
        if (welcome.ScanRequested)
        {
            _viewModel.OpenScanForGamesCommand.Execute(null);
        }
    }

    /// <summary>
    /// One-time prompt (gated like <see cref="MaybeShowWelcomePrompt"/>) offering to bulk-set
    /// every existing game to the Optimized performance profile - the new recommended default
    /// applied automatically to any game added from here on. Only relevant to users upgrading
    /// from before this feature existed; skipped entirely if no game is still sitting at Off
    /// (a fresh install has no games yet, and every game added since gets Optimized already).
    /// </summary>
    private void MaybeShowPerformanceProfileMigrationPrompt()
    {
        var settingsVm = _viewModel.SettingsVM;
        if (settingsVm.Settings.HasSeenPerformanceProfileMigrationPrompt)
            return;

        bool hasUnmigratedGame = _viewModel.Games.Any(g => g.Game.PerformanceProfile == PerformanceProfileMode.Off);
        if (!hasUnmigratedGame)
            return;

        settingsVm.Settings.HasSeenPerformanceProfileMigrationPrompt = true;
        settingsVm.AutoSaveSettings();

        bool setAllToOptimized = ModernDialog.PromptOptimizedProfileMigration(this);
        if (setAllToOptimized)
        {
            var migrated = new List<(GameEntry, PerformanceProfileMode)>();
            foreach (var card in _viewModel.Games)
            {
                if (card.Game.PerformanceProfile == PerformanceProfileMode.Off)
                {
                    card.Game.PerformanceProfile = PerformanceProfileMode.Optimized;
                    migrated.Add((card.Game, PerformanceProfileMode.Off));
                }
            }
            LoggingService.Info("GameEdit", $"Performance Profile migration prompt: switched {migrated.Count} game(s) from Off to Optimized.");
            PerformanceActivity.GamesChanged(migrated, PerformanceProfileMode.Optimized);
            _viewModel.SaveLibrary();
        }
    }

    /// <summary>
    /// One-time reminder (gated like the prompts above) that SteamGridDB poster art and RAWG game
    /// info are available, for users upgrading to 1.4.0 who never turned them on. Names only the
    /// sources that aren't already enabled with a key, and is skipped when both are. A fresh
    /// install never sees it: <see cref="MaybeShowWelcomePrompt"/> marks it seen, because the
    /// Welcome asks for both keys on its first step.
    /// </summary>
    private void MaybeShowMetadataSourcesReminder()
    {
        var settingsVm = _viewModel.SettingsVM;
        var settings = settingsVm.Settings;
        if (settings.HasSeenMetadataSourcesReminder)
            return;

        settings.HasSeenMetadataSourcesReminder = true;
        settingsVm.AutoSaveSettings();

        bool needsSteamGridDb = !settings.UseSteamGridDbArt || string.IsNullOrWhiteSpace(settings.SteamGridDbApiKey);
        bool needsRawg = !settings.UseRawgMetadata || string.IsNullOrWhiteSpace(settings.RawgApiKey);
        if (!needsSteamGridDb && !needsRawg)
            return;

        LoggingService.Info("MainWindow", $"Showing the SteamGridDB / RAWG reminder (SteamGridDB set up: {!needsSteamGridDb}, RAWG set up: {!needsRawg}).");
        if (ModernDialog.PromptMetadataSourcesReminder(this, needsSteamGridDb, needsRawg))
        {
            _viewModel.OpenLibrarySettingsCommand.Execute(null);
        }
    }

    protected override void OnClosing(CancelEventArgs e)
    {
        // Closing (Alt+F4, or hiding to the tray) leaves the full-screen Library: the window it had comes back first.
        _viewModel.IsFullScreenLibrary = false;
        if (!_isExplicitExit)
        {
            e.Cancel = true;
            CaptureWindowPlacement();
            Hide();

            // First hide via the title-bar X: tell the user the app is still running, once.
            // Without this the X looked like an exit and the tray icon went unnoticed. The flag is
            // set before the save below so that save persists it.
            var settings = _viewModel.SettingsVM.Settings;
            bool firstHide = !settings.HasSeenTrayHideNotice;
            settings.HasSeenTrayHideNotice = true;
            _viewModel.SettingsVM.AutoSaveSettings();

            if (firstHide)
            {
                _viewModel.NotifyTray("TrayTrigger is still running",
                    "Your hotkeys and tray menu stay active. Left-click the tray icon to reopen, or right-click it to exit.");
            }
            return;
        }

        base.OnClosing(e);
    }

    /// <summary>
    /// Ctrl+Tab and Ctrl+Shift+Tab: the next and previous category tab of the Library or Tools. Ctrl+Page Down and Ctrl+Page Up:
    /// the next and previous collection. As a controller's LB, RB, LT and RT do, focus then goes to the first game or tool there,
    /// or stays where it is with no tab that way. Not while a menu, a drop-down or the filter list is open.
    /// </summary>
    private bool StepsTabs(KeyEventArgs e)
    {
        var modifiers = Keyboard.Modifiers;
        bool categories = e.Key == Key.Tab && (modifiers & ~ModifierKeys.Shift) == ModifierKeys.Control;
        bool collections = e.Key is Key.PageUp or Key.PageDown && modifiers == ModifierKeys.Control;
        if (!categories && !collections) return false;
        if (IsInMenuOrDropDown(Keyboard.FocusedElement as DependencyObject)) return false;
        int step = categories ? (modifiers.HasFlag(ModifierKeys.Shift) ? -1 : 1) : e.Key == Key.PageDown ? 1 : -1;
        bool stepped;
        Action focus;
        if (_viewModel.CurrentSection == NavSection.Tools)
        {
            if (collections || ToolsPage.IsFilterFlyoutOpen) return false;
            stepped = _viewModel.Tools.StepCategoryTab(step);
            focus = ToolsPage.FocusTools;
        }
        else
        {
            if (LibraryPage.IsFilterFlyoutOpen || collections && !_viewModel.Library.CanStepCollections) return false;
            stepped = collections ? _viewModel.Library.StepCollectionTab(step) : _viewModel.Library.StepCategoryTab(step);
            focus = () => LibraryPage.FocusGames();
        }
        e.Handled = true;
        if (stepped) Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Loaded, focus); // once what the tab shows is laid out
        return true;
    }

    /// <summary>
    /// Ctrl+Tab and Ctrl+Shift+Tab on the other pages: the next and previous of the tabs across the page's top, stopping at
    /// either end as the Library's do. Focus goes to the tab, so Left and Right carry on from it.
    /// </summary>
    private bool StepsPageTabs(KeyEventArgs e)
    {
        if (e.Key != Key.Tab || (Keyboard.Modifiers & ~ModifierKeys.Shift) != ModifierKeys.Control) return false;
        System.Windows.Controls.StackPanel? strip = _viewModel.CurrentSection switch
        {
            NavSection.PlayStats => PlayStatsPage.PageTabs,
            NavSection.Activity => ActivityPage.PageTabs,
            NavSection.System => SystemPage.PageTabs,
            NavSection.Settings => SettingsPage.PageTabs,
            NavSection.About => AboutPage.PageTabs,
            _ => null,
        };
        if (strip == null || FocusIsInHotkeyBox() || IsInMenuOrDropDown(Keyboard.FocusedElement as DependencyObject)) return false;
        if (_viewModel.CurrentSection == NavSection.PlayStats && PlayStatsPage.IsFilterFlyoutOpen) return false;
        e.Handled = true;
        var tabs = strip.Children.OfType<System.Windows.Controls.Button>().ToList();
        int to = tabs.FindIndex(t => t.Tag is true) + (Keyboard.Modifiers.HasFlag(ModifierKeys.Shift) ? -1 : 1);
        if (to < 0 || to >= tabs.Count) return true;
        tabs[to].Command?.Execute(tabs[to].CommandParameter);
        tabs[to].Focus();
        return true;
    }

    /// <summary>
    /// Library shortcuts documented in the About page's Quick Reference: Ctrl+F jumps focus
    /// to the filter box, Escape clears an active filter. Activity gets the same pair, and Settings,
    /// About and System get them for their card search - Ctrl+F here, Escape in <see cref="Window_KeyDown"/>; everything
    /// else is a no-op outside those sections so it doesn't steal keystrokes.
    ///
    /// <para>Tools gets the library's set, rule for rule, because a page of things you select and
    /// act on should not answer the keyboard differently depending on which one you are looking at.
    /// They live here rather than in ToolsView for the reason the library's do: this handler
    /// tunnels from the window, so it sees the key wherever focus happens to be, and a press on
    /// blank space leaves focus outside the page. Enter and F2 stay in ToolsView - both need the
    /// list itself focused, as the library's Enter does through its ListBox InputBindings.</para>
    /// </summary>
    private void Window_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        // F11: the full-screen Library, on and off, from any page (on goes to the Library). Once, however long it is held.
        if (e.Key == Key.F11 && Keyboard.Modifiers == ModifierKeys.None && !FocusIsInHotkeyBox())
        {
            if (!e.IsRepeat) _viewModel.IsFullScreenLibrary = !_viewModel.IsFullScreenLibrary;
            e.Handled = true;
            return;
        }
        // Ctrl+K is the window's search, from any page (Ctrl+F is a list's own filter on Library, Tools and Activity, and the
        // window's search on Settings, System and About, which have no box of their own). Not while a hotkey
        // is being recorded: that box is waiting to hear exactly this chord.
        if (e.Key == Key.K && Keyboard.Modifiers == ModifierKeys.Control && !FocusIsInHotkeyBox())
        {
            if (SearchOverlay.IsOpen) SearchOverlay.FocusBox();
            else if (AskPanel.IsOpen) AskPanel.FocusBox();
            else OpenAskOrSearch();
            e.Handled = true;
            return;
        }
        // With the search open the keys are its own; Escape closes it before a page spends it on a selection.
        if (SearchOverlay.IsOpen)
        {
            if (e.Key == Key.Escape)
            {
                SearchOverlay.Close();
                e.Handled = true;
            }
            return;
        }
        // Smart Search covers the page as the search does, so the page's own keys wait: the box and the replies take theirs in
        // AskPanel, and Escape from anywhere else in it (its Clear button, the dimmed page) closes it.
        if (AskPanel.IsOpen)
        {
            if (e.Key == Key.Escape && !AskPanel.TakesEscape && !IsInMenuOrDropDown(Keyboard.FocusedElement as DependencyObject))
            {
                AskPanel.Close();
                e.Handled = true;
            }
            return;
        }
        if (e.Key == Key.Escape)
        {
            // With a drop-down open (Sort) it closes that and nothing else; this handler runs first and would spend it on the page.
            if (IsInMenuOrDropDown(Keyboard.FocusedElement as DependencyObject)) return;
            // A search box passes its text on a moment after the last key. Escape goes by what is in it now: a word typed just
            // before would be missed as a search to clear, and come back by itself.
            SearchBox.WithCursor?.SearchNow();
        }
        if (StepsPageTabs(e)) return;
        if (_viewModel.CurrentSection == NavSection.PlayStats)
        {
            if (e.Key == Key.F && Keyboard.Modifiers == ModifierKeys.Control)
            {
                PlayStatsPage.OpenFilter();
                e.Handled = true;
            }
            return;
        }
        if (IsCardPage)
        {
            if (e.Key == Key.F && Keyboard.Modifiers == ModifierKeys.Control && !FocusIsInHotkeyBox())
            {
                OpenAskOrSearch();
                e.Handled = true;
            }
            return;
        }
        if (_viewModel.CurrentSection is NavSection.Library or NavSection.Tools && StepsTabs(e)) return;
        if (_viewModel.CurrentSection == NavSection.Tools)
        {
            var tools = _viewModel.Tools;
            bool inTextBox = Keyboard.FocusedElement is System.Windows.Controls.TextBox;
            // Escape inside the open filter flyout is the flyout's, as on the Library page.
            if (e.Key == Key.Escape && ToolsPage.IsFilterFlyoutOpen) return;
            if (e.Key == Key.F && Keyboard.Modifiers == ModifierKeys.Control)
            {
                ToolsPage.FocusSearchBox();
                e.Handled = true;
            }
            else if (e.Key == Key.A && Keyboard.Modifiers == ModifierKeys.Control && !inTextBox)
            {
                ToolsPage.SelectAllTools();
                e.Handled = true;
            }
            else if (e.Key == Key.Delete && Keyboard.Modifiers == ModifierKeys.None &&
                     tools.SelectedTools.Count > 0 && !inTextBox)
            {
                tools.BatchRemoveCommand.Execute(null);
                e.Handled = true;
            }
            // Selection before search, the order the library uses: the selection is the thing in
            // front of you, and Escape again then clears the search.
            else if (e.Key == Key.Escape && tools.SelectedTools.Count > 0)
            {
                ToolsPage.ClearSelection();
                e.Handled = true;
            }
            else if (e.Key == Key.Escape && !string.IsNullOrEmpty(tools.SearchText))
            {
                tools.SearchText = string.Empty;
                e.Handled = true;
            }
            return;
        }
        if (_viewModel.CurrentSection == NavSection.Activity)
        {
            if (e.Key == Key.F && Keyboard.Modifiers == ModifierKeys.Control)
            {
                ActivityPage.FocusSearchBox();
                e.Handled = true;
            }
            else if (e.Key == Key.Escape && !string.IsNullOrEmpty(_viewModel.ActivityVM.SearchText))
            {
                _viewModel.ActivityVM.SearchText = string.Empty;
                e.Handled = true;
            }
            return;
        }
        if (_viewModel.CurrentSection != NavSection.Library) return;
        // Escape inside the open filter flyout is the flyout's (LibraryFilterPopup_PreviewKeyDown);
        // this tunnelling handler runs first and would spend it on the selection or the search.
        if (e.Key == Key.Escape && LibraryPage.IsFilterFlyoutOpen) return;

        if (e.Key == Key.F && Keyboard.Modifiers == ModifierKeys.Control)
        {
            // In Fullscreen mode's Showcase a second Ctrl+F closes the search again, as the Search button does.
            LibraryPage.ToggleSearch();
            e.Handled = true;
        }
        else if (e.Key == Key.A && Keyboard.Modifiers == ModifierKeys.Control &&
                 Keyboard.FocusedElement is not System.Windows.Controls.TextBox)
        {
            // Select every visible card. Inside a text box Ctrl+A keeps its normal
            // select-all-text meaning.
            _viewModel.SelectAllVisible();
            e.Handled = true;
        }
        else if (e.Key == Key.Delete && Keyboard.Modifiers == ModifierKeys.None && _viewModel.HasSelection &&
                 Keyboard.FocusedElement is not System.Windows.Controls.TextBox)
        {
            // Same path as the batch menu's Remove from Library: one confirmation for the
            // whole selection, undoable for ten seconds afterwards.
            _viewModel.BatchRemoveCommand.Execute(null);
            e.Handled = true;
        }
        else if (e.Key == Key.Escape && _viewModel.HasSelection)
        {
            _viewModel.ClearSelection();
            e.Handled = true;
        }
        else if (e.Key == Key.Escape && !string.IsNullOrEmpty(_viewModel.SearchText))
        {
            _viewModel.SearchText = string.Empty;
            e.Handled = true;
        }
        else if (e.Key == Key.Escape && Keyboard.Modifiers == ModifierKeys.None && BackToShowcase())
        {
            // Fullscreen mode's grid of all games, opened from the Showcase strip: Esc (and the controller's B) goes back.
            e.Handled = true;
        }
    }

    private bool FocusIsInHotkeyBox()
    {
        for (DependencyObject? up = Keyboard.FocusedElement as DependencyObject; up != null; up = up is Visual or System.Windows.Media.Media3D.Visual3D ? VisualTreeHelper.GetParent(up) : LogicalTreeHelper.GetParent(up))
        {
            if (up is HotkeyRecorderBox) return true;
        }
        return false;
    }

#if DEBUG
    internal bool GlobalSearchIsOpen => SearchOverlay.IsOpen;
    internal void SetGlobalSearchText(string text) => SearchOverlay.SetQuery(text);
#endif

    private void OnSearchButtonClick(object sender, RoutedEventArgs e) => OpenAskOrSearch();

    /// <summary>Opens the window's search over the page on screen.</summary>
    internal void OpenGlobalSearch(string? query = null)
    {
        RealizeSearchPages();
        LoadSearchData();
        SearchOverlay.Open();
        if (query != null) SearchOverlay.SetQuery(query);
    }

    /// <summary>
    /// System's tweaks are read when its page is first opened; search needs them before that, so they are read as a search
    /// opens. Once read, an open search lists again and Smart Search takes them.
    /// </summary>
    internal void LoadSearchData()
    {
        if (_viewModel.SystemVM.Tweaks.Count > 0) return;
        var load = _viewModel.SystemVM.LoadTweaksAsync();
        load.LogFailures("Search");
        load.ContinueWith(_ => Dispatcher.BeginInvoke(() =>
        {
            SearchOverlay.Requery();
            _askHost?.Refresh();
            _askEngine?.Reload();
            _askModel?.RefreshPhrasings();
            AskPanel.RefreshLines();
        }), System.Threading.CancellationToken.None, System.Threading.Tasks.TaskContinuationOptions.OnlyOnRanToCompletion,
            System.Threading.Tasks.TaskScheduler.Default);
    }

    private bool _searchPagesRealized;
    private long _searchPagesLayoutMs;

    /// <summary>
    /// Lays out Settings, System and About once so the rows their lists generate (a help topic, a tweak) exist
    /// to be read, whichever page is on screen. Done in one go on the UI thread - shown for no frame - and
    /// only the first time, when the search is opened (or a link leads to a card): most runs never search, so
    /// starting up doesn't pay for it. A page the user is looking at is left alone.
    /// </summary>
    private void RealizeSearchPages()
    {
        if (_searchPagesRealized) return;
        _searchPagesRealized = true;
        var timer = System.Diagnostics.Stopwatch.StartNew();
        foreach (var host in new[] { SettingsPageHost, AboutPageHost, SystemPageHost })
        {
            if (host.Visibility == Visibility.Visible) continue;
            host.Visibility = Visibility.Visible;
            host.Opacity = 0;
            host.UpdateLayout();
            host.ClearValue(UIElement.VisibilityProperty);
            host.ClearValue(UIElement.OpacityProperty);
        }
        _searchPagesLayoutMs = timer.ElapsedMilliseconds;
        LoggingService.Verbose("MainWindow", $"Search pages laid out in {_searchPagesLayoutMs} ms");
    }

    private IReadOnlyList<GlobalGroup> RunGlobalSearch(string query) => GlobalSearch.Find(
        query,
        games: _viewModel.Games.Where(c => !c.Game.IsHidden).Select(c => new NamedItem(c.Name, c.Category, c)),
        tools: _viewModel.IsToolsEnabled ? _viewModel.Tools.Tools.Select(c => new NamedItem(c.Name, c.Category, c)) : [],
        settings: SettingsPage.CardsPanel,
        system: SystemPage.CardsPanel,
        about: AboutPage.CardsPanel,
        activity: _viewModel.ActivityVM.Match(query),
        playStatsGames: _viewModel.PlayStatsVM.GamesWithPlay.Select(g => new NamedItem(g.Name, string.Empty, g.GameId)),
        help: _viewModel.HelpTopicIndex.SelectMany(g => g.Topics.Select(t => new NamedItem(t.Title, g.Label, t.Id))),
        notes: NoteItems(_viewModel.Games));

    /// <summary>
    /// Each game's note and journal entries for the Notes group, the note first and then the entries newest first, the
    /// marks that make cards and bullets left out of the words.
    /// </summary>
    internal static IEnumerable<NoteItem> NoteItems(IEnumerable<GameCardViewModel> games)
    {
        foreach (var card in games)
        {
            var game = card.Game;
            if (game.IsHidden || !game.HasNotes) continue;
            if (game.HasNoteText) yield return new NoteItem(card.Name, "Note", NoteCards.Plain(game.Notes), card);
            if (game.Journal is { } journal)
                foreach (var entry in journal.OrderByDescending(e => e.CreatedUtc))
                    yield return new NoteItem(card.Name, "Journal, " + entry.CreatedUtc.ToLocalTime().ToString("MMM d", System.Globalization.CultureInfo.CurrentCulture), entry.Text, card);
        }
    }

#if DEBUG
    /// <summary>For dev checks: what the search lists for a query, and where choosing the first line of each group lands.</summary>
    internal List<string> DescribeGlobalSearch(string query)
    {
        var lines = new List<string>();
        RealizeSearchPages();
        lines.Add($"pages laid out in {_searchPagesLayoutMs} ms");
        var timer = System.Diagnostics.Stopwatch.StartNew();
        LoadSearchData();
        WaitFor(() => _viewModel.SystemVM.Tweaks.Count > 0, TimeSpan.FromSeconds(10));
        lines.Add($"tweaks read in {timer.ElapsedMilliseconds} ms");
        // Several queries in one run, separated by "||": each listed in turn.
        if (query.Contains("||", StringComparison.Ordinal))
        {
            foreach (string one in query.Split("||", StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
            {
                lines.Add("Q: " + one);
                foreach (var group in RunGlobalSearch(one))
                {
                    lines.Add($"  [{group.Name}]");
                    foreach (var hit in group.Hits)
                        lines.Add($"    {hit.Kind}: {hit.Title} | {hit.Detail}" + (hit.Snippet.Length > 0 ? $" | {hit.Snippet}" : string.Empty));
                }
            }
            return lines;
        }
        timer.Restart();
        var groups = RunGlobalSearch(query);
        lines.Add($"search ran in {timer.ElapsedMilliseconds} ms");
        foreach (var group in groups)
        {
            lines.Add($"[{group.Name}]");
            foreach (var hit in group.Hits)
                lines.Add($"  {hit.Kind}: {hit.Title} | {hit.Detail}" + (hit.Snippet.Length > 0 ? $" | {hit.Snippet}" : string.Empty));
        }
        foreach (var group in groups.Where(g => g.Hits[0].Kind != GlobalHitKind.Game))
        {
            _viewModel.CurrentSection = NavSection.Library;
            ChooseGlobalHit(group.Hits[0], query);
            Dispatcher.Invoke(() => { }, System.Windows.Threading.DispatcherPriority.ContextIdle);
            lines.Add($"choose {group.Name}: section={_viewModel.CurrentSection}, settingsTab={_viewModel.SettingsVM.SelectedTab}, "
                + $"settingsText='{_viewModel.SettingsVM.SettingsSearchText}', aboutTab={_viewModel.CurrentAboutSection}, systemTab={_viewModel.SystemVM.CurrentSubSection}, "
                + $"toolsSelected={_viewModel.Tools.SelectedTools.Count}, librarySearch='{_viewModel.SearchText}', activitySearch='{_viewModel.ActivityVM.SearchText}'");
        }
        return lines;
    }
#endif

    /// <summary>
    /// Shows the Settings card with this heading, scrolled to and outlined, the way choosing it in Search
    /// everything does. The caller has already put Settings on screen on the card's tab. A heading that is no
    /// longer found leaves the tab as it is.
    /// </summary>
    internal void ShowSettingsCard(string title) => ShowCard(SettingsPage.CardsPanel, "Settings", title);

    internal void ShowAboutCard(string title) => ShowCard(AboutPage.CardsPanel, "About", title);

    /// <summary>A System page card by its heading, as Search everything shows it: its tab, scrolled to, outlined.</summary>
    internal void ShowSystemCard(string title) => ShowCard(SystemPage.CardsPanel, "System", title);

    /// <summary>
    /// A card by its heading, as Search everything shows it. A card not shown yet (System's hardware cards while the
    /// first read runs) is waited for, as a link waits for a row (<see cref="CardSearch.WhenShown"/>).
    /// </summary>
    private void ShowCard(System.Windows.Controls.Panel panel, string page, string title)
    {
        RealizeSearchPages();
        CardHit? Hit() => CardSearch.Find(panel, title).FirstOrDefault(h => h.Title == title);
        if (Hit() is { } hit)
        {
            CardSearch.GoTo(hit);
            return;
        }
        // Once the card is there (its data read), on whichever tab, with its page on screen: GoTo opens the tab and waits for it.
        CardSearch.WhenShown(panel, () => Hit() != null ? panel : null, _ =>
        {
            if (Hit() is { } shown) CardSearch.GoTo(shown);
        });
        LoggingService.Verbose("MainWindow", $"The {page} card '{title}' isn't shown yet; waiting for it.");
    }

    /// <summary>What Search everything lists while its box is empty: the last results chosen that are still there, or nothing when the list is off.</summary>
    private IReadOnlyList<GlobalGroup> RecentGlobalGroups()
    {
        var settings = _viewModel.Settings;
        if (!settings.RememberRecentSearches) return [];
        RealizeSearchPages();
        var hits = new List<GlobalHit>();
        foreach (var choice in settings.RecentSearchChoices)
        {
            var hit = ResolveRecent(choice);
            if (hit != null) hits.Add(hit);
        }
        return hits.Count == 0 ? [] : [new GlobalGroup("Recent", hits)];
    }

    /// <summary>A kept choice as a result again, or null when its game, tool or card is gone.</summary>
    private GlobalHit? ResolveRecent(RecentSearchChoice choice)
    {
        switch (choice.Kind)
        {
            case nameof(GlobalHitKind.Game):
                return _viewModel.Games.FirstOrDefault(c => c.Id == choice.Key && !c.Game.IsHidden) is { } game
                    ? new GlobalHit(GlobalHitKind.Game, game.Name, game.Category, string.Empty, game) : null;
            case nameof(GlobalHitKind.Tool):
                return _viewModel.IsToolsEnabled && _viewModel.Tools.Tools.FirstOrDefault(c => c.Id == choice.Key) is { } tool
                    ? new GlobalHit(GlobalHitKind.Tool, tool.Name, tool.Category, string.Empty, tool) : null;
            case nameof(GlobalHitKind.Setting): return RecentCard(GlobalHitKind.Setting, SettingsPage.CardsPanel, choice.Key);
            case nameof(GlobalHitKind.System): return RecentCard(GlobalHitKind.System, SystemPage.CardsPanel, choice.Key);
            case nameof(GlobalHitKind.About): return RecentCard(GlobalHitKind.About, AboutPage.CardsPanel, choice.Key);
            case nameof(GlobalHitKind.Help):
                return _viewModel.HelpTopicIndex.SelectMany(g => g.Topics.Select(t => (Group: g, Topic: t))).FirstOrDefault(x => x.Topic.Id == choice.Key) is { Topic: not null } help
                    ? new GlobalHit(GlobalHitKind.Help, help.Topic.Title, "Help · " + help.Group.Label, string.Empty, help.Topic.Id) : null;
            case nameof(GlobalHitKind.Activity):
                return new GlobalHit(GlobalHitKind.Activity, "Activity & History", "The page", string.Empty, string.Empty);
            case nameof(GlobalHitKind.PlayStats):
                if (choice.Key.Length == 0)
                    return new GlobalHit(GlobalHitKind.PlayStats, "Play Stats", "The page", string.Empty, null);
                return _viewModel.PlayStatsVM.GamesWithPlay.FirstOrDefault(g => g.GameId == choice.Key) is { } played
                    ? new GlobalHit(GlobalHitKind.PlayStats, $"{played.Name} in Play Stats", "All its playtime, by month", string.Empty, played.GameId) : null;
            default: return null;
        }
    }

    private static GlobalHit? RecentCard(GlobalHitKind kind, System.Windows.Controls.Panel page, string title) =>
        CardSearch.Find(page, title).FirstOrDefault(h => h.Title == title) is { } card
            ? new GlobalHit(kind, card.Title, card.TabLabel, string.Empty, card) : null;

    private void ClearRecentSearches()
    {
        _viewModel.Settings.RecentSearchChoices.Clear();
        _viewModel.SettingsVM.AutoSaveSettings();
    }

    /// <summary>Takes one result off the recent list (its x in either search).</summary>
    private void ForgetRecentSearch(GlobalHit hit)
    {
        if (RecentSearches.ToChoice(hit) is { } choice && RecentSearches.Remove(_viewModel.Settings.RecentSearchChoices, choice))
            _viewModel.SettingsVM.AutoSaveSettings();
    }

    /// <summary>Keeps what was chosen to be offered again, unless the list is off.</summary>
    private void RememberChoice(GlobalHit hit)
    {
        var settings = _viewModel.Settings;
        if (!settings.RememberRecentSearches || RecentSearches.ToChoice(hit) is not { } choice) return;
        if (RecentSearches.Add(settings.RecentSearchChoices, choice)) _viewModel.SettingsVM.AutoSaveSettings();
    }

    /// <summary>
    /// Over the Showcase, a game from search is picked first, as a tool from search is picked in its strip: the banner
    /// behind Game Details is its own, and closing it lands on its poster. Not one the strip doesn't show.
    /// </summary>
    private void PickOnShowcase(GameCardViewModel game)
    {
        var showcase = _viewModel.Library.Showcase;
        if (!LibraryPage.IsVisible || !showcase.IsShown || !showcase.Strip.Contains(game)) return;
        showcase.Current = game;
        LibraryPage.FocusGames(game);
    }

    /// <summary>Goes where a result points: a game opens its Game Details, a tool is selected on Tools, a card is shown on its page, tab and row.</summary>
    private void ChooseGlobalHit(GlobalHit hit, string query)
    {
        RememberChoice(hit);
        switch (hit.Kind)
        {
            case GlobalHitKind.Game when hit.Target is GameCardViewModel game:
                PickOnShowcase(game);
                _viewModel.OpenGameDetails(game);
                break;
            // A note: its game, picked on the Showcase as a game result is, and Game Details on its Notes tab.
            case GlobalHitKind.Note when hit.Target is GameCardViewModel noted:
                PickOnShowcase(noted);
                _viewModel.Library.OpenGameDetails(noted, startTab: GameDetailsTab.Notes);
                break;
            case GlobalHitKind.MoreGames:
                // "Every game matching": the whole library, so the tab and the attribute filters are put aside.
                _viewModel.CurrentSection = NavSection.Library;
                _viewModel.Library.SelectCategoryTab(LibraryConstants.AllCategory);
                _viewModel.Library.ClearFilters();
                _viewModel.SearchText = query;
                break;
            case GlobalHitKind.Tool when hit.Target is ToolCardViewModel tool:
                _viewModel.CurrentSection = NavSection.Tools;
                _viewModel.Tools.SearchText = string.Empty;
                _viewModel.Tools.ClearFilters();
                _viewModel.Tools.SelectedCategory = LibraryConstants.AllCategory;
                ToolsPage.ShowTool(tool);
                break;
            case GlobalHitKind.Activity:
                _viewModel.ActivityVM.Tab = ActivityTab.All;
                // Its entries with the words, filtered to them; the page itself (or a recent pick of it) unfiltered.
                _viewModel.ActivityVM.SearchText = hit.Target as string ?? string.Empty;
                _viewModel.CurrentSection = NavSection.Activity;
                break;
            case GlobalHitKind.PlayStats:
                _viewModel.CurrentSection = NavSection.PlayStats;
                if (hit.Target is string gameId) _viewModel.PlayStatsVM.ShowGameAllTime(gameId);
                break;
            case GlobalHitKind.Setting when hit.Target is CardHit card:
                _viewModel.CurrentSection = NavSection.Settings;
                _viewModel.SettingsVM.SettingsSearchText = query;
                CardSearch.GoTo(card);
                break;
            case GlobalHitKind.System when hit.Target is CardHit card:
                _viewModel.CurrentSection = NavSection.System;
                _viewModel.SystemVM.SystemSearchText = query;
                CardSearch.GoTo(card);
                break;
            case GlobalHitKind.About when hit.Target is CardHit card:
                _viewModel.CurrentSection = NavSection.About;
                _viewModel.AboutSearchText = query;
                CardSearch.GoTo(card);
                break;
            case GlobalHitKind.Help when hit.Target is string topicId:
                // After the search has closed, so the Help window has the keyboard.
                Dispatcher.BeginInvoke(() => HelpDialog.ShowTopic(this, topicId), System.Windows.Threading.DispatcherPriority.Background);
                break;
        }
    }

    /// <summary>Settings, System and About: pages of cards, searched from the window's search rather than a box of their own.</summary>
    private bool IsCardPage => _viewModel.CurrentSection is NavSection.Settings or NavSection.About or NavSection.System;

    /// <summary>
    /// The words marked on the card a search landed on, on the page on screen (the search's words, so the card shows why it
    /// was found). Escape clears them; leaving the page does too (MainViewModel.ResetPageOnLeave).
    /// </summary>
    private string MarkedWords
    {
        get => _viewModel.CurrentSection switch
        {
            NavSection.Settings => _viewModel.SettingsVM.SettingsSearchText,
            NavSection.About => _viewModel.AboutSearchText,
            NavSection.System => _viewModel.SystemVM.SystemSearchText,
            _ => string.Empty,
        };
        set
        {
            switch (_viewModel.CurrentSection)
            {
                case NavSection.Settings: _viewModel.SettingsVM.SettingsSearchText = value; break;
                case NavSection.About: _viewModel.AboutSearchText = value; break;
                case NavSection.System: _viewModel.SystemVM.SystemSearchText = value; break;
            }
        }
    }

#if DEBUG
    /// <summary>Dev captures: lands on the window search's best match on the page on screen, as choosing it would.</summary>
    internal void ChooseFirstSearchResult(string query)
    {
        var kind = _viewModel.CurrentSection switch
        {
            NavSection.Settings => GlobalHitKind.Setting,
            NavSection.About => GlobalHitKind.About,
            _ => GlobalHitKind.System,
        };
        LoadSearchData();
        if (RunGlobalSearch(query).SelectMany(g => g.Hits).FirstOrDefault(h => h.Kind == kind) is { } hit)
            ChooseGlobalHit(hit, query);
    }
#endif

    /// <summary>
    /// Escape clears the words marked on the card a search landed on. Handled here, bubbling, rather than in Window_PreviewKeyDown, so
    /// a control that uses Escape itself - the hotkey recorder cancelling, an open dropdown closing -
    /// gets it first; one that does marks it handled and this never runs. Escape in another text field
    /// is left to that field.
    ///
    /// <para>In Fullscreen mode it is the last step of Escape: with nothing left to close it goes back to Desktop mode.</para>
    /// </summary>
    private void Window_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Escape || Keyboard.Modifiers != ModifierKeys.None) return;
        if (EscapeFromFullScreen(e.IsRepeat, GamepadNavigator.IsSendingKey))
        {
            e.Handled = true;
            return;
        }
        if (string.IsNullOrEmpty(MarkedWords) || Keyboard.FocusedElement is System.Windows.Controls.TextBox) return;
        MarkedWords = string.Empty;
        e.Handled = true;
    }

    /// <summary>The library page's drop zone hands its drag back to the window that owns the drop.</summary>
    internal void HandleDragOverFromPage(DragEventArgs e) => Window_DragOver(this, e);

    /// <summary>The library page's drop zone hands its drop back to the window that owns it.</summary>
    internal void HandleDropFromPage(DragEventArgs e) => Window_Drop(this, e);

    private void Window_DragOver(object sender, DragEventArgs e)
    {
        if (e.Data.GetDataPresent(DataFormats.FileDrop))
        {
            e.Effects = DragDropEffects.Copy;
            e.Handled = true;
        }
        else
        {
            e.Effects = DragDropEffects.None;
        }
    }

    private void Window_Drop(object sender, DragEventArgs e)
    {
        Activate();
        Focus();
        if (e.Data.GetDataPresent(DataFormats.FileDrop))
        {
            string[]? files;
            try
            {
                files = e.Data.GetData(DataFormats.FileDrop) as string[];
            }
            catch (Exception ex)
            {
                // A source that offers FileDrop but cannot deliver it (virtual files from a mail
                // client or an archive tool) throws here, which reached the dispatcher's unhandled
                // handler and its "an error was logged" toast.
                LoggingService.Warn("MainWindow", $"Could not read the dropped files: {ex.Message}");
                return;
            }
            if (files != null && files.Length > 0)
            {
                // Defer to a fresh dispatcher cycle: this Drop handler still runs inside the
                // OS drag-and-drop operation's own nested message loop, and HandleFileDrop can
                // open a modal dialog (folder batch import / candidate picker) for multi-game
                // folders. Showing a modal dialog from inside that nested loop is a known WPF
                // reentrancy hazard - the dialog's state can end up correct while it visually
                // fails to close/repaint. Running it after the drop operation unwinds avoids that.
                Dispatcher.BeginInvoke(new Action(() => _viewModel.HandleFileDrop(files)),
                    System.Windows.Threading.DispatcherPriority.Background);
            }
        }
    }

    private void OnRequestMinimizeToTray()
    {
        // A tray-menu or hotkey launch while the window is already hidden has nothing to hide and
        // no placement to persist; the save was a full settings.json rewrite per launch.
        if (!IsVisible) return;
        // The full-screen Library stays on screen: hidden at once, it uncovered the desktop and the launcher for the
        // seconds before the game's window came up. The game covers it when it opens, and it is there when the game
        // ends (App.ReturnToFullScreenLibraryAfterGame brings it to the front).
        if (IsFullScreen) return;
        CaptureWindowPlacement();
        Hide();
        _viewModel.SettingsVM.AutoSaveSettings();
    }



    /// <summary>
    /// Explorer-style click-away: a mouse press that lands outside every game card (empty
    /// library space, headers, the toolbar, the sidebar) drops the multi-selection. This is the
    /// tunneling event on purpose: the library's ScrollViewer marks the bubbling MouseDown
    /// handled when it takes focus, so a press on the blank space between cards would never
    /// reach a Window.MouseDown handler. Presses on a card never clear here - its own input
    /// bindings decide (plain click clears and opens Details, Ctrl/Shift+click toggle), and a
    /// right-click on a selected card must keep the selection so
    /// <see cref="OnCardContextMenuOpening"/> can offer the batch menu for it. A press inside a
    /// text box (the search field) keeps the selection too, as Explorer does.
    /// </summary>
    private void Window_PreviewMouseDown(object sender, MouseButtonEventArgs e)
    {
        var source = e.OriginalSource as DependencyObject;

        // The Tools page gets the same click-away: a press on anything but a tool drops its
        // selection. The scrollbar is exempt, so scrolling to reach more tools keeps it.
        if (_viewModel.CurrentSection == NavSection.Tools)
        {
            if (_viewModel.Tools.SelectedTools.Count == 0) return;
            if (IsWithin(source, static fe => fe.DataContext is ToolCardViewModel or ToolShowcaseTile)) return;
            if (IsWithin(source, static fe => fe is System.Windows.Controls.TextBox or System.Windows.Controls.Primitives.ScrollBar)) return;
            if (IsWithin(source, static fe => fe.Name == "ToolsSelectionBar")) return;
            ToolsPage.ClearSelection();
            return;
        }

        if (!_viewModel.HasSelection) return;
        if (IsWithin(source, static fe => fe.DataContext is GameCardViewModel)) return;
        // The scrollbar too, so scrolling to reach more games keeps the selection, as on Tools.
        if (IsWithin(source, static fe => fe is System.Windows.Controls.TextBox or System.Windows.Controls.Primitives.ScrollBar)) return;
        // The selection bar acts on the selection, so a press on it must not drop it.
        if (IsWithin(source, static fe => fe.Name == "SelectionBar")) return;
        _viewModel.ClearSelection();
    }

    private static bool IsWithin(DependencyObject? node, Func<FrameworkElement, bool> predicate)
    {
        while (node != null)
        {
            if (node is FrameworkElement fe && predicate(fe)) return true;
            node = node is Visual || node is System.Windows.Media.Media3D.Visual3D
                ? VisualTreeHelper.GetParent(node)
                : LogicalTreeHelper.GetParent(node);
        }
        return false;
    }

}
