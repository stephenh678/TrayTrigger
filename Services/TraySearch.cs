using System;
using System.Collections.Generic;
using System.Linq;

using TrayTrigger.Services.Ask;

namespace TrayTrigger.Services;

/// <summary>
/// How a game or tool is matched by name, the same in the tray menu's search box (UX-16) and in Search everything and
/// Smart Search (docs/search-standard.md): every word typed must be in the name or the category, case-insensitively (the
/// path isn't read: in a menu a path match would look like a wrong result). Best matches first: a name that starts with
/// the first word, then a name with every word, then the rest, each by name. Enter takes the first row, so the order
/// matters. Pure, so it can be unit tested.
/// </summary>
internal static class TraySearch
{
    /// <summary>Game rows shown at most; a menu is not a results page.</summary>
    public const int MaxGames = 10;
    /// <summary>Tool rows shown at most, after the games.</summary>
    public const int MaxTools = 5;

    /// <summary>
    /// A filter's match (Library, Tools, Activity): every word typed is somewhere in these fields, as every search matches
    /// ("witcher rpg" is The Witcher in RPG). An empty query keeps everything. Read as <see cref="SearchQuery"/> reads them:
    /// accents, punctuation and roman numerals don't matter.
    /// </summary>
    public static bool HasEveryWord(string? query, params string?[] fields) => SearchQuery.Parse(query).Matches(null, fields);

    public static List<T> Match<T>(IEnumerable<T> items, Func<T, string> name, Func<T, string> category, string? query, int max)
    {
        var q = SearchQuery.Parse(query);
        if (q.IsEmpty || max <= 0) return [];
        var all = items.Select(item => (Item: item, Name: name(item) ?? string.Empty, Category: category(item) ?? string.Empty)).ToList();
        // A word one typo off is read only when nothing matches as typed, so a near name never crowds out the one meant.
        var hits = all.Where(x => q.Matches(x.Name, [x.Category])).ToList();
        if (hits.Count == 0 && q.HasTypoWords) hits = all.Where(x => q.Matches(x.Name, [x.Category], typos: true)).ToList();
        return hits
            .OrderBy(x => q.NameStartsWithFirstWord(x.Name) ? 0 : q.Matches(x.Name, []) ? 1 : 2)
            .ThenBy(x => x.Name, StringComparer.CurrentCultureIgnoreCase)
            .Take(max)
            .Select(x => x.Item)
            .ToList();
    }
}

/// <summary>
/// The words typed into a search box, read the same in every one (docs/search-standard.md): case, accents (pokemon is
/// Pokémon), punctuation (spider man and spiderman are Spider-Man, baldurs is Baldur's) and roman numerals (dark souls 3 is
/// Dark Souls III) don't matter. A single word can be a name's initials (rdr2, bg3), as Smart Search reads them. Each word
/// is matched as a piece of the text, so a word part typed so far still matches. With <c>typos</c>, a word of five letters
/// or more one typo off a word of the text matches too; callers ask for that only when nothing matched without it.
/// </summary>
internal sealed class SearchQuery
{
    private readonly string[] _terms;
    private readonly string[] _arabic;

    private SearchQuery(string[] terms)
    {
        _terms = terms;
        _arabic = terms.Select(AskText.RomanToArabic).ToArray();
    }

    public static SearchQuery Parse(string? query) => new(Words(query).Split(' ', StringSplitOptions.RemoveEmptyEntries));

    public bool IsEmpty => _terms.Length == 0;

    /// <summary>A word long enough to be read with a typo.</summary>
    public bool HasTypoWords => _terms.Any(t => t.Length >= 5);

    /// <summary>The text as matched: <see cref="AskText.Clean"/>, apostrophes dropped (baldur's is baldurs).</summary>
    internal static string Words(string? text) =>
        string.IsNullOrWhiteSpace(text) ? string.Empty : AskText.Clean(text.Replace("'", "").Replace("’", "").Replace("‘", ""));

    /// <summary>
    /// Every word is in the name or one of the fields. <paramref name="name"/>, when given, may also be spelled by its
    /// initials when one word is typed.
    /// </summary>
    public bool Matches(string? name, IEnumerable<string?> fields, bool typos = false)
    {
        if (IsEmpty) return true;
        // Each field read by itself, the name first, so a word is never made of the end of one and the start of the next.
        string nameText = Words(name);
        var others = fields.Select(Words).Where(f => f.Length > 0).ToList();
        string text = string.Join(' ', others.Prepend(nameText).Where(f => f.Length > 0));
        if (text.Length == 0) return false;
        string[] words = text.Split(' ');
        string arabic = string.Join(' ', words.Select(AskText.RomanToArabic));
        bool all = true;
        for (int i = 0; i < _terms.Length && all; i++)
        {
            string t = _terms[i];
            all = text.Contains(t, StringComparison.Ordinal)
                || arabic.Contains(_arabic[i], StringComparison.Ordinal)
                // "spiderman" is Spider-Man; only a longer word, so two letters don't match across every gap.
                || (t.Length >= 4 && (JoinsWords(nameText, t, partial: true) || others.Any(f => JoinsWords(f, t, partial: false))))
                || (typos && t.Length >= 5 && words.Any(w => w.Length >= 5 && (AskText.Distance(t, w, 1) <= 1
                    || (w.Length > t.Length && AskText.Distance(t, w[..t.Length], 1) <= 1))));
        }
        if (all) return true;
        return _terms.Length == 1 && name != null && IsInitials(_terms[0], name);
    }

    /// <summary>
    /// The word typed is words in a row run together, from the start of one ("spiderman", "darksouls"): never the end of a
    /// word and the start of the next ("tank" in "resonant ankle"). <paramref name="partial"/>: the last may be typed only so
    /// far ("spiderm"), for a name; in other text, a note above all, that would find "them" in "the mod".
    /// </summary>
    private static bool JoinsWords(string text, string typed, bool partial)
    {
        string[] words = text.Split(' ');
        for (int first = 0; first < words.Length; first++)
        {
            int at = 0;
            for (int i = first; i < words.Length; i++)
            {
                var rest = typed.AsSpan(at);
                if (!rest.StartsWith(words[i], StringComparison.Ordinal))
                {
                    if (partial && i > first && words[i].AsSpan().StartsWith(rest, StringComparison.Ordinal)) return true;
                    break;
                }
                at += words[i].Length;
                if (at == typed.Length) return true;
            }
        }
        return false;
    }

    /// <summary>The name's first word starts with the first word typed: the best match, listed first.</summary>
    public bool NameStartsWithFirstWord(string name)
    {
        if (IsEmpty) return false;
        string n = Words(name);
        return n.StartsWith(_terms[0], StringComparison.Ordinal) || string.Join(' ', n.Split(' ').Select(AskText.RomanToArabic)).StartsWith(_arabic[0], StringComparison.Ordinal);
    }

    /// <summary>rdr2 is Red Dead Redemption 2, gta is Grand Theft Auto (its little words left out), as Smart Search reads them.</summary>
    private static bool IsInitials(string typed, string name)
    {
        if (typed.Length < 2) return false;
        var words = AskText.NameWords(Words(name));
        if (AskNames.IsInitials(typed, words)) return true;
        if (typed.Length < 3) return false;
        if (AskNames.IsInitials(typed, words.Where(w => !AskText.IsStop(w)).ToArray())) return true;
        // A series by its initials, the rest of the name left off: gta is Grand Theft Auto V, as Smart Search reads it.
        if (typed.Any(char.IsDigit) || AskText.IsOwnWord(typed)) return false;
        int k = typed.Length;
        return k >= 3 && k < words.Length && words[..k].All(w => w.Length > 0 && !w.All(char.IsDigit)) && AskNames.IsInitials(typed, words[..k]);
    }
}
