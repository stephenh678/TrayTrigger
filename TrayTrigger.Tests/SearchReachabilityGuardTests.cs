using System;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using Xunit;

namespace TrayTrigger.Tests;

/// <summary>
/// Everything a page offers is found by Smart Search: each page of cards is read as Settings is (What's New on About once
/// wasn't, so "what's new" found nothing), and so are the page bars with something to do or set (Add Game, Add Tool,
/// Activity &amp; History's history and bell). The rest of the app is checked in the real window by
/// <c>--test-search-coverage inventory</c> (tools/Test-SearchInventory.ps1), which lists any button or setting neither
/// search reaches.
/// </summary>
public class SearchReachabilityGuardTests
{
    private static string Read(string path) => File.ReadAllText(Path.Combine(SourceTree.Root, path));

    [Fact]
    public void EveryPageOfCards_IsReadBySmartSearch()
    {
        string main = Read("MainWindow.xaml");
        string reader = Read("MainWindow.Ask.cs");
        var pages = Directory.GetFiles(Path.Combine(SourceTree.Root, "Views"), "*.xaml.cs")
            .Where(f => Regex.IsMatch(File.ReadAllText(f), @"internal (System\.Windows\.Controls\.)?Panel CardsPanel"))
            .Select(f => Path.GetFileName(f).Replace(".xaml.cs", string.Empty))
            .ToList();
        Assert.True(pages.Count >= 3, "Pages of cards not found: update this test.");
        foreach (var view in pages)
        {
            var name = Regex.Match(main, $@"<views:{view} x:Name=""(\w+)""");
            Assert.True(name.Success, $"{view} isn't on the main window: update this test.");
            Assert.Contains($"ReadPage(window.{name.Groups[1].Value}.CardsPanel", reader);
        }
    }

    [Theory]
    [InlineData("LibraryPage.AddGameBar", "Views/LibraryView.xaml", "AddGameBar")]
    [InlineData("ToolsPage.AddToolBar", "Views/ToolsView.xaml", "AddToolBar")]
    [InlineData("ActivityPage.HistoryBar", "Views/ActivityView.xaml", "HistoryBar")]
    [InlineData("LibraryPage.LibrarySortBar", "Views/LibraryView.xaml", "LibrarySortBar")]
    [InlineData("ToolsPage.ToolsSortBar", "Views/ToolsView.xaml", "ToolsSortBar")]
    [InlineData("SystemPage.SpecsHeaderBar", "Views/SystemView.xaml", "SpecsHeaderBar")]
    [InlineData("SystemPage.TweaksHeaderBar", "Views/SystemView.xaml", "TweaksHeaderBar")]
    public void ThePageBars_AreReadBySmartSearch(string bar, string xaml, string name)
    {
        Assert.Contains($"ReadBar(window.{bar},", Read("MainWindow.Ask.cs"));
        Assert.Contains($"x:Name=\"{name}\"", Read(xaml));
    }
}
