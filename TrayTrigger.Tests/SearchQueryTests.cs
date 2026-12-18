using TrayTrigger.Services;

namespace TrayTrigger.Tests;

/// <summary>
/// Every search box reads words the same way (docs/search-standard.md): accents, punctuation and roman numerals don't
/// matter, one word can be a name's initials, and a typo is read only when nothing matches as typed.
/// </summary>
public class SearchQueryTests
{
    private static readonly string[] Names =
    [
        "Pokémon Legends: Arceus", "Ōkami HD", "Baldur's Gate 3", "Assassin's Creed Valhalla", "Marvel's Spider-Man Remastered",
        "Dark Souls III", "Sid Meier's Civilization VI", "Red Dead Redemption 2", "Cyberpunk 2077", "Grand Theft Auto V", "Black Myth: Wukong",
    ];

    private static List<string> Find(string query) => TraySearch.Match(Names, n => n, _ => string.Empty, query, 20);

    [Theory]
    [InlineData("pokemon", "Pokémon Legends: Arceus")]
    [InlineData("okami", "Ōkami HD")]
    [InlineData("baldurs gate", "Baldur's Gate 3")]
    [InlineData("baldur's", "Baldur's Gate 3")]
    [InlineData("assassins creed", "Assassin's Creed Valhalla")]
    [InlineData("spider man", "Marvel's Spider-Man Remastered")]
    [InlineData("spiderman", "Marvel's Spider-Man Remastered")]
    [InlineData("dark souls 3", "Dark Souls III")]
    [InlineData("civ 6", "Sid Meier's Civilization VI")]
    [InlineData("rdr2", "Red Dead Redemption 2")]
    [InlineData("bg3", "Baldur's Gate 3")]
    [InlineData("gta", "Grand Theft Auto V")]
    [InlineData("cypberpunk", "Cyberpunk 2077")]
    public void ReadsWordsAsSmartSearchDoes(string query, string expected) => Assert.Contains(expected, Find(query));

    [Fact]
    public void ATypo_IsReadOnlyWhenNothingMatchesAsTyped()
    {
        // "black" matches as typed, so "Black Myth" alone, not names a typo away.
        Assert.Equal(["Black Myth: Wukong"], Find("black"));
        Assert.Empty(Find("zzzzzz"));
    }

    [Fact]
    public void AWordPartTypedSoFar_StillMatches()
    {
        Assert.Contains("Cyberpunk 2077", Find("cyb"));
        // A lone "i" is a letter while typing, not a roman one: it still matches names with an i.
        Assert.Contains("Dark Souls III", Find("i"));
        Assert.Contains("Ōkami HD", Find("i"));
    }

    [Fact]
    public void TheFilters_ReadTheSameWords()
    {
        Assert.True(TraySearch.HasEveryWord("pokemon arceus", "Pokémon Legends: Arceus"));
        Assert.True(TraySearch.HasEveryWord("dark souls 3", "Dark Souls III"));
        Assert.False(TraySearch.HasEveryWord("dark souls 2", "Dark Souls III"));
        Assert.True(SearchQuery.Parse("rdr2").Matches("Red Dead Redemption 2", []));
        Assert.True(SearchQuery.Parse("controoler").Matches("Game", ["Full controller support"], typos: true));
        Assert.False(SearchQuery.Parse("controoler").Matches("Game", ["Full controller support"]));
    }
}
