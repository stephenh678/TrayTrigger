using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Windows;
using System.Windows.Input;
using TrayTrigger.Models;
using TrayTrigger.Services;
using TrayTrigger.Views;

namespace TrayTrigger.ViewModels;

/// <summary>Which entries the Activity &amp; History tab strip shows.</summary>
public enum ActivityTab { All, Problems, Changes, Activity }

/// <summary>
/// The Activity &amp; History page, opened from the bell at the bottom of the sidebar: NEEDS
/// ATTENTION (the live states, each with its fix) and RECENT (the history, grouped, searchable).
/// Nothing on it needs managing - see <see cref="ActivityService"/>.
/// </summary>
public sealed class ActivityViewModel : ViewModelBase
{
    private readonly ActivityService _service;
    private readonly Func<bool> _isOnScreen;
    private ActivityTab _tab = ActivityTab.All;
    private string _searchText = string.Empty;
    private bool _refreshQueued;
    private readonly System.Windows.Threading.Dispatcher _dispatcher = System.Windows.Threading.Dispatcher.CurrentDispatcher;

    private readonly AppSettings _settings;
    private readonly Action _saveSettings;

    /// <param name="settings">Where "Keep 90 days" lives (<see cref="AppSettings.ActivityRetentionDays"/>); a fresh one in tests.</param>
    /// <param name="saveSettings">Writes settings after the window changes; nothing in tests.</param>
    public ActivityViewModel(ActivityService service, Func<bool>? isOnScreen = null, AppSettings? settings = null, Action? saveSettings = null)
    {
        _service = service;
        _isOnScreen = isOnScreen ?? (() => false);
        _settings = settings ?? new AppSettings();
        _saveSettings = saveSettings ?? (() => { });
        SelectTabCommand = new RelayCommand(p =>
        {
            if (Enum.TryParse(p?.ToString(), out ActivityTab tab)) Tab = tab;
        });
        ClearHistoryCommand = new RelayCommand(ClearHistory);
        // Never greyed out: with nothing new (or no history) a press does nothing.
        MarkAllReadCommand = new RelayCommand(_service.MarkAllRead);
        _service.Changed += QueueRefresh;
        Refresh();
    }

    /// <summary>Mark All as Read, beside the RECENT heading: always there, greyed out while nothing is new, so it doesn't
    /// vanish from under the pointer that pressed it.</summary>
    public ICommand MarkAllReadCommand { get; }

    // The bell dropdown beside Keep: what the sidebar's bell shows.
    public const string BellCountsAll = "Bell counts everything new";
    public const string BellProblemsOnly = "Bell shows problems only";

    public IReadOnlyList<string> BellOptions { get; } = [BellCountsAll, BellProblemsOnly];

    /// <summary>What the sidebar's bell shows, saved in Settings (<see cref="AppSettings.ActivityBellCountsAll"/>).</summary>
    public string BellOption
    {
        get => _settings.ActivityBellCountsAll ? BellCountsAll : BellProblemsOnly;
        set
        {
            bool all = value != BellProblemsOnly;
            if (_settings.ActivityBellCountsAll == all) return;
            _settings.ActivityBellCountsAll = all;
            _saveSettings();
            OnPropertyChanged();
            NotifyBell();
        }
    }

    /// <summary>How many things are new: the bell's count and the "3 new" at the right of Recent's header.</summary>
    public int NewCount => _service.NewCount;
    public bool HasNew => NewCount > 0;
    public string NewCountLabel => $"{NewCount} new";

    /// <summary>The bell shows a number: it counts everything new, and something is.</summary>
    public bool ShowBellCount => _settings.ActivityBellCountsAll && _service.BellCount > 0;
    /// <summary>The number on the bell; "99+" past 99.</summary>
    public string BellCountText => _service.BellCount > 99 ? "99+" : _service.BellCount.ToString(CultureInfo.CurrentCulture);
    /// <summary>The count is red: a new problem, or something under Needs Attention. Accent otherwise.</summary>
    public bool BellCountIsAlarm => _service.HasNewProblem || _service.States.Count > 0;
    /// <summary>Problems only: the red dot, as before counts, while something needs attention.</summary>
    public bool ShowBellDot => !_settings.ActivityBellCountsAll && HasAttention;

    /// <summary>The bell's tooltip and name: "3 new · 1 needs attention", or the page's status.</summary>
    public string BellStatus => _settings.ActivityBellCountsAll && NewCount > 0
        ? AttentionCount > 0 ? $"{NewCountLabel} · {HeaderStatus}" : NewCountLabel
        : HeaderStatus;

    private void NotifyBell()
    {
        OnPropertyChanged(nameof(NewCount));
        OnPropertyChanged(nameof(HasNew));
        OnPropertyChanged(nameof(NewCountLabel));
        OnPropertyChanged(nameof(ShowBellCount));
        OnPropertyChanged(nameof(BellCountText));
        OnPropertyChanged(nameof(BellCountIsAlarm));
        OnPropertyChanged(nameof(ShowBellDot));
        OnPropertyChanged(nameof(BellStatus));
    }

    /// <summary>Clear history, the button beside the Keep dropdown: asks first, then empties Recent (<see cref="ActivityService.Clear"/>).</summary>
    public ICommand ClearHistoryCommand { get; }

    // The Keep dropdown beside the search box, where the Library has its sort. The labels map to ActivityService.RetentionChoices.
    public const string Keep15Days = "Keep 15 days";
    public const string Keep30Days = "Keep 30 days";
    public const string Keep90Days = "Keep 90 days";
    public const string KeepAYear = "Keep 1 year";

    public IReadOnlyList<string> RetentionOptions { get; } = [Keep15Days, Keep30Days, Keep90Days, KeepAYear];

    /// <summary>How far back Recent goes, saved in Settings; a shorter window applies at once.</summary>
    public string RetentionOption
    {
        get => ActivityService.NormalizeRetentionDays(_settings.ActivityRetentionDays) switch
        {
            15 => Keep15Days,
            30 => Keep30Days,
            365 => KeepAYear,
            _ => Keep90Days,
        };
        set
        {
            int days = value switch
            {
                Keep15Days => 15,
                Keep30Days => 30,
                KeepAYear => 365,
                _ => ActivityService.DefaultRetentionDays,
            };
            if (_settings.ActivityRetentionDays == days) return;
            _settings.ActivityRetentionDays = days;
            _saveSettings();
            OnPropertyChanged();
            OnPropertyChanged(nameof(RecentDescription));
            _service.ApplyRetention();
        }
    }

    /// <summary>Whether a game of this name is in the library; set by the main view model. Null in tests.</summary>
    public Func<string, bool>? CanOpenGameNamed { get; set; }

    /// <summary>Opens Edit Game for the game of this name; set by the main view model.</summary>
    public Action<string>? OpenGameNamed { get; set; }

    /// <summary>Removes the row's entries after asking: every time the same thing happened, not just the latest.</summary>
    internal void RemoveRow(ActivityGroupViewModel row)
    {
        if (!row.CanRemove) return;
        if (!DialogHost.Current.ConfirmDelete(null, "Remove from History",
                row.Count > 1 ? $"Remove all {row.Count} entries in this row?" : "Remove this entry?",
                "This can't be undone."))
            return;
        _service.RemoveEntries(row.Group.EntryIds ?? []);
    }

    private void ClearHistory()
    {
        if (!HasAnyEntries) return;
        if (!DialogHost.Current.ConfirmDelete(null, "Clear History", "Clear everything under Recent?",
                "Needs Attention is kept: those are live problems with a fix, not history. This can't be undone."))
            return;
        _service.Clear();
    }

    /// <summary>The line under Recent's title, with the window the Keep dropdown says.</summary>
    public string RecentDescription => _service.RetentionDays switch
    {
        365 => "What TrayTrigger did in the last year, newest first.",
        int days => $"What TrayTrigger did in the last {days} days, newest first.",
    };

    /// <summary>"1 open" at the right of Needs Attention's header.</summary>
    public string AttentionCountLabel => $"{AttentionCount} open";

    public ObservableCollection<AttentionItemViewModel> NeedsAttention { get; } = new();
    public ObservableCollection<ActivityGroupViewModel> Groups { get; } = new();
    /// <summary>The same rows under date headers (Today, Yesterday, Earlier this week ...), newest section first.</summary>
    public ObservableCollection<ActivitySectionViewModel> Sections { get; } = new();

    public ICommand SelectTabCommand { get; }

    public ActivityTab Tab
    {
        get => _tab;
        set
        {
            if (!SetProperty(ref _tab, value)) return;
            OnPropertyChanged(nameof(IsAllTab));
            OnPropertyChanged(nameof(IsProblemsTab));
            OnPropertyChanged(nameof(IsChangesTab));
            OnPropertyChanged(nameof(IsActivityTab));
            RebuildGroups();
        }
    }

    public bool IsAllTab => Tab == ActivityTab.All;
    public bool IsProblemsTab => Tab == ActivityTab.Problems;
    public bool IsChangesTab => Tab == ActivityTab.Changes;
    public bool IsActivityTab => Tab == ActivityTab.Activity;

    public string SearchText
    {
        get => _searchText;
        set
        {
            if (SetProperty(ref _searchText, value ?? string.Empty)) RebuildGroups();
        }
    }

    /// <summary>What lights the bell's dot.</summary>
    public bool HasAttention => _service.AttentionCount > 0;
    public bool HasCriticalAttention => _service.States.Any(s => s.IsCritical);
    public int AttentionCount => _service.AttentionCount;

    /// <summary>The page header's status text, top right, as every page has.</summary>
    public string HeaderStatus => AttentionCount switch
    {
        0 => "No actions needed",
        1 => "1 needs attention",
        int n => $"{n} need attention",
    };

    public bool ShowNeedsAttention => NeedsAttention.Count > 0;
    public bool HasAnyEntries => _service.Entries.Count > 0;
    public bool ShowNothingYet => !HasAnyEntries;
    public bool ShowNoMatches => HasAnyEntries && Groups.Count == 0;
    public bool ShowRecent => Groups.Count > 0;

    /// <summary>The page is on screen: everything recorded so far counts as seen.</summary>
    public void MarkViewed() => _service.MarkViewed();

    private void QueueRefresh()
    {
        // The thread that made the page owns its collections: the UI thread in the app.
        var dispatcher = _dispatcher;
        if (dispatcher.CheckAccess())
        {
            Refresh();
            return;
        }
        if (_refreshQueued) return;
        _refreshQueued = true;
        dispatcher.BeginInvoke(() =>
        {
            _refreshQueued = false;
            Refresh();
        });
    }

    /// <summary>Re-reads the states and the history. On the UI thread.</summary>
    public void Refresh()
    {
        NeedsAttention.Clear();
        foreach (var state in _service.States) NeedsAttention.Add(new AttentionItemViewModel(state));
        RebuildGroups();

        // Something recorded while the page is in front of the user has been seen.
        if (_isOnScreen() && _service.UnseenProblemCount > 0) _service.MarkViewed();

        OnPropertyChanged(nameof(HasAttention));
        OnPropertyChanged(nameof(HasCriticalAttention));
        OnPropertyChanged(nameof(AttentionCount));
        OnPropertyChanged(nameof(AttentionCountLabel));
        OnPropertyChanged(nameof(HeaderStatus));
        OnPropertyChanged(nameof(ShowNeedsAttention));
        OnPropertyChanged(nameof(HasAnyEntries));
        OnPropertyChanged(nameof(ShowNothingYet));
        OnPropertyChanged(nameof(RecentDescription));
        NotifyBell();
    }

    private void RebuildGroups()
    {
        string query = _searchText.Trim();
        var entries = _service.Entries.Where(e => Tab switch
        {
            ActivityTab.Problems => e.Level >= ActivityLevel.Problem,
            ActivityTab.Changes => e.Level == ActivityLevel.Change,
            ActivityTab.Activity => e.Level == ActivityLevel.Activity,
            _ => true,
        });
        if (query.Length > 0)
        {
            entries = entries.Where(e => Matches(e, query));
        }

        // A row the user opened stays open when a new entry, or the page being seen, rebuilds the list.
        var expanded = Groups.Where(g => g.IsExpanded).Select(g => g.Group.Key).ToHashSet(StringComparer.Ordinal);
        Groups.Clear();
        Sections.Clear();
        DateTime now = DateTime.Now;
        foreach (var group in ActivityService.Group(entries))
        {
            Groups.Add(new ActivityGroupViewModel(group, now, RowActions) { IsExpanded = expanded.Contains(group.Key) });
        }
        // Rows come newest first and every later section holds strictly older days, so grouping
        // in order keeps both the sections and the rows within them in date order.
        foreach (var section in Groups.GroupBy(g => g.Section))
        {
            Sections.Add(new ActivitySectionViewModel(section.Key, section.ToList()));
        }

        OnPropertyChanged(nameof(ShowNoMatches));
        OnPropertyChanged(nameof(ShowRecent));
    }

    private ActivityRowActions? _rowActions;

    /// <summary>What every row's menu calls back into; one set, not one per row per rebuild.</summary>
    private ActivityRowActions RowActions => _rowActions ??= new(
        ShowOnly: subject => SearchText = subject,
        CanOpenGame: subject => CanOpenGameNamed?.Invoke(subject) == true,
        OpenGame: subject => OpenGameNamed?.Invoke(subject),
        Remove: RemoveRow,
        IsStillNeedingAttention: key => _service.States.Any(s => string.Equals(s.Key, key, StringComparison.Ordinal)),
        MarkRead: row => _service.MarkRead(row.Group.EntryIds ?? []));

    /// <summary>How many entries the filter would show for this text, on any tab: what the window's search offers as "Activity".</summary>
    /// <summary>The entries with every word of <paramref name="text"/>: how many, and the newest. Null when none has them.</summary>
    internal Views.ActivityMatch? Match(string? text)
    {
        string query = text?.Trim() ?? string.Empty;
        if (query.Length == 0) return null;
        var found = _service.Entries.Where(e => Matches(e, query)).ToList(); // newest first
        return found.Count == 0 ? null : new Views.ActivityMatch(found.Count, found[0].Text, found[0].TimeUtc);
    }

    /// <summary>Every word in the entry's text, game or tool, or detail, as every search matches (docs/search-standard.md).</summary>
    private static bool Matches(ActivityEntry e, string query) => Services.TraySearch.HasEveryWord(query, e.Text, e.Subject, e.Detail);

    /// <summary>
    /// Which date header a row sits under: the calendar sections Outlook and File Explorer use,
    /// rather than counts of days. Weeks start on the locale's first day unless a test says
    /// otherwise. Each later section covers strictly older days than the one before it, which is
    /// what lets <see cref="RebuildGroups"/> group rows in the order they already come.
    /// </summary>
    internal static string SectionFor(DateTime utc, DateTime nowLocal, DayOfWeek? firstDayOfWeek = null)
    {
        DateTime day = utc.ToLocalTime().Date;
        DateTime today = nowLocal.Date;
        if (day >= today) return "Today";
        if (day == today.AddDays(-1)) return "Yesterday";

        DayOfWeek first = firstDayOfWeek ?? CultureInfo.CurrentCulture.DateTimeFormat.FirstDayOfWeek;
        DateTime weekStart = today.AddDays(-(((int)today.DayOfWeek - (int)first + 7) % 7));
        if (day >= weekStart) return "Earlier this week";
        if (day >= weekStart.AddDays(-7)) return "Last week";

        DateTime monthStart = new(today.Year, today.Month, 1);
        if (day >= monthStart) return "Earlier this month";
        if (day >= monthStart.AddMonths(-1)) return "Last month";
        return "Older";
    }

    /// <summary>"Today, 10:31 PM", "Yesterday, 9:12 AM", "Mon, 6:00 PM", "Sep 28, 6:00 PM", "Sep 28, 2025": as Game Details, the journal and Tools write it.</summary>
    internal static string FormatWhen(DateTime utc, DateTime nowLocal)
    {
        DateTime local = utc.ToLocalTime();
        var culture = CultureInfo.CurrentCulture;
        string time = local.ToString("t", culture);
        int daysAgo = (nowLocal.Date - local.Date).Days;
        if (daysAgo <= 0) return $"Today, {time}";
        if (daysAgo == 1) return $"Yesterday, {time}";
        if (daysAgo < 7) return $"{local.ToString("ddd", culture)}, {time}";
        if (local.Year == nowLocal.Year) return $"{local.ToString("MMM d", culture)}, {time}";
        return local.ToString("MMM d, yyyy", culture);
    }

    /// <summary>The same inside a sentence: "Checked today, 10:31 PM", "Put back Mon, 6:00 PM".</summary>
    internal static string FormatWhenInSentence(DateTime utc, DateTime nowLocal)
    {
        string when = FormatWhen(utc, nowLocal);
        return (nowLocal.Date - utc.ToLocalTime().Date).Days <= 1 ? char.ToLowerInvariant(when[0]) + when[1..] : when;
    }
}

/// <summary>A NEEDS ATTENTION row: what is wrong now, and its fix.</summary>
public sealed class AttentionItemViewModel
{
    public AttentionItemViewModel(AttentionItem item)
    {
        Item = item;
        FixCommand = new RelayCommand(() =>
        {
            try { item.Action?.Invoke(); }
            catch (Exception ex)
            {
                LoggingService.Error("Activity", $"The fix for \"{item.Text}\" failed", ex);
                DialogHost.Current.ShowWarning(WindowHelper.ActiveOwner(), "Couldn't Fix It",
                    $"Couldn't fix \"{item.Text}\".", "The log has the details.");
            }
        });
    }

    public AttentionItem Item { get; }
    public string Text => Item.Text;
    public string Detail => Item.Detail;
    public bool IsCritical => Item.IsCritical;
    public bool HasAction => Item.Action != null && !string.IsNullOrWhiteSpace(Item.ActionLabel);
    public string ActionLabel => Item.ActionLabel ?? string.Empty;
    public ICommand FixCommand { get; }
}

/// <summary>One line of a row's detail: the bold label, with its colon and space, and the rest.</summary>
public sealed record ActivityDetailLine(string Label, string Body);

/// <summary>What a row's menu does beyond the row itself; all null in a test that only reads the row.</summary>
internal sealed record ActivityRowActions(
    Action<string>? ShowOnly, Func<string, bool>? CanOpenGame, Action<string>? OpenGame, Action<ActivityGroupViewModel>? Remove,
    Func<string, bool>? IsStillNeedingAttention = null, Action<ActivityGroupViewModel>? MarkRead = null);

/// <summary>A RECENT row: one entry, or every time the same thing happened.</summary>
public sealed class ActivityGroupViewModel : ViewModelBase
{
    private bool _isExpanded;
    private readonly ActivityRowActions? _actions;

    internal ActivityGroupViewModel(ActivityGroup group, DateTime nowLocal, ActivityRowActions? actions)
        : this(group, nowLocal)
    {
        _actions = actions;
    }

    public ActivityGroupViewModel(ActivityGroup group, DateTime nowLocal)
    {
        ListenForThemeChanges();
        Group = group;
        When = ActivityViewModel.FormatWhen(group.Latest.TimeUtc, nowLocal);
        Section = ActivityViewModel.SectionFor(group.Latest.TimeUtc, nowLocal);
        Times = group.TimesUtc.Select(t => ActivityViewModel.FormatWhen(t, nowLocal)).ToList();
        // Opening a new row reads it, as an inbox does; the page rebuilds without its dot.
        ToggleCommand = new RelayCommand(() =>
        {
            IsExpanded = !IsExpanded;
            if (IsNew) _actions?.MarkRead?.Invoke(this);
        });
        CopyCommand = new RelayCommand(CopyDetails);
        ShowLogCommand = new RelayCommand(LoggingService.OpenLogInEditor);
        CopyLineCommand = new RelayCommand(CopyLine);
        ShowOnlyThisCommand = new RelayCommand(() => { if (HasSubject) _actions?.ShowOnly?.Invoke(Subject); });
        OpenGameCommand = new RelayCommand(() => { if (HasSubject) _actions?.OpenGame?.Invoke(Subject); });
        RemoveCommand = new RelayCommand(() => _actions?.Remove?.Invoke(this));
    }

    public ActivityGroup Group { get; }

    /// <summary>The game or tool the row is about, blank when it is about TrayTrigger itself.</summary>
    public string Subject => Group.Latest.Subject ?? string.Empty;
    /// <summary>The menu's Show only this game.</summary>
    public bool HasSubject => !string.IsNullOrWhiteSpace(Subject);
    /// <summary>The menu's Open this game: the subject is a game that is still in the library.</summary>
    public bool CanOpenGame => HasSubject && _actions?.CanOpenGame?.Invoke(Subject) == true;
    /// <summary>
    /// The menu's Remove. Not for a Critical row while the thing it reports is still live - an item under Needs Attention
    /// with the row's key: that is a PC left changed, and it stays until it has been dealt with. Once nothing is waiting,
    /// earlier entries that were never marked FIXED (an earlier run's, or a record that can only be checked by hand) are
    /// history too. With no actions to ask, a Critical row that isn't FIXED is kept. Everything else is history.
    /// </summary>
    public bool CanRemove =>
        Group.Latest.Level != ActivityLevel.Critical || IsFixed
        || _actions?.IsStillNeedingAttention?.Invoke(Group.Key) == false;
    public string Text => Group.Latest.Text;
    public string? Detail => Group.Latest.Detail;
    public bool HasDetail => !string.IsNullOrWhiteSpace(Detail);
    /// <summary>The detail one line at a time, a Played row's section labels ("Profile: ") split off so the view can set them in bold.</summary>
    public IReadOnlyList<ActivityDetailLine> DetailLines => SplitDetail(Detail);

    /// <summary>The labels a Played row's lines start with; anything else is body text, however it begins.</summary>
    internal static readonly string[] DetailLabels = ["Played", LaunchRecord.Profile, "Skipped", "Put back", LaunchRecord.Game, LaunchRecord.Scripts, LaunchRecord.Tools];

    internal static IReadOnlyList<ActivityDetailLine> SplitDetail(string? detail)
    {
        if (string.IsNullOrWhiteSpace(detail)) return [];
        var lines = new List<ActivityDetailLine>();
        foreach (string raw in detail.Split('\n'))
        {
            string line = raw.TrimEnd('\r');
            if (line.Length == 0) continue;
            int colon = line.IndexOf(": ", StringComparison.Ordinal);
            string label = colon > 0 ? line[..colon] : string.Empty;
            if (label.Length > 0 && DetailLabels.Contains(label, StringComparer.Ordinal))
                lines.Add(new ActivityDetailLine(label + ": ", line[(colon + 2)..]));
            else
                lines.Add(new ActivityDetailLine(string.Empty, line));
        }
        return lines;
    }
    public string When { get; }

    /// <summary>When, as the row shows it: under the Today and Yesterday headings only the time, since the heading already says the day.</summary>
    public string RowWhen => Section is "Today" or "Yesterday" ? When[(When.IndexOf(' ') + 1)..] : When;
    /// <summary>The date header this row sits under; see <see cref="ActivityViewModel.SectionFor"/>.</summary>
    public string Section { get; }
    public IReadOnlyList<string> Times { get; }
    public bool IsProblem => Group.Latest.Level >= ActivityLevel.Problem;
    public bool IsCritical => Group.Latest.Level == ActivityLevel.Critical;
    public int Count => Group.Count;

    /// <summary>
    /// Every row's level badge, in the System page's badge style: CRITICAL solid red, as OPTIMAL is
    /// solid, so it stands out from the tinted rest - PROBLEM amber (RESTART's colours), CHANGE blue,
    /// ACTIVITY grey (OPT-IN's). The owner's choice, option C of the 2026-10-04 mockups.
    /// </summary>
    public string LevelTag => Group.Latest.Level switch
    {
        ActivityLevel.Critical => "CRITICAL",
        ActivityLevel.Problem => "PROBLEM",
        ActivityLevel.Change => "CHANGE",
        _ => "ACTIVITY",
    };
    /// <summary>The row for a screen reader, its level first: "Problem: Elden Ring's post-exit script failed".</summary>
    public string AccessibleName => $"{char.ToUpperInvariant(LevelTag[0])}{LevelTag[1..].ToLowerInvariant()}{(IsNew ? ", new" : "")}{(IsFixed ? ", fixed" : "")}: {Text}";

    /// <summary>Not read yet: the accent dot at the row's left.</summary>
    public bool IsNew => Group.IsNew;

    public string LevelGlyph => Group.Latest.Level switch
    {
        ActivityLevel.Critical => Glyphs.ErrorBadge,
        ActivityLevel.Problem => Glyphs.Warning,
        ActivityLevel.Change => Glyphs.Equalizer,
        _ => Glyphs.Recent,
    };
    protected override void OnThemeChanged()
    {
        OnPropertyChanged(nameof(LevelBackground));
        OnPropertyChanged(nameof(LevelForeground));
    }

    public string LevelBackground => Group.Latest.Level switch
    {
        ActivityLevel.Critical => AppPalette.Hex("BrushDangerSolidHover"),
        ActivityLevel.Problem => AppPalette.Hex("BrushWarningWash"),
        ActivityLevel.Change => AppPalette.Hex("BrushAccentWash"),
        _ => AppPalette.Hex("BrushBorder"),
    };
    public string LevelForeground => Group.Latest.Level switch
    {
        ActivityLevel.Critical => AppPalette.Hex("BrushTextOnSolid"),
        ActivityLevel.Problem => AppPalette.Hex("BrushWarning"),
        ActivityLevel.Change => AppPalette.Hex("BrushInfoText"),
        _ => AppPalette.Hex("BrushTextSoft"),
    };

    /// <summary>Every Critical entry in the row put right since: a green FIXED badge, as OPTIMAL is green.</summary>
    public bool IsFixed => Group.Fixed;
    /// <summary>When, for the expanded row: "Put back today, 1:20 PM, with the Put Back button."</summary>
    public string FixedLabel => IsFixed && Group.Latest.FixedUtc is { } t
        ? $"Put back {ActivityViewModel.FormatWhenInSentence(t, DateTime.Now)}, with the Put Back button."
        : string.Empty;

    /// <summary>"7 TIMES" on a repeated problem, the way MISSING flags a card; blank otherwise.</summary>
    public string CountTag => IsProblem && Count > 1 ? $"{Count} TIMES" : string.Empty;
    public bool ShowCountTag => CountTag.Length > 0;
    /// <summary>A repeated change or activity gets a quiet count instead of a tag. A row whose
    /// entries differ (a setting turned on, off and on again) counts the changes: "turned on · 3
    /// times" would read as three turn-ons.</summary>
    public string QuietCount => !IsProblem && Count > 1
        ? (Group.Varied ? $"· changed {Count} times" : $"· {Count} times")
        : string.Empty;
    public bool ShowQuietCount => QuietCount.Length > 0;
    public bool ShowTimes => Count > 1;
    /// <summary>The latest ten times; Copy details has them all.</summary>
    public string TimesLabel => Count <= 1 ? string.Empty
        : Count <= 10 ? $"Each time: {string.Join(", ", Times)}"
        : $"Each time: {string.Join(", ", Times.Take(10))} and {Count - 10} earlier";

    public bool IsExpanded
    {
        get => _isExpanded;
        set => SetProperty(ref _isExpanded, value);
    }

    public ICommand ToggleCommand { get; }
    public ICommand CopyCommand { get; }
    public ICommand ShowLogCommand { get; }
    public ICommand CopyLineCommand { get; }
    public ICommand ShowOnlyThisCommand { get; }
    public ICommand OpenGameCommand { get; }
    public ICommand RemoveCommand { get; }

    private void CopyLine() => CopyToClipboard(Text, "line");

    /// <summary>The row as text, for a bug report or a Discussions post.</summary>
    internal string DetailsText()
    {
        var sb = new StringBuilder();
        sb.Append(Group.Latest.TimeUtc.ToLocalTime().ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture));
        sb.Append("  ").Append(Group.Latest.Level).Append(": ").AppendLine(Text);
        if (HasDetail) sb.AppendLine(Detail);
        if (IsFixed && Group.Latest.FixedUtc is { } fixedAt)
            sb.AppendLine("Fixed " + fixedAt.ToLocalTime().ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture) + ", with the Put Back button.");
        if (Count > 1) sb.AppendLine($"{Count} times: " + string.Join(", ", Group.TimesUtc.Select(t => t.ToLocalTime().ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture))));
        sb.Append("TrayTrigger ").Append(UpdateService.CurrentVersionDisplay);
        return sb.ToString();
    }

    private void CopyDetails() => CopyToClipboard(DetailsText(), "entry");

    private static void CopyToClipboard(string text, string what)
    {
        try { Clipboard.SetText(text); }
        catch (Exception ex) { LoggingService.Error("Activity", $"Could not copy the {what} to the clipboard: {ex.Message}"); }
    }
}

/// <summary>One date header on the RECENT list and the rows under it.</summary>
public sealed class ActivitySectionViewModel(string label, IReadOnlyList<ActivityGroupViewModel> rows)
{
    /// <summary>Upper case, as the page's and Settings' section labels are.</summary>
    public string Label { get; } = label.ToUpperInvariant();
    public IReadOnlyList<ActivityGroupViewModel> Rows { get; } = rows;
}
