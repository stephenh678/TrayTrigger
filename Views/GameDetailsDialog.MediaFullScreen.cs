using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace TrayTrigger.Views;

/// <summary>
/// Full screen for the Media tab's two viewers, the screenshots' and the trailers': the window, borderless and maximized,
/// covers its screen and the taskbar, on black, with the picture or the trailer between the viewer's Previous and Next.
/// Close and the caption go, and Full Screen becomes Back to Window. What the window was is kept to put back, as the
/// full-screen Library does. Only one viewer is open at a time, so only one can be full screen.
/// </summary>
public partial class GameDetailsDialog
{
    /// <summary>A viewer's parts that full screen changes.</summary>
    private sealed record MediaViewerParts(Grid Viewer, FrameworkElement Content, UIElement Close, UIElement Caption, Button FullScreenButton);

    private MediaViewerParts ScreenshotViewerParts => new(ScreenshotViewer, ScreenshotImage, ViewerCloseButton, ViewerCaptionPanel, ViewerFullScreenButton);
    private MediaViewerParts TrailerViewerParts => new(TrailerViewer, TrailerHost, TrailerCloseButton, TrailerCaptionPanel, TrailerFullScreenButton);

    /// <summary>The viewer that is full screen, and what the window and its content were before; null while none is.</summary>
    private (MediaViewerParts Parts, WindowState State, WindowStyle Style, ResizeMode Resize, Thickness Border, Thickness Margin, Size Size, object? ToolTip)? _mediaFullScreen;

    private bool IsMediaFullScreen(Grid viewer) => _mediaFullScreen is { } full && ReferenceEquals(full.Parts.Viewer, viewer);

    private void EnterMediaFullScreen(MediaViewerParts parts)
    {
        if (_mediaFullScreen != null) return;
        var margin = parts.Content.Margin;
        _mediaFullScreen = (parts, WindowState, WindowStyle, ResizeMode, BorderThickness, margin, new Size(ActualWidth, ActualHeight), parts.FullScreenButton.ToolTip);
        parts.Close.Visibility = Visibility.Collapsed;
        parts.Caption.Visibility = Visibility.Collapsed;
        // The sides stay clear for Previous and Next: the trailer's WebView2 would draw over them.
        parts.Content.Margin = new Thickness(margin.Left, 0, margin.Right, 0);
        parts.Viewer.Background = new SolidColorBrush((Color)FindResource("ColorMask"));
        parts.FullScreenButton.Content = "Back to Window";
        parts.FullScreenButton.ToolTip = "Back to the window (F or Esc)";
        // Normal first: a window already maximized with a title bar doesn't grow over the taskbar when its style changes.
        WindowState = WindowState.Normal;
        WindowStyle = WindowStyle.None;
        ResizeMode = ResizeMode.NoResize;
        BorderThickness = new Thickness(0);
        WindowState = WindowState.Maximized;
    }

    /// <summary>Puts the window and the viewer back; closing the window full screen only keeps the size from before.</summary>
    private void LeaveMediaFullScreen()
    {
        if (_mediaFullScreen is not { } before) return;
        _mediaFullScreen = null;
        if (_trailerWindowClosed)
        {
            // Closing full screen: nothing to put back, but the size remembered is the one from before.
            _sizeBeforeClosedFullScreen = before.Size;
            return;
        }
        WindowState = WindowState.Normal;
        WindowStyle = before.Style;
        ResizeMode = before.Resize;
        BorderThickness = before.Border;
        WindowState = before.State;
        var parts = before.Parts;
        parts.Content.Margin = before.Margin;
        parts.Viewer.SetResourceReference(Panel.BackgroundProperty, "BrushScrim");
        parts.Close.ClearValue(VisibilityProperty);
        parts.Caption.ClearValue(VisibilityProperty);
        parts.FullScreenButton.Content = "Full Screen";
        parts.FullScreenButton.ToolTip = before.ToolTip;
    }
}
