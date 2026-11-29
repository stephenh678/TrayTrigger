using TrayTrigger.Models;
using TrayTrigger.ViewModels;

namespace TrayTrigger.Tests;

/// <summary>About > This Install: counts of what is set, in words that read right at none, one and many.</summary>
public class ThisInstallSummaryTests
{
    [Theory]
    [InlineData(true, "installed (per-user)", "Beta updates · Installer")]
    [InlineData(false, "installed (all users)", "Stable updates · Installer")]
    [InlineData(false, "portable", "Stable updates · Portable")]
    public void VersionDetail_SaysTheChannelAndHowItWasInstalled(bool beta, string kind, string expected) =>
        Assert.Equal(expected, ThisInstallSummary.VersionDetail(beta, kind));

    [Fact]
    public void Tweaks_NoneOn_SaysWindowsIsAsYouLeftIt()
    {
        Assert.Equal("None on", ThisInstallSummary.TweaksValue(0));
        Assert.Equal("Windows settings as you left them", ThisInstallSummary.TweaksDetail(0));
        Assert.Equal("3 on", ThisInstallSummary.TweaksValue(3));
        Assert.Equal("Machine-wide, until you put them back", ThisInstallSummary.TweaksDetail(3));
    }

    [Theory]
    [InlineData(9, 2, "9 Optimized · 2 Aggressive")]
    [InlineData(4, 0, "4 Optimized")]
    [InlineData(0, 1, "1 Aggressive")]
    [InlineData(0, 0, "None set")]
    public void ProfilesValue_ListsOnlyWhatIsUsed(int optimized, int aggressive, string expected) =>
        Assert.Equal(expected, ThisInstallSummary.ProfilesValue(optimized, aggressive));

    [Fact]
    public void ProfilesDetail_LeavesOutOffWhenNoGameIsOff()
    {
        Assert.Equal("2 games Off · new games get Optimized", ThisInstallSummary.ProfilesDetail(2, PerformanceProfileMode.Optimized));
        Assert.Equal("1 game Off · new games get Off", ThisInstallSummary.ProfilesDetail(1, PerformanceProfileMode.Off));
        Assert.Equal("New games get Aggressive", ThisInstallSummary.ProfilesDetail(0, PerformanceProfileMode.Aggressive));
    }

    [Fact]
    public void LibraryDetail_CountsLaunchersAndScanLocations()
    {
        Assert.Equal("5 launchers on · 2 scan locations", ThisInstallSummary.LibraryDetail(5, 2));
        Assert.Equal("1 launcher on · 1 scan location", ThisInstallSummary.LibraryDetail(1, 1));
        Assert.Equal("0 launchers on", ThisInstallSummary.LibraryDetail(0, 0));
    }

    [Fact]
    public void Tools_TurnedOff_SaysOff()
    {
        Assert.Equal("Off", ThisInstallSummary.ToolsValue(false, 4));
        Assert.Equal("Turned off in Settings", ThisInstallSummary.ToolsDetail(false, 2));
        Assert.Equal("1 tool", ThisInstallSummary.ToolsValue(true, 1));
        Assert.Equal("None start or close with games", ThisInstallSummary.ToolsDetail(true, 0));
        Assert.Equal("1 starts or closes with games", ThisInstallSummary.ToolsDetail(true, 1));
        Assert.Equal("2 start or close with games", ThisInstallSummary.ToolsDetail(true, 2));
    }

    [Fact]
    public void Scripts_CountGamesAndSayWhenOff()
    {
        Assert.Equal("Off", ThisInstallSummary.ScriptsValue(false, 3));
        Assert.Equal("No games use them", ThisInstallSummary.ScriptsValue(true, 0));
        Assert.Equal("1 game uses scripts", ThisInstallSummary.ScriptsValue(true, 1));
        Assert.Equal("3 games use scripts", ThisInstallSummary.ScriptsValue(true, 3));
        Assert.Equal("Default scripts on", ThisInstallSummary.ScriptsDetail(true, true));
        Assert.Equal("Turned off in Settings", ThisInstallSummary.ScriptsDetail(false, true));
    }

    [Fact]
    public void PutBackText_IsEmptyWhenNothingIsWaiting_AndNamesWhatIs()
    {
        Assert.Equal(string.Empty, ThisInstallSummary.PutBackText([]));
        Assert.Contains("the power plan", ThisInstallSummary.PutBackText(["the power plan"]));
    }
}
