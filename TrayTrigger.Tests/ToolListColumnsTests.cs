using TrayTrigger.Services;
using TrayTrigger.ViewModels;

namespace TrayTrigger.Tests;

/// <summary>The Tools List view's columns: the same sizing as the Library's Details List, its own columns, sorts and values.</summary>
public class ToolListColumnsTests
{
    [Fact]
    public void ItsColumns_StartAtTheirDefaults_AndFitWithinTheirLimits()
    {
        var columns = new ToolListColumns();
        var saves = new List<Dictionary<string, double>>();
        columns.Attach(null, saves.Add);
        Assert.Equal(["Title", "Type", "Category", "WithGames", "LastUsed", "Hotkey"], columns.Columns);
        Assert.Equal(100, columns.TypeWidthValue);
        Assert.True(columns.IsTitleFilling);

        columns.SetWidths(new Dictionary<string, double> { [ToolListColumns.Hotkey] = 10, [ToolListColumns.WithGames] = 600 });
        Assert.Equal(85, columns.HotkeyWidthValue);
        Assert.Equal(600, columns.WithGamesWidth.Value);
        Assert.Single(saves);
    }

    [Theory]
    [InlineData(ToolsViewModel.ColumnTitle, ToolCatalog.PageSortName)]
    [InlineData(ToolListColumns.Type, ToolCatalog.PageSortType)]
    [InlineData(ToolListColumns.Category, ToolCatalog.PageSortCategory)]
    [InlineData(ToolListColumns.WithGames, ToolCatalog.PageSortWithGamesFirst)]
    [InlineData(ToolListColumns.LastUsed, ToolCatalog.SortRecentlyUsed)]
    [InlineData(ToolListColumns.Hotkey, ToolCatalog.PageSortHotkey)]
    public void EachColumnHeader_SortsByItsOwnOption(string column, string option)
    {
        Assert.Equal(option, ToolsViewModel.OptionForColumn(column));
        Assert.Equal(column, ToolsViewModel.ColumnOf(option));
        Assert.Contains(option, ToolCatalog.PageSortOptions);
    }

    [Fact]
    public void FavoritesFirst_AndRecentlyAdded_HaveNoColumn()
    {
        Assert.Null(ToolsViewModel.ColumnOf(ToolCatalog.PageSortFavoritesFirst));
        Assert.Null(ToolsViewModel.ColumnOf(ToolCatalog.SortRecentlyAdded));
    }

    [Fact]
    public void LastUsed_ReadsTodayYesterdayADate_OrNeverUsed()
    {
        var now = new DateTime(2026, 11, 29, 15, 0, 0, DateTimeKind.Local);
        Assert.Equal("Never used", ToolCardViewModel.FormatLastUsed(null, now));
        Assert.StartsWith("Today, ", ToolCardViewModel.FormatLastUsed(now.AddHours(-2).ToUniversalTime(), now));
        Assert.StartsWith("Yesterday, ", ToolCardViewModel.FormatLastUsed(now.AddDays(-1).ToUniversalTime(), now));
        Assert.Equal("Nov 20, 2026", ToolCardViewModel.FormatLastUsed(now.AddDays(-9).ToUniversalTime(), now));
    }
}
