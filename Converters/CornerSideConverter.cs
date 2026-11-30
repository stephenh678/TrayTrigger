using System;
using System.Globalization;
using System.Windows;
using System.Windows.Data;

namespace TrayTrigger.Converters;

/// <summary>
/// One side of a corner radius, for the halves of a split button: "Left" keeps the top-left and bottom-left corners,
/// "Right" the top-right and bottom-right, and the inner corners are square. Takes the theme's own radius (themes can
/// set it, unevenly too), so the two halves together have the corners a whole button would.
/// </summary>
public sealed class CornerSideConverter : IValueConverter
{
    public static CornerRadius Side(CornerRadius radius, string? side) => side switch
    {
        "Left" => new CornerRadius(radius.TopLeft, 0, 0, radius.BottomLeft),
        "Right" => new CornerRadius(0, radius.TopRight, radius.BottomRight, 0),
        _ => radius,
    };

    public object Convert(object value, Type targetType, object parameter, CultureInfo culture) =>
        Side(value is CornerRadius radius ? radius : Services.AppShapes.Radius("RadiusSmall"), parameter as string);

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) => Binding.DoNothing;
}
