using System;
using System.Collections;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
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

/// <summary>
/// The Tools page: saved program shortcuts with tools-only categories, favorites, search, sort and
/// three views. Follows the Library's look and workflow where it applies, and none of its game
/// features (no sessions, profiles, scripts, playtime or metadata). See docs/apps-section-plan.md.
/// </summary>
public sealed class ToolsViewModel : StatusPageViewModel
{
    private readonly StorageService _storage;
    private readonly IconExtractorService _icons;
    private readonly ShortcutService _shortcuts;
    private readonly ToolLauncherService _launcher;
    private readonly XboxScannerService _xboxScanner;
    private readonly AppSettings _settings;

    /// <summary>Tools waiting in the launch delay or at an admin prompt: a second press is ignored until they finish.</summary>
    private readonly HashSet<string> _launchesInFlight = new(StringComparer.Ordinal);

    private string _selectedCategory;
    private string _searchText = string.Empty;
    /// <summary>The box's words are read with a typo allowed: no tool matched them as typed.</summary>
    private bool _searchTypos;

    public ToolsViewModel(StorageService storage, IconExtractorService icons, ShortcutService shortcuts, ToolLauncherService launcher, XboxScannerService xboxScanner, AppSettings settings)
        : base("Tools")
    {
        _storage = storage;
        _icons = icons;
        _shortcuts = shortcuts;
        _launcher = launcher;
        _xboxScanner = xboxScanner;
        _settings = settings;
        ToolListColumns.Instance.Attach(settings.ToolsColumnWidths, widths =>
        {
            _settings.ToolsColumnWidths = widths;
            SaveSettings();
        });
        _selectedCategory = string.IsNullOrWhiteSpace(settings.LastToolsCategoryTab) ? LibraryConstants.AllCategory : settings.LastToolsCategoryTab;

        Filter = new ToolFilterViewModel(OnFilterChanged,
            saved: settings.SavedToolFilters,
            onSavedChanged: filters =>
            {
                _settings.SavedToolFilters = filters.ToList();
                SaveSettings();
            });
        Filter.RestoreKeys(settings.ToolFilterKeys);
        Filter.CountProvider = CountForFilterSummary;

        // A sort saved under its name before 2.0.0-beta.2 ("Alphabetical (Z - A)") opens as its sort, turned round.
        (_settings.ToolsSortOption, _settings.ToolsSortReversed) =
            ToolCatalog.NormalizePageSortOption(_settings.ToolsSortOption, _settings.ToolsSortReversed);

        FilteredTools = new ListCollectionView(Tools)
        {
            Filter = item => item is ToolCardViewModel card
                && ToolCatalog.IsInTab(card.Tool, SelectedCategory)
                && ToolCatalog.MatchesSearch(card.Tool, SearchText, _searchTypos)
                && Filter.Matches(card),
            CustomSort = new CardComparer(this)
        };

        Showcase = new ToolShowcaseViewModel(FilteredTools, fullScreen: false);
        Showcase.OpenDetails = card => OpenDetails(card, Showcase);
        Showcase.TabName = () => SelectedCategory == LibraryConstants.AllCategory ? "All Tools" : SelectedCategory;
        SetViewModeCommand = new RelayCommand(mode => ViewMode = mode?.ToString() ?? ToolCatalog.ViewLargeIcons);
        AddToolCommand = new RelayCommand(AddToolFromPicker);
        OpenAppsFolderCommand = new RelayCommand(OpenAppsFolder);
        ClearSearchCommand = new RelayCommand(() => SearchText = string.Empty);
    }

    // ------------------------------------------------------------------ collections & state

    public ObservableCollection<ToolCardViewModel> Tools { get; } = new();

    /// <summary>The toolbar's filter flyout: kind and per-tool state. Runs on top of the category tabs and the filter box, never instead of them.</summary>
    public ToolFilterViewModel Filter { get; }

    private void OnFilterChanged()
    {
        RefreshView();
        // A selection made under one filter must not be acted on invisibly under another.
        SelectionClearRequested?.Invoke();
        _settings.ToolFilterKeys = Filter.ActiveKeys();
        SaveSettings();
    }

    /// <summary>"Showing 3 of 9": the tools the tab and the box would show, and how many of them the ticks keep.</summary>
    private (int Shown, int InView) CountForFilterSummary()
    {
        int inView = 0, shown = 0;
        foreach (var card in Tools)
        {
            if (!ToolCatalog.IsInTab(card.Tool, SelectedCategory) || !ToolCatalog.MatchesSearch(card.Tool, SearchText, _searchTypos)) continue;
            inView++;
            if (Filter.Matches(card)) shown++;
        }
        return (shown, inView);
    }

    /// <summary>
    /// True when the list is empty only because of the filter flyout: there are tools and the tab and box
    /// would show some, but a tick box is hiding them. Drives the "Clear Filters" button in the empty
    /// state, so a filter kept from an earlier run can never read as tools that went missing.
    /// </summary>
    public bool IsEmptyBecauseOfFilters => HasAnyTools && Filter.HasActiveFilters && IsFilteredEmpty && CountForFilterSummary().InView > 0;

    /// <summary>Clears every filter tick: the empty state's escape hatch and the flyout's button.</summary>
    public void ClearFilters() => Filter.ClearAll();
    public ICollectionView FilteredTools { get; }
    public ObservableCollection<CategoryTabItem> CategoryTabs { get; } = new();

    public ICommand SetViewModeCommand { get; }
    public ICommand AddToolCommand { get; }
    public ICommand OpenAppsFolderCommand { get; }
    public ICommand ClearSearchCommand { get; }

    /// <summary>Set by App: the same launch popup games use.</summary>
    public ILaunchPopup? LaunchPopup { get; set; }
    /// <summary>Set by MainViewModel: the in-window "Launching..." notice games use.</summary>
    public Action<string>? ShowLaunchNotice { get; set; }
    public Action? HideLaunchNotice { get; set; }

    /// <summary>Set by the main view model: whether Fullscreen mode is on, where an app opens maximized.</summary>
    public Func<bool>? IsInFullscreenMode { get; set; }

    /// <summary>Maximizes the app's window once it shows (AppWindowMaximizer); replaced by tests.</summary>
    internal Func<ToolEntry, Task> MaximizeAppWindow { get; set; } = AppWindowMaximizer.MaximizeAppWindowAsync;

    /// <summary>
    /// An app started in Fullscreen mode (its Apps tab) opens maximized, to fill the TV as the Library did. Not a script:
    /// its console is not an app's window. Asked when the launch is, not once it has started.
    /// </summary>
    internal bool OpensMaximized(ToolCardViewModel card) => IsInFullscreenMode?.Invoke() == true && !card.IsScript;

    /// <summary>Tools were added, removed or edited: hotkeys and the tray menu need rebuilding.</summary>
    public event Action? ToolsChanged;

    /// <summary>The tab before (-1) or after (+1) the selected one, as in the Library: Ctrl+Tab.</summary>
    public bool StepCategoryTab(int delta) => CategoryTabItem.Step(CategoryTabs, delta);

    public string SelectedCategory
    {
        get => _selectedCategory;
        set
        {
            string next = string.IsNullOrWhiteSpace(value) ? LibraryConstants.AllCategory : value;
            if (string.Equals(_selectedCategory, next, StringComparison.Ordinal)) return;
            _selectedCategory = next;
            _settings.LastToolsCategoryTab = next;
            SaveSettings();
            foreach (var tab in CategoryTabs)
            {
                tab.IsSelected = string.Equals(tab.Name, next, StringComparison.OrdinalIgnoreCase);
            }
            OnPropertyChanged();
            RefreshView();
            SelectionClearRequested?.Invoke();
        }
    }

    /// <summary>
    /// The selection should be dropped: the search or the category tab changed, so a selected tool
    /// may no longer be on screen and must not be changed or removed by a batch action unseen.
    /// The view owns the list's selection, so it does the clearing.
    /// </summary>
    public event Action? SelectionClearRequested;

    public string SearchText
    {
        get => _searchText;
        set
        {
            string next = value ?? string.Empty;
            if (_searchText == next) return;
            _searchText = next;
            _searchTypos = ToolCatalog.SearchNeedsTypos(Tools.Select(c => c.Tool), next);
            OnPropertyChanged();
            RefreshView();
            SelectionClearRequested?.Invoke();
        }
    }

    public IReadOnlyList<string> SortOptions => ToolCatalog.PageSortOptions;

    public string SelectedSortOption
    {
        get => ToolCatalog.NormalizePageSortOption(_settings.ToolsSortOption).Option;
        set
        {
            string next = ToolCatalog.NormalizePageSortOption(value).Option;
            if (next == SelectedSortOption && _settings.ToolsSortOption == next) return;
            _settings.ToolsSortOption = next;
            // A different sort starts the way it reads most usefully; the arrow turns it round.
            _settings.ToolsSortReversed = false;
            SaveSettings();
            OnPropertyChanged();
            OnSortDirectionChanged();
        }
    }

    /// <summary>The sort box's option runs the other way (the arrow beside it). Saved, like the option.</summary>
    public bool IsSortReversed
    {
        get => _settings.ToolsSortReversed;
        set
        {
            if (_settings.ToolsSortReversed == value) return;
            _settings.ToolsSortReversed = value;
            SaveSettings();
            OnSortDirectionChanged();
        }
    }

    // --- The List view's column headers: click one to sort by it, again to turn it round, as on the Library page ---

    public const string ColumnTitle = ListColumnWidths.Title;

    /// <summary>The sort a column header orders by; null for a column with none.</summary>
    internal static string? OptionForColumn(string? column) => column switch
    {
        ColumnTitle => ToolCatalog.PageSortName,
        ToolListColumns.Type => ToolCatalog.PageSortType,
        ToolListColumns.Category => ToolCatalog.PageSortCategory,
        ToolListColumns.WithGames => ToolCatalog.PageSortWithGamesFirst,
        ToolListColumns.LastUsed => ToolCatalog.SortRecentlyUsed,
        ToolListColumns.Hotkey => ToolCatalog.PageSortHotkey,
        _ => null,
    };

    /// <summary>The column a sort orders by; null for Favorites First and Recently Added, which have none.</summary>
    internal static string? ColumnOf(string? option) => option switch
    {
        ToolCatalog.PageSortName => ColumnTitle,
        ToolCatalog.PageSortType => ToolListColumns.Type,
        ToolCatalog.PageSortCategory => ToolListColumns.Category,
        ToolCatalog.PageSortWithGamesFirst => ToolListColumns.WithGames,
        ToolCatalog.SortRecentlyUsed => ToolListColumns.LastUsed,
        ToolCatalog.PageSortHotkey => ToolListColumns.Hotkey,
        _ => null,
    };

    private ICommand? _sortByColumnCommand;
    public ICommand SortByColumnCommand => _sortByColumnCommand ??= new RelayCommand(p => SortByColumn(p as string));

    /// <summary>A column header was clicked: sort by it, or, when the list already is, turn the order round.</summary>
    internal void SortByColumn(string? column)
    {
        if (OptionForColumn(column) is not { } option) return;
        if (ColumnOf(SelectedSortOption) == column) IsSortReversed = !IsSortReversed;
        else SelectedSortOption = option;
    }

    private string ArrowFor(string column) => ColumnOf(SelectedSortOption) == column ? (IsSortAscending ? "▲" : "▼") : string.Empty;
    public string TitleSortArrow => ArrowFor(ColumnTitle);
    public string TypeSortArrow => ArrowFor(ToolListColumns.Type);
    public string CategorySortArrow => ArrowFor(ToolListColumns.Category);
    public string WithGamesSortArrow => ArrowFor(ToolListColumns.WithGames);
    public string LastUsedSortArrow => ArrowFor(ToolListColumns.LastUsed);
    public string HotkeySortArrow => ArrowFor(ToolListColumns.Hotkey);

    /// <summary>The order runs A to Z or oldest first: what the Up arrow means, as on the Library page.</summary>
    public bool IsSortAscending => ToolCatalog.IsNaturallyAscending(SelectedSortOption) ^ IsSortReversed;
    public string SortDirectionGlyph => IsSortAscending ? Glyphs.Up : Glyphs.Down;
    public string SortDirectionToolTip => IsSortAscending ? "Ascending order. Click to reverse it" : "Descending order. Click to reverse it";

    private ICommand? _reverseSortCommand;
    public ICommand ReverseSortCommand => _reverseSortCommand ??= new RelayCommand(() => IsSortReversed = !IsSortReversed);

    private void OnSortDirectionChanged()
    {
        OnPropertyChanged(nameof(IsSortReversed));
        OnPropertyChanged(nameof(IsSortAscending));
        OnPropertyChanged(nameof(SortDirectionGlyph));
        OnPropertyChanged(nameof(SortDirectionToolTip));
        foreach (string arrow in new[] { nameof(TitleSortArrow), nameof(TypeSortArrow), nameof(CategorySortArrow), nameof(WithGamesSortArrow),
                     nameof(LastUsedSortArrow), nameof(HotkeySortArrow) })
            OnPropertyChanged(arrow);
        RefreshView();
    }

    public string ViewMode
    {
        get => ToolCatalog.NormalizeViewMode(_settings.ToolsViewMode);
        set
        {
            string next = ToolCatalog.NormalizeViewMode(value);
            if (next == ViewMode && _settings.ToolsViewMode == next) return;
            _settings.ToolsViewMode = next;
            SaveSettings();
            OnPropertyChanged();
            OnPropertyChanged(nameof(IsLargeIconsView));
            OnPropertyChanged(nameof(IsSmallIconsView));
            OnPropertyChanged(nameof(IsListView));
            OnPropertyChanged(nameof(IsShowcaseView));
            OnPropertyChanged(nameof(ShowListHeader));
        }
    }

    public bool IsLargeIconsView => ViewMode == ToolCatalog.ViewLargeIcons;
    public bool IsSmallIconsView => ViewMode == ToolCatalog.ViewSmallIcons;
    public bool IsListView => ViewMode == ToolCatalog.ViewList;
    public bool IsShowcaseView => ViewMode == ToolCatalog.ViewShowcase;

    /// <summary>The Showcase view: the page's tools, in its tab, search, filters and sort.</summary>
    public ToolShowcaseViewModel Showcase { get; }


    public bool HasAnyTools => Tools.Count > 0;
    public bool IsFilteredEmpty => FilteredTools.IsEmpty;
    public bool ShowEmptyLibrary => !HasAnyTools;
    public bool ShowFavoritesEmpty => HasAnyTools && IsFilteredEmpty && SearchText.Trim().Length == 0
        && !Filter.HasActiveFilters
        && string.Equals(SelectedCategory, LibraryConstants.FavoritesCategory, StringComparison.OrdinalIgnoreCase);
    /// <summary>The search or tab shows none. Not when the filters alone empty the list: that has its own "Hidden by your filters", as on the Library.</summary>
    public bool ShowNoMatches => HasAnyTools && IsFilteredEmpty && !ShowFavoritesEmpty && !IsEmptyBecauseOfFilters;
    public bool ShowListHeader => IsListView && !IsFilteredEmpty;
    public string ToolCountDisplay => EnglishText.Count(Tools.Count, "tool");

    /// <summary>Every tool's launch hotkey, for MainViewModel's single registration pass.</summary>
    public IEnumerable<HotkeyBinding> HotkeyBindings => Tools.Select(c => ToolCatalog.HotkeyBindingFor(c.Tool));

    /// <summary>The tray's Tools submenu: every tool, in the tray's own sort order.</summary>
    public IReadOnlyList<ToolCardViewModel> TrayTools() =>
        ToolCatalog.Sort(Tools, c => c.Tool, _settings.ToolsTraySortOption).ToList();

    public ToolCardViewModel? FindCard(string id) => Tools.FirstOrDefault(c => c.Id == id);

    /// <summary>A tool was just started: Fullscreen mode's Apps strip, most recently opened first, re-sorts.</summary>
    public event Action? ToolUsed;

    /// <summary>
    /// The tool was just started - from its card, the tray or its hotkey, or with a game - so it is the most recently
    /// used. Saved at once, and the list re-sorted when it is in Recently Used order.
    /// </summary>
    internal void RecordUsed(string toolId)
    {
        var card = FindCard(toolId);
        if (card == null) return;
        card.Tool.LastUsedUtc = DateTime.UtcNow;
        card.NotifyUsed();
        Save();
        RefreshView();
        ToolUsed?.Invoke();
    }

    /// <summary>After each hotkey registration: marks the tools whose hotkey Windows refused, for the "Hotkey not working" filter.</summary>
    internal void SetInactiveHotkeys(IReadOnlySet<string> toolIds)
    {
        foreach (var card in Tools) card.IsHotkeyInactive = card.HasHotkey && toolIds.Contains(card.Id);
        Filter.RefreshAvailability(Tools);
        RefreshView();
    }

    private volatile IReadOnlyList<ToolEntry> _snapshot = [];

    /// <summary>
    /// Every tool, as of the last load or change. For the launch thread, which starts the tools that
    /// start with games and must not walk <see cref="Tools"/> while the UI changes it.
    /// </summary>
    public IReadOnlyList<ToolEntry> ToolsSnapshot => _snapshot;

    private void TakeSnapshot() => _snapshot = Tools.Select(c => c.Tool).ToList();

    // ------------------------------------------------------------------ load & save

    public void Load()
    {
        Tools.Clear();
        foreach (var tool in _storage.LoadTools())
        {
            Tools.Add(new ToolCardViewModel(tool, this, readNow: false));
        }
        TakeSnapshot();
        RebuildTabs();
        Filter.RefreshAvailability(Tools);
        RefreshView();
        if (!string.IsNullOrWhiteSpace(_storage.ToolsLoadWarning))
        {
            ShowProblem(_storage.ToolsLoadWarning);
        }
        LoadIconsInBackground();
        RecheckMissingInBackground().LogFailures("Tools");
    }

    /// <summary>The icons <see cref="Load"/> left for the background are on the cards: the tray menu, built before, draws them.</summary>
    public event Action? IconsLoaded;

    /// <summary>The icon read <see cref="Load"/> started; done once the cards have them.</summary>
    internal Task IconsLoad { get; private set; } = Task.CompletedTask;

    /// <summary>Reads every tool's icon off the UI thread and puts them on the cards together. Apart from the check for
    /// missing programs, which a sleeping disk or a lost network share can hold for many seconds.</summary>
    private void LoadIconsInBackground()
    {
        var snapshot = Tools.Select(c => (Card: c, c.Tool.IconPath)).ToList();
        if (snapshot.Count == 0) return;
        var dispatcher = Dispatcher.CurrentDispatcher;
        IconsLoad = Task.Run(() =>
        {
            var icons = snapshot.Select(s => (s.Card, Icon: ToolCardViewModel.LoadIcon(s.IconPath))).ToList();
            try
            {
                dispatcher.Invoke(() =>
                {
                    foreach (var (card, icon) in icons) card.ApplyIcon(icon);
                    // A saved "No icon" tick was applied while no card had one yet.
                    if (Filter.HasActiveFilters) RefreshView();
                    IconsLoaded?.Invoke();
                });
            }
            catch (OperationCanceledException)
            {
                // TrayTrigger closed meanwhile: there is no card left to show one.
            }
        });
        IconsLoad.LogFailures("Tools");
    }

    /// <summary>Dev screenshots only (App.DevDiagnostics): shows the given tools without saving anything.</summary>
    internal void ReplaceToolsForCapture(IEnumerable<ToolEntry> tools)
    {
        Tools.Clear();
        foreach (var tool in tools)
        {
            Tools.Add(new ToolCardViewModel(tool, this));
        }
        RebuildTabs();
        Filter.RefreshAvailability(Tools);
        RefreshView();
        OnPropertyChanged(string.Empty);
    }

    private void Save() => _storage.SaveTools(Tools.Select(c => c.Tool));

    /// <summary>Saves the tools after Smart Search changed one's fields, and refreshes its card.</summary>
    internal void SaveChanged(ToolCardViewModel card)
    {
        card.Refresh();
        Save();
    }

    /// <summary>The tools limited to a collection, by name: what deleting it would change.</summary>
    public IReadOnlyList<string> ToolsLimitedTo(string collection) => Tools
        .Where(c => c.Tool.OnlyForCollections is { } only && only.Any(o => string.Equals(o, collection, StringComparison.OrdinalIgnoreCase)))
        .Select(c => c.Name)
        .ToList();

    /// <summary>
    /// A collection was deleted in the Library: tools limited to it drop it. One that had only that
    /// collection would otherwise widen to every game, so it goes back to "Do nothing" instead, and the
    /// status line says so.
    /// </summary>
    public void DeleteCollection(string name)
    {
        var turnedOff = new List<string>();
        var edits = new List<(ToolCardViewModel Card, ToolChanges.ToolSettings Before)>();
        bool changed = false;
        foreach (var card in Tools)
        {
            var list = card.Tool.OnlyForCollections;
            if (list == null || !list.Any(c => string.Equals(c, name, StringComparison.OrdinalIgnoreCase))) continue;
            edits.Add((card, ToolChanges.Capture(card.Tool)));
            var rest = list.Where(c => !string.Equals(c, name, StringComparison.OrdinalIgnoreCase)).ToList();
            // A new list, not an edit in place (a launch on its own thread reads it).
            card.Tool.OnlyForCollections = rest;
            if (rest.Count == 0)
            {
                var tool = card.Tool;
                tool.StartWithGames = false;
                tool.WaitBeforeGame = false;
                tool.CloseAfterGames = false;
                tool.CloseForGames = false;
                tool.ReopenAfterGames = false;
                turnedOff.Add(card.Name);
            }
            card.Refresh();
            changed = true;
        }
        if (!changed) return;
        CommitChanges(turnedOff.Count == 0 ? null : $"Collection \"{name}\" was deleted, so {string.Join(", ", turnedOff)} no longer start or close with games.");
        // In Activity too: a tool that stops starting or closing with games is the change a player looks for there.
        RecordBatchEdit(edits, goneCollection: name);
    }

    /// <summary>
    /// A collection was renamed in the Library: tools limited to it follow, so their Start/Close with
    /// games keeps applying to the same games.
    /// </summary>
    public void RenameCollection(string oldName, string newName)
    {
        bool changed = false;
        foreach (var card in Tools)
        {
            var list = card.Tool.OnlyForCollections;
            if (list == null || !list.Any(c => string.Equals(c, oldName, StringComparison.OrdinalIgnoreCase))) continue;
            // A new list, not an edit in place: a launch on its own thread reads it (ToolCatalog.AppliesToGame).
            card.Tool.OnlyForCollections = list
                .Select(c => string.Equals(c, oldName, StringComparison.OrdinalIgnoreCase) ? newName : c)
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();
            card.Refresh();
            changed = true;
        }
        if (changed) CommitChanges();
    }

    private void SaveSettings() => _storage.SaveSettings(_settings, source: "ToolsViewModel");

    /// <summary>A missing check is running: a path on a lost network share can hold one for many seconds.</summary>
    private volatile bool _isRecheckingMissing;

    /// <summary>
    /// Each time the page opens (and when the window comes back on it from the tray): checks again, in the background,
    /// whether each tool's program or Store app is still there, so one uninstalled while TrayTrigger was running shows
    /// MISSING (and one put back loses it) without a restart. Only a card whose answer changed is touched, so the list
    /// doesn't redraw. One check runs at a time, and each answer is for the path or app it read.
    /// </summary>
    public Task RecheckMissingInBackground()
    {
        if (_isRecheckingMissing) return Task.CompletedTask;
        var snapshot = Tools.Select(c => (Card: c, StoreApp: c.IsStoreApp, c.Tool.TargetPath, c.Tool.AppId)).ToList();
        if (snapshot.Count == 0) return Task.CompletedTask;
        _isRecheckingMissing = true;
        var dispatcher = Dispatcher.CurrentDispatcher;
        return Task.Run(() =>
        {
            try
            {
                var results = snapshot
                    .Select(s => (s.Card, s.TargetPath, s.AppId, Missing: ToolCardViewModel.IsGone(s.StoreApp, s.AppId, s.TargetPath)))
                    .ToList();
                dispatcher.Invoke(() => ApplyMissing(results));
            }
            catch (OperationCanceledException)
            {
                // TrayTrigger closed while the check ran: there is no page left to mark.
            }
            finally
            {
                _isRecheckingMissing = false;
            }
        });
    }

    /// <summary>
    /// The background check's answers, on the UI thread. A tool removed meanwhile is skipped, and so is one located or
    /// edited since the check read it: the answer was for the path it had then.
    /// </summary>
    internal void ApplyMissing(IReadOnlyList<(ToolCardViewModel Card, string TargetPath, string AppId, bool Missing)> results)
    {
        var changed = results
            .Where(r => r.Card.IsMissing != r.Missing && Tools.Contains(r.Card)
                        && r.Card.Tool.TargetPath == r.TargetPath && r.Card.Tool.AppId == r.AppId)
            .Select(r => (r.Card, r.Missing))
            .ToList();
        if (changed.Count == 0) return;
        foreach (var (card, missing) in changed)
        {
            card.SetMissing(missing);
            LoggingService.Info("Tools", missing ? $"'{card.Name}' is missing: its program is no longer there." : $"'{card.Name}' is back: its program is there again.");
        }
        Filter.RefreshAvailability(Tools);
        if (Filter.HasActiveFilters) RefreshView();
    }

    /// <summary>After any change to the tools: tabs, view, disk, then hotkeys and tray.</summary>
    private void CommitChanges(string? status = null)
    {
        TakeSnapshot();
        RebuildTabs();
        Filter.RefreshAvailability(Tools);
        RefreshView();
        Save();
        if (status != null) StatusMessage = status;
        ToolsChanged?.Invoke();
    }

    private void RebuildTabs()
    {
        var tabs = ToolCatalog.TabsFor(Tools.Select(c => c.Tool));
        string? kept = tabs.FirstOrDefault(t => string.Equals(t, _selectedCategory, StringComparison.OrdinalIgnoreCase));
        if (kept == null)
        {
            // The selected category's last tool left it: back to All, as the Library does.
            _selectedCategory = LibraryConstants.AllCategory;
            _settings.LastToolsCategoryTab = LibraryConstants.AllCategory;
        }
        else
        {
            _selectedCategory = kept;
        }

        CategoryTabs.Clear();
        foreach (string tab in tabs)
        {
            string display = tab == LibraryConstants.AllCategory ? "All Tools" : tab;
            bool isSelected = string.Equals(tab, _selectedCategory, StringComparison.OrdinalIgnoreCase);
            CategoryTabs.Add(new CategoryTabItem(tab, display, isSelected, name => SelectedCategory = name));
        }
        OnPropertyChanged(nameof(SelectedCategory));
    }

    private void RefreshView()
    {
        FilteredTools.Refresh();
        OnPropertyChanged(nameof(HasAnyTools));
        OnPropertyChanged(nameof(IsFilteredEmpty));
        OnPropertyChanged(nameof(ShowEmptyLibrary));
        OnPropertyChanged(nameof(ShowFavoritesEmpty));
        OnPropertyChanged(nameof(ShowNoMatches));
        OnPropertyChanged(nameof(IsEmptyBecauseOfFilters));
        OnPropertyChanged(nameof(ShowListHeader));
        OnPropertyChanged(nameof(ToolCountDisplay));
    }

    // ------------------------------------------------------------------ adding

    private void AddToolFromPicker()
    {
        var dialog = new OpenFileDialog
        {
            Title = "Add Tool",
            Filter = "Programs, scripts and shortcuts (*.exe;*.bat;*.cmd;*.ps1;*.lnk)|*.exe;*.bat;*.cmd;*.ps1;*.lnk",
            Multiselect = true,
            CheckFileExists = true
        };
        if (FileDialogCloak.Show(dialog) == true)
        {
            AddFiles(dialog.FileNames);
        }
    }

    /// <summary>
    /// Opens Windows' Applications folder (shell:AppsFolder), every app in the Start menu, so one can be
    /// dragged onto the page. The only way to add a Store app, which has no .exe for Add Tool to pick.
    /// </summary>
    private void OpenAppsFolder() => ShellOpen.OpenFolder("shell:AppsFolder", "Tools", "the Applications folder");

    /// <summary>Files dropped on the Tools page (or anywhere on the window while it is showing).</summary>
    public void HandleDrop(string[] files) => AddFiles(files.Where(f => !string.IsNullOrWhiteSpace(f)));

    /// <summary>Apps dropped from shell:AppsFolder, which come as shell items with no file path.</summary>
    public void HandleShellDrop(IReadOnlyList<ShellApp> apps) => AddCandidates(apps.Select(ShellCandidate).OfType<ToolCandidate>());

    private void AddFiles(IEnumerable<string> paths) => AddCandidates(paths.Select(FileCandidate).OfType<ToolCandidate>());

    /// <summary>A tool about to be added (<see cref="Tool"/>), or why the dropped item can't be one (<see cref="Reason"/>).</summary>
    /// <param name="Label">How the item is named in the "Not Added" list and the log.</param>
    /// <param name="IconSource">Where the icon comes from: a file, or a Store app's <see cref="ToolCatalog.AppsFolderPath"/>. Not extracted until the tool is really added.</param>
    private sealed record ToolCandidate(string Label, ToolEntry? Tool, string? Reason, string IconSource = "");

    /// <summary>The candidate for a dropped or picked file. Null for a file that is gone, which is skipped silently.</summary>
    private ToolCandidate? FileCandidate(string path)
    {
        string label = Path.GetFileName(path);
        if (Directory.Exists(path)) return new ToolCandidate(label, null, "it's a folder; drop the program or its shortcut instead");
        if (!File.Exists(path)) return null;

        var tool = TryCreateTool(path, out string? reason, out string iconSource);
        return new ToolCandidate(label, tool, reason, iconSource);
    }

    private ToolCandidate? ShellCandidate(ShellApp app)
    {
        if (app.FilePath != null) return FileCandidate(app.FilePath);

        string label = app.Name.Length > 0 ? app.Name : "Unnamed app";
        if (app.AppId != null)
        {
            if (XboxGameReason(app.AppId) is { } gameReason) return new ToolCandidate(label, null, gameReason);
            return new ToolCandidate(label, NewStoreAppTool(label, app.AppId), null, ToolCatalog.AppsFolderPath(app.AppId));
        }
        if (app.ProgramPath != null)
        {
            // The same rules as a dropped .exe, named the way Windows shows the app rather than after its file.
            var candidate = FileCandidate(app.ProgramPath) ?? new ToolCandidate(label, null, "its file doesn't exist");
            if (candidate.Tool != null) candidate.Tool.Name = label;
            return candidate with { Label = label };
        }
        return new ToolCandidate(label, null, "it isn't a program or a Store app");
    }

    private string? XboxGameReason(string appId) => ToolCatalog.GameReason(appId, id => _xboxScanner.FindByAumid(id) != null);

    /// <summary>A Game Pass or Store game's own .exe (under its install or package folder) is refused like the game itself.</summary>
    private string? XboxGameProgramReason(string target) =>
        string.Equals(Path.GetExtension(target), ".exe", StringComparison.OrdinalIgnoreCase)
            ? ToolCatalog.GameReason(target, _xboxScanner.ScanInstalledGames([]).SelectMany(g => new[] { g.InstallDir, g.PackageRoot }))
            : null;

    private ToolEntry NewStoreAppTool(string name, string appId, string arguments = "") => new()
    {
        Name = name,
        AppId = appId.Trim(),
        Arguments = arguments,
        Category = ToolCatalog.CategoryForNewTool(SelectedCategory)
    };

    private void AddCandidates(IEnumerable<ToolCandidate> candidates)
    {
        var added = new List<ToolEntry>();
        var skipped = new List<string>();
        Window? owner = WindowHelper.ActiveOwner();

        foreach (var candidate in candidates)
        {
            if (candidate.Tool is not { } tool)
            {
                skipped.Add($"{candidate.Label} - {candidate.Reason}");
                LoggingService.Warn("Tools", $"Skipped '{candidate.Label}': {candidate.Reason}.");
                continue;
            }
            string iconSource = candidate.IconSource;

            // The same program with other arguments is a different tool (cmd.exe running another script).
            var duplicate = Tools.FirstOrDefault(c => ToolCatalog.IsSameLaunch(c.Tool, tool));
            if (duplicate != null && !DialogHost.Current.Confirm(
                    owner,
                    "Tool Already Added",
                    $"\"{duplicate.Name}\" is already in Tools.",
                    "Add it again anyway?",
                    confirmText: "Add Anyway",
                    cancelText: "Skip"))
            {
                continue;
            }

            // Only once it is really being added, so a skipped duplicate leaves no icon file behind.
            tool.IconPath = _icons.ExtractAndCacheIcon(tool.Id, iconSource, tool.Name);
            tool.AddedUtc = DateTime.UtcNow;
            Tools.Add(new ToolCardViewModel(tool, this));
            added.Add(tool);
            LoggingService.Info("Tools", $"Added tool '{tool.Name}' ('{ToolCatalog.LaunchDisplay(tool)}', category '{tool.Category}', run as admin {tool.RunAsAdmin}).");
        }

        if (added.Count > 0)
        {
            CommitChanges(added.Count == 1 ? $"Added \"{added[0].Name}\"." : $"Added {added.Count} tools.");
            // A quiet Activity line, as for games added; its own group each time, as two adds are two things that happened.
            var (text, detail) = ToolChanges.DescribeAdded(added);
            ActivityService.Add(ActivityLevel.Activity, text, subject: added.Count == 1 ? added[0].Name : null, detail: detail,
                groupKey: $"tools.added|{DateTime.UtcNow.Ticks}");
        }

        if (skipped.Count > 0)
        {
            DialogHost.Current.ShowWarning(
                owner,
                "Not Added",
                skipped.Count == 1 ? "This wasn't added to Tools:" : "These weren't added to Tools:",
                string.Join("\n", skipped));
        }
    }

    /// <summary>The tool for a dropped or picked file, or null with <paramref name="reason"/>. <paramref name="iconSource"/> is where its icon comes from; it isn't extracted here.</summary>
    private ToolEntry? TryCreateTool(string path, out string? reason, out string iconSource)
    {
        string ext = Path.GetExtension(path);
        string target;
        string arguments = string.Empty;
        string workingDirectory;
        bool runAsAdmin = false;
        iconSource = string.Empty;

        if (string.Equals(ext, ".lnk", StringComparison.OrdinalIgnoreCase))
        {
            var shortcut = _shortcuts.Resolve(path);
            reason = ToolCatalog.GameReason(shortcut);
            if (reason != null) return null;
            target = shortcut.TargetPath;
            arguments = shortcut.Arguments;
            workingDirectory = shortcut.WorkingDirectory;
            runAsAdmin = shortcut.RunAsAdmin;

            // No file target: a shortcut to a shell item, made by dragging an app out of shell:AppsFolder.
            if (string.IsNullOrWhiteSpace(target) && _shortcuts.ResolveShellItemTarget(path) is { } shellTarget)
            {
                if (shellTarget.AppId != null)
                {
                    reason = XboxGameReason(shellTarget.AppId);
                    if (reason != null) return null;
                    iconSource = ToolCatalog.AppsFolderPath(shellTarget.AppId);
                    return NewStoreAppTool(ToolCatalog.NameFromFile(path), shellTarget.AppId, arguments);
                }
                if (shellTarget.ProgramPath != null)
                {
                    target = shellTarget.ProgramPath;
                    if (string.IsNullOrWhiteSpace(workingDirectory)) workingDirectory = Path.GetDirectoryName(target) ?? string.Empty;
                }
            }

            // A shortcut's own .ico wins; anything else (an index into a DLL) falls back to the program.
            iconSource = string.Equals(Path.GetExtension(shortcut.IconLocation), ".ico", StringComparison.OrdinalIgnoreCase) && File.Exists(shortcut.IconLocation)
                ? shortcut.IconLocation
                : target;
        }
        else if (string.Equals(ext, ".exe", StringComparison.OrdinalIgnoreCase) || ToolCatalog.IsScriptPath(path))
        {
            target = path;
            workingDirectory = Path.GetDirectoryName(path) ?? string.Empty;
            iconSource = path;
        }
        else
        {
            // A Steam game's Start menu or desktop entry is a .url: say where it belongs instead.
            reason = string.Equals(ext, ".url", StringComparison.OrdinalIgnoreCase) ? ToolCatalog.GameReason(_shortcuts.Resolve(path)) : null;
            reason ??= "it isn't a program (.exe) or a shortcut (.lnk)";
            return null;
        }

        reason = ToolCatalog.ValidateTarget(target) ?? XboxGameProgramReason(target);
        if (reason != null) return null;

        return new ToolEntry
        {
            Name = ToolCatalog.NameFromFile(path),
            TargetPath = target,
            Arguments = arguments,
            WorkingDirectory = workingDirectory,
            RunAsAdmin = runAsAdmin,
            Category = ToolCatalog.CategoryForNewTool(SelectedCategory)
        };
    }

    // ------------------------------------------------------------------ launching

    public void Launch(ToolCardViewModel card) => Launch(card, fromOutside: false);

    /// <param name="fromOutside">Started by its hotkey or from the tray menu, not in TrayTrigger's window: it opens as it
    /// always does, even while Fullscreen mode is on.</param>
    public void Launch(ToolCardViewModel card, bool fromOutside)
    {
        if (!_launchesInFlight.Add(card.Id))
        {
            LoggingService.Info("Tools", $"'{card.Name}' is already being launched; not launching again.");
            return;
        }

        var target = new LaunchTarget(card.Id, card.Name);
        card.RefreshState();
        if (card.IsMissing)
        {
            _launchesInFlight.Remove(card.Id);
            ShowMissing(card, target);
            return;
        }

        bool maximize = !fromOutside && OpensMaximized(card);

        // Same as a game: the notice first, then the launch after the shared delay.
        if (LaunchPopup?.TryBeginLaunch(target) != true)
        {
            ShowLaunchNotice?.Invoke($"Launching \"{card.Name}\"...");
        }

        var timer = new DispatcherTimer { Interval = LibraryViewModel.LaunchDispatchDelay };
        timer.Tick += (_, _) =>
        {
            timer.Stop();
            if (!Tools.Contains(card) || !_settings.EnableTools)
            {
                // Removed, or Tools turned off, during the delay: there's nothing to start any more.
                _launchesInFlight.Remove(card.Id);
                HideLaunchNotice?.Invoke();
                LaunchPopup?.LaunchDispatched(card.Id);
                LoggingService.Info("Tools", $"'{card.Name}' was removed or Tools was turned off before it launched; not launching.");
                return;
            }
            DispatchAsync(card, target, maximize).LogFailures("Tools");
        };
        timer.Start();
    }

    private async Task DispatchAsync(ToolCardViewModel card, LaunchTarget target, bool maximize)
    {
        ToolLaunchResult result;
        try
        {
            // Off the UI thread: an admin prompt holds Process.Start until it is answered.
            result = await Task.Run(() => _launcher.Launch(card.Tool));
        }
        catch (Exception ex)
        {
            LoggingService.Error("Tools", $"Launch of tool '{card.Name}' threw: {ex.Message}", ex);
            result = new ToolLaunchResult(ToolLaunchOutcome.Failed, "Windows couldn't start it. The log has the details.");
        }
        finally
        {
            _launchesInFlight.Remove(card.Id);
        }
        OnLaunched(card, target, result, maximize);
    }

    /// <param name="maximize">The app opens maximized (<see cref="OpensMaximized"/>), once it has started.</param>
    internal void OnLaunched(ToolCardViewModel card, LaunchTarget target, ToolLaunchResult result, bool maximize = false)
    {
        switch (result.Outcome)
        {
            case ToolLaunchOutcome.Started:
            case ToolLaunchOutcome.ActivatedRunning:
                RecordUsed(card.Id);
                StatusMessage = $"Launched \"{card.Name}\".";
                LaunchPopup?.LaunchDispatched(card.Id);
                if (maximize) MaximizeAppWindow(card.Tool).LogFailures("Tools");
                break;

            case ToolLaunchOutcome.Cancelled:
                // The admin prompt was declined: the user's own choice, so nothing is shown.
                HideLaunchNotice?.Invoke();
                LaunchPopup?.LaunchDispatched(card.Id);
                break;

            case ToolLaunchOutcome.AlreadyRunningNoWindow:
            {
                HideLaunchNotice?.Invoke();
                // A script with no window to show is a hidden one (or one in Windows Terminal), not a tray program.
                string message = card.IsScript ? $"\"{card.Name}\" is still running." : $"\"{card.Name}\" is already running.";
                string notice = card.IsScript
                    ? "It hasn't finished yet, so it wasn't started again."
                    : "It's already running and has no window to bring forward. Look for its icon in the system tray.";
                StatusMessage = message;
                LaunchPopup?.LaunchDispatched(card.Id);
                if (LaunchPopup?.TryShowNotice(target, notice) != true)
                {
                    ShowLaunchNotice?.Invoke(message);
                }
                break;
            }

            case ToolLaunchOutcome.Missing:
                HideLaunchNotice?.Invoke();
                card.RefreshState();
                ShowMissing(card, target);
                break;

            default:
            {
                HideLaunchNotice?.Invoke();
                string message = result.Error ?? "Windows couldn't start it. The log has the details.";
                ShowProblem($"Couldn't launch \"{card.Name}\". {message}");
                if (LaunchPopup?.TryShowFailure(target, message, "Open TrayTrigger", action: null) != true)
                {
                    DialogHost.Current.ShowWarning(WindowHelper.ActiveOwner(), "Couldn't Launch the Tool", message);
                }
                break;
            }
        }
    }

    private void ShowMissing(ToolCardViewModel card, LaunchTarget target)
    {
        if (card.IsStoreApp)
        {
            // Nothing to locate: a Store app lives where Windows installs it, or not at all.
            if (LaunchPopup?.TryShowFailure(target, "Its Store app isn't installed any more.", "Open TrayTrigger", action: null) != true)
            {
                DialogHost.Current.ShowWarning(
                    WindowHelper.ActiveOwner(),
                    "Store App Not Installed",
                    $"\"{card.Name}\" isn't installed for this Windows user any more.",
                    "Install it again from the Microsoft Store, or remove it from Tools.");
            }
            return;
        }

        if (LaunchPopup?.TryShowFailure(target, "Its program wasn't found.", "Locate Program...", () => Locate(card)) != true)
        {
            PromptLocate(card);
        }
    }

    private void PromptLocate(ToolCardViewModel card)
    {
        bool locate = DialogHost.Current.Confirm(
            WindowHelper.ActiveOwner(),
            "Tool Program Missing",
            $"The program for \"{card.Name}\" was not found.",
            $"Expected location:\n{card.TargetPath}\n\nWould you like to locate it now?",
            confirmText: "Locate...",
            cancelText: "Cancel");
        if (locate) Locate(card);
    }

    public void Locate(ToolCardViewModel card)
    {
        if (card.IsStoreApp) return;
        var dialog = new OpenFileDialog
        {
            Title = $"Locate {(card.IsScript ? "Script" : "Program")} for {card.Name}",
            Filter = "Programs and scripts (*.exe;*.bat;*.cmd;*.ps1)|*.exe;*.bat;*.cmd;*.ps1",
            CheckFileExists = true
        };
        DialogStartLocation.ForFile(dialog, card.Tool.TargetPath, card.Tool.WorkingDirectory);
        if (FileDialogCloak.Show(dialog) != true) return;

        string? problem = ToolCatalog.ValidateTarget(dialog.FileName);
        if (problem != null)
        {
            DialogHost.Current.ShowWarning(WindowHelper.ActiveOwner(), "Can't Use This File", $"This file can't be used because {problem}.");
            return;
        }

        var before = ToolChanges.Capture(card.Tool);
        card.Tool.WorkingDirectory = ToolCatalog.WorkingDirectoryAfterRetarget(card.Tool.WorkingDirectory, card.Tool.TargetPath, dialog.FileName);
        card.Tool.TargetPath = dialog.FileName;
        card.RefreshState();
        CommitChanges($"Updated the program for \"{card.Name}\".");
        RecordEdit(card, before);
    }

    /// <summary>A tool's hotkey was pressed. Raised on the hotkey window's thread.</summary>
    public void OnHotkeyTriggered(string toolId)
    {
        Application.Current?.Dispatcher.Invoke(() =>
        {
            var card = FindCard(toolId);
            if (card != null)
            {
                LoggingService.Info("Tools", $"Hotkey triggered launch for tool '{card.Name}'.");
                Launch(card, fromOutside: true);
            }
            else
            {
                LoggingService.Warn("Tools", $"Hotkey fired for unknown tool id '{toolId}'.");
            }
        });
    }

    // ------------------------------------------------------------------ editing

    public void ToggleFavorite(ToolCardViewModel card)
    {
        card.Tool.IsFavorite = !card.Tool.IsFavorite;
        card.RefreshState();
        CommitChanges();
    }

    /// <summary>Show in Fullscreen Mode: the tool shows on Fullscreen mode's Apps tab, or no longer does.</summary>
    public void ToggleShowInFullScreen(ToolCardViewModel card)
    {
        card.Tool.ShowInFullScreen = !card.Tool.ShowInFullScreen;
        card.RefreshState();
        CommitChanges(card.ShowInFullScreen ? $"\"{card.Name}\" now shows in Fullscreen mode." : $"\"{card.Name}\" no longer shows in Fullscreen mode.");
    }

    /// <summary>Set by the main view model: the Library's collections, for Edit Tool's Which Games.</summary>
    public Func<IEnumerable<string>>? GetCollectionNames { get; set; }

    /// <summary>
    /// Set by the main view model: the tool showcase on screen, if any (Fullscreen mode's Apps tab, or this page in its
    /// Showcase view).
    /// </summary>
    public Func<ToolShowcaseViewModel?>? ShowcaseOnScreen { get; set; }

    /// <summary>
    /// Edit Tool... from a tool's menu: over a showcase on screen that shows the tool it slides in, as A on the tool does
    /// there (and Game Details from a game's menu over the Library's); anywhere else it is the dialog.
    /// </summary>
    public void EditFromMenu(ToolCardViewModel card)
    {
        if (ShowcaseOnScreen?.Invoke() is { } showcase && showcase.Holds(card)) OpenDetails(card, showcase);
        else Edit(card);
    }

    /// <summary>
    /// Edit Tool for <paramref name="card"/>, sliding in over <paramref name="showcase"/> as Game Details does over the
    /// Library: LT/RT open the tool before or after in its place, until it is closed another way; Launch starts the tool
    /// once it has closed.
    /// </summary>
    public void OpenDetails(ToolCardViewModel card, ToolShowcaseViewModel showcase)
    {
        var next = ShowDetailsOnce(card, showcase, openInPlace: false);
        while (next != null) next = ShowDetailsOnce(next, showcase, openInPlace: true);
    }

    /// <summary>Edit Tool for one tool, until it closes; the tool LT/RT moved it on to, else null.</summary>
    private ToolCardViewModel? ShowDetailsOnce(ToolCardViewModel card, ToolShowcaseViewModel showcase, bool openInPlace)
    {
        var panel = new ToolEditPanel
        {
            OpenInPlace = openInPlace,
            // One width for the side panel, whichever it shows: Game Details' or Edit Tool's.
            PanelWidth = _settings.GameDetailsPanelWidth,
            CanStep = step => showcase.Neighbour(card, step) != null,
        };
        Edit(card, panel: panel);
        if (panel.PanelWidth != _settings.GameDetailsPanelWidth)
        {
            _settings.GameDetailsPanelWidth = panel.PanelWidth;
            SaveSettings();
        }
        // Launched (Edit started it) or removed: nothing to step on to.
        if (panel.LaunchRequested || !Tools.Contains(card)) return null;
        if (panel.StepRequested == 0 || showcase.Neighbour(card, panel.StepRequested) is not { } next) return null;
        // The showcase follows, so closing the panel lands on that tool.
        showcase.Current = next;
        showcase.RequestFocus();
        return next;
    }

    /// <summary>
    /// Edit Tool, as the dialog or (with <paramref name="panel"/> from a tool showcase) the side panel; either way with
    /// Launch, the heart and ... in its header, as Game Details has Play, the heart and ... .
    /// </summary>
    public void Edit(ToolCardViewModel card, bool showHotkey = false, ToolEditPanel? panel = null)
    {
        panel ??= new ToolEditPanel { AsSidePanel = false };
        panel.OpenFileLocation = card.IsStoreApp ? null : () => OpenFolder(card);
        panel.Remove = () => TryRemove(card);
        var before = ToolChanges.Capture(card.Tool);
        string iconBefore = card.Tool.IconPath;
        DateTime? iconTimeBefore = IconFileTime(iconBefore);
        if (DialogHost.Current.EditTool(card.Tool, ToolCatalog.CategoriesOf(Tools.Select(c => c.Tool)), _icons, showHotkey, GetCollectionNames?.Invoke(), panel))
        {
            card.Refresh();
            CommitChanges($"Saved \"{card.Name}\".");
            // A new icon is cached over the same file, so it shows as the file being written again.
            bool iconChanged = card.Tool.IconPath != iconBefore || IconFileTime(card.Tool.IconPath) != iconTimeBefore;
            RecordEdit(card, before, iconChanged);
        }
        if (panel.LaunchRequested && Tools.Contains(card)) Launch(card);
    }

    public void Rename(ToolCardViewModel card)
    {
        string? name = DialogHost.Current.AskText("Rename Tool", "Rename Tool", $"Type a new name for \"{card.Name}\":", card.Name,
            validate: typed => typed.Length == 0 ? "Type a name for the tool." : null);
        if (!string.IsNullOrWhiteSpace(name))
        {
            var before = ToolChanges.Capture(card.Tool);
            card.Tool.Name = name.Trim();
            card.RefreshState();
            CommitChanges($"Renamed to \"{card.Name}\".");
            RecordEdit(card, before);
        }
    }

    /// <summary>One tool's Change Category: its categories as chips, any number, the first one first, as a game's.</summary>
    public void ChangeCategory(ToolCardViewModel card)
    {
        var ticked = DialogHost.Current.PickCategories($"\"{card.Name}\"", ToolCatalog.CategoriesOf(card.Tool),
            ToolCatalog.CategoriesOf(Tools.Select(c => c.Tool)), ToolCatalog.ValidateNewCategoryName, storeGenres: null, forTools: true);
        if (ticked != null) ApplyCategories(card, ticked);
    }

    /// <summary>A tool's categories from Change Category: the first, then any extras, in order. Nothing changed, nothing saved.</summary>
    internal void ApplyCategories(ToolCardViewModel card, IReadOnlyList<string> categories)
    {
        string was = string.Join(", ", ToolCatalog.CategoriesOf(card.Tool));
        var before = ToolChanges.Capture(card.Tool);
        ToolCatalog.SetCategories(card.Tool, categories);
        string now = string.Join(", ", ToolCatalog.CategoriesOf(card.Tool));
        if (string.Equals(was, now, StringComparison.Ordinal)) return;
        card.RefreshState();
        CommitChanges($"Updated categories for \"{card.Name}\" to {now}.");
        RecordEdit(card, before);
    }

    public void ChangeIcon(ToolCardViewModel card)
    {
        var dialog = new OpenFileDialog
        {
            Title = $"Select Icon for \"{card.Name}\"",
            Filter = "Image & Icon Files (*.ico;*.png;*.jpg;*.jpeg;*.bmp;*.exe)|*.ico;*.png;*.jpg;*.jpeg;*.bmp;*.exe|All Files (*.*)|*.*",
            CheckFileExists = true
        };
        if (FileDialogCloak.Show(dialog) != true) return;

        string cached = _icons.ExtractAndCacheIcon(card.Id, dialog.FileName, card.Name);
        if (!string.IsNullOrEmpty(cached))
        {
            var before = ToolChanges.Capture(card.Tool);
            card.Tool.IconPath = cached;
            card.Refresh();
            CommitChanges($"Updated the icon for \"{card.Name}\".");
            RecordEdit(card, before, iconChanged: true);
        }
    }

    public void OpenFolder(ToolCardViewModel card)
    {
        if (card.IsStoreApp) return;
        if (File.Exists(card.TargetPath))
        {
            ShellOpen.Reveal(card.TargetPath, "Tools", $"the folder for \"{card.Name}\"");
            return;
        }
        string? folder = Path.GetDirectoryName(card.TargetPath);
        if (!string.IsNullOrEmpty(folder) && Directory.Exists(folder))
        {
            ShellOpen.OpenFolder(folder, "Tools", $"the folder for \"{card.Name}\"");
            return;
        }
        ShowProblem($"Couldn't open the folder for \"{card.Name}\": it no longer exists.");
    }

    public void Remove(ToolCardViewModel card) => TryRemove(card);

    /// <summary>Asks, then removes it (with Undo); whether it was removed.</summary>
    internal bool TryRemove(ToolCardViewModel card)
    {
        bool confirmed = DialogHost.Current.ConfirmDelete(
            WindowHelper.ActiveOwner(),
            "Remove from Tools",
            $"Remove \"{card.Name}\" from Tools?",
            "Only the shortcut in TrayTrigger is removed. The program's files aren't touched. You can undo this for 10 seconds.");
        if (!confirmed) return false;

        RemoveTools([card]);
        return true;
    }

    // --- Undo for removed tools, as the Library's for removed games ---
    // The removal is saved at once and the toast offers to put the tools back for 10 seconds (held
    // while hovered or focused). Their cached icons are deleted with them and kept in memory, so Undo
    // brings each tool back with its icon and TrayTrigger ending inside the window leaves none behind.
    // Dismissing the toast, a second removal or TrayTrigger closing ends the window early.

    private readonly UndoTimer _undoTimer = new();
    private readonly List<(ToolCardViewModel Card, int Index, byte[]? Icon)> _lastRemoved = new();
    private bool _isUndoToastVisible;
    private string _undoToastMessage = string.Empty;

    public bool IsUndoToastVisible
    {
        get => _isUndoToastVisible;
        private set => SetProperty(ref _isUndoToastVisible, value);
    }

    public string UndoToastMessage
    {
        get => _undoToastMessage;
        private set => SetProperty(ref _undoToastMessage, value);
    }

    private ICommand? _undoRemoveCommand;
    private ICommand? _dismissUndoToastCommand;
    public ICommand UndoRemoveCommand => _undoRemoveCommand ??= new RelayCommand(UndoRemove);
    public ICommand DismissUndoToastCommand => _dismissUndoToastCommand ??= new RelayCommand(FinalizePendingRemoval);

    /// <summary>Takes the tools out as one undoable step (Remove and the selection's Remove land here). The caller has confirmed.</summary>
    private void RemoveTools(IReadOnlyList<ToolCardViewModel> cards)
    {
        if (cards.Count == 0) return;
        FinalizePendingRemoval();

        // Positions before anything moves, so Undo puts every tool back where it was.
        var removed = cards.OrderBy(c => Tools.IndexOf(c)).Select(c => (Card: c, Index: Tools.IndexOf(c))).ToList();
        foreach (var card in cards)
        {
            _selectedTools.Remove(card);
            Tools.Remove(card);
            LoggingService.Info("Tools", $"Removed tool '{card.Name}'.");
        }

        string what = cards.Count == 1 ? $"\"{cards[0].Name}\"" : $"{cards.Count} tools";
        CommitChanges($"Removed {what}.");
        // After the save: the icons go now, held in memory for Undo.
        foreach (var (card, index) in removed) _lastRemoved.Add((card, index, TakeCachedIcon(card.Tool)));
        RecordRemoved(cards.Select(c => c.Name).ToList());
        NotifySelection();

        UndoToastMessage = $"Removed {what}";
        IsUndoToastVisible = true;
        _undoTimer.Start(FinalizePendingRemoval);
    }

    /// <summary>Puts the removed tools back where they were, while the undo window is open.</summary>
    public void UndoRemove()
    {
        _undoTimer.Stop();
        IsUndoToastVisible = false;
        if (_lastRemoved.Count == 0) return;

        // Ascending index order, so each lands at its old slot relative to those put back before it.
        var restored = new List<ToolCardViewModel>();
        foreach (var (card, index, icon) in _lastRemoved.OrderBy(r => r.Index))
        {
            PutCachedIconBack(card.Tool, icon);
            if (index >= 0 && index <= Tools.Count) Tools.Insert(index, card);
            else Tools.Add(card);
            restored.Add(card);
        }
        _lastRemoved.Clear();

        string what = restored.Count == 1 ? $"\"{restored[0].Name}\"" : $"{restored.Count} tools";
        LoggingService.Info("Tools", $"Undid removal of {what}.");
        CommitChanges($"Put {what} back in Tools.");
        var names = restored.Select(c => c.Name).ToList();
        ActivityService.Add(ActivityLevel.Change, ToolChanges.DescribeRestored(names), subject: names.Count == 1 ? names[0] : null);
    }

    /// <summary>
    /// Ends the undo window: the removal is final, and the icons held for Undo are let go. Called when the window
    /// lapses, when the toast is dismissed, before another removal, and when TrayTrigger closes.
    /// </summary>
    public void FinalizePendingRemoval()
    {
        _undoTimer.Stop();
        IsUndoToastVisible = false;
        _lastRemoved.Clear();
    }

    /// <summary>The pointer is over the undo toast, or it has keyboard focus: hold the window open.</summary>
    public void SetUndoToastHeld(bool held) => _undoTimer.Hold(held);

    /// <summary>A Change line in Activity for an edit to one tool, when something recorded changed (see <see cref="ToolChanges"/>).</summary>
    private static void RecordEdit(ToolCardViewModel card, ToolChanges.ToolSettings before, bool iconChanged = false)
    {
        if (ToolChanges.DescribeEdit(before, ToolChanges.Capture(card.Tool), iconChanged) is { } edit)
            ActivityService.Add(ActivityLevel.Change, edit.Text, subject: card.Name, detail: edit.Detail);
    }

    /// <summary>
    /// One Change line for the same edit made to several tools at once, or for the tools a collection took with it when it
    /// ended (<paramref name="goneCollection"/>). Its subject is the tool when only one of them really changed.
    /// </summary>
    private static void RecordBatchEdit(IReadOnlyList<(ToolCardViewModel Card, ToolChanges.ToolSettings Before)> edits, string? goneCollection = null)
    {
        var pairs = edits.Select(e => (e.Before, After: ToolChanges.Capture(e.Card.Tool))).ToList();
        var edit = goneCollection == null ? ToolChanges.DescribeBatchEdit(pairs) : ToolChanges.DescribeCollectionGone(goneCollection, pairs);
        if (edit is not { } line) return;
        var changed = pairs.Where(p => p.Before != p.After).Select(p => p.After.Name).ToList();
        ActivityService.Add(ActivityLevel.Change, line.Text, subject: changed.Count == 1 ? changed[0] : null, detail: line.Detail);
    }

    private static void RecordRemoved(IReadOnlyList<string> names)
    {
        var (text, detail) = ToolChanges.DescribeRemoved(names);
        ActivityService.Add(ActivityLevel.Change, text, subject: names.Count == 1 ? names[0] : null, detail: detail);
    }

    private static DateTime? IconFileTime(string? path)
    {
        try { return !string.IsNullOrEmpty(path) && File.Exists(path) ? File.GetLastWriteTimeUtc(path) : null; }
        catch (Exception ex)
        {
            // Only decides whether Activity says the icon changed; unreadable reads as unchanged.
            LoggingService.Verbose("Tools", $"Could not read the time of the icon '{path}': {ex.Message}");
            return null;
        }
    }

    /// <summary>The tool's own cached icon: only Icons\{Id}.png, never a file another entry could use.</summary>
    private string OwnIconPath(ToolEntry tool) => Path.Combine(_storage.IconsDirectory, $"{tool.Id}.png");

    /// <summary>Deletes the tool's own cached icon and returns what it held, for Undo; null when there was none.</summary>
    private byte[]? TakeCachedIcon(ToolEntry tool)
    {
        string own = OwnIconPath(tool);
        try
        {
            if (!File.Exists(own)) return null;
            byte[] icon = File.ReadAllBytes(own);
            File.Delete(own);
            return icon;
        }
        catch (Exception ex)
        {
            LoggingService.Verbose("Tools", $"Could not delete the cached icon for '{tool.Name}': {ex.Message}");
            return null;
        }
    }

    /// <summary>Writes a removed tool's icon back on Undo. The card still shows it from memory if this fails.</summary>
    private void PutCachedIconBack(ToolEntry tool, byte[]? icon)
    {
        if (icon == null) return;
        try
        {
            Directory.CreateDirectory(_storage.IconsDirectory);
            File.WriteAllBytes(OwnIconPath(tool), icon);
        }
        catch (Exception ex)
        {
            LoggingService.Warn("Tools", $"Could not put back the cached icon for '{tool.Name}': {ex.Message}");
        }
    }

    public void ToggleRunAsAdmin(ToolCardViewModel card)
    {
        if (card.IsStoreApp) return;
        var before = ToolChanges.Capture(card.Tool);
        card.Tool.RunAsAdmin = !card.Tool.RunAsAdmin;
        card.RefreshState();
        CommitChanges(card.RunAsAdmin ? $"\"{card.Name}\" now runs as administrator." : $"\"{card.Name}\" no longer runs as administrator.");
        RecordEdit(card, before);
    }

    // ------------------------------------------------------------------ selection & batch editing

    private List<ToolCardViewModel> _selectedTools = new();
    private ICommand? _batchFavoriteCommand;
    private ICommand? _batchShowInFullScreenCommand;
    private ICommand? _batchChangeCategoryCommand;
    private ICommand? _batchRunAsAdminCommand;
    private ICommand? _batchRemoveCommand;

    /// <summary>Every selected tool, in the list's selection order. Set by the view (Ctrl+click, Shift+click, Ctrl+A).</summary>
    public IReadOnlyList<ToolCardViewModel> SelectedTools => _selectedTools;
    public bool HasMultipleSelection => _selectedTools.Count > 1;
    public string SelectionSummary => $"{_selectedTools.Count} tools selected";
    public string BatchFavoriteLabel => ToolCatalog.ShouldFavoriteAll(_selectedTools.Select(c => c.Tool)) ? "Add to Favorites" : "Remove from Favorites";
    /// <summary>Store apps can't run as administrator, so the batch item only looks at programs and is off when none is selected.</summary>
    /// <summary>Ticked in the batch menu while every selected tool shows in full screen; choosing it then turns it off for all.</summary>
    public bool BatchAllShowInFullScreen => _selectedTools.Count > 0 && !ToolCatalog.ShouldShowAllInFullScreen(_selectedTools.Select(c => c.Tool));
    public bool BatchCanRunAsAdmin => _selectedTools.Any(c => !c.IsStoreApp);
    public bool BatchAllRunAsAdmin => BatchCanRunAsAdmin && _selectedTools.Where(c => !c.IsStoreApp).All(c => c.RunAsAdmin);

    public ICommand BatchFavoriteCommand => _batchFavoriteCommand ??= new RelayCommand(BatchFavorite);
    public ICommand BatchShowInFullScreenCommand => _batchShowInFullScreenCommand ??= new RelayCommand(BatchShowInFullScreen);
    public ICommand BatchChangeCategoryCommand => _batchChangeCategoryCommand ??= new RelayCommand(BatchChangeCategory);
    public ICommand BatchRunAsAdminCommand => _batchRunAsAdminCommand ??= new RelayCommand(BatchRunAsAdmin);
    public ICommand BatchRemoveCommand => _batchRemoveCommand ??= new RelayCommand(BatchRemove);

    public void SetSelection(IEnumerable<ToolCardViewModel> cards)
    {
        _selectedTools = cards.ToList();
        Showcase.ShowSelection(_selectedTools);
        NotifySelection();
    }

    private void NotifySelection()
    {
        OnPropertyChanged(nameof(SelectedTools));
        OnPropertyChanged(nameof(HasMultipleSelection));
        OnPropertyChanged(nameof(SelectionSummary));
        OnPropertyChanged(nameof(BatchFavoriteLabel));
        OnPropertyChanged(nameof(BatchAllShowInFullScreen));
        OnPropertyChanged(nameof(BatchCanRunAsAdmin));
        OnPropertyChanged(nameof(BatchAllRunAsAdmin));
    }

    private void BatchFavorite()
    {
        var cards = _selectedTools.ToList();
        if (cards.Count == 0) return;
        bool favorite = ToolCatalog.ShouldFavoriteAll(cards.Select(c => c.Tool));
        foreach (var card in cards)
        {
            card.Tool.IsFavorite = favorite;
            card.RefreshState();
        }
        CommitChanges(favorite ? $"Added {cards.Count} tools to Favorites." : $"Removed {cards.Count} tools from Favorites.");
        NotifySelection();
    }

    private void BatchShowInFullScreen()
    {
        var cards = _selectedTools.ToList();
        if (cards.Count == 0) return;
        bool show = ToolCatalog.ShouldShowAllInFullScreen(cards.Select(c => c.Tool));
        foreach (var card in cards)
        {
            card.Tool.ShowInFullScreen = show;
            card.RefreshState();
        }
        CommitChanges(show ? $"{cards.Count} tools now show in Fullscreen mode." : $"{cards.Count} tools no longer show in Fullscreen mode.");
        NotifySelection();
    }

    private void BatchChangeCategory()
    {
        var cards = _selectedTools.ToList();
        if (cards.Count == 0) return;
        // One tool selected is one tool: its own Change Category, with its extra categories (as the Library does).
        if (cards.Count == 1)
        {
            ChangeCategory(cards[0]);
            NotifySelection();
            return;
        }
        string? picked = DialogHost.Current.AskCategory($"the {cards.Count} selected tools", ToolCatalog.CommonCategory(cards.Select(c => c.Tool)),
            ToolCatalog.CategoriesOf(Tools.Select(c => c.Tool)), forTools: true);
        if (picked == null) return;

        string category = ToolCatalog.NormalizeCategory(picked);
        var edits = cards.Select(c => (c, ToolChanges.Capture(c.Tool))).ToList();
        foreach (var card in cards)
        {
            // The new category first and the tool's extras after, each once, as the Library's batch does.
            ToolCatalog.SetCategories(card.Tool, new[] { category }.Concat(card.Tool.ExtraCategories ?? new List<string>()));
            card.RefreshState();
        }
        CommitChanges($"Set the category of {cards.Count} tools to {category}.");
        RecordBatchEdit(edits);
        NotifySelection();
    }

    private void BatchRunAsAdmin()
    {
        var cards = _selectedTools.Where(c => !c.IsStoreApp).ToList();
        if (cards.Count == 0) return;
        bool runAsAdmin = ToolCatalog.ShouldRunAllAsAdmin(cards.Select(c => c.Tool));
        var edits = cards.Select(c => (c, ToolChanges.Capture(c.Tool))).ToList();
        foreach (var card in cards)
        {
            card.Tool.RunAsAdmin = runAsAdmin;
            card.RefreshState();
        }
        CommitChanges(runAsAdmin ? $"{cards.Count} tools now run as administrator." : $"{cards.Count} tools no longer run as administrator.");
        RecordBatchEdit(edits);
        NotifySelection();
    }

    private void BatchRemove()
    {
        var cards = _selectedTools.ToList();
        if (cards.Count == 0) return;
        if (cards.Count == 1)
        {
            Remove(cards[0]);
            return;
        }

        bool confirmed = DialogHost.Current.ConfirmDelete(
            WindowHelper.ActiveOwner(),
            "Remove from Tools",
            $"Remove these {cards.Count} tools from Tools?",
            "Only the shortcuts in TrayTrigger are removed. The programs' files aren't touched. You can undo this for 10 seconds.",
            confirmText: $"Remove {cards.Count}");
        if (!confirmed) return;

        RemoveTools(cards);
    }

    private sealed class CardComparer(ToolsViewModel owner) : IComparer
    {
        public int Compare(object? x, object? y) =>
            x is ToolCardViewModel a && y is ToolCardViewModel b
                ? ToolCatalog.Compare(a.Tool, b.Tool, owner.SelectedSortOption, owner.IsSortReversed)
                : 0;
    }
}
