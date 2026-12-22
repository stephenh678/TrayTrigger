using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using TrayTrigger.Models;

namespace TrayTrigger.Services;

/// <summary>What a Stutter Check or Gaming Check row concluded, in the order the cards list them.</summary>
public enum StutterVerdict
{
    /// <summary>Something outside TrayTrigger worth a look: it can only point the way.</summary>
    NeedsLook,
    /// <summary>A TrayTrigger tweak is off; Fix it applies it.</summary>
    CanFix,
    /// <summary>Worth knowing, deliberately left alone (Core Isolation).</summary>
    Info,
    Fine,
}

/// <summary>What the row's button does, if it has one.</summary>
public enum StutterAction { None, HelpTopic, OpenSetting, ApplyTweak }

/// <summary>One check: what was looked at, what was found, and what to do about it.</summary>
public sealed record StutterCheckItem(
    string Id,
    string Title,
    string Detail,
    StutterVerdict Verdict,
    StutterAction Action = StutterAction.None,
    string ActionLabel = "",
    string ActionArg = "");

/// <summary>A browser or chat app that may hold video memory while a game runs.</summary>
public sealed record AppAccelerationState(string Name, bool Installed, bool HardwareAccelerationOn, bool IsRunning, long DedicatedGpuBytes);

public enum IntelApoState { NotNeeded, Present, Missing, Unknown }

/// <summary>AMD's 3D V-Cache optimizer service: only dual-CCD X3D CPUs depend on it.</summary>
public enum VCacheOptimizerState { NotApplicable, Running, NotRunning, Unknown }

/// <summary>How Windows' paging file is set up, read from its configuration.</summary>
public enum PagefileKind { Unknown, None, SystemManaged, Custom }

/// <summary>The paging file setting: its kind and, for a custom one, the largest size set in MB (all files together).</summary>
public sealed record PagefileState(PagefileKind Kind, long CustomMaxMegabytes = 0);

/// <summary>Everything a run reads, gathered first so the check itself is a pure function (and testable).</summary>
public sealed class StutterCheckInputs
{
    public SystemHardwareReport? Hardware { get; init; }
    public IReadOnlyList<SystemTweakItem> Tweaks { get; init; } = [];
    /// <summary>Whether the Optimized profile switches to the Ultimate plan while a game runs.</summary>
    public bool ProfileSwitchesPowerPlan { get; init; }
    /// <summary>Apps with an in-game overlay that are running now, by display name.</summary>
    public IReadOnlyList<string> OverlayApps { get; init; } = [];
    public IReadOnlyList<AppAccelerationState> Apps { get; init; } = [];
    /// <summary>Null when the indexer isn't running or couldn't be read.</summary>
    public bool? SearchIndexerBusy { get; init; }
    public double SearchIndexerCpuPercent { get; init; }
    public IntelApoState IntelApo { get; init; } = IntelApoState.Unknown;
    public PagefileState Pagefile { get; init; } = new(PagefileKind.Unknown);
    public VCacheOptimizerState VCacheOptimizer { get; init; } = VCacheOptimizerState.NotApplicable;
    /// <summary>MSI Afterburner and HWiNFO, when running: they read the card's sensors while a game plays.</summary>
    public IReadOnlyList<string>? SensorTools { get; init; }
    public WindowsVersion? Windows { get; init; }
    /// <summary>A wallpaper slideshow with the accent color picked from it; null when unknown.</summary>
    public bool? WallpaperSlideshowAutoAccent { get; init; }
    /// <summary>Windows' performance-counter frequency (Stopwatch.Frequency): 14,318,180 Hz means the HPET timer is forced.</summary>
    public long TimerFrequency { get; init; }
    /// <summary>The ids of the checks the user turned off.</summary>
    public IReadOnlySet<string> TurnedOff { get; init; } = new HashSet<string>();
}

/// <summary>Windows' build and update revision ("26200.9711") and its edition ("Professional", "Enterprise").</summary>
public sealed record WindowsVersion(int Build, int Revision, string Edition, string DisplayVersion);

/// <summary>One check a card makes: its id, and the name shown for it while it is turned off.</summary>
public sealed record CheckInfo(string Id, string Name);

/// <summary>The outcome of a run: the rows, how long it took, and the lines Copy Results produces.</summary>
public sealed class StutterCheckReport
{
    public StutterCheckReport(IReadOnlyList<StutterCheckItem> items, DateTime ranAt, TimeSpan took,
        string name = "Stutter Check", IReadOnlyList<CheckInfo>? turnedOff = null)
    {
        Name = name;
        TurnedOff = turnedOff ?? [];
        Items = items;
        RanAt = ranAt;
        Took = took;
    }

    /// <summary>The card's name: "Stutter Check" or "Gaming Check".</summary>
    public string Name { get; }
    /// <summary>The checks the user turned off: not run, not counted, listed as not checked.</summary>
    public IReadOnlyList<CheckInfo> TurnedOff { get; }
    public IReadOnlyList<StutterCheckItem> Items { get; }
    public DateTime RanAt { get; }
    public TimeSpan Took { get; }

    public int NeedsLookCount => Items.Count(i => i.Verdict == StutterVerdict.NeedsLook);
    public int CanFixCount => Items.Count(i => i.Verdict == StutterVerdict.CanFix);
    public int InfoCount => Items.Count(i => i.Verdict == StutterVerdict.Info);
    public int FineCount => Items.Count(i => i.Verdict == StutterVerdict.Fine);

    /// <summary>The rows the card shows: everything that isn't fine, worst first, in the order found.</summary>
    public IReadOnlyList<StutterCheckItem> Attention => Items.Where(i => i.Verdict != StutterVerdict.Fine).OrderBy(i => i.Verdict).ToList();
    public IReadOnlyList<StutterCheckItem> Fine => Items.Where(i => i.Verdict == StutterVerdict.Fine).ToList();

    /// <summary>"14 checks: 3 need a look, 2 TrayTrigger can fix, 1 to know about, 8 fine".</summary>
    public string Summary
    {
        get
        {
            if (Items.Count == 0) return TurnedOff.Count > 0 ? "Every check is turned off." : "Nothing could be checked on this PC.";
            var parts = new List<string>();
            if (NeedsLookCount > 0) parts.Add(NeedsLookCount == 1 ? "1 needs a look" : $"{NeedsLookCount} need a look");
            if (CanFixCount > 0) parts.Add($"{CanFixCount} TrayTrigger can fix");
            if (InfoCount > 0) parts.Add($"{InfoCount} to know about");
            parts.Add(FineCount == Items.Count ? "all fine" : $"{FineCount} fine");
            return $"{EnglishText.Count(Items.Count, "check")}: {string.Join(", ", parts)}";
        }
    }

    /// <summary>Copy Results and the diagnostic report: one line per check, the ones needing attention first.</summary>
    public IReadOnlyList<string> ToLines()
    {
        var lines = new List<string> { $"{Name}, {RanAt:yyyy-MM-dd HH:mm}: {Summary}" };
        foreach (var item in Attention.Concat(Fine))
        {
            string tag = item.Verdict switch
            {
                StutterVerdict.NeedsLook => "NEEDS A LOOK",
                StutterVerdict.CanFix => "TRAYTRIGGER CAN FIX",
                StutterVerdict.Info => "INFO",
                _ => "FINE",
            };
            lines.Add($"[{tag}] {item.Title}" + (item.Detail.Length > 0 && item.Verdict != StutterVerdict.Fine ? $" - {item.Detail}" : ""));
        }
        foreach (var off in TurnedOff) lines.Add($"[NOT CHECKED] {off.Name}");
        return lines;
    }

    public string ToText()
    {
        var sb = new StringBuilder();
        foreach (var line in ToLines()) sb.AppendLine(line);
        sb.Append("TrayTrigger ").Append(UpdateService.CurrentVersionDisplay);
        return sb.ToString();
    }
}

/// <summary>
/// Stutter Check: the things every "my game stutters" thread tells you to go and check, checked
/// in one go. It only reports. Fix it applies one of the System page's own tweaks, which can be put
/// back; Here's how opens the help page for an app TrayTrigger doesn't own. Nothing is killed or
/// edited in another app.
///
/// <para>Each check is skipped, not failed, when the PC gives nothing to judge (no dedicated GPU
/// for Resizable BAR, HAGS unsupported, the indexer not running), so the count is what was
/// actually checked here.</para>
/// </summary>
public static class StutterCheckService
{
    public const string HelpTopic = "tweaks/stutter_check";

    /// <summary>Every check, in the order the card lists them. A check's id is its row's id.</summary>
    private static readonly (CheckInfo Info, Action<StutterCheckInputs, List<StutterCheckItem>> Look)[] AllChecks =
    [
        (new("overlays", "Overlay apps"), Overlays),
        (new("app_accel", "Browser and chat video memory"), AppAcceleration),
        (new("xmp", "Memory speed"), Memory),
        (new("memory_channels", "Memory sticks"), MemoryChannels),
        (new("hdd_games", "Games on a hard drive"), Drives),
        (new("nv_shader_cache", "NVIDIA shader cache"), (inputs, items) => Tweak(inputs.Tweaks, items, "nv_shader_cache", "NVIDIA shader cache is unlimited", "NVIDIA shader cache is capped",
            "A capped cache throws away the oldest compiled shaders, so a game you come back to recompiles them as you play: the most-cited cause of stutter in the fix threads. Fix it applies the NVIDIA Shader Cache tweak.")),
        (new("dx_shader_cache", "DirectX shader cache"), (inputs, items) => Tweak(inputs.Tweaks, items, "dx_shader_cache", "Windows keeps the DirectX shader cache", "Windows cleanups delete the DirectX shader cache",
            "Storage Sense and Disk Cleanup can wipe every game's compiled shaders, and the next launch compiles them again mid-game. Fix it applies the Keep the DirectX Shader Cache tweak.")),
        (new("hags", "GPU scheduling"), (inputs, items) => Tweak(inputs.Tweaks, items, "hags", "Hardware-Accelerated GPU Scheduling is on", "Hardware-Accelerated GPU Scheduling is off",
            "Lets the GPU manage its own command queue, which steadies frame pacing on CPU-limited PCs and is needed for DLSS Frame Generation. Fix it applies the HAGS tweak; it asks for administrator permission and needs a restart, and Put Back puts it back.")),
        (new("game_dvr", "Game Bar recording"), (inputs, items) => Tweak(inputs.Tweaks, items, "game_dvr", "Game Bar background recording is off", "Game Bar is recording in the background",
            "\"Record what happened\" keeps the GPU encoder busy and writes to your SSD the whole time you play. Fix it applies the Game Bar Captures tweak.")),
        (new("game_mode", "Game Mode"), (inputs, items) => Tweak(inputs.Tweaks, items, "game_mode", "Windows Game Mode is on", "Windows Game Mode is off",
            "Game Mode keeps Windows Update and driver installs from starting while a full-screen game runs. Microsoft recommends it on; some threads blame it for hitching in particular games, so if one still stutters, try it the other way for that game. On a dual-CCD Ryzen X3D (7900X3D, 7950X3D, 9950X3D), AMD's chipset driver relies on Windows recognizing the game, so leaving Game Mode off can cost the game its place on the V-Cache cores. Fix it applies the Game Mode tweak.")),
        (new("power_plan", "Power plan"), PowerPlan),
        (new("search_indexer", "Windows Search indexing"), SearchIndexer),
        (new("pagefile", "Paging file"), Pagefile),
        (new("vcache_optimizer", "AMD V-Cache optimizer"), VCacheOptimizer),
        (new("sensor_tools", "Graphics card sensor tools"), SensorTools),
        (new("known_fixes", "Known Windows and NVIDIA fixes"), KnownFixes),
        (new("wallpaper_accent", "Wallpaper slideshow accent color"), WallpaperAccent),
        (new("forced_hpet", "Forced HPET timer"), ForcedHpet),
    ];

    /// <summary>The HPET's frequency: Windows counts time with it only when an old tweak forces it (bcdedit useplatformclock).</summary>
    /// <summary>The HPET's counter rates: 14.318 MHz, and 24 MHz on Intel chipsets that clock it from their crystal. Windows'
    /// own timer reads 10 MHz.</summary>
    internal static readonly long[] HpetFrequencies = [14_318_180, 24_000_000];

    public static IReadOnlyList<CheckInfo> Checks { get; } = AllChecks.Select(c => c.Info).ToList();

    public static StutterCheckReport Run(StutterCheckInputs inputs, DateTime? now = null, TimeSpan? took = null)
    {
        var items = new List<StutterCheckItem>();
        foreach (var (info, look) in AllChecks)
            if (!inputs.TurnedOff.Contains(info.Id)) look(inputs, items);
        return new StutterCheckReport(items, now ?? DateTime.Now, took ?? TimeSpan.Zero, "Stutter Check",
            Checks.Where(c => inputs.TurnedOff.Contains(c.Id)).ToList());
    }

    private static void Overlays(StutterCheckInputs inputs, List<StutterCheckItem> items)
    {
        var apps = inputs.OverlayApps;
        if (apps.Count >= 2)
        {
            items.Add(new("overlays", $"{EnglishText.Count(apps.Count, "overlay app")} running: {EnglishText.JoinList(apps)}",
                "Each one hooks into the game to draw over it, and two or more at once is the most common cause of stutter in the fix threads. Keep the one you use and turn the rest off in their own settings.",
                StutterVerdict.NeedsLook, StutterAction.HelpTopic, "Here's how", "tweaks/stutter_overlays"));
        }
        else
        {
            items.Add(new("overlays", apps.Count == 1 ? $"One overlay app running: {apps[0]}" : "No overlay apps running",
                apps.Count == 1 ? "One overlay is normal; it's stacking them that hurts." : "", StutterVerdict.Fine));
        }
    }

    private static void AppAcceleration(StutterCheckInputs inputs, List<StutterCheckItem> items)
    {
        var holding = inputs.Apps.Where(a => a.Installed && a.HardwareAccelerationOn && (a.IsRunning || a.DedicatedGpuBytes > 0)).ToList();
        if (holding.Count == 0)
        {
            items.Add(new("app_accel", "No browser or chat app holding video memory", "", StutterVerdict.Fine));
            return;
        }
        long bytes = holding.Sum(a => a.DedicatedGpuBytes);
        string memory = bytes >= 64L * 1024 * 1024 ? $" They hold {bytes / (1024.0 * 1024 * 1024):0.0} GB of video memory right now." : "";
        string title = $"{EnglishText.JoinList(holding.Select(a => a.Name).ToList())} {(holding.Count == 1 ? "uses" : "use")} GPU hardware acceleration";
        double vram = inputs.Hardware?.Gpus.Where(g => g.IsDedicated).Select(g => g.VramGigabytes).DefaultIfEmpty(0).Max() ?? 0;
        // On a 16 GB card a browser's share rarely decides whether textures fit, and turning acceleration off moves video
        // on a second screen onto the CPU: worth knowing, not worth a look.
        if (vram >= 15.5)
        {
            items.Add(new("app_accel", title,
                $"A browser or Discord with hardware acceleration on keeps some video memory while a game runs. With {Math.Round(vram)} GB on your card that rarely matters.{memory} If a game ever runs short, turn it off in each app's settings; video playing on a second screen then uses the CPU instead.",
                StutterVerdict.Info, StutterAction.HelpTopic, "Here's how", "tweaks/stutter_hw_accel"));
            return;
        }
        items.Add(new("app_accel", title,
            $"A browser or Discord with hardware acceleration on keeps video memory while a game runs, which on an 8 or 12 GB card is the difference between textures fitting and not.{memory} Turn it off in each app's settings, or run them on the built-in GPU.",
            StutterVerdict.NeedsLook, StutterAction.HelpTopic, "Here's how", "tweaks/stutter_hw_accel"));
    }

    private static void Memory(StutterCheckInputs inputs, List<StutterCheckItem> items)
    {
        var ram = inputs.Hardware?.Ram;
        if (ram == null || ram.SpeedMhz <= 0) return;
        if (ram.RatedSpeedMhz > ram.SpeedMhz)
        {
            items.Add(new("xmp", $"Memory runs at {ram.SpeedMhz} MHz, rated for {ram.RatedSpeedMhz} MHz",
                "XMP or EXPO is off, so the RAM runs at its fallback speed. It's the most overlooked cause of poor 1% lows on a Ryzen. Turn the profile on in the BIOS; it's one setting and the memory is sold to run that way.",
                StutterVerdict.NeedsLook, StutterAction.HelpTopic, "Here's how", "tweaks/stutter_xmp"));
        }
        else
        {
            items.Add(new("xmp", $"Memory at its rated {ram.SpeedMhz} MHz" + (ram.IsXmpActive ? " (XMP/EXPO on)" : ""), "", StutterVerdict.Fine));
        }
    }

    private static void MemoryChannels(StutterCheckInputs inputs, List<StutterCheckItem> items)
    {
        var ram = inputs.Hardware?.Ram;
        if (ram == null) return;
        if (ram.IsSingleChannel)
        {
            items.Add(new("memory_channels", $"Only one memory stick is fitted, in a board with {ram.MemorySlots} slots",
                "One stick runs on a single memory channel, which halves the bandwidth two sticks would have. Testing found anything from a few percent with a strong graphics card at high settings to around a third in CPU-limited games and on built-in graphics. A second matching stick in the right slot fixes it; the motherboard manual says which.",
                StutterVerdict.NeedsLook, StutterAction.HelpTopic, "Here's how", "tweaks/stutter_channels"));
        }
        else if (ram.HasSeveralModules)
        {
            items.Add(new("memory_channels", $"Memory is fitted as {ram.InstalledModules} sticks", "", StutterVerdict.Fine));
        }
    }

    private static void Drives(StutterCheckInputs inputs, List<StutterCheckItem> items)
    {
        var drives = inputs.Hardware?.Drives;
        if (drives == null || drives.All(d => d.GameCount < 0)) return;
        var hdd = drives.Where(d => d.HasGamesOnHdd).ToList();
        if (hdd.Count == 0)
        {
            items.Add(new("hdd_games", "Every library game is on an SSD", "", StutterVerdict.Fine));
            return;
        }
        int games = hdd.Sum(d => d.GameCount);
        items.Add(new("hdd_games", $"{EnglishText.Count(games, "library game")} on a hard drive ({EnglishText.JoinList(hdd.Select(d => d.DriveLetter).ToList())})",
            "A game on a hard drive streams its textures and world slower than the engine expects, which shows as hitches while you move. Moving it to an SSD is the fix; Steam and the other launchers can move an install without re-downloading it.",
            StutterVerdict.NeedsLook));
    }

    /// <summary>A row for one of the System page's own tweaks: fine when it is on, Fix it when it is off, left out where this PC can't use it.</summary>
    internal static void Tweak(IReadOnlyList<SystemTweakItem> tweaks, List<StutterCheckItem> items, string tweakId, string fineTitle, string offTitle, string detail)
    {
        var tweak = tweaks.FirstOrDefault(t => t.Id == tweakId);
        if (tweak == null || !tweak.IsAvailable) return;
        items.Add(tweak.IsOptimal
            ? new(tweakId, fineTitle, "", StutterVerdict.Fine)
            : new(tweakId, offTitle, detail, StutterVerdict.CanFix, StutterAction.ApplyTweak, "Fix it", tweakId));
    }

    private static void PowerPlan(StutterCheckInputs inputs, List<StutterCheckItem> items)
    {
        var tweak = inputs.Tweaks.FirstOrDefault(t => t.Id == "power_plan");
        if (tweak == null || !tweak.IsAvailable) return;
        if (tweak.IsOptimal)
            items.Add(new("power_plan", "The Ultimate power plan is active", "", StutterVerdict.Fine));
        else if (inputs.ProfileSwitchesPowerPlan)
            items.Add(new("power_plan", "The power plan switches to Ultimate while a game runs", "", StutterVerdict.Fine));
        else
            items.Add(new("power_plan", "The power plan is left as Windows has it",
                "Neither the always-on tweak nor the Optimized profile changes the power plan, so the CPU can drop its clocks between busy moments and hitch when the action picks up. Turn Power Plan on under Performance Profiles for games only, or apply the always-on tweak.",
                StutterVerdict.Info));
    }

    private static void WallpaperAccent(StutterCheckInputs inputs, List<StutterCheckItem> items)
    {
        if (inputs.WallpaperSlideshowAutoAccent is not { } on) return;
        items.Add(on
            ? new("wallpaper_accent", "Windows picks its accent color from a wallpaper slideshow",
                "Each time the slideshow changes the picture, Windows recolors the taskbar and every window, and a game running at that moment hitches. Turn off \"Automatically pick an accent color from my background\" in Colors, or use a single picture.",
                StutterVerdict.NeedsLook, StutterAction.OpenSetting, "Open Color Settings", "ms-settings:colors")
            : new("wallpaper_accent", "No wallpaper slideshow changing the accent color", "", StutterVerdict.Fine));
    }

    private static void ForcedHpet(StutterCheckInputs inputs, List<StutterCheckItem> items)
    {
        if (inputs.TimerFrequency <= 0) return;
        items.Add(HpetFrequencies.Contains(inputs.TimerFrequency)
            ? new("forced_hpet", "Windows is forced onto the HPET timer",
                "An old tweak (bcdedit /set useplatformclock true) makes Windows count time with the slower HPET, and on today's PCs that shows up as uneven frame times. To undo it, run bcdedit /deletevalue useplatformclock in a Command Prompt opened as administrator, then restart.",
                StutterVerdict.NeedsLook)
            : new("forced_hpet", "Windows uses its default timer", "", StutterVerdict.Fine));
    }

    private static void SearchIndexer(StutterCheckInputs inputs, List<StutterCheckItem> items)
    {
        if (inputs.SearchIndexerBusy == null) return;
        items.Add(inputs.SearchIndexerBusy == true
            ? new("search_indexer", $"Windows Search is indexing right now ({inputs.SearchIndexerCpuPercent:0} % CPU)",
                "The indexer reads and writes the drive while it catalogues files, and a game loading at the same time stutters. It settles on its own, or you can pause it for a day in Windows' indexing options.",
                StutterVerdict.Info, StutterAction.HelpTopic, "Here's how", "tweaks/stutter_search")
            : new("search_indexer", "Windows Search is idle", "", StutterVerdict.Fine));
    }

    private static void VCacheOptimizer(StutterCheckInputs inputs, List<StutterCheckItem> items)
    {
        switch (inputs.VCacheOptimizer)
        {
            case VCacheOptimizerState.Running:
                items.Add(new("vcache_optimizer", "AMD's V-Cache optimizer is running", "", StutterVerdict.Fine));
                break;
            case VCacheOptimizerState.NotRunning:
                items.Add(new("vcache_optimizer", "AMD's V-Cache optimizer isn't running",
                    "This CPU has two chiplets and only one has the extra cache. AMD's chipset software runs a service that keeps games on the cache cores, and without it games may land on the other chiplet and run slower. If the PC only just started, wait a minute and run the check again.",
                    StutterVerdict.NeedsLook, StutterAction.HelpTopic, "Here's how", "tweaks/stutter_vcache"));
                break;
        }
    }

    /// <summary>A custom paging file under this size counts as restricted.</summary>
    internal const long RestrictedPagefileMegabytes = 4096;

    private static void Pagefile(StutterCheckInputs inputs, List<StutterCheckItem> items)
    {
        var state = inputs.Pagefile;
        if (state.Kind == PagefileKind.Unknown) return;
        bool none = state.Kind == PagefileKind.None;
        bool small = state.Kind == PagefileKind.Custom && state.CustomMaxMegabytes < RestrictedPagefileMegabytes;
        if (!none && !small)
        {
            items.Add(new("pagefile", state.Kind == PagefileKind.SystemManaged ? "Windows manages the paging file" : "The paging file has room", "", StutterVerdict.Fine));
            return;
        }
        items.Add(new("pagefile",
            none ? "Windows has no paging file" : $"The paging file is limited to {state.CustomMaxMegabytes} MB",
            "Without a paging file Windows can't use memory beyond your RAM, and some games (heavy ones such as Unreal Engine 5 titles) hitch or crash when they run out. Letting Windows manage the paging file is the default setting.",
            StutterVerdict.NeedsLook, StutterAction.OpenSetting, "Open System Properties", "SystemPropertiesAdvanced.exe"));
    }

    private static void SensorTools(StutterCheckInputs inputs, List<StutterCheckItem> items)
    {
        if (inputs.SensorTools is not { } tools || inputs.Hardware?.Gpus.Any(g => g.Vendor == GpuVendor.Nvidia) != true) return;
        items.Add(tools.Count == 0
            ? new("sensor_tools", "No graphics card sensor tools running", "", StutterVerdict.Fine)
            : new("sensor_tools", $"{EnglishText.JoinList(tools)} {(tools.Count == 1 ? "is" : "are")} reading the graphics card's sensors",
                "On some NVIDIA cards, reading the power sensors causes a small hitch each time. If games hitch at a steady beat, close it for one session to see, or turn off its power readings.",
                StutterVerdict.Info));
    }

    /// <summary>
    /// Fixes for stutter that Microsoft and NVIDIA have already shipped, and this PC doesn't have: the mouse input stutter in
    /// Windows 11 fixed by KB5127648, and the slower games after KB5066835 fixed by NVIDIA's 581.94 driver.
    /// </summary>
    private static void KnownFixes(StutterCheckInputs inputs, List<StutterCheckItem> items)
    {
        if (inputs.Windows is not { Build: 26100 or 26200 or 26300 } windows) return;
        if (windows.Revision <= 0) return;
        bool needsWindows = windows.Revision < MouseStutterFixRevision;
        string? driver = windows.Revision >= SlowGamesUpdateRevision
            ? inputs.Hardware?.Gpus.Where(g => g.Vendor == GpuVendor.Nvidia).Select(g => g.DriverVersion).FirstOrDefault(IsBeforeSlowGamesFix)
            : null;
        if (!needsWindows && driver == null)
        {
            items.Add(new("known_fixes", "The known Windows and NVIDIA stutter fixes are installed", "", StutterVerdict.Fine));
            return;
        }
        string windowsText = "Windows' October 2026 update (KB5127648) fixed games stuttering while the mouse moves. This PC doesn't have it yet.";
        string driverText = $"A Windows update from October 2025 slowed some games on NVIDIA cards, and driver 581.94 fixed it. This PC has {driver}.";
        items.Add(needsWindows
            ? new("known_fixes", "Windows is missing a fix for stutter", driver == null ? windowsText : $"{windowsText} {driverText}",
                StutterVerdict.NeedsLook, StutterAction.OpenSetting, "Open Windows Update", "ms-settings:windowsupdate")
            : new("known_fixes", "The NVIDIA driver is missing a fix for slow games", $"{driverText} Update it from the NVIDIA App or nvidia.com.", StutterVerdict.NeedsLook));
    }

    /// <summary>KB5127648 (13 October 2026): 26100.9711, 26200.9711 and 26300.9711.</summary>
    internal const int MouseStutterFixRevision = 9711;
    /// <summary>KB5066835 (14 October 2025): 26100.6899 and 26200.6899.</summary>
    internal const int SlowGamesUpdateRevision = 6899;

    internal static bool IsBeforeSlowGamesFix(string driverVersion) =>
        double.TryParse(driverVersion, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out double v) && v > 0 && v < 581.94;
}
