using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;

namespace TrayTrigger.Services.Ask;

/// <summary>
/// What Ask TrayTrigger reads typed text as: lower-case words with the marks of names (™ ® ©) and most
/// punctuation gone, gaming slang and the many ways of saying "turn on" folded into one word each, and a
/// note of whether it ended with a question mark ("play witcher?" previews instead of playing).
/// Pure text work, no WPF: the phrasing tests drive it directly.
/// </summary>
internal static class AskText
{
    /// <summary>Words that say something goes wrong or goes on by itself, unless a description opens the sentence ("a stuck in time story").</summary>
    internal static readonly HashSet<string> TroubleWords = new(StringComparer.Ordinal)
    {
        "keeps", "stops", "stays", "won't", "wont", "can't", "cant", "cannot", "stuck", "missing", "wrong", "broken", "fails", "failed", "error",
    };

    /// <summary>Words that carry no meaning for matching ("turn the hdr on for my game" reads as "on hdr game").</summary>
    internal static readonly HashSet<string> StopWords = new(StringComparer.Ordinal)
    {
        "a", "an", "the", "my", "me", "i", "please", "pls", "can", "could", "would", "you", "to", "for", "of", "in", "with",
        "is", "are", "am", "be", "it's", "its", "do", "does", "did", "should", "want", "wanna", "like", "just", "now", "set", "make",
        "this", "that", "these", "those", "some", "any", "all", "every", "everything", "thing", "things", "there", "here", "at", "by",
        "from", "into", "about", "so", "up", "and", "then", "also", "too", "really", "bit", "little", "lot", "very", "how", "what",
        "when", "where", "which", "who", "why", "much", "many", "got", "get", "have", "has", "had", "was", "were", "been", "being",
        "let", "lets", "let's", "go", "going", "use", "using", "show", "tell", "give", "see", "find", "look", "doing", "s", "t",
        // "turn hags off": with words between, "turn" and "switch" only lead to the on or off.
        "turn", "switch",
        "i'd", "i'll", "i'm", "im", "we", "we'd", "our",
    };

    /// <summary>
    /// Phrases folded to one word before splitting, longest first. Left: what people type. Right: the word
    /// the catalogue uses. Kept as data so a missed phrasing is a one-line fix.
    /// </summary>
    internal static readonly (string From, string To)[] Phrases =
    [
        ("video card", "gpu"), ("graphics card", "gpu"), ("graphic card", "gpu"), ("up to date", "uptodate"),
        ("start with windows", "startwithwindows"), ("starts with windows", "startwithwindows"), ("turn on", "on"), ("switch on", "on"), ("turn it on", "on"), ("switch it on", "on"),
        ("turn off", "off"), ("switch off", "off"), ("turn it off", "off"), ("switch it off", "off"),
        // "about" is a stop word; the About page is "aboutpage". "performance" reads as "profile"; the System tab is one word.
        ("about page", "aboutpage"), ("about traytrigger", "aboutpage"), ("open about", "open aboutpage"), ("about tab", "aboutpage"),
        ("performance profiles", "performanceprofiles"), ("profiles page", "performanceprofiles"), ("profiles tab", "performanceprofiles"),
        ("v sync", "vsync"), ("frame time", "frametime"),
        ("put back", "putback"), ("put it back", "putback"), ("restore settings", "putback"),
        ("play without changes", "playwithoutchanges"), ("without changes", "withoutchanges"),
        ("fps cap", "framecap"), ("frame cap", "framecap"), ("framerate cap", "framecap"), ("frame rate cap", "framecap"), ("frame limit", "framecap"), ("fps limit", "framecap"),
        ("big picture", "fullscreenmode"), ("couch mode", "fullscreenmode"), ("tv mode", "fullscreenmode"), ("full screen mode", "fullscreenmode"), ("fullscreen mode", "fullscreenmode"),
        ("desktop mode", "desktopmode"),
        ("auto hdr", "autohdr"), ("g sync", "vrr"), ("free sync", "vrr"), ("freesync", "vrr"), ("gsync", "vrr"), ("variable refresh", "vrr"),
        ("v sync", "vsync"),
        ("game mode", "gamemode"), ("game bar", "gamebar"), ("xbox game bar", "gamebar"),
        // Windows' own other names for settings TrayTrigger has: Game DVR is what Game Bar's recording was called, Focus
        // Assist what Do Not Disturb was, and "graphics preference" is the GPU preference's name in Windows' Graphics page.
        ("game dvr", "gamebar captures"), ("gamedvr", "gamebar captures"), ("focus assist", "do not disturb"),
        ("graphics preference", "gpu preference"), ("graphics performance preference", "gpu preference"),
        // Other apps' names for Text size: "zoom 130" is Text size 130%.
        ("zoom", "text size"), ("zoom level", "text size"), ("ui scale", "text size"), ("interface scale", "text size"), ("textsize", "text size"), ("font size", "text size"),
        ("power plan", "powerplan"), ("ultimate performance", "ultimateplan"),
        ("mouse acceleration", "mouseacceleration"), ("enhance pointer precision", "mouseacceleration"), ("mouse accel", "mouseacceleration"),
        ("sticky keys", "stickykeys"), ("core isolation", "coreisolation"), ("memory integrity", "coreisolation"),
        ("shader cache", "shadercache"), ("timer resolution", "timerresolution"),
        ("stutter check", "stuttercheck"), ("gaming check", "gamingcheck"), ("play stats", "playstats"), ("activity history", "activity"), ("activity & history", "activity"),
        // Clean has made "what's new" "what new" (a possessive is the word itself) by the time phrases are folded.
        ("launch through the steam client", "steamclient"), ("launch through steam client", "steamclient"), ("through the steam client", "steamclient"), ("through steam client", "steamclient"),
        ("scripts hidden", "scripts console"), ("steam client", "steamclient"), ("run scripts", "scripts"), ("run script", "scripts"), ("pre launch", "prelaunch"), ("post exit", "postexit"),
        ("what new", "whatsnew"), ("whats new", "whatsnew"), ("what is new", "whatsnew"), ("release notes", "whatsnew"), ("see all changes", "whatsnew"), ("patch notes", "whatsnew"),
        ("last night", "lastnight"), ("this week", "thisweek"), ("last week", "lastweek"), ("this month", "thismonth"), ("last month", "lastmonth"),
        ("this year", "thisyear"), ("last year", "lastyear"), ("all time", "alltime"), ("ever", "alltime"),
        ("how long", "howlong"), ("how many", "howmany"), ("what game should i play", "play something"), ("what should i play", "play something"), ("copy settings", "copysettings"), ("report a bug", "report problem"), ("report bug", "report problem"), ("dark mode", "theme"), ("light mode", "theme"), ("what games do i have", "howmany game"), ("what games do i own", "howmany game"), ("how much", "howmuch"),
        ("most played", "mostplayed"), ("last played", "lastplayed"),
        ("back to normal", "backtonormal"), ("cpu cores", "cores"), ("cpu core", "cores"),
        ("v cache", "vcache"), ("3d v cache", "vcache"),
        ("dlss override", "dlss"), ("run as admin", "admin"), ("run as administrator", "admin"), ("as administrator", "admin"), ("as admin", "admin"),
        ("close launcher", "closelauncher"), ("close the launcher", "closelauncher"),
        ("right now", "now"), ("at the moment", "now"),
        ("won't start", "wontstart"), ("wont start", "wontstart"), ("won't launch", "wontstart"), ("wont launch", "wontstart"), ("doesn't start", "wontstart"),
        ("doesn't launch", "wontstart"), ("does not start", "wontstart"), ("not starting", "wontstart"), ("not launching", "wontstart"), ("crashes on launch", "wontstart"),
        ("didn't launch", "wontstart"), ("didnt launch", "wontstart"), ("doesnt start", "wontstart"), ("doesnt launch", "wontstart"),
        ("will not start", "wontstart"), ("will not launch", "wontstart"),
        // A game that won't run, boot or open is a problem, not a play command ("run" and "boot" alone mean play).
        ("won't run", "wontstart"), ("wont run", "wontstart"), ("doesn't run", "wontstart"), ("doesnt run", "wontstart"), ("does not run", "wontstart"),
        ("will not run", "wontstart"), ("won't boot", "wontstart"), ("wont boot", "wontstart"), ("won't open", "wontstart"), ("wont open", "wontstart"),
        ("doesn't open", "wontstart"), ("doesnt open", "wontstart"),
        ("won't play", "wontstart"), ("wont play", "wontstart"), ("will not play", "wontstart"), ("doesn't play", "wontstart"), ("doesnt play", "wontstart"), ("does not play", "wontstart"),
        ("refuses to start", "wontstart"), ("refuses to launch", "wontstart"), ("fails to start", "wontstart"), ("fails to launch", "wontstart"), ("failed to start", "wontstart"), ("failed to launch", "wontstart"),
        .. CantStart,
        // "no sound" is the sound problem; "no" alone is never "off", so a complaint can't switch a setting off.
        ("no sound", "nosound"), ("no audio", "nosound"),
        ("won't play sound", "nosound"), ("wont play sound", "nosound"), ("doesn't play sound", "nosound"), ("doesnt play sound", "nosound"), ("won't play audio", "nosound"), ("doesn't play audio", "nosound"),
        ("stop playing", "close"),
        ("washed out", "washedout"), ("looks grey", "washedout"), ("looks gray", "washedout"), ("colours look", "washedout"), ("colors look", "washedout"),
        ("wrong monitor", "wrongmonitor"), ("wrong screen", "wrongmonitor"), ("wrong display", "wrongmonitor"),
        ("wrong speakers", "wrongsound"), ("wrong speaker", "wrongsound"), ("wrong headset", "wrongsound"), ("wrong headphones", "wrongsound"),
        ("comes out of", "comesoutof"), ("coming out of", "comesoutof"), ("plays through", "comesoutof"),
        ("low fps", "lowfps"), ("bad fps", "lowfps"), ("fps drops", "lowfps"), ("frame drops", "lowfps"), ("runs slow", "lowfps"), ("running slow", "lowfps"),
        ("fan is loud", "loudfan"), ("fans are loud", "loudfan"), ("loud fan", "loudfan"), ("gets hot", "loudfan"), ("running hot", "loudfan"),
        ("where did", "wheredid"), ("go missing", "missing"), ("went missing", "missing"), ("disappeared", "missing"),
        ("check for updates", "checkupdates"), ("check for update", "checkupdates"), ("check updates", "checkupdates"), ("look for updates", "checkupdates"),
        ("back up", "backup"), ("export settings", "backup"), ("export my settings", "backup"), ("speed up", "boost"),
        ("haven't played", "unplayed"), ("havent played", "unplayed"), ("not played", "unplayed"), ("never played", "unplayed"), ("didn't play", "unplayed"),
        ("anti cheat", "anticheat"), ("co op", "coop"), ("multi player", "multiplayer"), ("not installed", "notinstalled"),
        ("in a row", "streak"), ("what can i ask", "examples"), ("what can you do", "examples"), ("what can i type", "examples"),
        ("couch time", "couch"), ("back to desktop", "desktopmode"),
        ("fire up", "play"), ("kick off", "play"), ("boot up", "play"), ("load up", "play"), ("start up", "play"), ("jump into", "play"),
        ("get rid of", "remove"),
        ("eating my disk", "biggest"), ("eating my drive", "biggest"), ("eating disk space", "biggest"), ("taking up space", "biggest"), ("takes up space", "biggest"),
        ("taking up the most", "biggest"), ("hogging space", "biggest"),
        ("back to how it was", "backtonormal"), ("back how it was", "backtonormal"), ("back the way it was", "backtonormal"), ("back to the way it was", "backtonormal"),
        ("as fast as possible", "aggressive"), ("as fast as it can", "aggressive"), ("all out", "aggressive"),
        ("speeds up my mouse", "mouseacceleration"), ("speeds up the mouse", "mouseacceleration"), ("pointer speed", "mouseacceleration"),
    ];

    /// <summary>"can't play", "why can't I start", "unable to launch": the game won't start, never a play command.</summary>
    private static IEnumerable<(string From, string To)> CantStart =>
        from cant in new[] { "can't", "cant", "cannot", "can not", "unable to", "can't i", "cant i" }
        from verb in new[] { "play", "start", "launch", "run" }
        select ($"{cant} {verb}", "wontstart");

    /// <summary>Single words folded to the catalogue's word for them.</summary>
    internal static readonly Dictionary<string, string> Words = new(StringComparer.Ordinal)
    {
        ["enable"] = "on", ["enabled"] = "on", ["activate"] = "on", ["yes"] = "on", ["true"] = "on",
        ["disable"] = "off", ["disabled"] = "off", ["deactivate"] = "off", ["false"] = "off",
        ["launch"] = "play", ["start"] = "play", ["run"] = "play", ["playing"] = "play", ["boot"] = "play",
        ["stats"] = "playstats", ["statistics"] = "playstats", ["playtime"] = "playstats",
        ["debug"] = "verbose", ["debugging"] = "verbose", ["logging"] = "log", ["logs"] = "log",
        ["beta"] = "prerelease", ["betas"] = "prerelease", ["pre-release"] = "prerelease", ["prereleases"] = "prerelease",
        ["gamepad"] = "controller", ["joypad"] = "controller", ["pad"] = "controller", ["xbox"] = "xbox", ["dualsense"] = "controller",
        ["fav"] = "favorite", ["favourite"] = "favorite", ["favourites"] = "favorite", ["favorites"] = "favorite", ["fave"] = "favorite",
        ["unstar"] = "unfavorite", ["unfavourite"] = "unfavorite", ["unfav"] = "unfavorite",
        ["unhide"] = "unhide", ["hidden"] = "hide",
        ["colour"] = "color", ["colours"] = "color", ["colors"] = "color",
        ["stuttering"] = "stutter", ["stutters"] = "stutter", ["stuttery"] = "stutter", ["choppy"] = "stutter", ["laggy"] = "stutter", ["lag"] = "stutter", ["lags"] = "stutter", ["jittery"] = "stutter", ["hitching"] = "stutter", ["hitches"] = "stutter",
        ["crash"] = "crash", ["crashes"] = "crash", ["crashing"] = "crash", ["crashed"] = "crash",
        ["tv"] = "tv", ["telly"] = "tv", ["television"] = "tv",
        ["sound"] = "sound", ["audio"] = "sound", ["speakers"] = "sound", ["speaker"] = "sound", ["headset"] = "sound", ["headphones"] = "sound",
        ["mic"] = "microphone", ["microphone"] = "microphone",
        ["monitor"] = "display", ["screen"] = "display", ["monitors"] = "display", ["screens"] = "display", ["displays"] = "display",
        ["resolution"] = "resolution", ["res"] = "resolution", ["refresh"] = "refresh", ["hz"] = "hz", ["hertz"] = "hz",
        ["fullscreen"] = "fullscreenmode", ["ultrawide"] = "resolution",
        ["perf"] = "profile", ["performance"] = "profile", ["boost"] = "profile", ["optimise"] = "optimized", ["optimize"] = "optimized", ["optimised"] = "optimized",
        ["aggressive"] = "aggressive", ["max"] = "aggressive", ["maximum"] = "aggressive",
        ["ccd"] = "ccd", ["pcores"] = "pcores", ["p-cores"] = "pcores",
        ["gpu"] = "gpu", ["graphics"] = "gpu", ["videocard"] = "gpu", ["card"] = "card",
        ["cpu"] = "cpu", ["processor"] = "cpu", ["ram"] = "memory", ["memory"] = "memory",
        ["mainboard"] = "motherboard", ["mobo"] = "motherboard", ["uefi"] = "bios",
        ["driver"] = "driver", ["drivers"] = "driver",
        ["hags"] = "hags", ["mpo"] = "mpo", ["nagle"] = "nagle", ["telemetry"] = "telemetry",
        ["settings"] = "settings", ["setting"] = "settings", ["options"] = "settings", ["preferences"] = "settings",
        ["library"] = "library", ["games"] = "game", ["game"] = "game",
        ["tt"] = "traytrigger", ["tools"] = "tool", ["tool"] = "tool", ["apps"] = "tool", ["app"] = "tool",
        ["stop"] = "close", ["quit"] = "close", ["kill"] = "close", ["exit"] = "close", ["end"] = "close", ["closed"] = "close",
        ["pause"] = "suspend", ["freeze"] = "suspend", ["unpause"] = "resume", ["continue"] = "resume",
        ["changed"] = "change", ["changes"] = "change", ["changing"] = "change",
        ["problems"] = "problem", ["errors"] = "problem", ["error"] = "problem", ["issues"] = "problem", ["issue"] = "problem", ["failed"] = "problem", ["failures"] = "problem",
        ["yesterday"] = "yesterday", ["today"] = "today", ["tonight"] = "today",
        ["undo"] = "undo", ["revert"] = "undo",
        ["help"] = "help", ["guide"] = "help", ["docs"] = "help", ["manual"] = "help",
        ["hours"] = "howlong", ["time"] = "time", ["minutes"] = "howlong",
        ["preview"] = "preview",
        ["missing"] = "missing", ["gone"] = "missing", ["lost"] = "missing",
        ["choose"] = "pick", ["random"] = "random", ["something"] = "random", ["anything"] = "random", ["surprise"] = "random",
        ["changelog"] = "whatsnew", ["update"] = "update", ["updates"] = "update", ["upgrade"] = "update",
        ["restart"] = "restart", ["reboot"] = "restart", ["shutdown"] = "shutdown", ["sleep"] = "sleep",
        ["theme"] = "theme", ["themes"] = "theme", ["skin"] = "theme",
        ["font"] = "font", ["fonts"] = "font", ["text"] = "text",
        ["scan"] = "scan", ["rescan"] = "scan", ["detect"] = "scan",
        ["backups"] = "backup",
    };

    /// <summary>The words people use for roman numerals in titles ("dark souls 3" finds "Dark Souls III").</summary>
    private static readonly (string Roman, string Arabic)[] Numerals =
        [("i", "1"), ("ii", "2"), ("iii", "3"), ("iv", "4"), ("v", "5"), ("vi", "6"), ("vii", "7"), ("viii", "8"), ("ix", "9"), ("x", "10"), ("xi", "11"), ("xii", "12")];

    internal static string RomanToArabic(string word)
    {
        foreach (var (roman, arabic) in Numerals)
            if (word == roman) return arabic;
        return word;
    }

    /// <summary>Lower case, accents and name marks gone, punctuation as spaces (apostrophes kept inside words), runs of spaces as one.</summary>
    internal static string Clean(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return string.Empty;
        string decomposed;
        try { decomposed = text.Normalize(NormalizationForm.FormD); }
        catch (ArgumentException) { decomposed = text; } // half an emoji, cut off in a paste: read as it is
        var sb = new StringBuilder(decomposed.Length);
        foreach (char raw in decomposed)
        {
            if (CharUnicodeInfo.GetUnicodeCategory(raw) == UnicodeCategory.NonSpacingMark) continue;
            char c = char.ToLowerInvariant(raw);
            if (c is '™' or '®' or '©') continue;
            if (c == '’' || c == '‘') c = '\'';
            if (char.IsLetterOrDigit(c) || c == '\'' || c == '%') sb.Append(c);
            else if (c == '&') sb.Append(" & ");
            else sb.Append(' ');
        }
        string cleaned = string.Join(' ', sb.ToString().Split(' ', StringSplitOptions.RemoveEmptyEntries));
        // Apostrophes only matter inside a word ("won't"); at the edges they are quotes.
        // A possessive is the word itself: "nagle's" is Nagle, "what's" is what.
        return string.Join(' ', cleaned.Split(' ').Select(w => w.Trim('\''))
            .Select(w => w.Length > 2 && w.EndsWith("'s", StringComparison.Ordinal) ? w[..^2] : w).Where(w => w.Length > 0));
    }

    /// <summary>Words as the catalogue reads them: phrases and slang folded, stop words kept (the caller decides).</summary>
    internal static List<string> Fold(string cleaned) => FoldWithSource(cleaned).Select(t => t.Word).ToList();

    /// <summary>
    /// As <see cref="Fold"/>, with the words each folded word was typed as: a game's name is matched on those, since
    /// folding is many to one ("stop", "kill" and "end" are all "close") and can't be undone.
    /// A phrase folded into more than one word gives its typed words to the first and nothing to the rest.
    /// </summary>
    internal static List<(string Word, string Source)> FoldWithSource(string cleaned)
    {
        if (cleaned.Length == 0) return [];
        var tokens = cleaned.Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(w => (Word: w, Source: w)).ToList();
        foreach (var (from, to) in PhrasesLongestFirst)
        {
            for (int i = 0; i + from.Length <= tokens.Count; i++)
            {
                bool match = true;
                for (int k = 0; k < from.Length && match; k++) match = tokens[i + k].Word == from[k];
                if (!match) continue;
                string source = string.Join(' ', tokens.Skip(i).Take(from.Length).Select(t => t.Source).Where(s => s.Length > 0));
                tokens.RemoveRange(i, from.Length);
                tokens.InsertRange(i, to.Select((w, k) => (w, k == 0 ? source : string.Empty)));
                i += to.Length - 1;
            }
        }
        for (int i = 0; i < tokens.Count; i++)
            if (Words.TryGetValue(tokens[i].Word, out var word)) tokens[i] = (word, tokens[i].Source);
        return tokens;
    }

    /// <summary><see cref="Phrases"/> as words, longest first: sorted once, not on every keystroke.</summary>
    private static readonly (string[] From, string[] To)[] PhrasesLongestFirst = Phrases
        .OrderByDescending(p => p.From.Length)
        .Select(p => (p.From.Split(' ', StringSplitOptions.RemoveEmptyEntries), p.To.Split(' ', StringSplitOptions.RemoveEmptyEntries)))
        .ToArray();

    /// <summary>The words of a name or label for matching: cleaned, folded, roman numerals as digits.</summary>
    internal static string[] NameWords(string? name) =>
        Clean(name).Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(RomanToArabic).ToArray();

    internal static bool IsStop(string word) => StopWords.Contains(word);

    /// <summary>A word Ask already reads as something of its own ("hags", "fps", "vrr"): never a game's initials.</summary>
    internal static bool IsOwnWord(string word) =>
        Shorthand.Contains(word) || Words.ContainsKey(word) || Words.ContainsValue(word) || Phrases.Any(p => p.To == word || p.From == word);

    /// <summary>Short names gamers and Help use for things, not games.</summary>
    private static readonly HashSet<string> Shorthand = new(StringComparer.Ordinal)
    {
        "fps", "apo", "vrr", "mpo", "hdr", "sdr", "xmp", "uac", "gpu", "cpu", "ram", "ssd", "hdd", "fsr", "dlss", "dlaa", "vram", "rgb", "usb", "dpi", "ping", "lag",
    };

    /// <summary>Whether the text asks rather than tells: it ends with '?' (spaces allowed after it).</summary>
    internal static bool EndsWithQuestion(string? text) => text != null && text.TrimEnd().EndsWith('?');

    private const System.Text.RegularExpressions.RegexOptions Ignore = System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.CultureInvariant;

    /// <summary>The verbs "don't" and "never" are read before; before any other word they are a name's ("do not disturb", "Don't Starve").</summary>
    private const string NotVerbs = "start|use|show|enable|disable|turn|switch|check|keep|ask|minimi[sz]e|auto|hide|unhide|favou?rite|unfavou?rite|star|unstar|run|close|launch"
        + "|open|play|suspend|pause|resume|remove|delete|leave|let|set|put|add|force|scan|update|apply|allow";

    /// <summary>Where a sentence says on or off: "turn off hags", "disable hags", "hdr on for doom".</summary>
    private static readonly string[] Stated =
        [@"\b(?:turn|switch)\s+(on|off)\b", @"\b(enable|disable)\b", @"\s(on|off)(?=$|\s+(?:for|in|when|while|during)\b)"];

    /// <summary>What "don't" says the opposite of: a stated on or off turned round ("turn off hags" is "turn on hags"), else said as off ("start with windows off").</summary>
    private static string TurnedRound(string told)
    {
        bool asks = told.EndsWith('?');
        if (asks) told = told.TrimEnd('?', ' ');
        string turned = told + " off";
        foreach (string pattern in Stated)
        {
            if (System.Text.RegularExpressions.Regex.Match(told, pattern, Ignore) is not { Success: true } m) continue;
            var word = m.Groups[1];
            string other = word.Value.ToLowerInvariant() switch { "on" => "off", "off" => "on", "enable" => "disable", _ => "enable" };
            turned = told[..word.Index] + other + told[(word.Index + word.Length)..];
            break;
        }
        return asks ? turned + "?" : turned;
    }

    /// <summary>
    /// What was typed, said plainly: politeness taken off ("can you turn hags off" is "turn hags off", "please" at
    /// either end), "tell me if hags is on" as the question "hags is on?", and what "don't", "never", "I don't want" or
    /// "stop using" is said of turned round ("don't start with windows" is "start with windows off", "don't turn off hags"
    /// is "turn on hags"). "don't" only before a verb of a command, so names stay names ("do not disturb", "Don't Starve").
    /// </summary>
    internal static string Plain(string raw)
    {
        string t = raw.Replace('’', '\'').Replace('‘', '\'').TrimStart();
        bool typing = raw.EndsWith(' ');
        while (System.Text.RegularExpressions.Regex.Match(t, @"^(?:(?:can|could|would|will)\s+(?:you|u)|please|pls|plz)\b[\s,]*", Ignore) is { Success: true, Length: > 0 } polite)
            t = t[polite.Length..];
        t = System.Text.RegularExpressions.Regex.Replace(t, @"(?<=\S)[\s,]+(?:please|pls|plz|thanks|thank\s+you|thx)(?=[\s?.!]*$)", string.Empty, Ignore);
        if (System.Text.RegularExpressions.Regex.Match(t, @"^tell\s+me\s+(?:if|whether)\s+(.+?)[\s?.!]*$", Ignore) is { Success: true } tell)
            return tell.Groups[1].Value + "?";
        if (System.Text.RegularExpressions.Regex.Match(t, @"^(?:(?:don'?t|do\s+not|never)\s+(?=(?:" + NotVerbs + @")\b)|i\s+(?:don'?t|do\s+not)\s+want\s+(?:to\s+)?|stop\s+using\s+)(.+?)[\s.!]*$", Ignore) is { Success: true } not)
            t = TurnedRound(not.Groups[1].Value);
        return typing && !t.EndsWith(' ') ? t + " " : t;
    }

    /// <summary>
    /// The words that make what was typed a question when they start it ("is hags on", "should I turn on game mode"). "can
    /// you …" and "would you …" are a polite command, and <see cref="Plain"/> has taken those off by then.
    /// </summary>
    private static readonly HashSet<string> AskingWords = new(StringComparer.Ordinal)
    {
        "is", "are", "was", "were", "does", "did", "should", "what", "whats", "what's", "how", "why", "which", "when", "where", "has", "have", "am",
        "who", "who's", "whos", "whose", "can", "could", "will", "would",
        "isn't", "isnt", "aren't", "arent", "wasn't", "wasnt", "weren't", "werent", "doesn't", "doesnt", "didn't", "didnt", "hasn't", "hasnt", "haven't", "havent",
        "shouldn't", "shouldnt", "can't", "cant", "couldn't", "couldnt", "wouldn't", "wouldnt",
    };

    /// <summary>What "do" asks when it comes before ("do i have hdr on", "do you keep game mode on"); "do not disturb" is a setting.</summary>
    private static readonly HashSet<string> AskedAfterDo = new(StringComparer.Ordinal) { "i", "we", "you", "my", "any", "they", "these", "those", "most", "all", "games" };

    /// <summary>A word that says the sentence isn't so: a command that leaves one unread was told not to, or asked about.</summary>
    internal static bool Negates(string word) => Negations.Contains(word);

    private static readonly HashSet<string> Negations = new(StringComparer.Ordinal)
    {
        "not", "no", "never", "don't", "dont", "can't", "cant", "cannot", "won't", "wont", "isn't", "isnt", "aren't", "arent", "doesn't", "doesnt", "didn't", "didnt",
        "haven't", "havent", "hasn't", "hasnt", "wasn't", "wasnt", "weren't", "werent", "shouldn't", "shouldnt", "wouldn't", "wouldnt", "couldn't", "couldnt", "unable",
    };

    /// <summary>
    /// Whether the plain text asks rather than tells: it ends with "?" or starts with a question word ("do" only as "do I
    /// …" and the like). Asking, an on or off describes the state ("is hags on") instead of setting it.
    /// </summary>
    internal static bool Asks(string plain)
    {
        if (EndsWithQuestion(plain)) return true;
        var words = plain.Replace('’', '\'').ToLowerInvariant().Split((char[]?)null, 3, StringSplitOptions.RemoveEmptyEntries);
        if (words.Length < 2) return false;
        return AskingWords.Contains(words[0]) || (words[0] == "do" && AskedAfterDo.Contains(words[1]));
    }

    /// <summary>Damerau-Levenshtein distance capped at <paramref name="max"/>+1 (enough to say "within one typo").</summary>
    internal static int Distance(string a, string b, int max = 2)
    {
        if (Math.Abs(a.Length - b.Length) > max) return max + 1;
        var d = new int[a.Length + 1, b.Length + 1];
        for (int i = 0; i <= a.Length; i++) d[i, 0] = i;
        for (int j = 0; j <= b.Length; j++) d[0, j] = j;
        for (int i = 1; i <= a.Length; i++)
        {
            int rowMin = int.MaxValue;
            for (int j = 1; j <= b.Length; j++)
            {
                int cost = a[i - 1] == b[j - 1] ? 0 : 1;
                int v = Math.Min(Math.Min(d[i - 1, j] + 1, d[i, j - 1] + 1), d[i - 1, j - 1] + cost);
                if (i > 1 && j > 1 && a[i - 1] == b[j - 2] && a[i - 2] == b[j - 1]) v = Math.Min(v, d[i - 2, j - 2] + 1);
                d[i, j] = v;
                rowMin = Math.Min(rowMin, v);
            }
            if (rowMin > max) return max + 1;
        }
        return d[a.Length, b.Length];
    }
}
