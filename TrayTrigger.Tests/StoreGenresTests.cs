using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using TrayTrigger.Models;
using TrayTrigger.Services;
using TrayTrigger.ViewModels;
using TrayTrigger.Views;

namespace TrayTrigger.Tests;

/// <summary>
/// Change Category's Add Steam Genres: the store's genres for a game, read from the saved details only, added as
/// chips in one go. In the same collection as GameDataCleanupTests, the other class that redirects the two caches.
/// </summary>
[Collection(InstallIndexCollection.Name)]
public class StoreGenresTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "TrayTriggerTests", Guid.NewGuid().ToString("N"));

    public StoreGenresTests()
    {
        Directory.CreateDirectory(_root);
        SteamMetadataService.UseCacheFileForTests(Path.Combine(_root, "steam-cache.json"));
        RawgService.UseCacheFileForTests(Path.Combine(_root, "rawg-cache.json"));
    }

    public void Dispose()
    {
        SteamMetadataService.UseCacheFileForTests(null);
        RawgService.UseCacheFileForTests(null);
        try { Directory.Delete(_root, recursive: true); } catch { }
    }

    [Fact]
    public void For_ReadsSteamFirst_ThenRawg_WithTheAutomaticGenreFirst()
    {
        var steam = new Dictionary<string, SteamAppDetails> { ["620"] = new SteamAppDetails { Genres = { "Indie", "Action", "Puzzle", "action" } } };
        File.WriteAllText(SteamMetadataService.CacheFilePath, JsonSerializer.Serialize(steam, AppJsonContext.Default.DictionaryStringSteamAppDetails));
        SteamMetadataService.UseCacheFileForTests(SteamMetadataService.CacheFilePath);
        var rawg = new Dictionary<int, RawgGameDetails> { [42] = new RawgGameDetails { Genres = { "RPG" } } };
        File.WriteAllText(RawgService.CacheFilePath, JsonSerializer.Serialize(rawg, AppJsonContext.Default.DictionaryInt32RawgGameDetails));
        RawgService.UseCacheFileForTests(RawgService.CacheFilePath);

        var fromSteam = StoreGenres.For(new GameEntry { SteamAppId = "620", RawgId = 42 });
        Assert.Equal("Steam", fromSteam!.Value.Source);
        Assert.Equal(["Action", "Indie", "Puzzle"], fromSteam.Value.Genres);

        var fromRawg = StoreGenres.For(new GameEntry { RawgId = 42 });
        Assert.Equal("RAWG", fromRawg!.Value.Source);
        Assert.Equal(["RPG"], fromRawg.Value.Genres);

        Assert.Null(StoreGenres.For(new GameEntry { SteamAppId = "999" }));
    }

    private LibraryViewModel CreateLibrary(AppSettings settings)
    {
        var storage = new StorageService(Path.Combine(_root, "roaming"), Path.Combine(_root, "local"));
        var launcher = new ProcessLauncherService(storage, new PerformanceProfileService(storage), new GameScriptService(),
            new SteamScannerService(), new GogScannerService(), new EaScannerService(), new EpicScannerService(),
            new UbisoftScannerService(), new XboxScannerService(), new BattleNetScannerService());
        return new LibraryViewModel(storage, new IconExtractorService(storage), launcher, new HotkeyManager(),
            new SteamMetadataService(), new SteamSearchService(), settings,
            getUseVerticalPosterArt: () => true, getSteamGridDbApiKeyOrNull: () => null);
    }

    [Fact]
    public void TheSetting_AddsEveryGenre_AfterTheGamesOwn_OnlyWhenOn() => StaThread.Run(() =>
    {
        var steam = new Dictionary<string, SteamAppDetails> { ["620"] = new SteamAppDetails { Genres = { "Indie", "Action", "Puzzle" } } };
        File.WriteAllText(SteamMetadataService.CacheFilePath, JsonSerializer.Serialize(steam, AppJsonContext.Default.DictionaryStringSteamAppDetails));
        SteamMetadataService.UseCacheFileForTests(SteamMetadataService.CacheFilePath);

        var off = new GameEntry { SteamAppId = "620", Category = "Puzzle" };
        CreateLibrary(new AppSettings()).AddAllStoreGenres(off);
        Assert.Equal(["Puzzle"], LibraryConstants.CategoriesOf(off));

        var noAuto = new GameEntry { SteamAppId = "620", Category = "Puzzle" };
        CreateLibrary(new AppSettings { AddAllStoreGenres = true, AutoCategorizeFromSteam = false }).AddAllStoreGenres(noAuto);
        Assert.Equal(["Puzzle"], LibraryConstants.CategoriesOf(noAuto));

        var on = CreateLibrary(new AppSettings { AddAllStoreGenres = true });
        var mine = new GameEntry { SteamAppId = "620", Category = "Puzzle" };
        on.AddAllStoreGenres(mine);
        Assert.Equal(["Puzzle", "Action", "Indie"], LibraryConstants.CategoriesOf(mine));

        var none = new GameEntry { SteamAppId = "620" };
        on.AddAllStoreGenres(none);
        Assert.Equal(["Action", "Indie", "Puzzle"], LibraryConstants.CategoriesOf(none));
    });

    [Fact]
    public void RefreshGameInfo_WithNoStoreToAsk_StillAddsTheSavedGenres_AndLeavesThePosterAlone() => StaThread.Run(() =>
    {
        var rawg = new Dictionary<int, RawgGameDetails> { [42] = new RawgGameDetails { Genres = { "RPG", "Strategy" } } };
        File.WriteAllText(RawgService.CacheFilePath, JsonSerializer.Serialize(rawg, AppJsonContext.Default.DictionaryInt32RawgGameDetails));
        RawgService.UseCacheFileForTests(RawgService.CacheFilePath);

        // No RAWG key: nothing is fetched, but the details already saved give the genres.
        var library = CreateLibrary(new AppSettings { AddAllStoreGenres = true });
        var game = new GameEntry { Name = "Pillars", RawgId = 42, Category = "Classics", CoverImagePath = @"C:\mine.png", HasCustomPoster = true };
        bool found = library.RefreshGameInfoAsync(game).GetAwaiter().GetResult();

        Assert.False(found);
        Assert.Equal(["Classics", "RPG", "Strategy"], LibraryConstants.CategoriesOf(game));
        Assert.Equal(@"C:\mine.png", game.CoverImagePath);
        Assert.True(game.HasCustomPoster);
    });

    [Fact]
    public void TheStartupPass_NeverAddsGenres_SoOneTakenOffStaysOff() => StaThread.Run(() =>
    {
        var steam = new Dictionary<string, SteamAppDetails> { ["620"] = new SteamAppDetails { Name = "Portal 2", Genres = { "Action", "Puzzle" } } };
        File.WriteAllText(SteamMetadataService.CacheFilePath, JsonSerializer.Serialize(steam, AppJsonContext.Default.DictionaryStringSteamAppDetails));
        SteamMetadataService.UseCacheFileForTests(SteamMetadataService.CacheFilePath);

        var library = CreateLibrary(new AppSettings { AddAllStoreGenres = true });
        // Puzzle only: the player took Action off. The cached details answer without a network call.
        var game = new GameEntry { Name = "Portal 2", SteamAppId = "620", Category = "Puzzle" };
        library.EnrichGameWithSteamMetadataAsync(game).GetAwaiter().GetResult();
        Assert.Equal(["Puzzle"], LibraryConstants.CategoriesOf(game));
    });

    [Fact]
    public void AGenreNamedLikeACollection_IsNotAdded() => StaThread.Run(() =>
    {
        var steam = new Dictionary<string, SteamAppDetails> { ["620"] = new SteamAppDetails { Genres = { "Action", "Casual" } } };
        File.WriteAllText(SteamMetadataService.CacheFilePath, JsonSerializer.Serialize(steam, AppJsonContext.Default.DictionaryStringSteamAppDetails));
        SteamMetadataService.UseCacheFileForTests(SteamMetadataService.CacheFilePath);

        var library = CreateLibrary(new AppSettings { AddAllStoreGenres = true });
        library.Games.Add(library.CreateCardViewModel(new GameEntry { Name = "Other", Collections = ["casual"] }));
        var game = new GameEntry { SteamAppId = "620", Category = "Puzzle" };
        library.AddAllStoreGenres(game);
        Assert.Equal(["Puzzle", "Action"], LibraryConstants.CategoriesOf(game));
    });

    [Fact]
    public void AddSteamGenres_AddsTheMissingOnes_AfterTheGamesOwn_ThenHides() => StartupSmokeTests.WithAppResources(_ =>
    {
        var dialog = CollectionsDialog.ForCategories("\"Portal 2\"", ["Puzzle"], ["Action", "Puzzle"],
            name => name == "Kids" ? "already a collection" : null,
            ("Steam", new[] { "Action", "Puzzle", "Adventure", "Kids" }));
        var button = (Button)dialog.FindName("AddStoreGenresButton");
        Assert.Equal(Visibility.Visible, button.Visibility);
        Assert.Equal("Add Steam Genres", button.Content);

        button.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));

        // Puzzle stays first; Action (known) and Adventure (new) follow in the store's order; Kids (a collection) is refused.
        Assert.Equal(["Puzzle", "Action", "Adventure"], dialog.Ticked);
        // Nothing left it can add: the button goes.
        Assert.Equal(Visibility.Collapsed, button.Visibility);

        var none = CollectionsDialog.ForCategories("\"Portal 2\"", ["Puzzle"], ["Puzzle"], _ => null, ("Steam", new[] { "Puzzle" }));
        Assert.Equal(Visibility.Collapsed, ((Button)none.FindName("AddStoreGenresButton")).Visibility);
        var noStore = CollectionsDialog.ForCategories("\"Portal 2\"", ["Puzzle"], ["Puzzle"], _ => null);
        Assert.Equal(Visibility.Collapsed, ((Button)noStore.FindName("AddStoreGenresButton")).Visibility);
    });
}
