using System.Net.NetworkInformation;
using TrayTrigger.Models;
using TrayTrigger.Services;

namespace TrayTrigger.Tests;

/// <summary>
/// Gaming Check, like Stutter Check, is a pure function of what the probes found. These tests hold each check to its rule, and
/// to the one that matters most: a healthy PC, or one that can't be read, shows no problem.
/// </summary>
public class GamingCheckServiceTests
{
    private static readonly DateTime Now = new(2026, 12, 21, 20, 0, 0);

    private static SystemTweakItem Tweak(string id, bool optimal, bool available = true) =>
        new() { Id = id, Name = id, IsOptimal = optimal, IsAvailable = available };

    private static SystemHardwareReport Healthy() => new()
    {
        Cpu = new CpuHardwareInfo { ModelName = "AMD Ryzen 7 9800X3D" },
        Ram = new RamHardwareInfo { TotalGigabytes = 31.8 },
        Displays = { new DisplayHardwareInfo { MonitorName = "AW3425DW", RefreshRateHz = 240, MaxRefreshRateHz = 240, AdapterLuid = 7 } },
        Drives = { new DriveStorageInfo { DriveLetter = "C:", TotalGigabytes = 1000, FreeGigabytes = 500, GameCount = 12 } },
        Gpus =
        {
            new GpuHardwareInfo { ModelName = "RTX 4080", IsDedicated = true, AdapterLuid = 7, PcieCurrentWidth = 16, PcieMaxWidth = 16, LargestBarBytes = 16L << 30, VramGigabytes = 16, Vendor = GpuVendor.Nvidia, DriverVersion = "610.10", DriverDateValue = Now.AddMonths(-1) },
            new GpuHardwareInfo { ModelName = "AMD Radeon Graphics", IsDedicated = false, AdapterLuid = 9, Vendor = GpuVendor.Amd },
        },
    };

    private static GamingCheckInputs HealthyInputs() => new()
    {
        Hardware = Healthy(), WindowsDriveLetter = "C:", Now = Now, Power = (false, false, false),
        Windows = new WindowsVersion(26200, 9800, "Professional", "25H2"),
        Tweaks = [Tweak("vrr_global", true), Tweak("windowed_opts", true), Tweak("core_isolation", false)],
        IntelApo = IntelApoState.NotNeeded, DriveHealth = [new("SSD", true)], HardwareErrors = [], ActiveAntivirus = ["Windows Defender"],
        SecureBootOn = true, RestartWaiting = false, Connection = ConnectionKind.Wired, BiosDate = new DateTime(2026, 3, 1), BackgroundApps = [], GSyncOn = true,
        MicrocodeRevision = 0x1, InstalledRamGb = 32, ControlledFolderAccessOn = false, Tpm2Present = true,
    };

    private static StutterCheckItem? Item(GamingCheckInputs inputs, string id) => GamingCheckService.Run(inputs).Items.SingleOrDefault(i => i.Id == id);

    [Fact]
    public void HealthyPc_IsAllFine()
    {
        var report = GamingCheckService.Run(HealthyInputs());
        Assert.Empty(report.Attention);
        // All 26 but Intel's stability fix, which an AMD PC has no use for.
        Assert.Equal(GamingCheckService.Checks.Count - 1, report.Items.Count);
        Assert.Equal("25 checks: all fine", report.Summary);
        Assert.StartsWith("Gaming Check, ", report.ToLines()[0]);
    }

    [Fact]
    public void APcThatCantBeRead_ShowsNoProblem() =>
        Assert.Empty(GamingCheckService.Run(new GamingCheckInputs { Hardware = new SystemHardwareReport() }).Attention);

    [Fact]
    public void EveryCheck_LivesInOneCard_AndItsRowsUseItsId()
    {
        var stutter = StutterCheckService.Checks.Select(c => c.Id).ToList();
        var gaming = GamingCheckService.Checks.Select(c => c.Id).ToList();
        Assert.Equal(18, stutter.Count);
        Assert.Equal(26, gaming.Count);
        Assert.Empty(stutter.Intersect(gaming));
        Assert.Equal(44, stutter.Concat(gaming).Distinct().Count());
        Assert.All(GamingCheckService.Run(HealthyInputs()).Items, i => Assert.Contains(i.Id, gaming));
    }

    [Fact]
    public void AnOffCheck_IsNotRunOrCounted_AndIsListedAsNotChecked()
    {
        var report = GamingCheckService.Run(new GamingCheckInputs
        {
            Hardware = new SystemHardwareReport(), SecureBootOn = false, RestartWaiting = false, TurnedOff = new HashSet<string> { "secure_boot", "gone_since" },
        });
        Assert.Equal("restart_waiting", Assert.Single(report.Items).Id);
        Assert.Equal("Secure Boot", Assert.Single(report.TurnedOff).Name);
        Assert.Equal("1 check: all fine", report.Summary);
        Assert.Equal("[NOT CHECKED] Secure Boot", report.ToLines()[^1]);
    }

    [Fact]
    public void EveryCheckOff_SaysSo()
    {
        var all = GamingCheckService.Checks.Select(c => c.Id).ToHashSet();
        Assert.Equal("Every check is turned off.", GamingCheckService.Run(new GamingCheckInputs { TurnedOff = all }).Summary);
    }

    [Theory]
    [InlineData(9, false, StutterVerdict.NeedsLook)] // the motherboard's port
    [InlineData(7, false, StutterVerdict.Fine)]
    [InlineData(9, true, null)]                      // a laptop's screen runs from the built-in graphics by design
    [InlineData(0, false, null)]
    [InlineData(55, false, null)]                    // a virtual display's adapter
    public void MainMonitor_IsJudgedOnDesktopsOnly(long luid, bool laptop, StutterVerdict? expected)
    {
        var hw = Healthy();
        hw.Displays[0].AdapterLuid = luid;
        Assert.Equal(expected, Item(new GamingCheckInputs { Hardware = hw, Power = (laptop, false, false) }, "main_monitor")?.Verdict);
    }

    [Fact]
    public void MainMonitor_GoesByThePlatformRole_NotABattery()
    {
        var hw = Healthy();
        hw.Displays[0].AdapterLuid = 9;
        // A desktop with a UPS on USB: Windows reports a battery, the firmware says desktop.
        Assert.Equal(StutterVerdict.NeedsLook, Item(new GamingCheckInputs { Hardware = hw, Power = (true, false, false), IsLaptop = false }, "main_monitor")?.Verdict);
        Assert.Null(Item(new GamingCheckInputs { Hardware = hw, Power = (false, false, false), IsLaptop = true }, "main_monitor"));
    }

    [Fact]
    public void ASecondMonitorOnTheMotherboard_IsLeftAlone()
    {
        var hw = Healthy();
        hw.Displays.Add(new DisplayHardwareInfo { IsPrimary = false, AdapterLuid = 9 });
        Assert.Equal(StutterVerdict.Fine, Item(new GamingCheckInputs { Hardware = hw, Power = (false, false, false) }, "main_monitor")!.Verdict);
    }

    [Theory]
    [InlineData(true, true, false, StutterVerdict.NeedsLook, "Running on battery")]
    [InlineData(true, true, true, StutterVerdict.NeedsLook, "Running on battery, with Energy Saver on")]
    [InlineData(false, false, true, StutterVerdict.NeedsLook, "Windows' Energy Saver is on")]
    [InlineData(true, false, false, StutterVerdict.Fine, "Plugged in, and Energy Saver is off")]
    [InlineData(false, false, false, StutterVerdict.Fine, "Energy Saver is off")]
    public void PowerSource(bool battery, bool onBattery, bool saver, StutterVerdict verdict, string title)
    {
        var item = Item(new GamingCheckInputs { Power = (battery, onBattery, saver) }, "power_source")!;
        Assert.Equal((verdict, title), (item.Verdict, item.Title));
    }

    [Fact]
    public void AFailingDrive_IsNamed()
    {
        var item = Item(new GamingCheckInputs { DriveHealth = [new("Good SSD", true), new("Old HDD", false)] }, "drive_health")!;
        Assert.Equal(StutterVerdict.NeedsLook, item.Verdict);
        Assert.Equal("Windows says Old HDD may be failing", item.Title);
    }

    [Theory]
    [InlineData(HardwareErrorKind.GraphicsDriverReset, 2, StutterVerdict.Fine)]
    [InlineData(HardwareErrorKind.GraphicsDriverReset, 3, StutterVerdict.NeedsLook)]
    [InlineData(HardwareErrorKind.Disk, 3, StutterVerdict.NeedsLook)]
    [InlineData(HardwareErrorKind.PciExpress, 19, StutterVerdict.Fine)]
    [InlineData(HardwareErrorKind.PciExpress, 20, StutterVerdict.NeedsLook)]
    public void HardwareErrors_CountOnlyWhenRepeated(HardwareErrorKind kind, int count, StutterVerdict expected) =>
        Assert.Equal(expected, Item(new GamingCheckInputs { HardwareErrors = [new(kind, count, Now)], Now = Now }, "hardware_errors")!.Verdict);

    [Fact]
    public void HardwareErrors_SayWhenTheLastWas()
    {
        var item = Item(new GamingCheckInputs { HardwareErrors = [new(HardwareErrorKind.Disk, 4, Now.AddDays(-1)), new(HardwareErrorKind.GraphicsDriverReset, 5, Now.AddDays(-3))], Now = Now }, "hardware_errors")!;
        Assert.Equal("The graphics driver has restarted 5 times this week", item.Title);
        Assert.Contains("The last was on Friday at", item.Detail);
        Assert.EndsWith("Windows logged other hardware errors too.", item.Detail);
    }

    [Theory]
    [InlineData("Intel Core i9-14900K", true)]
    [InlineData("13th Gen Intel(R) Core(TM) i7-13700", true)]
    [InlineData("Intel Core i9-13900KS", true)]
    [InlineData("Intel Core i5-13600KF", true)]
    [InlineData("Intel Core i5-13400F", false)]
    [InlineData("Intel Core i7-13700T", false)]
    [InlineData("Intel Core i9-13980HX", false)]
    [InlineData("Intel Core i7-1370P", false)]
    [InlineData("12th Gen Intel(R) Core(TM) i9-12900K", false)]
    [InlineData("AMD Ryzen 9 9950X3D", false)]
    public void IntelStability_CoversTheChipsIntelNamed(string cpu, bool applies) => Assert.Equal(applies, GamingCheckService.IsUnstableIntelCpu(cpu));

    [Theory]
    [InlineData(0x12Bu, StutterVerdict.Fine)]
    [InlineData(0x12Fu, StutterVerdict.Fine)]
    [InlineData(0x129u, StutterVerdict.NeedsLook)]
    [InlineData(0u, null)]
    public void IntelStability_ReadsTheMicrocode(uint revision, StutterVerdict? expected)
    {
        var hw = new SystemHardwareReport { Cpu = new CpuHardwareInfo { ModelName = "Intel Core i9-14900K" } };
        Assert.Equal(expected, Item(new GamingCheckInputs { Hardware = hw, MicrocodeRevision = revision }, "intel_stability")?.Verdict);
    }

    [Theory]
    [InlineData(new byte[] { 0x3A, 0, 0, 0 }, 0x3Au)]
    [InlineData(new byte[] { 0, 0, 0, 0, 0x2B, 0x01, 0, 0 }, 0x12Bu)]
    [InlineData(new byte[] { 0x2B, 0x01, 0, 0, 0, 0, 0, 0 }, 0x12Bu)]
    [InlineData(new byte[] { 1 }, 0u)]
    [InlineData(null, 0u)]
    public void Microcode_IsReadFromEitherShape(byte[]? value, uint expected) => Assert.Equal(expected, GamingProbes.ParseMicrocode(value));

    [Theory]
    [InlineData(26200, "Professional", StutterVerdict.Fine)]
    [InlineData(26300, "Core", StutterVerdict.Fine)] // newer than the list
    [InlineData(26100, "Professional", StutterVerdict.NeedsLook)]
    [InlineData(26100, "Enterprise", StutterVerdict.Fine)]
    [InlineData(26100, "Education", StutterVerdict.Fine)]
    [InlineData(26100, "ProfessionalEducation", StutterVerdict.NeedsLook)] // Pro Education keeps Home and Pro's dates
    [InlineData(22631, "Core", StutterVerdict.NeedsLook)]
    [InlineData(19045, "Core", StutterVerdict.NeedsLook)]
    [InlineData(19044, "Professional", StutterVerdict.NeedsLook)]
    [InlineData(19044, "EnterpriseS", null)]
    [InlineData(19044, "EnterpriseSN", null)] // LTSC N
    [InlineData(20348, "ServerStandard", null)]
    public void WindowsSupport(int build, string edition, StutterVerdict? expected) =>
        Assert.Equal(expected, Item(new GamingCheckInputs { Windows = new WindowsVersion(build, 1, edition, "X"), Now = Now }, "windows_support")?.Verdict);

    [Fact]
    public void Antivirus_TwoAtOnce_NeedALook()
    {
        Assert.Equal(StutterVerdict.Fine, Item(new GamingCheckInputs { ActiveAntivirus = [] }, "antivirus")!.Verdict);
        Assert.Equal("2 antivirus programs running: Avast and Norton", Item(new GamingCheckInputs { ActiveAntivirus = ["Avast", "Norton"] }, "antivirus")!.Title);
    }

    [Theory]
    [InlineData(0x61100u, true)]   // Defender on, up to date
    [InlineData(0x61110u, true)]   // on, definitions old
    [InlineData(393488u, false)]   // Defender switched off
    [InlineData(0x60100u, false)]
    [InlineData(0x62100u, false)]  // snoozed
    public void AntivirusState_IsReadFromItsDigit(uint state, bool on) => Assert.Equal(on, GamingProbes.IsAntivirusOn(state));

    [Fact]
    public void WorthKnowing_IsInfo_AndNeverAmber()
    {
        var hw = Healthy();
        hw.Ram.TotalGigabytes = 7.9;
        hw.Gpus[0].VramGigabytes = 8;
        hw.Gpus[0].DriverDateValue = Now.AddMonths(-7);
        var report = GamingCheckService.Run(new GamingCheckInputs
        {
            Hardware = hw, Now = Now, SecureBootOn = false, RestartWaiting = true, Connection = ConnectionKind.WiFi, BiosDate = new DateTime(2021, 6, 1),
            BackgroundApps = ["Corsair iCUE", "OneDrive"], DocumentsInOneDrive = true, GSyncOn = false, Tweaks = [Tweak("core_isolation", true)],
        });
        Assert.Equal(["core_isolation", "secure_boot", "restart_waiting", "connection", "driver_age", "ryzen_bios", "memory_size", "background_apps", "gsync"],
            report.Attention.Select(i => i.Id));
        Assert.Equal(9, report.InfoCount);
        Assert.Contains("OneDrive also syncs your Documents", report.Items.Single(i => i.Id == "background_apps").Detail);
        Assert.Equal("This PC has 8 GB of memory and 8 GB of video memory", report.Items.Single(i => i.Id == "memory_size").Title);
    }

    [Fact]
    public void TheTwoTweaks_AreFixItRows_AndLeftOutWhereUnsupported()
    {
        var on = Item(new GamingCheckInputs { Tweaks = [Tweak("vrr_global", false)] }, "vrr_global")!;
        Assert.Equal((StutterVerdict.CanFix, StutterAction.ApplyTweak, "vrr_global"), (on.Verdict, on.Action, on.ActionArg));
        Assert.Null(Item(new GamingCheckInputs { Tweaks = [Tweak("vrr_global", false, available: false)] }, "vrr_global"));
    }

    [Theory]
    [InlineData(NetworkInterfaceType.Ethernet, "Intel(R) Ethernet Controller I225-V", ConnectionKind.Wired)]
    [InlineData(NetworkInterfaceType.Wireless80211, "Intel(R) Wi-Fi 6E AX211", ConnectionKind.WiFi)]
    [InlineData(NetworkInterfaceType.Ethernet, "TAP-Windows Adapter V9", ConnectionKind.Vpn)]
    [InlineData((NetworkInterfaceType)53, "Tailscale Tunnel", ConnectionKind.Vpn)]
    [InlineData(NetworkInterfaceType.Ppp, "Work", ConnectionKind.Vpn)]
    [InlineData((NetworkInterfaceType)53, "Something", ConnectionKind.Unknown)]
    public void Connection_IsReadFromTheAdapter(NetworkInterfaceType type, string description, ConnectionKind expected) =>
        Assert.Equal(expected, GamingProbes.KindOf(type, description));

    [Theory]
    [InlineData(@"C:\Users\a\OneDrive\Documents", true)]
    [InlineData(@"C:\Users\a\OneDrive - Contoso\Documents", true)]
    [InlineData(@"C:\Users\a\Documents", false)]
    [InlineData(@"D:\OneDriveOld\Documents", false)]
    public void DocumentsInOneDrive(string path, bool expected) => Assert.Equal(expected, GamingProbes.IsInOneDrive(path));

    [Fact]
    public void AnAppWithTwoProcesses_IsNamedOnce()
    {
        var running = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "armourycrate", "ArmouryCrate.Service", "explorer" };
        Assert.Equal(["Armoury Crate"], GamingProbes.NamesOf(GamingProbes.BackgroundApps, running));
        Assert.Null(GamingProbes.NamesOf(GamingProbes.BackgroundApps, null));
    }

    [Fact]
    public void TheLiveReads_NeverThrow()
    {
        _ = GamingProbes.HardwareErrors();
        _ = GamingProbes.Connection();
        _ = GamingProbes.BiosDate();
        _ = GamingProbes.SecureBootOn();
        Assert.True(GamingProbes.Windows() is { Build: > 10000 });
        Assert.NotEmpty(GamingProbes.RunningProcesses()!);
    }

    [Fact]
    public void StutterChecksFootnote_NamesWhatFeelsLikeStutter()
    {
        var hw = Healthy();
        hw.Displays[0].RefreshRateHz = 60;
        hw.Drives[0].FreeGigabytes = 5;
        Assert.Equal("Gaming Check also found something that can feel like stutter: a drive is nearly full and a display is below its fastest rate.",
            GamingCheckService.FeelsLikeStutter(GamingCheckService.Run(new GamingCheckInputs { Hardware = hw, WindowsDriveLetter = "C:" }).Items));
        Assert.Null(GamingCheckService.FeelsLikeStutter(GamingCheckService.Run(HealthyInputs()).Items));
    }

    [Fact]
    public void ItsHelpPages_Exist()
    {
        Assert.True(HelpContentService.HasTopic(GamingCheckService.HelpTopic));
        var item = Item(new GamingCheckInputs { IntelApo = IntelApoState.Missing }, "intel_apo")!;
        Assert.True(HelpContentService.HasTopic(item.ActionArg));
    }

    [Theory]
    [InlineData(32, 31.8, StutterVerdict.Fine)]      // the usual rounding
    [InlineData(32, 29.9, StutterVerdict.Fine)]      // built-in graphics' share
    [InlineData(16, 13.9, StutterVerdict.Fine)]      // 2 GB to an APU's graphics is under 3 GB
    [InlineData(32, 23.9, StutterVerdict.NeedsLook)] // a stick not seen
    [InlineData(64, 47.8, StutterVerdict.NeedsLook)]
    public void ReservedMemory_FlagsSeveralGbHeldBack_NotBuiltInGraphicsShare(double installed, double usable, StutterVerdict expected)
    {
        var inputs = HealthyInputs();
        inputs.Hardware!.Ram.TotalGigabytes = usable;
        Assert.Equal(expected, Item(new GamingCheckInputs { Hardware = inputs.Hardware, InstalledRamGb = installed }, "reserved_memory")!.Verdict);
    }

    [Fact]
    public void ReservedMemory_LeavesOutWhatBuiltInGraphicsKeeps()
    {
        // A handheld with 16 GB, 8 GB of it set aside for its graphics.
        var hw = HealthyInputs().Hardware!;
        hw.Ram.TotalGigabytes = 7.4;
        var graphics = hw.Gpus.Single(g => !g.IsDedicated);
        graphics.VramGigabytes = 8;
        Assert.Equal(StutterVerdict.Fine, Item(new GamingCheckInputs { Hardware = hw, InstalledRamGb = 16 }, "reserved_memory")!.Verdict);
        graphics.VramGigabytes = 0;
        Assert.Equal(StutterVerdict.NeedsLook, Item(new GamingCheckInputs { Hardware = hw, InstalledRamGb = 16 }, "reserved_memory")!.Verdict);
    }

    [Fact]
    public void ControlledFolderAccess_NeedsALookWhenOn_AndIsSkippedUnderAnotherAntivirus()
    {
        var on = Item(new GamingCheckInputs { ControlledFolderAccessOn = true, ActiveAntivirus = ["Windows Defender"] }, "folder_access")!;
        Assert.Equal((StutterVerdict.NeedsLook, "windowsdefender://ransomwareprotection"), (on.Verdict, on.ActionArg));
        Assert.Equal(StutterVerdict.Fine, Item(new GamingCheckInputs { ControlledFolderAccessOn = false }, "folder_access")!.Verdict);
        Assert.Null(Item(new GamingCheckInputs { ControlledFolderAccessOn = true, ActiveAntivirus = ["Norton 360"] }, "folder_access"));
    }

    [Fact]
    public void Tpm_IsOnlyWorthKnowingWhenMissing()
    {
        Assert.Equal(StutterVerdict.Info, Item(new GamingCheckInputs { Tpm2Present = false }, "tpm")!.Verdict);
        Assert.Equal(StutterVerdict.Fine, Item(new GamingCheckInputs { Tpm2Present = true }, "tpm")!.Verdict);
        Assert.Null(Item(new GamingCheckInputs(), "tpm"));
    }
}
