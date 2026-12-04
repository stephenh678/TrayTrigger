using System.IO;
using System.Text.RegularExpressions;
using Xunit;
using static TrayTrigger.Tests.SourceTree;

namespace TrayTrigger.Tests;

/// <summary>
/// An icon-font glyph in code is a name from Views/Glyphs.cs. The character itself shows as a blank in most editors and
/// diffs, so a glyph typed straight into a string can't be read or reviewed; an escape anywhere else says nothing of what
/// the icon is.
/// </summary>
public class GlyphGuardTests
{
    // The icon font's private-use range, U+E000 to U+F8FF, built from numbers so this file holds no glyph either.
    private static readonly Regex RawGlyph = new("[" + (char)0xE000 + "-" + (char)0xF8FF + "]");
    private static readonly Regex EscapedGlyph = new(Regex.Escape("\\") + "u[Ee][0-9A-Fa-f]{3}");

    [Fact]
    public void Code_HasNoGlyphCharacters()
    {
        var offenders = Offenders(Sources("*.cs"), RawGlyph);
        Assert.True(offenders.Count == 0, "Use a name from Views/Glyphs.cs instead of the character. Found:\n" + string.Join('\n', offenders));
    }

    [Fact]
    public void GlyphEscapes_LiveInGlyphsOnly()
    {
        var offenders = Offenders(Sources("*.cs").Where(f => f != "Views/Glyphs.cs"), EscapedGlyph);
        Assert.True(offenders.Count == 0, "Add the glyph to Views/Glyphs.cs by its Segoe name and use that. Found:\n" + string.Join('\n', offenders));
    }

    [Fact]
    public void Glyphs_AreInTheIconFontsRange()
    {
        var values = typeof(TrayTrigger.Views.Glyphs).GetFields()
            .Where(f => f.IsLiteral)
            .Select(f => (f.Name, Value: (string)f.GetRawConstantValue()!))
            .ToList();

        Assert.NotEmpty(values);
        Assert.All(values, v => Assert.True(v.Value.Length == 1 && v.Value[0] >= (char)0xE000 && v.Value[0] <= (char)0xF8FF, v.Name));
        Assert.Equal(values.Count, values.Select(v => v.Value).Distinct().Count());
    }
}
