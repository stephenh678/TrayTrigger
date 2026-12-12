using System.Text.RegularExpressions;
using System.Xml.Linq;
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
        // The cards and the Showcase strip's tiles: their own border turns accent on focus.
        ["Views/LibraryView.xaml"] = 3,
        ["Views/ToolShowcaseView.xaml"] = 1,
        // Its box's border turns accent while it records, which it does as soon as it has focus.
        ["Views/HotkeyRecorderBox.xaml"] = 1,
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

    /// <summary>
    /// Something made focusable that isn't a control (a card's Border), or a control with a look of its own, gets Windows'
    /// dotted rectangle unless it says otherwise: the Fullscreen mode posters once showed it around their accent border.
    /// </summary>
    [Fact]
    public void NothingFocusable_IsLeftWithWindowsDottedRectangle()
    {
        XNamespace ui = "http://schemas.microsoft.com/winfx/2006/xaml/presentation";
        var controls = new Regex("^(Button|ToggleButton|CheckBox|RadioButton|ListBoxItem|TabItem)$");
        var found = new List<string>();
        foreach (string file in Sources("*.xaml"))
        {
            var doc = XDocument.Parse(Read(file), LoadOptions.SetLineInfo);
            foreach (var e in doc.Descendants())
            {
                int line = ((System.Xml.IXmlLineInfo)e).LineNumber;
                if (e.Name == ui + "Style")
                {
                    bool Sets(string property, string? value = null) => e.Elements(ui + "Setter")
                        .Any(s => (string?)s.Attribute("Property") == property && (value == null || (string?)s.Attribute("Value") == value));
                    bool ownLook = controls.IsMatch((string?)e.Attribute("TargetType") ?? "") && Sets("Template") && e.Attribute("BasedOn") == null && !Sets("Focusable", "False");
                    if ((ownLook || Sets("Focusable", "True")) && !Sets("FocusVisualStyle")) found.Add($"{file}:{line} (style)");
                }
                // A TextBox shows its caret, and a Popup's content is what takes focus.
                else if ((string?)e.Attribute("Focusable") == "True" && e.Attribute("FocusVisualStyle") == null && e.Name.LocalName is not ("TextBox" or "Popup"))
                    found.Add($"{file}:{line} ({e.Name.LocalName})");
            }
        }
        Assert.True(found.Count == 0,
            "Give it FocusVisualStyle: the app's KeyboardFocusRing (ListRowFocusRing for a row), or {x:Null} when it shows focus itself. Found:\n" + string.Join('\n', found));
    }
}
