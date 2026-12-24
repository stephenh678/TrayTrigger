using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace TrayTrigger.Views;

/// <summary>
/// Play Stats' When You Play charts side by side, or all of them stacked when there's no room for every label: never two
/// and one, which would leave a hole. They are the same height, so their feet line up. A line in the middle of each gap
/// keeps them three charts: without it the bars run on as one.
/// </summary>
public sealed class ThreeChartPanel : Panel
{
    /// <summary>The least width for three, at the default text size; larger text needs as much more.</summary>
    public const double SideBySideWidth = 740;
    private const double DefaultBodySize = 12, ColumnGap = 48, RowGap = 32;

    /// <summary>The charts' shares of the width: seven weekdays, four times of day with long names, five lengths.</summary>
    private static readonly double[] Shares = [7, 6.4, 6.6];
    private bool _stacked;

    public static readonly DependencyProperty SeparatorProperty = DependencyProperty.Register(
        nameof(Separator), typeof(Brush), typeof(ThreeChartPanel), new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));
    /// <summary>The line between two charts.</summary>
    public Brush? Separator { get => (Brush?)GetValue(SeparatorProperty); set => SetValue(SeparatorProperty, value); }

    protected override void OnRender(DrawingContext dc)
    {
        base.OnRender(dc);
        if (Separator == null) return;
        var slots = Slots(RenderSize.Width);
        for (int i = 1; i < slots.Length; i++)
            dc.DrawRectangle(Separator, null, _stacked
                ? new Rect(0, Math.Round(slots[i].Y - RowGap / 2), RenderSize.Width, 1)
                : new Rect(Math.Round(slots[i].X - ColumnGap / 2), 0, 1, RenderSize.Height));
    }

    private Rect[] Slots(double width)
    {
        var slots = new Rect[InternalChildren.Count];
        double usable = Math.Max(0, width - ColumnGap * (slots.Length - 1)), total = 0, x = 0, y = 0;
        for (int i = 0; i < slots.Length; i++) total += Shares[i % Shares.Length];
        for (int i = 0; i < slots.Length; i++)
        {
            double height = InternalChildren[i].DesiredSize.Height;
            double w = _stacked ? width : usable * Shares[i % Shares.Length] / total;
            slots[i] = new Rect(x, y, w, height);
            if (_stacked) y += height + RowGap; else x += w + ColumnGap;
        }
        return slots;
    }

    protected override Size MeasureOverride(Size available)
    {
        double width = double.IsInfinity(available.Width) ? SideBySideWidth : available.Width;
        double scale = TryFindResource("FontSizeBody") is double body ? body / DefaultBodySize : 1;
        _stacked = width < SideBySideWidth * scale;
        double height = 0;
        var slots = Slots(width);
        for (int i = 0; i < slots.Length; i++)
        {
            InternalChildren[i].Measure(new Size(slots[i].Width, double.PositiveInfinity));
            double h = InternalChildren[i].DesiredSize.Height;
            height = _stacked ? height + h + (i > 0 ? RowGap : 0) : Math.Max(height, h);
        }
        return new Size(width, height);
    }

    protected override Size ArrangeOverride(Size final)
    {
        var slots = Slots(final.Width);
        for (int i = 0; i < slots.Length; i++) InternalChildren[i].Arrange(slots[i]);
        InvalidateVisual(); // the lines follow the charts
        return final;
    }
}
