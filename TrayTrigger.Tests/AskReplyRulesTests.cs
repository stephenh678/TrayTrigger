using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using TrayTrigger.Services.Ask;
using Xunit;

namespace TrayTrigger.Tests;

/// <summary>
/// Every Smart Search reply follows the same rules (docs/search-standard.md): a source of one known kind, the answer as
/// its title, plain lines with no links in them, at most three actions with the Enter action first, fixed action words,
/// and no Enter action right after a change.
/// </summary>
public class AskReplyRulesTests
{
    /// <summary>The action words a reply may use. A new one is a decision: add it to docs/search-standard.md too.</summary>
    private static readonly Regex Approved = new(
        "^(Show setting|Show in Library|Read in Help|Show more|Open .+|Turn .+|Change|Switch to .+|Follow its profile|Run .+|Play|Play Without Changes|Play one at random|Undo|Cancel|"
        + "Put back now|What it changed|Suspend|Resume|Check for a new driver|Check for Updates|Verify files|What can I ask)$");

    /// <summary>The actions drawn as links: they open Help or a web page.</summary>
    private static readonly Regex OpensHelpOrWeb = new("^(Read in Help|Open driver page)$");

    /// <summary>The examples, and other questions that reach each kind of reply.</summary>
    private static IEnumerable<string> Questions() =>
        AskExamples.Areas.SelectMany(a => a.Lines).Select(l => l.Split("  (")[0])
            .Concat([
                "what is hags", "help hdr", "how do i add a game", "is my graphics driver up to date", "what's my gpu", "version",
                "doom the dark ages won't start", "outer stutters", "notifications pop up while i play", "how many tools", "how many games",
                "games not played in 6 months", "what's running", "is my pc back to normal", "what did i play last", "profile witcher",
                "cores witcher", "hdr witcher", "remove doom", "hidden games", "verbose logging", "verbose logging on", "theme",
                "a scary co-op game", "longest streak", "what can i ask", "undo", "close smart search", "requirements witcher",
                "my mouse leaves the game", "sound comes out of my tv", "launcher pops up", "fan is loud", "dlss witcher", "theme",
                "most played", "how long rdr2", "biggest games", "is witcher installed",
            ]);

    public static IEnumerable<object[]> Cases() => Questions().Distinct().Select(q => new object[] { q });

    [Theory]
    [MemberData(nameof(Cases))]
    public void EveryReply_FollowsTheRules(string typed)
    {
        var host = new FakeAskHost(runningId: "w3");
        var engine = new AskEngine(host);
        engine.Context.Running = host.Game("w3");
        foreach (var item in engine.Ask(typed + " ", includeFind: false).Take(3))
        {
            var reply = item.Preview?.Invoke() ?? item.Run?.Invoke();
            if (reply == null) continue;
            Check(reply, $"{typed} → {item.Title}");
            // Change opens a setting's choices in its place: they follow the rules too.
            if (reply.Buttons.FirstOrDefault(b => b.Label == "Change")?.Run() is { } choices) Check(choices, $"{typed} → {item.Title} → Change");
        }
    }

    /// <summary>
    /// A reply that lists your games shows each as a row that opens its Game Details, as Search's game rows do, and keeps
    /// Open Library as its Enter action (docs/search-standard.md, rule 14). A game's name as plain text would be a dead end.
    /// </summary>
    [Theory]
    [InlineData("library.noprofile", "games with no profile")]
    [InlineData("library.unplayed", "games not played in 6 months")]
    [InlineData("library.size", "biggest games")]
    [InlineData("library.hidden", "hidden games")]
    [InlineData("facts.list", "games with anti-cheat")]
    public void ListsOfYourGames_AreRowsThatOpenGameDetails(string key, string typed)
    {
        var host = new FakeAskHost();
        foreach (var g in host.GameList)
        {
            g.Entry.InstallSizeBytes = 1_000_000_000;
            g.Entry.DetectedAntiCheat = "Easy Anti-Cheat";
        }
        host.GameList[0].Entry.IsHidden = true;
        var engine = new AskEngine(host);
        var item = engine.Ask(typed + " ", includeFind: false).First(i => i.Key.StartsWith(key, StringComparison.Ordinal));
        var reply = (item.Preview?.Invoke() ?? item.Run?.Invoke())!;
        var names = host.GameList.Select(g => g.Name).ToList();
        var rows = reply.Lines.Where(l => l.Row != null).ToList();

        Assert.NotEmpty(rows);
        Assert.DoesNotContain(reply.Lines, l => l.Row == null && names.Any(n => l.Text == n || l.Text.StartsWith(n + " · ", StringComparison.Ordinal)));
        Assert.Contains(reply.OpenLabel, new[] { "Open Library", "Show in Library" });
        rows[0].Row!.Open();
        Assert.Contains(host.Done, d => d.StartsWith("details:", StringComparison.Ordinal));
    }

    /// <summary>A hidden game stays out of the biggest games, as it does out of every other list, and out of their total.</summary>
    [Fact]
    public void BiggestGames_LeaveOutHiddenOnes()
    {
        var host = new FakeAskHost();
        host.Game("w3").Entry.InstallSizeBytes = 100L << 30;
        host.Game("w3").Entry.IsHidden = true;
        host.Game("doom").Entry.InstallSizeBytes = 50L << 30;
        var reply = new AskEngine(host).Ask("biggest games ", includeFind: false).First(i => i.Key == "library.size").Run!()!;
        Assert.StartsWith(host.Game("doom").Name, reply.Title);
        Assert.Single(reply.Lines, l => l.Row != null);
        Assert.Contains(reply.Lines, l => l.Text.StartsWith("50 GB in all", StringComparison.Ordinal));
    }

    /// <summary>A game only RAWG lists is answered from RAWG, so "games with co-op" and "does it support co-op" agree.</summary>
    [Theory]
    [InlineData("does cyberpunk 2077 support coop", "Yes: RAWG lists co-op for Cyberpunk 2077")]
    [InlineData("does cyberpunk 2077 support achievements", "RAWG doesn't list achievements for Cyberpunk 2077")]
    [InlineData("who made cyberpunk 2077", "Cyberpunk 2077 is by CD Projekt Red")]
    [InlineData("does ori and the blind forest support coop", "Ori and the Blind Forest: not known (no store listing)")]
    public void FactsOfAGameNotOnSteam_ComeFromRawg(string typed, string title)
    {
        var host = new FakeAskHost();
        host.Rawg["cp"] = new Models.RawgGameDetails { Developer = "CD Projekt Red", PlayModes = ["Co-op"] };
        var item = new AskEngine(host).Ask(typed + " ", includeFind: false).First(i => i.Key.StartsWith("facts|", StringComparison.Ordinal));
        Assert.Equal(title, item.Title);
        Assert.Contains(item.Run!()!.Lines, l => l.Text.Contains("RAWG", StringComparison.Ordinal));
    }

    /// <summary>
    /// A list whose every condition is a Library filter opens the Library showing the same games, with just those ticks;
    /// any other keeps a plain Open Library (docs/search-standard.md, rule 14).
    /// </summary>
    [Theory]
    [InlineData("library.noprofile", "games with no profile", "library::profile:off")]
    [InlineData("library.hidden", "hidden games", "library:Hidden:")]
    [InlineData("facts.list", "which games have co-op", "library::feature:coop")]
    [InlineData("facts.list", "games with anti-cheat", null)]
    [InlineData("library.size", "biggest games", null)]
    [InlineData("library.unplayed", "games not played in 6 months", null)]
    public void ListsThatAreFilters_ShowTheSameGamesInTheLibrary(string key, string typed, string? opens)
    {
        var host = new FakeAskHost();
        foreach (var g in host.GameList)
        {
            g.Entry.InstallSizeBytes = 1_000_000_000;
            g.Entry.DetectedAntiCheat = "Easy Anti-Cheat";
        }
        host.GameList[0].Entry.IsHidden = true;
        var item = new AskEngine(host).Ask(typed + " ", includeFind: false).First(i => i.Key.StartsWith(key, StringComparison.Ordinal));
        var reply = (item.Preview?.Invoke() ?? item.Run?.Invoke())!;

        Assert.Equal(opens == null ? "Open Library" : "Show in Library", reply.OpenLabel);
        reply.EnterAction!.Run();
        if (opens == null) Assert.DoesNotContain(host.Done, d => d.StartsWith("library:", StringComparison.Ordinal));
        else Assert.Contains(opens, host.Done);
    }

    /// <summary>
    /// Conditions alone are answered from the library itself, first, without the matching model: the games as rows and
    /// Show in Library with the same ticks or collection.
    /// </summary>
    [Theory]
    [InlineData("epic games i haven't played", "library::status:neverplayed,launcher:epic")]
    [InlineData("games in my couch collection", "library::collection:Couch")]
    [InlineData("controller games i haven't played", "library::status:neverplayed,feature:controller")]
    [InlineData("which games have notes", "library::status:notes")]
    public void ConditionsAlone_ListTheGames_AndShowThemInTheLibrary(string typed, string opens)
    {
        var host = new FakeAskHost();
        var game = host.GameList[1];
        game.Entry.Notes = "Use the Reshade preset";
        game.Entry.IsSteamGame = false;
        game.Entry.IsEpicGame = true;
        game.Entry.LastPlayed = null;
        game.Entry.Collections = ["Couch"];
        host.Details[game.Named.Id] = new TrayTrigger.Models.SteamAppDetails { PlayModes = ["Full controller support"] };

        var items = new AskEngine(host).Ask(typed + " ", includeFind: false);
        var top = items.First();
        Assert.True(top.Key.StartsWith("games.meeting|", StringComparison.Ordinal), string.Join(" | ", items.Take(4).Select(i => $"{i.Key} {i.Score:0.00}")));
        var reply = (top.Preview?.Invoke() ?? top.Run?.Invoke())!;
        Assert.Contains(reply.Lines, l => l.Row?.Title == game.Name);
        Assert.Equal("Show in Library", reply.OpenLabel);
        reply.EnterAction!.Run();
        Assert.Contains(opens, host.Done);
    }

    /// <summary>"notes for &lt;game&gt;": the note's lines, Enter opens its Game Details on Notes, and Play beside it.</summary>
    [Fact]
    public void NotesForAGame_ReadsItsNote_AndOpensItsNotesTab()
    {
        var host = new FakeAskHost();
        var game = host.GameList[0];
        game.Entry.Notes = "Mods in C:\\Games\\Mods\nUse the HD preset";
        var item = new AskEngine(host).Ask($"notes for {game.Name} ", includeFind: false).First();
        Assert.StartsWith("game.notes|", item.Key);
        var reply = item.Run!()!;
        Assert.Equal($"Your notes on {game.Name}", reply.Title);
        Assert.Contains(reply.Lines, l => l.Text == "Use the HD preset" && l.Note);
        Assert.Equal("Open Game Details", reply.OpenLabel);
        Assert.Contains(reply.Buttons, b => b.Label == "Play");
        reply.EnterAction!.Run();
        Assert.Contains(host.Done, d => d.Contains("Notes", StringComparison.Ordinal));
    }

    /// <summary>
    /// Smart Search's panel draws a link only for an action that opens Help or a web page (AskButton.Link); everything else,
    /// "Also:" answers and example questions included, is a button (Pill). docs/search-standard.md, Actions.
    /// </summary>
    [Fact]
    public void ThePanel_DrawsALink_OnlyForHelpOrAWebPage()
    {
        var dir = new System.IO.DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null && !System.IO.File.Exists(System.IO.Path.Combine(dir.FullName, "TrayTrigger.csproj"))) dir = dir.Parent;
        string code = System.IO.File.ReadAllText(System.IO.Path.Combine(dir!.FullName, "Views", "AskPanel.xaml.cs"));
        // Link( is declared and called once, by LinkBlock; LinkBlock by Pill and for an action whose Link is set.
        Assert.Equal(2, Regex.Matches(code, @"(?<![A-Za-z.])Link\(").Count);
        var blocks = Regex.Matches(code, @"LinkBlock\((?!string)[^\n]*").Select(m => m.Value).ToList();
        Assert.All(blocks, b => Assert.True(b.StartsWith("LinkBlock(label", StringComparison.Ordinal) || b.Contains(".Label"), b));
        Assert.Contains("Where(b => b.Link)", code);
        Assert.Contains("opens is { Link: true }", code);
    }

    [Fact]
    public void HelpTopics_AnswerInTheChat_BeforeOpeningHelp()
    {
        var host = new FakeAskHost();
        bool opened = false;
        host.PlaceList.Add(new AskPlace("help.profiles/hdr", "Enable HDR (profile)", "profiles", "Help · Profiles", () => opened = true, IsHelp: true));
        var reply = AskCatalogue.TopicReply(host, "profiles/hdr", () => opened = true);
        Assert.False(opened);
        Assert.Equal(AskSourceKind.Help, reply.Kind);
        // Enter reads on here first; the Help window is still one click away.
        Assert.Equal("Show more", reply.EnterAction!.Label);
        Assert.Equal("Read in Help", reply.OpenLabel);
        Assert.NotNull(reply.OpenRun);
    }

    [Fact]
    public void AfterAChange_EnterDoesNothing()
    {
        var host = new FakeAskHost();
        var engine = new AskEngine(host);
        var item = engine.Ask("verbose logging on ", includeFind: false).First(i => i.Key.StartsWith("control|", StringComparison.Ordinal));
        var reply = item.Run!()!;
        // A setting changes as on its page: no Undo, its switch flips it back; and a second Enter does nothing.
        Assert.Null(reply.Undo);
        Assert.NotNull(reply.Switch);
        Assert.Null(reply.EnterAction);
    }

    internal static void Check(AskReply reply, string what)
    {
        if (reply.Kind == AskSourceKind.Status)
        {
            // Short news: one grey line, nothing else.
            Assert.True(reply.Title.Length > 0, what);
            Assert.Empty(reply.Lines);
            Assert.Empty(reply.Buttons);
            Assert.Null(reply.OpenRun);
            return;
        }
        Assert.True(reply.Source.Length > 0, what);
        Assert.True(reply.Title.Length > 0, what);
        // No links inside sentences: actions are in the row.
        Assert.DoesNotContain(reply.Lines, l => l.Text.Contains('[') || (l.Items?.Any(i => i.Contains('[')) ?? false));
        // Smart Search speaking for itself opens nothing.
        if (reply.Kind == AskSourceKind.Smart) Assert.Null(reply.OpenRun);
        // A change has no Enter action, so a double Enter changes nothing.
        if (reply.Undo != null || reply.JustDid) Assert.Null(reply.EnterAction);
        // One row: the Enter action, then at most enough others to make three.
        int actions = reply.Buttons.Count + (reply.OpenRun != null ? 1 : 0);
        Assert.True(actions <= 3, $"{what}: {actions} actions ({string.Join(", ", reply.Buttons.Select(b => b.Label))})");
        foreach (var b in reply.Buttons)
        {
            Assert.True(Approved.IsMatch(b.Label), $"{what}: \"{b.Label}\" isn't one of the fixed action words");
            // One standard for Search and TrayTrigger's pages: every action is a button; a link only opens Help or a web page.
            Assert.True(b.Link == OpensHelpOrWeb.IsMatch(b.Label),
                $"{what}: \"{b.Label}\" is drawn as a {(b.Link ? "link" : "button")}; only Read in Help and a web page are links (docs/search-standard.md, Actions)");
        }
        if (reply.EnterAction is { } enter)
            Assert.True(Approved.IsMatch(enter.Label), $"{what}: Enter's \"{enter.Label}\"");
        foreach (var also in reply.AlsoItems) Assert.True(also.Kind.Length > 0, what);
        // An empty answer says so once, in its title (rule 12).
        Assert.DoesNotContain(reply.Lines, l => Regex.IsMatch(l.Text, @"^0 (sessions?|MB)\b"));
    }
}
