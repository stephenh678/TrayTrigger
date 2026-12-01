using System.IO;
using System.Windows.Controls;
using TrayTrigger.Models;
using TrayTrigger.Services;
using TrayTrigger.ViewModels;
using TrayTrigger.Views;

namespace TrayTrigger.Tests;

/// <summary>
/// A game's extra categories: the first category stays what it was (set automatically, shown on the card, sort,
/// tray menu and Details List), and the player can add more. The game then shows on each one's tab and in search.
/// </summary>
public class ExtraCategoriesTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "TrayTriggerTests", Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        try { Directory.Delete(_root, recursive: true); } catch { }
    }

    private LibraryViewModel CreateLibrary()
    {
        var storage = new StorageService(Path.Combine(_root, "roaming"), Path.Combine(_root, "local"));
        var launcher = new ProcessLauncherService(storage, new PerformanceProfileService(storage), new GameScriptService(),
            new SteamScannerService(), new GogScannerService(), new EaScannerService(), new EpicScannerService(),
            new UbisoftScannerService(), new XboxScannerService(), new BattleNetScannerService());
        var library = new LibraryViewModel(storage, new IconExtractorService(storage), launcher, new HotkeyManager(),
            new SteamMetadataService(), new SteamSearchService(), new AppSettings(),
            getUseVerticalPosterArt: () => true, getSteamGridDbApiKeyOrNull: () => null);
        foreach (var (name, category) in new[] { ("Alpha", "Action"), ("Beta", "Action"), ("Gamma", "RPG") })
        {
            library.Games.Add(library.CreateCardViewModel(new GameEntry
            {
                Name = name, Category = category, ExecutablePath = Path.Combine(_root, "games", name, "game.exe"),
            }));
        }
        library.RebuildCategories();
        return library;
    }

    private static GameCardViewModel Card(LibraryViewModel library, string name) => library.Games.Single(c => c.Name == name);

    private static List<string> Shown(LibraryViewModel library) =>
        library.FilteredGames.Cast<GameCardViewModel>().Select(c => c.Name).OrderBy(n => n).ToList();

    [Fact]
    public void CategoriesOf_PutsTheFirstFirst_AndDropsRepeatsAndUncategorized()
    {
        var game = new GameEntry { Category = "Action", ExtraCategories = ["RPG", "action", "Uncategorized", " ", "RPG"] };
        Assert.Equal(["Action", "RPG"], LibraryConstants.CategoriesOf(game));
        Assert.True(LibraryConstants.IsInCategory(game, "rpg"));
        Assert.False(LibraryConstants.IsInCategory(game, "Puzzle"));
        Assert.Equal([LibraryConstants.Uncategorized], LibraryConstants.CategoriesOf(new GameEntry()));
    }

    [Fact]
    public void SetCategories_FirstIsTheCategory_NoneIsUncategorized()
    {
        var game = new GameEntry { Category = "Action" };
        LibraryConstants.SetCategories(game, ["RPG", "Action", "rpg"]);
        Assert.Equal("RPG", game.Category);
        Assert.Equal(["Action"], game.ExtraCategories);

        LibraryConstants.SetCategories(game, []);
        Assert.Equal(LibraryConstants.Uncategorized, game.Category);
        Assert.Empty(game.ExtraCategories);
    }

    [Fact]
    public void AnExtraCategory_GetsItsTab_AndTheGameShowsThere_AndInSearch() => StaThread.Run(() =>
    {
        var library = CreateLibrary();
        library.ApplyCategories(Card(library, "Alpha"), ["Action", "Co-op Shooters"]);

        Assert.Contains("Co-op Shooters", library.Categories);
        library.SelectedCategory = "Co-op Shooters";
        Assert.Equal(["Alpha"], Shown(library));
        library.SelectedCategory = "Action";
        Assert.Equal(["Alpha", "Beta"], Shown(library));

        library.SelectedCategory = LibraryConstants.AllCategory;
        library.SearchText = "shooters";
        Assert.Equal(["Alpha"], Shown(library));

        // The card keeps its first category.
        Assert.Equal("Action", Card(library, "Alpha").Category);
    });

    [Fact]
    public void ChangingSeveralGames_KeepsTheirExtras_AndClearingMovesTheNextUp() => StaThread.Run(() =>
    {
        var library = CreateLibrary();
        library.ApplyCategories(Card(library, "Alpha"), ["Action", "RPG"]);

        // A category that is already one of its extras is stored once.
        library.ApplyCategoryToMany([Card(library, "Alpha"), Card(library, "Beta")], "RPG");
        Assert.Equal("RPG", Card(library, "Alpha").Game.Category);
        Assert.Empty(Card(library, "Alpha").Game.ExtraCategories);

        library.ApplyCategories(Card(library, "Alpha"), ["RPG", "Indie"]);
        // Cleared: never Uncategorized while it is in other categories.
        library.ApplyCategoryToMany([Card(library, "Alpha"), Card(library, "Beta")], LibraryConstants.Uncategorized);
        Assert.Equal("Indie", Card(library, "Alpha").Game.Category);
        Assert.Empty(Card(library, "Alpha").Game.ExtraCategories);
        Assert.Equal(LibraryConstants.Uncategorized, Card(library, "Beta").Game.Category);
    });

    [Fact]
    public void ACategoryNamedLikeACollectionOrAView_IsRefused() => StaThread.Run(() =>
    {
        var library = CreateLibrary();
        library.ApplyCollections([Card(library, "Beta")], ["Kids"], []);
        Assert.NotNull(library.ValidateNewCategoryName("kids"));
        Assert.NotNull(library.ValidateNewCategoryName("Favorites"));
        Assert.NotNull(library.ValidateNewCategoryName("Uncategorized"));
        Assert.Null(library.ValidateNewCategoryName("Souls-like"));
    });

    [Fact]
    public void EditGame_ShowsEveryCategory_AndSavesThemInOrder() => StaThread.Run(() =>
    {
        var game = new GameEntry { Name = "Hades", Category = "Action", ExtraCategories = ["Roguelike"] };
        var vm = new GameEditViewModel(game, ["Action"],
            new IconExtractorService(new StorageService(Path.Combine(_root, "roaming"), Path.Combine(_root, "local"))));
        Assert.Equal(["Action", "Roguelike"], vm.CategoryNames);
        Assert.False(vm.IsUncategorized);

        vm.SetCategories(["Action", "Roguelike", "Indie"]);
        Assert.True(vm.HasUnsavedChanges);
        vm.SaveCommand.Execute(null);
        Assert.Equal("Action", game.Category);
        Assert.Equal(["Roguelike", "Indie"], game.ExtraCategories);
    });

    [Fact]
    public void EditGame_NoCategoryLeft_IsUncategorized() => StaThread.Run(() =>
    {
        var game = new GameEntry { Name = "Hades", Category = "Action", ExtraCategories = ["Roguelike"] };
        var vm = new GameEditViewModel(game, ["Action"],
            new IconExtractorService(new StorageService(Path.Combine(_root, "roaming"), Path.Combine(_root, "local"))));
        vm.SetCategories([]);
        Assert.True(vm.IsUncategorized);
        vm.SaveCommand.Execute(null);
        Assert.Equal(LibraryConstants.Uncategorized, game.Category);
        Assert.Empty(game.ExtraCategories);
    });

    [Fact]
    public void ChangeCategory_ForOneGame_ShowsItsCategoriesAsChips_FirstFirst() => StartupSmokeTests.WithAppResources(_ =>
    {
        var dialog = CollectionsDialog.ForCategories("\"Hades\"", ["RPG", "Action"], ["Action", "Puzzle", "RPG", "Uncategorized", "All"], _ => null);
        Assert.Equal("Change Category", dialog.Title);
        Assert.Equal(["RPG", "Action"], dialog.Ticked);
        var box = (ComboBox)dialog.FindName("NameComboBox");
        Assert.Equal(["Puzzle"], box.Items.Cast<string>());
    });
}
