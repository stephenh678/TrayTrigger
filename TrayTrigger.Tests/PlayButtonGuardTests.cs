using System.Text.RegularExpressions;
using Xunit;
using static TrayTrigger.Tests.SourceTree;

namespace TrayTrigger.Tests;

/// <summary>
/// One Play button across the app (App.xaml's PlayButton: the accent button with the play glyph and its word), as game
/// launchers have it. Every button that starts a game or a tool uses it, "Play" for games and "Launch" for tools; Game
/// Details' larger split Play is the same button in two halves (SplitAccentHalf). A round play icon of its own, or any
/// other look, is what this keeps out.
/// </summary>
public class PlayButtonGuardTests
{
    [Fact]
    public void EveryButtonThatStartsAGameOrTool_IsThePlayButton()
    {
        var button = new Regex(@"<Button\b(?:(?!</Button>|/>).)*?Command=""\{Binding (LaunchCommand|LaunchGameCommand)\}""(?:(?!</Button>).)*?(?:/>|</Button>)",
            RegexOptions.Singleline);
        var found = new List<string>();
        foreach (string file in Sources("*.xaml"))
        {
            string xaml = Read(file);
            foreach (Match m in button.Matches(xaml))
            {
                bool standard = m.Value.Contains("{StaticResource PlayButton}") || m.Value.Contains("{StaticResource SplitAccentHalf}");
                if (!standard) found.Add($"{file}: line {xaml[..m.Index].Count(c => c == '\n') + 1}");
            }
        }
        Assert.True(found.Count == 0, "Start a game or tool with the PlayButton style. Found:\n" + string.Join('\n', found));
    }

    [Fact]
    public void TheRoundPlayButton_IsGone()
    {
        foreach (string file in Sources("*.xaml"))
            Assert.DoesNotContain("CirclePlayButton", Read(file));
    }
}
