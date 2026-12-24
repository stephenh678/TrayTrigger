using System.Linq;
using System.Windows.Controls;
using TrayTrigger.Views;

namespace TrayTrigger.Tests;

/// <summary>The window's search: which groups it lists, in what order, how many of each, and how a
/// game, a tool and a page's card are matched.</summary>
public class GlobalSearchTests
{
    private static NamedItem Item(string name, string detail = "", object? target = null) => new(name, detail, target ?? name);

    private static List<GlobalGroup> Find(string query, IEnumerable<NamedItem>? games = null, IEnumerable<NamedItem>? tools = null,
        Panel? settings = null, Panel? system = null, Panel? about = null, int activity = 0) =>
        GlobalSearch.Find(query, games ?? [], tools ?? [], settings, system, about,
            activity == 0 ? null : new ActivityMatch(activity, "HDR turned on for The Witcher 3", DateTime.UtcNow));

    [Fact]
    public void NothingTyped_ListsNothing()
    {
        Assert.Empty(Find("   ", games: [Item("Doom")]));
        Assert.Empty(Find("", games: [Item("Doom")]));
    }

    [Fact]
    public void Games_MatchNameOrCategory_EveryWord_NameStartsFirst()
    {
        var games = new[] { Item("The Witcher 3", "RPG"), Item("Witcher Tales", "Cards"), Item("Doom", "Shooter"), Item("Pillars", "witcher-like RPG") };

        var group = Assert.Single(Find("witcher", games));

        Assert.Equal("Games", group.Name);
        // A name starting with the word, then a name containing it, then a category match.
        Assert.Equal(["Witcher Tales", "The Witcher 3", "Pillars"], group.Hits.Select(h => h.Title));

        // Every word must be in the name or the category.
        var both = Assert.Single(Find("witcher rpg", games)).Hits.Select(h => h.Title);
        Assert.Equal(["Pillars", "The Witcher 3"], both);
    }

    [Fact]
    public void Games_AreCapped_WithAShowAllLineThatCarriesTheQuery()
    {
        var games = Enumerable.Range(1, GlobalSearch.MaxGames + 3).Select(n => Item($"Star Game {n}")).ToList();

        var group = Assert.Single(Find("star", games));

        Assert.Equal(GlobalSearch.MaxGames + 1, group.Hits.Count);
        Assert.All(group.Hits.Take(GlobalSearch.MaxGames), h => Assert.Equal(GlobalHitKind.Game, h.Kind));
        var more = group.Hits.Last();
        Assert.Equal(GlobalHitKind.MoreGames, more.Kind);
        Assert.Contains($"Show all {GlobalSearch.MaxGames + 3} games", more.Title);
        Assert.Equal("star", more.Target);
    }

    [Fact]
    public void ExactlyTheCap_HasNoShowAllLine()
    {
        var games = Enumerable.Range(1, GlobalSearch.MaxGames).Select(n => Item($"Star Game {n}")).ToList();

        Assert.DoesNotContain(Find("star", games).Single().Hits, h => h.Kind == GlobalHitKind.MoreGames);
    }

    [Fact]
    public void GroupsComeInOrder_AndAGroupWithNothingIsLeftOut()
    {
        WpfTestHost.Run(() =>
        {
            var settings = new StackPanel();
            Section(settings, "General", "Launch options");
            var about = new StackPanel();
            Section(about, "Overview", "Launch help");

            var groups = Find("launch", games: [Item("Launchpad Quest")], tools: [Item("Launcher Tool")], settings: settings, about: about, activity: 3);

            Assert.Equal(["Games", "Tools", "Settings", "About", "Activity"], groups.Select(g => g.Name));
            Assert.Equal(GlobalHitKind.Setting, groups[2].Hits.Single().Kind);
            Assert.Equal(GlobalHitKind.About, groups[3].Hits.Single().Kind);
        });
    }

    [Fact]
    public void EachGroupHasItsOwnCap_SoOneNeverCrowdsOutTheOthers()
    {
        WpfTestHost.Run(() =>
        {
            var settings = new StackPanel();
            Section(settings, "General", Enumerable.Range(1, GlobalSearch.MaxPerGroup + 2).Select(n => $"Hotkey setting {n}").ToArray());
            var system = new StackPanel();
            Section(system, "Tweaks", Enumerable.Range(1, GlobalSearch.MaxPerGroup + 2).Select(n => $"Hotkey tweak {n}").ToArray());

            var groups = Find("hotkey", games: [Item("Hotkey Hero")], settings: settings, system: system);

            Assert.Equal("Games", groups[0].Name);
            Assert.Single(groups[0].Hits);
            Assert.Equal(GlobalSearch.MaxSettings, groups.Single(g => g.Name == "Settings").Hits.Count);
            Assert.Equal(GlobalSearch.MaxSystem, groups.Single(g => g.Name == "System").Hits.Count);
        });
    }

    [Fact]
    public void CardHits_CarryTheirTabAsDetailAndTheCardAsTarget()
    {
        WpfTestHost.Run(() =>
        {
            var settings = new StackPanel();
            var section = Section(settings, "Library", "Scan for Games");
            CardSearch.SetTab(section, "LibraryTab");
            CardSearch.SetTabLabel(section, "Library & Art");

            var hit = Find("scan", settings: settings).Single().Hits.Single();

            Assert.Equal("Scan for Games", hit.Title);
            Assert.Equal("Library & Art", hit.Detail);
            var card = Assert.IsType<CardHit>(hit.Target);
            Assert.Equal("LibraryTab", card.Tab);
        });
    }

    [Fact]
    public void Activity_IsOneLineWithTheNewestEntry_AndOnlyWhenSomethingMatches()
    {
        // The newest entry with the words is the line, with when it happened: often the whole answer.
        var one = Find("hdr", activity: 1).Single().Hits.Single();
        Assert.Equal(GlobalHitKind.Activity, one.Kind);
        Assert.Equal("HDR turned on for The Witcher 3", one.Title);
        Assert.StartsWith("Activity & History · Today, ", one.Detail);
        Assert.DoesNotContain("more", one.Detail);
        // The rest are counted, and the line opens the page filtered to all of them.
        var twelve = Find("hdr", activity: 12).Single().Hits.Single();
        Assert.EndsWith(" · and 11 more", twelve.Detail);
        Assert.Equal("hdr", twelve.Target);
        Assert.Empty(Find("hdr", activity: 0));
    }

    /// <summary>Activity & History is found by its own words as Play Stats is, opening the page unfiltered.</summary>
    [Fact]
    public void Activity_ThePageIsFoundByItsWords_AsPlayStatsIs()
    {
        var page = Find("activity", activity: 3).Single().Hits.Single();
        Assert.Equal(GlobalHitKind.Activity, page.Kind);
        Assert.Null(page.Target);
        Assert.Equal(GlobalHitKind.Activity, Find("what changed").Single().Hits.Single().Kind);
    }

    [Fact]
    public void PlayStats_IsFoundByItsWords_AndAGameWithTimeByItsName()
    {
        NamedItem[] played = [new("Elden Ring", "", "elden"), new("Hades", "", "hades")];

        var page = GlobalSearch.Find("stats", [], [], null, null, null, null, played).Single();
        Assert.Equal("Play Stats", page.Name);
        Assert.Equal(GlobalHitKind.PlayStats, page.Hits.Single().Kind);
        Assert.Null(page.Hits.Single().Target);

        var game = GlobalSearch.Find("elden", [], [], null, null, null, null, played).Single().Hits.Single();
        Assert.Equal("Elden Ring in Play Stats", game.Title);
        Assert.Equal("elden", game.Target);

        Assert.Empty(GlobalSearch.Find("doom", [], [], null, null, null, null, played));
    }

    /// <summary>Help is listed as Smart Search offers it, Read in Help: each page on its own line, the one with the words as
    /// typed first, opening that page. About's index of every page isn't a Help line: it matched nearly anything.</summary>
    [Fact]
    public void Help_ListsEachPage_TheWordsAsTypedFirst_AndNotTheIndexCard()
    {
        WpfTestHost.Run(() =>
        {
            var help = new[]
            {
                Item("Enable Auto HDR (profile)", "Performance Profiles", "profiles/auto_hdr"),
                Item("Enable HDR (profile)", "Performance Profiles", "profiles/hdr"),
                Item("Themes", "General", "general/themes"),
            };
            var about = new StackPanel();
            var index = new StackPanel();
            index.Children.Add(new TextBlock { Text = "Help Topics" });
            index.Children.Add(new TextBlock { Text = "Enable Auto HDR (profile)" });
            index.Children.Add(new TextBlock { Text = "Enable HDR (profile)" });
            var section = new StackPanel();
            CardSearch.SetTab(section, TrayTrigger.ViewModels.AboutSubSection.HelpTopics);
            section.Children.Add(new Border { Child = index });
            about.Children.Add(section);

            var groups = GlobalSearch.Find("enable hdr", [], [], null, null, about, null, help: help);

            var group = Assert.Single(groups);
            Assert.Equal("Help", group.Name);
            Assert.Equal(["Enable HDR (profile)", "Enable Auto HDR (profile)"], group.Hits.Select(h => h.Title));
            Assert.All(group.Hits, h => Assert.Equal(GlobalHitKind.Help, h.Kind));
            Assert.Equal("profiles/hdr", group.Hits[0].Target);
            Assert.Equal("Help · Performance Profiles", group.Hits[0].Detail);
            Assert.Equal("profiles/hdr", RecentSearches.ToChoice(group.Hits[0])!.Key);

            // The index card is still found by its name.
            Assert.Contains(GlobalSearch.Find("help topics", [], [], null, null, about, null, help: help), g => g.Name == "About");
        });
    }

    /// <summary>A card's line and the row a search lands on are the ones that say the words as typed, not the first that has them apart.</summary>
    [Fact]
    public void ACardsSnippet_IsTheLineWithTheWordsAsTyped()
    {
        WpfTestHost.Run(() =>
        {
            var page = new StackPanel();
            var lines = new StackPanel();
            foreach (string text in new[] { "Display tweaks", "Optimizations for Windowed Games (DirectFlip Model)", "Windows Game Mode" })
                lines.Children.Add(new TextBlock { Text = text });
            var section = new StackPanel();
            section.Children.Add(new Border { Child = lines });
            page.Children.Add(section);

            Assert.Equal("Windows Game Mode", CardSearch.Find(page, "game mode").Single().Snippet);
        });
    }

    [Fact]
    public void ACardWithASentenceForATitle_IsNamedByItsTab()
    {
        WpfTestHost.Run(() =>
        {
            var page = new StackPanel();
            var section = Section(page, "Profiles", "Assigned per game in Edit Game. Applied at launch, put back at exit, and restored after a crash.");
            CardSearch.SetTabLabel(section, "Performance Profiles");

            var hit = CardSearch.Find(page, "crash").Single();

            Assert.Equal("Performance Profiles", hit.Title);
            Assert.Contains("restored after a crash", hit.Snippet);
        });
    }

    private static StackPanel Section(Panel host, string heading, params string[] cardTitles)
    {
        var section = new StackPanel();
        var header = new Border { Child = new TextBlock { Text = heading } };
        CardSearch.SetIsHeader(header, true);
        section.Children.Add(header);
        foreach (string title in cardTitles)
            section.Children.Add(new Border { Child = new TextBlock { Text = title } });
        host.Children.Add(section);
        return section;
    }
}
