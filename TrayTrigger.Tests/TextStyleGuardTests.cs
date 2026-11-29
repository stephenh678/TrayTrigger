using System.Text.RegularExpressions;
using Xunit;
using static TrayTrigger.Tests.SourceTree;

namespace TrayTrigger.Tests;

/// <summary>
/// Grey body text takes DescriptionText or HintText (App.xaml) instead of spelling out its size, grey and wrapping.
/// Spelled out by hand, the same kind of text drifted between the two greys: Settings had two empty lists a few rows
/// apart, one in each.
/// </summary>
public class TextStyleGuardTests
{
    [Fact]
    public void GreyBodyText_TakesANamedStyle()
    {
        var textBlock = new Regex(@"<TextBlock\b([^>]*)>", RegexOptions.Singleline);
        var offenders = new List<string>();
        foreach (var file in Sources("*.xaml"))
        {
            string text = Read(file);
            foreach (Match m in textBlock.Matches(text))
            {
                string a = m.Groups[1].Value;
                if (a.Contains("Style=", StringComparison.Ordinal)) continue;
                if (a.Contains("FontSize=\"{DynamicResource FontSizeBody}\"", StringComparison.Ordinal)
                    && a.Contains("TextWrapping=\"Wrap\"", StringComparison.Ordinal)
                    && Regex.IsMatch(a, @"Foreground=""\{DynamicResource BrushText(Muted|Secondary)\}"""))
                {
                    // One with a <TextBlock.Style> of its own (triggers) can't take a Style attribute as well.
                    int close = text.IndexOf("</TextBlock>", m.Index + m.Length, StringComparison.Ordinal);
                    if (!a.EndsWith('/') && close > 0 && text.AsSpan(m.Index, close - m.Index).Contains("<TextBlock.Style>", StringComparison.Ordinal)) continue;
                    offenders.Add($"{file}:{text.AsSpan(0, m.Index).Count('\n') + 1}");
                }
            }
        }

        Assert.True(offenders.Count == 0,
            "Use Style=\"{StaticResource DescriptionText}\" (descriptions, empty lists) or HintText (hints, captions). Found:\n"
            + string.Join('\n', offenders));
    }
}
