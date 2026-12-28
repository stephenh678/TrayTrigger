using System;
using System.Collections.Generic;
using System.Text.Json.Serialization;
using TrayTrigger.Services;

namespace TrayTrigger.Models;

public class GameEntry
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string Name { get; set; } = string.Empty;
    public string ExecutablePath { get; set; } = string.Empty;
    public string Arguments { get; set; } = string.Empty;
    public string WorkingDirectory { get; set; } = string.Empty;
    public bool RunAsAdmin { get; set; }
    public string Category { get; set; } = LibraryConstants.Uncategorized;
    /// <summary>
    /// More categories the player added, after <see cref="Category"/> (the first one, set automatically when the game
    /// is added). The game shows on each one's tab too; the card badge, sort, tray menu and Details List keep to
    /// <see cref="Category"/>. Read through <see cref="LibraryConstants.CategoriesOf"/>, which drops repeats.
    /// </summary>
    public List<string> ExtraCategories { get; set; } = new();
    public bool IsFavorite { get; set; }
    /// <summary>
    /// The collections the player put this game in, by name: a manual grouping, any number per game,
    /// never filled by TrayTrigger. Unlike <see cref="Category"/> (one, set from store data). A
    /// collection exists only through the games that name it; see LibraryViewModel.Collections.
    /// </summary>
    public List<string> Collections { get; set; } = new();
    /// <summary>
    /// Hidden from the library grid and tray menu, but the record itself is kept - unlike
    /// deleting, this means "Scan for Games"/"Add Folder" still recognize this exe/AppId as
    /// already known and never re-suggest it.
    /// </summary>
    public bool IsHidden { get; set; }
    public string Hotkey { get; set; } = string.Empty;
    public string IconPath { get; set; } = string.Empty;
    public string? CoverImagePath { get; set; }

    /// <summary>
    /// The banner the player chose for Game Details: a copy kept in the Covers folder (so a backup holds it
    /// and removing the game takes it). Null means the automatic one, from Steam or SteamGridDB.
    /// </summary>
    public string? HeroImagePath { get; set; }

    /// <summary>The uncropped picture the chosen poster was cut from, kept in Covers to crop again. Null when it wasn't cropped.</summary>
    public string? CoverOriginalPath { get; set; }

    /// <summary>The same for <see cref="HeroImagePath"/>.</summary>
    public string? HeroOriginalPath { get; set; }

    /// <summary>The poster was chosen by the player (Edit Game > Artwork), not found for the game. Edit Game says so; nothing else reads it.</summary>
    public bool HasCustomPoster { get; set; }

    /// <summary>The icon was chosen by the player, not taken from the game's exe.</summary>
    public bool HasCustomIcon { get; set; }
    public bool IsSteamGame { get; set; }
    public bool ForceSteamOverlayTag { get; set; }
    public string? SteamAppId { get; set; }

    /// <summary>
    /// The launcher integration that imported this entry (or that it was later linked to when a
    /// manual import recognised its install folder). Null for a plain Local game and for entries
    /// from before this field existed - see LibraryViewModel.IsPlatformGame for the legacy
    /// fallback. This is what "turn off integration + remove its games" sweeps, not the launch
    /// flags below, which a user can also set by hand.
    /// </summary>
    public LauncherPlatform? ImportedFrom { get; set; }

    /// <summary>
    /// Launch ExecutablePath directly instead of through the platform's client (GOG Galaxy, EA
    /// App, Epic Games Launcher, Ubisoft Connect, Steam). Off by default; set from Edit Game for a
    /// user who wants a specific alternate exe (a DX11 build, a mod launcher) to actually run -
    /// without it, the client-launch branches in ProcessLauncherService ignore ExecutablePath.
    /// </summary>
    public bool LaunchDirectly { get; set; }
    /// <summary>True for a game imported via GOG scanning. Unlike Steam, this doesn't change how
    /// ExecutablePath is interpreted - it's always a real local exe - it only changes how the game
    /// is launched (through GOG Galaxy when available; see ProcessLauncherService) and how re-scans
    /// dedupe against it.</summary>
    public bool IsGogGame { get; set; }
    public string? GogGameId { get; set; }
    /// <summary>True for a game imported via EA scanning. Same semantics as IsGogGame - only
    /// changes how the game is launched (through EA App when available) and how re-scans dedupe.</summary>
    public bool IsEaGame { get; set; }
    public string? EaContentId { get; set; }
    /// <summary>True for a game imported via Epic Games Store scanning. Same semantics as
    /// IsGogGame/IsEaGame.</summary>
    public bool IsEpicGame { get; set; }
    public string? EpicAppName { get; set; }
    /// <summary>True for a game imported via Ubisoft Connect scanning. Same semantics as
    /// IsGogGame/IsEaGame/IsEpicGame.</summary>
    public bool IsUbisoftGame { get; set; }
    public string? UbisoftGameId { get; set; }
    /// <summary>True for a PC Game Pass / Microsoft Store (GDK) game imported via Xbox scanning.
    /// Unlike every other platform there is no direct-exe fallback: GDK executables need package
    /// identity, so the game is always launched by shell activation of <see cref="XboxAumid"/>
    /// and ExecutablePath is informational (icon, dedupe, "open folder") and re-resolved on each
    /// launch because it changes with every game update.</summary>
    public bool IsXboxGame { get; set; }
    /// <summary>Application User Model ID, "&lt;PackageFamilyName&gt;!&lt;AppId&gt;" - stable across updates.</summary>
    public string? XboxAumid { get; set; }
    /// <summary>True for a game imported via Battle.net scanning. Like Xbox there is no direct-exe
    /// fallback: Battle.net hands the game a sign-in token only the client can supply, so the game
    /// is always launched with <c>Battle.net.exe --exec="launch &lt;BattleNetProgramId&gt;"</c>.</summary>
    public bool IsBattleNetGame { get; set; }
    /// <summary>Battle.net's install uid (hs_beta, prometheus, s2) - the game's identity, from its uninstall entry.</summary>
    public string? BattleNetUid { get; set; }
    /// <summary>The launch code (WTCG, Pro, S2) read from Battle.net's catalog at import and
    /// refreshed when a launch finds a different one. Saved so a cleared cache can't stop the
    /// game launching.</summary>
    public string? BattleNetProgramId { get; set; }
    /// <summary>True for a game imported via Rockstar Games Launcher scanning. Same semantics as
    /// IsGogGame/IsEaGame/IsEpicGame: launched through the launcher (<c>Launcher.exe
    /// -launchTitleInFolder &lt;install folder&gt;</c>) when it is installed, otherwise from its exe.</summary>
    public bool IsRockstarGame { get; set; }
    /// <summary>The game's key under Rockstar's registry ("Grand Theft Auto V") - the name Rockstar
    /// records the install under, and the game's identity for re-scans and ignores.</summary>
    public string? RockstarGameId { get; set; }
    /// <summary>True for a game imported via Amazon Games scanning. Same semantics as
    /// IsGogGame/IsEaGame/IsEpicGame: launched through the Amazon Games app
    /// (<c>amazon-games://play/&lt;AmazonGameId&gt;</c>) when it is installed, otherwise from its exe.</summary>
    public bool IsAmazonGame { get; set; }
    /// <summary>Amazon's product id ("amzn1.adg.product.790f3b07-..."), from the game's uninstall entry -
    /// the game's identity for re-scans and ignores, and what the launch link names.</summary>
    public string? AmazonGameId { get; set; }
    /// <summary>True for a game imported via itch.io scanning. Always started from its exe: itch games are
    /// DRM-free, and the itch app's only launch link asks for confirmation first.</summary>
    public bool IsItchGame { get; set; }
    /// <summary>itch.io's numeric game id ("1495405"), from the install's <c>.itch\receipt.json.gz</c> - the game's
    /// identity for re-scans and ignores.</summary>
    public string? ItchGameId { get; set; }
    /// <summary>The game's itch.io page ("https://creator.itch.io/game"), from the same receipt: itch has no page
    /// address built from the id alone.</summary>
    public string? ItchUrl { get; set; }
    /// <summary>Which source the Game Details window shows text metadata from (a per-game view
    /// preference; never affects the library category, art, or sorting). Auto by default - Steam
    /// when there's a Steam App ID, otherwise RAWG. See <see cref="MetadataSource"/>.</summary>
    public MetadataSource PreferredMetadataSource { get; set; } = MetadataSource.Auto;

    /// <summary>The anti-cheat seen on this game's last launch ("Easy Anti-Cheat"), or null when none
    /// was seen. Shown as a tag on Game Details; detection can miss, so null is not "has none".</summary>
    public string? DetectedAntiCheat { get; set; }
    /// <summary>The RAWG game id this entry resolved to, cached so the details window doesn't
    /// re-search RAWG by name each time it opens. 0 when unresolved.</summary>
    public int RawgId { get; set; }
    public DateTime? LastPlayed { get; set; }
    /// <summary>
    /// The program TrayTrigger saw running for this game on its last Steam session, or null before one.
    /// A steam:// launch names no program, and GPU preference, Auto HDR and the Defender exclusion
    /// are set for one program before it starts, so the next launch uses this one - only while it
    /// still exists inside the game's Steam install folder (see PerformanceProfileService.RememberedSteamExe).
    /// </summary>
    public string? LastRunExePath { get; set; }
    public long CumulativePlaytimeMinutes { get; set; }
    /// <summary>The bytes in the game's folder when it was last counted (<see cref="Services.InstallSizeService"/>), or null
    /// before it has been, or when it has no folder to count. For the Largest First sort and Game Details.</summary>
    public long? InstallSizeBytes { get; set; }
    /// <summary>When <see cref="InstallSizeBytes"/> was counted. Older than the last time the game was played, or than
    /// <see cref="Services.InstallSizeService.RecountAfter"/>, and it is counted again.</summary>
    public DateTime? InstallSizeCountedUtc { get; set; }
    /// <summary>The folder that was counted. A game whose folder is another one now is counted again.</summary>
    public string? InstallSizeFolder { get; set; }
    public DateTime? LastEnrichmentAttemptUtc { get; set; }
    public PerformanceProfileMode PerformanceProfile { get; set; } = PerformanceProfileMode.Off;

    /// <summary>
    /// What TrayTrigger wrote into the NVIDIA driver's settings database for this game, and what
    /// each setting was beforehand. Empty when no DLSS override has been applied.
    ///
    /// <para>This is the ownership record, not a flag: undo restores these captured values, and
    /// only while the driver still reports what TrayTrigger wrote. A boolean could not tell a
    /// value the user chose from one TrayTrigger wrote, so it could not undo without destroying
    /// choices it never owned. See docs/dlss-plan.md.</para>
    /// </summary>
    public List<DlssSettingRecord> DlssSettings { get; set; } = new();

    /// <summary>
    /// What DLSS actually loaded the last time this game ran with the override on. Persisted
    /// because it can only be learned by playing - unlike versions and settings, which are read
    /// live. Cleared when the override changes; ignored once the game ships a different version.
    /// </summary>
    public DlssLastRun? DlssLastRun { get; set; }

    /// <summary>
    /// Whether the override also forces NVIDIA's recommended presets. The default writes them, as
    /// every earlier version did, so a game saved before this existed behaves the same.
    /// </summary>
    public DlssPresetChoice DlssPreset { get; set; } = DlssPresetChoice.Recommended;

    /// <summary>
    /// Which cores the game's process is kept on (Edit Game › Performance › CPU Cores), with CPU
    /// Sets. Independent of the profile tier: on an Intel hybrid CPU (12th gen+) some engines and
    /// anti-cheat titles run worse when threads land on E-cores, and on a dual-CCD Ryzen X3D most
    /// games want the CCD with the 3D V-Cache. A choice that doesn't fit this PC's CPU does nothing.
    /// See <see cref="Services.CpuTopology"/>.
    /// </summary>
    public CpuAffinityMode CpuAffinity { get; set; } = CpuAffinityMode.Default;

    /// <summary>
    /// Seconds to wait after the game starts before <see cref="CpuAffinity"/> is applied, for
    /// anti-cheat titles that refuse a change made while they start. 0 (the default) applies it at once.
    /// </summary>
    public int CpuCoresDelaySeconds { get; set; }

    /// <summary>
    /// Whether Windows' HDR is turned on for this game (Edit Game › Performance › HDR). Profile
    /// setting follows the Optimized profile's Enable HDR switch; On and Off decide for this game
    /// alone, whatever its profile - On works even with the profile Off, as the only thing the
    /// session then changes. See <see cref="Services.PerformanceProfileService.WantsHdr"/>.
    /// </summary>
    public HdrMode Hdr { get; set; } = HdrMode.ProfileDefault;

    /// <summary>
    /// Windows 11's Auto HDR (SDR games shown in HDR) for this game. Profile setting follows the
    /// Optimized profile's Enable Auto HDR switch; On and Off decide for this game alone: On
    /// writes Auto HDR on for the game's program for the session, Off writes it off. Put back on exit.
    /// See <see cref="Services.PerformanceProfileService.AutoHdrTarget"/>.
    /// </summary>
    public HdrMode AutoHdr { get; set; } = HdrMode.ProfileDefault;

    /// <summary>
    /// The resolution and refresh rate of the game's monitor while this game runs (Edit Game, Display & Sound tab);
    /// 0 for width, height or rate leaves the display alone. Applied as a temporary mode just before
    /// launch and put back when the session ends. See <see cref="Services.DisplayModeService"/>.
    /// </summary>
    public int DisplayWidth { get; set; }
    public int DisplayHeight { get; set; }
    public int DisplayRefreshHz { get; set; }

    /// <summary>
    /// The monitor the display settings apply to, by its own interface path (Edit Game, Display & Sound tab); empty is the main
    /// display, whichever it is. See <see cref="Services.MonitorInfo"/>.
    /// </summary>
    public string DisplayMonitorId { get; set; } = string.Empty;

    /// <summary>Makes the game's monitor the main display while the game runs, and puts the old one back after. See <see cref="Services.DisplayModeService"/>.</summary>
    public bool MakeMainDisplay { get; set; }

    /// <summary>While this game's window is in front, every other monitor is dimmed. See <see cref="Services.ScreenDimService"/>.</summary>
    public bool DimOtherScreens { get; set; }

    /// <summary>The sound output device (a playback device id) the game plays through while it runs; empty leaves the sound as it is. See <see cref="Services.AudioOutputService"/>.</summary>
    public string AudioOutputDeviceId { get; set; } = string.Empty;

    /// <summary>
    /// The recording device (microphone) Windows uses while this game runs (Edit Game, Display &amp; Sound tab); empty leaves it alone.
    /// Set before launch like <see cref="AudioOutputDeviceId"/> and put back when the session ends.
    /// </summary>
    public string AudioInputDeviceId { get; set; } = string.Empty;

    /// <summary>
    /// While this game's window is in front, the mouse is confined to the monitor it is on, and freed
    /// the moment the focus moves (Edit Game, Display & Sound tab). See <see cref="Services.CursorLockService"/>.
    /// </summary>
    public bool KeepMouseOnGameScreen { get; set; }

    /// <summary>Optional .bat/.cmd/.ps1/.exe run just before the game starts. See <see cref="Services.GameScriptService"/>.</summary>
    public string PreLaunchScriptPath { get; set; } = string.Empty;
    /// <summary>
    /// Optional script run after the game exits. Runs for every launch path that has an exit
    /// signal: direct .exe launches, Steam (via Steam's own "running" flag), and GOG/EA/Epic/Ubisoft
    /// client launches (via install-directory process tracking). Only a bare protocol shortcut
    /// (a dropped .url with no platform ID) has no exit signal and skips it.
    /// </summary>
    public string PostExitScriptPath { get; set; } = string.Empty;
    /// <summary>Hold the game launch until the pre-launch script finishes (see <see cref="PreLaunchScriptTimeoutSeconds"/>).</summary>
    public bool WaitForPreLaunchScript { get; set; } = true;
    /// <summary>How long "wait for the pre-launch script" holds the launch before giving up. 1-600; default 10.</summary>
    public int PreLaunchScriptTimeoutSeconds { get; set; } = 10;
    /// <summary>
    /// Cancel the launch (and roll back the Performance Profile) when the pre-launch script exits
    /// non-zero, times out, or fails to start. Implies waiting for the script.
    /// </summary>
    public bool AbortLaunchOnScriptFailure { get; set; }
    /// <summary>
    /// After this game's session ends, close the platform client it was launched through (Steam,
    /// GOG Galaxy, EA App, Epic Games Launcher, Ubisoft Connect). Off by default. For Steam this
    /// also makes a cold start of the client silent (minimized to the tray) - see
    /// ProcessLauncherService.TryLaunchSteamSilently.
    /// </summary>
    public bool CloseLauncherOnExit { get; set; }
    /// <summary>Run scripts without a visible console window.</summary>
    public bool RunScriptsHidden { get; set; } = true;
    /// <summary>Run scripts elevated (UAC prompt). Environment variables are unavailable in this mode.</summary>
    public bool RunScriptsAsAdmin { get; set; }
    /// <summary>
    /// Free-text extra arguments for this game's scripts, appended after the five positional
    /// arguments so nothing shifts. Passed verbatim to .bat/.cmd (cmd.exe parses it), split with
    /// Windows command-line rules for .ps1/.exe. Shared by the pre-launch and post-exit scripts.
    /// This is how one generic script is parameterised per game (a profile name, a list of apps).
    /// </summary>
    public string ScriptArguments { get; set; } = string.Empty;
    /// <summary>
    /// "Don't run the default scripts for this game": opts out of the Settings
    /// <see cref="AppSettings.ScriptDefaults"/> for both phases. Off by default, so existing
    /// libraries pick up defaults with no per-game clicks. Irrelevant for a phase where the game
    /// has its own script - that always wins over the default.
    /// </summary>
    public bool SkipDefaultScripts { get; set; }

    /// <summary>
    /// Whether the game was installed when TrayTrigger last checked, so a change can be noted once
    /// in Activity &amp; History ("no longer installed", "installed again"). Null until first checked,
    /// which is recorded without an entry - so an upgrade doesn't report every uninstalled game.
    /// </summary>
    public bool? LastKnownInstalled { get; set; }

    /// <summary>
    /// The player's own note on the game (Game Details › Notes): plain text, never filled by TrayTrigger. Web addresses
    /// and local paths in it show as links (<see cref="Services.NoteLinks"/>). Null when there is none, so an empty note
    /// adds nothing to games.json.
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Notes { get; set; }

    /// <summary>When <see cref="Notes"/> was last changed; null with no note.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public DateTime? NotesEditedUtc { get; set; }

    /// <summary>
    /// The game's journal (Game Details › Notes, under the note): dated entries of what happened, oldest first as written.
    /// Null when there are none, so a game without one adds nothing to games.json.
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public List<JournalEntry>? Journal { get; set; }

    /// <summary>The note above the journal has words.</summary>
    [JsonIgnore]
    public bool HasNoteText => !string.IsNullOrWhiteSpace(Notes);

    [JsonIgnore]
    public bool HasJournal => Journal is { Count: > 0 };

    /// <summary>A note or a journal entry: what Has notes, the Notes search group and "which games have notes" read.</summary>
    [JsonIgnore]
    public bool HasNotes => HasNoteText || HasJournal;

    /// <summary>The note and every journal entry as one text, for the filter box and the spelling words.</summary>
    [JsonIgnore]
    public string AllNotesText
    {
        get
        {
            if (!HasJournal) return Notes ?? string.Empty;
            var parts = new List<string>();
            if (HasNoteText) parts.Add(Notes!);
            foreach (var entry in Journal!) parts.Add(entry.Text);
            return string.Join("\n", parts);
        }
    }

    /// <summary>The latest change to the note or the journal, so a cache of their words knows when to read them again.</summary>
    [JsonIgnore]
    public long NotesStamp
    {
        get
        {
            long latest = NotesEditedUtc?.Ticks ?? 0;
            if (Journal != null)
                foreach (var entry in Journal) latest = Math.Max(latest, (entry.EditedUtc ?? entry.CreatedUtc).Ticks);
            // The count too: a deleted entry changes no date. And the note's length: an emptied note has no date, and a
            // newer journal entry would leave the latest date as it was.
            return HashCode.Combine(latest, Journal?.Count ?? 0, Notes?.Length ?? 0);
        }
    }

    [JsonIgnore]
    public bool HasScripts => !string.IsNullOrWhiteSpace(PreLaunchScriptPath) || !string.IsNullOrWhiteSpace(PostExitScriptPath);

    [JsonIgnore]
    public bool HasSteamOverlay => IsSteamGame || ForceSteamOverlayTag;

    /// <summary>The launcher this game belongs to as a player names it ("Steam", "GOG", "Epic", ...), or "Local" for a game with none.</summary>
    [JsonIgnore]
    public string PlatformLabel =>
        IsSteamGame ? "Steam"
        : IsGogGame ? "GOG"
        : IsEaGame ? "EA"
        : IsEpicGame ? "Epic"
        : IsUbisoftGame ? "Ubisoft"
        : IsXboxGame ? "Xbox"
        : IsBattleNetGame ? "Battle.net"
        : IsRockstarGame ? "Rockstar"
        : IsAmazonGame ? "Amazon"
        : IsItchGame ? "itch.io"
        : "Local";

    /// <summary>A playtime as the library and Game Details write it: "45m" under an hour, then hours to one decimal ("2.5h").</summary>
    public static string FormatPlaytime(long minutes) =>
        minutes < 60 ? $"{minutes}m" : $"{Math.Round(minutes / 60.0, 1):0.#}h";

    [JsonIgnore]
    public string PlaytimeDisplay
    {
        get
        {
            if (CumulativePlaytimeMinutes > 0)
                return $"{FormatPlaytime(CumulativePlaytimeMinutes)} played";

            // Steam sessions have recorded real playtime since 1.3.6, so a Steam game with
            // nothing recorded reads the same as every other platform.
            return "0 min played";
        }
    }

    [JsonIgnore]
    public string LastPlayedDisplay
    {
        get
        {
            if (!LastPlayed.HasValue)
                return "Never played";

            var dt = LastPlayed.Value.ToLocalTime();
            var diff = DateTime.Now - dt;

            if (diff.TotalDays < 1 && diff.TotalHours >= 0 && dt.Date == DateTime.Today)
                return $"Today, {dt:t}";

            if (diff.TotalDays < 2 && dt.Date == DateTime.Today.AddDays(-1))
                return $"Yesterday, {dt:t}";

            return dt.ToString("MMM d, yyyy");
        }
    }
}
