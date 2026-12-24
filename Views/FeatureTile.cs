using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Media;

namespace TrayTrigger.Views;

/// <summary>What a feature tile's pill says, by its colour: something to press, something to count on, or a plain fact.</summary>
public enum FeaturePillKind { Fact, Shortcut, Assurance }

/// <summary>
/// About > Key Features' tile: a feature's name, a line on what it does for you, and how it stands on this PC. It is to
/// read, not to press: links from here led all over the app with no way back. Pointing at it says more, and where the
/// feature is. Its look is AboutView's style; the page search reads the tooltip too, so "itch.io" still finds One Library.
/// </summary>
public sealed class FeatureTile : Control
{
    private static DependencyProperty Text(string name) => DependencyProperty.Register(name, typeof(string), typeof(FeatureTile),
        new PropertyMetadata(string.Empty, (d, _) => ((FeatureTile)d).Describe()));

    public static readonly DependencyProperty TitleProperty = Text(nameof(Title));
    public static readonly DependencyProperty DescriptionProperty = Text(nameof(Description));
    public static readonly DependencyProperty StatusProperty = Text(nameof(Status));
    public static readonly DependencyProperty PillProperty = Text(nameof(Pill));
    public static readonly DependencyProperty MoreProperty = Text(nameof(More));
    public static readonly DependencyProperty WhereProperty = Text(nameof(Where));
    public static readonly DependencyProperty GlyphProperty = Text(nameof(Glyph));
    public static readonly DependencyProperty PillKindProperty = DependencyProperty.Register(
        nameof(PillKind), typeof(FeaturePillKind), typeof(FeatureTile), new PropertyMetadata(FeaturePillKind.Fact));
    public static readonly DependencyProperty IconDataProperty = DependencyProperty.Register(
        nameof(IconData), typeof(Geometry), typeof(FeatureTile), new PropertyMetadata(null));

    public string Title { get => (string)GetValue(TitleProperty); set => SetValue(TitleProperty, value); }
    public string Description { get => (string)GetValue(DescriptionProperty); set => SetValue(DescriptionProperty, value); }
    /// <summary>How the feature stands on this PC ("4 games have notes"); empty shows no line.</summary>
    public string Status { get => (string)GetValue(StatusProperty); set => SetValue(StatusProperty, value); }
    public string Pill { get => (string)GetValue(PillProperty); set => SetValue(PillProperty, value); }
    public FeaturePillKind PillKind { get => (FeaturePillKind)GetValue(PillKindProperty); set => SetValue(PillKindProperty, value); }
    public string Glyph { get => (string)GetValue(GlyphProperty); set => SetValue(GlyphProperty, value); }
    /// <summary>A drawn icon in place of the glyph (Smart Search's bolt).</summary>
    public Geometry? IconData { get => (Geometry?)GetValue(IconDataProperty); set => SetValue(IconDataProperty, value); }

    /// <summary>The longer description, in the tooltip.</summary>
    public string More { get => (string)GetValue(MoreProperty); set => SetValue(MoreProperty, value); }
    /// <summary>Where the feature is in TrayTrigger, the tooltip's last line.</summary>
    public string Where { get => (string)GetValue(WhereProperty); set => SetValue(WhereProperty, value); }

    public FeatureTile() => Focusable = false;

    protected override AutomationPeer OnCreateAutomationPeer() => new FrameworkElementAutomationPeer(this);

    /// <summary>A screen reader says the name, then the line and the status.</summary>
    private void Describe()
    {
        AutomationProperties.SetName(this, Title);
        AutomationProperties.SetHelpText(this, string.IsNullOrEmpty(Status) ? Description : $"{Description} {Status}.");
        ToolTip = More.Length == 0 ? null : Where.Length == 0 ? More : $"{More}\n\nWhere: {Where}";
    }
}
