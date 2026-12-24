using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows.Controls;

namespace TrayTrigger.Views;

/// <summary>What a result of the window's search is, which decides where choosing it goes.</summary>
internal enum GlobalHitKind { Game, MoreGames, Note, Tool, Setting, System, About, Help, Activity, PlayStats }

/// <summary>A game or a tool as the search reads it: its name, the line shown under it, and what choosing it opens.</summary>
internal sealed record NamedItem(string Name, string Detail, object Target);

/// <summary>
/// A game's note or one journal entry, for the Notes group: the game's name, what it is ("Note", "Journal, Dec 15"),
/// its words, and the game it opens.
/// </summary>
internal sealed record NoteItem(string Name, string Label, string Text, object Target);

/// <summary>One line of the results list. <c>Target</c> is the <see cref="NamedItem"/> target, a <see cref="CardHit"/>, or the query.</summary>
internal sealed record GlobalHit(GlobalHitKind Kind, string Title, string Detail, string Snippet, object? Target);

/// <summary>A heading and the lines under it.</summary>
internal sealed record GlobalGroup(string Name, IReadOnlyList<GlobalHit> Hits);

/// <summary>The Activity & History entries with every word typed: how many, and the newest of them.</summary>
internal sealed record ActivityMatch(int Count, string Newest, DateTime NewestUtc);

/// <summary>
/// The window's search (Ctrl+K): games, tools, the cards of Settings, System and About, and Help's pages, in that order,
/// plus one line for Activity and Play Stats' page or games. Each group has its own cap, so a settings card never pushes a game down the
/// list and a long run of games never hides the settings. A group with nothing is left out and its room is
/// not lent to another, so the list doesn't jump about as words are added.
/// <para>
/// The pages are read the way their own search reads them (<see cref="CardSearch"/>), so text edited in a
/// page's XAML is found without touching this. Games and tools match on their name or category; every
/// word typed must be in one of the two.
/// </para>
/// </summary>
internal static class GlobalSearch
{
    /// <summary>The icon a result is drawn with, in Search everything and in Smart Search alike.</summary>
    internal static string GlyphOf(GlobalHitKind kind) => kind switch
    {
        GlobalHitKind.Game or GlobalHitKind.MoreGames => Glyphs.Game,
        GlobalHitKind.Note => Glyphs.QuickNote,
        GlobalHitKind.Tool => Glyphs.Repair,
        GlobalHitKind.Activity => Glyphs.Ringer,
        GlobalHitKind.PlayStats => Glyphs.AreaChart,
        GlobalHitKind.About => Glyphs.Info,
        GlobalHitKind.Help => Glyphs.Help,
        // Each kind named, so SearchParityGuardTests sees a new one Search everything gains.
        GlobalHitKind.Setting or GlobalHitKind.System => Glyphs.Setting,
        _ => Glyphs.Setting,
    };

    /// <summary>
    /// The most rows a group lists, the same for every group and in Smart Search, which lists these groups too; the list
    /// scrolls. Ten shows every match for most words, without one broad word filling the list with hundreds.
    /// </summary>
    internal const int MaxPerGroup = 10;

    internal const int MaxGames = MaxPerGroup, MaxTools = MaxPerGroup, MaxSettings = MaxPerGroup, MaxSystem = MaxPerGroup,
        MaxAbout = MaxPerGroup, MaxHelp = MaxPerGroup, MaxPlayStats = MaxPerGroup, MaxNotes = MaxPerGroup;

    /// <summary>The words that find the Activity & History page itself, as Play Stats' words find it.</summary>
    internal const string ActivityWords = "Activity & History activity history log changes changed what changed events record put back";

    /// <summary>The words that find the Play Stats page itself.</summary>
    internal const string PlayStatsWords = "Play Stats statistics playtime time played hours streak sessions most played top games when you play day of the week time of day session length longest year heatmap";

    internal static List<GlobalGroup> Find(
        string? query,
        IEnumerable<NamedItem> games,
        IEnumerable<NamedItem> tools,
        Panel? settings,
        Panel? system,
        Panel? about,
        ActivityMatch? activity,
        IEnumerable<NamedItem>? playStatsGames = null,
        IEnumerable<NamedItem>? help = null,
        IEnumerable<NoteItem>? notes = null)
    {
        var groups = new List<GlobalGroup>();
        string[] terms = CardSearch.SplitTerms(query);
        if (terms.Length == 0) return groups;
        string typed = string.Join(' ', terms);

        var gameHits = Match(games, terms);
        if (gameHits.Count > 0)
        {
            var hits = gameHits.Take(MaxGames).Select(i => new GlobalHit(GlobalHitKind.Game, i.Name, i.Detail, string.Empty, i.Target)).ToList();
            if (gameHits.Count > MaxGames)
                hits.Add(new GlobalHit(GlobalHitKind.MoreGames, $"Show all {gameHits.Count} games matching “{typed}”", "In the Library", string.Empty, typed));
            groups.Add(new GlobalGroup("Games", hits));
        }

        // Notes: a game whose note, or one of its journal entries, holds every word, by the game's name, with which one and
        // the words found in the grey line ("Journal, Dec 15: “…”"). Once per game, the note before its entries. It opens
        // the game's Notes tab. A game found by its name is still listed here when its notes have the words too.
        var noteHits = (notes ?? []).Where(n => terms.All(t => NoteHas(n.Text, t))).DistinctBy(n => n.Target).Take(MaxNotes)
            .Select(n => new GlobalHit(GlobalHitKind.Note, n.Name, $"{n.Label}: “{NoteSnippet(n.Text, terms)}”", string.Empty, n.Target)).ToList();
        if (noteHits.Count > 0) groups.Add(new GlobalGroup("Notes", noteHits));

        var toolHits = Match(tools, terms);
        if (toolHits.Count > 0)
            groups.Add(new GlobalGroup("Tools", toolHits.Take(MaxTools).Select(i => new GlobalHit(GlobalHitKind.Tool, i.Name, i.Detail, string.Empty, i.Target)).ToList()));

        AddCards(groups, "Settings", GlobalHitKind.Setting, settings, query, MaxSettings);
        AddCards(groups, "System", GlobalHitKind.System, system, query, MaxSystem);
        // About's Help Topics card lists every Help page, so it would match nearly anything and show whichever topic came
        // first; each page is its own line under Help instead. The card itself is still found by its name.
        AddCards(groups, "About", GlobalHitKind.About, about, query, MaxAbout,
            h => h.Tab is not ViewModels.AboutSubSection.HelpTopics || CardSearch.Matches(h.Title, terms));

        // Help: a page whose title (or its section's name) holds every word, the title that has them as typed first, opening
        // the page, as Smart Search's Read in Help does.
        var helpHits = Match(help ?? [], terms, typed);
        if (helpHits.Count > 0)
            groups.Add(new GlobalGroup("Help", helpHits.Take(MaxHelp).Select(i => new GlobalHit(GlobalHitKind.Help, i.Name, "Help · " + i.Detail, string.Empty, i.Target)).ToList()));

        // Activity & History: the page, for words about it, as Play Stats has; else the newest entry with the words, and when,
        // which is often the whole answer ("when did HDR last go on?"). It opens the page filtered to every entry with them.
        if (CardSearch.Matches(ActivityWords, terms))
            groups.Add(new GlobalGroup("Activity", [new GlobalHit(GlobalHitKind.Activity, "Activity & History", "What TrayTrigger changed, and when", string.Empty, null)]));
        else if (activity is { Count: > 0 } found)
        {
            string when = ViewModels.ActivityViewModel.FormatWhen(found.NewestUtc, DateTime.Now);
            string more = found.Count == 1 ? string.Empty : $" · and {found.Count - 1} more";
            groups.Add(new GlobalGroup("Activity", [new GlobalHit(GlobalHitKind.Activity, found.Newest, $"Activity & History · {when}{more}", string.Empty, typed)]));
        }

        // Play Stats: the page, for words about it; a game with time recorded, by its name alone, opens on that game's All Time.
        var statsHits = new List<GlobalHit>();
        if (CardSearch.Matches(PlayStatsWords, terms))
            statsHits.Add(new GlobalHit(GlobalHitKind.PlayStats, "Play Stats", "How much you played, when, and which games", string.Empty, null));
        // A game by its name, read as the Games group reads it (accents, numerals, initials, a typo when nothing else matches).
        foreach (var game in Services.TraySearch.Match(playStatsGames ?? [], g => g.Name, _ => string.Empty, string.Join(' ', terms), MaxPlayStats))
            statsHits.Add(new GlobalHit(GlobalHitKind.PlayStats, $"{game.Name} in Play Stats", "All its playtime, by month", string.Empty, game.Target));
        if (statsHits.Count > 0) groups.Add(new GlobalGroup("Play Stats", statsHits));
        return groups;
    }

    /// <summary>
    /// The note has the word typed: as the cards' search finds it (as written, or a plural's singular), or as every search box
    /// reads words (<see cref="Services.SearchQuery"/>: accents, punctuation and roman numerals don't matter).
    /// </summary>
    private static bool NoteHas(string text, string term) =>
        CardSearch.Matches(text, [term]) || (Services.SearchQuery.Parse(term) is { IsEmpty: false } query && query.Matches(null, [text]));

    /// <summary>Where the word typed is in the note: as written, else at the first word, or two in a row, that reads as it. -1 when nowhere.</summary>
    private static int NoteIndexOf(string flat, string term)
    {
        int plain = flat.IndexOf(term, StringComparison.OrdinalIgnoreCase);
        if (plain >= 0) return plain;
        string[] words = flat.Split(' ');
        for (int run = 1; run <= 2; run++)
            for (int i = 0, at = 0; i + run <= words.Length; at += words[i].Length + 1, i++)
                if (NoteHas(string.Join(' ', words[i..(i + run)]), term)) return at;
        return -1;
    }

    /// <summary>The note's words around the first word typed, on one line: "…the mod list is in C:\Games\Mods…".</summary>
    internal static string NoteSnippet(string note, string[] terms, int width = 70)
    {
        string flat = System.Text.RegularExpressions.Regex.Replace(note, "\\s+", " ").Trim();
        int at = -1;
        foreach (string term in terms)
        {
            int i = NoteIndexOf(flat, term);
            if (i >= 0 && (at < 0 || i < at)) at = i;
        }
        if (flat.Length <= width) return flat;
        int start = Math.Max(0, Math.Min(at < 0 ? 0 : at - width / 3, flat.Length - width));
        // Not halfway through a word.
        if (start > 0) { int space = flat.IndexOf(' ', start); if (space > 0 && space < start + 12) start = space + 1; }
        int end = Math.Min(flat.Length, start + width);
        if (end < flat.Length) { int space = flat.LastIndexOf(' ', end); if (space > start + width / 2) end = space; }
        return (start > 0 ? "…" : string.Empty) + flat[start..end].Trim() + (end < flat.Length ? "…" : string.Empty);
    }

    /// <summary>Every item whose name or category holds all the words, a name that starts with the first word first, then the rest by name.</summary>
    /// <remarks>The tray menu's search matches the same way, with the same code.</remarks>
    private static List<NamedItem> Match(IEnumerable<NamedItem> items, string[] terms) =>
        Services.TraySearch.Match(items, i => i.Name, i => i.Detail, string.Join(' ', terms), int.MaxValue);

    /// <summary>Help pages: a title with the words as typed ("Enable HDR" over "Enable Auto HDR"), then one with them all, then a
    /// section's name; the Help index's order among equals.</summary>
    private static List<NamedItem> Match(IEnumerable<NamedItem> items, string[] terms, string typed) =>
        items.Where(i => CardSearch.Matches(i.Name + " " + i.Detail, terms))
             .OrderBy(i => i.Name.Contains(typed, StringComparison.OrdinalIgnoreCase) ? 0 : CardSearch.Matches(i.Name, terms) ? 1 : 2)
             .ToList();

    private static void AddCards(List<GlobalGroup> groups, string name, GlobalHitKind kind, Panel? page, string? query, int cap, Func<CardHit, bool>? keep = null)
    {
        if (page == null) return;
        var hits = CardSearch.Find(page, query).Where(h => keep?.Invoke(h) ?? true).Take(cap)
            .Select(h => new GlobalHit(kind, h.Title, h.TabLabel, h.Snippet, h))
            .ToList();
        if (hits.Count > 0) groups.Add(new GlobalGroup(name, hits));
    }
}
