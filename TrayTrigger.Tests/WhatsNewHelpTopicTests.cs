using System.Linq;
using TrayTrigger.Services;
using TrayTrigger.Services.Ask;
using Xunit;

namespace TrayTrigger.Tests;

/// <summary>
/// What's New is searched by what its notes say: WhatsNew.md is a Help page ("What's new in each release"), a heading
/// per release and one per feature, built from the file itself, so a feature named in the notes is found by both searches.
/// </summary>
public class WhatsNewHelpTopicTests
{
    [Fact]
    public void WhatsNew_IsAHelpPage_WithEveryFeatureAsASection()
    {
        Assert.Contains(HelpContentService.WhatsNewTopicId, HelpContentService.ListTopicIds());
        var topic = HelpContentService.GetTopic(HelpContentService.WhatsNewTopicId);
        Assert.NotNull(topic);
        var headings = topic!.Blocks.Where(b => b.Kind == HelpBlockKind.Heading).ToList();
        Assert.Contains(headings, h => h.Indent == 0 && h.Text.StartsWith("New in "));
        Assert.Contains(headings, h => h.Indent == 1 && h.Text == "Crop your own artwork");
        // The maintainers' note at the top of WhatsNew.md is not shown to players.
        Assert.DoesNotContain(topic.Blocks, b => b.Text.Contains("CHANGELOG.md"));
    }

    [Fact]
    public void AFeatureFromTheNotes_IsFoundInHelp()
    {
        var found = AskHelp.Search("crop my artwork");
        Assert.Contains(found, f => f.Section.TopicId == HelpContentService.WhatsNewTopicId && f.Section.Heading == "Crop your own artwork");
    }
}
