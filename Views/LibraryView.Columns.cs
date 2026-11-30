using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using TrayTrigger.ViewModels;

namespace TrayTrigger.Views;

/// <summary>
/// The Details List's column header, as File Explorer's (ListColumnHeader does the work): dragging a handle moves that
/// column's right edge with the mouse, and the columns after it with it, saved once when the drag ends. Double-clicking
/// a handle sizes that column to fit what is in it, and the header's right-click menu has Size Column to Fit, Size All
/// Columns to Fit and Reset Column Widths. The Tools page's List view does the same (ToolsView.Columns.cs).
/// </summary>
public partial class LibraryView
{
    private const int TitleColumn = 1;
    private const int SpareColumn = 8;

    /// <summary>The header grid's columns that can be sized, by index (0 is the icon, 8 the spare room, 9 Actions).</summary>
    private static readonly string[] ColumnAt =
        ["", DetailsListColumns.Title, DetailsListColumns.Launcher, DetailsListColumns.Category, DetailsListColumns.Profile,
         DetailsListColumns.Playtime, DetailsListColumns.LastPlayed, DetailsListColumns.Size];

    /// <summary>The columns that leave a narrow window, by their index in the header grid.</summary>
    private static readonly Dictionary<string, int> Collapsible = new()
    {
        [DetailsListColumns.Launcher] = 2,
        [DetailsListColumns.Profile] = 4,
    };

    /// <summary>The column the header's menu was opened over, for Size Column to Fit; null over the icon or Actions.</summary>
    private string? _menuColumn;

    private void ColumnGrip_DragDelta(object sender, DragDeltaEventArgs e)
    {
        if (sender is Thumb { Tag: string column })
            ListColumnHeader.Drag(DetailsListColumns.Instance, DetailsHeaderGrid, column, e.HorizontalChange, TitleColumn, SpareColumn, Collapsible);
    }

    private void ColumnGrip_DragCompleted(object sender, DragCompletedEventArgs e) => DetailsListColumns.Instance.SaveIfChanged();

    /// <summary>Double-clicking a column's line sizes it to fit, as in File Explorer.</summary>
    private void ColumnGrip_MouseDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (sender is Thumb { Tag: string column }) FitColumns([column]);
        e.Handled = true;
    }

    private void DetailsHeader_ContextMenuOpening(object sender, ContextMenuEventArgs e)
    {
        _menuColumn = ListColumnHeader.ColumnUnderMouse(DetailsHeaderGrid, ColumnAt);
        SizeColumnToFitItem.IsEnabled = _menuColumn != null;
    }

    private void SizeColumnToFit_Click(object sender, RoutedEventArgs e)
    {
        if (_menuColumn != null) FitColumns([_menuColumn]);
    }

    private void SizeAllColumnsToFit_Click(object sender, RoutedEventArgs e) => FitColumns(DetailsListColumns.Order);

    private void ResetColumnWidths_Click(object sender, RoutedEventArgs e) => DetailsListColumns.Instance.Reset();

#if DEBUG
    /// <summary>Dev captures (--screenshot-list-fit): Size All Columns to Fit, as the header menu does.</summary>
    internal void SizeAllColumnsToFit() => FitColumns(DetailsListColumns.Order);
#endif

    private void FitColumns(IEnumerable<string> columns)
    {
        if (DataContext is not MainViewModel main) return;
        var games = main.Library.FilteredGames.Cast<object>().OfType<GameCardViewModel>().ToList();
        DetailsListColumns.Instance.SetWidths(columns.ToDictionary(c => c, c => ListColumnHeader.Fit(this, HeaderLabel(c), games, g => CellWidth(c, g))));
    }

    /// <summary>A game's cell in <paramref name="column"/>: its value plus the padding, pill and margins the row gives it (LibraryView.xaml).</summary>
    private double CellWidth(string column, GameCardViewModel g) => column switch
    {
        // The star (22 + 4), the name, the badges beside it, 10 at the end, and a little over: the name is the one
        // column where a pixel short cuts the text.
        DetailsListColumns.Title => 26 + Text(g.Name, "FontSizeBody", FontWeights.SemiBold) + 10 + 12
            + (g.IsUnavailable ? Badge(g.UnavailableLabel) : 0) + (g.IsHidden ? Badge("HIDDEN") : 0) + (g.IsPlaying ? Badge(g.PlayingTagText) : 0),
        // The pill: logo (about 11 + 4), name, 12 padding; then 8 before the next column.
        DetailsListColumns.Launcher => 15 + Text(g.LauncherBadgeLabel, "FontSizeBadge", FontWeights.SemiBold) + 12 + 8,
        DetailsListColumns.Category => Text(g.Category, "FontSizeBadge", FontWeights.Normal) + 14 + 2 + 8,
        DetailsListColumns.Profile => Text(g.ListProfileLabel, "FontSizeBadge", FontWeights.SemiBold) + 14 + 8,
        DetailsListColumns.Playtime => Text(g.ListPlaytimeDisplay, "FontSizeBody", FontWeights.Normal) + 16,
        DetailsListColumns.LastPlayed => Text(g.LastPlayedDisplay, "FontSizeBody", FontWeights.Normal) + 8,
        DetailsListColumns.Size => Text(g.ListSizeDisplay, "FontSizeBody", FontWeights.Normal) + 16,
        _ => 0,
    };

    private double Badge(string label) => ListColumnHeader.Badge(this, label);
    private double Text(string? text, string sizeKey, FontWeight weight) => ListColumnHeader.Text(this, text, sizeKey, weight);

    private static string HeaderLabel(string column) => column switch
    {
        DetailsListColumns.Title => "GAME TITLE",
        DetailsListColumns.LastPlayed => "LAST PLAYED",
        _ => column.ToUpperInvariant(),
    };
}
