using System;
using System.Globalization;
using System.Linq;
using System.Windows.Data;

namespace TrayTrigger.Converters;

/// <summary>
/// True when any of the bound values is a boolean true. WPF's MultiDataTrigger can only AND its
/// conditions, so a trigger that has to fire on "hovered OR focused OR its menu is open" binds
/// one MultiBinding through this and matches a single True - which also lets the trigger animate
/// on the way in and back out on the way out, as one state rather than several overlapping ones.
/// </summary>
public sealed class AnyTrueConverter : IMultiValueConverter
{
    public object Convert(object[] values, Type targetType, object? parameter, CultureInfo culture)
        => values.Any(v => v is bool b && b);

    public object[] ConvertBack(object value, Type[] targetTypes, object? parameter, CultureInfo culture)
        => throw new NotSupportedException();
}

/// <summary>
/// A card in use: pointed at (values[0], IsMouseOver) while the pointer is what was used last (values[1],
/// CouchBarViewModel.ShowsPointerLook), or any of the rest (focus, its menu open). So a card under a resting pointer
/// doesn't look pointed at while the controller moves on in Fullscreen mode.
/// </summary>
public sealed class PointedAtConverter : IMultiValueConverter
{
    public object Convert(object[] values, Type targetType, object? parameter, CultureInfo culture)
        => (values.Length > 1 && values[0] is true && values[1] is true) || values.Skip(2).Any(v => v is true);

    public object[] ConvertBack(object value, Type[] targetTypes, object? parameter, CultureInfo culture)
        => throw new NotSupportedException();
}

/// <summary>
/// The next-to-last value when every value before the last two is a boolean true, otherwise the last
/// one: values[1] or values[2] for a single flag. Used to switch a value between an animated source
/// and an instant one as Windows' Animation effects go on and off (see Views/Motion.cs): switching
/// which value is read takes effect at once, where starting or removing storyboards from a template's
/// triggers would leave one holding its last value.
/// </summary>
public sealed class PickByFlagConverter : IMultiValueConverter
{
    public object Convert(object[] values, Type targetType, object? parameter, CultureInfo culture)
    {
        if (values.Length < 3) return System.Windows.DependencyProperty.UnsetValue;
        for (int i = 0; i < values.Length - 2; i++)
            if (values[i] is not true) return values[^1];
        return values[^2];
    }

    public object[] ConvertBack(object value, Type[] targetTypes, object? parameter, CultureInfo culture)
        => throw new NotSupportedException();
}
