using System.IO;
using TrayTrigger.Services;

namespace TrayTrigger.Tests;

// IsDisqualified reads real file size/FileVersionInfo from disk, so these tests create small
// throwaway files under a per-test-run temp directory and clean up afterward.
public class FolderScannerServiceTests : IDisposable
{
    private readonly string _tempDir;

    public FolderScannerServiceTests()
    {
        _tempDir = Path.Combine(Path.GetTempPath(), "TrayTriggerTests_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_tempDir);
    }

    public void Dispose()
    {
        try { Directory.Delete(_tempDir, recursive: true); } catch { }
    }

    private string CreateFile(string name, int sizeBytes)
    {
        string path = Path.Combine(_tempDir, name);
        File.WriteAllBytes(path, new byte[sizeBytes]);
        return path;
    }

    /// <summary>
    /// UbisoftScannerService depends on this: Ubisoft publishes no display name, so the install
    /// folder is the only title there is, and the scanner asks for preferExe: false to get it.
    /// Taking the default instead returned the exe stem, which turned "Tom Clancy's Rainbow Six
    /// Extraction" into "R 6 Extraction Plus" in Steph's 1.4.1-beta.1 log.
    /// </summary>
    [Fact]
    public void ScanFolder_PreferExeFalse_NamesTheGameAfterTheFolder()
    {
        string gameDir = Path.Combine(_tempDir, "Tom Clancy's Rainbow Six Extraction");
        Directory.CreateDirectory(gameDir);
        File.WriteAllBytes(Path.Combine(gameDir, "R6-Extraction_Plus.exe"), new byte[400 * 1024]);

        var byFolder = new FolderScannerService().ScanFolder(gameDir, preferExe: false);
        Assert.Equal("Tom Clancy's Rainbow Six Extraction", Assert.Single(byFolder).Name);

        // The default still derives the name from the executable, which other callers rely on.
        var byExe = new FolderScannerService().ScanFolder(gameDir, preferExe: true);
        Assert.Equal("R6 Extraction Plus", Assert.Single(byExe).Name);
    }

    private string CreateGameFolder(string folderName, string exeName)
    {
        string dir = Path.Combine(_tempDir, folderName);
        Directory.CreateDirectory(dir);
        File.WriteAllBytes(Path.Combine(dir, exeName), new byte[400 * 1024]);
        return dir;
    }

    /// <summary>
    /// A punctuation prefix pins a folder to the top of a sorted listing; it does not make it a
    /// game. Steph's "C:\Games\^Downloads" was walked as one, scoring twenty-odd installer and
    /// utility binaries and offering "Topaz Photo AI Pro 4.1.0 (x64)" for import.
    /// </summary>
    [Fact]
    public void ScanFolderOrLibrary_SortPrefixedDownloadsFolder_IsNotScanned()
    {
        CreateGameFolder("Fatekeeper", "Fatekeeper.exe");
        CreateGameFolder("Ghostrunner", "Ghostrunner.exe");
        CreateGameFolder("^Downloads", "Topaz Photo AI Pro 4.1.0 (x64).exe");

        var result = new FolderScannerService().ScanFolderOrLibrary(_tempDir);

        Assert.True(result.IsMultiGameLibrary);
        Assert.DoesNotContain(result.DiscoveredGames, g => g.Name.Contains("Topaz", StringComparison.OrdinalIgnoreCase));
        Assert.Equal(2, result.DiscoveredGames.Count);
    }

    /// <summary>The prefix alone proves nothing - only the name underneath it decides.</summary>
    [Fact]
    public void ScanFolderOrLibrary_SortPrefixedGameFolder_IsStillScanned()
    {
        CreateGameFolder("^Fatekeeper", "Fatekeeper.exe");
        CreateGameFolder("Ghostrunner", "Ghostrunner.exe");

        var result = new FolderScannerService().ScanFolderOrLibrary(_tempDir);

        Assert.True(result.IsMultiGameLibrary);
        Assert.Equal(2, result.DiscoveredGames.Count);
    }

    /// <summary>
    /// Dylan's C:\Games\Steam is the Steam client, not a game: steam.exe was offered for import
    /// and matched online as "Steam Deck".
    /// </summary>
    [Fact]
    public void ScanKnownLibraryLocation_SteamClientInstall_IsNotScanned()
    {
        CreateGameFolder("Fatekeeper", "Fatekeeper.exe");
        string steam = CreateGameFolder("Steam", "steam.exe");
        Directory.CreateDirectory(Path.Combine(steam, "steamapps"));

        var results = new FolderScannerService().ScanKnownLibraryLocation(_tempDir);

        Assert.Equal("Fatekeeper", Assert.Single(results).Name);
    }

    [Fact]
    public void ScanKnownLibraryLocation_BattleNetClientInstall_IsNotScanned()
    {
        // Battle.net installs under Program Files (x86) beside its games; its own folder is not a game.
        CreateGameFolder("Fatekeeper", "Fatekeeper.exe");
        string client = CreateGameFolder("Battle.net", "Battle.net.exe");
        File.WriteAllBytes(Path.Combine(client, "Battle.net Launcher.exe"), new byte[1024]);

        var results = new FolderScannerService().ScanKnownLibraryLocation(_tempDir);

        Assert.Equal("Fatekeeper", Assert.Single(results).Name);
    }

    [Fact]
    public void RockstarLauncherFolders_AreNotGames()
    {
        // Program Files\Rockstar Games holds the launcher and Social Club beside the games it installs.
        CreateGameFolder("Max Payne 3", "MaxPayne3.exe");
        string launcher = CreateGameFolder("Launcher", "Launcher.exe");
        File.WriteAllBytes(Path.Combine(launcher, "LauncherPatcher.exe"), new byte[1024]);
        CreateGameFolder("Social Club", "SocialClubHelper.exe");

        var known = new FolderScannerService().ScanKnownLibraryLocation(_tempDir);
        Assert.Equal("Max Payne 3", Assert.Single(known).Name);

        var dropped = new FolderScannerService().ScanFolderOrLibrary(launcher);
        Assert.Empty(dropped.SingleGameCandidates);
        Assert.Empty(dropped.DiscoveredGames);
    }

    /// <summary>
    /// The client folder itself dropped on the window (or added as a scan location): the subfolder
    /// filter above doesn't see it, so the single-game fallback used to scan its root and offer
    /// Battle.net.exe / steam.exe as the "game".
    /// </summary>
    [Fact]
    public void ScanFolderOrLibrary_ClientInstallAsRoot_YieldsNoCandidates()
    {
        string client = CreateGameFolder("Battle.net", "Battle.net.exe");
        File.WriteAllBytes(Path.Combine(client, "Battle.net Launcher.exe"), new byte[1024]);
        string steam = CreateGameFolder("Steam", "steam.exe");
        Directory.CreateDirectory(Path.Combine(steam, "steamapps"));

        var scanner = new FolderScannerService();

        Assert.Empty(scanner.ScanFolderOrLibrary(client).SingleGameCandidates);
        Assert.Empty(scanner.ScanFolderOrLibrary(steam).SingleGameCandidates);
    }

    /// <summary>
    /// A folder ignored in Settings (Utilities, Mods) is pruned by every scan route - the library
    /// scan, Add Folder's library detection, and the deep walk - together with everything under it,
    /// and by full path so a sibling that merely starts with the same name is still scanned.
    /// </summary>
    [Fact]
    public void IgnoredFolder_IsSkippedByEveryScanRoute_AndOnlyByFullPath()
    {
        CreateGameFolder("Fatekeeper", "Fatekeeper.exe");
        string tools = CreateGameFolder("Extras", "Extra.exe");
        string nested = Path.Combine(tools, "Nested");
        Directory.CreateDirectory(nested);
        File.WriteAllBytes(Path.Combine(nested, "Profiler.exe"), new byte[400 * 1024]);
        CreateGameFolder("Extrasworth", "Extrasworth.exe");

        var scanner = new FolderScannerService { IgnoredFolderProvider = () => [tools] };
        string underTools = tools + Path.DirectorySeparatorChar;

        var known = scanner.ScanKnownLibraryLocation(_tempDir);
        Assert.Equal(["Extrasworth", "Fatekeeper"], known.Select(c => c.Name).OrderBy(n => n).ToArray());

        var library = scanner.ScanFolderOrLibrary(_tempDir);
        Assert.True(library.IsMultiGameLibrary);
        Assert.DoesNotContain(library.DiscoveredGames, c => c.ExePath.StartsWith(underTools, StringComparison.OrdinalIgnoreCase));

        // The deep walk inside one game folder: an ignored subfolder is never entered.
        string game = CreateGameFolder("Ghostrunner", "Ghostrunner.exe");
        // An Unreal layout, because the scorer only keeps a subfolder exe it recognises as a game binary.
        string binaries = Path.Combine(game, "Binaries");
        string win64 = Path.Combine(binaries, "Win64");
        Directory.CreateDirectory(win64);
        File.WriteAllBytes(Path.Combine(win64, "Ghostrunner-Win64-Shipping.exe"), new byte[400 * 1024]);
        Assert.Contains(new FolderScannerService().ScanFolder(game), c => c.ExePath.EndsWith("Shipping.exe"));

        var walker = new FolderScannerService { IgnoredFolderProvider = () => [binaries] };
        Assert.DoesNotContain(walker.ScanFolder(game), c => c.ExePath.EndsWith("Shipping.exe"));
    }

    [Fact]
    public void IsDisqualified_TinyStub_IsDisqualified()
    {
        // Stubs under 60KB are almost never real games.
        string path = CreateFile("game.exe", 10 * 1024);
        Assert.True(FolderScannerService.IsDisqualified(path, "MyGame"));
    }

    [Fact]
    public void IsDisqualified_MissingFile_IsDisqualified()
    {
        string path = Path.Combine(_tempDir, "does_not_exist.exe");
        Assert.True(FolderScannerService.IsDisqualified(path, "MyGame"));
    }

    [Fact]
    public void IsDisqualified_UninstallerName_IsDisqualified()
    {
        string path = CreateFile("unins000.exe", 200 * 1024);
        Assert.True(FolderScannerService.IsDisqualified(path, "MyGame"));
    }

    [Fact]
    public void IsDisqualified_VcRedistName_IsDisqualified()
    {
        string path = CreateFile("vcredist_x64.exe", 200 * 1024);
        Assert.True(FolderScannerService.IsDisqualified(path, "MyGame"));
    }

    [Fact]
    public void IsDisqualified_PlausibleGameExecutable_IsNotDisqualified()
    {
        string path = CreateFile("MyGame.exe", 200 * 1024);
        Assert.False(FolderScannerService.IsDisqualified(path, "MyGame"));
    }

    [Fact]
    public void IsDisqualified_NameMatchesRootFolder_IsNotDisqualifiedEvenIfPatternMatches()
    {
        // "Crash Bandicoot" folder + "crash.exe" should NOT be disqualified, since the root
        // folder name itself legitimately contains the flagged word.
        string path = CreateFile("crash.exe", 200 * 1024);
        Assert.False(FolderScannerService.IsDisqualified(path, "Crash Bandicoot"));
    }

    private string CreateDir(params string[] segments)
    {
        string path = Path.Combine(new[] { _tempDir }.Concat(segments).ToArray());
        Directory.CreateDirectory(path);
        return path;
    }

    [Fact]
    public void ExpandLibraryContainers_DescendsThroughSteamappsAndCommon()
    {
        // D:\SteamLibrary\steamapps\common\<games> - dropping the library root must reach the
        // game folders, not collapse the whole steamapps tree into one best-scoring exe.
        string steamapps = CreateDir("steamapps");
        string gameA = CreateDir("steamapps", "common", "Game A");
        string gameB = CreateDir("steamapps", "common", "Game B");
        CreateDir("steamapps", "shadercache");

        var expanded = FolderScannerService.ExpandLibraryContainers([steamapps]);

        Assert.Contains(gameA, expanded);
        Assert.Contains(gameB, expanded);
        Assert.DoesNotContain(steamapps, expanded);
        Assert.DoesNotContain(Path.Combine(steamapps, "common"), expanded);
    }

    [Fact]
    public void ExpandLibraryContainers_LeavesOrdinaryGameFoldersAlone()
    {
        string game = CreateDir("Cyberpunk 2077");
        CreateDir("Cyberpunk 2077", "bin");

        var expanded = FolderScannerService.ExpandLibraryContainers([game]);

        Assert.Equal([game], expanded);
    }

    [Fact]
    public void ExpandLibraryContainers_OpensALibraryFolderNestedInAStoreFolder()
    {
        // D:\Games\SomeStore\Games\<games>: each game is its own folder, not the store's whole tree as one.
        string store = CreateDir("SomeStore");
        CreateDir("SomeStore", "Downloads");
        string gameA = CreateDir("SomeStore", "Games", "Game A");
        string gameB = CreateDir("SomeStore", "Games", "Game B");

        var expanded = FolderScannerService.ExpandLibraryContainers([store]);

        Assert.Equal(new[] { gameA, gameB }, expanded.OrderBy(d => d, StringComparer.Ordinal));
    }

    [Fact]
    public void ExpandLibraryContainers_LeavesAGameWithItsOwnExeAlone()
    {
        // A game's own folder has its exe at the top; a "Games" folder inside it is the game's data.
        string game = CreateDir("Some Game");
        CreateDir("Some Game", "Games", "Level1");
        File.WriteAllBytes(Path.Combine(game, "SomeGame.exe"), new byte[100 * 1024]);

        var expanded = FolderScannerService.ExpandLibraryContainers([game]);

        Assert.Equal([game], expanded);
    }

    [Fact]
    public void ExpandLibraryContainers_LeavesAGamesContentFolderAlone()
    {
        string game = CreateDir("Xbox Game");
        CreateDir("Xbox Game", "Content", "Binaries");

        var expanded = FolderScannerService.ExpandLibraryContainers([game]);

        Assert.Equal([game], expanded);
    }

    [Fact]
    public void ExpandLibraryContainers_KeepsAnEmptyContainer()
    {
        string empty = CreateDir("Games");

        var expanded = FolderScannerService.ExpandLibraryContainers([empty]);

        Assert.Equal([empty], expanded);
    }
}
