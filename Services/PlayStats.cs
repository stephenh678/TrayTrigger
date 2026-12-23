using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using TrayTrigger.Models;

namespace TrayTrigger.Services;

/// <summary>The span Play Stats looks at: the range bar at the top of the page.</summary>
public enum PlayStatsRange
{
    Week,
    Month,
    Year,
    AllTime,
}

/// <summary>One stretch of a period, a bar on the chart: a day (Week, Month) or a month (Year, All time).</summary>
public sealed class PlayStatsBucket
{
    public DateTime StartLocal { get; init; }
    public DateTime EndLocal { get; init; }
    /// <summary>Under the bar: "24", "Mon", "Jan".</summary>
    public string Label { get; init; } = string.Empty;
    /// <summary>In the tooltip: "Mon, Nov 24", "January 2026".</summary>
    public string LongLabel { get; init; } = string.Empty;
    public bool IsCurrent { get; init; }
    /// <summary>Minutes by game id.</summary>
    public Dictionary<string, double> Minutes { get; } = new(StringComparer.Ordinal);
    public double TotalMinutes => Minutes.Values.Sum();
}

/// <summary>A game's share of a period. <paramref name="IsNew"/>: first played in this period (never in All time).</summary>
public sealed record PlayStatsGame(string GameId, string Name, long Minutes, int Sessions, bool IsNew = false);

/// <summary>Everything the page shows for one period.</summary>
public sealed class PlayStatsResult
{
    public PlayStatsRange Range { get; init; }
    public DateTime StartLocal { get; init; }
    public DateTime EndLocal { get; init; }
    public string PeriodLabel { get; init; } = string.Empty;
    public long TotalMinutes { get; init; }
    public int DaysPlayed { get; init; }
    /// <summary>The period's days so far (a current month counts only to today).</summary>
    public int DaysSoFar { get; init; }
    public int SessionCount { get; init; }
    public long AverageSessionMinutes { get; init; }
    /// <summary>The most days in a row played in the period.</summary>
    public int LongestStreak { get; init; }
    /// <summary>The run of days still going: up to today, or yesterday while today isn't played yet. 0 for a period that has ended.</summary>
    public int CurrentStreak { get; init; }
    public long? PreviousTotalMinutes { get; init; }
    public string PreviousLabel { get; init; } = string.Empty;
    public IReadOnlyList<PlayStatsGame> Games { get; init; } = [];
    /// <summary>The name of every game played in the period, by id, including one whose time there rounds to nothing (left out of <see cref="Games"/>).</summary>
    public IReadOnlyDictionary<string, string> Names { get; init; } = new Dictionary<string, string>();
    public IReadOnlyList<PlayStatsBucket> Buckets { get; init; } = [];
    /// <summary>Each day's minutes by game, only days with play.</summary>
    public IReadOnlyDictionary<DateTime, Dictionary<string, double>> Days { get; init; } = new Dictionary<DateTime, Dictionary<string, double>>();
    /// <summary>The recorded time per day played; not the library's older playtime in All time, which has no days.</summary>
    public long AverageDayMinutes { get; init; }
    /// <summary>The minutes on each weekday, by <see cref="DayOfWeek"/>.</summary>
    public IReadOnlyList<double> WeekdayMinutes { get; init; } = new double[7];
    /// <summary>The same for the days this period is compared with (<see cref="PreviousLabel"/>); all zero for All time.</summary>
    public IReadOnlyList<double> PreviousWeekdayMinutes { get; init; } = new double[7];
    /// <summary>The minutes in each quarter of the day: night (from midnight), morning, afternoon, evening.</summary>
    public IReadOnlyList<double> QuarterMinutes { get; init; } = new double[4];
    /// <summary>How many sessions ran each length: see <see cref="PlayStats.LengthOf"/>.</summary>
    public IReadOnlyList<int> SessionLengths { get; init; } = new int[5];
    public long LongestSessionMinutes { get; init; }
    /// <summary>"You play most on Fridays and Saturdays, usually in the evening (6 pm to midnight).", or empty (see <see cref="PlayStats.WhenYouPlay"/>).</summary>
    public string WhenYouPlay { get; init; } = string.Empty;
    /// <summary>The bar with the most time, or null when nothing was played.</summary>
    public PlayStatsBucket? Busiest => Buckets.Where(b => b.TotalMinutes > 0).OrderByDescending(b => b.TotalMinutes).FirstOrDefault();
}

/// <summary>
/// Play Stats' sums: what was played in a week, month, year or all time, by day or month and by game,
/// from <see cref="PlaySessionLog"/>. Pure, so the page and the tests read the same numbers.
/// </summary>
public static class PlayStats
{
    /// <summary>The period of <paramref name="range"/> that holds <paramref name="anchorLocal"/>.</summary>
    public static (DateTime Start, DateTime End) PeriodOf(PlayStatsRange range, DateTime anchorLocal, DayOfWeek firstDay, DateTime? allTimeStartLocal = null, DateTime? todayLocal = null)
    {
        var day = anchorLocal.Date;
        switch (range)
        {
            case PlayStatsRange.Week:
                int back = ((int)day.DayOfWeek - (int)firstDay + 7) % 7;
                var weekStart = day.AddDays(-back);
                return (weekStart, weekStart.AddDays(7));
            case PlayStatsRange.Month:
                var monthStart = new DateTime(day.Year, day.Month, 1);
                return (monthStart, monthStart.AddMonths(1));
            case PlayStatsRange.Year:
                var yearStart = new DateTime(day.Year, 1, 1);
                return (yearStart, yearStart.AddYears(1));
            default:
                var today = (todayLocal ?? DateTime.Now).Date;
                var first = (allTimeStartLocal ?? today).Date;
                return (new DateTime(first.Year, first.Month, 1), new DateTime(today.Year, today.Month, 1).AddMonths(1));
        }
    }

    /// <summary>The anchor one period earlier (-1) or later (+1).</summary>
    public static DateTime Step(PlayStatsRange range, DateTime anchorLocal, int direction) => range switch
    {
        PlayStatsRange.Week => anchorLocal.AddDays(7 * direction),
        PlayStatsRange.Month => anchorLocal.AddMonths(direction),
        PlayStatsRange.Year => anchorLocal.AddYears(direction),
        _ => anchorLocal,
    };

    public static string LabelOf(PlayStatsRange range, DateTime start, DateTime end, CultureInfo? culture = null)
    {
        var c = culture ?? CultureInfo.CurrentCulture;
        var last = end.AddDays(-1);
        return range switch
        {
            PlayStatsRange.Week => start.Month == last.Month
                ? $"{start.ToString("MMM d", c)} – {last.Day}, {last.Year}"
                : start.Year == last.Year
                    ? $"{start.ToString("MMM d", c)} – {last.ToString("MMM d", c)}, {last.Year}"
                    : $"{start.ToString("MMM d, yyyy", c)} – {last.ToString("MMM d, yyyy", c)}",
            PlayStatsRange.Month => start.ToString("MMMM yyyy", c),
            PlayStatsRange.Year => start.Year.ToString(c),
            _ => "All time",
        };
    }

    /// <summary>
    /// The sums for one period. <paramref name="libraryTotals"/> (every game's whole playtime, from before
    /// Play Stats began too) is used for All time's total and top games, so All time matches the library.
    /// </summary>
    public static PlayStatsResult Compute(IReadOnlyList<PlaySession> sessions, PlayStatsRange range, DateTime anchorLocal, DateTime nowLocal,
        DayOfWeek firstDay, Func<string, string?>? currentName = null, IReadOnlyList<(string Id, string Name, long Minutes)>? libraryTotals = null,
        CultureInfo? culture = null)
    {
        var c = culture ?? CultureInfo.CurrentCulture;
        DateTime? firstSession = sessions.Count > 0 ? sessions.Min(s => s.StartUtc).ToLocalTime() : null;
        var (start, end) = PeriodOf(range, anchorLocal, firstDay, firstSession, nowLocal);
        string NameOf(string id, string stored) => currentName?.Invoke(id) ?? stored;

        // Bars: days for a week or month; months for a year, and for all time (years once it passes two).
        var buckets = new List<PlayStatsBucket>();
        if (range is PlayStatsRange.Week or PlayStatsRange.Month)
        {
            for (var d = start; d < end; d = d.AddDays(1))
                buckets.Add(new PlayStatsBucket
                {
                    StartLocal = d, EndLocal = d.AddDays(1), IsCurrent = d == nowLocal.Date,
                    Label = range == PlayStatsRange.Week ? d.ToString("ddd", c) : d.Day.ToString(c),
                    LongLabel = d.ToString("ddd, MMM d", c),
                });
        }
        else if (range == PlayStatsRange.AllTime && (end.Year - start.Year) * 12 + end.Month - start.Month > 24)
        {
            for (var y = new DateTime(start.Year, 1, 1); y < end; y = y.AddYears(1))
                buckets.Add(new PlayStatsBucket
                {
                    StartLocal = y, EndLocal = y.AddYears(1), IsCurrent = y.Year == nowLocal.Year,
                    Label = y.Year.ToString(c), LongLabel = y.Year.ToString(c),
                });
        }
        else
        {
            for (var m = start; m < end; m = m.AddMonths(1))
                buckets.Add(new PlayStatsBucket
                {
                    StartLocal = m, EndLocal = m.AddMonths(1), IsCurrent = m.Year == nowLocal.Year && m.Month == nowLocal.Month,
                    Label = m.ToString("MMM", c), LongLabel = m.ToString("MMMM yyyy", c),
                });
        }

        // Each session's minutes spread over the days it ran, by the share of its time on each.
        var perDay = new Dictionary<DateTime, Dictionary<string, double>>();
        var sessionsByGame = new Dictionary<string, int>(StringComparer.Ordinal);
        var names = new Dictionary<string, string>(StringComparer.Ordinal);
        int sessionCount = 0;
        long sessionMinutes = 0, longestSession = 0;
        var lengths = new int[5];
        var quarters = new double[4];
        foreach (var s in sessions)
        {
            var from = s.StartUtc.ToLocalTime();
            var to = s.EndUtc.ToLocalTime();
            if (to <= start || from >= end) continue;
            names[s.GameId] = NameOf(s.GameId, s.GameName);
            if (from >= start)
            {
                sessionCount++;
                sessionMinutes += s.Minutes;
                longestSession = Math.Max(longestSession, s.Minutes);
                lengths[LengthOf(s.Minutes)]++;
                sessionsByGame[s.GameId] = sessionsByGame.GetValueOrDefault(s.GameId) + 1;
            }
            foreach (var (day, minutes) in Spread(from, to, s.Minutes))
            {
                if (day < start || day >= end) continue;
                if (!perDay.TryGetValue(day, out var games)) perDay[day] = games = new(StringComparer.Ordinal);
                games[s.GameId] = games.GetValueOrDefault(s.GameId) + minutes;
            }
            foreach (var (at, minutes) in ByHour(s))
                if (at >= start && at < end) quarters[at.Hour / 6] += minutes;
        }

        foreach (var (day, games) in perDay)
        {
            var bucket = buckets.FirstOrDefault(b => day >= b.StartLocal && day < b.EndLocal);
            if (bucket == null) continue;
            foreach (var (id, minutes) in games) bucket.Minutes[id] = bucket.Minutes.GetValueOrDefault(id) + minutes;
        }

        var byGame = new Dictionary<string, double>(StringComparer.Ordinal);
        foreach (var games in perDay.Values)
            foreach (var (id, minutes) in games) byGame[id] = byGame.GetValueOrDefault(id) + minutes;

        List<PlayStatsGame> top;
        long total;
        if (range == PlayStatsRange.AllTime && libraryTotals != null)
        {
            // The library's own playtime, which goes back before Play Stats; a game since removed keeps its recorded time.
            var all = libraryTotals.Where(g => g.Minutes > 0).ToDictionary(g => g.Id, g => (g.Name, g.Minutes), StringComparer.Ordinal);
            foreach (var (id, minutes) in byGame)
                if (!all.ContainsKey(id)) all[id] = (names[id], (long)Math.Round(minutes));
            top = all.Select(kv => new PlayStatsGame(kv.Key, kv.Value.Name, kv.Value.Minutes, sessionsByGame.GetValueOrDefault(kv.Key))).ToList();
            total = top.Sum(g => g.Minutes);
        }
        else
        {
            top = byGame.Select(kv => new PlayStatsGame(kv.Key, names[kv.Key], (long)Math.Round(kv.Value), sessionsByGame.GetValueOrDefault(kv.Key))).ToList();
            total = (long)Math.Round(byGame.Values.Sum());
        }
        top = top.Where(g => g.Minutes > 0).OrderByDescending(g => g.Minutes).ThenBy(g => g.Name, StringComparer.CurrentCultureIgnoreCase).ToList();

        // New: first played in this period. Not when a session of it began before the period, nor when the library's playtime
        // for it is more than the sessions from the period on account for (it was played before Play Stats began counting).
        if (range != PlayStatsRange.AllTime)
        {
            var library = (libraryTotals ?? []).GroupBy(g => g.Id, StringComparer.Ordinal).ToDictionary(g => g.Key, g => g.First().Minutes, StringComparer.Ordinal);
            top = top.Select(g =>
            {
                var own = sessions.Where(s => string.Equals(s.GameId, g.GameId, StringComparison.Ordinal)).ToList();
                if (own.Any(s => s.StartUtc.ToLocalTime() < start)) return g;
                long fromStart = own.Where(s => s.EndUtc.ToLocalTime() > start).Sum(s => s.Minutes);
                bool playedBefore = library.TryGetValue(g.GameId, out long libraryMinutes) && libraryMinutes - fromStart > 1;
                return playedBefore ? g : g with { IsNew = true };
            }).ToList();
        }

        // Streaks: days in a row with play, inside the period.
        var played = perDay.Where(d => d.Value.Values.Sum() > 0).Select(d => d.Key.Date).ToHashSet();
        int longest = 0;
        foreach (var day in played)
        {
            if (played.Contains(day.AddDays(-1))) continue; // not the first day of its run
            int run = 1;
            while (played.Contains(day.AddDays(run))) run++;
            longest = Math.Max(longest, run);
        }
        int current = 0;
        if (nowLocal.Date >= start && nowLocal.Date < end)
        {
            var day = played.Contains(nowLocal.Date) ? nowLocal.Date : nowLocal.Date.AddDays(-1);
            while (played.Contains(day)) { current++; day = day.AddDays(-1); }
        }

        var lastCounted = nowLocal.Date < end ? nowLocal.Date.AddDays(1) : end;
        int daysSoFar = Math.Max(0, (int)(lastCounted - start).TotalDays);

        var weekdays = new double[7];
        foreach (var (day, games) in perDay) weekdays[(int)day.DayOfWeek] += games.Values.Sum();
        var previousWeekdays = new double[7];

        long? previous = null;
        string previousLabel = string.Empty;
        if (range != PlayStatsRange.AllTime)
        {
            var (prevStart, prevEnd) = PeriodOf(range, Step(range, start, -1), firstDay);
            // A period still going is compared with the same days of the one before (December 1-2 with November 1-2), not all of it.
            bool inProgress = nowLocal.Date >= start && nowLocal.Date < end;
            if (inProgress)
            {
                var sameDays = prevStart.AddDays(daysSoFar);
                if (sameDays < prevEnd) prevEnd = sameDays;
            }
            foreach (var (day, minutes) in sessions.SelectMany(s => Spread(s.StartUtc.ToLocalTime(), s.EndUtc.ToLocalTime(), s.Minutes)))
                if (day >= prevStart && day < prevEnd) previousWeekdays[(int)day.DayOfWeek] += minutes;
            previous = (long)Math.Round(previousWeekdays.Sum());
            var prevLast = prevEnd.AddDays(-1);
            bool otherYear = prevStart.Year != nowLocal.Year;
            // By its days while this period is going, and for a week ("last week" would name the wrong one for any week
            // but this); a month or a year that has ended, by its name.
            previousLabel = inProgress || range == PlayStatsRange.Week
                ? prevLast == prevStart ? prevStart.ToString(otherYear ? "MMM d, yyyy" : "MMM d", c)
                    : otherYear ? $"{prevStart.ToString("MMM d", c)} – {prevLast.ToString("MMM d, yyyy", c)}"
                    : $"{prevStart.ToString("MMM d", c)} – {prevLast.ToString(prevLast.Month == prevStart.Month ? "%d" : "MMM d", c)}"
                : range == PlayStatsRange.Month ? prevStart.ToString(otherYear ? "MMMM yyyy" : "MMMM", c)
                : prevStart.Year.ToString(c);
        }

        return new PlayStatsResult
        {
            Range = range,
            StartLocal = start,
            EndLocal = end,
            PeriodLabel = LabelOf(range, start, end, c),
            TotalMinutes = total,
            DaysPlayed = perDay.Count(d => d.Value.Values.Sum() > 0),
            DaysSoFar = daysSoFar,
            SessionCount = sessionCount,
            AverageSessionMinutes = sessionCount > 0 ? (long)Math.Round((double)sessionMinutes / sessionCount) : 0,
            LongestStreak = longest,
            CurrentStreak = current,
            PreviousTotalMinutes = previous,
            PreviousLabel = previousLabel,
            Games = top,
            Names = names,
            Buckets = buckets,
            Days = perDay,
            AverageDayMinutes = played.Count > 0 ? (long)Math.Round(weekdays.Sum() / played.Count) : 0,
            WeekdayMinutes = weekdays,
            PreviousWeekdayMinutes = previousWeekdays,
            QuarterMinutes = quarters,
            SessionLengths = lengths,
            LongestSessionMinutes = longestSession,
            WhenYouPlay = sessionCount >= WhenYouPlayMinSessions ? WhenYouPlay(weekdays, quarters) : string.Empty,
        };
    }

    /// <summary>Fewer sessions than this in a period, and "when you play" says nothing: a handful is noise.</summary>
    internal const int WhenYouPlayMinSessions = 10;

    private static readonly string[] DayNames = ["Sundays", "Mondays", "Tuesdays", "Wednesdays", "Thursdays", "Fridays", "Saturdays"];
    private static readonly string[] TimesOfDay =
        ["late at night (midnight to 6 am)", "in the morning (6 am to noon)", "in the afternoon (noon to 6 pm)", "in the evening (6 pm to midnight)"];

    /// <summary>
    /// When the period's play happens, in words: the one or two weekdays that stand out (above 1.5 times an even share), and
    /// the quarter of the day that holds at least 40% of the time. Empty when neither stands out.
    /// </summary>
    private static string WhenYouPlay(double[] byDay, double[] byQuarter)
    {
        double total = byDay.Sum();
        if (total <= 0) return string.Empty;

        // Monday first, so two days read in week order ("Fridays and Saturdays", "Sundays" last).
        var standOut = Enumerable.Range(0, 7).Where(d => byDay[d] / total > 1.5 / 7)
            .OrderByDescending(d => byDay[d]).Take(2).OrderBy(d => (d + 6) % 7).ToList();
        string? days = standOut.Count switch
        {
            0 => null,
            1 => DayNames[standOut[0]],
            _ when standOut.Contains((int)DayOfWeek.Saturday) && standOut.Contains((int)DayOfWeek.Sunday) => "weekends",
            _ => $"{DayNames[standOut[0]]} and {DayNames[standOut[1]]}",
        };
        int quarter = Array.IndexOf(byQuarter, byQuarter.Max());
        string? time = byQuarter[quarter] / total >= 0.4 ? TimesOfDay[quarter] : null;

        return (days, time) switch
        {
            (null, null) => string.Empty,
            (not null, not null) => $"You play most on {days}, usually {time}.",
            (not null, null) => $"You play most on {days}, at no particular time of day.",
            _ => $"You play most {time}, on no particular day.",
        };
    }

    /// <summary>Which of the five lengths a session is: under 15 minutes, under 30, under an hour, under two, or longer.</summary>
    internal static int LengthOf(long minutes) => minutes < 15 ? 0 : minutes < 30 ? 1 : minutes < 60 ? 2 : minutes < 120 ? 3 : 4;

    /// <summary>A session's minutes by the local hour, each getting its share (a suspended stretch makes them fewer than the span).</summary>
    private static IEnumerable<(DateTime At, double Minutes)> ByHour(PlaySession s)
    {
        if (s.Minutes <= 0) yield break;
        var from = s.StartUtc.ToLocalTime();
        var to = s.EndUtc.ToLocalTime();
        double span = (to - from).TotalMinutes;
        if (span <= 0)
        {
            yield return (from, s.Minutes);
            yield break;
        }
        for (var a = from; a < to;)
        {
            var hourEnd = new DateTime(a.Year, a.Month, a.Day, a.Hour, 0, 0, a.Kind).AddHours(1);
            var b = hourEnd < to ? hourEnd : to;
            yield return (a, s.Minutes * (b - a).TotalMinutes / span);
            a = b;
        }
    }

    /// <summary>A session's minutes by local day, in proportion to the part of it that fell on each.</summary>
    internal static IEnumerable<(DateTime Day, double Minutes)> Spread(DateTime fromLocal, DateTime toLocal, long minutes)
    {
        if (minutes <= 0) yield break;
        double span = (toLocal - fromLocal).TotalMinutes;
        if (span <= 0 || fromLocal.Date == toLocal.Date)
        {
            yield return (fromLocal.Date, minutes);
            yield break;
        }
        for (var day = fromLocal.Date; day <= toLocal.Date; day = day.AddDays(1))
        {
            var a = fromLocal > day ? fromLocal : day;
            var b = toLocal < day.AddDays(1) ? toLocal : day.AddDays(1);
            double share = (b - a).TotalMinutes / span;
            if (share > 0) yield return (day, minutes * share);
        }
    }

    /// <summary>
    /// The minutes of a session that fall in a stretch of time, by the share of it that ran there, as <see cref="Spread"/>
    /// shares them between days: Smart Search's "this week" and "last night" add up as the page does.
    /// </summary>
    internal static double MinutesIn(PlaySession s, DateTime startLocal, DateTime endLocal)
    {
        var from = s.StartUtc.ToLocalTime();
        var to = s.EndUtc.ToLocalTime();
        if (s.Minutes <= 0) return 0;
        double span = (to - from).TotalMinutes;
        if (span <= 0) return from >= startLocal && from < endLocal ? s.Minutes : 0;
        var a = from > startLocal ? from : startLocal;
        var b = to < endLocal ? to : endLocal;
        return b > a ? s.Minutes * (b - a).TotalMinutes / span : 0;
    }

    /// <summary>The minutes played on each day, a session past midnight shared between its days; only days with play.</summary>
    internal static Dictionary<DateTime, double> MinutesByDay(IEnumerable<PlaySession> sessions) =>
        sessions.SelectMany(s => Spread(s.StartUtc.ToLocalTime(), s.EndUtc.ToLocalTime(), s.Minutes))
            .GroupBy(d => d.Day).ToDictionary(g => g.Key, g => g.Sum(d => d.Minutes));

    /// <summary>"38h 24m", "45m", "0m".</summary>
    public static string FormatDuration(long minutes) =>
        minutes >= 60 ? $"{minutes / 60}h {minutes % 60:00}m" : $"{minutes}m";
}
