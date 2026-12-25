using TrayTrigger.Models;
using TrayTrigger.Services;
using Xunit;

namespace TrayTrigger.Tests;

public class LaunchProblemsWhyRefusedTests
{
    private const string Exe = @"C:\Games\game.exe";

    [Theory]
    [InlineData(false, null, "the game may run as administrator, or its anti-cheat blocks it")]
    [InlineData(false, "RICOCHET Anti-Cheat", "RICOCHET Anti-Cheat probably blocks it")]
    [InlineData(true, "RICOCHET Anti-Cheat", "the game runs as administrator")]
    public void ItNamesWhatIsKnown(bool runAsAdmin, string? antiCheat, string expected) =>
        Assert.Equal(expected, LaunchProblems.WhyRefused(new GameEntry { ExecutablePath = Exe, RunAsAdmin = runAsAdmin, DetectedAntiCheat = antiCheat }));

    /// <summary>A launcher starts its games its own way, whatever their Run as administrator says.</summary>
    [Fact]
    public void RunAsAdministrator_IsTheReason_OnlyForAGameTrayTriggerStartsItself()
    {
        var battleNet = new GameEntry { ExecutablePath = Exe, IsBattleNetGame = true, BattleNetUid = "auks", RunAsAdmin = true, DetectedAntiCheat = "RICOCHET Anti-Cheat" };
        var ea = new GameEntry { ExecutablePath = Exe, IsEaGame = true, EaContentId = "1", RunAsAdmin = true };

        Assert.Equal("RICOCHET Anti-Cheat probably blocks it", LaunchProblems.WhyRefused(battleNet));
        Assert.Equal("the game may run as administrator, or its anti-cheat blocks it", LaunchProblems.WhyRefused(ea));
        ea.LaunchDirectly = true;
        Assert.Equal("the game runs as administrator", LaunchProblems.WhyRefused(ea));
    }
}
