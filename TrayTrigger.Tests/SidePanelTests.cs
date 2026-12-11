using System.Windows;
using System.Windows.Input;
using TrayTrigger.Views;

namespace TrayTrigger.Tests;

/// <summary>Game Details' side panel in the Desktop window: the left edge that resizes it.</summary>
public class SidePanelTests
{
    // Building it once crashed every Desktop panel (its template was changed after WPF had locked it).
    [Fact]
    public void TheResizeEdge_BuildsAndLaysOut_WithTheResizePointer() => StaThread.Run(() =>
    {
        var grip = GameDetailsDialog.NewResizeGrip();
        grip.Measure(new Size(100, 100));
        grip.Arrange(new Rect(0, 0, 6, 100));
        Assert.Equal(6, grip.Width);
        Assert.Equal(Cursors.SizeWE, grip.Cursor);
        Assert.False(grip.Focusable);
        Assert.True(grip.ApplyTemplate() || grip.Template != null);
    });
}
