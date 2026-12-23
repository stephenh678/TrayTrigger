using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using TrayTrigger.Services;

namespace TrayTrigger.ViewModels;

/// <summary>A game's part of one bar, stacked from the bottom.</summary>
public sealed record PlayStatsSegment(Brush Fill, double Height);

/// <summary>One line of a bar's tooltip.</summary>
public sealed record PlayStatsTipLine(string Name, Brush Swatch, string Time);

/// <summary>One bar of Day by Day: a day, or a month.</summary>
public sealed class PlayStatsBar
{
    public string Label { get; init; } = string.Empty;
    public bool IsCurrent { get; init; }
    public IReadOnlyList<PlayStatsSegment> Segments { get; init; } = [];
    public string TipHeading { get; init; } = string.Empty;
    public IReadOnlyList<PlayStatsTipLine> TipLines { get; init; } = [];
    public bool HasTime => TipLines.Count > 0;
    /// <summary>A day or month still to come: its label is dimmed.</summary>
    public bool IsFuture { get; init; }
    /// <summary>"Busiest: 3h 00m" over the tallest bar; empty on the others.</summary>
    public string BusiestLabel { get; init; } = string.Empty;
    /// <summary>The label just over its bar, and past its column's sides: it is wider than a day's bar.</summary>
    public Thickness BusiestMargin => new(BusiestAlignment == HorizontalAlignment.Left ? 0 : -120, -30, BusiestAlignment == HorizontalAlignment.Right ? 0 : -120, Segments.Sum(s => s.Height) + 2);
    public bool IsBusiest => BusiestLabel.Length > 0;
    /// <summary>Over the middle of its bar, but in from the chart's ends when the bars are narrow: centered, it would cover the hours beside the first days.</summary>
    public HorizontalAlignment BusiestAlignment { get; init; } = HorizontalAlignment.Center;
    /// <summary>What the tooltip says with no games to list.</summary>
    public string EmptyText { get; init; } = "Not played";
    public bool NotPlayed => !HasTime;
    public string AccessibleName => HasTime
        ? $"{TipHeading}: " + string.Join(", ", TipLines.Select(l => $"{l.Name} {l.Time}"))
        : $"{TipHeading}: {char.ToLowerInvariant(EmptyText[0])}{EmptyText[1..]}";
}

/// <summary>A line across the chart, with its time at the left.</summary>
public sealed record PlayStatsGridLine(string Label, double Bottom);

/// <summary>
/// One cell of the Year view's grid: a day's square, or a label around the squares (a weekday, a month, a month's hours).
/// </summary>
public sealed class PlayStatsYearCell
{
    public int Column { get; init; }
    public int Row { get; init; }
    /// <summary>A label's words; empty for a day.</summary>
    public string Text { get; init; } = string.Empty;
    public bool IsLabel => Text.Length > 0;
    public bool IsDay => !IsLabel;
    /// <summary>How strong a day's square is, 0 (not played) to 4 (two hours or more).</summary>
    public int Level { get; init; }
    /// <summary>Before Play Stats began counting, or still to come: an outline, not "not played".</summary>
    public bool IsUncounted { get; init; }
    /// <summary>A day's tooltip, as a bar's.</summary>
    public PlayStatsBar? Tip { get; init; }
    /// <summary>For a month's hours, the one stop the keyboard makes per month: "September 2026: 22h 05m".</summary>
    public string AccessibleName { get; init; } = string.Empty;
    public bool IsMonthTotal => AccessibleName.Length > 0;
}

/// <summary>One bar of a When You Play chart. <paramref name="PreviousBottom"/>: where the line for the period before goes, null for none.</summary>
public sealed record PlayStatsHabitBar(string Label, string ValueText, double Height, bool IsTop, double? PreviousBottom, string Tip)
{
    public bool HasPrevious => PreviousBottom != null;
    public Thickness PreviousMargin => new(0, 0, 0, PreviousBottom ?? 0);
    /// <summary>The value sits over the bar, and over the line when that is higher.</summary>
    public Thickness ValueMargin => new(-10, -30, -10, Math.Max(Height, (PreviousBottom ?? -2) + 2) + 2);
}

/// <summary>One of When You Play's three charts. They share a height, so their feet line up. <paramref name="Detail"/>: a figure at the right of its title.</summary>
public sealed record PlayStatsHabitChart(string Title, IReadOnlyList<PlayStatsHabitBar> Bars, string Detail = "");

/// <summary>A row of Top Games.</summary>
public sealed class PlayStatsTopGame
{
    public int Rank { get; init; }
    public string Name { get; init; } = string.Empty;
    public string TimeText { get; init; } = string.Empty;
    public string SessionsText { get; init; } = string.Empty;
    /// <summary>The game's library card, for its poster and icon, bound live: they may still be loading when the page is built. Null for a game since removed.</summary>
    public GameCardViewModel? Card { get; init; }
    public bool CanOpen => Card != null;
    public ICommand? OpenCommand { get; init; }
    /// <summary>A click on the poster: the page shows only this game.</summary>
    public ICommand? ShowOnlyCommand { get; init; }
    /// <summary>First played in this period: the New badge on its poster.</summary>
    public bool IsNew { get; init; }
    /// <summary>The game's colour in the chart above.</summary>
    public Brush Swatch { get; init; } = Brushes.Transparent;
    /// <summary>Its share of the period's time, as the widths of the bar's filled part and the rest.</summary>
    public GridLength ShareWidth { get; init; }
    public GridLength RestWidth { get; init; }
    public string AccessibleName => $"{Rank}. {Name}{(IsNew ? ", new" : "")}, {TimeText}{(SessionsText.Length > 0 ? ", " + SessionsText : "")}";
}

/// <summary>
/// The Play Stats page: how much you played in a week, month, year or all time, by day and by game, from the
/// sessions TrayTrigger records (<see cref="PlaySessionLog"/>). Read only; nothing on it changes anything.
/// </summary>
public sealed class PlayStatsViewModel : ViewModelBase
{
    /// <summary>The bars' full height, in pixels; the tallest bar of a period reaches the top grid line.</summary>
    public const double ChartHeight = 180;
    /// <summary>The When You Play charts' height, in pixels, the same for all three.</summary>
    public const double HabitChartHeight = 110;
    public const int MaxTopGames = 8;
    private static readonly string[] ChartBrushes = ["BrushChart1", "BrushChart2", "BrushChart3", "BrushChart4", "BrushChart5"];

    private readonly PlaySessionLog _log;
    private readonly Func<IReadOnlyList<GameCardViewModel>> _library;
    private readonly Action<GameCardViewModel> _openGame;
    private readonly Func<DateTime> _now;
    private readonly System.Windows.Threading.Dispatcher _dispatcher = System.Windows.Threading.Dispatcher.CurrentDispatcher;
    private PlayStatsRange _range = PlayStatsRange.Month;
    private DateTime _anchor;
    private PlayStatsResult? _result;
    private bool _refreshQueued;

    /// <param name="library">The library's cards, for names, posters and opening a game.</param>
    /// <param name="openGame">Opens a game's Game Details.</param>
    public PlayStatsViewModel(PlaySessionLog log, Func<IReadOnlyList<GameCardViewModel>> library, Action<GameCardViewModel> openGame, Func<DateTime>? now = null)
    {
        _log = log;
        _library = library;
        _openGame = openGame;
        _now = now ?? (() => DateTime.Now);
        _anchor = _now();
        Filter = new PlayStatsGameFilter(Refresh, () => TrackingSinceText);
        SelectRangeCommand = new RelayCommand(p =>
        {
            if (Enum.TryParse(p?.ToString(), out PlayStatsRange range)) Range = range;
        });
        PreviousCommand = new RelayCommand(() => Move(-1), () => CanGoPrevious);
        NextCommand = new RelayCommand(() => Move(+1), () => CanGoNext);
        OpenTopGameCommand = new RelayCommand(() => { if (FindCard(TopGameId) is { } card) _openGame(card); }, () => FindCard(TopGameId) != null);
        ToggleAllGamesCommand = new RelayCommand(() =>
        {
            _showAllGames = !_showAllGames;
            Refresh();
        });
        _log.Changed += QueueRefresh;
        ListenForThemeChanges();
        Refresh();
    }

    // On the page's own thread, as a recorded session is: the theme is changed on whichever thread applies it.
    protected override void OnThemeChanged() => QueueRefresh();

    public ICommand SelectRangeCommand { get; }
    public ICommand PreviousCommand { get; }
    public ICommand NextCommand { get; }
    public ICommand OpenTopGameCommand { get; }

    public PlayStatsRange Range
    {
        get => _range;
        set
        {
            if (_range == value) return;
            _range = value;
            // A new range opens on the period you're in now.
            _anchor = _now();
            _showAllGames = false;
            OnPropertyChanged();
            OnPropertyChanged(nameof(IsWeek));
            OnPropertyChanged(nameof(IsMonth));
            OnPropertyChanged(nameof(IsYear));
            OnPropertyChanged(nameof(IsAllTime));
            Refresh();
        }
    }

    public bool IsWeek => _range == PlayStatsRange.Week;
    public bool IsMonth => _range == PlayStatsRange.Month;
    public bool IsYear => _range == PlayStatsRange.Year;
    public bool IsAllTime => _range == PlayStatsRange.AllTime;

    /// <summary>Back on the page: today may have moved on, and the period you were in is the one shown.</summary>
    public void OnShown()
    {
        _shown = true;
        _anchor = _now();
        _showAllGames = false;
        Filter.Reset();
        Refresh();
    }

    // --- Games: the filter at the top right, a poster or a legend name. Kept across ranges and periods ("Elden Ring in ---
    // October" is a few clicks); leaving the page goes back to all games.

    /// <summary>The filter flyout's games; ticking some narrows the page to them.</summary>
    public PlayStatsGameFilter Filter { get; }
    private IReadOnlyList<string> _picked = [];
    /// <summary>Some games ticked.</summary>
    public bool IsFiltered => _picked.Count > 0;
    /// <summary>One game ticked: the page is about it alone, with all its playtime on the right.</summary>
    private string? SingleGame => _picked.Count == 1 ? _picked[0] : null;
    public bool IsSingleGame => SingleGame != null;

    /// <summary>Only this game (null: all games), as a click on its poster or legend name does.</summary>
    public void ShowGame(string? gameId) => Filter.Pick(gameId == null ? [] : [gameId]);

    /// <summary>Only these games (none: all games).</summary>
    public void ShowGames(params string[] gameIds) => Filter.Pick(gameIds);

    /// <summary>One game's whole story, as Game Details and the window's search open it: All Time, that game alone. The page is
    /// already on screen (going to it lets go of any games picked before).</summary>
    public void ShowGameAllTime(string gameId)
    {
        Range = PlayStatsRange.AllTime;
        ShowGame(gameId);
    }

    /// <summary>Every game Play Stats has a time for (playtime in the library, or a session recorded), for the window's search,
    /// which leaves hidden games out of every group. Worked out when asked, so it is right before the page has been opened.</summary>
    public IReadOnlyList<(string GameId, string Name)> GamesWithPlay
    {
        get
        {
            // No session yet: the page says "Nothing to show yet" whatever a game's playtime, so search offers none.
            if (!HasRecordedSessions) return [];
            var cards = _library();
            var names = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (var card in cards) names.TryAdd(card.Game.Id, card.Game.Name);
            var games = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (var card in cards)
                if (card.Game.CumulativePlaytimeMinutes > 0) games.TryAdd(card.Game.Id, card.Game.Name);
            foreach (var session in _log.Sessions)
                games.TryAdd(session.GameId, names.GetValueOrDefault(session.GameId) ?? session.GameName);
            foreach (var card in cards)
                if (card.Game.IsHidden) games.Remove(card.Game.Id);
            return games.Select(kv => (kv.Key, kv.Value)).ToList();
        }
    }

    private void Move(int direction)
    {
        _anchor = PlayStats.Step(_range, _anchor, direction);
        Refresh();
    }

    private void QueueRefresh()
    {
        if (_dispatcher.CheckAccess()) { Refresh(); return; }
        if (_refreshQueued) return;
        _refreshQueued = true;
        _dispatcher.BeginInvoke(() =>
        {
            _refreshQueued = false;
            Refresh();
        });
    }

    // --- What the page shows ---

    public bool HasAnySessions { get; private set; }
    /// <summary>Whether a session is recorded, read now rather than at the last <see cref="Refresh"/>.</summary>
    public bool HasRecordedSessions => _log.Sessions.Count > 0;
    public bool ShowNothingYet => !HasAnySessions;
    public bool ShowStats => HasAnySessions;
    public string PeriodLabel => _result?.PeriodLabel ?? string.Empty;
    public bool ShowStepper => !IsAllTime;
    public bool CanGoPrevious => !IsAllTime && HasAnySessions && _result != null && _log.TrackingSinceUtc is { } since && since.ToLocalTime() < _result.StartLocal;
    public bool CanGoNext => !IsAllTime && _result != null && _result.EndLocal <= _now();

    /// <summary>Counting since: Play Stats has no sessions from before then.</summary>
    public string TrackingSinceText => _log.TrackingSinceUtc is { } since ? since.ToLocalTime().ToString("MMMM d, yyyy", CultureInfo.CurrentCulture) : string.Empty;

    private string RangeNoun => _range switch { PlayStatsRange.Week => "week", PlayStatsRange.Month => "month", _ => "year" };

    public string TimePlayedDescription => _range switch
    {
        PlayStatsRange.AllTime => "How long you've played altogether: the games you launched from TrayTrigger, with the playtime each had before.",
        PlayStatsRange.Week => $"How long you played in the week of {PeriodLabel}, from the games you launched from TrayTrigger.",
        _ => $"How long you played in {PeriodLabel}, from the games you launched from TrayTrigger.",
    };

    public bool PlayedInPeriod => _result is { TotalMinutes: > 0 };
    public bool ShowEmptyPeriod => HasAnySessions && !PlayedInPeriod;
    /// <summary>
    /// What the empty period says, and where to look instead: ‹ only while there's an earlier period to step to (it is greyed out
    /// in the first one Play Stats counted), and for games picked, All Time, which has all their playtime.
    /// </summary>
    public string EmptyPeriodText
    {
        get
        {
            string earlier = CanGoPrevious ? $"Use ‹ to look at an earlier {RangeNoun}" : string.Empty;
            if (!IsFiltered)
                return earlier.Length > 0 ? $"No play recorded for {PeriodLabel}. {earlier}." : $"No play recorded for {PeriodLabel} yet.";
            string what = IsSingleGame
                ? $"{TopGameName} wasn't played in {PeriodLabel}."
                : $"None of the {_picked.Count} games you picked was played in {PeriodLabel}.";
            if (IsAllTime) return what;
            return earlier.Length > 0
                ? $"{what} {earlier}, or All Time."
                : $"{what} Choose All Time to see all {(IsSingleGame ? "its" : "their")} playtime.";
        }
    }

    /// <summary>Top Games, and the games figure, not for one game: the page is about that game, named on the right.</summary>
    public bool ShowTopGames => PlayedInPeriod && !IsSingleGame;

    /// <summary>"Time played", and with several games ticked how many it adds up.</summary>
    public string TimePlayedTitle => IsFiltered && !IsSingleGame ? $"Time played · {_picked.Count} games" : "Time played";

    public string TotalHours => _result == null ? "0" : (_result.TotalMinutes / 60).ToString(CultureInfo.CurrentCulture);
    public string TotalMinutesPart => _result == null ? "0m" : $"{_result.TotalMinutes % 60:00}m";
    public string TotalAccessibleName => $"Time played, {PeriodLabel}: {PlayStats.FormatDuration(_result?.TotalMinutes ?? 0)}";

    public bool ShowDelta => _result?.PreviousTotalMinutes is > 0;
    public bool DeltaIsUp => _result is { PreviousTotalMinutes: { } p } r && r.TotalMinutes >= p;
    public string DeltaText
    {
        get
        {
            if (_result is not { PreviousTotalMinutes: { } previous and > 0 } r) return string.Empty;
            double change = (r.TotalMinutes - previous) * 100.0 / previous;
            string arrow = change >= 0 ? "▲" : "▼";
            return $"{arrow} {Math.Abs(change):0}%";
        }
    }
    public string DeltaVersus => _result is { PreviousTotalMinutes: { } previous } r ? $"vs {r.PreviousLabel} ({PlayStats.FormatDuration(previous)})" : string.Empty;

    public string DaysValue => _result == null ? "0" : IsAllTime ? _result.DaysPlayed.ToString(CultureInfo.CurrentCulture) : $"{_result.DaysPlayed} of {_result.DaysSoFar}";
    public string DaysLabel => "days played";
    public string SessionsValue => (_result?.SessionCount ?? 0).ToString(CultureInfo.CurrentCulture);
    public string SessionsLabel => _result?.SessionCount == 1 ? "session" : "sessions";
    public string GamesValue => (_result?.Games.Count ?? 0).ToString(CultureInfo.CurrentCulture);
    public string GamesLabel => _result?.Games.Count == 1 ? "game" : "games";
    public bool ShowGamesFigure => !IsSingleGame;
    public string AverageValue => PlayStats.FormatDuration(_result?.AverageSessionMinutes ?? 0);
    public string AverageLabel => "average session";
    /// <summary>When You Play's line: the days and time that stand out, or what the card shows with too few sessions or nothing that does.</summary>
    public string WhenYouPlay => _result?.WhenYouPlay is { Length: > 0 } words ? words : "Your days, your hours, and how long you play at a time.";
    public IReadOnlyList<PlayStatsHabitChart> HabitCharts { get; private set; } = [];
    /// <summary>What the line across a weekday's bar is: "The line on each day is Nov 1 – 22." Empty with nothing before to compare.</summary>
    public string HabitKey { get; private set; } = string.Empty;
    public bool HasHabitKey => HabitKey.Length > 0;

    /// <summary>The period's longest run of days in a row, called the current streak when the run still going is that one.</summary>
    private bool StreakIsCurrent => _result is { CurrentStreak: > 0 } r && r.CurrentStreak >= r.LongestStreak;
    public string StreakValue => EnglishText.Count(_result?.LongestStreak ?? 0, "day");
    public string StreakLabel => StreakIsCurrent ? "current streak" : "longest streak";

    // The game played most (of the ticked games, with some ticked); with one game ticked, that game, by its whole playtime.
    private string? TopGameId => SingleGame ?? _result?.Games.FirstOrDefault()?.GameId;
    public bool HasTopGame => TopGameId != null;
    public string TopGameHeading => IsSingleGame ? "All its playtime" : IsAllTime ? "Most played" : $"Most played this {RangeNoun}";
    public string TopGameName => SingleGame is { } single
        ? Filter.NameOf(single) ?? FindCard(single)?.Game.Name ?? string.Empty
        : _result?.Games.FirstOrDefault()?.Name ?? string.Empty;
    private long _filteredWholeMinutes;
    private int _filteredWholeSessions;
    // Its figures, as the ones under the total: its time, its sessions (none counted for All time's playtime from before Play
    // Stats) and its share of the period's time.
    private PlayStatsGame? TopGame => _result?.Games.FirstOrDefault();
    private long TopGameMinutes => IsSingleGame ? _filteredWholeMinutes : TopGame?.Minutes ?? 0;
    private int TopGameSessions => IsSingleGame ? _filteredWholeSessions : TopGame?.Sessions ?? 0;
    public string TopGameTime => PlayStats.FormatDuration(TopGameMinutes);
    public bool HasTopGameSessions => TopGameSessions > 0;
    public string TopGameSessionsValue => TopGameSessions.ToString(CultureInfo.CurrentCulture);
    public string TopGameSessionsLabel => TopGameSessions == 1 ? "session" : "sessions";
    public bool HasTopGameShare => !IsSingleGame && TopGame != null && _result is { TotalMinutes: > 0 };
    public string TopGameShare => HasTopGameShare ? $"{TopGame!.Minutes * 100.0 / _result!.TotalMinutes:0}%" : string.Empty;
    /// <summary>A share of all your time, or with games ticked, of theirs.</summary>
    public string TopGameShareLabel => IsFiltered ? "of their time" : "of your time";
    /// <summary>The top game's library card, for its poster (bound live, as Top Games' are); null for a game since removed.</summary>
    public GameCardViewModel? TopGameCard => FindCard(TopGameId);

    /// <summary>At the right of the chart's header: the busiest day in the Year view (whose squares have no room to say it), else the average.</summary>
    public string ChartSummary
    {
        get
        {
            if (_result is not { AverageDayMinutes: > 0 } r) return string.Empty;
            if (!IsYear) return $"{PlayStats.FormatDuration(r.AverageDayMinutes)} on a day you play";
            var (day, games) = r.Days.MaxBy(d => d.Value.Values.Sum());
            return $"Busiest day: {day.ToString("ddd, MMM d", CultureInfo.CurrentCulture)} · {PlayStats.FormatDuration((long)Math.Round(games.Values.Sum()))}";
        }
    }
    /// <summary>Top Games is the bars' key, so the chart says so; one game alone has no Top Games.</summary>
    private string InTopGamesColors => ShowTopGames ? ", in the colors of Top Games below" : string.Empty;
    public string ChartDescription => _range switch
    {
        PlayStatsRange.Week or PlayStatsRange.Month => $"Each day's play{InTopGamesColors}. Point at a bar for that day's games.",
        PlayStatsRange.Year => "A square for each day, brighter the longer you played. Point at one for that day's games.",
        _ when BarsAreYears => $"Each year's play{InTopGamesColors}. Point at a bar for that year's games.",
        _ => $"Each month's play{InTopGamesColors}. Point at a bar for that month's games.",
    };
    public string ChartTitle => _range switch
    {
        PlayStatsRange.Week or PlayStatsRange.Month => "Day by Day",
        PlayStatsRange.Year => "Your Year",
        _ => BarsAreYears ? "Year by Year" : "Month by Month",
    };
    /// <summary>All time's bars, once it passes two years (see <see cref="PlayStats.Compute"/>).</summary>
    private bool BarsAreYears => _range == PlayStatsRange.AllTime && _result?.Buckets is [var first, ..] && first.EndLocal > first.StartLocal.AddMonths(1);

    public IReadOnlyList<PlayStatsBar> Bars { get; private set; } = [];
    public IReadOnlyList<PlayStatsGridLine> GridLines { get; private set; } = [];
    /// <summary>The Year view's squares and their labels; empty for the other ranges, which have bars.</summary>
    public IReadOnlyList<PlayStatsYearCell> YearCells { get; private set; } = [];
    /// <summary>What an outlined square is, in the key; empty when the year has none.</summary>
    public string UncountedText { get; private set; } = string.Empty;
    public bool HasUncounted => UncountedText.Length > 0;
    public IReadOnlyList<PlayStatsTopGame> TopGames { get; private set; } = [];

    // Top Games shows the first eight; Show all opens the rest, until the range or the page changes.
    private bool _showAllGames;
    public bool HasMoreGames => (_result?.Games.Count ?? 0) > MaxTopGames;
    public string ShowAllText => _showAllGames ? "Show Fewer" : $"Show All {_result?.Games.Count ?? 0} Games";
    public ICommand ToggleAllGamesCommand { get; }

    /// <summary>"5 games, 1 new" in Top Games' header; new is first played in this period (never in All time).</summary>
    public string TopGamesCountText => EnglishText.Count(_result?.Games.Count ?? 0, "game") + (_result?.Games.Count(g => g.IsNew) is > 0 and var n ? $", {n} new" : string.Empty);

    // The top game's wide banner, behind the top of the page as Game Details has it: only one already on this PC (chosen, or kept by
    // Game Details); none is fetched. Loaded once the page has been shown, and only with the figures to sit behind.
    private bool _shown;
    private string? _bannerPath;
    private DateTime _bannerStamp;
    public ImageSource? TopGameBanner { get; private set; }
    public bool HasTopGameBanner => TopGameBanner != null;
    public string TopGamesDescription => IsAllTime
        ? "The games you've played most, by their whole playtime. Click one to see only that game; right-click for its Game Details."
        : $"The games you played most this {RangeNoun}. Click one to see only that game; right-click for its Game Details.";

    private GameCardViewModel? FindCard(string? id) =>
        id == null ? null : _library().FirstOrDefault(c => string.Equals(c.Game.Id, id, StringComparison.Ordinal));

    /// <summary>This month's total, as the page's Month shows it with no filter on, whatever the page is showing now.</summary>
    public long MinutesThisMonth =>
        PlayStats.Compute(_log.Sessions, PlayStatsRange.Month, _now(), _now(), CultureInfo.CurrentCulture.DateTimeFormat.FirstDayOfWeek).TotalMinutes;

    public void Refresh()
    {
        var cards = _library();
        var byId = cards.GroupBy(c => c.Game.Id, StringComparer.Ordinal).ToDictionary(g => g.Key, g => g.First(), StringComparer.Ordinal);
        var sessions = _log.Sessions;
        HasAnySessions = sessions.Count > 0;
        var now = _now();
        var libraryTotals = cards.Select(c => (c.Game.Id, c.Game.Name, c.Game.CumulativePlaytimeMinutes)).ToList();
        var firstDay = CultureInfo.CurrentCulture.DateTimeFormat.FirstDayOfWeek;
        string? CurrentName(string id) => byId.TryGetValue(id, out var card) ? card.Game.Name : null;
        var all = PlayStats.Compute(sessions, _range, _anchor, now, firstDay, CurrentName, libraryTotals);

        // The filter: the period's games by their time, then every other game with playtime or a session, by its whole playtime.
        var whole = libraryTotals.Where(g => g.CumulativePlaytimeMinutes > 0)
            .GroupBy(g => g.Id, StringComparer.Ordinal).ToDictionary(g => g.Key, g => (g.First().Name, Minutes: g.First().CumulativePlaytimeMinutes), StringComparer.Ordinal);
        foreach (var s in sessions)
            if (!byId.ContainsKey(s.GameId))
                whole[s.GameId] = (s.GameName, (whole.TryGetValue(s.GameId, out var w) ? w.Minutes : 0) + s.Minutes);
            else if (!whole.ContainsKey(s.GameId))
                whole[s.GameId] = (byId[s.GameId].Game.Name, 0);
        var played = all.Games.Select(g => new PlayStatsGameChoice(g.GameId, g.Name, PlayStats.FormatDuration(g.Minutes))).ToList();
        var others = whole.Where(kv => all.Games.All(g => g.GameId != kv.Key))
            .OrderByDescending(kv => kv.Value.Minutes).ThenBy(kv => kv.Value.Name, StringComparer.CurrentCultureIgnoreCase)
            .Select(kv => new PlayStatsGameChoice(kv.Key, kv.Value.Name, string.Empty)).ToList();
        Filter.SetGames(IsAllTime ? "Played" : $"Played this {RangeNoun}", played, IsAllTime ? "Not played" : $"Not played this {RangeNoun}", others);
        _picked = Filter.Picked;

        if (_picked.Count > 0)
        {
            var picked = _picked.ToHashSet(StringComparer.Ordinal);
            var own = sessions.Where(s => picked.Contains(s.GameId)).ToList();
            _result = PlayStats.Compute(own, _range, _anchor, now, firstDay, CurrentName, libraryTotals.Where(g => picked.Contains(g.Id)).ToList());
            if (SingleGame is { } only)
            {
                _filteredWholeMinutes = whole.TryGetValue(only, out var w) ? Math.Max(w.Minutes, own.Sum(s => s.Minutes)) : own.Sum(s => s.Minutes);
                _filteredWholeSessions = own.Count;
            }
        }
        else _result = all;

        // The period's top five games get a color each; everything else is Other. Picked by all games' chart, so a game keeps
        // its colour when only some are shown; a ticked game without one takes a colour no ticked game is using.
        var colored = all.Games.Select(g => g.GameId).Where(id => all.Buckets.Any(b => b.Minutes.ContainsKey(id))).Take(ChartBrushes.Length).Cast<string?>().ToList();
        if (IsFiltered)
        {
            for (int i = 0; i < colored.Count; i++)
                if (!_picked.Contains(colored[i]!)) colored[i] = null;
            while (colored.Count < ChartBrushes.Length) colored.Add(null);
            foreach (var id in _result.Games.Select(g => g.GameId).Where(id => _result.Buckets.Any(b => b.Minutes.ContainsKey(id)) && !colored.Contains(id)))
            {
                int free = colored.IndexOf(null);
                if (free < 0) break;
                colored[free] = id;
            }
        }
        Brush BrushFor(string id) => colored.IndexOf(id) is var i and >= 0 ? AppPalette.Brush(ChartBrushes[i]) : AppPalette.Brush("BrushChartOther");
        string NameFor(string id) => _result.Names.GetValueOrDefault(id) ?? _result.Games.FirstOrDefault(g => g.GameId == id)?.Name ?? id;

        double max = _result.Buckets.Select(b => b.TotalMinutes).DefaultIfEmpty(0).Max();
        double step = NiceStep(max);
        double top = Math.Max(step, Math.Ceiling(max / step) * step);
        GridLines = Enumerable.Range(1, (int)Math.Round(top / step))
            .Select(i => new PlayStatsGridLine(StepLabel(i * step), i * step / top * ChartHeight)).ToList();

        int bars = _result.Buckets.Count;
        Bars = _result.Buckets.Select((b, at) =>
        {
            var order = b.Minutes.Where(kv => kv.Value > 0)
                .OrderBy(kv => colored.IndexOf(kv.Key) is var i and >= 0 ? i : int.MaxValue).ThenByDescending(kv => kv.Value).ToList();
            // Others are one segment, at the top of the stack, as in the legend.
            var segments = new List<PlayStatsSegment>();
            double other = 0;
            foreach (var (id, minutes) in order)
            {
                if (colored.Contains(id)) segments.Add(new PlayStatsSegment(BrushFor(id), minutes / top * ChartHeight));
                else other += minutes;
            }
            if (other > 0) segments.Add(new PlayStatsSegment(AppPalette.Brush("BrushChartOther"), other / top * ChartHeight));
            segments.Reverse(); // a vertical StackPanel fills from the top, so the first game goes last
            return Tip(b.LongLabel, b.Minutes, b.Label, b.IsCurrent, b.StartLocal > now, segments, b == _result.Busiest, busiestAt: BusiestSide(at, bars));
        }).ToList();

        PlayStatsBar Tip(string longLabel, IReadOnlyDictionary<string, double> minutes, string label = "", bool current = false, bool future = false,
            IReadOnlyList<PlayStatsSegment>? segments = null, bool busiest = false, string emptyText = "Not played",
            HorizontalAlignment busiestAt = HorizontalAlignment.Center)
        {
            string time = PlayStats.FormatDuration((long)Math.Round(minutes.Values.Sum()));
            var lines = minutes.Where(kv => kv.Value >= 0.5).OrderByDescending(kv => kv.Value)
                .Select(kv => new PlayStatsTipLine(NameFor(kv.Key), BrushFor(kv.Key), PlayStats.FormatDuration((long)Math.Round(kv.Value)))).ToList();
            return new PlayStatsBar
            {
                Label = label,
                IsCurrent = current,
                IsFuture = future,
                Segments = segments ?? [],
                BusiestLabel = busiest ? $"Busiest: {time}" : string.Empty,
                BusiestAlignment = busiestAt,
                TipHeading = lines.Count > 0 ? $"{longLabel} · {time}" : longLabel,
                TipLines = lines,
                EmptyText = future ? "Still to come" : emptyText,
            };
        }

        BuildYear(now, Tip);
        BuildHabits(firstDay);

        double allMinutes = Math.Max(1, _result.Games.Sum(g => g.Minutes));
        TopGames = _result.Games.Take(_showAllGames ? int.MaxValue : MaxTopGames).Select((g, i) =>
        {
            var card = byId.GetValueOrDefault(g.GameId);
            return new PlayStatsTopGame
            {
                Rank = i + 1,
                Name = g.Name,
                TimeText = PlayStats.FormatDuration(g.Minutes),
                SessionsText = g.Sessions == 0 ? string.Empty : EnglishText.Count(g.Sessions, "session"),
                Card = card,
                Swatch = BrushFor(g.GameId),
                ShareWidth = new GridLength(g.Minutes / allMinutes, GridUnitType.Star),
                RestWidth = new GridLength(1 - g.Minutes / allMinutes, GridUnitType.Star),
                IsNew = g.IsNew,
                OpenCommand = new RelayCommand(() => { if (card != null) _openGame(card); }, () => card != null),
                ShowOnlyCommand = new RelayCommand(() => ShowGame(g.GameId)),
            };
        }).ToList();

        LoadBannerAsync(_shown && ShowStats ? FindCard(TopGameId)?.Game : null).LogFailures("PlayStats");
        OnPropertyChanged(string.Empty);
        CommandManager.InvalidateRequerySuggested();
    }

    /// <summary>A day in the Year view: nothing, under half an hour, under one, under two, or more.</summary>
    internal static int LevelOf(double minutes) => minutes < 0.5 ? 0 : minutes < 30 ? 1 : minutes < 60 ? 2 : minutes < 120 ? 3 : 4;

    private delegate PlayStatsBar TipFor(string longLabel, IReadOnlyDictionary<string, double> minutes, string label = "", bool current = false,
        bool future = false, IReadOnlyList<PlayStatsSegment>? segments = null, bool busiest = false, string emptyText = "Not played",
        HorizontalAlignment busiestAt = HorizontalAlignment.Center);

    /// <summary>Which way the busiest bar's label sits: narrow bars near an end keep it inside the chart.</summary>
    internal static HorizontalAlignment BusiestSide(int at, int bars) =>
        bars < 12 ? HorizontalAlignment.Center
        : at < bars * 0.12 ? HorizontalAlignment.Left
        : at >= bars * 0.88 ? HorizontalAlignment.Right
        : HorizontalAlignment.Center;

    /// <summary>
    /// The year as a square per day: a column per week, the weekdays down the side (from the culture's first), each month's
    /// name over its first whole week and its hours under it.
    /// </summary>
    private void BuildYear(DateTime now, TipFor tip)
    {
        YearCells = [];
        UncountedText = string.Empty;
        if (!IsYear || _result == null) return;
        var c = CultureInfo.CurrentCulture;
        int first = (int)c.DateTimeFormat.FirstDayOfWeek;
        int RowOf(DateTime d) => ((int)d.DayOfWeek - first + 7) % 7;
        int offset = RowOf(_result.StartLocal);
        int ColumnOf(DateTime d) => (d.DayOfYear - 1 + offset) / 7;
        var since = _log.TrackingSinceUtc?.ToLocalTime().Date ?? now.Date;
        var none = new Dictionary<string, double>();
        var cells = new List<PlayStatsYearCell>();

        // Every other weekday, so the names have room at any text size.
        for (int row = 0; row < 7; row += 2)
            cells.Add(new PlayStatsYearCell { Column = -1, Row = row + 1, Text = c.DateTimeFormat.GetAbbreviatedDayName((DayOfWeek)((first + row) % 7)) });
        foreach (var month in _result.Buckets)
        {
            // Its first whole week; January's name goes over the first column, whole or not.
            var at = month.StartLocal;
            while (at.Month > 1 && RowOf(at) != 0) at = at.AddDays(1);
            cells.Add(new PlayStatsYearCell { Column = ColumnOf(at), Row = 0, Text = month.Label });
            if (month.TotalMinutes >= 0.5)
                cells.Add(new PlayStatsYearCell
                {
                    Column = ColumnOf(at), Row = 8, Text = ShortDuration(month.TotalMinutes),
                    AccessibleName = $"{month.LongLabel}: {PlayStats.FormatDuration((long)Math.Round(month.TotalMinutes))}",
                });
        }
        for (var d = _result.StartLocal; d < _result.EndLocal; d = d.AddDays(1))
        {
            var minutes = _result.Days.GetValueOrDefault(d) ?? none;
            bool future = d > now.Date, before = d < since;
            cells.Add(new PlayStatsYearCell
            {
                Column = ColumnOf(d), Row = RowOf(d) + 1, Level = LevelOf(minutes.Values.Sum()), IsUncounted = future || before,
                Tip = tip(d.ToString("ddd, MMM d", c), minutes, future: future, emptyText: before ? "Before Play Stats began" : "Not played"),
            });
        }
        YearCells = cells;

        bool anyBefore = since > _result.StartLocal, anyFuture = _result.EndLocal > now.Date.AddDays(1);
        string from = $"Before {(since < _result.EndLocal ? since.ToString("MMM d", c) : since.ToString("MMM d, yyyy", c))}, when Play Stats began";
        UncountedText = (anyBefore, anyFuture) switch
        {
            (true, true) => from + ", or still to come",
            (true, false) => from,
            (false, true) => "Still to come",
            _ => string.Empty,
        };
    }

    /// <summary>When You Play's charts: weekdays with the period before's as a line, the quarters of the day, and how long sessions ran.</summary>
    private void BuildHabits(DayOfWeek firstDay)
    {
        var r = _result!;
        var c = CultureInfo.CurrentCulture;
        static string Exact(double minutes) => PlayStats.FormatDuration((long)Math.Round(minutes));

        bool compare = r.PreviousWeekdayMinutes.Sum() >= 0.5;
        double top = Math.Max(1, Math.Max(r.WeekdayMinutes.Max(), r.PreviousWeekdayMinutes.Max()));
        double most = r.WeekdayMinutes.Max();
        var weekdays = Enumerable.Range(0, 7).Select(i =>
        {
            int d = ((int)firstDay + i) % 7;
            double minutes = r.WeekdayMinutes[d], before = r.PreviousWeekdayMinutes[d];
            string tip = $"{c.DateTimeFormat.GetDayName((DayOfWeek)d)}: {Exact(minutes)}" + (compare ? $" ({r.PreviousLabel}: {Exact(before)})" : string.Empty);
            return new PlayStatsHabitBar(c.DateTimeFormat.GetAbbreviatedDayName((DayOfWeek)d), minutes < 0.5 ? string.Empty : ShortDuration(minutes),
                minutes / top * HabitChartHeight, minutes > 0 && minutes >= most, compare && before >= 0.5 ? before / top * HabitChartHeight : null, tip);
        }).ToList();

        (string Label, string Hours)[] quarters = [("Night", "midnight to 6 am"), ("Morning", "6 am to noon"), ("Afternoon", "noon to 6 pm"), ("Evening", "6 pm to midnight")];
        double quarterTotal = Math.Max(1, r.QuarterMinutes.Sum()), quarterMost = Math.Max(1, r.QuarterMinutes.Max());
        var times = quarters.Select((q, i) =>
        {
            double minutes = r.QuarterMinutes[i];
            string share = $"{minutes * 100 / quarterTotal:0}%";
            return new PlayStatsHabitBar(q.Label, minutes < 0.5 ? string.Empty : share, minutes / quarterMost * HabitChartHeight,
                minutes >= quarterMost, null, $"{q.Label}, {q.Hours}: {share} of the time, {Exact(minutes)}");
        }).ToList();

        (string Label, string Long)[] lengths = [("<15m", "Under 15 minutes"), ("15–30m", "15 to 30 minutes"), ("30–60m", "30 minutes to an hour"), ("1–2h", "1 to 2 hours"), ("2h+", "2 hours or more")];
        int lengthMost = Math.Max(1, r.SessionLengths.Max());
        var sessions = lengths.Select((l, i) =>
        {
            int count = r.SessionLengths[i];
            return new PlayStatsHabitBar(l.Label, count == 0 ? string.Empty : count.ToString(c), (double)count / lengthMost * HabitChartHeight,
                count >= lengthMost, null, $"{l.Long}: {EnglishText.Count(count, "session")}");
        }).ToList();

        HabitCharts =
        [
            new PlayStatsHabitChart("Day of the Week", weekdays),
            new PlayStatsHabitChart("Time of Day", times),
            new PlayStatsHabitChart("Session Length", sessions, r.LongestSessionMinutes > 0 ? $"Longest {PlayStats.FormatDuration(r.LongestSessionMinutes)}" : string.Empty),
        ];
        HabitKey = compare ? $"The line on each weekday is {r.PreviousLabel}." : string.Empty;
    }

    /// <summary>A time short enough to sit over a narrow bar: "45m", "6.2h", "38h".</summary>
    internal static string ShortDuration(double minutes) =>
        minutes < 59.5 ? $"{minutes:0}m" : minutes < 597 ? (minutes / 60).ToString("0.#", CultureInfo.CurrentCulture) + "h" : $"{minutes / 60:0}h";

    private async System.Threading.Tasks.Task LoadBannerAsync(Models.GameEntry? game)
    {
        string? path = null;
        DateTime stamp = default;
        try
        {
            if (game != null) path = HeroArtService.CustomPath(game) ?? HeroArtService.Shared.CachedPath(game.SteamAppId, game.Id);
            // Find again in Game Details keeps the file's name and replaces what is in it, so the time it was written counts too.
            if (path != null) stamp = System.IO.File.GetLastWriteTimeUtc(path);
        }
        catch (Exception ex) { LoggingService.Swallowed("PlayStats", ex, "finding the top game's banner"); }
        if (path == _bannerPath && stamp == _bannerStamp) return;
        _bannerPath = path;
        _bannerStamp = stamp;
        ImageSource? image = null;
        if (path != null)
        {
            // Decoded as Game Details decodes it, so the two look the same on a wide window.
            try { image = await System.Threading.Tasks.Task.Run(() => IconExtractorService.LoadBitmapSafely(path, GameDetailsViewModel.HeroDecodeWidth(path))); }
            catch (Exception ex) { LoggingService.Swallowed("PlayStats", ex, "loading the top game's banner"); }
            if (path != _bannerPath || stamp != _bannerStamp) return; // another game took the top while it loaded
            if (image == null) _bannerPath = null; // not loaded: tried again on the next refresh
        }
        TopGameBanner = image;
        OnPropertyChanged(nameof(TopGameBanner));
        OnPropertyChanged(nameof(HasTopGameBanner));
    }

    /// <summary>The grid's step: a round time that gives at most four lines over the tallest bar.</summary>
    internal static double NiceStep(double maxMinutes)
    {
        double[] steps = [15, 30, 60, 120, 180, 240, 360, 480, 720, 1440, 2880, 4320, 7200, 14400, 28800, 43200];
        foreach (double s in steps)
            if (maxMinutes / s <= 4) return s;
        return Math.Ceiling(maxMinutes / 4 / 43200) * 43200;
    }

    private static string StepLabel(double minutes) => minutes < 60 ? $"{minutes:0}m" : $"{minutes / 60:0}h";
}
