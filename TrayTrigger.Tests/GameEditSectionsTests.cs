using System.IO;
using TrayTrigger.Models;
using TrayTrigger.Services;
using TrayTrigger.ViewModels;

namespace TrayTrigger.Tests;

/// <summary>
/// Edit Game's tabs (one per card): which cards each tab shows, Ctrl+Tab order, the Scripts
/// tab following the scripts card, the Advanced launch options default, and where a value Save
/// refuses is brought into view.
/// </summary>
public class GameEditSectionsTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "TrayTriggerTests", Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        try { Directory.Delete(_root, recursive: true); } catch { }
    }

    private GameEditViewModel Create(GameEntry? game = null, bool scriptsEnabled = true) =>
        new(game ?? new GameEntry { Name = "Hades", Category = "Action" }, new[] { "Action" },
            new IconExtractorService(new StorageService(Path.Combine(_root, "roaming"), Path.Combine(_root, "local"))),
            scriptsEnabled: scriptsEnabled);

    [Fact]
    public void OpensOnIdentity_WithOnlyItsCardShowing_AndHasNoAllTab() => StaThread.Run(() =>
    {
        var vm = Create();
        Assert.Equal(GameEditSection.Identity, vm.SelectedSection);
        Assert.Equal(GameEditSection.Identity, vm.AvailableSections[0]);
        Assert.DoesNotContain("All", Enum.GetNames<GameEditSection>());
        Assert.True(vm.ShowIdentityCard);
        Assert.False(vm.ShowArtworkCard || vm.ShowLaunchCard || vm.ShowPerformanceCard || vm.ShowDisplayCard || vm.ShowScriptsCardOnTab);
    });

    [Fact]
    public void SaveAndDiscard_AreOnlyOffered_WhileThereAreUnsavedChanges() => StaThread.Run(() =>
    {
        var vm = Create();
        Assert.False(vm.SaveCommand.CanExecute(null));
        Assert.False(vm.CancelCommand.CanExecute(null));

        vm.Name = "Hades II";
        Assert.True(vm.SaveCommand.CanExecute(null));
        Assert.True(vm.CancelCommand.CanExecute(null));

        vm.Name = "Hades";
        Assert.False(vm.SaveCommand.CanExecute(null));
    });

    [Fact]
    public void TheDlssCard_IsOnlyOnThePerformanceTab_FromTheStart() => StaThread.Run(() =>
    {
        var vm = Create();
        Assert.False(vm.Dlss.IsOnTab);
        vm.SelectedSection = GameEditSection.Performance;
        Assert.True(vm.Dlss.IsOnTab);
        vm.SelectedSection = GameEditSection.Identity;
        Assert.False(vm.Dlss.IsOnTab);
    });

    [Fact]
    public void SectionTab_ShowsOnlyItsCard() => StaThread.Run(() =>
    {
        var vm = Create();
        vm.SelectedSection = GameEditSection.Launch;
        Assert.True(vm.ShowLaunchCard);
        Assert.False(vm.ShowIdentityCard || vm.ShowPerformanceCard || vm.ShowScriptsCardOnTab);
    });

    [Fact]
    public void EditsSurviveSwitchingTabs() => StaThread.Run(() =>
    {
        var vm = Create();
        vm.SelectedSection = GameEditSection.Identity;
        vm.Name = "Hades II";
        vm.SelectedSection = GameEditSection.Performance;
        vm.SelectedSection = GameEditSection.Identity;
        Assert.Equal("Hades II", vm.Name);
        Assert.True(vm.HasUnsavedChanges);
    });

    [Fact]
    public void CtrlTab_CyclesAndWraps() => StaThread.Run(() =>
    {
        var vm = Create();
        vm.MoveSection(1);
        Assert.Equal(GameEditSection.Artwork, vm.SelectedSection);
        vm.MoveSection(-1);
        vm.MoveSection(-1);
        Assert.Equal(GameEditSection.Scripts, vm.SelectedSection);
        vm.MoveSection(1);
        Assert.Equal(GameEditSection.Identity, vm.SelectedSection);
    });

    [Fact]
    public void ScriptsOff_KeepsTheScriptsTab_AndPutsTheNoteInIt() => StaThread.Run(() =>
    {
        var vm = Create(scriptsEnabled: false);
        Assert.Contains(GameEditSection.Scripts, vm.AvailableSections);
        Assert.False(vm.ShowScriptsCard);
        Assert.False(vm.ShowScriptsStubOnTab);

        vm.SelectedSection = GameEditSection.Scripts;
        Assert.Equal(GameEditSection.Scripts, vm.SelectedSection);
        Assert.True(vm.ShowScriptsStubOnTab);
        Assert.False(vm.ShowScriptsCardOnTab);

        vm.SelectedSection = GameEditSection.Launch;
        Assert.False(vm.ShowScriptsStubOnTab);
    });

    [Fact]
    public void RejectedSave_OnAnotherTab_SwitchesToTheFieldsTab() => StaThread.Run(() =>
    {
        var vm = Create();
        GameEditViewModel.EditField? reported = null;
        vm.ValidationFailed += f => reported = f;
        vm.SteamAppId = "abc";
        vm.SelectedSection = GameEditSection.Launch;
        vm.SaveCommand.Execute(null);
        Assert.Equal(GameEditSection.Identity, vm.SelectedSection);
        Assert.Equal(GameEditViewModel.EditField.SteamAppId, reported);
        Assert.False(string.IsNullOrEmpty(vm.StatusMessage));
    });

    [Fact]
    public void RejectedSave_OnTheFieldsTab_StaysThere() => StaThread.Run(() =>
    {
        var vm = Create();
        vm.SteamAppId = "abc";
        vm.SaveCommand.Execute(null);
        Assert.Equal(GameEditSection.Identity, vm.SelectedSection);
    });

    [Fact]
    public void MissingScript_IsReportedOnTheScriptsTab() => StaThread.Run(() =>
    {
        var vm = Create();
        vm.PreLaunchScriptPath = Path.Combine(_root, "missing.ps1");
        vm.SelectedSection = GameEditSection.Identity;
        vm.SaveCommand.Execute(null);
        Assert.Equal(GameEditSection.Scripts, vm.SelectedSection);
    });

    [Fact]
    public void RejectedSave_PutsTheReasonUnderTheField_UntilItIsEdited() => StaThread.Run(() =>
    {
        var vm = Create();
        vm.SteamAppId = "abc";
        vm.SaveCommand.Execute(null);

        // Under the field that was refused, and only that one.
        Assert.Contains("is a number", vm.SteamAppIdError);
        Assert.Null(vm.PreLaunchScriptError);
        Assert.Null(vm.PreLaunchTimeoutError);

        vm.SteamAppId = "1245620";
        Assert.Null(vm.SteamAppIdError);
    });

    [Fact]
    public void RejectedSave_MovesTheReasonToTheNextFieldRefused() => StaThread.Run(() =>
    {
        var vm = Create();
        vm.PreLaunchScriptPath = Path.Combine(_root, "missing.ps1");
        vm.SaveCommand.Execute(null);
        Assert.NotNull(vm.PreLaunchScriptError);

        // Fixed, but now the timeout is wrong: the old message goes, the new one is under the timeout.
        vm.PreLaunchScriptPath = string.Empty;
        vm.PreLaunchScriptTimeoutSeconds = "0";
        vm.SaveCommand.Execute(null);
        Assert.Null(vm.PreLaunchScriptError);
        Assert.NotNull(vm.PreLaunchTimeoutError);
    });

    [Fact]
    public void RejectedSave_IsAProblemInTheFooter_UntilTheNextMessage() => StaThread.Run(() =>
    {
        var vm = Create();
        vm.SteamAppId = "abc";
        vm.SaveCommand.Execute(null);
        Assert.True(vm.StatusIsProblem);

        vm.StatusMessage = "Looking up \"Hades\"...";
        Assert.False(vm.StatusIsProblem);
    });

    [Theory]
    [InlineData(@"C:\Games\Hades\Hades.exe", false, "Executable / Shortcut Target")]
    [InlineData("steam://rungameid/1145360", true, "Launch Link")]
    public void ALauncherLink_IsLabelledAsOne(string target, bool isLink, string label) => StaThread.Run(() =>
    {
        var vm = Create(new GameEntry { Name = "Hades", ExecutablePath = target, IsSteamGame = isLink, SteamAppId = "1145360" });
        Assert.Equal(isLink, vm.IsLinkTarget);
        Assert.Equal(label, vm.ExecutableLabel);
        if (isLink) Assert.Contains("Steam", vm.LinkTargetHint);
        // The App ID has its own box in the Identity card; the platform line doesn't repeat it.
        if (isLink) Assert.Equal("Linked to Steam", vm.PlatformDescription);
        // Already launching directly: the hint stops telling you to tick it.
        if (isLink)
        {
            vm.LaunchDirectly = true;
            Assert.Contains("Browse to the game's .exe", vm.LinkTargetHint);
        }
    });

    [Fact]
    public void ALongProfileSummary_ShowsItsFirstLines_ThenAll() => StaThread.Run(() =>
    {
        IReadOnlyList<ProfileTweakToggleViewModel> tweaks = Enumerable.Range(1, 9)
            .Select(n => { bool on = true; return new ProfileTweakToggleViewModel($"Tweak {n}", "d", "w", "profiles/x", () => on, v => on = v); })
            .ToList();
        var vm = new GameEditViewModel(new GameEntry { Name = "Hades" }, new[] { "Action" },
            new IconExtractorService(new StorageService(Path.Combine(_root, "roaming"), Path.Combine(_root, "local"))),
            profileTweaks: _ => tweaks);
        vm.PerformanceProfile = PerformanceProfileMode.Aggressive;

        Assert.True(vm.CanExpandProfileSummary);
        Assert.Equal(GameEditViewModel.ProfileSummaryCollapsedLines, vm.VisibleProfileSummaryLines.Count);
        Assert.Equal("Show 5 More", vm.ProfileSummaryToggleText);

        vm.ToggleProfileSummaryCommand.Execute(null);
        Assert.Equal(9, vm.VisibleProfileSummaryLines.Count);
        Assert.Equal("Show Fewer", vm.ProfileSummaryToggleText);
    });

}
