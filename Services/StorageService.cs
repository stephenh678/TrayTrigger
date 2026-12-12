using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Threading;
using TrayTrigger.Models;

namespace TrayTrigger.Services;

public class StorageService : IProfileSnapshotStore
{
    // Every save/load logs who triggered it via [CallerMemberName]/[CallerFilePath] - with ~30
    // call sites across the app (many of them generic AutoSaveSettings()/SaveLibrary() wrappers),
    // a bare "Saved settings" line gave no way to tell which of them fired without instrumenting
    // every call site by hand.
    // [CallerMemberName] resolves at compile time to the member that *lexically contains* the
    // call - which for a lambda is wherever it was created, not whatever later invoked it. A
    // callback registered in a constructor therefore reported "..ctor" minutes into the session,
    // and the ProcessExit handler registered in OnStartup reported "OnStartup" during shutdown.
    // Call sites in that position pass an explicit `source` instead, and it wins.
    private static string CallerTag(string callerFilePath, string callerMember, string? source = null) =>
        source ?? $"{Path.GetFileNameWithoutExtension(callerFilePath)}.{callerMember}";

    private readonly Lock _gamesLock = new();
    private readonly Lock _settingsLock = new();

    private readonly string _baseDirectory;
    private readonly string _localCacheDirectory;
    private readonly string _iconsDirectory;
    private readonly string _coversDirectory;
    private readonly string _gamesFilePath;
    private readonly string _gamesBakFilePath;
    private readonly string _settingsFilePath;
    private readonly string _settingsBakFilePath;
    private readonly string _profileSessionFilePath;
    private readonly string _pendingRemovalFilePath;

    private bool _gamesPrimaryUnreadableThisSession;
    private bool _settingsPrimaryUnreadableThisSession;

    /// <summary>Test hook: how many times the library has actually been written to disk by this
    /// instance. ImportCommitBatchTests counts it to prove a multi-platform import writes once
    /// rather than once per platform.</summary>
    internal int GamesSaveCount { get; private set; }

    /// <summary>Test hook: how many times settings.json has actually been written by this
    /// instance. Counted alongside <see cref="GamesSaveCount"/> to prove the launch path saves the
    /// library without dragging settings along with it.</summary>
    internal int SettingsSaveCount { get; private set; }

    public string? GamesLoadWarning { get; private set; }
    public string? SettingsLoadWarning { get; private set; }

    public StorageService()
        : this(DataFolder(Environment.SpecialFolder.ApplicationData, "roaming"),
               DataFolder(Environment.SpecialFolder.LocalApplicationData, "local"),
               migrateLegacyData: !HasCaptureData)
    {
    }

#if DEBUG
    /// <summary>Debug builds only: TRAYTRIGGER_CAPTURE_DATA=&lt;folder&gt; (with roaming and local inside) runs a screenshot capture on a copy of a library instead of the user's data.</summary>
    private static string? CaptureData => Environment.GetEnvironmentVariable("TRAYTRIGGER_CAPTURE_DATA") is { Length: > 0 } folder && Directory.Exists(folder) ? folder : null;
    private static bool HasCaptureData => CaptureData != null;
    private static string DataFolder(Environment.SpecialFolder folder, string captureSub) =>
        CaptureData is { } capture ? Path.Combine(capture, captureSub) : Path.Combine(Environment.GetFolderPath(folder), "TrayTrigger");
#else
    private static bool HasCaptureData => false;
    private static string DataFolder(Environment.SpecialFolder folder, string captureSub) =>
        Path.Combine(Environment.GetFolderPath(folder), "TrayTrigger");
#endif

    /// <summary>
    /// Test seam: every file this service reads or writes lives under the two given folders, so a
    /// test can point it at a temp directory and never touch the real %AppData% library. The
    /// legacy Documents\TrayTrigger migration is skipped there for the same reason.
    /// </summary>
    internal StorageService(string baseDirectory, string localCacheDirectory, bool migrateLegacyData = false)
    {
        _baseDirectory = baseDirectory;
        _localCacheDirectory = localCacheDirectory;
        _iconsDirectory = Path.Combine(_localCacheDirectory, "Icons");
        _coversDirectory = Path.Combine(_localCacheDirectory, "Covers");

        _gamesFilePath = Path.Combine(_baseDirectory, "games.json");
        _gamesBakFilePath = Path.Combine(_baseDirectory, "games.json.bak");
        _settingsFilePath = Path.Combine(_baseDirectory, "settings.json");
        _settingsBakFilePath = Path.Combine(_baseDirectory, "settings.json.bak");
        _profileSessionFilePath = Path.Combine(_baseDirectory, "profile-session.json");
        _pendingRemovalFilePath = Path.Combine(_baseDirectory, "pending-removal.json");

        EnsureDirectories();
        if (migrateLegacyData) MigrateLegacyData();
    }

    public string BaseDirectory => _baseDirectory;
    public string LocalCacheDirectory => _localCacheDirectory;
    public string IconsDirectory => _iconsDirectory;
    public string CoversDirectory => _coversDirectory;

    public void EnsureDirectories()
    {
        if (!Directory.Exists(_baseDirectory))
        {
            Directory.CreateDirectory(_baseDirectory);
        }

        if (!Directory.Exists(_localCacheDirectory))
        {
            Directory.CreateDirectory(_localCacheDirectory);
        }

        if (!Directory.Exists(_iconsDirectory))
        {
            Directory.CreateDirectory(_iconsDirectory);
        }

        if (!Directory.Exists(_coversDirectory))
        {
            Directory.CreateDirectory(_coversDirectory);
        }
    }

    private void MigrateLegacyData()
    {
        try
        {
            string legacyDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "TrayTrigger");
            if (!Directory.Exists(legacyDir)) return;

            string legacyGames = Path.Combine(legacyDir, "games.json");
            if (File.Exists(legacyGames) && !File.Exists(_gamesFilePath))
            {
                File.Copy(legacyGames, _gamesFilePath, overwrite: true);
                LoggingService.Info("Storage", "Migrated legacy games.json to %AppData%.");
            }

            string legacyGamesBak = Path.Combine(legacyDir, "games.json.bak");
            if (File.Exists(legacyGamesBak) && !File.Exists(_gamesBakFilePath))
            {
                File.Copy(legacyGamesBak, _gamesBakFilePath, overwrite: true);
            }

            string legacySettings = Path.Combine(legacyDir, "settings.json");
            if (File.Exists(legacySettings) && !File.Exists(_settingsFilePath))
            {
                File.Copy(legacySettings, _settingsFilePath, overwrite: true);
                LoggingService.Info("Storage", "Migrated legacy settings.json to %AppData%.");
            }

            string legacySettingsBak = Path.Combine(legacyDir, "settings.json.bak");
            if (File.Exists(legacySettingsBak) && !File.Exists(_settingsBakFilePath))
            {
                File.Copy(legacySettingsBak, _settingsBakFilePath, overwrite: true);
            }

            string legacyIcons = Path.Combine(legacyDir, "Icons");
            if (Directory.Exists(legacyIcons))
            {
                foreach (var file in Directory.GetFiles(legacyIcons))
                {
                    string target = Path.Combine(_iconsDirectory, Path.GetFileName(file));
                    if (!File.Exists(target))
                    {
                        try { File.Copy(file, target, overwrite: false); } catch (Exception ex) { LoggingService.Swallowed("Storage", ex, "carrying a file over from the old data folder"); }
                    }
                }
            }

            string legacyCovers = Path.Combine(legacyDir, "Covers");
            if (Directory.Exists(legacyCovers))
            {
                foreach (var file in Directory.GetFiles(legacyCovers))
                {
                    string target = Path.Combine(_coversDirectory, Path.GetFileName(file));
                    if (!File.Exists(target))
                    {
                        try { File.Copy(file, target, overwrite: false); } catch (Exception ex) { LoggingService.Swallowed("Storage", ex, "carrying a file over from the old data folder"); }
                    }
                }
            }
        }
        catch (Exception ex)
        {
            LoggingService.Warn("Storage", $"Error during legacy data migration: {ex.Message}");
        }
    }

    /// <summary>
    /// Drops ®, ™ and © from stored game names. New matches have been cleaned since 1.4.2, but a
    /// library imported before that kept "Overwatch®" and "STAR WARS Jedi: Fallen Order™" in every
    /// list, tray menu included. In-memory only; the next library save persists it. Returns how
    /// many names changed.
    /// </summary>
    internal static int StripStoreSymbolsFromNames(List<GameEntry> games)
    {
        int changed = 0;
        foreach (var game in games)
        {
            string cleaned = GameNameExtractor.CleanMetadataTitle(game.Name);
            if (cleaned.Length == 0 || string.Equals(cleaned, game.Name, StringComparison.Ordinal)) continue;
            game.Name = cleaned;
            changed++;
        }
        if (changed > 0)
        {
            LoggingService.Info("Storage", $"Removed store symbols (®, ™, ©) from {changed} game name(s).");
        }
        return changed;
    }

    public List<GameEntry> LoadGames()
    {
        lock (_gamesLock)
        {
            EnsureDirectories();

            // 1. Try loading primary file
            if (File.Exists(_gamesFilePath))
            {
                try
                {
                    string json = File.ReadAllText(_gamesFilePath);
                    var games = JsonSerializer.Deserialize(json, AppJsonContext.Default.ListGameEntry);
                    if (games != null)
                    {
                        RepairGameIds(games);
                        RemapLegacyPaths(games);
                        StripStoreSymbolsFromNames(games);
                        LoggingService.Verbose("Storage", $"Loaded {games.Count} game(s) from '{_gamesFilePath}'.");
                        return games;
                    }
                }
                catch (Exception ex)
                {
                    LoggingService.Warn("Storage", $"Primary games.json failed to parse: {ex.Message}. Attempting backup recovery...");
                    string archivePath = ArchiveCorruptFile(_gamesFilePath);
                    _gamesPrimaryUnreadableThisSession = true;
                    GamesLoadWarning = $"Your game library file couldn't be read and a copy was kept at '{archivePath}'.";
                }
            }

            // 2. Fall back to .bak if primary is missing or corrupt
            if (File.Exists(_gamesBakFilePath))
            {
                try
                {
                    string bakJson = File.ReadAllText(_gamesBakFilePath);
                    var bakGames = JsonSerializer.Deserialize(bakJson, AppJsonContext.Default.ListGameEntry);
                    if (bakGames != null)
                    {
                        RepairGameIds(bakGames);
                        RemapLegacyPaths(bakGames);
                        StripStoreSymbolsFromNames(bakGames);
                        LoggingService.Info("Storage", $"Recovered {bakGames.Count} game(s) from '{_gamesBakFilePath}'.");
                        return bakGames;
                    }
                }
                catch (Exception ex)
                {
                    LoggingService.Error("Storage", $"Backup games.json.bak failed to parse: {ex.Message}", ex);
                    // Same treatment as the corrupt primary above: keep a timestamped copy so
                    // the only remaining trace of the library isn't destroyed by the next save's
                    // rolling-backup copy.
                    string bakArchive = ArchiveCorruptFile(_gamesBakFilePath);
                    GamesLoadWarning = (GamesLoadWarning ?? string.Empty) +
                        $" The backup couldn't be read either; a copy was kept at '{bakArchive}'.";
                }
            }

            LoggingService.Info("Storage", "No existing games library found. Initializing empty library.");
            if (_gamesPrimaryUnreadableThisSession)
            {
                GamesLoadWarning += " Your library couldn't be recovered and was reset to empty.";
            }
            return new List<GameEntry>();
        }
    }

    /// <summary>
    /// games.json is user-editable, and an entry's Id names its cached icon and cover files and keys
    /// its session, hotkey and post-exit tracking. An Id that isn't usable as a file name as it stands
    /// (blank, a path separator, "..") or that repeats an earlier entry's gets a fresh one, as
    /// <see cref="SanitizeTools"/> does for tools. Null entries are dropped.
    /// </summary>
    internal static void RepairGameIds(List<GameEntry> games)
    {
        games.RemoveAll(g => g == null);

        var ids = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var game in games)
        {
            if (!GameDataCleanup.IsSafeKey(game.Id) || game.Id.Length > 64 || !ids.Add(game.Id))
            {
                string replacement = Guid.NewGuid().ToString("N");
                LoggingService.Warn("Storage", $"Game '{game.Name}' had an unusable or repeated Id ('{game.Id}'); assigned {replacement}.");
                game.Id = replacement;
                ids.Add(replacement);
            }
        }
    }

    private void RemapLegacyPaths(List<GameEntry> games)
    {
        bool changed = false;
        foreach (var g in games)
        {
            // Auto-heal games that have a local executable on disk but were marked as Steam games with
            // no Steam App Id to go with it. A real Steam game keeps its App Id even when it launches
            // its own exe directly (LaunchDirectly) or a local game is run through the Steam client.
            if (g.IsSteamGame && !UrlProtocolHelper.IsValidSteamAppId(g.SteamAppId) &&
                !string.IsNullOrWhiteSpace(g.ExecutablePath) &&
                !g.ExecutablePath.StartsWith("steam://", StringComparison.OrdinalIgnoreCase) &&
                File.Exists(g.ExecutablePath))
            {
                g.IsSteamGame = false;
                changed = true;
            }

            if (!string.IsNullOrEmpty(g.IconPath) && !File.Exists(g.IconPath))
            {
                string candidate = Path.Combine(_iconsDirectory, Path.GetFileName(g.IconPath));
                if (File.Exists(candidate))
                {
                    g.IconPath = candidate;
                    changed = true;
                }
            }
            if (!string.IsNullOrEmpty(g.CoverImagePath) && !File.Exists(g.CoverImagePath))
            {
                string candidate = Path.Combine(_coversDirectory, Path.GetFileName(g.CoverImagePath));
                if (File.Exists(candidate))
                {
                    g.CoverImagePath = candidate;
                    changed = true;
                }
            }
            if (!string.IsNullOrEmpty(g.HeroImagePath) && !File.Exists(g.HeroImagePath))
            {
                string candidate = Path.Combine(_coversDirectory, Path.GetFileName(g.HeroImagePath));
                if (File.Exists(candidate))
                {
                    g.HeroImagePath = candidate;
                    changed = true;
                }
            }
            foreach (bool poster in new[] { true, false })
            {
                string? original = poster ? g.CoverOriginalPath : g.HeroOriginalPath;
                if (string.IsNullOrEmpty(original) || File.Exists(original)) continue;
                string candidate = Path.Combine(_coversDirectory, Path.GetFileName(original));
                if (!File.Exists(candidate)) continue;
                if (poster) g.CoverOriginalPath = candidate;
                else g.HeroOriginalPath = candidate;
                changed = true;
            }
        }

        if (changed)
        {
            SaveGames(games);
            LoggingService.Info("Storage", "Persisted updated AppData paths in games.json.");
        }
    }

    public void SaveGames(IEnumerable<GameEntry> games, [CallerMemberName] string callerMember = "", [CallerFilePath] string callerFile = "")
    {
        lock (_gamesLock)
        {
            try
            {
                EnsureDirectories();
                var list = games.ToList();
                string json = JsonSerializer.Serialize(list, AppJsonContext.Default.ListGameEntry);
                string tempFile = _gamesFilePath + ".tmp";
                WriteAllTextDurable(tempFile, json);

                // Keep rolling .bak copy, unless the primary was found unreadable earlier this
                // session - in that case it must not overwrite a still-good backup. The flag
                // stays set for the whole session (it used to clear after one save, so the
                // *second* save copied the now-empty primary over the last good backup); the
                // rolling backup resumes on the next launch, once the primary loads cleanly.
                if (File.Exists(_gamesFilePath) && !_gamesPrimaryUnreadableThisSession)
                {
                    File.Copy(_gamesFilePath, _gamesBakFilePath, overwrite: true);
                }

                SafeReplaceFile(tempFile, _gamesFilePath);
                GamesSaveCount++;
                LoggingService.Verbose("Storage", $"Saved {list.Count} game(s) to '{_gamesFilePath}' (from {CallerTag(callerFile, callerMember)}).");
            }
            catch (Exception ex)
            {
                LoggingService.Error("Storage", $"Error saving games to '{_gamesFilePath}': {ex.Message}", ex);
            }
        }
    }

    // ------------------------------------------------------------------ tools.json
    // Same durability as games.json: write to .tmp, keep a rolling .bak, fall back to the .bak and
    // keep a copy of an unreadable primary. A separate file, so the game library never holds tools.

    private readonly Lock _toolsLock = new();
    private bool _toolsPrimaryUnreadableThisSession;

    private string ToolsFilePath => Path.Combine(_baseDirectory, "tools.json");
    private string ToolsBakFilePath => Path.Combine(_baseDirectory, "tools.json.bak");

    public string? ToolsLoadWarning { get; private set; }

    public List<ToolEntry> LoadTools()
    {
        lock (_toolsLock)
        {
            EnsureDirectories();

            if (File.Exists(ToolsFilePath))
            {
                try
                {
                    var tools = JsonSerializer.Deserialize(File.ReadAllText(ToolsFilePath), AppJsonContext.Default.ListToolEntry);
                    if (tools != null)
                    {
                        LoggingService.Verbose("Storage", $"Loaded {tools.Count} tool(s) from '{ToolsFilePath}'.");
                        return SanitizeTools(tools);
                    }
                }
                catch (Exception ex)
                {
                    LoggingService.Warn("Storage", $"Primary tools.json failed to parse: {ex.Message}. Attempting backup recovery...");
                    string archivePath = ArchiveCorruptFile(ToolsFilePath);
                    _toolsPrimaryUnreadableThisSession = true;
                    ToolsLoadWarning = $"Your tools file couldn't be read and a copy was kept at '{archivePath}'.";
                }
            }

            if (File.Exists(ToolsBakFilePath))
            {
                try
                {
                    var bakTools = JsonSerializer.Deserialize(File.ReadAllText(ToolsBakFilePath), AppJsonContext.Default.ListToolEntry);
                    if (bakTools != null)
                    {
                        LoggingService.Info("Storage", $"Recovered {bakTools.Count} tool(s) from '{ToolsBakFilePath}'.");
                        return SanitizeTools(bakTools);
                    }
                }
                catch (Exception ex)
                {
                    LoggingService.Error("Storage", $"Backup tools.json.bak failed to parse: {ex.Message}", ex);
                    string bakArchive = ArchiveCorruptFile(ToolsBakFilePath);
                    ToolsLoadWarning = (ToolsLoadWarning ?? string.Empty) +
                        $" The backup couldn't be read either; a copy was kept at '{bakArchive}'.";
                }
            }

            if (_toolsPrimaryUnreadableThisSession)
            {
                ToolsLoadWarning += " Your tools couldn't be recovered and the list was reset to empty.";
            }
            return new List<ToolEntry>();
        }
    }

    /// <summary>
    /// tools.json is user-editable: drops null entries, fills null text, and gives a blank, repeated or
    /// non-alphanumeric Id a fresh one. The Id names the tool's cached icon file and owns its hotkey,
    /// so it must be unique and safe to use as a file name.
    /// </summary>
    internal static List<ToolEntry> SanitizeTools(IEnumerable<ToolEntry?> tools)
    {
        var ids = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var clean = new List<ToolEntry>();
        foreach (var tool in tools)
        {
            if (tool == null) continue;
            if (string.IsNullOrWhiteSpace(tool.Id) || !tool.Id.All(char.IsAsciiLetterOrDigit) || !ids.Add(tool.Id))
            {
                tool.Id = Guid.NewGuid().ToString("N");
                ids.Add(tool.Id);
            }
            tool.Name ??= string.Empty;
            tool.TargetPath ??= string.Empty;
            tool.AppId ??= string.Empty;
            tool.Arguments ??= string.Empty;
            tool.WorkingDirectory ??= string.Empty;
            tool.IconPath ??= string.Empty;
            tool.Hotkey ??= string.Empty;
            tool.Category ??= LibraryConstants.Uncategorized;
            tool.ExtraCategories ??= new List<string>();
            clean.Add(tool);
        }
        return clean;
    }

    public void SaveTools(IEnumerable<ToolEntry> tools, [CallerMemberName] string callerMember = "", [CallerFilePath] string callerFile = "")
    {
        lock (_toolsLock)
        {
            try
            {
                EnsureDirectories();
                var list = tools.ToList();
                string json = JsonSerializer.Serialize(list, AppJsonContext.Default.ListToolEntry);
                string tempFile = ToolsFilePath + ".tmp";
                WriteAllTextDurable(tempFile, json);

                // Same rule as games.json: an unreadable primary must not overwrite a good backup.
                if (File.Exists(ToolsFilePath) && !_toolsPrimaryUnreadableThisSession)
                {
                    File.Copy(ToolsFilePath, ToolsBakFilePath, overwrite: true);
                }

                SafeReplaceFile(tempFile, ToolsFilePath);
                LoggingService.Verbose("Storage", $"Saved {list.Count} tool(s) to '{ToolsFilePath}' (from {CallerTag(callerFile, callerMember)}).");
            }
            catch (Exception ex)
            {
                LoggingService.Error("Storage", $"Error saving tools to '{ToolsFilePath}': {ex.Message}", ex);
            }
        }
    }

    public AppSettings LoadSettings([CallerMemberName] string callerMember = "", [CallerFilePath] string callerFile = "")
    {
        lock (_settingsLock)
        {
            EnsureDirectories();

            // 1. Try loading primary file
            if (File.Exists(_settingsFilePath))
            {
                try
                {
                    string json = File.ReadAllText(_settingsFilePath);
                    var settings = JsonSerializer.Deserialize(json, AppJsonContext.Default.AppSettings);
                    if (settings != null)
                    {
                        settings.SteamGridDbApiKey = DecryptApiKey(ApiKeyField.SteamGridDb, settings.SteamGridDbApiKey);
                        settings.RawgApiKey = DecryptApiKey(ApiKeyField.Rawg, settings.RawgApiKey);
                        LoggingService.Verbose("Storage", $"Loaded settings from '{_settingsFilePath}' (from {CallerTag(callerFile, callerMember)}).");
                        return settings;
                    }
                }
                catch (Exception ex)
                {
                    LoggingService.Warn("Storage", $"Primary settings.json failed to parse: {ex.Message}. Attempting backup recovery...");
                    string archivePath = ArchiveCorruptFile(_settingsFilePath);
                    _settingsPrimaryUnreadableThisSession = true;
                    SettingsLoadWarning = $"Your settings file couldn't be read and a copy was kept at '{archivePath}'.";
                }
            }

            // 2. Fall back to .bak
            if (File.Exists(_settingsBakFilePath))
            {
                try
                {
                    string bakJson = File.ReadAllText(_settingsBakFilePath);
                    var bakSettings = JsonSerializer.Deserialize(bakJson, AppJsonContext.Default.AppSettings);
                    if (bakSettings != null)
                    {
                        bakSettings.SteamGridDbApiKey = DecryptApiKey(ApiKeyField.SteamGridDb, bakSettings.SteamGridDbApiKey);
                        bakSettings.RawgApiKey = DecryptApiKey(ApiKeyField.Rawg, bakSettings.RawgApiKey);
                        LoggingService.Info("Storage", $"Recovered settings from '{_settingsBakFilePath}'.");
                        return bakSettings;
                    }
                }
                catch (Exception ex)
                {
                    LoggingService.Error("Storage", $"Backup settings.json.bak failed to parse: {ex.Message}", ex);
                    // As for games.json.bak: keep a copy before the next save's rolling backup
                    // overwrites the last trace of the user's settings.
                    string bakArchive = ArchiveCorruptFile(_settingsBakFilePath);
                    SettingsLoadWarning = (SettingsLoadWarning ?? string.Empty) +
                        $" The backup couldn't be read either; a copy was kept at '{bakArchive}'.";
                }
            }

            if (_settingsPrimaryUnreadableThisSession)
            {
                SettingsLoadWarning += " Your settings couldn't be recovered and were reset to defaults.";
            }
            var defaultSettings = new AppSettings();
            SaveSettings(defaultSettings);
            LoggingService.Info("Storage", "Created default settings file.");
            return defaultSettings;
        }
    }

    /// <param name="source">
    /// Overrides the inferred caller tag in the log line. Pass this from a callback or lambda,
    /// where <see cref="CallerMemberNameAttribute"/> names the registration site rather than
    /// whatever actually triggered the save - see <see cref="CallerTag"/>. Kept last so the
    /// existing forwarding call site that passes callerMember/callerFile positionally still binds.
    /// </param>
    public void SaveSettings(AppSettings settings, [CallerMemberName] string callerMember = "", [CallerFilePath] string callerFile = "", string? source = null)
    {
        lock (_settingsLock)
        {
            try
            {
                EnsureDirectories();
                // Encrypt the API keys in a copy that is written to disk. The caller's object stays
                // plaintext throughout: it is bound to the Settings UI and read by the metadata
                // services, which must never see the "dpapi:" form.
                string json = JsonSerializer.Serialize(settings, AppJsonContext.Default.AppSettings);
                var onDisk = JsonSerializer.Deserialize(json, AppJsonContext.Default.AppSettings) ?? settings;
                onDisk.SteamGridDbApiKey = StoredApiKey(ApiKeyField.SteamGridDb, settings.SteamGridDbApiKey);
                onDisk.RawgApiKey = StoredApiKey(ApiKeyField.Rawg, settings.RawgApiKey);
                json = JsonSerializer.Serialize(onDisk, AppJsonContext.Default.AppSettings);
                string tempFile = _settingsFilePath + ".tmp";
                WriteAllTextDurable(tempFile, json);

                // Keep rolling .bak copy, unless the primary was found unreadable earlier this
                // session - in that case it must not overwrite a still-good backup, now or by any
                // later save (as for games.json and tools.json, the flag lasts the whole session).
                if (File.Exists(_settingsFilePath) && !_settingsPrimaryUnreadableThisSession)
                {
                    File.Copy(_settingsFilePath, _settingsBakFilePath, overwrite: true);
                }

                SafeReplaceFile(tempFile, _settingsFilePath);
                SettingsSaveCount++;
                LoggingService.Verbose("Storage", $"Saved settings to '{_settingsFilePath}' (from {CallerTag(callerFile, callerMember, source)}).");
            }
            catch (Exception ex)
            {
                LoggingService.Error("Storage", $"Error saving settings to '{_settingsFilePath}': {ex.Message}", ex);
            }
        }
    }

    // --- Pending removal ---------------------------------------------------------------------
    // Games taken out of the library but still inside their undo window. games.json no longer
    // lists them, and they carry things only they can clean up - cached artwork, and the DLSS
    // ownership records that are the sole means of undoing a driver override. Kept on disk so a
    // crash inside the window cannot strand either; the next start finishes the job.

    private readonly Lock _pendingRemovalLock = new();

    /// <summary>The games a previous run removed and never finished cleaning up after. Empty when none.</summary>
    public List<GameEntry> LoadPendingRemoval()
    {
        lock (_pendingRemovalLock)
        {
            if (!File.Exists(_pendingRemovalFilePath)) return new List<GameEntry>();
            try
            {
                string json = File.ReadAllText(_pendingRemovalFilePath);
                var games = JsonSerializer.Deserialize(json, AppJsonContext.Default.ListGameEntry);
                return games?.Where(g => g != null).ToList() ?? new List<GameEntry>();
            }
            catch (Exception ex)
            {
                LoggingService.Warn("Storage", $"Failed to read '{_pendingRemovalFilePath}': {ex.Message}");
                return new List<GameEntry>();
            }
        }
    }

    public void SavePendingRemoval(IEnumerable<GameEntry> games)
    {
        lock (_pendingRemovalLock)
        {
            try
            {
                EnsureDirectories();
                string json = JsonSerializer.Serialize(games.ToList(), AppJsonContext.Default.ListGameEntry);
                string tempFile = _pendingRemovalFilePath + ".tmp";
                WriteAllTextDurable(tempFile, json);
                SafeReplaceFile(tempFile, _pendingRemovalFilePath);
            }
            catch (Exception ex)
            {
                LoggingService.Error("Storage", $"Error saving '{_pendingRemovalFilePath}': {ex.Message}", ex);
            }
        }
    }

    public void DeletePendingRemoval()
    {
        lock (_pendingRemovalLock)
        {
            try
            {
                if (File.Exists(_pendingRemovalFilePath)) File.Delete(_pendingRemovalFilePath);
            }
            catch (Exception ex)
            {
                LoggingService.Warn("Storage", $"Failed to delete '{_pendingRemovalFilePath}': {ex.Message}");
            }
        }
    }

    // --- Suspended games -----------------------------------------------------------------------
    // Every process Suspend has frozen and not yet resumed. Kept on disk so a TrayTrigger that stops
    // while a game is suspended can resume it on its next start - nothing else would.

    private readonly Lock _suspendedLock = new();
    private string SuspendedFilePath => Path.Combine(_baseDirectory, "suspended-games.json");

    /// <summary>What a previous run left suspended. Empty when nothing is.</summary>
    public List<SuspendedProcessRecord> LoadSuspendedProcesses()
    {
        lock (_suspendedLock)
        {
            if (!File.Exists(SuspendedFilePath)) return new List<SuspendedProcessRecord>();
            try
            {
                var records = JsonSerializer.Deserialize(File.ReadAllText(SuspendedFilePath), AppJsonContext.Default.ListSuspendedProcessRecord);
                return records?.Where(r => r != null).ToList() ?? new List<SuspendedProcessRecord>();
            }
            catch (Exception ex)
            {
                LoggingService.Warn("Storage", $"Failed to read '{SuspendedFilePath}': {ex.Message}");
                return new List<SuspendedProcessRecord>();
            }
        }
    }

    /// <summary>Writes the list, or deletes the file when it is empty.</summary>
    public void SaveSuspendedProcesses(IReadOnlyCollection<SuspendedProcessRecord> records)
    {
        lock (_suspendedLock)
        {
            try
            {
                if (records.Count == 0)
                {
                    if (File.Exists(SuspendedFilePath)) File.Delete(SuspendedFilePath);
                    return;
                }
                EnsureDirectories();
                string tempFile = SuspendedFilePath + ".tmp";
                WriteAllTextDurable(tempFile, JsonSerializer.Serialize(records.ToList(), AppJsonContext.Default.ListSuspendedProcessRecord));
                SafeReplaceFile(tempFile, SuspendedFilePath);
            }
            catch (Exception ex)
            {
                LoggingService.Error("Storage", $"Error saving '{SuspendedFilePath}': {ex.Message}", ex);
            }
        }
    }

    private readonly Lock _profileSessionLock = new();

    /// <summary>Null if no Performance Profile session is currently recorded (none active, or already restored).</summary>
    public PerformanceProfileSessionSnapshot? LoadProfileSessionSnapshot()
    {
        lock (_profileSessionLock)
        {
            if (!File.Exists(_profileSessionFilePath)) return null;
            try
            {
                string json = File.ReadAllText(_profileSessionFilePath);
                return JsonSerializer.Deserialize(json, AppJsonContext.Default.PerformanceProfileSessionSnapshot);
            }
            catch (JsonException ex)
            {
                // Damaged, not just busy: nothing can be restored from it. Kept as a copy for a bug
                // report; "" when even the copy failed, so nobody is told it was kept.
                LoggingService.Warn("Storage", $"'{_profileSessionFilePath}' is damaged: {ex.Message}");
                string copy = ArchiveCorruptFile(_profileSessionFilePath);
                _unreadableProfileSnapshotCopy = File.Exists(copy) ? copy : string.Empty;
                return null;
            }
            catch (Exception ex)
            {
                // Locked or unreadable for now: left where it is, so the next start tries again.
                LoggingService.Warn("Storage", $"Failed to read '{_profileSessionFilePath}': {ex.Message}");
                return null;
            }
        }
    }

    private string? _unreadableProfileSnapshotCopy;

    public string? TakeUnreadableProfileSessionSnapshot()
    {
        lock (_profileSessionLock)
        {
            var copy = _unreadableProfileSnapshotCopy;
            _unreadableProfileSnapshotCopy = null;
            return copy;
        }
    }

    public void SaveProfileSessionSnapshot(PerformanceProfileSessionSnapshot snapshot)
    {
        lock (_profileSessionLock)
        {
            try
            {
                EnsureDirectories();
                string json = JsonSerializer.Serialize(snapshot, AppJsonContext.Default.PerformanceProfileSessionSnapshot);
                string tempFile = _profileSessionFilePath + ".tmp";
                WriteAllTextDurable(tempFile, json);
                SafeReplaceFile(tempFile, _profileSessionFilePath);
            }
            catch (Exception ex)
            {
                LoggingService.Error("Storage", $"Error saving '{_profileSessionFilePath}': {ex.Message}", ex);
            }
        }
    }

    public void DeleteProfileSessionSnapshot()
    {
        lock (_profileSessionLock)
        {
            try
            {
                if (File.Exists(_profileSessionFilePath))
                {
                    File.Delete(_profileSessionFilePath);
                }
            }
            catch (Exception ex)
            {
                LoggingService.Warn("Storage", $"Failed to delete '{_profileSessionFilePath}': {ex.Message}");
            }
        }
    }

    private const string EncryptedApiKeyPrefix = "dpapi:";

    /// <summary>
    /// Which stored API key a crypto helper is working on. Only used to name the field in log
    /// messages and to key the preserved-ciphertext slots below.
    /// </summary>
    public enum ApiKeyField
    {
        SteamGridDb,
        Rawg,
    }

    // ---------------------------------------------------------------------------------
    // Undecryptable keys are preserved, not discarded.
    //
    // DecryptApiKey used to return string.Empty when ProtectedData.Unprotect threw. That empty
    // string landed on the live AppSettings, and the next SaveSettings - which fires on any
    // setting change at all - re-encrypted it and wrote it over the good ciphertext. A single
    // transient DPAPI failure therefore destroyed the key permanently, with nothing on screen
    // to say so.
    //
    // Now a failed decrypt parks the original ciphertext here and still hands the caller an
    // empty string (an undecryptable key is unusable, and the ciphertext must never be sent to
    // an API or shown in the settings box). SaveSettings writes the parked value back verbatim
    // instead of encrypting the empty plaintext, so the key survives to the next start - by
    // which time DPAPI may well be working again.
    //
    // NoteApiKeyEdited clears the slot, so a key the user actually retypes or deliberately
    // clears is never resurrected by this.
    // ---------------------------------------------------------------------------------
    private readonly Dictionary<ApiKeyField, string> _undecryptableKeys = new();

    /// <summary>
    /// Tell storage the user has set <paramref name="field"/> by hand, so a previously
    /// undecryptable value for it must not be written back on the next save.
    /// </summary>
    public void NoteApiKeyEdited(ApiKeyField field)
    {
        lock (_settingsLock)
        {
            if (_undecryptableKeys.Remove(field))
            {
                LoggingService.Verbose("Storage", $"{field} API key was re-entered; dropping the preserved ciphertext.");
            }
        }
    }

    /// <summary>The on-disk value for <paramref name="field"/>: normally the freshly encrypted
    /// plaintext, but the preserved ciphertext when this session could not decrypt it and the
    /// user has not replaced it since.</summary>
    private string StoredApiKey(ApiKeyField field, string plainKey)
    {
        if (string.IsNullOrEmpty(plainKey) && _undecryptableKeys.TryGetValue(field, out var preserved))
        {
            return preserved;
        }
        return EncryptApiKey(field, plainKey);
    }

    /// <summary>
    /// Whether a key as settings.json stores it can be read back here. Keys are encrypted for one
    /// Windows account (DPAPI), so a backup restored on another PC or account can't read them. An
    /// empty or plain-text (pre-encryption) value always can.
    /// </summary>
    internal static bool CanDecryptStoredKey(string? storedKey)
    {
        if (string.IsNullOrEmpty(storedKey) || !storedKey.StartsWith(EncryptedApiKeyPrefix, StringComparison.Ordinal)) return true;
        try
        {
            ProtectedData.Unprotect(Convert.FromBase64String(storedKey[EncryptedApiKeyPrefix.Length..]), null, DataProtectionScope.CurrentUser);
            return true;
        }
        catch (Exception ex) when (ex is CryptographicException or FormatException)
        {
            // The answer is the point: this account can't read it. The caller says what it does about that.
            return false;
        }
    }

    private static string EncryptApiKey(ApiKeyField field, string plainKey)
    {
        if (string.IsNullOrEmpty(plainKey)) return string.Empty;
        try
        {
            byte[] encrypted = ProtectedData.Protect(Encoding.UTF8.GetBytes(plainKey), null, DataProtectionScope.CurrentUser);
            return EncryptedApiKeyPrefix + Convert.ToBase64String(encrypted);
        }
        catch (Exception ex)
        {
            LoggingService.Warn("Storage", $"Failed to encrypt the {field} API key, storing as-is: {ex.Message}");
            return plainKey;
        }
    }

    private string DecryptApiKey(ApiKeyField field, string storedKey)
    {
        _undecryptableKeys.Remove(field);

        if (string.IsNullOrEmpty(storedKey)) return string.Empty;

        // A value without the prefix is a legacy plain-text key from before this fix;
        // it will be encrypted the next time settings are saved.
        if (!storedKey.StartsWith(EncryptedApiKeyPrefix, StringComparison.Ordinal))
        {
            return storedKey;
        }

        try
        {
            byte[] encrypted = Convert.FromBase64String(storedKey[EncryptedApiKeyPrefix.Length..]);
            byte[] plain = ProtectedData.Unprotect(encrypted, null, DataProtectionScope.CurrentUser);
            return Encoding.UTF8.GetString(plain);
        }
        catch (Exception ex)
        {
            // Park the ciphertext so the next save preserves it rather than overwriting it with
            // the empty string returned here. See the comment on _undecryptableKeys.
            _undecryptableKeys[field] = storedKey;
            LoggingService.Warn("Storage", $"Failed to decrypt the {field} API key ({ex.Message}). The stored value is kept; re-enter the key if it stays unavailable.");
            return string.Empty;
        }
    }

    private static string ArchiveCorruptFile(string path)
    {
        string archivePath = path + $".corrupt-{DateTime.Now:yyyyMMdd-HHmmss}";
        try
        {
            File.Copy(path, archivePath, overwrite: true);
            LoggingService.Warn("Storage", $"Archived unreadable file to '{archivePath}'.");
        }
        catch (Exception ex)
        {
            LoggingService.Error("Storage", $"Failed to archive unreadable file '{path}': {ex.Message}", ex);
        }
        return archivePath;
    }

    /// <summary>
    /// <see cref="File.WriteAllText(string, string)"/> for a temp file about to be moved over the real one, flushed
    /// through to the disk first. Without the flush, a power cut or crash soon after the move can leave the real file
    /// empty: NTFS may make the rename stick before the data. UTF-8 without a BOM unless told otherwise, like WriteAllText.
    /// </summary>
    internal static void WriteAllTextDurable(string path, string contents, Encoding? encoding = null)
    {
        using var stream = new FileStream(path, FileMode.Create, FileAccess.Write, FileShare.None);
        using (var writer = new StreamWriter(stream, encoding ?? new UTF8Encoding(false), bufferSize: -1, leaveOpen: true))
        {
            writer.Write(contents);
        }
        stream.Flush(flushToDisk: true);
    }

    /// <summary>Puts <paramref name="tempFile"/> in place of <paramref name="targetFile"/>, retrying a target briefly locked by an AV scan or backup tool. Shared with <see cref="BackupService"/>.</summary>
    internal static void SafeReplaceFile(string tempFile, string targetFile)
    {
        for (int i = 0; i < 3; i++)
        {
            try
            {
                File.Move(tempFile, targetFile, overwrite: true);
                return;
            }
            catch (IOException)
            {
                // Only the first two failures sleep-and-retry via Move; the third must fall
                // through to the Copy+Delete fallback below rather than propagate, or a
                // briefly-locked target (AV scan, backup tool) drops the save entirely.
                if (i < 2) Thread.Sleep(50);
            }
        }

        try
        {
            File.Copy(tempFile, targetFile, overwrite: true);
            try { File.Delete(tempFile); } catch { /* a stray temp file is harmless */ }
        }
        catch
        {
            // Re-throw so caller logs error if disk is genuinely unwriteable
            throw;
        }
    }
}
