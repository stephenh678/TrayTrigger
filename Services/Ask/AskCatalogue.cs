using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows.Input;
using TrayTrigger.Models;

using TrayTrigger.Views;

namespace TrayTrigger.Services.Ask;

/// <summary>
/// Everything Ask TrayTrigger can do and answer, in one list. Settings and System tweaks are read from the
/// pages (<see cref="IAskHost.Controls"/>), so a setting added there has a command without an edit here;
/// the guard test fails the build when one can't be reached. Games, tools, answers, problems and pages are
/// written out in the partial files beside this one.
/// </summary>
internal static partial class AskCatalogue
{
    internal static IEnumerable<AskCommand> All(IAskHost host, AskEngine engine) =>
        Games().Concat(Tools()).Concat(Controls(host)).Concat(Answers()).Concat(Problems()).Concat(Places(host)).Concat(Conversation(engine));

    // --- helpers ---

    internal const string GlyphPlay = Glyphs.Play, GlyphGame = Glyphs.Game, GlyphSettings = Glyphs.Setting, GlyphAnswer = Glyphs.Unknown, GlyphProblem = Glyphs.Warning,
        GlyphPage = Glyphs.OpenInNewWindow, GlyphHelp = Glyphs.Help, GlyphUndo = Glyphs.Undo, GlyphTool = Glyphs.Repair, GlyphStats = Glyphs.AreaChart, GlyphHistory = Glyphs.History;

    /// <summary>
    /// The games a command is about, or none. A game taken from context ("this game", or none named) is only
    /// used when every other word was understood: "play xyzzy" must not start the game on screen.
    /// </summary>
    internal static IReadOnlyList<AskGame> GamesOf(AskParse p) =>
        p.GameFromContext && p.Leftover.Count > 0 ? [] : p.Games;

    /// <summary>Lines for each game the words could mean: one when the name was clear, several (as "Did you mean") for a tie.</summary>
    internal static IEnumerable<AskItem> ForEachGame(AskParse p, Func<AskGame, AskItem?> make)
    {
        var games = GamesOf(p);
        if (games.Count == 1)
        {
            if (make(games[0]) is { } item) yield return item;
            yield break;
        }
        foreach (var game in games)
            if (make(game) is { } tie) yield return Tied(p, tie, "game");
    }

    /// <summary>Lines for each tool the words could mean, as <see cref="ForEachGame"/>'s: never the first of two that fit as well.</summary>
    internal static IEnumerable<AskItem> ForEachTool(AskParse p, Func<AskTool, AskItem?> make)
    {
        foreach (var tool in p.Tools)
            if (make(tool) is { } item) yield return p.Tools.Count == 1 ? item : Tied(p, item, "tool");
    }

    /// <summary>Ask doesn't guess between names that fit as well: a line that would run on Enter shows its card and waits for a yes.</summary>
    private static AskItem Tied(AskParse p, AskItem tie, string what)
    {
        // Just under sure, still in the order the words fit: "when did i last play red dead" is Last played before Play.
        double own = tie.Score == 0 ? p.Score : tie.Score;
        tie.Score = Math.Min(own, AskEngine.Confident - 0.02 - 0.05 * Math.Max(0, 1 - own));
        return tie.Tier == AskTier.Do ? tie.Guessed(from: $"{AskItemExtensions.OneOfTwo}{what} fits") : tie.With(group: "Did you mean");
    }

    /// <param name="changesNothing">It only opens, checks or copies something, so a question may run it too.</param>
    internal static AskItem Do(string key, string title, string detail, Func<AskReply> run, string phrase, object? subject = null,
        string glyph = GlyphSettings, string group = "Commands", AskRepeat? repeat = null, bool changesNothing = false) => new()
    {
        Key = key, Title = title, Detail = detail, Tier = AskTier.Do, Group = group, Run = run, Phrase = phrase, Subject = subject, Glyph = glyph, Repeat = repeat, ChangesNothing = changesNothing,
    };

    internal static AskItem Go(string key, string title, string detail, Func<AskReply> run, string phrase, object? subject = null,
        string glyph = GlyphPage, string group = "Commands") => new()
    {
        Key = key, Title = title, Detail = detail, Tier = AskTier.Go, Group = group, Run = run, Phrase = phrase, Subject = subject, Glyph = glyph,
    };

    internal static AskItem Answer(string key, string title, string detail, Func<AskReply> run, string phrase, object? subject = null,
        string glyph = GlyphAnswer) => new()
    {
        Key = key, Title = title, Detail = detail, Tier = AskTier.Answer, Group = "Answers", Run = run, Phrase = phrase, Subject = subject, Glyph = glyph,
    };

    /// <summary>A change that waits for a second Enter: <paramref name="preview"/> is the card, <paramref name="run"/> does it.</summary>
    internal static AskItem Confirm(string key, string title, string detail, Func<AskReply> preview, Func<AskReply> run, string phrase,
        object? subject = null, string glyph = GlyphGame, AskRepeat? repeat = null) => new()
    {
        Key = key, Title = title, Detail = detail, Tier = AskTier.Confirm, Group = "Commands", Preview = preview, Run = run, Phrase = phrase,
        Subject = subject, Glyph = glyph, Repeat = repeat,
    };

    /// <summary>Only opens the place: for secrets, pickers and anything that can't be undone.</summary>
    internal static AskItem Open(string key, string title, Action show, string why, string phrase, object? subject = null) => new()
    {
        Key = key, Title = title, Detail = "Opens it", Tier = AskTier.Open, Group = "Commands", Phrase = phrase, Subject = subject, Glyph = GlyphPage,
        Run = () => { show(); return AskReply.Status($"Opened {title}. {why}").Also(r => r.ClosePanel = true); },
    };

    /// <summary>Opens one of the app's places by its id ("page.PlayStats"): a reply's Enter action.</summary>
    internal static Action GoTo(IAskHost host, string placeId) => () => host.Places.FirstOrDefault(pl => pl.Id.Equals(placeId, StringComparison.OrdinalIgnoreCase))?.Go();

    internal static AskReply Also(this AskReply reply, Action<AskReply> change) { change(reply); return reply; }

    /// <summary>Runs a card's command (as its menu item would) if it can run now.</summary>
    internal static bool Exec(ICommand? command, object? parameter = null)
    {
        if (command == null || !command.CanExecute(parameter)) return false;
        command.Execute(parameter);
        return true;
    }

    internal static string OnOff(bool on) => on ? "on" : "off";
    internal static string Cap(string s) => s.Length == 0 ? s : char.ToUpperInvariant(s[0]) + s[1..];

    /// <summary>A label's own words as keywords: folded, without filler, at least two letters.</summary>
    internal static string[] KeyWords(string label) =>
        AskText.Fold(AskText.Clean(label)).Where(w => w.Length >= 2 && !AskText.IsStop(w) && w is not "on" and not "off").Distinct().ToArray();

    // --- games ---

    private static readonly string[] ProfileValues = ["off", "optimized", "aggressive", "none", "default", "normal"];
    private static readonly string[] CoreValues = ["auto", "default", "all", "pcores", "vcache", "frequency", "ccd", "profile"];
    private static readonly string[] HdrValues = ["default", "auto", "profile"];

    internal static PerformanceProfileMode ProfileOf(string value) => value switch
    {
        "optimized" => PerformanceProfileMode.Optimized,
        "aggressive" => PerformanceProfileMode.Aggressive,
        _ => PerformanceProfileMode.Off,
    };

    internal static CpuAffinityMode CoresOf(string value) => value switch
    {
        "auto" => CpuAffinityMode.Auto,
        "pcores" or "profile" => CpuAffinityMode.PerformanceCoresOnly,
        "vcache" => CpuAffinityMode.VCacheCores,
        "frequency" => CpuAffinityMode.FrequencyCores,
        "ccd" => CpuAffinityMode.OneCcd,
        _ => CpuAffinityMode.Default,
    };

    internal static string CoresLabel(CpuAffinityMode mode) => mode switch
    {
        CpuAffinityMode.Default => "All cores",
        CpuAffinityMode.Auto => "Auto",
        CpuAffinityMode.PerformanceCoresOnly => "Performance cores only",
        CpuAffinityMode.VCacheCores => "V-Cache cores",
        CpuAffinityMode.FrequencyCores => "Frequency cores",
        CpuAffinityMode.OneCcd => "First CCD only",
        _ => mode.ToString(),
    };

    internal static string HdrLabel(HdrMode mode) => mode switch { HdrMode.On => "On", HdrMode.Off => "Off", _ => "As its profile says" };

    private static IEnumerable<AskCommand> Games()
    {
        yield return new AskCommand
        {
            Id = "game.play", Words = ["play"], Also = ["game", "now", "again"], Game = AskNeed.Required,
            // Asked, nothing starts: "can I run doom" is about the PC, anything else about what playing it changes.
            Build = p => ForEachGame(p, g => !p.Asking ? PlayItem(p.Host, g, withoutChanges: false)
                // "did i play doom": when it was last played, which "when" and "last" have their own line for.
                : AsksAboutThePast(p.Text) ? (p.Words.Any(w => w is "when" or "last" or "lastplayed") ? null : LastPlayedItem(p.Host, g))
                : System.Text.RegularExpressions.Regex.IsMatch(p.Text, @"^\s*(?:can|could|will|would)\b.*\brun\b", System.Text.RegularExpressions.RegexOptions.IgnoreCase) ? FactItem(p.Host, g, "requirements")
                : PreviewItem(p, g)),
        };
        yield return new AskCommand
        {
            Id = "game.playwithout", Words = ["playwithoutchanges", "withoutchanges", "vanilla", "clean"], Also = ["play", "game"], Game = AskNeed.Required,
            Build = p => ForEachGame(p, g => PlayItem(p.Host, g, withoutChanges: true)),
        };
        yield return new AskCommand
        {
            Id = "game.preview", Words = ["preview", "will"], Also = ["change", "happen", "launch", "play", "what"], Game = AskNeed.Required,
            Build = p => ForEachGame(p, g => PreviewItem(p, g)),
        };
        yield return new AskCommand
        {
            Id = "game.last", Words = ["lastplayed", "last", "again", "previous"], Also = ["play", "game", "resume"], MinHits = 1,
            Build = p =>
            {
                if (!p.Words.Contains("play") && !p.Words.Contains("resume") && !p.Words.Contains("again")) return [];
                var last = p.Host.Games.Where(g => g.Entry.LastPlayed != null && !g.Entry.IsHidden).OrderByDescending(g => g.Entry.LastPlayed).FirstOrDefault();
                if (last == null) return [];
                var item = PlayItem(p.Host, last, false);
                // Asked ("what did I play last?"): the answer, with Play as its own link. A question never starts a game.
                if (p.Asking)
                    return [Answer("game.last?", $"You last played {last.Name}", "Last played " + last.Entry.LastPlayedDisplay,
                        () => AskReply.Game(last.Name, $"You last played {last.Name}")
                            .Line("Last played " + last.Entry.LastPlayedDisplay + ".")
                            .Open(() => p.Host.OpenDetails(last))
                            .Button("Play", () => item.Run!())
                            .Also(r => r.Subject = last), "what did i play last", last, GlyphGame)];
                return [new AskItem { Key = "game.last", Title = $"Play {last.Name} again", Detail = "Last played " + last.Entry.LastPlayedDisplay, Tier = AskTier.Do, Group = "Commands", Run = item.Run, Phrase = "play last game", Subject = last, Glyph = GlyphPlay }];
            },
        };
        yield return new AskCommand
        {
            Id = "game.random", Words = ["random", "pick"], Also = ["play", "game", "tonight"],
            Build = p => RandomGame(p),
        };
        yield return new AskCommand
        {
            Id = "game.details", Words = ["details", "detail", "info", "overview", "media", "trailer", "trailers", "screenshots", "screenshot", "videos", "video", "news", "page"],
            Also = ["open", "game", "watch", "show"], Game = AskNeed.Required,
            Build = p => ForEachGame(p, g =>
            {
                string? tab = p.Words.Any(w => w is "media" or "trailer" or "trailers" or "screenshots" or "screenshot" or "videos" or "video") ? "Media"
                    : p.Words.Contains("news") ? "Overview" : null;
                string what = tab == "Media" ? (p.Words.Any(w => w.StartsWith("screenshot")) ? "screenshots" : "trailers and screenshots") : "Game Details";
                return Go($"game.details|{g.Named.Id}|{tab}", tab == "Media" ? $"{Cap(what)} for {g.Name}" : $"Open {g.Name}'s Game Details",
                    tab == "Media" ? "Game Details › Media" : "Game Details", () => { p.Host.OpenDetails(g, tab); return Went(g.Name, "Game Details"); },
                    $"{(tab == "Media" ? "trailer" : "details")} {g.Name}", g, GlyphGame);
            }),
        };
        yield return new AskCommand
        {
            // "notes for witcher": the player's own note on the game, read here; Enter opens Game Details on its Notes tab.
            Id = "game.notes", Words = ["notes", "note"], Also = ["my", "show", "read", "open", "game"], Game = AskNeed.Required,
            Build = p => ForEachGame(p, g => Answer($"game.notes|{g.Named.Id}",
                g.Entry.HasNotes ? $"Your notes on {g.Name}" : $"{g.Name} has no notes yet", "Game Details › Notes", () =>
                {
                    var r = AskReply.Game(g.Name, g.Entry.HasNotes ? $"Your notes on {g.Name}" : $"{g.Name} has no notes yet")
                        .Open(() => p.Host.OpenDetails(g, "Notes"));
                    if (g.Entry.HasNoteText)
                    {
                        // The note's words without the marks that make its cards: "## Saves" reads "Saves", "- mod" "• mod".
                        var lines = NoteCards.Plain(g.Entry.Notes).Split('\n').Select(l => l.TrimEnd()).Where(l => l.Length > 0).ToList();
                        foreach (var line in lines.Take(8)) r.NoteLine(line);
                        if (lines.Count > 8) r.Line($"and {lines.Count - 8} more lines", AskTone.Muted);
                        if (g.Entry.NotesEditedUtc is DateTime edited) r.Line("Edited " + edited.ToLocalTime().ToString("MMM d, yyyy", CultureInfo.CurrentCulture) + ".", AskTone.Muted);
                    }
                    if (g.Entry.Journal is { Count: > 0 } journal)
                    {
                        // The journal: the pinned entry, then the newest, three in all, each with its date and hours played.
                        var shown = journal.OrderByDescending(e => e.IsPinned).ThenByDescending(e => e.CreatedUtc).Take(3).ToList();
                        r.Line(journal.Count == 1 ? "Journal, 1 entry:" : $"Journal, {journal.Count} entries:", AskTone.Muted);
                        foreach (var entry in shown)
                        {
                            string hours = entry.PlayedMinutes is long m and > 0 ? $" · {GameEntry.FormatPlaytime(m)} played" : string.Empty;
                            string pinned = entry.IsPinned ? "Pinned · " : string.Empty;
                            r.NoteLine($"{pinned}{entry.CreatedUtc.ToLocalTime().ToString("MMM d", CultureInfo.CurrentCulture)}{hours}: {entry.Text.Replace("\r\n", " ").Replace('\n', ' ')}");
                        }
                        if (journal.Count > shown.Count) r.Line($"and {journal.Count - shown.Count} more in Game Details", AskTone.Muted);
                    }
                    if (!g.Entry.HasNotes) r.Line("Open its Game Details and choose Notes to add one: mods, save locations, settings that worked, or a journal entry on where you got to.");
                    r.Button("Play", () => { p.Host.Play(g, false); return AskReply.Status($"Starting {g.Name}").Also(x => x.ClosePanel = true); });
                    return r.Also(x => x.Subject = g);
                }, $"notes {g.Name}", g, Glyphs.QuickNote)),
        };
        yield return new AskCommand
        {
            Id = "game.edit", Words = ["edit", "configure"], Also = ["game", "settings", "identity", "artwork", "launch", "profile", "display", "scripts", "sound"], Game = AskNeed.Required,
            Build = p => ForEachGame(p, g =>
            {
                // "launch" reaches here as "play" (AskText's synonyms).
                string section = p.Words.Contains("artwork") ? "Artwork" : p.Words.Contains("launch") || p.Words.Contains("play") ? "Launch" : p.Words.Contains("profile") ? "Performance"
                    : p.Words.Contains("sound") ? "Sound" : p.Words.Contains("display") ? "Display" : p.Words.Contains("scripts") ? "Scripts" : "Identity";
                return Go($"game.edit|{g.Named.Id}|{section}", $"Edit {g.Name}", "Edit Game › " + section, () => { p.Host.EditGame(g, section); return Went(g.Name, "Edit Game"); },
                    $"edit {g.Name}", g, Glyphs.Edit);
            }),
        };
        yield return Toggle("game.favorite", ["favorite", "unfavorite", "star"], "Favorite", g => g.Entry.IsFavorite, "ToggleFavoriteCommand", Glyphs.FavoriteStar, unWord: "unfavorite");
        yield return Toggle("game.hide", ["hide", "unhide"], "Hidden", g => g.Entry.IsHidden, "ToggleHiddenCommand", Glyphs.Hide, unWord: "unhide", land: "hidden");

        yield return new AskCommand
        {
            Id = "game.profile", Words = ["profile", "optimized", "aggressive"], Values = ProfileValues, Game = AskNeed.Required, Also = ["tier", "mode", "put", "on", "apply"],
            Build = p => ForEachGame(p, g =>
            {
                // Asked ("is hades on aggressive?"), or told not to ("don't put hades on aggressive" is "… aggressive off"): how it is, nothing changed.
                bool unsure = p.Asking || p.Value == "off" && p.Words.Any(w => w is "optimized" or "aggressive");
                string? v = unsure ? null : p.Value ?? (p.Words.Contains("optimized") ? "optimized" : p.Words.Contains("aggressive") ? "aggressive" : null);
                AskItem SetTo(string value)
                {
                    var to = ProfileOf(value);
                    return SetGameValue(p, g, "game.profile", value, "Performance profile", "Performance", g.Entry.PerformanceProfile.ToString(), to.ToString(),
                        () => g.Entry.PerformanceProfile == to,
                        () => { var was = g.Entry.PerformanceProfile; Exec(g.Command("SetProfileCommand"), to); return () => Exec(g.Command("SetProfileCommand"), was); },
                        "Applied from its next launch, and put back when it exits.", $"profile {value} {g.Name}", Others);
                }
                void Others(AskReply r)
                {
                    ChoiceButtons(r, new[] { "off", "optimized", "aggressive" }.Where(x => ProfileOf(x) != g.Entry.PerformanceProfile)
                        .Select(x => ("Switch to " + ProfileOf(x), SetTo(x))));
                    HelpAt(r, p.Host, "profiles/overview", "Optimized versus Aggressive");
                }
                return v == null ? ProfileAnswer(p.Host, g, Others) : SetTo(v);
            }),
        };
        yield return new AskCommand
        {
            Id = "game.cores", Words = ["cores", "affinity", "vcache", "pcores", "ccd"], Values = CoreValues, Game = AskNeed.Required,
            Build = p => ForEachGame(p, g =>
            {
                string? v = p.Asking ? null : p.Value ?? (p.Words.Contains("vcache") ? "vcache" : p.Words.Contains("pcores") ? "pcores" : p.Words.Contains("ccd") ? "ccd" : null);
                // Which cores there are to choose depends on the processor, so they are chosen on the page; Help says which.
                void Others(AskReply r) => HelpAt(r, p.Host, "profiles/cpu_affinity");
                if (v == null) return Answer($"game.cores?|{g.Named.Id}", $"{g.Name}'s CPU cores: {CoresLabel(g.Entry.CpuAffinity)}", "Answer",
                    () => AskReply.Setting(g.Name + " › Performance", $"{g.Name} runs on: {CoresLabel(g.Entry.CpuAffinity)}").Open(() => p.Host.EditGame(g, "Cores")).Also(Others),
                    $"cores {g.Name}", g);
                var to = CoresOf(v);
                return SetGameValue(p, g, "game.cores", v, "CPU cores", "Performance", CoresLabel(g.Entry.CpuAffinity), CoresLabel(to),
                    () => g.Entry.CpuAffinity == to,
                    () => { var was = g.Entry.CpuAffinity; Exec(g.Command("SetCpuAffinityCommand"), to); return () => Exec(g.Command("SetCpuAffinityCommand"), was); },
                    "The game's processes use these cores from its next launch.", $"cores {v} {g.Name}", Others, "cores");
            }),
        };
        yield return HdrCommand("game.hdr", "hdr", "HDR", g => g.Entry.Hdr, (g, m) => g.Entry.Hdr = m, auto: false);
        yield return HdrCommand("game.autohdr", "autohdr", "Auto HDR", g => g.Entry.AutoHdr, (g, m) => g.Entry.AutoHdr = m, auto: true);

        yield return GameSwitch("game.dlss", ["dlss"], "DLSS Override", g => g.Card is ViewModels.GameCardViewModel c && c.DlssOverrideOn, "ToggleDlssOverrideCommand", "Performance", "dlss",
            "Uses the newest DLSS files for this game through the NVIDIA driver. Turning it on searches the game's folder first.", "dlss/override",
            settled: g => (g.Card as ViewModels.GameCardViewModel)?.DlssOverrideSettled());
        yield return GameSwitch("game.admin", ["admin", "elevated"], "Run as administrator", g => g.Entry.RunAsAdmin, "ToggleRunAsAdminCommand", "Launch", "admin",
            "Windows asks for permission each time the game starts.", "library/launch", "Run as Administrator", onWith: "play");
        yield return GameSwitch("game.closelauncher", ["closelauncher"], "Close the launcher after the game", g => g.Entry.CloseLauncherOnExit, "ToggleCloseLauncherCommand", "Launch", "closelauncher",
            "When the game exits, its store's launcher is closed too.", "library/launch", "Launcher options");

        // While playing: about the running game unless another is named.
        // Null while it is that way already: "suspend" never resumes, nor "resume" suspends.
        yield return RunningCommand("game.suspend", ["suspend", "resume"], (g, p) =>
            p.Words.Contains("resume") != g.IsSuspended ? null : g.IsSuspended ? $"Resume {g.Name}" : $"Suspend {g.Name}", confirm: false);
        yield return RunningCommand("game.close", ["close"], (g, p) => $"Close {g.Name}", confirm: false);
        yield return RunningCommand("game.forceclose", ["force"], (g, p) => $"Force close {g.Name}", confirm: true);
        yield return RunningCommand("game.putback", ["putback", "restore"], (g, p) => $"Put back {g.Name}'s settings now", confirm: false);

        yield return GameAction("game.folder", ["folder", "location", "directory", "files"], "OpenFolderCommand", g => $"Open {g.Name}'s folder", "File Explorer", Never: g => g.Words.Contains("verify"));
        yield return GameAction("game.store", ["store", "shop"], "OpenStoreCommand", g => $"{g.Name}'s store page", "Browser");
        yield return GameAction("game.steam", ["steam"], "OpenInSteamLibraryCommand", g => $"Open {g.Name} in Steam", "Steam");
        yield return GameAction("game.wiki", ["pcgamingwiki", "wiki"], "OpenPcGamingWikiCommand", g => $"{g.Name} on PCGamingWiki", "Browser");
        yield return GameAction("game.verify", ["verify", "repair", "integrity"], "VerifyFilesCommand", g => $"Verify {g.Name}'s files", "Steam");
        yield return GameAction("game.refresh", ["refresh", "redownload", "reload", "metadata"], "RefreshMetadataCommand", g => $"Refresh {g.Name}'s poster and info", "Do", tier: AskTier.Do);
        yield return GameAction("game.shortcut", ["shortcut"], "CreateShortcutCommand", g => $"Desktop shortcut for {g.Name}", "Do", tier: AskTier.Do,
            Never: p => p.Words.Any(w => w is "remove" or "delete"));
        yield return GameAction("game.rename", ["rename"], "RenameCommand", g => $"Rename {g.Name}", "Opens the rename box");
        yield return GameAction("game.category", ["category", "categories", "genre"], "ChangeCategoryCommand", g => $"Change {g.Name}'s category", "Opens the category box",
            Never: p => p.Words.Contains("tabs"));
        yield return GameAction("game.collections", ["collection", "collections"], "ChangeCollectionsCommand", g => $"Change {g.Name}'s collections", "Opens the collections box");
        yield return GameAction("game.match", ["match", "rematch"], "ChangeMatchCommand", g => $"Change {g.Name}'s online match", "Opens the match picker");
        yield return GameAction("game.appid", ["appid", "id"], "EditSteamAppIdCommand", g => $"Set {g.Name}'s Steam App ID", "Opens the ID box", Never: p => !p.Words.Contains("steam") && !p.Words.Contains("appid"));
        yield return GameAction("game.icon", ["icon"], "ChangeIconCommand", g => $"Change {g.Name}'s icon", "Opens the picture picker");
        yield return GameAction("game.cover", ["poster", "cover", "art", "artwork"], "ChangeCoverCommand", g => $"Change {g.Name}'s poster", "Opens the picture picker",
            Never: p => p.Words.Contains("refresh") || p.Words.Contains("edit"));
        yield return GameAction("game.locate", ["locate", "relocate", "exe", "executable"], "RelocateCommand", g => $"Locate {g.Name}'s executable", "Opens the file picker");

        // Reset to Defaults: the card's own command, which asks first naming what would change, then offers Undo.
        yield return new AskCommand
        {
            Id = "game.reset", Words = ["reset", "defaults"], Also = ["settings", "default", "game", "restore", "back"], Game = AskNeed.Required,
            Build = p => ForEachGame(p, g =>
            {
                var cmd = g.Command("ResetSettingsCommand");
                if (cmd == null || !cmd.CanExecute(null)) return null;
                return new AskItem
                {
                    Key = $"game.reset|{g.Named.Id}", Title = $"Reset {g.Name}'s settings to defaults", Detail = "Asks first", Tier = AskTier.Go,
                    Group = "Commands", Subject = g, Glyph = GlyphSettings, Phrase = $"reset {g.Name}",
                    Run = () => { Exec(cmd); return AskReply.Status($"Reset to Defaults for {g.Name}").Also(r => r.ClosePanel = true); },
                };
            }),
        };

        yield return new AskCommand
        {
            Id = "game.copysettings", Words = ["copysettings", "copy"], Also = ["settings", "setup", "from", "to", "into", "onto", "another", "other", "game"], Game = AskNeed.Required,
            Build = CopySettingsItems,
        };

        yield return new AskCommand
        {
            Id = "game.remove", Words = ["remove", "delete", "uninstall"], Also = ["library", "game"], Game = AskNeed.Required,
            // "remove doom from favorites", "delete doom's journal": something of the game's, never the game.
            Build = p => p.Words.Any(PartOfAGame.Contains) ? [] : ForEachGame(p, g => Confirm($"game.remove|{g.Named.Id}", $"Remove {g.Name} from the Library", "Confirm",
                () => AskReply.Game(g.Name, $"Remove {g.Name} from the Library?").Line("Only TrayTrigger's entry goes: the game stays installed. Undo is offered for a few seconds, as from its menu.").Also(r => r.ConfirmLabel = "Remove"),
                () =>
                {
                    bool removed = p.Host.RemoveGame(g);
                    var reply = AskReply.FromRecords("Library", removed ? $"{g.Name} is removed from the Library" : $"{g.Name} wasn't removed").Open(GoTo(p.Host, "page.Library"));
                    reply.JustDid = true;
                    reply.Failed = !removed;
                    return removed ? reply.Line("Use Undo in the Library's bar to bring it back.") : reply;
                },
                $"remove {g.Name}", g, Glyphs.Delete)),
        };

        yield return EditSection("game.display", ["display", "resolution", "refresh", "hz", "dim", "mouse", "wrongmonitor", "primary", "main"], "Display", "Display settings",
            byWord: [("main", "maindisplay"), ("primary", "maindisplay")]);
        yield return EditSection("game.sound", ["sound", "microphone", "wrongsound", "output", "input"], "Display", "Sound output and microphone", "Sound");
        yield return EditSection("game.scripts", ["script", "scripts", "powershell", "prelaunch", "postexit", "console"], "Scripts", "Scripts",
            byWord: [("hidden", "scriptoptions"), ("hide", "scriptoptions"), ("console", "scriptoptions"), ("wait", "scriptoptions"), ("cancel", "scriptoptions"), ("default", "scriptoptions")],
            why: "Its scripts run before the game starts and after it exits.");
        yield return EditSection("game.badge", ["badge"], "Identity", "Steam or Local badge", "badge",
            why: "The badge is cosmetic: it doesn't change how the game starts.");
        yield return EditSection("game.convert", ["convert"], "Launch", "Convert to a local game", "howitstarts",
            why: "Convert to Local Game starts it from its executable, without its launcher.");
        yield return EditSection("game.banner", ["banner", "hero"], "Artwork", "Hero banner", "artwork", why: "Choose a picture there, or use the automatic one.");
        yield return EditSection("game.launch", ["arguments", "args", "parameters", "working", "launchdirectly", "store", "steamclient"], "Launch", "How it starts",
            byWord: [("launchdirectly", "howitstarts"), ("store", "howitstarts"), ("steamclient", "steamclient")], why: "How it starts: through its launcher or the executable, with its folder and arguments.");
    }

    /// <summary>What a game has that "remove" or "delete" can be said of instead of the game, as folded.</summary>
    private static readonly HashSet<string> PartOfAGame = new(StringComparer.Ordinal)
    {
        "favorite", "hide", "shortcut", "collection", "collections", "category", "categories", "journal", "note", "notes", "settings", "profile", "script", "scripts",
        "poster", "cover", "art", "artwork", "icon", "banner", "hero", "playstats", "time", "howlong", "history", "screenshot", "screenshots", "hdr", "autohdr", "dlss",
        "admin", "hotkey", "save", "saves", "files", "folder", "mods", "cache", "shadercache",
    };

    /// <summary>
    /// "copy settings to doom", "copy settings from forza to doom", "copy doom's settings to hades": Copy Settings' box for
    /// the game copied to, with the other game picked. The box is where it is chosen what to copy; nothing is copied here.
    /// </summary>
    private static IEnumerable<AskItem> CopySettingsItems(AskParse p)
    {
        if (ReadCopy(p) is not { } read) return [];
        var pairs = read.To.SelectMany(to => read.From.Count == 0 ? [(To: to, From: (AskGame?)null)]
                : read.From.Where(from => from.Named.Id != to.Named.Id).Select(from => (To: to, From: (AskGame?)from)))
            .Take(4).ToList();
        var items = new List<AskItem>();
        foreach (var (to, from) in pairs)
        {
            var cmd = to.Command("CopySettingsCommand");
            if (cmd == null || !cmd.CanExecute(null)) continue;
            string key = $"game.copysettings|{to.Named.Id}|{from?.Named.Id}";
            string phrase = from == null ? $"copy settings to {to.Name}" : $"copy settings from {from.Name} to {to.Name}";
            var item = from != null && !GameSettingsCopy.HasSomethingToCopy(from.Entry, to.Entry)
                ? Answer(key, $"{from.Name} has no settings to copy to {to.Name}", "Nothing to copy",
                    () => AskReply.Game(to.Name, $"{from.Name} has nothing to copy to {to.Name}").Line("It has nothing set, or is set up the same way."), phrase, to)
                : new AskItem
                {
                    Key = key, Title = from == null ? $"Copy settings to {to.Name}" : $"Copy settings from {from.Name} to {to.Name}",
                    Detail = "Opens the box to choose what to copy", Tier = AskTier.Go, Group = "Commands", Subject = to, Glyph = Glyphs.Copy, Phrase = phrase,
                    Run = () => { Exec(cmd, from?.Named.Id); return AskReply.Status($"Copy Settings for {to.Name}").Also(r => r.ClosePanel = true); },
                };
            item.Score = 0.98;
            items.Add(item);
        }
        if (items.Count < 2) return items;
        return items.Select(i =>
        {
            var tie = i.With(group: "Did you mean");
            tie.Score = AskEngine.Confident - 0.02;
            return tie;
        });
    }

    /// <summary>
    /// The games named after "from" and after "to" (each more than one only for a tie). A name can hold those words itself
    /// ("Close to the Sun"), so every place they stand is tried and the reading that names games best is kept. With only
    /// one named or none, the game whose page is open is the one copied to. Null: this isn't about copying settings.
    /// </summary>
    private static (List<AskGame> From, List<AskGame> To)? ReadCopy(AskParse p)
    {
        var words = AskText.Clean(p.Text).Split(' ', StringSplitOptions.RemoveEmptyEntries);
        int copy = Array.IndexOf(words, "copy");
        if (copy < 0 || p.Asking || !words.Any(w => w is "settings" or "setting" or "setup")) return null;
        words = words[(copy + 1)..].Where(w => w is not ("settings" or "setting" or "setup" or "all" or "my")).ToArray();

        static bool IsTo(string w) => w is "to" or "into" or "onto";
        (List<AskGame> Games, double Score) Named(string[] name, bool last)
        {
            if (name.Length == 0) return ([], 0);
            if (name is ["this"] or ["this", "game"] or ["it"]) return p.Context.GameNow(p.Host, asked: name is ["it"]) is { } here ? ([here], 1) : ([], 0);
            if (name.All(w => AskText.IsStop(w) || w is "game" or "games" or "another" or "other")) return ([], 0);
            var best = AskNames.Best(AskNames.Match(name, p.Host.Games.Select(g => g.Named), partial: last && p.Partial));
            return best.Count == 0 ? ([], 0) : (best.Select(m => p.Host.Games.First(g => g.Named.Id == m.Item.Id)).ToList(), best[0].Score);
        }

        var top = (From: new List<AskGame>(), To: new List<AskGame>(), Score: 0.0);
        void Try(string[] from, string[] to, bool toLast)
        {
            var (f, fs) = Named(from, !toLast);
            var (t, ts) = Named(to, toLast);
            // Words that name no game make this the wrong place to split, or a game that isn't in the library.
            if ((from.Length > 0 && f.Count == 0) || (to.Length > 0 && t.Count == 0)) return;
            if (fs + ts > top.Score) top = (f, t, fs + ts);
        }
        for (int i = 0; i < words.Length; i++)
        {
            if (words[i] == "from")
            {
                Try(words[(i + 1)..], words[..i].SkipWhile(IsTo).ToArray(), toLast: false);
                for (int j = i + 1; j < words.Length; j++) if (IsTo(words[j])) Try(words[(i + 1)..j], words[(j + 1)..], toLast: true);
            }
            else if (IsTo(words[i])) Try(words[..i], words[(i + 1)..], toLast: true);
        }
        if (top.To.Count == 0 && p.Context.GameNow(p.Host, asked: false) is { } open && (top.From.Count > 0 || words.All(w => IsTo(w) || w is "from" or "another" or "other" or "game" or "a"))) top.To = [open];
        return top.To.Count == 0 ? null : (top.From, top.To);
    }

    private static AskReply Went(string what, string where) => AskReply.Status($"Opened {what} in {where}").Also(r => r.ClosePanel = true);

    internal static AskItem PlayItem(IAskHost host, AskGame g, bool withoutChanges) => new()
    {
        Key = (withoutChanges ? "game.playwithout|" : "game.play|") + g.Named.Id,
        Title = withoutChanges ? $"Play {g.Name} without changes" : $"Play {g.Name}",
        Detail = g.IsRunning ? "Running" : g.Entry.PlatformLabel,
        Tier = AskTier.Do, Group = "Commands", Glyph = GlyphPlay, Subject = g,
        Phrase = (withoutChanges ? "play without changes " : "play ") + g.Name,
        Repeat = new AskRepeat(withoutChanges ? "game.playwithout" : "game.play", null, null),
        Run = () =>
        {
            host.Play(g, withoutChanges);
            return AskReply.Status(withoutChanges ? $"Starting {g.Name} without changes" : $"Starting {g.Name}")
                .Also(r => { r.ClosePanel = true; r.Subject = g; });
        },
    };

    private static AskItem PreviewItem(AskParse p, AskGame g) => Answer($"game.preview|{g.Named.Id}", $"What playing {g.Name} changes", "Preview",
        () => AskPreview.For(p.Host, g), $"preview {g.Name}", g, Glyphs.View);

    private static AskItem ProfileAnswer(IAskHost host, AskGame g, Action<AskReply> others) => Answer($"game.profile?|{g.Named.Id}", $"{g.Name}'s profile: {g.Entry.PerformanceProfile}", "Answer",
        () => AskReply.Setting(g.Name + " › Performance", $"{g.Name} uses the {g.Entry.PerformanceProfile} profile")
            .Open(() => host.EditGame(g, "Performance")).Also(others), $"profile {g.Name}", g);

    /// <summary>
    /// A setting's other choices as buttons (docs/search-standard.md), never words to type: the one other as its own button
    /// (Turn On), two or more behind Change, which shows them in the reply's place so the row keeps to three actions. Each
    /// does what typing it does: a change to a game or Windows shows its card to confirm first.
    /// </summary>
    internal static void ChoiceButtons(AskReply r, IEnumerable<(string Label, AskItem Item)> choices)
    {
        var all = choices.ToList();
        if (all.Count == 1) r.Button(all[0].Label, () => Press(all[0].Item), stay: true);
        else if (all.Count > 1)
            r.Button("Change", () =>
            {
                var pick = r.OpenedOut();
                pick.Buttons.Clear();
                foreach (var (label, item) in all) pick.Button(label, () => Press(item), stay: true);
                return pick;
            }, stay: true);

        static AskReply? Press(AskItem item) => item.Tier == AskTier.Confirm && item.Preview != null
            ? item.Preview().Also(x => x.Button(x.ConfirmLabel, item.Run!))
            : item.Run!();
    }

    /// <summary>A game's HDR or Auto HDR choices other than the one it has, as its answer's buttons.</summary>
    private static IEnumerable<(string Label, HdrMode Mode)> OtherHdr(HdrMode now) =>
        new[] { ("Turn On", HdrMode.On), ("Turn Off", HdrMode.Off), ("Follow Its Profile", HdrMode.ProfileDefault) }.Where(x => x.Item2 != now);

    private static IEnumerable<AskItem> RandomGame(AskParse p)
    {
        var pool = p.Host.Games.Where(g => !g.Entry.IsHidden && g.IsInstalled).ToList();
        string filter = string.Join(' ', p.Leftover.Where(w => w is not "play" and not "game" and not "random"));
        // "play something co-op": what the game's store listing says it supports, for the games with one.
        if (filter is "coop" or "multiplayer" or "controller")
        {
            string fact = filter;
            pool = pool.Where(g => Has(p.Host, g, fact)).ToList();
            filter = FactName(fact);
        }
        else if (filter.Length > 0)
        {
            pool = pool.Where(g => Matches(g.Entry.Category, filter) || g.Entry.ExtraCategories.Any(c => Matches(c, filter)) || g.Entry.Collections.Any(c => Matches(c, filter))).ToList();
            if (pool.Count == 0) yield break;
        }
        if (pool.Count == 0) yield break;
        var pick = pool[Random.Shared.Next(pool.Count)];
        // Asked ("is there something to play?"): a suggestion, with Play as its own link. A question never starts a game.
        if (p.Asking)
        {
            var answer = Answer("game.random?", $"How about {pick.Name}?", $"Picked from {EnglishText.Count(pool.Count, "game")}",
                () => AskReply.Game(pick.Name, $"{pick.Name}, picked at random")
                    .Line($"Picked from {EnglishText.Count(pool.Count, "game")}.")
                    .Open(() => p.Host.OpenDetails(pick))
                    .Button("Play", () => PlayItem(p.Host, pick, false).Run!())
                    .Also(r => r.Subject = pick), "anything to play?", pick, Glyphs.Shuffle);
            answer.Score = 0.9;
            yield return answer;
            yield break;
        }
        p.Leftover = []; // the words left were what to pick from
        yield return new AskItem
        {
            Key = "game.random", Title = $"Play something{(filter.Length > 0 ? " " + filter : string.Empty)}: {pick.Name}", Detail = $"Picked from {EnglishText.Count(pool.Count, "game")}",
            Tier = AskTier.Do, Group = "Commands", Glyph = Glyphs.Shuffle, Subject = pick, Phrase = "play something", Score = 0.9,
            Run = PlayItem(p.Host, pick, false).Run,
        };
    }

    private static bool Matches(string? text, string filter) => text != null && AskText.Clean(text).Contains(filter, StringComparison.Ordinal);

    private static AskCommand Toggle(string id, string[] words, string what, Func<AskGame, bool> isOn, string command, string glyph, string unWord, string? land = null) => new()
    {
        Id = id, Words = words, OnOff = true, Game = AskNeed.Required, Also = SwitchSaid,
        Build = p => ForEachGame(p, g =>
        {
            // Hidden has its own row in Edit Game; a favorite is the heart at the top of Game Details.
            void Show() { if (land != null) p.Host.EditGame(g, land); else p.Host.OpenDetails(g); }
            // Asked ("is hades hidden?"): how it is, nothing changed.
            if (p.Asking && p.On == null)
                return Answer($"{id}?|{g.Named.Id}", $"{g.Name}: {what} is {OnOff(isOn(g))}", "Answer", () => AskReply.Game(g.Name, $"{g.Name} {State(what, isOn(g))}").Open(Show), $"is {g.Name} {(land != null ? "hidden" : "a favorite")}", g);
            bool target = SwitchedTo(p, unWord);
            if (isOn(g) == target)
                return Answer($"{id}?|{g.Named.Id}", $"{g.Name}: {what} is already {OnOff(target)}", "Answer", () => AskReply.Game(g.Name, $"{g.Name} already {State(what, target)}").Open(Show), $"is {g.Name} {(land != null ? "hidden" : "a favorite")}", g);
            string title = what == "Hidden" ? (target ? $"Hide {g.Name}" : $"Unhide {g.Name}") : (target ? $"Favorite {g.Name}" : $"Unfavorite {g.Name}");
            return Do($"{id}|{g.Named.Id}|{target}", title, "Do", () =>
            {
                // The command turns it round, so only while it isn't already so: a button on an older reply may be pressed after it changed elsewhere.
                bool did = isOn(g) != target && Exec(g.Command(command));
                if (isOn(g) != target) return AskReply.Game(g.Name, $"{g.Name} still {State(what, !target)}").Open(Show).Also(r => { r.JustDid = true; r.Failed = true; r.Subject = g; });
                return AskReply.Game(g.Name, $"{g.Name} {State(what, target)} now").Open(Show).Also(r =>
                {
                    r.Subject = g;
                    if (!did) { r.JustDid = true; return; }
                    r.Undo = () => { if (isOn(g) == target) Exec(g.Command(command)); };
                    r.UndoText = title;
                });
            }, $"{(target ? words[0] : unWord)} {g.Name}", g, glyph, repeat: new AskRepeat(id, null, target));
        }),
    };

    /// <summary>The words a favorite or hide is said with that say nothing more: "add doom to my favorites", "take hades off the favorites list".</summary>
    private static readonly string[] SwitchSaid = ["game", "tool", "add", "mark", "put", "as", "list", "from", "remove", "delete", "take", "out", "library"];

    /// <summary>What a favorite or hide is to be: "unhide" and "remove … from favorites" take it off, and a "don't" said of either puts it on.</summary>
    private static bool SwitchedTo(AskParse p, string unWord) =>
        p.Words.Any(w => w == unWord || w is "remove" or "delete") ? p.On == false : !p.Words.Contains("take") && (p.On ?? true);

    /// <summary>"is hidden", "isn't a favorite": how a game's switch reads in a sentence.</summary>
    private static string State(string what, bool on) => what switch
    {
        "Hidden" => on ? "is hidden" : "isn't hidden",
        "Favorite" => on ? "is a favorite" : "isn't a favorite",
        _ => $"has {what} {OnOff(on)}",
    };

    /// <summary>
    /// A per-game value set through its card, with the confirm card saying from what to what. <paramref name="section"/>: Edit
    /// Game's tab it is on; <paramref name="land"/>: the setting Show Setting lands on there (LandingFor), when not the tab's first card.
    /// </summary>
    private static AskItem SetGameValue(AskParse p, AskGame g, string id, string value, string what, string? section, string from, string to,
        Func<bool> already, Func<Action> apply, string note, string phrase, Action<AskReply>? others = null, string? land = null,
        Func<System.Threading.Tasks.Task<string>?>? settled = null)
    {
        string where = g.Name + " › " + (section ?? "Edit Game");
        // Already as asked: the same answer as asking how it is, with the same buttons (its other choices).
        if (already())
            return Answer($"{id}?|{g.Named.Id}|{value}", $"{g.Name}: {what} is already {to}", "Answer",
                () => AskReply.Setting(where, $"{what} is already {to} for {g.Name}").Open(() => p.Host.EditGame(g, land ?? section)).Also(r => others?.Invoke(r)), phrase, g);
        string title = $"{what} {to} for {g.Name}";
        // Made at once, as the game's settings page does: no confirm, no Undo; its other choices stay on the card to switch back.
        return Do($"{id}|{g.Named.Id}|{value}", title, "Do", () =>
            {
                apply();
                // A change that takes a while (the DLSS Override searches the game's folder): said once it is done, with why if it isn't.
                if (settled?.Invoke() is { } later)
                {
                    var waiting = AskReply.Status($"Turning {what} {to} for {g.Name}...");
                    waiting.Replaces = true;
                    waiting.Subject = g;
                    waiting.Then = async () => Result(await later);
                    return waiting;
                }
                return Result();

                AskReply Result(string problem = "")
                {
                    bool done = already();
                    var reply = AskReply.Setting(where, done ? $"{what} is now {to} for {g.Name}" : $"{what} didn't change for {g.Name}").Open(() => p.Host.EditGame(g, land ?? section));
                    if (done) reply.Line(note);
                    else
                    {
                        reply.Failed = true;
                        if (problem.Length > 0) reply.Line(problem, AskTone.Warn);
                    }
                    return reply.Also(r => { r.JustDid = true; r.Replaces = true; r.Subject = g; others?.Invoke(r); });
                }
            }, phrase, g, GlyphSettings, repeat: new AskRepeat(id, value, value.ToLowerInvariant() switch { "on" => true, "off" => false, _ => null }));
    }

    /// <summary>"follows its profile", "is on": an HDR setting in a sentence.</summary>
    private static string HdrState(HdrMode mode) => mode switch { HdrMode.On => "is on", HdrMode.Off => "is off", _ => "follows its profile" };

    private static AskCommand HdrCommand(string id, string word, string what, Func<AskGame, HdrMode> get, Action<AskGame, HdrMode> set, bool auto) => new()
    {
        Id = id, Words = [word], OnOff = true, Values = HdrValues, Game = AskNeed.Required,
        Build = p => ForEachGame(p, g =>
        {
            if (!auto && p.Words.Contains("autohdr")) return null;
            HdrMode? to = p.On is bool on ? (on ? HdrMode.On : HdrMode.Off) : p.Value != null && !p.Asking ? HdrMode.ProfileDefault : null;
            if (to is not HdrMode asked)
                return Answer($"{id}?|{g.Named.Id}", $"{g.Name}'s {what}: {HdrLabel(get(g))}", "Answer",
                    () => AskReply.Setting(g.Name + " › Performance", $"{what} {HdrState(get(g))} for {g.Name}").Line("TrayTrigger switches it while the game runs and puts it back after.")
                        .Open(() => p.Host.EditGame(g, auto ? "autohdr" : "hdr")).Also(Others), $"{word} {g.Name}", g);
            return SetTo(asked);

            void Others(AskReply r)
            {
                ChoiceButtons(r, OtherHdr(get(g)).Select(x => (x.Label, SetTo(x.Mode))));
                HelpAt(r, p.Host, auto ? "profiles/auto_hdr" : "profiles/hdr", "Per game");
            }

            AskItem SetTo(HdrMode mode) => SetGameValue(p, g, id, mode.ToString(), what, "Performance", HdrLabel(get(g)), HdrLabel(mode), () => get(g) == mode,
                () =>
                {
                    var was = get(g);
                    set(g, mode);
                    if (auto) PerformanceActivity.AutoHdrGameChanged(g.Entry, was, mode); else PerformanceActivity.GameChanged(g.Entry, was, mode);
                    p.Host.SaveGame(g);
                    // Undone, it is logged as the change was, so Activity doesn't keep showing what no longer applies.
                    return () =>
                    {
                        set(g, was);
                        if (auto) PerformanceActivity.AutoHdrGameChanged(g.Entry, mode, was); else PerformanceActivity.GameChanged(g.Entry, mode, was);
                        p.Host.SaveGame(g);
                    };
                },
                auto ? "Windows' Auto HDR, switched while the game runs and put back after." : "Your display's HDR, switched while the game runs and put back after.",
                $"{word} {(mode == HdrMode.ProfileDefault ? "default" : OnOff(mode == HdrMode.On))} {g.Name}", Others, auto ? "autohdr" : "hdr");
        }),
    };

    private static AskCommand GameSwitch(string id, string[] words, string what, Func<AskGame, bool> isOn, string command, string tab, string land, string note, string help, string heading = "",
        Func<AskGame, System.Threading.Tasks.Task<string>?>? settled = null, string? onWith = null) => new()
    {
        // onWith: a word that says it is wanted, without an "on" ("run doom as admin").
        Id = id, Words = words, OnOff = true, Game = AskNeed.Required, Also = onWith == null ? [] : [onWith],
        Build = p => ForEachGame(p, g =>
        {
            AskItem SetTo(bool target) => SetGameValue(p, g, id, OnOff(target), what, tab, OnOff(isOn(g)), OnOff(target), () => isOn(g) == target,
                // The command turns it round, so only while it isn't already so: a button on an older reply may be pressed after it changed elsewhere.
                () => { if (isOn(g) != target) Exec(g.Command(command)); return () => { if (isOn(g) == target) Exec(g.Command(command)); }; }, note, $"{words[0]} {OnOff(target)} {g.Name}", Others, land,
                settled == null ? null : () => settled(g));
            void Others(AskReply r)
            {
                ChoiceButtons(r, [(isOn(g) ? "Turn Off" : "Turn On", SetTo(!isOn(g)))]);
                HelpAt(r, p.Host, help, heading);
            }
            if ((p.On ?? (onWith != null && !p.Asking && p.Words.Contains(onWith) ? true : null)) is not bool asked)
                return Answer($"{id}?|{g.Named.Id}", $"{g.Name}: {what} is {OnOff(isOn(g))}", "Answer",
                    () => AskReply.Setting(g.Name + " › " + tab, $"{what} is {OnOff(isOn(g))} for {g.Name}").Open(() => p.Host.EditGame(g, land)).Also(Others), $"{words[0]} {g.Name}", g);
            return SetTo(asked);
        }),
    };

    /// <param name="title">What the line does; null when the game is that way already.</param>
    /// <param name="confirm">It loses unsaved progress, so its card always waits for a yes.</param>
    private static AskCommand RunningCommand(string id, string[] words, Func<AskGame, AskParse, string?> title, bool confirm) => new()
    {
        Id = id, Words = words, Also = ["game", "now", "running", "close", "settings"], Game = AskNeed.Optional,
        Build = p =>
        {
            if (id == "game.close" && p.Words.Contains("force")) return [];
            bool named = GamesOf(p).Count > 0;
            var games = named ? GamesOf(p) : p.Context.Running is { } r ? [r] : [];
            if (p.Leftover.Count > 0 && !named) return [];
            // "close game", "put back now" with nothing running: said, rather than a line that only shares a word. By the whole
            // word, not "for" on the way to "forza".
            bool said = p.Words.Any(words.Contains);
            if (games.Count == 0 && said && !p.Host.Games.Any(g => g.IsRunning)
                && (p.Words.Contains("game") || id is "game.forceclose" or "game.suspend" || id == "game.putback" && p.Words.Contains("now")))
                return [Answer("now.running", "No game is running", "Now", () => AskReply.Smart("No game is running"), "what's running", null, GlyphPlay)];
            var running = games.Where(g => g.IsRunning).ToList();
            // "close" or "exit" on its own most likely means the panel: closing the running game it wasn't named for asks first.
            bool ask = confirm || (id == "game.close" && !named);
            var lines = running.Count == 0 || p.Asking ? [] : running.Select(g => title(g, p) is { } t ? RunningItem(p.Host, g, id, t, ask) : null).OfType<AskItem>().ToList();
            // Named, but not running ("close doom"), already that way ("resume doom") or only asked about ("should i close
            // doom"): how it is, when nothing more was said.
            if (lines.Count == 0)
                return !said || (!named && !p.Asking && running.Count == 0) || p.Leftover.Any(w => w != "off" && !AskText.Negates(w)) ? []
                    : named ? ForEachGame(p, g => HowItRuns(p.Host, g, id)) : games.Select(g => HowItRuns(p.Host, g, id));
            if (lines.Count > 1) return lines.Select(l => Tied(p, l, "game"));
            // More was said than closing it ("stop running doom as admin"): offered, waiting for a yes.
            return lines.Select(l => p.Leftover.Count > 0 && l.Tier == AskTier.Do ? l.Guessed(from: AskItemExtensions.Part) : l);
        },
    };

    /// <summary>The line that suspends or resumes, closes, force closes or puts back the settings of a running game.</summary>
    private static AskItem RunningItem(IAskHost host, AskGame g, string id, string title, bool ask)
    {
        string key = $"{id}|{g.Named.Id}", glyph = id == "game.suspend" ? Glyphs.Pause : Glyphs.Cancel;
        string phrase = id switch { "game.suspend" => g.IsSuspended ? "resume " : "suspend ", "game.close" => "close ", "game.forceclose" => "force close ", _ => "put back " } + g.Name;
        bool? suspend = id == "game.suspend" ? !g.IsSuspended : null;
        if (!ask) return Do(key, title, "Running", () => PressRunning(host, g, id, title, suspend), phrase, g, glyph);
        bool force = id == "game.forceclose";
        return Confirm(key, title, "Confirm",
            () => AskReply.Game(g.Name, title + "?")
                .Line(force ? "Unsaved progress in the game is lost. TrayTrigger then puts back its settings."
                    : "It's the game that's running. Unsaved progress may be lost; TrayTrigger then puts back its settings.", AskTone.Warn)
                .Also(x => x.ConfirmLabel = force ? "Force Close" : "Close It"),
            () => PressRunning(host, g, id, title, suspend), phrase, g, glyph);
    }

    /// <summary>
    /// Whether a game is running or suspended, with what can be done about it as buttons: for "is doom running", and for a
    /// command that is already so, has no running game to act on, or is only asked about ("should i close doom").
    /// </summary>
    /// <param name="id">The command asked about, whose button comes first; empty for the state alone.</param>
    private static AskItem HowItRuns(IAskHost host, AskGame g, string id = "")
    {
        string title = !g.IsRunning ? $"{g.Name} isn't running" : g.IsSuspended ? $"{g.Name} is suspended" : id == "game.suspend" ? $"{g.Name} is running, not suspended" : $"{g.Name} is running";
        return Answer($"now.running|{g.Named.Id}", title, "Now", () =>
        {
            var r = AskReply.Game(g.Name, title).Open(() => host.OpenDetails(g));
            r.Subject = g;
            if (!g.IsRunning)
            {
                if (id == "game.putback") r.Line("Its settings are put back when it exits, so nothing is waiting to be put back now.");
                return r.Button("Play", () => PlayItem(host, g, withoutChanges: false).Run!());
            }
            if (id is "game.close" or "game.forceclose" or "game.putback")
            {
                var (label, does) = id switch
                {
                    "game.close" => ("Close Game", $"Close {g.Name}"),
                    "game.forceclose" => ("Force Close Game", $"Force close {g.Name}"),
                    _ => ("Put Back Now", $"Put back {g.Name}'s settings now"),
                };
                ChoiceButtons(r, [(label, RunningItem(host, g, id, does, ask: id == "game.forceclose"))]);
            }
            else SuspendButton(r, host, g);
            return r.Button("What It Changed", () => AskPreview.For(host, g));
        }, $"is {g.Name} running", g, GlyphPlay);
    }

    /// <summary>Suspend or Resume, whichever it isn't.</summary>
    private static void SuspendButton(AskReply r, IAskHost host, AskGame g)
    {
        bool suspend = !g.IsSuspended;
        r.Button(suspend ? "Suspend" : "Resume", () => PressRunning(host, g, "game.suspend", $"{(suspend ? "Suspend" : "Resume")} {g.Name}", suspend));
    }

    /// <summary>
    /// Suspends or resumes, closes, force closes or puts back the settings of a running game, and says what came of it. Each
    /// finishes later and can be refused (a game with anti-cheat isn't suspended; one that asks to save stays open), so the
    /// reply waits for the Library's own word on it.
    /// </summary>
    /// <param name="suspend">What a suspend is to leave it as: its command turns it round, and it may have changed since the line was shown.</param>
    private static AskReply PressRunning(IAskHost host, AskGame g, string id, string title, bool? suspend = null)
    {
        string command = id switch { "game.suspend" => "ToggleSuspendCommand", "game.close" => "CloseGameCommand", _ => "PutBackSettingsCommand" };
        if (!g.IsRunning) return Result(new AskOutcome(false, $"{g.Name} isn't running any more."));
        if (suspend == g.IsSuspended) return Result(new AskOutcome(true, string.Empty), changed: false);
        bool pressed = id == "game.forceclose" ? host.ForceClose(g) : Exec(g.Command(command));
        if (!pressed) return Result(new AskOutcome(false, string.Empty));
        if (g.Settled() is not { } later) return Result(new AskOutcome(true, string.Empty));
        var waiting = AskReply.Status(id switch
        {
            "game.suspend" => suspend == true ? $"Suspending {g.Name}..." : $"Resuming {g.Name}...",
            "game.putback" => $"Putting back {g.Name}'s settings...",
            _ => $"Closing {g.Name}...",
        });
        waiting.Replaces = true;
        waiting.Subject = g;
        waiting.Then = async () => Result(await later);
        return waiting;

        AskReply Result(AskOutcome outcome, bool changed = true)
        {
            var reply = AskReply.Game(g.Name, (id, outcome.Done) switch
            {
                ("game.suspend", true) => suspend == true ? $"{g.Name} is suspended" : $"{g.Name} is running again",
                ("game.suspend", false) => suspend == true ? $"{g.Name} wasn't suspended" : $"{g.Name} wasn't resumed",
                ("game.putback", true) => $"{g.Name}'s settings are put back",
                ("game.putback", false) => $"{g.Name}'s settings weren't put back",
                ("game.forceclose", true) => $"{g.Name} was force closed",
                (_, true) => $"{g.Name} is closed",
                _ => $"{g.Name} wasn't closed",
            }).Open(() => host.OpenDetails(g));
            reply.JustDid = true;
            reply.Replaces = true;
            reply.Subject = g;
            reply.Failed = !outcome.Done;
            // The Library says why it couldn't; when it could, the title has said it.
            if (!outcome.Done && outcome.Message.Length > 0) reply.Line(outcome.Message, AskTone.Warn);
            if (outcome.Done && changed && suspend is bool left)
            {
                // Undo toggles back only while it is still as Ask left it (not resumed by the hotkey meanwhile).
                reply.Undo = () => { if (g.IsRunning && g.IsSuspended == left) Exec(g.Command(command)); };
                reply.UndoText = title;
            }
            return reply;
        }
    }

    private static AskCommand GameAction(string id, string[] words, string command, Func<AskGame, string> title, string detail,
        AskTier tier = AskTier.Go, Func<AskParse, bool>? Never = null) => new()
    {
        Id = id, Words = words, Also = ["open", "game", "page", "show", "change", "set", "info", "poster", "files"], Game = AskNeed.Required,
        Build = p => Never != null && Never(p) ? [] : ForEachGame(p, g =>
        {
            var cmd = g.Command(command);
            if (cmd == null || !cmd.CanExecute(null)) return null;
            string t = title(g);
            return new AskItem
            {
                Key = $"{id}|{g.Named.Id}", Title = t, Detail = detail, Tier = tier, Group = "Commands", Subject = g, Glyph = tier == AskTier.Do ? GlyphSettings : GlyphPage,
                Phrase = $"{words[0]} {g.Name}",
                Run = () => { Exec(cmd); return AskReply.Status(tier == AskTier.Go ? "Opened " + (t.StartsWith("Open ", StringComparison.Ordinal) ? t[5..] : t) : "Done: " + t).Also(r => r.ClosePanel = tier == AskTier.Go); },
            };
        }),
    };

    /// <param name="field">Where in the tab it lands, when that isn't the tab's first card ("Sound" in Display).</param>
    /// <param name="byWord">A word that names a setting on another card of the tab, and where that lands ("launchdirectly": How It Starts).</param>
    /// <param name="why">The line after "Opened": what is there to do.</param>
    private static AskCommand EditSection(string id, string[] words, string section, string what, string? field = null, (string Word, string Field)[]? byWord = null,
        string why = "Pick it from the list there: it changes while the game runs and is put back after.") => new()
    {
        Id = id, Words = words, Also = ["settings", "change", "set", "game", "output", "device"], Game = AskNeed.Required,
        Build = p => ForEachGame(p, g => Open($"{id}|{g.Named.Id}", $"{g.Name}: {what}",
            () => p.Host.EditGame(g, byWord?.FirstOrDefault(b => p.Words.Contains(b.Word)).Field ?? field ?? section), why, $"{words[0]} {g.Name}", g)),
    };

    // --- tools ---

    private static IEnumerable<AskCommand> Tools()
    {
        yield return new AskCommand
        {
            Id = "tool.launch", Words = ["play", "open"], Also = ["tool"], Tool = AskNeed.Required,
            Build = p => ForEachTool(p, t => Do($"tool.launch|{t.Named.Id}", $"Launch {t.Name}", "Tool", () =>
            {
                p.Host.LaunchTool(t);
                return AskReply.Status($"Launched {t.Name}");
            }, $"launch {t.Name}", t, GlyphTool)),
        };
        yield return new AskCommand
        {
            Id = "tool.edit", Words = ["edit", "settings", "configure", "wait", "reopen", "admin", "hide", "arguments", "icon"], Also = ["tool", "games", "with", "while"], Tool = AskNeed.Required,
            Build = p => ForEachTool(p, t => Open($"tool.edit|{t.Named.Id}", $"Edit {t.Name}", () => p.Host.EditTool(t),
                "What it does with games, how it starts and its icon are all there.", $"edit {t.Name}", t)),
        };
        yield return new AskCommand
        {
            Id = "tool.favorite", Words = ["favorite", "unfavorite"], OnOff = true, Tool = AskNeed.Required, Also = SwitchSaid,
            Build = p => ForEachTool(p, t =>
            {
                // Asked ("is discord a favorite?"): how it is, nothing changed.
                if (p.Asking)
                {
                    string how = $"{t.Name} is {(t.Entry.IsFavorite ? "a favorite" : "not a favorite")}";
                    return Answer($"tool.favorite?|{t.Named.Id}", how, "Answer", () => AskReply.Page("Tools", how).Open(GoTo(p.Host, "page.Tools")), $"is {t.Name} a favorite", t);
                }
                bool target = SwitchedTo(p, "unfavorite");
                if (t.Entry.IsFavorite == target) return Answer($"tool.favorite?|{t.Named.Id}", $"{t.Name} is already {(target ? "a favorite" : "not a favorite")}", "Answer", () => AskReply.Page("Tools", $"{t.Name} is already {(target ? "a favorite" : "not a favorite")}").Open(GoTo(p.Host, "page.Tools")), $"is {t.Name} a favorite", t);
                string title = (target ? "Favorite " : "Unfavorite ") + t.Name;
                return Do($"tool.favorite|{t.Named.Id}|{target}", title, "Do", () =>
                {
                    // The command turns it round, so only while it isn't already so.
                    bool did = t.Entry.IsFavorite != target && Exec(t.Command("ToggleFavoriteCommand"));
                    bool now = t.Entry.IsFavorite;
                    return AskReply.Page("Tools", $"{t.Name} is {(now == target ? "" : "still ")}{(now ? "a favorite" : "not a favorite")}{(now == target ? " now" : "")}").Open(GoTo(p.Host, "page.Tools"))
                        .Also(r =>
                        {
                            r.Failed = now != target;
                            if (!did) { r.JustDid = true; return; }
                            // Undo toggles back only while it is still as Ask left it.
                            r.Undo = () => { if (t.Entry.IsFavorite == target) Exec(t.Command("ToggleFavoriteCommand")); };
                            r.UndoText = title;
                        });
                }, $"{(target ? "favorite" : "unfavorite")} {t.Name}", t, Glyphs.FavoriteStar);
            }),
        };
        yield return new AskCommand
        {
            Id = "tool.close4games", Words = ["close"], Also = ["games", "game", "while", "playing", "play", "when"], Tool = AskNeed.Required, OnOff = true, MinHits = 1,
            Build = p => !p.Words.Any(w => w is "games" or "game" or "playing" or "play" or "while") ? [] : ForEachTool(p, t =>
            {
                if (!ToolCatalog.CanStartWithGames(t.Entry)) return null;
                if (p.Asking)
                {
                    string how = t.Entry.CloseForGames ? $"{t.Name} closes while a game runs" : $"{t.Name} stays open while a game runs";
                    return Answer($"tool.close4games?|{t.Named.Id}", how, "Answer", () => AskReply.Page("Tools", how).Open(GoTo(p.Host, "page.Tools")), $"is {t.Name} closed for games", t);
                }
                bool target = p.On ?? true;
                string title = target ? $"Close {t.Name} while a game runs" : $"Leave {t.Name} open while a game runs";
                if (t.Entry.CloseForGames == target) return Answer($"tool.close4games?|{t.Named.Id}", $"{t.Name}: already {(target ? "closed" : "left open")} for games", "Answer", () => AskReply.Page("Tools", $"{t.Name} is already {(target ? "closed" : "left open")} while a game runs").Open(GoTo(p.Host, "page.Tools")), $"is {t.Name} closed for games", t);
                // Made at once, as Edit Tool's "Close for games" box is: no confirm, no Undo.
                return Do($"tool.close4games|{t.Named.Id}|{target}", title, "Do",
                    () =>
                    {
                        t.Entry.CloseForGames = target;
                        // Never both, as Edit Tool unticks one when the other is ticked.
                        if (target) t.Entry.StartWithGames = false;
                        p.Host.SaveTool(t);
                        return AskReply.Page("Tools", target ? $"{t.Name} closes while a game runs now" : $"{t.Name} stays open while a game runs now").Open(GoTo(p.Host, "page.Tools"))
                            .Line(target ? "It is closed when a game starts and opened again after, as Edit Tool's \"Close for games\" does." : "It stays as it is while you play.")
                            .Also(r => r.JustDid = true);
                    }, title, t, GlyphTool);
            }),
        };
    }
}
