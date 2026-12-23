using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Management;
using System.Net.NetworkInformation;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using Microsoft.Win32;
using TrayTrigger.Models;

namespace TrayTrigger.Services;

public partial class SystemInfoService
{
    // =========================================================================
    // Win32 Native Structs & Imports
    // =========================================================================

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Auto)]
    private struct MEMORYSTATUSEX
    {
        public uint dwLength;
        public uint dwMemoryLoad;
        public ulong ullTotalPhys;
        public ulong ullAvailPhys;
        public ulong ullTotalPageFile;
        public ulong ullAvailPageFile;
        public ulong ullTotalVirtual;
        public ulong ullAvailVirtual;
        public ulong ullAvailExtendedVirtual;
    }

    [LibraryImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool GlobalMemoryStatusEx(ref MEMORYSTATUSEX lpBuffer);

    [StructLayout(LayoutKind.Sequential)]
    private struct SYSTEM_POWER_STATUS
    {
        public byte ACLineStatus;
        public byte BatteryFlag;
        public byte BatteryLifePercent;
        public byte SystemStatusFlag;
        public int BatteryLifeTime;
        public int BatteryFullLifeTime;
    }

    [LibraryImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool GetSystemPowerStatus(out SYSTEM_POWER_STATUS lpSystemPowerStatus);

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct DEVMODEW
    {
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)]
        public string dmDeviceName;
        public ushort dmSpecVersion;
        public ushort dmDriverVersion;
        public ushort dmSize;
        public ushort dmDriverExtra;
        public uint dmFields;
        public int dmPositionX;
        public int dmPositionY;
        public uint dmDisplayOrientation;
        public uint dmDisplayFixedOutput;
        public short dmColor;
        public short dmDuplex;
        public short dmYResolution;
        public short dmTTOption;
        public short dmCollate;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)]
        public string dmFormName;
        public ushort dmLogPixels;
        public uint dmBitsPerPel;
        public uint dmPelsWidth;
        public uint dmPelsHeight;
        public uint dmDisplayFlags;
        public uint dmDisplayFrequency;
        public uint dmICMMethod;
        public uint dmICMIntent;
        public uint dmMediaType;
        public uint dmDitherType;
        public uint dmReserved1;
        public uint dmReserved2;
        public uint dmPanningWidth;
        public uint dmPanningHeight;
    }

    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool EnumDisplaySettingsW(string? lpszDeviceName, int iModeNum, ref DEVMODEW lpDevMode);

    [LibraryImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool GetSystemTimes(out long lpIdleTime, out long lpKernelTime, out long lpUserTime);

    private const int ENUM_CURRENT_SETTINGS = -1;

    /// <summary>
    /// The primary display's refresh rate right now, or null when Windows reports none (0 and 1
    /// both mean "the hardware's default" to EnumDisplaySettings). One call, for the launch path.
    /// </summary>
    public static int? PrimaryRefreshHz()
    {
        try
        {
            var mode = new DEVMODEW { dmSize = (ushort)Marshal.SizeOf<DEVMODEW>() };
            if (EnumDisplaySettingsW(null, ENUM_CURRENT_SETTINGS, ref mode) && mode.dmDisplayFrequency > 1)
                return (int)mode.dmDisplayFrequency;
        }
        catch (Exception ex) { LoggingService.Swallowed("SystemInfo", ex, "reading the primary display's refresh rate"); }
        return null;
    }

    private readonly Lock _cpuSampleLock = new();
    private long _lastIdleTime;
    private long _lastKernelTime;
    private long _lastUserTime;
    private bool _hasPrevTimes;

    public SystemInfoService()
    {
        // Initialize baseline CPU times
        if (GetSystemTimes(out _lastIdleTime, out _lastKernelTime, out _lastUserTime))
        {
            _hasPrevTimes = true;
        }
    }

    // =========================================================================
    // Public API
    // =========================================================================

    /// <summary>
    /// Gathers all system hardware metrics asynchronously on a background worker.
    /// </summary>
    public Task<SystemHardwareReport> GetFullHardwareReportAsync()
    {
        return Task.Run(() =>
        {
            var report = new SystemHardwareReport();
            try
            {
                report.Cpu = GetCpuInfo();
                report.Gpus = GetGpuInfoList();
                report.Ram = GetRamInfo();
                report.Displays = GetDisplays();
                report.Drives = GetDrives();
                report.Os = GetOsInfo();
                report.Os.DirectXLabel = Safe(GamesCard, null)?.DirectXLabel ?? "";
                report.Power = GetPowerInfo();
                report.Network = GetNetworkInfo();
            }
            catch (Exception ex)
            {
                LoggingService.Error("SystemInfo", "Error gathering system hardware report", ex);
            }
            return report;
        });
    }

    /// <summary>
    /// Samples live CPU load and RAM usage in less than a millisecond without disk or WMI overhead.
    /// </summary>
    public (int CpuUsagePercent, RamHardwareInfo Ram) GetQuickTelemetry()
    {
        int cpuUsage = SampleCpuUsage();
        var ram = GetRamUsage();
        return (cpuUsage, ram);
    }

    // =========================================================================
    // CPU Detection
    // =========================================================================

    private CpuHardwareInfo GetCpuInfo()
    {
        var cpu = new CpuHardwareInfo
        {
            LogicalProcessors = Environment.ProcessorCount,
            PhysicalCores = Environment.ProcessorCount,
            CurrentUsagePercent = SampleCpuUsage()
        };

        try
        {
            using var key = Registry.LocalMachine.OpenSubKey(@"HARDWARE\DESCRIPTION\System\CentralProcessor\0");
            if (key != null)
            {
                var nameVal = key.GetValue("ProcessorNameString") as string;
                if (!string.IsNullOrWhiteSpace(nameVal))
                {
                    cpu.ModelName = CleanCpuName(nameVal);
                }

                var mhzVal = key.GetValue("~MHz");
                if (mhzVal is int mhz)
                {
                    cpu.BaseSpeedGhz = Math.Round(mhz / 1000.0, 2);
                }
            }

            // Estimate physical cores if hyperthreaded / SMT
            using var procKey = Registry.LocalMachine.OpenSubKey(@"HARDWARE\DESCRIPTION\System\CentralProcessor");
            if (procKey != null)
            {
                int count = procKey.SubKeyCount;
                if (count > 0)
                {
                    cpu.LogicalProcessors = count;
                    // The cores Windows itself lists. Halving the thread count is only a fallback for
                    // when that can't be read: it is wrong for a hybrid CPU (a 12900K's 24 threads
                    // are 16 cores) and for one without SMT (a 9700K's 8 threads are 8 cores).
                    int listed = CpuTopologyService.GetTopology().PhysicalCoreCount;
                    cpu.PhysicalCores = listed > 0 ? listed : Math.Max(1, count > 4 && count % 2 == 0 ? count / 2 : count);
                }
            }
        }
        catch (Exception ex)
        {
            LoggingService.Warn("SystemInfo", $"Could not read CPU registry: {ex.Message}");
        }

        return cpu;
    }

    private static string CleanCpuName(string raw)
    {
        return raw.Replace("(R)", "")
                  .Replace("(TM)", "")
                  .Replace("CPU", "")
                  .Replace("Processor", "")
                  .Trim();
    }

    private int SampleCpuUsage()
    {
        // GetQuickTelemetry() (UI polling timer) and GetFullHardwareReportAsync() (background
        // Task.Run) can both call this on the same service instance; guard the shared
        // _last*Time/_hasPrevTimes fields against concurrent read-modify-write.
        lock (_cpuSampleLock)
        {
            try
            {
                if (GetSystemTimes(out long idle, out long kernel, out long user))
                {
                    if (_hasPrevTimes)
                    {
                        long idleDiff = idle - _lastIdleTime;
                        long kernelDiff = kernel - _lastKernelTime;
                        long userDiff = user - _lastUserTime;
                        long totalDiff = kernelDiff + userDiff;

                        _lastIdleTime = idle;
                        _lastKernelTime = kernel;
                        _lastUserTime = user;

                        if (totalDiff > 0)
                        {
                            double busy = totalDiff - idleDiff;
                            return (int)Math.Clamp(Math.Round((busy / totalDiff) * 100.0), 0, 100);
                        }
                    }
                    else
                    {
                        _lastIdleTime = idle;
                        _lastKernelTime = kernel;
                        _lastUserTime = user;
                        _hasPrevTimes = true;
                    }
                }
            }
            catch
            {
                // Ignore telemetry sampling errors
            }

            return 0;
        }
    }

    // =========================================================================
    // GPU Detection
    // =========================================================================

    /// <summary>
    /// GPU model, driver version and VRAM straight from the display-class registry keys - no WMI,
    /// so it is cheap enough to call on its own, as the DLSS diagnostic report does.
    /// </summary>
    public List<GpuHardwareInfo> GetGpuInfoList()
    {
        var list = new List<GpuHardwareInfo>();

        try
        {
            const string videoClassKey = @"SYSTEM\CurrentControlSet\Control\Class\{4d36e968-e325-11ce-bfc1-08002be10318}";
            using var classKey = Registry.LocalMachine.OpenSubKey(videoClassKey);
            if (classKey != null)
            {
                foreach (var subName in classKey.GetSubKeyNames())
                {
                    if (subName.StartsWith("Properties", StringComparison.OrdinalIgnoreCase))
                        continue;

                    using var cardKey = classKey.OpenSubKey(subName);
                    if (cardKey == null) continue;

                    string? desc = cardKey.GetValue("DriverDesc") as string;
                    if (string.IsNullOrWhiteSpace(desc) || desc.Contains("Basic Display", StringComparison.OrdinalIgnoreCase))
                        continue;

                    string windowsVersion = cardKey.GetValue("DriverVersion") as string ?? "";
                    string driverDate = cardKey.GetValue("DriverDate") as string ?? "Unknown";
                    var vendor = VendorFromName(desc);
                    var gpu = new GpuHardwareInfo
                    {
                        ModelName = desc,
                        DriverKey = subName,
                        Vendor = vendor,
                        WindowsDriverVersion = windowsVersion,
                        // NVIDIA's numbering only applies to NVIDIA: the same arithmetic turns
                        // Intel's 31.0.101.5382 into "153.82".
                        DriverVersion = VendorDriverVersion(vendor, windowsVersion, cardKey.GetValue("RadeonSoftwareVersion") as string),
                        DriverDate = driverDate,
                        DriverDateValue = ParseDriverDate(driverDate)
                    };

                    // VRAM detection
                    object? vramBytes = cardKey.GetValue("HardwareInformation.qwMemorySize");
                    if (vramBytes == null)
                    {
                        vramBytes = cardKey.GetValue("HardwareInformation.MemorySize");
                    }

                    if (vramBytes is long lBytes && lBytes > 0)
                    {
                        gpu.VramGigabytes = Math.Round(lBytes / (1024.0 * 1024.0 * 1024.0), 1);
                    }
                    else if (vramBytes is int iBytes && iBytes != 0)
                    {
                        // A REG_DWORD is unsigned: 2 GB and more reads as a negative int.
                        gpu.VramGigabytes = Math.Round((uint)iBytes / (1024.0 * 1024.0 * 1024.0), 1);
                    }
                    else if (vramBytes is byte[] raw && raw.Length is 4 or 8)
                    {
                        // Some drivers write it as REG_BINARY.
                        ulong size = raw.Length == 8 ? BitConverter.ToUInt64(raw) : BitConverter.ToUInt32(raw);
                        if (size > 0) gpu.VramGigabytes = Math.Round(size / (1024.0 * 1024.0 * 1024.0), 1);
                    }

                    gpu.IsDedicated = !IsIntegratedGpu(vendor, desc);

                    list.Add(gpu);
                }
            }
        }
        catch (Exception ex)
        {
            LoggingService.Warn("SystemInfo", $"Failed to read GPU registry: {ex.Message}");
        }

        if (list.Count == 0)
        {
            list.Add(new GpuHardwareInfo { ModelName = "Primary Graphics Adapter", VramGigabytes = 0 });
        }
        else
        {
            MatchDxgiAdapters(list);
            ReadPcieLinks(list);
        }

        // Order dedicated GPUs first
        return list.OrderByDescending(g => g.IsDedicated).ThenByDescending(g => g.VramGigabytes).ToList();
    }

    // =========================================================================
    // RAM Detection
    // =========================================================================

    private RamHardwareInfo GetRamInfo()
    {
        var ram = GetRamUsage();
        ApplyRamSpeedInfo(ram);
        return ram;
    }

    /// <summary>
    /// GlobalMemoryStatusEx only - sub-millisecond, no WMI. Safe to call on every UI poll tick.
    /// </summary>
    private RamHardwareInfo GetRamUsage()
    {
        var ram = new RamHardwareInfo();
        var memStatus = new MEMORYSTATUSEX { dwLength = (uint)Marshal.SizeOf<MEMORYSTATUSEX>() };

        if (GlobalMemoryStatusEx(ref memStatus))
        {
            ram.TotalGigabytes = Math.Round(memStatus.ullTotalPhys / (1024.0 * 1024.0 * 1024.0), 1);
            ram.AvailableGigabytes = Math.Round(memStatus.ullAvailPhys / (1024.0 * 1024.0 * 1024.0), 1);
            ram.UsedGigabytes = Math.Max(0, Math.Round(ram.TotalGigabytes - ram.AvailableGigabytes, 1));
            ram.UsagePercent = (int)memStatus.dwMemoryLoad;
        }

        return ram;
    }

    /// <summary>
    /// WMI RAM speed lookup - tens to hundreds of ms. Only call from the full hardware report,
    /// never from the quick UI poll.
    /// </summary>
    private static void ApplyRamSpeedInfo(RamHardwareInfo ram)
    {
        try
        {
            // Speed = the module's rated/capable speed (e.g. 6000 for DDR5-6000); ConfiguredClockSpeed
            // is what it's actually running at right now - lower than Speed usually means XMP/EXPO isn't active
            // and the module is running at its JEDEC default instead of its rated speed.
            using var searcher = new ManagementObjectSearcher("SELECT Speed, ConfiguredClockSpeed, FormFactor, Capacity, SMBIOSMemoryType, Manufacturer, PartNumber FROM Win32_PhysicalMemory");
            int modules = 0, socketed = 0;
            using var found = searcher.Get();
            foreach (ManagementObject obj in found)
            {
                using (obj)
                {
                    modules++;
                    // FormFactor 8 = DIMM, 12 = SODIMM; anything else (row of chips, unknown) is memory on the board itself.
                    if ((obj["FormFactor"] as ushort? ?? 0) is 8 or 12) socketed++;
                    uint rated = obj["Speed"] as uint? ?? 0;
                    uint configured = obj["ConfiguredClockSpeed"] as uint? ?? 0;
                    if (configured > 0 && ram.SpeedMhz == 0)
                    {
                        ram.SpeedMhz = (int)configured;
                        ram.RatedSpeedMhz = (int)rated;
                    }
                    if (obj["Capacity"] is ulong bytes && bytes > 0) ram.ModuleGigabytes.Add(Math.Round(bytes / (1024.0 * 1024.0 * 1024.0), 1));
                    if (ram.MemoryType.Length == 0) ram.MemoryType = HardwareSpecRows.MemoryTypeOf((int)(obj["SMBIOSMemoryType"] as uint? ?? 0));
                    string part = HardwareSpecRows.MemoryPartOf(obj["Manufacturer"] as string, obj["PartNumber"] as string);
                    if (part.Length > 0 && !ram.PartNumbers.Contains(part)) ram.PartNumbers.Add(part);
                }
            }
            ram.InstalledModules = modules;
            ram.InstalledGigabytes = InstalledMemoryGb();
            ram.ModulesAreSocketed = modules > 0 && socketed == modules;

            using var array = new ManagementObjectSearcher("SELECT MemoryDevices FROM Win32_PhysicalMemoryArray");
            using var slots = array.Get();
            foreach (ManagementObject obj in slots)
            {
                using (obj)
                    ram.MemorySlots += (int)(obj["MemoryDevices"] as ushort? ?? 0);
            }
        }
        catch (Exception ex)
        {
            LoggingService.Warn("SystemInfo", $"Could not read RAM speed via WMI: {ex.Message}");
        }
    }

    // =========================================================================
    // Display & Refresh Rate Detection
    // =========================================================================

    private List<DisplayHardwareInfo> GetDisplays()
    {
        // Monitor names, the fastest rate each screen offers and HDR first; the plain mode query
        // below is the fallback when the display configuration can't be read.
        try
        {
            if (GetDisplaysFromDisplayConfig() is { } detailed)
                return detailed;
        }
        catch (Exception ex)
        {
            LoggingService.Warn("SystemInfo", $"Display configuration query failed, using the basic display list: {ex.Message}");
        }

        var list = new List<DisplayHardwareInfo>();

        try
        {
            // Primary display via EnumDisplaySettings
            var devMode = new DEVMODEW { dmSize = (ushort)Marshal.SizeOf<DEVMODEW>() };
            if (EnumDisplaySettingsW(null, ENUM_CURRENT_SETTINGS, ref devMode))
            {
                list.Add(new DisplayHardwareInfo
                {
                    DeviceName = "Primary Monitor",
                    Width = (int)devMode.dmPelsWidth,
                    Height = (int)devMode.dmPelsHeight,
                    RefreshRateHz = (int)devMode.dmDisplayFrequency,
                    IsPrimary = true
                });
            }

            // Check secondary displays. Device numbers have gaps and grow as monitors are
            // reconnected, and the primary need not be DISPLAY1.
            for (int i = 1; i <= 16; i++)
            {
                string deviceName = $@"\\.\DISPLAY{i}";
                var extraMode = new DEVMODEW { dmSize = (ushort)Marshal.SizeOf<DEVMODEW>() };
                if (EnumDisplaySettingsW(deviceName, ENUM_CURRENT_SETTINGS, ref extraMode))
                {
                    // Avoid duplicating primary: it is the display at the desktop origin.
                    if (list.Count > 0 && extraMode.dmPositionX == 0 && extraMode.dmPositionY == 0)
                    {
                        continue;
                    }

                    list.Add(new DisplayHardwareInfo
                    {
                        DeviceName = $"Display {i}",
                        Width = (int)extraMode.dmPelsWidth,
                        Height = (int)extraMode.dmPelsHeight,
                        RefreshRateHz = (int)extraMode.dmDisplayFrequency,
                        IsPrimary = false
                    });
                }
            }
        }
        catch (Exception ex)
        {
            LoggingService.Warn("SystemInfo", $"Display query error: {ex.Message}");
        }

        if (list.Count == 0)
        {
            list.Add(new DisplayHardwareInfo { DeviceName = "Standard Display", Width = 1920, Height = 1080, RefreshRateHz = 60 });
        }

        return list;
    }

    // =========================================================================
    // Drive & Storage Detection
    // =========================================================================

    private List<DriveStorageInfo> GetDrives()
    {
        var list = new List<DriveStorageInfo>();
        var mediaTypeByLetter = GetDriveLetterMediaTypes();
        if (mediaTypeByLetter.Count > 0)
            RememberDriveMediaTypes(mediaTypeByLetter);
        // Its name and Windows' verdict on it, the same reading Gaming Check's Drive health uses.
        var health = GamingProbes.DriveHealth() ?? [];

        try
        {
            var drives = DriveInfo.GetDrives()
                .Where(d => d.IsReady && (d.DriveType == DriveType.Fixed || d.DriveType == DriveType.Removable))
                .OrderBy(d => d.Name);

            foreach (var d in drives)
            {
                // One that can't be read (unplugged meanwhile, locked by BitLocker) is left out; the others still show.
                try
                {
                    double totalGb = Math.Round(d.TotalSize / (1024.0 * 1024.0 * 1024.0), 1);
                    double freeGb = Math.Round(d.AvailableFreeSpace / (1024.0 * 1024.0 * 1024.0), 1);
                    string letter = d.Name.TrimEnd('\\');
                    var disks = health.Where(h => h.Letters.Contains(letter, StringComparer.OrdinalIgnoreCase)).ToList();

                    list.Add(new DriveStorageInfo
                    {
                        DriveLetter = letter,
                        VolumeLabel = string.IsNullOrWhiteSpace(d.VolumeLabel) ? "" : d.VolumeLabel,
                        MediaTypeDisplay = mediaTypeByLetter.GetValueOrDefault(letter, ""),
                        ModelName = disks.Count == 1 ? HardwareSpecRows.RealName(disks[0].Name) : "",
                        IsFailing = disks.Any(h => !h.IsHealthy),
                        TotalGigabytes = totalGb,
                        FreeGigabytes = freeGb
                    });
                }
                catch (Exception ex)
                {
                    LoggingService.Warn("SystemInfo", $"Failed to read drive {d.Name}: {ex.Message}");
                }
            }
        }
        catch (Exception ex)
        {
            LoggingService.Warn("SystemInfo", $"Failed to read drives: {ex.Message}");
        }

        return list;
    }

    /// <summary>
    /// Maps each drive letter (e.g. "C:") to a human-readable media type (NVMe SSD / SATA SSD /
    /// HDD / USB) by joining MSFT_PhysicalDisk (accurate MediaType/BusType, same source
    /// PowerShell's Get-PhysicalDisk uses) to Win32_DiskDrive's partition associator chain.
    /// Win32_DiskDrive.MediaType is NOT used to classify SSD vs HDD - on most systems it reports
    /// the generic string "Fixed hard disk media" for both, which is why an earlier version of
    /// this method misclassified SSDs as HDDs.
    /// </summary>
    private static Dictionary<string, string> GetDriveLetterMediaTypes()
    {
        var result = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        try
        {
            // MSFT_PhysicalDisk.DeviceId is a string of the same disk number as
            // Win32_DiskDrive.Index (both "0", "1", ...) - use it to correlate the two.
            var displayByIndex = new Dictionary<string, string>();
            using (var physicalDiskSearcher = new ManagementObjectSearcher(
                @"root\Microsoft\Windows\Storage",
                "SELECT DeviceId, MediaType, BusType FROM MSFT_PhysicalDisk"))
            {
                using var physicalDiskFound = physicalDiskSearcher.Get();
                foreach (ManagementObject pd in physicalDiskFound)
                {
                    using (pd)
                    {
                        string deviceId = pd["DeviceId"] as string ?? "";
                        ushort mediaType = pd["MediaType"] as ushort? ?? 0;   // 3 = HDD, 4 = SSD
                        ushort busType = pd["BusType"] as ushort? ?? 0;       // 17 = NVMe, 11 = SATA, 7 = USB

                        string display;
                        if (busType == 17) display = "NVMe SSD";
                        else if (busType == 7) display = "USB";
                        else if (mediaType == 4) display = "SATA SSD";
                        else if (mediaType == 3) display = "HDD";
                        else continue; // Unspecified - leave MediaTypeDisplay blank rather than guess.

                        if (!string.IsNullOrEmpty(deviceId))
                        {
                            displayByIndex[deviceId] = display;
                        }
                    }
                }
            }

            if (displayByIndex.Count == 0) return result;

            using var diskSearcher = new ManagementObjectSearcher("SELECT DeviceID, Index FROM Win32_DiskDrive");
            using var diskFound = diskSearcher.Get();
            foreach (ManagementObject disk in diskFound)
            {
                using (disk)
                {
                    string index = disk["Index"]?.ToString() ?? "";
                    if (!displayByIndex.TryGetValue(index, out string? display)) continue;

                    using var partitions = disk.GetRelated("Win32_DiskPartition");
                    foreach (ManagementBaseObject partition in partitions)
                    {
                        using var part = (ManagementObject)partition;
                        using var logicalDisks = part.GetRelated("Win32_LogicalDisk");
                        foreach (ManagementBaseObject logicalDisk in logicalDisks)
                        {
                            using var logical = (ManagementObject)logicalDisk;
                            string? letter = logical["DeviceID"] as string;
                            if (!string.IsNullOrWhiteSpace(letter))
                            {
                                result[letter] = display;
                            }
                        }
                    }
                }
            }
        }
        catch (Exception ex)
        {
            LoggingService.Warn("SystemInfo", $"Could not read drive media types via WMI: {ex.Message}");
        }

        return result;
    }

    // =========================================================================
    // Operating System Info
    // =========================================================================

    private OsEnvironmentInfo GetOsInfo()
    {
        var info = new OsEnvironmentInfo();

        try
        {
            using var key = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion");
            if (key != null)
            {
                info.WindowsEdition = key.GetValue("ProductName") as string ?? "Windows 11";
                info.DisplayVersion = key.GetValue("DisplayVersion") as string ?? "";
                info.BuildNumber = key.GetValue("CurrentBuild") as string ?? key.GetValue("CurrentBuildNumber") as string ?? "";

                // Modern Windows 11 branding adjustment if ProductName reports Windows 10 on Win11 builds
                if (int.TryParse(info.BuildNumber, out int build) && build >= 22000)
                {
                    info.WindowsEdition = info.WindowsEdition.Replace("Windows 10", "Windows 11");
                }
            }

            // Power plan
            info.ActivePowerPlan = GetActivePowerPlanName();

            // System uptime - no WMI needed, TickCount64 is milliseconds since boot.
            info.LastBootTime = DateTime.Now - TimeSpan.FromMilliseconds(Environment.TickCount64);
        }
        catch (Exception ex)
        {
            LoggingService.Warn("SystemInfo", $"Failed to read OS info: {ex.Message}");
        }

        try
        {
            using var boardSearcher = new ManagementObjectSearcher("SELECT Manufacturer, Product FROM Win32_BaseBoard");
            using var boardFound = boardSearcher.Get();
            foreach (ManagementObject obj in boardFound)
            {
                using (obj)
                {
                    info.MotherboardManufacturer = CleanBoardVendorName(obj["Manufacturer"] as string ?? "");
                    info.MotherboardModel = obj["Product"] as string ?? "";
                    break;
                }
            }

            using var biosSearcher = new ManagementObjectSearcher("SELECT SMBIOSBIOSVersion FROM Win32_BIOS");
            using var biosFound = biosSearcher.Get();
            foreach (ManagementObject obj in biosFound)
            {
                using (obj)
                {
                    info.BiosVersion = obj["SMBIOSBIOSVersion"] as string ?? "";
                    break;
                }
            }
        }
        catch (Exception ex)
        {
            LoggingService.Warn("SystemInfo", $"Could not read motherboard/BIOS info via WMI: {ex.Message}");
        }

        try
        {
            using var firmware = Registry.LocalMachine.OpenSubKey(@"HARDWARE\DESCRIPTION\System\BIOS");
            info.PcModel = HardwareSpecRows.PcModelOf(CleanBoardVendorName(firmware?.GetValue("SystemManufacturer") as string ?? ""),
                firmware?.GetValue("SystemProductName") as string, firmware?.GetValue("SystemVersion") as string, info.MotherboardModel);
        }
        catch (Exception ex)
        {
            LoggingService.Warn("SystemInfo", $"Could not read the PC's model: {ex.Message}");
        }
        info.BiosDate = GamingProbes.BiosDate();
        info.SecureBootOn = GamingProbes.SecureBootOn();
        info.Tpm2Present = GamingProbes.Tpm2Present();

        return info;
    }

    private static string CleanBoardVendorName(string raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return "";
        return raw.Replace("Micro-Star International Co., Ltd.", "MSI")
                   .Replace("ASUSTeK COMPUTER INC.", "ASUS")
                   .Replace("Gigabyte Technology Co., Ltd.", "Gigabyte")
                   .Trim();
    }

    private static string GetActivePowerPlanName()
    {
        try
        {
            using var key = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Control\Power\User\PowerSchemes");
            if (key != null)
            {
                string? activeGuid = key.GetValue("ActivePowerScheme") as string;
                if (!string.IsNullOrWhiteSpace(activeGuid))
                {
                    if (activeGuid.Equals("8c5e7fda-e8bf-4a96-9a85-a6e23a8c635c", StringComparison.OrdinalIgnoreCase))
                        return "High Performance";
                    if (activeGuid.Equals("e9a42b02-d5df-448d-aa00-03f14749eb61", StringComparison.OrdinalIgnoreCase))
                        return "Ultimate Performance";
                    if (activeGuid.Equals("381b4222-f694-41f0-9685-ff5bb260df2e", StringComparison.OrdinalIgnoreCase))
                        return "Balanced";
                    if (activeGuid.Equals("a1841308-3541-4fab-bc81-f71556f20b4a", StringComparison.OrdinalIgnoreCase))
                        return "Power Saver";

                    // The friendly name of a (custom) power scheme lives under a "FriendlyName"
                    // subkey's default value, not as a value directly on the GUID key.
                    using var nameKey = key.OpenSubKey($@"{activeGuid}\FriendlyName");
                    string? friendly = nameKey?.GetValue(null) as string;
                    if (!string.IsNullOrWhiteSpace(friendly)) return friendly;
                }
            }
        }
        catch
        {
            // Default fallback
        }
        return "Balanced";
    }

    // =========================================================================
    // Battery / Power State
    // =========================================================================

    /// <summary>Cheap "is this a laptop" check for copy that should warn about battery/thermal cost.</summary>
    public static bool HasBattery()
    {
        try
        {
            return GetSystemPowerStatus(out var status) && status.BatteryFlag != 128 && status.BatteryLifePercent <= 100;
        }
        catch { /* no answer means no battery */ return false; }
    }

    [LibraryImport("powrprof.dll")]
    private static partial int PowerDeterminePlatformRoleEx(uint version);

    /// <summary>
    /// A laptop, tablet or handheld, by the platform role its firmware reports. A battery alone doesn't say it: Windows
    /// reports a UPS on USB as one. Only when the firmware doesn't say does a battery decide.
    /// </summary>
    public static bool IsLaptop()
    {
        try
        {
            // POWER_PLATFORM_ROLE_V2: 2 is mobile, 8 is slate, 0 is unspecified.
            return PowerDeterminePlatformRoleEx(2) switch { 2 or 8 => true, 0 => HasBattery(), _ => false };
        }
        catch { /* no answer: the battery decides, as before */ return HasBattery(); }
    }

    /// <summary>True on a machine with a battery that is running from it. A desktop, or no answer, is false.</summary>
    public static bool IsOnBattery()
    {
        try
        {
            return GetSystemPowerStatus(out var status) && status.BatteryFlag != 128 && status.BatteryLifePercent <= 100 && status.ACLineStatus == 0;
        }
        catch { /* no answer: not treated as on battery, so the profile applies as before */ return false; }
    }

    /// <summary>Whether the PC is running from its battery now, and whether Windows' Energy Saver is on. Null when Windows doesn't answer.</summary>
    public static (bool HasBattery, bool OnBattery, bool EnergySaverOn)? ReadPowerSource() =>
        GetSystemPowerStatus(out var status)
            ? (status.BatteryFlag != 128 && status.BatteryLifePercent <= 100, IsOnBattery(), status.SystemStatusFlag == 1)
            : null;

    private PowerBatteryInfo GetPowerInfo()
    {
        var info = new PowerBatteryInfo();
        if (GetSystemPowerStatus(out var status))
        {
            info.HasBattery = status.BatteryFlag != 128 && status.BatteryLifePercent <= 100;
            info.IsPluggedIn = status.ACLineStatus != 0;
            info.BatteryPercent = Math.Clamp((int)status.BatteryLifePercent, 0, 100);
        }
        return info;
    }

    // =========================================================================
    // Network Telemetry
    // =========================================================================

    private NetworkTelemetryInfo GetNetworkInfo()
    {
        var info = new NetworkTelemetryInfo();

        try
        {
            var activeInterface = NetworkInterface.GetAllNetworkInterfaces()
                .FirstOrDefault(ni => ni.OperationalStatus == OperationalStatus.Up &&
                                      ni.NetworkInterfaceType != NetworkInterfaceType.Loopback &&
                                      ni.NetworkInterfaceType != NetworkInterfaceType.Tunnel &&
                                      ni.GetIPProperties().GatewayAddresses.Count > 0);

            if (activeInterface != null)
            {
                // The adapter's own name ("Intel(R) Ethernet Controller I225-V"); the connection's name is usually just "Ethernet".
                info.AdapterName = (string.IsNullOrWhiteSpace(activeInterface.Description) ? activeInterface.Name : activeInterface.Description)
                    .Replace("(R)", "").Replace("(TM)", "");
                info.LinkBitsPerSecond = activeInterface.Speed;
                info.ConnectionType = activeInterface.NetworkInterfaceType == NetworkInterfaceType.Wireless80211 ? "Wi-Fi" : "Ethernet (LAN)";
            }

            // Rapid ping measurement
            using var ping = new Ping();
            var reply = ping.Send("8.8.8.8", 500);
            if (reply.Status == IPStatus.Success)
            {
                info.PingMs = (int)reply.RoundtripTime;
            }
        }
        catch
        {
            // No reply is shown as no ping.
            info.PingMs = -1;
        }

        return info;
    }
}
