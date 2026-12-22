using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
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
    public bool NotPlayed => !HasTime;
    public string AccessibleName => HasTime
        ? $"{TipHeading}: " + string.Join(", ", TipLines.Select(l => $"{l.Name} {l.Time}"))
        : $"{TipHeading}: not played";
}

/// <summary>A line across the chart, with its time at the left.</summary>
public sealed record PlayStatsGridLine(string Label, double Bottom);

/// <summary>A game in the legend; clicking it shows only that game (not Other games, which has no command).</summary>
public sealed record PlayStatsLegendItem(string Name, Brush Swatch, ICommand? ShowOnlyCommand = null)
{
    public bool CanShowOnly => ShowOnlyCommand != null;
    public bool IsOther => ShowOnlyCommand == null;
}

/// <summary>A poster in Top Games.</summary>
public sealed class PlayStatsTopGame
{
    public int Rank { get; init; }
    public string Name { get; init; } = string.Empty;
    public string TimeText { get; init; } = string.Empty;
    public string SessionsText { get; init; } = string.Empty;
    /// <summary>" · 3 sessions" after the time, or nothing when none was counted (All time's playtime from before Play Stats).</summary>
    public string SessionsSuffix => SessionsText.Length > 0 ? " · " + SessionsText : string.Empty;
    /// <summary>The game's library card, for its poster and icon, bound live: they may still be loading when the page is built. Null for a game since removed.</summary>
    public GameCardViewModel? Card { get; init; }
    public bool CanOpen => Card != null;
    public ICommand? OpenCommand { get; init; }
    /// <summary>A click on the poster: the page shows only this game.</summary>
    public ICommand? ShowOnlyCommand { get; init; }
    /// <summary>First played in this period: the New badge on its poster.</summary>
    public bool IsNew { get; init; }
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

    // ---- Games: the filter at the top right, a poster or a legend name. Kept across ranges and periods ("Elden Ring in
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

    // ---- What the page shows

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
    /// <summary>When the period's play happens, as a line under the figures; empty (and hidden) with too few sessions or nothing that stands out.</summary>
    public string WhenYouPlay => _result?.WhenYouPlay ?? string.Empty;
    public bool HasWhenYouPlay => WhenYouPlay.Length > 0;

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

    public string BusiestText => _result?.Busiest is { } b
        ? $"Busiest {(_result.Range is PlayStatsRange.Week or PlayStatsRange.Month ? "day" : "month")}: {b.LongLabel} · {PlayStats.FormatDuration((long)Math.Round(b.TotalMinutes))}"
        : string.Empty;
    public string ChartDescription => _result?.Range is PlayStatsRange.Week or PlayStatsRange.Month
        ? "Each day's play, by game. Point at a bar for that day's games."
        : "Each month's play, by game. Point at a bar for that month's games.";
    public string ChartTitle => _result?.Range is PlayStatsRange.Week or PlayStatsRange.Month ? "Day by Day" : "Month by Month";

    public IReadOnlyList<PlayStatsBar> Bars { get; private set; } = [];
    public IReadOnlyList<PlayStatsGridLine> GridLines { get; private set; } = [];
    public IReadOnlyList<PlayStatsLegendItem> Legend { get; private set; } = [];
    public IReadOnlyList<PlayStatsTopGame> TopGames { get; private set; } = [];

    // Top Games shows the first eight; Show all opens the rest, until the range or the page changes.
    private bool _showAllGames;
    public bool HasMoreGames => (_result?.Games.Count ?? 0) > MaxTopGames;
    public string ShowAllText => _showAllGames ? "Show Fewer" : $"Show All {_result?.Games.Count ?? 0} Games";
    public ICommand ToggleAllGamesCommand { get; }

    /// <summary>"3 new" in Top Games' header: games first played in this period. Empty when none, and for All time.</summary>
    public string NewGamesText => _result?.Games.Count(g => g.IsNew) is > 0 and var n ? $"{n} new" : string.Empty;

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

        Bars = _result.Buckets.Select(b =>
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
            long total = (long)Math.Round(b.TotalMinutes);
            return new PlayStatsBar
            {
                Label = b.Label,
                IsCurrent = b.IsCurrent,
                Segments = segments,
                TipHeading = total > 0 ? $"{b.LongLabel} · {PlayStats.FormatDuration(total)}" : b.LongLabel,
                TipLines = b.Minutes.Where(kv => kv.Value >= 0.5).OrderByDescending(kv => kv.Value)
                    .Select(kv => new PlayStatsTipLine(NameFor(kv.Key), BrushFor(kv.Key), PlayStats.FormatDuration((long)Math.Round(kv.Value)))).ToList(),
            };
        }).ToList();

        var legend = colored.OfType<string>().Where(id => _result.Buckets.Any(b => b.Minutes.ContainsKey(id)))
            .Select(id => new PlayStatsLegendItem(NameFor(id), BrushFor(id), IsSingleGame ? null : new RelayCommand(() => ShowGame(id)))).ToList();
        if (_result.Buckets.Any(b => b.Minutes.Keys.Any(id => !colored.Contains(id)))) legend.Add(new PlayStatsLegendItem("Other games", AppPalette.Brush("BrushChartOther")));
        Legend = legend;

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
                IsNew = g.IsNew,
                OpenCommand = new RelayCommand(() => { if (card != null) _openGame(card); }, () => card != null),
                ShowOnlyCommand = new RelayCommand(() => ShowGame(g.GameId)),
            };
        }).ToList();

        LoadBannerAsync(_shown && ShowStats ? FindCard(TopGameId)?.Game : null).LogFailures("PlayStats");
        OnPropertyChanged(string.Empty);
        CommandManager.InvalidateRequerySuggested();
    }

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
