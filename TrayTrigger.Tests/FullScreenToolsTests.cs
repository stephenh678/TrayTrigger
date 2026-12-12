using System.IO;
using TrayTrigger.Models;
using TrayTrigger.Services;
using TrayTrigger.ViewModels;
using static TrayTrigger.Tests.SourceTree;

namespace TrayTrigger.Tests;

/// <summary>
/// Tools in Fullscreen mode: a tool shows there when Show in Fullscreen Mode is on for it (its right-click menu, Edit
/// Tool, or several at once). The Library gets an Apps tab, last, while one does; it shows tools and never games, and isn't saved.
/// </summary>
public class FullScreenToolsTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "TrayTriggerTests", Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        try { Directory.Delete(_root, recursive: true); } catch { }
    }

    private (LibraryViewModel Library, AppSettings Settings) CreateLibrary()
    {
        var storage = new StorageService(Path.Combine(_root, "roaming"), Path.Combine(_root, "local"));
        var launcher = new ProcessLauncherService(storage, new PerformanceProfileService(storage), new GameScriptService(),
            new SteamScannerService(), new GogScannerService(), new EaScannerService(), new EpicScannerService(),
            new UbisoftScannerService(), new XboxScannerService(), new BattleNetScannerService());
        var settings = new AppSettings();
        var library = new LibraryViewModel(storage, new IconExtractorService(storage), launcher, new HotkeyManager(),
            new SteamMetadataService(), new SteamSearchService(), settings,
            getUseVerticalPosterArt: () => true, getSteamGridDbApiKeyOrNull: () => null);
        foreach (var (name, category) in new[] { ("Alpha", "Action"), ("Gamma", "RPG") })
            library.Games.Add(library.CreateCardViewModel(new GameEntry
            {
                Name = name, Category = category, ExecutablePath = Path.Combine(_root, "games", name, "game.exe"),
            }));
        library.RebuildCategories();
        return (library, settings);
    }

    private ToolsViewModel NewTools(params ToolEntry[] tools)
    {
        var storage = new StorageService(Path.Combine(_root, Guid.NewGuid().ToString("N")), Path.Combine(_root, "local"));
        var vm = new ToolsViewModel(storage, new IconExtractorService(storage), new ShortcutService(), new ToolLauncherService(), new XboxScannerService(), new AppSettings());
        vm.ReplaceToolsForCapture(tools);
        return vm;
    }

    private static ToolEntry Program(string name, bool show = false) =>
        new() { Name = name, TargetPath = @"C:\Tools\" + name + ".exe", ShowInFullScreen = show };

    private static ToolCardViewModel Card(ToolsViewModel vm, string name) => vm.Tools.Single(c => c.Name == name);

    [Fact]
    public void ShowInFullScreen_IsASwitchOnTheTool_NotACategory()
    {
        Assert.False(new ToolEntry().ShowInFullScreen);
        Assert.True(ToolCatalog.IsInFullScreen(new ToolEntry { ShowInFullScreen = true }));
        // A category of that name is only a category.
        Assert.False(ToolCatalog.IsInFullScreen(new ToolEntry { Category = "Full Screen", ExtraCategories = ["Full Screen"] }));
        Assert.DoesNotContain("FullScreenCategory", Read("Services/ToolCatalog.cs"));
        Assert.DoesNotContain("PickableCategories", Read("ViewModels/ToolsViewModel.cs"));
    }

    [Fact]
    public void TheMenuItem_TurnsItOnAndOff()
    {
        WpfTestHost.Run(() =>
        {
            var vm = NewTools(Program("Discord"));
            var card = Card(vm, "Discord");
            card.ToggleShowInFullScreenCommand.Execute(null);
            Assert.True(card.Tool.ShowInFullScreen);
            Assert.True(card.ShowInFullScreen);
            card.ToggleShowInFullScreenCommand.Execute(null);
            Assert.False(card.Tool.ShowInFullScreen);
        });
    }

    [Fact]
    public void TheBatch_TurnsItOnForAll_UnlessAllHaveIt_AsFavoritesDoes()
    {
        WpfTestHost.Run(() =>
        {
            var vm = NewTools(Program("A", show: true), Program("B"));
            vm.SetSelection(vm.Tools);
            Assert.False(vm.BatchAllShowInFullScreen);

            vm.BatchShowInFullScreenCommand.Execute(null);
            Assert.All(vm.Tools, c => Assert.True(c.Tool.ShowInFullScreen));
            Assert.True(vm.BatchAllShowInFullScreen);

            vm.BatchShowInFullScreenCommand.Execute(null);
            Assert.All(vm.Tools, c => Assert.False(c.Tool.ShowInFullScreen));
        });
    }

    [Fact]
    public void TheFilter_FindsTheToolsThatShowInFullScreen_OrThoseThatDont()
    {
        WpfTestHost.Run(() =>
        {
            var vm = NewTools(Program("A", show: true), Program("B"), Program("C"));
            var option = vm.Filter.Groups.SelectMany(g => g.Options).Single(o => o.Key == "status:fullscreen");
            option.IsChecked = true;
            Assert.Equal(["A"], vm.FilteredTools.Cast<ToolCardViewModel>().Select(c => c.Name));
        });
    }

    [Fact]
    public void EditTool_SavesIt_AndCountsItAsAChange()
    {
        Directory.CreateDirectory(_root);
        string exe = Path.Combine(_root, "Discord.exe");
        File.WriteAllText(exe, string.Empty);
        var tool = new ToolEntry { Name = "Discord", TargetPath = exe };
        var edit = new ToolEditViewModel(tool, [], new IconExtractorService(new StorageService(Path.Combine(_root, "r"), Path.Combine(_root, "l"))));
        Assert.False(edit.HasUnsavedChanges);
        edit.ShowInFullScreen = true;
        Assert.True(edit.HasUnsavedChanges);
        edit.SaveCommand.Execute(null);
        Assert.True(tool.ShowInFullScreen);
    }

    [Fact]
    public void AGameAddedOnTheAppsTab_IsUncategorized()
    {
        Assert.Equal(LibraryConstants.Uncategorized, ImportCoordinator.CategoryForNewEntry(LibraryViewModel.AppsTab));
        Assert.Equal("RPG", ImportCoordinator.CategoryForNewEntry("RPG"));
    }

    [Fact]
    public void WithTheCategoryTabsOff_TheAppsTab_StaysThroughALibraryChange()
    {
        StaThread.Run(() =>
        {
            var (library, settings) = CreateLibrary();
            settings.ShowCategoryTabs = false;
            library.ShowAppsTab = true;
            library.SelectCategoryTab(LibraryViewModel.AppsTab);
            library.RebuildCategories();
            Assert.True(library.IsAppsTabSelected);
            Assert.Empty(library.FilteredGames.Cast<GameCardViewModel>());
        });
    }
    [Fact]
    public void TheAppsTab_ComesLast_ShowsNoGames_AndIsNotSaved()
    {
        StaThread.Run(() =>
        {
        var (library, settings) = CreateLibrary();
        library.SelectCategoryTab("RPG");
        Assert.DoesNotContain(library.CategoryTabs, t => t.Name == LibraryViewModel.AppsTab);

        library.ShowAppsTab = true;
        Assert.Equal(LibraryViewModel.AppsTab, library.CategoryTabs[^1].Name);
        Assert.Equal("Apps", library.CategoryTabs[^1].DisplayName);

        library.SelectCategoryTab(LibraryViewModel.AppsTab);
        Assert.True(library.IsAppsTabSelected);
        Assert.Empty(library.FilteredGames.Cast<GameCardViewModel>());
        Assert.Equal("RPG", settings.LastCategoryFilter);
        Assert.False(library.IsEmptyBecauseOfFilters);

        // A change to the library keeps the tab while it is there.
        library.RebuildCategories();
        Assert.True(library.IsAppsTabSelected);
        });
    }

    [Fact]
    public void TheAppsTab_Going_TakesTheLibraryBack_ToTheCategoryBeforeIt()
    {
        StaThread.Run(() =>
        {
        var (library, _) = CreateLibrary();
        library.SelectCategoryTab("RPG");
        library.ShowAppsTab = true;
        library.SelectCategoryTab(LibraryViewModel.AppsTab);

        library.ShowAppsTab = false;

        Assert.Equal("RPG", library.SelectedCategory);
        Assert.False(library.IsAppsTabSelected);
        Assert.DoesNotContain(library.CategoryTabs, t => t.Name == LibraryViewModel.AppsTab);
        Assert.Equal(["Gamma"], library.FilteredGames.Cast<GameCardViewModel>().Select(c => c.Name));
        });
    }

    [Theory]
    [InlineData(PadKind.Xbox, "Y", "X", "A", "Menu")]
    [InlineData(PadKind.PlayStation, "△", "□", "✕", "Options")]
    public void OnATool_TheHints_AreAGamesButtons_XLaunchesAndMenuIsItsMenu(PadKind kind, string search, string play, string accept, string menu)
    {
        var hints = CouchHints.For(CouchInput.Controller, kind, CouchContext.Tools);
        Assert.Equal(["Tabs", "Search", "Launch", "Details", "App menu", "Desktop mode"], hints.Select(h => h.Label));
        Assert.Equal(search, hints[1].Glyphs[0]);
        Assert.Equal(play, hints[2].Glyphs[0]);
        Assert.Equal(accept, hints[3].Glyphs[0]);
        Assert.Equal(menu, hints[4].Glyphs[0]);

        var keys = CouchHints.For(CouchInput.Keyboard, kind, CouchContext.Tools);
        Assert.Equal(["Tabs", "Search", "Launch", "Details", "Desktop mode"], keys.Select(h => h.Label));
    }

    [Theory]
    [InlineData("--fullscreen", true)]
    [InlineData("--FullScreen", true)]
    [InlineData("--couch", true)]   // its name before 2.1.5: old shortcuts keep working
    [InlineData("--test-fullscreen", false)]
    [InlineData("fullscreen", false)]
    public void Shortcut_AsksForFullscreenMode_ByEitherName(string arg, bool expected) =>
        Assert.Equal(expected, App.AsksForFullScreenLibrary([arg]));

    [Fact]
    public void OnlyAnAppStartedInFullscreenMode_OpensMaximized()
    {
        var vm = NewTools(Program("Netflix", show: true),
            new ToolEntry { Name = "Tidy", TargetPath = @"C:\Tools\tidy.ps1", ShowInFullScreen = true });
        var app = vm.Tools.Single(t => t.Name == "Netflix");
        bool fullscreen = false;
        vm.IsInFullscreenMode = () => fullscreen;
        Assert.False(vm.OpensMaximized(app));   // Desktop mode: as it opens
        fullscreen = true;
        Assert.True(vm.OpensMaximized(app));
        Assert.False(vm.OpensMaximized(vm.Tools.Single(t => t.Name == "Tidy")));   // a script's console is not an app's window
    }

    [Fact]
    public void AHotkeyOrTheTrayMenu_StartsAToolAsItAlwaysOpens()
    {
        // Only a launch in TrayTrigger's window (the Apps tab) is maximized, even while Fullscreen mode is on.
        Assert.Contains("Launch(card, fromOutside: true);", Read("ViewModels/ToolsViewModel.cs"));
        Assert.Contains("_mainViewModel.Tools.Launch(card, fromOutside: true)", Read("App.Tray.cs"));
    }

    [Theory]
    [InlineData(true, ToolLaunchOutcome.Started, true)]
    [InlineData(true, ToolLaunchOutcome.ActivatedRunning, true)]
    [InlineData(false, ToolLaunchOutcome.Started, false)]
    [InlineData(true, ToolLaunchOutcome.Cancelled, false)]
    public void AnAppToMaximize_IsMaximizedOnceStarted(bool maximize, ToolLaunchOutcome outcome, bool maximized)
    {
        var vm = NewTools(Program("Netflix", show: true));
        var asked = new List<string>();
        vm.MaximizeAppWindow = tool => { asked.Add(tool.Name); return Task.CompletedTask; };
        var card = vm.Tools.Single();
        vm.OnLaunched(card, new LaunchTarget(card.Id, card.Name), new ToolLaunchResult(outcome), maximize);
        Assert.Equal(maximized ? ["Netflix"] : [], asked);
    }

    private static AppWindowMaximizer.WindowFacts AppWindow(bool maximized = false) =>
        new(Exists: true, IsOurs: false, IsTheApp: true, IsVisible: true, IsMinimized: false, IsMaximized: maximized,
            HasCaption: true, HasMaximizeButton: true, IsToolWindow: false);

    [Fact]
    public void Maximizer_MaximizesOnlyTheAppsResizableWindow()
    {
        Assert.Equal(AppWindowMaximizer.Step.Maximize, AppWindowMaximizer.Decide(AppWindow()));
        Assert.Equal(AppWindowMaximizer.Step.Done, AppWindowMaximizer.Decide(AppWindow(maximized: true)));
        // TrayTrigger still in front, another program's window (a game, a launcher), nothing in front, a splash screen or
        // sign-in box, a minimized or tool window: wait.
        Assert.Equal(AppWindowMaximizer.Step.Wait, AppWindowMaximizer.Decide(AppWindow() with { IsOurs = true }));
        Assert.Equal(AppWindowMaximizer.Step.Wait, AppWindowMaximizer.Decide(AppWindow() with { IsTheApp = false }));
        Assert.Equal(AppWindowMaximizer.Step.Wait, AppWindowMaximizer.Decide(default));
        Assert.Equal(AppWindowMaximizer.Step.Wait, AppWindowMaximizer.Decide(AppWindow() with { HasMaximizeButton = false }));
        Assert.Equal(AppWindowMaximizer.Step.Wait, AppWindowMaximizer.Decide(AppWindow() with { HasCaption = false }));
        Assert.Equal(AppWindowMaximizer.Step.Wait, AppWindowMaximizer.Decide(AppWindow() with { IsMinimized = true }));
        Assert.Equal(AppWindowMaximizer.Step.Wait, AppWindowMaximizer.Decide(AppWindow() with { IsToolWindow = true }));
        Assert.Equal(AppWindowMaximizer.Step.Wait, AppWindowMaximizer.Decide(AppWindow() with { IsVisible = false }));
    }

    [Theory]
    [InlineData(@"C:\Apps\Kodi\kodi.exe", true)]
    [InlineData(@"c:\apps\kodi\Kodi.EXE", true)]
    [InlineData(@"C:\Apps\Kodi\addons\helper.exe", false)]   // below it, where a launcher keeps its games
    [InlineData(@"C:\Games\Doom\doom.exe", false)]
    [InlineData(null, false)]
    public void Maximizer_TellsAProgramsWindowByItsFolder(string? windowProgram, bool expected) =>
        Assert.Equal(expected, AppWindowMaximizer.IsTheApps(new ToolEntry { Name = "Kodi", TargetPath = @"C:\Apps\Kodi\kodi.exe" }, windowProgram));

    [Theory]
    [InlineData(@"C:\Program Files\WindowsApps\4DF9E0F8.Netflix_6.99.5.0_x64__mcm4njqhnhss8\Netflix.exe", true)]
    [InlineData(@"C:\Windows\System32\ApplicationFrameHost.exe", true)]   // the frame a Store app's window is drawn in
    [InlineData(@"C:\Program Files\WindowsApps\SpotifyAB.SpotifyMusic_1.2.0.0_x64__zpdnekdrzrea0\Spotify.exe", false)]
    [InlineData(@"C:\Games\Doom\doom.exe", false)]
    public void Maximizer_TellsAStoreAppsWindowByItsPackage(string windowProgram, bool expected) =>
        Assert.Equal(expected, AppWindowMaximizer.IsTheApps(
            new ToolEntry { Name = "Netflix", AppId = "4DF9E0F8.Netflix_mcm4njqhnhss8!Netflix.App" }, windowProgram));
}
