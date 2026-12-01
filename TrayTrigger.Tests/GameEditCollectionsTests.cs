using System.IO;
using TrayTrigger.Models;
using TrayTrigger.Services;
using TrayTrigger.ViewModels;

namespace TrayTrigger.Tests;

/// <summary>
/// Edit Game's Category and Collections rows on Identity &amp; Library: pills, a dialog beside each, and both
/// waiting for Save. Collections reach the library through its own add and remove, so its tabs and tools follow.
/// </summary>
public class GameEditCollectionsTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "TrayTriggerTests", Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        try { Directory.Delete(_root, recursive: true); } catch { }
    }

    private GameEditViewModel Create(GameEntry game, IReadOnlyList<string>? known = null,
        Action<GameEntry, IReadOnlyList<string>, IReadOnlyList<string>>? apply = null) =>
        new(game, new[] { "Action" },
            new IconExtractorService(new StorageService(Path.Combine(_root, "roaming"), Path.Combine(_root, "local"))),
            knownCollections: known, applyCollections: apply);

    [Fact]
    public void OpensWithTheGamesCollections_AndChoosingThemAgainIsNoChange() => StaThread.Run(() =>
    {
        var vm = Create(new GameEntry { Name = "Hades", Category = "Action", Collections = ["Backlog", "Couch co-op"] });
        Assert.Equal(["Backlog", "Couch co-op"], vm.Collections);
        Assert.True(vm.HasCollections);
        Assert.False(vm.HasNoCollections);

        vm.Collections = ["couch CO-OP", "Backlog"];
        Assert.False(vm.HasUnsavedChanges);

        vm.Collections = ["Backlog"];
        Assert.True(vm.HasUnsavedChanges);
    });

    [Fact]
    public void TheDialogLists_TheLibrarysCollections_TickedForThisGame() => StaThread.Run(() =>
    {
        var vm = Create(new GameEntry { Name = "Hades", Collections = ["Backlog"] }, known: ["Spy games", "Backlog"]);
        vm.Collections = ["Backlog", "New one"];
        var choices = vm.BuildCollectionChoices();
        Assert.Equal(["Backlog", "New one", "Spy games"], choices.Select(c => c.Name));
        Assert.Equal([true, true, false], choices.Select(c => c.IsChecked == true));
    });

    [Fact]
    public void Save_HandsTheLibraryWhatWasAddedAndTakenAway() => StaThread.Run(() =>
    {
        var game = new GameEntry { Name = "Hades", Collections = ["Backlog", "Old"] };
        IReadOnlyList<string>? added = null, removed = null;
        var vm = Create(game, apply: (g, add, remove) => { Assert.Same(game, g); added = add; removed = remove; });
        vm.Collections = ["Backlog", "Spy games"];
        vm.SaveCommand.Execute(null);
        Assert.Equal(["Spy games"], added);
        Assert.Equal(["Old"], removed);
    });

    [Fact]
    public void Save_WithNoCollectionChange_LeavesTheLibraryAlone() => StaThread.Run(() =>
    {
        bool called = false;
        var vm = Create(new GameEntry { Name = "Hades", Collections = ["Backlog"] }, apply: (_, _, _) => called = true);
        vm.Name = "Hades II";
        vm.SaveCommand.Execute(null);
        Assert.False(called);
    });

    [Fact]
    public void Save_WithoutALibrary_WritesThemOntoTheGame() => StaThread.Run(() =>
    {
        var game = new GameEntry { Name = "Hades" };
        var vm = Create(game);
        Assert.True(vm.HasNoCollections);
        vm.Collections = ["Backlog"];
        vm.SaveCommand.Execute(null);
        Assert.Equal(["Backlog"], game.Collections);
    });

    [Fact]
    public void Cancel_KeepsTheGamesCollections() => StaThread.Run(() =>
    {
        var game = new GameEntry { Name = "Hades", Collections = ["Backlog"] };
        var vm = Create(game, apply: (_, _, _) => throw new InvalidOperationException("Cancel must not save"));
        vm.Collections = [];
        vm.CancelCommand.Execute(null);
        Assert.Equal(["Backlog"], game.Collections);
    });

    [Fact]
    public void ACategoryOfItsOwn_ShowsAsAPill_AndNoneShowsUncategorized() => StaThread.Run(() =>
    {
        var vm = Create(new GameEntry { Name = "Hades", Category = "" });
        Assert.True(vm.IsUncategorized);
        vm.Category = "Action";
        Assert.False(vm.IsUncategorized);
        Assert.True(vm.HasUnsavedChanges);
    });
}
