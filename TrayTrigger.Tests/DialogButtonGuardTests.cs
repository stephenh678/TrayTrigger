using System.Text.RegularExpressions;
using Xunit;
using static TrayTrigger.Tests.SourceTree;

namespace TrayTrigger.Tests;

/// <summary>
/// A dialog's Cancel is an outline button, as Edit Tool's and the theme editor's are: plain text in some dialogs and an
/// outline in others made the dialogs look stitched together. This keeps Cancel from going back to the ghost style.
/// </summary>
public class DialogButtonGuardTests
{
    [Fact]
    public void EveryCancelButton_IsAnOutlineButton()
    {
        var button = new Regex(@"<Button\b[^>]*>", RegexOptions.Singleline);
        var found = new List<string>();
        foreach (string file in Sources("*.xaml"))
        {
            string xaml = Read(file);
            foreach (Match m in button.Matches(xaml))
            {
                bool cancel = m.Value.Contains("IsCancel=\"True\"") || Regex.IsMatch(m.Value, @"Content=""_?Cancel""") || m.Value.Contains("x:Name=\"CancelBtn\"");
                if (cancel && m.Value.Contains("ModernGhostButton")) found.Add($"{file}: line {xaml[..m.Index].Count(c => c == '\n') + 1}");
            }
        }
        Assert.True(found.Count == 0, "Make Cancel a ModernOutlineButton. Found:\n" + string.Join('\n', found));
    }

    /// <summary>
    /// Every way out of a dialog that isn't its main action (Skip, Not Now, Back, Discard Changes, Remind Me Later) is an
    /// outline button, as Cancel is.
    /// </summary>
    [Fact]
    public void EverySecondaryButton_IsAnOutlineButton()
    {
        var button = new Regex(@"<Button\b[^>]*>", RegexOptions.Singleline);
        var secondary = new Regex(@"\bContent=""(_?Skip|S_kip for Now|Skip for Now|_?Not Now|_?Back|_?Discard Changes|Remind Me Later|_?No)""");
        var found = new List<string>();
        foreach (string file in Sources("*.xaml"))
        {
            string xaml = Read(file);
            foreach (Match m in button.Matches(xaml))
                if (secondary.IsMatch(m.Value) && !m.Value.Contains("ModernOutlineButton"))
                    found.Add($"{file}: line {xaml[..m.Index].Count(c => c == '\n') + 1}");
        }
        Assert.True(found.Count == 0, "Make a dialog's secondary button a ModernOutlineButton. Found:\n" + string.Join('\n', found));
    }

    /// <summary>
    /// Every dialog has one main action in the accent style, even when it's only Close (Help, What's New, a script's
    /// test result). ModernDialog sets its button's style in code, by the kind of question.
    /// </summary>
    [Fact]
    public void EveryDialog_HasAnAccentPrimaryButton()
    {
        var found = Sources("*.xaml")
            .Where(f => f.StartsWith("Views/") && f.EndsWith("Dialog.xaml") && f != "Views/ModernDialog.xaml")
            .Where(f => !Regex.IsMatch(Read(f), @"ModernAccentButton|SplitAccentHalf|""\{StaticResource PlayButton\}"""))
            .ToList();
        Assert.True(found.Count == 0, "Give the dialog's main button the ModernAccentButton style. Found:\n" + string.Join('\n', found));
    }
}
