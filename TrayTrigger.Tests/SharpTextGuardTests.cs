using System;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using Xunit;

namespace TrayTrigger.Tests;

/// <summary>
/// Text in a floating panel is as sharp as on a page. A DropShadowEffect on a panel makes WPF draw all the text inside it
/// without ClearType: Smart Search's Help answers read softer than the same words in the Help window. Panels that float
/// are a FloatingSurface, which casts the shadow outside its edge and leaves its text alone.
/// </summary>
public class SharpTextGuardTests
{
    [Fact]
    public void NoShadowEffect_IsOnAPanelWithText()
    {
        var offenders = Directory.GetFiles(SourceTree.Root, "*.xaml", SearchOption.AllDirectories)
            .Where(f => !f.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}") && !f.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}"))
            .SelectMany(f => Regex.Matches(File.ReadAllText(f), @"<(\w+)\.Effect>\s*<DropShadowEffect|<Setter Property=""Effect"">\s*<Setter\.Value>\s*<DropShadowEffect")
                .Select(m => Path.GetRelativePath(SourceTree.Root, f) + ": " + m.Value.Split('>')[0] + ">"))
            // The Showcase's title over the banner picture: the shadow is what keeps large text readable on any picture.
            .Where(o => !o.StartsWith("Views" + Path.DirectorySeparatorChar + "LibraryView.xaml: <StackPanel.Effect>", StringComparison.Ordinal)
                     && !o.StartsWith("Views" + Path.DirectorySeparatorChar + "ToolShowcaseView.xaml: <StackPanel.Effect>", StringComparison.Ordinal))
            .ToList();
        Assert.True(offenders.Count == 0, "Use views:FloatingSurface for a panel that floats, not an Effect on it. Found:\n" + string.Join('\n', offenders));
    }

    [Fact]
    public void FloatingSurface_CastsTheStandardShadow_InTheThemesColour()
    {
        string surface = File.ReadAllText(Path.Combine(SourceTree.Root, "Views", "FloatingSurface.cs"));
        Assert.Contains("new DropShadowEffect { BlurRadius = 16, ShadowDepth = 4, Opacity = 0.5 }", surface);
        Assert.Contains("\"ColorFloatingShadow\"", surface);
    }
    /// <summary>
    /// The shadow layer is cut out in the card's own shape, each corner its own: a theme can square one corner
    /// ("RadiusCard": [16, 16, 16, 0]), and a layer cut with one radius for all four drew over that corner's border.
    /// </summary>
    [Fact]
    public void ShadowCutOut_FollowsEachCorner()
    {
        var shape = TrayTrigger.Views.FloatingSurface.RoundedRect(new System.Windows.Rect(0, 0, 200, 100), new System.Windows.CornerRadius(16, 16, 16, 0));
        // The square bottom-left corner is inside the card; the rounded top-left one is not.
        Assert.True(shape.FillContains(new System.Windows.Point(1, 99)));
        Assert.False(shape.FillContains(new System.Windows.Point(1, 1)));
        Assert.False(shape.FillContains(new System.Windows.Point(199, 99)));
    }
}
