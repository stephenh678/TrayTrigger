using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;
using TrayTrigger.Models;

namespace TrayTrigger.Services;

/// <summary>What Windows says about one drive's health (its own reading of the drive's self-check), and the letters on it ("C:", "D:").</summary>
public sealed record DriveHealthState(string Name, bool IsHealthy)
{
    public IReadOnlyList<string> Letters { get; init; } = [];
}

public enum HardwareErrorKind { GraphicsDriverReset, Disk, PciExpress }

/// <summary>One kind of hardware error in Windows' System log over the last week: how many, and when the last one was.
/// Drive errors also say how many were on each drive letter, where Windows named the disk.</summary>
public sealed record HardwareErrorState(HardwareErrorKind Kind, int Count, DateTime LastAt)
{
    public IReadOnlyDictionary<string, int> ByLetter { get; init; } = new Dictionary<string, int>();
}

/// <summary>The drive a game is installed on, for Game Details: what it is ("D: · HDD · 12 GB free") and what the drive checks found wrong with it.</summary>
public sealed record GameDriveState(string Letter, string Facts, IReadOnlyList<string> Problems)
{
    public bool HasProblem => Problems.Count > 0;
}

public enum ConnectionKind { Unknown, Wired, WiFi, Vpn }

/// <summary>Everything a Gaming Check reads, gathered first so the check itself is a pure function (and testable). Null is "couldn't tell", and leaves the check out.</summary>
public sealed class GamingCheckInputs
{
    public SystemHardwareReport? Hardware { get; init; }
    /// <summary>"C:", the drive Windows is on; its free space matters for the pagefile and shader caches.</summary>
    public string WindowsDriveLetter { get; init; } = "";
    public IReadOnlyList<SystemTweakItem> Tweaks { get; init; } = [];
    public IntelApoState IntelApo { get; init; } = IntelApoState.Unknown;
    public WindowsVersion? Windows { get; init; }
    public (bool HasBattery, bool OnBattery, bool EnergySaverOn)? Power { get; init; }
    /// <summary>A laptop, tablet or handheld by the platform role its firmware reports (SystemInfoService.IsLaptop); null
    /// leaves it to whether <see cref="Power"/> has a battery, which a UPS on USB also gives a desktop.</summary>
    public bool? IsLaptop { get; init; }
    public IReadOnlyList<DriveHealthState>? DriveHealth { get; init; }
    public IReadOnlyList<HardwareErrorState>? HardwareErrors { get; init; }
    /// <summary>The CPU's microcode revision as Windows loaded it; 0 when unknown.</summary>
    public uint MicrocodeRevision { get; init; }
    /// <summary>The antivirus programs Windows says are switched on.</summary>
    public IReadOnlyList<string>? ActiveAntivirus { get; init; }
    public bool? SecureBootOn { get; init; }
    public bool? RestartWaiting { get; init; }
    public ConnectionKind Connection { get; init; }
    public DateTime? BiosDate { get; init; }
    /// <summary>Lighting, sound-effect and cloud apps running now, by display name.</summary>
    public IReadOnlyList<string>? BackgroundApps { get; init; }
    /// <summary>The Documents folder, where many games save, is inside OneDrive's folder.</summary>
    public bool DocumentsInOneDrive { get; init; }
    /// <summary>The NVIDIA driver's global G-Sync switch; null when nothing is set or there is no NVIDIA driver.</summary>
    public bool? GSyncOn { get; init; }
    /// <summary>The memory installed, from the modules (32 for 32 GB); 0 when unknown. Hardware.Ram is what Windows can use.</summary>
    public double InstalledRamGb { get; init; }
    public bool? ControlledFolderAccessOn { get; init; }
    /// <summary>True with a TPM 2.0, false with none or an older one.</summary>
    public bool? Tpm2Present { get; init; }
    public DateTime Now { get; init; } = DateTime.Now;
    /// <summary>The ids of the checks the user turned off.</summary>
    public IReadOnlySet<string> TurnedOff { get; init; } = new HashSet<string>();
}

/// <summary>
/// Gaming Check: whether this PC is set up right for games. The other half of <see cref="StutterCheckService"/>, with the same
/// rows, verdicts and rules: it only reports, Fix it applies one of the System page's own tweaks, and a check this PC gives
/// nothing to judge by is left out, not failed. A check whose main effect is hitching belongs there; any other belongs here.
/// </summary>
public static class GamingCheckService
{
    public const string HelpTopic = "tweaks/gaming_check";

    /// <summary>Every check, in the order the card lists them. A check's id is its row's id.</summary>
    private static readonly (CheckInfo Info, Action<GamingCheckInputs, List<StutterCheckItem>> Look)[] AllChecks =
    [
        (new("drive_space", "Drive space"), DriveSpace),
        (new("refresh_rate", "Monitor refresh rate"), Displays),
        (new("main_monitor", "Main monitor's connection"), MainMonitor),
        (new("pcie_lanes", "PCIe lanes"), Pcie),
        (new("rebar", "Resizable BAR"), ResizableBar),
        (new("power_source", "Battery and Energy Saver"), PowerSource),
        (new("reserved_memory", "Memory Windows can use"), ReservedMemory),
        (new("drive_health", "Drive health"), DriveHealth),
        (new("hardware_errors", "Hardware errors"), HardwareErrors),
        (new("intel_stability", "Intel stability fix"), IntelStability),
        (new("windows_support", "Windows still supported"), WindowsSupport),
        (new("antivirus", "Antivirus programs"), Antivirus),
        (new("folder_access", "Controlled folder access"), FolderAccess),
        (new("vrr_global", "Variable refresh rate"), (inputs, items) => StutterCheckService.Tweak(inputs.Tweaks, items, "vrr_global",
            "Windows' variable refresh rate is on", "Windows' variable refresh rate is off",
            "It lets your monitor match its refresh to the game's frame rate in games that don't do it themselves. Fix it applies the Variable Refresh Rate tweak.")),
        (new("windowed_opts", "Windowed game optimizations"), (inputs, items) => StutterCheckService.Tweak(inputs.Tweaks, items, "windowed_opts",
            "Optimizations for windowed games are on", "Optimizations for windowed games are off",
            "Older games in a window or borderless get lower latency, and variable refresh can work in them. Fix it applies the Optimizations for Windowed Games tweak.")),
        (new("intel_apo", "Intel Application Optimization"), IntelApo),
        (new("core_isolation", "Core Isolation"), CoreIsolation),
        (new("secure_boot", "Secure Boot"), SecureBoot),
        (new("tpm", "TPM 2.0"), Tpm),
        (new("restart_waiting", "Windows waiting to restart"), RestartWaiting),
        (new("connection", "Wi-Fi and VPN"), Connection),
        (new("driver_age", "Graphics driver age"), DriverAge),
        (new("ryzen_bios", "Ryzen BIOS age"), RyzenBios),
        (new("memory_size", "Memory and video memory size"), MemorySize),
        (new("background_apps", "Background apps"), BackgroundApps),
        (new("gsync", "G-Sync"), GSync),
    ];

    public static IReadOnlyList<CheckInfo> Checks { get; } = AllChecks.Select(c => c.Info).ToList();

    public static StutterCheckReport Run(GamingCheckInputs inputs, DateTime? now = null, TimeSpan? took = null)
    {
        var items = new List<StutterCheckItem>();
        foreach (var (info, look) in AllChecks)
            if (!inputs.TurnedOff.Contains(info.Id)) look(inputs, items);
        return new StutterCheckReport(items, now ?? DateTime.Now, took ?? TimeSpan.Zero, "Gaming Check",
            Checks.Where(c => inputs.TurnedOff.Contains(c.Id)).ToList());
    }

    /// <summary>What Stutter Check's footnote says when this check found something that can feel like stutter; null when nothing did.</summary>
    public static string? FeelsLikeStutter(IEnumerable<StutterCheckItem> found)
    {
        var causes = found.Where(i => i.Verdict == StutterVerdict.NeedsLook).Select(i => i.Id switch
        {
            "refresh_rate" => "a display is below its fastest rate",
            "drive_space" => "a drive is nearly full",
            "power_source" => "the PC is saving power",
            _ => null,
        }).OfType<string>().ToList();
        return causes.Count == 0 ? null : $"Gaming Check also found something that can feel like stutter: {EnglishText.JoinList(causes)}.";
    }

    private static void Displays(GamingCheckInputs inputs, List<StutterCheckItem> items)
    {
        var displays = inputs.Hardware?.Displays;
        if (displays == null || displays.Count == 0) return;
        var slow = displays.Where(d => d.IsBelowMaxRefresh).ToList();
        if (slow.Count == 0)
        {
            items.Add(new("refresh_rate", displays.Count == 1 ? $"{displays[0].Title} is at its fastest refresh rate" : "Every display is at its fastest refresh rate", "", StutterVerdict.Fine));
            return;
        }
        var d = slow[0];
        items.Add(new("refresh_rate", $"{d.Title} is running at {d.RefreshRateHz} Hz, offers {d.MaxRefreshRateHz} Hz",
            "A driver update or a new cable can leave a monitor at a lower rate than it offers. Windows lets you set it under Display > Advanced display." + (slow.Count > 1 ? $" {EnglishText.Count(slow.Count - 1, "more display")} {(slow.Count == 2 ? "is" : "are")} below their best too." : ""),
            StutterVerdict.NeedsLook, StutterAction.OpenSetting, "Open Display Settings", "ms-settings:display-advanced"));
    }

    /// <summary>Under 10 % or 20 GB free on a drive that holds games or Windows: shader caches, the pagefile and patches all need room.</summary>
    private static void DriveSpace(GamingCheckInputs inputs, List<StutterCheckItem> items)
    {
        var drives = inputs.Hardware?.Drives.Where(d => d.TotalGigabytes > 0).ToList();
        if (drives == null || drives.Count == 0) return;
        var matters = drives.Where(d => d.GameCount > 0 || d.DriveLetter.Equals(inputs.WindowsDriveLetter, StringComparison.OrdinalIgnoreCase)).ToList();
        if (matters.Count == 0) return;
        var full = matters.Where(IsNearlyFull).ToList();
        if (full.Count == 0)
        {
            items.Add(new("drive_space", matters.Count == 1 ? $"{matters[0].DriveLetter} has room to spare" : "Every game and Windows drive has room to spare", "", StutterVerdict.Fine));
            return;
        }
        var d = full[0];
        string what = d.DriveLetter.Equals(inputs.WindowsDriveLetter, StringComparison.OrdinalIgnoreCase) ? "the Windows drive" : "a game drive";
        items.Add(new("drive_space", $"{d.DriveLetter} is nearly full: {d.FreeGigabytes:0} GB of {d.TotalGigabytes:0} GB free",
            $"That's {what}. Shader caches, the pagefile and game patches all write there, and a drive this full makes an SSD slower and leaves Windows juggling. Free up 10 % or so: Settings > System > Storage shows what's taking the space." + (full.Count > 1 ? $" {EnglishText.Count(full.Count - 1, "more drive")} {(full.Count == 2 ? "is" : "are")} nearly full too." : ""),
            StutterVerdict.NeedsLook, StutterAction.OpenSetting, "Open Storage Settings", "ms-settings:storagesense"));
    }

    private static void Pcie(GamingCheckInputs inputs, List<StutterCheckItem> items)
    {
        var gpus = inputs.Hardware?.Gpus.Where(g => g.IsDedicated && g.HasPcieLink).ToList();
        if (gpus == null || gpus.Count == 0) return;
        var narrow = gpus.FirstOrDefault(g => g.IsPcieNarrowed);
        if (narrow == null)
        {
            items.Add(new("pcie_lanes", $"{gpus[0].ModelName} has all the PCIe lanes it supports", "", StutterVerdict.Fine));
            return;
        }
        items.Add(new("pcie_lanes", $"{narrow.ModelName} is on x{narrow.PcieCurrentWidth} of its x{narrow.PcieMaxWidth} lanes", narrow.PcieWarning, StutterVerdict.NeedsLook));
    }

    private static void ResizableBar(GamingCheckInputs inputs, List<StutterCheckItem> items)
    {
        var gpus = inputs.Hardware?.Gpus.Where(g => g.ResizableBarEnabled != null).ToList();
        if (gpus == null || gpus.Count == 0) return;
        var off = gpus.FirstOrDefault(g => g.ResizableBarEnabled == false);
        if (off == null)
        {
            items.Add(new("rebar", "Resizable BAR is on", "", StutterVerdict.Fine));
            return;
        }
        items.Add(new("rebar", $"Resizable BAR is off for {off.ModelName}", off.ResizableBarWarning, StutterVerdict.NeedsLook));
    }

    private static void CoreIsolation(GamingCheckInputs inputs, List<StutterCheckItem> items)
    {
        var tweak = inputs.Tweaks.FirstOrDefault(t => t.Id == "core_isolation");
        if (tweak == null || !tweak.IsAvailable) return;
        items.Add(tweak.IsOptimal
            ? new("core_isolation", "Core Isolation (Memory Integrity) is on",
                "Costs roughly 3 to 8 % in some games, but it is a real security boundary and Riot Vanguard wants it on. TrayTrigger never changes it; weigh it yourself in Windows Security.",
                StutterVerdict.Info, StutterAction.OpenSetting, "Open Core Isolation", "windowsdefender://coreisolation")
            : new("core_isolation", "Core Isolation (Memory Integrity) is off", "", StutterVerdict.Fine));
    }

    private static void IntelApo(GamingCheckInputs inputs, List<StutterCheckItem> items)
    {
        switch (inputs.IntelApo)
        {
            case IntelApoState.NotNeeded:
                items.Add(new("intel_apo", "Intel Application Optimization isn't needed on this CPU", "", StutterVerdict.Fine));
                break;
            case IntelApoState.Present:
                items.Add(new("intel_apo", "Intel Application Optimization is installed", "", StutterVerdict.Fine));
                break;
            case IntelApoState.Missing:
                items.Add(new("intel_apo", "Intel Application Optimization isn't installed",
                    "This CPU supports Intel's APO, which steers a game's threads to the right cores and is worth double-digit gains in the games Intel has profiled. It's a free app from the Microsoft Store that needs the Intel Dynamic Tuning driver.",
                    StutterVerdict.NeedsLook, StutterAction.HelpTopic, "Here's how", "tweaks/stutter_apo"));
                break;
        }
    }

    /// <summary>
    /// The main monitor plugged into the motherboard while a graphics card sits idle. Desktops only: a laptop's panel runs from
    /// the built-in graphics by design. Second monitors are left alone; some people plug them there on purpose.
    /// </summary>
    private static void MainMonitor(GamingCheckInputs inputs, List<StutterCheckItem> items)
    {
        if (inputs.Hardware is not { } hw || (inputs.IsLaptop ?? inputs.Power?.HasBattery) is not false) return;
        var card = hw.Gpus.FirstOrDefault(g => g.IsDedicated);
        var main = hw.Displays.FirstOrDefault(d => d.IsPrimary);
        if (card == null || main == null || main.AdapterLuid == 0) return;
        var drivenBy = hw.Gpus.FirstOrDefault(g => g.AdapterLuid == main.AdapterLuid);
        if (drivenBy == null) return;
        items.Add(drivenBy.IsDedicated
            ? new("main_monitor", "Your main monitor is plugged into the graphics card", "", StutterVerdict.Fine)
            : new("main_monitor", "Your main monitor is plugged into the motherboard",
                $"It's running from {drivenBy.ModelName}, not {card.ModelName}, so every frame is copied across and some games may use the slower one. Move the cable to a port on the graphics card, lower down on the back of the PC.",
                StutterVerdict.NeedsLook));
    }

    private static void PowerSource(GamingCheckInputs inputs, List<StutterCheckItem> items)
    {
        if (inputs.Power is not { } power) return;
        if (power.OnBattery)
        {
            items.Add(new("power_source", power.EnergySaverOn ? "Running on battery, with Energy Saver on" : "Running on battery",
                "Laptops hold the processor and graphics card well back on battery. Plug in before you play.",
                StutterVerdict.NeedsLook, StutterAction.OpenSetting, "Open Power Settings", "ms-settings:powersleep"));
        }
        else if (power.EnergySaverOn)
        {
            items.Add(new("power_source", "Windows' Energy Saver is on",
                "It holds the PC's speed back to save power, plugged in or not. Turn it off before you play.",
                StutterVerdict.NeedsLook, StutterAction.OpenSetting, "Open Power Settings", "ms-settings:powersleep"));
        }
        else
        {
            items.Add(new("power_source", power.HasBattery ? "Plugged in, and Energy Saver is off" : "Energy Saver is off", "", StutterVerdict.Fine));
        }
    }

    private static void DriveHealth(GamingCheckInputs inputs, List<StutterCheckItem> items)
    {
        if (inputs.DriveHealth is not { Count: > 0 } drives) return;
        var bad = drives.Where(d => !d.IsHealthy).Select(d => d.Name).ToList();
        items.Add(bad.Count == 0
            ? new("drive_health", drives.Count == 1 ? "Windows reports the drive as healthy" : "Windows reports every drive as healthy", "", StutterVerdict.Fine)
            : new("drive_health", $"Windows says {EnglishText.JoinList(bad)} may be failing",
                "The drive's own self-check reports a problem. Back up what matters on it, your saves first, and plan to replace it.",
                StutterVerdict.NeedsLook, StutterAction.OpenSetting, "Open Disk Settings", "ms-settings:disksandvolumes"));
    }

    /// <summary>How many of one kind in a week make a pattern. One is a blip; corrected PCI Express errors come in bursts on healthy PCs, so they need more.</summary>
    internal static int ErrorsThatMatter(HardwareErrorKind kind) => kind == HardwareErrorKind.PciExpress ? 20 : 3;

    private static void HardwareErrors(GamingCheckInputs inputs, List<StutterCheckItem> items)
    {
        if (inputs.HardwareErrors is not { } errors) return;
        var repeated = errors.Where(e => e.Count >= ErrorsThatMatter(e.Kind)).OrderBy(e => e.Kind).ToList();
        if (repeated.Count == 0)
        {
            items.Add(new("hardware_errors", "No repeated hardware errors in the last week", "", StutterVerdict.Fine));
            return;
        }
        var worst = repeated[0];
        (string title, string detail) = worst.Kind switch
        {
            HardwareErrorKind.GraphicsDriverReset => ($"The graphics driver has restarted {worst.Count} times this week",
                "Windows restarts it when it stops answering, which freezes or closes a game. An overclock or undervolt, an old driver, heat or a loose power cable are the usual causes."),
            HardwareErrorKind.Disk => ($"Windows logged {worst.Count} drive errors this week",
                "A drive was slow to answer or has a bad spot, which freezes a game while it loads. Back up what matters, then check the drive's cable."),
            _ => ($"Windows logged {worst.Count} PCI Express errors this week",
                "Something in a PCI Express slot, often the graphics card or an SSD, keeps having to resend data. Reseat it, take out any riser cable, and look for a BIOS update."),
        };
        string more = repeated.Count > 1 ? " Windows logged other hardware errors too." : "";
        items.Add(new("hardware_errors", title, $"{detail} The last was {WhenText(worst.LastAt, inputs.Now)}.{more}",
            StutterVerdict.NeedsLook, StutterAction.OpenSetting, "Open Event Viewer", "eventvwr.msc"));
    }

    private static string WhenText(DateTime at, DateTime now) =>
        at.Date == now.Date ? $"today at {at:t}"
        : at.Date == now.Date.AddDays(-1) ? $"yesterday at {at:t}"
        : $"on {at.ToString("dddd", CultureInfo.InvariantCulture)} at {at:t}";

    /// <summary>
    /// The drive checks for one game's drive: on a hard drive (Stutter Check's), nearly full, failing, and repeated
    /// drive errors (Gaming Check's), each only while its check is on. Null when the drive isn't in the last run.
    /// </summary>
    public static GameDriveState? GameDrive(string? letter, GamingCheckInputs? inputs, IReadOnlySet<string> off)
    {
        if (string.IsNullOrEmpty(letter) || inputs?.Hardware is not { } hardware) return null;
        var drive = hardware.Drives.FirstOrDefault(d => d.DriveLetter.Equals(letter, StringComparison.OrdinalIgnoreCase));
        if (drive == null || drive.TotalGigabytes <= 0) return null;
        bool hdd = drive.MediaTypeDisplay == "HDD";
        string kind = hdd ? "hard drive" : drive.MediaTypeDisplay == "SSD" ? "SSD" : "";
        string facts = string.Join(" · ", new[] { drive.DriveLetter, kind, $"{SystemRequirements.FormatGb(drive.FreeGigabytes)} free" }.Where(p => p.Length > 0));

        var problems = new List<string>();
        if (hdd && !off.Contains("hdd_games")) problems.Add("Installed on a hard drive");
        if (!off.Contains("drive_space") && IsNearlyFull(drive)) problems.Add($"{drive.DriveLetter} is nearly full");
        if (!off.Contains("drive_health") && inputs.DriveHealth?.FirstOrDefault(h => h.Letters.Contains(drive.DriveLetter, StringComparer.OrdinalIgnoreCase)) is { IsHealthy: false })
            problems.Add($"Windows says {drive.DriveLetter} may be failing");
        if (!off.Contains("hardware_errors") && inputs.HardwareErrors?.FirstOrDefault(e => e.Kind == HardwareErrorKind.Disk) is { } disk
            && disk.ByLetter.TryGetValue(drive.DriveLetter.ToUpperInvariant(), out int count) && count >= ErrorsThatMatter(HardwareErrorKind.Disk))
            problems.Add($"{drive.DriveLetter} logged {count} drive errors this week");
        return new GameDriveState(drive.DriveLetter, facts, problems);
    }

    /// <summary>Under 20 GB or 10 % free: the drive-space check's rule.</summary>
    internal static bool IsNearlyFull(DriveStorageInfo d) => d.FreeGigabytes < 20 || d.FreeGigabytes / d.TotalGigabytes < 0.10;

    /// <summary>The 13th and 14th-gen desktop chips Intel named: every i7 and i9 but the 35 W T ones, and the i5 K parts.</summary>
    private static readonly Regex UnstableIntel = new(@"\bi(?:[79]-1[34]\d{3}(?:KF|KS|K|F)?|5-1[34]600(?:KF|K))(?![A-Za-z0-9])", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    internal static bool IsUnstableIntelCpu(string? cpu) => UnstableIntel.IsMatch(cpu ?? "");
    /// <summary>Intel's last fix for the raised voltage that wears these chips out.</summary>
    internal const uint StableMicrocode = 0x12B;

    private static void IntelStability(GamingCheckInputs inputs, List<StutterCheckItem> items)
    {
        if (inputs.MicrocodeRevision == 0 || !IsUnstableIntelCpu(inputs.Hardware?.Cpu.ModelName)) return;
        items.Add(inputs.MicrocodeRevision >= StableMicrocode
            ? new("intel_stability", "Intel's stability fix is installed", "", StutterVerdict.Fine)
            : new("intel_stability", "This processor doesn't have Intel's stability fix",
                "13th and 14th-gen Core chips like this one can wear out from too much voltage, and games then crash for no clear reason. A BIOS update from the motherboard's maker brings the fix (microcode 0x12B or newer). It can't repair a chip that already crashes; Intel extended the warranty on those.",
                StutterVerdict.NeedsLook));
    }

    /// <summary>When Microsoft stops updating each version: for Home and Pro, and for Enterprise and Education.</summary>
    private static readonly Dictionary<int, (DateTime Home, DateTime Enterprise)> SupportEnds = new()
    {
        [19045] = (new(2026, 10, 13), new(2028, 10, 10)), // Windows 10 22H2, to the end of the extra updates Microsoft offered
        [22000] = (new(2023, 10, 10), new(2024, 10, 8)),
        [22621] = (new(2024, 10, 8), new(2025, 10, 14)),
        [22631] = (new(2025, 11, 11), new(2026, 11, 10)),
        [26100] = (new(2026, 10, 13), new(2027, 10, 12)),
        [26200] = (new(2027, 10, 12), new(2028, 10, 10)),
    };

    private static void WindowsSupport(GamingCheckInputs inputs, List<StutterCheckItem> items)
    {
        if (inputs.Windows is not { Build: > 0 } windows) return;
        // LTSC editions (EnterpriseS, EnterpriseSN, IoTEnterpriseS) and servers have dates of their own.
        if (windows.Edition.Contains("EnterpriseS", StringComparison.Ordinal) || windows.Edition.Contains("Server", StringComparison.OrdinalIgnoreCase)) return;
        // Every Windows 10 before 22H2 ended before it did. A build newer than the list is supported.
        (DateTime Home, DateTime Enterprise) ends =
            windows.Build < 19045 ? (new(2024, 6, 11), new(2024, 6, 11))
            : SupportEnds.TryGetValue(windows.Build, out var known) ? known
            : (DateTime.MaxValue, DateTime.MaxValue);
        // Pro Education and Pro for Workstations keep Home and Pro's dates.
        bool enterprise = !windows.Edition.StartsWith("Professional", StringComparison.OrdinalIgnoreCase)
            && (windows.Edition.Contains("Enterprise", StringComparison.OrdinalIgnoreCase) || windows.Edition.Contains("Education", StringComparison.OrdinalIgnoreCase));
        string name = $"Windows {(windows.Build >= 22000 ? "11" : "10")} {windows.DisplayVersion}".TrimEnd();
        items.Add(inputs.Now.Date <= (enterprise ? ends.Enterprise : ends.Home)
            ? new("windows_support", $"{name} still gets updates", "", StutterVerdict.Fine)
            : new("windows_support", $"{name} is out of support",
                "Microsoft no longer fixes problems or security holes in this version, and new games and drivers move on from it. Windows Update offers the next version if this PC can run it.",
                StutterVerdict.NeedsLook, StutterAction.OpenSetting, "Open Windows Update", "ms-settings:windowsupdate"));
    }

    private static void Antivirus(GamingCheckInputs inputs, List<StutterCheckItem> items)
    {
        if (inputs.ActiveAntivirus is not { } active) return;
        items.Add(active.Count < 2
            ? new("antivirus", "No antivirus programs competing", "", StutterVerdict.Fine)
            : new("antivirus", $"{EnglishText.Count(active.Count, "antivirus program")} running: {EnglishText.JoinList(active)}",
                "Each one scans every file a game opens, so loading is slower and they can block each other. Keep one and uninstall the rest.",
                StutterVerdict.NeedsLook, StutterAction.OpenSetting, "Open Installed Apps", "ms-settings:appsfeatures"));
    }

    private static void SecureBoot(GamingCheckInputs inputs, List<StutterCheckItem> items)
    {
        if (inputs.SecureBootOn is not { } on) return;
        items.Add(on
            ? new("secure_boot", "Secure Boot is on", "", StutterVerdict.Fine)
            : new("secure_boot", "Secure Boot is off",
                "Some games with anti-cheat, Battlefield 6 for one, won't start without it. It's a BIOS setting; if your games run, there's nothing to do.",
                StutterVerdict.Info));
    }

    private static void RestartWaiting(GamingCheckInputs inputs, List<StutterCheckItem> items)
    {
        if (inputs.RestartWaiting is not { } waiting) return;
        items.Add(waiting
            ? new("restart_waiting", "Windows is waiting to restart",
                "An update needs a restart to finish. Restart when it suits you, so Windows doesn't pick its own time.",
                StutterVerdict.Info, StutterAction.OpenSetting, "Open Windows Update", "ms-settings:windowsupdate")
            : new("restart_waiting", "No Windows restart is waiting", "", StutterVerdict.Fine));
    }

    private static void Connection(GamingCheckInputs inputs, List<StutterCheckItem> items)
    {
        if (inputs.Connection == ConnectionKind.Unknown) return;
        items.Add(inputs.Connection switch
        {
            ConnectionKind.Vpn => new("connection", "The internet goes through a VPN",
                "A VPN adds a stop on the way to the game's server, so online games can respond later. Turn it off to play if you don't need it.", StutterVerdict.Info),
            ConnectionKind.WiFi => new("connection", "This PC is on Wi-Fi",
                "Fine for most games. If an online game skips or lags, try a network cable before anything else.", StutterVerdict.Info),
            _ => new("connection", "On a wired connection, with no VPN", "", StutterVerdict.Fine),
        });
    }

    private static void DriverAge(GamingCheckInputs inputs, List<StutterCheckItem> items)
    {
        var gpu = inputs.Hardware?.Gpus.FirstOrDefault(g => g.IsDedicated && g.DriverDateValue != null);
        if (gpu?.DriverDateValue is not { } date) return;
        items.Add(date >= inputs.Now.AddMonths(-6)
            ? new("driver_age", "The graphics driver is recent", "", StutterVerdict.Fine)
            : new("driver_age", $"The graphics driver is from {MonthText(date)}",
                $"{gpu.ModelName} has driver {gpu.DriverVersion}. New games often need a newer one. If yours all run well, or the card no longer gets new drivers, leave it.",
                StutterVerdict.Info));
    }

    private static string MonthText(DateTime date) => date.ToString("MMMM yyyy", CultureInfo.InvariantCulture);

    /// <summary>AMD's fix for the fTPM stutter (AGESA 1.2.0.7) reached motherboard makers' BIOS updates from May 2022.</summary>
    private static readonly DateTime RyzenBiosFix = new(2022, 5, 1);

    private static void RyzenBios(GamingCheckInputs inputs, List<StutterCheckItem> items)
    {
        if (inputs.BiosDate is not { } date || inputs.Hardware?.Cpu.ModelName.Contains("Ryzen", StringComparison.OrdinalIgnoreCase) != true) return;
        items.Add(date >= RyzenBiosFix
            ? new("ryzen_bios", "The BIOS is newer than AMD's 2022 fix", "", StutterVerdict.Fine)
            : new("ryzen_bios", $"The BIOS is from {MonthText(date)}",
                "In 2022 AMD fixed a Ryzen fault that froze the PC for a second or two now and then. If you've felt that, look for a BIOS update from the motherboard's maker.",
                StutterVerdict.Info));
    }

    /// <summary>Several GB of the memory installed held back from Windows: a stick seated badly, or the BIOS not mapping it.
    /// Built-in graphics takes a little, so only more than 3 GB and a tenth of the total counts.</summary>
    private static void ReservedMemory(GamingCheckInputs inputs, List<StutterCheckItem> items)
    {
        if (inputs.Hardware is not { } hw) return;
        double usable = hw.Ram.TotalGigabytes, installed = inputs.InstalledRamGb;
        if (usable <= 0 || installed <= 0) return;
        // What built-in graphics keeps for itself (several GB on an APU or a handheld) is held back by design: it doesn't count.
        double missing = installed - usable - hw.Gpus.Where(g => !g.IsDedicated).Sum(g => g.VramGigabytes);
        string fits = $"{usable.ToString("0.#", CultureInfo.CurrentCulture)} GB of the {Math.Round(installed)} GB installed";
        items.Add(missing > 3 && missing > installed * 0.10
            ? new("reserved_memory", $"Windows can use only {fits}",
                "The rest is held back as hardware reserved, beyond what built-in graphics keeps for itself. Several GB usually means a memory stick isn't seated right or the BIOS isn't mapping all of it. Reseat the memory, and check the BIOS shows the full amount.",
                StutterVerdict.NeedsLook)
            : new("reserved_memory", $"Windows can use {fits}", "", StutterVerdict.Fine));
    }

    private static void FolderAccess(GamingCheckInputs inputs, List<StutterCheckItem> items)
    {
        if (inputs.ControlledFolderAccessOn is not { } on) return;
        // With another antivirus switched on, Windows Security's protection (and this setting with it) isn't running.
        if (inputs.ActiveAntivirus is { Count: > 0 } active && !active.Any(a => a.Contains("Defender", StringComparison.OrdinalIgnoreCase))) return;
        items.Add(on
            ? new("folder_access", "Windows Security's controlled folder access is on",
                "It stops apps it doesn't trust from writing to Documents, where many games keep their saves and settings, so a game can fail to save or crash. Allow each game through it, or turn it off, under Ransomware protection.",
                StutterVerdict.NeedsLook, StutterAction.OpenSetting, "Open Ransomware Protection", "windowsdefender://ransomwareprotection")
            : new("folder_access", "Controlled folder access is off", "", StutterVerdict.Fine));
    }

    private static void Tpm(GamingCheckInputs inputs, List<StutterCheckItem> items)
    {
        if (inputs.Tpm2Present is not { } present) return;
        items.Add(present
            ? new("tpm", "TPM 2.0 is on", "", StutterVerdict.Fine)
            : new("tpm", "No TPM 2.0 is turned on",
                "Anti-cheat in some games, Valorant and Call of Duty among them, won't start without it. It's a BIOS setting (fTPM on AMD, PTT on Intel); if your games run, there's nothing to do.",
                StutterVerdict.Info));
    }

    private static void MemorySize(GamingCheckInputs inputs, List<StutterCheckItem> items)
    {
        double ram = inputs.Hardware?.Ram.TotalGigabytes ?? 0;
        double vram = inputs.Hardware?.Gpus.Where(g => g.IsDedicated).Select(g => g.VramGigabytes).DefaultIfEmpty(0).Max() ?? 0;
        if (ram <= 0) return;
        // Windows reports a little less than is fitted: 15.8 GB for 16.
        bool lowRam = ram < 15;
        bool lowVram = vram is > 0 and < 8.5;
        string ramText = $"{Math.Round(ram)} GB of memory", vramText = $"{Math.Round(vram)} GB of video memory";
        if (!lowRam && !lowVram)
        {
            items.Add(new("memory_size", vram > 0 ? $"{ramText} and {vramText}" : ramText, "", StutterVerdict.Fine));
            return;
        }
        items.Add(new("memory_size", $"This PC has {(lowRam && lowVram ? $"{ramText} and {vramText}" : lowRam ? ramText : vramText)}",
            string.Join(" ", new[]
            {
                lowRam ? "Many new games ask for 16 GB of memory; closing a browser first helps." : "",
                lowVram ? "New games can fill this much video memory at high textures, so turn textures down a step if one hitches or looks blurry." : "",
            }.Where(t => t.Length > 0)),
            StutterVerdict.Info));
    }

    private static void BackgroundApps(GamingCheckInputs inputs, List<StutterCheckItem> items)
    {
        if (inputs.BackgroundApps is not { } apps) return;
        if (apps.Count == 0)
        {
            items.Add(new("background_apps", "No lighting, sound-effect or cloud apps running", "", StutterVerdict.Fine));
            return;
        }
        items.Add(new("background_apps", $"Running in the background: {EnglishText.JoinList(apps)}",
            "Lighting, sound-effect and cloud apps keep working while you play. Most of the time they're harmless; if a game misbehaves, close them first."
            + (inputs.DocumentsInOneDrive && apps.Contains("OneDrive") ? " OneDrive also syncs your Documents folder, where many games keep their saves." : ""),
            StutterVerdict.Info));
    }

    private static void GSync(GamingCheckInputs inputs, List<StutterCheckItem> items)
    {
        if (inputs.GSyncOn is not { } on) return;
        items.Add(on
            ? new("gsync", "G-Sync is on in the NVIDIA driver", "", StutterVerdict.Fine)
            : new("gsync", "G-Sync is off in the NVIDIA driver",
                "It matches the monitor's refresh to the game's frame rate, so motion is smoother. If your monitor supports it, turn it on in the NVIDIA App or Control Panel.",
                StutterVerdict.Info));
    }
}
