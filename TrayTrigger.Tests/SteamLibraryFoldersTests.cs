using System.IO;
using TrayTrigger.Services;
using Xunit;

namespace TrayTrigger.Tests;

/// <summary>Steam's library list: a library on a drive that isn't there now is left out of a scan but kept for the install check.</summary>
public class SteamLibraryFoldersTests : IDisposable
{
    private readonly string _steam = Path.Combine(Path.GetTempPath(), "tt-steamlibs-" + Guid.NewGuid().ToString("N"));

    public SteamLibraryFoldersTests()
    {
        Directory.CreateDirectory(Path.Combine(_steam, "steamapps"));
    }

    public void Dispose()
    {
        try { Directory.Delete(_steam, recursive: true); } catch { }
    }

    [Fact]
    public void AMissingLibrary_IsListedOnlyForTheInstallCheck()
    {
        string present = Path.Combine(_steam, "OtherLibrary");
        Directory.CreateDirectory(present);
        string missing = @"Q:\SteamLibraryOnAnUnpluggedDrive";
        File.WriteAllText(Path.Combine(_steam, "steamapps", "libraryfolders.vdf"),
            "\"libraryfolders\"\n{\n\t\"0\"\n\t{\n\t\t\"path\"\t\t\"" + present.Replace(@"\", @"\\") + "\"\n\t}\n\t\"1\"\n\t{\n\t\t\"path\"\t\t\"" + missing.Replace(@"\", @"\\") + "\"\n\t}\n}\n");

        var scanner = new SteamScannerService();
        var forScan = scanner.GetLibraryFolders(_steam);
        var forCheck = scanner.GetLibraryFolders(_steam, includeMissing: true);

        Assert.Contains(present, forScan);
        Assert.DoesNotContain(missing, forScan);
        Assert.Contains(present, forCheck);
        Assert.Contains(missing, forCheck);
    }
}
