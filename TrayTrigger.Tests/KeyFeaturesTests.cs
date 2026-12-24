using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using TrayTrigger.Models;
using TrayTrigger.Services;
using TrayTrigger.ViewModels;
using TrayTrigger.Views;
using static TrayTrigger.Tests.SourceTree;

namespace TrayTrigger.Tests;

/// <summary>About > Key Features: true status lines, tiles that say where a feature is, groups without holes, and highlights that aren't old news.</summary>
public class KeyFeaturesTests
{
    private static readonly DateTime Now = new(2026, 12, 22, 20, 0, 0);

    [Fact]
    public void AStatus_ReadsRight_AtNoneOneAndMany()
    {
        Assert.Equal("No games yet · 0 launchers on", KeyFeatureStatus.Library(0, 0));
        Assert.Equal("1 game · 1 launcher on", KeyFeatureStatus.Library(1, 1));
        Assert.Equal("No hotkeys set", KeyFeatureStatus.Hotkeys(0, 0));
        Assert.Equal("4 hotkeys set", KeyFeatureStatus.Hotkeys(4, 0));
        Assert.Equal("5 hotkeys set · 1 for games and tools", KeyFeatureStatus.Hotkeys(4, 1));
        Assert.Equal("No notes yet", KeyFeatureStatus.Notes(0));
        Assert.Equal("1 game has notes", KeyFeatureStatus.Notes(1));
        Assert.Equal("4 games have notes", KeyFeatureStatus.Notes(4));
        Assert.Equal("Not on for any game", KeyFeatureStatus.Dlss(0));
        Assert.Equal("On for 3 games", KeyFeatureStatus.Dlss(3));
        Assert.Equal("Nothing played this month yet", KeyFeatureStatus.PlayedThisMonth(0));
        Assert.Equal("No backup yet", KeyFeatureStatus.Backup(null, Now));
        Assert.Equal("Last backup today", KeyFeatureStatus.Backup(Now.AddHours(-3), Now));
        Assert.Equal("Last backup yesterday", KeyFeatureStatus.Backup(Now.AddDays(-1), Now));
        Assert.Equal("Not run yet", KeyFeatureStatus.Checks(null, null, Now));
        // The two checks run apart: the later one is when the PC was checked, whichever it is.
        StutterCheckReport Ran(int daysAgo) => new([], Now.AddDays(-daysAgo), TimeSpan.Zero);
        Assert.Equal("Nothing found · checked today", KeyFeatureStatus.Checks(Ran(9), Ran(0), Now));
        Assert.Equal("Nothing found · checked today", KeyFeatureStatus.Checks(Ran(0), Ran(9), Now));
        Assert.Equal("Nothing found · checked yesterday", KeyFeatureStatus.Checks(null, Ran(1), Now));
    }

    [Theory]
    [InlineData("2.3.0", true)]
    [InlineData("2.3.1", true)]
    [InlineData("2.3.0-beta.5", true)]
    [InlineData("2.4.0-beta.1", false)]
    [InlineData("3.3.0", false)]
    public void TheHighlights_AreShownForTheirVersionOnly(string running, bool shown) =>
        Assert.Equal(shown, KeyFeatureStatus.IsNewIn("2.3", SemanticVersion.TryParse(running)!));

    /// <summary>A beta may not have its highlights yet (the group hides); a release has to.</summary>
    [Fact]
    public void ARelease_HasItsHighlights()
    {
        var running = UpdateService.CurrentSemVer;
        Assert.True(running.IsPrerelease || KeyFeatureStatus.IsNewIn(MainViewModel.NewFeaturesVersion, running),
            $"About > Key Features' New in tiles are for {MainViewModel.NewFeaturesVersion}. Write them for this version (AboutView.xaml) and set MainViewModel.NewFeaturesVersion.");
    }

    [Fact]
    public void EveryTile_SaysMoreAndWhere_AndIsNotALink_AndGroupsHaveSix()
    {
        string about = Read("Views/AboutView.xaml");
        var groups = Regex.Matches(about, @"<views:FeatureGroupPanel\b.*?</views:FeatureGroupPanel>", RegexOptions.Singleline);
        Assert.Equal(4, groups.Count);
        foreach (Match group in groups)
        {
            var tiles = Regex.Matches(group.Value, @"<views:FeatureTile\b[^>]*/>", RegexOptions.Singleline);
            Assert.Equal(6, tiles.Count);
            Assert.All(tiles, t =>
            {
                Assert.Contains("More=\"", t.Value);
                Assert.Contains("Where=\"", t.Value);
                Assert.DoesNotContain("Command", t.Value);
            });
        }
        // Every status bound here is raised when About is shown, or it would keep what it said first.
        string refresh = Read("ViewModels/MainViewModel.KeyFeatures.cs") + Read("ViewModels/MainViewModel.ThisInstall.cs");
        foreach (Match m in Regex.Matches(about, @"Status=""\{Binding (\w+)\}"""))
            Assert.Contains($"nameof({m.Groups[1].Value})", refresh);
    }

    /// <summary>
    /// Overview and Key Features share one tile, and neither is a launch pad: a figure or a feature that jumped to another
    /// page left no way back, and each tab once had a tile look of its own.
    /// </summary>
    [Fact]
    public void BothTabs_UseTheOneTile_WithNoLinksInIt()
    {
        string about = Read("Views/AboutView.xaml");
        string template = Regex.Match(about, @"<Style TargetType=""views:FeatureTile"">.*?</Style>", RegexOptions.Singleline).Value;
        Assert.Contains("<Border Style=\"{StaticResource AboutTile}\">", template);
        string tile = Regex.Match(about, @"<Style x:Key=""AboutTile"".*?</Style>", RegexOptions.Singleline).Value;
        Assert.DoesNotContain("BorderBrush", tile);

        int start = about.IndexOf("Text=\"This Install\"", StringComparison.Ordinal);
        string install = about[start..about.IndexOf("</views:SpecGridPanel>", start, StringComparison.Ordinal)];
        Assert.Equal(8, Regex.Matches(install, @"<Border [^>]*Style=""\{StaticResource AboutTile\}""").Count);
        // Its only buttons act where they are: Put Back's page in the warning, and the data folder in Explorer.
        Assert.Equal(["SelectActivityCommand", "SettingsVM.OpenStorageFolderCommand"],
            Regex.Matches(install, @"Command=""\{Binding ([\w.]+)\}""").Select(m => m.Groups[1].Value));
        Assert.Equal(6, Regex.Matches(install, "ToolTip=\"Where to change it: ").Count);
    }

    [Fact]
    public void Columns_DropToWhatFits()
    {
        Assert.Equal(2, FeatureGroupPanel.ColumnsFor(700, 2, 330));
        Assert.Equal(1, FeatureGroupPanel.ColumnsFor(600, 2, 330));
        Assert.Equal(3, FeatureGroupPanel.ColumnsFor(700, 3, 220));
        Assert.Equal(2, FeatureGroupPanel.ColumnsFor(600, 3, 220));
    }

    [Fact]
    public void TilesInARow_ShareAHeight_AndTheCardIsBehindThemAll() => StaThread.Run(() =>
    {
        var panel = new FeatureGroupPanel();
        var card = new Border { Height = double.NaN, MinHeight = 50 };
        var low = new Border { MinHeight = 40 };
        var tall = new Border { MinHeight = 70 };
        foreach (var child in new[] { card, low, tall }) panel.Children.Add(child);
        panel.Measure(new Size(800, double.PositiveInfinity));
        panel.Arrange(new Rect(panel.DesiredSize));
        Assert.Equal(70, low.ActualHeight);
        Assert.Equal(70, tall.ActualHeight);
        Assert.Equal(panel.ActualHeight, card.ActualHeight);
    });

    [Fact]
    public void ATile_IsFoundByItsWords_AndNamedForAScreenReader() => StaThread.Run(() =>
    {
        var tile = new FeatureTile { Title = "One Library", Description = "Every store.", Status = "42 games", Pill = "10 stores", More = "Scans Steam and itch.io.", Where = "Library" };
        Assert.Equal("One Library", AutomationProperties.GetName(tile));
        Assert.Equal("Every store. 42 games.", AutomationProperties.GetHelpText(tile));
        Assert.Equal("Scans Steam and itch.io.\n\nWhere: Library", tile.ToolTip);
        string words = CardSearch.CollectText(tile);
        Assert.StartsWith("One Library", words);
        Assert.Contains("itch.io", words);
        Assert.Contains("10 stores", words);
    });
}
