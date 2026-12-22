using System.IO;
using TrayTrigger.Models;
using TrayTrigger.Services;
using TrayTrigger.ViewModels;

namespace TrayTrigger.Tests;

/// <summary>
/// The tool showcase: Fullscreen mode's Apps tab (most recently opened first) and the Tools page's Showcase view (the
/// page's own order). The picked tool stays picked through a change, and each strip keeps its own pick.
/// </summary>
public class ToolShowcaseTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "TrayTriggerTests", Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        try { Directory.Delete(_root, recursive: true); } catch { }
    }

    private ToolsViewModel NewTools(params ToolEntry[] tools)
    {
        var storage = new StorageService(Path.Combine(_root, Guid.NewGuid().ToString("N")), Path.Combine(_root, "local"));
        var vm = new ToolsViewModel(storage, new IconExtractorService(storage), new ShortcutService(), new ToolLauncherService(), new XboxScannerService(), new AppSettings());
        vm.ReplaceToolsForCapture(tools);
        return vm;
    }

    private static ToolEntry Program(string name, DateTime? used = null) =>
        new() { Name = name, TargetPath = @"C:\Tools\" + name + ".exe", LastUsedUtc = used, Category = "Tools" };

    private static string[] Names(ToolShowcaseViewModel showcase) => showcase.Strip.Select(t => t.Card.Name).ToArray();

    [Fact]
    public void FullScreen_PutsTheMostRecentlyOpenedFirst_ThenAToZ()
    {
        var tools = NewTools(Program("Brave"), Program("Discord", DateTime.UtcNow.AddDays(-1)), Program("Alpha"), Program("Chrome", DateTime.UtcNow));
        var showcase = new ToolShowcaseViewModel(tools.Tools, fullScreen: true);

        Assert.Equal(["Chrome", "Discord", "Alpha", "Brave"], Names(showcase));
        Assert.Equal("Chrome", showcase.Current?.Name);
        Assert.True(showcase.Strip[0].IsCurrent);
        Assert.Equal("Apps (4)", showcase.StripLabel);
        Assert.Equal("Program · Tools", showcase.MetaLine);
    }

    [Fact]
    public void ToolsPage_KeepsThePagesOrder_AndCallsTheToolWhatItIs()
    {
        var tools = NewTools(Program("Brave"), Program("Alpha", DateTime.UtcNow));
        var showcase = tools.Showcase;

        Assert.Equal(tools.FilteredTools.Cast<ToolCardViewModel>().Select(t => t.Name), Names(showcase));
        Assert.StartsWith("Program · ", showcase.MetaLine);
        Assert.Equal($"All Tools ({showcase.Strip.Count})", showcase.StripLabel);

        // A category tab names itself, as the game strip's label names its tab.
        tools.SelectedCategory = "Tools";
        Assert.Equal($"Tools ({showcase.Strip.Count})", showcase.StripLabel);
    }

    [Fact]
    public void ThePickedTool_StaysPicked_WhenTheListChanges_AndTheFirstIsPickedWhenItGoes()
    {
        var tools = NewTools(Program("Alpha"), Program("Brave"), Program("Chrome"));
        var showcase = tools.Showcase;
        var brave = tools.Tools.Single(t => t.Name == "Brave");
        showcase.Current = brave;

        tools.SearchText = "r";   // Brave and Chrome
        Assert.Same(brave, showcase.Current);
        Assert.DoesNotContain(showcase.Strip, t => t.Card.Name == "Alpha");

        tools.SearchText = "Chrome";
        Assert.Equal("Chrome", showcase.Current?.Name);
        Assert.Single(showcase.Strip, t => t.IsCurrent);
    }

    [Fact]
    public void EachStrip_KeepsItsOwnPick_ThoughTheToolsAreShared()
    {
        var tools = NewTools(Program("Alpha"), Program("Brave"));
        var fullScreen = new ToolShowcaseViewModel(tools.Tools, fullScreen: true);
        fullScreen.Current = tools.Tools.Single(t => t.Name == "Brave");

        Assert.Equal("Brave", fullScreen.Current?.Name);
        Assert.Equal("Alpha", tools.Showcase.Current?.Name);
    }

    [Fact]
    public void PickingAToolNotInTheStrip_LeavesThePickAsItIs()
    {
        var tools = NewTools(Program("Alpha"), Program("Brave"));
        var fullScreen = new ToolShowcaseViewModel(tools.Tools.Where(t => t.Name == "Alpha").ToList(), fullScreen: true);

        fullScreen.Current = tools.Tools.Single(t => t.Name == "Brave");

        Assert.Equal("Alpha", fullScreen.Current?.Name);
    }

    [Fact]
    public void TheChip_ListsEveryCategory()
    {
        var discord = Program("Discord");
        discord.ExtraCategories = ["Voice"];
        var tools = NewTools(discord);
        var showcase = new ToolShowcaseViewModel(tools.Tools, fullScreen: true);

        Assert.Equal("Program · Tools · Voice", showcase.MetaLine);
    }

    [Fact]
    public void Facts_SayWhenItWasLastOpened_AndOnTheToolsPageItsHotkeyAndGames()
    {
        var now = new DateTime(2026, 12, 9, 21, 0, 0, DateTimeKind.Local);
        var never = new ToolEntry { Name = "Never", TargetPath = @"C:\Tools\Never.exe" };
        var today = new ToolEntry { Name = "Today", TargetPath = @"C:\Tools\Today.exe", LastUsedUtc = now.AddHours(-1).ToUniversalTime(), Hotkey = "Ctrl+Alt+D" };
        var tools = NewTools(never, today);
        var neverCard = tools.Tools.Single(t => t.Name == "Never");
        var todayCard = tools.Tools.Single(t => t.Name == "Today");

        Assert.StartsWith("Not opened from TrayTrigger yet", ToolShowcaseViewModel.FactsFor(neverCard, fullScreen: true, now));
        Assert.StartsWith("Last opened today, ", ToolShowcaseViewModel.FactsFor(todayCard, fullScreen: true, now));
        Assert.DoesNotContain("Hotkey", ToolShowcaseViewModel.FactsFor(todayCard, fullScreen: true, now));
        Assert.Contains("Hotkey ", ToolShowcaseViewModel.FactsFor(todayCard, fullScreen: false, now));
    }

    [Fact]
    public void OpeningTheTool_UpdatesWhenItWasLastOpened()
    {
        var tools = NewTools(Program("Alpha"));
        var showcase = new ToolShowcaseViewModel(tools.Tools, fullScreen: true);
        var changed = new List<string?>();
        showcase.PropertyChanged += (_, e) => changed.Add(e.PropertyName);

        bool used = false;
        tools.ToolUsed += () => used = true;
        tools.RecordUsed(tools.Tools[0].Id);

        Assert.True(used);
        Assert.Contains(nameof(ToolShowcaseViewModel.FactsLine), changed);
        Assert.StartsWith("Last opened today", showcase.FactsLine);
    }

    [Fact]
    public void EditTool_FromTheShowcase_OpensAsTheSidePanel_SlidingIn()
    {
        var tools = NewTools(Program("Alpha"), Program("Brave"));
        ToolEditPanel? shown = null;
        var host = new FakeDialogHost { OnEditTool = (_, panel) => { shown = panel; return false; } };
        using var _ = DialogHost.Use(host);

        tools.OpenDetails(tools.Tools[0], tools.Showcase);

        Assert.NotNull(shown);
        Assert.False(shown!.OpenInPlace);
        Assert.False(shown.LaunchRequested);
    }

    [Fact]
    public void EditTool_Launch_StartsTheToolOnceThePanelHasClosed()
    {
        var tools = NewTools(Program("Alpha"), Program("Brave"));
        // Its program isn't on this machine, so the launch gets as far as asking where it went (No: no file picker).
        var host = new FakeDialogHost { Answer = (_, _) => false, OnEditTool = (_, panel) => { panel!.LaunchRequested = true; return false; } };

        // On the app's thread: the question is asked over its main window.
        WpfTestHost.Run(() =>
        {
            using var _ = DialogHost.Use(host);
            tools.OpenDetails(tools.Tools.Single(t => t.Name == "Alpha"), tools.Showcase);
        });

        Assert.Contains(host.Asked, a => a.Message.Contains("\"Alpha\""));
    }

    [Fact]
    public void EditTool_FromAToolsMenu_SlidesIn_OverAShowcaseOnScreen_AndIsTheDialogElsewhere()
    {
        var tools = NewTools(Program("Alpha"), Program("Brave"));
        var panels = new List<ToolEditPanel?>();
        var host = new FakeDialogHost { OnEditTool = (_, panel) => { panels.Add(panel); return false; } };
        using var _ = DialogHost.Use(host);
        var alpha = tools.Tools.Single(t => t.Name == "Alpha");

        alpha.EditCommand.Execute(null);
        tools.ShowcaseOnScreen = () => tools.Showcase;
        alpha.EditCommand.Execute(null);

        Assert.False(panels[0]!.AsSidePanel);
        Assert.True(panels[1]!.AsSidePanel);
    }

    [Fact]
    public void EditTool_AsTheDialog_HasLaunchAndRemove_AsThePanelDoes()
    {
        var tools = NewTools(Program("Alpha"), Program("Brave"));
        var alpha = tools.Tools.Single(t => t.Name == "Alpha");
        ToolEditPanel? seen = null;
        // Its program isn't on this machine, so the launch gets as far as asking where it went (No: no file picker).
        var host = new FakeDialogHost { Answer = (_, _) => false, OnEditTool = (_, panel) => { seen = panel; panel!.LaunchRequested = true; return false; } };

        WpfTestHost.Run(() =>
        {
            using var _ = DialogHost.Use(host);
            tools.Edit(alpha);
        });

        Assert.False(seen!.AsSidePanel);
        Assert.NotNull(seen.OpenFileLocation);
        Assert.NotNull(seen.Remove);
        Assert.Contains(host.Asked, a => a.Message.Contains("\"Alpha\""));
    }

    [Fact]
    public void EditTool_Remove_AsksThenRemovesTheTool() => WpfTestHost.Run(() =>
    {
        // On the app's thread: the question is asked over its main window, and the list it changes is that thread's.
        var tools = NewTools(Program("Alpha"), Program("Brave"));
        var alpha = tools.Tools.Single(t => t.Name == "Alpha");
        bool removed = false;
        var host = new FakeDialogHost { OnEditTool = (_, panel) => { removed = panel!.Remove!(); return false; } };
        using var _ = DialogHost.Use(host);

        tools.OpenDetails(alpha, tools.Showcase);

        Assert.True(removed);
        Assert.DoesNotContain(alpha, tools.Tools);
    });

    [Fact]
    public void EditTool_Header_FollowsTheEdits()
    {
        var vm = new ToolEditViewModel(Program("Alpha"), Array.Empty<string>(), null!);
        Assert.Equal("Add to Favorites", vm.FavoriteButtonLabel);
        vm.ToggleFavoriteCommand.Execute(null);
        Assert.True(vm.IsFavorite);
        Assert.Equal("Remove from Favorites", vm.FavoriteButtonLabel);
        Assert.Equal("—", vm.WithGamesStat);
        vm.StartWithGames = true;
        Assert.Equal("Starts", vm.WithGamesStat);
        Assert.False(vm.HasHotkeyChip);

        // The type under the name follows the path, as the tabs do: a script picked with Browse says Script at once.
        Assert.Equal("Program · Tools", vm.HeroMetaLine);
        var raised = new List<string?>();
        vm.PropertyChanged += (_, e) => raised.Add(e.PropertyName);
        vm.TargetPath = @"C:\Tools\alpha.ps1";
        Assert.Equal("Script · Tools", vm.HeroMetaLine);
        Assert.Contains(nameof(ToolEditViewModel.HeroMetaLine), raised);
    }

    [Fact]
    public void EditTool_LTAndRT_StepAlongTheStrip_AndNotPastItsEnds()
    {
        var tools = NewTools(Program("Alpha"), Program("Brave"), Program("Chrome"));
        var showcase = tools.Showcase;
        var shown = new List<string>();
        var host = new FakeDialogHost();
        host.OnEditTool = (tool, panel) =>
        {
            shown.Add(tool.Name);
            Assert.Equal(shown.Count > 1, panel!.OpenInPlace);
            // RT until the last, which can't step on.
            if (panel.CanStep!(1)) panel.StepRequested = 1;
            return false;
        };
        using var _ = DialogHost.Use(host);

        tools.OpenDetails(showcase.Strip[0].Card, showcase);

        Assert.Equal(showcase.Strip.Select(t => t.Card.Name), shown);
        Assert.Same(showcase.Strip[^1].Card, showcase.Current);
    }

    [Fact]
    public void TheShowcase_OpensEditTool_ForThePickedTool()
    {
        var tools = NewTools(Program("Alpha"), Program("Brave"));
        var showcase = tools.Showcase;
        string? opened = null;
        var host = new FakeDialogHost { OnEditTool = (tool, panel) => { opened = panel != null ? tool.Name : null; return false; } };
        using var _ = DialogHost.Use(host);
        showcase.Current = tools.Tools.Single(t => t.Name == "Brave");

        showcase.DetailsCommand.Execute(null);

        Assert.Equal("Brave", opened);
    }

    /// <summary>The Tools page's strip selects as the Library's does, through the list behind it; Fullscreen mode's Apps tab doesn't.</summary>
    [Fact]
    public void ToolsPage_CtrlAndShiftClickSelect_AndAPlainClickClears() => StartupSmokeTests.WithAppResources(_ =>
    {
        var tools = NewTools(Program("Alpha"), Program("Brave"), Program("Chrome"));
        tools.ViewMode = ToolCatalog.ViewShowcase;
        var page = new TrayTrigger.Views.ToolsView { DataContext = tools };
        page.Measure(new System.Windows.Size(1200, 800));
        page.Arrange(new System.Windows.Rect(0, 0, 1200, 800));
        page.UpdateLayout();
        var showcase = tools.Showcase;
        ToolCardViewModel Card(string name) => tools.Tools.Single(t => t.Name == name);
        string[] Selected() => showcase.Strip.Where(t => t.IsSelected).Select(t => t.Card.Name).ToArray();
        showcase.Current = Card("Alpha");

        Assert.True(page.SelectFromShowcase(Card("Brave"), System.Windows.Input.ModifierKeys.Shift));
        Assert.Equal(["Alpha", "Brave"], Selected());
        Assert.True(tools.HasMultipleSelection && showcase.HasSelection);
        Assert.True(page.SelectFromShowcase(Card("Alpha"), System.Windows.Input.ModifierKeys.Control));
        Assert.Equal(["Brave"], Selected());
        page.SelectAllTools();
        Assert.Equal(3, tools.SelectedTools.Count);

        Assert.False(page.SelectFromShowcase(Card("Chrome"), System.Windows.Input.ModifierKeys.None));
        Assert.Empty(Selected());
        Assert.False(showcase.HasSelection);
        Assert.Equal("Alpha", showcase.Current?.Name);
    });
}
