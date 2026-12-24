using System;
using System.Collections.Generic;
using System.Linq;

namespace TrayTrigger.Services.Ask;

/// <summary>A game or tool Ask can name: its id, its name, and when it was last used (only to order a "Did you mean…?").</summary>
internal sealed record AskNamed(string Id, string Name, DateTime? LastUsed = null)
{
    internal string[] Words { get; } = AskText.NameWords(Name);
    /// <summary>The name has an apostrophe, which people leave out: "no mans sky", "baldurs gate 3".</summary>
    internal bool Marked { get; } = Name.AsSpan().IndexOfAny('\'', '’', '‘') >= 0;
    /// <summary>The words as typed without the name's apostrophes; <see cref="Words"/> has "no man sky" for No Man's Sky.</summary>
    internal string[] Unmarked { get; } = AskText.NameWords(Name.Replace("'", "").Replace("’", "").Replace("‘", ""));
    /// <summary>The words before a colon or " - " ("doom" for "DOOM: The Dark Ages"), or empty when the name has none.</summary>
    internal string[] Lead { get; } = LeadOf(Name);

    private static string[] LeadOf(string name)
    {
        int cut = name.IndexOf(':');
        int dash = name.IndexOf(" - ", StringComparison.Ordinal);
        if (cut < 0 || (dash > 0 && dash < cut)) cut = dash;
        return cut > 0 ? AskText.NameWords(name[..cut]) : [];
    }
}

/// <summary>How well typed words named something, best first.</summary>
internal sealed record AskNameMatch(AskNamed Item, double Score, string How);

/// <summary>
/// Finds a game or tool by what people actually type: the whole name, its start, its initials with digits
/// and roman numerals ("rdr2", "botw", "witcher3"), the part before a colon ("doom"), its words in any
/// order, or the name with one typo in a long word. Never picks between near-equals: <see cref="Best"/>
/// returns every candidate within a hair of the top, and the caller asks "Did you mean…?".
/// </summary>
internal static class AskNames
{
    internal const double Exact = 1.0, Starts = 0.92, Initials = 0.9, Lead = 0.88, AllWords = 0.75, Typo = 0.62;
    /// <summary>Scores this close to the best are a tie: Ask lists them instead of choosing.</summary>
    internal const double TieWindow = 0.03;

    /// <summary>Every item the words could name, best first. <paramref name="partial"/>: the last word is still being typed.</summary>
    internal static List<AskNameMatch> Match(IReadOnlyList<string> typed, IEnumerable<AskNamed> items, bool partial = false)
    {
        var words = typed.Select(AskText.RomanToArabic).Where(w => w.Length > 0).ToArray();
        var found = new List<AskNameMatch>();
        if (words.Length == 0) return found;
        foreach (var item in items)
        {
            var m = Score(words, item, item.Words, partial);
            if (item.Marked && Score(words, item, item.Unmarked, partial) is { } plain && plain.Score > (m?.Score ?? 0)) m = plain;
            if (m != null) found.Add(m);
        }
        return found.OrderByDescending(m => m.Score)
                    .ThenByDescending(m => m.Item.LastUsed ?? DateTime.MinValue)
                    .ThenBy(m => m.Item.Name, StringComparer.CurrentCultureIgnoreCase)
                    .ToList();
    }

    /// <summary>The top match and anything tied with it; empty when nothing matched.</summary>
    internal static List<AskNameMatch> Best(List<AskNameMatch> ranked)
    {
        if (ranked.Count == 0) return ranked;
        double top = ranked[0].Score;
        return ranked.TakeWhile(m => top - m.Score <= TieWindow).ToList();
    }

    private static AskNameMatch? Score(string[] words, AskNamed item, string[] name, bool partial)
    {
        if (name.Length == 0) return null;
        // "tt" is read as TrayTrigger; in a name that has it ("TT Isle of Man") it is the name's own word.
        if (words.Contains("traytrigger") && name.Contains("tt") && !name.Contains("traytrigger"))
            words = words.Select(w => w == "traytrigger" ? "tt" : w).ToArray();
        if (words.SequenceEqual(name)) return new(item, Exact, "name");
        // Each word a whole word of the name, in order, from its start ("red dead" → Red Dead Redemption 2).
        if (StartsWith(name, words, partial)) return new(item, Starts - 0.01 * (name.Length - words.Length) / Math.Max(1, name.Length), "start");
        // "outer" starts "The Outer Worlds" as much as "Outer Wilds": a leading "the" or "a" is skipped, so the two tie.
        if (name.Length > 1 && name[0] is "the" or "a" && words[0] != name[0] && StartsWith(name[1..], words, partial))
            return new(item, Starts - 0.01 * (name.Length - 1 - words.Length) / Math.Max(1, name.Length - 1), "start");
        if (item.Lead.Length > 0 && words.SequenceEqual(item.Lead)) return new(item, Lead, "lead");
        if (words.Length == 1 && words[0].Length >= 2 && IsInitials(words[0], name)) return new(item, Initials, "initials");
        if (words.Length == 1 && words[0].Length >= 3 && IsInitials(words[0], name.Where(w => !AskText.IsStop(w)).ToArray())) return new(item, Initials - 0.02, "initials");
        // A series by its initials, the rest of the name left off: "cod" is Call of Duty: Modern Warfare 4.
        if (words.Length == 1 && words[0].Length >= 3 && !words[0].Any(char.IsDigit) && !AskText.IsOwnWord(words[0]))
            for (int k = name.Length - 1; k >= 3; k--)
                if (IsInitials(words[0], name[..k]) && name[..k].All(w => w.Length > 0 && !w.All(char.IsDigit)) && words[0].Length == k)
                    return new(item, Initials - 0.04, "series initials");
        if (words.All(w => name.Any(n => n == w || (partial && w == words[^1] && n.StartsWith(w, StringComparison.Ordinal)))))
            return new(item, AllWords - 0.01 * (name.Length - words.Length), "words");
        // A slip is rarely in the first letter: "portal" is a game the Library lacks, not Mortal Shell.
        if (words.All(w => name.Any(n => n == w || (w.Length >= 5 && n.Length >= 5 && w[0] == n[0] && AskText.Distance(w, n, 1) <= 1))))
            return new(item, Typo, "typo");
        return null;
    }

    private static bool StartsWith(string[] name, string[] words, bool partial)
    {
        if (words.Length > name.Length) return false;
        for (int i = 0; i < words.Length; i++)
        {
            bool last = i == words.Length - 1;
            if (name[i] == words[i]) continue;
            if (last && partial && words[i].Length >= 1 && name[i].StartsWith(words[i], StringComparison.Ordinal)) continue;
            return false;
        }
        return true;
    }

    /// <summary>
    /// Whether the typed word is the name spelled by a leading piece of each of its words, in order: "rdr2" is
    /// r-ed d-ead r-edemption 2, "witcher3" is witcher 3. A number in the name must be typed whole.
    /// </summary>
    internal static bool IsInitials(string typed, string[] name)
    {
        if (name.Length < 2) return false;
        return Consume(typed, 0, name, 0);
    }

    private static bool Consume(string typed, int at, string[] name, int word)
    {
        if (word == name.Length) return at == typed.Length;
        if (at == typed.Length) return false;
        string w = name[word];
        if (w.All(char.IsDigit))
            return typed.AsSpan(at).StartsWith(w) && Consume(typed, at + w.Length, name, word + 1);
        for (int take = Math.Min(w.Length, typed.Length - at); take >= 1; take--)
        {
            if (string.CompareOrdinal(typed, at, w, 0, take) != 0) continue;
            if (Consume(typed, at + take, name, word + 1)) return true;
        }
        return false;
    }
}
