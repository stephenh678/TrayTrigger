using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using Microsoft.Win32;

namespace TrayTrigger.Services;

public record DiscoveredEaGame(
    string ContentId,
    string Name,
    string InstallDir,
    string? ExePath,
    string? IconPath,
    bool IsAlreadyImported
);

/// <summary>
/// Discovers installed EA games. Thinner and less reliable than <see cref="GogScannerService"/>
/// or <see cref="SteamScannerService"/>: EA's registry footprint (HKLM\SOFTWARE\WOW6432Node\Origin
/// Games\&lt;contentId&gt;) only gives a content ID and display name, not an install path - the
/// actual exe lives inside that install's own "__Installer\installerdata.xml" manifest file, whose
/// &lt;launcher&gt;&lt;filePath&gt; is itself expressed as a per-game, per-publisher registry
/// indirection (e.g. "[HKEY_LOCAL_MACHINE\SOFTWARE\Respawn\Jedi Fallen Order\Install Dir]..."),
/// not a consistent EA-wide key. Rather than resolve that indirection, this looks for the manifest
/// in the places a game can be - the default EA/Origin install roots, and the install folder each
/// game's own entry in Windows' list of installed apps names, which is what finds one on another
/// drive - matches its content ID to the registry list, and reads the launcher path relative to
/// wherever that manifest was found.
/// </summary>
public partial class EaScannerService
{
    private const string OriginGamesKeyPath = @"SOFTWARE\Origin Games";

    // Under the real Program Files folders, wherever they are: the system drive is not always C:.
    private static readonly string[] DefaultInstallRoots = BuildDefaultInstallRoots();

    private static string[] BuildDefaultInstallRoots()
    {
        var roots = new List<string>();
        foreach (var folder in new[] { Environment.SpecialFolder.ProgramFiles, Environment.SpecialFolder.ProgramFilesX86 })
        {
            string baseDir = Environment.GetFolderPath(folder);
            if (baseDir.Length == 0) continue;
            roots.Add(Path.Combine(baseDir, "EA Games"));
            roots.Add(Path.Combine(baseDir, "Origin Games"));
        }
        return roots.Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
    }

    private const string UninstallKeyPath = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall";

    private readonly Func<List<(string ContentId, string Name)>> _readRegistered;
    private readonly Func<IEnumerable<string>> _gameFolders;

    public EaScannerService() : this(ReadRegisteredGames, () => FoldersInDefaultRoots().Concat(ReadUninstallFolders())) { }

    internal EaScannerService(Func<List<(string ContentId, string Name)>> readRegistered, Func<IEnumerable<string>> gameFolders) =>
        (_readRegistered, _gameFolders) = (readRegistered, gameFolders);

    // Content IDs aren't always numeric - EA/Origin has historically used prefixed forms too
    // (e.g. "OFB-EAST:54866"), so this captures anything up to the closing tag rather than \d+.
    [GeneratedRegex(@"<contentID>\s*(.+?)\s*</contentID>", RegexOptions.IgnoreCase | RegexOptions.Singleline)]
    private static partial Regex ContentIdRegex();

    [GeneratedRegex(@"<filePath>\s*(.+?)\s*</filePath>", RegexOptions.IgnoreCase | RegexOptions.Singleline)]
    private static partial Regex FilePathRegex();

    /// <summary>True if EA App's "origin2://" launch protocol is registered and its handler exe
    /// still exists - callers should fall back to launching the game's own exe directly otherwise.</summary>
    public bool IsEaAppInstalled() => UrlProtocolHelper.IsHandlerInstalled("origin2", nameof(EaScannerService));

    public List<DiscoveredEaGame> ScanInstalledGames(IEnumerable<string> existingContentIds)
    {
        var existingSet = new HashSet<string>(existingContentIds, StringComparer.OrdinalIgnoreCase);
        var results = new List<DiscoveredEaGame>();

        var registered = _readRegistered();
        if (registered.Count == 0)
        {
            return results;
        }

        // Index every installerdata.xml by its own content ID, once, rather than looking again per registered game.
        var manifestsByContentId = IndexInstallerManifests(_gameFolders());

        foreach (var (contentId, name) in registered)
        {
            if (!manifestsByContentId.TryGetValue(contentId, out var manifests))
            {
                LoggingService.Verbose("EaScanner", $"Skipped '{name}' [{contentId}]: the EA app lists it, but no installerdata.xml for it is in a default install folder or where Windows says it is installed (uninstalled, moved by hand, or bought on Steam or Epic?).");
                continue;
            }

            // An earlier install can leave a manifest behind without the game: the first one that has it counts.
            var game = manifests.Select(m => ParseManifest(contentId, name, m, existingSet)).FirstOrDefault(g => g != null);
            if (game != null)
            {
                results.Add(game);
            }
        }

        return results.OrderBy(g => g.Name).ToList();
    }

    private static List<(string ContentId, string Name)> ReadRegisteredGames()
    {
        var results = new List<(string, string)>();
        try
        {
            using var baseKey = RegistryHelper.OpenLocalMachine32();
            using var gamesKey = baseKey.OpenSubKey(OriginGamesKeyPath);
            if (gamesKey == null) return results;

            foreach (var contentId in gamesKey.GetSubKeyNames())
            {
                using var gameKey = gamesKey.OpenSubKey(contentId);
                if (gameKey?.GetValue("DisplayName") is string name && !string.IsNullOrWhiteSpace(name))
                {
                    results.Add((contentId, name));
                }
            }
        }
        catch (Exception ex)
        {
            LoggingService.Warn("EaScanner", $"Error reading installed EA games from the registry: {ex.Message}");
        }
        return results;
    }

    private static IEnumerable<string> FoldersInDefaultRoots()
    {
        foreach (var root in DefaultInstallRoots)
        {
            if (!Directory.Exists(root))
            {
                LoggingService.Verbose("EaScanner", $"No '{root}': nothing installed under this default folder.");
                continue;
            }

            string[] gameFolders;
            try
            {
                gameFolders = Directory.GetDirectories(root);
            }
            catch (Exception ex)
            {
                LoggingService.Warn("EaScanner", $"Error enumerating '{root}': {ex.Message}");
                continue;
            }

            foreach (var folder in gameFolders) yield return folder;
        }
    }

    /// <summary>
    /// The install folders of the games EA's installer put in Windows' list of installed apps, whichever drive they are on.
    /// </summary>
    private static List<string> ReadUninstallFolders()
    {
        var folders = new List<string>();
        foreach (var view in new[] { RegistryView.Registry64, RegistryView.Registry32 })
        {
            try
            {
                using var baseKey = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, view);
                using var uninstall = baseKey.OpenSubKey(UninstallKeyPath);
                if (uninstall == null) continue;
                foreach (string name in uninstall.GetSubKeyNames())
                {
                    using var key = RegistryHelper.OpenEntry(uninstall, name);
                    if (key?.GetValue("InstallLocation") is string folder && folder.Trim().Length > 0
                        && IsEaGameEntry(key.GetValue("UninstallString") as string, key.GetValue("Publisher") as string))
                        folders.Add(folder.Trim().Trim('"'));
                }
            }
            catch (Exception ex)
            {
                LoggingService.Verbose("EaScanner", $"Could not read the installed apps list ({view}): {ex.Message}");
            }
        }
        return folders;
    }

    /// <summary>EA's games are uninstalled by its own installer ("...\EAInstaller\Jedi Fallen Order\Cleanup.exe"), whoever published them.</summary>
    internal static bool IsEaGameEntry(string? uninstallString, string? publisher) =>
        uninstallString?.Contains(@"\EAInstaller\", StringComparison.OrdinalIgnoreCase) == true
        || publisher?.Contains("Electronic Arts", StringComparison.OrdinalIgnoreCase) == true;

    /// <summary>
    /// The store an EA game was bought on, when that isn't EA's own. Steam and Epic run EA's installer too, which lists their copy
    /// as an EA game; that store's integration finds it, and starts it the way it was bought.
    /// </summary>
    private static string? OtherStoreOf(string folder) =>
        folder.Replace('/', '\\').Contains(@"\steamapps\common\", StringComparison.OrdinalIgnoreCase) ? "Steam"
        : Directory.Exists(Path.Combine(folder, ".egstore")) ? "Epic"
        : null;

    private static Dictionary<string, List<string>> IndexInstallerManifests(IEnumerable<string> gameFolders)
    {
        var index = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
        // A game in a default folder is in Windows' list as well, there with a backslash at its end.
        foreach (var folder in gameFolders.Select(Path.TrimEndingDirectorySeparator).Distinct(StringComparer.OrdinalIgnoreCase))
        {
            string manifestPath = folder;
            try
            {
                manifestPath = Path.Combine(folder, "__Installer", "installerdata.xml");
                if (!File.Exists(manifestPath)) continue;
                if (OtherStoreOf(folder) is { } store)
                {
                    LoggingService.Verbose("EaScanner", $"Left '{folder}' to {store}: the game was bought there, not from EA.");
                    continue;
                }
                var match = ContentIdRegex().Match(File.ReadAllText(manifestPath));
                if (!match.Success) continue;
                if (!index.TryGetValue(match.Groups[1].Value, out var manifests)) index[match.Groups[1].Value] = manifests = [];
                manifests.Add(manifestPath);
            }
            catch (Exception ex)
            {
                LoggingService.Warn("EaScanner", $"Error reading '{manifestPath}': {ex.Message}");
            }
        }
        return index;
    }

    private static DiscoveredEaGame? ParseManifest(string contentId, string name, string manifestPath, HashSet<string> existingSet)
    {
        try
        {
            // The manifest's own folder (two levels up from __Installer\installerdata.xml) is the
            // real install directory - simpler and more reliable than resolving the registry
            // indirection its <filePath> is expressed against (see class doc comment).
            string? installerDir = Path.GetDirectoryName(manifestPath);
            string? installDir = installerDir != null ? Path.GetDirectoryName(installerDir) : null;
            if (string.IsNullOrEmpty(installDir)) return null;

            string xml = File.ReadAllText(manifestPath);
            // A manifest can list more than one <filePath> (per-locale/per-build launcher
            // blocks) - try every match in document order rather than only the first, since
            // an earlier entry may point at a build/locale this install doesn't actually have.
            string? exePath = null;
            foreach (Match filePathMatch in FilePathRegex().Matches(xml))
            {
                string rawFilePath = filePathMatch.Groups[1].Value;
                // Strip a leading "[HKEY_LOCAL_MACHINE\...]" registry-indirection prefix if
                // present - the remainder is relative to installDir, which we already have.
                int bracketEnd = rawFilePath.IndexOf(']');
                string relativePath = bracketEnd >= 0 ? rawFilePath[(bracketEnd + 1)..] : rawFilePath;
                string candidateExe = Path.Combine(installDir, relativePath);
                // Same containment rule as EpicScannerService: a rooted or "..\" filePath must
                // not be allowed to point outside the install it belongs to.
                if (File.Exists(candidateExe) && PlatformLookupService.IsPathUnderDirectory(candidateExe, installDir))
                {
                    exePath = candidateExe;
                    break;
                }
            }

            if (exePath == null)
            {
                LoggingService.Verbose("EaScanner", $"Skipped '{name}' [{contentId}]: none of the executables '{manifestPath}' names is on disk under '{installDir}'.");
                return null;
            }

            return new DiscoveredEaGame(
                ContentId: contentId,
                Name: name,
                InstallDir: installDir,
                ExePath: exePath,
                IconPath: exePath,
                IsAlreadyImported: existingSet.Contains(contentId)
            );
        }
        catch (Exception ex)
        {
            LoggingService.Warn("EaScanner", $"Error parsing EA manifest '{manifestPath}': {ex.Message}");
            return null;
        }
    }
}
