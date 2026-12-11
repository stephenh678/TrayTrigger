using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace TrayTrigger.Views;

/// <summary>
/// The picture behind a tool showcase: the picked tool's icon as a soft wash and, over it, large on the right, in the
/// games' Showcase banner's box and fades, so a game and an app take the same room. One look in Fullscreen mode and on the Tools page.
/// </summary>
public partial class ToolShowcaseBackdrop : UserControl
{
    // A Steam banner's shape (1920 x 620), as the games' Showcase banner is sized.
    private const double BannerRatio = 0.3229;

    public ToolShowcaseBackdrop() => InitializeComponent();

    /// <summary>The picked tool's icon, decoded large.</summary>
    public ImageSource? Icon
    {
        get => (ImageSource?)GetValue(IconProperty);
        set => SetValue(IconProperty, value);
    }

    public static readonly DependencyProperty IconProperty = DependencyProperty.Register(nameof(Icon), typeof(ImageSource), typeof(ToolShowcaseBackdrop),
        new PropertyMetadata(null, (d, e) =>
        {
            var backdrop = (ToolShowcaseBackdrop)d;
            backdrop.Wash.Source = backdrop.Logo.Source = (ImageSource?)e.NewValue;
        }));

    /// <summary>Behind Fullscreen mode's whole page, as the games' banner is there; otherwise under the Tools page's search row.</summary>
    public bool IsFullScreen
    {
        get => (bool)GetValue(IsFullScreenProperty);
        set => SetValue(IsFullScreenProperty, value);
    }

    public static readonly DependencyProperty IsFullScreenProperty = DependencyProperty.Register(nameof(IsFullScreen), typeof(bool), typeof(ToolShowcaseBackdrop),
        new PropertyMetadata(false, (d, _) => ((ToolShowcaseBackdrop)d).Fit()));

    private void OnSizeChanged(object sender, SizeChangedEventArgs e) => Fit();

    /// <summary>The banner's box for this width, the icon in it, and the games' fades, in pixels.</summary>
    private void Fit()
    {
        double width = ActualWidth, page = ActualHeight;
        if (width <= 0 || page <= 0) return;
        double height = Math.Round(Math.Clamp(width * BannerRatio, 100, 2000));
        Art.Height = height;
        Logo.Height = Math.Round(height * 0.8);
        Logo.Margin = new Thickness(0, 0, Math.Round(width * 0.05), 0);

        // The games' fades' own colours (Colors.xaml).
        var mask = (Color)FindResource("ColorMask");
        var quarter = (Color)FindResource("ColorMaskQuarter");
        var clear = Colors.Transparent;
        if (IsFullScreen)
        {
            // ShowcaseArtFadeFullScreen and ShowcaseArtFadeLeft on the art, and the page's fade down into the strip.
            Art.OpacityMask = Fade(new Point(0, 0), new Point(0, height), (0, mask), (0.6, mask), (1, clear));
            ArtFadeLeft.OpacityMask = Fade(new Point(0, 0), new Point(width, 0), (0, clear), (0.2, quarter), (0.6, mask));
            OpacityMask = Fade(new Point(0, 0), new Point(0, page), (0.45, mask), (0.85, clear));
        }
        else
        {
            // ShowcaseArtFadeWindow: in at the top, out at the bottom, no edge at the sides.
            Art.OpacityMask = Fade(new Point(0, 0), new Point(0, height), (0, clear), (0.11, mask), (0.7, mask), (1, clear));
            ArtFadeLeft.OpacityMask = null;
            OpacityMask = null;
        }
    }

    private static LinearGradientBrush Fade(Point start, Point end, params (double Offset, Color Color)[] stops)
    {
        var brush = new LinearGradientBrush { MappingMode = BrushMappingMode.Absolute, StartPoint = start, EndPoint = end };
        foreach (var (offset, color) in stops) brush.GradientStops.Add(new GradientStop(color, offset));
        brush.Freeze();
        return brush;
    }
}
