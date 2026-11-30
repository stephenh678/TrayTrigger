using TrayTrigger.Services;
using Xunit;

namespace TrayTrigger.Tests;

/// <summary>The shared list and count wording, and the placeholder icon's letter.</summary>
public class EnglishTextTests
{
    [Theory]
    [InlineData(new string[0], "")]
    [InlineData(new[] { "HDR" }, "HDR")]
    [InlineData(new[] { "HDR", "the power plan" }, "HDR and the power plan")]
    [InlineData(new[] { "HDR", "Game Mode", "the power plan" }, "HDR, Game Mode and the power plan")]
    public void JoinList_ReadsAsEnglish(string[] items, string expected) =>
        Assert.Equal(expected, EnglishText.JoinList(items));

    [Theory]
    [InlineData(0, "0 games")]
    [InlineData(1, "1 game")]
    [InlineData(12, "12 games")]
    public void Count_PluralisesTheNoun(int count, string expected) =>
        Assert.Equal(expected, EnglishText.Count(count, "game"));

    [Theory]
    [InlineData("witcher 3", "W")]
    [InlineData("  ", "?")]
    [InlineData(null, "?")]
    [InlineData("\U0001F3AE Party", "\U0001F3AE")]
    [InlineData("élan", "É")]
    public void BadgeLetter_IsOneWholeCharacter(string? name, string expected) =>
        Assert.Equal(expected, IconExtractorService.BadgeLetter(name));
}
