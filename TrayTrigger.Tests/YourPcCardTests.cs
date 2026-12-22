using TrayTrigger.Models;
using TrayTrigger.Services;
using TrayTrigger.Services.Ask;
using TrayTrigger.ViewModels;

namespace TrayTrigger.Tests;

/// <summary>Game Details' Your PC card: the game's own drive, the PC Checks lines, the pill, and Smart Search quoting the checks.</summary>
[Collection(PcChecksStateCollection.Name)]
public class YourPcCardTests : IDisposable
{
    private static readonly DateTime Now = new(2026, 12, 21, 13, 19, 0);

    public YourPcCardTests() => PcChecksState.Reset();
    public void Dispose() => PcChecksState.Reset();

    private static GamingCheckInputs Drives(params DriveStorageInfo[] drives)
    {
        var hardware = new SystemHardwareReport();
        hardware.Drives.AddRange(drives);
        return new GamingCheckInputs { Hardware = hardware };
    }

    private static readonly HashSet<string> NoneOff = [];

    [Fact]
    public void AHealthySsd_HasNoProblem()
    {
        var drive = GamingCheckService.GameDrive("C:", Drives(new DriveStorageInfo { DriveLetter = "C:", MediaTypeDisplay = "NVMe SSD", TotalGigabytes = 1000, FreeGigabytes = 480 }), NoneOff)!;
        Assert.Equal("C: · NVMe SSD · 480 GB free", drive.Facts);
        Assert.False(drive.HasProblem);
    }

    [Fact]
    public void EveryDriveCheck_FindsItsProblem_OnTheGamesDriveOnly()
    {
        var inputs = Drives(
            new DriveStorageInfo { DriveLetter = "C:", MediaTypeDisplay = "SATA SSD", TotalGigabytes = 1000, FreeGigabytes = 480 },
            new DriveStorageInfo { DriveLetter = "D:", MediaTypeDisplay = "HDD", TotalGigabytes = 1000, FreeGigabytes = 12 });
        inputs = new GamingCheckInputs
        {
            Hardware = inputs.Hardware,
            DriveHealth = [new DriveHealthState("Old HDD", false) { Letters = ["D:"] }, new DriveHealthState("SSD", true) { Letters = ["C:"] }],
            HardwareErrors = [new HardwareErrorState(HardwareErrorKind.Disk, 5, Now) { ByLetter = new Dictionary<string, int> { ["D:"] = 5 } }],
        };

        var d = GamingCheckService.GameDrive("d:", inputs, NoneOff)!;
        Assert.Equal("D: · hard drive · 12 GB free", d.Facts);
        Assert.Equal(["Installed on a hard drive", "D: is nearly full", "Windows says D: may be failing", "D: logged 5 drive errors this week"], d.Problems);
        Assert.False(GamingCheckService.GameDrive("C:", inputs, NoneOff)!.HasProblem);
    }

    [Fact]
    public void ADriveCheckTurnedOff_DoesntCount()
    {
        var inputs = Drives(new DriveStorageInfo { DriveLetter = "D:", MediaTypeDisplay = "HDD", TotalGigabytes = 1000, FreeGigabytes = 12 });
        Assert.Equal(["D: is nearly full"], GamingCheckService.GameDrive("D:", inputs, new HashSet<string> { "hdd_games" })!.Problems);
        Assert.Empty(GamingCheckService.GameDrive("D:", inputs, new HashSet<string> { "hdd_games", "drive_space" })!.Problems);
    }

    [Fact]
    public void AnUnknownDrive_OrNoRun_IsNull()
    {
        Assert.Null(GamingCheckService.GameDrive("E:", Drives(new DriveStorageInfo { DriveLetter = "C:", TotalGigabytes = 1 }), NoneOff));
        Assert.Null(GamingCheckService.GameDrive("C:", null, NoneOff));
        Assert.Null(GamingCheckService.GameDrive(null, Drives(), NoneOff));
    }

    [Theory]
    [InlineData(@"\Device\Harddisk1\DR1", 1)]
    [InlineData(@"\Device\Harddisk12\DR12", 12)]
    [InlineData("something else", -1)]
    [InlineData(null, -1)]
    public void ADriveErrorsDisk_IsReadFromItsDeviceName(string? device, int expected) => Assert.Equal(expected, GamingProbes.DiskNumberOf(device));

    private static StutterCheckReport Report(string name, params StutterCheckItem[] items) => new(items, Now, TimeSpan.FromSeconds(1), name);
    private static StutterCheckItem Look(string title) => new("x", title, "", StutterVerdict.NeedsLook);
    private static StutterCheckItem Fine(string title) => new("y", title, "", StutterVerdict.Fine);

    [Fact]
    public void ACheckLine_NamesUpToThreeFindings()
    {
        var fine = GameDetailsViewModel.LineFor(Report("Gaming Check", Fine("a"), new StutterCheckItem("i", "info", "", StutterVerdict.Info)));
        Assert.Equal((true, "All fine"), (fine.IsFine, fine.Verdict));
        Assert.Empty(fine.Found);

        var busy = GameDetailsViewModel.LineFor(Report("Stutter Check", Look("one"), Look("two"), Look("three"), Look("four"),
            new StutterCheckItem("f", "fixable", "", StutterVerdict.CanFix)));
        Assert.Equal("4 need a look, 1 TrayTrigger can fix", busy.Verdict);
        Assert.Equal(["one", "two", "three", "and 2 more"], busy.Found);
    }

    private static GameDetailsViewModel Details() =>
        new(new GameEntry { Name = "Test Game" }, new SteamMetadataService(), new CatalogueSteamSearchService());

    [Fact]
    public void ThePill_SaysNotRun_ThenFine_ThenCountsIssues()
    {
        var vm = Details();
        Assert.Equal((PcPillState.NotRun, "PC checks not run"), (vm.PcPill, vm.PcPillText));

        PcChecksState.Publish(Report("Stutter Check", Fine("a")), Report("Gaming Check", Fine("b")), null, []);
        vm.RefreshPcChecks();
        Assert.Equal((PcPillState.Fine, "No PC issues found"), (vm.PcPill, vm.PcPillText));

        PcChecksState.Publish(Report("Stutter Check", Look("Chrome")), Report("Gaming Check", Look("Drive"), Look("Antivirus")), null, []);
        vm.RefreshPcChecks();
        Assert.Equal((PcPillState.Issues, "3 PC issues"), (vm.PcPill, vm.PcPillText));
        Assert.Equal(["Stutter Check", "Gaming Check"], vm.PcCheckLines.Select(l => l.Name));
    }

    /// <summary>With RAWG as the source the card shows no Steam list, only where it is; a drive problem counts once whichever list shows.</summary>
    [Fact]
    public void WithRawgSelected_SteamsRequirementsArentShown()
    {
        const System.Reflection.BindingFlags Private = System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance;
        var vm = new GameDetailsViewModel(new GameEntry { Name = "Test Game", SteamAppId = "570" }, new SteamMetadataService(), new CatalogueSteamSearchService());
        void Set(string field, object value) => typeof(GameDetailsViewModel).GetField(field, Private)!.SetValue(vm, value);
        Set("_details", new SteamAppDetails { Name = "Test Game", PcRequirementsMin = "Memory: 8 GB RAM\nStorage: 50 GB available space" });
        Set("_installState", new SystemRequirements.InstallState("D:", false, new GameDriveState("D:", "D: · hard drive", ["Installed on a hard drive"])));
        Assert.True(vm.HasRequirementRows);
        int counted = vm.PcIssueCount;
        vm.ShowRecReqsCommand.Execute(null);
        Assert.False(vm.HasRequirementRows);
        Assert.Equal(counted, vm.PcIssueCount);

        Set("_activeSource", MetadataSource.Rawg);
        Assert.False(vm.HasRequirementRows);
        Assert.False(vm.ShowRequirementsText);
        Assert.Empty(vm.RequirementRows);
        Assert.StartsWith("Steam's requirements show while Steam is selected", vm.NoRequirementsText);
        Assert.True(vm.ShowGameDriveRow);
    }

    [Fact]
    public void RunPcChecks_AsksTheSystemPage()
    {
        int runs = 0;
        PcChecksState.RunRequested = () => runs++;
        var vm = Details();
        Assert.True(vm.ShowPcChecksNotRun);
        vm.RunPcChecksCommand.Execute(null);
        Assert.Equal((1, "Checking..."), (runs, vm.RunPcChecksLabel));
        Assert.False(vm.RunPcChecksCommand.CanExecute(null));
    }

    [Fact]
    public void SmartSearch_QuotesWhatStutterCheckFound()
    {
        var (engine, host) = AskEngineTests.New();
        host.LastStutterCheck = Report("Stutter Check", Look("Chrome is using hardware acceleration"), Fine("ok"));
        var reply = engine.Ask("my game stutters ", includeFind: false).First().Run!();
        Assert.Equal("Stutter Check found 1 thing that can cause stutter", reply.Title);
        Assert.Contains(reply.Lines, l => l.Text == "Chrome is using hardware acceleration" && l.Tone == AskTone.Warn);
        Assert.Contains(reply.Buttons, b => b.Label == "Run Again");
        Assert.Equal("Open Stutter Check", reply.EnterAction!.Label);
    }

    [Fact]
    public void SmartSearch_SaysWhenStutterCheckFoundNothing()
    {
        var (engine, host) = AskEngineTests.New();
        host.LastStutterCheck = Report("Stutter Check", Fine("ok"));
        Assert.Equal("Stutter Check found nothing that can cause stutter", engine.Ask("my game stutters ", includeFind: false).First().Run!().Title);
    }
}

[CollectionDefinition(Name, DisableParallelization = true)]
public sealed class PcChecksStateCollection
{
    public const string Name = "PcChecksState";
}
