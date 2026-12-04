using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using TrayTrigger.ViewModels;

namespace TrayTrigger.Views;

/// <summary>
/// The List view's column header, the same as the Library's Details List (ListColumnHeader does the work): dragging a
/// handle moves that column's right edge, and the columns after it; double-clicking it sizes the column to fit; the
/// header's right-click menu has Size Column to Fit, Size All Columns to Fit and Reset Column Widths.
/// </summary>
public partial class ToolsView
{
    private const int ToolTitleColumn = 1;
    private const int ToolSpareColumn = 7;

    /// <summary>The header grid's columns that can be sized, by index (0 is the icon, 7 the spare room, 8 Launch).</summary>
    private static readonly string[] ToolColumnAt =
        ["", ToolListColumns.Title, ToolListColumns.Type, ToolListColumns.Category, ToolListColumns.WithGames,
         ToolListColumns.LastUsed, ToolListColumns.Hotkey];

    /// <summary>Type and Hotkey leave a narrow window: their index in the header grid.</summary>
    private static readonly Dictionary<string, int> ToolCollapsible = new()
    {
        [ToolListColumns.Type] = 2,
        [ToolListColumns.Hotkey] = 6,
    };

    private string? _menuColumn;

    private void ColumnGrip_DragDelta(object sender, DragDeltaEventArgs e)
    {
        if (sender is Thumb { Tag: string column })
            ListColumnHeader.Drag(ToolListColumns.Instance, ToolsHeaderGrid, column, e.HorizontalChange, ToolTitleColumn, ToolSpareColumn, ToolCollapsible);
    }

    private void ColumnGrip_DragCompleted(object sender, DragCompletedEventArgs e) => ToolListColumns.Instance.SaveIfChanged();

    private void ColumnGrip_MouseDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (sender is Thumb { Tag: string column }) FitColumns([column]);
        e.Handled = true;
    }

    private void ToolsHeader_ContextMenuOpening(object sender, ContextMenuEventArgs e)
    {
        _menuColumn = ListColumnHeader.ColumnUnderMouse(ToolsHeaderGrid, ToolColumnAt);
        SizeToolColumnToFitItem.IsEnabled = _menuColumn != null;
    }

    private void SizeColumnToFit_Click(object sender, RoutedEventArgs e)
    {
        if (_menuColumn != null) FitColumns([_menuColumn]);
    }

    private void SizeAllColumnsToFit_Click(object sender, RoutedEventArgs e) => FitColumns(ToolListColumns.Order);

    private void ResetColumnWidths_Click(object sender, RoutedEventArgs e) => ToolListColumns.Instance.Reset();

#if DEBUG
    /// <summary>Dev captures (--screenshot-tools-list-fit): Size All Columns to Fit, as the header menu does.</summary>
    internal void SizeAllColumnsToFit() => FitColumns(ToolListColumns.Order);
#endif

    private void FitColumns(IEnumerable<string> columns)
    {
        if (DataContext is not ToolsViewModel tools) return;
        var cards = tools.FilteredTools.Cast<object>().OfType<ToolCardViewModel>().ToList();
        ToolListColumns.Instance.SetWidths(columns.ToDictionary(c => c, c => ListColumnHeader.Fit(this, HeaderLabel(c), cards, t => CellWidth(c, t))));
    }

    /// <summary>A tool's cell in <paramref name="column"/>: its value plus the padding, pill and margins the row gives it (ToolsView.xaml).</summary>
    private double CellWidth(string column, ToolCardViewModel t) => column switch
    {
        // The star (16 + 6), the name, the admin icon and MISSING tag beside it, 10 at the end, and a little over.
        ToolListColumns.Title => 22 + Text(t.Name, "FontSizeBody", FontWeights.SemiBold) + 10 + 12
            + (t.RunAsAdmin ? 8 + Text(Glyphs.Shield, "FontSizeBody", FontWeights.Normal) + 4 : 0) + (t.IsMissing ? ListColumnHeader.Badge(this, "MISSING") : 0),
        ToolListColumns.Type => Text(t.TypeLabel, "FontSizeBody", FontWeights.Normal) + 8,
        ToolListColumns.Category => Text(t.Category, "FontSizeBadge", FontWeights.Normal) + 14 + 2 + 8,
        ToolListColumns.WithGames => Text(t.WithGamesColumn, "FontSizeBody", FontWeights.Normal) + 8,
        ToolListColumns.LastUsed => Text(t.LastUsedDisplay, "FontSizeBody", FontWeights.Normal) + 8,
        ToolListColumns.Hotkey => Text(t.HotkeyColumn, "FontSizeBody", FontWeights.Normal) + 8,
        _ => 0,
    };

    private double Text(string? text, string sizeKey, FontWeight weight) => ListColumnHeader.Text(this, text, sizeKey, weight);

    private static string HeaderLabel(string column) => column switch
    {
        ToolListColumns.Title => "TOOL",
        ToolListColumns.WithGames => "WITH GAMES",
        ToolListColumns.LastUsed => "LAST USED",
        _ => column.ToUpperInvariant(),
    };
}
