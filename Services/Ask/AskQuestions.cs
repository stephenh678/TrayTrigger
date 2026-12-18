using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace TrayTrigger.Services.Ask;

/// <summary>
/// The questions written ahead of time (AskQuestions.txt, built into the app): for Help's sections, by section link,
/// and for Ask's own wordings ("[> stats this week]", "[> how long {game} all time]"), by that wording. Ask matches what
/// is typed against them as well as against its own words; nothing is generated while it runs.
/// </summary>
internal static class AskQuestions
{
    internal const string ResourceName = "AskQuestions.txt", SettingsResourceName = "AskQuestions.Settings.txt";

    private static readonly Lazy<IReadOnlyDictionary<string, IReadOnlyList<string>>> Loaded = new(() =>
    {
        var all = new Dictionary<string, IReadOnlyList<string>>(Read(ResourceName), StringComparer.OrdinalIgnoreCase);
        foreach (var (key, questions) in Read(SettingsResourceName)) all[key] = questions;
        return all;
    });

    private static IReadOnlyDictionary<string, IReadOnlyList<string>> Read(string resource)
    {
        using var stream = typeof(AskQuestions).Assembly.GetManifestResourceStream(resource);
        return stream == null ? new Dictionary<string, IReadOnlyList<string>>() : Parse(new StreamReader(stream).ReadToEnd());
    }

    /// <summary>The wordings for the real app's settings and pages (AskQuestions.Settings.txt), which a test host doesn't have.</summary>
    internal static IReadOnlySet<string> SettingWordings => Settings.Value;

    private static readonly Lazy<HashSet<string>> Settings = new(() =>
        Read(SettingsResourceName).Keys.Where(k => k.StartsWith(PhraseMark, StringComparison.Ordinal))
            .Select(k => k[PhraseMark.Length..].Trim()).ToHashSet(StringComparer.OrdinalIgnoreCase));

    /// <summary>A block keyed by one of Ask's own wordings rather than a Help section.</summary>
    internal const string PhraseMark = ">";

    /// <summary>Each Help section link's questions.</summary>
    internal static IReadOnlyDictionary<string, IReadOnlyList<string>> ByLink => Split.Value.Help;

    /// <summary>Each of Ask's own wordings' questions: what is typed that fits one is asked as the wording.</summary>
    internal static IReadOnlyDictionary<string, IReadOnlyList<string>> ByPhrase => Split.Value.Phrases;

    private static readonly Lazy<(IReadOnlyDictionary<string, IReadOnlyList<string>> Help, IReadOnlyDictionary<string, IReadOnlyList<string>> Phrases)> Split = new(() =>
        (Loaded.Value.Where(k => !k.Key.StartsWith(PhraseMark, StringComparison.Ordinal)).ToDictionary(k => k.Key, k => k.Value, StringComparer.OrdinalIgnoreCase),
         Loaded.Value.Where(k => k.Key.StartsWith(PhraseMark, StringComparison.Ordinal)).ToDictionary(k => k.Key[PhraseMark.Length..].Trim(), k => k.Value, StringComparer.OrdinalIgnoreCase)));

    internal const string GameSlot = "{game}";

    /// <summary>
    /// The wording whose question the words fit best, and how well (0 to 1): mostly how much of what was typed the
    /// question has, then how much of the question was typed, both weighted by how rare a word is among the questions.
    /// With a game named, only questions with {game} in them; the words come without the game.
    /// </summary>
    internal static (string Phrase, double Fit)? Closest(string cleaned, bool withGame)
    {
        var typed = WordsOf(cleaned);
        if (typed.Count == 0) return null;
        var index = PhraseIndex.Value;
        double Weight(string w) => Math.Log((index.Count + 1.0) / (index.With.GetValueOrDefault(w) + 0.5));
        double total = typed.Sum(Weight);
        (string, double)? best = null;
        foreach (var (phrase, words, game) in index.Questions)
        {
            if (game != withGame || words.Count == 0) continue;
            double have = typed.Where(words.Contains).Sum(Weight) / total;
            double asked = words.Where(typed.Contains).Sum(Weight) / words.Sum(Weight);
            double fit = have * (0.5 + 0.5 * asked);
            if (best == null || fit > best.Value.Item2) best = (phrase, fit);
        }
        return best;
    }

    /// <summary>A text's words that count, as Ask cleans them, without filler, each stemmed: the game slot left out.</summary>
    internal static HashSet<string> WordsOf(string text) =>
        AskText.Clean(text.Replace(GameSlot, " ")).Split(' ', StringSplitOptions.RemoveEmptyEntries)
            .Where(w => w.Length > 1 && !AskText.IsStop(w)).Select(AskHelp.Stem).ToHashSet(StringComparer.Ordinal);

    private sealed record Index(List<(string Phrase, HashSet<string> Words, bool Game)> Questions, Dictionary<string, int> With)
    {
        public int Count => Questions.Count;
    }

    private static readonly Lazy<Index> PhraseIndex = new(() =>
    {
        var questions = ByPhrase.SelectMany(p => p.Value.Select(q => (p.Key, WordsOf(q), q.Contains(GameSlot)))).ToList();
        var with = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var (_, words, _) in questions)
            foreach (string w in words) with[w] = with.GetValueOrDefault(w) + 1;
        return new Index(questions, with);
    });

    internal static IReadOnlyList<string> For(string link) => ByLink.GetValueOrDefault(link, []);

    /// <summary>[topic#section] starts a section's questions; one question a line; # starts a note.</summary>
    internal static IReadOnlyDictionary<string, IReadOnlyList<string>> Parse(string text)
    {
        var by = new Dictionary<string, IReadOnlyList<string>>(StringComparer.OrdinalIgnoreCase);
        List<string>? current = null;
        foreach (string raw in text.Split('\n'))
        {
            string line = raw.Trim();
            if (line.Length == 0 || line.StartsWith('#')) continue;
            if (line.StartsWith('[') && line.EndsWith(']'))
            {
                // A block named twice adds to the first, never replaces it.
                string key = line[1..^1].Trim();
                if (by.TryGetValue(key, out var had)) current = (List<string>)had;
                else by[key] = current = [];
                continue;
            }
            current?.Add(line);
        }
        return by;
    }
}
