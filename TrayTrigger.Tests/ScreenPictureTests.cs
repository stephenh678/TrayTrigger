using System.Runtime.InteropServices;
using TrayTrigger.Services;
using Xunit;

namespace TrayTrigger.Tests;

public class ScreenPictureTests
{
    [Fact]
    public void FadesFromSolidToGone_NeverBack()
    {
        Assert.Equal(255, ScreenPicture.AlphaAt(0));
        Assert.Equal(0, ScreenPicture.AlphaAt(200));
        Assert.Equal(0, ScreenPicture.AlphaAt(5000)); // a late frame
        for (int ms = 1; ms <= 200; ms++) Assert.True(ScreenPicture.AlphaAt(ms) <= ScreenPicture.AlphaAt(ms - 1));
    }

    [DllImport("user32.dll")] private static extern IntPtr SendMessageW(IntPtr hwnd, uint message, IntPtr wParam, IntPtr lParam);
    [DllImport("user32.dll")] private static extern int GetWindowLongW(IntPtr hwnd, int index);
    [DllImport("gdi32.dll")] private static extern IntPtr CreateBitmap(int width, int height, uint planes, uint bitsPerPixel, IntPtr bits);
    [DllImport("gdi32.dll")] private static extern bool DeleteObject(IntPtr obj);

    /// <summary>
    /// The window under a picture is cloaked, and Windows looks straight through that: a click meanwhile (the second of a
    /// double-click on the Fullscreen mode button) went to the program behind and brought it up. A dimmed or numbered monitor
    /// still lets the mouse through.
    /// </summary>
    [Theory]
    [InlineData(true, 1 /* HTCLIENT */, 4 /* MA_NOACTIVATEANDEAT */)]
    [InlineData(false, -1 /* HTTRANSPARENT */, 3 /* MA_NOACTIVATE */)]
    public void APicture_KeepsAClickFromTheProgramBehind_ADimmedMonitorDoesNot(bool picture, int hit, int activate) => StaThread.Run(() =>
    {
        const uint hitTest = 0x84, mouseActivate = 0x21;
        const int seeThrough = 0x20, neverActive = 0x08000000; // WS_EX_TRANSPARENT, WS_EX_NOACTIVATE
        IntPtr bitmap = picture ? CreateBitmap(8, 8, 1, 32, IntPtr.Zero) : IntPtr.Zero;
        IntPtr hwnd = NativeOverlay.Create(new ScreenRect(-32000, -32000, -31992, -31992), 255, picture: bitmap);
        try
        {
            Assert.NotEqual(IntPtr.Zero, hwnd);
            int style = GetWindowLongW(hwnd, -20 /* GWL_EXSTYLE */);
            Assert.Equal(!picture, (style & seeThrough) != 0);
            Assert.NotEqual(0, style & neverActive);
            Assert.Equal(hit, (int)SendMessageW(hwnd, hitTest, IntPtr.Zero, IntPtr.Zero));
            Assert.Equal(activate, (int)SendMessageW(hwnd, mouseActivate, IntPtr.Zero, IntPtr.Zero));
        }
        finally
        {
            NativeOverlay.Destroy(hwnd);
            if (bitmap != IntPtr.Zero) DeleteObject(bitmap);
        }
    });
}
