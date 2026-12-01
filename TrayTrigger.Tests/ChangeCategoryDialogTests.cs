using System.Windows;
using System.Windows.Controls;
using TrayTrigger.Views;
using Xunit;
using static TrayTrigger.Tests.SourceTree;

namespace TrayTrigger.Tests;

/// <summary>
/// Change Category and Change Collections read as one pair everywhere: the same wording, the box with Add, the
/// chip below and Learn more in the footer. Every Change Category opens through <see cref="QuickInputDialog.ChangeCategory"/>.
/// </summary>
public class ChangeCategoryDialogTests
{
    [Fact]
    public void ChangeCategory_HasLearnMore_AndCollectionsWording() => StartupSmokeTests.WithAppResources(_ =>
    {
        var games = QuickInputDialog.ChangeCategory("\"Hades\"", "Action", ["Action", "RPG"]);
        var link = (Button)games.FindName("LearnMoreButton");
        Assert.Equal(Visibility.Visible, link.Visibility);
        Assert.Equal("library/collections", link.CommandParameter);
        Assert.Equal("Pick a category for \"Hades\", or type a new one, and press Add.", ((TextBlock)games.FindName("PromptTextBlock")).Text);
        Assert.Equal(TextWrapping.Wrap, ((TextBlock)games.FindName("PromptTextBlock")).TextWrapping);

        var tools = QuickInputDialog.ChangeCategory("\"Discord\"", "", [], forTools: true);
        Assert.Equal("tools/overview", ((Button)tools.FindName("LearnMoreButton")).CommandParameter);
        // No tool category yet: still the pick-or-type box with Add, not a bare text box.
        Assert.Equal(Visibility.Visible, ((ComboBox)tools.FindName("ValueComboBox")).Visibility);
        Assert.Equal(Visibility.Visible, ((Button)tools.FindName("AddButton")).Visibility);

        var rename = new QuickInputDialog("Rename Game", "Rename Game", "Enter a new title:", "Hades");
        Assert.Equal(Visibility.Collapsed, ((Button)rename.FindName("LearnMoreButton")).Visibility);
    });

    [Fact]
    public void EveryChangeCategory_OpensThroughTheOneFactory()
    {
        var offenders = Sources("*.cs")
            .Where(f => !f.EndsWith("QuickInputDialog.xaml.cs", StringComparison.OrdinalIgnoreCase))
            .Where(f => Read(f).Contains("new QuickInputDialog(\"Change Category\"", StringComparison.Ordinal)
                     || Read(f).Contains("new QuickInputDialog(\r\n            \"Change Category\"", StringComparison.Ordinal))
            .ToList();
        Assert.True(offenders.Count == 0, "Open Change Category with QuickInputDialog.ChangeCategory, so it matches Change Collections:\n" + string.Join('\n', offenders));
    }
}
