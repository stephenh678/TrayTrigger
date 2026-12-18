using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows.Controls;
using System.Windows.Input;
using TrayTrigger.Services.Ask;
using TrayTrigger.Views;

namespace TrayTrigger.Tests;

/// <summary>Smart Search keeps what Search everything has: all its results by group, its right-click menus, and the recent picks.</summary>
public class AskPanelSearchTests
{
    private static AskItem Found(GlobalHitKind kind, string group, string title, object? target = null) => new()
    {
        Key = $"find|{kind}|{title}",
        Title = title,
        Detail = group,
        Tier = AskTier.Find,
        Group = group,
        Score = 1,
        Hit = new GlobalHit(kind, title, group, string.Empty, target ?? title),
    };

    private static AskPanel Panel(FakeAskHost host) => new() { Engine = new AskEngine(host), Settings = host.Settings };

    private static List<Button> Rows(AskPanel panel) =>
        ((StackPanel)panel.FindName("ResultsList")).Children.OfType<Button>().Where(b => b.Content is not string).ToList();

    [Fact]
    public void Typing_ListsEverySearchResult_NotJustFive()
    {
        StartupSmokeTests.WithAppResources(_ =>
        {
            var host = new FakeAskHost
            {
                FindLines = _ =>
                [
                    .. Enumerable.Range(1, 5).Select(i => Found(GlobalHitKind.Game, "Games", $"Zork {i}")),
                    Found(GlobalHitKind.MoreGames, "Games", "Show all 7 games matching “zork”"),
                    Found(GlobalHitKind.Tool, "Tools", "Zork Launcher"),
                    Found(GlobalHitKind.Setting, "Settings", "Zork setting"),
                ],
            };
            var panel = Panel(host);
            panel.SetQuery("zork");

            var titles = Rows(panel).Select(r => System.Windows.Automation.AutomationProperties.GetName(r)).ToList();
            Assert.True(titles.Count >= 8, string.Join(" | ", titles));
            Assert.Contains(titles, t => t.StartsWith("Show all 7 games"));
            Assert.Contains(titles, t => t.StartsWith("Zork setting"));
        });
    }

    [Fact]
    public void BothSearches_ShareTheResultMenus()
    {
        StartupSmokeTests.WithAppResources(_ =>
        {
            var panel = new AskPanel();
            var overlay = new GlobalSearchOverlay();
            foreach (string key in new[] { "GameResultMenu", "ToolResultMenu" })
            {
                var mine = ((ContextMenu)panel.Resources[key]).Items.OfType<MenuItem>().Select(m => m.Header?.ToString());
                var search = ((ContextMenu)overlay.Resources[key]).Items.OfType<MenuItem>().Select(m => m.Header?.ToString());
                Assert.Equal(search, mine);
            }
        });
    }

    [Fact]
    public void AResultThatIsNotACardOrATool_HasNoMenu()
    {
        StartupSmokeTests.WithAppResources(_ =>
        {
            var host = new FakeAskHost { FindLines = _ => [Found(GlobalHitKind.Game, "Games", "Zork", "zork"), Found(GlobalHitKind.Setting, "Settings", "Zork setting")] };
            var panel = Panel(host);
            panel.SetQuery("zork");
            Assert.All(Rows(panel), r => Assert.Null(r.ContextMenu));
        });
    }

    [Fact]
    public void EmptyBox_ShowsRecent_WithNoneChosenUntilDown()
    {
        StartupSmokeTests.WithAppResources(_ =>
        {
            bool cleared = false;
            var recent = new List<AskItem> { Found(GlobalHitKind.Setting, "Recent", "Text size"), Found(GlobalHitKind.Setting, "Recent", "Theme") };
            var panel = Panel(new FakeAskHost());
            panel.Recent = () => recent;
            panel.ClearRecent = () => { cleared = true; recent.Clear(); };
            panel.SetQuery(string.Empty);

            Assert.Equal(2, Rows(panel).Count);
            Assert.Equal(-1, panel.SelectedLine);
            Assert.True(panel.BoxKey(Key.Down));
            Assert.Equal(0, panel.SelectedLine);

            var clear = ((StackPanel)panel.FindName("ResultsList")).Children.OfType<Button>().Single(b => b.Content as string == "Clear Recent");
            clear.RaiseEvent(new System.Windows.RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
            Assert.True(cleared);
            Assert.Empty(Rows(panel));
        });
    }

    [Fact]
    public void Recent_ShowsOnlyBeforeAnythingIsAsked_AndAgainAfterClear()
    {
        StartupSmokeTests.WithAppResources(_ =>
        {
            var panel = Panel(new FakeAskHost());
            panel.Recent = () => [Found(GlobalHitKind.Setting, "Recent", "Text size")];
            panel.SetQuery(string.Empty);
            Assert.Single(Rows(panel));

            panel.SetQuery("what version");
            Assert.True(panel.BoxKey(Key.Enter));
            panel.SetQuery(string.Empty);
            Assert.Empty(Rows(panel));
            Assert.Equal(System.Windows.Visibility.Collapsed, ((ScrollViewer)panel.FindName("ResultsScroll")).Visibility);

            var clear = (Button)panel.FindName("ClearButton");
            clear.RaiseEvent(new System.Windows.RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
            Assert.Single(Rows(panel));
        });
    }

    [Fact]
    public void EmptyBox_NoRecent_ShowsNothing()
    {
        StartupSmokeTests.WithAppResources(_ =>
        {
            var panel = Panel(new FakeAskHost());
            panel.Recent = () => [];
            panel.SetQuery(string.Empty);
            Assert.Empty(Rows(panel));
            Assert.Equal(System.Windows.Visibility.Collapsed, ((ScrollViewer)panel.FindName("ResultsScroll")).Visibility);
        });
    }

    /// <summary>The row's x: in Smart Search's row panel, or the first line of Search everything's.</summary>
    private static Button X(Button row)
    {
        var line = row.Content as DockPanel ?? ((StackPanel)row.Content).Children.OfType<DockPanel>().First();
        return line.Children.OfType<Button>().Single(b => System.Windows.Automation.AutomationProperties.GetName(b).StartsWith("Remove ", StringComparison.Ordinal));
    }

    [Fact]
    public void RecentX_RemovesJustThatOne_InBothSearches()
    {
        StartupSmokeTests.WithAppResources(_ =>
        {
            // Smart Search
            var titles = new List<string> { "Text size", "Theme", "Accent" };
            var forgot = new List<string>();
            var panel = Panel(new FakeAskHost());
            panel.Recent = () => [.. titles.Select(t => Found(GlobalHitKind.Setting, "Recent", t))];
            panel.Forget = hit => { forgot.Add(hit.Title); titles.Remove(hit.Title); };
            panel.SetQuery(string.Empty);
            X(Rows(panel)[1]).RaiseEvent(new System.Windows.RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
            Assert.Equal(["Theme"], forgot);
            Assert.Equal(2, Rows(panel).Count);

            // Delete on the one chosen with ↓
            panel.BoxKey(Key.Down);
            Assert.True(panel.BoxKey(Key.Delete));
            Assert.Equal(["Theme", "Text size"], forgot);
            Assert.Equal(0, panel.SelectedLine);

            // Search everything
            var searchTitles = new List<string> { "Text size", "Theme" };
            var searchForgot = new List<string>();
            var overlay = new GlobalSearchOverlay
            {
                Recent = () => [new GlobalGroup("Recent", [.. searchTitles.Select(t => new GlobalHit(GlobalHitKind.Setting, t, "General", string.Empty, t))])],
                Forget = hit => { searchForgot.Add(hit.Title); searchTitles.Remove(hit.Title); },
            };
            overlay.Open();
            overlay.SetQuery(string.Empty);
            var rows = ((StackPanel)overlay.FindName("ResultsList")).Children.OfType<Button>().Where(b => b.Content is not string).ToList();
            Assert.Equal(2, rows.Count);
            X(rows[0]).RaiseEvent(new System.Windows.RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
            Assert.Equal(["Text size"], searchForgot);
            Assert.Single(((StackPanel)overlay.FindName("ResultsList")).Children.OfType<Button>(), b => b.Content is not string);
        });
    }
}
