using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using TrayTrigger.Models;
using TrayTrigger.Services;
using TrayTrigger.Services.Ask;
using TrayTrigger.ViewModels;
using Xunit;

namespace TrayTrigger.Tests;

/// <summary>Steam's player tags and age rating: read from the store lookup, shown in Game Details, and used by Smart Search.</summary>
public class SteamTagsAndRatingTests
{
    // Trimmed from a real IStoreBrowseService/GetItems answer (2026-12-14): one rated game, one with no rating, one not found.
    private const string StoreAnswer = """
        {"response":{"store_items":[
          {"id":292030,"success":1,"appid":292030,"name":"The Witcher 3",
           "tags":[{"tagid":122,"weight":972},{"tagid":1695,"weight":1156},{"tagid":99999,"weight":2000}],
           "game_rating":{"rating":"m","descriptors":["Blood and Gore","Intense Violence"],"required_age":17}},
          {"id":620,"success":1,"appid":620,"name":"Portal 2","tags":[{"tagid":1742,"weight":500}]},
          {"id":1,"success":2,"appid":1}
        ]}}
        """;

    private static readonly Dictionary<int, string> Names = new() { [122] = "RPG", [1695] = "Open World", [1742] = "Story Rich" };

    [Fact]
    public void StoreAnswer_GivesTagNamesMostUsedFirst_AndTheRating()
    {
        using var doc = JsonDocument.Parse(StoreAnswer);
        var items = SteamMetadataService.ParseStoreItems(doc.RootElement, Names).ToDictionary(i => i.AppId, i => i.Item);

        Assert.Equal(["292030", "620"], items.Keys.OrderByDescending(k => k.Length).ToArray());
        // A tag number with no name is left out; the rest go by weight, not by the order Steam listed them.
        Assert.Equal(["Open World", "RPG"], items["292030"].Tags);
        Assert.Equal("m", items["292030"].AgeRatingCode);
        Assert.Equal(["Blood and Gore", "Intense Violence"], items["292030"].ContentWarnings);
        Assert.Null(items["620"].AgeRatingCode);
        Assert.Empty(items["620"].ContentWarnings);
    }

    [Theory]
    [InlineData("e", "E", "Everyone", true)]
    [InlineData("e10", "E10+", "Everyone 10+", true)]
    [InlineData("t", "T", "Teen", false)]
    [InlineData("M", "M", "Mature 17+", false)]
    [InlineData("ao", "AO", "Adults Only 18+", false)]
    public void SteamCodes_MapToEsrbRatings(string code, string shortName, string name, bool kidFriendly)
    {
        var rating = AgeRating.FromSteamCode(code)!;
        Assert.Equal(shortName, rating.Short);
        Assert.Equal(name, rating.Name);
        Assert.Equal(kidFriendly, rating.KidFriendly);
    }

    [Fact]
    public void PendingOrUnknownRatings_AreNone_AndRawgNamesMapTheSame()
    {
        Assert.Null(AgeRating.FromSteamCode("rp"));
        Assert.Null(AgeRating.FromSteamCode(null));
        Assert.Null(AgeRating.FromName("Rating Pending"));
        Assert.Equal(AgeRating.FromSteamCode("e10"), AgeRating.FromName("Everyone 10+"));
        Assert.Equal(AgeRating.FromSteamCode("m"), AgeRating.FromName("Mature"));
    }

    /// <summary>The Tags row says only what the line under the name and the store's pills don't, five at most.</summary>
    [Fact]
    public void TagsRow_SkipsWhatIsAlreadySaid()
    {
        var shown = GameDetailsViewModel.ShownTags(
            ["Open World", "RPG", "Singleplayer", "Story Rich", "Vampire", "Atmospheric", "Medieval", "Gothic", "Dark"],
            ["RPG", "Open World", "Single-player"], "Action RPG").ToList();
        Assert.Equal(["Story Rich", "Vampire", "Atmospheric", "Medieval", "Gothic"], shown);
    }

    [Fact]
    public void GameText_ReadsTheDeveloperAndTags()
    {
        var host = new FakeAskHost();
        host.Details["w3"] = new SteamAppDetails { Developers = "CD PROJEKT RED", Genres = ["RPG"], Tags = ["RPG", "Open World", "Story Rich"] };
        string text = AskModelHook.GameText(host, host.Game("w3"));
        Assert.Contains("By CD PROJEKT RED", text);
        Assert.Contains("Open World, Story Rich", text);
        Assert.DoesNotContain("RPG, RPG", text);
    }

    [Fact]
    public void LibraryFilters_FindTheConditions_AndKeepTheRightGames()
    {
        var host = new FakeAskHost();
        host.Details["ori"] = new SteamAppDetails { Developers = "Moon Studios", AgeRatingCode = "e" };
        host.Details["w3"] = new SteamAppDetails { Developers = "CD PROJEKT RED", AgeRatingCode = "m" };

        var kids = AskCatalogue.LibraryFilters(host, "a pretty game for kids");
        Assert.Equal(["rated E or E10+"], kids.Select(f => f.Said));
        Assert.True(kids[0].Keeps(host.Game("ori")));
        Assert.False(kids[0].Keeps(host.Game("w3")));
        Assert.False(kids[0].Keeps(host.Game("doom"))); // no rating: not called kid-friendly

        var unplayed = AskCatalogue.LibraryFilters(host, "a relaxing game i haven't played");
        Assert.Equal(["you haven't played"], unplayed.Select(f => f.Said));
        Assert.False(unplayed[0].Keeps(host.Game("rdr2"))); // played

        var by = AskCatalogue.LibraryFilters(host, "something by cd projekt red");
        Assert.Equal(["by CD PROJEKT RED"], by.Select(f => f.Said));
        Assert.True(by[0].Keeps(host.Game("w3")));
        Assert.False(by[0].Keeps(host.Game("ori")));

        // Co-op is a store feature, as the Library's Features read it; "scary" is left for the description.
        Assert.Equal(["with co-op"], AskCatalogue.LibraryFilters(host, "a scary co-op game").Select(f => f.Said));
        Assert.True(AskCatalogue.DescribesBeyondFilters("a scary co-op game", AskCatalogue.LibraryFilters(host, "a scary co-op game")));
    }

    /// <summary>
    /// A launcher, a collection of the player's and a store feature are conditions too, each with what the Library shows
    /// the same games with, so the list's Show in Library opens on them (docs/search-standard.md, rule 14).
    /// </summary>
    [Fact]
    public void LibraryFilters_ReadLaunchersCollectionsAndFeatures()
    {
        var host = new FakeAskHost();
        host.Details["hades"] = new SteamAppDetails { PlayModes = ["Single-player", "Online Co-op", "Full controller support"] };
        host.Game("hades").Entry.Collections = ["Couch", "Co-op"];

        var steam = AskCatalogue.LibraryFilters(host, "steam games i haven't played");
        Assert.Equal(["you haven't played", "from Steam"], steam.Select(f => f.Said));
        Assert.Equal(["status:neverplayed", "launcher:steam"], steam.SelectMany(f => f.FilterKeys!));
        Assert.False(AskCatalogue.DescribesBeyondFilters("steam games i haven't played", steam));

        var epic = AskCatalogue.LibraryFilters(host, "epic games");
        Assert.Equal(["launcher:epic"], epic.Single().FilterKeys);

        // The collection called Co-op is the collection, not the feature, when "collection" follows its name.
        var couch = AskCatalogue.LibraryFilters(host, "co-op games in my couch collection");
        Assert.Equal(["in your Couch collection", "with co-op"], couch.Select(f => f.Said));
        Assert.Contains("collection:Couch", couch.SelectMany(f => f.FilterKeys!));
        Assert.True(couch.All(f => f.Keeps(host.Game("hades"))));
        Assert.False(AskCatalogue.DescribesBeyondFilters("co-op games in my couch collection", couch));
        Assert.Equal(["in your Co-op collection"], AskCatalogue.LibraryFilters(host, "games in my co-op collection").Select(f => f.Said));

        var controller = AskCatalogue.LibraryFilters(host, "controller games i haven't played");
        Assert.Equal(["status:neverplayed", "feature:controller"], controller.SelectMany(f => f.FilterKeys!));
        Assert.True(controller[1].Keeps(host.Game("hades")));
        Assert.False(controller[1].Keeps(host.Game("doom")));
    }

    [Theory]
    [InlineData("a relaxing game i haven't played", true)]
    [InlineData("games i haven't played", false)]
    [InlineData("something by cd projekt red", false)]
    [InlineData("an open world game by cd projekt red", true)]
    [InlineData("games ok for kids", false)]
    public void DescribesBeyondFilters_TellsADescriptionFromAPlainList(string words, bool describes)
    {
        var host = new FakeAskHost();
        host.Details["w3"] = new SteamAppDetails { Developers = "CD PROJEKT RED" };
        Assert.Equal(describes, AskCatalogue.DescribesBeyondFilters(words, AskCatalogue.LibraryFilters(host, words)));
    }

    /// <summary>A description with a condition leads, and the reply says which games it was kept to.</summary>
    [Fact]
    public void GamesThatFit_WithACondition_LeadsAndSaysSo()
    {
        var host = new FakeAskHost();
        var item = AskCatalogue.GamesThatFit(host, "a relaxing game i haven't played", [("ori", 0.6)])!;
        Assert.True(item.Score > AskEngine.Confident);
        Assert.Contains(item.Run!().Lines, l => l.Text == "Only games you haven't played.");

        var plain = AskCatalogue.GamesThatFit(host, "a relaxing game", [("ori", 0.6)])!;
        Assert.True(plain.Score < AskEngine.Confident);
    }

    /// <summary>A command with a condition word is about a game to change: no games line, and none leads ahead of the command.</summary>
    [Theory]
    [InlineData("favorite this game")]
    [InlineData("hdr on for installed games")]
    [InlineData("hide my installed games")]
    public void GamesThatFit_StaysOutOfCommands(string words)
    {
        var host = new FakeAskHost();
        Assert.Null(AskCatalogue.GamesThatFit(host, words, [("ori", 0.6)]));
        Assert.False(AskCatalogue.DescribesBeyondFilters(words, AskCatalogue.LibraryFilters(host, words)));
    }

    /// <summary>How a question is put ("yet", "what", "in my library") is no description, so it doesn't lead.</summary>
    [Theory]
    [InlineData("games i haven't played yet")]
    [InlineData("what unplayed games are in my library")]
    [InlineData("which games are installed")]
    public void DescribesBeyondFilters_IgnoresHowTheQuestionIsPut(string words)
    {
        var host = new FakeAskHost();
        Assert.False(AskCatalogue.DescribesBeyondFilters(words, AskCatalogue.LibraryFilters(host, words)));
    }

    /// <summary>The conditions alone list the games they allow: the title counts every one, not the eight shown.</summary>
    [Fact]
    public void GamesThatFit_ConditionsAlone_CountsThemAll()
    {
        var host = new FakeAskHost();
        var item = AskCatalogue.GamesThatFit(host, "games i haven't played", [("ori", 1.0), ("w3", 1.0)])!;
        Assert.Equal("10 games you haven't played", item.Title);
        var reply = item.Run!();
        Assert.Contains(reply.Lines, l => l.Text == "And 8 more.");
        Assert.DoesNotContain(reply.Lines, l => l.Text.StartsWith("Matched by meaning", StringComparison.Ordinal));
    }

    /// <summary>Several conditions read as one: "in your favorites that you haven't played", in the reply and when none is left.</summary>
    [Fact]
    public void Conditions_ReadAsOnePhrase()
    {
        var host = new FakeAskHost();
        host.Game("ori").Entry.IsFavorite = true;
        var item = AskCatalogue.GamesThatFit(host, "a relaxing favorite i haven't played", [("ori", 0.6)])!;
        Assert.Contains(item.Run!().Lines, l => l.Text == "Only games in your favorites that you haven't played.");

        string kids = "a game for kids";
        var none = AskCatalogue.NoGamesMeet(host, kids, AskCatalogue.LibraryFilters(host, kids))!;
        Assert.Equal("Your library has no games rated E or E10+", none.Title);
    }

    /// <summary>A game named in the words isn't a condition: "children of morta" isn't "for kids".</summary>
    [Fact]
    public void LibraryFilters_SkipGameNames()
    {
        var host = new FakeAskHost();
        host.AddGame("com", "Children of Morta", steam: true);
        Assert.Empty(AskCatalogue.LibraryFilters(host, "play children of morta"));
        Assert.Equal(["rated E or E10+"], AskCatalogue.LibraryFilters(host, "a game like children of morta for kids").Select(f => f.Said));
    }
}
