using System.Text.RegularExpressions;
using Xunit;
using static TrayTrigger.Tests.SourceTree;

namespace TrayTrigger.Tests;

/// <summary>
/// Keeps button sizes few. A Modern button (Accent, Outline, Ghost, Danger) keeps its style's own padding, or takes a
/// named size from Resources/Spacing.xaml: ButtonPaddingDialog, ButtonPaddingHero, ButtonPaddingCompact. Padding="0"
/// stays for a button drawn as a link. Before this, outline buttons came in nine paddings, one per page.
/// </summary>
public class ButtonSizeGuardTests
{
    [Fact]
    public void ModernButtons_TakeTheirSizeByName()
    {
        var button = new Regex(@"<Button\b([^>]*)>", RegexOptions.Singleline);
        var offenders = new List<string>();
        foreach (var file in Sources("*.xaml"))
        {
            string text = Read(file);
            foreach (Match m in button.Matches(text))
            {
                string a = m.Groups[1].Value;
                if (!Regex.IsMatch(a, @"Style=""\{StaticResource Modern\w+Button\}""")) continue;
                var padding = Regex.Match(a, @"\bPadding=""([^""]*)""");
                if (!padding.Success) continue;
                string value = padding.Groups[1].Value;
                if (value == "0" || value.StartsWith("{StaticResource ButtonPadding", StringComparison.Ordinal)) continue;
                offenders.Add($"{file}:{text.AsSpan(0, m.Index).Count('\n') + 1}  Padding=\"{value}\"");
            }
        }

        Assert.True(offenders.Count == 0,
            "Leave a Modern button's padding to its style, or use ButtonPaddingDialog, ButtonPaddingHero or ButtonPaddingCompact. Found:\n"
            + string.Join('\n', offenders));
    }
}
