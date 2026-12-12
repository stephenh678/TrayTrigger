using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using TrayTrigger.Views;

namespace TrayTrigger.Tests;

/// <summary>The side panel Game Details and Edit Tool share: the left edge that resizes it, and the line round it.</summary>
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

    // The window was once cut along the line's outer curve: it covered the line at every corner, which looked chipped.
    [Theory]
    [InlineData(1.0)]
    [InlineData(1.25)]
    [InlineData(1.5)]
    [InlineData(1.75)]
    [InlineData(2.0)]
    [InlineData(3.0)]
    public void TheWindow_LeavesTheLineRoundItWhole(double scale) => StaThread.Run(() =>
    {
        const int size = 120;
        const double corner = 8;
        int line = SidePanelHost.LineAt(scale);
        var rim = new Border { BorderThickness = new Thickness(line / scale), CornerRadius = new CornerRadius(corner), BorderBrush = Brushes.White };
        rim.Measure(new Size(size / scale, size / scale));
        rim.Arrange(new Rect(0, 0, size / scale, size / scale));
        var bitmap = new RenderTargetBitmap(size, size, 96 * scale, 96 * scale, PixelFormats.Pbgra32);
        bitmap.Render(rim);
        var pixels = new byte[size * size * 4];
        bitmap.CopyPixels(pixels, size * 4, 0);

        var window = SidePanelHost.ShapeInside(size, size, corner * scale, line);
        try
        {
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    bool drawn = pixels[(y * size + x) * 4 + 3] > 140; // more line than not
                    Assert.False(drawn && PtInRegion(window, x, y), $"the window covers the line at {x},{y}");
                }
            // And no gap beside it: the window starts where the line ends, on all four sides.
            int middle = size / 2;
            Assert.True(PtInRegion(window, line, middle));
            Assert.True(PtInRegion(window, size - line - 1, middle));
            Assert.True(PtInRegion(window, middle, line));
            Assert.True(PtInRegion(window, middle, size - line - 1));
        }
        finally
        {
            DeleteObject(window);
        }
    });

    [DllImport("gdi32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool PtInRegion(IntPtr region, int x, int y);

    [DllImport("gdi32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool DeleteObject(IntPtr handle);
}
