using System.Linq;
using TrayTrigger.Services.Ask;
using Xunit;

namespace TrayTrigger.Tests;

/// <summary>
/// Smart Search folds phrases after cleaning the words, so a phrase written the way Clean never leaves it can never match.
/// "what's new" was one: Clean makes it "what new" (a possessive is the word itself), so What's New was never found.
/// </summary>
public class AskPhraseTableTests
{
    [Fact]
    public void EveryPhrase_IsWrittenAsCleanLeavesIt()
    {
        var unreachable = AskText.Phrases.Where(p => AskText.Clean(p.From) != p.From).Select(p => p.From).ToList();
        Assert.True(unreachable.Count == 0, "Never matched, since Clean changes them first: " + string.Join(", ", unreachable));
    }

    [Theory]
    [InlineData("what's new")]
    [InlineData("whats new")]
    [InlineData("what is new")]
    [InlineData("release notes")]
    [InlineData("changelog")]
    public void WhatsNew_AsTyped_FoldsAsTheButtonsLabelDoes(string typed)
    {
        Assert.Contains("whatsnew", AskText.Fold(AskText.Clean(typed)));
        Assert.Contains("whatsnew", AskCatalogue.KeyWords("What's New"));
    }
}
