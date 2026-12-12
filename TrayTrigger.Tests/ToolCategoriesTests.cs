using System.IO;
using System.Windows;
using TrayTrigger.Models;
using TrayTrigger.Services;
using TrayTrigger.ViewModels;
using TrayTrigger.Views;

namespace TrayTrigger.Tests;

/// <summary>
/// A tool in more than one category, as a game can be (ExtraCategoriesTests): the first category, then the extras,
/// each with its own tab, found by search, kept by a batch Change Category, and saved with the tool.
/// </summary>
public class ToolCategoriesTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "TrayTriggerToolCategoriesTests", Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        try { Directory.Delete(_root, recursive: true); } catch { }
    }

    private (ToolsViewModel Vm, StorageService Storage) NewTools(params ToolEntry[] tools)
    {
        var storage = new StorageService(Path.Combine(_root, Guid.NewGuid().ToString("N")), Path.Combine(_root, "local"));
        var vm = new ToolsViewModel(storage, new IconExtractorService(storage), new ShortcutService(), new ToolLauncherService(), new XboxScannerService(), new AppSettings());
        vm.ReplaceToolsForCapture(tools);
        return (vm, storage);
    }

    private static ToolEntry Program(string name, string category = LibraryConstants.Uncategorized, params string[] extras) =>
        new() { Name = name, TargetPath = @"C:\Tools\" + name + ".exe", Category = category, ExtraCategories = extras.ToList() };

    private static ToolCardViewModel Card(ToolsViewModel vm, string name) => vm.Tools.Single(c => c.Name == name);

    /// <summary>
    /// Ctrl+Tab on the Tools page: changing the tab drops the selection, and Enter, F2 and Delete act on the selected tool, so
    /// the first one, which gets the focus ring, is selected with it.
    /// </summary>
    [Fact]
    public void TheNextTab_FromTheKeyboard_SelectsItsFirstTool() => StartupSmokeTests.WithAppResources(_ =>
    {
        var vm = NewTools(Program("Discord", "Voice"), Program("Mumble", "Voice"), Program("Afterburner", "Tuning")).Vm;
        var page = new ToolsView { DataContext = vm };
        var window = new Window { Width = 900, Height = 600, Left = -10000, Top = -10000, Content = page, ShowInTaskbar = false, ShowActivated = false };
        window.Show();
        try
        {
            page.SelectAllTools();
            Assert.Equal(3, vm.SelectedTools.Count);
            Assert.True(vm.StepCategoryTab(1)); // Favorites, with none
            page.FocusTools();
            Assert.Empty(vm.SelectedTools);

            Assert.True(vm.StepCategoryTab(1));
            page.UpdateLayout();
            page.FocusTools();
            Assert.Equal([Card(vm, "Afterburner")], vm.SelectedTools);
        }
        finally { window.Close(); }
    });

    [Fact]
    public void CategoriesOf_PutsTheFirstFirst_AndDropsRepeatsAndUncategorized()
    {
        var tool = Program("Moonlight", "Streaming", "Couch", "streaming", "Uncategorized", " ", "Couch");
        Assert.Equal(["Streaming", "Couch"], ToolCatalog.CategoriesOf(tool));
        Assert.Equal([LibraryConstants.Uncategorized], ToolCatalog.CategoriesOf(new ToolEntry()));
    }

    [Fact]
    public void SetCategories_FirstBecomesTheCategory_NoneLeavesItUncategorized()
    {
        var tool = Program("Moonlight", "Streaming");
        ToolCatalog.SetCategories(tool, ["Couch", "Streaming", "couch"]);
        Assert.Equal("Couch", tool.Category);
        Assert.Equal(["Streaming"], tool.ExtraCategories);

        ToolCatalog.SetCategories(tool, []);
        Assert.Equal(LibraryConstants.Uncategorized, tool.Category);
        Assert.Empty(tool.ExtraCategories);
    }

    [Fact]
    public void ATool_ShowsOnEachOfItsCategoriesTabs_AndSearchFindsItByAny()
    {
        var tool = Program("Moonlight", "Streaming", "Couch");
        Assert.True(ToolCatalog.IsInTab(tool, "Streaming"));
        Assert.True(ToolCatalog.IsInTab(tool, "couch"));
        Assert.False(ToolCatalog.IsInTab(tool, "Mods"));
        Assert.True(ToolCatalog.MatchesSearch(tool, "cou"));
        Assert.Equal(["All", "Favorites", "Couch", "Mods", "Streaming"],
            ToolCatalog.TabsFor([tool, Program("Vortex", "Mods")]));
    }

    [Theory]
    [InlineData("")]
    [InlineData("Uncategorized")]
    [InlineData("All")]
    [InlineData("all tools")]
    [InlineData("Favorites")]
    public void ANewCategoryName_ThatIsATabOrBlank_IsRefused(string name) =>
        Assert.NotNull(ToolCatalog.ValidateNewCategoryName(name));

    [Fact]
    public void ANewCategoryName_ThatIsAGameCategoryOrCollectionName_IsAllowed() =>
        Assert.Null(ToolCatalog.ValidateNewCategoryName("Couch"));

    [Fact]
    public void ChangeCategory_OnTheToolsPage_SavesTheChips_AndAddsTheTabs()
    {
        WpfTestHost.Run(() =>
        {
            var (vm, storage) = NewTools(Program("Moonlight", "Streaming"), Program("Vortex", "Mods"));
            var host = new FakeDialogHost { PickCategoriesAnswer = current => [.. current, "Couch"] };
            using (DialogHost.Use(host)) vm.ChangeCategory(Card(vm, "Moonlight"));

            Assert.Equal(["Streaming", "Couch"], ToolCatalog.CategoriesOf(Card(vm, "Moonlight").Tool));
            Assert.Contains(vm.CategoryTabs, t => t.Name == "Couch");
            var saved = storage.LoadTools().Single(t => t.Name == "Moonlight");
            Assert.Equal("Streaming", saved.Category);
            Assert.Equal(["Couch"], saved.ExtraCategories);
        });
    }

    [Fact]
    public void ChangeCategory_Cancelled_ChangesNothing()
    {
        WpfTestHost.Run(() =>
        {
            var (vm, _) = NewTools(Program("Moonlight", "Streaming", "Couch"));
            using (DialogHost.Use(new FakeDialogHost())) vm.ChangeCategory(Card(vm, "Moonlight"));
            Assert.Equal(["Streaming", "Couch"], ToolCatalog.CategoriesOf(Card(vm, "Moonlight").Tool));
        });
    }

    [Fact]
    public void AToolSavedBeforeExtras_LoadsWithNone()
    {
        var storage = new StorageService(Path.Combine(_root, "old"), Path.Combine(_root, "local"));
        Directory.CreateDirectory(Path.Combine(_root, "old"));
        storage.SaveTools([Program("Vortex", "Mods")]);
        var file = Directory.GetFiles(Path.Combine(_root, "old"), "tools.json", SearchOption.AllDirectories).Single();
        File.WriteAllText(file, File.ReadAllText(file).Replace("\"ExtraCategories\": [],", string.Empty).Replace("\"ExtraCategories\":[],", string.Empty));

        var loaded = storage.LoadTools().Single();
        Assert.NotNull(loaded.ExtraCategories);
        Assert.Equal(["Mods"], ToolCatalog.CategoriesOf(loaded));
    }

    [Fact]
    public void TheActivityLine_NamesEveryCategory()
    {
        var before = ToolChanges.Capture(Program("Moonlight", "Streaming"));
        var after = ToolChanges.Capture(Program("Moonlight", "Streaming", "Couch"));
        var edit = ToolChanges.DescribeEdit(before, after);
        Assert.NotNull(edit);
        Assert.Contains("Streaming -> Streaming, Couch", edit!.Value.Detail);
    }
}
