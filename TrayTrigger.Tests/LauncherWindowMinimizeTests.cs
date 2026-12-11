using TrayTrigger.Models;
using TrayTrigger.Services;

namespace TrayTrigger.Tests;

/// <summary>When a launch minimizes its client's windows: only the clients with no quiet start, only when TrayTrigger had to open them.</summary>
public class LauncherWindowMinimizeTests
{
    [Theory]
    [InlineData(LaunchRoute.EaClient)]
    [InlineData(LaunchRoute.UbisoftClient)]
    [InlineData(LaunchRoute.RockstarClient)]
    [InlineData(LaunchRoute.AmazonClient)]
    public void TheClientsWithNoQuietStart_AreMinimized(LaunchRoute route) =>
        Assert.True(ProcessLauncherService.ShouldMinimizeLauncher(route, keepMinimized: true, withoutChanges: false, clientWasRunning: false));

    [Theory]
    [InlineData(LaunchRoute.Steam)]
    [InlineData(LaunchRoute.EpicClient)]
    [InlineData(LaunchRoute.GogGalaxy)]
    [InlineData(LaunchRoute.BattleNet)]
    [InlineData(LaunchRoute.Xbox)]
    [InlineData(LaunchRoute.DirectExe)]
    [InlineData(LaunchRoute.EaDirect)]
    public void QuietStartersTheXboxBattleNetAndDirectLaunches_AreLeftAlone(LaunchRoute route) =>
        Assert.False(ProcessLauncherService.ShouldMinimizeLauncher(route, keepMinimized: true, withoutChanges: false, clientWasRunning: false));

    [Fact]
    public void OptionOff_ClientAlreadyOpen_OrPlayWithoutChanges_LeavesTheWindowsAlone()
    {
        Assert.False(ProcessLauncherService.ShouldMinimizeLauncher(LaunchRoute.EaClient, keepMinimized: false, withoutChanges: false, clientWasRunning: false));
        Assert.False(ProcessLauncherService.ShouldMinimizeLauncher(LaunchRoute.EaClient, keepMinimized: true, withoutChanges: false, clientWasRunning: true));
        Assert.False(ProcessLauncherService.ShouldMinimizeLauncher(LaunchRoute.EaClient, keepMinimized: true, withoutChanges: true, clientWasRunning: false));
    }
}
