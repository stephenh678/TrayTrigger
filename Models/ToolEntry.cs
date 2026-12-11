using System;
using System.Collections.Generic;
using TrayTrigger.Services;

namespace TrayTrigger.Models;

/// <summary>
/// A program in the Tools section (DLSS Swapper, Vortex, MSI Afterburner): a saved shortcut and
/// nothing more. Deliberately separate from <see cref="GameEntry"/> - a tool has no session,
/// performance profile, scripts, playtime, platform or metadata, and its categories never mix with
/// game categories. Stored in tools.json by <see cref="StorageService.SaveTools"/>.
/// </summary>
public class ToolEntry
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string Name { get; set; } = string.Empty;
    /// <summary>The program or script to start: a local .exe, .bat, .cmd or .ps1 (see <see cref="ToolCatalog.ValidateTarget"/>). Blank for a Store app.</summary>
    public string TargetPath { get; set; } = string.Empty;
    /// <summary>
    /// A Microsoft Store (packaged) app's Application User Model ID, "&lt;PackageFamilyName&gt;!&lt;AppId&gt;",
    /// or blank for a program. When set the tool is a Store app: it is started by shell activation
    /// (<see cref="PackagedAppActivator"/>), and <see cref="TargetPath"/>, <see cref="WorkingDirectory"/>
    /// and <see cref="RunAsAdmin"/> don't apply. See <see cref="ToolCatalog.ValidateAppId"/>.
    /// </summary>
    public string AppId { get; set; } = string.Empty;
    public string Arguments { get; set; } = string.Empty;
    /// <summary>Blank or missing means the target's own folder.</summary>
    public string WorkingDirectory { get; set; } = string.Empty;
    /// <summary>Start through the "runas" verb. Windows shows its own UAC prompt; TrayTrigger never intercepts it. Never set for a Store app.</summary>
    public bool RunAsAdmin { get; set; }
    /// <summary>A script only: run it with no console window, its output going to the log. Ignored for programs and Store apps.</summary>
    public bool HideWindow { get; set; }
    public string IconPath { get; set; } = string.Empty;
    public string Hotkey { get; set; } = string.Empty;
    /// <summary>A tools-only category, the tool's first; never shared with game categories.</summary>
    public string Category { get; set; } = LibraryConstants.Uncategorized;
    /// <summary>
    /// More categories the player added, after <see cref="Category"/>, as a game's ExtraCategories. The tool shows on
    /// each one's tab. Read through <see cref="ToolCatalog.CategoriesOf(ToolEntry)"/>, which drops repeats.
    /// </summary>
    public List<string> ExtraCategories { get; set; } = new();
    public bool IsFavorite { get; set; }
    /// <summary>Shown on the full-screen Library's Apps tab. Off by default: the person picks the tools that work from the couch.</summary>
    public bool ShowInFullScreen { get; set; }
    /// <summary>
    /// Started just before a game TrayTrigger launches, unless a copy is already running. A program
    /// only (<see cref="ToolCatalog.CanStartWithGames"/>); ignored for a script or a Store app.
    /// </summary>
    public bool StartWithGames { get; set; }
    /// <summary>
    /// With <see cref="StartWithGames"/>: once TrayTrigger has started the tool, the game waits
    /// <see cref="WaitBeforeGameSeconds"/> before it starts, for a tool that needs a moment to get
    /// ready. Afterburner starts RTSS, which hooks a game that opened before it was ready at the size
    /// of its splash window, and leaves its overlay in the wrong place. No wait when it was already running.
    /// </summary>
    public bool WaitBeforeGame { get; set; }
    /// <summary>See <see cref="WaitBeforeGame"/>; between <see cref="ToolCatalog.MinWaitSeconds"/> and <see cref="ToolCatalog.MaxWaitSeconds"/>.</summary>
    public int WaitBeforeGameSeconds { get; set; } = ToolCatalog.DefaultWaitSeconds;
    /// <summary>
    /// With <see cref="StartWithGames"/>: the copy TrayTrigger started is closed once the last game it
    /// launched has exited. A copy that was already running is never touched.
    /// </summary>
    public bool CloseAfterGames { get; set; }
    /// <summary>
    /// Closed just before a game TrayTrigger launches: every running copy, whoever opened it. For
    /// Discord, OneDrive or a browser that shouldn't be using memory and the graphics card while a game
    /// runs. A program only, like <see cref="StartWithGames"/>, and never together with it: Edit Tool
    /// unticks one when the other is ticked, and Start wins in a hand-edited tools.json
    /// (<see cref="ToolCatalog.ClosesForGames"/>).
    /// </summary>
    public bool CloseForGames { get; set; }
    /// <summary>
    /// With <see cref="CloseForGames"/>: a tool TrayTrigger closed is started again once the last game it
    /// launched has exited, unless it is running again by then.
    /// </summary>
    public bool ReopenAfterGames { get; set; }
    /// <summary>
    /// Limits <see cref="StartWithGames"/> and <see cref="CloseForGames"/> to games in one of these
    /// collections, by name. Empty (the default) means every game, as before. See
    /// <see cref="ToolCatalog.AppliesToGame"/>.
    /// </summary>
    public List<string> OnlyForCollections { get; set; } = new();
    /// <summary>When TrayTrigger last started the tool: from its card, the tray or its hotkey, or with a game (not when
    /// it reopens one it closed for a game). Null until then. For the Recently Used sort.</summary>
    public DateTime? LastUsedUtc { get; set; }
    /// <summary>When the tool was added to Tools. Null for one added before 2.0.0-beta.2, which has no record of it.
    /// For the Recently Added sort.</summary>
    public DateTime? AddedUtc { get; set; }
}
