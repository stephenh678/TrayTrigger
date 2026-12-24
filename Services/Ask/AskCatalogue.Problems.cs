using System;
using System.Collections.Generic;
using System.Linq;
using TrayTrigger.Models;

namespace TrayTrigger.Services.Ask;

/// <summary>
/// Problems people describe, each pointed at what TrayTrigger already has: the setting that decides it, the
/// record of what happened, the check that looks. Ask points; it never says what the cause is (Stutter
/// Check's rule), and never promises frames.
/// </summary>
internal static partial class AskCatalogue
{
    /// <param name="Also">Words this problem reads beyond those all problems read ("during fullscreen" for notifications).</param>
    private sealed record Problem(string Id, string[] Words, string Title, Func<AskParse, AskGame?, AskReply> Reply, string[]? Also = null);

    /// <summary>How many of a check's findings an answer names before "and 2 more".</summary>
    private const int FindingsShown = 3;

    /// <summary>
    /// The last run of a check, quoted in an answer: what it found that needs a look or TrayTrigger can fix, or that it
    /// found nothing. False when it hasn't run, so the answer says what it would do instead.
    /// </summary>
    private static bool QuoteCheck(AskReply r, StutterCheckReport? report, DateTime now, string what, string? alsoFound, bool retitle = true)
    {
        if (report == null) return false;
        var found = PcChecksState.Problems(report);
        string when = report.RanAt.Date == now.Date ? $"today at {report.RanAt:t}" : $"on {report.RanAt:d}";
        if (retitle)
            r.Title = found.Count == 0 ? $"{report.Name} found nothing {what}" : $"{report.Name} found {EnglishText.Count(found.Count, "thing")} {what}";
        else
            r.Line(found.Count == 0 ? $"{report.Name} found nothing {what}." : $"{report.Name} found {EnglishText.Count(found.Count, "thing")} {what}:");
        foreach (var item in found.Take(FindingsShown)) r.Line(item.Title, AskTone.Warn);
        r.More(found.Count, FindingsShown);
        if (alsoFound != null) r.Line(alsoFound);
        r.Line($"Checked {when}.", AskTone.Muted);
        return true;
    }

    private static IEnumerable<AskCommand> Problems()
    {
        Problem[] problems =
        [
            new("stutter", ["stutter", "stutters", "smooth", "microstutter", "freezes", "hitch"], "stutters", (p, g) =>
            {
                var r = AskReply.Page("System › PC Checks › Stutter Check", "Stutter Check can find what commonly causes stutter").Open(GoTo(p.Host, "card.Stutter Check"));
                if (g != null)
                {
                    r.Fact("Profile", g.Entry.PerformanceProfile.ToString()).Fact("CPU cores", CoresLabel(g.Entry.CpuAffinity));
                    if (LastPlay(p.Host, g) is { } e) r.Line($"Last played {Ago(e.TimeUtc.ToLocalTime(), p.Host.NowLocal)}: {e.Text}", AskTone.Muted);
                }
                // A hitch the first time something loads is the shader cache's, which Stutter Check checks: say so.
                if (p.Words.Any(w => w is "first" or "load" or "loads" or "loading"))
                    r.Line("A hitch the first time a level or effect loads is often the game compiling shaders. Stutter Check also checks that the shader caches are kept, so it happens only once.");
                if (!QuoteCheck(r, p.Host.LastStutterCheck, p.Host.NowLocal, "that can cause stutter", GamingCheckService.FeelsLikeStutter(p.Host.LastGamingCheck?.Items ?? [])))
                    r.Line("It looks at this PC and points at what it finds.");
                r.Button(p.Host.LastStutterCheck != null ? "Run Again" : "Run Stutter Check", () => { p.Host.RunStutterCheck(); return AskReply.Status("Stutter Check is running").Also(x => x.ClosePanel = true); });
                if (g != null) r.AlsoOffer(g.Name + "'s profile", "setting", () => { p.Host.EditGame(g, "Performance"); return null; });
                HelpAt(r, p.Host, "tweaks/stutter_check");
                return r;
            }),
            new("wontstart", ["wontstart", "crash", "black"], "won't start", (p, g) =>
            {
                var r = g != null
                    ? AskReply.Game(g.Name, $"Play Without Changes shows whether TrayTrigger is involved").Open(() => p.Host.OpenDetails(g))
                    : AskReply.Smart("Which game won't start?");
                if (g != null)
                {
                    var failed = p.Host.Activity.Where(e => e.GroupKey == LaunchProblems.FailedGroupKey(g.Named.Id) || e.GroupKey == LaunchProblems.UnseenGroupKey(g.Named.Id))
                        .OrderByDescending(e => e.TimeUtc).FirstOrDefault();
                    if (failed != null) r.Line($"{Cap(Ago(failed.TimeUtc.ToLocalTime(), p.Host.NowLocal))}: {failed.Text}. {failed.Detail}", AskTone.Warn);
                    else r.Line("No failed launch is recorded for it.", AskTone.Muted);
                    if (!string.IsNullOrEmpty(g.Entry.DetectedAntiCheat)) r.Line($"It uses {g.Entry.DetectedAntiCheat}, which can block changes to its process. Play Without Changes shows whether TrayTrigger is involved.");
                    else r.Line("Play Without Changes starts it with none of TrayTrigger's settings, to see whether they are involved.");
                    r.Button("Play Without Changes", () => PlayItem(p.Host, g, true).Run!());
                    if (g.Entry.IsSteamGame) r.Button("Verify Files", () => { Exec(g.Command("VerifyFilesCommand")); return AskReply.Status($"Verifying {g.Name}'s files in Steam"); });
                    r.AlsoOffer("How it starts", "setting", () => { p.Host.EditGame(g, "Launch"); return null; });
                }
                else r.Line("Name the game (“doom won't start”) to see its last launch.");
                HelpAt(r, p.Host, "library/launch", "Play Without Changes");
                return r;
            }),
            new("sound", ["wrongsound", "tv", "comesoutof", "sound", "audio", "headphones", "headset", "speakers", "hear", "silent", "nosound"], "sound comes out of the wrong device", (p, g) =>
            {
                var r = g != null ? AskReply.Setting(g.Name + " › Sound", "Pick the device in the game's Sound settings").Open(() => p.Host.EditGame(g, "Sound"))
                    : AskReply.Smart("Pick the device in a game's Sound settings");
                r.Line("TrayTrigger switches to it while the game runs and switches back after.");
                if (g != null) r.Line(string.IsNullOrEmpty(g.Entry.AudioOutputDeviceId) ? "This game uses Windows' default output now." : "This game already has an output set.", AskTone.Muted);
                HelpAt(r, p.Host, "profiles/display_mode", "Sound output");
                return r;
            }),
            new("washed", ["washedout", "grey", "gray", "faded", "dull", "dark", "looks"], "looks washed out", (p, g) =>
            {
                var r = g != null ? AskReply.Setting(g.Name + " › Performance", "Check HDR: grey colors often mean it's set wrong").Open(() => p.Host.EditGame(g, "HDR"))
                    : AskReply.Smart("Check HDR: grey colors often mean it's set wrong");
                r.Line("Colors look grey when HDR is on for a game that isn't HDR, or off for one that is.");
                if (g != null) r.Fact("Its HDR", HdrLabel(g.Entry.Hdr)).Fact("Auto HDR", HdrLabel(g.Entry.AutoHdr));
                ShowMore(r, p.Host, "profiles/hdr");
                return r;
            }),
            new("monitor", ["wrongmonitor", "monitor", "display", "screen"], "opens on the wrong monitor", (p, g) =>
            {
                var r = g != null ? AskReply.Setting(g.Name + " › Display", "Pick its monitor in the game's Display settings").Open(() => p.Host.EditGame(g, "Monitor"))
                    : AskReply.Smart("Pick its monitor in the game's Display settings");
                r.Line("They make that monitor the main display while it runs; Windows puts games there.");
                HelpAt(r, p.Host, "profiles/display_mode", "Monitor");
                return r;
            }, ["launching", "launches", "opens", "goes", "keeps", "secondary", "second", "other", "fullscreenmode"]),
            new("mouse", ["mouse", "cursor", "pointer", "leaves", "escapes", "escaping", "escape"], "mouse leaves the game", (p, g) =>
            {
                var r = g != null ? AskReply.Setting(g.Name + " › Display", "Turn on “Keep the mouse on the game's screen”").Open(() => p.Host.EditGame(g, "Mouse"))
                    : AskReply.Smart("Turn on “Keep the mouse on the game's screen” for the game");
                r.Line("It stops the mouse crossing to another monitor while the game runs.");
                HelpAt(r, p.Host, "profiles/display_mode", "Keep the mouse on the game's screen");
                return r;
            }, ["moves", "moving", "going", "goes", "onto", "second", "other", "display", "close", "while", "playing", "in"]),
            new("normal", ["slow", "sluggish", "still", "stuck"], "is still in game mode", (p, g) => NormalReply(p)),
            new("launcher", ["launcher", "popup", "pops", "window", "steam", "client"], "a launcher gets in the way", (p, g) =>
            {
                var r = AskReply.Setting("Settings › Launching Games", "Turn on “Keep game launchers minimized when launching a game”").Open(GoTo(p.Host, "card.Launching Games"));
                r.Line("It keeps store windows down while games start. A game's “Close the launcher after this game exits” closes it then.");
                OfferSetting(r, p.Host, "Keep game launchers minimized", "library/launch", "Keeping the launcher minimized");
                return r;
            }),
            new("background", ["discord", "browser", "chrome", "onedrive", "background", "running", "processes"], "other apps run while I play", (p, g) =>
            {
                var r = AskReply.Page("Tools", "Add the app as a tool that closes for games").Open(GoTo(p.Host, "page.Tools"));
                r.Line("It closes when a game starts and opens again after.");
                HelpAt(r, p.Host, "tools/start_with_games", "Closing a tool for your games");
                return r;
            }, ["tool", "kill", "kills", "close", "closes", "process", "while", "gaming", "playing", "should", "automatically"]),
            new("fps", ["lowfps", "fps", "framerate", "frames", "slow"], "runs slowly", (p, g) =>
            {
                var r = g != null ? AskReply.Setting(g.Name + " › Performance", "A profile removes common slowdowns from Windows").Open(() => p.Host.EditGame(g, "Performance"))
                    : AskReply.Page("System › Performance Profiles", "A profile removes common slowdowns from Windows").Open(GoTo(p.Host, "tab.system.GameProfiles"));
                if (g != null) r.Fact("Profile", g.Entry.PerformanceProfile.ToString()).Fact("CPU cores", CoresLabel(g.Entry.CpuAffinity));
                r.Line("So do the System tweaks. How much they help depends on the game and the PC, so TrayTrigger makes no promise of frames.", AskTone.Muted);
                QuoteCheck(r, p.Host.LastGamingCheck, p.Host.NowLocal, "to look at", null, retitle: false);
                r.Button(p.Host.LastGamingCheck != null ? "Run Gaming Check Again" : "Run Gaming Check", () => { p.Host.RunGamingCheck(); return AskReply.Status("Gaming Check is running").Also(x => x.ClosePanel = true); });
                HelpAt(r, p.Host, "profiles/overview");
                return r;
            }),
            new("fan", ["loudfan", "fan", "hot", "heat", "noise", "noisy", "temperature"], "the fan is loud", (p, g) =>
            {
                var r = g != null ? AskReply.Setting(g.Name + " › Performance", $"{g.Name} uses the {g.Entry.PerformanceProfile} profile").Open(() => p.Host.EditGame(g, "Performance"))
                    : AskReply.Page("System › Performance Profiles", "Profiles can mean more heat").Open(GoTo(p.Host, "tab.system.GameProfiles"));
                r.Line("Optimized and Aggressive ask Windows and the graphics card for full speed while a game runs, which can mean more heat. TrayTrigger doesn't control fans.", AskTone.Muted);
                HelpAt(r, p.Host, "profiles/overview", "Optimized versus Aggressive");
                return r;
            }, ["reduce", "lower", "quieter", "laptop", "gaming", "how", "jet", "engine", "sound", "like"]),
            new("notifications", ["notification", "notifications", "toast", "toasts", "banner", "banners", "teams", "alerts"],
                "notifications pop up while I play", (p, g) =>
            {
                var r = AskReply.Setting("System › Performance Profiles", "Turn on Do Not Disturb While Playing");
                r.Line("Do Not Disturb While Playing turns off Windows' notifications while a game with that profile runs, and puts them back after. "
                    + "Windows does this by itself only for games it sees as fullscreen, so a borderless or windowed game still gets Teams, Discord and Windows Update notifications.");
                OfferSetting(r, p.Host, "Do Not Disturb While Playing", "profiles/do_not_disturb");
                return r;
            }, ["popups", "pop", "up", "popping", "during", "while", "fullscreenmode", "borderless", "gaming", "playing", "kill", "close", "interrupt", "interrupts", "show", "appear", "keep", "windows", "in"]),
            new("controller", ["controller", "gamepad"], "my controller doesn't work in TrayTrigger", (p, g) =>
            {
                var r = AskReply.Setting("Settings › Controller", "Turn on “Use a game controller in the Library”").Open(GoTo(p.Host, "card.Controller"));
                r.Line("It lets a controller move around TrayTrigger. In games, Steam Input and the game decide.");
                OfferSetting(r, p.Host, "Use a game controller", "general/overview", "Using a game controller");
                return r;
            }),
            new("missing", ["missing", "wheredid", "find", "disappeared", "gone", "showing", "detecting", "detected"], "where did my game go", (p, g) =>
            {
                int hidden = p.Host.Games.Count(x => x.Entry.IsHidden), notInstalled = p.Host.Games.Count(x => !x.IsInstalled && !x.Entry.IsHidden);
                var r = AskReply.FromRecords("Library", "A game can be hidden, not installed, or not found yet").Open(GoTo(p.Host, "page.Library"));
                r.Line($"{EnglishText.Count(hidden, "hidden game")} · {EnglishText.Count(notInstalled, "game")} not installed.");
                r.Line("A game installed somewhere new is found by Scan for Games; a folder on the ignore list is skipped.", AskTone.Muted);
                r.Button("Run Scan for Games", () =>
                {
                    var scan = p.Host.Controls.FirstOrDefault(c => c.Kind == AskControlKind.Action && c.Label.StartsWith("Scan for Games", StringComparison.OrdinalIgnoreCase));
                    if (scan?.Invoke is { } run) { run(); return AskReply.Status("Scanning for games..."); }
                    // Only shown, as Ask shows any button it doesn't press itself: the button is outlined on its page.
                    if (scan?.Show is { } show) { show(); return null; }
                    return AskReply.Status("Scan for Games is in Settings › Scan for Games, or the Library's menu.");
                });
                HelpAt(r, p.Host, "scanner/overview", "Games that are no longer installed");
                return r;
            }, ["games", "library", "reinstall", "reinstalling", "reinstalled", "windows", "drive", "another", "other", "steam", "epic", "gog", "my"]),
        ];

        foreach (var problem in problems)
        {
            yield return new AskCommand
            {
                Id = "problem." + problem.Id, Words = problem.Words, Game = AskNeed.Optional,
                Also = [.. problem.Also ?? [], "my", "game", "keeps", "is", "not", "doesn't", "won't", "wont", "why", "help", "fix", "problem", "when", "play", "after", "out", "of", "the", "too", "very", "always", "sometimes",
                    "first", "time", "level", "levels", "load", "loads", "loading", "area", "new", "instead", "through", "suddenly", "anymore"],
                Bias = -0.04,
                Build = p =>
                {
                    // A problem is said, not commanded: "hdr on" is the HDR command, "controller on" the setting. An on or off
                    // inside a sentence is only a word ("fan noise on my laptop", "games on another drive").
                    int n = p.Words.Count;
                    bool OnOff(int i) => i >= 0 && i < n && p.Words[i] is "on" or "off";
                    if (OnOff(0) || OnOff(n - 1) || Enumerable.Range(0, n).Any(i => OnOff(i) && i + 1 < n && p.Words[i + 1] == "for")) return [];
                    var games = GamesOf(p);
                    if (games.Count == 0 && p.Leftover.Count > 1) return [];
                    AskItem Line(AskGame? game)
                    {
                        string title = problem.Id switch
                        {
                            "controller" or "notifications" or "launcher" or "background" or "missing" or "normal" or "fan" => Cap(problem.Title),
                            "mouse" => $"The mouse leaves {game?.Name ?? "the game"}",
                            "sound" => (game != null ? game.Name + "'s" : "Your game's") + " sound comes out of the wrong device",
                            _ => (game != null ? game.Name + " " : "Your game ") + problem.Title,
                        };
                        // The same said as people type it, which Ask reads back as this line.
                        string its = game?.Name ?? "my game", there = game != null ? " in " + game.Name : string.Empty;
                        string phrase = problem.Id switch
                        {
                            "sound" => $"{its}'s sound comes out of the tv",
                            "mouse" => $"mouse leaves {its}",
                            "launcher" => "launcher pops up" + there,
                            "background" => "background apps" + there,
                            "fps" => "low fps" + there,
                            "fan" => "fan is loud" + there,
                            "notifications" => "notifications pop up" + there,
                            "controller" => "controller doesn't work" + there,
                            "missing" => $"where did {its} go",
                            _ => $"{its} {problem.Title}",
                        };
                        return new AskItem
                        {
                            Key = "problem." + problem.Id + "|" + game?.Named.Id, Title = title, Detail = "What TrayTrigger can check", Tier = AskTier.Answer, Group = "Problems",
                            Glyph = GlyphProblem, Subject = game, Phrase = phrase,
                            Run = () => problem.Reply(p, game),
                        };
                    }
                    // Two games fit the name: a line for each, under "Did you mean". None named: the game on screen, if any.
                    if (games.Count > 1) return ForEachGame(p, g => Line(g));
                    return [Line(games.Count == 1 ? games[0] : p.Context.ThisGame)];
                },
            };
        }
    }

    /// <summary>The Help that covers it, as Show More: the section under that heading, else the page's opening.</summary>
    /// A row already holding three actions has it on its "Also:" line instead, answered here as a Help answer is.
    private static void HelpAt(AskReply r, IAskHost host, string topicId, string heading = "")
    {
        var section = host.Help.FirstOrDefault(s => s.TopicId.Equals(topicId, StringComparison.OrdinalIgnoreCase) && s.Heading.Equals(heading, StringComparison.OrdinalIgnoreCase));
        if (r.Buttons.Count + (r.OpenRun != null ? 1 : 0) < 3) ShowMore(r, host, topicId, section);
        else if ((section ?? host.Help.FirstOrDefault(s => s.TopicId.Equals(topicId, StringComparison.OrdinalIgnoreCase))) is { } at)
            r.AlsoOffer(at.Title, "Help", () => HelpReply(host, at, []));
    }

    /// <summary>
    /// A problem a setting fixes answers as that setting's own card does, however it was asked (docs/search-standard.md):
    /// Show Setting on Enter, how it is now, its switch, and its Help as Show More.
    /// </summary>
    private static void OfferSetting(AskReply r, IAskHost host, string label, string topicId, string heading = "")
    {
        var c = host.Controls.FirstOrDefault(x => x.Kind == AskControlKind.Toggle && x.Label.StartsWith(label, StringComparison.OrdinalIgnoreCase));
        if (c?.Show is { } show) r.Open(show);
        // The advice is to turn it on: already on, the title says so rather than asking for what is done.
        if (c?.IsOn?.Invoke() is { } on)
        {
            if (StateOf(c, on) == "on" && r.Title.StartsWith("Turn on ", StringComparison.Ordinal)) r.Title = r.Title["Turn on ".Length..] + " is already on";
            else r.Line($"It is {StateOf(c, on)} now.", AskTone.Muted);
        }
        if (c != null) SwitchFor(r, c, host);
        if (c != null && c.HelpTopic.Length > 0) HelpLink(r, host, c);
        else HelpAt(r, host, topicId, heading);
    }

    private static ActivityEntry? LastPlay(IAskHost host, AskGame g) =>
        host.Activity.Where(e => e.GroupKey == $"played|{g.Named.Id}").OrderByDescending(e => e.TimeUtc).FirstOrDefault();
}
