using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;

namespace TrayTrigger.Views;

/// <summary>
/// The arrows of a strip of tabs (the SideArrowScrollViewer and EdgeChevronScrollViewer styles): each press brings the
/// next tab past the edge fully into view, rather than WPF's 16 pixels a line. Held down, it keeps going a tab at a time.
/// Set <c>TabStripScroll.Direction</c> to -1 (left) or 1 (right) on the arrow, inside the ScrollViewer's template.
/// <c>TabStripScroll.Cover</c> is how much of the strip the arrow sits over (the edge chevrons lie on top of the tabs).
/// </summary>
public static class TabStripScroll
{
    public static readonly DependencyProperty DirectionProperty = DependencyProperty.RegisterAttached(
        "Direction", typeof(int), typeof(TabStripScroll), new PropertyMetadata(0, OnDirectionChanged));

    public static int GetDirection(DependencyObject d) => (int)d.GetValue(DirectionProperty);
    public static void SetDirection(DependencyObject d, int value) => d.SetValue(DirectionProperty, value);

    public static readonly DependencyProperty CoverProperty = DependencyProperty.RegisterAttached(
        "Cover", typeof(double), typeof(TabStripScroll), new PropertyMetadata(0.0));

    public static double GetCover(DependencyObject d) => (double)d.GetValue(CoverProperty);
    public static void SetCover(DependencyObject d, double value) => d.SetValue(CoverProperty, value);

    /// <summary>
    /// The room a strip keeps at each end for its arrows, shown or not, so what it holds starts at the same place either
    /// way: the Showcase's posters, under their heading. 0 (the tabs): the arrows take their room only while they show.
    /// </summary>
    public static readonly DependencyProperty ArrowRoomProperty = DependencyProperty.RegisterAttached(
        "ArrowRoom", typeof(double), typeof(TabStripScroll), new PropertyMetadata(0.0));

    public static double GetArrowRoom(DependencyObject d) => (double)d.GetValue(ArrowRoomProperty);
    public static void SetArrowRoom(DependencyObject d, double value) => d.SetValue(ArrowRoomProperty, value);

    /// <summary>
    /// Scrolls the strip a tab is in so the tab shows whole, with some of the next one beside it: it was picked with the keyboard or a
    /// controller, which can pick one scrolled out of sight. Only the strip scrolls, never the page it is on.
    /// </summary>
    public static void Reveal(FrameworkElement tab) => tab.Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Loaded, () =>
    {
        DependencyObject? d = tab;
        while (d != null && d is not ScrollViewer) d = VisualTreeHelper.GetParent(d);
        if (d is not ScrollViewer { VerticalScrollBarVisibility: ScrollBarVisibility.Disabled, Content: Visual content } viewer) return;
        // And again when the strip gets another width (LB and RB come to sit beside it, the window changes), which can hide the tab.
        viewer.SizeChanged -= OnStripSizeChanged;
        viewer.SizeChanged += OnStripSizeChanged;
        if (viewer.ScrollableWidth <= 0 || !tab.IsDescendantOf(content)) return;
        double left = tab.TransformToAncestor(content).Transform(new Point(0, 0)).X;
        viewer.ScrollToHorizontalOffset(RevealOffset(viewer.HorizontalOffset, viewer.ViewportWidth, viewer.ScrollableWidth, left, left + tab.ActualWidth));
    });

    private static void OnStripSizeChanged(object sender, SizeChangedEventArgs e)
    {
        if (e.WidthChanged && FocusGroup.FindCurrent((ScrollViewer)sender) is FrameworkElement current) Reveal(current);
    }

    /// <summary>The scroll position that shows left to right whole, moving no further than that takes.</summary>
    internal static double RevealOffset(double offset, double viewport, double scrollable, double left, double right)
    {
        const double beside = 32;
        if (right + beside > offset + viewport) offset = right + beside - viewport;
        if (left - beside < offset) offset = left - beside;
        return Math.Clamp(offset, 0, scrollable);
    }

    private static void OnDirectionChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is not ButtonBase button) return;
        button.Click -= OnClick;
        if ((int)e.NewValue != 0) button.Click += OnClick;
    }

    private static void OnClick(object sender, RoutedEventArgs e)
    {
        var button = (ButtonBase)sender;
        if (button.TemplatedParent is not ScrollViewer viewer || viewer.Content is not FrameworkElement content) return;
        var tabs = new List<(double Left, double Right)>();
        foreach (var tab in TabsIn(content))
        {
            if (tab.ActualWidth <= 0) continue;
            double left = tab.TransformToAncestor(content).Transform(new Point(0, 0)).X;
            // A strip that scrolls its own items (the Showcase's) moves them in the content, which itself stays put.
            if (viewer.CanContentScroll) left += viewer.HorizontalOffset;
            tabs.Add((left, left + tab.ActualWidth));
        }
        double offset = NextOffset(viewer.HorizontalOffset, viewer.ViewportWidth, viewer.ScrollableWidth, tabs,
            GetDirection(button), GetCover(button));
        viewer.ScrollToHorizontalOffset(offset);
    }

    /// <summary>The tabs: the children of the first panel down the content that holds more than one thing.</summary>
    private static IEnumerable<FrameworkElement> TabsIn(DependencyObject root)
    {
        var queue = new Queue<DependencyObject>();
        queue.Enqueue(root);
        while (queue.Count > 0)
        {
            var node = queue.Dequeue();
            if (node is Panel panel && panel.Children.Count > 1)
            {
                foreach (UIElement child in panel.Children)
                    if (child is FrameworkElement fe && fe.Visibility == Visibility.Visible) yield return fe;
                yield break;
            }
            for (int i = 0; i < VisualTreeHelper.GetChildrenCount(node); i++) queue.Enqueue(VisualTreeHelper.GetChild(node, i));
        }
    }

    /// <summary>
    /// Where the strip scrolls to: right, so the first tab that runs past the right edge (less what the arrow covers) ends
    /// at it; left, so the last tab that starts before the left edge (plus the cover) begins there. Always at least a
    /// little, so a press never does nothing; never past either end.
    /// </summary>
    internal static double NextOffset(double offset, double viewport, double scrollable,
        IReadOnlyList<(double Left, double Right)> tabs, int direction, double cover)
    {
        const double MinStep = 16;
        double target;
        if (direction > 0)
        {
            double edge = offset + viewport - cover;
            target = offset + MinStep;
            foreach (var t in tabs)
                if (t.Right > edge + 0.5) { target = Math.Max(target, t.Right - viewport + cover); break; }
        }
        else
        {
            double edge = offset + cover;
            target = offset - MinStep;
            for (int i = tabs.Count - 1; i >= 0; i--)
                if (tabs[i].Left < edge - 0.5) { target = Math.Min(target, tabs[i].Left - cover); break; }
        }
        return Math.Clamp(target, 0, Math.Max(0, scrollable));
    }
}
