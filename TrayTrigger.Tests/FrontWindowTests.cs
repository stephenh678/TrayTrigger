using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using TrayTrigger.Services;

namespace TrayTrigger.Tests;

/// <summary>A window in the tray is never the one in front, though WPF can go on calling it active: the controller was read, and heard, there.</summary>
public class FrontWindowTests
{
    [DllImport("user32.dll")] private static extern IntPtr SetActiveWindow(IntPtr hWnd);

    [Fact]
    public void TheApp_AsksFrontWindow_NeverIsActive()
    {
        foreach (string file in Directory.GetFiles(SourceTree.Root, "App*.cs"))
            Assert.DoesNotContain(".IsActive", File.ReadAllText(file));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void AWindowHiddenOrMinimized_IsNotInFront_ThoughStillActive(bool hide) => WpfTestHost.Run(() =>
    {
        var window = new Window { Width = 200, Height = 100, Left = -10000, Top = -10000, ShowInTaskbar = false };
        window.Show();
        try
        {
            var handle = new WindowInteropHelper(window).Handle;
            SetActiveWindow(handle);
            Assert.True(FrontWindow.IsActiveOnScreen(window));

            if (hide) window.Hide();
            else window.WindowState = WindowState.Minimized;
            SetActiveWindow(handle);

            Assert.True(window.IsActive); // what made it look as if it was in front
            Assert.False(FrontWindow.IsActiveOnScreen(window));
        }
        finally { window.Close(); }
    });
}
