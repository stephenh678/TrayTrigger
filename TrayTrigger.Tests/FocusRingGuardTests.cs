using System.Text.RegularExpressions;
using Xunit;
using static TrayTrigger.Tests.SourceTree;

namespace TrayTrigger.Tests;

/// <summary>
/// One keyboard focus ring for the whole app (App.xaml's KeyboardFocusRing, the accent outline around a focused
/// control). A control that turns it off and draws its own makes the app look stitched together: the split Play button
/// once drew a white ring of its own. Only the controls below may turn it off, each because it shows focus in its own
/// way; a new one needs a reason here, not a quiet {x:Null}.
/// </summary>
public class FocusRingGuardTests
{
    private static readonly Dictionary<string, int> AllowedPerFile = new()
    {
        // ToggleSwitch, ModernCheckBox (their box lights), ThemeSliderStyle (its thumb), TraySearchBox (its border).
        ["App.xaml"] = 4,
        // The flyout's panel takes focus only to keep it inside the flyout; it is never a Tab stop.
        ["Views/FilterFlyout.xaml"] = 1,
    };

    [Fact]
    public void OnlyTheListedControls_TurnOffTheAppsFocusRing()
    {
        var off = new Regex(@"FocusVisualStyle(""\s+Value=""|="")\{x:Null\}");
        var found = new List<string>();
        foreach (string file in Sources("*.xaml"))
        {
            int count = off.Matches(Read(file)).Count;
            int allowed = AllowedPerFile.TryGetValue(file.Replace('\\', '/'), out int n) ? n : 0;
            if (count > allowed) found.Add($"{file}: {count} (allowed {allowed})");
        }
        Assert.True(found.Count == 0,
            "Use the app's KeyboardFocusRing rather than turning focus off and drawing a ring of your own. Found:\n" + string.Join('\n', found));
    }
}
