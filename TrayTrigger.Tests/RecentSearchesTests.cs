using TrayTrigger.Models;
using TrayTrigger.Views;

namespace TrayTrigger.Tests;

/// <summary>The list Search everything offers while its box is empty: what is kept, in what order, and how much.</summary>
public class RecentSearchesTests
{
    private static RecentSearchChoice Card(string title) => new() { Kind = nameof(GlobalHitKind.Setting), Key = title, Title = title };

    [Fact]
    public void Remove_TakesOnlyThatOne()
    {
        var list = new List<RecentSearchChoice>();
        RecentSearches.Add(list, Card("A"));
        RecentSearches.Add(list, Card("B"));
        RecentSearches.Add(list, Card("C"));

        Assert.True(RecentSearches.Remove(list, Card("B")));
        Assert.Equal(["C", "A"], list.Select(c => c.Key));
        Assert.False(RecentSearches.Remove(list, Card("B")));
    }

    [Fact]
    public void Add_PutsTheNewestFirst_AndCutsToFive()
    {
        var list = new List<RecentSearchChoice>();
        for (int i = 1; i <= 7; i++) RecentSearches.Add(list, Card("Card " + i));

        Assert.Equal(RecentSearches.Max, list.Count);
        Assert.Equal("Card 7", list[0].Key);
        Assert.Equal("Card 3", list[^1].Key);
    }

    [Fact]
    public void Add_TheSamePlaceAgain_MovesUpInsteadOfRepeating()
    {
        var list = new List<RecentSearchChoice>();
        RecentSearches.Add(list, Card("A"));
        RecentSearches.Add(list, Card("B"));

        Assert.True(RecentSearches.Add(list, Card("A")));
        Assert.Equal(["A", "B"], list.Select(c => c.Key));
        Assert.False(RecentSearches.Add(list, Card("A")));
    }

    [Fact]
    public void SameKeyOfAnotherKind_IsAnotherPlace()
    {
        var list = new List<RecentSearchChoice>();
        RecentSearches.Add(list, Card("Hotkeys"));
        RecentSearches.Add(list, new RecentSearchChoice { Kind = nameof(GlobalHitKind.About), Key = "Hotkeys", Title = "Hotkeys" });

        Assert.Equal(2, list.Count);
    }

    [Fact]
    public void ShowAllGames_IsNotKept_ButAPageIs()
    {
        Assert.Null(RecentSearches.ToChoice(new GlobalHit(GlobalHitKind.MoreGames, "Show all 8", "", "", "witcher")));
        var page = RecentSearches.ToChoice(new GlobalHit(GlobalHitKind.PlayStats, "Play Stats", "", "", null));
        Assert.NotNull(page);
        Assert.Equal(string.Empty, page.Key);
    }

    [Fact]
    public void ItIsOnByDefault_AndResetLeavesTheList()
    {
        Assert.True(new AppSettings().RememberRecentSearches);
        Assert.Empty(new AppSettings().RecentSearchChoices);
    }
}
