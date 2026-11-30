using TrayTrigger.ViewModels;

namespace TrayTrigger.Tests;

/// <summary>Stutter Check's note under its results says what Fix it and Here's how do only when one of them is shown.</summary>
public class StutterFootnoteTests
{
    [Fact]
    public void TheNote_NamesOnlyTheButtonsOnScreen()
    {
        Assert.Equal("Results are included in Copy Diagnostic Info.", SystemViewModel.StutterFootnoteText(false, false));
        Assert.DoesNotContain("Fix it", SystemViewModel.StutterFootnoteText(false, true));
        Assert.StartsWith("Here's how", SystemViewModel.StutterFootnoteText(false, true));
        Assert.StartsWith("Fix it", SystemViewModel.StutterFootnoteText(true, false));
        Assert.DoesNotContain("Here's how", SystemViewModel.StutterFootnoteText(true, false));
    }
}
