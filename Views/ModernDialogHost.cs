using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using System.Linq;
using System.Windows;
using TrayTrigger.Models;
using TrayTrigger.Services;
using TrayTrigger.ViewModels;

namespace TrayTrigger.Views;

/// <summary>The app's <see cref="IDialogHost"/>: ModernDialog's message boxes and TrayTrigger's own dialogs.</summary>
public sealed class ModernDialogHost : IDialogHost
{
    public bool Confirm(Window? owner, string title, string message, string detail = "", string confirmText = "Yes", string cancelText = "No") =>
        ModernDialog.Confirm(owner, title, message, detail, confirmText, cancelText);

    public bool ConfirmDelete(Window? owner, string title, string message, string detail = "", string confirmText = "Remove", string cancelText = "Cancel") =>
        ModernDialog.ConfirmDelete(owner, title, message, detail, confirmText, cancelText);

    public DialogResultOption PromptChoice(Window? owner, string title, string message, string detail,
        string primaryText, string secondaryText, string cancelText, DialogIconType iconType = DialogIconType.Delete) =>
        ModernDialog.PromptChoice(owner, title, message, detail, primaryText, secondaryText, cancelText, iconType);

    public DialogResultOption PromptExitAction(Window? owner) => ModernDialog.PromptExitAction(owner);

    public bool PromptRestart(Window? owner, string detail) => ModernDialog.PromptRestart(owner, detail);

    public void ShowInfo(Window? owner, string title, string message, string detail = "") =>
        ModernDialog.ShowInfo(owner, title, message, detail);

    public void ShowWarning(Window? owner, string title, string message, string detail = "") =>
        ModernDialog.ShowWarning(owner, title, message, detail);

    public string? AskText(string title, string heading, string prompt, string initialValue, Window? owner = null, Func<string, string?>? validate = null)
    {
        var dialog = Owned(new QuickInputDialog(title, heading, prompt, initialValue) { Validate = validate }, owner);
        return dialog.ShowDialog() == true ? dialog.ResultValue : null;
    }

    public string? AskCategory(string subject, string initial, IEnumerable<string> categories, bool forTools = false, Window? owner = null)
    {
        var dialog = Owned(QuickInputDialog.ChangeCategory(subject, initial, categories, forTools), owner);
        return dialog.ShowDialog() == true ? dialog.ResultValue : null;
    }

    public IReadOnlyList<string>? PickCategories(string subject, IReadOnlyList<string> current, IEnumerable<string> known,
        Func<string, string?>? validateNew, (string Source, IReadOnlyList<string> Genres)? storeGenres, Window? owner = null, bool forTools = false)
    {
        var dialog = Owned(CollectionsDialog.ForCategories(subject, current, known, validateNew, storeGenres, forTools), owner);
        return dialog.ShowDialog() == true ? dialog.Ticked : null;
    }

    public CollectionChanges? PickCollections(string heading, string prompt, IEnumerable<CollectionChoice> choices,
        Func<string, string?>? validateNew, string emptyText, string noneChosenText, Window? owner = null)
    {
        var dialog = Owned(new CollectionsDialog(heading, prompt, choices, validateNew, emptyText: emptyText, noneChosenText: noneChosenText), owner);
        return dialog.ShowDialog() == true ? new CollectionChanges(dialog.ToAdd, dialog.ToRemove) : null;
    }

    public MatchPickerHit? PickMatch(string title, string subtitle, string initialQuery, string? currentId,
        Func<string, CancellationToken, Task<MatchPickerResult>> search, string? attributionLabel = null, string? attributionUrl = null)
    {
        var dialog = new GameMatchPickerDialog(title, subtitle, initialQuery, currentId, search, attributionLabel, attributionUrl);
        return dialog.ShowDialog() == true ? dialog.SelectedHit : null;
    }

    public GameCandidate? PickExecutable(string folderPath, List<GameCandidate> candidates, Window? owner = null)
    {
        var dialog = Owned(new GameCandidatePickerDialog(folderPath, candidates), owner);
        return dialog.ShowDialog() == true ? dialog.SelectedCandidate : null;
    }

    public FolderImportChoice? PickFolderGames(string folderPath, List<GameCandidate> candidates, Func<GameCandidate, bool> isAlreadyImported,
        bool isAlreadyScanLocation, Action<GameCandidate> onIgnoreCandidate, Window? owner = null)
    {
        var dialog = Owned(new FolderBatchImportDialog(folderPath, candidates, isAlreadyImported, isAlreadyScanLocation, onIgnoreCandidate), owner);
        return dialog.ShowDialog() == true ? new FolderImportChoice(dialog.SelectedGames, dialog.RememberAsScanLocation) : null;
    }

    /// <summary>Over the window it was asked from (Game Details, or the Library) when no owner is given.</summary>
    public bool PickSettingsToCopy(CopySettingsViewModel viewModel, Window? owner = null) =>
        Owned(new CopySettingsDialog(viewModel), owner ?? Application.Current?.Windows.OfType<Window>().FirstOrDefault(w => w.IsActive) ?? WindowHelper.ActiveOwner())
            .ShowDialog() == true;

    public IReadOnlyList<DetectedLauncher>? PickLaunchers(List<DetectedLauncherOption> detected, Window? owner = null)
    {
        var dialog = Owned(new LauncherDetectionDialog(detected), owner);
        return dialog.ShowDialog() == true && dialog.Confirmed ? dialog.EnabledLaunchers : null;
    }

    public void ShowScanResults(MainViewModel main, List<DiscoveredSteamGame> steamGames, List<DiscoveredGogGame> gogGames, List<DiscoveredEaGame> eaGames,
        List<DiscoveredEpicGame> epicGames, List<DiscoveredUbisoftGame> ubisoftGames, List<DiscoveredXboxGame> xboxGames,
        List<DiscoveredBattleNetGame> battleNetGames, List<DiscoveredRockstarGame> rockstarGames, List<DiscoveredAmazonGame> amazonGames,
        List<DiscoveredItchGame> itchGames, List<GameCandidate> folderCandidates, Window? owner = null)
    {
        Owned(new ScanForGamesDialog(main, steamGames, gogGames, eaGames, epicGames, ubisoftGames, xboxGames, battleNetGames,
            rockstarGames, amazonGames, itchGames, folderCandidates), owner).ShowDialog();
    }

    public (double Width, double Height)? ShowGameDetails(GameDetailsViewModel viewModel, double? width, double? height, bool openMatchPicker)
    {
        var dialog = new GameDetailsDialog(viewModel) { Owner = WindowHelper.ActiveOwner() };
        dialog.ApplySavedSize(width, height);
        if (openMatchPicker) dialog.OpenMatchPickerWhenReady();
        dialog.ShowDialog();
        return dialog.SizeToRemember;
    }

    public bool EditTool(ToolEntry tool, IEnumerable<string> categories, IconExtractorService icons, bool showHotkey, IEnumerable<string>? collections,
        ToolEditPanel? panel = null)
    {
        var dialog = new ToolEditDialog(tool, categories, icons, showHotkey, collections, panel);
        dialog.ShowDialog();
        return dialog.Saved;
    }

    public string? EditTheme(ThemeEditorViewModel viewModel)
    {
        var dialog = new ThemeEditDialog(viewModel);
        return dialog.ShowDialog() == true ? dialog.SavedPath : null;
    }

    public void ShowScriptTestResult(ScriptTestReport report) => new ScriptTestResultDialog(report).ShowDialog();

    public void ShowWhatsNew(Window? owner, bool afterUpdate) => WhatsNewDialog.ShowFor(owner, afterUpdate);

    public string? CropArt(string path, bool banner) => CropArtDialog.Show(path, banner);
    public bool ShowUpdate(Window? owner, GitHubReleaseInfo release) => UpdateDialog.ShowUpdateDialog(owner, release);

    /// <summary>Each dialog sits on the main window when it's on screen (its constructor's default); an owner given replaces that.</summary>
    private static T Owned<T>(T dialog, Window? owner) where T : Window
    {
        if (owner != null) dialog.Owner = owner;
        return dialog;
    }
}
