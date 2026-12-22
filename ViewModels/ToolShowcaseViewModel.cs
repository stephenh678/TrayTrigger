using System;
using System.Collections;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.ComponentModel;
using System.Linq;
using System.Windows.Input;
using System.Windows.Media.Imaging;
using TrayTrigger.Services;

namespace TrayTrigger.ViewModels;

/// <summary>
/// One tile in a tool showcase's strip. The tool's card is shared by the Tools page and Fullscreen mode's Apps tab, so
/// which tile is picked is kept here, per strip, and not on the card.
/// </summary>
public sealed class ToolShowcaseTile : ViewModelBase
{
    private bool _isCurrent;

    public ToolShowcaseTile(ToolCardViewModel card) => Card = card;

    public ToolCardViewModel Card { get; }

    /// <summary>The tool the showcase above the strip is for.</summary>
    public bool IsCurrent
    {
        get => _isCurrent;
        internal set => SetProperty(ref _isCurrent, value);
    }

    private bool _isSelected;

    /// <summary>One of the Tools page's selected tools (Ctrl+click, Shift+click, Ctrl+A).</summary>
    public bool IsSelected
    {
        get => _isSelected;
        internal set => SetProperty(ref _isSelected, value);
    }
}

/// <summary>
/// A showcase of tools, as the Library's Showcase is of games: the picked tool's icon large and soft behind its name,
/// what it is, Launch, and when it was last opened; a strip of icon tiles along the bottom. Fullscreen mode's Apps tab
/// shows one (the tools set to Show in Fullscreen Mode, most recently opened first), and so does the Tools page's
/// Showcase view (the page's tools, in the page's sort).
/// </summary>
public sealed class ToolShowcaseViewModel : ViewModelBase
{
    /// <summary>The large icon is decoded at this width: sharp at the size it shows, soft only as the icon file is.</summary>
    internal const int LargeIconWidth = 256;

    private readonly IEnumerable _source;
    private readonly bool _recentFirst;
    private readonly Dictionary<string, BitmapImage?> _largeIcons = new(StringComparer.Ordinal);
    private ToolShowcaseTile? _currentTile;
    private BitmapImage? _largeIcon;

    /// <param name="source">The tools to show, as a view that raises CollectionChanged when its filter or sort changes.</param>
    /// <param name="fullScreen">Fullscreen mode's Apps tab: most recently opened first, and each called an app.</param>
    public ToolShowcaseViewModel(IEnumerable source, bool fullScreen)
    {
        _source = source;
        _recentFirst = fullScreen;
        IsFullScreen = fullScreen;
        if (source is INotifyCollectionChanged changes) changes.CollectionChanged += (_, _) => Rebuild();
        DetailsCommand = new RelayCommand(() => { if (Current is { } tool) OpenDetails?.Invoke(tool); }, () => Current != null && OpenDetails != null);
        OpenCommand = new RelayCommand(() =>
        {
            if (Current?.LaunchCommand.CanExecute(null) == true) Current.LaunchCommand.Execute(null);
        }, () => Current != null);
        Rebuild();
    }

    /// <summary>Fullscreen mode's Apps tab, not the Tools page.</summary>
    public bool IsFullScreen { get; }

    public ObservableCollection<ToolShowcaseTile> Strip { get; } = new();

    public ICommand OpenCommand { get; }

    /// <summary>A, Enter, or a click on the picked tile: Edit Tool, as a game's opens Game Details.</summary>
    public ICommand DetailsCommand { get; }

    private bool _hasSelection;

    /// <summary>Tools are selected: only they are outlined, not the tool the showcase is for.</summary>
    public bool HasSelection
    {
        get => _hasSelection;
        private set => SetProperty(ref _hasSelection, value);
    }

    /// <summary>The page's selection, shown on the strip's tiles.</summary>
    internal void ShowSelection(IReadOnlyCollection<ToolCardViewModel> selected)
    {
        foreach (var tile in Strip) tile.IsSelected = selected.Contains(tile.Card);
        HasSelection = selected.Count > 0;
    }

    /// <summary>Opens Edit Tool for a tool (set by the page that owns the showcase).</summary>
    public Action<ToolCardViewModel>? OpenDetails { get; set; }

    /// <summary>LT/RT in Edit Tool moved on to another tool: its tile takes focus, so closing the panel lands on it.</summary>
    public event Action? FocusRequested;

    internal void RequestFocus() => FocusRequested?.Invoke();

    /// <summary>Whether <paramref name="tool"/> has a tile on the strip.</summary>
    internal bool Holds(ToolCardViewModel tool) => Strip.Any(t => ReferenceEquals(t.Card, tool));

    /// <summary>The tool <paramref name="step"/> places along the strip from <paramref name="from"/>, or null past either end.</summary>
    internal ToolCardViewModel? Neighbour(ToolCardViewModel from, int step)
    {
        int index = -1;
        for (int i = 0; i < Strip.Count; i++)
            if (ReferenceEquals(Strip[i].Card, from)) { index = i; break; }
        if (index < 0) return null;
        int to = index + step;
        return to >= 0 && to < Strip.Count ? Strip[to].Card : null;
    }

    /// <summary>The tool the showcase is for: the focused or clicked tile's, the first one's until then.</summary>
    public ToolCardViewModel? Current
    {
        get => _currentTile?.Card;
        set
        {
            var tile = value == null ? null : Strip.FirstOrDefault(t => ReferenceEquals(t.Card, value));
            // A tool the strip doesn't hold (filtered out) leaves the pick as it is.
            if (value != null && tile == null) return;
            if (ReferenceEquals(tile, _currentTile)) return;
            if (_currentTile != null)
            {
                _currentTile.IsCurrent = false;
                _currentTile.Card.PropertyChanged -= OnCurrentChanged;
            }
            _currentTile = tile;
            if (tile != null)
            {
                tile.IsCurrent = true;
                tile.Card.PropertyChanged += OnCurrentChanged;
            }
            LargeIcon = tile == null ? null : LargeIconFor(tile.Card);
            OnPropertyChanged(nameof(Current));
            OnPropertyChanged(nameof(CurrentTile));
            OnPropertyChanged(nameof(MetaLine));
            OnPropertyChanged(nameof(FactsLine));
            OnPropertyChanged(nameof(HasLargeIcon));
            CommandManager.InvalidateRequerySuggested();
        }
    }

    /// <summary>The picked tool's tile in the strip.</summary>
    public ToolShowcaseTile? CurrentTile => _currentTile;

    /// <summary>The picked tool's icon, decoded large for the soft picture behind it; null when it has none.</summary>
    public BitmapImage? LargeIcon
    {
        get => _largeIcon;
        private set => SetProperty(ref _largeIcon, value);
    }

    public bool HasLargeIcon => LargeIcon != null;

    /// <summary>What it is and its category, for the quiet chip above its name, as its Edit Tool says: "Program · Tools · Voice".</summary>
    public string MetaLine => Current is not { } tool ? string.Empty : MetaFor(tool);

    internal static string MetaFor(ToolCardViewModel tool) =>
        string.Join(" · ", ToolCatalog.CategoriesOf(tool.Tool).Prepend(tool.TypeLabel));

    /// <summary>
    /// When it was last opened from TrayTrigger. On the Tools page, also whether it starts or closes with games, and its
    /// hotkey: the Tools page's own facts.
    /// </summary>
    public string FactsLine => Current is not { } tool ? string.Empty : FactsFor(tool, IsFullScreen, DateTime.Now);

    internal static string FactsFor(ToolCardViewModel tool, bool fullScreen, DateTime now)
    {
        var facts = new List<string>
        {
            tool.Tool.LastUsedUtc == null ? "Not opened from TrayTrigger yet" : "Last opened " + LowerFirst(ToolCardViewModel.FormatLastUsed(tool.Tool.LastUsedUtc, now)),
        };
        if (!fullScreen)
        {
            if (tool.IsWithGames) facts.Add(tool.WithGamesLabel);
            if (tool.HasHotkey) facts.Add("Hotkey " + tool.HotkeyDisplay);
        }
        if (tool.IsMissing) facts.Add(tool.IsStoreApp ? "Not installed" : "Program not found");
        return string.Join(" · ", facts);
    }

    /// <summary>"Today, 9:41 PM" reads "today, 9:41 PM" after "Last opened"; a date ("Dec 2, 2026") is left as it is.</summary>
    private static string LowerFirst(string text) =>
        text.StartsWith("Today", StringComparison.Ordinal) || text.StartsWith("Yesterday", StringComparison.Ordinal)
            ? char.ToLowerInvariant(text[0]) + text[1..]
            : text;

    /// <summary>The Tools page's tab, for the strip's label ("All Tools", "Voice"), as the game strip names its tab.</summary>
    public Func<string>? TabName { get; set; }

    /// <summary>"Apps (7)" on Fullscreen mode's Apps tab; "All Tools (12)", "Voice (3)" on the Tools page.</summary>
    public string StripLabel => $"{(IsFullScreen ? "Apps" : TabName?.Invoke() ?? "All Tools")} ({Strip.Count})";

    /// <summary>Fullscreen mode has just opened: the Apps tab starts on its first app, the one opened last.</summary>
    public void StartOver()
    {
        Rebuild();
        Current = Strip.FirstOrDefault()?.Card;
    }

    /// <summary>The strip again, from the source: the picked tool stays picked while it is still there, else the first.</summary>
    internal void Rebuild()
    {
        var tools = _source.Cast<object>().OfType<ToolCardViewModel>();
        if (_recentFirst)
            tools = tools.OrderByDescending(t => t.Tool.LastUsedUtc ?? DateTime.MinValue)
                         .ThenBy(t => t.Name, StringComparer.CurrentCultureIgnoreCase);
        var list = tools.ToList();
        // In place, tile by tile, so the tiles still there keep their place on screen and a tool keeps its tile.
        var wanted = new HashSet<ToolCardViewModel>(list);
        for (int i = Strip.Count - 1; i >= 0; i--)
        {
            if (wanted.Contains(Strip[i].Card)) continue;
            if (ReferenceEquals(Strip[i], _currentTile)) Current = null;
            Strip.RemoveAt(i);
        }
        for (int i = 0; i < list.Count; i++)
        {
            int at = -1;
            for (int j = i; j < Strip.Count; j++)
                if (ReferenceEquals(Strip[j].Card, list[i])) { at = j; break; }
            if (at < 0) Strip.Insert(i, new ToolShowcaseTile(list[i]));
            else if (at != i) Strip.Move(at, i);
        }
        if (Current == null && list.Count > 0) Current = list[0];
        OnPropertyChanged(nameof(StripLabel));
        OnPropertyChanged(nameof(FactsLine));
    }

    /// <param name="reload">The icon may have changed on disk (a new icon is written over the old file): read it again.</param>
    private BitmapImage? LargeIconFor(ToolCardViewModel tool, bool reload = false)
    {
        string key = tool.Id + "|" + tool.Tool.IconPath;
        if (reload || !_largeIcons.TryGetValue(key, out var icon))
        {
            icon = string.IsNullOrWhiteSpace(tool.Tool.IconPath) ? null : IconExtractorService.LoadBitmapSafely(tool.Tool.IconPath, decodePixelWidth: LargeIconWidth);
            _largeIcons[key] = icon;
        }
        return icon;
    }

    /// <summary>The picked tool changed (opened, renamed, a new icon): its lines and picture follow.</summary>
    private void OnCurrentChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (sender is not ToolCardViewModel tool || !ReferenceEquals(tool, Current)) return;
        if (e.PropertyName is null or "" or nameof(ToolCardViewModel.IconImage)) LargeIcon = LargeIconFor(tool, reload: true);
        OnPropertyChanged(nameof(MetaLine));
        OnPropertyChanged(nameof(FactsLine));
        OnPropertyChanged(nameof(HasLargeIcon));
    }
}
