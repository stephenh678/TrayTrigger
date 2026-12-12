using System.IO;
using TrayTrigger.Models;
using TrayTrigger.Services;
using TrayTrigger.ViewModels;
using Xunit;

namespace TrayTrigger.Tests;

/// <summary>The Library's Showcase view: which games its strip shows, and the view setting that picks it.</summary>
public class ShowcaseTests
{
    [Fact]
    public void ARunningGame_ShowsPlaying_AboveItsNameAndOnItsStripPoster()
    {
        // As its card does in every other Library view.
        string xaml = TrayTrigger.Tests.SourceTree.Read(@"Views\LibraryView.xaml");
        Assert.Contains("Binding Library.Showcase.Current.IsPlaying", xaml);
        Assert.Contains("Text=\"{Binding Library.Showcase.Current.PlayingTagText}\"", xaml);
        int strip = xaml.IndexOf("x:Name=\"ShowcaseItems\"", StringComparison.Ordinal);
        int more = xaml.IndexOf("vm:ShowcaseGridTile", strip, StringComparison.Ordinal);
        string tile = xaml[strip..more];
        Assert.Contains("<DataTrigger Binding=\"{Binding IsPlaying}\" Value=\"True\">", tile);
        Assert.Contains("Text=\"{Binding PlayingTagText}\"", tile);
        // Beside the chip in a DockPanel, so a long chip keeps to the room left in a narrow window.
        int row = xaml.LastIndexOf("<DockPanel", xaml.IndexOf("x:Name=\"ShowcaseMeta\"", StringComparison.Ordinal), StringComparison.Ordinal);
        Assert.Contains("<Border DockPanel.Dock=\"Left\"", xaml[row..xaml.IndexOf("x:Name=\"ShowcaseMeta\"", StringComparison.Ordinal)]);
        Assert.Contains("Binding Library.Showcase.Current.IsPlaying", xaml[row..xaml.IndexOf("x:Name=\"ShowcaseMeta\"", StringComparison.Ordinal)]);
    }

    [Fact]
    public void Fullscreen_ShowsEveryGame_InTheSameSortAsDesktopMode() => StaThread.Run(() =>
    {
        string root = Path.Combine(Path.GetTempPath(), "TrayTriggerTests", Guid.NewGuid().ToString("N"));
        try
        {
            var settings = new AppSettings();
            var storage = new StorageService(Path.Combine(root, "roaming"), Path.Combine(root, "local"));
            var launcher = new ProcessLauncherService(storage, new PerformanceProfileService(storage), new GameScriptService(),
                new SteamScannerService(), new GogScannerService(), new EaScannerService(), new EpicScannerService(),
                new UbisoftScannerService(), new XboxScannerService(), new BattleNetScannerService());
            var library = new LibraryViewModel(storage, new IconExtractorService(storage), launcher, new HotkeyManager(),
                new SteamMetadataService(), new SteamSearchService(), settings,
                getUseVerticalPosterArt: () => true, getSteamGridDbApiKeyOrNull: () => null);
            // 30 games; only number 7 was played lately, and 3 long ago.
            for (int i = 0; i < 30; i++)
                library.Games.Add(library.CreateCardViewModel(new GameEntry
                {
                    Name = $"Game {i:00}", ExecutablePath = $@"C:\NoSuchFolder\{i}.exe", Category = i < 20 ? "Action" : "RPG",
                    LastPlayed = i == 7 ? DateTime.Now : i == 3 ? DateTime.Now.AddYears(-1) : null,
                }));
            var showcase = new ShowcaseViewModel(library);
            string[] Names() => showcase.Strip.OfType<GameCardViewModel>().Select(g => g.Name).ToArray();
            void FullScreen(bool on)
            {
                showcase.IsFullScreen = on;
                showcase.Rebuild();
            }
            library.SelectedSortOption = LibraryViewModel.SortMostRecentlyPlayed;
            showcase.Rebuild();
            string[] before = Names();

            // Going there and back leaves the games as they were. A reset would also make every poster card again: seconds
            // of waiting on the way back in a big library.
            int resets = 0;
            ((System.Collections.Specialized.INotifyCollectionChanged)library.FilteredGames).CollectionChanged += (_, _) => resets++;
            FullScreen(true);
            Assert.Equal(before, Names());
            FullScreen(false);
            Assert.Equal(before, Names());
            // The game picked stays picked, each way.
            showcase.Current = library.FilteredGames.Cast<GameCardViewModel>().ElementAt(5);
            string picked = showcase.Current.Name;
            FullScreen(true);
            Assert.Equal(picked, showcase.Current?.Name);
            FullScreen(false);
            Assert.Equal(picked, showcase.Current?.Name);
            FullScreen(true);
            Assert.Equal(0, resets);
            Assert.Equal(LibraryViewModel.SortMostRecentlyPlayed, library.SelectedSortOption);

            Assert.Equal(30, showcase.Strip.OfType<GameCardViewModel>().Count());
            Assert.Equal(["Game 07", "Game 03"], showcase.Strip.OfType<GameCardViewModel>().Take(2).Select(g => g.Name));
            Assert.Equal("Show as grid", Assert.IsType<ShowcaseGridTile>(showcase.Strip[^1]).Label);
            Assert.Equal("All Games (30)", showcase.StripLabel);

            // One the tab doesn't show gives way to the first that it does.
            showcase.Current = library.Games.First(g => g.Name == "Game 25");
            library.SelectedCategory = "Action";
            showcase.Rebuild();
            Assert.Equal("Game 07", showcase.Current?.Name);
            Assert.Equal(20, showcase.Strip.Count);
            Assert.DoesNotContain(showcase.Strip, item => item is ShowcaseGridTile);

            // Another sort, and its direction, and the strip follows.
            library.SelectedCategory = LibraryConstants.AllCategory;
            library.SelectedSortOption = LibraryViewModel.SortAlphabetical;
            showcase.Rebuild();
            Assert.Equal(["Game 00", "Game 01"], Names().Take(2));
            library.IsSortReversed = true;
            showcase.Rebuild();
            Assert.Equal(["Game 29", "Game 28"], Names().Take(2));

            // Picked there, it is Desktop mode's too, with no tile, and it was saved.
            FullScreen(false);
            Assert.Equal((LibraryViewModel.SortAlphabetical, true), (library.SelectedSortOption, library.IsSortReversed));
            Assert.Equal(library.FilteredGames.Cast<object>(), showcase.Strip);
            Assert.Equal("All Games (30)", showcase.StripLabel);
            var saved = storage.LoadSettings();
            Assert.Equal((LibraryViewModel.SortAlphabetical, true), (saved.LastSortOption, saved.LastSortReversed));
        }
        finally
        {
            try { Directory.Delete(root, recursive: true); } catch { }
        }
    });

    [Theory]
    [InlineData("Showcase", SettingsViewModel.ViewModeShowcase)]
    [InlineData("showcase", SettingsViewModel.ViewModeShowcase)]
    [InlineData("Extra Large", SettingsViewModel.ViewModeExtraLarge)]
    [InlineData("Details List", SettingsViewModel.ViewModeDetailsList)]
    [InlineData("", SettingsViewModel.ViewModePosterGrid)]
    public void TheViewSetting_KnowsShowcase(string saved, string expected) =>
        Assert.Equal(expected, SettingsViewModel.NormalizeViewMode(saved));

    [Fact]
    public void FullscreenMode_OpensInTheShowcase_AndItsGridGoesBack()
    {
        string source = File.ReadAllText(Path.Combine(RepoRoot(), "MainWindow.FullScreen.cs"));
        Assert.Contains("ShowViewModeFor(SettingsViewModel.ViewModeShowcase)", source);
        Assert.Contains("internal bool BackToShowcase()", source);
        // Esc, one step at a time: the selection, then the search, then that grid.
        string keys = File.ReadAllText(Path.Combine(RepoRoot(), "MainWindow.xaml.cs"));
        int selection = keys.IndexOf("_viewModel.ClearSelection();", StringComparison.Ordinal);
        int search = keys.IndexOf("_viewModel.SearchText = string.Empty;", StringComparison.Ordinal);
        int grid = keys.IndexOf("&& BackToShowcase())", StringComparison.Ordinal);
        Assert.True(selection > 0 && selection < search && search < grid, $"Esc's steps are out of order: {selection}, {search}, {grid}.");
    }

    private static string RepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null && !File.Exists(Path.Combine(dir.FullName, "TrayTrigger.csproj"))) dir = dir.Parent;
        return dir?.FullName ?? throw new DirectoryNotFoundException("TrayTrigger.csproj");
    }
}
