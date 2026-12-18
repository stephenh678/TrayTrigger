using System.IO;
using System.Text.Json;
using TrayTrigger.Models;
using TrayTrigger.Services;
using TrayTrigger.ViewModels;

namespace TrayTrigger.Tests;

/// <summary>
/// The Library filters by what Game Details shows from a store listing: the filter box's words match player tags,
/// features, developer and the rating's name, and Filters has Age rating and Features groups. In the collection of
/// the other classes that redirect the Steam and RAWG caches.
/// </summary>
[Collection(InstallIndexCollection.Name)]
public class LibraryStoreFilterTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "TrayTriggerTests", Guid.NewGuid().ToString("N"));

    public LibraryStoreFilterTests()
    {
        Directory.CreateDirectory(_root);
        SteamMetadataService.UseCacheFileForTests(Path.Combine(_root, "steam-cache.json"));
        RawgService.UseCacheFileForTests(Path.Combine(_root, "rawg-cache.json"));
        var steam = new Dictionary<string, SteamAppDetails>
        {
            ["1"] = new() { AppId = "1", Name = "Dread Together", Tags = ["Horror", "Souls-like"], PlayModes = ["Online Co-op", "Full controller support"], Developers = "FromSoftware", AgeRatingCode = "m" },
            ["2"] = new() { AppId = "2", Name = "Sunny Farm", Tags = ["Cozy"], PlayModes = ["Single-player"], Developers = "Small Studio", AgeRatingCode = "e" },
        };
        File.WriteAllText(SteamMetadataService.CacheFilePath, JsonSerializer.Serialize(steam, AppJsonContext.Default.DictionaryStringSteamAppDetails));
        SteamMetadataService.UseCacheFileForTests(SteamMetadataService.CacheFilePath);
    }

    public void Dispose()
    {
        SteamMetadataService.UseCacheFileForTests(null);
        RawgService.UseCacheFileForTests(null);
        try { Directory.Delete(_root, recursive: true); } catch { }
    }

    private LibraryViewModel NewLibrary()
    {
        var storage = new StorageService(Path.Combine(_root, Guid.NewGuid().ToString("N")), Path.Combine(_root, "local"));
        var launcher = new ProcessLauncherService(
            storage, new PerformanceProfileService(storage), new GameScriptService(),
            new SteamScannerService(), new GogScannerService(), new EaScannerService(),
            new EpicScannerService(), new UbisoftScannerService(), new XboxScannerService(), new BattleNetScannerService());
        var library = new LibraryViewModel(
            storage, new IconExtractorService(storage), launcher, new HotkeyManager(),
            new SteamMetadataService(), new SteamSearchService(), new AppSettings(),
            getUseVerticalPosterArt: () => true, getSteamGridDbApiKeyOrNull: () => null);
        GameEntry[] games =
        [
            new() { Name = "Dread Together", SteamAppId = "1", IsSteamGame = true, ImportedFrom = LauncherPlatform.Steam, ExecutablePath = "steam://rungameid/1" },
            new() { Name = "Sunny Farm", SteamAppId = "2", IsSteamGame = true, ImportedFrom = LauncherPlatform.Steam, ExecutablePath = "steam://rungameid/2" },
            new() { Name = "Hand Added", ExecutablePath = @"C:\Games\Hand\game.exe" },
        ];
        foreach (var game in games) library.Games.Add(library.CreateCardViewModel(game));
        library.RebuildCategories();
        library.Filter.RebuildLauncherOptions(library.Games);
        return library;
    }

    private static List<string> Visible(LibraryViewModel library) =>
        library.FilteredGames.Cast<GameCardViewModel>().Select(c => c.Name).Order().ToList();

    private static FilterOption Option(LibraryViewModel library, string key) =>
        library.Filter.Groups.SelectMany(g => g.Options).Single(o => o.Key == key);

    [Theory]
    [InlineData("co-op horror", "Dread Together")]
    [InlineData("souls-like", "Dread Together")]
    [InlineData("fromsoftware", "Dread Together")]
    [InlineData("mature", "Dread Together")]
    [InlineData("cozy", "Sunny Farm")]
    [InlineData("everyone", "Sunny Farm")]
    public void FilterBox_MatchesTheStoreListing(string typed, string expected) => WpfTestHost.Run(() =>
    {
        var library = NewLibrary();
        library.SearchText = typed;
        Assert.Equal([expected], Visible(library));
    });

    [Fact]
    public void FilterBox_NeverMatchesARatingByItsLetter()
    {
        // "M" or "E" alone would match nearly every game, so only the rating's name is a word to match.
        var words = StoreFacts.For(new GameEntry { Name = "Dread Together", SteamAppId = "1" }).Words;
        Assert.Contains("Mature 17+", words);
        Assert.DoesNotContain("M", words);
    }

    [Fact]
    public void AgeRating_OffersOnlyRatingsTheLibraryHas_AndKeepsUnratedGamesReachable() => WpfTestHost.Run(() =>
    {
        var library = NewLibrary();
        var offered = library.Filter.Groups.Single(g => g.Title == "Age rating").Options.Where(o => o.IsAvailable).Select(o => o.Label).ToList();
        Assert.Equal(["Everyone", "Mature 17+", "No rating known"], offered);

        Option(library, "rating:e").IsChecked = true;
        Assert.Equal(["Sunny Farm"], Visible(library));
        Option(library, "rating:none").IsChecked = true;
        Assert.Equal(["Hand Added", "Sunny Farm"], Visible(library));
    });

    [Fact]
    public void Features_TicksAreAnded_AndEachHasAnOpposite() => WpfTestHost.Run(() =>
    {
        var library = NewLibrary();
        Assert.False(Option(library, "feature:hdr").IsAvailable);

        Option(library, "feature:coop").IsChecked = true;
        Option(library, "feature:controller").IsChecked = true;
        Assert.Equal(["Dread Together"], Visible(library));

        Option(library, "feature:controller").IsChecked = false;
        var coop = Option(library, "feature:coop");
        coop.IsChecked = false;
        coop.IsExcluded = true;
        Assert.Equal(["Hand Added", "Sunny Farm"], Visible(library));
    });
}
