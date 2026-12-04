using System.Windows;
using System.Windows.Controls.Primitives;
using TrayTrigger.Views;
using Xunit;

namespace TrayTrigger.Tests;

/// <summary>
/// A button's menu, a page search's results and the colour picker (ButtonMenu.InsideTheWindow) open on the side asked
/// for and fall back to the other, as Placement="Bottom" and "Top" flipped, lined up with the target's right edge when
/// its left would run past the window's.
/// </summary>
public class ButtonMenuTests
{
    private static readonly Size Popup = new(200, 100);
    private static readonly Size Target = new(80, 30);

    [Fact]
    public void Under_ThenAbove_WhenThereIsRoomToTheRight()
    {
        var placements = ButtonMenu.Placements(Popup, Target, room: 500, gap: 4, above: false);

        Assert.Equal([new Point(0, 34), new Point(0, -104)], placements.Select(p => p.Point));
        Assert.All(placements, p => Assert.Equal(PopupPrimaryAxis.Horizontal, p.PrimaryAxis));
    }

    [Fact]
    public void Above_ThenUnder_WhenAskedForAbove()
        => Assert.Equal([new Point(0, -104), new Point(0, 34)],
            ButtonMenu.Placements(Popup, Target, room: 500, gap: 4, above: true).Select(p => p.Point));

    [Fact]
    public void LinedUpWithTheRightEdge_OnBothSides_WhenWiderThanTheRoom()
        => Assert.Equal([new Point(-220, 30), new Point(-220, -100)],
            ButtonMenu.Placements(new Size(300, 100), Target, room: 250, gap: 0, above: false).Select(p => p.Point));
}
