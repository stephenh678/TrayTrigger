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

/// <summary>A game in the legend.</summary>
public sealed record PlayStatsLegendItem(string Name, Brush Swatch);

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

    protected override void OnThemeChanged() => Refresh();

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
        Refresh();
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
    public bool ShowNothingYet => !HasAnySessions;
    public bool ShowStats => HasAnySessions;
    public string PeriodLabel => _result?.PeriodLabel ?? string.Empty;
    public bool ShowStepper => !IsAllTime;
    public bool CanGoPrevious => !IsAllTime && HasAnySessions && _result != null && _log.TrackingSinceUtc is { } since && since.ToLocalTime() < _result.StartLocal;
    public bool CanGoNext => !IsAllTime && _result != null && _result.EndLocal <= _now();

    /// <summary>Counting since: Play Stats has no sessions from before then.</summary>
    public string TrackingSinceText => _log.TrackingSinceUtc is { } since ? since.ToLocalTime().ToString("MMMM d, yyyy", CultureInfo.CurrentCulture) : string.Empty;
    public string HeaderStatus => HasAnySessions ? $"Counting since {TrackingSinceText}" : "Nothing recorded yet";

    /// <summary>The note: this period starts before Play Stats did, so part of it isn't counted (All time takes the library's playtime instead).</summary>
    public bool ShowPartialNote => HasAnySessions && _result != null && _log.TrackingSinceUtc is { } since && since.ToLocalTime() > _result.StartLocal;
    public string PartialNote => IsAllTime
        ? $"Play Stats counts the games you launch from TrayTrigger, from {TrackingSinceText}. All time's total and top games also include the playtime each game had before then; the chart starts on that day."
        : $"Play Stats counts the games you launch from TrayTrigger, from {TrackingSinceText}. Play from before then isn't in this {RangeNoun}.";

    private string RangeNoun => _range switch { PlayStatsRange.Week => "week", PlayStatsRange.Month => "month", _ => "year" };

    public string TimePlayedDescription => _range switch
    {
        PlayStatsRange.AllTime => "How long you've played altogether: the games you launched from TrayTrigger, with the playtime each had before.",
        PlayStatsRange.Week => $"How long you played in the week of {PeriodLabel}, from the games you launched from TrayTrigger.",
        _ => $"How long you played in {PeriodLabel}, from the games you launched from TrayTrigger.",
    };

    public bool PlayedInPeriod => _result is { TotalMinutes: > 0 };
    public bool ShowEmptyPeriod => HasAnySessions && !PlayedInPeriod;
    public string EmptyPeriodText => CanGoPrevious
        ? $"Nothing played in {PeriodLabel}. Use ‹ to look at an earlier {RangeNoun}."
        : $"Nothing played in {PeriodLabel} yet.";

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
    public string AverageValue => PlayStats.FormatDuration(_result?.AverageSessionMinutes ?? 0);
    public string AverageLabel => "average session";

    /// <summary>The period's longest run of days in a row, called the current streak when the run still going is that one.</summary>
    private bool StreakIsCurrent => _result is { CurrentStreak: > 0 } r && r.CurrentStreak >= r.LongestStreak;
    public string StreakValue => _result?.LongestStreak == 1 ? "1 day" : $"{_result?.LongestStreak ?? 0} days";
    public string StreakLabel => StreakIsCurrent ? "current streak" : "longest streak";

    // The game played most.
    private string? TopGameId => _result?.Games.FirstOrDefault()?.GameId;
    public bool HasTopGame => TopGameId != null;
    public string TopGameHeading => IsAllTime ? "Most played" : $"Most played this {RangeNoun}";
    public string TopGameName => _result?.Games.FirstOrDefault()?.Name ?? string.Empty;
    public string TopGameLine
    {
        get
        {
            if (_result?.Games.FirstOrDefault() is not { } g) return string.Empty;
            var parts = new List<string> { PlayStats.FormatDuration(g.Minutes) };
            if (g.Sessions > 0) parts.Add(g.Sessions == 1 ? "1 session" : $"{g.Sessions} sessions");
            if (_result.TotalMinutes > 0) parts.Add($"{g.Minutes * 100.0 / _result.TotalMinutes:0}% of your time");
            return string.Join(" · ", parts);
        }
    }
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
    public string ShowAllText => _showAllGames ? "Show fewer" : $"Show all {_result?.Games.Count ?? 0} games";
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
        ? "The games you've played most, by their whole playtime. Click one for its Game Details."
        : $"The games you played most this {RangeNoun}. Click one for its Game Details.";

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
        _result = PlayStats.Compute(sessions, _range, _anchor, now, CultureInfo.CurrentCulture.DateTimeFormat.FirstDayOfWeek,
            id => byId.TryGetValue(id, out var card) ? card.Game.Name : null, libraryTotals);

        // The period's top five games get a color each; everything else is Other.
        var colored = _result.Games.Select(g => g.GameId).Where(id => _result.Buckets.Any(b => b.Minutes.ContainsKey(id))).Take(ChartBrushes.Length).ToList();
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

        var legend = colored.Select(id => new PlayStatsLegendItem(NameFor(id), BrushFor(id))).ToList();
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
                SessionsText = g.Sessions == 0 ? string.Empty : g.Sessions == 1 ? "1 session" : $"{g.Sessions} sessions",
                Card = card,
                IsNew = g.IsNew,
                OpenCommand = new RelayCommand(() => { if (card != null) _openGame(card); }, () => card != null),
            };
        }).ToList();

        LoadBanner(_shown && ShowStats ? FindCard(TopGameId)?.Game : null);
        OnPropertyChanged(string.Empty);
        CommandManager.InvalidateRequerySuggested();
    }

    private async void LoadBanner(Models.GameEntry? game)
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
