using System;
using System.Collections.Generic;
using System.Linq;
using TrayTrigger.Views;

namespace TrayTrigger.Services.Ask;

/// <summary>
/// Questions answered from Help, in Help's own words: the start of the section that fits, the setting it is about with
/// how it is set on this PC and the link to change it, and the way to the whole section. Nothing is written by Ask, so
/// nothing can be made up; the source is always named.
/// </summary>
internal static partial class AskCatalogue
{
    /// <summary>The words that make what was typed a question for Help, when they start it: "what is hags", "how do I add a game".</summary>
    private static readonly HashSet<string> QuestionWords = new(StringComparer.OrdinalIgnoreCase)
    {
        "what", "whats", "what's", "how", "why", "explain", "describe", "define", "meaning", "tell", "should", "help", "where",
    };

    /// <summary>How sure a Help answer must be to be offered at all, as the share of the words' weight it found.</summary>
    internal const double HelpFloor = 0.5;

    /// <summary>How sure it must be to quote the section; below it, Ask says Help may cover it and offers the best two.</summary>
    internal const double HelpSure = 0.7;

    /// <summary>A question for Help: it starts with a question word, or asks what something does.</summary>
    internal static bool IsHelpQuestion(string raw)
    {
        var words = raw.ToLowerInvariant().Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).Select(w => w.Trim('?', '.', '!', ',')).ToList();
        if (words.Count < 2) return false;
        return QuestionWords.Contains(words[0]) || (words[0] is "does" or "do" && words[^1] == "do");
    }

    /// <summary>
    /// Help's answers for the words. As a question, the best section is offered strongly enough to come before a near
    /// setting line, but not before a command or a record that fits well (what did I play this week). Not a question,
    /// Help is offered only when nothing else fits.
    /// </summary>
    internal static IEnumerable<AskItem> HelpItems(IAskHost host, string raw, IReadOnlyList<AskItem> others,
        Func<string, IReadOnlyList<(string Link, int Start, double Similarity)>>? nearest)
    {
        bool question = IsHelpQuestion(raw);
        double best = others.Count > 0 ? others.Max(i => i.Score) : 0;
        if (!question && best >= 0.7) yield break;
        // A setting's state or a page is part of a Help answer about it; a command or a record isn't, and stays first.
        // Asked what a thing is ("what is fps"), a problem about it isn't the answer: Help's meaning is.
        bool definition = System.Text.RegularExpressions.Regex.IsMatch(raw.TrimStart(), @"^(what|whats|what's)\s+(is|are)\b", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
        double bestOwn = others.Where(i => !i.Key.StartsWith("control|", StringComparison.Ordinal) && !i.Key.StartsWith("place|", StringComparison.Ordinal)
                && !(definition && i.Key.StartsWith("problem.", StringComparison.Ordinal)))
            .Select(i => i.Score).DefaultIfEmpty(0).Max();
        var found = HelpMatches(host, raw, nearest);
        if (found.Count == 0 || found[0].Score < HelpFloor) yield break;
        var (section, score, start) = found[0];
        var also = found.Skip(1).Where(f => f.Score >= 0.6 && f.Section.TopicId != section.TopicId)
            .GroupBy(f => f.Section.TopicId).Select(g => g.First().Section).Take(2).ToList();
        if (score < HelpSure)
        {
            var maybe = new[] { section }.Concat(also).Take(2).ToList();
            yield return new AskItem
            {
                Key = "helpmaybe|" + section.Link, Title = "Help may cover this", Detail = string.Join(" · ", maybe.Select(m => m.Title)),
                Tier = AskTier.Answer, Group = "Help", Glyph = Glyphs.Help, Phrase = string.Empty,
                Score = question ? 0.5 + 0.2 * score : 0.5,
                Run = () =>
                {
                    var r = AskReply.Smart("I'm not sure, but Help may cover this");
                    foreach (var m in maybe) r.AlsoOffer(Name(m), "Help", () => HelpReply(host, m, []));
                    return r;
                },
            };
            yield break;
        }
        // A record or command that fits fairly well stays first ("what games have I not played in 6 months"); so does a
        // setting named when nothing was asked ("enable debug looging").
        double bestSetting = others.Where(i => i.Key.StartsWith("control|", StringComparison.Ordinal)
            && (i.Key.EndsWith('?') || i.Key.EndsWith("|True", StringComparison.Ordinal) || i.Key.EndsWith("|False", StringComparison.Ordinal)))
            .Select(i => i.Score).DefaultIfEmpty(0).Max();
        double Line(double s) => question ? (bestOwn >= OwnStaysFirst ? Math.Min(0.55 + 0.4 * s, bestOwn - 0.01) : 0.55 + 0.4 * s)
            : bestSetting >= 0.6 ? Math.Min(0.5 + 0.25 * s, bestSetting - 0.01) : 0.5 + 0.25 * s;
        yield return new AskItem
        {
            Key = "helpanswer|" + section.Link, Title = section.Title, Detail = "Help › " + section.TopicTitle,
            Tier = AskTier.Answer, Group = "Help", Glyph = Glyphs.Help, Phrase = string.Empty,
            Score = Line(score),
            Run = () => HelpReply(host, section, also, start),
        };
        // Other topics that fit as well ("what is dlss": Override and Overlays), each a line of its own just below,
        // so none is hidden behind the one quoted. Up to two more.
        int shown = 0;
        foreach (var (tied, tiedScore, tiedStart) in found.Skip(1))
        {
            if (shown == 2 || tiedScore < score - TiedTopics) break;
            if (tied.TopicId == section.TopicId) continue;
            var rest = new[] { section }.Concat(also.Where(a => a.TopicId != tied.TopicId)).Take(2).ToList();
            yield return new AskItem
            {
                Key = "helpanswer|" + tied.Link, Title = tied.Title, Detail = "Help › " + tied.TopicTitle,
                Tier = AskTier.Answer, Group = "Help", Glyph = Glyphs.Help, Phrase = string.Empty,
                Score = Line(tiedScore) - 0.001 * (shown + 1),
                Run = () => HelpReply(host, tied, rest, tiedStart),
            };
            shown++;
        }
    }

    /// <summary>A record or command this sure stays above a Help answer to a question.</summary>
    internal const double OwnStaysFirst = 0.7;

    /// <summary>Help topics this close to the best one also get a line of their own.</summary>
    internal const double TiedTopics = 0.03;

    /// <summary>
    /// The sections for the words, best first: by Help's words, and by meaning when the matching model is loaded. Start is the
    /// sentence the part that fits starts at: the model's nearest passage when it decided, else the passage with most of
    /// the words (0, the section's start, unless a later one has more); always the start for "what is".
    /// </summary>
    internal static List<(AskHelpSection Section, double Score, int Start)> HelpMatches(IAskHost host, string raw,
        Func<string, IReadOnlyList<(string Link, int Start, double Similarity)>>? nearest)
    {
        var scores = new Dictionary<AskHelpSection, (double Score, int? Start)>();
        foreach (var (section, score) in AskHelp.Search(raw, 6))
            scores[section] = (score, null);
        if (nearest != null)
        {
            // The two back each other up, and the model alone is a suggestion: a section both find is surer than either
            // says. When Help's words are sure of a section, one they aren't sure of comes after it; with no sure word
            // answer, one in a topic the words didn't find at all is at most "Help may cover this".
            var topics = scores.Keys.Select(s => s.TopicId).ToHashSet(StringComparer.OrdinalIgnoreCase);
            double sure = scores.Values.Select(v => v.Score).DefaultIfEmpty(0).Max();
            var byLink = host.Help.GroupBy(s => s.Link).ToDictionary(g => g.Key, g => g.First());
            foreach (var (link, start, similarity) in nearest(raw))
            {
                if (!byLink.TryGetValue(link, out var section)) continue;
                double words = scores.GetValueOrDefault(section).Score;
                double score = Math.Max(words, ModelScore(similarity)) + (words >= HelpFloor ? AgreeBonus : 0);
                if (sure >= HelpSure && words < HelpSure) score = Math.Min(score, sure - 0.01);
                else if (sure < HelpSure && !topics.Contains(section.TopicId)) score = Math.Min(score, HelpSure - 0.01);
                scores[section] = (Math.Min(1, Math.Max(words, score)), start);
            }
        }
        // "What is vrr" asks what it is, which a section says first.
        bool what = System.Text.RegularExpressions.Regex.IsMatch(raw.TrimStart(), @"^(what|whats|what's)\s+(is|are|does)\b",
            System.Text.RegularExpressions.RegexOptions.IgnoreCase);
        return scores.OrderByDescending(s => s.Value.Score)
            .Select(s => (s.Key, s.Value.Score, what ? 0 : s.Value.Start ?? AskHelp.StartFor(s.Key, raw))).ToList();
    }

    /// <summary>How much surer a section is when Help's words and the matching model both find it.</summary>
    internal const double AgreeBonus = 0.1;

    /// <summary>
    /// The model's similarity as a Help score: its least at the floor (Help may cover this), 0.55 sure enough to quote, as
    /// measured on the question set in AskHelpTests. Help's own words win a tie: <see cref="HelpMatches"/> adds them first.
    /// </summary>
    internal static double ModelScore(double similarity) =>
        Math.Clamp(HelpFloor + (similarity - AskModelHook.MinHelpSimilarity) / 0.15 * (HelpSure - HelpFloor), 0, 1);

    /// <summary>
    /// A Help answer: its first sentence as the answer, the rest of the part that fits (from sentence <paramref name="start"/>)
    /// under it, Show More on Enter for the whole section here (Read in Help on Enter when there is no more), the setting it
    /// is about, and Read in Help for the Help window.
    /// </summary>
    internal static AskReply HelpReply(IAskHost host, AskHelpSection section, IReadOnlyList<AskHelpSection> also, int start = 0)
    {
        var (title, rest) = FirstSentence(AskHelp.ExcerptFrom(section, start));
        var r = AskReply.FromHelp(WhereIn(section), title.Length > 0 ? title : section.Title);
        if (rest.Length > 0) r.Line(rest);
        ReadInHelp(r, host, section);
        if (SettingFor(host, section) is { } control) AddSetting(r, control);
        // Read on in the chat first (docs/search-standard.md, rule 10); the opened reply's Enter is Read in Help.
        if (AskHelp.HasMore(section, start)) r.EnterInstead = new AskButton("Show More", () => WholeSection(host, section, also, r.Title), Stay: true);
        OfferOthers(r, host, also);
        return r;
    }

    /// <summary>The other Help topics that fit, each a link to its own answer.</summary>
    private static void OfferOthers(AskReply r, IAskHost host, IReadOnlyList<AskHelpSection> also)
    {
        foreach (var other in also) r.AlsoOffer(other.TopicTitle, "Help", () => HelpReply(host, other, []));
    }

    /// <summary>"Input &amp; Display › HAGS": the topic, and the section when it has a heading.</summary>
    private static string WhereIn(AskHelpSection section) => section.Heading.Length > 0 ? $"{section.TopicTitle} › {section.Heading}" : section.TopicTitle;

    /// <summary>The first sentence of a quote, and what follows it.</summary>
    internal static (string First, string After) FirstSentence(string quote)
    {
        quote = quote.Trim();
        for (int i = 0; i < quote.Length - 1; i++)
            if (quote[i] is '.' or '?' or '!' && quote[i + 1] == ' ' && i > 0 && char.IsLetterOrDigit(quote[i - 1]) && !quote[..(i + 1)].EndsWith("e.g.", StringComparison.Ordinal))
                return (quote[..(i + 1)], quote[(i + 2)..].Trim());
        return (quote, string.Empty);
    }

    /// <summary>Enter's action on a Help answer: the section in the Help window. Smart Search stays open.</summary>
    private static void ReadInHelp(AskReply r, IAskHost host, AskHelpSection section) => r.Open(() =>
    {
        host.OpenHelp(section.Link);
        return AskReply.Status("Opened Help at " + section.Title);
    });

    /// <summary>
    /// Show More: the whole topic, as Help shows it, the section that answered first and the rest after it under their
    /// headings, with the setting it is about and the way to the rest of Help.
    /// </summary>
    internal static AskReply WholeSection(IAskHost host, AskHelpSection section, IReadOnlyList<AskHelpSection> also, string? title = null)
    {
        var shown = AskHelp.MoreOf(section);
        var r = AskReply.FromHelp(shown.Count > 1 ? section.TopicTitle : WhereIn(section), title ?? FirstSentence(section.Excerpt).First);
        r.Replaces = true;
        AddHelpText(r, section, headed: false);
        // The title already says the first sentence: the body goes on from it.
        int first = r.Lines.FindIndex(l => l.Items == null && l.Label == null);
        if (first >= 0 && r.Lines[first].Text.StartsWith(r.Title, StringComparison.Ordinal))
        {
            string after = r.Lines[first].Text[r.Title.Length..].Trim();
            if (after.Length > 0) r.Lines[first] = r.Lines[first] with { Text = after };
            else r.Lines.RemoveAt(first);
        }
        ReadInHelp(r, host, section);
        if (SettingFor(host, section) is { } control) AddSetting(r, control);
        OfferOthers(r, host, also);
        return r;
    }

    /// <summary>
    /// Help's words for <paramref name="section"/>, as Help shows them: the section first, then the rest of its topic under their
    /// headings. <paramref name="headed"/>: the first part is headed too (under a setting's card, where the title isn't Help's).
    /// </summary>
    private static void AddHelpText(AskReply r, AskHelpSection section, bool headed)
    {
        var shown = AskHelp.MoreOf(section);
        foreach (var part in shown)
        {
            // A heading on its own (an empty list under it), as a reply's list headings are drawn.
            // The topic's opening has no heading of its own: after the answer, it goes under the topic's name.
            string heading = part.Heading.Length > 0 ? part.Heading : ReferenceEquals(part, shown[0]) && !headed ? string.Empty : part.TopicTitle;
            // Drawn as the Help window draws them (Views/HelpBlocks): headings, bold, and bullets that wrap under their text.
            if ((shown.Count > 1 || headed) && heading.Length > 0)
                r.Lines.Add(new AskLine(heading, Help: new HelpBlock(HelpBlockKind.Heading, heading)));
            foreach (var block in AskHelp.HelpBlocksOf(part))
            {
                string text = AskHelp.Plain(block.Text);
                r.Lines.Add(new AskLine(block.Kind == HelpBlockKind.Bullet ? "•  " + text : text, Help: block));
            }
        }
    }

    /// <summary>
    /// Every reply that leads to Help (docs/search-standard.md, rule 10): Show More opens Help's words out here, in the reply's
    /// place, and the opened reply has Read in Help where Show More was, for the Help window. The chat first, the window after.
    /// Nothing when Help has no such page: a button that opens nothing isn't offered.
    /// </summary>
    internal static void ShowMore(AskReply r, IAskHost host, string topicId, AskHelpSection? section = null)
    {
        section ??= host.Help.FirstOrDefault(s => s.TopicId.Equals(topicId, StringComparison.OrdinalIgnoreCase));
        if (section == null) return;
        r.Button("Show More", () =>
        {
            var opened = r.OpenedOut();
            int at = opened.Buttons.FindIndex(b => b.Label == "Show More");
            var read = new AskButton("Read in Help", () =>
            {
                host.OpenHelp(section.Link);
                return AskReply.Status("Opened Help at " + section.Title);
            }, Link: true);
            if (at >= 0) opened.Buttons[at] = read;
            else opened.Buttons.Add(read);
            AddHelpText(opened, section, headed: true);
            return opened;
        }, stay: true);
    }

    /// <summary>A Help topic named ("help hdr"): its opening, answered here like a question, Read in Help on Enter.</summary>
    internal static AskReply TopicReply(IAskHost host, string topicId, Action open)
    {
        var first = host.Help.FirstOrDefault(s => s.TopicId.Equals(topicId, StringComparison.OrdinalIgnoreCase));
        if (first == null) { open(); return AskReply.Status("Opened Help").Also(r => r.ClosePanel = true); }
        return HelpReply(host, first, []);
    }

    /// <summary>A section's name on its own: "Choosing one (Themes)", its topic's title for a topic's opening.</summary>
    private static string Name(AskHelpSection s) => s.Heading.Length > 0 ? $"{s.Heading} ({s.TopicTitle})" : s.TopicTitle;

    /// <summary>
    /// The setting a section is about: a System tweak's own topic, or one of a card's settings whose label the heading
    /// names. None when it isn't clear which.
    /// </summary>
    internal static AskControl? SettingFor(IAskHost host, AskHelpSection section)
    {
        var about = host.Controls.Where(c => c.HelpTopic.Equals(section.TopicId, StringComparison.OrdinalIgnoreCase)).ToList();
        if (about.Count == 1 && section.TopicId.StartsWith("tweaks/", StringComparison.OrdinalIgnoreCase)) return about[0];
        if (about.Count == 0) return null;
        // The heading and the topic's title: "Choosing one" in "Themes" is about the Theme setting.
        static IEnumerable<string> WordsOf(string text) =>
            AskText.Clean(text).Split(' ', StringSplitOptions.RemoveEmptyEntries).Where(w => !AskText.IsStop(w)).Select(AskHelp.Stem);
        var heading = WordsOf(section.Heading + " " + section.TopicTitle).ToHashSet();
        var fits = about.Select(c =>
        {
            var label = WordsOf(c.Label).ToList();
            return (Control: c, Share: label.Count == 0 ? 0 : label.Count(heading.Contains) / (double)label.Count);
        }).Where(f => f.Share >= 0.6).OrderByDescending(f => f.Share).ToList();
        return fits.Count == 1 || (fits.Count > 1 && fits[0].Share > fits[1].Share) ? fits[0].Control : null;
    }

    /// <summary>How the setting is now, said in the answer, and Show Setting to go to it.</summary>
    private static void AddSetting(AskReply r, AskControl c)
    {
        if (c.Kind == AskControlKind.Toggle && c.IsOn != null)
        {
            bool on = c.IsOn();
            // An exemption is only the games': power throttling itself isn't off, so the switch is named as its page has it.
            bool turned = c.Inverted && c.Label.StartsWith("Disable ", StringComparison.OrdinalIgnoreCase);
            r.Line($"On this PC, {(turned ? Subject(c) : c.Label)} is {OnOff(turned ? !on : on)}.");
        }
        else if (c.Kind == AskControlKind.Choice && c.Current != null)
            r.Line($"On this PC, {c.Label} is set to {c.Current() ?? "nothing"}.");
        else
            r.Line($"It's in {c.Page} › {c.Card}.");
        r.Button("Show Setting", () => { c.Show?.Invoke(); return null; });
    }
}
