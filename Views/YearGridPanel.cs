using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;

namespace TrayTrigger.Views;

/// <summary>
/// Play Stats' Year view: square cells, a column per week and a row per weekday, as large as the width allows up to
/// <see cref="MaxCell"/>. Column -1 holds the weekday names; row 0 the months, row 8 their hours, both free to run past
/// their column to the right.
/// </summary>
public sealed class YearGridPanel : Panel
{
    /// <summary>A year starting on a week's last day has 54 of them (a leap year); one size for every year.</summary>
    public const int Weeks = 54;
    public const double MaxCell = 24;
    private const double Gap = 2;

    public static readonly DependencyProperty ColumnProperty = DependencyProperty.RegisterAttached(
        "Column", typeof(int), typeof(YearGridPanel), new FrameworkPropertyMetadata(0, FrameworkPropertyMetadataOptions.AffectsParentArrange));
    public static int GetColumn(DependencyObject d) => (int)d.GetValue(ColumnProperty);
    public static void SetColumn(DependencyObject d, int value) => d.SetValue(ColumnProperty, value);

    public static readonly DependencyProperty RowProperty = DependencyProperty.RegisterAttached(
        "Row", typeof(int), typeof(YearGridPanel), new FrameworkPropertyMetadata(0, FrameworkPropertyMetadataOptions.AffectsParentArrange));
    public static int GetRow(DependencyObject d) => (int)d.GetValue(RowProperty);
    public static void SetRow(DependencyObject d, int value) => d.SetValue(RowProperty, value);

    private double _names, _head, _foot, _cell;

    private static bool IsDay(UIElement e) => GetColumn(e) >= 0 && GetRow(e) is > 0 and < 8;

    protected override Size MeasureOverride(Size available)
    {
        _names = _head = _foot = 0;
        var labels = InternalChildren.Cast<UIElement>().Where(e => !IsDay(e)).ToList();
        foreach (var label in labels)
        {
            label.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            if (GetColumn(label) < 0) _names = Math.Max(_names, label.DesiredSize.Width + 8);
            else if (GetRow(label) == 0) _head = Math.Max(_head, label.DesiredSize.Height + 4);
            else _foot = Math.Max(_foot, label.DesiredSize.Height + 4);
        }
        double width = double.IsInfinity(available.Width) ? _names + Weeks * MaxCell : available.Width;
        _cell = Math.Clamp((width - _names) / Weeks, 1, MaxCell);
        var square = new Size(Math.Max(0, _cell - Gap), Math.Max(0, _cell - Gap));
        foreach (UIElement e in InternalChildren) if (IsDay(e)) e.Measure(square);
        return new Size(Math.Min(width, _names + Weeks * _cell), _head + 7 * _cell + _foot);
    }

    protected override Size ArrangeOverride(Size final)
    {
        double side = Math.Max(0, _cell - Gap);
        foreach (UIElement e in InternalChildren)
        {
            int column = GetColumn(e), row = GetRow(e);
            double x = column < 0 ? 0 : _names + column * _cell;
            double y = row == 0 ? 0 : _head + (row - 1) * _cell;
            var size = e.DesiredSize;
            if (IsDay(e)) e.Arrange(new Rect(x, y, side, side));
            else if (column < 0) e.Arrange(new Rect(0, y + (side - size.Height) / 2, size.Width, size.Height));
            else e.Arrange(new Rect(x, row == 0 ? 0 : y + 4, size.Width, size.Height));
        }
        return final;
    }
}
