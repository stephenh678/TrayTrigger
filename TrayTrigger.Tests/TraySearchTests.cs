using System.IO;
using System.Text.Json;
using TrayTrigger.Models;
using TrayTrigger.Services;

namespace TrayTrigger.Tests;

/// <summary>UX-16: which games and tools the tray menu's search box lists, and in what order.</summary>
public class TraySearchTests
{
    private sealed record Item(string Name, string Category);

    private static readonly Item[] Library =
    {
        new("Hades", "Roguelike"),
        new("Hades II", "Roguelike"),
        new("Shadow of the Tomb Raider", "Action"),
        new("Halo Infinite", "Shooter"),
        new("Dead Cells", "Roguelike"),
        new("Cyberpunk 2077", "RPG"),
    };

    private static List<string> Names(string? query, int max = TraySearch.MaxGames) =>
        TraySearch.Match(Library, i => i.Name, i => i.Category, query, max).Select(i => i.Name).ToList();

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void EmptyQuery_ListsNothing(string? query) => Assert.Empty(Names(query));

    /// <summary>
    /// The Library, Tools and Activity filters match as every search does: every word somewhere in the fields, so
    /// "cyberpunk rpg" keeps Cyberpunk 2077 in RPG, and an empty filter keeps everything.
    /// </summary>
    [Fact]
    public void Filters_KeepWhatHasEveryWord_AnywhereInItsFields()
    {
        Assert.True(TraySearch.HasEveryWord("cyberpunk rpg", "Cyberpunk 2077", "RPG", @"C:\Games\cp.exe"));
        Assert.True(TraySearch.HasEveryWord("games cp", "Cyberpunk 2077", "RPG", @"C:\Games\cp.exe"));
        Assert.False(TraySearch.HasEveryWord("cyberpunk shooter", "Cyberpunk 2077", "RPG", @"C:\Games\cp.exe"));
        Assert.True(TraySearch.HasEveryWord("  ", "anything"));
    }

    /// <summary>Every filter box uses the one reading of words (SearchQuery), not a phrase search of their own.</summary>
    [Fact]
    public void Filters_UseTheOneMatch()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null && !File.Exists(Path.Combine(dir.FullName, "TrayTrigger.csproj"))) dir = dir.Parent;
        foreach (string file in new[] { "ViewModels/LibraryViewModel.Categories.cs", "Services/ToolCatalog.cs", "ViewModels/ActivityViewModel.cs",
            "ViewModels/CopySettingsViewModel.cs", "ViewModels/ScanForGamesViewModel.cs", "ViewModels/FolderBatchImportViewModel.cs", "ViewModels/FilterFlyoutViewModel.cs" })
        {
            string code = File.ReadAllText(Path.Combine(dir!.FullName, file));
            Assert.True(code.Contains("TraySearch.HasEveryWord(") || code.Contains("SearchQuery.Parse(") || code.Contains("_searchQuery.Matches("), file);
        }
    }

    [Fact]
    public void NameStartsWith_ComesBeforeContains_ThenCategory()
    {
        // "ha": Hades, Hades II, Halo start with it; Shadow contains it; no category has it.
        Assert.Equal(new[] { "Hades", "Hades II", "Halo Infinite", "Shadow of the Tomb Raider" }, Names("ha"));
    }

    [Fact]
    public void CategoryMatches_AreListedAfterNameMatches()
    {
        // "rogue" is only in categories.
        Assert.Equal(new[] { "Dead Cells", "Hades", "Hades II" }, Names("rogue"));
    }

    /// <summary>As Search everything matches (docs/search-standard.md): every word in the name or the category, in any order.</summary>
    [Fact]
    public void EveryWord_IsInTheNameOrTheCategory()
    {
        Assert.Equal(new[] { "Hades", "Hades II" }, Names("hades rogue"));
        Assert.Equal(new[] { "Hades", "Hades II" }, Names("rogue hades"));
        Assert.Equal(new[] { "Shadow of the Tomb Raider" }, Names("tomb shadow"));
        Assert.Empty(Names("hades shooter"));
    }

    [Fact]
    public void MatchIsCaseInsensitive_AndTrimmed() => Assert.Equal(new[] { "Cyberpunk 2077" }, Names("  CYBER "));

    [Fact]
    public void NoMatch_IsEmpty() => Assert.Empty(Names("zzz"));

    [Fact]
    public void ResultsAreCapped() => Assert.Equal(2, Names("a", max: 2).Count);

    [Fact]
    public void TrayMenuHotkey_DefaultsToCtrlAltT_IncludingForASettingsFileWithoutIt()
    {
        Assert.Equal("Ctrl+Alt+T", new AppSettings().TrayMenuHotkey);
        var older = JsonSerializer.Deserialize<AppSettings>("{\"GlobalManageHotkey\": \"Ctrl+Alt+G\"}");
        Assert.Equal("Ctrl+Alt+T", older!.TrayMenuHotkey);
    }

    [Fact]
    public void SearchBox_IsOnByDefault_IncludingForASettingsFileFromBefore150()
    {
        Assert.True(new AppSettings().ShowTraySearch);
        var older = JsonSerializer.Deserialize<AppSettings>("{\"CompactTrayMenu\": true}");
        Assert.True(older!.ShowTraySearch);
    }
}
