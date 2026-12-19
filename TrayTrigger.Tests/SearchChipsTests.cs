using TrayTrigger.Views;
using Xunit;

namespace TrayTrigger.Tests;

/// <summary>The filter chips above the search box: which results each holds.</summary>
public class SearchChipsTests
{
    [Theory]
    [InlineData("Games", "Games")]
    [InlineData("Tools", "Tools")]
    [InlineData("Settings", "Settings")]
    [InlineData("System", "Settings")]
    [InlineData("About", "Settings")]
    [InlineData("Commands", "Settings")]
    [InlineData("Help", "Help")]
    [InlineData("Activity", null)]
    [InlineData("Play Stats", null)]
    [InlineData("Pages", null)]
    public void EachGroup_IsUnderItsChip_OrOnlyAll(string group, string? chip) => Assert.Equal(chip, SearchDrawer.ChipOf(group));
}
