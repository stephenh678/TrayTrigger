using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;
using TrayTrigger.Services.Ask;
using TrayTrigger.Views;

namespace TrayTrigger.Tests;

/// <summary>Search everything and Smart Search open in the same drawer: what the drawer does, the same in both.</summary>
public class SearchDrawerTests
{
    /// <summary>The drawer over a page with a button on it, as the main window's sidebar sits behind the real one.</summary>
    private static (Window Window, Button Page) OverAPage(UIElement drawer)
    {
        var page = new Button { Content = "Page", HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top };
        var grid = new Grid();
        grid.Children.Add(page);
        grid.Children.Add(drawer);
        var window = new Window { Width = 900, Height = 700, Content = grid, ShowInTaskbar = false, Left = -10000, Top = -10000 };
        window.Show();
        return (window, page);
    }

    /// <summary>Tab after Tab from the box: the cursor goes round the drawer's own controls and never to the page behind it.</summary>
    private static void TabStaysInTheDrawer(Window window, Button page, UIElement drawer, TextBox box)
    {
        // Laid out first: a drawer just opened is joined to the window's tree only by the next layout pass.
        window.UpdateLayout();
        box.Focus();
        DependencyObject at = box;
        for (int press = 0; press < 8; press++)
        {
            var tab = new TraversalRequest(FocusNavigationDirection.Next);
            if (at is UIElement element) element.MoveFocus(tab);
            else if (at is ContentElement content) content.MoveFocus(tab);
            var now = FocusManager.GetFocusedElement(window) as DependencyObject;
            Assert.NotSame(page, now);
            Assert.True(now != null && drawer.IsAncestorOf(DrawnBy(now)), $"Tab {press + 1} left the drawer for {now?.GetType().Name ?? "nothing"}.");
            at = now!;
        }
    }

    /// <summary>What draws the element: itself, or for a link in a reply (a Hyperlink, which is not drawn on its own) the text it is in.</summary>
    private static DependencyObject DrawnBy(DependencyObject element)
    {
        var at = element;
        while (at is not System.Windows.Media.Visual && LogicalTreeHelper.GetParent(at) is { } parent) at = parent;
        return at;
    }

    [Fact]
    public void Tab_StaysInSearchEverythingsDrawer() => StartupSmokeTests.WithAppResources(_ =>
    {
        var overlay = new GlobalSearchOverlay { Search = _ => [] };
        var (window, page) = OverAPage(overlay);
        overlay.Open();
        TabStaysInTheDrawer(window, page, overlay, overlay.Box);
    });

    [Fact]
    public void Tab_StaysInSmartSearchsDrawer() => StartupSmokeTests.WithAppResources(_ =>
    {
        var host = new FakeAskHost();
        var panel = new AskPanel { Engine = new AskEngine(host), Settings = host.Settings };
        var (window, page) = OverAPage(panel);
        panel.Open();
        TabStaysInTheDrawer(window, page, panel, panel.Box);
    });

    /// <summary>Waits while the dispatcher runs, so a slide can finish.</summary>
    private static void Pump(TimeSpan time)
    {
        var frame = new DispatcherFrame();
        var timer = new DispatcherTimer { Interval = time };
        timer.Tick += (_, _) => { timer.Stop(); frame.Continue = false; };
        timer.Start();
        Dispatcher.PushFrame(frame);
    }

    [Fact]
    public void SearchEverything_IsClosedAsItSlidesOut_AndOpeningAgainTurnsItBack() => StartupSmokeTests.WithAppResources(_ =>
    {
        var overlay = new GlobalSearchOverlay { Search = _ => [] };
        OverAPage(overlay);
        overlay.Open();

        overlay.Close();

        // Closed at once for Ctrl+K, Esc and the controller, and clicks go through it while it is still sliding out.
        Assert.False(overlay.IsOpen);
        Assert.False(overlay.IsHitTestVisible);

        overlay.Open();
        Pump(TimeSpan.FromMilliseconds(600));

        // The slide out it turned back from doesn't hide it when that slide would have ended.
        Assert.True(overlay.IsOpen);
        Assert.True(overlay.IsHitTestVisible);
        Assert.Equal(Visibility.Visible, overlay.Visibility);

        overlay.Close();
        Pump(TimeSpan.FromMilliseconds(600));
        Assert.Equal(Visibility.Collapsed, overlay.Visibility);
    });
}
