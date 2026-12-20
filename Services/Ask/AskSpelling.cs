using System.Text.RegularExpressions;

namespace TrayTrigger.Services.Ask;

/// <summary>
/// A typo fixed before searching, toward TrayTrigger's own words only (its settings, pages, Help, games and tools):
/// no dictionary, so it never "fixes" toward something it couldn't show. A word it knows is never touched; a word that
/// starts one it knows is a word still being typed. Four letters: only two letters swapped ("hgas"). Five or more: one
/// typo ("stuter", "refelx"). Three or fewer, with a digit or an apostrophe: left alone. Two words equally close: left alone, never a guess.
/// </summary>
internal static class AskSpelling
{
    /// <summary>
    /// The words of the texts, as search reads them: cleaned, two letters or more. A word seen only a few times that is a
    /// typo of one seen far more often is left out: Help shows typos as examples ("hgas finds HAGS"), and those aren't words.
    /// </summary>
    internal static HashSet<string> Known(IEnumerable<string?> texts)
    {
        var counts = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var text in texts)
            foreach (var word in AskText.Clean(text).Split(' ', StringSplitOptions.RemoveEmptyEntries))
                if (word.Length >= 2) counts[word] = counts.GetValueOrDefault(word) + 1;
        var known = new HashSet<string>(counts.Keys, StringComparer.Ordinal);
        var common = counts.Where(c => c.Value >= 5 && c.Key.Length >= 4).Select(c => c.Key).ToList();
        foreach (var (word, count) in counts)
            if (count <= 3 && word.Length >= 4 && common.Any(c => counts[c] >= count * 5 && Math.Abs(c.Length - word.Length) <= 1 && !Ending(word, c) && Close(word, c)))
                known.Remove(word);
        return known;
    }

    private static readonly Regex Word = new(@"[\p{L}\p{N}']+", RegexOptions.CultureInvariant);

    /// <summary>The text with its typos fixed, as typed otherwise (case, spaces, a space still at the end); null when nothing changed.</summary>
    internal static string? Correct(string text, IReadOnlySet<string> known)
    {
        if (known.Count == 0 || string.IsNullOrWhiteSpace(text)) return null;
        bool changed = false;
        string fixedText = Word.Replace(text, m =>
        {
            // "what's", "won't": search reads those its own way; left as typed.
            if (m.Value.Contains('\'')) return m.Value;
            if (Fix(m.Value.ToLowerInvariant(), known) is not { } to) return m.Value;
            changed = true;
            return to;
        });
        return changed ? fixedText : null;
    }

    /// <summary>The one known word the word is a typo of, or null.</summary>
    internal static string? Fix(string word, IReadOnlySet<string> known)
    {
        if (word.Length < 4 || word.Any(char.IsDigit) || known.Contains(word) || AskText.IsStop(word) || AskText.IsOwnWord(word)) return null;
        string? found = null;
        foreach (var candidate in known)
        {
            if (candidate.Length >= word.Length && candidate.StartsWith(word, StringComparison.Ordinal)) return null;
            // "games" for "game", "tweaks" for "tweak": the word with an ending, not a typo.
            if (Ending(word, candidate)) return null;
            if (candidate.Length < 4 || Math.Abs(candidate.Length - word.Length) > 1 || !Close(word, candidate)) continue;
            if (found != null && found != candidate) return null;
            found = candidate;
        }
        return found;
    }

    /// <summary>One is the other with one more letter at the end.</summary>
    private static bool Ending(string a, string b) =>
        (a.Length == b.Length + 1 && a.StartsWith(b, StringComparison.Ordinal)) || (b.Length == a.Length + 1 && b.StartsWith(a, StringComparison.Ordinal));

    private static bool Close(string word, string candidate) =>
        word.Length == 4
            ? candidate.Length == 4 && Swapped(word, candidate)
            : AskText.Distance(word, candidate, 1) == 1;

    /// <summary>The same letters with two side by side swapped.</summary>
    private static bool Swapped(string a, string b)
    {
        for (int i = 0; i < a.Length - 1; i++)
            if (a[i] != b[i])
                return a[i] == b[i + 1] && a[i + 1] == b[i] && a[(i + 2)..] == b[(i + 2)..];
        return false;
    }
}
