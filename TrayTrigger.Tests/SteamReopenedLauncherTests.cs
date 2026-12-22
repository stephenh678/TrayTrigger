using TrayTrigger.Services;

namespace TrayTrigger.Tests;

/// <summary>A Steam game's launcher that opens again when the game closes is not taken for the game.</summary>
public class SteamReopenedLauncherTests
{
    private const string Launcher = @"C:\Games\Zq\Launcher.exe";
    private const string Game = @"C:\Games\Zq\bin\Game.exe";

    [Fact]
    public void ALauncherThatOpensAgainAfterTheGame_IsNotTheGame() =>
        Assert.True(ProcessLauncherService.IsReopenedLauncher([Launcher, Game], @"c:\games\zq\launcher.exe"));

    [Fact]
    public void TheGameItself_AndAGameThatRestarts_AreFollowed()
    {
        Assert.False(ProcessLauncherService.IsReopenedLauncher([], Launcher));
        Assert.False(ProcessLauncherService.IsReopenedLauncher([Launcher], Game));
        Assert.False(ProcessLauncherService.IsReopenedLauncher([Launcher], Launcher));
        Assert.False(ProcessLauncherService.IsReopenedLauncher([Launcher, Game], Game));
        Assert.False(ProcessLauncherService.IsReopenedLauncher([Launcher, Game], null));
    }
}
