using System;
using System.IO;
using TrayTrigger.Services;
using Xunit;

namespace TrayTrigger.Tests;

public sealed class EaScannerServiceTests : IDisposable
{
    private readonly string _root = Directory.CreateTempSubdirectory("TT-ea-").FullName;

    public void Dispose() => Directory.Delete(_root, recursive: true);

    private string Install(string folder, string contentId, string exe = "game.exe")
    {
        string dir = Path.Combine(_root, folder);
        Directory.CreateDirectory(Path.Combine(dir, "__Installer"));
        File.WriteAllText(Path.Combine(dir, exe), "");
        File.WriteAllText(Path.Combine(dir, "__Installer", "installerdata.xml"),
            $@"<DiPManifest><contentIDs><contentID>{contentId}</contentID></contentIDs><launcher><filePath>[HKEY_LOCAL_MACHINE\SOFTWARE\X\Install Dir]{exe}</filePath></launcher></DiPManifest>");
        return dir;
    }

    [Fact]
    public void AGameOnAnotherDrive_IsFound_WhereWindowsSaysItIsInstalled()
    {
        string dir = Install(@"Games\Jedi", "196485");
        // Windows writes the folder with a backslash at its end.
        var scanner = new EaScannerService(() => [("196485", "Jedi")], () => [Path.Combine(_root, "gone"), dir + @"\"]);

        var game = Assert.Single(scanner.ScanInstalledGames([]));
        Assert.Equal("Jedi", game.Name);
        Assert.Equal(dir, game.InstallDir);
        Assert.True(File.Exists(game.ExePath));
    }

    [Fact]
    public void AGameListedTwice_IsFoundOnce_AndOneEaDoesNotList_IsNot()
    {
        string listed = Install("A", "1"), unlisted = Install("B", "2");
        var scanner = new EaScannerService(() => [("1", "A")], () => [listed, listed + @"\", unlisted, "bad\0path"]);

        Assert.Equal("A", Assert.Single(scanner.ScanInstalledGames(["1"])).Name);
    }

    [Fact]
    public void AnEaGameBoughtOnSteamOrEpic_IsLeftToThatStore()
    {
        string steam = Install(@"SteamLibrary\steamapps\common\Jedi", "1"), epic = Install(@"Epic\Squadrons", "2");
        Directory.CreateDirectory(Path.Combine(epic, ".egstore"));
        var scanner = new EaScannerService(() => [("1", "Jedi"), ("2", "Squadrons")], () => [steam + @"\", epic]);

        Assert.Empty(scanner.ScanInstalledGames([]));
    }

    [Fact]
    public void AFolderLeftBehindByAnEarlierInstall_DoesNotHideTheGame()
    {
        string old = Install(@"EA Games\Jedi", "196485"), real = Install(@"Games\Jedi", "196485");
        File.Delete(Path.Combine(old, "game.exe"));
        var scanner = new EaScannerService(() => [("196485", "Jedi")], () => [old, real]);

        Assert.Equal(real, Assert.Single(scanner.ScanInstalledGames([])).InstallDir);
    }

    [Theory]
    [InlineData(@"""C:\Program Files\Common Files\EAInstaller\Jedi Fallen Order\Cleanup.exe"" uninstall_game -autologging", "Respawn", true)]
    [InlineData(null, "Electronic Arts, Inc.", true)]
    [InlineData(@"C:\Games\unins000.exe", "GOG.com", false)]
    [InlineData(null, null, false)]
    public void OnlyEaEntries_AreRead(string? uninstall, string? publisher, bool expected) =>
        Assert.Equal(expected, EaScannerService.IsEaGameEntry(uninstall, publisher));
}
