using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using Microsoft.Win32;

namespace TrayTrigger.Services;

public record DiscoveredSteamGame(
    string AppId,
    string Name,
    string InstallDir,
    string? ExePath,
    string? IconPath,
    bool IsAlreadyImported,
    // Set by Scan for Games when another store's copy of the game (or a Local one) is in the library under the same
    // App ID: "GOG", "itch.io", "Local". The scan list says so beside this Steam copy.
    string? AlsoInLibraryAs = null
);

public partial class SteamScannerService
{
    [GeneratedRegex(@"^\s*""([^""]+)""\s*""([^""]*)""")]
    private static partial Regex VdfKeyValueRegex();

    public string? GetSteamInstallPath()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(@"Software\Valve\Steam");
            if (key?.GetValue("SteamPath") is string steamPath && Directory.Exists(steamPath))
            {
                return steamPath.Replace('/', '\\');
            }

            using var hklmKey = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\WOW6432Node\Valve\Steam") ??
                                Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Valve\Steam");
            if (hklmKey?.GetValue("InstallPath") is string hklmPath && Directory.Exists(hklmPath))
            {
                return hklmPath.Replace('/', '\\');
            }
        }
        catch (Exception ex)
        {
            LoggingService.Warn("SteamScanner", $"Error detecting Steam path: {ex.Message}");
        }

        // Common default path
        string defaultPath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), "Steam");
        return Directory.Exists(defaultPath) ? defaultPath : null;
    }

    /// <param name="includeMissing">Also list a library whose folder isn't there now (a drive unplugged or asleep), so the
    /// install check can tell it apart from a game that was uninstalled. Scanning leaves them out.</param>
    public List<string> GetLibraryFolders(string steamPath, bool includeMissing = false)
    {
        var folders = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            steamPath
        };

        string vdfPath = Path.Combine(steamPath, "steamapps", "libraryfolders.vdf");
        if (!File.Exists(vdfPath))
        {
            return folders.ToList();
        }

        try
        {
            var lines = File.ReadAllLines(vdfPath);
            foreach (var line in lines)
            {
                var match = VdfKeyValueRegex().Match(line);
                if (match.Success)
                {
                    string key = match.Groups[1].Value;
                    string val = match.Groups[2].Value.Replace(@"\\", @"\");

                    if (key.Equals("path", StringComparison.OrdinalIgnoreCase) && (includeMissing || Directory.Exists(val)))
                    {
                        // Steam writes its own registry path in lowercase; the vdf has the real casing,
                        // so it replaces the registry spelling of the same folder rather than being dropped.
                        if (string.Equals(val.TrimEnd('\\'), steamPath.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase))
                            folders.Remove(steamPath);
                        folders.Add(val);
                    }
                }
            }
        }
        catch (Exception ex)
        {
            LoggingService.Warn("SteamScanner", $"Error parsing libraryfolders.vdf: {ex.Message}");
        }

        return folders.ToList();
    }

    public List<DiscoveredSteamGame> ScanInstalledGames(IEnumerable<string> existingAppIds)
    {
        string? steamPath = GetSteamInstallPath();
        if (string.IsNullOrEmpty(steamPath))
        {
            return new List<DiscoveredSteamGame>();
        }

        return ScanInstalledGames(GetLibraryFolders(steamPath), steamPath, existingAppIds);
    }

    /// <summary>
    /// Same manifest scan as <see cref="ScanInstalledGames(IEnumerable{string})"/>, but scoped to
    /// an explicit set of library folders - used by "Scan for Games" so a Steam library the user
    /// disabled in their scan locations is skipped rather than always scanning every library Steam
    /// itself reports.
    /// </summary>
    public List<DiscoveredSteamGame> ScanInstalledGames(IEnumerable<string> libraryFolders, string steamPath, IEnumerable<string> existingAppIds)
    {
        var existingSet = new HashSet<string>(existingAppIds, StringComparer.OrdinalIgnoreCase);
        var results = new List<DiscoveredSteamGame>();

        foreach (var folder in libraryFolders)
        {
            string steamappsDir = Path.Combine(folder, "steamapps");
            string libraryFolder = folder;
            if (!Directory.Exists(steamappsDir))
            {
                // A library given as its "...\steamapps" folder itself: the manifests are here, and the games are
                // under its "common", so the library is the folder above (as GetInstalledGameEntries reads it).
                steamappsDir = folder;
                libraryFolder = Path.GetDirectoryName(folder.TrimEnd('\\', '/')) ?? folder;
            }

            if (!Directory.Exists(steamappsDir))
            {
                LoggingService.Verbose("SteamScanner", $"Skipped library '{folder}': the folder does not exist (a drive not attached?).");
                continue;
            }

            try
            {
                var manifestFiles = Directory.GetFiles(steamappsDir, "appmanifest_*.acf");
                LoggingService.Verbose("SteamScanner", $"'{steamappsDir}': {manifestFiles.Length} app manifest(s).");
                foreach (var manifest in manifestFiles)
                {
                    var game = ParseManifest(manifest, libraryFolder, steamPath, existingSet);
                    if (game != null)
                    {
                        results.Add(game);
                    }
                }
            }
            catch (Exception ex)
            {
                LoggingService.Warn("SteamScanner", $"Error scanning folder '{folder}': {ex.Message}");
            }
        }

        return results.OrderBy(g => g.Name).ToList();
    }

    /// <summary>One installed Steam game's location, read from just its manifest header - the
    /// cheap half of discovery, for containment matching without the per-game exe/icon walk.</summary>
    public readonly record struct SteamInstallEntry(string ManifestPath, string LibraryFolder, string SteamPath, string CommonDir);

    /// <summary>
    /// Every installed game's install directory across all Steam libraries, from manifest
    /// headers only. <see cref="PlatformLookupService"/> caches this once per import operation
    /// so a batch of N candidates costs one manifest pass, not N.
    /// </summary>
    public List<SteamInstallEntry> GetInstalledGameEntries()
    {
        var entries = new List<SteamInstallEntry>();
        string? steamPath = GetSteamInstallPath();
        if (string.IsNullOrEmpty(steamPath)) return entries;

        foreach (var folder in GetLibraryFolders(steamPath))
        {
            // Same tolerance as ScanInstalledGames: a library configured as "...\steamapps"
            // itself, rather than its parent, is still a library.
            string steamappsDir = Path.Combine(folder, "steamapps");
            string libraryFolder = folder;
            if (!Directory.Exists(steamappsDir))
            {
                if (!Directory.Exists(Path.Combine(folder, "common"))) continue;
                steamappsDir = folder;
                libraryFolder = Path.GetDirectoryName(folder.TrimEnd('\\', '/')) ?? folder;
            }

            string[] manifestFiles;
            try
            {
                manifestFiles = Directory.GetFiles(steamappsDir, "appmanifest_*.acf");
            }
            catch (Exception ex)
            {
                LoggingService.Warn("SteamScanner", $"Error enumerating '{steamappsDir}': {ex.Message}");
                continue;
            }

            foreach (var manifest in manifestFiles)
            {
                var header = ReadManifestHeader(manifest);
                if (header == null || string.IsNullOrWhiteSpace(header.Value.InstallDir)) continue;

                string commonDir = Path.Combine(steamappsDir, "common", header.Value.InstallDir);
                entries.Add(new SteamInstallEntry(manifest, libraryFolder, steamPath, commonDir));
            }
        }
        return entries;
    }

    /// <summary>
    /// Every installed game's AppId, or null when any library folder could not be read - a library
    /// on a drive that is asleep is not an uninstall, and the install check needs the two apart
    /// rather than quietly returning a short list.
    ///
    /// <para>The manifest alone is the answer, without confirming the install folder: that matches
    /// what launching does, which hands the AppId to Steam and lets Steam repair or re-download
    /// whatever is missing underneath.</para>
    /// </summary>
    public HashSet<string>? TryListInstalledAppIds()
    {
        string? steamPath = GetSteamInstallPath();
        if (steamPath == null)
        {
            LoggingService.Verbose("SteamScanner", "Steam is not installed on this PC, so nothing can be said about which Steam games are installed.");
            return null;
        }

        var appIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        bool everyLibraryRead = true;
        int librariesRead = 0;

        foreach (var folder in GetLibraryFolders(steamPath, includeMissing: true))
        {
            string? steamappsDir = ResolveSteamappsDir(folder);
            if (steamappsDir == null)
            {
                everyLibraryRead = false;
                LoggingService.Verbose("SteamScanner", $"Library '{folder}' is not there (a drive not attached?); its games cannot be told apart from uninstalled ones.");
                continue;
            }

            try
            {
                foreach (var manifest in Directory.GetFiles(steamappsDir, "appmanifest_*.acf"))
                {
                    string appId = Path.GetFileNameWithoutExtension(manifest)[ManifestPrefix.Length..];
                    if (appId.Length > 0) appIds.Add(appId);
                }
                librariesRead++;
            }
            catch (Exception ex)
            {
                everyLibraryRead = false;
                LoggingService.Warn("SteamScanner", $"Could not list app manifests in '{steamappsDir}': {ex.Message}");
            }
        }

        if (!everyLibraryRead)
        {
            LoggingService.Verbose("SteamScanner", "At least one library folder could not be read, so no Steam entry is judged installed or not.");
            return null;
        }

        LoggingService.Verbose("SteamScanner", $"{appIds.Count} game(s) installed across {librariesRead} library folder(s).");
        return appIds;
    }

    private const string ManifestPrefix = "appmanifest_";

    /// <summary>
    /// A library root's steamapps folder, tolerating a library configured as "...\steamapps"
    /// itself rather than its parent. Null when neither is there.
    /// </summary>
    private static string? ResolveSteamappsDir(string libraryFolder)
    {
        string steamappsDir = Path.Combine(libraryFolder, "steamapps");
        if (Directory.Exists(steamappsDir)) return steamappsDir;
        return Directory.Exists(Path.Combine(libraryFolder, "common")) ? libraryFolder : null;
    }

    /// <summary>
    /// The install folder (steamapps\common\&lt;installdir&gt;) of one AppId across every library,
    /// or null if it isn't installed. Manifest-header read only; used by the launcher to find a
    /// Steam game's real process (window focus, priority, force-close) since a steam:// dispatch
    /// gives no process handle.
    /// </summary>
    public string? FindInstallDirForAppId(string appId)
    {
        if (!UrlProtocolHelper.IsValidSteamAppId(appId)) return null;
        string manifestName = $"appmanifest_{appId}.acf";
        foreach (var entry in GetInstalledGameEntries())
        {
            if (string.Equals(Path.GetFileName(entry.ManifestPath), manifestName, StringComparison.OrdinalIgnoreCase)
                && Directory.Exists(entry.CommonDir))
            {
                return entry.CommonDir;
            }
        }
        return null;
    }

    /// <summary>The full discovery record (exe, icon, name) for one <see cref="SteamInstallEntry"/>,
    /// or null for a non-game manifest (redistributables, Proton) or an unreadable one.</summary>
    public DiscoveredSteamGame? ResolveInstalledGame(SteamInstallEntry entry)
        => ParseManifest(entry.ManifestPath, entry.LibraryFolder, entry.SteamPath, new HashSet<string>(StringComparer.OrdinalIgnoreCase));

    /// <summary>The appid/name/installdir triple from an appmanifest_*.acf, or null if the file
    /// can't be read or lacks an appid/name. Cheap: no filesystem walk beyond the file itself.</summary>
    private static (string AppId, string Name, string? InstallDir)? ReadManifestHeader(string manifestPath)
    {
        try
        {
            string? appId = null;
            string? name = null;
            string? installdir = null;

            foreach (var line in File.ReadLines(manifestPath))
            {
                var match = VdfKeyValueRegex().Match(line);
                if (match.Success)
                {
                    string key = match.Groups[1].Value.ToLowerInvariant();
                    string val = match.Groups[2].Value;

                    if (key == "appid") appId = val;
                    else if (key == "name") name = val;
                    else if (key == "installdir") installdir = val;
                }
            }

            if (string.IsNullOrWhiteSpace(appId) || string.IsNullOrWhiteSpace(name))
                return null;

            return (appId, name, installdir);
        }
        catch (Exception ex)
        {
            LoggingService.Warn("SteamScanner", $"Error reading manifest header '{manifestPath}': {ex.Message}");
            return null;
        }
    }

    private DiscoveredSteamGame? ParseManifest(string manifestPath, string libraryFolder, string steamPath, HashSet<string> existingSet)
    {
        try
        {
            var header = ReadManifestHeader(manifestPath);
            if (header == null)
            {
                // Said out loud: a game missing from a scan is otherwise indistinguishable from
                // one Steam has no manifest for.
                LoggingService.Verbose("SteamScanner", $"Skipped '{manifestPath}': it has no appid or no name.");
                return null;
            }
            var (appId, name, installdir) = header.Value;

            // Filter out common Steam redistributables / tool runtimes
            if (name.StartsWith("Steamworks Common", StringComparison.OrdinalIgnoreCase) ||
                name.StartsWith("Proton ", StringComparison.OrdinalIgnoreCase) ||
                name.StartsWith("Steam Linux Runtime", StringComparison.OrdinalIgnoreCase))
            {
                LoggingService.Verbose("SteamScanner", $"Skipped '{name}' [{appId}]: a Steam runtime, not a game.");
                return null;
            }

            string commonDir = Path.Combine(libraryFolder, "steamapps", "common", installdir ?? "");
            string? bestExe = null;
            string? bestIcon = null;

            // Search for game exe
            if (Directory.Exists(commonDir))
            {
                var enumOptions = new EnumerationOptions
                {
                    RecurseSubdirectories = true,
                    MaxRecursionDepth = 4,
                    IgnoreInaccessible = true,
                    ReturnSpecialDirectories = false
                };

                var exes = Directory.EnumerateFiles(commonDir, "*.exe", enumOptions)
                    .Where(f => !Path.GetFileName(f).StartsWith("unins", StringComparison.OrdinalIgnoreCase) &&
                                !Path.GetFileName(f).StartsWith("crash", StringComparison.OrdinalIgnoreCase) &&
                                !Path.GetFileName(f).StartsWith("unitycrash", StringComparison.OrdinalIgnoreCase) &&
                                !Path.GetFileName(f).Contains("redist", StringComparison.OrdinalIgnoreCase) &&
                                !Path.GetFileName(f).Contains("benchmark", StringComparison.OrdinalIgnoreCase) &&
                                !Path.GetFileName(f).Contains("directx", StringComparison.OrdinalIgnoreCase))
                    .OrderByDescending(f => { try { return new FileInfo(f).Length; } catch { /* an unreadable file sorts as the smallest */ return 0L; } })
                    .ToList();

                bestExe = exes.FirstOrDefault();
            }

            // 1. Priority: Pull Steam's own cached icon / artwork for this appId
            // Check steam client games icon cache. Most files there are named by a 40-hex hash, so
            // only an exact <appid>.ico counts: a "*<appid>*" glob matched any hash that happened
            // to contain those digits and gave the game someone else's icon.
            string steamGamesIcon = Path.Combine(steamPath, "steam", "games", $"{appId}.ico");
            if (File.Exists(steamGamesIcon))
            {
                bestIcon = steamGamesIcon;
            }

            // Check steam appcache library cache (e.g. appcache\librarycache\<appid>_icon.jpg, etc.)
            if (string.IsNullOrEmpty(bestIcon) || !File.Exists(bestIcon))
            {
                string libraryCacheDir = Path.Combine(steamPath, "appcache", "librarycache");
                if (Directory.Exists(libraryCacheDir))
                {
                    // Anchored at the start: "*730*icon*" also matched 1730_icon.jpg. The plain
                    // <appid>_icon file, when there is one, sorts ahead of other icon variants.
                    var cacheFiles = Directory.GetFiles(libraryCacheDir, $"{appId}_*icon*.*")
                        .OrderBy(f => Path.GetFileNameWithoutExtension(f).Equals($"{appId}_icon", StringComparison.OrdinalIgnoreCase) ? 0 : 1)
                        .Concat(Directory.GetFiles(libraryCacheDir, $"{appId}_header.*"))
                        .ToList();

                    if (cacheFiles.Count > 0)
                    {
                        bestIcon = cacheFiles[0];
                    }
                    else
                    {
                        // Check subfolder format
                        string appSubdir = Path.Combine(libraryCacheDir, appId);
                        if (Directory.Exists(appSubdir))
                        {
                            // Only accept files that look like an icon/logo asset; do not fall back
                            // to "any file in this folder", which can pick a multi-megabyte hero
                            // image (e.g. library_hero.jpg) as the tray icon. See M-23.
                            var subIcons = Directory.GetFiles(appSubdir, "*icon*.*")
                                .Concat(Directory.GetFiles(appSubdir, "*logo*.*"))
                                .Concat(Directory.GetFiles(appSubdir, "*.ico"))
                                .ToList();
                            if (subIcons.Count > 0)
                            {
                                bestIcon = subIcons[0];
                            }
                        }
                    }
                }
            }

            // 2. Fallback: Only use exe if no Steam artwork was found
            if ((string.IsNullOrEmpty(bestIcon) || !File.Exists(bestIcon)) && !string.IsNullOrEmpty(bestExe))
            {
                bestIcon = bestExe;
            }

            return new DiscoveredSteamGame(
                AppId: appId,
                Name: name,
                InstallDir: commonDir,
                ExePath: bestExe,
                IconPath: bestIcon,
                IsAlreadyImported: existingSet.Contains(appId)
            );
        }
        catch (Exception ex)
        {
            LoggingService.Warn("SteamScanner", $"Error parsing manifest '{manifestPath}': {ex.Message}");
            return null;
        }
    }

    public static void OpenStorePage(string appId)
    {
        if (!UrlProtocolHelper.IsValidSteamAppId(appId)) { LoggingService.Warn("SteamScanner", $"Not opening a store page: '{appId}' is not a Steam App ID."); return; }
        if (ShellOpen.Open($"https://store.steampowered.com/app/{appId}", "SteamScanner", "the Steam store page"))
            LoggingService.Verbose("SteamScanner", $"Opened store page for App ID {appId}.");
    }

    public static void OpenInSteamLibrary(string appId)
    {
        if (!UrlProtocolHelper.IsValidSteamAppId(appId)) { LoggingService.Warn("SteamScanner", $"Not opening Steam: '{appId}' is not a Steam App ID."); return; }
        if (ShellOpen.Open($"steam://nav/games/details/{appId}", "SteamScanner", "the game in Steam"))
            LoggingService.Verbose("SteamScanner", $"Opened Steam library page for App ID {appId}.");
    }

    public static void VerifyGameFiles(string appId)
    {
        if (!UrlProtocolHelper.IsValidSteamAppId(appId)) { LoggingService.Warn("SteamScanner", $"Not verifying files: '{appId}' is not a Steam App ID."); return; }
        if (ShellOpen.Open($"steam://validate/{appId}", "SteamScanner", "Steam's file check"))
            LoggingService.Info("SteamScanner", $"Requested file verification via Steam for App ID {appId}.");
    }
}
