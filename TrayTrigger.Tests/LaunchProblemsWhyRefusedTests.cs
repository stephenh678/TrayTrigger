using TrayTrigger.Models;
using TrayTrigger.Services;
using Xunit;

namespace TrayTrigger.Tests;

public class LaunchProblemsWhyRefusedTests
{
    [Theory]
    [InlineData(false, null, "the game may run as administrator, or its anti-cheat blocks it")]
    [InlineData(false, "RICOCHET Anti-Cheat", "RICOCHET Anti-Cheat probably blocks it")]
    [InlineData(true, "RICOCHET Anti-Cheat", "the game runs as administrator")]
    public void ItNamesWhatIsKnown(bool runAsAdmin, string? antiCheat, string expected) =>
        Assert.Equal(expected, LaunchProblems.WhyRefused(new GameEntry { RunAsAdmin = runAsAdmin, DetectedAntiCheat = antiCheat }));
}
