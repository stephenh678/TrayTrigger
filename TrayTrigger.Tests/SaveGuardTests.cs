using System.Text.RegularExpressions;
using Xunit;
using static TrayTrigger.Tests.SourceTree;

namespace TrayTrigger.Tests;

/// <summary>
/// Game Details' Settings tab: every change to the game waits for Save, so Save and Discard Changes appear and the
/// leave prompt asks. A control waits for Save when what it binds to is in the editor's EditState, the one list
/// HasUnsavedChanges compares. The few controls that act at once say so on the control itself.
/// </summary>
public class SaveGuardTests
{
    private static readonly Regex InputControl = new(@"<(CheckBox|TextBox|ComboBox|RadioButton|ToggleButton|Slider)\b[^>]*?>", RegexOptions.Singleline);
    private static readonly Regex TwoWayBinding = new(@"\b(IsChecked|Text|SelectedItem|SelectedValue|SelectedIndex|Value)=""\{Binding ([\w.]+)");

    /// <summary>A control bound here changes something for every game, at once; its label has to say so.</summary>
    private static readonly HashSet<string> ActsAtOnce = ["ScriptsEnabled"];

    /// <summary>Options for an action (what Change Match fills in), not settings of the game: nothing to save.</summary>
    private static readonly HashSet<string> OptionsForAnAction = ["UpdateTitleFromMatch", "UpdateGenreFromMatch", "UpdatePosterFromMatch"];

    /// <summary>A control whose binding reaches EditState under another name.</summary>
    private static readonly Dictionary<string, string> SavedAs = new()
    {
        ["SelectedResolution"] = "SelectedDisplayMode",
        ["SelectedRate"] = "SelectedDisplayMode",
        ["Dlss.OverrideEnabled"] = "Dlss.PendingState",
        ["Dlss.SelectedPreset"] = "Dlss.PendingState",
    };

    private static string EditState()
    {
        string code = Read("ViewModels/GameEditViewModel.cs");
        int start = code.IndexOf("private string EditState()", StringComparison.Ordinal);
        Assert.True(start >= 0, "GameEditViewModel.EditState() not found.");
        return code[start..code.IndexOf("});", start, StringComparison.Ordinal)];
    }

    private static IEnumerable<(string Tag, string Path)> Controls()
    {
        string xaml = Read("Views/GameEditPanel.xaml");
        foreach (Match control in InputControl.Matches(xaml))
            foreach (Match binding in TwoWayBinding.Matches(control.Value))
                yield return (control.Value, binding.Groups[2].Value);
    }

    [Fact]
    public void EverySettingOnTheTab_WaitsForSave()
    {
        string state = EditState();
        var offenders = Controls()
            .Where(c => !ActsAtOnce.Contains(c.Path) && !OptionsForAnAction.Contains(c.Path))
            .Where(c => !Regex.IsMatch(state, @"(?<![\w.])" + Regex.Escape(SavedAs.GetValueOrDefault(c.Path, c.Path)) + @"\b"))
            .Select(c => c.Path)
            .Distinct()
            .ToList();
        Assert.True(offenders.Count == 0,
            "Add these to GameEditViewModel.EditState() so changing them shows Save, or, if one really acts at once, add it to " +
            "ActsAtOnce and say so on the control:\n" + string.Join('\n', offenders));
    }

    [Fact]
    public void AControlThatActsAtOnce_SaysSo()
    {
        var unlabelled = Controls()
            .Where(c => ActsAtOnce.Contains(c.Path) && !c.Tag.Contains("at once", StringComparison.Ordinal))
            .Select(c => c.Path)
            .ToList();
        Assert.True(unlabelled.Count == 0, "Say \"at once\" in the label of: " + string.Join(", ", unlabelled));
    }

    [Fact]
    public void TheGuardSeesTheTabsControls()
    {
        Assert.True(Controls().Count() >= 30, "The guard's pattern no longer finds the Settings tab's controls.");
    }
}
