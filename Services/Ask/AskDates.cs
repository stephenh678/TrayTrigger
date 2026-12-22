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

/// <summary>
/// The handful of dates TrayTrigger's questions need, read by hand: today, yesterday, last night, this or last
/// week, month and year, all time, a month's name ("in november", "nov"), a weekday ("on friday", "since
/// monday") and a day ("dec 9", "9 december"). Works on folded words (<see cref="AskText.Fold"/>).
/// Weeks start on the culture's first day, as Play Stats' do.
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
            if (month > 0 &&(w.Length >= 4 || w is "jan" or "feb" or "mar" or "apr" or "may" or "jun" or "jul" or "aug" or "sep" or "oct" or "nov" or "dec"))
            {
                // "dec 9" or "9 dec": a day; otherwise the whole month, the latest one that has started.
                int? dayNumber = NumberAt(words, i + 1) ?? NumberAt(words, i - 1);
                int year = month > today.Month ? today.Year - 1 : today.Year;
                var used = new HashSet<int> { i };
                if (dayNumber is int d && d >= 1 && d <= DateTime.DaysInMonth(year, month))
                {
                    used.Add(NumberAt(words, i + 1) != null ? i + 1 : i - 1);
                    var day = new DateTime(year, month, d);
                    if (day > today) { year--; day = new DateTime(year, month, Math.Min(d, DateTime.DaysInMonth(year, month))); }
                    return Since(day.ToString(day.Year == today.Year ? "MMM d" : "MMM d, yyyy", CultureInfo.CurrentCulture)) is { } sinceDay ? (sinceDay with { StartLocal = day }, used)
                        : (new AskPeriod(day, day.AddDays(1), day.ToString(day.Year == today.Year ? "MMM d" : "MMM d, yyyy", CultureInfo.CurrentCulture)), used);
                }
                var start = new DateTime(year, month, 1);
                return Since(start.ToString("MMMM yyyy", CultureInfo.CurrentCulture)) is { } sinceMonth ? (sinceMonth with { StartLocal = start }, used)
                    : (new AskPeriod(start, start.AddMonths(1), start.ToString("MMMM yyyy", CultureInfo.CurrentCulture)), used);

                // "on dec 9": the word before belongs to the date; "since november" is from then to now.
                AskPeriod? Since(string label)
                {
                    int before = used.Min() - 1;
                    if (before < 0 || words[before] is not ("on" or "since")) return null;
                    used.Add(before);
                    return words[before] == "since" ? new AskPeriod(today, nowLocal, "since " + label) : null;
                }
            }
        }
        return null;
    }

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
