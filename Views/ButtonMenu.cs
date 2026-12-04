using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;

namespace TrayTrigger.Views;

/// <summary>
/// Opens the menu a button carries (a split button's ▾, Game Details' ... and info source, a selection bar's More), the
/// one way: under the button, or above it for a bar at the foot of a page, lined up with the button's left edge, or with
/// its right edge when it would otherwise run past the window's. WPF on its own only keeps a menu on the screen, so a
/// button near the window's right edge opened its menu over the edge. A right-click menu opens at the mouse, not here.
/// A popup that opens under something (a page search's results, the theme editor's colour picker) is placed by the
/// same rule, through <see cref="InsideTheWindow"/>.
/// </summary>
public static class ButtonMenu
{
    public static void Open(ContextMenu menu, FrameworkElement button, bool above = false)
    {
        menu.PlacementTarget = button;
        menu.Placement = PlacementMode.Custom;
        menu.CustomPopupPlacementCallback = InsideTheWindow(button, above);
        menu.IsOpen = true;
    }

    /// <summary>
    /// Places a popup under <paramref name="target"/> (above it with <paramref name="above"/>), <paramref name="gap"/>
    /// DIPs away, lined up with its left edge, or with its right edge when the left would run past the window's.
    /// Give the popup <c>Placement="Custom"</c> and this as its CustomPopupPlacementCallback.
    /// </summary>
    public static CustomPopupPlacementCallback InsideTheWindow(FrameworkElement target, bool above = false, double gap = 0) =>
        (popup, targetSize, _) =>
        {
            // The callback's sizes are in device pixels, so the room to the window's edge and the gap are too.
            var dpi = VisualTreeHelper.GetDpi(target);
            double room = RoomToTheRight(target) * dpi.DpiScaleX;
            double x = popup.Width > room ? targetSize.Width - popup.Width : 0;
            double y = above ? -popup.Height - gap * dpi.DpiScaleY : targetSize.Height + gap * dpi.DpiScaleY;
            return [new CustomPopupPlacement(new Point(x, y), PopupPrimaryAxis.Horizontal)];
        };

    /// <summary>How far, in DIPs, from the element's left edge to the right edge of its window's content.</summary>
    private static double RoomToTheRight(FrameworkElement element)
    {
        if (Window.GetWindow(element)?.Content is not FrameworkElement root) return double.PositiveInfinity;
        return root.ActualWidth - element.TranslatePoint(new Point(0, 0), root).X;
    }
}
