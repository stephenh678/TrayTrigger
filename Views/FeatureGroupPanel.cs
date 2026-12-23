using System;
using System.Windows;
using System.Windows.Controls;

namespace TrayTrigger.Views;

/// <summary>
/// A card of tiles: the first child is the card itself (its heading band), drawn behind the rest, and the others sit on it
/// in <see cref="Columns"/> columns, each row as tall as its tallest tile. A narrow window or larger text takes fewer
/// columns. One marked <see cref="SpecGridPanel.IsWideProperty"/> has a row of its own. The tiles stay direct children of
/// the panel, so the page's card search (Views/CardSearch) finds each by its name.
/// </summary>
public sealed class FeatureGroupPanel : Panel
{
    /// <summary>This Install's spacing, so the two tabs line up: 6 between tiles, and a page card's padding with its 1 outline.</summary>
    private const double Gap = 6, Side = 15, Bottom = 13, DefaultBodySize = 12;

    public static readonly DependencyProperty ColumnsProperty = DependencyProperty.Register(
        nameof(Columns), typeof(int), typeof(FeatureGroupPanel), new FrameworkPropertyMetadata(2, FrameworkPropertyMetadataOptions.AffectsMeasure));
    public int Columns { get => (int)GetValue(ColumnsProperty); set => SetValue(ColumnsProperty, value); }

    public static readonly DependencyProperty MinTileWidthProperty = DependencyProperty.Register(
        nameof(MinTileWidth), typeof(double), typeof(FeatureGroupPanel), new FrameworkPropertyMetadata(330.0, FrameworkPropertyMetadataOptions.AffectsMeasure));
    /// <summary>The narrowest a tile gets, at the default text size, before the panel takes a column fewer.</summary>
    public double MinTileWidth { get => (double)GetValue(MinTileWidthProperty); set => SetValue(MinTileWidthProperty, value); }

    /// <summary>How many columns fit.</summary>
    internal static int ColumnsFor(double inner, int most, double minTile)
    {
        for (int n = Math.Max(1, most); n > 1; n--)
            if ((inner - Gap * (n - 1)) / n >= minTile) return n;
        return 1;
    }

    protected override Size MeasureOverride(Size available)
    {
        double width = double.IsInfinity(available.Width) ? 760 : available.Width;
        return new Size(width, Layout(width, arrange: false));
    }

    protected override Size ArrangeOverride(Size final)
    {
        Layout(final.Width, arrange: true);
        return final;
    }

    private double Layout(double width, bool arrange)
    {
        if (InternalChildren.Count == 0) return 0;
        var card = InternalChildren[0];
        if (!arrange) card.Measure(new Size(width, double.PositiveInfinity));
        double scale = TryFindResource("FontSizeBody") is double body ? body / DefaultBodySize : 1;
        double inner = Math.Max(0, width - Side * 2);
        int columns = ColumnsFor(inner, Columns, MinTileWidth * scale);
        double tile = Math.Max(0, (inner - Gap * (columns - 1)) / columns);

        // The card's own height is its heading, the gap under it and its bottom padding; the tiles start above that padding.
        double y = Math.Max(0, card.DesiredSize.Height - Bottom);
        for (int i = 1; i < InternalChildren.Count;)
        {
            bool wide = SpecGridPanel.GetIsWide(InternalChildren[i]);
            int count = 1;
            while (!wide && count < columns && i + count < InternalChildren.Count && !SpecGridPanel.GetIsWide(InternalChildren[i + count])) count++;
            double w = wide ? inner : tile, height = 0;
            for (int k = i; k < i + count; k++)
            {
                if (!arrange) InternalChildren[k].Measure(new Size(w, double.PositiveInfinity));
                height = Math.Max(height, InternalChildren[k].DesiredSize.Height);
            }
            if (arrange)
                for (int k = 0; k < count; k++) InternalChildren[i + k].Arrange(new Rect(Side + k * (tile + Gap), y, w, height));
            y += height + Gap;
            i += count;
        }
        double total = y - Gap + Bottom;
        if (arrange) card.Arrange(new Rect(0, 0, width, total));
        return total;
    }
}
