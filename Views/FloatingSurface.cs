using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Effects;

namespace TrayTrigger.Views;

/// <summary>
/// A Border that floats: the app's shadow round its edge, its text as sharp as on a page. A DropShadowEffect on the card
/// itself makes WPF draw everything inside it (all its text) without ClearType, so it reads softer than the same words in
/// a window. Here the shadow is a layer of its own under the card, shown only outside the card's edge, and the card's
/// text keeps ClearType, in a popup or see-through window too (its background is solid).
/// Use it for anything that floats over the page: drawers, flyouts, menus, toasts, popups.
/// </summary>
public class FloatingSurface : Border
{
    /// <summary>How far past the edge the shadow may reach: its blur and its offset, with room to spare.</summary>
    private const double Reach = 32;

    private readonly Grid _shadowLayer = new() { IsHitTestVisible = false };
    private readonly Border _shadow = new();

    public FloatingSurface()
    {
        // One of its own, never one shared by every surface: a shadow whose colour follows the theme can't be frozen, and it
        // holds on to whatever uses it, so a shared one kept every window ever opened in memory.
        _shadow.Effect = new DropShadowEffect { BlurRadius = 16, ShadowDepth = 4, Opacity = 0.5 };
        SetResourceReference(ShadowColorProperty, "ColorFloatingShadow");
        // Any solid fill casts the shadow; the fill itself is never seen (the layer shows only outside the card).
        _shadow.SetResourceReference(BackgroundProperty, "BrushSurface");
        _shadowLayer.Children.Add(_shadow);
        AddVisualChild(_shadowLayer);
        RenderOptions.SetClearTypeHint(this, ClearTypeHint.Enabled);
    }

    /// <summary>The theme's shadow colour, passed on to the shadow as the theme changes.</summary>
    private static readonly DependencyProperty ShadowColorProperty = DependencyProperty.Register(
        "ShadowColor", typeof(Color), typeof(FloatingSurface),
        new PropertyMetadata(default(Color), (d, e) => ((DropShadowEffect)((FloatingSurface)d)._shadow.Effect).Color = (Color)e.NewValue));

    protected override int VisualChildrenCount => base.VisualChildrenCount + 1;

    protected override Visual GetVisualChild(int index) => index == 0 ? _shadowLayer : base.GetVisualChild(index - 1);

    protected override Size MeasureOverride(Size constraint)
    {
        _shadowLayer.Measure(new Size(0, 0));
        return base.MeasureOverride(constraint);
    }

    protected override Size ArrangeOverride(Size arrangeSize)
    {
        var size = base.ArrangeOverride(arrangeSize);
        var card = new Rect(size);
        _shadow.CornerRadius = CornerRadius;
        _shadowLayer.Arrange(card);
        // Only outside the card: inside, its own background, border and text are drawn untouched. The card's own shape,
        // each corner its own (a theme can square one: "RadiusCard": [16, 16, 16, 0]), so no corner of the layer is drawn
        // over the card's border. Made again only when the size or corners change (not on every pass, such as each frame
        // of dragging a drawer's edge), and frozen.
        var corners = CornerRadius;
        if (size != _clipSize || corners != _clipCorners || _shadowLayer.Clip == null)
        {
            var outside = new Rect(-Reach, -Reach, size.Width + 2 * Reach, size.Height + 2 * Reach);
            var clip = new CombinedGeometry(GeometryCombineMode.Exclude, new RectangleGeometry(outside), RoundedRect(card, corners));
            clip.Freeze();
            _shadowLayer.Clip = clip;
            (_clipSize, _clipCorners) = (size, corners);
        }
        return size;
    }

    /// <summary>A rectangle with each corner rounded by its own radius, as a Border draws one.</summary>
    internal static Geometry RoundedRect(Rect r, CornerRadius c)
    {
        // A radius is never more than half the side, as a Border keeps it.
        double Fit(double v) => Math.Max(0, Math.Min(v, Math.Min(r.Width, r.Height) / 2));
        double tl = Fit(c.TopLeft), tr = Fit(c.TopRight), br = Fit(c.BottomRight), bl = Fit(c.BottomLeft);
        var shape = new StreamGeometry();
        using (var g = shape.Open())
        {
            g.BeginFigure(new Point(r.Left + tl, r.Top), isFilled: true, isClosed: true);
            g.LineTo(new Point(r.Right - tr, r.Top), true, false);
            if (tr > 0) g.ArcTo(new Point(r.Right, r.Top + tr), new Size(tr, tr), 0, false, SweepDirection.Clockwise, true, false);
            g.LineTo(new Point(r.Right, r.Bottom - br), true, false);
            if (br > 0) g.ArcTo(new Point(r.Right - br, r.Bottom), new Size(br, br), 0, false, SweepDirection.Clockwise, true, false);
            g.LineTo(new Point(r.Left + bl, r.Bottom), true, false);
            if (bl > 0) g.ArcTo(new Point(r.Left, r.Bottom - bl), new Size(bl, bl), 0, false, SweepDirection.Clockwise, true, false);
            g.LineTo(new Point(r.Left, r.Top + tl), true, false);
            if (tl > 0) g.ArcTo(new Point(r.Left + tl, r.Top), new Size(tl, tl), 0, false, SweepDirection.Clockwise, true, false);
        }
        shape.Freeze();
        return shape;
    }

    /// <summary>The size and corners the clip was made for.</summary>
    private Size _clipSize;
    private CornerRadius _clipCorners = new(-1);
}
