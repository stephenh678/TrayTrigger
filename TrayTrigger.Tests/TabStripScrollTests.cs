using TrayTrigger.Views;
using Xunit;

namespace TrayTrigger.Tests;

/// <summary>A tab strip's arrows move a whole tab per press (TabStripScroll), not WPF's 16 pixels.</summary>
public class TabStripScrollTests
{
    // Five tabs of 100 px in a 250 px strip: 250 px can scroll.
    private static readonly (double Left, double Right)[] Tabs = [(0, 100), (100, 200), (200, 300), (300, 400), (400, 500)];

    [Fact]
    public void Right_BringsTheTabPastTheEdgeFullyIn()
        => Assert.Equal(50, TabStripScroll.NextOffset(0, 250, 250, Tabs, 1, 0));

    [Fact]
    public void Right_FromATabEdge_GoesToTheNextWholeTab()
        => Assert.Equal(150, TabStripScroll.NextOffset(50, 250, 250, Tabs, 1, 0));

    [Fact]
    public void Left_BringsTheTabBeforeTheEdgeFullyIn()
        => Assert.Equal(100, TabStripScroll.NextOffset(150, 250, 250, Tabs, -1, 0));

    [Fact]
    public void Cover_KeepsTheTabOutFromUnderTheArrow()
        => Assert.Equal(76, TabStripScroll.NextOffset(0, 250, 250, Tabs, 1, 26));

    [Fact]
    public void NeverPastEitherEnd()
    {
        Assert.Equal(250, TabStripScroll.NextOffset(240, 250, 250, Tabs, 1, 26));
        Assert.Equal(0, TabStripScroll.NextOffset(10, 250, 250, Tabs, -1, 26));
    }

    [Fact]
    public void ATabWiderThanTheStrip_StillMoves()
        => Assert.True(TabStripScroll.NextOffset(0, 50, 450, Tabs, 1, 0) > 0);
}
