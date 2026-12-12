using System.Linq;
using TrayTrigger.Services;

namespace TrayTrigger.Tests;

/// <summary>The keys of Fullscreen mode's search keyboard, and moving between them with a controller.</summary>
public class CouchKeyPadTests
{
    private static CouchKeyPad On(string label)
    {
        var pad = new CouchKeyPad();
        pad.MoveTo(CouchKeyPad.Rows.SelectMany(r => r).Single(k => k.Label == label));
        Assert.Equal(label, pad.Current.Label);
        return pad;
    }

    [Fact]
    public void EveryRow_IsAsWideAsTheKeyboard() =>
        Assert.All(CouchKeyPad.Rows, row => Assert.Equal(CouchKeyPad.Columns, row.Sum(k => k.Span)));

    [Fact]
    public void EveryLetterAndDigit_HasAKey()
    {
        var typed = CouchKeyPad.Rows.SelectMany(r => r).Select(k => k.Text).ToList();
        Assert.All("abcdefghijklmnopqrstuvwxyz0123456789 ", c => Assert.Single(typed, c.ToString()));
    }

    [Theory]
    [InlineData("q", PadAction.Left, "p")]
    [InlineData("p", PadAction.Right, "q")]
    [InlineData("Backspace", PadAction.Right, "Space")]
    [InlineData("Space", PadAction.Left, "Backspace")]
    [InlineData("g", PadAction.Up, "t")]
    [InlineData("z", PadAction.Down, "Space")]
    [InlineData("n", PadAction.Down, "Space")]
    [InlineData("m", PadAction.Down, "Backspace")]
    public void ItMoves_ToTheNextKeyThatWay_AndRoundTheRow(string from, PadAction direction, string to)
    {
        var pad = On(from);
        Assert.True(pad.Move(direction));
        Assert.Equal(to, pad.Current.Label);
    }

    [Theory]
    [InlineData("5", PadAction.Up)]
    [InlineData("Space", PadAction.Down)]
    public void ItStops_AtTheTopAndBottom(string at, PadAction direction)
    {
        var pad = On(at);
        Assert.False(pad.Move(direction));
        Assert.Equal(at, pad.Current.Label);
    }

    [Fact]
    public void AcrossTheSpaceBar_TheColumnIsKept()
    {
        var pad = On("v");
        pad.Move(PadAction.Down);
        pad.Move(PadAction.Up);
        Assert.Equal("v", pad.Current.Label);
    }

    [Fact]
    public void TheHints_SayWhatTheButtonsTypeOnIt()
    {
        var hints = CouchHints.For(CouchInput.Controller, PadKind.Xbox, CouchContext.Typing);
        Assert.Equal(["Type", "Backspace", "Space", "Close keyboard"], hints.Select(h => h.Label));
        Assert.Equal(["A", "X", "Y", "B"], hints.Select(h => h.Glyphs[0]));
    }
}
