using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using TrayTrigger.Models;

using TrayTrigger.Views;

namespace TrayTrigger.Services.Ask;

/// <summary>
/// Answers from TrayTrigger's own records: Play Stats' sessions, the library, Activity &amp; History, what is
/// running, the hardware readout and each game's details. Every answer says where it comes from, and none
/// guesses a cause or promises a number TrayTrigger can't see.
/// </summary>
internal static partial class AskCatalogue
{
    private static IEnumerable<AskCommand> Answers()
    {
        // --- Play Stats ---
        yield return new AskCommand
        {
            Id = "stats", Words = ["playstats", "played", "howlong", "howmuch", "time"], Also = ["play", "game", "spent", "total", "overall", "altogether", "lifetime", "hours", "howmany"], Period = true, Game = AskNeed.Optional,
            Build = p => StatsAnswer(p),
        };
        yield return new AskCommand
        {
            Id = "stats.played", Words = ["play", "played"], Also = ["game", "what"], Period = true,
            Build = p => p.Period == null || p.Leftover.Count > 0 ? [] : StatsAnswer(p),
        };
        yield return new AskCommand
        {
            Id = "stats.most", Words = ["mostplayed", "top"], Also = ["game", "play", "played"], Period = true,
            Build = p => StatsAnswer(p, mostOnly: true),
        };
        yield return new AskCommand
        {
            Id = "stats.last", Words = ["lastplayed", "last", "when"], Also = ["play", "played", "did"], Game = AskNeed.Required,
            Build = p => ForEachGame(p, g => LastPlayedItem(p.Host, g)),
        };
        yield return new AskCommand
        {
            Id = "stats.streak", Words = ["streak", "busiest", "row"], Also = ["day", "days", "longest", "play"],
            Build = p => [Answer("stats.streak", "Your longest run of days with play", "Play Stats", () => StreakReply(p.Host), "longest streak", null, GlyphStats)],
        };

        // --- Library ---
        yield return new AskCommand
        {
            Id = "library.count", Words = ["howmany", "count", "number"], Also = ["game", "tool", "installed", "hide", "library", "have"],
            Build = p =>
            {
                // "how many tools do I have": the tools, by name.
                if (p.Words.Contains("tool") && !p.Words.Contains("game"))
                {
                    var tools = p.Host.Tools;
                    // With Tools turned off the list is empty, though the tools are kept: say it's off, not "0 tools".
                    if (tools.Count == 0 && p.Host.Controls.FirstOrDefault(c => c.Label.Equals("Enable Tools", StringComparison.OrdinalIgnoreCase)) is { IsOn: { } isOn } enable && !isOn())
                        return [Answer("library.count|tools", "Tools is turned off", "Tools", () => AskReply.Smart("Tools is turned off")
                            .Line("Your tools are kept while it's off.").Also(r => SwitchFor(r, enable, p.Host)), "how many tools", null, GlyphTool)];
                    string count = EnglishText.Count(tools.Count, "tool");
                    return [Answer("library.count|tools", count, "Tools", () => AskReply.Page("Tools", $"You have {count}").Open(GoTo(p.Host, "page.Tools"))
                        .Line(string.Join(" · ", tools.Select(t => t.Named.Name).OrderBy(n => n, StringComparer.CurrentCultureIgnoreCase).Take(12)), AskTone.Muted),
                        "how many tools", null, GlyphTool)];
                }
                var games = p.Host.Games;
                int visible = games.Count(g => !g.Entry.IsHidden), hidden = games.Count - visible, installed = games.Count(g => g.IsInstalled && !g.Entry.IsHidden);
                string title = $"{EnglishText.Count(visible, "game")} in your Library";
                return [Answer("library.count", title, "Library", () => AskReply.FromRecords("Library", "You have " + title).Open(GoTo(p.Host, "page.Library"))
                    .Line($"{installed} installed" + (hidden > 0 ? $", {hidden} hidden" : string.Empty) + (p.Host.Tools.Count > 0 ? $", {EnglishText.Count(p.Host.Tools.Count, "tool")}" : string.Empty) + ".")
                    .Line(string.Join(" · ", games.Where(g => !g.Entry.IsHidden).GroupBy(g => g.Entry.PlatformLabel).OrderByDescending(x => x.Count()).Take(6).Select(x => $"{x.Key} {x.Count()}")), AskTone.Muted),
                    "how many games", null, GlyphGame)];
            },
        };
        yield return new AskCommand
        {
            Id = "library.unplayed", Words = ["unplayed", "forgotten", "backlog"], Number = true, Period = true,
            Also = ["game", "since", "in", "for", "over", "last", "past", "couple", "few", "ago", "day", "days", "week", "weeks", "month", "months", "year", "years"],
            Build = p =>
            {
                // "in 2 years", "for 3 weeks"; "this year", "since november": from its start; a number alone is months, and none is 6.
                var now = p.Host.NowLocal;
                var stretch = Enumerable.Range(0, p.Words.Count).Select(i => AskDates.Stretch(p.Words, i)).FirstOrDefault(s => s is { Length: > 1 });
                stretch ??= p.Period != null ? null : new AskStretch(p.Number is int m and > 0 and < 120 ? m : 6, "month", 0);
                var cutoff = stretch?.Before(now) ?? p.Period!.StartLocal;
                string how = stretch != null ? "in " + (stretch.Count == 1 ? "a " : string.Empty) + stretch.Said
                    : p.Period!.EndLocal >= now ? PeriodWords(p.Period) : "since " + cutoff.ToString("MMM d, yyyy", CultureInfo.CurrentCulture);
                var list = p.Host.Games.Where(g => !g.Entry.IsHidden && g.IsInstalled && (g.Entry.LastPlayed == null || g.Entry.LastPlayed.Value.ToLocalTime() < cutoff))
                    .OrderBy(g => g.Entry.LastPlayed ?? DateTime.MinValue).ToList();
                string title = $"{EnglishText.Count(list.Count, "installed game")} not played {how}";
                return [Answer("library.unplayed", title, "Library", () =>
                {
                    var r = AskReply.FromRecords("Library", title).Open(GoTo(p.Host, "page.Library"));
                    foreach (var g in list.Take(8)) r.GameRow(g, () => p.Host.OpenDetails(g), g.Entry.LastPlayed is DateTime d ? "last played " + d.ToLocalTime().ToString("MMM yyyy", CultureInfo.CurrentCulture) : "never played");
                    r.More(list.Count, 8);
                    if (list.Count > 0) r.Button("Play One at Random", () => { var pick = list[Random.Shared.Next(list.Count)]; return PlayItem(p.Host, pick, false).Run!(); });
                    return r;
                }, $"games not played {how}", null, GlyphGame)];
            },
        };
        yield return new AskCommand
        {
            Id = "library.size", Words = ["biggest", "largest", "size", "space", "disk", "gb", "big"], Also = ["game", "drive", "install", "take", "up", "used", "most"], Game = AskNeed.Optional,
            Build = p =>
            {
                if (GamesOf(p).Count > 0)
                    return ForEachGame(p, g => Answer($"library.size|{g.Named.Id}", g.Entry.InstallSizeBytes is long b ? $"{g.Name} takes {Size(b)}" : $"{g.Name}'s size isn't counted yet", "Library",
                        () => AskReply.Game(g.Name, g.Entry.InstallSizeBytes is long b2 ? $"{g.Name} takes {Size(b2)} on disk" : $"{g.Name}'s size isn't counted yet").Line(Folder(g.Entry), AskTone.Muted).Open(() => p.Host.OpenDetails(g)), $"size of {g.Name}", g));
                if (p.Leftover.Count > 0) return [];
                var top = p.Host.Games.Where(g => !g.Entry.IsHidden && g.Entry.InstallSizeBytes > 0).OrderByDescending(g => g.Entry.InstallSizeBytes).Take(8).ToList();
                return [Answer("library.size", "Your biggest games", "Library", () =>
                {
                    var r = AskReply.FromRecords("Library", top.Count > 0 ? $"{top[0].Name} is your biggest game" : "No game's size is counted yet").Open(GoTo(p.Host, "page.Library"));
                    foreach (var g in top) r.GameRow(g, () => p.Host.OpenDetails(g), Size(g.Entry.InstallSizeBytes!.Value));
                    long all = p.Host.Games.Where(g => !g.Entry.IsHidden).Sum(g => g.Entry.InstallSizeBytes ?? 0);
                    if (all > 0) r.Line($"{Size(all)} in all for the games counted.", AskTone.Muted);
                    return r;
                }, "biggest games", null, GlyphGame)];
            },
        };
        yield return new AskCommand
        {
            Id = "library.store", Words = ["store", "platform", "launcher"], Also = ["which", "from", "where", "bought"], Game = AskNeed.Required, Bias = -0.02,
            Build = p => !(p.Question || p.Words.Contains("which") || p.Words.Contains("where")) ? [] : ForEachGame(p, g =>
                Answer($"library.store|{g.Named.Id}", StoreOf(g), "Library", () => AskReply.Game(g.Name, StoreOf(g)).Line(Folder(g.Entry), AskTone.Muted).Open(() => p.Host.OpenDetails(g)), $"which store is {g.Name} from", g)),
        };
        yield return new AskCommand
        {
            Id = "library.noprofile", Words = ["profile"], Also = ["no", "without", "none", "game", "which", "list"], MinHits = 1,
            Build = p =>
            {
                if (!p.Words.Contains("no") && !p.Words.Contains("without") && !p.Words.Contains("none")) return [];
                var list = p.Host.Games.Where(g => !g.Entry.IsHidden && g.Entry.PerformanceProfile == PerformanceProfileMode.Off).ToList();
                string title = $"{EnglishText.Count(list.Count, "game")} with no performance profile";
                return [Answer("library.noprofile", title, "Library", () =>
                {
                    // With none, a plain Open Library: a filter showing nothing says less than the reply already does.
                    var r = list.Count > 0 ? AskReply.FromRecords("Library", title).ShowInLibrary(p.Host, ["profile:off"]) : AskReply.FromRecords("Library", title).Open(GoTo(p.Host, "page.Library"));
                    foreach (var g in list.Take(10)) r.GameRow(g, () => p.Host.OpenDetails(g));
                    r.More(list.Count, 10);
                    return r;
                }, "games with no profile", null, GlyphGame)];
            },
        };
        yield return new AskCommand
        {
            Id = "library.hidden", Words = ["hide", "notinstalled", "uninstalled", "installed"], Also = ["game", "list", "which", "not"],
            Build = p =>
            {
                if (p.Leftover.Count > 0) return [];
                bool hidden = p.Words.Contains("hide");
                var list = hidden ? p.Host.Games.Where(g => g.Entry.IsHidden).ToList() : p.Host.Games.Where(g => !g.IsInstalled && !g.Entry.IsHidden).ToList();
                if (!hidden && !p.Words.Contains("not") && !p.Words.Contains("uninstalled") && !p.Words.Contains("notinstalled")) return [];
                string title = hidden ? $"{EnglishText.Count(list.Count, "hidden game")}" : $"{EnglishText.Count(list.Count, "game")} not installed";
                return [Answer(hidden ? "library.hidden" : "library.notinstalled", title, "Library", () =>
                {
                    var r = AskReply.FromRecords("Library", title);
                    // Hidden games have their own tab; games not installed, a tick in Needs attention.
                    r = list.Count == 0 ? r.Open(GoTo(p.Host, "page.Library"))
                        : hidden ? r.ShowInLibrary(p.Host, [], LibraryConstants.HiddenCategory) : r.ShowInLibrary(p.Host, ["status:notinstalled"]);
                    foreach (var g in list.Take(10)) r.GameRow(g, () => p.Host.OpenDetails(g));
                    r.More(list.Count, 10);
                    if (hidden && list.Count > 0) r.Line("Say “unhide” and a name to bring one back.", AskTone.Muted);
                    return r;
                }, hidden ? "hidden games" : "games not installed", null, GlyphGame)];
            },
        };

        // --- Activity & History ---
        yield return new AskCommand
        {
            Id = "activity.changed", Words = ["change", "changed", "happened", "history", "did", "activity"], Also = ["what", "pc", "windows", "trayt"], Period = true, Game = AskNeed.Optional,
            // "activity" alone is the page; with a game it is that game's history ("witcher activity").
            Build = p => p.Words.Contains("will") || p.Words.Contains("activity") && p.Games.Count == 0 ? [] : ActivityAnswer(p, problems: false),
        };
        yield return new AskCommand
        {
            Id = "activity.problems", Words = ["problem", "wrong", "crash", "warnings", "warning"], Also = ["what", "any", "went", "recent", "show"], Period = true, Game = AskNeed.Optional, Bias = 0.01,
            Build = p => ActivityAnswer(p, problems: true),
        };
        yield return new AskCommand
        {
            Id = "activity.normal", Words = ["backtonormal", "normal", "restored", "clean"], Also = ["pc", "is", "everything", "settings", "windows", "put"],
            Build = p => [Answer("activity.normal", "Is my PC back to normal?", "Activity & History", () => NormalReply(p), "is my pc back to normal", null, GlyphHistory)],
        };
        yield return new AskCommand
        {
            Id = "now.running", Words = ["running", "suspended", "paused", "open"], Also = ["what", "game", "is", "anything", "now"], Game = AskNeed.Optional,
            Build = p =>
            {
                // "is doom running": that game. "open doom" is its Game Details.
                if (GamesOf(p).Count > 0) return p.Words.Contains("open") && !p.Asking ? [] : ForEachGame(p, g => HowItRuns(p.Host, g));
                if (p.Leftover.Count > 0 || p.Words.Contains("open") && !p.Words.Contains("what")) return [];
                var running = p.Host.Games.Where(g => g.IsRunning).ToList();
                string title = running.Count == 0 ? "No game is running" : string.Join(", ", running.Select(g => g.Name + (g.IsSuspended ? " (suspended)" : string.Empty))) + " running";
                return [Answer("now.running", title, "Now", () =>
                {
                    var r = running.Count == 1 ? AskReply.Game(running[0].Name, title).Open(() => p.Host.OpenDetails(running[0])) : AskReply.Smart(title);
                    foreach (var g in running.Take(1))
                    {
                        SuspendButton(r, p.Host, g);
                        r.Button("What It Changed", () => AskPreview.For(p.Host, g));
                    }
                    foreach (var g in running.Skip(1)) r.AlsoOffer(g.Name, "game", () => AskPreview.For(p.Host, g));
                    return r;
                }, "what's running", null, GlyphPlay)];
            },
        };

        // --- Hardware, TrayTrigger ---
        yield return new AskCommand
        {
            Id = "hardware", Words = ["gpu", "cpu", "memory", "hardware", "specs", "spec", "drives", "drive", "storage", "vram", "directx", "windows", "motherboard", "bios"], Also = ["my", "what", "which", "pc", "how", "much", "howmuch", "is", "have", "version", "space"],
            Bias = -0.02,
            Build = p =>
            {
                if (p.Leftover.Count > 0 || p.Host.Pc is not { } pc) return [];
                string? want = p.Words.FirstOrDefault(w => w is "gpu" or "cpu" or "memory" or "vram" or "drives" or "drive" or "storage" or "directx" or "windows" or "motherboard" or "bios");
                // Not every PC says what its board is: then there is no answer to give, only the page.
                if ((want == "motherboard" && pc.Motherboard.Length == 0) || (want == "bios" && pc.Bios.Length == 0)) return [];
                // "motherboard bios" asks for the BIOS.
                if (want == "motherboard" && p.Words.Contains("bios") && pc.Bios.Length > 0) want = "bios";
                string title = want switch
                {
                    "gpu" or "vram" => $"{pc.Gpu}" + (pc.GpuMemoryGb > 0 ? $", {pc.GpuMemoryGb:0.#} GB" : string.Empty),
                    "cpu" => $"{pc.Cpu}, {EnglishText.Count(pc.CpuCores, "core")}",
                    "memory" => $"{pc.InstalledRamGb:0.#} GB of memory",
                    "drives" or "drive" or "storage" => string.Join(" · ", pc.Drives.Select(d => $"{d.Letter} {d.FreeGb:0} GB free")),
                    "directx" => pc.DirectXLabel,
                    "windows" => pc.Os,
                    "motherboard" => pc.Motherboard,
                    "bios" => $"BIOS {pc.Bios}",
                    _ => "Your PC",
                };
                var item = Answer("hardware|" + want, title, "System › Hardware Specs", () => AskReply.Page("System › Hardware Specs", want == null ? "Your PC" : (want is "gpu" or "vram" ? "Your graphics card is " : want == "cpu" ? "Your processor is " : want == "windows" ? "You run " : want == "motherboard" ? "Your motherboard is " : want == "bios" ? "You have " : string.Empty) + title).Open(GoTo(p.Host, "tab.system.HardwareSpecs"))
                    .Fact("CPU", $"{pc.Cpu} ({EnglishText.Count(pc.CpuCores, "core")})").Fact("Graphics", pc.Gpu + (pc.GpuMemoryGb > 0 ? $" ({pc.GpuMemoryGb:0.#} GB)" : string.Empty))
                    .Fact("Memory", $"{pc.InstalledRamGb:0.#} GB").Fact("Windows", pc.Os).Also(r =>
                    {
                        if (pc.DirectXLabel.Length > 0) r.Fact("DirectX", pc.DirectXLabel);
                        if (pc.Motherboard.Length > 0) r.Fact("Motherboard", pc.Motherboard);
                        if (pc.Bios.Length > 0) r.Fact("BIOS", pc.Bios);
                    })
                    .List("Drives", pc.Drives.Select(d => $"{d.Letter} {d.FreeGb:0} GB free")),
                    want == null ? "hardware specs" : "my " + want, null, Glyphs.TVMonitor);
                // This PC's own ("my gpu", "how much memory"): the answer, ahead of the Hardware Specs card of that name and of Help.
                bool own = p.Words.Any(w => w is "my" or "howmuch" or "have");
                if (want != null && own) item.Score = 1.02;
                // "what is vram", "what is directx": what the word means, which Help says; this PC's own comes after.
                else if (want != null && IsHelpQuestion(p.Text) && !p.Words.Contains("version")) item.Score = 0.6;
                return [item];
            },
        };
        yield return new AskCommand
        {
            Id = "driver", Words = ["driver"],
            Also = ["gpu", "new", "newer", "latest", "update", "updates", "uptodate", "check", "nvidia", "amd", "intel", "version", "old", "current", "outdated", "need", "install", "download",
                // "how do i know if my driver is up to date", "check for driver updates without geforce experience"
                "know", "tell", "see", "find", "out", "if", "whether", "geforce", "experience", "without"],
            Bias = 0.02,
            Build = p =>
            {
                if (p.Leftover.Count > 0) return [];
                var driver = p.Host.Driver;
                string title = driver == null ? "Your graphics driver" : $"Driver {driver.Version} on your {driver.Gpu}";
                return [Answer("driver", title, "System › Hardware Specs", () => DriverReply(p.Host), "is my graphics driver up to date", null, Glyphs.TVMonitor)];
            },
        };
        yield return new AskCommand
        {
            Id = "version", Words = ["version", "build"], Also = ["trayt", "traytrigger", "what", "which", "app", "running", "on", "using", "current", "installed"],
            Build = p => p.Leftover.Count > 0 ? [] : [Answer("version", "TrayTrigger " + p.Host.Version, "About", () =>
            {
                // A button, as About's own Check for Updates is, never words to type.
                var r = AskReply.Page("About", "You have TrayTrigger " + p.Host.Version).Open(GoTo(p.Host, "page.About"));
                var check = p.Host.Controls.FirstOrDefault(c => c.Kind == AskControlKind.Action && c.Invoke != null && c.Label.StartsWith("Check for Updates", StringComparison.OrdinalIgnoreCase));
                if (check?.Invoke is { } run) r.Button("Check for Updates", () => { run(); return AskReply.Status("Checking for updates..."); });
                return r;
            }, "version", null, GlyphHelp)],
        };

        // --- Facts about games ---
        yield return new AskCommand
        {
            Id = "facts", Words = ["support", "supports", "supported", "anticheat", "cheat", "achievements", "cloud", "coop", "multiplayer", "metacritic", "score", "rating", "reviews",
                "developer", "developed", "made", "publisher", "released", "release", "came", "come", "genre", "controller", "hdr", "dlss", "requirements", "run"],
            Also = ["does", "have", "game", "what", "which", "who", "when", "has", "with", "can", "pc", "my"],
            Game = AskNeed.Optional, Bias = -0.01,
            Build = p => GameFacts(p),
        };
    }

    // --- answer builders ---

    /// <summary>
    /// The driver in a sentence or two, and what can be done next: ask NVIDIA (the one vendor that can be asked), get
    /// a newer driver an earlier check found, or open AMD's or Intel's own page.
    /// </summary>
    internal static AskReply DriverReply(IAskHost host)
    {
        const string where = "System › Hardware Specs";
        var specs = GoTo(host, "tab.system.HardwareSpecs");
        if (host.Driver is not { } d)
        {
            var reading = AskReply.Status("Reading your graphics card...");
            reading.Then = async () =>
            {
                await host.LoadDriverAsync();
                return host.Driver != null ? DriverReply(host)
                    : AskReply.Page(where, "I couldn't read your graphics driver").Line("Hardware Specs shows what Windows reports about it.").Open(specs);
            };
            return reading;
        }

        var r = AskReply.Page(where, $"Your {d.Gpu} is on driver {d.Version}").Open(specs);
        if (d.Date is DateTime date)
            r.Line($"That driver is from {date:MMMM d, yyyy}, {DriverAge(date, host.NowLocal)}.");
        if (d.NewerFound is { } found)
            GetNewer(r.Line(found, AskTone.Good), d);
        else if (d.Check is { } check)
        {
            r.Line("I can ask NVIDIA whether there's a newer Game Ready driver.");
            r.Button("Check for a New Driver", () =>
            {
                var asking = AskReply.Status("Asking NVIDIA...");
                asking.Then = async () =>
                {
                    var result = await check();
                    var answer = AskReply.Page(where, result.Newer ? "Yes, a newer driver is out" : result.Failed ? "NVIDIA didn't answer" : "Yes, you're up to date",
                        result.Failed ? AskTone.Normal : AskTone.Good).Line("From NVIDIA: " + result.Message).Open(specs);
                    return result.Newer ? GetNewer(answer, d) : answer;
                };
                return asking;
            });
        }
        else
        {
            r.Line($"{d.Vendor} doesn't offer a way for me to ask, but its driver page finds the right one for this PC.");
            r.Button("Open Driver Page", () => { d.OpenDriverPage(); return AskReply.Status($"Opened {d.Vendor}'s driver page in your browser"); }, link: true);
        }
        return r;
    }

    private static AskReply GetNewer(AskReply r, AskDriver d) =>
        r.Line("NVIDIA's driver page has it; the NVIDIA app can install it too.")
         .Button("Open Driver Page", () => { d.OpenDriverPage(); return AskReply.Status("Opened NVIDIA's driver page in your browser"); }, link: true);

    /// <summary>"3 days old", "2 weeks old", "5 months old", "over a year old".</summary>
    private static string DriverAge(DateTime date, DateTime now)
    {
        int days = Math.Max(0, (int)(now.Date - date.Date).TotalDays);
        return days switch
        {
            < 2 => "a day old",
            < 14 => $"{days} days old",
            < 60 => $"{days / 7} weeks old",
            < 365 => $"{days / 30} months old",
            < 730 => "over a year old",
            _ => $"over {days / 365} years old",
        };
    }


    internal static string Ago(DateTime local, DateTime nowLocal)
    {
        var days = (nowLocal.Date - local.Date).Days;
        string time = local.ToString("t", CultureInfo.CurrentCulture);
        return days switch
        {
            0 => "today at " + time,
            1 => "yesterday at " + time,
            < 7 => $"on {local:dddd} at {time}",
            _ => "on " + local.ToString("MMM d, yyyy", CultureInfo.CurrentCulture),
        };
    }

    /// <summary>When an entry happened, before its text: "Tue 9:14 PM" in the last week, with its date from before that.</summary>
    internal static string RowTime(ActivityEntry e, DateTime nowLocal)
    {
        var local = e.TimeUtc.ToLocalTime();
        return local.ToString((nowLocal.Date - local.Date).Days < 7 ? "ddd " : "ddd MMM d, ", CultureInfo.CurrentCulture) + local.ToString("t", CultureInfo.CurrentCulture);
    }

    /// <summary>"Hades II is from Steam"; one added by its own program says so ("Local" is the app's word for it, not a store).</summary>
    private static string StoreOf(AskGame g) => g.Entry.PlatformLabel == "Local" ? $"{g.Name} is a local game, not from a launcher" : $"{g.Name} is from {g.Entry.PlatformLabel}";

    private static string Size(long bytes) => bytes >= 1L << 30 ? $"{bytes / (double)(1L << 30):0.#} GB" : $"{bytes / (double)(1L << 20):0} MB";
    private static string Folder(GameEntry e) => string.IsNullOrWhiteSpace(e.ExecutablePath) ? e.PlatformLabel : System.IO.Path.GetDirectoryName(e.ExecutablePath) ?? e.PlatformLabel;

    private static AskItem LastPlayedItem(IAskHost host, AskGame g)
    {
        var last = host.Sessions.Where(s => s.GameId == g.Named.Id).OrderByDescending(s => s.EndUtc).FirstOrDefault();
        // Started again since, with no session recorded (it is running now, or closed at once): the Library's Last played.
        if (last != null && g.Entry.LastPlayed?.ToUniversalTime() > last.EndUtc) last = null;
        DateTime? when = last?.EndUtc.ToLocalTime() ?? g.Entry.LastPlayed?.ToLocalTime();
        string title = when is DateTime w ? $"You last played {g.Name} {Ago(w, host.NowLocal)}" : $"No play of {g.Name} is recorded";
        return Answer($"stats.last|{g.Named.Id}", title, "Play Stats", () =>
        {
            var r = AskReply.FromRecords("Play Stats", title).Open(GoTo(host, "page.PlayStats"));
            if (last != null) r.Line($"For {PlayStats.FormatDuration(last.Minutes)}, from {last.StartUtc.ToLocalTime():t}.");
            long total = host.Sessions.Where(s => s.GameId == g.Named.Id).Sum(s => s.Minutes);
            if (total > 0) r.Line($"{PlayStats.FormatDuration(total)} in all since Play Stats began.", AskTone.Muted);
            return r.Also(x => x.Subject = g);
        }, $"when did i last play {g.Name}", g, GlyphStats);
    }

    /// <summary>Play time, of a game when one is named (a line for each when the name fits more than one), else of them all.</summary>
    private static IEnumerable<AskItem> StatsAnswer(AskParse p, bool mostOnly = false) =>
        GamesOf(p).Count > 0 ? ForEachGame(p, g => StatsLine(p, g, mostOnly)) : p.Leftover.Count > 0 ? [] : [StatsLine(p, null, mostOnly)];

    private static AskItem StatsLine(AskParse p, AskGame? game, bool mostOnly)
    {
        var host = p.Host;
        // No time given: a game's whole history ("how long have I played doom"), or all of it when asked for a total
        // ("total hours played"), else this week.
        bool askedTotal = p.Words.Any(w => w is "total" or "overall" or "altogether" or "lifetime");
        var period = p.Period ?? (mostOnly || game != null || askedTotal ? new AskPeriod(DateTime.MinValue, DateTime.MaxValue, "all time") : WeekOf(host.NowLocal));
        // As Play Stats counts: a session past midnight is shared between its days, one counts where it began, and all time is
        // each game's whole playtime, from before Play Stats too, as its card shows; a removed game keeps its recorded time.
        bool allTime = period.Label == "all time";
        var played = PlayedIn(host, period, allTime, game?.Named.Id);
        var began = host.Sessions.Where(s => period.Contains(s.StartUtc.ToLocalTime()) && (game == null || s.GameId == game.Named.Id)).ToList();
        long total = allTime ? played.Sum(g => g.Minutes) : (long)Math.Round(played.Sum(g => g.Exact));
        string title = game != null
            ? (total > 0 ? $"{PlayStats.FormatDuration(total)} of {game.Name} {PeriodWords(period)}" : allTime ? $"No play of {game.Name} is recorded" : $"No {game.Name} {PeriodWords(period)}")
            : mostOnly ? (played.Count > 0 ? $"Most played {PeriodWords(period)}: {played[0].Name}" : Nothing(period))
            : (total > 0 ? $"{PlayStats.FormatDuration(total)} played {PeriodWords(period)}" : Nothing(period));
        return Answer($"stats|{game?.Named.Id}|{period.Label}|{mostOnly}", title, "Play Stats", () =>
        {
            var r = AskReply.FromRecords("Play Stats", title).Open(GoTo(host, "page.PlayStats"));
            if (game != null)
            {
                // An empty answer says so once, in its title: no "0 sessions." under it.
                if (began.Count > 0) r.Line($"{EnglishText.Count(began.Count, "session")}{(allTime ? " since Play Stats began" : string.Empty)}, the longest {PlayStats.FormatDuration(began.Max(s => s.Minutes))}.");
                r.Subject = game;
            }
            else
            {
                foreach (var g in played.Take(mostOnly ? 5 : 3))
                    r.Line($"{g.Name} · {PlayStats.FormatDuration(g.Minutes)}" + (g.Sessions > 0 ? $" · {EnglishText.Count(g.Sessions, "session")}" : string.Empty));
                var days = PlayStats.MinutesByDay(host.Sessions).Where(d => period.Contains(d.Key)).OrderByDescending(d => d.Value).ToList();
                if (days.Count > 0)
                    r.Fact("Busiest day", $"{days[0].Key:dddd, MMM d} ({PlayStats.FormatDuration((long)Math.Round(days[0].Value))})", AskTone.Muted);
            }
            return r;
        }, game != null ? $"how long {game.Name} {PeriodPhrase(period)}" : $"{(mostOnly ? "most played" : "stats")} {PeriodPhrase(period)}", game, GlyphStats);
    }

    /// <summary>Each game's time in a period, the most first, as Play Stats' Top Games lists them; one game's alone when given.</summary>
    private static List<(string Name, double Exact, long Minutes, int Sessions)> PlayedIn(IAskHost host, AskPeriod period, bool allTime, string? gameId)
    {
        var inLibrary = host.Games.GroupBy(g => g.Named.Id, StringComparer.Ordinal).ToDictionary(g => g.Key, g => g.First(), StringComparer.Ordinal);
        var played = host.Sessions.Where(s => gameId == null || s.GameId == gameId).GroupBy(s => s.GameId, StringComparer.Ordinal).ToDictionary(g => g.Key, g => (
            Name: inLibrary.TryGetValue(g.Key, out var now) ? now.Name : g.OrderByDescending(s => s.EndUtc).First().GameName,
            Exact: g.Sum(s => PlayStats.MinutesIn(s, period.StartLocal, period.EndLocal)),
            Sessions: g.Count(s => period.Contains(s.StartUtc.ToLocalTime()))), StringComparer.Ordinal);
        if (allTime)
            foreach (var g in host.Games.Where(g => g.Entry.CumulativePlaytimeMinutes > 0 && (gameId == null || g.Named.Id == gameId)))
                played[g.Named.Id] = (g.Name, g.Entry.CumulativePlaytimeMinutes, played.TryGetValue(g.Named.Id, out var p) ? p.Sessions : 0);
        return played.Values.Select(g => (g.Name, g.Exact, Minutes: (long)Math.Round(g.Exact), g.Sessions)).Where(g => g.Minutes > 0)
            .OrderByDescending(g => g.Minutes).ThenBy(g => g.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
    }

    /// <summary>Nothing in the period, as the other empty answers say it: "No play recorded yet" for all time.</summary>
    private static string Nothing(AskPeriod p) => p.Label == "all time" ? "No play recorded yet" : $"Nothing played {PeriodWords(p)}";

    private static string PeriodWords(AskPeriod p) => p.Label switch
    {
        "all time" => "in all",
        "today" or "yesterday" or "last night" => p.Label,
        _ when p.Label.StartsWith("this ") || p.Label.StartsWith("last ") || p.Label.StartsWith("since ") => p.Label,
        // One day by its name or date ("on Friday, Dec 18"); a month, or "the last 7 days", is in.
        _ when p.EndLocal - p.StartLocal == TimeSpan.FromDays(1) && !p.Label.StartsWith("the ") => "on " + p.Label,
        _ => "in " + p.Label,
    };

    /// <summary>The period in words Ask reads back as the same one ("in 2025", "all time").</summary>
    private static string PeriodPhrase(AskPeriod p) => p.Label == "all time" ? p.Label : PeriodWords(p);

    private static AskPeriod WeekOf(DateTime now) => AskDates.Find(["thisweek"], now)!.Value.Period;

    private static AskReply StreakReply(IAskHost host)
    {
        // The days with play as Play Stats counts them: a session past midnight is on both.
        var minutes = PlayStats.MinutesByDay(host.Sessions);
        var days = minutes.Keys.OrderBy(d => d).ToList();
        int best = 0, run = 0; DateTime? prev = null, bestEnd = null;
        foreach (var d in days)
        {
            run = prev is DateTime pd && (d - pd).Days == 1 ? run + 1 : 1;
            if (run > best) { best = run; bestEnd = d; }
            prev = d;
        }
        var r = AskReply.FromRecords("Play Stats", best == 0 ? "No play recorded yet" : $"Your longest run is {EnglishText.Count(best, "day")} in a row").Open(GoTo(host, "page.PlayStats"));
        if (bestEnd is DateTime end) r.Line($"Ending {end:MMM d, yyyy}.", AskTone.Muted);
        if (days.Count > 0)
        {
            var busiest = minutes.MaxBy(d => d.Value);
            r.Line($"Busiest day ever: {busiest.Key:MMM d, yyyy}, {PlayStats.FormatDuration((long)Math.Round(busiest.Value))}.");
        }
        return r;
    }

    /// <summary>The text names the game as whole words: "Control" is not in "Controller settings".</summary>
    private static bool NamesWhole(string text, string name) =>
        System.Text.RegularExpressions.Regex.IsMatch(text, $@"(?<![\p{{L}}\p{{N}}]){System.Text.RegularExpressions.Regex.Escape(name)}(?![\p{{L}}\p{{N}}])",
            System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.CultureInvariant);

    /// <summary>
    /// Words that describe a game ("a scary co-op game", "fantasy rpg with dragons", "show me something like doom"), not
    /// a question or an instruction ("have discord launch with my co-op collection", "how do i add games"), and not something
    /// happening on the PC ("steam not detecting my games", see <see cref="SaysWhatHappens"/>).
    /// </summary>
    internal static bool DescribesAGame(string raw)
    {
        var words = AskText.Clean(raw).Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (words.Length == 0) return false;
        string[] notADescription = ["how", "why", "can", "could", "does", "do", "is", "are", "was", "were", "have", "has", "please", "add", "make",
            "set", "open", "enable", "disable", "turn", "when", "where", "who", "which", "will", "should", "remove", "delete", "close", "launch", "start", "run",
            "quit", "exit", "stop", "prevent", "block", "kill", "force", "hide", "move", "change", "switch", "keep", "fix", "save", "back", "update", "use"];
        // "which games have notes" asks for games, as "what games haven't i played" does; "which hdr setting" doesn't.
        if (words[0] == "which" && words.Length > 1 && words[1] is "games" or "game") return true;
        return !notADescription.Contains(words[0]) && !(words[0] == "what" && words.Length > 1 && words[1] is "is" or "are" or "does" or "do")
            && !SaysWhatHappens(words);
    }

    /// <summary>What a PC has and a game isn't: with one of these the words are about the PC, however they start.</summary>
    private static readonly HashSet<string> PcWords = new(StringComparer.Ordinal)
    {
        "launcher", "launchers", "app", "apps", "driver", "drivers", "shader", "shaders",
    };

    /// <summary>What follows "game" or "games" when more of the description comes ("a game set in space", "games similar to doom"),
    /// beside the filters' own words. Any other word there is what the game does: "games lag", "the game starts".</summary>
    private static readonly HashSet<string> AfterGame = new(StringComparer.Ordinal)
    {
        "like", "similar", "about", "where", "who", "whose", "without", "set", "based", "inspired", "featuring", "involving", "starring",
        "released", "rated", "under", "over", "at", "we", "played", "finished", "today", "this", "please", "but", "when", "while",
        "recommendation", "recommendations", "suggestion", "suggestions", "ideas", "style",
    };

    /// <summary>Filter and filler words that after "games" are the sentence's verb: "online games have high ping".</summary>
    private static readonly HashSet<string> VerbsAfterGame = new(StringComparer.Ordinal)
    {
        "have", "has", "had", "is", "are", "isn't", "isnt", "aren't", "arent", "do", "does", "don't", "dont", "doesn't", "doesnt", "can", "save", "saves", "play", "show",
    };

    /// <summary>What a game can be said not to be: "games not finished", where "games not detected" is a problem.</summary>
    private static readonly HashSet<string> SaidOfAGame = new(StringComparer.Ordinal)
    {
        "played", "finished", "completed", "started", "tried", "opened", "launched", "rated", "supported", "installed",
    };

    /// <summary>
    /// The words say what a game, a launcher or the PC does ("games recompile shaders", "epic launcher starts itself up",
    /// "steam not detecting my games"), not what a game is like. A list of games is no answer to those.
    /// </summary>
    private static bool SaysWhatHappens(string[] words)
    {
        if (words.Any(PcWords.Contains)) return true;
        bool opensADescription = words[0] is "a" or "an" or "something" or "anything";
        if (!opensADescription && words.Any(AskText.TroubleWords.Contains)) return true;
        // "what games are on steam", "what games do i have": the verb is the question's.
        bool asks = words[0] == "what";
        for (int i = 0; i + 1 < words.Length; i++)
        {
            string next = words[i + 1];
            if (words[i] is "game" or "games" && !asks && !char.IsDigit(next[0])
                && (VerbsAfterGame.Contains(next) || !(AfterGame.Contains(next) || FilterAndFillerWords.Contains(next)))) return true;
            if (words[i] == "not" && !opensADescription && !SaidOfAGame.Contains(next)
                && (next.EndsWith("ing", StringComparison.Ordinal) || next.EndsWith("ed", StringComparison.Ordinal))) return true;
        }
        return false;
    }

    /// <summary>
    /// A plain condition in a game's description ("…I haven't played", "…for kids", "…by FromSoftware"), and how the reply
    /// says it. <paramref name="FilterKeys"/>: what the Library shows the same games with (Filters ticks, or
    /// "collection:" and a collection's name), or null when nothing does. <paramref name="Named"/>: the user's own words
    /// the condition took (a collection's name), which say nothing more about the game.
    /// </summary>
    internal sealed record GameFilter(string Said, Func<AskGame, bool> Keeps, IReadOnlyList<string>? FilterKeys = null, string? Named = null);

    /// <summary>The launchers a description can name ("epic games i haven't played"), in the words people use for them.</summary>
    private static readonly (string[] Words, LauncherPlatform Platform, string Name)[] LauncherWords =
    [
        (["steam"], LauncherPlatform.Steam, "Steam"),
        (["epic"], LauncherPlatform.Epic, "Epic Games"),
        (["gog"], LauncherPlatform.Gog, "GOG"),
        (["ea", "origin"], LauncherPlatform.Ea, "EA"),
        (["ubisoft", "uplay"], LauncherPlatform.Ubisoft, "Ubisoft Connect"),
        (["xbox", "game pass", "gamepass"], LauncherPlatform.Xbox, "Xbox"),
        (["battle net", "battlenet", "blizzard"], LauncherPlatform.BattleNet, "Battle.net"),
        (["rockstar"], LauncherPlatform.Rockstar, "Rockstar"),
        (["amazon"], LauncherPlatform.Amazon, "Amazon Games"),
        (["itch", "itch io"], LauncherPlatform.Itch, "itch.io"),
    ];

    /// <summary>The store features a description can name, in the words people use, each a Library Features tick.</summary>
    private static readonly (string[] Words, string Key, string Said)[] FeatureWords =
    [
        (["coop", "co op", "cooperative"], "coop", "co-op"),
        (["multiplayer", "multi player", "online"], "multiplayer", "multiplayer"),
        (["single player", "singleplayer", "solo"], "singleplayer", "single-player"),
        (["controller", "gamepad", "controller support"], "controller", "controller support"),
        (["achievements", "achievement"], "achievements", "achievements"),
        (["cloud saves", "cloud save", "cloud"], "cloud", "cloud saves"),
    ];

    private const string UnplayedSaid = "you haven't played", PlayedSaid = "you've played";

    /// <summary>The words these filters take out, with the ones that say nothing about a game, to see whether a description is left.</summary>
    private static readonly HashSet<string> FilterAndFillerWords = new(StringComparer.Ordinal)
    {
        "unplayed", "installed", "favorite", "favorites", "favourite", "favourites", "kid", "kids", "child", "children", "family", "friendly",
        "ok", "okay", "safe", "suitable", "appropriate", "by", "from", "made", "developed",
        "a", "an", "the", "some", "something", "game", "games", "i", "me", "my", "to", "for", "with", "that", "and", "of", "one", "play", "show",
        "find", "list", "any", "all", "good", "great", "fun", "new", "tonight", "now",
        // How a question about the library is put, not what the game is ("what games haven't i played yet", "which are in my library").
        "what", "which", "are", "is", "do", "does", "have", "has", "had", "not", "yet", "still", "ever", "already", "currently", "right",
        "in", "on", "off", "library", "collection", "you", "your", "these", "those", "them", "it", "there", "got", "own", "anything", "can",
        // Launchers and store features, now conditions of their own.
        "steam", "epic", "gog", "ea", "origin", "ubisoft", "uplay", "xbox", "pass", "gamepass", "battle", "net", "battlenet", "blizzard",
        "rockstar", "amazon", "itch", "io", "coop", "co", "op", "cooperative", "multiplayer", "multi", "online", "single", "player",
        "singleplayer", "solo", "controller", "gamepad", "support", "achievements", "achievement", "cloud", "save", "saves",
        "notes", "note", "noted", "supports", "supported", "supporting", "marked", "as", "be", "notinstalled", "uninstalled",
        // How a condition is turned round ("games that aren't on steam or epic").
        "no", "non", "without", "never", "except", "excluding", "or", "nor", "isn't", "isnt", "aren't", "arent", "don't", "dont", "doesn't", "doesnt",
        "haven't", "havent", "hasn't", "hasnt",
    };

    /// <summary>The words that can stand between a "not" and what it is said of: "not in my favorites", "don't have controller support".</summary>
    private static readonly HashSet<string> BeforeACondition = new(StringComparer.Ordinal)
    {
        "a", "an", "the", "any", "my", "your", "i", "it", "on", "in", "from", "of", "by", "for", "with", "have", "has", "had", "got", "support", "supports", "supporting",
        "made", "are", "is", "be", "been", "that", "which", "as", "marked", "currently", "yet",
    };

    /// <summary>
    /// Words of a command on one game ("hdr", "hide", "details", "this"), which make words a command, not a description:
    /// "hdr on for installed games" and "favorite this game" are about a game to change, not games that fit. Words that
    /// often describe a game or are part of a name ("star" wars, the "last" of us, "steam") are left out.
    /// </summary>
    private static readonly Lazy<HashSet<string>> GameCommandWords = new(() =>
    {
        string[] describe = ["play", "will", "clean", "star", "steam", "again", "last", "previous"];
        return Games().SelectMany(c => c.Words).Append("this")
            .Where(w => !describe.Contains(w) && !FilterAndFillerWords.Contains(w)).ToHashSet(StringComparer.Ordinal);
    });

    private static bool NamesAGameCommand(string raw) =>
        AskText.Clean(raw).Split(' ', StringSplitOptions.RemoveEmptyEntries).Any(GameCommandWords.Value.Contains);

    /// <summary>The words without the library's games named in them, so "children of morta" isn't a condition ("for kids").
    /// Only names of two words or more: a one-word name ("Kids", "Control") is as likely to be the word itself.</summary>
    private static string WithoutGameNames(IAskHost host, string cleaned)
    {
        string t = " " + cleaned + " ";
        foreach (var name in host.Games.Select(g => AskText.Clean(g.Name)).Where(n => n.Contains(' ')).OrderByDescending(n => n.Length))
            if (t.Contains(" " + name + " ")) t = t.Replace(" " + name + " ", " ");
        return t.Trim();
    }

    /// <summary>The conditions as the reply says them, "you haven't played" last: "installed that you haven't played".</summary>
    private static string ConditionsSaid(IReadOnlyList<GameFilter> filters)
    {
        var others = filters.Where(f => f.Said is not (UnplayedSaid or PlayedSaid)).Select(f => f.Said).ToList();
        string? played = filters.FirstOrDefault(f => f.Said is UnplayedSaid or PlayedSaid)?.Said;
        string said = others.Count > 0 ? EnglishText.JoinList(others) : string.Empty;
        return played == null ? said : said.Length > 0 ? said + " that " + played : played;
    }

    /// <summary>
    /// The conditions in a description of a game, each checked against the library rather than read by meaning: one never
    /// played, installed, a favourite, rated E or E10+ ("for kids"), from a launcher, with a store feature, or by a
    /// developer one of its games has; each the other way round when it is said not to be so ("games not on steam", "without
    /// co-op", "that aren't in my favorites"), as the Library's own "not" ticks. Empty for none.
    /// </summary>
    internal static IReadOnlyList<GameFilter> LibraryFilters(IAskHost host, string raw)
    {
        string cleaned = WithoutGameNames(host, AskText.Clean(raw));
        var filters = new List<GameFilter>();
        // A collection of the player's, by its name and the word collection ("co-op games in my couch collection"); its
        // name taken out first, so a collection called Co-op isn't also the co-op feature.
        var collection = host.Games.SelectMany(g => g.Entry.Collections ?? []).Distinct(StringComparer.OrdinalIgnoreCase)
            .Select(c => (Name: c, Clean: AskText.Clean(c))).Where(c => c.Clean.Length > 0)
            .OrderByDescending(c => c.Clean.Length)
            .FirstOrDefault(c => (" " + cleaned + " ").Contains(" " + c.Clean + " collection"));
        if (collection.Name != null)
        {
            cleaned = (" " + cleaned + " ").Replace(" " + collection.Clean + " collection", " collection").Trim();
            bool Has(AskGame g) => g.Entry.Collections?.Any(c => string.Equals(c, collection.Name, StringComparison.OrdinalIgnoreCase)) == true;
            // A collection is a tab of the Library, which has no "not".
            filters.Add(SaidNot(cleaned.Split(' '), Array.IndexOf(cleaned.Split(' '), "collection"))
                ? new($"not in your {collection.Name} collection", g => !Has(g), null, collection.Name)
                : new($"in your {collection.Name} collection", Has, ["collection:" + collection.Name], collection.Name));
        }

        var typed = cleaned.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        // Folded, so "haven't played" and "never played" are both "unplayed"; each with the typed word it began at.
        var folded = AskText.FoldWithSource(cleaned);
        int[] began = new int[folded.Count];
        for (int i = 1; i < began.Length; i++) began[i] = began[i - 1] + folded[i - 1].Source.Split(' ', StringSplitOptions.RemoveEmptyEntries).Length;
        var foldedWords = folded.Select(f => f.Word).ToArray();

        if (Said("unplayed") is { } unplayed) Add(unplayed.Not, UnplayedSaid, PlayedSaid, g => g.Entry.LastPlayed == null, "status:neverplayed");
        if (Said("notinstalled", "uninstalled") != null || Said("installed") is { Not: true }) filters.Add(new("not installed", g => !g.IsInstalled, ["status:notinstalled"]));
        else if (Said("installed") != null) filters.Add(new("installed", g => g.IsInstalled));
        if (Said("favorite", "favorites", "favourite", "favourites") is { } favorite) Add(favorite.Not, "in your favorites", "not in your favorites", g => g.Entry.IsFavorite, "status:favorite");
        // "which games have notes": the player's own notes, as the Library's Has notes filter reads them.
        if (Said("notes", "note", "noted") is { } notes) Add(notes.Not, "with notes", "without notes", g => g.Entry.HasNotes, "status:notes");
        if (Said("kid", "kids", "child", "children", "family friendly") is { } kids) Add(kids.Not, "rated E or E10+", "not rated E or E10+", g => RatingOf(host, g)?.KidFriendly == true, "rating:e", "rating:e10");

        // The launchers named, as the Library's Launcher filter reads them.
        var launchers = LauncherWords.Select(l => (l.Platform, l.Name, Said: Said(l.Words))).Where(l => l.Said != null)
            .Select(l => (l.Platform, l.Name, l.Said!.Value.At, l.Said.Value.Not)).OrderBy(l => l.At).ToList();
        // A developer one of the library's games has, by name ("by fromsoftware", "something from cd projekt red"), or after "by" the start of one ("by rockstar").
        if (DeveloperSaid() is { } by)
        {
            // "rockstar games", "epic games": the launcher when a game is from it, unless "by" says who made them.
            var same = launchers.Where(l => l.At >= by.At && l.At < by.At + by.Length).ToList();
            bool afterBy = by.At > 0 && typed[by.At - 1] == "by";
            if (!afterBy && same.Any(l => host.Games.Any(g => !g.Entry.IsHidden && ViewModels.LibraryFilterViewModel.PlatformOf(g.Entry) == l.Platform))) { }
            else
            {
                launchers.RemoveAll(same.Contains);
                bool Made(AskGame g) => by.Names.Any(n => DevelopersOf(host, g).Contains(n, StringComparison.OrdinalIgnoreCase));
                string words = string.Join(' ', typed.Skip(by.At).Take(by.Length));
                filters.Add(SaidNot(typed, by.At) ? new("not by " + by.Said, g => !Made(g), null, words) : new("by " + by.Said, Made, null, words));
            }
        }
        // "steam or epic games": either. One right after "and" goes with the one before it ("not on steam and epic").
        for (int i = 1; i < launchers.Count; i++)
            if (typed[launchers[i].At - 1] == "and") launchers[i] = launchers[i] with { Not = launchers[i - 1].Not };
        foreach (var group in launchers.GroupBy(l => l.Not))
        {
            var platforms = group.Select(l => l.Platform).ToHashSet();
            string names = string.Join(" or ", group.Select(l => l.Name));
            Add(group.Key, "from " + names, "not from " + names, g => ViewModels.LibraryFilterViewModel.PlatformOf(g.Entry) is { } from && platforms.Contains(from),
                [.. group.Select(l => "launcher:" + l.Platform.ToString().ToLowerInvariant())]);
        }
        // A store feature, as the Library's Features read it (and "games with co-op" lists).
        foreach (var (words, key, name) in FeatureWords)
        {
            if (Said(words) is not { } feature) continue;
            // "controller battery" is about the player's own controller; "controller games" and "with controller support" about games.
            if (key == "controller" && !typed.Any(w => w is "game" or "games" or "support" or "with" or "without")) continue;
            string needle = StoreFacts.Features.First(x => x.Key == key).Needle;
            Add(feature.Not, "with " + name, "without " + name, g => PlayModesOf(host, g).Any(m => m.Contains(needle, StringComparison.OrdinalIgnoreCase)), "feature:" + key);
        }
        return filters;

        void Add(bool not, string said, string saidNot, Func<AskGame, bool> keeps, params string[] keys) =>
            filters.Add(not ? new(saidNot, g => !keeps(g), [.. keys.Select(k => "!" + k)]) : new(said, keeps, keys));

        // Where the first of some words is said, as typed or as folded, and whether it is said not to be so; null when none is.
        (int At, bool Not)? Said(params string[] any)
        {
            foreach (string[] words in any.Select(w => w.Split(' ')))
                if (Find(typed, words) is int at || (Find(foldedWords, words) is int f && (at = began[f]) >= 0)) return (at, SaidNot(typed, at));
            return null;
        }

        (IReadOnlyList<string> Names, string Said, int At, int Length)? DeveloperSaid()
        {
            var all = host.Games.SelectMany(g => DevelopersOf(host, g).Split(',', StringSplitOptions.RemoveEmptyEntries))
                .Select(d => d.Trim()).Where(d => d.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase)
                .Select(d => (Name: d, Words: AskText.Clean(d).Split(' ', StringSplitOptions.RemoveEmptyEntries))).Where(d => d.Words.Sum(w => w.Length + 1) > 4)
                .OrderByDescending(d => d.Words.Sum(w => w.Length + 1)).ToList();
            foreach (var d in all)
                if (Find(typed, d.Words) is int at) return ([d.Name], d.Name, at, d.Words.Length);
            int start = Array.LastIndexOf(typed, "by") + 1;
            if (start == 0 || start == typed.Length || typed[start].Length < 4 || AskText.IsStop(typed[start])) return null;
            var began = all.Where(d => d.Words[0] == typed[start]).ToList();
            if (began.Count == 0) return null;
            int length = began.Max(d => d.Words.Zip(typed.Skip(start)).TakeWhile(x => x.First == x.Second).Count());
            began.RemoveAll(d => !d.Words.Take(length).SequenceEqual(typed.Skip(start).Take(length)));
            string said = began.Count == 1 ? began[0].Name : string.Join(' ', began[0].Name.Split(' ').Take(length));
            return ([.. began.Select(d => d.Name)], said, start, length);
        }
    }

    /// <summary>Where some words stand in a row among others; null when they don't.</summary>
    private static int? Find(string[] all, string[] words)
    {
        for (int i = 0; i + words.Length <= all.Length; i++)
            if (all.AsSpan(i, words.Length).SequenceEqual(words)) return i;
        return null;
    }

    /// <summary>Whether what begins at a word is said not to be so: "not on steam", "without co-op", and either of "not on steam or epic".</summary>
    private static bool SaidNot(string[] typed, int at)
    {
        bool either = false;
        for (int i = at - 1; i >= 0; i--)
        {
            string w = typed[i];
            if (w is "without" or "non" or "except" or "excluding" or "nor" || AskText.Negates(w)) return true;
            if (w == "or") either = true;
            else if (!BeforeACondition.Contains(w) && !(either && FilterAndFillerWords.Contains(w))) return false;
        }
        return false;
    }

    /// <summary>
    /// The games that meet the conditions in the words and nothing more ("steam games i haven't played", "controller games
    /// for kids", "games in my couch collection"), each a row that opens its Game Details, most recently played first.
    /// Enter shows them in the Library when every condition is a Library filter (docs/search-standard.md, rule 14). With
    /// none, says so. Null for a command ("hdr on for installed games") or words that don't describe games.
    /// </summary>
    internal static AskItem? GamesMeeting(IAskHost host, string raw, IReadOnlyList<GameFilter> filters)
    {
        if (filters.Count == 0 || !DescribesAGame(raw) || NamesAGameCommand(raw)) return null;
        // "games not installed" on its own is library.hidden's line already.
        if (filters is [{ FilterKeys: ["status:notinstalled"] }]) return null;
        var list = host.Games.Where(g => !g.Entry.IsHidden && filters.All(f => f.Keeps(g)))
            .OrderByDescending(g => g.Entry.LastPlayed ?? DateTime.MinValue).ThenBy(g => g.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
        if (list.Count == 0) return NoGamesMeet(host, raw, filters);
        string title = $"{EnglishText.Count(list.Count, "game")} {ConditionsSaid(filters)}";
        var item = Answer("games.meeting|" + string.Join(",", filters.Select(f => f.Said)), title, "Your library", () =>
        {
            var r = AskReply.FromRecords("Library", title);
            r = filters.All(f => f.FilterKeys != null) ? r.ShowInLibrary(host, filters.SelectMany(f => f.FilterKeys!).ToList()) : r.Open(GoTo(host, "page.Library"));
            foreach (var g in list.Take(12)) r.GameRow(g, () => host.OpenDetails(g), g.Entry.LastPlayed is DateTime d ? "last played " + d.ToLocalTime().ToString("MMM yyyy", CultureInfo.CurrentCulture) : "never played");
            r.More(list.Count, 12);
            if (filters.Any(f => f.FilterKeys?.Any(k => k.TrimStart('!').StartsWith("feature:", StringComparison.Ordinal) || k.TrimStart('!').StartsWith("rating:", StringComparison.Ordinal)) == true))
                r.Line("Features and ratings come from the store listings: only games with one are known.", AskTone.Muted);
            return r;
        }, string.Empty, null, GlyphGame);
        // Ahead of a setting that only shares a word ("epic games i haven't played" isn't Find Epic Games games).
        item.Score = AsksWhichGames(raw) ? 0.99 : AskEngine.Confident + 0.05;
        return item;
    }

    /// <summary>"which games have notes", "what games are co-op", "my favorites": asks for the games, not for the Help topic on
    /// notes or the setting for the heart.</summary>
    private static bool AsksWhichGames(string raw)
    {
        string t = AskText.Clean(raw);
        if (t is "favorites" or "favourites" or "favorite games" or "favourite games") return true;
        return new[] { "which games ", "what games ", "my favorite", "my favourite" }.Any(s => t.StartsWith(s, StringComparison.Ordinal));
    }

    /// <summary>A command for a game the Library doesn't have ("hide doom"): said, rather than another game or a guess.</summary>
    internal static AskItem NoSuchGame(IAskHost host, string name)
    {
        string title = $"“{name}” isn't in your Library";
        var item = Answer("game.unknown", title, "Your library", () =>
        {
            var r = AskReply.FromRecords("Library", title).Open(GoTo(host, "page.Library"))
                .Line("No game there has that name. If it's installed, Add Game or a scan puts it there.");
            HelpAt(r, host, "library/adding_games");
            return r;
        }, string.Empty, null, GlyphGame);
        item.Score = AskEngine.Confident + 0.1;
        return item;
    }

    /// <summary>"Your library has no games rated E or E10+": when the conditions in a description of a game leave none.</summary>
    internal static AskItem? NoGamesMeet(IAskHost host, string raw, IReadOnlyList<GameFilter> filters)
    {
        if (filters.Count == 0 || !DescribesAGame(raw) || NamesAGameCommand(raw)
            || host.Games.Any(g => !g.Entry.IsHidden && filters.All(f => f.Keeps(g)))) return null;
        string title = "Your library has no games " + ConditionsSaid(filters);
        var item = Answer("games.none|" + string.Join(",", filters.Select(f => f.Said)), title, "Your library", () =>
        {
            var r = AskReply.FromRecords("Library", title).Open(GoTo(host, "page.Library"));
            if (filters.Any(f => f.Said == "rated E or E10+"))
                r.Line("The ESRB rating comes from Steam, or from RAWG for a game with no Steam listing, so a game without one there isn't counted.", AskTone.Muted);
            return r;
        }, string.Empty, null, GlyphGame);
        item.Score = AsksWhichGames(raw) && !DescribesBeyondFilters(raw, filters) ? 0.99 : 0.75;
        return item;
    }

    /// <summary>A description beside the filters ("a relaxing game i haven't played"), not the filters alone ("games i haven't played").</summary>
    internal static bool DescribesBeyondFilters(string raw, IReadOnlyList<GameFilter> filters)
    {
        string t = AskText.Clean(raw);
        foreach (var named in filters.Where(f => f.Named != null))
            t = (" " + t + " ").Replace(" " + AskText.Clean(named.Named) + " ", " ");
        // A word counts as typed or as folded ("never played" is "unplayed"), whichever says it is a filter or filler. A
        // command's word ("hdr on for installed games") is no description either.
        bool Says(string w) => !FilterAndFillerWords.Contains(w) && !GameCommandWords.Value.Contains(w);
        return AskText.FoldWithSource(t.Trim()).Any(w => Says(w.Word) && (w.Source.Length == 0 || w.Source.Split(' ').Any(Says)));
    }

    /// <summary>
    /// The games in the library whose description fits the words ("a scary co-op game", "something like doom"), as the
    /// matching model reads their name, developer, genres, play modes, Steam's player tags and description, kept to the
    /// ones the plain conditions in the words allow (<see cref="LibraryFilters"/>). Null when none is a game the host has.
    /// </summary>
    internal static AskItem? GamesThatFit(IAskHost host, string raw, IReadOnlyList<(string GameId, double Similarity)> nearest)
    {
        // "which game did I play most" is a question, not a description to read by meaning: DescribesAGame lets "which
        // games" through only for the conditions a filter reads ("which games have notes").
        if (!DescribesAGame(raw) || AskText.Clean(raw).StartsWith("which ", StringComparison.Ordinal)) return null;
        var filters = LibraryFilters(host, raw);
        // A command with a condition ("favorite this game", "hdr on for installed games") is about a game to change.
        if (filters.Count > 0 && NamesAGameCommand(raw)) return null;
        var games = nearest.Select(n => (Game: host.Games.FirstOrDefault(g => g.Named.Id == n.GameId), n.Similarity)).Where(n => n.Game is { Entry.IsHidden: false }).ToList();
        if (games.Count == 0) return null;
        // The conditions alone ("games by cd projekt red"): every game they allow is meant, so the title counts them all.
        bool describes = filters.Count > 0 && DescribesBeyondFilters(raw, filters);
        bool conditionsOnly = filters.Count > 0 && !describes;
        int total = conditionsOnly ? Math.Max(games.Count, host.Games.Count(g => !g.Entry.IsHidden && filters.All(f => f.Keeps(g)))) : games.Count;
        string title = conditionsOnly ? $"{EnglishText.Count(total, "game")} {ConditionsSaid(filters)}"
            : games.Count == 1 ? $"{games[0].Game!.Name} fits “{raw.Trim()}”" : $"{games.Count} games that fit “{raw.Trim()}”";
        // No phrase: the line comes from the model's reading of the library, which a taught wording couldn't bring back,
        // so picking it isn't learned and its words aren't offered as a completion.
        var item = Answer($"games.fit|{string.Join(",", games.Select(g => g.Game!.Named.Id))}", title, "Your library, by description", () =>
        {
            var r = games.Count == 1 ? AskReply.Game(games[0].Game!.Name, title).Open(() => host.OpenDetails(games[0].Game!))
                : conditionsOnly && filters.All(c => c.FilterKeys != null)
                    ? AskReply.FromRecords("Library", title).ShowInLibrary(host, filters.SelectMany(c => c.FilterKeys!).ToList())
                    : AskReply.FromRecords("Library", title).Open(GoTo(host, "page.Library"));
            foreach (var (game, _) in games)
            {
                string genres = string.Join(", ", GenresOf(host, game!).Take(3));
                r.Line(genres.Length > 0 ? $"{game!.Name} · {genres}" : game!.Name);
            }
            if (conditionsOnly)
            {
                if (total > games.Count) r.Line($"And {total - games.Count} more.", AskTone.Muted);
            }
            else
            {
                if (filters.Count > 0) r.Line("Only games " + ConditionsSaid(filters) + ".");
                r.Line("Matched by meaning against each game's genres, tags and description, so a close fit isn't always a right one.", AskTone.Muted);
            }
            if (games.Count > 1)
                foreach (var (game, _) in games.Take(3))
                    r.AlsoOffer(game!.Name, "game", () => { host.OpenDetails(game); return null; });
            return r;
        }, string.Empty, null, GlyphGame);
        item.Score = 0.6 + 0.1 * Math.Min(1, games[0].Similarity);
        // A description with a condition ("a relaxing game i haven't played") is about these games, ahead of the plain
        // list the condition alone brings ("games i haven't played").
        if (describes) item.Score = Math.Max(item.Score, AskEngine.Confident + 0.05);
        return item;
    }

    /// <summary>
    /// A question about what already happened ("when did…", "what happened…", "did my backup work"), which Activity &amp;
    /// History can answer; not one about how to do something ("how do i make afterburner start").
    /// </summary>
    internal static bool AsksAboutThePast(string raw)
    {
        string t = " " + AskText.Clean(raw) + " ";
        if (t.Contains(" how do ") || t.Contains(" how can ") || t.Contains(" how to ")) return false;
        return new[] { " when did ", " when was ", " when were ", " when has ", " what happened ", " what changed ", " history ", " last time " }.Any(t.Contains)
            || new[] { " did ", " has ", " have i ", " have my ", " was ", " were " }.Any(t.StartsWith);
    }

    /// <summary>
    /// Activity &amp; History's entries that fit the question ("when did my sound settings change"), newest first, as the
    /// matching model reads them. Null when none is still in the log.
    /// </summary>
    internal static AskItem? ActivityThatFits(IAskHost host, string raw, IReadOnlyList<(string EntryId, double Similarity)> nearest)
    {
        if (!AsksAboutThePast(raw)) return null;
        var byId = host.Activity.DistinctBy(e => e.Id).ToDictionary(e => e.Id);
        var rows = nearest.Where(n => byId.ContainsKey(n.EntryId)).Select(n => byId[n.EntryId]).OrderByDescending(e => e.TimeUtc).ToList();
        if (rows.Count == 0) return null;
        string title = $"Activity that fits “{raw.Trim()}”";
        // No phrase, as games that fit.
        var item = Answer($"activity.fit|{string.Join(",", rows.Select(e => e.Id))}", title, EnglishText.Count(rows.Count, "entry") + " in Activity & History", () =>
        {
            var r = AskReply.FromRecords("Activity & History", title).Open(GoTo(host, "page.Activity"));
            foreach (var e in rows)
                r.Line($"{RowTime(e, DateTime.MaxValue)} · {e.Text}", e.Level is ActivityLevel.Problem or ActivityLevel.Critical ? AskTone.Warn : AskTone.Normal);
            r.Line("Matched by meaning, so a close fit isn't always a right one.", AskTone.Muted);
            return r;
        }, string.Empty, null, GlyphHistory);
        item.Score = 0.6 + 0.1 * Math.Min(1, nearest[0].Similarity);
        return item;
    }

    /// <summary>
    /// The entry is this game's: recorded under its id (so a renamed game keeps its older rows), about it by name, or
    /// naming it in its text. Never another game's whose name holds this one's: Doom Eternal's rows aren't Doom's.
    /// </summary>
    internal static bool IsAbout(ActivityEntry e, AskGame game, IEnumerable<AskGame> games)
    {
        string id = e.GroupKey[(e.GroupKey.LastIndexOf('|') + 1)..];
        if (id == game.Named.Id) return true;
        if (string.Equals(e.Subject, game.Name, StringComparison.OrdinalIgnoreCase)) return !games.Any(g => g.Named.Id == id);
        string text = e.Text;
        foreach (var other in games)
        {
            if (other.Named.Id == game.Named.Id) continue;
            if (other.Named.Id == id || string.Equals(e.Subject, other.Name, StringComparison.OrdinalIgnoreCase)) return false;
            if (other.Name.Length > game.Name.Length && NamesWhole(other.Name, game.Name))
                text = text.Replace(other.Name, " ", StringComparison.OrdinalIgnoreCase);
        }
        return NamesWhole(text, game.Name);
    }

    /// <summary>What changed or went wrong, for a game when one is named (a line for each when the name fits more than one), else at all.</summary>
    private static IEnumerable<AskItem> ActivityAnswer(AskParse p, bool problems) =>
        GamesOf(p).Count > 0 ? ForEachGame(p, g => ActivityLine(p, g, problems)) : p.Leftover.Count > 0 ? [] : [ActivityLine(p, null, problems)];

    private static AskItem ActivityLine(AskParse p, AskGame? game, bool problems)
    {
        var now = p.Host.NowLocal;
        var period = p.Period ?? (problems ? new AskPeriod(now.AddDays(-7), now.AddMinutes(1), "the last 7 days") : new AskPeriod(now.AddDays(-1), now.AddMinutes(1), "the last 24 hours"));
        var rows = p.Host.Activity.Where(e => period.Contains(e.TimeUtc.ToLocalTime())
                && (problems ? e.Level is ActivityLevel.Problem or ActivityLevel.Critical : e.Level is ActivityLevel.Change or ActivityLevel.Problem or ActivityLevel.Critical || e.GroupKey.StartsWith("played|", StringComparison.Ordinal))
                && (game == null || IsAbout(e, game, p.Host.Games)))
            .OrderByDescending(e => e.TimeUtc).ToList();
        string what = problems ? "problem" : "change";
        string title = rows.Count == 0
            ? $"No {what}s {(game != null ? "for " + game.Name + " " : string.Empty)}{PeriodWords(period)}"
            : $"{EnglishText.Count(rows.Count, what)} {(game != null ? "for " + game.Name + " " : string.Empty)}{PeriodWords(period)}";
        return Answer($"activity.{what}|{game?.Named.Id}|{period.Label}", title, "Activity & History", () =>
        {
            var r = AskReply.FromRecords("Activity & History", title).Open(GoTo(p.Host, problems ? "tab.activity.problems" : "page.Activity"));
            foreach (var e in rows.Take(6))
            {
                r.Line($"{RowTime(e, now)} · {e.Text}", e.Level is ActivityLevel.Problem or ActivityLevel.Critical ? AskTone.Warn : AskTone.Normal);
                if (!string.IsNullOrWhiteSpace(e.Detail) && rows.Count <= 2)
                    foreach (string line in e.Detail.Split('\n', StringSplitOptions.RemoveEmptyEntries).Take(6)) r.Line("   " + line.Trim(), AskTone.Muted);
            }
            r.More(rows.Count, 6);
            if (game != null) r.Subject = game;
            return r;
        }, $"{(problems ? "problems" : "what changed")} {(game != null ? $"for {game.Name} " : string.Empty)}{PeriodPhrase(period)}", game, GlyphHistory);
    }

    private static AskReply NormalReply(AskParse p)
    {
        var running = p.Host.Games.Where(g => g.IsRunning).ToList();
        if (running.Count > 0)
        {
            string titleNow = $"No, {string.Join(", ", running.Select(g => g.Name))} {(running.Count == 1 ? "is" : "are")} running";
            var r = (running.Count == 1 ? AskReply.Game(running[0].Name, titleNow, AskTone.Warn).Open(() => p.Host.OpenDetails(running[0])) : AskReply.Smart(titleNow, AskTone.Warn))
                .Line("Its settings stay in place while it runs, and are put back when it exits.");
            var g = running[0];
            r.Button("Put Back Now", () => PressRunning(p.Host, g, "game.putback", $"Put back {g.Name}'s settings now"));
            r.Button("What It Changed", () => AskPreview.For(p.Host, g));
            return r;
        }
        // What Activity & History shows as still not put back, however long ago; else the last week's entries never marked
        // fixed, but for one an earlier run reported and a later put-back of the same thing settled.
        var waiting = p.Host.Attention.Where(a => a.IsCritical).ToList();
        var since = p.Host.NowLocal.AddDays(-7);
        var unfixed = p.Host.Activity.Where(e => e.Level is ActivityLevel.Critical && e.FixedUtc == null && e.TimeUtc.ToLocalTime() > since
                && !p.Host.Activity.Any(f => f.GroupKey == e.GroupKey && f.FixedUtc > e.TimeUtc))
            .OrderByDescending(e => e.TimeUtc).ToList();
        if (waiting.Count > 0 || unfixed.Count > 0)
        {
            var r = AskReply.FromRecords("Activity & History › Problems", "No, something wasn't put back", AskTone.Warn).Open(GoTo(p.Host, "tab.activity.problems"));
            if (waiting.Count > 0) foreach (var a in waiting) r.Line(a.Text + ".", AskTone.Warn);
            else foreach (var e in unfixed.Take(3)) r.Line($"{RowTime(e, p.Host.NowLocal)} · {e.Text}", AskTone.Warn);
            return r;
        }
        var last = p.Host.Activity.Where(e => e.GroupKey.StartsWith("played|", StringComparison.Ordinal)).OrderByDescending(e => e.TimeUtc).FirstOrDefault();
        var ok = AskReply.FromRecords("Activity & History", "Yes, no game is running, and nothing is waiting to be put back", AskTone.Good).Open(GoTo(p.Host, "page.Activity"));
        if (last != null)
        {
            ok.Line($"Last game: {last.Text} ({Ago(last.TimeUtc.ToLocalTime(), p.Host.NowLocal)}).");
            if (!string.IsNullOrWhiteSpace(last.Detail))
                foreach (string line in last.Detail.Split('\n', StringSplitOptions.RemoveEmptyEntries).Take(5)) ok.Line("   " + line.Trim(), AskTone.Muted);
        }
        ok.Line("System tweaks you turned on yourself stay on: they aren't per game.", AskTone.Muted);
        return ok;
    }

    private static IEnumerable<AskItem> GameFacts(AskParse p)
    {
        string? fact = p.Words.FirstOrDefault(w => w is "anticheat" or "cheat" or "achievements" or "cloud" or "coop" or "multiplayer" or "metacritic" or "score" or "rating" or "reviews"
            or "developer" or "developed" or "made" or "publisher" or "released" or "release" or "came" or "come" or "genre" or "controller" or "hdr" or "dlss" or "requirements" or "run");
        if (fact == null) yield break;
        // "who made doom", "when did it come out": the same facts as developer and released.
        bool cameOut = fact is "came" or "come";
        fact = fact switch { "made" or "developed" => "developer", "came" or "come" => "released", _ => fact };
        if (cameOut && !p.Words.Contains("out")) yield break;
        var games = GamesOf(p);
        if (games.Count == 0)
        {
            // "which games have controller support", "games with anti-cheat": a list.
            if (p.Leftover.Count > 0 || !(p.Words.Contains("game") || p.Words.Contains("which"))) yield break;
            if (fact is "controller" or "hdr" or "achievements" or "cloud" or "coop" or "multiplayer" or "anticheat" or "cheat")
                yield return Answer("facts.list|" + fact, $"Games with {FactName(fact)}", "Game details", () => FactList(p.Host, fact), $"games with {FactName(fact)}", null, GlyphGame);
            yield break;
        }
        // Words that are also commands ("hdr on doom") stay commands: a fact is asked, not told.
        if (fact is "hdr" or "dlss" or "controller" && !p.Question && !p.Words.Contains("support") && !p.Words.Contains("supports") && !p.Words.Contains("does") && !p.Words.Contains("have")) yield break;
        if (fact == "run" && !p.Words.Contains("can")) yield break;
        foreach (var item in ForEachGame(p, g => FactItem(p.Host, g, fact))) yield return item;
    }

    /// <summary>One fact about a game, as its Game Details have it.</summary>
    internal static AskItem FactItem(IAskHost host, AskGame g, string fact) => Answer($"facts|{fact}|{g.Named.Id}", FactTitle(host, g, fact), "Game details", () => FactReply(host, g, fact),
        fact is "requirements" or "run" ? $"can my pc run {g.Name}" : $"does {g.Name} support {FactName(fact)}", g);

    private static string FactName(string fact) => fact switch
    {
        "anticheat" or "cheat" => "anti-cheat", "coop" => "co-op", "controller" => "controller support", "hdr" => "HDR", "dlss" => "DLSS", "cloud" => "cloud saves",
        "requirements" or "run" => "requirements", _ => fact,
    };

    private static bool Has(IAskHost host, AskGame g, string fact)
    {
        if (fact is "anticheat" or "cheat") return !string.IsNullOrEmpty(g.Entry.DetectedAntiCheat);
        string needle = fact switch { "controller" => "controller", "hdr" => "hdr", "achievements" => "achievement", "cloud" => "cloud", "coop" => "co-op", "multiplayer" => "multi", _ => fact };
        return PlayModesOf(host, g).Any(m => m.Contains(needle, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>
    /// A game's features and rating from its store listing: Steam's, else RAWG's, as Game Details and the Library's
    /// Filters read them (StoreFacts), so a list here and the Library it opens hold the same games.
    /// </summary>
    private static IReadOnlyList<string> PlayModesOf(IAskHost host, AskGame g) =>
        host.SteamDetails(g) is { } d ? d.PlayModes : host.RawgDetails(g)?.PlayModes ?? [];

    private static AgeRating? RatingOf(IAskHost host, AskGame g) =>
        host.SteamDetails(g) is { } d ? d.Rating : AgeRating.FromName(host.RawgDetails(g)?.EsrbRating);

    /// <summary>A game's developers, as Steam lists them ("A, B"), else RAWG's; empty when neither is stored.</summary>
    internal static string DevelopersOf(IAskHost host, AskGame g) => host.SteamDetails(g) is { } d ? d.Developers : host.RawgDetails(g)?.Developer ?? string.Empty;

    /// <summary>A game's genres, Steam's, else RAWG's.</summary>
    internal static IReadOnlyList<string> GenresOf(IAskHost host, AskGame g) => host.SteamDetails(g) is { } d ? d.Genres : host.RawgDetails(g)?.Genres ?? [];

    /// <summary>RAWG says nothing of HDR, cloud saves or achievements for any game, so their absence there is no answer.</summary>
    private static bool RawgKnows(string fact) => fact is not ("hdr" or "cloud" or "achievements");

    /// <summary>Whose listing a game's facts are read from: Steam's, else RAWG's, or null when neither is stored.</summary>
    private static string? ListedBy(IAskHost host, AskGame g) => host.SteamDetails(g) != null ? "Steam" : host.RawgDetails(g) != null ? "RAWG" : null;

    /// <summary>RAWG's date ("2017-07-25") as a person writes it; as it is when it isn't one.</summary>
    private static string RawgDate(string date) =>
        DateTime.TryParseExact(date, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var d) ? d.ToString("MMM d, yyyy", CultureInfo.CurrentCulture) : date;

    private static string FactTitle(IAskHost host, AskGame g, string fact)
    {
        var d = host.SteamDetails(g);
        var rawg = d == null ? host.RawgDetails(g) : null;
        string developer = DevelopersOf(host, g), publisher = d?.Publishers ?? rawg?.Publisher ?? string.Empty;
        string released = d?.ReleaseDate ?? RawgDate(rawg?.ReleaseDate ?? string.Empty);
        var genres = GenresOf(host, g);
        return fact switch
        {
            "anticheat" or "cheat" => string.IsNullOrEmpty(g.Entry.DetectedAntiCheat) ? $"No anti-cheat found in {g.Name}'s folder" : $"{g.Name} uses {g.Entry.DetectedAntiCheat}",
            "metacritic" or "score" or "rating" or "reviews" => (d?.MetacriticScore ?? rawg?.Metacritic) is int m ? $"{g.Name}: Metacritic {m}" + (d?.ReviewSummary is { Length: > 0 } rs ? $", {rs} on Steam" : string.Empty)
                : d?.ReviewSummary is { Length: > 0 } s ? $"{g.Name}: {s} on Steam" : $"No score known for {g.Name}",
            "developer" or "developed" => developer.Length > 0 ? $"{g.Name} is by {developer}" : $"{g.Name}'s developer isn't known",
            "publisher" => publisher.Length > 0 ? $"{g.Name} is published by {publisher}" : $"{g.Name}'s publisher isn't known",
            "released" or "release" => released.Length > 0 ? $"{g.Name} came out {released}" : $"{g.Name}'s release date isn't known",
            "genre" => genres.Count > 0 ? $"{g.Name}: {string.Join(", ", genres)}" : $"{g.Name}: {g.Entry.Category}",
            "dlss" => g.Entry.DlssLastRun != null ? $"{g.Name} uses DLSS" : $"No DLSS seen for {g.Name} yet",
            "requirements" or "run" => $"{g.Name}'s requirements beside your PC",
            _ => ListedBy(host, g) is not { } store ? $"{g.Name}: not known (no store listing)"
                : rawg != null && !RawgKnows(fact) ? $"{g.Name}: not known (it has no Steam listing, and RAWG doesn't say)" : Has(host, g, fact) ? $"Yes: {store} lists {FactName(fact)} for {g.Name}" : $"{store} doesn't list {FactName(fact)} for {g.Name}",
        };
    }

    private static AskReply FactReply(IAskHost host, AskGame g, string fact)
    {
        var r = AskReply.Game(g.Name, FactTitle(host, g, fact), FactTitle(host, g, fact).StartsWith("Yes", StringComparison.Ordinal) ? AskTone.Good : AskTone.Normal)
            .Open(() => host.OpenDetails(g, null));
        r.Subject = g;
        switch (fact)
        {
            case "hdr":
                r.Line($"Its HDR in TrayTrigger: {HdrLabel(g.Entry.Hdr)}. TrayTrigger switches your display's HDR while it runs; the game's own HDR setting is in its menus.", AskTone.Muted);
                break;
            case "controller":
                r.Line("TrayTrigger can't change a game's own controller settings; Steam Input and the game's menus do that.", AskTone.Muted);
                break;
            case "anticheat" or "cheat":
                if (!string.IsNullOrEmpty(g.Entry.DetectedAntiCheat)) r.Line("Some anti-cheat blocks changes to a game's process. If it won't start, try Play Without Changes.", AskTone.Muted);
                break;
            case "dlss":
                r.Line($"DLSS Override: {(g.Card is ViewModels.GameCardViewModel c && c.DlssOverrideOn ? "on" : "off")}.", AskTone.Muted);
                break;
            case "requirements" or "run":
                r.Line("Game Details shows each requirement beside your PC's.", AskTone.Muted);
                return r;
        }
        // Anti-cheat and DLSS are what TrayTrigger saw in the game itself, not what a store says.
        if (fact is "anticheat" or "cheat" or "dlss") return r;
        r.Line(ListedBy(host, g) switch
        {
            "Steam" => "From Steam's store listing.",
            "RAWG" => "From RAWG's listing: this game has none from Steam.",
            _ => "Facts come from Steam's store listing, or RAWG's; this game has neither.",
        }, AskTone.Muted);
        return r;
    }

    private static AskReply FactList(IAskHost host, string fact)
    {
        var list = host.Games.Where(g => !g.Entry.IsHidden && Has(host, g, fact)).OrderBy(g => g.Name).ToList();
        var r = AskReply.FromRecords("Library", $"{EnglishText.Count(list.Count, "game")} with {FactName(fact)}");
        // A store feature is a tick in the Library's Features; anti-cheat has no filter.
        r = list.Count > 0 && StoreFacts.Features.Any(f => f.Key == fact) ? r.ShowInLibrary(host, ["feature:" + fact]) : r.Open(GoTo(host, "page.Library"));
        foreach (var g in list.Take(12)) r.GameRow(g, () => host.OpenDetails(g), fact is "anticheat" or "cheat" ? g.Entry.DetectedAntiCheat : null);
        r.More(list.Count, 12);
        r.Line(fact is "anticheat" or "cheat" ? "Found in each game's folder." : "From the store listings: only games with one are known.", AskTone.Muted);
        return r;
    }
}
