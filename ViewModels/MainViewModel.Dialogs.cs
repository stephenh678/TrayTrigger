using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using TrayTrigger.Models;
using TrayTrigger.Services;

namespace TrayTrigger.ViewModels;

/// <summary>
/// The dialogs the Library and importing ask for (Rename, Change Category, Collections, Link Steam App ID, Choose Game
/// Executable, Add Games from Folder, Game Launchers Found, Scan for Games' results), opened through
/// <see cref="DialogHost.Current"/> on the main window, and what each answer does.
/// </summary>
public partial class MainViewModel
{
    /// <summary>These dialogs sit on the main window, as they did when the window opened them itself.</summary>
    private static Window? MainWindowOwner => Application.Current?.MainWindow;

    private void WireDialogs()
    {
        Library.RequestEditGameDialog += OpenEditGame;
        Library.RequestQuickRename += AskRename;
        Library.RequestQuickCategory += AskCategory;
        Library.RequestBatchCategory += AskBatchCategory;
        Library.RequestCollections += AskCollections;
        Library.RequestEditSteamAppId += AskSteamAppId;

        Import.RequestScanResultsPicker += (steamGames, gogGames, eaGames, epicGames, ubisoftGames, xboxGames, battleNetGames, rockstarGames, amazonGames, itchGames, folderCandidates) =>
            DialogHost.Current.ShowScanResults(this, steamGames, gogGames, eaGames, epicGames, ubisoftGames, xboxGames, battleNetGames,
                rockstarGames, amazonGames, itchGames, folderCandidates, MainWindowOwner);
        Import.RequestLauncherDetectionPrompt += AskLaunchers;
        Import.RequestCandidatePicker += AskExecutable;
        Import.RequestFolderBatchImport += AskFolderGames;
    }

    /// <summary>Edit, from the card menu, the tray or Activity: the game's page, on its Settings tab.</summary>
    private void OpenEditGame(GameCardViewModel card) => Library.OpenGameDetails(card, startOnSettings: true);

    /// <summary>
    /// The first press of Scan for Games, when a launcher's own scanner found an installed game: the user confirms which
    /// launchers TrayTrigger should manage, and the real scan runs. Closing or skipping does nothing more, since the
    /// prompt is already marked seen and every later press just scans.
    /// </summary>
    private void AskLaunchers(List<DetectedLauncherOption> detected)
    {
        var enabled = DialogHost.Current.PickLaunchers(detected, MainWindowOwner);
        if (enabled != null)
        {
            // Applied through SettingsVM (not ImportCoordinator) so the toggles' own setters fire property-changed and
            // Settings > Launchers' checkboxes don't show a stale value - see
            // ImportCoordinator.CompleteFirstTimeLauncherDetection's doc comment. Confirming with nothing ticked is
            // honoured too (every probed launcher off), and reported, instead of being treated as a silent skip.
            SettingsVM.ApplyDetectedLauncherChoices(enabled, Import.LastProbedLaunchers);
            Import.CompleteFirstTimeLauncherDetection(anyLauncherEnabled: enabled.Count > 0);
        }
        else
        {
            Import.SkipFirstTimeLauncherDetection();
        }
    }

    private void AskExecutable(string folderPath, List<GameCandidate> candidates)
    {
        if (DialogHost.Current.PickExecutable(folderPath, candidates, MainWindowOwner) is { } picked)
        {
            AddCandidate(picked);
        }
    }

    private void AskFolderGames(string folderPath, List<GameCandidate> candidates)
    {
        var existingPaths = new HashSet<string>(Games.Select(g => g.Game.ExecutablePath), StringComparer.OrdinalIgnoreCase);
        // "Already in library" by exe path for a local candidate, by platform ID for one that resolved to a launcher
        // game (a Steam entry's ExecutablePath is a steam:// URL, so the path comparison alone would pre-select every
        // already-imported Steam game).
        var choice = DialogHost.Current.PickFolderGames(folderPath, candidates,
            isAlreadyImported: c => existingPaths.Contains(c.ExePath) || Library.IsPlatformGameInLibrary(c.Platform),
            IsScanLocation(folderPath),
            onIgnoreCandidate: IgnoreCandidate,
            MainWindowOwner);
        if (choice == null || choice.Games.Count == 0) return;

        ImportBatchGames(choice.Games);
        if (choice.RememberAsScanLocation)
        {
            AddManualScanLocationIfNew(folderPath);
        }
    }

    private void AskRename(GameCardViewModel card)
    {
        string? name = DialogHost.Current.AskText("Rename Game", "Rename Game", $"Type a new title for \"{card.Name}\":", card.Name, MainWindowOwner,
            validate: typed => typed.Length == 0 ? "Type a title for the game." : null);
        if (!string.IsNullOrWhiteSpace(name))
        {
            ApplyRename(card, name);
        }
    }

    /// <summary>Categories a game can be put in: the library's category tabs minus All, Favorites and Hidden, which are
    /// views rather than categories.</summary>
    private IEnumerable<string> AssignableCategories() =>
        Categories.Where(c => c is not (LibraryConstants.AllCategory or LibraryConstants.FavoritesCategory or LibraryConstants.HiddenCategory));

    /// <summary>One game's Change Category: its categories as chips, any number, the first one first.</summary>
    private void AskCategory(GameCardViewModel card)
    {
        var ticked = DialogHost.Current.PickCategories($"\"{card.Name}\"", LibraryConstants.CategoriesOf(card.Game),
            AssignableCategories(), Library.ValidateNewCategoryName, StoreGenres.For(card.Game), MainWindowOwner);
        if (ticked != null)
        {
            Library.ApplyCategories(card, ticked);
        }
    }

    private void AskBatchCategory(List<GameCardViewModel> cards)
    {
        // One game selected is one game: its own Change Category, with its extra categories.
        if (cards.Count == 1)
        {
            AskCategory(cards[0]);
            return;
        }
        // Pre-fill only when every selected game already shares one category.
        string initial = cards.Select(c => c.Category).Distinct(StringComparer.OrdinalIgnoreCase).Count() == 1 ? cards[0].Category : string.Empty;
        string? category = DialogHost.Current.AskCategory($"the {cards.Count} selected games", initial, AssignableCategories(), owner: MainWindowOwner);
        if (category != null)
        {
            ApplyCategoryToMany(cards, category);
        }
    }

    private void AskCollections(List<GameCardViewModel> cards)
    {
        string prompt = cards.Count == 1
            ? $"Pick a collection for \"{cards[0].Name}\", or type a new one, and press Add."
            : $"Pick a collection for the {cards.Count} selected games, or type a new one, and press Add. A collection left as it is changes nothing.";
        var changes = DialogHost.Current.PickCollections("Change Collections", prompt, Library.BuildCollectionChoices(cards),
            Library.ValidateNewCollectionName,
            emptyText: "No collections yet. Type a name in the box above and press Add to start one.",
            noneChosenText: cards.Count == 1 ? "Not in any collection." : "None of these games is in a collection yet.",
            MainWindowOwner);
        if (changes != null)
        {
            Library.ApplyCollections(cards, changes.ToAdd, changes.ToRemove);
        }
    }

    /// <summary>A collection chip's Rename...: the new name, checked under the box before anything changes.</summary>
    public void AskRenameCollection(string name)
    {
        string? newName = DialogHost.Current.AskText("Rename Collection", "Rename Collection", $"Type a new name for \"{name}\":", name, MainWindowOwner,
            validate: typed => Library.RenameCollectionProblem(name, typed));
        if (newName != null) Library.RenameCollection(name, newName);
    }

    /// <summary>A collection chip's Delete Collection: asks first, naming the tools limited to it, which lose it too.</summary>
    public void AskDeleteCollection(string name)
    {
        var tools = Tools.ToolsLimitedTo(name);
        string detail = "The games stay in your library; they are only taken out of this collection.";
        if (tools.Count > 0)
        {
            detail += tools.Count == 1
                ? $" {tools[0]} is limited to it and will stop starting or closing with games, unless it has another collection."
                : $" {string.Join(", ", tools)} are limited to it and will stop starting or closing with games, unless they have another collection.";
        }
        if (DialogHost.Current.ConfirmDelete(MainWindowOwner, "Delete Collection", $"Delete the collection \"{name}\"?", detail,
                confirmText: "Delete", cancelText: "Cancel"))
        {
            Library.DeleteCollection(name);
        }
    }

    private void AskSteamAppId(GameCardViewModel card)
    {
        string? appId = DialogHost.Current.AskText(
            "Link Steam App ID",
            "Link Steam App ID",
            $"Type the Steam App ID for \"{card.Name}\":\n(Found in store.steampowered.com/app/<id>/ - does not require Steam to run)",
            card.Game.SteamAppId ?? "",
            MainWindowOwner,
            // Empty unlinks the game; anything else must be Steam's number for it.
            validate: typed => typed.Length == 0 || UrlProtocolHelper.IsValidSteamAppId(typed)
                ? null
                : "A Steam App ID is a number, like 1245620. Leave the box empty to unlink the game.");
        if (appId != null)
        {
            UpdateGameSteamAppIdAsync(card, appId).LogFailures("Library");
        }
    }
}
