using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using TrayTrigger.Models;
using TrayTrigger.Services;
using TrayTrigger.Views;

namespace TrayTrigger.ViewModels;

/// <summary>
/// Every dialog a view model opens: the message boxes (a yes/no, a remove/delete confirmation, a three-way choice, a
/// note or a warning) and the dialogs that ask for something (a name, a category, a match, games to add). View models
/// open them through <see cref="DialogHost.Current"/> instead of building windows, so dialogs open one way and a test
/// can answer them. Each answer is what the user chose, or null (false) when they cancelled.
/// A null owner means the dialog's own default: the main window when it's on screen.
/// </summary>
public interface IDialogHost
{
    bool Confirm(Window? owner, string title, string message, string detail = "", string confirmText = "Yes", string cancelText = "No");

    bool ConfirmDelete(Window? owner, string title, string message, string detail = "", string confirmText = "Remove", string cancelText = "Cancel");

    DialogResultOption PromptChoice(Window? owner, string title, string message, string detail,
        string primaryText, string secondaryText, string cancelText, DialogIconType iconType = DialogIconType.Delete);

    DialogResultOption PromptExitAction(Window? owner);

    bool PromptRestart(Window? owner, string detail);

    void ShowInfo(Window? owner, string title, string message, string detail = "");

    void ShowWarning(Window? owner, string title, string message, string detail = "");

    /// <summary>A one-line text box (Rename Game, Rename Tool, Link Steam App ID): the text typed, or null. A
    /// <paramref name="validate"/> problem shows under the box and keeps the dialog open.</summary>
    string? AskText(string title, string heading, string prompt, string initialValue, Window? owner = null, Func<string, string?>? validate = null);

    /// <summary>Change Category for several games or tools: the category picked or typed, or null.</summary>
    string? AskCategory(string subject, string initial, IEnumerable<string> categories, bool forTools = false, Window? owner = null);

    /// <summary>One game's or one tool's Change Category, as chips: the categories left ticked, or null.</summary>
    IReadOnlyList<string>? PickCategories(string subject, IReadOnlyList<string> current, IEnumerable<string> known,
        Func<string, string?>? validateNew, (string Source, IReadOnlyList<string> Genres)? storeGenres, Window? owner = null, bool forTools = false);

    /// <summary>Change Collections: what to add the games to and take them out of, or null.</summary>
    CollectionChanges? PickCollections(string heading, string prompt, IEnumerable<CollectionChoice> choices,
        Func<string, string?>? validateNew, string emptyText, string noneChosenText, Window? owner = null);

    /// <summary>Change Match: the listing picked, or null.</summary>
    MatchPickerHit? PickMatch(string title, string subtitle, string initialQuery, string? currentId,
        Func<string, CancellationToken, Task<MatchPickerResult>> search, string? attributionLabel = null, string? attributionUrl = null);

    /// <summary>Choose Game Executable: the executable picked, or null.</summary>
    GameCandidate? PickExecutable(string folderPath, List<GameCandidate> candidates, Window? owner = null);

    /// <summary>Add Games from Folder: the games ticked and whether to remember the folder, or null.</summary>
    FolderImportChoice? PickFolderGames(string folderPath, List<GameCandidate> candidates, Func<GameCandidate, bool> isAlreadyImported,
        bool isAlreadyScanLocation, Action<GameCandidate> onIgnoreCandidate, Window? owner = null);

    /// <summary>Copy Settings: true when Copy was pressed; what to copy is the view model's <see cref="CopySettingsViewModel.Choice"/>.</summary>
    bool PickSettingsToCopy(CopySettingsViewModel viewModel, Window? owner = null);

    /// <summary>Game Launchers Found: the launchers left on, or null when skipped.</summary>
    IReadOnlyList<DetectedLauncher>? PickLaunchers(List<DetectedLauncherOption> detected, Window? owner = null);

    /// <summary>Scan for Games' results, which add what the user ticks themselves.</summary>
    void ShowScanResults(MainViewModel main, List<DiscoveredSteamGame> steamGames, List<DiscoveredGogGame> gogGames, List<DiscoveredEaGame> eaGames,
        List<DiscoveredEpicGame> epicGames, List<DiscoveredUbisoftGame> ubisoftGames, List<DiscoveredXboxGame> xboxGames,
        List<DiscoveredBattleNetGame> battleNetGames, List<DiscoveredRockstarGame> rockstarGames, List<DiscoveredAmazonGame> amazonGames,
        List<DiscoveredItchGame> itchGames, List<GameCandidate> folderCandidates, Window? owner = null);

    /// <summary>Game Details, at the saved size: the size to remember when it closes.</summary>
    (double Width, double Height)? ShowGameDetails(GameDetailsViewModel viewModel, double? width, double? height, bool openMatchPicker);

    /// <summary>
    /// Edit Tool, which writes onto the tool: true when it was saved. With <paramref name="panel"/> (opened from a tool
    /// showcase) it slides in from the right as Game Details does, with Launch first; what was asked for is on it.
    /// </summary>
    bool EditTool(ToolEntry tool, IEnumerable<string> categories, IconExtractorService icons, bool showHotkey, IEnumerable<string>? collections,
        ToolEditPanel? panel = null);

    /// <summary>The theme editor: the saved theme's file, or null.</summary>
    string? EditTheme(ThemeEditorViewModel viewModel);

    /// <summary>Script Test Run's result.</summary>
    void ShowScriptTestResult(ScriptTestReport report);

    /// <summary>What's New, from About or after an update.</summary>
    void ShowWhatsNew(Window? owner, bool afterUpdate);

    /// <summary>Asks which part of a picture to keep; the cropped file, or null when cancelled.</summary>
    string? CropArt(string path, bool banner);

    /// <summary>An update is out: true when the user chose Remind Later.</summary>
    bool ShowUpdate(Window? owner, GitHubReleaseInfo release);
}

/// <summary>Change Collections' answer.</summary>
public sealed record CollectionChanges(IReadOnlyList<string> ToAdd, IReadOnlyList<string> ToRemove);

/// <summary>Add Games from Folder's answer.</summary>
public sealed record FolderImportChoice(List<GameCandidate> Games, bool RememberAsScanLocation);

/// <summary>
/// Edit Tool as the side panel over a tool showcase (Fullscreen mode's Apps tab, the Tools page's Showcase view), as Game
/// Details slides in over the Library: Launch first, LT/RT to the tool before or after.
/// </summary>
public sealed class ToolEditPanel
{
    /// <summary>Over a tool showcase: the side panel. False for the dialog, which has the same Launch, heart and ... .</summary>
    public bool AsSidePanel { get; init; } = true;

    /// <summary>The ... menu's Open File Location; null hides it (a Store app has no file).</summary>
    public Action? OpenFileLocation { get; set; }

    /// <summary>The ... menu's Remove from Tools: asks, removes, and says whether it did (Edit Tool then closes).</summary>
    public Func<bool>? Remove { get; set; }

    /// <summary>It follows LT/RT from the tool before or after: already in place, with no slide.</summary>
    public bool OpenInPlace { get; init; }

    /// <summary>Whether there is a tool before (-1) or after (1).</summary>
    public Func<int, bool>? CanStep { get; init; }

    /// <summary>The Desktop window's panel width, last dragged to; shared with Game Details'.</summary>
    public double? PanelWidth { get; set; }

    /// <summary>LT/RT closed it for the tool before (-1) or after (1).</summary>
    public int StepRequested { get; set; }

    /// <summary>Launch was pressed: the tool starts once the panel has closed.</summary>
    public bool LaunchRequested { get; set; }
}

/// <summary>
/// Where view models find the <see cref="IDialogHost"/>: the app's own dialogs. Tests answer them instead: the test
/// assembly sets <see cref="Default"/> to a host that answers yes and types nothing, and a test that needs other answers
/// wraps its code in <see cref="Use"/>, which holds only for that test's own flow, so tests running side by side don't
/// see each other's answers.
/// </summary>
public static class DialogHost
{
    private static readonly AsyncLocal<IDialogHost?> s_scoped = new();

    internal static IDialogHost Default { get; set; } = new ModernDialogHost();

    public static IDialogHost Current => s_scoped.Value ?? Default;

    /// <summary>For a test: <paramref name="host"/> answers this flow's dialogs until the result is disposed.</summary>
    internal static IDisposable Use(IDialogHost host)
    {
        var previous = s_scoped.Value;
        s_scoped.Value = host;
        return new Restore(previous);
    }

    private sealed class Restore(IDialogHost? previous) : IDisposable
    {
        public void Dispose() => s_scoped.Value = previous;
    }
}
