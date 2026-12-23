using System;
using System.Collections.Generic;
using System.Linq;

using TrayTrigger.Views;

namespace TrayTrigger.Services.Ask;

internal static partial class AskCatalogue
{
    // --- settings and System controls, read from their pages ---

    private static IEnumerable<AskCommand> Controls(IAskHost host)
    {
        foreach (var c in host.Controls)
        {
            var words = KeyWords(c.Label).Concat(c.Aliases.SelectMany(KeyWords)).Distinct().ToArray();
            if (words.Length == 0) continue;
            var values = c.Kind == AskControlKind.Choice ? c.Options.SelectMany(KeyWords).Distinct().ToArray() : [];
            yield return new AskCommand
            {
                Id = "control|" + c.Id,
                Words = words,
                Also = KeyWords(CardName(c.Card)).Concat(["settings", "option", "tweak", "page", "change", "put", "keep", "leave"]).Except(words).ToArray(),
                OnOff = c.Kind == AskControlKind.Toggle,
                Values = values,
                Number = c.Kind == AskControlKind.Choice && c.Options.Any(o => o.Any(char.IsDigit)),
                Bias = -0.01,
                Build = p => BuildControl(p, c, host),
            };
        }
    }

    /// <summary>Words in so many setting labels that, alone, they don't say which setting is meant.</summary>
    private static readonly HashSet<string> GenericWords = new(StringComparer.Ordinal)
    {
        "game", "games", "play", "show", "use", "tray", "menu", "icon", "library", "window", "windows", "settings", "setting", "list",
        "mode", "view", "new", "every", "card", "cards", "page", "time", "make", "keep", "open", "find", "tool", "tools", "when", "each", "traytrigger",
        // In labels as how or when, not what: "game keeps launching on the wrong monitor" isn't "Minimize ... when launching a
        // game", nor "game asks for administrator" the DLSS overlays "(asks for administrator permission)".
        "launching", "automatically", "display", "administrator", "permission", "asks",
    };

    /// <summary>
    /// Other ways to say what a button does, as folded ("enable" is on): "enable the performance preset" is Apply Performance
    /// Preset, "update all game info" Refresh All Game Info. A word about a subject ("override") is not one.
    /// </summary>
    internal static readonly HashSet<string> DoingWords = new(StringComparer.Ordinal)
    {
        "on", "search", "check", "update", "refresh", "apply", "delete", "remove", "clear", "erase", "reset", "create",
    };

    /// <summary>
    /// What a command does to a game or tool, as folded: left unread, the words ask for something more than the line does
    /// ("play doom with hdr off" is more than HDR Off), so it isn't run on one Enter.
    /// </summary>
    internal static readonly HashSet<string> ActionWords = new(StringComparer.Ordinal)
    {
        "play", "close", "suspend", "resume", "hide", "unhide", "favorite", "unfavorite", "remove", "delete", "rename", "undo", "putback", "scan",
    };

    /// <summary>What buttons' labels start with to say what they do, as folded: alone, not enough to press one.</summary>
    private static readonly HashSet<string> ButtonVerbs = new(DoingWords, StringComparer.Ordinal)
    {
        "copy", "report", "save", "get", "star", "run", "open", "scan", "edit", "import", "ask", "suggest",
    };

    private const string ExemptLead = "Exempt the Game From ";

    /// <summary>
    /// A switch that is on when what it is about is off: "Disable Mouse Acceleration", "Exempt the Game From Power Throttling".
    /// "power throttling off" turns such a switch on.
    /// </summary>
    internal static bool NamedInReverse(string label) =>
        label.StartsWith("Disable ", StringComparison.OrdinalIgnoreCase) || label.StartsWith("Don't ", StringComparison.OrdinalIgnoreCase)
        || label.StartsWith(ExemptLead, StringComparison.OrdinalIgnoreCase);

    /// <summary>What the control's label is called without its "Disable" ("Mouse Acceleration (Enhanced Pointer Precision)").</summary>
    internal static string Subject(AskControl c)
    {
        string label = c.Label;
        if (c.Inverted && label.StartsWith("Disable ", StringComparison.OrdinalIgnoreCase)) label = label["Disable ".Length..];
        if (c.Inverted && label.StartsWith(ExemptLead, StringComparison.OrdinalIgnoreCase)) label = label[ExemptLead.Length..];
        return label;
    }

    /// <summary>
    /// A card's name without what its title adds in brackets: "Aggressive Profile (adds to Optimized)" is the Aggressive
    /// Profile, and "optimized" in a question is the other card.
    /// </summary>
    internal static string CardName(string card) =>
        card.EndsWith(')') && card.IndexOf(" (", StringComparison.Ordinal) is > 0 and var at ? card[..at] : card;

    /// <summary>
    /// The setting as said with an on or off: its subject without a leading "Enable" ("hdr off", not "Enable HDR off",
    /// which reads as on and off at once). Kept when another setting is called that without it ("Enable Auto HDR" beside
    /// "Auto HDR"), so the wording still names one setting. A "Disable" is only dropped by <see cref="Subject"/>, where the
    /// switch is inverted to match.
    /// </summary>
    internal static string Spoken(AskControl c, IAskHost host)
    {
        string subject = Subject(c);
        const string lead = "Enable ";
        if (!subject.StartsWith(lead, StringComparison.OrdinalIgnoreCase) || subject.Length == lead.Length) return subject;
        string bare = subject[lead.Length..];
        return host.Controls.Any(o => o != c && Subject(o).Equals(bare, StringComparison.OrdinalIgnoreCase)) ? subject : bare;
    }

    /// <summary>A setting's choices as its answer lists them: a long run of numbers as its range ("90% to 150%" for Text size).</summary>
    private static IEnumerable<string> ChoicesOf(AskControl c) =>
        c.Options.Count > 12 && c.Options.All(o => o.TrimEnd('%').All(char.IsDigit))
            ? [$"{c.Options[0]} to {c.Options[^1]}"]
            : c.Options.Take(12).Concat(c.Options.Count > 12 ? ["..."] : []);

    /// <summary>A setting's card offers the Help it has, Show More here first: the section about it, else its topic.</summary>
    private static void HelpLink(AskReply r, IAskHost host, AskControl c)
    {
        if (c.HelpTopic.Length == 0) return;
        var section = host.Help.Where(s => s.TopicId.Equals(c.HelpTopic, StringComparison.OrdinalIgnoreCase))
            .FirstOrDefault(s => SettingFor(host, s) == c);
        ShowMore(r, host, c.HelpTopic, section);
    }

    /// <summary>
    /// A setting's card as its page shows it: its own name and how it is set ("Disable Mouse Acceleration ... is on", never
    /// a "Disable" turned round), Show Setting, the switch, and Help's page. However it was asked, the same card.
    /// </summary>
    private static AskReply SettingCard(AskControl c, IAskHost host, string heading, bool justChanged = false)
    {
        var r = AskReply.Setting(c.Page + " › " + c.Card, heading).Open(() => c.Show?.Invoke());
        if (c.Note.Length > 0) r.Line(c.Note);
        SwitchFor(r, c, host, heading: true);
        // Right after a change, Enter does nothing: a second Enter changes nothing back.
        if (justChanged) r.JustDid = true;
        HelpLink(r, host, c);
        return r;
    }

    /// <summary>
    /// A toggle's switch on a reply (its own card, or a problem's that it fixes), when it can be changed from here: a click
    /// changes it straight away and the reply becomes the setting's card, changed.
    /// </summary>
    /// <paramref name="heading"/>: the card is the setting's own, so its title follows the setting too ("... is off").
    private static void SwitchFor(AskReply r, AskControl c, IAskHost host, bool heading = false)
    {
        if (c.Kind != AskControlKind.Toggle || c.IsOn is not { } isOn || c.SetOn == null || c.Enabled?.Invoke() == false || c.Tier == AskTier.Open) return;
        r.Switch = new AskSwitch(c.Label, isOn(), to => ToggleApply(c, host, to), isOn, heading ? on => $"{c.Label} is {OnOff(on)}" : null);
    }

    /// <summary>"on" or "off" for a control as its name is spoken without a leading "Disable".</summary>
    private static string StateOf(AskControl c, bool control) => c.Inverted ? OnOff(!control) : OnOff(control);

    /// <summary>Sets a toggle, as its page's switch does, and draws its card again. A System tweak applies later: the card waits for it.</summary>
    private static AskReply ToggleApply(AskControl c, IAskHost host, bool target)
    {
        if (c.SetOnAsync is { } setLater)
        {
            // Started now, so a chain of steps that shows no follow-up still makes the change.
            var applying = setLater(target);
            var waiting = AskReply.Status($"Turning {c.Label} {OnOff(target)}...");
            waiting.Replaces = true;
            waiting.Then = async () => { await applying; return ToggleResult(c, host, target); };
            return waiting;
        }
        c.SetOn!(target);
        return ToggleResult(c, host, target);
    }

    private static AskReply ToggleResult(AskControl c, IAskHost host, bool target)
    {
        bool done = c.IsOn!() == target;
        var reply = SettingCard(c, host, done ? $"{c.Label} is now {OnOff(target)}" : $"{c.Label} didn't change", justChanged: true);
        reply.Replaces = true;
        if (!done)
        {
            reply.Failed = true;
            reply.Line("Its page may need something first; it's open there now.", AskTone.Warn);
            c.Show?.Invoke();
        }
        return reply;
    }

    /// <summary>
    /// The state said for a switch by its own "Disable ..." name, when the words have both the "disable" and an on or off
    /// ("disable mouse acceleration off", "turn on disable mouse acceleration"); null when they don't.
    /// </summary>
    internal static bool? LabelStateSaid(string typed)
    {
        var words = AskText.Clean(typed).Split(' ', StringSplitOptions.RemoveEmptyEntries);
        bool on = words.Contains("on"), off = words.Contains("off");
        return (words.Contains("disable") || words.Contains("exempt")) && on != off ? on : null;
    }

    private static IEnumerable<AskItem> BuildControl(AskParse p, AskControl c, IAskHost host)
    {
        var own = KeyWords(c.Label).Concat(c.Aliases.SelectMany(KeyWords)).ToArray();
        // A choice's names are words about this setting, not other words: "text" and "arial" in "change the text font to arial".
        var optionWords = c.Options.SelectMany(KeyWords).ToHashSet(StringComparer.Ordinal);
        // Mostly other words: this label only shares one of them ("start" in "Start with Windows" for "play doom").
        if (p.Leftover.Count(w => !optionWords.Contains(w)) > p.Hits) yield break;
        // "when did my sound settings change" asks what happened, which Activity & History knows; how one is now comes after that.
        if (p.Words.Contains("change") && AsksAboutThePast(p.Text)) p.Score = Math.Min(p.Score, 0.6);
        // Only words many labels share ("game" in "...opens the game menu" for "hdr on for this game"): not this setting.
        var named = own.Concat(optionWords).ToArray();
        // A label of only such words ("Enable Tools", "Show Tools in the tray menu") counts when all of them are typed
        // with an on or off: "tools off", "tools in the tray menu on".
        bool allNamed = p.On != null && named.Length > 0 && named.All(GenericWords.Contains) && named.All(p.Words.Contains)
            // Or its whole name typed, two words or more ("library view mode"), with nothing else.
            || own.Length >= 2 && own.All(p.Words.Contains) && p.Words.All(w => own.Contains(w) || optionWords.Contains(w));
        if (!allNamed && !p.Words.Intersect(named).Any(w => !GenericWords.Contains(w))) yield break;
        // A button's label starts with what it does ("Put back the DLSS settings of every game"): without that word, and
        // with a word about something else (its card's "override"), the words are about its subject, not the button:
        // "dlss override for every game". The label's own words still find it ("system restore point"), and so does another
        // way to say what it does ("enable the performance preset", "update all game info"). The words as typed are compared,
        // since folding makes "dlss override" plain "dlss".
        if (c.Kind == AskControlKind.Action && KeyWords(c.Label).FirstOrDefault() is { } verb && !p.Words.Contains(verb))
        {
            var labelTyped = AskText.Clean(c.Label).Split(' ', StringSplitOptions.RemoveEmptyEntries).ToHashSet(StringComparer.Ordinal);
            bool Other(string typed) => typed.Length >= 2 && !AskText.IsStop(typed) && !labelTyped.Contains(typed)
                && !AskText.Fold(typed).All(w => AskText.IsStop(w) || GenericWords.Contains(w) || DoingWords.Contains(w) || own.Contains(w));
            if (AskText.Clean(p.Text).Split(' ', StringSplitOptions.RemoveEmptyEntries).Any(Other))
                yield break;
        }
        // "restore a backup" is Restore, not the Back Up beside it: the word typed first is the button's own.
        if (c.Kind == AskControlKind.Action && p.Score >= 0.9 && p.Words.FirstOrDefault(w => w.Length > 0 && !AskText.IsStop(w)) is { } first
            && !KeyWords(c.Label).Contains(first)) p.Score -= 0.04;
        string where = c.Page + " › " + c.Card;
        string key = "control|" + c.Id;
        void Show() => c.Show?.Invoke();
        string State(bool control) => c.Inverted ? OnOff(!control) : OnOff(control);
        bool enabled = c.Enabled?.Invoke() ?? true;

        if (c.Tier == AskTier.Open || !enabled)
        {
            yield return Open(key, c.Label, c.Show ?? (() => { }),
                enabled ? "This one is changed on its page only." : "It can't be changed right now; its page says why.", c.Label);
            yield break;
        }

        switch (c.Kind)
        {
            case AskControlKind.Toggle when c.IsOn != null && c.SetOn != null:
            {
                bool now = c.IsOn();
                // "disable mouse acceleration off": the switch's own name, then the state it is to have, not its subject turned round.
                bool target = p.On is bool on ? (!c.Inverted ? on : LabelStateSaid(p.Text) ?? !on) : !now;
                // Already as asked ("enable hdr" while it is on): the same card as asking how it is.
                bool already = p.On != null && target == now;
                // The card's own wording: its name, asked when that has an on or off in it, never the change it isn't.
                string name = Spoken(c, host);
                if (AskText.Fold(AskText.Clean(name)).Any(w => w is "on" or "off")) name += "?";
                // Named without on or off ("controller", "is hags on?"), or already as asked: the setting's card, as its page
                // shows it, with its switch. Nothing runs on Enter.
                if (p.On == null || already)
                {
                    string heading = already ? $"{c.Label} is already {OnOff(now)}" : $"{c.Label} is {OnOff(now)}";
                    var answer = Answer(key + "?", already ? heading : $"{c.Label}: {OnOff(now)}", where, () => SettingCard(c, host, heading), name, null, GlyphSettings);
                    if (!already) answer.Score = p.Score - 0.05;
                    yield return answer;
                    yield break;
                }
                // With an on or off ("mouse acceleration on"): Enter makes it, as a click on its page's switch does, and the
                // reply is the same card, changed, its switch there to flip it back. No confirm, no Undo.
                yield return Do(key + "|" + target, $"{c.Label}: {OnOff(target)}", where, () => ToggleApply(c, host, target), $"{Spoken(c, host)} {State(target)}");
                break;
            }
            case AskControlKind.Choice when c.Current != null && c.Choose != null:
            {
                string? current = c.Current();
                // Every choice a typed word is in, not only the first such word: "change the text font to arial" is Arial, not
                // Javanese Text.
                var typedOptions = p.Words.Where(w => optionWords.Contains(w) && !own.Contains(w)).Append(p.Value).OfType<string>().ToHashSet(StringComparer.Ordinal);
                // "sort games" names no order, though "With Games First" has the word: a choice needs one of its own.
                if (typedOptions.All(GenericWords.Contains) && !c.Options.Any(o => KeyWords(o) is { Length: > 0 } all && all.All(typedOptions.Contains))) typedOptions.Clear();
                var picks = c.Options.Where(o => KeyWords(o).Any(typedOptions.Contains)).ToList();
                if (p.Number is int n) picks.AddRange(c.Options.Where(o => new string(o.Where(char.IsDigit).ToArray()) == n.ToString()));
                // The choice the words fit best: "theme abyssal" is Abyssal, not My Abyssal (yours).
                var fit = picks.Distinct().Select(o => (Option: o, Words: KeyWords(o))).Select(x => (x.Option, x.Words, Whole: x.Words.All(w => p.Words.Contains(w)), Extra: x.Words.Count(w => !p.Words.Contains(w)))).ToList();
                // Among every installed font, a word three or more of them share ("text", "ui", "segoe") names none by itself:
                // "text font" is the font of the text, not Javanese Text. The whole name still does ("segoe ui").
                if (c.Options.Count > 40)
                {
                    var shared = c.Options.SelectMany(KeyWords).GroupBy(w => w).Where(g => g.Count() >= 3).Select(g => g.Key).ToHashSet(StringComparer.Ordinal);
                    fit.RemoveAll(f => !f.Whole && f.Words.Any(typedOptions.Contains) && f.Words.Where(typedOptions.Contains).All(shared.Contains));
                }
                if (fit.Count > 0)
                {
                    // Whole names first, then the one with the most typed words ("arial black" is Arial Black, not Arial), then
                    // the one with the fewest others.
                    bool anyWhole = fit.Any(f => f.Whole);
                    var best = fit.Where(f => f.Whole == anyWhole).ToList();
                    int most = best.Max(f => f.Words.Count(p.Words.Contains));
                    best.RemoveAll(f => f.Words.Count(p.Words.Contains) < most);
                    int fewest = best.Min(f => f.Extra);
                    picks = best.Where(f => f.Extra == fewest).Select(f => f.Option).Take(4).ToList();
                }
                else picks = [];
                // Asked ("is the theme abyssal?"): how it is, nothing changed. Its other choices are on the card.
                if (p.Asking) picks = [];
                if (picks.Count == 0)
                {
                    yield return Answer(key + "?", $"{c.Label}: {current ?? "not set"}", where,
                        () => AskReply.Setting(where, $"{c.Label} is {current ?? "not set"}").List("Choices", ChoicesOf(c))
                            .Also(r => { if (c.Note.Length > 0) r.Line(c.Note); })
                            .Open(Show).Also(r => { OtherChoices(r); HelpLink(r, host, c); }), c.Label);
                    yield break;
                }
                foreach (string pick in picks)
                {
                    if (pick == current)
                    {
                        yield return Answer(key + "?|" + pick, $"{c.Label} is already {pick}", where, () => AskReply.Setting(where, $"{c.Label} is already {pick}").List("Choices", ChoicesOf(c))
                            .Also(r => { if (c.Note.Length > 0) r.Line(c.Note); }).Open(Show).Also(r => { OtherChoices(r); HelpLink(r, host, c); }), $"{c.Label} {pick}");
                        continue;
                    }
                    var item = ChoiceItem(pick);
                    if (picks.Count > 1) item.Score = p.Score - 0.05;
                    yield return item;
                }
                break;

                AskItem ChoiceItem(string pick)
                {
                    string title = $"{c.Label}: {pick}";
                    // Made at once, as its page's list does: no confirm, no Undo; its other choices stay on the card to switch back.
                    AskReply Apply()
                    {
                        c.Choose(pick);
                        current = c.Current();
                        // As a toggle's: the page may refuse the pick, and then the card says so and its page opens.
                        bool done = current == pick;
                        var reply = AskReply.Setting(where, done ? $"{c.Label} is now {pick}" : $"{c.Label} didn't change").Open(Show).Also(r => r.JustDid = true);
                        reply.Replaces = true;
                        if (!done)
                        {
                            reply.Failed = true;
                            reply.Line("Its page may need something first; it's open there now.", AskTone.Warn);
                            Show();
                        }
                        OtherChoices(reply);
                        HelpLink(reply, host, c);
                        return reply;
                    }
                    return Do(key + "|" + pick, title, where, Apply, $"{c.Label} {pick}");
                }

                // Its other choices as buttons, as a toggle's Turn on or off, when they are few enough to show: a long list
                // (fonts, a run of sizes) stays a list, chosen by typing or on its page.
                void OtherChoices(AskReply r)
                {
                    if (c.Options.Count is < 2 or > 6 || c.Enabled?.Invoke() == false || c.Tier == AskTier.Open) return;
                    ChoiceButtons(r, c.Options.Where(o => o != current).Select(o => ("Switch to " + o, ChoiceItem(o))));
                }
            }
            case AskControlKind.Action when c.Invoke != null:
            {
                AskReply Apply()
                {
                    c.Invoke();
                    return AskReply.Setting(where, $"Done: {c.Label}").Open(Show).Also(r => r.JustDid = true);
                }
                // Only what it does was typed, not what it does it to ("copy settings" for Copy Diagnostic Info, "report" for Report
                // a problem): offered under "Did you mean", never pressed by Enter. A label that says no more than common words
                // ("Scan for Games") is named by its verb alone.
                var labelWords = KeyWords(c.Label);
                string does = labelWords.FirstOrDefault() ?? string.Empty;
                bool verbOnly = ButtonVerbs.Contains(does) && p.Hits == 1 && p.Words.Any(w => w.Length >= 2 && does.StartsWith(w, StringComparison.Ordinal))
                    && labelWords.Skip(1).Any(w => !GenericWords.Contains(w));
                if (verbOnly)
                {
                    yield return Do(key, c.Label, where, Apply, c.Label, null, GlyphSettings).Guessed(from: "only what it does was typed");
                    break;
                }
                yield return c.Tier == AskTier.Confirm
                    ? Confirm(key, c.Label, "Confirm", () => AskReply.Setting(where, c.Label + "?").Also(r => { if (c.Note.Length > 0) r.Line(c.Note); r.ConfirmLabel = c.Label; }), Apply, c.Label, null, GlyphSettings)
                    // Pressed by Enter only when it opens, shows, checks or copies something (AskPageReader.OnlyOpens).
                    : Do(key, c.Label, where, Apply, c.Label, null, GlyphSettings, changesNothing: true);
                break;
            }
        }
    }

    // --- pages, tabs and Help ---

    private static IEnumerable<AskCommand> Places(IAskHost host)
    {
        foreach (var place in host.Places)
        {
            // "TrayTrigger" in a card's name says nothing about which card: "minimize tt to tray" isn't it.
            var words = KeyWords(place.Title).Concat(KeyWords(place.Words)).Where(w => w != "traytrigger").Distinct().ToArray();
            if (words.Length == 0) continue;
            yield return new AskCommand
            {
                Id = "place|" + place.Id,
                Words = words,
                Also = place.IsHelp ? ["help", "explain", "learn", "works", "work", "about", "topic"] : ["open", "page", "tab", "show", "go", "settings"],
                Bias = place.IsHelp ? -0.03 : place.IsAbout ? -0.15 : -0.02,
                Build = p =>
                {
                    if (p.Leftover.Count > p.Hits) return [];
                    // Help topics only come forward when help was asked for, or the words are all the topic's.
                    if (place.IsHelp && !p.Words.Contains("help") && !p.Words.Contains("explain") && !p.Words.Contains("works") && p.Score < 0.9) return [];
                    // A page by its very name comes before a setting that means the same ("play stats" and the Playtime column).
                    if (place.Id.StartsWith("page.", StringComparison.Ordinal) && AskText.Clean(p.Text) == AskText.Clean(place.Title)) p.Score = 1.03;
                    return [new AskItem
                    {
                        Key = "place|" + place.Id, Title = place.IsHelp ? "Help: " + place.Title : place.Title, Detail = place.Detail,
                        Tier = AskTier.Go, Group = place.IsHelp ? "Help" : "Pages", Glyph = place.Glyph, Phrase = (place.IsHelp ? "help " : "open ") + place.Title,
                        // A Help topic answers here first, as any Help question does; Read in Help opens the window.
                        Run = () => place.IsHelp ? TopicReply(host, place.Id["help.".Length..], place.Go)
                            : AskReply.Status("Opened " + place.Title).Also(r => { place.Go(); r.ClosePanel = true; }),
                    }];
                },
            };
        }
    }

    // --- undo, "and …", what can I ask, routines ---

    private static IEnumerable<AskCommand> Conversation(AskEngine engine)
    {
        yield return new AskCommand
        {
            Id = "undo", Words = ["undo"], Also = ["last", "that", "change"],
            Build = p =>
            {
                if (engine.UndoStack.Count == 0)
                    return [Answer("undo?", "Nothing to undo", "Search", () => AskReply.Smart("Nothing to undo").Line("Smart Search can undo what it did since TrayTrigger started."), "undo")];
                var (text, undo) = engine.UndoStack[^1];
                return [Do("undo", "Undo: " + text, "Do", () =>
                {
                    // The change this line named, wherever it now is: its reply's own Undo may have taken it already.
                    int at = engine.UndoStack.FindLastIndex(u => u.Undo == undo);
                    if (at < 0) return AskReply.Status("Already undone: " + text);
                    engine.UndoStack.RemoveAt(at);
                    undo();
                    return AskReply.Status("Undone: " + text);
                }, "undo", null, GlyphUndo)];
            },
        };
        // "close", "exit", "close ask": the panel, before the running game (which, not named, asks first anyway).
        yield return new AskCommand
        {
            Id = "panel.close", Words = ["close"], Also = ["ask", "search", "smart", "panel", "box", "chat"], Bias = 0.01,
            Build = p =>
            {
                // Other words ("stop the music", "close to the sun") mean something else: unknown, it says so rather than closing.
                if (p.Leftover.Count > 0) return [];
                return [Do("panel.close", "Close Smart Search", "Esc does the same",
                    () => AskReply.Status("Closed").Also(r => { r.ClosePanel = true; r.RestoreFocus = true; }),
                    "close smart search", null, Glyphs.Cancel, changesNothing: true)];
            },
        };
        yield return new AskCommand
        {
            Id = "repeat", Words = ["and", "also", "same", "too"], Also = ["for", "what", "about"], Game = AskNeed.Required,
            // Nothing but the follow-up and a game: "favorite hades and play it" is two commands of its own, and "ori and the blind forest" a name.
            Build = p => p.GameFromContext || p.Leftover.Count > 0 || !(p.Words[0] is "and" or "also" || p.Words[^1] is "also" or "too" || p.Words.Contains("same")) ? [] : engine.RepeatFor(p),
        };
        yield return new AskCommand
        {
            Id = "examples", Words = ["examples", "commands", "capabilities", "ask"], Also = ["can", "what", "you", "do", "type"],
            Build = p => [Answer("examples", "What can I ask?", "Examples", () => AskExamples.Reply(), "what can I ask", null, GlyphHelp)],
        };
        yield return new AskCommand
        {
            Id = "routine.couch", Words = ["couch", "sofa", "fullscreenmode"], Also = ["time", "mode", "go", "on", "night"], MinHits = 1,
            Build = p =>
            {
                if (!p.Words.Contains("couch") && !p.Words.Contains("sofa")) return [];
                var full = p.Host.Places.FirstOrDefault(x => x.Id == "mode.fullscreen");
                var pad = p.Host.Controls.FirstOrDefault(x => x.Kind == AskControlKind.Toggle && x.Label.StartsWith("Use a game controller", StringComparison.OrdinalIgnoreCase));
                if (full == null) return [];
                return [Do("routine.couch", "Couch time: Fullscreen mode, with the controller on", "Routine", () =>
                {
                    bool padWas = pad?.IsOn?.Invoke() ?? true;
                    if (pad != null && !padWas) pad.SetOn?.Invoke(true);
                    full.Go();
                    var reply = AskReply.Smart("Couch time").Line("Fullscreen mode is on" + (pad != null && !padWas ? ", and the controller now works in TrayTrigger." : "."));
                    if (pad != null && !padWas) { reply.Undo = () => pad.SetOn?.Invoke(false); reply.UndoText = "controller on"; }
                    reply.ClosePanel = true;
                    return reply;
                }, "couch time", null, Glyphs.Game)];
            },
        };
        yield return new AskCommand
        {
            Id = "routine.desktop", Words = ["desktopmode", "desk"], Also = ["back", "time", "mode", "go"],
            Build = p =>
            {
                var desk = p.Host.Places.FirstOrDefault(x => x.Id == "mode.desktop");
                if (desk == null) return [];
                return [Do("routine.desktop", "Back to desktop: leave Fullscreen mode", "Routine", () => { desk.Go(); return AskReply.Status("Back to Desktop mode").Also(r => r.ClosePanel = true); }, "back to desktop", null, GlyphPage)];
            },
        };
    }
}
