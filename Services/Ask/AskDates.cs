using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace TrayTrigger.Services.Ask;

/// <summary>A stretch of time Ask was asked about, in local time, with the words that say it back ("this week").</summary>
internal sealed record AskPeriod(DateTime StartLocal, DateTime EndLocal, string Label)
{
    internal bool Contains(DateTime local) => local >= StartLocal && local < EndLocal;
}

/// <summary>A length of time as said, and how many words said it: "2 years", "a couple of weeks", "month".</summary>
internal sealed record AskStretch(int Count, string Unit, int Length)
{
    /// <summary>Said back: "30 days", "month".</summary>
    internal string Said => Count == 1 ? Unit : $"{Count} {Unit}s";

    /// <summary>The time that long before another.</summary>
    internal DateTime Before(DateTime time) => Unit switch
    {
        "hour" => time.AddHours(-Count),
        "day" => time.AddDays(-Count),
        "week" => time.AddDays(-7 * Count),
        "month" => time.AddMonths(-Count),
        _ => time.AddYears(-Math.Min(Count, 100)),
    };
}

/// <summary>
/// The handful of dates TrayTrigger's questions need, read by hand: today, yesterday, last night, this or last
/// week, weekend, month and year, the last 30 days (weeks, months, years, hours), 3 days ago, all time, a year ("in
/// 2025"), a month's name ("in november", "nov 2025"), a weekday ("on friday", "since monday") and a day ("dec 9",
/// "9 december 2025"). Works on folded words (<see cref="AskText.Fold"/>). Weeks start on the culture's first day, as
/// Play Stats' do.
/// </summary>
internal static class AskDates
{
    private static readonly string[] MonthNames = ["january", "february", "march", "april", "may", "june", "july", "august", "september", "october", "november", "december"];
    private static readonly string[] DayNames = ["sunday", "monday", "tuesday", "wednesday", "thursday", "friday", "saturday"];

    internal static int MonthOf(string word)
    {
        if (word.Length < 3) return 0;
        for (int i = 0; i < 12; i++)
            if (MonthNames[i].StartsWith(word, StringComparison.Ordinal)) return i + 1;
        return 0;
    }

    internal static int DayOf(string word)
    {
        if (word.Length < 3) return -1;
        string w = word.EndsWith("s", StringComparison.Ordinal) && word.Length > 4 ? word[..^1] : word;
        for (int i = 0; i < 7; i++)
            if (DayNames[i].StartsWith(w, StringComparison.Ordinal)) return i;
        return -1;
    }

    /// <summary>The period the words name, and which word indexes said it; null when none.</summary>
    internal static (AskPeriod Period, HashSet<int> Used)? Find(IReadOnlyList<string> words, DateTime nowLocal, DayOfWeek? firstDay = null)
    {
        var first = firstDay ?? CultureInfo.CurrentCulture.DateTimeFormat.FirstDayOfWeek;
        DateTime today = nowLocal.Date;
        for (int i = 0; i < words.Count; i++)
        {
            string w = words[i];
            string before = i > 0 ? words[i - 1] : string.Empty;

            // "the last 30 days", "past month": up to now. "last month" is the calendar one, below.
            if (w is "last" or "past" or "previous" && Stretch(words, i + 1) is { } upToNow && (upToNow.Length > 1 || w == "past"))
                return (new AskPeriod(upToNow.Before(nowLocal), nowLocal.AddMinutes(1), "the last " + upToNow.Said), Range(i, 1 + upToNow.Length));
            // "3 days ago", "a month ago": that day, week, month or year.
            if (Stretch(words, i) is { } ago && i + ago.Length < words.Count && words[i + ago.Length] == "ago")
            {
                var then = ago.Before(today);
                return (ago.Unit switch
                {
                    "hour" => new AskPeriod(ago.Before(nowLocal), nowLocal.AddMinutes(1), "the last " + ago.Said),
                    "day" => new AskPeriod(then, then.AddDays(1), DayLabel(then, today)),
                    "week" => Week(today, first, -ago.Count, ago.Count == 1 ? "last week" : ago.Said + " ago"),
                    "month" => new AskPeriod(new DateTime(then.Year, then.Month, 1), new DateTime(then.Year, then.Month, 1).AddMonths(1), then.ToString("MMMM yyyy", CultureInfo.CurrentCulture)),
                    _ => Year(then.Year, false),
                }, Range(i, ago.Length + 1));
            }
            // "in 2025", "year 2025", "2025 stats": a year on its own, where one can stand ("fifa 2023" is a game).
            if (w == "year" && YearAt(words, i + 1, today) is { } named) return (Year(named, before == "since"), before == "since" ? Range(i - 1, 3) : Range(i, 2));
            if (YearAt(words, i, today) is { } alone && (i == 0 || BeforeAYear.Contains(before)))
                return (Year(alone, before == "since"), before == "since" ? Range(i - 1, 2) : Range(i, 1));
            if (w == "weekend")
            {
                // The latest one; "last weekend", said on a Saturday or Sunday, is the one before.
                int since = ((int)today.DayOfWeek + 1) % 7;
                bool earlier = since > 1 || before == "last";
                var saturday = today.AddDays(-since - (since <= 1 && earlier ? 7 : 0));
                return (new AskPeriod(saturday, saturday.AddDays(2), earlier ? "last weekend" : "this weekend"), before is "last" or "past" or "over" ? Range(i - 1, 2) : Range(i, 1));
            }

            AskPeriod? p = w switch
            {
                "today" => new(today, today.AddDays(1), "today"),
                "yesterday" => new(today.AddDays(-1), today, "yesterday"),
                "lastnight" => new(today.AddDays(-1).AddHours(17), today.AddHours(6) > nowLocal ? nowLocal : today.AddHours(6), "last night"),
                "thisweek" or "week" => Week(today, first, 0, "this week"),
                "lastweek" => Week(today, first, -1, "last week"),
                "thismonth" or "month" => new(new DateTime(today.Year, today.Month, 1), new DateTime(today.Year, today.Month, 1).AddMonths(1), "this month"),
                "lastmonth" => new(new DateTime(today.Year, today.Month, 1).AddMonths(-1), new DateTime(today.Year, today.Month, 1), "last month"),
                "thisyear" or "year" => new(new DateTime(today.Year, 1, 1), new DateTime(today.Year + 1, 1, 1), $"this year"),
                "lastyear" => new(new DateTime(today.Year - 1, 1, 1), new DateTime(today.Year, 1, 1), "last year"),
                "alltime" => new(DateTime.MinValue, DateTime.MaxValue, "all time"),
                _ => null,
            };
            // "since last week", "since yesterday": from its start to now.
            if (p != null && before == "since" && p.StartLocal > DateTime.MinValue) return (p with { EndLocal = nowLocal.AddMinutes(1), Label = "since " + p.Label }, Range(i - 1, 2));
            if (p != null) return (p, [i]);

            // "since monday": from that day to now. "on friday" / "friday": that day, the latest one up to today.
            int dow = DayOf(w);
            if (dow >= 0)
            {
                int back = ((int)today.DayOfWeek - dow + 7) % 7;
                // "last tuesday", said on a Tuesday, is a week ago, not today.
                if (back == 0 && i > 0 && words[i - 1] == "last") back = 7;
                var day = today.AddDays(-back);
                bool since = i > 0 && words[i - 1] == "since";
                var used = new HashSet<int> { i };
                if (i > 0 && words[i - 1] is "since" or "on" or "last") used.Add(i - 1);
                return since
                    ? (new AskPeriod(day, nowLocal, $"since {AskCatalogue.Cap(DayNames[dow])}"), used)
                    : (new AskPeriod(day, day.AddDays(1), day == today ? "today" : day.ToString("dddd, MMM d", CultureInfo.CurrentCulture)), used);
            }

            // "may I see my stats" asks; it isn't the month.
            int month = w == "may" && i + 1 < words.Count && words[i + 1] is "i" or "we" or "you" ? 0 : MonthOf(w);
            if (month > 0 && (w.Length >= 4 || w is "jan" or "feb" or "mar" or "apr" or "may" or "jun" or "jul" or "aug" or "sep" or "oct" or "nov" or "dec"))
            {
                // "dec 9" or "9 dec": a day; otherwise the whole month. The year said with it, or the latest one that has
                // started; "last december", said in December, is a year ago.
                int? dayAfter = NumberAt(words, i + 1), dayNumber = dayAfter ?? NumberAt(words, i - 1);
                int yearAt = dayAfter != null ? i + 2 : i + 1;
                int? saidYear = YearAt(words, yearAt, today);
                int year = saidYear ?? (month > today.Month || (month == today.Month && before == "last") ? today.Year - 1 : today.Year);
                var used = new HashSet<int> { i };
                if (saidYear != null) used.Add(yearAt);
                if (dayNumber is int d && d >= 1 && d <= DateTime.DaysInMonth(year, month))
                {
                    used.Add(dayAfter != null ? i + 1 : i - 1);
                    var day = new DateTime(year, month, d);
                    if (day > today && saidYear == null) { year--; day = new DateTime(year, month, Math.Min(d, DateTime.DaysInMonth(year, month))); }
                    return Since(day.ToString(day.Year == today.Year ? "MMM d" : "MMM d, yyyy", CultureInfo.CurrentCulture)) is { } sinceDay ? (sinceDay with { StartLocal = day }, used)
                        : (new AskPeriod(day, day.AddDays(1), day.ToString(day.Year == today.Year ? "MMM d" : "MMM d, yyyy", CultureInfo.CurrentCulture)), used);
                }
                var start = new DateTime(year, month, 1);
                return Since(start.ToString("MMMM yyyy", CultureInfo.CurrentCulture)) is { } sinceMonth ? (sinceMonth with { StartLocal = start }, used)
                    : (new AskPeriod(start, start.AddMonths(1), start.ToString("MMMM yyyy", CultureInfo.CurrentCulture)), used);

                // "on dec 9": the word before belongs to the date; "since november" is from then to now.
                AskPeriod? Since(string label)
                {
                    int at = used.Min() - 1;
                    if (at < 0 || words[at] is not ("on" or "since" or "last")) return null;
                    used.Add(at);
                    return words[at] == "since" ? new AskPeriod(today, nowLocal, "since " + label) : null;
                }
            }
        }
        return null;
    }

    /// <summary>The length of time said at a word: "2 years", "a couple of weeks", "month"; null when none is.</summary>
    internal static AskStretch? Stretch(IReadOnlyList<string> words, int at)
    {
        int i = at;
        string Next() => i < words.Count ? words[i] : string.Empty;
        int count = 1;
        if (int.TryParse(Next(), NumberStyles.None, CultureInfo.InvariantCulture, out int typed) && typed is >= 1 and <= 999) { count = typed; i++; }
        else
        {
            if (Next() == "a" && i + 1 < words.Count && words[i + 1] is "couple" or "few") i++;
            if (Counts.TryGetValue(Next(), out int said)) { count = said; i++; }
            if (i > at && Next() == "of") i++;
        }
        string? unit = Next() switch
        {
            "day" or "days" => "day",
            "week" or "weeks" => "week",
            "month" or "months" => "month",
            "year" or "years" => "year",
            // "hours" is folded to "howlong" with a question's "how long", so it is one only after a number.
            "hour" or "howlong" when i > at => "hour",
            _ => null,
        };
        return unit == null ? null : new AskStretch(count, unit, i + 1 - at);
    }

    private static readonly Dictionary<string, int> Counts = new(StringComparer.Ordinal)
    {
        ["a"] = 1, ["an"] = 1, ["one"] = 1, ["two"] = 2, ["couple"] = 2, ["three"] = 3, ["few"] = 3, ["four"] = 4, ["five"] = 5, ["six"] = 6,
        ["seven"] = 7, ["eight"] = 8, ["nine"] = 9, ["ten"] = 10, ["twelve"] = 12,
    };

    /// <summary>What a year on its own can follow: "in 2025", "stats 2025". After anything else it is a name's ("fifa 2023").</summary>
    private static readonly HashSet<string> BeforeAYear = new(StringComparer.Ordinal)
    {
        "in", "during", "since", "of", "for", "from", "playstats", "howlong", "howmuch", "mostplayed", "top", "change", "problem", "activity",
    };

    private static int? YearAt(IReadOnlyList<string> words, int i, DateTime today) =>
        i >= 0 && i < words.Count && words[i].Length == 4 && int.TryParse(words[i], NumberStyles.None, CultureInfo.InvariantCulture, out int y) && y >= 2000 && y <= today.Year ? y : null;

    private static AskPeriod Year(int year, bool since) => since
        ? new(new DateTime(year, 1, 1), DateTime.MaxValue, $"since {year}")
        : new(new DateTime(year, 1, 1), new DateTime(year + 1, 1, 1), year.ToString(CultureInfo.InvariantCulture));

    private static string DayLabel(DateTime day, DateTime today) => day == today ? "today" : day == today.AddDays(-1) ? "yesterday"
        : day.ToString(day.Year == today.Year ? "MMM d" : "MMM d, yyyy", CultureInfo.CurrentCulture);

    private static HashSet<int> Range(int from, int count) => [.. Enumerable.Range(from, count)];

    private static int? NumberAt(IReadOnlyList<string> words, int i)
    {
        if (i < 0 || i >= words.Count) return null;
        string w = words[i].TrimEnd('s', 't', 'h', 'n', 'd', 'r');
        return int.TryParse(w, NumberStyles.None, CultureInfo.InvariantCulture, out int n) && n is >= 1 and <= 31 && words[i].Length <= 4 ? n : null;
    }

    private static AskPeriod Week(DateTime today, DayOfWeek first, int offset, string label)
    {
        int back = ((int)today.DayOfWeek - (int)first + 7) % 7;
        var start = today.AddDays(-back + 7 * offset);
        return new AskPeriod(start, start.AddDays(7), label);
    }
}
