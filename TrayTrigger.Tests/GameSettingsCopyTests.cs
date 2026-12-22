using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using TrayTrigger.Models;
using TrayTrigger.Services;
using TrayTrigger.ViewModels;
using TrayTrigger.Views;
using Xunit;

namespace TrayTrigger.Tests;

/// <summary>Copy Settings: what differs, what is copied and what never is, Undo, and which games come first.</summary>
public class GameSettingsCopyTests
{
    private static GameEntry SetUp(string name = "Forza Horizon 4") => new()
    {
        Name = name,
        ExecutablePath = @"C:\Games\FH4\ForzaHorizon4.exe",
        Arguments = "-dx12",
        PerformanceProfile = PerformanceProfileMode.Aggressive,
        CpuAffinity = CpuAffinityMode.PerformanceCoresOnly,
        Hdr = HdrMode.On,
        DisplayMonitorId = "MON-2",
        DisplayWidth = 2560,
        DisplayHeight = 1440,
        DisplayRefreshHz = 144,
        AudioOutputDeviceId = "HEADSET",
        RunAsAdmin = true,
        PreLaunchScriptPath = @"C:\Scripts\before.ps1",
        WaitForPreLaunchScript = true,
    };

    [Fact]
    public void Differences_ListsOnlyWhatDiffers_InTheSettingsTabsOrder()
    {
        var from = SetUp();
        var to = new GameEntry { Name = "Forza Horizon 5", PerformanceProfile = PerformanceProfileMode.Aggressive };
        var lines = GameSettingsCopy.Differences(from, to, CopyNames.Plain);

        Assert.DoesNotContain(lines, l => l.Item == CopyItem.Profile);
        Assert.Equal(new[] { CopyItem.RunAsAdmin, CopyItem.CpuCores, CopyItem.Hdr, CopyItem.Display, CopyItem.Sound, CopyItem.Scripts },
            lines.Select(l => l.Item));
        Assert.Equal(new[] { "Launch", "Performance", "Performance", "Display & Sound", "Display & Sound", "Scripts" }, lines.Select(l => l.Section));
        Assert.Equal("MON-2 · 2560 × 1440 @ 144 Hz", lines.Single(l => l.Item == CopyItem.Display).Value);
    }

    [Fact]
    public void Differences_SameSetup_IsEmpty()
    {
        var a = SetUp();
        var b = SetUp("Forza Horizon 5");
        Assert.Empty(GameSettingsCopy.Differences(a, b, CopyNames.Plain));
    }

    [Fact]
    public void Apply_CopiesTheTickedItemsOnly_AndNeverWhatMakesTheGameItself()
    {
        var from = SetUp();
        var to = new GameEntry { Name = "Forza Horizon 5", ExecutablePath = @"C:\Games\FH5\ForzaHorizon5.exe", Arguments = "", Hotkey = "Ctrl+5", Notes = "mine" };
        GameSettingsCopy.Apply(from, to, [CopyItem.Profile, CopyItem.Display, CopyItem.Scripts]);

        Assert.Equal(PerformanceProfileMode.Aggressive, to.PerformanceProfile);
        Assert.Equal("MON-2", to.DisplayMonitorId);
        Assert.Equal(2560, to.DisplayWidth);
        Assert.Equal(144, to.DisplayRefreshHz);
        Assert.Equal(@"C:\Scripts\before.ps1", to.PreLaunchScriptPath);
        Assert.True(to.WaitForPreLaunchScript);
        // Not ticked.
        Assert.False(to.RunAsAdmin);
        Assert.Equal(HdrMode.ProfileDefault, to.Hdr);
        Assert.Equal(string.Empty, to.AudioOutputDeviceId);
        // Never copied.
        Assert.Equal("Forza Horizon 5", to.Name);
        Assert.Equal(@"C:\Games\FH5\ForzaHorizon5.exe", to.ExecutablePath);
        Assert.Equal("", to.Arguments);
        Assert.Equal("Ctrl+5", to.Hotkey);
        Assert.Equal("mine", to.Notes);
    }

    [Fact]
    public void SnapshotAndRestore_PutBackEverythingCopied()
    {
        var to = new GameEntry { Name = "Forza Horizon 5", Hdr = HdrMode.Off, AudioOutputDeviceId = "SPEAKERS" };
        var before = GameSettingsCopy.Snapshot(to);
        GameSettingsCopy.Apply(SetUp(), to, Enum.GetValues<CopyItem>());
        Assert.Equal(HdrMode.On, to.Hdr);

        GameSettingsCopy.Restore(before, to);
        Assert.Equal(HdrMode.Off, to.Hdr);
        Assert.Equal("SPEAKERS", to.AudioOutputDeviceId);
        Assert.Equal(PerformanceProfileMode.Off, to.PerformanceProfile);
        Assert.Empty(GameSettingsCopy.Differences(before, to, CopyNames.Plain));
    }

    [Fact]
    public void Describe_NamesBothGames_AndEachChange()
    {
        var from = SetUp();
        var to = new GameEntry { Name = "Forza Horizon 5" };
        var lines = GameSettingsCopy.Differences(from, to, CopyNames.Plain);
        var (text, detail) = GameSettingsCopy.Describe(from.Name, to.Name, lines, lines.Count);

        Assert.Equal($"Forza Horizon 5: {lines.Count} settings copied from Forza Horizon 4", text);
        Assert.Contains("Performance Profile: Off -> Aggressive", detail);
        Assert.Contains("Run as administrator: No -> Yes", detail);
    }

    [Fact]
    public void HasSettings_FalseForANewGame()
    {
        Assert.False(GameSettingsCopy.HasSettings(new GameEntry { Name = "Plain" }));
        Assert.True(GameSettingsCopy.HasSettings(new GameEntry { Name = "Admin", RunAsAdmin = true }));
    }

    [Fact]
    public void Candidates_SimilarNameFirst_ThenRecentlyPlayed_ThenTheRest_NeverItselfOrPlainGames()
    {
        var now = new DateTime(2026, 12, 20, 12, 0, 0, DateTimeKind.Utc);
        var target = new GameEntry { Name = "Forza Horizon 5" };
        var fh4 = SetUp("Forza Horizon 4");
        var recent = SetUp("Cyberpunk 2077");
        recent.LastPlayed = now.AddDays(-2).ToLocalTime();
        var old = SetUp("Alan Wake 2");
        old.LastPlayed = now.AddDays(-200).ToLocalTime();
        var plain = new GameEntry { Name = "Forza Motorsport" };

        var list = GameSettingsCopy.Candidates(target, [old, plain, recent, fh4, target], now);
        Assert.Equal(new[] { "Forza Horizon 4", "Cyberpunk 2077", "Alan Wake 2" }, list.Select(c => c.Game.Name));
        Assert.Equal(new[] { GameSettingsCopy.Group.SimilarName, GameSettingsCopy.Group.PlayedRecently, GameSettingsCopy.Group.Other }, list.Select(c => c.Group));
    }

    [Fact]
    public void Candidates_LeaveOutAGameSetUpTheSameWay()
    {
        var target = SetUp("Forza Horizon 5");
        var same = SetUp("Forza Horizon 4");
        var other = SetUp("Cyberpunk 2077");
        other.Hdr = HdrMode.Off;

        var list = GameSettingsCopy.Candidates(target, [same, other, target], DateTime.UtcNow);
        Assert.Equal(new[] { "Cyberpunk 2077" }, list.Select(c => c.Game.Name));
    }

    [Fact]
    public void Candidates_LeaveOutHiddenGames_UnlessThisOneIsHidden()
    {
        var target = new GameEntry { Name = "Forza Horizon 5" };
        var hidden = SetUp("Forza Horizon 4");
        hidden.IsHidden = true;
        Assert.Empty(GameSettingsCopy.Candidates(target, [hidden], DateTime.UtcNow));
        target.IsHidden = true;
        Assert.Single(GameSettingsCopy.Candidates(target, [hidden], DateTime.UtcNow));
    }

    [Fact]
    public void Names_AMonitorOrDeviceThatIsntConnected_IsSaidSo_AndTheBoxStillOpens()
    {
        var names = CopyNames.From([new MonitorInfo(@"\\.\DISPLAY2", "MON-LG", "LG ULTRAGEAR", false, default)], [new AudioDevice("HEADSET", "Arctis 7")], []);
        Assert.Equal("LG ULTRAGEAR", names.Monitor("MON-LG"));
        Assert.Equal("A monitor that isn't connected", names.Monitor("MON-TV"));
        Assert.Equal("Main display", names.Monitor(""));
        Assert.Equal("Arctis 7", names.Output("HEADSET"));
        Assert.Equal("A sound output that isn't connected", names.Output("TV-HDMI"));
        Assert.Equal("A microphone that isn't connected", names.Microphone("MIC"));

        // A game set to a TV that's switched off: its summary and its line are written, not thrown over.
        var tv = SetUp("Hades");
        tv.DisplayMonitorId = "MON-TV";
        var vm = new CopySettingsViewModel(new GameEntry { Name = "Forza Horizon 5" }, [tv], names, DateTime.UtcNow);
        Assert.Contains("A monitor that isn't connected", vm.Games.Single().Summary);
        Assert.StartsWith("A monitor that isn't connected", vm.Lines.Single(l => l.Line.Item == CopyItem.Display).Value);
    }

    [Fact]
    public void Undo_PutsBackOnlyWhatWasCopied()
    {
        var target = new GameEntry { Name = "Forza Horizon 5" };
        var lines = GameSettingsCopy.Differences(SetUp(), target, CopyNames.Plain).Where(l => l.Item == CopyItem.Sound).ToList();
        var done = GameSettingsCopy.Copy(SetUp(), target, lines);
        Assert.Equal("HEADSET", target.AudioOutputDeviceId);

        // Changed from the card's menu while Undo is still on offer: not part of the copy, so it stays.
        target.PerformanceProfile = PerformanceProfileMode.Optimized;
        GameSettingsCopy.Undo(done);
        Assert.Equal(string.Empty, target.AudioOutputDeviceId);
        Assert.Equal(PerformanceProfileMode.Optimized, target.PerformanceProfile);
    }

    [Fact]
    public void CloseTheLauncher_OnlyBetweenTwoGamesALauncherStarts()
    {
        var steam = new GameEntry { Name = "Hades", IsSteamGame = true, SteamAppId = "1145360", CloseLauncherOnExit = true };
        var gog = new GameEntry { Name = "Hades II", IsGogGame = true };
        var local = new GameEntry { Name = "Emulator" };
        var itch = new GameEntry { Name = "Celeste", IsItchGame = true };

        Assert.Contains(GameSettingsCopy.Differences(steam, gog, CopyNames.Plain), l => l.Item == CopyItem.CloseLauncher);
        Assert.DoesNotContain(GameSettingsCopy.Differences(steam, local, CopyNames.Plain), l => l.Item == CopyItem.CloseLauncher);
        Assert.DoesNotContain(GameSettingsCopy.Differences(steam, itch, CopyNames.Plain), l => l.Item == CopyItem.CloseLauncher);
        // A local game's hidden No doesn't turn it off on a game a launcher starts.
        Assert.DoesNotContain(GameSettingsCopy.Differences(local, steam, CopyNames.Plain), l => l.Item == CopyItem.CloseLauncher);
        Assert.True(GameSettingsCopy.HasSettings(steam));
        Assert.False(GameSettingsCopy.HasSettings(new GameEntry { Name = "Emulator", CloseLauncherOnExit = true }));
    }

    [Fact]
    public void ScriptOptions_LeftFromAScriptSinceRemoved_AreNoDifference()
    {
        var leftOver = new GameEntry { Name = "Hades", PreLaunchScriptTimeoutSeconds = 30, WaitForPreLaunchScript = false, RunScriptsAsAdmin = true };
        Assert.False(GameSettingsCopy.HasSettings(leftOver));
        Assert.Empty(GameSettingsCopy.Differences(leftOver, new GameEntry { Name = "Hades II" }, CopyNames.Plain));

        // The arguments do reach the default scripts, so they count, and the line says them.
        var arguments = new GameEntry { Name = "Hades", ScriptArguments = "-quiet" };
        Assert.Equal("None · arguments: -quiet", GameSettingsCopy.Differences(arguments, new GameEntry { Name = "Hades II" }, CopyNames.Plain).Single().Value);
    }

    [Theory]
    [InlineData("The Witcher 3: Wild Hunt", "witcher")]
    [InlineData("Forza Horizon 5", "forza")]
    [InlineData("F1 24", "f1")]
    [InlineData("A Plague Tale: Requiem", "plague")]
    public void FirstWord_SkipsArticles(string name, string expected) => Assert.Equal(expected, GameSettingsCopy.FirstWord(name));

    [Fact]
    public void Dialog_PicksTheFirstGame_TicksEverything_AndFiltersByWords()
    {
        var target = new GameEntry { Name = "Forza Horizon 5" };
        var vm = new CopySettingsViewModel(target, [SetUp("Forza Horizon 4"), SetUp("Cyberpunk 2077")], CopyNames.Plain, DateTime.UtcNow);

        Assert.Equal("Copy Settings to Forza Horizon 5", vm.Title);
        Assert.Equal("Forza Horizon 4", vm.SelectedName);
        Assert.True(vm.CanCopy);
        Assert.Equal(vm.Lines.Count(l => l.CanTick), vm.CheckedCount);
        Assert.Equal($"{vm.CheckedCount} settings to copy", vm.CountText);

        foreach (var line in vm.Lines) line.IsChecked = false;
        Assert.False(vm.CanCopy);
        Assert.Null(vm.Choice);
        Assert.Equal("Tick what to copy.", vm.CountText);

        vm.Filter = "cyber";
        Assert.Equal("Cyberpunk 2077", vm.SelectedName);
        Assert.True(vm.CanCopy);
        vm.Filter = "zzz";
        Assert.True(vm.FilterMatchesNothing);
        Assert.False(vm.HasSelection);
    }

    [Fact]
    public void GameDetails_CopiesAndSaves_ThenUndoPutsItBack() => StaThread.Run(() =>
    {
        var root = Path.Combine(Path.GetTempPath(), "TrayTriggerCopyTests", Guid.NewGuid().ToString("N"));
        try
        {
            var icons = new IconExtractorService(new StorageService(Path.Combine(root, "roaming"), Path.Combine(root, "local")));
            var source = SetUp("Forza Horizon 4");
            var target = new GameEntry { Name = "Forza Horizon 5", Hdr = HdrMode.Off };
            int saves = 0;
            var host = new GameEditHost(g => new GameEditViewModel(g, ["Action"], icons), _ => { }, () => true, () => false,
                new CopySettingsHost(
                    () => new CopySettingsViewModel(target, [source, target], CopyNames.Plain, DateTime.UtcNow),
                    (from, lines) => { saves++; return GameSettingsCopy.Copy(from, target, lines); },
                    done => { saves++; GameSettingsCopy.Undo(done); }));
            var vm = new GameDetailsViewModel(target, new SteamMetadataService(), new CatalogueSteamSearchService(), editHost: host);
            using var _ = DialogHost.Use(new FakeDialogHost
            {
                CopySettingsAnswer = true,
                InCopySettings = box => box.Lines.Single(l => l.Line.Item == CopyItem.Hdr).IsChecked = false,
            });

            Assert.True(vm.CanCopySettings);
            vm.CopySettingsCommand.Execute(null);
            Assert.Equal(1, saves);
            Assert.Equal(PerformanceProfileMode.Aggressive, target.PerformanceProfile);
            Assert.Equal(HdrMode.Off, target.Hdr); // unticked
            Assert.True(vm.IsCopyUndoVisible);
            Assert.StartsWith("Copied ", vm.CopyUndoMessage);
            Assert.EndsWith(" from Forza Horizon 4", vm.CopyUndoMessage);

            vm.UndoCopySettingsCommand.Execute(null);
            Assert.Equal(2, saves);
            Assert.False(vm.IsCopyUndoVisible);
            Assert.Equal(PerformanceProfileMode.Off, target.PerformanceProfile);
            Assert.False(target.RunAsAdmin);
            Assert.Equal(string.Empty, target.PreLaunchScriptPath);
        }
        finally
        {
            try { Directory.Delete(root, recursive: true); } catch { }
        }
    });

    /// <summary>The box as it is drawn: filtering keeps the pick and its ticks, and the D-pad can leave the list.</summary>
    [Fact]
    public void Dialog_FilteringKeepsThePickAndItsTicks_AndRightLeavesTheList() => StartupSmokeTests.WithAppResources(_ =>
    {
        var vm = new CopySettingsViewModel(new GameEntry { Name = "Forza Horizon 5" }, [SetUp("Forza Horizon 4"), SetUp("Cyberpunk 2077")], CopyNames.Plain, DateTime.UtcNow);
        var dialog = new CopySettingsDialog(vm) { ShowActivated = false, WindowStartupLocation = System.Windows.WindowStartupLocation.Manual, Left = -20000, Top = -20000 };
        try
        {
            dialog.Show();
            dialog.UpdateLayout();
            var list = (System.Windows.Controls.ListBox)dialog.FindName("GamesList");

            vm.Selected = vm.Games.Single(c => c.Name == "Cyberpunk 2077");
            Assert.Same(vm.Selected, list.SelectedItem);
            vm.Lines.Single(l => l.Line.Item == CopyItem.Sound).IsChecked = false;
            vm.Filter = "2077";
            Assert.Equal("Cyberpunk 2077", vm.SelectedName);
            Assert.False(vm.Lines.Single(l => l.Line.Item == CopyItem.Sound).IsChecked);

            vm.Filter = string.Empty;
            dialog.UpdateLayout();
            var row = (System.Windows.Controls.ListBoxItem)list.ItemContainerGenerator.ContainerFromItem(vm.Games[0]);
            var right = row.PredictFocus(System.Windows.Input.FocusNavigationDirection.Right);
            Assert.True(right != null && !IsInside(right, list), "Right from a game stays in the list, so a controller can't reach the checklist or Copy.");
        }
        finally { dialog.Close(); }
    });

    private static bool IsInside(System.Windows.DependencyObject element, System.Windows.DependencyObject container)
    {
        for (var d = element; d != null; d = d is System.Windows.Media.Visual ? System.Windows.Media.VisualTreeHelper.GetParent(d) : System.Windows.LogicalTreeHelper.GetParent(d))
            if (ReferenceEquals(d, container)) return true;
        return false;
    }

    [Fact]
    public void GameDetails_DontSaveThenCancel_DropsTheEditsAtOnce() => StaThread.Run(() =>
    {
        var root = Path.Combine(Path.GetTempPath(), "TrayTriggerCopyTests", Guid.NewGuid().ToString("N"));
        try
        {
            var icons = new IconExtractorService(new StorageService(Path.Combine(root, "roaming"), Path.Combine(root, "local")));
            var target = new GameEntry { Name = "Forza Horizon 5" };
            var host = new GameEditHost(g => new GameEditViewModel(g, ["Action"], icons), _ => { }, () => true, () => false,
                new CopySettingsHost(() => new CopySettingsViewModel(target, [SetUp()], CopyNames.Plain, DateTime.UtcNow),
                    (_, _) => throw new InvalidOperationException("not copied"), _ => { }));
            var vm = new GameDetailsViewModel(target, new SteamMetadataService(), new CatalogueSteamSearchService(), editHost: host);
            vm.ShowSettings();
            vm.EditViewModel!.RunAsAdmin = true;
            Assert.True(vm.HasUnsavedEdits);

            vm.ConfirmLeave = () => true; // the prompt, answered Don't Save
            using var _ = DialogHost.Use(new FakeDialogHost { CopySettingsAnswer = false });
            vm.CopySettingsCommand.Execute(null);
            Assert.False(vm.HasUnsavedEdits);
            Assert.False(target.RunAsAdmin);
        }
        finally
        {
            try { Directory.Delete(root, recursive: true); } catch { }
        }
    });

    [Fact]
    public void GameDetails_CancelInTheBox_ChangesNothing() => StaThread.Run(() =>
    {
        var source = SetUp("Forza Horizon 4");
        var target = new GameEntry { Name = "Forza Horizon 5" };
        var host = new GameEditHost(_ => throw new InvalidOperationException(), _ => { }, () => true, () => false,
            new CopySettingsHost(() => new CopySettingsViewModel(target, [source], CopyNames.Plain, DateTime.UtcNow),
                (_, _) => throw new InvalidOperationException("not copied"), _ => { }));
        var vm = new GameDetailsViewModel(target, new SteamMetadataService(), new CatalogueSteamSearchService(), editHost: host);
        using var _ = DialogHost.Use(new FakeDialogHost { CopySettingsAnswer = false });
        vm.CopySettingsCommand.Execute(null);
        Assert.False(vm.IsCopyUndoVisible);
        Assert.Equal(PerformanceProfileMode.Off, target.PerformanceProfile);
    });

    [Fact]
    public void TheBox_ShowsEverythingTheOtherGameHasSet_WithWhatsAlreadyTheSameUnticked()
    {
        var target = new GameEntry { Name = "Forza Horizon 5", PerformanceProfile = PerformanceProfileMode.Aggressive };
        var vm = new CopySettingsViewModel(target, [SetUp()], CopyNames.Plain, DateTime.UtcNow);

        var profile = vm.Lines.Single(l => l.Line.Item == CopyItem.Profile);
        Assert.False(profile.CanTick);
        Assert.False(profile.IsChecked);
        Assert.EndsWith("already the same", profile.Value);
        Assert.All(vm.Lines.Where(l => l.CanTick), l => Assert.True(l.IsChecked));
        // Only what differs is copied, and counted.
        Assert.Equal(vm.Lines.Count(l => l.CanTick), vm.CheckedCount);
        Assert.DoesNotContain(vm.Choice!.Value.Lines, l => l.Item == CopyItem.Profile);
        // Every line is there, even one neither game has set, greyed.
        Assert.False(vm.Lines.Single(l => l.Line.Item == CopyItem.Screens).CanTick);

        // Show only what's different (the default) hides the greyed lines; off shows them all. The count stays.
        int count = vm.CheckedCount;
        Assert.True(vm.ShowOnlyDifferent);
        Assert.All(vm.LinesView.Cast<CopySettingsViewModel.LineChoice>(), l => Assert.True(l.CanTick));
        vm.ShowOnlyDifferent = false;
        Assert.Equal(vm.Lines.Count, vm.LinesView.Cast<object>().Count());
        Assert.Equal(count, vm.CheckedCount);
        // What a line replaces is said with it.
        Assert.EndsWith("(now: Default)", vm.Lines.Single(l => l.Line.Item == CopyItem.Sound).Value);
    }

    private static GameEntry WithDlss(GameEntry g, DlssPresetChoice preset = DlssPresetChoice.Default)
    {
        g.DlssSettings.Add(new DlssSettingRecord { SettingId = 0x10E41E01, ExecutablePath = g.ExecutablePath });
        g.DlssPreset = preset;
        return g;
    }

    [Fact]
    public void Dlss_IsOfferedOnceThisGameIsFoundToUseIt_AndTheTicksStayAsLeft()
    {
        var target = new GameEntry { Name = "Forza Horizon 5" };
        var usesDlss = new TaskCompletionSource<DlssHere>();
        var vm = new CopySettingsViewModel(target, [WithDlss(SetUp())], CopyNames.Plain, DateTime.UtcNow, usesDlss.Task);

        var looking = vm.Lines.Single(l => l.Line.Item == CopyItem.Dlss);
        Assert.False(looking.CanTick);
        Assert.Contains("looking for DLSS", looking.Value);
        vm.Lines.Single(l => l.Line.Item == CopyItem.CpuCores).IsChecked = false;

        usesDlss.SetResult(DlssHere.Yes);

        var dlss = vm.Lines.Single(l => l.Line.Item == CopyItem.Dlss);
        Assert.True(dlss.IsChecked);
        Assert.Equal("On · the game's own preset (now: Off)", dlss.Value);
        Assert.Equal(GameSettingsCopy.PerformanceSection, dlss.Section);
        Assert.False(vm.Lines.Single(l => l.Line.Item == CopyItem.CpuCores).IsChecked);
    }

    [Fact]
    public void Dlss_NotOfferedToAGameWithoutIt_NorTakenFromAGameWithoutAnOverride()
    {
        var from = WithDlss(SetUp());
        // Shown, so the other game's whole setup is in view, but it can't be ticked, and says why.
        var notHere = GameSettingsCopy.Lines(from, new GameEntry(), CopyNames.Plain, DlssHere.No).Single(l => l.Item == CopyItem.Dlss);
        Assert.False(notHere.CanCopy);
        Assert.Equal("this game doesn't include DLSS", notHere.NotHere);
        // Taking an override off is this game's own switch.
        var off = GameSettingsCopy.Lines(SetUp(), WithDlss(new GameEntry()), CopyNames.Plain, DlssHere.Yes).Single(l => l.Item == CopyItem.Dlss);
        Assert.Equal("turn it off on this game's Settings tab", off.NotHere);
        // Both on, same preset: already the same.
        var same = GameSettingsCopy.Lines(from, WithDlss(new GameEntry()), CopyNames.Plain, DlssHere.Yes).Single(l => l.Item == CopyItem.Dlss);
        Assert.True(same.Same);
        // No NVIDIA driver: no DLSS line, as the Settings tab has no DLSS card.
        Assert.DoesNotContain(GameSettingsCopy.Lines(from, new GameEntry(), CopyNames.Plain, DlssHere.NoDriver), l => l.Item == CopyItem.Dlss);
    }

    [Fact]
    public void Dlss_CopyKeepsWhatTheGameHadBefore_ForUndo_AndWritesNothingItself()
    {
        var from = WithDlss(SetUp());
        var to = new GameEntry { Name = "Forza Horizon 5", DlssPreset = DlssPresetChoice.Recommended };
        var lines = GameSettingsCopy.Differences(from, to, CopyNames.Plain, DlssHere.Yes);

        var done = GameSettingsCopy.Copy(from, to, lines);

        Assert.Equal((false, DlssPresetChoice.Recommended), done.DlssBefore);
        // The driver write is the caller's: the copy leaves the record and preset alone.
        Assert.Empty(to.DlssSettings);
        Assert.Equal(DlssPresetChoice.Recommended, to.DlssPreset);
    }

    [Fact]
    public void Dlss_AGameWithOnlyAnOverride_IsListed_AndSaysSoWhenThisGameHasNoDlss()
    {
        var only = WithDlss(new GameEntry { Name = "Control", ExecutablePath = @"C:\Games\Control\Control.exe" });
        var target = new GameEntry { Name = "Forza Horizon 5" };
        Assert.Single(GameSettingsCopy.Candidates(target, [only], DateTime.UtcNow));

        var vm = new CopySettingsViewModel(target, [only], CopyNames.Plain, DateTime.UtcNow, Task.FromResult(DlssHere.No));
        Assert.False(vm.CanCopy);
        Assert.True(vm.ShowNothingToCopy);
        Assert.Equal("Nothing here can be copied to this game.", vm.CountText);
    }

    [Fact]
    public void CloseTheLauncher_IsShownForALocalGame_SayingWhyItCantBeCopied()
    {
        var steam = new GameEntry { Name = "Halo", IsSteamGame = true, SteamAppId = "1", CloseLauncherOnExit = true };
        var local = new GameEntry { Name = "Local Game" };

        var toLocal = GameSettingsCopy.Lines(steam, local, CopyNames.Plain).Single(l => l.Item == CopyItem.CloseLauncher);
        Assert.Equal("this game doesn't start through a launcher", toLocal.NotHere);
        var fromLocal = GameSettingsCopy.Lines(local, steam, CopyNames.Plain).Single(l => l.Item == CopyItem.CloseLauncher);
        Assert.Equal("Local Game doesn't start through a launcher", fromLocal.NotHere);
        Assert.False(fromLocal.CanCopy);
    }

    [Fact]
    public void ShowOnlyDifferent_IsRemembered()
    {
        bool? kept = null;
        var vm = new CopySettingsViewModel(new GameEntry { Name = "Forza Horizon 5" }, [SetUp()], CopyNames.Plain, DateTime.UtcNow,
            showOnlyDifferent: false, rememberShowOnlyDifferent: v => kept = v);
        Assert.False(vm.ShowOnlyDifferent);
        vm.ShowOnlyDifferent = true;
        Assert.True(kept);
        Assert.True(new AppSettings().CopySettingsShowOnlyDifferent);
    }

    [Fact]
    public void Reset_ListsWhatANewGameHasDifferently_PutsItBack_AndUndoRestoresIt()
    {
        var game = SetUp();
        var lines = GameSettingsCopy.ResetLines(game, PerformanceProfileMode.Optimized, CopyNames.Plain);
        Assert.Equal([CopyItem.RunAsAdmin, CopyItem.Profile, CopyItem.CpuCores, CopyItem.Hdr, CopyItem.Display, CopyItem.Sound, CopyItem.Scripts],
            lines.Select(l => l.Item));

        var (question, detail) = GameSettingsCopy.ResetQuestion(game, lines);
        Assert.Equal("Reset Forza Horizon 4's settings?", question);
        Assert.Contains("Performance Profile", detail);
        Assert.Contains("go back to how a new game starts", detail);

        var done = GameSettingsCopy.Reset(game, lines, PerformanceProfileMode.Optimized);
        Assert.True(done.IsReset);
        Assert.Equal("Reset to defaults · Forza Horizon 4", GameSettingsCopy.ToastText(done));
        Assert.Equal(PerformanceProfileMode.Optimized, game.PerformanceProfile);
        Assert.False(game.RunAsAdmin);
        Assert.Equal(string.Empty, game.AudioOutputDeviceId);
        Assert.True(string.IsNullOrEmpty(game.DisplayMonitorId));
        Assert.Equal(@"C:\Games\FH4\ForzaHorizon4.exe", game.ExecutablePath);
        Assert.Equal("-dx12", game.Arguments);
        Assert.Empty(GameSettingsCopy.ResetLines(game, PerformanceProfileMode.Optimized, CopyNames.Plain));

        GameSettingsCopy.Undo(done);
        Assert.Equal(PerformanceProfileMode.Aggressive, game.PerformanceProfile);
        Assert.True(game.RunAsAdmin);
        Assert.Equal("HEADSET", game.AudioOutputDeviceId);
    }

    [Fact]
    public void Reset_ANewGame_StillAsksAndResets_AndTheProfileIsTheOneNewGamesGet()
    {
        var game = new GameEntry { Name = "Halo Infinite", PerformanceProfile = PerformanceProfileMode.Optimized };
        var none = GameSettingsCopy.ResetLines(game, PerformanceProfileMode.Optimized, CopyNames.Plain);
        Assert.Empty(none);
        Assert.Contains("launch, performance, display, sound and script settings", GameSettingsCopy.ResetQuestion(game, none).Detail);
        var done = GameSettingsCopy.Reset(game, none, PerformanceProfileMode.Optimized);
        Assert.Equal("Reset to defaults · Halo Infinite", GameSettingsCopy.ToastText(done));
        GameSettingsCopy.Undo(done);
        Assert.Equal([CopyItem.Profile], GameSettingsCopy.ResetLines(game, PerformanceProfileMode.Off, CopyNames.Plain).Select(l => l.Item));
    }

    [Fact]
    public void Reset_TakesTheDlssOverrideOff_AndKeepsWhatItWasForUndo()
    {
        var game = WithDlss(new GameEntry { Name = "Control", PerformanceProfile = PerformanceProfileMode.Optimized });
        var lines = GameSettingsCopy.ResetLines(game, PerformanceProfileMode.Optimized, CopyNames.Plain);
        var dlss = Assert.Single(lines);
        Assert.Equal(CopyItem.Dlss, dlss.Item);
        Assert.Null(dlss.NotHere);
        Assert.Equal("Off", dlss.Value);

        var done = GameSettingsCopy.Reset(game, lines, PerformanceProfileMode.Optimized);
        // The driver is written by the caller; the game's own records are left for it.
        Assert.Equal((true, DlssPresetChoice.Default), done.DlssBefore);
    }

    [Fact]
    public void Reset_CloseTheLauncher_OnlyForAGameALauncherStarts()
    {
        var local = new GameEntry { Name = "Local", PerformanceProfile = PerformanceProfileMode.Optimized, CloseLauncherOnExit = true };
        Assert.Empty(GameSettingsCopy.ResetLines(local, PerformanceProfileMode.Optimized, CopyNames.Plain));
        var steam = new GameEntry { Name = "Steam", SteamAppId = "1", IsSteamGame = true, PerformanceProfile = PerformanceProfileMode.Optimized, CloseLauncherOnExit = true };
        Assert.Equal([CopyItem.CloseLauncher], GameSettingsCopy.ResetLines(steam, PerformanceProfileMode.Optimized, CopyNames.Plain).Select(l => l.Item));
        // Off, as a new game has it: nothing to put back.
        steam.CloseLauncherOnExit = false;
        Assert.Empty(GameSettingsCopy.ResetLines(steam, PerformanceProfileMode.Optimized, CopyNames.Plain));
    }

    /// <summary>Several games: a line says how many it changes and names those it can't fit, and only the ones it fits get it.</summary>
    [Fact]
    public void Many_EachGameGetsOnlyWhatFitsIt_AndTheLineNamesTheRest()
    {
        var from = WithDlss(new GameEntry { Name = "Doom", IsSteamGame = true, SteamAppId = "379720", CloseLauncherOnExit = true, Hdr = HdrMode.On });
        var steam = new GameEntry { Name = "Hades", IsSteamGame = true, SteamAppId = "1145360" };
        var local = new GameEntry { Name = "Celeste", ExecutablePath = @"C:\Games\Celeste.exe", Hdr = HdrMode.On };
        DlssHere Dlss(GameEntry g) => g == steam ? DlssHere.Yes : DlssHere.No;

        var lines = GameSettingsCopy.LinesForMany(from, [steam, local], CopyNames.Plain, Dlss);
        Assert.Equal("changes 1 of 2 games; Celeste has no DLSS", lines.Single(l => l.Item == CopyItem.Dlss).Reach);
        Assert.Equal("changes 1 of 2 games; Celeste doesn't start through a launcher", lines.Single(l => l.Item == CopyItem.CloseLauncher).Reach);
        Assert.Equal("changes 1 of 2 games", lines.Single(l => l.Item == CopyItem.Hdr).Reach);
        Assert.True(lines.Single(l => l.Item == CopyItem.Sound).Same);
        Assert.False(GameSettingsCopy.LinesForMany(from, [steam, local], CopyNames.Plain, _ => DlssHere.Checking).Single(l => l.Item == CopyItem.Dlss).CanCopy);

        // Celeste has all it can take already, so it isn't changed, or put back by Undo.
        var done = GameSettingsCopy.CopyToMany(from, [from, steam, local], [CopyItem.Dlss, CopyItem.CloseLauncher, CopyItem.Hdr], CopyNames.Plain, Dlss);
        Assert.Same(steam, Assert.Single(done).Target);
        Assert.NotNull(done[0].DlssBefore);
        Assert.True(steam.CloseLauncherOnExit);
        Assert.False(local.CloseLauncherOnExit);
        GameSettingsCopy.UndoMany(done);
        Assert.False(steam.CloseLauncherOnExit);
    }

    [Fact]
    public void Many_ASelectedGameCanBeTheOneCopiedFrom_AndOneAskedForByNameIsPicked()
    {
        var a = SetUp("Alpha");
        var b = new GameEntry { Name = "Bravo" };
        var c = new GameEntry { Name = "Charlie", Hdr = HdrMode.On };
        Assert.Equal([a, c], CopySettingsViewModel.ForMany([a, b], [a, b, c], CopyNames.Plain, DateTime.UtcNow).Games.Select(g => g.Game));

        c.IsHidden = true;
        var box = new CopySettingsViewModel(b, [a, b, c], CopyNames.Plain, DateTime.UtcNow, open: c.Id);
        Assert.Same(c, box.Selected?.Game);
    }
}
