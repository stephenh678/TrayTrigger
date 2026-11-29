using System.Text.RegularExpressions;
using Xunit;
using static TrayTrigger.Tests.SourceTree;

namespace TrayTrigger.Tests;

/// <summary>
/// The two spacings Resources/Spacing.xaml keeps as numbers: 8 between two Modern buttons side by side (they were 6, 8
/// or 10 depending on the page, and dialog footers split between 8 and 10), and 24 to indent what sits under a checkbox,
/// which lines it up with the checkbox's label (Edit Game and Edit Tool had 22, 2 px left of it).
/// </summary>
public class LayoutSpacingGuardTests
{
    private static readonly Regex Margin = new(@"\bMargin=""(-?\d+),(-?\d+),(-?\d+),(-?\d+)""");
    private static readonly Regex Modern = new(@"Style=""\{StaticResource Modern\w+Button\}""");

    [Fact]
    public void ButtonsSideBySide_AreEightApart()
    {
        var offenders = new List<string>();
        foreach (var file in Sources("*.xaml"))
        {
            string text = Read(file);
            var buttons = Buttons(text);
            for (int i = 0; i + 1 < buttons.Count; i++)
            {
                var (start, end, attributes) = buttons[i];
                var next = buttons[i + 1];
                if (!Modern.IsMatch(attributes) || !Modern.IsMatch(next.Attributes)) continue;
                if (!IsOnlyWhitespaceOrComments(text[end..next.Start])) continue;
                // Kept apart on purpose: a link drawn as a button, Game Details' row beside Play (spaced like Play), and a
                // small icon button that belongs to the one before it (Use Automatic and its Find again, Undo and its X).
                if (IsLink(attributes) || IsLink(next.Attributes) || attributes.Contains("ButtonPaddingHero", StringComparison.Ordinal)) continue;
                if (IsIconOnly(text, next)) continue;
                var m = Margin.Match(attributes);
                if (m.Success && m.Groups[1].Value == "0" && m.Groups[3].Value is not ("0" or "8"))
                    offenders.Add($"{file}:{Line(text, start)}  {m.Value}");
            }
        }

        Assert.True(offenders.Count == 0, "Put 8 between two buttons side by side. Found:\n" + string.Join('\n', offenders));
    }

    [Fact]
    public void WhatSitsUnderACheckbox_LinesUpWithItsLabel()
    {
        var checkbox = new Regex(@"<CheckBox\b[^>]*?Style=""\{StaticResource ModernCheckBox\}""[^>]*?/>", RegexOptions.Singleline);
        var offenders = new List<string>();
        foreach (var file in Sources("*.xaml"))
        {
            string text = Read(file);
            foreach (Match cb in checkbox.Matches(text))
            {
                // The element right after the checkbox: its hint, or the panel of options it turns on.
                var next = Regex.Match(text[(cb.Index + cb.Length)..], @"^\s*(?:<!--.*?-->\s*)*<[\w:]+\b([^>]*)>", RegexOptions.Singleline);
                if (!next.Success) continue;
                var m = Margin.Match(next.Groups[1].Value);
                if (m.Success && m.Groups[1].Value is "20" or "22" or "26")
                    offenders.Add($"{file}:{Line(text, cb.Index + cb.Length + next.Index)}  {m.Value}");
            }
        }

        Assert.True(offenders.Count == 0, "Indent what sits under a checkbox by 24, to line up with its label. Found:\n" + string.Join('\n', offenders));
    }

    /// <summary>Each Button element: where it starts and ends, and its attributes. Nested ones (in a button's content) are skipped.</summary>
    private static List<(int Start, int End, string Attributes)> Buttons(string text)
    {
        var open = new Regex(@"<Button(?=[\s/>])([^>]*?)(/?)>", RegexOptions.Singleline);
        var tag = new Regex(@"<Button(?=[\s/>])[^>]*?(/?)>|</Button>", RegexOptions.Singleline);
        var result = new List<(int, int, string)>();
        int from = 0;
        while (open.Match(text, from) is { Success: true } m)
        {
            int end = m.Index + m.Length;
            if (m.Groups[2].Value != "/")
            {
                int depth = 1;
                while (depth > 0 && tag.Match(text, end) is { Success: true } t)
                {
                    depth += t.Value == "</Button>" ? -1 : t.Groups[1].Value == "/" ? 0 : 1;
                    end = t.Index + t.Length;
                }
            }
            result.Add((m.Index, end, m.Groups[1].Value));
            from = end;
        }
        return result;
    }

    private static bool IsLink(string attributes) => attributes.Contains("Padding=\"0\"", StringComparison.Ordinal);

    private static bool IsIconOnly(string text, (int Start, int End, string Attributes) button) =>
        button.Attributes.Contains("ModernGhostButton", StringComparison.Ordinal)
        && (!button.Attributes.Contains("Content=", StringComparison.Ordinal) || button.Attributes.Contains("Content=\"&#x", StringComparison.Ordinal))
        && text[button.Start..button.End].Contains("IconFont", StringComparison.Ordinal);

    private static bool IsOnlyWhitespaceOrComments(string between) =>
        Regex.IsMatch(between, @"^\s*(?:<!--.*?-->\s*)*$", RegexOptions.Singleline);

    private static int Line(string text, int index) => text.AsSpan(0, index).Count('\n') + 1;
}
