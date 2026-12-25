using System.IO;
using System.Security;
using Microsoft.Win32;
using TrayTrigger.Services;

namespace TrayTrigger.Tests;

/// <summary>One entry closed to TrayTrigger, in a list every program writes to, must not end the search for games there.</summary>
public class RegistryHelperTests
{
    [Fact]
    public void AnEntryThatIsClosedOrGone_IsPassedOver()
    {
        // Windows keeps this one to itself, for administrators too.
        Assert.Throws<SecurityException>(() => Registry.LocalMachine.OpenSubKey("SECURITY"));

        Assert.Null(RegistryHelper.OpenEntry(Registry.LocalMachine, "SECURITY"));
        Assert.Null(RegistryHelper.OpenEntry(Registry.LocalMachine, "No such key"));
        using var open = RegistryHelper.OpenEntry(Registry.LocalMachine, "SOFTWARE");
        Assert.NotNull(open);
    }

    [Theory]
    [InlineData("EaScannerService.cs")]
    [InlineData("BattleNetScannerService.cs")]
    [InlineData("AmazonScannerService.cs")]
    public void TheListOfInstalledApps_IsReadToItsEnd(string scanner)
    {
        string source = File.ReadAllText(Path.Combine(SourceTree.Root, "Services", scanner));
        Assert.Contains("RegistryHelper.OpenEntry(uninstall, name)", source);
        Assert.DoesNotContain("uninstall.OpenSubKey(", source);
    }
}
