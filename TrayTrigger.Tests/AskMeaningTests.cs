using System.IO;
using System.Linq;
using TrayTrigger.Models;
using TrayTrigger.Services.Ask;

namespace TrayTrigger.Tests;

/// <summary>
/// Games by description, Activity by meaning and taught wordings for other games: the rules around the matching model's
/// numbers (which words each answers), and what needs no model at all.
/// </summary>
public class AskMeaningTests
{
    [Theory]
    [InlineData("a scary co-op game", true)]
    [InlineData("fantasy rpg with dragons", true)]
    [InlineData("show me something like doom", true)]
    [InlineData("Have discord to launch with co-op collection.", false)]
    [InlineData("how do i add games", false)]
    [InlineData("what is a co-op game", false)]
    [InlineData("can my pc run rdr2", false)]
    // What a game, a launcher or the PC does is a problem to help with, never a list of games.
    [InlineData("steam not detecting my games on another drive", false)]
    [InlineData("game keeps using integrated graphics instead of nvidia", false)]
    [InlineData("games recompile shaders after every driver update", false)]
    [InlineData("quit the epic launcher after the game starts", false)]
    [InlineData("epic launcher starts itself up", false)]
    [InlineData("launcher i can use with a controller on my tv", false)]
    [InlineData("installed games show as not installed", false)]
    [InlineData("online games have high ping", false)]
    [InlineData("co-op games drop connection", false)]
    [InlineData("ubisoft connect keeps asking me to log in", false)]
    // The same words in a description still are one.
    [InlineData("a game that starts slow but gets good", true)]
    [InlineData("a story about someone stuck in time", true)]
    [InlineData("sci fi game set in space", true)]
    [InlineData("games similar to doom", true)]
    [InlineData("games with great graphics", true)]
    [InlineData("action games not played yet", true)]
    [InlineData("games not on steam", true)]
    [InlineData("a game i haven't finished", true)]
    [InlineData("what games are on steam", true)]
    [InlineData("steam rpgs", true)]
    [InlineData("play something scary", true)]
    public void DescribesAGame_OnlyDescriptions(string words, bool expected) => Assert.Equal(expected, AskCatalogue.DescribesAGame(words));

    [Theory]
    [InlineData("when did my sound settings change", true)]
    [InlineData("what happened with my display", true)]
    [InlineData("did my backup work", true)]
    [InlineData("was hdr on last night", true)]
    [InlineData("Please add MSI afterburner to start with all my games", false)]
    [InlineData("Have discord to launch with co-op collection.", false)]
    [InlineData("how do i see what changed", false)]
    public void AsksAboutThePast_OnlyHistoryQuestions(string words, bool expected) => Assert.Equal(expected, AskCatalogue.AsksAboutThePast(words));

    [Fact]
    public void GamesThatFit_ListsTheGames_AndSaysItIsAFit()
    {
        var host = new FakeAskHost();
        var rdr2 = host.Games.First(g => g.Named.Id == "rdr2");
        var item = AskCatalogue.GamesThatFit(host, "an outlaw western", [("rdr2", 0.7)]);
        Assert.NotNull(item);
        Assert.Contains(rdr2.Name, item!.Title);
        var reply = item.Run!();
        Assert.Contains(reply.Lines, l => l.Text.StartsWith(rdr2.Name, StringComparison.Ordinal));
        Assert.Contains(reply.Lines, l => l.Text.Contains("isn't always a right one", StringComparison.Ordinal));
        Assert.Null(AskCatalogue.GamesThatFit(host, "how do i add games", [("rdr2", 0.7)]));
    }

    /// <summary>These lines come from the model's reading of the library: a wording taught for one couldn't bring it back.</summary>
    [Fact]
    public void GamesAndActivityLines_AreNotLearned()
    {
        var host = new FakeAskHost();
        var entry = new ActivityEntry { Text = "Default audio device changed to Headphones", TimeUtc = DateTime.UtcNow.AddDays(-1) };
        host.ActivityList.Add(entry);
        var engine = new AskEngine(host);
        var games = AskCatalogue.GamesThatFit(host, "an outlaw western", [("rdr2", 0.7)])!;
        var activity = AskCatalogue.ActivityThatFits(host, "when did my sound settings change", [(entry.Id, 0.6)])!;
        Assert.False(engine.Learn("an outlaw western", games));
        Assert.False(engine.Learn("when did my sound settings change", activity));
        Assert.Empty(host.Settings.AskLearnedPhrases);
    }

    [Fact]
    public void ActivityThatFits_NewestFirst_OnlyForThePast()
    {
        var host = new FakeAskHost();
        var older = new ActivityEntry { Text = "Played Hades · 1h", Detail = "Sound output: Speakers → Headphones", TimeUtc = DateTime.UtcNow.AddDays(-3) };
        var newer = new ActivityEntry { Text = "Default audio device changed to Headphones", TimeUtc = DateTime.UtcNow.AddDays(-1) };
        host.ActivityList.AddRange([older, newer]);
        var item = AskCatalogue.ActivityThatFits(host, "when did my sound settings change", [(older.Id, 0.6), (newer.Id, 0.55)]);
        var lines = item!.Run!().Lines.Select(l => l.Text).ToList();
        Assert.True(lines.FindIndex(l => l.Contains(newer.Text)) < lines.FindIndex(l => l.Contains(older.Text)));
        Assert.Null(AskCatalogue.ActivityThatFits(host, "how do i change my sound", [(older.Id, 0.6)]));
    }

    [Fact]
    public void ActivityText_IsTheLineAndTheFirstDetail()
    {
        var entry = new ActivityEntry { Text = "Played Hades · 1h", Detail = "Sound output: Speakers → Headphones\nHDR on" };
        Assert.Equal("Played Hades · 1h. Sound output: Speakers → Headphones", AskModelHook.ActivityText(entry));
    }

    [Fact]
    public void TaughtWording_WithAGame_IsOfferedForAnotherGame_WithoutAModel()
    {
        var (engine, host) = AskEngineTests.New();
        var play = engine.Ask("play rdr2 ").First();
        engine.Learn("yeet rdr2", play);
        var hades = host.Games.First(g => g.Named.Id != "rdr2" && engine.Ask("play " + g.Name + " ").First().Tier == AskTier.Do);
        var offered = engine.Ask("yeet " + hades.Name);
        Assert.Contains(offered, i => i.Group == "Did you mean" && i.Title.Contains(hades.Name, StringComparison.Ordinal) && i.Tier != AskTier.Do);
    }

    [Fact]
    public void ALineThatActsOnAGame_IsReportedForRecent()
    {
        var (engine, _) = AskEngineTests.New();
        var acted = new List<object>();
        engine.ActedOn = acted.Add;
        var play = engine.Ask("play rdr2 ").First();
        engine.Remember(play, play.Run!());
        Assert.IsType<AskGame>(Assert.Single(acted));
        var answer = engine.Ask("what version am i on").First();
        engine.Remember(answer, answer.Run!());
        Assert.Single(acted);
    }

    [Fact]
    public void TheCommandModel_FilesMatchTheirPinnedChecksums()
    {
        string folder = Path.Combine(SourceTree.Root, ".ask-model", "mt");
        if (!File.Exists(Path.Combine(folder, AskModel.ModelFile))) return;
        foreach (var (file, sha, bytes) in AskModel.Commands.Files)
        {
            Assert.True(AskModel.Matches(Path.Combine(folder, file), sha), file);
            Assert.Equal(bytes, new FileInfo(Path.Combine(folder, file)).Length);
        }
    }
}
