using System;
using System.Collections.Generic;
using System.Linq;

using TrayTrigger.Views;

namespace TrayTrigger.Services.Ask;

internal enum AskNeed { None, Optional, Required }

/// <summary>
/// One thing Ask can do or answer. It is found by its words in any order (any one of <see cref="Words"/> is
/// enough to consider it; <see cref="Also"/> words only help), plus the slots it takes: a game, a tool, on or
/// off, one of its values, a period. <see cref="Build"/> turns what was read into result lines.
/// </summary>
internal sealed class AskCommand
{
    public required string Id { get; init; }
    public required string[] Words { get; init; }
    public string[] Also { get; init; } = [];
    public AskNeed Game { get; init; }
    public AskNeed Tool { get; init; }
    public bool Period { get; init; }
    public bool OnOff { get; init; }
    /// <summary>Folded words this command takes as its value ("optimized", "aggressive").</summary>
    public string[] Values { get; init; } = [];
    /// <summary>How many of <see cref="Words"/> must be typed (2 for "close game" style pairs).</summary>
    public int MinHits { get; init; } = 1;
    /// <summary>Takes a number ("text size 115").</summary>
    public bool Number { get; init; }
    public required Func<AskParse, IEnumerable<AskItem>> Build { get; init; }
    /// <summary>Lower ranks first among equal scores; problems and answers sit just under exact commands.</summary>
    public double Bias { get; init; }
    public override string ToString() => Id;
}

/// <summary>What one command read from the typed words.</summary>
internal sealed class AskParse
{
    public required IAskHost Host { get; init; }
    public required AskContext Context { get; init; }
    public required AskCommand Command { get; init; }
    public required string Text { get; init; }
    public required IReadOnlyList<string> Words { get; init; }
    public bool Question { get; init; }
    /// <summary>The words ask rather than tell ("is hags on", "should I…"), or say not to: an on or off describes, nothing is set.</summary>
    public bool Asking { get; set; }
    public bool Partial { get; init; }
    public bool? On { get; set; }
    public string? Value { get; set; }
    public int? Number { get; set; }
    public AskPeriod? Period { get; set; }
    /// <summary>The games the words named (more than one only for a tie), or the context's game.</summary>
    public List<AskGame> Games { get; set; } = [];
    /// <summary>True when <see cref="Games"/> came from context ("this game", "it", or nothing named).</summary>
    public bool GameFromContext { get; set; }
    public List<AskTool> Tools { get; set; } = [];
    /// <summary>Words no slot or keyword explained.</summary>
    public List<string> Leftover { get; set; } = [];
    public int Hits { get; set; }
    public double Score { get; set; }

    public AskGame? Game => Games.Count == 1 ? Games[0] : null;
    public AskTool? Tool => Tools.Count == 1 ? Tools[0] : null;
}

/// <summary>
/// Smart Search's matcher. No model, no network: the typed words are folded (<see cref="AskText"/>), every
/// command (<see cref="AskCatalogue"/>) reads its slots from them, and each gets a score for how much of what
/// was typed it explains. Search everything's own results stay in the list, so a game's name still finds it
/// first. Learned wording and the matching model only point at a phrase this matcher already
/// understands - they can never invent an action.
/// </summary>
internal sealed class AskEngine
{
    /// <summary>A line scoring under this is not offered.</summary>
    internal const double Floor = 0.5;
    /// <summary>A command explaining this much of the words goes above the search results.</summary>
    internal const double Confident = 0.8;
    internal const int MaxAskLines = 7;

    private readonly IAskHost _host;
    private readonly IEnumerable<AskCommand>? _given;
    private List<AskCommand> _commands;

    public AskContext Context { get; } = new();
    /// <summary>Set while matching: a command wanted "this game" and there was none.</summary>
    private bool _askedForThisGame;
    /// <summary>What can be undone, newest last.</summary>
    public List<(string Text, Action Undo)> UndoStack { get; } = [];

    /// <param name="nearest">The matching model: phrases nearest in meaning to the text.</param>
    public AskEngine(IAskHost host, IEnumerable<AskCommand>? commands = null, Func<string, IReadOnlyList<(string Phrase, double Similarity)>>? nearest = null)
    {
        _host = host;
        _given = commands;
        _commands = (commands ?? AskCatalogue.All(host, this)).ToList();
        Nearest = nearest;
    }

    /// <summary>
    /// Builds the commands again from what the host lists now: the settings a page shows once it is laid out,
    /// tools added, Tools switched on or off. Context, undo and learning are kept.
    /// </summary>
    public void Reload()
    {
        _commands = (_given ?? AskCatalogue.All(_host, this)).ToList();
        _commandWords = null;
        _knownWords = null;
    }

    /// <summary>The matching model's nearest phrases, while it is loaded; null otherwise.</summary>
    public Func<string, IReadOnlyList<(string Phrase, double Similarity)>>? Nearest { get; set; }

    /// <summary>The matching model's nearest Help sections for the words as typed (their links), while it is loaded.</summary>
    public Func<string, IReadOnlyList<(string Link, int Start, double Similarity)>>? NearestHelp { get; set; }

    /// <summary>The matching model's games whose description fits the words ("a scary co-op game"), while it is loaded.</summary>
    public Func<string, IReadOnlyList<(string GameId, double Similarity)>>? NearestGames { get; set; }

    /// <summary>The matching model's Activity entries that fit the words ("when did my sound settings change"), while it is loaded.</summary>
    public Func<string, IReadOnlyList<(string EntryId, double Similarity)>>? NearestActivity { get; set; }

    /// <summary>The matching model's taught wordings that mean the same as the words, with what each was taught, while it is loaded.</summary>
    public Func<string, IReadOnlyList<(string Phrase, double Similarity)>>? NearestLearned { get; set; }


    internal IReadOnlyList<AskCommand> Commands => _commands;

    /// <summary>Every result line for the text, in the order shown. The first is what Enter runs.</summary>
    public List<AskItem> Ask(string? text, bool includeFind = true)
    {
        text ??= string.Empty;
        string raw = Said(text);
        var items = new List<AskItem>();
        string cleaned = AskText.Clean(raw);
        if (cleaned.Length == 0) return items;
        bool asks = Asks(raw, cleaned);

        _askedForThisGame = false;
        var ask = Match(raw, cleaned).ToList();
        // Match lists lines in command order: how well the words were understood is the best line's score.
        double Best() => ask.Count == 0 ? 0 : ask.Max(i => i.Score);

        // "hdr on for this game" with no game picked, selected or running: say so rather than guess.
        // With nothing but the command ("play it"), that is the question whatever else has the word in its name.
        bool onlyIt = _askedForThisGame && cleaned.Split(' ').Length == 2;
        if (_askedForThisGame && (onlyIt || Best() < Confident))
            ask.Insert(0, new AskItem
            {
                Key = "thisgame?", Title = "Which game? None is picked", Detail = "Name it, or pick it in the Library first",
                Tier = AskTier.Answer, Group = "Answers", Score = onlyIt ? 1.05 : Confident, Glyph = Glyphs.Game,
                Run = () => AskReply.Smart("Which game do you mean?")
                    .Line("No game is picked in the Showcase, selected in the Library or running, so “this game” has nothing to mean. Type the game's name instead, as in “hdr on for rdr2”."),
            });

        // Learned wording: the user picked a line for exactly these words. A line that runs straight away needs two
        // picks to run on Enter; after one it comes first, offered.
        var learned = Learned(cleaned) ?? Learned(AskText.Clean(text));
        List<AskItem> taught = learned == null ? [] : Rebuild(learned, 1.0);
        if (taught.Count > 0)
            ask.InsertRange(0, taught.Select(i => learned!.Picks < 2 && i.Tier == AskTier.Do ? i.Guessed(picked: true) : i));

        // A taught wording with another game in it: the taught line, for this game, offered.
        else if (Best() < Confident && TaughtForAnotherGame(cleaned) is { } forGame)
            foreach (var item in Rebuild(new AskLearned(forGame, string.Empty), 0.78).Take(1))
                ask.Add(item.Guessed(from: "like words you taught Smart Search"));

        // "a and b": two commands, when each half is understood and the best line leaves words unread: "hdr on for doom and
        // play it" is understood well enough as its first half alone (Ori and the Blind Forest stays one game).
        if ((Best() < Confident || ask.MaxBy(i => i.Score)!.Unread.Count > 0) && ChainOf(text) is { } chain) ask.Insert(0, chain);

        // A question written ahead of time for one of Ask's own wordings ("how much did i game this week" for "stats this
        // week"): asked as that wording. An answer or a page comes as it is; a change is only offered, as the model's are.
        if (Best() < Confident && QuestionLine(cleaned) is { } fits) ask.Add(fits);

        // Words that mean the same as a wording the user taught ("launch rdr2" after picking a line for "fire up rdr2"):
        // the taught line, offered; it runs only once picked for these words too.
        if (Best() < Confident && NearestLearned != null && taught.Count == 0)
            foreach (var (phrase, similarity) in NearestLearned(cleaned))
                foreach (var item in Rebuild(new AskLearned(phrase, string.Empty), 0.7 + 0.05 * Math.Min(1, similarity)).Take(1))
                    ask.Add(item.Guessed(from: "close to words you taught Smart Search"));

        // "hide doom" with no Doom in the Library: said, and no other game offered as a fit for it.
        string? unknown = ask.Any(i => i.Score >= Confident && i.Unread.Count == 0) ? null : UnknownGame(raw, cleaned);
        if (unknown != null) ask.Insert(0, AskCatalogue.NoSuchGame(_host, unknown));

        // Games that fit a description, and Activity that fits a question, by meaning.
        var conditions = AskCatalogue.LibraryFilters(_host, raw);
        bool conditionsOnly = conditions.Count > 0 && !AskCatalogue.DescribesBeyondFilters(raw, conditions);
        // The conditions alone ("epic games i haven't played", "games in my couch collection"): every game they allow, read
        // from the library itself, so it never waits on the matching model.
        if (conditionsOnly && AskCatalogue.GamesMeeting(_host, raw, conditions) is { } meetingLine) ask.Add(meetingLine);
        else if (unknown == null && (Best() < Confident || conditions.Count > 0))
        {
            if (NearestGames?.Invoke(raw) is { Count: > 0 } games && AskCatalogue.GamesThatFit(_host, raw, games) is { } gamesLine) ask.Add(gamesLine);
            // A condition no game in the library meets ("games ok for kids" with none rated E): said, not left blank.
            else if (NearestGames != null && AskCatalogue.NoGamesMeet(_host, raw, conditions) is { } noneLine) ask.Add(noneLine);
        }
        if (Best() < Confident && NearestActivity?.Invoke(raw) is { Count: > 0 } entries
            && AskCatalogue.ActivityThatFits(_host, raw, entries) is { } activityLine) ask.Add(activityLine);

        // Nothing understood: the matching model's nearest phrases, offered as "Did you mean".
        if (Best() < 0.7 && Nearest is { } nearest)
        {
            int offered = 0;
            foreach (var (phrase, similarity) in nearest(cleaned).Take(3))
                foreach (var item in Rebuild(new AskLearned(phrase, string.Empty), 0.6 + 0.1 * similarity).Take(1))
                {
                    ask.Add(item.Guessed());
                    offered++;
                }
            // How often it helps, for the log; never the words typed.
            if (offered > 0) TrayTrigger.Services.LoggingService.Verbose("Ask", $"The matching model offered {offered} line(s).");
        }

        // A question Help answers ("what is hags"), in Help's own words; or Help when nothing else fits.
        ask.AddRange(AskCatalogue.HelpItems(_host, raw, ask.ToList(), NearestHelp));

        HoldBack(ask, asks, cleaned, raw);
        Rank(ask, asks, AskCatalogue.IsHelpQuestion(raw));
        var find = includeFind ? _host.Find(raw) : [];
        var askLines = ask.Where(i => i.Score >= Floor).GroupBy(i => i.Key).Select(g => g.First()).Take(MaxAskLines).ToList();
        // The window's search finds pages by any piece of text ("tt" is in "settings"), so a card it finds comes after
        // what Ask fairly well understood; a game or tool it names (matched on the name) comes first unless Ask is sure, and
        // so does anything it finds when Ask has only a guess ("Help may cover this" for "get in touch").
        bool findNames = find.Count > 0 && find[0].Group is "Games" or "Tools";
        bool askGuess = askLines.Count > 0 && askLines[0].Key.StartsWith("helpmaybe|", StringComparison.Ordinal);
        bool askFair = askLines.Count > 0 && askLines[0].Score >= AskOverSearch && !askGuess;
        // A card found only by a word in its text, not its name ("keep" in "do you keep game mode on" finding Launcher
        // Integrations), is a weaker find than a line Ask understood, even as a "Did you mean".
        bool findByText = find.Count > 0 && !findNames && !askGuess && !AskCatalogue.KeyWords(find[0].Title).Any(AskText.Fold(cleaned).Contains);
        bool askFirst = askLines.Count > 0 && (ask[0].Score >= Confident || (!findNames && (askFair || find.Count == 0 || findByText)))
            && !(find.Count > 0 && find[0].Group == "Games" && IsJustAName(cleaned))
            // A tool's whole name ("discord") is the tool, before a problem that mentions it.
            && !(find.Count > 0 && find[0].Group == "Tools" && AskText.Clean(find[0].Title) == cleaned);
        if (askFirst) { items.AddRange(askLines); items.AddRange(find); }
        else { items.AddRange(find); items.AddRange(askLines); }
        return items;
    }

    /// <summary>
    /// A line that would change something on one Enter is offered instead (under "Did you mean", with a yes to give) unless
    /// the words clearly tell TrayTrigger to do that and nothing else: when they ask, when they only half fit it, and when
    /// they have a second thing to do that it leaves out. "and doom?" is a command by its nature.
    /// </summary>
    private void HoldBack(List<AskItem> items, bool asks, string cleaned, string text)
    {
        bool? joined = null;
        for (int i = 0; i < items.Count; i++)
        {
            var item = items[i];
            if (item.Tier != AskTier.Do || item.FollowUp || item.ChangesNothing) continue;
            string? why = asks ? AskItemExtensions.Asked
                : item.Score < Confident ? "close to what you typed"
                : item.Unread.Count > 0 && ((joined ??= Joined(cleaned, text)) || item.Unread.Any(AskCatalogue.ActionWords.Contains)) ? AskItemExtensions.Part
                : null;
            if (why != null) items[i] = item.Guessed(from: why);
        }
    }

    /// <summary>Whether the words join two things: a comma, "and" or "then" outside a game's name.</summary>
    private bool Joined(string cleaned, string text)
    {
        if (text.Contains(',')) return true;
        var typed = cleaned.Split(' ');
        var own = NameWordsIn(typed, partial: true);
        return typed.Where((w, i) => own[i] == 0 && w is "and" or "then").Any();
    }

    /// <summary>What was typed, said plainly (<see cref="AskText.Plain"/>); a game's name that starts like politeness or a "don't" stays as it is ("Don't Open the Doors").</summary>
    private string Said(string text)
    {
        string plain = AskText.Plain(text);
        return plain != text && StartsWithName(AskText.Clean(text)) ? text : plain;
    }

    /// <summary>Whether the words ask (<see cref="AskText.Asks"/>): not when a game's own name starts them ("What Remains of Edith Finch").</summary>
    private bool Asks(string raw, string cleaned) => AskText.EndsWithQuestion(raw) || (AskText.Asks(raw) && !StartsWithName(cleaned));

    private bool StartsWithName(string cleaned)
    {
        var tokens = AskText.FoldWithSource(cleaned);
        return tokens.Count > 0 && NameWordsIn(tokens.Select(t => t.Source).ToList(), partial: true)[0] > 0;
    }

    /// <summary>How sure Ask must be for its lines to come before what the window's search finds on the pages.</summary>
    internal const double AskOverSearch = 0.7;

    /// <summary>Scores this close are a tie: the gap says nothing about which was meant, so a fixed order decides.</summary>
    internal const double TieGap = 0.03;

    /// <summary>
    /// Best first. Lines within <see cref="TieGap"/> of each other are put in a fixed order rather than left to chance:
    /// asked ("is…", "should I…", "?"), what only answers before what opens a page, before a change; then a command,
    /// setting or answer before a problem, before Help, before a "Did you mean"; then the line picked more often. A
    /// question Help answers (what, how, why...) puts a setting's state or a page after Help, on a tie (a wider
    /// 0.05 window measured the same): "what is hdr" is Help's answer before the Enable HDR setting. Use counts nudge lines
    /// picked often by 0.04 at most. Otherwise the order they were found in (a stable sort).
    /// </summary>
    private void Rank(List<AskItem> items, bool asking = false, bool helpQuestion = false)
    {
        var uses = _host.Settings.AskUseCounts;
        foreach (var item in items)
            if (uses.TryGetValue(item.Key, out int n)) item.Score += Math.Min(0.04, 0.01 * n);
        var sorted = items.OrderByDescending(i => i.Score).ToList();
        (int, int, int) Order(AskItem i) => (
            asking ? i.Tier switch { AskTier.Answer => 0, AskTier.Do or AskTier.Confirm => 2, _ => 1 } : 0,
            // Asked what something is: Help's answer before a setting's state or a page, never before a record or a command.
            helpQuestion && (i.Key.StartsWith("control|", StringComparison.Ordinal) || i.Key.StartsWith("place|", StringComparison.Ordinal)) ? 3
                // A problem, even offered as "Did you mean", comes before Help on a tie: words that describe something going
                // wrong ("clicking play and nothing happens") want what TrayTrigger can check, not a section about a menu.
                : i.Key.StartsWith("problem.", StringComparison.Ordinal) ? 1
                : i.Group switch { "Problems" => 1, "Help" => 2, "Did you mean" => 4, _ => 0 },
            -uses.GetValueOrDefault(i.Key));
        for (int i = 1; i < sorted.Count; i++)
            for (int j = i; j > 0 && sorted[j - 1].Score - sorted[j].Score < TieGap && Order(sorted[j]).CompareTo(Order(sorted[j - 1])) < 0; j--)
                (sorted[j - 1], sorted[j]) = (sorted[j], sorted[j - 1]);
        items.Clear();
        items.AddRange(sorted);
    }

    /// <summary>The text names a game or tool and nothing else, so Search's game line stays first.</summary>
    private bool IsJustAName(string cleaned)
    {
        // A name with a word in it that a command has too ("last epoch", "star wars") is still just the name.
        var tokens = AskText.FoldWithSource(cleaned);
        var own = NameWordsIn(tokens.Select(t => t.Source).ToList(), partial: true);
        if (own.Any(o => o > 0) && tokens.Where((t, i) => own[i] == 0).All(t => AskText.IsStop(t.Word))) return true;
        var words = tokens.Select(t => t.Word).Where(w => !AskText.IsStop(w)).ToList();
        if (words.Count == 0) return false;
        var names = AskNames.Match(cleaned.Split(' '), _host.Games.Select(g => g.Named), partial: true);
        return names.Count > 0 && names[0].Score >= AskNames.AllWords && !_commands.Any(c => c.Words.Intersect(words).Any() && c.Game == AskNeed.None);
    }

    /// <summary>
    /// The name a game command was given that no game or tool has ("doom" in "hide doom", "dlss off for doom", "doom won't
    /// start"), as typed; null when there is none. The name is the one run of words the command leaves unread, where a name
    /// goes in it (<see cref="NameGoesThere"/>), with a word in it that TrayTrigger has no use for: not a command's, a
    /// setting's, a genre's, nor a plain word Help uses.
    /// </summary>
    private string? UnknownGame(string raw, string cleaned)
    {
        bool partial = !raw.EndsWith(' ') && !AskText.EndsWithQuestion(raw);
        var tokens = AskText.FoldWithSource(cleaned);
        if (tokens.Count is < 2 or > 9) return null;
        if (NameWordsIn(tokens.Select(t => t.Source).ToList(), partial).Any(o => o > 0)) return null;
        // "play something scary", "hide a game": a description, or no name at all.
        if (tokens.Any(t => t.Source is "a" or "an" or "something" or "anything" or "some" or "any" or "games")) return null;

        string? best = null;
        int bestRead = 0;
        foreach (var command in _commands.Where(c => c.Game != AskNeed.None))
        {
            var read = tokens.Select(t => command.Words.Contains(t.Word) || command.Also.Contains(t.Word) || command.Values.Contains(t.Word)
                || (command.OnOff && t.Word is "on" or "off")).ToList();
            if (tokens.Count(t => command.Words.Contains(t.Word)) < command.MinHits) continue;
            if (command.Period && AskDates.Find(tokens.Select(t => t.Word).ToList(), _host.NowLocal) is { } period)
                foreach (int i in period.Used) read[i] = true;
            bool Rest(int i) => !read[i] && !AskText.IsStop(tokens[i].Word);
            int from = Enumerable.Range(0, tokens.Count).FirstOrDefault(Rest, -1);
            if (from < 0) continue;
            int to = Enumerable.Range(0, tokens.Count).Last(Rest);
            if (!NameGoesThere(command, tokens, from, to)) continue;
            // One run of at most four words, with nothing the command read inside it.
            if (to - from > 3 || Enumerable.Range(from, to - from + 1).Any(i => read[i])) continue;
            var unknown = Enumerable.Range(from, to - from + 1).Where(i => !AskText.IsStop(tokens[i].Word))
                .Select(i => IsUnknownWord(tokens[i].Word, tokens[i].Source, partial && i == tokens.Count - 1)).ToList();
            // In a question every word of it: "how long does shader caching take" is about shaders.
            bool question = !command.Id.StartsWith("game.", StringComparison.Ordinal) && command.Id is not ("repeat" or "problem.wontstart");
            if (question ? !unknown.All(u => u) : !unknown.Any(u => u)) continue;
            var name = tokens.Skip(from).Take(to - from + 1).Select(t => t.Source).ToList();
            if (AskNames.Match(name, _host.Games.Select(g => g.Named), partial).Count > 0 || AskNames.Match(name, _host.Tools.Select(t => t.Named), partial).Count > 0) return null;
            int count = read.Count(r => r);
            if (count <= bestRead) continue;
            (best, bestRead) = (string.Join(' ', name), count);
        }
        return best;
    }

    /// <summary>
    /// Where a game's name goes: after what is done to it ("hide doom"), after "for" or an on or off ("profile aggressive for
    /// doom", "dlss off doom"), after the question's verb ("have i played doom", "is doom from"), or before "won't start".
    /// Anywhere else ("the mouse is jumping", "how long until christmas") the unread words are no name.
    /// </summary>
    private static bool NameGoesThere(AskCommand command, IReadOnlyList<(string Word, string Source)> tokens, int from, int to)
    {
        if (Enumerable.Range(from, to - from + 1).Any(i => tokens[i].Source is "while" or "until" or "but" or "because" or "when" or "if" or "after" or "before" or "and")) return false;
        if (command.Id == "problem.wontstart") return from == 0 && tokens.Skip(to + 1).Any(t => t.Word == "wontstart");
        if (from == 0 || command.Id.StartsWith("problem.", StringComparison.Ordinal)) return false;
        bool last = tokens.Skip(to + 1).All(t => AskText.IsStop(t.Word));
        string before = tokens[from - 1].Source;
        bool onAGame = command.Game == AskNeed.Required || command.Id.StartsWith("game.", StringComparison.Ordinal);
        // "play without changes doom": straight after the command's own phrase, too.
        if (onAGame && last && (tokens[from - 1] is var said && said.Source.Contains(' ') && command.Words.Contains(said.Word)
            || AskCatalogue.ActionWords.Contains(tokens[0].Word) || command.Id == "repeat" || before == "for" || tokens[from - 1].Word is "on" or "off")) return true;
        return (command.Id.StartsWith("stats", StringComparison.Ordinal) || command.Id.StartsWith("facts", StringComparison.Ordinal) || command.Id == "library.store")
            && before is "played" or "play" or "for" or "is" or "does" or "did";
    }

    /// <summary>A word TrayTrigger has no use for, so it can be a name. One still being typed is given the benefit of the doubt.</summary>
    private bool IsUnknownWord(string word, string source, bool typing)
    {
        if (source.Length < 3 || source.Any(char.IsDigit) && source.All(c => char.IsDigit(c) || c == '%') || AskText.IsStop(source) || AskText.IsOwnWord(source)) return false;
        var known = _knownWords ??= KnownWords();
        return !known.Contains(word) && !known.Contains(source) && !known.Contains(source.TrimEnd('s')) && !(typing && known.Any(k => k.StartsWith(source, StringComparison.Ordinal)));
    }

    private HashSet<string>? _knownWords;

    /// <summary>What TrayTrigger's own words are: its commands', its settings' and pages', the library's genres, and Help's plain
    /// words. A name in Help ("Doom") is nearly always written with a capital, so a word counts from its second page on.</summary>
    private HashSet<string> KnownWords()
    {
        var known = _commands.SelectMany(c => c.Words.Concat(c.Also).Concat(c.Values)).ToHashSet(StringComparer.Ordinal);
        foreach (var game in _host.Games)
            foreach (string genre in AskCatalogue.GenresOf(_host, game)) known.UnionWith(AskText.Clean(genre).Split(' '));
        var pages = new Dictionary<string, HashSet<string>>(StringComparer.Ordinal);
        foreach (var section in _host.Help.Where(s => s.TopicId is not ("general/smart-search" or "library/copy_settings")))
            foreach (System.Text.RegularExpressions.Match m in System.Text.RegularExpressions.Regex.Matches(section.Text, @"(?<![\p{L}\p{N}'’])\p{Ll}[\p{Ll}'’]+"))
            {
                string word = m.Value.Replace('’', '\'');
                if (!pages.TryGetValue(word, out var on)) pages[word] = on = new HashSet<string>(StringComparer.Ordinal);
                on.Add(section.TopicId);
            }
        known.UnionWith(pages.Where(p => p.Value.Count > 1).Select(p => p.Key));
        return known;
    }

    /// <summary>All commands' lines for the words, unsorted.</summary>
    internal IEnumerable<AskItem> Match(string raw, string cleaned)
    {
        bool partial = !raw.EndsWith(' ') && !AskText.EndsWithQuestion(raw);
        bool question = AskText.EndsWithQuestion(raw), asking = Asks(raw, cleaned);
        var tokens = AskText.FoldWithSource(cleaned);
        var typed = tokens.Select(t => t.Source).ToList();
        // A game's own words are the name's, whatever a command would read them as: blank here, they are read from typed.
        var own = NameWordsIn(typed, partial);
        var folded = tokens.Select((t, i) => own[i] > 0 ? string.Empty : t.Word).ToList();
        var cache = new Dictionary<string, List<AskNameMatch>>(StringComparer.Ordinal);
        var results = new List<AskItem>();
        foreach (var command in _commands)
        {
            var parse = Read(command, raw, folded, typed, partial, question, asking, cache);
            if (parse == null) continue;
            IEnumerable<AskItem> built;
            try { built = command.Build(parse).ToList(); }
            catch (Exception ex)
            {
                LoggingService.Swallowed("Ask", ex, $"building '{command.Id}'");
                continue;
            }
            foreach (var item in built)
            {
                if (item.Score == 0) item.Score = parse.Score;
                item.Unread = parse.Leftover;
                // Asked, or told not to: what would change something is offered, never done.
                results.Add(parse.Asking && item is { Tier: AskTier.Do, FollowUp: false, ChangesNothing: false } ? item.Guessed(from: AskItemExtensions.Asked) : item);
            }
        }
        return results;
    }

    /// <summary>What one command reads from the words, or null when it doesn't apply.</summary>
    private AskParse? Read(AskCommand command, string raw, List<string> folded, List<string> typed, bool partial, bool question, bool asking, Dictionary<string, List<AskNameMatch>> cache)
    {
        int n = folded.Count;
        var used = new bool[n];
        int hits = 0;
        for (int i = 0; i < n; i++)
        {
            string w = folded[i];
            bool typing = partial && i == n - 1;
            if (Hit(command.Words, w, typing)) { used[i] = true; hits++; }
            else if (Hit(command.Also, w, typing)) used[i] = true;
        }
        if (hits < command.MinHits) return null;

        var parse = new AskParse
        {
            Host = _host, Context = Context, Command = command, Text = raw, Words = folded, Question = question, Asking = asking, Partial = partial, Hits = hits,
        };

        // "Enable Auto HDR off": a setting named with its Enable, then the state wanted last. The last word decides.
        int stateAt = -1;
        if (command.OnOff && n > 2 && folded[^1] is "on" or "off" && !used[n - 1]
            && raw.TrimStart().Split(' ', 2)[0].ToLowerInvariant() is "enable" or "disable")
            stateAt = n - 1;
        for (int i = 0; i < n; i++)
        {
            if (used[i]) continue;
            string w = folded[i];
            if (stateAt >= 0 && i == 0 && w is "on" or "off") { used[i] = true; continue; }
            // "turn on Disable Mouse Acceleration": the state first, then the setting's own Disable.
            if (command.OnOff && stateAt < 0 && i == 1 && n > 2 && folded[0] is "on" or "off" && typed[1] is "enable" or "disable") { used[i] = true; continue; }
            if (command.OnOff && parse.On == null && w is "on" or "off" && (stateAt < 0 || i == stateAt))
            {
                // Asked ("is hags on"), the word is understood but sets nothing: the line says how it is.
                if (!asking) parse.On = w == "on";
                used[i] = true;
            }
            else if (command.Values.Length > 0 && parse.Value == null && ValueOf(command.Values, w, partial && i == n - 1) is { } value)
            {
                parse.Value = value; used[i] = true;
            }
            else if (command.Number && parse.Number == null && int.TryParse(w.TrimEnd('%'), out int number))
            {
                parse.Number = number; used[i] = true;
            }
        }

        if (command.Period && AskDates.Find(folded, _host.NowLocal) is { } period)
        {
            parse.Period = period.Period;
            foreach (int i in period.Used) used[i] = true;
        }

        // "this game", "it", "that": the game in context.
        bool contextWord = false, plainContext = false;
        if (command.Game != AskNeed.None)
        {
            for (int i = 0; i < n; i++)
            {
                if (used[i]) continue;
                if (folded[i] is "it" or "this" or "that" or "current" or "here")
                {
                    contextWord = true; used[i] = true;
                    plainContext |= folded[i] is "this" or "current" or "here";
                    if (i + 1 < n && folded[i + 1] == "game") used[i + 1] = true;
                }
            }
        }

        if (command.Game != AskNeed.None)
            ReadName(folded, typed, used, partial, cache, "g", _host.Games.Select(g => g.Named), ids =>
                parse.Games = ids.Select(id => _host.Games.First(g => g.Named.Id == id)).ToList());
        if (command.Tool != AskNeed.None && parse.Games.Count == 0)
            ReadName(folded, typed, used, partial, cache, "t", _host.Tools.Select(t => t.Named), ids =>
                parse.Tools = ids.Select(id => _host.Tools.First(t => t.Named.Id == id)).ToList());

        if (command.Game != AskNeed.None && parse.Games.Count == 0 && (contextWord || command.Game == AskNeed.Required))
        {
            var context = Context.GameNow(_host, contextWord);
            if (context != null) { parse.Games = [context]; parse.GameFromContext = true; }
        }
        if (command.Game == AskNeed.Required && parse.Games.Count == 0)
        {
            // "it" and "that" are often about something else ("i'm tired of it", "a launcher that lists my games"): they
            // ask which game only when nothing else is left unread, as in "hdr on for it".
            if (contextWord && hits > 0 && (plainContext || Enumerable.Range(0, n).All(i => used[i] || AskText.IsStop(folded[i]))))
                _askedForThisGame = true;
            return null;
        }
        if (command.Tool == AskNeed.Required && parse.Tools.Count == 0) return null;

        int content = 0, explained = 0;
        for (int i = 0; i < n; i++)
        {
            string w = folded[i].Length > 0 ? folded[i] : typed[i];
            if (AskText.IsStop(w) && !used[i]) continue;
            content++;
            if (used[i]) explained++;
            else parse.Leftover.Add(w);
        }
        if (content == 0) return null;
        // "do not", "isn't", or an "off" the command has no use for: what follows is said not to be so, so nothing is set by it.
        if (parse.Leftover.Any(AskText.Negates) || (!command.OnOff && parse.Leftover.Contains("off")))
        {
            parse.Asking = true;
            parse.On = null;
            parse.Value = null;
        }
        double share = (double)explained / content;
        double cover = Math.Min(1.0, hits / (double)Math.Max(1, Math.Min(command.MinHits + 1, command.Words.Length)));
        parse.Score = 0.78 * share + 0.22 * cover + command.Bias;
        return parse;
    }

    /// <summary>
    /// The words that are a game's own name, each with the number of the name it is in (0: none): in order from the name's
    /// start, two or more that mean something, or the whole of a name of two words or more. No command reads them as
    /// anything else, so "star wars" isn't a favorite, "max payne 3" no Aggressive profile, "how long devil may cry 5" has no
    /// month in it and "sun haven" no Sunday. A word on its own ("doom", "control") is left to each command.
    /// </summary>
    private int[] NameWordsIn(IReadOnlyList<string> typed, bool partial)
    {
        var own = new int[typed.Count];
        var words = typed.Select(t => t.Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(AskText.RomanToArabic).ToArray()).ToArray();
        int found = 0;
        for (int at = 0; at < typed.Count; at++)
        {
            if (words[at].Length == 0) continue;
            int end = at;
            foreach (var game in _host.Games)
            {
                end = Math.Max(end, NameEnd(words, at, game.Named.Words, partial));
                if (game.Named.Marked) end = Math.Max(end, NameEnd(words, at, game.Named.Unmarked, partial));
            }
            if (end == at) continue;
            found++;
            for (int i = at; i < end; i++) own[i] = found;
            at = end - 1;
        }
        return own;
    }

    /// <summary>Where the name that starts at a word ends (the word after it), or the same place when it doesn't start there.</summary>
    private static int NameEnd(string[][] words, int at, string[] name, bool partial)
    {
        if (name.Length < 2) return at;
        int from = name.Length > 2 && name[0] is "the" or "a" or "an" && words[at][0] != name[0] ? 1 : 0;
        int next = from, meaning = 0, i = at, end = at;
        bool phrase = false, single = false;
        for (; i < words.Length && next < name.Length; i++)
        {
            var typed = words[i];
            if (typed.Length == 0) continue; // the rest of a phrase that was folded into several words
            bool typing = partial && i == words.Length - 1 && typed.Length == 1 && typed[0].Length >= 2;
            if (typed.Length > name.Length - next || typed.Where((w, k) => name[next + k] != w && !(typing && name[next + k].StartsWith(w, StringComparison.Ordinal))).Any()) break;
            next += typed.Length;
            phrase |= typed.Length > 1;
            single |= typed.Length == 1;
            // The span ends at its last word that means something ("last of us" in "last of us for"), unless the name does.
            if (typed.Any(w => !AskText.IsStop(w))) { meaning += typed.Count(w => !AskText.IsStop(w)); end = i + 1; }
        }
        // The whole name; one read as a phrase and nothing more ("Last Year") is left to the phrase.
        if (next == name.Length && single && (from == 0 || !phrase)) return i;
        return meaning >= 2 && !phrase ? end : at;
    }

    /// <summary>
    /// Finds the best name in the words no keyword took: each run of free words is tried whole, then its
    /// shorter starts and ends. A tie keeps every tied name so the command can ask "Did you mean…?".
    /// </summary>
    /// <param name="typed">The words each folded word was typed as (<see cref="AskText.FoldWithSource"/>): names are matched on these.</param>
    private static void ReadName(List<string> folded, List<string> typed, bool[] used, bool partial, Dictionary<string, List<AskNameMatch>> cache,
        string kind, IEnumerable<AskNamed> items, Action<List<string>> found)
    {
        int n = folded.Count;
        List<AskNameMatch>? best = null;
        (int From, int To) bestSpan = (0, 0);
        var list = items as IList<AskNamed> ?? items.ToList();
        for (int from = 0; from < n; from++)
        {
            if (used[from]) continue;
            int end = from;
            while (end < n && !used[end]) end++;
            for (int to = end; to > from; to--)
            {
                var span = folded.GetRange(from, to - from);
                if (span.All(AskText.IsStop)) continue;
                bool typing = partial && to == n;
                // Names are matched on the words as typed, not folded ones: "Stop Dead" stays "stop dead", not "close dead".
                var unfolded = typed.GetRange(from, to - from).Where(s => s.Length > 0).SelectMany(s => s.Split(' ')).ToList();
                if (unfolded.Count == 0) continue;
                // "game", "games" or "app" alone names nothing: they are in many names ("Amazon Games", "EA app"), so "open a
                // game", "games still run on the wrong cores" or "open the app" isn't a store app to launch.
                if (unfolded.All(w => AskText.IsStop(w) || NameFillers.Contains(w))) continue;
                string key = kind + (typing ? "~" : "=") + string.Join(' ', unfolded);
                if (!cache.TryGetValue(key, out var ranked))
                {
                    ranked = AskNames.Best(AskNames.Match(unfolded, list, typing));
                    cache[key] = ranked;
                }
                if (ranked.Count == 0) continue;
                double score = ranked[0].Score * (to - from);
                if (best == null || score > best[0].Score * (bestSpan.To - bestSpan.From)) { best = ranked; bestSpan = (from, to); }
            }
        }
        if (best == null || best[0].Score < AskNames.Typo) return;
        for (int i = bestSpan.From; i < bestSpan.To; i++) used[i] = true;
        found(best.Take(4).Select(m => m.Item.Id).ToList());
    }

    /// <summary>Words in many game and tool names that, without another word of the name, name none of them.</summary>
    private static readonly HashSet<string> NameFillers = new(StringComparer.Ordinal) { "game", "games", "launcher", "app", "apps", "client", "store" };

    private bool Hit(string[] words, string w, bool typing)
    {
        foreach (string k in words)
        {
            if (k == w) return true;
            // "on" and "off" are whole words, never the start of one ("off" is not "official" in "search official titles off"),
            // and so is "game" ("close game" is not the start of "gamepad").
            if (typing && w.Length >= 2 && w is not "on" and not "off" and not "game" && k.StartsWith(w, StringComparison.Ordinal)) return true;
            // A shortened word ("favor" for favorite), but not one word of a joined pair ("close" is not "closelauncher").
            // A slip of one letter, but not in the first ("touch" is its own word, not "couch"), nor in a word another command
            // has ("drives" is not a slip of "driver", nor "clear" of "clean"), but for one more "s".
            if (w.Length >= 5 && k.Length >= 5 && ((k.StartsWith(w, StringComparison.Ordinal) && w.Length * 5 >= k.Length * 3)
                || (w[0] == k[0] && AskText.Distance(w, k, 1) <= 1 && (w == k + "s" || !(CommandWords.Contains(w) || AskCatalogue.DoingWords.Contains(w)))))) return true;
        }
        return false;
    }

    /// <summary>Every command's own words.</summary>
    private HashSet<string> CommandWords => _commandWords ??= _commands.SelectMany(c => c.Words).ToHashSet(StringComparer.Ordinal);
    private HashSet<string>? _commandWords;

    private static string? ValueOf(string[] values, string w, bool typing)
    {
        foreach (string v in values) if (v == w) return v;
        if (typing && w.Length >= 2) foreach (string v in values) if (v.StartsWith(w, StringComparison.Ordinal)) return v;
        if (w.Length >= 5) foreach (string v in values) if (w[0] == v[0] && AskText.Distance(w, v, 1) <= 1) return v;
        return null;
    }

    // --- learning ---

    /// <summary>A phrase the user taught Ask (by picking a line for it), and the phrase it stands for.</summary>
    internal sealed record AskLearned(string Phrase, string Key, int Picks = 2);

    private AskLearned? Learned(string cleaned)
    {
        foreach (var l in _host.Settings.AskLearnedPhrases)
            if (l.Text == cleaned) return new AskLearned(l.Phrase, l.Key, l.Picks);
        return null;
    }

    /// <summary>Each taught wording with its game taken out ("fire up {game}"), worked out once per wording and library size.</summary>
    private readonly Dictionary<string, (string Words, AskNamed? Game)> _taughtSplit = new(StringComparer.Ordinal);
    private int _taughtGames = -1;

    /// <summary>
    /// The same words as a taught wording with another game in them ("fire up the witcher" after "fire up rdr2" was
    /// taught to mean "play Red Dead Redemption 2"): the taught phrase with this game. Needs no model.
    /// </summary>
    private string? TaughtForAnotherGame(string cleaned)
    {
        var taught = _host.Settings.AskLearnedPhrases;
        if (taught.Count == 0) return null;
        if (_taughtGames != _host.Games.Count) { _taughtSplit.Clear(); _taughtGames = _host.Games.Count; }
        var (rest, game) = AskModelHook.TakeOutGame(_host, cleaned);
        if (game == null) return null;
        foreach (var l in taught.ToList())
        {
            if (!_taughtSplit.TryGetValue(l.Text, out var split)) _taughtSplit[l.Text] = split = AskModelHook.TakeOutGame(_host, l.Text);
            if (split.Game == null || split.Game.Id == game.Id || split.Words != rest) continue;
            string phrase = System.Text.RegularExpressions.Regex.Replace(l.Phrase, System.Text.RegularExpressions.Regex.Escape(split.Game.Name), game.Name.Replace("$", "$$"),
                System.Text.RegularExpressions.RegexOptions.IgnoreCase);
            if (phrase != l.Phrase) return phrase;
        }
        return null;
    }

    /// <summary>A question that fits this well is asked as its wording.</summary>
    internal const double QuestionFits = 0.8;

    /// <summary>The line for the wording whose question written ahead of time the words fit (<see cref="AskQuestions"/>), or null.</summary>
    private AskItem? QuestionLine(string cleaned)
    {
        if (AskQuestions.ByPhrase.Count == 0) return null;
        // A game named in passing (one word that only starts its name) may not be one: the questions without a game get a say.
        var (rest, game, plain) = AskModelHook.TakeOutGameAndHow(_host, cleaned);
        var withGame = game != null ? AskQuestions.Closest(rest, true) : null;
        var without = game == null || !plain ? AskQuestions.Closest(cleaned, false) : null;
        if (game != null && !plain && (withGame?.Fit ?? 0) <= (without?.Fit ?? 0)) game = null;
        if ((game != null ? withGame : without) is not { } q || q.Fit < QuestionFits) return null;
        // Named in passing, a game isn't taken as sure: the question without it answers, when it fits.
        if (game != null && !plain && q.Fit < 0.95)
        {
            game = null;
            if (without is not { } plainFit || plainFit.Fit < QuestionFits) return null;
            q = plainFit;
        }
        string phrase = game != null ? q.Phrase.Replace(AskQuestions.GameSlot, game.Name) : q.Phrase;
        var item = Rebuild(new AskLearned(phrase, string.Empty), 0.6 + 0.3 * q.Fit).FirstOrDefault();
        return item == null ? null : item.Tier is AskTier.Do or AskTier.Confirm ? item.Guessed(from: "close to a question Smart Search knows") : item;
    }

    /// <summary>The line a learned or nearest phrase stands for, rebuilt by asking the phrase itself.</summary>
    private List<AskItem> Rebuild(AskLearned learned, double score)
    {
        var lines = Match(learned.Phrase, AskText.Clean(learned.Phrase)).OrderByDescending(i => i.Score).ToList();
        var pick = learned.Key.Length > 0 ? lines.Where(i => i.Key == learned.Key).ToList() : lines.Take(1).ToList();
        foreach (var item in pick)
        {
            item.Score = score;
            item.Unread = []; // the phrase is the whole of what is meant
        }
        return pick;
    }

    /// <summary>
    /// Remembers that these words meant this line, when the user picked it from a "Did you mean" or below a
    /// better-scoring line. Only for lines that run without a confirm card or only answer.
    /// </summary>
    internal bool Learn(string typed, AskItem chosen)
    {
        // The pick itself is counted by the panel, as every pick is; this only learns the wording.
        var settings = _host.Settings;
        if (!settings.AskLearning || chosen.Phrase.Length == 0 || (chosen.Tier == AskTier.Confirm && !chosen.Offered) || chosen.Tier == AskTier.Open) return false;
        // As Ask reads them, so "please fire up rdr2" is found again; and only a phrase that brings this line back.
        string cleaned = AskText.Clean(Said(typed));
        if (cleaned.Length == 0 || cleaned == AskText.Clean(chosen.Phrase) || Rebuild(new AskLearned(chosen.Phrase, chosen.Key), 1).Count == 0) return false;
        // The same line again counts up; another line starts over.
        int picks = settings.AskLearnedPhrases.FirstOrDefault(l => l.Text == cleaned && l.Key == chosen.Key) is { } before ? Math.Max(1, before.Picks) + 1 : 1;
        settings.AskLearnedPhrases.RemoveAll(l => l.Text == cleaned);
        settings.AskLearnedPhrases.Add(new Models.AskLearnedPhrase { Text = cleaned, Phrase = chosen.Phrase, Key = chosen.Key, Title = chosen.Title, LearnedUtc = DateTime.UtcNow, Picks = Math.Min(picks, 9) });
        if (settings.AskLearnedPhrases.Count > 500) settings.AskLearnedPhrases.RemoveAt(0);
        return true;
    }

    /// <summary>Forgets a learned phrase when its line was undone straight away.</summary>
    internal void Unlearn(string typed)
    {
        string cleaned = AskText.Clean(Said(typed)), asTyped = AskText.Clean(typed);
        _host.Settings.AskLearnedPhrases.RemoveAll(l => l.Text == cleaned || l.Text == asTyped);
    }

    // --- chains, undo, follow-ups ---

    /// <summary>The text cut at each comma, "and" and "then" that isn't inside a game's name.</summary>
    private List<string> PartsOf(string text)
    {
        var pieces = System.Text.RegularExpressions.Regex.Matches(text, @",|[^\s,]+").ToList();
        // Each piece's words as names are matched on; a comma has none, and is inside a name when the words either side are the same name's.
        var words = pieces.Select(p => AskText.Clean(p.Value).Split(' ', StringSplitOptions.RemoveEmptyEntries)).ToList();
        var own = NameWordsIn(words.SelectMany(w => w).ToList(), partial: false);
        var name = new int[pieces.Count];
        for (int i = 0, w = 0; i < pieces.Count; w += words[i].Length, i++) name[i] = words[i].Length == 0 ? 0 : own[w];
        bool Joins(int i) => pieces[i].Value == ","
            ? i == 0 || i == pieces.Count - 1 || name[i - 1] == 0 || name[i - 1] != name[i + 1]
            : name[i] == 0 && pieces[i].Value.ToLowerInvariant() is "and" or "then";
        var parts = new List<string>();
        int from = -1;
        for (int i = 0; i <= pieces.Count; i++)
        {
            if (i < pieces.Count && !Joins(i))
            {
                if (from < 0) from = i;
                continue;
            }
            if (from >= 0) parts.Add(text[pieces[from].Index..(pieces[i - 1].Index + pieces[i - 1].Length)]);
            from = -1;
        }
        return parts;
    }

    /// <summary>"hdr on for doom and play it": the halves, each understood, as one line that runs both in order.</summary>
    private AskItem? ChainOf(string text)
    {
        var parts = PartsOf(text);
        if (parts.Count is < 2 or > 4) return null;
        var steps = new List<AskItem>();
        var (thisGame, carried, carriedAt) = (Context.ThisGame, Context.Carried, Context.CarriedAtUtc);
        try
        {
            foreach (string part in parts)
            {
                string said = Said(part);
                var best = Match(said + " ", AskText.Clean(said)).OrderByDescending(i => i.Score).FirstOrDefault();
                // Each half a change, an action or a place, and sure: an answer or a problem in one half ("run afterburner and
                // discord with my game") means the words are a question, not two things to do.
                if (best == null || best.Score < Confident || best.Offered || best.Tier is not (AskTier.Do or AskTier.Confirm or AskTier.Go) || best.Run == null) return null;
                steps.Add(best);
                // "it" in the next half is what this one is about, not the game of an earlier reply or the one on screen.
                if (best.Subject is not { } subject) continue;
                Context.ThisGame = subject as AskGame;
                Context.Carried = subject;
                Context.CarriedAtUtc = DateTime.UtcNow;
            }
        }
        finally { (Context.ThisGame, Context.Carried, Context.CarriedAtUtc) = (thisGame, carried, carriedAt); }
        bool confirm = steps.Any(s => s.Tier == AskTier.Confirm);
        string title = string.Join(", then ", steps.Select(s => s.Title));
        AskReply RunAll()
        {
            var reply = AskReply.Smart("Done: " + title);
            var undos = new List<Action>();
            for (int i = 0; i < steps.Count; i++)
            {
                if (Start(i) is not { } r) return Finish();
                if (r.Then == null)
                {
                    if (!Add(i, r)) return Finish();
                    continue;
                }
                // A step that takes a while (a System tweak, the DLSS Override): the steps after it wait for it, in order.
                int at = i;
                var waiting = AskReply.Status("Working on: " + title);
                waiting.Subject = r.Subject ?? steps[at].Subject;
                waiting.Then = async () =>
                {
                    AskReply? next = r;
                    for (int n = at; n < steps.Count; n++)
                    {
                        if (n > at) next = Start(n);
                        if (next == null || !Add(n, await Settled(n, next))) break;
                    }
                    return Finish();
                };
                return waiting;
            }
            return Finish();

            // A step that fails stops the rest; what was done before it keeps its Undo.
            AskReply? Start(int i)
            {
                try { return steps[i].Run!(); }
                catch (Exception ex) { Stopped(i, ex); return null; }
            }

            async System.Threading.Tasks.Task<AskReply?> Settled(int i, AskReply r)
            {
                try
                {
                    while (r.Then is { } then)
                    {
                        if (await then() is not { } later) break;
                        r = later;
                    }
                    return r;
                }
                catch (Exception ex) { Stopped(i, ex); return null; }
            }

            void Stopped(int i, Exception? ex)
            {
                if (ex != null) LoggingService.Error("Ask", $"A step failed: {ex.Message}", ex);
                reply.Title = "Stopped at: " + steps[i].Title;
                reply.TitleTone = AskTone.Warn;
                reply.Line(ex != null ? "That step didn't work, so the rest didn't run. The log has the details."
                    : i < steps.Count - 1 ? "That step didn't work, so the rest didn't run." : "That step didn't work.", AskTone.Warn);
            }

            bool Add(int i, AskReply? r)
            {
                if (r == null) return false;
                reply.Line(r.Title, r.TitleTone);
                if (r.Undo != null) undos.Add(r.Undo);
                reply.ClosePanel |= r.ClosePanel;
                reply.Subject = r.Subject ?? reply.Subject;
                if (!r.Failed) return true;
                foreach (var line in r.Lines.Where(l => l.Tone == AskTone.Warn).ToList()) reply.Line(line.Text, line.Tone);
                Stopped(i, null);
                return false;
            }

            AskReply Finish()
            {
                if (undos.Count > 0)
                {
                    reply.Undo = () => { for (int i = undos.Count - 1; i >= 0; i--) undos[i](); };
                    reply.UndoText = title;
                }
                return reply;
            }
        }
        return new AskItem
        {
            Key = "chain|" + string.Join("|", steps.Select(s => s.Key)), Title = title, Detail = confirm ? "Confirm" : "Do",
            Tier = confirm ? AskTier.Confirm : AskTier.Do, Group = "Commands", Score = 0.95, Glyph = Glyphs.BulletedList,
            Run = RunAll,
            Preview = confirm ? () =>
            {
                var card = AskReply.Smart($"Do these {steps.Count} steps in order?");
                foreach (var s in steps) card.Line("• " + s.Title + (s.Tier == AskTier.Confirm ? " (changes the game or Windows)" : string.Empty));
                return card;
            } : null,
        };
    }

    /// <summary>Puts an undo on the list typed "undo" takes from, newest last, the 20 newest kept.</summary>
    internal void RememberUndo(string what, Action undo)
    {
        UndoStack.Add((what, undo));
        if (UndoStack.Count > 20) UndoStack.RemoveAt(0);
    }

    /// <summary>Records what a reply can undo and what it was about, for "undo", "it" and "and doom?".</summary>
    internal void Remember(AskItem item, AskReply reply)
    {
        if (reply.Undo != null) RememberUndo(reply.UndoText.Length > 0 ? reply.UndoText : item.Title, reply.Undo);
        var subject = reply.Subject ?? item.Subject;
        if (subject != null)
        {
            Context.Carried = subject;
            Context.CarriedAtUtc = DateTime.UtcNow;
        }
        if (item.Repeat != null) Context.LastRepeat = item.Repeat;
        // A game or tool a line acted on goes into Recent, as choosing it in Search everything does.
        if (subject is AskGame or AskTool) ActedOn?.Invoke(subject);
    }

    /// <summary>A game or tool a line ran on (played, opened, edited): the window keeps it in Recent.</summary>
    internal Action<object>? ActedOn { get; set; }

    /// <summary>"and doom?": the last command again for the game named.</summary>
    internal IEnumerable<AskItem> RepeatFor(AskParse p)
    {
        if (Context.LastRepeat is not { } last || p.Game is not { } game) yield break;
        var command = _commands.FirstOrDefault(c => c.Id == last.CommandId);
        if (command == null || command.Game == AskNeed.None) yield break;
        var again = new AskParse
        {
            // "and doom?": the ? belongs to the follow-up, not the command, so "play rdr2" then "and doom?" plays DOOM.
            Host = _host, Context = Context, Command = command, Text = p.Text, Words = p.Words,
            On = last.On, Value = last.Value, Games = [game], Score = 0.93,
        };
        foreach (var item in command.Build(again))
        {
            item.Score = 0.93;
            item.FollowUp = true;
            yield return item;
        }
    }
}

internal static class AskItemExtensions
{
    /// <summary>Why a line is only offered, said on it and, as a sentence, on its card.</summary>
    internal const string Asked = "you asked about it", Part = "part of what you typed", OneOfTwo = "more than one ";

    /// <summary>
    /// A line that isn't sure to be what was meant (the matching model's, a near match, a question's): under "Did you mean",
    /// and a change never runs on one Enter - it shows what it would do and waits for a second, as a change to Windows does.
    /// </summary>
    internal static AskItem Guessed(this AskItem item, bool picked = false, string? from = null)
    {
        if (item.Tier != AskTier.Do || item.Run is not { } run)
            return item.With(group: "Did you mean", detail: Suggested(item.Detail, picked, from));
        return new AskItem
        {
            Key = item.Key, Title = item.Title, Detail = Suggested(item.Detail, picked, from), Tier = AskTier.Confirm, Group = "Did you mean", Score = item.Score, Offered = true,
            Phrase = item.Phrase, Subject = item.Subject, Glyph = item.Glyph, Repeat = item.Repeat, Run = run, Unread = item.Unread,
            Preview = () =>
            {
                var card = AskReply.Smart("Do you mean " + item.Title + "?");
                // Where it is ("Settings › Game Mode"); not the list's own word for a command.
                if (item.Detail is not ("Do" or "Running")) card.Line(item.Detail, AskTone.Muted);
                card.Line(picked ? "You picked this once for these words. Nothing changes unless you say yes; pick it again and it runs on Enter next time."
                    : from == Asked ? "You asked about it, so nothing changes unless you say yes."
                    : from == Part ? "This is only part of what you typed. Nothing changes unless you say yes."
                    : from?.StartsWith(OneOfTwo, StringComparison.Ordinal) == true ? $"{char.ToUpperInvariant(from[0])}{from[1..]} what you typed. Nothing changes unless you say yes."
                    : "This is the nearest thing Smart Search knows to what you typed. Nothing changes unless you say yes.", AskTone.Muted);
                card.ConfirmLabel = "Yes";
                return card;
            },
        };
    }

    /// <summary>Says on the line where the suggestion came from (the matching model, or one earlier pick), so it can be told from Ask's own.</summary>
    private static string Suggested(string? detail, bool picked = false, string? source = null)
    {
        string from = source ?? (picked ? "picked once before" : "suggested by the matching model");
        return string.IsNullOrEmpty(detail) ? char.ToUpperInvariant(from[0]) + from[1..] : detail + " · " + from;
    }

    /// <summary>The same line under another heading.</summary>
    internal static AskItem With(this AskItem item, string group, string? detail = null) => new()
    {
        Key = item.Key, Title = item.Title, Detail = detail ?? item.Detail, Tier = item.Tier, Group = group, Score = item.Score, Phrase = item.Phrase,
        Run = item.Run, Preview = item.Preview, Subject = item.Subject, Hit = item.Hit, Glyph = item.Glyph, Repeat = item.Repeat,
        Offered = item.Offered, Unread = item.Unread, FollowUp = item.FollowUp, ChangesNothing = item.ChangesNothing,
    };
}
