using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace TrayTrigger.Services.Ask;

/// <summary>
/// One section of a Help topic: the text under one heading (or a topic's opening, before its first heading). Ask answers
/// a question by quoting the start of the section that fits it best, in Help's own words, and links to the whole.
/// </summary>
internal sealed record AskHelpSection(string TopicId, string TopicTitle, string Heading, string Text, string Excerpt)
{
    /// <summary>What opens Help at this section: "tweaks/hags#what-it-changes", or the topic for its opening.</summary>
    public string Link => Heading.Length > 0 ? TopicId + "#" + Views.HelpDialog.SectionSlug(Heading) : TopicId;

    /// <summary>The section's name: its heading, or the topic's title for its opening.</summary>
    public string Title => Heading.Length > 0 ? Heading : TopicTitle;
}

/// <summary>
/// Help, cut into sections and indexed by their words, to answer questions from. A question finds its topic first, then
/// the section in it. A topic is scored by the share of the words' weight it has, each word weighing more the fewer topics
/// use it ("hags" decides more than "game"): fully in the topic's title, half in its text, less when its text has it only
/// once. In the topic, the section whose heading, else whose text, has the other words; else the topic's first section.
/// The matching model, when on, compares meanings as well (<see cref="AskModelHook"/>).
/// </summary>
internal static class AskHelp
{
    /// <summary>How many words of a section an answer quotes before "Read more".</summary>
    internal const int ExcerptWords = 60;

    private static readonly Lazy<Index> Built = new(Build);

    internal static IReadOnlyList<AskHelpSection> Sections => Built.Value.Sections;

    /// <summary>How many words a passage has, at most: the pieces the matching model reads a section in.</summary>
    internal const int PassageWords = 40;

    /// <summary>A section's sentences, in order, as Help writes them.</summary>
    internal static IReadOnlyList<string> SentencesOf(AskHelpSection section) =>
        section.Text.Split('\n', StringSplitOptions.RemoveEmptyEntries).SelectMany(Sentences).ToList();

    /// <summary>
    /// A section in pieces of about <see cref="PassageWords"/> words, whole sentences, each with the sentence it starts at.
    /// The matching model reads every piece, so a question about something late in a section still finds it; Help's
    /// wording is never changed.
    /// </summary>
    internal static IReadOnlyList<(int Start, string Text)> Passages(AskHelpSection section)
    {
        var sentences = SentencesOf(section);
        var passages = new List<(int, string)>();
        var text = new StringBuilder();
        int start = 0, words = 0;
        for (int i = 0; i < sentences.Count; i++)
        {
            int n = WordCount(sentences[i]);
            if (words > 0 && words + n > PassageWords)
            {
                passages.Add((start, text.ToString().Trim()));
                text.Clear();
                start = i;
                words = 0;
            }
            text.Append(sentences[i]).Append(' ');
            words += n;
        }
        if (words > 0) passages.Add((start, text.ToString().Trim()));
        return passages;
    }

    /// <summary>
    /// What an answer quotes: the section's start, or from the sentence that answered the question when that is further
    /// down, up to <see cref="ExcerptWords"/> words in whole sentences.
    /// </summary>
    internal static string ExcerptFrom(AskHelpSection section, int start)
    {
        if (start <= 0) return section.Excerpt;
        var sentences = SentencesOf(section);
        if (start >= sentences.Count) return section.Excerpt;
        var text = new StringBuilder();
        int words = 0;
        foreach (string sentence in sentences.Skip(start))
        {
            int n = WordCount(sentence);
            if (words > 0 && words + n > ExcerptWords) break;
            if (words == 0 && n > ExcerptWords)
                return string.Join(' ', sentence.Split(' ', StringSplitOptions.RemoveEmptyEntries).Take(ExcerptWords)).TrimEnd(',', ';', ':') + "...";
            text.Append(sentence).Append(' ');
            words += n;
        }
        return text.ToString().Trim();
    }

    /// <summary>
    /// Which sentence of the section the words are about: the start of the passage that has more of their weight than
    /// the section's first, else 0 (the start).
    /// </summary>
    internal static int StartFor(AskHelpSection section, string typed)
    {
        var words = Typed(typed);
        var passages = Passages(section);
        if (words.Count == 0 || passages.Count < 2) return 0;
        var index = Built.Value;
        double Score(string text)
        {
            var have = Words(text);
            return words.Where(w => w.Concat(Hints(w)).Any(have.Contains)).Sum(index.Weight);
        }
        double first = Score(passages[0].Text);
        var best = passages.Skip(1).Select(p => (p.Start, Score: Score(p.Text))).MaxBy(p => p.Score);
        return best.Score > first ? best.Start : 0;
    }

    private static int WordCount(string text) => text.Split(' ', StringSplitOptions.RemoveEmptyEntries).Length;

    /// <summary>The best section of each topic the words fit, best first, with the topic's score from 0 to 1.</summary>
    internal static IReadOnlyList<(AskHelpSection Section, double Score)> Search(string typed, int count = 5)
    {
        var index = Built.Value;
        var words = Typed(typed);
        // "what is vrr" asks what it is: the topic's first section, unless a heading names the rest.
        bool what = Regex.IsMatch(typed.TrimStart(), @"^(what|whats|what's)\b", RegexOptions.IgnoreCase);
        if (words.Count == 0) return [];
        double total = words.Sum(index.Weight);
        var whole = Whole(typed);
        bool Named(HashSet<string> name, string[] word) => name.Any(n => word.Any(w => Same(n, w, whole.Contains(w))));
        // How well the words fit a question written for a section: mostly how much of what was typed it has, then how
        // much of the question was typed, both by weight. "what is dlss" fits "what is dlss" fully, and "what is dlss
        // override" less.
        double Fits(HashSet<string> question)
        {
            if (question.Count == 0) return 0;
            double typed = words.Where(w => w.Any(question.Contains) || Named(question, w)).Sum(index.Weight) / total;
            double asked = question.Where(q => words.Any(w => w.Contains(q) || Same(q, w[0], whole.Contains(w[0])))).Sum(index.Weight)
                / question.Sum(index.Weight);
            return typed * (0.5 + 0.5 * asked);
        }
        var found = new List<(AskHelpSection Section, double Score, double Asked, double Covers, int Uses, int Order)>();
        foreach (var topic in index.Topics)
        {
            double score = 0;
            var rest = new List<string[]>();
            foreach (var w in words)
            {
                var hints = Hints(w);
                // Fully in the title; in one of its headings ("If a game isn't found") nearly as well; else by how often its text has it.
                double Credit(string[] forms) =>
                    forms.Length == 0 ? 0
                    : Named(topic.Title, forms) ? 1
                    : topic.Sections.Any(s => Named(index.Headings[s], forms)) ? 0.75
                    : forms.Max(f => topic.Text.GetValueOrDefault(f)) is var times && times > 0 ? (times >= 2 ? 0.5 : 0.3) : 0;
                double own = Credit(w);
                // An everyday word hints at Help's own ("integrated" at GPU), a little less than the word itself; a topic
                // with both the word and Help's word for it fits best.
                double hint = 0.8 * Credit(hints);
                score += index.Weight(w) * Math.Min(1, Math.Max(own, hint) + (own > 0 && hint > 0 ? 0.1 : 0));
                if (own < 1) rest.Add(w.Concat(hints).ToArray());
            }
            // The questions written for its sections: the one the words fit best, and its section.
            var (asked, askedSection) = topic.Sections.Select(s => (Fit: index.Questions[s].Select(q => Fits(q)).DefaultIfEmpty(0).Max(), s))
                .MaxBy(x => x.Fit);
            if (score <= 0 && asked <= 0) continue;
            // The section: a question that fits well names it; else the one whose heading has more of the other words,
            // then whose text has, then the first.
            int best = asked >= QuestionNames ? askedSection : topic.Sections.Select((s, n) => (s, n))
                .OrderByDescending(x => rest.Where(w => Named(index.Headings[x.s], w)).Sum(index.Weight))
                .ThenByDescending(x => what ? 0 : rest.Where(w => index.Weight(w) >= 1 && w.Any(index.Bodies[x.s].Contains)).Sum(index.Weight))
                .ThenBy(x => x.n).First().s;
            // How much of its title the words cover: "how do tools work" is "How Tools work", more than "Filtering tools".
            double covers = topic.Title.Count == 0 ? 0 : topic.Title.Count(n => words.Any(w => w.Any(f => Same(n, f, whole.Contains(f))))) / (double)topic.Title.Count;
            // How much the topic is about the words: how often it uses them, the first tie-break. "what is dlss" ties DLSS
            // Override and DLSS Overlays on their titles; Override, the page about DLSS, uses the word far more. Measured
            // before title coverage, which put Auto HDR first for "what is hdr".
            int uses = words.Sum(w => w.Max(f => topic.Text.GetValueOrDefault(f)));
            // Only a question that fits well counts: one that has a typed word among many others ("profile" in "what is
            // the hdr profile setting") would put a topic with questions before one without.
            if (asked < QuestionNames) asked = 0;
            found.Add((index.Sections[best], Math.Max(score / total, asked), asked, covers, uses, best));
        }
        return found.OrderByDescending(f => f.Score).ThenByDescending(f => f.Asked).ThenByDescending(f => f.Uses).ThenByDescending(f => f.Covers).ThenBy(f => f.Order)
            .Take(count).Select(f => (f.Section, f.Score)).ToList();
    }

    /// <summary>
    /// A word as typed against a title's or heading's: the same, or for longer words a start of it or a typo away. A
    /// whole word typed with its ending ("integrated") isn't the start of another ("integrations").
    /// </summary>
    private static bool Same(string named, string typed, bool whole = false) =>
        named == typed || (!whole && typed.Length >= 4 && named.StartsWith(typed, StringComparison.Ordinal) && typed.Length * 3 >= named.Length * 2)
        || (typed.Length >= 5 && named.Length >= 5 && named[0] == typed[0] && AskText.Distance(named, typed, 1) <= 1);

    /// <summary>A question that fits this well picks the section its answer comes from.</summary>
    internal const double QuestionNames = 0.8;

    private sealed class Topic
    {
        public required HashSet<string> Title { get; init; }
        /// <summary>How many times each word is in the topic's headings and text.</summary>
        public required Dictionary<string, int> Text { get; init; }
        /// <summary>Its sections' places in <see cref="Index.Sections"/>, in order.</summary>
        public required List<int> Sections { get; init; }
    }

    private sealed class Index
    {
        public required List<AskHelpSection> Sections { get; init; }
        public required List<HashSet<string>> Headings { get; init; }
        public required List<HashSet<string>> Bodies { get; init; }
        /// <summary>Each section's questions written ahead of time (<see cref="AskQuestions"/>), as words.</summary>
        public required List<List<HashSet<string>>> Questions { get; init; }
        public required List<Topic> Topics { get; init; }
        public required Dictionary<string, int> TopicsWith { get; init; }

        /// <summary>A word's weight: rarer across Help's topics weighs more. A word Help doesn't have weighs most, and finds nothing.</summary>
        public double Weight(string word) => Math.Log((Topics.Count + 1.0) / (TopicsWith.GetValueOrDefault(word) + 0.5));

        /// <summary>A typed word with its synonym weighs as its commoner form: what Help has decides.</summary>
        public double Weight(string[] word) => word.Min(Weight);
    }

    private static Index Build()
    {
        var sections = new List<AskHelpSection>();
        var topics = new List<Topic>();
        var headings = new List<HashSet<string>>();
        var bodies = new List<HashSet<string>>();
        foreach (string id in HelpContentService.ListTopicIds())
        {
            if (HelpContentService.GetTopic(id) is not { } topic) continue;
            var text = new Dictionary<string, int>(StringComparer.Ordinal);
            var mine = new List<int>();
            string heading = string.Empty, parent = string.Empty;
            var blocks = new List<HelpBlock>();
            void Count(string words)
            {
                foreach (string w in AllWords(words)) text[w] = text.GetValueOrDefault(w) + 1;
            }
            void Flush()
            {
                if (blocks.Count > 0 && blocks.Any(b => b.Kind != HelpBlockKind.Code))
                {
                    string body = string.Join("\n", blocks.Where(b => b.Kind != HelpBlockKind.Code).Select(b => Plain(b.Text)));
                    mine.Add(sections.Count);
                    sections.Add(new AskHelpSection(id, topic.Title, heading, body, Excerpt(blocks)));
                    // A sub-heading ("Downloading and deleting it") is found by its parent's words too ("The matching
                    // model"), so "delete the matching model" lands on it rather than on the parent.
                    var named = Words(heading);
                    if (parent.Length > 0) named.UnionWith(Words(parent));
                    headings.Add(named);
                    bodies.Add(Words(body));
                    Count(heading);
                    Count(body);
                }
                blocks.Clear();
            }
            foreach (var block in topic.Blocks)
            {
                if (block.Kind == HelpBlockKind.Heading)
                {
                    Flush();
                    if (block.Indent == 0) parent = string.Empty;
                    else if (parent.Length == 0) parent = heading;
                    heading = Plain(block.Text);
                    continue;
                }
                blocks.Add(block);
            }
            Flush();
            if (mine.Count > 0) topics.Add(new Topic { Title = Words(topic.Title), Text = text, Sections = mine });
        }

        var with = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var topic in topics)
            foreach (string w in topic.Title.Concat(topic.Text.Keys).Distinct())
                with[w] = with.GetValueOrDefault(w) + 1;
        var questions = sections.Select(s => AskQuestions.For(s.Link).Select(Words).Where(q => q.Count > 0).ToList()).ToList();
        return new Index { Sections = sections, Headings = headings, Bodies = bodies, Questions = questions, Topics = topics, TopicsWith = with };
    }

    /// <summary>
    /// The words that count, each cleaned on its own: Ask's word synonyms apply (screen and monitor are display), its
    /// phrases don't ("wrong screen" stays two words, as Help writes them).
    /// </summary>
    private static IEnumerable<string> AllWords(string text) =>
        Regex.Split(Joined(text.ToLowerInvariant()), "[^a-z0-9']+")
            .SelectMany(w => AskText.Clean(w).Split(' ', StringSplitOptions.RemoveEmptyEntries)).Where(Counts).Select(Stem);

    /// <summary>
    /// The typed words, each with its synonym from Ask's list when it has one, so "screen" finds Help's "display" as well
    /// as its "screen". Help's own words are left as written: "Maximum Performance" is not made "aggressive".
    /// </summary>
    private static List<string[]> Typed(string text) =>
        Regex.Split(Joined(text.ToLowerInvariant()), "[^a-z0-9']+")
            .SelectMany(w => AskText.Clean(w).Split(' ', StringSplitOptions.RemoveEmptyEntries)).Where(Counts)
            .Select(w => new[] { Stem(w), Stem(AskText.Words.GetValueOrDefault(w, w)) }.Distinct().ToArray())
            .GroupBy(f => f[0]).Select(g => g.First()).ToList();

    /// <summary>The typed words' stems that came from a whole word with an ending taken off ("integrated" is "integrat").</summary>
    private static HashSet<string> Whole(string text) =>
        Regex.Split(Joined(text.ToLowerInvariant()), "[^a-z0-9']+")
            .SelectMany(w => AskText.Clean(w).Split(' ', StringSplitOptions.RemoveEmptyEntries)).Where(Counts)
            .Where(w => Stem(w) != w).Select(Stem).ToHashSet(StringComparer.Ordinal);

    /// <summary>Help's words for a typed word's everyday one (<see cref="Everyday"/>), by the typed word's stem.</summary>
    private static string[] Hints(string[] word) => EverydayByStem.Value.GetValueOrDefault(word[0], []);

    private static readonly Lazy<Dictionary<string, string[]>> EverydayByStem = new(() =>
        Everyday!.GroupBy(e => Stem(e.Key)).ToDictionary(g => g.Key, g => g.SelectMany(e => e.Value).Select(Stem).Distinct().ToArray(), StringComparer.Ordinal));

    /// <summary>Names Help writes as two words that mean one thing, read as one word in Help and in what's typed ("Game Pass").</summary>
    private static readonly (string From, string To)[] TwoWordNames = [("game pass", "gamepass"), ("g-sync", "gsync"), ("g sync", "gsync"), ("v-sync", "vsync"), ("v sync", "vsync")];

    private static string Joined(string lower)
    {
        foreach (var (from, to) in TwoWordNames) lower = Regex.Replace(lower, $@"\b{from}\b", to);
        return lower;
    }

    private static HashSet<string> Words(string text) => AllWords(text).ToHashSet(StringComparer.Ordinal);

    /// <summary>
    /// Everyday words for what Help calls by its own name, for finding Help only ("integrated" graphics is Help's GPU,
    /// "antivirus" its Defender). They only hint: a topic with the typed word itself comes first. Commands don't read these.
    /// </summary>
    private static readonly Dictionary<string, string[]> Everyday = new(StringComparer.Ordinal)
    {
        ["cursor"] = ["mouse", "pointer"], ["floaty"] = ["acceleration"],
        ["packets"] = ["nagle", "network"], ["packet"] = ["nagle", "network"], ["ping"] = ["network", "latency"], ["latency"] = ["network"],
        ["undo"] = ["restore", "revert"], ["breaks"] = ["restore"],
        ["hitch"] = ["stutter", "shader"], ["hitches"] = ["stutter", "shader"], ["hitching"] = ["stutter", "shader"],
        ["pin"] = ["affinity", "cores"], ["processor"] = ["cpu"],
        ["limit"] = ["cap"], ["frames"] = ["frame", "fps"], ["framerate"] = ["frame", "fps"],
        ["integrated"] = ["gpu", "graphics"], ["card"] = ["gpu", "graphics"], ["nvidia"] = ["nvidia", "gpu"],
        ["discord"] = ["tool"], ["spotify"] = ["tool"], ["obs"] = ["tool"], ["program"] = ["tool"], ["programs"] = ["tool"], ["automatically"] = ["start"],
        ["pictures"] = ["artwork", "poster"], ["picture"] = ["artwork", "poster"], ["art"] = ["artwork"], ["cover"] = ["poster", "artwork"], ["covers"] = ["poster", "artwork"], ["boxart"] = ["poster", "artwork"],
        ["group"] = ["collection"], ["groups"] = ["collection"],
        ["move"] = ["backup", "restore"], ["transfer"] = ["backup", "restore"], ["migrate"] = ["backup", "restore"], ["setup"] = ["settings"],
        ["early"] = ["prerelease", "beta"], ["test"] = ["prerelease", "beta"],
        ["gaming"] = ["play", "playtime"], ["spent"] = ["playtime", "time"],
        ["showing"] = ["found", "missing"], ["appear"] = ["found", "missing"], ["appearing"] = ["found", "missing"],
        ["antivirus"] = ["defender"], ["virus"] = ["defender"],
        ["xbox"] = ["gamepass"],
        ["stored"] = ["folder", "data"], ["kept"] = ["folder", "data"],
        ["privacy"] = ["internet", "data"], ["telemetry"] = ["internet", "data"], ["online"] = ["internet"],
        ["banned"] = ["cheat", "ban"], ["ban"] = ["cheat"], ["bans"] = ["cheat", "ban"],
        ["crashes"] = ["crash"], ["crashed"] = ["crash"],
        ["remove"] = ["delete"], ["uninstall"] = ["delete"],
    };

    /// <summary>The words of a question that say nothing about which section: "how does suspend work" is about suspend.</summary>
    private static readonly HashSet<string> Filler = new(StringComparer.Ordinal)
    {
        "work", "works", "working", "worked", "mean", "means", "explain", "describe", "define", "meaning", "tell", "need", "happen",
        "happens", "come", "comes", "whats", "what's", "should", "help", "please", "know", "thing", "things", "stuff", "exactly",
        "instead", "one", "ones",
        "isnt", "isn't", "dont", "don't", "doesnt", "doesn't", "cant", "can't", "wont", "won't", "didnt", "didn't", "arent", "aren't",
    };

    private static bool Counts(string w) => w.Length > 1 && !AskText.IsStop(w) && !Filler.Contains(w);

    /// <summary>
    /// A word without its ending, so "writing", "writes" and "write" are one word, and "scripts" and "script": a light
    /// trim of -ing, -ies, -s, -ed and a final -e, enough for Help's plain English.
    /// </summary>
    internal static string Stem(string w)
    {
        if (w.Length > 5 && w.EndsWith("ing", StringComparison.Ordinal)) w = w[..^3];
        else if (w.Length > 4 && w.EndsWith("ies", StringComparison.Ordinal)) w = w[..^3] + "y";
        else if (w.Length > 4 && w.EndsWith("ed", StringComparison.Ordinal)) w = w[..^2];
        else if (w.Length > 3 && w.EndsWith('s') && !w.EndsWith("ss", StringComparison.Ordinal)) w = w[..^1];
        if (w.Length > 4 && w.EndsWith('e')) w = w[..^1];
        return w;
    }

    /// <summary>Help's **bold** and `code` marks taken out: Ask shows the words.</summary>
    /// <summary>
    /// The section as Help shows it, for Show more: its paragraphs, bullets and notes in order (code left out), bold and
    /// code marks taken off. The section's own text when its topic can't be read again.
    /// </summary>
    internal static IReadOnlyList<(HelpBlockKind Kind, string Text)> Blocks(AskHelpSection section) =>
        HelpBlocksOf(section).Select(b => (b.Kind, Plain(b.Text))).ToList();

    /// <summary>
    /// The section's blocks as Help has them, **bold** and all, so Smart Search draws them as the Help window does
    /// (Views/HelpBlocks). Code is left out; a section with none of its own gives its text as paragraphs.
    /// </summary>
    internal static IReadOnlyList<HelpBlock> HelpBlocksOf(AskHelpSection section)
    {
        var found = new List<HelpBlock>();
        if (HelpContentService.GetTopic(section.TopicId) is { } topic)
        {
            bool inside = section.Heading.Length == 0;
            foreach (var block in topic.Blocks)
            {
                if (block.Kind == HelpBlockKind.Heading)
                {
                    if (inside && found.Count > 0) break;
                    inside = Plain(block.Text) == section.Heading;
                    continue;
                }
                if (inside && block.Kind != HelpBlockKind.Code) found.Add(block);
            }
        }
        if (found.Count == 0)
            found.AddRange(section.Text.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Select(t => new HelpBlock(HelpBlockKind.Paragraph, t)));
        return found;
    }

    /// <summary>
    /// What Show more shows: the section's whole topic, however long. The section that answered comes first, so on a
    /// long page the answer isn't buried; the rest follows in Help's order.
    /// </summary>
    internal static IReadOnlyList<AskHelpSection> MoreOf(AskHelpSection section)
    {
        var topic = Sections.Where(s => s.TopicId == section.TopicId).ToList();
        return [section, .. topic.Where(s => !ReferenceEquals(s, section))];
    }

    /// <summary>Whether the quote leaves something out that Show more would show: the rest of the section, or of its topic.</summary>
    internal static bool HasMore(AskHelpSection section, int start)
    {
        if (MoreOf(section).Count > 1) return true;
        string quote = ExcerptFrom(section, start);
        return start > 0 || quote.EndsWith("...", StringComparison.Ordinal) || WordCount(quote) < WordCount(Plain(section.Text).Replace('\n', ' '));
    }

    internal static string Plain(string text) => text.Replace("**", string.Empty).Replace("`", string.Empty).Trim();

    /// <summary>
    /// The start of a section, up to <see cref="ExcerptWords"/> words in whole sentences: its first paragraph, or its first
    /// few points joined. A first sentence longer than that is cut with "...".
    /// </summary>
    internal static string Excerpt(IReadOnlyList<HelpBlock> blocks)
    {
        var text = new StringBuilder();
        int words = 0;
        foreach (var block in blocks.Where(b => b.Kind is not HelpBlockKind.Code))
        {
            foreach (string sentence in Sentences(Plain(block.Text)))
            {
                int n = sentence.Split(' ', StringSplitOptions.RemoveEmptyEntries).Length;
                if (words > 0 && words + n > ExcerptWords) return text.ToString().Trim();
                if (words == 0 && n > ExcerptWords)
                    return string.Join(' ', sentence.Split(' ', StringSplitOptions.RemoveEmptyEntries).Take(ExcerptWords)).TrimEnd(',', ';', ':') + "...";
                text.Append(sentence).Append(' ');
                words += n;
            }
            // A paragraph is a whole thought: stop after it once there's enough.
            if (block.Kind == HelpBlockKind.Paragraph && words >= 25) break;
        }
        return text.ToString().Trim();
    }

    private static IEnumerable<string> Sentences(string text)
    {
        if (text.Length == 0) yield break;
        string end = ".!?:".Contains(text[^1]) ? string.Empty : ".";
        foreach (string s in Regex.Split(text + end, @"(?<=[.!?])\s+(?=[A-Z0-9""“(])"))
            if (s.Trim().Length > 0) yield return s.Trim();
    }
}
