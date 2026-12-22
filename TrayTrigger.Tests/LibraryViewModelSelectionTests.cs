using System.IO;
using System.Windows.Input;
using TrayTrigger.Models;
using TrayTrigger.Services;
using TrayTrigger.ViewModels;

namespace TrayTrigger.Tests;

/// <summary>
/// Multi-select and batch editing in <see cref="LibraryViewModel"/>. The view model is built
/// for real, against a <see cref="StorageService"/> scoped to a temp folder so nothing touches
/// the user's library, and on an STA thread because it owns WPF collection views and the
/// hotkey listener's message-only window.
/// </summary>
public class LibraryViewModelSelectionTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "TrayTriggerTests", Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        try { Directory.Delete(_root, recursive: true); } catch { }
    }

    /// <summary>Runs the body on an STA thread and rethrows anything it throws.</summary>

    private LibraryViewModel CreateLibrary(params string[] gameNames)
    {
        var storage = new StorageService(Path.Combine(_root, "roaming"), Path.Combine(_root, "local"));
        var launcher = new ProcessLauncherService(
            storage,
            new PerformanceProfileService(storage),
            new GameScriptService(),
            new SteamScannerService(),
            new GogScannerService(),
            new EaScannerService(),
            new EpicScannerService(),
            new UbisoftScannerService(),
            new XboxScannerService(), new BattleNetScannerService());
        var settings = new AppSettings();
        var library = new LibraryViewModel(
            storage,
            new IconExtractorService(storage),
            launcher,
            new HotkeyManager(),
            new SteamMetadataService(),
            new SteamSearchService(),
            settings,
            getUseVerticalPosterArt: () => true,
            getSteamGridDbApiKeyOrNull: () => null);

        foreach (var name in gameNames)
        {
            library.Games.Add(library.CreateCardViewModel(new GameEntry
            {
                Name = name,
                Category = "Action",
                ExecutablePath = Path.Combine(_root, "games", name, "game.exe"),
            }));
        }
        library.RebuildCategories();
        return library;
    }

    private static GameCardViewModel Card(LibraryViewModel library, string name) =>
        library.Games.Single(c => c.Name == name);

    [Fact]
    public void CtrlClick_TogglesCards_AndHintAppearsAtTwo() => StaThread.Run(() =>
    {
        var library = CreateLibrary("Alpha", "Bravo", "Charlie");

        Card(library, "Alpha").ToggleSelectCommand.Execute(null);
        Assert.Equal(1, library.SelectedCount);
        Assert.True(library.HasSelection);
        Assert.Equal(string.Empty, library.SelectionHint);

        Card(library, "Bravo").ToggleSelectCommand.Execute(null);
        Assert.Equal(2, library.SelectedCount);
        Assert.Equal("2 selected - right-click one for batch actions", library.SelectionHint);

        Card(library, "Alpha").ToggleSelectCommand.Execute(null);
        Assert.Equal(1, library.SelectedCount);
        Assert.False(Card(library, "Alpha").IsSelected);
        Assert.True(Card(library, "Bravo").IsSelected);
    });

    [Fact]
    public void ShiftClick_SelectsRangeFromAnchor() => StaThread.Run(() =>
    {
        var library = CreateLibrary("Alpha", "Bravo", "Charlie", "Delta");

        Card(library, "Bravo").ToggleSelectCommand.Execute(null);
        Card(library, "Delta").RangeSelectCommand.Execute(null);

        Assert.False(Card(library, "Alpha").IsSelected);
        Assert.True(Card(library, "Bravo").IsSelected);
        Assert.True(Card(library, "Charlie").IsSelected);
        Assert.True(Card(library, "Delta").IsSelected);
        Assert.Equal(3, library.SelectedCount);
    });

    [Fact]
    public void SelectAll_SkipsHiddenGames_AndFilterChangeClears() => StaThread.Run(() =>
    {
        var library = CreateLibrary("Alpha", "Bravo", "Charlie");
        Card(library, "Charlie").Game.IsHidden = true;
        library.RebuildCategories();
        library.FilteredGames.Refresh();

        library.SelectAllVisible();
        Assert.Equal(2, library.SelectedCount);
        Assert.False(Card(library, "Charlie").IsSelected);

        library.SearchText = "zzz";
        Assert.Equal(0, library.SelectedCount);
        Assert.False(library.HasSelection);
    });

    /// <summary>
    /// The selection bar (UX-06) acts on exactly the selection. A search that narrows the view
    /// clears it, so a game that scrolled out of the filter can never be changed unseen; a new
    /// selection made under the search is all the batch action touches.
    /// </summary>
    [Fact]
    public void BatchAfterSearch_TouchesOnlyTheNewSelection() => StaThread.Run(() =>
    {
        var library = CreateLibrary("Alpha", "Bravo", "Charlie");
        Card(library, "Alpha").ToggleSelectCommand.Execute(null);
        Card(library, "Charlie").ToggleSelectCommand.Execute(null);

        library.SearchText = "Bravo";
        Assert.False(library.HasSelection);

        Card(library, "Bravo").ToggleSelectCommand.Execute(null);
        library.BatchFavoriteCommand.Execute(null);

        Assert.True(Card(library, "Bravo").Game.IsFavorite);
        Assert.False(Card(library, "Alpha").Game.IsFavorite);
        Assert.False(Card(library, "Charlie").Game.IsFavorite);
    });

    [Fact]
    public void CategoryTabChange_ClearsSelection() => StaThread.Run(() =>
    {
        var library = CreateLibrary("Alpha", "Bravo");
        Card(library, "Alpha").ToggleSelectCommand.Execute(null);
        Assert.True(library.HasSelection);

        library.SelectedCategory = LibraryConstants.FavoritesCategory;
        Assert.False(library.HasSelection);
    });

    [Fact]
    public void ClearSelectionCommand_EmptiesTheSelection() => StaThread.Run(() =>
    {
        var library = CreateLibrary("Alpha", "Bravo");
        library.SelectAllVisible();
        library.ClearSelectionCommand.Execute(null);
        Assert.Equal(0, library.SelectedCount);
    });

    [Fact]
    public void PlainClick_ClearsSelection() => StaThread.Run(() =>
    {
        var library = CreateLibrary("Alpha", "Bravo");
        library.SelectAllVisible();
        Assert.Equal(2, library.SelectedCount);

        library.ClearSelection();
        Assert.Equal(0, library.SelectedCount);
        Assert.All(library.Games, c => Assert.False(c.IsSelected));
    });

    [Fact]
    public void BatchFavorite_AddsThenRemoves_WithFlippingLabel() => StaThread.Run(() =>
    {
        var library = CreateLibrary("Alpha", "Bravo", "Charlie");
        Card(library, "Alpha").ToggleSelectCommand.Execute(null);
        Card(library, "Bravo").ToggleSelectCommand.Execute(null);

        Assert.Equal("Add to Favorites", library.BatchFavoriteLabel);
        Assert.False(library.BatchAllFavorite);

        library.BatchFavoriteCommand.Execute(null);
        Assert.True(Card(library, "Alpha").Game.IsFavorite);
        Assert.True(Card(library, "Bravo").Game.IsFavorite);
        Assert.False(Card(library, "Charlie").Game.IsFavorite);
        Assert.Equal("Remove from Favorites", library.BatchFavoriteLabel);
        Assert.True(library.BatchAllFavorite);
        Assert.Equal(2, library.SelectedCount); // favorites keep the selection

        library.BatchFavoriteCommand.Execute(null);
        Assert.False(Card(library, "Alpha").Game.IsFavorite);
        Assert.False(Card(library, "Bravo").Game.IsFavorite);
    });

    [Fact]
    public void BatchHide_HidesAll_ClearsSelection_AndLeavesTheAllTab() => StaThread.Run(() =>
    {
        var library = CreateLibrary("Alpha", "Bravo", "Charlie");
        Card(library, "Alpha").ToggleSelectCommand.Execute(null);
        Card(library, "Bravo").ToggleSelectCommand.Execute(null);
        Assert.Equal("Hide", library.BatchHideLabel);

        library.BatchHideCommand.Execute(null);

        Assert.True(Card(library, "Alpha").Game.IsHidden);
        Assert.True(Card(library, "Bravo").Game.IsHidden);
        Assert.False(Card(library, "Charlie").Game.IsHidden);
        Assert.Equal(0, library.SelectedCount);
        Assert.Single(library.FilteredGames.Cast<GameCardViewModel>());
        Assert.Contains(LibraryConstants.HiddenCategory, library.Categories);
    });

    [Fact]
    public void ApplyCategoryToMany_SetsCategory_AndRegistersIt() => StaThread.Run(() =>
    {
        var library = CreateLibrary("Alpha", "Bravo", "Charlie");
        var cards = new List<GameCardViewModel> { Card(library, "Alpha"), Card(library, "Charlie") };

        library.ApplyCategoryToMany(cards, "  Strategy ");

        Assert.Equal("Strategy", Card(library, "Alpha").Category);
        Assert.Equal("Strategy", Card(library, "Charlie").Category);
        Assert.Equal("Action", Card(library, "Bravo").Category);
        Assert.Contains("Strategy", library.Categories);
    });

    [Fact]
    public void BatchProfile_SetsTier_AndChecksOnlyWhenShared() => StaThread.Run(() =>
    {
        var library = CreateLibrary("Alpha", "Bravo");
        library.SelectAllVisible();
        Assert.True(library.BatchProfileIsOff);

        library.BatchSetProfileCommand.Execute(PerformanceProfileMode.Aggressive);
        Assert.All(library.Games, c => Assert.Equal(PerformanceProfileMode.Aggressive, c.Game.PerformanceProfile));
        Assert.True(library.BatchProfileIsAggressive);
        Assert.False(library.BatchProfileIsOff);

        Card(library, "Alpha").Game.PerformanceProfile = PerformanceProfileMode.Optimized;
        library.SetCardSelected(Card(library, "Alpha"), true); // re-evaluates
        Assert.Null(library.BatchProfile);
        Assert.False(library.BatchProfileIsAggressive);
        Assert.False(library.BatchProfileIsOptimized);
    });

    [Fact]
    public void BatchRemove_RemovesConfirmedCards_AndUndoRestoresOrder() => StaThread.Run(() =>
    {
        var library = CreateLibrary("Alpha", "Bravo", "Charlie", "Delta");
        List<GameCardViewModel>? asked = null;
        library.ConfirmBatchRemove = cards => { asked = cards; return true; };
        Card(library, "Alpha").ToggleSelectCommand.Execute(null);
        Card(library, "Charlie").ToggleSelectCommand.Execute(null);

        library.BatchRemoveCommand.Execute(null);

        Assert.NotNull(asked);
        Assert.Equal(2, asked!.Count);
        Assert.Equal(new[] { "Bravo", "Delta" }, library.Games.Select(c => c.Name));
        Assert.True(library.IsUndoToastVisible);
        Assert.Equal(0, library.SelectedCount);
        Assert.True(File.Exists(Path.Combine(_root, "roaming", "games.json")));

        library.UndoRemove();
        Assert.Equal(new[] { "Alpha", "Bravo", "Charlie", "Delta" }, library.Games.Select(c => c.Name));
        Assert.False(library.IsUndoToastVisible);
    });

    [Fact]
    public void DismissingTheUndoToast_EndsTheWindow_SoUndoPutsNothingBack() => StaThread.Run(() =>
    {
        var library = CreateLibrary("Alpha", "Bravo");
        library.ConfirmBatchRemove = _ => true;
        Card(library, "Alpha").ToggleSelectCommand.Execute(null);
        library.BatchRemoveCommand.Execute(null);

        library.DismissUndoToastCommand.Execute(null);
        library.UndoRemove();

        Assert.Equal(new[] { "Bravo" }, library.Games.Select(c => c.Name));
        Assert.False(library.IsUndoToastVisible);
    });

    [Fact]
    public void BatchRemove_DeclinedConfirmation_ChangesNothing() => StaThread.Run(() =>
    {
        var library = CreateLibrary("Alpha", "Bravo");
        library.ConfirmBatchRemove = _ => false;
        library.SelectAllVisible();

        library.BatchRemoveCommand.Execute(null);

        Assert.Equal(2, library.Games.Count);
        Assert.Equal(2, library.SelectedCount);
        Assert.False(library.IsUndoToastVisible);
    });

    /// <summary>Showcase's strip: Ctrl and Shift+click select and leave the banner's game; a plain click is left to pick a game.</summary>
    [Fact]
    public void Showcase_CtrlAndShiftClickSelect_AndTheBannerKeepsItsGame() => StaThread.Run(() =>
    {
        var library = CreateLibrary("Alpha", "Bravo", "Charlie", "Delta");
        library.Showcase.Current = Card(library, "Bravo");

        Assert.False(library.SelectFromShowcase(Card(library, "Alpha"), ModifierKeys.None));
        Assert.False(library.HasSelection);

        // Nothing Ctrl+clicked yet: from the game the banner is for.
        Assert.True(library.SelectFromShowcase(Card(library, "Delta"), ModifierKeys.Shift));
        Assert.Equal(["Bravo", "Charlie", "Delta"], library.Games.Where(c => c.IsSelected).Select(c => c.Name));
        Assert.True(library.SelectFromShowcase(Card(library, "Charlie"), ModifierKeys.Control));
        Assert.Equal(["Bravo", "Delta"], library.Games.Where(c => c.IsSelected).Select(c => c.Name));
        Assert.Equal("Bravo", library.Showcase.Current?.Name);
        library.ClearSelection();
        library.SelectFromShowcase(Card(library, "Alpha"), ModifierKeys.Control);
        Assert.Equal("1 game selected", library.SelectionSummary);

        // The banner's Play plays its game, dropping the selection a card wouldn't launch against.
        library.Showcase.Playing!();
        Assert.False(library.HasSelection);
    });

    [Fact]
    public void BatchCopySettings_CopiesToTheRest_WithOneUndo() => StartupSmokeTests.WithAppResources(app =>
    {
        var library = CreateLibrary("Alpha", "Bravo", "Charlie");
        var (alpha, bravo, charlie) = (Card(library, "Alpha").Game, Card(library, "Bravo").Game, Card(library, "Charlie").Game);
        alpha.PerformanceProfile = PerformanceProfileMode.Aggressive;
        alpha.Hdr = HdrMode.On;
        bravo.Hdr = HdrMode.Off;
        library.SelectAllVisible();
        var dialogs = new FakeDialogHost { CopySettingsAnswer = true, InCopySettings = box => box.Selected = box.Games.Single(g => g.Game == alpha) };
        using var _ = DialogHost.Use(dialogs);

        library.BatchCopySettingsCommand.Execute(null);

        Assert.Equal("Copy Settings to 3 Games", dialogs.LastCopySettings!.Title);
        Assert.All(new[] { alpha, bravo, charlie }, g => Assert.Equal((PerformanceProfileMode.Aggressive, HdrMode.On), (g.PerformanceProfile, g.Hdr)));
        Assert.Equal("Copied settings from Alpha to 2 games", library.UndoToastMessage);
        Assert.Equal(3, library.SelectedCount);

        library.UndoRemoveCommand.Execute(null);
        Assert.Equal((PerformanceProfileMode.Off, HdrMode.Off), (bravo.PerformanceProfile, bravo.Hdr));
        Assert.Equal(PerformanceProfileMode.Off, charlie.PerformanceProfile);
        Assert.Equal(PerformanceProfileMode.Aggressive, alpha.PerformanceProfile);
    });

    [Fact]
    public void BatchResetSettings_AsksOnce_AndOneUndoPutsAllBack() => StartupSmokeTests.WithAppResources(app =>
    {
        var library = CreateLibrary("Alpha", "Bravo", "Charlie");
        var games = library.Games.Select(c => c.Game).ToList();
        games[0].RunAsAdmin = true;
        games[1].Hdr = HdrMode.On;
        library.SelectAllVisible();
        using var _ = DialogHost.Use(new FakeDialogHost());

        library.BatchResetSettingsCommand.Execute(null);
        Assert.False(games[0].RunAsAdmin);
        Assert.NotEqual(HdrMode.On, games[1].Hdr);
        Assert.StartsWith("Reset to defaults · ", library.UndoToastMessage);

        library.UndoRemoveCommand.Execute(null);
        Assert.True(games[0].RunAsAdmin);
        Assert.Equal(HdrMode.On, games[1].Hdr);
    });

    /// <summary>A batch change that takes a game out of the view takes it out of the selection, so Remove is only for games on screen.</summary>
    [Fact]
    public void AGameABatchChangeFiltersOut_LeavesTheSelection() => StaThread.Run(() =>
    {
        var library = CreateLibrary("Alpha", "Bravo", "Charlie");
        Card(library, "Alpha").Game.IsFavorite = Card(library, "Bravo").Game.IsFavorite = true;
        library.SelectCategoryTab(LibraryConstants.FavoritesCategory);
        library.SelectAllVisible();
        Assert.Equal(2, library.SelectedCount);

        library.BatchFavoriteCommand.Execute(null);

        Assert.Equal(0, library.SelectedCount);
        Assert.False(library.HasSelection);
    });

    /// <summary>A batch that changed only one game is undone as it was recorded: one entry, not the game's own set.</summary>
    [Fact]
    public void BatchReset_OfOneChangedGame_IsUndoneAsABatch() => StartupSmokeTests.WithAppResources(app =>
    {
        var library = CreateLibrary("Alpha", "Bravo");
        Card(library, "Alpha").Game.PerformanceProfile = PerformanceProfileMode.Aggressive;
        Card(library, "Bravo").Game.PerformanceProfile = new AppSettings().NewGameProfile;
        library.SelectAllVisible();
        using var _ = DialogHost.Use(new FakeDialogHost());
        library.BatchResetSettingsCommand.Execute(null);

        library.UndoRemoveCommand.Execute(null);

        Assert.Equal(PerformanceProfileMode.Aggressive, Card(library, "Alpha").Game.PerformanceProfile);
        Assert.Equal("The settings of 1 game are back as they were.", library.StatusMessage);
    });

    /// <summary>Reset Settings keeps what a start would otherwise act on again: one-time upgrades, prompts seen, and What's New.</summary>
    [Fact]
    public void ResetSettings_KeepsEveryOneTimeFlag()
    {
        var oneTime = typeof(AppSettings).GetProperties().Select(p => p.Name)
            .Where(n => n.StartsWith("HasTurnedOn", StringComparison.Ordinal) || n.StartsWith("HasSeen", StringComparison.Ordinal)
                || n.StartsWith("WhatsNew", StringComparison.Ordinal) || n.StartsWith("AutoBackupAttempt", StringComparison.Ordinal)
                || n.EndsWith("PanelWidth", StringComparison.Ordinal)).ToList();
        Assert.Contains("HasTurnedOnSmartSearchFor230", oneTime);
        Assert.Subset(SettingsViewModel.KeptByReset, oneTime.ToHashSet());
    }
}
