using System.Text.RegularExpressions;
using Xunit;
using static TrayTrigger.Tests.SourceTree;

namespace TrayTrigger.Tests;

/// <summary>
/// A dialog footer docks its buttons right in a DockPanel. A DockPanel fills its last child into the room left
/// over, so with Cancel last (and nothing to its left but a link) Cancel stretched across the footer until it
/// touched Learn more. A footer that ends on its Cancel button sets LastChildFill="False".
/// </summary>
public class DialogFooterGuardTests
{
    [Fact]
    public void AFooterEndingOnCancel_DoesNotStretchIt()
    {
        var dock = new Regex(@"<DockPanel\b([^>]*)>((?:(?!<DockPanel\b).)*?)</DockPanel>", RegexOptions.Singleline);
        var cancelLast = new Regex(@"<Button\b[^>]*IsCancel=""True""[^>]*/>\s*$", RegexOptions.Singleline);
        var offenders = new List<string>();
        foreach (var file in Sources("*.xaml"))
        {
            string text = Read(file);
            foreach (Match m in dock.Matches(text))
            {
                if (m.Groups[1].Value.Contains("LastChildFill=\"False\"", StringComparison.Ordinal)) continue;
                if (!cancelLast.IsMatch(m.Groups[2].Value)) continue;
                offenders.Add($"{file}:{text.AsSpan(0, m.Index).Count('\n') + 1}");
            }
        }

        Assert.True(offenders.Count == 0,
            "These footers end on a Cancel button that stretches to fill the footer. Add LastChildFill=\"False\" to the DockPanel:\n"
            + string.Join('\n', offenders));
    }
}
