using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using TrayTrigger.Views;
using Xunit;

namespace TrayTrigger.Tests;

/// <summary>The filter chips above the search box: All, then the section headings, named and counted as they are.</summary>
public class SearchChipsTests
{
    private static List<string> Names(Panel host) => host.Children.OfType<Button>().Where(b => b.Visibility == Visibility.Visible)
        .Select(b => AutomationProperties.GetName(b)).ToList();

    [Fact]
    public void Chips_AreTheHeadings_InOrder_AndAddUpToAll() => WpfTestHost.Run(() =>
    {
        var host = new WrapPanel();
        string? kept = SearchDrawer.FillChips(host, ["Answers", "System", "Activity", "Activity", "Help"], null, _ => { });
        Assert.Null(kept);
        Assert.Equal(Visibility.Visible, host.Visibility);
        Assert.Equal(["Show all results, 5", "Show Answers, 1", "Show System, 1", "Show Activity, 2", "Show Help, 1"], Names(host));
    });

    [Fact]
    public void OneHeading_ShowsNoChips() => WpfTestHost.Run(() =>
    {
        var host = new WrapPanel();
        SearchDrawer.FillChips(host, ["Settings", "Settings"], null, _ => { });
        Assert.Equal(Visibility.Collapsed, host.Visibility);
    });

    [Fact]
    public void AChosenHeading_ThatIsGone_FallsBackToAll() => WpfTestHost.Run(() =>
    {
        var host = new WrapPanel();
        Assert.Equal("Help", SearchDrawer.FillChips(host, ["Games", "Help"], "Help", _ => { }));
        Assert.Null(SearchDrawer.FillChips(host, ["Games", "Tools"], "Help", _ => { }));
    });
}
