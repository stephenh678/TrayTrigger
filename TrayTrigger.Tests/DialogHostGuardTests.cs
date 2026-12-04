using System.Text.RegularExpressions;
using Xunit;
using static TrayTrigger.Tests.SourceTree;

namespace TrayTrigger.Tests;

/// <summary>
/// View models open every dialog through DialogHost.Current (an IDialogHost), never ModernDialog or a dialog window
/// itself, so dialogs open one way and a test can answer them. Views and App keep opening them: they are the UI.
/// Windows' own file and folder pickers (Open/Save File, Open Folder) are not TrayTrigger's dialogs and stay where they are.
/// </summary>
public class DialogHostGuardTests
{
    private static IEnumerable<string> ViewModels() => Sources("*.cs").Where(f => f.StartsWith("ViewModels/"));

    [Fact]
    public void ViewModels_AskThroughTheDialogHost()
    {
        var offenders = Offenders(ViewModels(), new Regex(@"\bModernDialog\.\w+\("));
        Assert.True(offenders.Count == 0, "Use DialogHost.Current instead of ModernDialog. Found:\n" + string.Join('\n', offenders));
    }

    [Fact]
    public void ViewModels_BuildNoDialogWindows()
    {
        // A dialog window built with new, or made by one of a dialog's own factories (QuickInputDialog.ChangeCategory).
        var offenders = Offenders(ViewModels(), new Regex(@"\bnew (Views\.)?(?!Open|Save)\w+Dialog\(|\b(Views\.)?[A-Z]\w*Dialog\.\w+\("));
        Assert.True(offenders.Count == 0, "Open it through an IDialogHost method in ViewModels/DialogHost.cs. Found:\n" + string.Join('\n', offenders));
    }

    [Fact]
    public void ViewModels_HaveNoQuestionHooks()
    {
        // A settable Func a view or test fills in to answer a question (ConfirmRemove, PromptForName) is a second way to
        // open a dialog. Ask DialogHost.Current; a test answers with a FakeDialogHost. ConfirmLeave stays: Game Details'
        // window asks it when it is closed with unsaved changes, as Edit Theme and Edit Tool ask theirs.
        var offenders = Offenders(ViewModels(), new Regex(@"public (Func|Action)(<.*>)?\?? (?!ConfirmLeave\b)(Confirm|Prompt|Ask|Pick)\w*"));
        Assert.True(offenders.Count == 0, "Ask through DialogHost.Current instead of a hook. Found:\n" + string.Join('\n', offenders));
    }

    [Fact]
    public void TheAppsHost_IsModernDialog() =>
        // Tests swap in a FakeDialogHost (FakeDialogHost.cs), so the app's default is read from the source.
        Assert.Contains("Default { get; set; } = new ModernDialogHost();", Read("ViewModels/DialogHost.cs"));
}
