using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Security.Principal;
using System.Text.RegularExpressions;
using Microsoft.Win32;
using TrayTrigger.Models;

namespace TrayTrigger.Services;

public partial class SystemTweaksService
{
    private readonly Func<AppSettings>? _settingsProvider;
    private readonly Action? _saveSettings;

    public SystemTweaksService() { }

    /// <param name="settingsProvider">Where <see cref="AppSettings.TweakPriorState"/> lives - what a tweak found before it was applied.</param>
    /// <param name="saveSettings">Persists it after a capture/restore.</param>
    public SystemTweaksService(Func<AppSettings> settingsProvider, Action saveSettings)
    {
        _settingsProvider = settingsProvider;
        _saveSettings = saveSettings;
    }

    /// <summary>Windows 11 (build 22000+) - gates the Graphics-page settings that Windows 10 ignores.</summary>
    internal static bool IsWindows11 => Environment.OSVersion.Version.Build >= 22000;

    // ---- Prior-state capture (see AppSettings.TweakPriorState) ---------------------------------

    /// <summary>Records what the machine had before a tweak is applied, unless already recorded
    /// (re-applying an already-applied tweak must not overwrite the real original).</summary>
    private void CapturePrior(string tweakId, string value)
    {
        var settings = _settingsProvider?.Invoke();
        if (settings == null) return;
        if (settings.TweakPriorState.ContainsKey(tweakId)) return;
        settings.TweakPriorState[tweakId] = value;
        _saveSettings?.Invoke();
    }

    /// <summary>Reads and forgets the recorded prior value (the revert consumes it).</summary>
    private string? TakePrior(string tweakId)
    {
        var settings = _settingsProvider?.Invoke();
        if (settings == null) return null;
        if (!settings.TweakPriorState.Remove(tweakId, out string? value)) return null;
        _saveSettings?.Invoke();
        return value;
    }

    private string? PeekPrior(string tweakId) =>
        _settingsProvider?.Invoke()?.TweakPriorState.GetValueOrDefault(tweakId);

    private const uint SPI_SETMOUSE = 0x0004;
    private const uint SPIF_UPDATEINIFILE = 0x0001;
    private const uint SPIF_SENDCHANGE = 0x0002;

    private const uint SPI_GETANIMATION = 0x0048;
    private const uint SPI_SETANIMATION = 0x0049;
    private const uint SPI_GETDROPSHADOW = 0x1024;
    private const uint SPI_SETDROPSHADOW = 0x1025;

    [StructLayout(LayoutKind.Sequential)]
    private struct ANIMATIONINFO
    {
        public uint cbSize;
        public int iMinAnimate; // nonzero = minimize/restore window animation enabled
    }

    [LibraryImport("user32.dll", EntryPoint = "SystemParametersInfoW", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool SystemParametersInfo(uint uiAction, uint uiParam, IntPtr pvParam, uint fWinIni);

    [LibraryImport("user32.dll", EntryPoint = "SystemParametersInfoW", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool SystemParametersInfoAnimation(uint uiAction, uint uiParam, ref ANIMATIONINFO pvParam, uint fWinIni);

    [LibraryImport("user32.dll", EntryPoint = "PostMessageW")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool PostMessage(IntPtr hWnd, uint msg, UIntPtr wParam, IntPtr lParam);

    private const uint WM_SETTINGCHANGE = 0x001A;
    private static readonly IntPtr HWND_BROADCAST = (IntPtr)0xffff;

    private static void NotifySettingsChanged()
    {
        try
        {
            PostMessage(HWND_BROADCAST, WM_SETTINGCHANGE, UIntPtr.Zero, IntPtr.Zero);
        }
        catch (Exception ex) { LoggingService.Swallowed("SystemTweaks", ex); }
    }

    public static bool IsElevated
    {
        get
        {
            try
            {
                using var identity = WindowsIdentity.GetCurrent();
                var principal = new WindowsPrincipal(identity);
                return principal.IsInRole(WindowsBuiltInRole.Administrator);
            }
            catch (Exception ex)
            {
                LoggingService.Swallowed("SystemTweaks", ex, "checking for administrator rights");
                return false;
            }
        }
    }

    // =========================================================================
    // Get All Tweaks with Live System Detection
    // =========================================================================

    public List<SystemTweakItem> GetAllTweaks()
    {
        var list = new List<SystemTweakItem>();

        // ---------------------------------------------------------------------
        // Category 1: Input & Display
        // ---------------------------------------------------------------------

        bool mouseAccelDisabled = CheckMouseAccelerationDisabled();
        list.Add(new SystemTweakItem
        {
            Id = "mouse_accel",
            Name = "Disable Mouse Acceleration (Enhanced Pointer Precision)",
            Category = TweakCategory.InputAndDisplay,
            ShortDescription = "Enforces pure 1:1 linear mouse movement without velocity-based scaling.",
            WhyItMatters = "Critical for competitive shooters (CS2, Valorant, Apex). Standard Windows mouse acceleration varies crosshair speed depending on how fast you flick your hand, destroying muscle memory.",
            IsOptimal = mouseAccelDisabled,
            StatusText = mouseAccelDisabled ? "Optimal (1:1 Raw Input)" : "Standard (Acceleration On)",
            RequiresAdmin = false,
            RequiresReboot = false
        });

        var hags = HagsQuery.Query();
        bool hagsEnabled = CheckHagsEnabled(hags);
        bool hagsSupported = !hags.Queried || hags.Supported;
        list.Add(new SystemTweakItem
        {
            Id = "hags",
            Name = "Hardware-Accelerated GPU Scheduling (HAGS)",
            Category = TweakCategory.InputAndDisplay,
            ShortDescription = "Offloads high-frequency graphics scheduling directly to the GPU's dedicated processor. Needed for DLSS Frame Generation; otherwise most people notice no difference.",
            WhyItMatters = "Reduces CPU interrupt latency and driver overhead. Mandatory prerequisite for modern tech like DLSS 3 Frame Generation.",
            IsOptimal = hagsEnabled,
            StatusText = !hagsSupported
                ? "Not supported by this GPU or driver"
                : hagsEnabled ? "Optimal (HAGS Active)" : "Standard (CPU Scheduled)",
            RequiresAdmin = true,
            RequiresReboot = true,
            HasCustomAction = true,
            CustomActionLabel = "Open Graphics Settings",
            IsAvailable = hagsSupported,
            UnavailableReason = hagsSupported ? "" : "Your GPU or its driver reports no HAGS support (WDDM 2.7 capability query). Update the driver or check the Graphics settings page."
        });

        bool windowedOptsEnabled = CheckWindowedOptsEnabled();
        list.Add(new SystemTweakItem
        {
            Id = "windowed_opts",
            Name = "Optimizations for Windowed Games (DirectFlip Model)",
            Category = TweakCategory.InputAndDisplay,
            ShortDescription = "Upgrades borderless windowed DX10/DX11 games to the modern low-latency flip presentation: lower input lag, and instant Alt+Tab with no black screen.",
            WhyItMatters = "Delivers true exclusive fullscreen input latency while letting you seamlessly alt-tab without screen blackouts or monitor mode resets.",
            IsOptimal = windowedOptsEnabled,
            StatusText = !IsWindows11 ? "Windows 11 only" : windowedOptsEnabled ? "Optimal (DirectFlip Active)" : "Standard (Legacy Blt)",
            RequiresAdmin = false,
            RequiresReboot = false,
            IsAvailable = IsWindows11,
            UnavailableReason = IsWindows11 ? "" : "This Graphics setting exists only on Windows 11; Windows 10 ignores the value."
        });

        bool vrrEnabled = CheckVrrEnabled();
        list.Add(new SystemTweakItem
        {
            Id = "vrr_global",
            Name = "Variable Refresh Rate for Windowed Games",
            Category = TweakCategory.InputAndDisplay,
            ShortDescription = "Lets G-SYNC / FreeSync / Adaptive-Sync engage for windowed and borderless DX11 games, not just exclusive fullscreen.",
            WhyItMatters = "Windows 11's own Graphics setting. Without it, a game that runs borderless (most modern titles) on a VRR monitor can fall back to fixed refresh and tearing/stutter unless the GPU driver forces windowed VRR. Costs nothing when the display isn't VRR-capable.",
            IsOptimal = vrrEnabled,
            StatusText = !IsWindows11 ? "Windows 11 only" : vrrEnabled ? "Optimal (Windowed VRR On)" : "Standard (Fullscreen VRR only)",
            RequiresAdmin = false,
            RequiresReboot = false,
            IsAvailable = IsWindows11,
            UnavailableReason = IsWindows11 ? "" : "This Graphics setting exists only on Windows 11."
        });

        bool autoHdrEnabled = CheckAutoHdrEnabled();
        bool hasHdrDisplay = HasHdrCapableDisplay();
        list.Add(new SystemTweakItem
        {
            Id = "auto_hdr",
            Name = "Auto HDR",
            Category = TweakCategory.InputAndDisplay,
            ShortDescription = "Lets Windows 11 render DX11/DX12 SDR games in HDR on an HDR display. A visual upgrade only: brighter highlights and color, no extra frames.",
            WhyItMatters = "Microsoft's own Auto HDR feature: games that only render SDR get their highlights and color range expanded to HDR at the compositor, the same tone-mapping Xbox uses. Purely a visual upgrade - it does not raise frame rates and can look wrong on a display with poor HDR, so it's opt-in. Only meaningful when the display has HDR turned on (see the HDR option under Performance Profiles).",
            IsOptimal = autoHdrEnabled,
            StatusText = !IsWindows11 ? "Windows 11 only" : !hasHdrDisplay ? "No HDR-capable display detected" : autoHdrEnabled ? "Auto HDR On" : "Auto HDR Off",
            RequiresAdmin = false,
            RequiresReboot = false,
            IsOptIn = true,
            IsAvailable = IsWindows11 && hasHdrDisplay,
            UnavailableReason = !IsWindows11 ? "Auto HDR exists only on Windows 11." : !hasHdrDisplay ? "No connected display reports HDR support." : ""
        });

        bool stickyKeysDisabled = CheckAccessibilityShortcutsDisabled();
        list.Add(new SystemTweakItem
        {
            Id = "sticky_keys",
            Name = "Disable Sticky, Filter, and Toggle Keys Shortcuts",
            Category = TweakCategory.InputAndDisplay,
            ShortDescription = "Stops five Shift taps, an 8-second Shift hold, or a 5-second Num Lock hold from popping an accessibility dialog over your game.",
            WhyItMatters = "Tapping Shift five times mid-match opens the Sticky Keys prompt and steals focus; holding Right Shift for eight seconds turns on Filter Keys and starts dropping keystrokes. Both are the accessibility shortcuts' defaults. This turns off only the keyboard shortcuts (the features stay available from Settings > Accessibility), which is exactly what the Ease of Access page offers.",
            IsOptimal = stickyKeysDisabled,
            StatusText = stickyKeysDisabled ? "Optimal (Shortcuts Off)" : "Standard (Shortcuts Active)",
            RequiresAdmin = false,
            RequiresReboot = false
        });

        bool mpoDisabled = CheckMpoDisabled();
        list.Add(new SystemTweakItem
        {
            Id = "mpo_disable",
            Name = "Disable Multiplane Overlay (MPO)",
            Category = TweakCategory.InputAndDisplay,
            ShortDescription = "Turns off the DWM's multiplane overlay path - NVIDIA's documented workaround for stutter, flicker, and black screens in windowed/borderless games.",
            WhyItMatters = "Multiplane overlays let the display controller compose a game window without the desktop compositor. On some GPU/driver/monitor combinations that path causes intermittent stutter, flickering, or a momentary black screen when a borderless game is on top of other windows; NVIDIA's support article recommends this exact registry value as the fix. Newer drivers have resolved most cases and the overlay path normally saves a little GPU work and latency, so this is opt-in: turn it on only if you see those symptoms.",
            IsOptimal = mpoDisabled,
            StatusText = mpoDisabled ? "MPO Disabled" : "Standard (MPO Active)",
            RequiresAdmin = true,
            RequiresReboot = true,
            IsOptIn = true
        });

        bool fseDisabled = CheckFseDisabled();
        list.Add(new SystemTweakItem
        {
            Id = "fse_behavior",
            Name = "Disable Fullscreen Optimization Compatibility Shims",
            Category = TweakCategory.InputAndDisplay,
            ShortDescription = "Bypasses legacy DWM compatibility hooks on older DirectX 9 / 11 engines. Can fix micro-stutter and odd frame rate caps in some older games.",
            WhyItMatters = "Prevents micro-stutters, unexpected frame rate caps, and frame-pacing judder in older competitive game engines.",
            IsOptimal = fseDisabled,
            StatusText = fseDisabled ? "Shims Disabled" : "Standard (Default Shims)",
            RequiresAdmin = false,
            RequiresReboot = false,
            // Opt-in: on Windows 11 the fullscreen-optimization path IS the flip-model path that
            // Auto HDR and windowed VRR ride on, so disabling it globally helps a few old DX9/11
            // engines and hurts most modern ones. Per-exe (Compatibility tab) is the better tool.
            IsOptIn = true
        });

        list.Add(BuildNvShaderCacheTweak());
        list.Add(BuildDxShaderCacheTweak());

        // ---------------------------------------------------------------------
        // Category 2: CPU & Scheduling
        // Game Mode thread prioritization and system timer resolution. Power plan, System
        // Responsiveness, and MMCSS Games priority moved to per-game Performance Profiles
        // (see PerformanceProfileService) and are no longer permanent System tweaks.
        // ---------------------------------------------------------------------

        bool ultimatePlanActive = CheckUltimatePlanActive();
        list.Add(new SystemTweakItem
        {
            Id = "power_plan",
            Name = "\"Ultimate Plan - TrayTrigger\" Power Plan (always on)",
            Category = TweakCategory.CpuAndPower,
            ShortDescription = (KeepsCoreParking(CpuTopologyService.GetTopology().Layout)
                    ? "Keeps the CPU at full clock with PCIe/USB power saving off, all the time - not just during a game session. Can cut hitches, at the cost of more heat and power use. " + X3dCoreParkingNote
                    : "Keeps the CPU at full clock with core parking and PCIe/USB power saving off, all the time - not just during a game session. Can cut hitches, at the cost of more heat and power use.")
                + (SystemInfoService.IsLaptop() ? " Laptop detected: this applies on battery too and will cut battery life and raise temperatures." : ""),
            WhyItMatters = "The Windows 'Balanced' plan downclocks cores and parks idle ones during quiet moments, taking 5-15ms to ramp back up. This pins the CPU at 100% min/max state and disables PCIe/USB power-saving states so nothing stutters through a power-state transition. Running this 24/7 (rather than only during a game session via a Performance Profile) trades away idle power savings, heat, and laptop battery life for that headroom at all times, so it's off by default.",
            IsOptimal = ultimatePlanActive,
            StatusText = ultimatePlanActive ? "Optimal (Ultimate Plan - TrayTrigger Active)" : $"Standard ({GetActivePlanFriendlyName()})",
            RequiresAdmin = false,
            RequiresReboot = false,
            IsOptIn = true
        });

        bool gameModeEnabled = CheckGameModeEnabled();
        list.Add(new SystemTweakItem
        {
            Id = "game_mode",
            Name = "Windows Game Mode",
            Category = TweakCategory.CpuAndPower,
            ShortDescription = "Prioritizes game process threads on high-performance cores and halts background updates, so Windows Update doesn't install drivers or ask to restart mid-game.",
            WhyItMatters = "Prevents Windows Update from downloading or installing drivers mid-match and isolates game threads on primary CPU cores.",
            IsOptimal = gameModeEnabled,
            StatusText = gameModeEnabled ? "Optimal (Game Mode On)" : "Standard (Game Mode Off)",
            RequiresAdmin = false,
            RequiresReboot = false
        });

        bool timerResolutionOptimal = CheckTimerResolutionOptimal();
        list.Add(new SystemTweakItem
        {
            Id = "timer_resolution",
            Name = "System Timer Resolution",
            Category = TweakCategory.CpuAndPower,
            ShortDescription = "Lets any program's request for a fine system timer apply system-wide again, instead of only to itself - so games that don't ask for one no longer sit on the coarse 15.6 ms tick, which can show up as stutter.",
            WhyItMatters = "Windows 10 (2004+) and 11 changed timer resolution requests to apply per-process instead of system-wide. Games/engines that don't request a high-resolution timer themselves can silently fall back to the coarse default tick, showing up as stutter or an effective low frame-pacing ceiling. This restores the old system-wide high-precision behavior.",
            IsOptimal = timerResolutionOptimal,
            StatusText = timerResolutionOptimal ? "Optimal (System-Wide High Precision)" : "Standard (Per-Process Default)",
            RequiresAdmin = true,
            RequiresReboot = true
        });

        bool visualFxPerformance = CheckVisualFxPerformance();
        list.Add(new SystemTweakItem
        {
            Id = "visual_fx",
            Name = "Windows Visual Effects (Performance Mode)",
            Category = TweakCategory.CpuAndPower,
            ShortDescription = "Disables desktop window minimize animations and drop shadows to reduce compositor load. Little effect on games.",
            WhyItMatters = "Frees a small amount of Desktop Window Manager (DWM) GPU overhead. On modern GPUs/compositors the gaming performance impact is marginal - this is mostly a visual-polish-for-a-small-gain tradeoff, so it's off by default and left to you to decide.",
            IsOptimal = visualFxPerformance,
            StatusText = visualFxPerformance ? "Optimal (Performance Profile)" : "Standard (Visual Effects On)",
            RequiresAdmin = false,
            RequiresReboot = false,
            IsOptIn = true
        });

        // ---------------------------------------------------------------------
        // Category 3: Network & Background
        // Ordered: raw TCP/IP stack tweaks first, then background bandwidth users,
        // then background compute users, then Game Bar-related features last.
        // ---------------------------------------------------------------------

        bool netThrottlingDisabled = CheckNetworkThrottlingDisabled();
        list.Add(new SystemTweakItem
        {
            Id = "net_throttling",
            Name = "Disable MMCSS Network Throttling",
            Category = TweakCategory.NetworkAndBackground,
            ShortDescription = "Lifts the packet-rate cap Windows applies to non-multimedia traffic while audio or video is playing. May help online games while Discord or music runs; not guaranteed.",
            WhyItMatters = "MMCSS's NetworkThrottlingIndex can cap non-multimedia network throughput while a multimedia task (like game audio) is active - potentially relevant on 64/128-tick competitive servers when Discord or audio is also running. The real-world gaming benefit isn't guaranteed and varies by system; some testing has also found disabling it can increase NDIS DPC activity, so treat this as a situational tweak rather than a sure win.",
            IsOptimal = netThrottlingDisabled,
            StatusText = netThrottlingDisabled ? "Optimal (Uncapped Packet Rate)" : "Standard (Throttled)",
            RequiresAdmin = true,
            // MMCSS reads its SystemProfile values at start-up; a restart is what makes this real.
            RequiresReboot = true
        });

        bool nagleDisabled = CheckNagleDisabled();
        list.Add(new SystemTweakItem
        {
            Id = "nagle_disable",
            Name = "Disable Nagle's Algorithm (TCP Send Delay)",
            Category = TweakCategory.NetworkAndBackground,
            ShortDescription = "Sends small TCP packets immediately instead of batching them. Rarely matters for games, which use UDP; it can only lower lag in the few that use TCP.",
            WhyItMatters = "Real-time multiplayer games (FPS/MOBA-style) overwhelmingly use UDP for latency-sensitive traffic specifically to avoid Nagle/ACK-delay coupling in the first place - TCP in a modern game is typically reserved for matchmaking/chat/patching, where the delay doesn't matter. A TCP-based app that actually cares about latency can also request TCP_NODELAY itself. This makes the tweak largely situational rather than a broad win, so it's off by default.",
            IsOptimal = nagleDisabled,
            StatusText = nagleDisabled ? "Nagle Disabled" : "Standard (Nagle Enabled)",
            RequiresAdmin = true,
            // TcpAckFrequency/TCPNoDelay are read when the interface binds - restart (or
            // disable/enable the adapter) to apply.
            RequiresReboot = true,
            IsOptIn = true
        });

        bool deliveryOptDisabled = CheckDeliveryOptimizationDisabled();
        list.Add(new SystemTweakItem
        {
            Id = "delivery_opt",
            Name = "Disable Delivery Optimization",
            Category = TweakCategory.NetworkAndBackground,
            ShortDescription = "Stops Windows from silently seeding and uploading updates to other computers.",
            WhyItMatters = "Windows P2P update sharing can secretly saturate your upstream bandwidth, causing sudden 150ms+ ping spikes and packet loss mid-match.",
            IsOptimal = deliveryOptDisabled,
            StatusText = deliveryOptDisabled ? "Optimal (P2P Uploads Disabled)" : "Standard (P2P Uploading Active)",
            RequiresAdmin = true,
            RequiresReboot = false
        });

        bool gameDvrDisabled = CheckGameDvrDisabled();
        list.Add(new SystemTweakItem
        {
            Id = "game_dvr",
            Name = "Disable Game Bar Captures and Background Recording",
            Category = TweakCategory.NetworkAndBackground,
            ShortDescription = "Turns off Game Bar's capture feature, including the continuous background recording loop that writes clips to disk. Windows stops recording your gameplay in the background.",
            WhyItMatters = "Background recording (\"Record what happened\") constantly ties up NVENC/AMD GPU encoders and writes temporary files to your SSD, introducing encoder contention and frame dips. This disables Game Bar capture as a whole - background recording, Win+Alt+R manual recording, and Game Bar screenshots - so use OBS/ShadowPlay/ReLive for clips if you want them.",
            IsOptimal = gameDvrDisabled,
            StatusText = gameDvrDisabled ? "Optimal (Background DVR Off)" : "Standard (Recording In Background)",
            RequiresAdmin = false,
            RequiresReboot = false
        });

        bool telemetryDisabled = CheckTelemetryDisabled();
        list.Add(new SystemTweakItem
        {
            Id = "telemetry_sweeps",
            Name = "Disable Diagnostic Telemetry Sweeps",
            Category = TweakCategory.NetworkAndBackground,
            ShortDescription = "Sets the telemetry policy to its lowest level to reduce automated background collection tasks. Windows collects and sends less diagnostic data.",
            WhyItMatters = "Lowers how often Windows CompatTelRunner and related diagnostic tasks spin up CPU threads and disk I/O in the background. On Home/Pro editions Windows silently floors this policy at \"Basic\" rather than fully off (only Enterprise/Education can reach zero), so treat this as a reduction, not a complete elimination, of telemetry activity.",
            IsOptimal = telemetryDisabled,
            StatusText = telemetryDisabled ? "Optimal (Telemetry Minimal)" : "Standard (Full Telemetry)",
            RequiresAdmin = true,
            RequiresReboot = false
        });

        bool gameBarDisabled = CheckGameBarDisabled();
        list.Add(new SystemTweakItem
        {
            Id = "game_bar_overlay",
            Name = "Disable Xbox Game Bar Overlay",
            Category = TweakCategory.NetworkAndBackground,
            ShortDescription = "Disables the background GameBar overlay processes if you use Steam/Discord overlays. The Xbox overlay no longer opens over your games.",
            WhyItMatters = "Frees ~150MB of RAM and prevents overlay hook collisions with OBS, RivaTuner, or Discord.",
            IsOptimal = gameBarDisabled,
            StatusText = gameBarDisabled ? "Optimal (Overlay Disabled)" : "Standard (Overlay Active)",
            RequiresAdmin = false,
            RequiresReboot = false
        });

        var wuDriversExcluded = CheckWuDriversExcluded();
        list.Add(new SystemTweakItem
        {
            Id = "wu_driver_exclude",
            Name = "Exclude Drivers from Windows Update",
            Category = TweakCategory.NetworkAndBackground,
            ShortDescription = "Stops Windows Update from replacing your GPU, chipset, and audio drivers with whatever version it has on offer.",
            WhyItMatters = "Windows Update can swap a pinned GPU driver for an older or newer one with no warning - a classic cause of \"my game started stuttering this week\". This is Microsoft's documented group policy (Exclude drivers from quality updates). Trade-off: you now own driver updates yourself, through the GPU vendor's app or the manufacturer's site, so it's opt-in.",
            IsOptimal = wuDriversExcluded,
            StatusText = wuDriversExcluded ? "Drivers Excluded from WU" : "Standard (WU may install drivers)",
            RequiresAdmin = true,
            RequiresReboot = false,
            IsOptIn = true
        });

        bool prioritySeparationOptimal = CheckPrioritySeparationOptimal();
        list.Add(new SystemTweakItem
        {
            Id = "priority_separation",
            Name = "Foreground Priority Boost",
            Category = TweakCategory.CpuAndPower,
            ShortDescription = "Gives the foreground program short, variable CPU quanta with a 3:1 boost over background processes, so the game you're playing keeps the CPU when background apps want it.",
            WhyItMatters = "The documented scheduler setting behind System Properties > Performance > \"Adjust for best performance of: Programs\". Windows client already favours the foreground (0x02); 0x26 sharpens it with shorter quanta so a CPU-bound game keeps the core when Discord, a browser, or an updater wants it. Modest, real, and reversible to the exact prior value - but it can make heavy background work (encoding, compiling) slower while a game has focus, so it's opt-in.",
            IsOptimal = prioritySeparationOptimal,
            StatusText = prioritySeparationOptimal ? "Foreground Boost (0x26)" : "Standard scheduling",
            RequiresAdmin = true,
            RequiresReboot = false,
            IsOptIn = true
        });

        // ---------------------------------------------------------------------
        // Category 4: Security & Advanced
        // ---------------------------------------------------------------------

        bool hvciRunning = CheckHvciActive();
        list.Add(new SystemTweakItem
        {
            Id = "core_isolation",
            Name = "Core Isolation / Memory Integrity (HVCI)",
            Category = TweakCategory.SecurityAndAdvanced,
            ShortDescription = "Kernel driver protection that costs some CPU headroom in games. Status only - change it in Windows Security.",
            WhyItMatters = "Microsoft has documented a CPU frame rate penalty (roughly 3-8%) in certain games while HVCI is enabled, but it's also a real security boundary against kernel-level exploits and vulnerable driver attacks. This is informational only - weigh the tradeoff yourself and change it in Windows Security if you want to. The state shown is what is running now (Win32_DeviceGuard), which lags the Windows Security switch until you restart.",
            // Informational: IsOptimal here means "feature is ON"; the row shows a neutral ON/OFF
            // badge and is excluded from the optimization score, so turning a security boundary
            // off is never presented as an "optimization".
            IsOptimal = hvciRunning,
            StatusText = hvciRunning ? "Memory Integrity running" : "Memory Integrity off",
            // Status-only: TrayTrigger never writes this, so no ADMIN / RESTART badge - those
            // badges describe what *changing* a row costs, and this row cannot be changed here.
            RequiresAdmin = false,
            RequiresReboot = false,
            CanToggle = false, // Must be changed in Windows Defender GUI safely
            HasCustomAction = true,
            CustomActionLabel = "Open Core Isolation Settings",
            IsInformational = true
        });

        return list;
    }

    // =========================================================================
    // System Restore Point (safety net before bulk tweak changes)
    // =========================================================================

    /// <summary>
    /// Creates a Windows System Restore checkpoint via PowerShell's Checkpoint-Computer so bulk
    /// tweak changes (preset apply / reset-all) can be rolled back from Windows' own Recovery UI
    /// if something goes wrong. Best-effort: returns false (never throws) if System Restore is
    /// disabled for the volume, the user cancels an elevation prompt, or Windows silently skips
    /// the checkpoint under its built-in "one restore point per 24h" throttle.
    /// </summary>
    public static bool CreateSystemRestorePoint(string description)
    {
        // Snapshot creation can take several seconds - a generous timeout, matching the
        // elevated-write pattern used elsewhere in this service.
        string psCommand = $"try {{ Checkpoint-Computer -Description {ElevatedPowerShell.QuoteLiteral(description)} -RestorePointType MODIFY_SETTINGS -ErrorAction Stop }} catch {{ exit 1 }}";
        return ElevatedPowerShell.Run(psCommand, TimeSpan.FromSeconds(60), "SystemTweaks");
    }

    // =========================================================================
    // Tweak Application & Reversion
    // =========================================================================

    public bool ApplyTweak(string tweakId, bool enableOptimal)
    {
        try
        {
            bool result = tweakId switch
            {
                "mouse_accel" => SetMouseAcceleration(!enableOptimal),
                "hags" => SetHags(enableOptimal),
                "windowed_opts" => SetWindowedOpts(enableOptimal),
                "fse_behavior" => SetFseDisabled(enableOptimal),
                "power_plan" => SetPowerPlan(enableOptimal),
                "game_mode" => SetGameMode(enableOptimal),
                "timer_resolution" => SetTimerResolution(enableOptimal),
                "visual_fx" => SetVisualFx(enableOptimal),
                "net_throttling" => SetNetworkThrottling(enableOptimal),
                "nagle_disable" => SetNagleDisabled(enableOptimal),
                "delivery_opt" => SetDeliveryOptimization(enableOptimal),
                "game_dvr" => SetGameDvr(!enableOptimal),
                "telemetry_sweeps" => SetTelemetry(!enableOptimal),
                "game_bar_overlay" => SetGameBar(!enableOptimal),
                "vrr_global" => SetVrr(enableOptimal),
                "auto_hdr" => SetAutoHdr(enableOptimal),
                "sticky_keys" => SetAccessibilityShortcutsDisabled(enableOptimal),
                "mpo_disable" => SetMpoDisabled(enableOptimal),
                "wu_driver_exclude" => SetWuDriversExcluded(enableOptimal),
                "priority_separation" => SetPrioritySeparation(enableOptimal),
                "nv_shader_cache" => SetNvShaderCacheUnlimited(enableOptimal),
                "dx_shader_cache" => SetDxShaderCacheKept(enableOptimal),
                _ => false
            };

            LoggingService.Info("SystemTweaks", $"Tweak '{tweakId}' -> {(enableOptimal ? "Optimal" : "Default")}: {(result ? "succeeded" : "failed")}.");
            return result;
        }
        catch (Exception ex)
        {
            LoggingService.Error("SystemTweaks", $"Failed to toggle tweak '{tweakId}'", ex);
            return false;
        }
    }

    /// <summary>
    /// Re-reads the real current state of a tweak straight from the system, the same Check used
    /// to build <see cref="GetAllTweaks"/>. Callers should trust this over an <see cref="ApplyTweak"/>
    /// return value, since an elevated write's success/failure can be reported wrong (e.g. a slow
    /// UAC prompt) while the underlying registry/system state is the ground truth.
    /// </summary>
    public bool GetTweakState(string tweakId)
    {
        return tweakId switch
        {
            "mouse_accel" => CheckMouseAccelerationDisabled(),
            "hags" => CheckHagsEnabled(),
            "windowed_opts" => CheckWindowedOptsEnabled(),
            "fse_behavior" => CheckFseDisabled(),
            "power_plan" => CheckUltimatePlanActive(),
            "game_mode" => CheckGameModeEnabled(),
            "timer_resolution" => CheckTimerResolutionOptimal(),
            "visual_fx" => CheckVisualFxPerformance(),
            "net_throttling" => CheckNetworkThrottlingDisabled(),
            "nagle_disable" => CheckNagleDisabled(),
            "delivery_opt" => CheckDeliveryOptimizationDisabled(),
            "game_dvr" => CheckGameDvrDisabled(),
            "telemetry_sweeps" => CheckTelemetryDisabled(),
            "game_bar_overlay" => CheckGameBarDisabled(),
            "vrr_global" => CheckVrrEnabled(),
            "auto_hdr" => CheckAutoHdrEnabled(),
            "sticky_keys" => CheckAccessibilityShortcutsDisabled(),
            "mpo_disable" => CheckMpoDisabled(),
            "wu_driver_exclude" => CheckWuDriversExcluded(),
            "priority_separation" => CheckPrioritySeparationOptimal(),
            "core_isolation" => CheckHvciActive(),
            "nv_shader_cache" => CheckNvShaderCacheUnlimited(),
            "dx_shader_cache" => CheckDxShaderCacheKept(),
            _ => false
        };
    }

    /// <summary>
    /// Tweak IDs the preset/reset actions apply that require a restart to fully take effect -
    /// used by the UI to decide whether to show a single consolidated restart prompt.
    /// </summary>
    public static readonly string[] RebootRequiredTweakIds = { "hags", "timer_resolution", "net_throttling", "nagle_disable", "mpo_disable" };

    private const string SystemProfileKey = @"SOFTWARE\Microsoft\Windows NT\CurrentVersion\Multimedia\SystemProfile";
    private const string DeliveryOptPolicyKey = @"SOFTWARE\Policies\Microsoft\Windows\DeliveryOptimization";
    private const string DataCollectionPolicyKey = @"SOFTWARE\Policies\Microsoft\Windows\DataCollection";
    private const string GraphicsDriversKey = @"SYSTEM\CurrentControlSet\Control\GraphicsDrivers";
    private const string KernelKey = @"SYSTEM\CurrentControlSet\Control\Session Manager\kernel";
    private const string DwmKey = @"SOFTWARE\Microsoft\Windows\Dwm";
    private const string WindowsUpdatePolicyKey = @"SOFTWARE\Policies\Microsoft\Windows\WindowsUpdate";
    private const string PriorityControlKey = @"SYSTEM\CurrentControlSet\Control\PriorityControl";

    /// <summary>
    /// Applies every recommended tweak (available, toggleable, not opt-in, not informational - see
    /// <see cref="SystemTweakItem.IsRecommended"/>) that isn't already optimal. HKCU/SPI tweaks
    /// go one by one; every HKLM write is folded into a single elevated reg import so the preset
    /// costs at most one UAC prompt.
    /// </summary>
    public void ApplyRecommendedPerformancePreset()
    {
        var recommended = GetAllTweaks().Where(t => t.IsRecommended && !t.IsOptimal).Select(t => t.Id).ToHashSet(StringComparer.Ordinal);
        if (recommended.Count == 0) return;

        foreach (var id in new[] { "mouse_accel", "windowed_opts", "vrr_global", "game_mode", "game_dvr", "game_bar_overlay", "sticky_keys", "nv_shader_cache" })
        {
            if (recommended.Contains(id)) ApplyTweak(id, true);
        }

        var writes = new List<(string SubKey, string ValueName, object Value, RegistryValueKind Kind)>();
        if (recommended.Contains("net_throttling")) writes.Add((SystemProfileKey, "NetworkThrottlingIndex", unchecked((int)0xFFFFFFFF), RegistryValueKind.DWord));
        if (recommended.Contains("delivery_opt")) writes.Add((DeliveryOptPolicyKey, "DODownloadMode", 0, RegistryValueKind.DWord));
        if (recommended.Contains("telemetry_sweeps")) writes.Add((DataCollectionPolicyKey, "AllowTelemetry", 0, RegistryValueKind.DWord));
        if (recommended.Contains("hags")) writes.Add((GraphicsDriversKey, "HwSchMode", 2, RegistryValueKind.DWord));
        if (recommended.Contains("timer_resolution")) writes.Add((KernelKey, "GlobalTimerResolutionRequests", 1, RegistryValueKind.DWord));
        if (recommended.Contains("dx_shader_cache"))
        {
            CaptureDxShaderCachePrior();
            writes.Add((DxShaderCacheHandlerKey, AutorunValue, 0, RegistryValueKind.DWord));
        }
        if (writes.Count > 0)
        {
            bool ok = SetHklmValuesBatch(writes.ToArray());
            LoggingService.Info("SystemTweaks", $"Preset: {writes.Count} HKLM value(s) {(ok ? "written" : "failed - UAC cancelled or reg import error")}.");
        }
    }

    public void ResetToDefaults(IEnumerable<string> tweakIds)
    {
        var ids = tweakIds.ToHashSet(StringComparer.Ordinal);
        if (ids.Count == 0) return;

        foreach (var id in new[] { "mouse_accel", "power_plan", "windowed_opts", "vrr_global", "auto_hdr", "fse_behavior", "game_dvr", "visual_fx", "game_bar_overlay", "sticky_keys", "nv_shader_cache" })
        {
            if (ids.Contains(id)) ApplyTweak(id, false);
        }

        // Game Mode is on by default, so "what it was before TrayTrigger" is on. Switching it off
        // here turned off a Windows default on every machine that still had it; removing the
        // values hands the choice back to Windows instead.
        if (ids.Contains("game_mode")) RestoreGameModeDefault();

        // Policy values and driver-decides switches: on a stock machine they are simply absent, so
        // "reset" restores that absence rather than writing a different fixed number.
        var entries = new List<RegFileEntry>();
        if (ids.Contains("hags")) entries.Add(new RegFileEntry(GraphicsDriversKey, "HwSchMode", null, RegistryValueKind.None, Delete: true));
        if (ids.Contains("timer_resolution")) entries.Add(new RegFileEntry(KernelKey, "GlobalTimerResolutionRequests", 0, RegistryValueKind.DWord, Delete: false));
        if (ids.Contains("net_throttling")) entries.Add(new RegFileEntry(SystemProfileKey, "NetworkThrottlingIndex", 10, RegistryValueKind.DWord, Delete: false));
        if (ids.Contains("delivery_opt")) entries.Add(new RegFileEntry(DeliveryOptPolicyKey, "DODownloadMode", null, RegistryValueKind.None, Delete: true));
        if (ids.Contains("telemetry_sweeps")) entries.Add(new RegFileEntry(DataCollectionPolicyKey, "AllowTelemetry", null, RegistryValueKind.None, Delete: true));
        if (ids.Contains("mpo_disable")) entries.Add(new RegFileEntry(DwmKey, "OverlayTestMode", null, RegistryValueKind.None, Delete: true));
        if (ids.Contains("wu_driver_exclude")) entries.Add(new RegFileEntry(WindowsUpdatePolicyKey, "ExcludeWUDriversInQualityUpdate", null, RegistryValueKind.None, Delete: true));
        if (ids.Contains("dx_shader_cache")) entries.Add(RestoreDxShaderCacheEntry());
        if (ids.Contains("priority_separation"))
        {
            string? prior = PeekPrior("priority_separation");
            entries.Add(int.TryParse(prior, out int priorValue)
                ? new RegFileEntry(PriorityControlKey, "Win32PrioritySeparation", priorValue, RegistryValueKind.DWord, Delete: false)
                : new RegFileEntry(PriorityControlKey, "Win32PrioritySeparation", 2, RegistryValueKind.DWord, Delete: false));
        }
        if (ids.Contains("nagle_disable"))
        {
            foreach (var name in GetTcpInterfaceNames())
            {
                entries.Add(new RegFileEntry($@"{TcpInterfacesPath}\{name}", "TcpAckFrequency", null, RegistryValueKind.None, Delete: true));
                entries.Add(new RegFileEntry($@"{TcpInterfacesPath}\{name}", "TCPNoDelay", null, RegistryValueKind.None, Delete: true));
            }
        }

        if (entries.Count > 0)
        {
            bool ok = ApplyHklmEntries(entries);
            LoggingService.Info("SystemTweaks", $"Reset: {entries.Count} HKLM change(s) {(ok ? "applied" : "failed - UAC cancelled or reg import error")}.");
            // The records of what was there go only once it's back: a cancelled administrator
            // prompt changed nothing, and the next Put Back still needs them.
            if (ok)
            {
                if (ids.Contains("dx_shader_cache")) TakePrior("dx_shader_cache");
                if (ids.Contains("priority_separation")) TakePrior("priority_separation");
            }
        }
    }

    /// <summary>Writes and deletes together: direct when elevated, one reg import (one prompt) otherwise.</summary>
    internal static bool ApplyHklmEntries(List<RegFileEntry> entries)
    {
        if (entries.Count == 0) return true;
        if (!IsElevated) return RunElevatedRegImport(entries);

        bool allOk = true;
        foreach (var e in entries)
        {
            allOk &= e.Delete
                ? DeleteHklmValue(e.SubKey, e.ValueName)
                : SetHklmValuesBatch((e.SubKey, e.ValueName, e.Value!, e.Kind));
        }
        return allOk;
    }

    private static List<string> GetTcpInterfaceNames()
    {
        try
        {
            using var interfacesKey = Registry.LocalMachine.OpenSubKey(TcpInterfacesPath);
            return interfacesKey == null ? new List<string>() : new List<string>(interfacesKey.GetSubKeyNames());
        }
        catch (Exception ex)
        {
            LoggingService.Warn("SystemTweaks", $"Could not enumerate TCP interfaces: {ex.Message}");
            return new List<string>();
        }
    }

    private static bool ResetDeliveryOptimizationToDefault() => DeleteHklmValue(DeliveryOptPolicyKey, "DODownloadMode");
    private static bool ResetTelemetryToDefault() => DeleteHklmValue(DataCollectionPolicyKey, "AllowTelemetry");

    private static bool ResetNagleToDefault()
    {
        try
        {
            List<string> interfaceNames;
            using (var interfacesKey = Registry.LocalMachine.OpenSubKey(TcpInterfacesPath))
            {
                if (interfacesKey == null) return false;
                interfaceNames = new List<string>(interfacesKey.GetSubKeyNames());
            }

            if (interfaceNames.Count == 0) return false;

            var deletes = new List<(string SubKey, string ValueName)>();
            foreach (var name in interfaceNames)
            {
                string subKey = $@"{TcpInterfacesPath}\{name}";
                deletes.Add((subKey, "TcpAckFrequency"));
                deletes.Add((subKey, "TCPNoDelay"));
            }

            return DeleteHklmValuesBatch(deletes.ToArray());
        }
        catch (Exception ex)
        {
            LoggingService.Warn("SystemTweaks", $"ResetNagleToDefault failed: {ex.Message}");
            return false;
        }
    }

    // =========================================================================
    // Check Implementations
    // =========================================================================

    private static bool CheckMouseAccelerationDisabled()
    {
        const string mouse = @"Control Panel\Mouse";
        return RegistryValues.Read(Registry.CurrentUser, mouse, "MouseSpeed", "SystemTweaks") as string == "0"
            && RegistryValues.Read(Registry.CurrentUser, mouse, "MouseThreshold1", "SystemTweaks") as string == "0"
            && RegistryValues.Read(Registry.CurrentUser, mouse, "MouseThreshold2", "SystemTweaks") as string == "0";
    }

    /// <summary>
    /// HAGS as it will be: off when the driver (D3DKMT WDDM 2.7 caps) reports no support, as "2" there changes nothing;
    /// else the request in HwSchMode (2 on, 1 off) once one is made, which Windows applies at the next restart; with
    /// none, what the driver runs, since an absent value on a modern driver often means HAGS is on by default. The
    /// driver's own report changes only after that restart, so reading it alone made a change that worked look refused.
    /// </summary>
    private static bool CheckHagsEnabled(HagsQuery.HagsState? known = null)
    {
        var state = known ?? HagsQuery.Query();
        if (state.Queried && !state.Supported) return false;
        int? requested = RegistryValues.Dword(Registry.LocalMachine, GraphicsDriversKey, "HwSchMode", "SystemTweaks");
        if (requested is 1 or 2) return requested == 2;
        return state.Queried && state.Enabled;
    }

    private static bool CheckWindowedOptsEnabled() => IsWindows11 && DirectXGlobalSettings.IsEnabled(DirectXGlobalSettings.SwapEffectUpgrade);
    private static bool CheckVrrEnabled() => IsWindows11 && DirectXGlobalSettings.IsEnabled(DirectXGlobalSettings.Vrr);
    private static bool CheckAutoHdrEnabled() => IsWindows11 && DirectXGlobalSettings.IsEnabled(DirectXGlobalSettings.AutoHdr);

    private static bool HasHdrCapableDisplay()
    {
        try { return HdrControlService.GetDisplayStates().Any(s => s.Supported); }
        catch (Exception ex) { LoggingService.Swallowed("SystemTweaks", ex, "asking whether a display supports HDR"); return false; }
    }

    private static bool CheckFseDisabled()
    {
        // GameDVR_FSEBehavior only takes effect when GameDVR_HonorUserFSEBehaviorMode=1 -
        // without it Windows ignores the behavior override, so both must be checked.
        const string store = @"System\GameConfigStore";
        return RegistryValues.Dword(Registry.CurrentUser, store, "GameDVR_FSEBehavior", "SystemTweaks") == 2
            && RegistryValues.Dword(Registry.CurrentUser, store, "GameDVR_HonorUserFSEBehaviorMode", "SystemTweaks") == 1;
    }

    private static bool CheckUltimatePlanActive()
    {
        try
        {
            string? activeGuid = GetActivePowerSchemeGuid();
            if (!string.IsNullOrWhiteSpace(activeGuid))
            {
                using var schemeKey = Registry.LocalMachine.OpenSubKey(
                    $@"SYSTEM\CurrentControlSet\Control\Power\User\PowerSchemes\{activeGuid}");
                string? friendlyName = schemeKey?.GetValue("FriendlyName") as string;
                if (string.Equals(friendlyName, UltimatePlanName, StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
            }
        }
        catch (Exception ex) { LoggingService.Swallowed("SystemTweaks", ex); }

        // Fallback: query via powercfg /getactivescheme directly
        try
        {
            string output = RunPowercfg("/getactivescheme");
            if (output.Contains(UltimatePlanName, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }
        catch (Exception ex) { LoggingService.Swallowed("SystemTweaks", ex); }

        return false;
    }

    private static string GetActivePlanFriendlyName()
    {
        try
        {
            string? activeGuid = GetActivePowerSchemeGuid();
            if (!string.IsNullOrWhiteSpace(activeGuid))
            {
                using var schemeKey = Registry.LocalMachine.OpenSubKey(
                    $@"SYSTEM\CurrentControlSet\Control\Power\User\PowerSchemes\{activeGuid}");
                string? friendlyName = schemeKey?.GetValue("FriendlyName") as string;
                if (!string.IsNullOrWhiteSpace(friendlyName) && !friendlyName.StartsWith('@'))
                {
                    return friendlyName;
                }
            }
        }
        catch (Exception ex) { LoggingService.Swallowed("SystemTweaks", ex); }

        try
        {
            string output = RunPowercfg("/getactivescheme");
            int startParen = output.IndexOf('(');
            int endParen = output.LastIndexOf(')');
            if (startParen >= 0 && endParen > startParen)
            {
                string name = output.Substring(startParen + 1, endParen - startParen - 1).Trim();
                if (!string.IsNullOrWhiteSpace(name))
                {
                    return name;
                }
            }
        }
        catch (Exception ex) { LoggingService.Swallowed("SystemTweaks", ex); }

        return "Balanced";
    }

    private static bool CheckGameModeEnabled()
    {
        // Absent (or unreadable) = Windows' default, on.
        var val = RegistryValues.Read(Registry.CurrentUser, @"Software\Microsoft\GameBar", "AllowAutoGameMode", "SystemTweaks");
        return val == null || (val is int i && i != 0);
    }

    internal const string UltimatePlanName = "Ultimate Plan - TrayTrigger";
    internal const string MmcssGamesTaskPath = @"SOFTWARE\Microsoft\Windows NT\CurrentVersion\Multimedia\SystemProfile\Tasks\Games";

    private static bool CheckTimerResolutionOptimal()
    {
        return RegistryValues.Dword(Registry.LocalMachine, @"SYSTEM\CurrentControlSet\Control\Session Manager\kernel", "GlobalTimerResolutionRequests", "SystemTweaks") == 1;
    }

    private static int? ReadVisualFxMarker()
    {
        return RegistryValues.Dword(Registry.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\Explorer\VisualEffects", "VisualFXSetting", "SystemTweaks");
    }

    /// <summary>The marker recorded with the tweak's prior state: its number, "none" when the value did not exist, null when none was recorded.</summary>
    internal static string? PriorVisualFxMarker(string prior)
    {
        foreach (var part in prior.Split(';'))
        {
            if (!part.StartsWith("fx=", StringComparison.Ordinal)) continue;
            string value = part[3..];
            return value == "none" || (int.TryParse(value, out int n) && n is >= 0 and <= 3) ? value : null;
        }
        return null;
    }

    private static bool CheckVisualFxPerformance()
    {
        // VisualFXSetting alone is just a status marker Windows' own dialog writes - it doesn't
        // reliably reflect whether animations/shadows are actually off. Query the live OS state
        // of the two effects this tweak actually controls instead.
        try
        {
            return !GetMinimizeAnimationEnabled() && !GetDropShadowEnabled();
        }
        catch (Exception ex) { LoggingService.Swallowed("SystemTweaks", ex); }
        return false;
    }

    private static bool GetMinimizeAnimationEnabled()
    {
        var info = new ANIMATIONINFO { cbSize = (uint)Marshal.SizeOf<ANIMATIONINFO>() };
        if (SystemParametersInfoAnimation(SPI_GETANIMATION, info.cbSize, ref info, 0))
        {
            return info.iMinAnimate != 0;
        }
        return true; // assume Windows' default (on) if the query fails
    }

    private static bool GetDropShadowEnabled()
    {
        IntPtr buffer = Marshal.AllocHGlobal(sizeof(int));
        try
        {
            Marshal.WriteInt32(buffer, 1);
            if (SystemParametersInfo(SPI_GETDROPSHADOW, 0, buffer, 0))
            {
                return Marshal.ReadInt32(buffer) != 0;
            }
            return true; // assume Windows' default (on) if the query fails
        }
        finally
        {
            Marshal.FreeHGlobal(buffer);
        }
    }

    private static bool CheckNetworkThrottlingDisabled()
    {
        return RegistryValues.Dword(Registry.LocalMachine, @"SOFTWARE\Microsoft\Windows NT\CurrentVersion\Multimedia\SystemProfile", "NetworkThrottlingIndex", "SystemTweaks")
            is int i && ((uint)i == 0xFFFFFFFF || i == -1);
    }

    private const string TcpInterfacesPath = @"SYSTEM\CurrentControlSet\Services\Tcpip\Parameters\Interfaces";

    private static bool CheckNagleDisabled()
    {
        try
        {
            using var interfacesKey = Registry.LocalMachine.OpenSubKey(TcpInterfacesPath);
            if (interfacesKey == null) return false;

            var subKeyNames = interfacesKey.GetSubKeyNames();
            if (subKeyNames.Length == 0) return false;

            // Optimal only when every network adapter interface has both values set - a single
            // untouched adapter (e.g. a VPN or virtual adapter added later) means Nagle is still
            // in effect for traffic routed through it.
            foreach (var name in subKeyNames)
            {
                using var ifaceKey = interfacesKey.OpenSubKey(name);
                if (ifaceKey == null) continue;

                var ack = ifaceKey.GetValue("TcpAckFrequency");
                var noDelay = ifaceKey.GetValue("TCPNoDelay");
                bool ackOk = ack is int a && a == 1;
                bool noDelayOk = noDelay is int nd && nd == 1;
                if (!ackOk || !noDelayOk) return false;
            }
            return true;
        }
        catch (Exception ex) { LoggingService.Swallowed("SystemTweaks", ex); }
        return false;
    }

    private static bool CheckDeliveryOptimizationDisabled()
    {
        // Either the policy TrayTrigger writes, or the user's own Settings choice ("Allow
        // downloads from other PCs" off, stored under CurrentVersion\...\Config) counts.
        return RegistryValues.Dword(Registry.LocalMachine, DeliveryOptPolicyKey, "DODownloadMode", "SystemTweaks") is 0 or 99 or 100
            || RegistryValues.Dword(Registry.LocalMachine, @"SOFTWARE\Microsoft\Windows\CurrentVersion\DeliveryOptimization\Config", "DODownloadMode", "SystemTweaks") is 0 or 99 or 100;
    }

    private static bool CheckGameDvrDisabled()
    {
        return RegistryValues.Dword(Registry.CurrentUser, @"System\GameConfigStore", "GameDVR_Enabled", "SystemTweaks") == 0;
    }

    private static bool CheckTelemetryDisabled()
    {
        return RegistryValues.Dword(Registry.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows\DataCollection", "AllowTelemetry", "SystemTweaks") == 0;
    }

    private static bool CheckGameBarDisabled()
    {
        // UseNexusForGameBarEnabled is the actual Xbox Game Bar overlay toggle.
        // (AppCaptureEnabled under CurrentVersion\GameDVR is a different setting - it's
        // Game DVR clip recording, owned by the separate "game_dvr" tweak.)
        return RegistryValues.Dword(Registry.CurrentUser, @"Software\Microsoft\GameBar", "UseNexusForGameBarEnabled", "SystemTweaks") == 0;
    }

    /// <summary>
    /// Whether Memory Integrity is *running* now (Win32_DeviceGuard.SecurityServicesRunning
    /// contains 2), which is what a game actually pays for. The registry "Enabled" value is only
    /// the switch position and lags a change in Windows Security until the next restart, so it's
    /// the fallback.
    /// </summary>
    private static bool CheckHvciActive()
    {
        try
        {
            using var searcher = new System.Management.ManagementObjectSearcher(
                @"root\Microsoft\Windows\DeviceGuard", "SELECT SecurityServicesRunning FROM Win32_DeviceGuard");
            using var found = searcher.Get();
            foreach (System.Management.ManagementObject obj in found)
            {
                using (obj)
                {
                    if (obj["SecurityServicesRunning"] is uint[] running)
                    {
                        return Array.IndexOf(running, 2u) >= 0;
                    }
                }
            }
        }
        catch (Exception ex)
        {
            LoggingService.Verbose("SystemTweaks", $"Win32_DeviceGuard query failed, falling back to registry: {ex.Message}");
        }

        return RegistryValues.Dword(Registry.LocalMachine, @"SYSTEM\CurrentControlSet\Control\DeviceGuard\Scenarios\HypervisorEnforcedCodeIntegrity", "Enabled", "SystemTweaks") == 1;
    }

    // ---- New in 1.3.6: accessibility shortcuts, MPO, WU driver policy, priority separation ----

    private const string StickyKeysPath = @"Control Panel\Accessibility\StickyKeys";
    private const string FilterKeysPath = @"Control Panel\Accessibility\Keyboard Response";
    private const string ToggleKeysPath = @"Control Panel\Accessibility\ToggleKeys";
    // Windows' defaults are 510 / 126 / 62; clearing the "hotkey active" (0x4) and "hotkey
    // confirmation/sound" (0x8/0x10) bits leaves the features available from Settings but no
    // keyboard shortcut can turn them on: 506 / 122 / 58.
    private const string StickyKeysOff = "506", StickyKeysDefault = "510";
    private const string FilterKeysOff = "122", FilterKeysDefault = "126";
    private const string ToggleKeysOff = "58", ToggleKeysDefault = "62";
    private const int HotkeyActiveFlag = 0x4;

    private static bool CheckAccessibilityShortcutsDisabled()
    {
        try
        {
            return !HotkeyActive(StickyKeysPath) && !HotkeyActive(FilterKeysPath) && !HotkeyActive(ToggleKeysPath);
        }
        catch (Exception ex) { LoggingService.Swallowed("SystemTweaks", ex, "reading the accessibility shortcut keys"); return false; }

        static bool HotkeyActive(string path)
        {
            using var key = Registry.CurrentUser.OpenSubKey(path);
            // Absent = Windows default (hotkey on).
            if (key?.GetValue("Flags") is not string s || !int.TryParse(s, out int flags)) return true;
            return (flags & HotkeyActiveFlag) != 0;
        }
    }

    private static bool SetAccessibilityShortcutsDisabled(bool disable)
    {
        try
        {
            Write(StickyKeysPath, disable ? StickyKeysOff : StickyKeysDefault);
            Write(FilterKeysPath, disable ? FilterKeysOff : FilterKeysDefault);
            Write(ToggleKeysPath, disable ? ToggleKeysOff : ToggleKeysDefault);
            // Windows reads these values only at sign-in; telling it directly makes the change count now.
            SetShortcutLive(SPI_GETSTICKYKEYS, SPI_SETSTICKYKEYS, 8, !disable);
            SetShortcutLive(SPI_GETFILTERKEYS, SPI_SETFILTERKEYS, 24, !disable);
            SetShortcutLive(SPI_GETTOGGLEKEYS, SPI_SETTOGGLEKEYS, 8, !disable);
            NotifySettingsChanged();
            return true;

            static void Write(string path, string flags)
            {
                using var key = Registry.CurrentUser.CreateSubKey(path);
                key?.SetValue("Flags", flags, RegistryValueKind.String);
            }
        }
        catch (Exception ex)
        {
            LoggingService.Warn("SystemTweaks", $"SetAccessibilityShortcutsDisabled failed: {ex.Message}");
            return false;
        }
    }

    private const uint SPI_GETFILTERKEYS = 0x32, SPI_SETFILTERKEYS = 0x33, SPI_GETTOGGLEKEYS = 0x34, SPI_SETTOGGLEKEYS = 0x35,
        SPI_GETSTICKYKEYS = 0x3A, SPI_SETSTICKYKEYS = 0x3B;

    /// <summary>
    /// Turns one accessibility feature's keyboard shortcut on or off for this sign-in. STICKYKEYS, TOGGLEKEYS (8 bytes)
    /// and FILTERKEYS (24 bytes) all start with cbSize and dwFlags; only the "hotkey active" bit changes, so a feature
    /// someone has on stays on.
    /// </summary>
    private static void SetShortcutLive(uint get, uint set, int size, bool active)
    {
        IntPtr buffer = Marshal.AllocHGlobal(size);
        try
        {
            for (int i = 0; i < size; i += 4) Marshal.WriteInt32(buffer, i, 0);
            Marshal.WriteInt32(buffer, 0, size);
            if (!SystemParametersInfo(get, (uint)size, buffer, 0))
            {
                LoggingService.Verbose("SystemTweaks", $"Couldn't read accessibility shortcut 0x{get:X}: error {Marshal.GetLastWin32Error()}.");
                return;
            }
            int flags = Marshal.ReadInt32(buffer, 4);
            Marshal.WriteInt32(buffer, 4, active ? flags | HotkeyActiveFlag : flags & ~HotkeyActiveFlag);
            if (!SystemParametersInfo(set, (uint)size, buffer, SPIF_SENDCHANGE))
                LoggingService.Verbose("SystemTweaks", $"Couldn't set accessibility shortcut 0x{set:X}: error {Marshal.GetLastWin32Error()}.");
        }
        finally
        {
            Marshal.FreeHGlobal(buffer);
        }
    }

    private static bool CheckMpoDisabled()
    {
        return RegistryValues.Dword(Registry.LocalMachine, DwmKey, "OverlayTestMode", "SystemTweaks", "reading the MPO setting") == 5;
    }

    private static bool SetMpoDisabled(bool disable) =>
        disable ? SetHklmDword(DwmKey, "OverlayTestMode", 5) : DeleteHklmValue(DwmKey, "OverlayTestMode");

    private static bool CheckWuDriversExcluded()
    {
        return RegistryValues.Dword(Registry.LocalMachine, WindowsUpdatePolicyKey, "ExcludeWUDriversInQualityUpdate", "SystemTweaks", "reading the driver-update policy") == 1;
    }

    private static bool SetWuDriversExcluded(bool exclude) =>
        exclude ? SetHklmDword(WindowsUpdatePolicyKey, "ExcludeWUDriversInQualityUpdate", 1) : DeleteHklmValue(WindowsUpdatePolicyKey, "ExcludeWUDriversInQualityUpdate");

    // ---- NVIDIA DLSS Indicator -----------------------------------------------------------------
    // Not a tweak row: it is switched from the NVIDIA DLSS card in Settings. It lives here for the
    // elevated HKLM write and the prior-value capture.
    //
    // Two values, one switch. NVIDIA draws two separate overlays and neither says what the other
    // does: ShowDlssIndicator is the corner line with the DLSS version, preset letter and render
    // resolution, and DLSSG_IndicatorText is Streamline's Frame Generation bar across the top -
    // driver and Streamline versions, the API, output and motion-vector resolutions, the frame
    // multiplier, refresh rate, how the game hands over its HUD, and the driver profile in effect.
    // Someone checking whether an override took wants both, and a switch that gave one of them
    // would be a switch you still had to finish by hand in regedit.

    private const string NgxCoreKey = @"SOFTWARE\NVIDIA Corporation\Global\NGXCore";
    private const string DlssIndicatorValue = "ShowDlssIndicator";
    private const string DlssGIndicatorValue = "DLSSG_IndicatorText";

    /// <summary>
    /// NVIDIA ships 1 in its own .reg file, which only draws for developer builds. 0x400 is what
    /// permits a retail game to draw it, matching the documented __NGX_SHOW_INDICATOR=1024.
    /// </summary>
    private const int DlssIndicatorRetail = 0x400;

    /// <summary>
    /// Streamline documents {0, 1, 2} as {off, minimal, detailed} for the Frame Generation bar.
    /// Detailed is the one worth having: minimal drops the resolutions and the profile name, which
    /// are the two things that tell you an override took.
    /// </summary>
    private const int DlssGIndicatorDetailed = 2;

    private static int? ReadNgxValue(string valueName, string what)
    {
        try
        {
            using var key = Registry.LocalMachine.OpenSubKey(NgxCoreKey);
            return key?.GetValue(valueName) is int i ? i : null;
        }
        catch (Exception ex) { LoggingService.Swallowed("SystemTweaks", ex, what); return null; }
    }

    private static int? ReadDlssIndicator() => ReadNgxValue(DlssIndicatorValue, "reading the DLSS indicator setting");

    private static int? ReadDlssGIndicator() => ReadNgxValue(DlssGIndicatorValue, "reading the DLSS Frame Generation indicator setting");

    /// <summary>The driver creates the NGXCore key; without it there is nothing to draw the indicator.</summary>
    public static bool HasNvidiaNgx()
    {
        try
        {
            using var key = Registry.LocalMachine.OpenSubKey(NgxCoreKey);
            return key != null;
        }
        catch (Exception ex) { LoggingService.Swallowed("SystemTweaks", ex, "checking for the NVIDIA registry key"); return false; }
    }

    /// <summary>
    /// On only when both overlays are as this switch leaves them. Either one changed behind us -
    /// NVIDIA App, a driver install, regedit - reads as off, and ticking the box puts both back,
    /// which is the outcome someone reaching for it wants either way.
    /// </summary>
    public static bool IsDlssIndicatorOn() =>
        ReadDlssIndicator() == DlssIndicatorRetail && ReadDlssGIndicator() == DlssGIndicatorDetailed;

    /// <summary>
    /// Turning it off puts back what was there before it was turned on, absent included, for both
    /// values - so a Frame Generation bar the user had set themselves survives the round trip.
    /// Both go in one reg import, so there is one administrator prompt rather than two.
    /// </summary>
    public bool SetDlssIndicator(bool show)
    {
        var entries = new List<RegFileEntry>(2);

        if (show)
        {
            CapturePrior("dlss_indicator", ReadDlssIndicator()?.ToString() ?? "absent");
            CapturePrior("dlss_g_indicator", ReadDlssGIndicator()?.ToString() ?? "absent");
            entries.Add(new RegFileEntry(NgxCoreKey, DlssIndicatorValue, DlssIndicatorRetail, RegistryValueKind.DWord, Delete: false));
            entries.Add(new RegFileEntry(NgxCoreKey, DlssGIndicatorValue, DlssGIndicatorDetailed, RegistryValueKind.DWord, Delete: false));
        }
        else
        {
            entries.Add(RestoreNgxValue("dlss_indicator", DlssIndicatorValue));
            entries.Add(RestoreNgxValue("dlss_g_indicator", DlssGIndicatorValue));
            // The record is let go only once it is back: a declined administrator prompt keeps it for the next try.
            if (!ApplyHklmEntries(entries)) return false;
            ForgetNgxPriors();
            return true;
        }

        return ApplyHklmEntries(entries);
    }

    /// <summary>Lets go of both overlay records once they have been put back.</summary>
    internal void ForgetNgxPriors()
    {
        TakePrior("dlss_indicator");
        TakePrior("dlss_g_indicator");
    }

    /// <summary>
    /// The entry that puts one overlay value back. Absent before means deleting, not writing zero -
    /// zero is a value NVIDIA never had there, and the two are not the same to a driver that checks
    /// whether the value exists.
    /// </summary>
    internal RegFileEntry RestoreNgxValue(string priorId, string valueName) =>
        int.TryParse(PeekPrior(priorId), out int prior)
            ? new RegFileEntry(NgxCoreKey, valueName, prior, RegistryValueKind.DWord, Delete: false)
            : new RegFileEntry(NgxCoreKey, valueName, null, RegistryValueKind.None, Delete: true);

    private const int PrioritySeparationBoost = 0x26;
    private const int PrioritySeparationClientDefault = 0x02;

    private static int? ReadPrioritySeparation()
    {
        try
        {
            using var key = Registry.LocalMachine.OpenSubKey(PriorityControlKey);
            return key?.GetValue("Win32PrioritySeparation") is int i ? i : null;
        }
        catch (Exception ex) { LoggingService.Swallowed("SystemTweaks", ex, "reading Win32PrioritySeparation"); return null; }
    }

    private static bool CheckPrioritySeparationOptimal() => ReadPrioritySeparation() == PrioritySeparationBoost;

    private bool SetPrioritySeparation(bool boost)
    {
        if (boost)
        {
            CapturePrior("priority_separation", (ReadPrioritySeparation() ?? PrioritySeparationClientDefault).ToString());
            return SetHklmDword(PriorityControlKey, "Win32PrioritySeparation", PrioritySeparationBoost);
        }

        // Read, not taken: a declined administrator prompt keeps the record for the next try.
        string? prior = PeekPrior("priority_separation");
        int restore = int.TryParse(prior, out int p) ? p : PrioritySeparationClientDefault;
        if (!SetHklmDword(PriorityControlKey, "Win32PrioritySeparation", restore)) return false;
        TakePrior("priority_separation");
        return true;
    }

    // =========================================================================
    // Set / Toggle Actions
    // =========================================================================

    private static bool SetMouseAcceleration(bool enableAccel)
    {
        try
        {
            using var key = Registry.CurrentUser.CreateSubKey(@"Control Panel\Mouse");
            if (key != null)
            {
                if (enableAccel)
                {
                    key.SetValue("MouseSpeed", "1");
                    key.SetValue("MouseThreshold1", "6");
                    key.SetValue("MouseThreshold2", "10");
                }
                else
                {
                    key.SetValue("MouseSpeed", "0");
                    key.SetValue("MouseThreshold1", "0");
                    key.SetValue("MouseThreshold2", "0");
                }
            }

            // Update live Windows mouse parameters
            int[] vals = enableAccel ? new[] { 6, 10, 1 } : new[] { 0, 0, 0 };
            IntPtr ptr = Marshal.AllocHGlobal(vals.Length * sizeof(int));
            try
            {
                Marshal.Copy(vals, 0, ptr, vals.Length);
                SystemParametersInfo(SPI_SETMOUSE, 0, ptr, SPIF_UPDATEINIFILE | SPIF_SENDCHANGE);
            }
            finally
            {
                Marshal.FreeHGlobal(ptr);
            }
            return true;
        }
        catch (Exception ex)
        {
            LoggingService.Warn("SystemTweaks", $"SetMouseAcceleration failed: {ex.Message}");
            return false;
        }
    }

    private static bool SetHags(bool enable)
    {
        int mode = enable ? 2 : 1;
        return SetHklmDword(@"SYSTEM\CurrentControlSet\Control\GraphicsDrivers", "HwSchMode", mode);
    }

    // The three Graphics-page toggles share one "key=value;" string; DirectXGlobalSettings
    // rewrites a single token so enabling after Windows disabled it can't leave both "=0" and
    // "=1" behind. Revert removes the token (Windows' own "not set" default).
    private static bool SetWindowedOpts(bool enable) => DirectXGlobalSettings.Write(DirectXGlobalSettings.SwapEffectUpgrade, enable ? "1" : null);
    private static bool SetVrr(bool enable) => DirectXGlobalSettings.Write(DirectXGlobalSettings.Vrr, enable ? "1" : null);
    private static bool SetAutoHdr(bool enable) => DirectXGlobalSettings.Write(DirectXGlobalSettings.AutoHdr, enable ? "1" : null);

    private static bool SetFseDisabled(bool disableFse)
    {
        try
        {
            using var key = Registry.CurrentUser.CreateSubKey(@"System\GameConfigStore");
            if (key != null)
            {
                key.SetValue("GameDVR_FSEBehavior", disableFse ? 2 : 0, RegistryValueKind.DWord);
                key.SetValue("GameDVR_HonorUserFSEBehaviorMode", disableFse ? 1 : 0, RegistryValueKind.DWord);
                return true;
            }
        }
        catch (Exception ex) { LoggingService.Swallowed("SystemTweaks", ex); }
        return false;
    }

    private static bool SetGameMode(bool enable)
    {
        try
        {
            using var key = Registry.CurrentUser.CreateSubKey(@"Software\Microsoft\GameBar");
            if (key != null)
            {
                key.SetValue("AllowAutoGameMode", enable ? 1 : 0, RegistryValueKind.DWord);
                key.SetValue("AutoGameModeEnabled", enable ? 1 : 0, RegistryValueKind.DWord);
                return true;
            }
        }
        catch (Exception ex) { LoggingService.Swallowed("SystemTweaks", ex); }
        return false;
    }

    private static bool RestoreGameModeDefault()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\GameBar", writable: true);
            key?.DeleteValue("AllowAutoGameMode", throwOnMissingValue: false);
            key?.DeleteValue("AutoGameModeEnabled", throwOnMissingValue: false);
            LoggingService.Info("SystemTweaks", "Tweak 'game_mode' -> Default: Windows' own setting restored.");
            return true;
        }
        catch (Exception ex)
        {
            LoggingService.Warn("SystemTweaks", $"RestoreGameModeDefault failed: {ex.Message}");
            return false;
        }
    }

    // Windows' built-in hidden "Ultimate Performance" scheme, used as the base we duplicate.
    private const string UltimatePerformanceBaseGuid = "e9a42b02-d5df-448d-aa00-03f14749eb61";
    private const string BalancedPlanGuid = "381b4222-f694-41f0-9685-ff5bb260df2e";

    [GeneratedRegex(@"([0-9a-fA-F]{8}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{12})")]
    private static partial Regex GuidRegex();

    internal static string? GetActivePowerSchemeGuid()
    {
        try
        {
            using var schemesKey = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Control\Power\User\PowerSchemes");
            string? activeGuid = schemesKey?.GetValue("ActivePowerScheme") as string;
            if (!string.IsNullOrWhiteSpace(activeGuid))
            {
                return activeGuid.Trim('{', '}');
            }
        }
        catch (Exception ex) { LoggingService.Swallowed("SystemTweaks", ex); }

        try
        {
            string output = RunPowercfg("/getactivescheme");
            var match = GuidRegex().Match(output);
            if (match.Success)
            {
                return match.Groups[1].Value;
            }
        }
        catch (Exception ex) { LoggingService.Swallowed("SystemTweaks", ex); }

        return null;
    }

    private static List<string> FindAllUltimatePlanGuids()
    {
        var guids = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        // 1. Check registry
        try
        {
            using var schemesRoot = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Control\Power\User\PowerSchemes");
            if (schemesRoot != null)
            {
                foreach (var subKeyName in schemesRoot.GetSubKeyNames())
                {
                    using var schemeKey = schemesRoot.OpenSubKey(subKeyName);
                    string? friendlyName = schemeKey?.GetValue("FriendlyName") as string;
                    if (string.Equals(friendlyName, UltimatePlanName, StringComparison.OrdinalIgnoreCase))
                    {
                        guids.Add(subKeyName);
                    }
                }
            }
        }
        catch (Exception ex) { LoggingService.Swallowed("SystemTweaks", ex); }

        // 2. Fallback check: parse powercfg /list
        try
        {
            string output = RunPowercfg("/list");
            foreach (var line in output.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries))
            {
                if (line.Contains(UltimatePlanName, StringComparison.OrdinalIgnoreCase))
                {
                    var match = GuidRegex().Match(line);
                    if (match.Success)
                    {
                        guids.Add(match.Groups[1].Value);
                    }
                }
            }
        }
        catch (Exception ex) { LoggingService.Swallowed("SystemTweaks", ex); }

        return guids.ToList();
    }

    internal static string? FindExistingUltimatePlanGuid()
    {
        var allGuids = FindAllUltimatePlanGuids();
        if (allGuids.Count == 0) return null;

        // If the active scheme is one of them, keep that one!
        string? activeGuid = GetActivePowerSchemeGuid();
        string primaryGuid = allGuids.FirstOrDefault(g => string.Equals(g, activeGuid, StringComparison.OrdinalIgnoreCase)) 
                             ?? allGuids[0];

        // Clean up any extraneous duplicate plans if more than one exists
        if (allGuids.Count > 1)
        {
            foreach (var extraGuid in allGuids)
            {
                if (!string.Equals(extraGuid, primaryGuid, StringComparison.OrdinalIgnoreCase))
                {
                    LoggingService.Info("SystemTweaks", $"Deleting duplicate '{UltimatePlanName}' scheme: {extraGuid}");
                    RunPowercfg($"/delete {extraGuid}");
                }
            }
        }

        return primaryGuid;
    }

    internal static string? CreateUltimateTrayTriggerPlan()
    {
        try
        {
            string output = RunPowercfg($"/duplicatescheme {UltimatePerformanceBaseGuid}");
            var match = GuidRegex().Match(output);
            if (!match.Success)
            {
                LoggingService.Warn("SystemTweaks", $"Could not parse GUID from powercfg duplicatescheme output: '{output}'");
                return null;
            }

            string newGuid = match.Groups[1].Value;
            RunPowercfg($"/changename {newGuid} \"{UltimatePlanName}\" \"Maximum performance profile created by TrayTrigger for competitive gaming.\"");
            return newGuid;
        }
        catch (Exception ex)
        {
            LoggingService.Warn("SystemTweaks", $"Failed to create '{UltimatePlanName}' power scheme: {ex.Message}");
            return null;
        }
    }

    /// <summary>
    /// Enabling records the scheme that was active first, so reverting puts *that* back (a user
    /// on "High performance" or an OEM plan does not get Balanced instead). Balanced is only the
    /// fallback when nothing was recorded, e.g. a library from before this was tracked.
    /// </summary>
    private bool SetPowerPlan(bool useUltimatePlan)
    {
        try
        {
            if (!useUltimatePlan)
            {
                string? prior = TakePrior("power_plan");
                string target = Guid.TryParseExact(prior, "D", out _) && !IsUltimatePlanGuid(prior!) ? prior! : BalancedPlanGuid;
                RunPowercfg($"/setactive {target}");
                NotifySettingsChanged();
                bool restored = string.Equals(GetActivePowerSchemeGuid(), target, StringComparison.OrdinalIgnoreCase);
                if (!restored && !string.Equals(target, BalancedPlanGuid, StringComparison.OrdinalIgnoreCase))
                {
                    // The recorded scheme no longer exists (deleted since) - fall back to Balanced.
                    LoggingService.Warn("SystemTweaks", $"Prior power scheme {target} could not be activated; falling back to Balanced.");
                    RunPowercfg($"/setactive {BalancedPlanGuid}");
                    restored = string.Equals(GetActivePowerSchemeGuid(), BalancedPlanGuid, StringComparison.OrdinalIgnoreCase);
                }
                return restored;
            }

            string? active = GetActivePowerSchemeGuid();
            if (active != null && !IsUltimatePlanGuid(active))
            {
                CapturePrior("power_plan", active);
            }

            string? schemeGuid = FindExistingUltimatePlanGuid() ?? CreateUltimateTrayTriggerPlan();
            if (string.IsNullOrWhiteSpace(schemeGuid))
            {
                LoggingService.Warn("SystemTweaks", "Could not create or locate the 'Ultimate Plan - TrayTrigger' power scheme.");
                return false;
            }

            bool tweaksApplied = ApplyUltimatePlanTweaks(schemeGuid);
            RunPowercfg($"/setactive {schemeGuid}");
            NotifySettingsChanged();
            bool activated = string.Equals(GetActivePowerSchemeGuid(), schemeGuid, StringComparison.OrdinalIgnoreCase);
            return tweaksApplied && activated;
        }
        catch (Exception ex)
        {
            LoggingService.Warn("SystemTweaks", $"SetPowerPlan failed: {ex.Message}");
            return false;
        }
    }

    private static bool IsUltimatePlanGuid(string guid) =>
        FindAllUltimatePlanGuids().Any(g => string.Equals(g, guid, StringComparison.OrdinalIgnoreCase));

    private const string ProcessorSubgroupGuid = "54533251-82be-4824-96c1-47b60b740d00";
    private const string PciExpressSubgroupGuid = "501a4d13-42af-4429-9fd1-a8218c268e20";
    private const string UsbSubgroupGuid = "2a737441-1930-4402-8d77-b2bebba308a3";

    /// <summary>
    /// Addressed by GUID, never by powercfg's friendly aliases. Aliases are not guaranteed to
    /// exist - Windows registers none at all for the USB subgroup, which is why "SUB_USB
    /// USBSELECTSUSPEND" was rejected outright on every machine - and the GUID is also the key
    /// under which the platform publishes what values it will accept.
    /// </summary>
    private static readonly (string Name, string Subgroup, string Setting, int Value)[] UltimatePlanSettings =
    [
        ("PROCTHROTTLEMIN",  ProcessorSubgroupGuid,  "893dee8e-2bef-41e0-89c6-b55d0929964c", 100), // Minimum processor state: 100%
        ("PROCTHROTTLEMAX",  ProcessorSubgroupGuid,  "bc5038f7-23e0-4960-96da-33abaf5935ec", 100), // Maximum processor state: 100%
        ("SYSCOOLPOL",       ProcessorSubgroupGuid,  "94d3a615-a899-4ac5-ae2b-e4d8f634367f", 1),   // System cooling policy: Active
        ("CPMINCORES",       ProcessorSubgroupGuid,  CoreParkingMinCoresGuid,                100), // Core parking: disabled (100% unparked), except on a dual-CCD X3D
        ("PERFBOOSTMODE",    ProcessorSubgroupGuid,  "be337238-0d82-4146-a960-4f3749d470c7", 2),   // Processor performance boost mode: Aggressive
        ("ASPM",             PciExpressSubgroupGuid, "ee12f906-d277-404b-b6da-e5fa1a576df5", 0),   // PCI Express link state power management: Off
        ("USBSELECTSUSPEND", UsbSubgroupGuid,        "48e6b7a6-50f5-4782-a5d4-53bb8f07e226", 0),   // USB selective suspend: Disabled
    ];

    /// <summary>
    /// Each powercfg call runs on its own and is checked on its own: the previous "cmd /c a & b &
    /// ..." chain reported only the last command's exit code, so a rejected hidden setting
    /// (CPMINCORES, PERFBOOSTMODE) failed silently.
    /// </summary>
    internal static bool ApplyUltimatePlanTweaks(string schemeGuid)
    {
        if (!Guid.TryParseExact(schemeGuid, "D", out _)) return false;

        bool keepParking = KeepsCoreParking(CpuTopologyService.GetTopology().Layout);

        bool allOk = true;
        foreach (var (name, subgroup, setting, desired) in UltimatePlanSettings)
        {
            if (keepParking && setting == CoreParkingMinCoresGuid)
            {
                allOk &= CopyBalancedCoreParking(schemeGuid);
                continue;
            }

            // Decide the value up front rather than after a rejection. These are not universal -
            // CPMINCORES is a percentage whose ceiling is a property of the processor, and
            // Dylan's refused 100 on all four passes - and the platform publishes its own limits,
            // so there is no reason to guess and then react.
            var domain = ReadPowerSettingDomain(subgroup, setting);
            if (domain == null)
            {
                // Not a failure: this machine has no such knob, so there is nothing the user
                // could act on and nothing worth warning them about.
                LoggingService.Info("SystemTweaks", $"Power setting {name} is not present on this system; skipped.");
                continue;
            }

            int? value = ResolveAcceptableValue(domain.Value, desired);
            if (value == null)
            {
                LoggingService.Info("SystemTweaks", $"Power setting {name} does not offer {desired} on this system ({domain}); skipped.");
                continue;
            }

            if (value != desired)
            {
                LoggingService.Info("SystemTweaks", $"Power setting {name}: {desired} is outside this system's range ({domain}); using {value}.");
            }

            foreach (var verb in new[] { "/setacvalueindex", "/setdcvalueindex" })
            {
                if (RunPowercfgChecked($"{verb} {schemeGuid} {subgroup} {setting} {value}"))
                    continue;

                // Refused a value the platform said it would take. Record what it advertised so
                // the next log says which of the two is lying.
                LoggingService.Warn("SystemTweaks", $"powercfg {verb} {name}={value} failed, though this system advertises {domain}.");
                allOk = false;
            }
        }
        return allOk;
    }

    private const string CoreParkingMinCoresGuid = "0cc5b647-c1df-4637-891a-dec35c318583";

    /// <summary>
    /// A Ryzen with 3D V-Cache on one of two CCDs (7950X3D, 9950X3D, 7900X3D) keeps a game on the
    /// cache CCD by parking the other one: AMD's V-Cache driver asks Windows to once Game Bar says a
    /// game is running. A plan that holds every core unparked takes that away, and any game
    /// TrayTrigger isn't pinning with CPU Cores is free to land on the frequency CCD, where
    /// cache-hungry games lose the most. On that layout the plan leaves core parking as Balanced
    /// has it and changes everything else as usual.
    /// </summary>
    internal static bool KeepsCoreParking(CpuCoreLayout layout) => layout == CpuCoreLayout.VCacheMultiCcd;

    /// <summary>Said wherever the plan is described, on the PCs where it leaves core parking alone.</summary>
    internal const string X3dCoreParkingNote =
        "Core parking stays as Balanced has it: on this Ryzen X3D, AMD's V-Cache driver parks the cores without the extra cache so a game stays on the ones with it.";

    /// <summary>
    /// Writes Balanced's own core parking values into the plan, plugged in and on battery
    /// separately, since they can differ. Skipping the write would not do: the plan is a copy of
    /// Ultimate Performance, which already holds every core unparked.
    /// </summary>
    private static bool CopyBalancedCoreParking(string schemeGuid)
    {
        var domain = ReadPowerSettingDomain(ProcessorSubgroupGuid, CoreParkingMinCoresGuid);
        if (domain == null)
        {
            LoggingService.Info("SystemTweaks", "Power setting CPMINCORES is not present on this system; skipped.");
            return true;
        }

        // Balanced unreadable: the lowest value lets Windows park cores, which is all AMD's driver needs.
        int fallback = ResolveAcceptableValue(domain.Value, 0) ?? 0;
        int ac = ReadSchemeValue(BalancedPlanGuid, CoreParkingMinCoresGuid, ac: true) ?? fallback;
        int dc = ReadSchemeValue(BalancedPlanGuid, CoreParkingMinCoresGuid, ac: false) ?? fallback;

        LoggingService.Info("SystemTweaks", $"Power setting CPMINCORES: kept at Balanced's {ac}% plugged in, {dc}% on battery, so AMD's V-Cache driver can park the frequency CCD while a game runs.");

        bool ok = true;
        foreach (var (verb, value) in new[] { ("/setacvalueindex", ac), ("/setdcvalueindex", dc) })
        {
            if (RunPowercfgChecked($"{verb} {schemeGuid} {ProcessorSubgroupGuid} {CoreParkingMinCoresGuid} {value}")) continue;
            LoggingService.Warn("SystemTweaks", $"powercfg {verb} CPMINCORES={value} failed, though this system advertises {domain}.");
            ok = false;
        }
        return ok;
    }

    /// <summary>
    /// The X3D change reaches a plan whenever it is applied - but a plan left on all the time from
    /// the System page may not be applied again for months, and one made by an earlier version
    /// still holds every core unparked. Run once per start, off the UI thread: on a dual-CCD X3D,
    /// any "Ultimate Plan - TrayTrigger" whose core parking differs from Balanced's gets
    /// Balanced's now, and is re-activated if it's the active plan so Windows picks the change up.
    /// Elsewhere it returns at once.
    /// </summary>
    internal static void KeepX3dCoreParkingInExistingPlans()
    {
        try
        {
            if (!KeepsCoreParking(CpuTopologyService.GetTopology().Layout)) return;

            int? balancedAc = ReadSchemeValue(BalancedPlanGuid, CoreParkingMinCoresGuid, ac: true);
            int? balancedDc = ReadSchemeValue(BalancedPlanGuid, CoreParkingMinCoresGuid, ac: false);
            string? active = GetActivePowerSchemeGuid();
            foreach (string plan in FindAllUltimatePlanGuids())
            {
                // Balanced unreadable: a plan that still unparks everything is the one to fix.
                bool differs = balancedAc is int ac && balancedDc is int dc
                    ? ReadSchemeValue(plan, CoreParkingMinCoresGuid, ac: true) != ac || ReadSchemeValue(plan, CoreParkingMinCoresGuid, ac: false) != dc
                    : ReadSchemeValue(plan, CoreParkingMinCoresGuid, ac: true) == 100;
                if (!differs) continue;

                LoggingService.Info("SystemTweaks", $"'{UltimatePlanName}' ({plan}) still holds every core unparked on this Ryzen X3D; giving it Balanced's core parking.");
                CopyBalancedCoreParking(plan);
                if (string.Equals(plan, active, StringComparison.OrdinalIgnoreCase)) RunPowercfg($"/setactive {plan}");
            }
        }
        catch (Exception ex) { LoggingService.Warn("SystemTweaks", $"Checking the Ultimate plan's core parking failed: {ex.Message}"); }
    }

    /// <summary>
    /// One processor setting's value in a power plan, through the power API rather than
    /// "powercfg /query", which prints nothing for a hidden setting such as CPMINCORES. The API
    /// returns the effective value, the plan's default included, where the registry holds only overrides.
    /// </summary>
    private static int? ReadSchemeValue(string schemeGuid, string settingGuid, bool ac)
    {
        try
        {
            var scheme = Guid.Parse(schemeGuid);
            var subgroup = Guid.Parse(ProcessorSubgroupGuid);
            var setting = Guid.Parse(settingGuid);
            uint value;
            uint status = ac
                ? PowerReadACValueIndex(IntPtr.Zero, in scheme, in subgroup, in setting, out value)
                : PowerReadDCValueIndex(IntPtr.Zero, in scheme, in subgroup, in setting, out value);
            if (status == 0) return (int)value;
            LoggingService.Verbose("SystemTweaks", $"Reading the {(ac ? "AC" : "DC")} value of {settingGuid} in plan {schemeGuid} failed with {status}.");
        }
        catch (Exception ex) { LoggingService.Swallowed("SystemTweaks", ex, "reading a power plan value"); }
        return null;
    }

    [LibraryImport("powrprof.dll")]
    private static partial uint PowerReadACValueIndex(IntPtr rootPowerKey, in Guid schemeGuid, in Guid subGroupOfPowerSettingsGuid, in Guid powerSettingGuid, out uint acValueIndex);

    [LibraryImport("powrprof.dll")]
    private static partial uint PowerReadDCValueIndex(IntPtr rootPowerKey, in Guid schemeGuid, in Guid subGroupOfPowerSettingsGuid, in Guid powerSettingGuid, out uint dcValueIndex);

    /// <summary>
    /// What one power setting will accept, as the platform itself publishes it under
    /// HKLM\SYSTEM\CurrentControlSet\Control\Power\PowerSettings. A range setting (CPMINCORES,
    /// PROCTHROTTLEMIN) carries ValueMin/ValueMax/ValueIncrement; an enumerated one
    /// (PERFBOOSTMODE, USB selective suspend) instead has one numbered subkey per valid index.
    /// </summary>
    internal readonly record struct PowerSettingDomain(int? Min, int? Max, int? Increment, IReadOnlyList<int> Indexes)
    {
        public override string ToString() =>
            Indexes.Count > 0 ? $"indexes {string.Join('/', Indexes)}" : $"range {Min}-{Max} step {Increment ?? 1}";
    }

    /// <summary>
    /// Read from the registry rather than "powercfg /query", which prints nothing at all for a
    /// setting whose Attributes mark it hidden - the Windows default for CPMINCORES, so querying
    /// powercfg would have drawn a blank on exactly the machines that need this. It is also one
    /// registry read instead of another process, on the path that launches a game.
    /// </summary>
    private static PowerSettingDomain? ReadPowerSettingDomain(string subgroupGuid, string settingGuid)
    {
        try
        {
            using var key = Registry.LocalMachine.OpenSubKey(
                $@"SYSTEM\CurrentControlSet\Control\Power\PowerSettings\{subgroupGuid}\{settingGuid}");
            if (key == null) return null;

            var indexes = key.GetSubKeyNames()
                .Select(n => int.TryParse(n, out int i) ? i : -1)
                .Where(i => i >= 0)
                .OrderBy(i => i)
                .ToList();

            int? min = key.GetValue("ValueMin") as int?;
            int? max = key.GetValue("ValueMax") as int?;
            int? increment = key.GetValue("ValueIncrement") as int?;

            if (indexes.Count == 0 && (min == null || max == null)) return null;
            return new PowerSettingDomain(min, max, increment, indexes);
        }
        catch (Exception ex)
        {
            LoggingService.Verbose("SystemTweaks", $"Could not read the domain of power setting {settingGuid}: {ex.Message}");
            return null;
        }
    }

    /// <summary>
    /// The value this system will take, or null when it offers nothing usable. A range is clamped
    /// to its ceiling and aligned to its step, so a processor that will only unpark half its cores
    /// gets half rather than nothing. An enumeration is all or nothing: a neighbouring index is a
    /// different mode, not a weaker version of the one asked for.
    /// </summary>
    internal static int? ResolveAcceptableValue(PowerSettingDomain domain, int desired)
    {
        if (domain.Indexes.Count > 0)
        {
            return domain.Indexes.Contains(desired) ? desired : null;
        }

        if (domain.Min == null || domain.Max == null || domain.Min > domain.Max) return null;

        int clamped = Math.Clamp(desired, domain.Min.Value, domain.Max.Value);

        int increment = domain.Increment ?? 1;
        if (increment > 1)
        {
            clamped = domain.Min.Value + ((clamped - domain.Min.Value) / increment) * increment;
        }

        return clamped;
    }

    private static bool RunPowercfgChecked(string arguments)
    {
        try
        {
            var psi = new ProcessStartInfo
            {
                FileName = SystemExecutables.Powercfg,
                Arguments = arguments,
                CreateNoWindow = true,
                UseShellExecute = false
            };
            if (BoundedProcess.Run(psi, 5000) is not { Completed: true } result) return false;
            if (result.ExitCode != 0 && !string.IsNullOrWhiteSpace(result.Error))
            {
                LoggingService.Verbose("SystemTweaks", $"powercfg {arguments}: {result.Error.Trim()}");
            }
            return result.ExitCode == 0;
        }
        catch (Exception ex)
        {
            LoggingService.Warn("SystemTweaks", $"powercfg {arguments} failed: {ex.Message}");
            return false;
        }
    }

    internal static string RunPowercfg(string arguments)
    {
        try
        {
            var psi = new ProcessStartInfo
            {
                FileName = SystemExecutables.Powercfg,
                Arguments = arguments,
                CreateNoWindow = true,
                UseShellExecute = false
            };
            return BoundedProcess.Run(psi, 5000) is { Completed: true } result ? result.Output : string.Empty;
        }
        catch (Exception ex)
        {
            LoggingService.Warn("SystemTweaks", $"powercfg {arguments} failed: {ex.Message}");
            return string.Empty;
        }
    }

    private static bool SetTimerResolution(bool enableGlobal)
    {
        return SetHklmDword(@"SYSTEM\CurrentControlSet\Control\Session Manager\kernel", "GlobalTimerResolutionRequests", enableGlobal ? 1 : 0);
    }

    private bool SetVisualFx(bool performanceMode)
    {
        bool ok = true;

        // Revert restores what the user actually had (a user who already had shadows off keeps
        // them off), falling back to Windows' defaults (both on) when nothing was recorded.
        bool animationOn = true, shadowOn = true;
        string? priorMarker = null;
        if (performanceMode)
        {
            CapturePrior("visual_fx", $"anim={(GetMinimizeAnimationEnabled() ? 1 : 0)};shadow={(GetDropShadowEnabled() ? 1 : 0)};fx={ReadVisualFxMarker()?.ToString() ?? "none"}");
        }
        else
        {
            string? prior = TakePrior("visual_fx");
            if (prior != null)
            {
                animationOn = !prior.Contains("anim=0", StringComparison.Ordinal);
                shadowOn = !prior.Contains("shadow=0", StringComparison.Ordinal);
                priorMarker = PriorVisualFxMarker(prior);
            }
        }

        // Status marker Windows' own Performance Options dialog reads to pick a radio button.
        // 3 = "Custom": only two effects are changed here, so claiming "Adjust for best
        // performance" (2) would make that dialog apply the full set (font smoothing off, etc.)
        // the next time the user clicks OK in it.
        try
        {
            using var key = Registry.CurrentUser.CreateSubKey(@"Software\Microsoft\Windows\CurrentVersion\Explorer\VisualEffects");
            if (!performanceMode && priorMarker == "none")
            {
                key?.DeleteValue("VisualFXSetting", throwOnMissingValue: false);
            }
            else
            {
                // On: 3. Off: what the user had before (0 Let Windows choose, 1 Best appearance,
                // 2 Best performance, 3 Custom), or 3 when nothing was recorded.
                key?.SetValue("VisualFXSetting", performanceMode || priorMarker == null ? 3 : int.Parse(priorMarker), RegistryValueKind.DWord);
            }
        }
        catch (Exception ex)
        {
            LoggingService.Warn("SystemTweaks", $"SetVisualFx: failed to write VisualFXSetting marker: {ex.Message}");
            ok = false;
        }

        // The actual effects: minimize/restore window animation and window drop shadows.
        try
        {
            var info = new ANIMATIONINFO
            {
                cbSize = (uint)Marshal.SizeOf<ANIMATIONINFO>(),
                iMinAnimate = performanceMode ? 0 : (animationOn ? 1 : 0)
            };
            ok &= SystemParametersInfoAnimation(SPI_SETANIMATION, info.cbSize, ref info, SPIF_UPDATEINIFILE | SPIF_SENDCHANGE);
        }
        catch (Exception ex)
        {
            LoggingService.Warn("SystemTweaks", $"SetVisualFx: failed to set minimize animation: {ex.Message}");
            ok = false;
        }

        try
        {
            var dropShadowValue = new IntPtr(performanceMode ? 0 : (shadowOn ? 1 : 0));
            ok &= SystemParametersInfo(SPI_SETDROPSHADOW, 0, dropShadowValue, SPIF_UPDATEINIFILE | SPIF_SENDCHANGE);
        }
        catch (Exception ex)
        {
            LoggingService.Warn("SystemTweaks", $"SetVisualFx: failed to set drop shadow: {ex.Message}");
            ok = false;
        }

        return ok;
    }

    private static bool SetNetworkThrottling(bool disableThrottle)
    {
        int val = disableThrottle ? unchecked((int)0xFFFFFFFF) : 10;
        return SetHklmDword(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion\Multimedia\SystemProfile", "NetworkThrottlingIndex", val);
    }

    private static bool SetNagleDisabled(bool disableNagle)
    {
        // Reverting to "Nagle enabled" means restoring the machine default of no value
        // present, not writing 0 (TcpAckFrequency=0 is outside the documented 1-255 range).
        if (!disableNagle)
        {
            return ResetNagleToDefault();
        }

        try
        {
            List<string> interfaceNames;
            using (var interfacesKey = Registry.LocalMachine.OpenSubKey(TcpInterfacesPath))
            {
                if (interfacesKey == null) return false;
                interfaceNames = new List<string>(interfacesKey.GetSubKeyNames());
            }

            if (interfaceNames.Count == 0) return false;

            var writes = new List<(string, string, object, RegistryValueKind)>();
            foreach (var name in interfaceNames)
            {
                string subKey = $@"{TcpInterfacesPath}\{name}";
                writes.Add((subKey, "TcpAckFrequency", 1, RegistryValueKind.DWord));
                writes.Add((subKey, "TCPNoDelay", 1, RegistryValueKind.DWord));
            }

            return SetHklmValuesBatch(writes.ToArray());
        }
        catch (Exception ex)
        {
            LoggingService.Warn("SystemTweaks", $"SetNagleDisabled failed: {ex.Message}");
            return false;
        }
    }

    // Policy tweaks: revert REMOVES the policy value so Windows Settings gives the control back to
    // the user. Writing a different policy value (the old 3) kept "managed by your organization"
    // on the page - and, for telemetry, forced "Optional" data on, which is more than the default.
    private static bool SetDeliveryOptimization(bool disableP2P) =>
        disableP2P ? SetHklmDword(DeliveryOptPolicyKey, "DODownloadMode", 0) : ResetDeliveryOptimizationToDefault();

    private static bool SetGameDvr(bool enableDvr)
    {
        try
        {
            using var key = Registry.CurrentUser.CreateSubKey(@"System\GameConfigStore");
            if (key != null)
            {
                key.SetValue("GameDVR_Enabled", enableDvr ? 1 : 0, RegistryValueKind.DWord);
            }

            using var appKey = Registry.CurrentUser.CreateSubKey(@"Software\Microsoft\Windows\CurrentVersion\GameDVR");
            if (appKey != null)
            {
                appKey.SetValue("AppCaptureEnabled", enableDvr ? 1 : 0, RegistryValueKind.DWord);
                // The specific "Record what happened" (background recording) switch on Windows 11. Windows has it off
                // until someone turns it on, so putting back removes the value (Windows' own off) rather than writing 1,
                // which would start background recording on a PC that never had it.
                if (enableDvr) appKey.DeleteValue("HistoricalCaptureEnabled", throwOnMissingValue: false);
                else appKey.SetValue("HistoricalCaptureEnabled", 0, RegistryValueKind.DWord);
            }
            return true;
        }
        catch (Exception ex) { LoggingService.Swallowed("SystemTweaks", ex); }
        return false;
    }

    private static bool SetTelemetry(bool enableTelemetry) =>
        enableTelemetry ? ResetTelemetryToDefault() : SetHklmDword(DataCollectionPolicyKey, "AllowTelemetry", 0);

    private static bool SetGameBar(bool enableGameBar)
    {
        try
        {
            using var key = Registry.CurrentUser.CreateSubKey(@"Software\Microsoft\GameBar");
            if (key != null)
            {
                // UseNexusForGameBarEnabled is the actual overlay on/off switch.
                key.SetValue("UseNexusForGameBarEnabled", enableGameBar ? 1 : 0, RegistryValueKind.DWord);
                // ShowStartupPanel only silences the "Do you want to open Game Bar?" tips
                // popup - kept as a secondary courtesy write, not the primary signal.
                key.SetValue("ShowStartupPanel", enableGameBar ? 1 : 0, RegistryValueKind.DWord);
            }
            return true;
        }
        catch (Exception ex) { LoggingService.Swallowed("SystemTweaks", ex); }
        return false;
    }

    // =========================================================================
    // Safe HKLM Modifier (Direct if admin, elevated reg.exe if not)
    // =========================================================================

    internal static bool SetHklmDword(string subKey, string valueName, int value)
    {
        return SetHklmValuesBatch((subKey, valueName, value, RegistryValueKind.DWord));
    }

    /// <summary>
    /// Writes multiple HKLM values (DWORD or String). When already elevated, each is written
    /// directly with no prompt. When not elevated, all writes are chained into a single elevated
    /// reg.exe/cmd.exe invocation so the caller only sees one UAC prompt instead of one per value.
    /// </summary>
    internal static bool SetHklmValuesBatch(params (string SubKey, string ValueName, object Value, RegistryValueKind Kind)[] writes)
    {
        if (writes.Length == 0) return true;

        if (IsElevated)
        {
            bool allOk = true;
            foreach (var (subKey, valueName, value, kind) in writes)
            {
                try
                {
                    using var key = Registry.LocalMachine.CreateSubKey(subKey, writable: true);
                    if (key != null)
                    {
                        key.SetValue(valueName, value, kind);
                    }
                    else
                    {
                        allOk = false;
                    }
                }
                catch (Exception ex)
                {
                    LoggingService.Warn("SystemTweaks", $"Direct HKLM write failed for '{subKey}\\{valueName}': {ex.Message}");
                    allOk = false;
                }
            }
            return allOk;
        }

        // Not elevated: one .reg file, one elevated "reg.exe import", one UAC prompt. Unlike the
        // previous "cmd.exe /c reg add ... & reg add ..." chain, no value data ever becomes part
        // of a shell command line - these values can come from the crash-recovery snapshot on
        // disk, which is user-writable, so string concatenation here was an elevation primitive.
        var entries = new List<RegFileEntry>();
        foreach (var (subKey, valueName, value, kind) in writes)
        {
            entries.Add(new RegFileEntry(subKey, valueName, value, kind, Delete: false));
        }
        return RunElevatedRegImport(entries);
    }

    internal static bool DeleteHklmValue(string subKey, string valueName)
    {
        return DeleteHklmValuesBatch((subKey, valueName));
    }

    /// <summary>
    /// Deletes multiple HKLM values, restoring them to "absent" (the real Windows default for
    /// policy values and driver-decides hardware switches). A value that is already absent counts
    /// as success. Mirrors <see cref="SetHklmValuesBatch"/>'s elevated/non-elevated split.
    /// </summary>
    private static bool DeleteHklmValuesBatch(params (string SubKey, string ValueName)[] deletes)
    {
        if (deletes.Length == 0) return true;

        if (IsElevated)
        {
            bool allOk = true;
            foreach (var (subKey, valueName) in deletes)
            {
                try
                {
                    using var key = Registry.LocalMachine.OpenSubKey(subKey, writable: true);
                    key?.DeleteValue(valueName, throwOnMissingValue: false);
                }
                catch (Exception ex)
                {
                    LoggingService.Warn("SystemTweaks", $"Direct HKLM delete failed for '{subKey}\\{valueName}': {ex.Message}");
                    allOk = false;
                }
            }
            return allOk;
        }

        // "Name"=- in a .reg file deletes the value, and a value that is already absent is not an
        // error for reg.exe import - which is exactly the "restore to default" semantics wanted.
        var entries = new List<RegFileEntry>();
        foreach (var (subKey, valueName) in deletes)
        {
            entries.Add(new RegFileEntry(subKey, valueName, null, RegistryValueKind.None, Delete: true));
        }
        return RunElevatedRegImport(entries);
    }

    /// <summary>
    /// One line of a generated .reg file - see <see cref="BuildRegFileContent"/>. Public because it
    /// is what <see cref="ISystemTweakBackend.ApplyHklmChanges"/> takes: a caller says which values
    /// it wants written or removed, and the batch is applied under one administrator prompt.
    /// </summary>
    public readonly record struct RegFileEntry(string SubKey, string ValueName, object? Value, RegistryValueKind Kind, bool Delete);

    /// <summary>
    /// Serialises HKLM writes/deletes into Registry Editor 5.00 format. Pure so it can be unit
    /// tested. The only characters with meaning inside a quoted .reg string are the backslash and
    /// the double quote, and both are escaped, so arbitrary value data - including data read back
    /// from the on-disk crash-recovery snapshot - can never break out of its own line. Line breaks
    /// and ']' in a key path are rejected outright rather than escaped, since the callers only ever
    /// pass compile-time constant key paths and value names.
    /// </summary>
    internal static string BuildRegFileContent(IEnumerable<RegFileEntry> entries)
    {
        static string Quote(string s) => "\"" + s.Replace("\\", "\\\\").Replace("\"", "\\\"") + "\"";
        static bool HasLineBreak(string s) => s.IndexOf('\r') >= 0 || s.IndexOf('\n') >= 0;

        var sb = new System.Text.StringBuilder();
        sb.Append("Windows Registry Editor Version 5.00\r\n");

        foreach (var group in entries.GroupBy(e => e.SubKey.Trim('\\', '/'), StringComparer.OrdinalIgnoreCase))
        {
            string keyPath = group.Key;
            if (HasLineBreak(keyPath) || keyPath.Contains(']'))
            {
                throw new ArgumentException($"Registry key path is not valid in a .reg file: '{keyPath}'.");
            }

            sb.Append("\r\n[HKEY_LOCAL_MACHINE\\").Append(keyPath).Append("]\r\n");
            foreach (var entry in group)
            {
                if (HasLineBreak(entry.ValueName))
                {
                    throw new ArgumentException($"Registry value name contains a line break: '{entry.ValueName}'.");
                }

                sb.Append(Quote(entry.ValueName)).Append('=');
                if (entry.Delete)
                {
                    sb.Append('-');
                }
                else if (entry.Kind == RegistryValueKind.String)
                {
                    string text = Convert.ToString(entry.Value, System.Globalization.CultureInfo.InvariantCulture) ?? string.Empty;
                    if (HasLineBreak(text))
                    {
                        throw new ArgumentException($"REG_SZ value for '{entry.ValueName}' contains a line break.");
                    }
                    sb.Append(Quote(text));
                }
                else if (entry.Kind == RegistryValueKind.DWord)
                {
                    uint dword = unchecked((uint)Convert.ToInt64(entry.Value, System.Globalization.CultureInfo.InvariantCulture));
                    sb.Append("dword:").Append(dword.ToString("x8"));
                }
                else
                {
                    throw new NotSupportedException($"Registry kind {entry.Kind} is not supported for elevated batch writes.");
                }
                sb.Append("\r\n");
            }
        }
        return sb.ToString();
    }

    /// <summary>
    /// Applies a batch of HKLM changes through one elevated "reg.exe import &lt;file&gt;" (a single
    /// UAC prompt). The .reg file is written to the user's temp folder and deleted afterwards.
    /// </summary>
    private static bool RunElevatedRegImport(List<RegFileEntry> entries) =>
        RunElevatedWithRegFile(entries, tempFile =>
        {
            var psi = new ProcessStartInfo
            {
                FileName = SystemExecutables.Reg,
                Verb = "runas",
                UseShellExecute = true,
                WindowStyle = ProcessWindowStyle.Hidden
            };
            psi.ArgumentList.Add("import");
            psi.ArgumentList.Add(tempFile!);
            return psi;
        }) is { Started: true, Code: 0 };

    /// <summary>
    /// Runs one elevated process (one UAC prompt) that is given a guarded temporary .reg file of <paramref name="entries"/>
    /// (none, when there are no entries). Says whether it started (not, most commonly, because the prompt was declined),
    /// and its exit code, which is null when it was still running when the wait ended.
    /// <paramref name="buildStart"/> makes the process's start info from the file's path.
    /// </summary>
    internal static ElevatedExit RunElevatedWithRegFile(IReadOnlyList<RegFileEntry> entries, Func<string?, ProcessStartInfo> buildStart)
    {
        string? tempFile = null;
        try
        {
            FileStream? guard = null;
            if (entries.Count > 0)
            {
                string content = BuildRegFileContent(entries);
                tempFile = Path.Combine(Path.GetTempPath(), $"TrayTrigger-{Guid.NewGuid():N}.reg");
                // reg.exe expects UTF-16 LE with a BOM for "Version 5.00" files; Encoding.Unicode emits one.
                File.WriteAllText(tempFile, content, System.Text.Encoding.Unicode);

                // The file sits in the user's temp folder and is read by an elevated reg.exe only after
                // the UAC prompt is answered - seconds in which any process running as the user could
                // rewrite it and have its own HKLM values imported. This handle shares read access only,
                // so until reg.exe is done nothing can write to, replace or delete the file; reading it
                // back through the same handle covers the moment between the write above and the open.
                guard = new FileStream(tempFile, FileMode.Open, FileAccess.Read, FileShare.Read);
                using (var reader = new StreamReader(guard, System.Text.Encoding.Unicode, detectEncodingFromByteOrderMarks: true, bufferSize: 4096, leaveOpen: true))
                {
                    if (!string.Equals(reader.ReadToEnd(), content, StringComparison.Ordinal))
                    {
                        LoggingService.Error("SystemTweaks", "Elevated registry import refused: the temporary .reg file changed after it was written.");
                        guard.Dispose();
                        return new ElevatedExit(false, null);
                    }
                }
            }

            using (guard)
            {
                using var proc = Process.Start(buildStart(tempFile));
                if (proc == null) return new ElevatedExit(false, null);

                // A generous timeout: WaitForExit(5000) used to return while the user was still
                // looking at the UAC prompt, after which reading ExitCode on a still-running
                // process threw and got swallowed by the catch below as a false "failed".
                // One still running after it has started, and may yet do its work: that is not the same as one that never started.
                proc.WaitForExit(120000);
                return proc.HasExited ? new ElevatedExit(true, proc.ExitCode) : new ElevatedExit(true, null);
            }
        }
        catch (Exception ex)
        {
            // Most commonly the user cancelled the UAC prompt (Win32Exception 1223).
            LoggingService.Warn("SystemTweaks", $"Elevated registry import failed: {ex.Message}");
            return new ElevatedExit(false, null);
        }
        finally
        {
            if (tempFile != null)
            {
                try { File.Delete(tempFile); } catch { /* a stray temp file is harmless */ }
            }
        }
    }
}
