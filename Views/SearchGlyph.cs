using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Shapes;

namespace TrayTrigger.Views;

/// <summary>
/// The Search magnifier (Segoe MDL2 E721), with a lightning bolt in its lens while Smart Search is on. The magnifier
/// takes the font size and colour it is given; the bolt is always the accent blue, as the bolt beside Smart Search's
/// title (<see cref="Bolt"/>). Used by the sidebar's Search and Fullscreen mode's Smart Search button, so both look the same.
/// </summary>
public sealed class SearchGlyph : Grid
{
    // Measured on Segoe MDL2 Assets in WPF (2026-12-14): the lens's centre sits 0.155 em right of and 0.158 em above
    // the glyph's centre, and its outer radius is 0.34 em. The bolt is 1.24 radii tall, as in the agreed mockup.
    private const double LensX = 0.155, LensY = -0.158, LensRadius = 0.34, BoltHeight = 1.24 * LensRadius, BoltWidth = 0.55 * BoltHeight;

    /// <summary>The bolt's shape, in a 1.1 by 2 box: top right to bottom left. Smart Search's title draws the same one.</summary>
    public static readonly Geometry Bolt = Frozen(Geometry.Parse("M 0.8,0 L 0,1.12 L 0.53,1.12 L 0.3,2 L 1.1,0.88 L 0.57,0.88 Z"));

    private static Geometry Frozen(Geometry geometry) { geometry.Freeze(); return geometry; }

    private readonly Path _bolt;
    private readonly TranslateTransform _shift = new();

    public static readonly DependencyProperty ShowBoltProperty = DependencyProperty.Register(
        nameof(ShowBolt), typeof(bool), typeof(SearchGlyph),
        new PropertyMetadata(false, (d, _) => ((SearchGlyph)d).Place()));

    /// <summary>The bolt shows: Smart Search is on.</summary>
    public bool ShowBolt
    {
        get => (bool)GetValue(ShowBoltProperty);
        set => SetValue(ShowBoltProperty, value);
    }

    public SearchGlyph()
    {
        var glyph = new TextBlock { Text = Glyphs.Search, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        glyph.SetResourceReference(TextBlock.FontFamilyProperty, "IconFont");
        Children.Add(glyph);

        _bolt = new Path
        {
            Data = Bolt,
            Stretch = Stretch.Fill,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            IsHitTestVisible = false,
            RenderTransform = _shift,
        };
        // Blue whatever the button's colour: Smart Search is on, as the bolt by its title says.
        _bolt.SetResourceReference(Shape.FillProperty, "BrushAccentText");
        Children.Add(_bolt);
        Place();
    }

    protected override void OnPropertyChanged(DependencyPropertyChangedEventArgs e)
    {
        base.OnPropertyChanged(e);
        if (e.Property == TextElement.FontSizeProperty) Place();
    }

    /// <summary>Sizes the bolt to the glyph and puts it in the middle of the lens.</summary>
    private void Place()
    {
        double em = TextElement.GetFontSize(this);
        _bolt.Visibility = ShowBolt ? Visibility.Visible : Visibility.Collapsed;
        _bolt.Width = BoltWidth * em;
        _bolt.Height = BoltHeight * em;
        _shift.X = LensX * em;
        _shift.Y = LensY * em;
    }
}
