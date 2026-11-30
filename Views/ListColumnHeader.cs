using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using TrayTrigger.ViewModels;

namespace TrayTrigger.Views;

/// <summary>
/// What a list's column header does, the same for the Library's Details List and the Tools page's List view, as File
/// Explorer's does: a handle drag resizes (<see cref="ListColumnWidths.Resize"/>), a double-click on a handle fits the
/// column to what is in it, and the right-click menu has Size Column to Fit, Size All Columns to Fit and Reset Column
/// Widths. Each view says where its columns are and how wide its cells are; this does the rest.
/// </summary>
internal static class ListColumnHeader
{
    /// <summary>
    /// A drag on <paramref name="column"/>'s handle. <paramref name="collapsible"/> maps a column that leaves a narrow
    /// window to its index in the header grid, so a drag never takes width from a column that isn't on screen.
    /// </summary>
    public static void Drag(ListColumnWidths widths, Grid header, string column, double change, int titleIndex, int spareIndex,
        IReadOnlyDictionary<string, int> collapsible)
    {
        var columns = header.ColumnDefinitions;
        widths.Resize(column, change, columns[titleIndex].ActualWidth, columns[spareIndex].ActualWidth,
            c => !collapsible.TryGetValue(c, out int index) || columns[index].ActualWidth > 0);
    }

    /// <summary>The column under the mouse in the header grid, by its index in <paramref name="columnAt"/>; null over a column that can't be sized.</summary>
    public static string? ColumnUnderMouse(Grid header, IReadOnlyList<string> columnAt)
    {
        double x = Mouse.GetPosition(header).X;
        double left = 0;
        var columns = header.ColumnDefinitions;
        for (int i = 0; i < columns.Count; i++)
        {
            double right = left + columns[i].ActualWidth;
            if (x >= left && x < right) return i < columnAt.Count && columnAt[i].Length > 0 ? columnAt[i] : null;
            left = right;
        }
        return null;
    }

    /// <summary>
    /// The width that shows a column's header and every listed item's cell in full: the widest of them. The header is
    /// its label, the sort arrow beside it, the button's padding and the handle on its right edge.
    /// </summary>
    public static double Fit<T>(FrameworkElement scope, string headerLabel, IEnumerable<T> items, Func<T, double> cellWidth)
    {
        double header = Text(scope, headerLabel, "FontSizeBody", FontWeights.SemiBold) + Text(scope, "▲", "FontSizeBadge", FontWeights.SemiBold) + 5 + 10 + 11;
        double widest = items.Select(cellWidth).DefaultIfEmpty(0).Max();
        return Math.Ceiling(Math.Max(header, widest)) + 2;
    }

    /// <summary>A badge's width: its text, 10 padding, a 1 border each side, and 8 before it.</summary>
    public static double Badge(FrameworkElement scope, string? label) =>
        string.IsNullOrEmpty(label) ? 0 : Text(scope, label, "FontSizeBadge", FontWeights.SemiBold) + 10 + 2 + 8;

    /// <summary>How wide <paramref name="text"/> is in the text size and font on screen.</summary>
    public static double Text(FrameworkElement scope, string? text, string sizeKey, FontWeight weight)
    {
        if (string.IsNullOrEmpty(text)) return 0;
        var block = new TextBlock
        {
            Text = text,
            FontSize = scope.TryFindResource(sizeKey) is double size ? size : 13,
            FontWeight = weight,
            FontFamily = scope.TryFindResource("AppFont") as FontFamily ?? SystemFonts.MessageFontFamily,
        };
        block.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        return block.DesiredSize.Width;
    }
}
