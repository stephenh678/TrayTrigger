using TrayTrigger.Models;
using TrayTrigger.Services;

namespace TrayTrigger.Tests;

/// <summary>
/// Close launcher on exit waits before closing a store app other than Steam, so a cloud-save upload it is still doing
/// isn't cut off, and leaves the app open when a game from it is running by then.
/// </summary>
public class LauncherCloseWaitTests
{
    private static ActiveGameSession Session(LaunchRoute route) =>
        new(new GameEntry { Id = route.ToString(), Name = route.ToString() }, route);

    [Fact]
    public void Steam_IsClosedAtOnce_ItSyncsBeforeItShutsDown()
    {
        Assert.Equal(TimeSpan.Zero, ProcessLauncherService.LauncherCloseWaitFor(LauncherPlatform.Steam));
    }

    [Theory]
    [InlineData(LauncherPlatform.Epic)]
    [InlineData(LauncherPlatform.Gog)]
    [InlineData(LauncherPlatform.Ea)]
    [InlineData(LauncherPlatform.Ubisoft)]
    [InlineData(LauncherPlatform.BattleNet)]
    [InlineData(LauncherPlatform.Xbox)]
    [InlineData(LauncherPlatform.Rockstar)]
    [InlineData(LauncherPlatform.Amazon)]
    public void OtherStores_WaitTenSeconds(LauncherPlatform platform)
    {
        Assert.Equal(TimeSpan.FromSeconds(10), ProcessLauncherService.LauncherCloseWaitFor(platform));
    }

    /// <summary>Inside the full-screen Library's 15 s watch after a game, so the app closing can't leave it behind another window.</summary>
    [Fact]
    public void TheWait_EndsInsideTheFullScreenLibrarysWatch()
    {
        Assert.True(ProcessLauncherService.LauncherCloseWait < TimeSpan.FromSeconds(15));
    }

    [Fact]
    public void AGameFromTheSameStore_KeepsItsAppOpen()
    {
        Assert.True(ProcessLauncherService.LauncherStillInUse(LauncherPlatform.Gog, [Session(LaunchRoute.GogDirect)]));
        Assert.True(ProcessLauncherService.LauncherStillInUse(LauncherPlatform.Epic, [Session(LaunchRoute.EpicClient)]));
    }

    [Fact]
    public void AGameFromAnotherStore_OrNone_DoesNot()
    {
        Assert.False(ProcessLauncherService.LauncherStillInUse(LauncherPlatform.Epic, [Session(LaunchRoute.Steam)]));
        Assert.False(ProcessLauncherService.LauncherStillInUse(LauncherPlatform.Epic, []));
    }
}
