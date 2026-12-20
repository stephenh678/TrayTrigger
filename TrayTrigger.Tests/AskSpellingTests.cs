using TrayTrigger.Services.Ask;
using Xunit;

namespace TrayTrigger.Tests;

/// <summary>A typo fixed toward TrayTrigger's own words before searching, never a guess.</summary>
public class AskSpellingTests
{
    private static readonly HashSet<string> Known = AskSpelling.Known([
        "Hardware-accelerated GPU scheduling (HAGS)", "Reflex low latency", "stutter check", "display", "controller", "shader cache",
    ]);

    [Theory]
    [InlineData("hgas", "hags")]          // four letters: two swapped
    [InlineData("stuter check", "stutter check")]
    [InlineData("refelx", "reflex")]
    [InlineData("Turn hgas off", "Turn hags off")]
    [InlineData("contoller ", "controller ")]   // a space still at the end stays
    public void A_Typo_IsFixed(string typed, string expected) => Assert.Equal(expected, AskSpelling.Correct(typed, Known));

    [Theory]
    [InlineData("hags")]
    [InlineData("stutter check")]
    public void A_Known_Word_IsNeverTouched(string typed) => Assert.Null(AskSpelling.Correct(typed, Known));

    [Theory]
    [InlineData("hdr")]         // three letters or fewer: left alone
    [InlineData("hasa")]        // four letters, not a swap
    [InlineData("disp")]        // the start of a known word, still being typed
    [InlineData("contr")]
    [InlineData("rtx4090")]     // a digit
    [InlineData("what's")]      // an apostrophe
    [InlineData("displays")]    // a known word with an ending
    [InlineData("zzzzzz")]      // nothing close
    public void Left_Alone(string typed) => Assert.Null(AskSpelling.Correct(typed, Known));

    [Fact]
    public void Two_Words_Equally_Close_AreNeverAGuess() =>
        Assert.Null(AskSpelling.Correct("shqre", AskSpelling.Known(["share", "shore"])));

    [Fact]
    public void A_Typo_ShownAsAnExample_IsNotAWord()
    {
        // Help says "hgas finds HAGS" once; HAGS is named far more often.
        var known = AskSpelling.Known(["hgas finds hags", "hags", "hags", "hags", "hags", "hags"]);
        Assert.DoesNotContain("hgas", known);
        Assert.Equal("hags", AskSpelling.Correct("hgas", known));
    }

    [Fact]
    public void No_Words_Known_Fixes_Nothing() => Assert.Null(AskSpelling.Correct("hgas", new HashSet<string>()));
}
