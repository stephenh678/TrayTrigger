using TrayTrigger.Services.Ask;
using Xunit.Abstractions;

namespace TrayTrigger.Tests;

/// <summary>
/// Ask's ranking set: wordings people type, each with the line that should come first, so a change to scoring or
/// ordering is measured rather than tried. See docs/ask/score-and-choose.md. A case that fails today is listed in
/// <see cref="KnownMisses"/>; the test fails when any other case fails, when Enter would make a change nobody asked for,
/// or when a known miss starts passing (so the list stays true).
/// </summary>
public class AskRankingTests(ITestOutputHelper output)
{
    /// <summary>A wording and the lines that would be right first (a key, or a key start ending in *); none: nothing sure.</summary>
    internal sealed record Case(string Kind, string Typed, params string[] Expected);

    private const string HagsKey = "control|System|GPU|Hardware-Accelerated GPU Scheduling (HAGS)";
    private const string GameModeKey = "control|Settings|Game Mode|Windows Game Mode";
    private const string ControllerKey = "control|Settings|Controller|Use a game controller in the Library";
    private const string DebugKey = "control|Settings|Diagnostic Logging|Verbose logging";
    private const string BetasKey = "control|Settings|Updates|Get pre-release (beta) updates";
    private const string StartKey = "control|Settings|Window & Tray Icon|Start with Windows";
    private const string MouseKey = "control|System|Input|Disable Mouse Acceleration (Enhanced Pointer Precision)";

    internal static readonly Case[] Cases =
    [
        // Commands: do it.
        new("command", "play rdr2", "game.play|rdr2"),
        new("command", "launch witcher", "game.play|w3"),
        new("command", "fire up hades", "game.play|hades"),
        new("command", "hdr on for cyberpunk", "game.hdr|cp|On"),
        new("command", "hdr off for rdr2", "game.hdr|rdr2|Off"),
        new("command", "dlss on for cyberpunk", "game.dlss|cp|on"),
        new("command", "profile aggressive for doom", "game.profile|doom16|aggressive"),
        new("command", "cores auto for rdr2", "game.cores|rdr2|auto"),
        new("command", "favorite hades", "game.favorite|hades|True"),
        new("command", "hide ori", "game.hide|ori|True"),
        new("command", "controller on", ControllerKey + "|True"),
        new("command", "turn on the controller", ControllerKey + "|True"),
        new("command", "debug on", DebugKey + "|True"),
        new("command", "theme abyssal", "control|Settings|Appearance|Theme|Abyssal"),
        new("command", "set theme to daylight", "control|Settings|Appearance|Theme|Daylight"),
        new("command", "text size 115", "control|Settings|Appearance|Text size|115%"),
        new("command", "betas on", BetasKey + "|True"),
        new("command", "turn betas off", BetasKey + "?"),
        new("command", "check for updates", "control|Settings|Updates|Check for Updates"),
        new("command", "hags off", HagsKey + "|False"),
        new("command", "turn off hags", HagsKey + "|False"),
        new("command", "mouse acceleration off", MouseKey + "|True"),
        new("command", "game mode on", GameModeKey + "|True"),
        new("command", "enable game mode", GameModeKey + "|True"),
        new("command", "disable game mode", GameModeKey + "?"),
        new("command", "debug logging off", DebugKey + "?"),
        new("command", "open settings", "place|page.Settings"),
        new("command", "go to settings", "place|page.Settings"),
        new("command", "play stats", "place|page.PlayStats"),
        new("command", "open play stats", "place|page.PlayStats"),
        new("command", "show me play stats", "place|page.PlayStats"),
        new("command", "couch time", "routine.couch"),
        new("command", "back to desktop", "routine.desktop"),
        new("command", "undo", "undo?"),
        new("command", "launch discord", "tool.launch|discord"),
        new("command", "my game stutters", "problem.stutter|"),

        // Questions: answer, never change.
        new("question", "is hags on?", HagsKey + "?"),
        new("question", "is hags on", HagsKey + "?"),
        new("question", "is controller on?", ControllerKey + "?"),
        new("question", "is debug logging on", DebugKey + "?"),
        new("question", "is game mode on", GameModeKey + "?"),
        new("question", "game mode?", GameModeKey + "?"),
        new("question", "is hdr on for rdr2?", "game.hdr?|rdr2"),
        new("question", "is hdr on for cyberpunk", "game.hdr?|cp"),
        new("question", "is witcher hdr on", "game.hdr?|w3"),
        new("question", "is rdr2 a favorite", "game.favorite?|rdr2"),
        new("question", "is hades hidden?", "game.hide?|hades"),
        new("question", "turn hags on?", HagsKey + "?"),
        new("question", "play rdr2?", "game.preview|rdr2"),
        new("question", "can you tell me if hags is on", HagsKey + "?"),
        new("question", "how long did i play rdr2 this month", "stats|rdr2|this month|False"),
        new("question", "how long have i played witcher", "stats|w3|*"),
        new("question", "what did i play this week", "stats||this week|False"),
        new("question", "most played", "stats||all time|True"),
        new("question", "which store is doom from", "library.store|doom16"),
        new("question", "does witcher support hdr", "facts|hdr|w3"),
        new("question", "does hades have co-op", "facts|coop|hades"),
        new("question", "games with anti-cheat", "facts.list|anticheat"),
        new("question", "my gpu", "hardware|gpu"),
        new("question", "what's my gpu", "hardware|gpu"),
        new("question", "my cpu", "hardware|cpu"),
        new("question", "what motherboard do i have", "hardware|motherboard"),
        new("question", "what's my bios version", "hardware|bios"),
        new("question", "how much memory", "hardware|memory"),
        new("question", "how much memory do i have", "hardware|memory"),
        new("question", "my drives", "hardware|drives"),
        new("question", "how much drive space do i have", "hardware|drive"),
        new("command", "copy settings to hades", "game.copysettings|hades|"),
        new("command", "copy settings from rdr2 to hades", "game.copysettings|hades|rdr2"),
        new("command", "copy witcher's settings to hades", "game.copysettings|hades|w3"),
        new("help", "copy settings", "helpanswer|library/copy_settings*"),
        new("help", "how do i copy settings from another game", "helpanswer|library/copy_settings*"),
        new("help", "what is vram", "helpanswer|general/glossary#gpu-and-vram"),
        new("help", "what is directx", "helpanswer|general/glossary#directx*"),
        new("question", "my favorites", "games.none|*", "games.meeting|*"),
        new("question", "what games do i have", "library.count"),
        new("command", "what game should i play", "game.random*"),
        new("question", "what games can i play with a controller", "games.none|*", "games.meeting|*"),
        new("question", "how much storage do i have", "hardware|storage"),
        new("command", "close game", "now.running"),
        new("command", "force close", "now.running"),
        new("name", "dark mode", "control|Settings|Appearance|Theme?"),
        new("command", "put back now", "now.running"),
        new("question", "is my driver up to date", "driver"),
        new("question", "are my drivers up to date", "driver"),
        new("question", "which games have notes", "games.none|with notes"),
        new("question", "is my pc back to normal", "activity.normal"),
        new("question", "what changed last night", "activity.change||last night"),
        new("question", "what changed this week", "activity.change||this week"),
        new("question", "what is running", "now.running"),
        new("question", "biggest games", "library.size"),
        new("question", "should i turn on game mode", "helpanswer|tweaks/game_mode*", GameModeKey + "?"),
        new("question", "should i disable mouse acceleration", "helpanswer|tweaks/mouse_accel*", MouseKey + "?"),
        new("question", "how do i turn hags off", "helpanswer|tweaks/hags*", HagsKey + "?"),

        // Questions Help answers.
        new("help", "what is hags", "helpanswer|tweaks/hags"),
        new("help", "what does game mode do", "helpanswer|tweaks/game_mode"),
        new("help", "what is game mode", "helpanswer|tweaks/game_mode"),
        new("help", "how do i add a game", "helpanswer|library/adding_games"),
        new("help", "how do profiles work", "helpanswer|profiles/overview"),
        new("help", "what does put back do", "helpanswer|tweaks/overview#apply-performance-preset-and-put-back-preset"),
        new("help", "how does ask learn", "helpanswer|general/smart-search#learning-and-suggestions"),
        new("help", "how do i delete the matching model", "helpanswer|general/smart-search#where-the-models-are-and-removing-them"),
        new("help", "how do i remove the model", "helpanswer|general/smart-search#where-the-models-are-and-removing-them"),
        new("help", "why does my game stutter", "problem.stutter|", "helpanswer|tweaks/stutter_check*"),

        // Commands stay commands: enable and disable run the setting, whatever questions are written ahead of time.
        new("command", "disable hdr", "control|System|Optimized Profile|Enable HDR|False"),
        new("command", "turn off hdr", "control|System|Optimized Profile|Enable HDR|False"),
        new("command", "hdr off", "control|System|Optimized Profile|Enable HDR|False"),
        new("command", "enable hdr", "control|System|Optimized Profile|Enable HDR?"),
        new("command", "hdr off for rdr2", "game.hdr|rdr2|Off"),

        // Questions written ahead of time for Ask's own wordings ("run" here is not play).
        new("asked", "can my pc run rdr2", "facts|requirements|rdr2"),
        new("asked", "how much gaming did i do this week", "stats||this week*"),

        // A word in several topics' titles: the topic most about it first.
        new("shared", "what is dlss", "helpanswer|dlss/override"),
        new("shared", "What is DLSS?", "helpanswer|dlss/override"),
        new("shared", "help dlss", "helpanswer|dlss/override*"),
        new("shared", "what is dlss override", "helpanswer|dlss/override*"),
        new("shared", "what are dlss overlays", "helpanswer|dlss/indicator*"),
        new("shared", "what is hdr", "helpanswer|profiles/hdr*"),
        new("shared", "what is auto hdr", "helpanswer|tweaks/auto_hdr*", "helpanswer|profiles/auto_hdr*"),
        new("shared", "what is a profile", "helpanswer|profiles/overview*"),
        new("shared", "what are tools", "helpanswer|tools/overview*"),

        // Polite commands: the politeness isn't the question.
        new("polite", "can you turn hags off", HagsKey + "|False"),
        new("polite", "could you play rdr2", "game.play|rdr2"),
        new("polite", "please turn on game mode", GameModeKey + "|True"),
        new("polite", "would you check for updates", "control|Settings|Updates|Check for Updates"),
        new("polite", "please check for updates", "control|Settings|Updates|Check for Updates"),
        new("polite", "can you open settings", "place|page.Settings"),
        new("polite", "could you turn the controller on", ControllerKey + "|True"),
        new("polite", "can you make the theme abyssal", "control|Settings|Appearance|Theme|Abyssal"),
        new("polite", "turn on hdr for cyberpunk please", "game.hdr|cp|On"),

        // Not: "don't" and "stop using" mean off.
        new("negation", "don't start with windows", StartKey + "?", StartKey + "|False"),
        new("negation", "stop using the controller", ControllerKey + "?", ControllerKey + "|False"),
        new("negation", "do not disturb", "helpanswer|profiles/do_not_disturb*"),

        // A setting by its name: how it is now.
        new("name", "start with windows", StartKey + "?"),
        new("name", "hags", HagsKey + "?"),
        new("name", "game mode", GameModeKey + "?"),
        new("name", "theme", "control|Settings|Appearance|Theme?"),
        new("name", "controller", ControllerKey + "?", "problem.controller|"),

        // Two games fit equally: offered, never run.
        new("tie", "play outer", "~game.play|ow", "~game.play|tow"),

        // Nothing Ask knows.
        new("none", "asdf qwerty"),
        new("none", "make me a sandwich"),
    ];

    /// <summary>Cases that fail today, each with why; fixing one means taking it off this list.</summary>
    internal static readonly HashSet<string> KnownMisses = [];

    internal sealed record Outcome(Case Case, IReadOnlyList<AskItem> Lines, bool Right, bool WrongChange, double Gap);

    internal static Outcome Run(Case c)
    {
        var engine = new AskEngine(new FakeAskHost());
        var lines = engine.Ask(c.Typed, includeFind: false);
        var top = lines.FirstOrDefault();
        bool sure = top != null && !TrayTrigger.Views.AskPanel.IsGuess(top, c.Typed);
        bool Fits(AskItem item, string expected)
        {
            string key = expected.TrimStart('~');
            return key.EndsWith('*') ? item.Key.StartsWith(key[..^1], StringComparison.Ordinal) : item.Key == key;
        }
        bool right = c.Expected.Length == 0
            ? !sure
            : top != null && c.Expected.Any(e => Fits(top, e) && (!e.StartsWith('~') || !sure));
        // Enter on a sure line that changes something, when that line isn't the right one.
        bool wrongChange = !right && sure && top!.Tier is AskTier.Do or AskTier.Confirm;
        double gap = lines.Count > 1 ? lines[0].Score - lines[1].Score : 1;
        return new Outcome(c, lines, right, wrongChange, gap);
    }

    [Fact]
    public void Ranking_MatchesTheSet()
    {
        var outcomes = Cases.Select(Run).ToList();
        foreach (var kind in outcomes.GroupBy(o => o.Case.Kind))
            output.WriteLine($"{kind.Key,-9} {kind.Count(o => o.Right)}/{kind.Count()}");
        output.WriteLine($"all       {outcomes.Count(o => o.Right)}/{outcomes.Count}; Enter would make a wrong change: {outcomes.Count(o => o.WrongChange)}; " +
            $"top two within 0.03: {outcomes.Count(o => o.Gap < 0.03)}, within 0.10: {outcomes.Count(o => o.Gap < 0.10)}");
        foreach (var o in outcomes.Where(o => !o.Right))
            output.WriteLine($"MISS{(o.WrongChange ? " (wrong change)" : "")} [{o.Case.Typed}] -> {string.Join("; ", o.Lines.Take(2).Select(l => $"{l.Key} {l.Score:0.00}"))}");

        foreach (var o in outcomes.Where(o => o.Gap < 0.10))
            output.WriteLine($"CLOSE {o.Gap:0.00} {(o.Right ? "right" : "wrong")} [{o.Case.Typed}] -> {string.Join("; ", o.Lines.Take(2).Select(l => $"{l.Key} {l.Score:0.00}"))}");

        var newMisses = outcomes.Where(o => !o.Right && !KnownMisses.Contains(o.Case.Typed)).Select(o => o.Case.Typed).ToList();
        var nowRight = outcomes.Where(o => o.Right && KnownMisses.Contains(o.Case.Typed)).Select(o => o.Case.Typed).ToList();
        Assert.True(newMisses.Count == 0, "Newly wrong: " + string.Join(", ", newMisses));
        Assert.True(nowRight.Count == 0, "Now right, take off KnownMisses: " + string.Join(", ", nowRight));
    }
}
