using System.IO;
using TrayTrigger.Models;
using TrayTrigger.Services;
using TrayTrigger.ViewModels;

namespace TrayTrigger.Tests;

/// <summary>
/// The Apps tab through the window's own view model, as it was used when it misbehaved: no tool in full screen yet,
/// then one added and ticked on the Tools page, then the Library in and out of full screen. The tab is only ever in the
/// full-screen Library.
/// </summary>
public class AppsTabFlowTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "TrayTriggerTests", Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        try { Directory.Delete(_root, recursive: true); } catch { }
    }

    private MainViewModel CreateMain()
    {
        var storage = new StorageService(Path.Combine(_root, "roaming"), Path.Combine(_root, "local"));
        var settings = new AppSettings { EnableTools = true };
        var launcher = new ProcessLauncherService(storage, new PerformanceProfileService(storage), new GameScriptService(),
            new SteamScannerService(), new GogScannerService(), new EaScannerService(), new EpicScannerService(),
            new UbisoftScannerService(), new XboxScannerService(), new BattleNetScannerService());
        var main = new MainViewModel(storage, settings, new ShortcutService(), new IconExtractorService(storage),
            new SteamScannerService(), new GogScannerService(), new EaScannerService(), new EpicScannerService(),
            new UbisoftScannerService(), new XboxScannerService(), new BattleNetScannerService(), launcher,
            new HotkeyManager(), new StartupManager(), new TrayPromotionService());
        foreach (var (name, category) in new[] { ("Alpha", "Action"), ("Gamma", "RPG") })
            main.Library.Games.Add(main.Library.CreateCardViewModel(new GameEntry
            {
                Name = name, Category = category, ExecutablePath = Path.Combine(_root, "games", name, "game.exe"),
            }));
        main.Library.RebuildCategories();
        // Tools, none of them in full screen yet.
        main.Tools.ReplaceToolsForCapture([Tool("Discord"), Tool("Spotify")]);
        return main;
    }

    private static ToolEntry Tool(string name) => new() { Name = name, TargetPath = @"C:\Tools\" + name + ".exe" };

    private static bool HasAppsTab(MainViewModel main) => main.Library.CategoryTabs.Any(t => t.Name == LibraryViewModel.AppsTab);

    private static void AssertWindowed(MainViewModel main, string step)
    {
        Assert.False(main.IsFullScreenLibrary, step);
        Assert.False(main.Library.ShowAppsTab, step + ": ShowAppsTab in the window");
        Assert.False(HasAppsTab(main), step + ": an Apps tab in the window");
        Assert.False(main.Library.IsAppsTabSelected, step + ": Apps selected in the window");
    }

    private static void AssertFullScreenWithApps(MainViewModel main, string step)
    {
        Assert.True(main.IsFullScreenLibrary, step);
        Assert.Equal(NavSection.Library, main.CurrentSection);
        Assert.True(main.Library.ShowAppsTab, step + ": no ShowAppsTab in full screen");
        Assert.Equal(LibraryViewModel.AppsTab, main.Library.CategoryTabs[^1].Name);
    }

    [Fact]
    public void FromNoAppsInFullScreen_ToNetflix_TheAppsTab_IsOnlyEverInFullScreen()
    {
        WpfTestHost.Run(() =>
        {
            var main = CreateMain();
            main.CurrentSection = NavSection.Library;
            AssertWindowed(main, "start");

            // Full screen with no app in it: no Apps tab there either.
            main.IsFullScreenLibrary = true;
            Assert.False(HasAppsTab(main), "full screen, no apps");
            main.IsFullScreenLibrary = false;
            AssertWindowed(main, "back from full screen, no apps");

            // Netflix added on the Tools page and ticked Show in Full Screen there.
            main.CurrentSection = NavSection.Tools;
            main.Tools.ReplaceToolsForCapture([.. main.Tools.Tools.Select(c => c.Tool), Tool("Netflix")]);
            AssertWindowed(main, "Netflix added");
            var netflix = main.Tools.Tools.Single(c => c.Name == "Netflix");
            netflix.ToggleShowInFullScreenCommand.Execute(null);
            Assert.True(netflix.Tool.ShowInFullScreen);
            AssertWindowed(main, "Netflix ticked on the Tools page");

            // To the Library in its window: still no Apps tab.
            main.CurrentSection = NavSection.Library;
            AssertWindowed(main, "the Library after ticking");

            // F11 / the button: the Apps tab, last.
            main.ToggleFullScreenLibraryCommand.Execute(null);
            AssertFullScreenWithApps(main, "full screen after ticking");
            main.Library.SelectCategoryTab(LibraryViewModel.AppsTab);
            Assert.True(main.Library.IsAppsTabSelected);

            // Back to the window from the Apps tab: the tab goes, and the games come back.
            main.ToggleFullScreenLibraryCommand.Execute(null);
            AssertWindowed(main, "back to the window from Apps");
            Assert.Equal(LibraryConstants.AllCategory, main.Library.SelectedCategory);

            // Full screen straight from the Tools page (the tray's Full-Screen Library).
            main.CurrentSection = NavSection.Tools;
            main.IsFullScreenLibrary = true;
            AssertFullScreenWithApps(main, "full screen from the Tools page");

            // Another page leaves full screen.
            main.Library.SelectCategoryTab(LibraryViewModel.AppsTab);
            main.CurrentSection = NavSection.Settings;
            AssertWindowed(main, "to Settings from full screen");

            // Netflix unticked while in full screen on the Apps tab: no apps left, so the tab goes.
            main.CurrentSection = NavSection.Library;
            main.IsFullScreenLibrary = true;
            main.Library.SelectCategoryTab(LibraryViewModel.AppsTab);
            netflix.ToggleShowInFullScreenCommand.Execute(null);
            Assert.False(HasAppsTab(main), "unticked in full screen");
            Assert.False(main.Library.IsAppsTabSelected);
            main.IsFullScreenLibrary = false;
            AssertWindowed(main, "back to the window, no apps");
        });
    }
}
