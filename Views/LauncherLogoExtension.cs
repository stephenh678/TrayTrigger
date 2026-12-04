using System;
using System.Windows.Markup;
using System.Windows.Media.Imaging;
using TrayTrigger.Services;

namespace TrayTrigger.Views;

/// <summary>
/// A launcher's logo in XAML, from the same place the Library's badges and the tray menu take it
/// (<see cref="LauncherLogos.PackUriFor(LauncherBadge)"/>): <c>Source="{views:LauncherLogo Steam}"</c>.
/// A renamed logo file is then changed in one place.
/// </summary>
[MarkupExtensionReturnType(typeof(BitmapImage))]
public sealed class LauncherLogoExtension : MarkupExtension
{
    public LauncherLogoExtension() { }

    public LauncherLogoExtension(LauncherBadge badge) => Badge = badge;

    [ConstructorArgument("badge")]
    public LauncherBadge Badge { get; set; }

    public override object ProvideValue(IServiceProvider serviceProvider)
    {
        var image = new BitmapImage(new Uri(LauncherLogos.PackUriFor(Badge)));
        image.Freeze();
        return image;
    }
}
