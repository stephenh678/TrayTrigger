using System.Runtime.CompilerServices;
using System.Threading;
using System.Windows;
using TrayTrigger.Models;
using TrayTrigger.Services;
using TrayTrigger.ViewModels;
using TrayTrigger.Views;

namespace TrayTrigger.Tests;

/// <summary>
/// Answers the dialogs view models open through <see cref="DialogHost"/>, since a test has no window to show one in.
/// Every test gets one that says yes and types nothing (set once for the assembly below); a test that needs other
/// answers, or wants to see what was asked, makes its own and wraps its code in <c>using (DialogHost.Use(host))</c>.
/// </summary>
internal sealed class FakeDialogHost : IDialogHost
{
    [ModuleInitializer]
    internal static void AnswerEveryTestsDialogs() => DialogHost.Default = new FakeDialogHost();

    /// <summary>The answer to a yes/no or a remove/delete confirmation, from its title and question. Yes unless set.</summary>
    public Func<string, string, bool> Answer { get; set; } = (_, _) => true;

    /// <summary>What is typed into a text box, from the dialog's title. Null (cancelled) unless set.</summary>
    public Func<string, string?> Text { get; set; } = _ => null;

    /// <summary>Every confirmation shown: its title, question and the line under it.</summary>
    public List<(string Title, string Message, string Detail)> Asked { get; } = new();

    /// <summary>Every warning and note shown.</summary>
    public List<(string Title, string Message)> Shown { get; } = new();

    /// <summary>Problems a text box's check found in what was typed (the dialog would have stayed open).</summary>
    public List<string> Problems { get; } = new();

    public bool Confirm(Window? owner, string title, string message, string detail = "", string confirmText = "Yes", string cancelText = "No") => Ask(title, message, detail);

    public bool ConfirmDelete(Window? owner, string title, string message, string detail = "", string confirmText = "Remove", string cancelText = "Cancel") => Ask(title, message, detail);

    private bool Ask(string title, string message, string detail)
    {
        lock (Asked) Asked.Add((title, message, detail));
        return Answer(title, message);
    }

    public DialogResultOption PromptChoice(Window? owner, string title, string message, string detail, string primaryText, string secondaryText,
        string cancelText, DialogIconType iconType = DialogIconType.Delete) => Ask(title, message, detail) ? DialogResultOption.Primary : DialogResultOption.Cancel;

    public DialogResultOption PromptExitAction(Window? owner) => DialogResultOption.Cancel;

    public bool PromptRestart(Window? owner, string detail) => false;

    public void ShowInfo(Window? owner, string title, string message, string detail = "") { lock (Shown) Shown.Add((title, message)); }

    public void ShowWarning(Window? owner, string title, string message, string detail = "") { lock (Shown) Shown.Add((title, message)); }

    public string? AskText(string title, string heading, string prompt, string initialValue, Window? owner = null, Func<string, string?>? validate = null)
    {
        string? typed = Text(title);
        if (typed == null) return null;
        if (validate?.Invoke(typed.Trim()) is { } problem)
        {
            lock (Problems) Problems.Add(problem);
            return null;
        }
        return typed;
    }

    public string? AskCategory(string subject, string initial, IEnumerable<string> categories, bool forTools = false, Window? owner = null) => null;

    public IReadOnlyList<string>? PickCategories(string subject, IReadOnlyList<string> current, IEnumerable<string> known,
        Func<string, string?>? validateNew, (string Source, IReadOnlyList<string> Genres)? storeGenres, Window? owner = null, bool forTools = false)
        => PickCategoriesAnswer?.Invoke(current);

    /// <summary>What a test's Change Category (chips) answers, from the categories it opened with; null cancels.</summary>
    public Func<IReadOnlyList<string>, IReadOnlyList<string>?>? PickCategoriesAnswer { get; set; }

    public CollectionChanges? PickCollections(string heading, string prompt, IEnumerable<CollectionChoice> choices,
        Func<string, string?>? validateNew, string emptyText, string noneChosenText, Window? owner = null) => null;

    public MatchPickerHit? PickMatch(string title, string subtitle, string initialQuery, string? currentId,
        Func<string, CancellationToken, Task<MatchPickerResult>> search, string? attributionLabel = null, string? attributionUrl = null) => null;

    public GameCandidate? PickExecutable(string folderPath, List<GameCandidate> candidates, Window? owner = null) => null;

    public FolderImportChoice? PickFolderGames(string folderPath, List<GameCandidate> candidates, Func<GameCandidate, bool> isAlreadyImported,
        bool isAlreadyScanLocation, Action<GameCandidate> onIgnoreCandidate, Window? owner = null) => null;

    /// <summary>Copy Settings: what the box is answered with (Copy, with whatever it has ticked, or Cancel).</summary>
    public bool CopySettingsAnswer { get; set; }
    /// <summary>What the "player" does in the box before answering, such as unticking a line.</summary>
    public Action<CopySettingsViewModel>? InCopySettings { get; set; }
    public CopySettingsViewModel? LastCopySettings { get; private set; }
    public bool PickSettingsToCopy(CopySettingsViewModel viewModel, Window? owner = null)
    {
        LastCopySettings = viewModel;
        InCopySettings?.Invoke(viewModel);
        return CopySettingsAnswer;
    }

    public IReadOnlyList<DetectedLauncher>? PickLaunchers(List<DetectedLauncherOption> detected, Window? owner = null) => null;

    public void ShowScanResults(MainViewModel main, List<DiscoveredSteamGame> steamGames, List<DiscoveredGogGame> gogGames, List<DiscoveredEaGame> eaGames,
        List<DiscoveredEpicGame> epicGames, List<DiscoveredUbisoftGame> ubisoftGames, List<DiscoveredXboxGame> xboxGames,
        List<DiscoveredBattleNetGame> battleNetGames, List<DiscoveredRockstarGame> rockstarGames, List<DiscoveredAmazonGame> amazonGames,
        List<DiscoveredItchGame> itchGames, List<GameCandidate> folderCandidates, Window? owner = null) { }

    public (double Width, double Height)? ShowGameDetails(GameDetailsViewModel viewModel, double? width, double? height, bool openMatchPicker) => null;

    /// <summary>Edit Tool: what the test does in it (Launch or a step with LT/RT is set on the panel); true is a save.</summary>
    public Func<ToolEntry, ToolEditPanel?, bool>? OnEditTool { get; set; }
    public bool EditTool(ToolEntry tool, IEnumerable<string> categories, IconExtractorService icons, bool showHotkey, IEnumerable<string>? collections,
        ToolEditPanel? panel = null) => OnEditTool?.Invoke(tool, panel) ?? false;

    public string? EditTheme(ThemeEditorViewModel viewModel) => null;

    public void ShowScriptTestResult(ScriptTestReport report) { }

    public void ShowWhatsNew(Window? owner, bool afterUpdate) { }

    /// <summary>The cropped file a picture (path, banner) comes back as; null (cancelled) unless set.</summary>
    public Func<string, bool, string?> Crop { get; set; } = (_, _) => null;
    public string? CropArt(string path, bool banner) => Crop(path, banner);
    public bool ShowUpdate(Window? owner, GitHubReleaseInfo release) => false;
}
