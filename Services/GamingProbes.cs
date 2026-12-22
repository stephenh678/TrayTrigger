using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Diagnostics.Eventing.Reader;
using System.Globalization;
using System.Linq;
using System.Management;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using Microsoft.Win32;

namespace TrayTrigger.Services;

/// <summary>
/// The reads Gaming Check makes on the live PC, kept apart from the check itself (see <see cref="StutterProbes"/>). Each needs
/// no administrator rights, changes nothing, and answers "couldn't tell" (null) when Windows doesn't say.
/// </summary>
public static class GamingProbes
{
    private static T? Try<T>(string what, Func<T?> read)
    {
        try { return read(); }
        catch (Exception ex)
        {
            LoggingService.Verbose("GamingCheck", $"Couldn't read {what}: {ex.Message}");
            return default;
        }
    }

    public static WindowsVersion? Windows() => Try("the Windows version", () =>
    {
        using var key = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion");
        if (key == null || !int.TryParse(key.GetValue("CurrentBuild") as string, out int build)) return null;
        return new WindowsVersion(build, key.GetValue("UBR") is int ubr ? ubr : 0, key.GetValue("EditionID") as string ?? "", key.GetValue("DisplayVersion") as string ?? "");
    });

    /// <summary>Windows' own verdict on each drive inside the PC. USB drives are left out: many answer nonsense.</summary>
    public static IReadOnlyList<DriveHealthState>? DriveHealth() => Try<IReadOnlyList<DriveHealthState>>("the drives' health", () =>
    {
        var drives = new List<DriveHealthState>();
        var letters = DiskLetters();
        using var searcher = new ManagementObjectSearcher(@"root\Microsoft\Windows\Storage", "SELECT DeviceId, FriendlyName, HealthStatus, BusType FROM MSFT_PhysicalDisk");
        using var found = searcher.Get();
        foreach (ManagementBaseObject disk in found)
        {
            using (disk)
            {
                // Health: 0 healthy, 1 warning, 2 unhealthy, 5 unknown. Bus 7 is USB.
                if (disk["BusType"] is ushort bus && bus == 7) continue;
                if (disk["HealthStatus"] is not ushort health || health > 2) continue;
                string name = (disk["FriendlyName"] as string)?.Trim() ?? "";
                int number = int.TryParse(disk["DeviceId"] as string, out int n) ? n : -1;
                drives.Add(new DriveHealthState(name.Length > 0 ? name : "a drive", health == 0)
                {
                    Letters = letters.TryGetValue(number, out var on) ? on : [],
                });
            }
        }
        return drives;
    });

    /// <summary>Each disk number's drive letters, from its partitions ("C:", "D:"). Empty when Windows won't say.</summary>
    internal static Dictionary<int, List<string>> DiskLetters()
    {
        var letters = new Dictionary<int, List<string>>();
        try
        {
            using var searcher = new ManagementObjectSearcher(@"root\Microsoft\Windows\Storage", "SELECT DiskNumber, DriveLetter FROM MSFT_Partition");
            using var found = searcher.Get();
            foreach (ManagementBaseObject part in found)
            {
                using (part)
                {
                    if (part["DriveLetter"] is not char letter || letter == '\0' || part["DiskNumber"] is not uint disk) continue;
                    if (!letters.TryGetValue((int)disk, out var list)) letters[(int)disk] = list = [];
                    list.Add($"{char.ToUpperInvariant(letter)}:");
                }
            }
        }
        catch (Exception ex)
        {
            LoggingService.Verbose("GamingCheck", $"Couldn't read which drive letters are on which disk: {ex.Message}");
        }
        return letters;
    }

    /// <summary>The disk number in a drive error's device name ("\Device\Harddisk1\DR1" is 1), or -1.</summary>
    internal static int DiskNumberOf(string? device) =>
        device != null && System.Text.RegularExpressions.Regex.Match(device, @"Harddisk(\d+)", System.Text.RegularExpressions.RegexOptions.IgnoreCase) is { Success: true } m
            ? int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture) : -1;

    /// <summary>The last week of three errors in the System log: the display driver restarting, drive errors, and corrected PCI Express errors.</summary>
    public static IReadOnlyList<HardwareErrorState>? HardwareErrors() => Try<IReadOnlyList<HardwareErrorState>>("the System log", () =>
    {
        // Each kind is read on its own, so a flood of one can't hide another.
        (HardwareErrorKind Kind, string Query)[] kinds =
        [
            (HardwareErrorKind.GraphicsDriverReset, "Provider[@Name='Display'] and EventID=4101"),
            (HardwareErrorKind.Disk, "Provider[@Name='disk'] and (EventID=7 or EventID=153)"),
            (HardwareErrorKind.PciExpress, "Provider[@Name='Microsoft-Windows-WHEA-Logger'] and EventID=17"),
        ];
        var found = new Dictionary<HardwareErrorKind, (int Count, DateTime Last)>();
        var diskErrors = new Dictionary<int, int>();
        foreach (var (kind, which) in kinds)
        {
            string query = $"*[System[TimeCreated[timediff(@SystemTime) <= 604800000] and {which}]]";
            using var reader = new EventLogReader(new EventLogQuery("System", PathType.LogName, query) { ReverseDirection = true });
            // Newest first, so the first is the last logged. A PC that logs more than this is well past the point.
            for (int read = 0; read < 500 && reader.ReadEvent() is { } record; read++)
            {
                using (record)
                {
                    found[kind] = found.TryGetValue(kind, out var so) ? (so.Count + 1, so.Last) : (1, record.TimeCreated ?? DateTime.Now);
                    if (kind == HardwareErrorKind.Disk && DiskNumberOf(record.Properties.FirstOrDefault()?.Value as string) is int number and >= 0)
                        diskErrors[number] = diskErrors.GetValueOrDefault(number) + 1;
                }
            }
        }
        var letters = diskErrors.Count > 0 ? DiskLetters() : [];
        var byLetter = new Dictionary<string, int>();
        foreach (var (number, count) in diskErrors)
            foreach (string letter in letters.GetValueOrDefault(number) ?? [])
                byLetter[letter] = byLetter.GetValueOrDefault(letter) + count;
        return found.Select(f => new HardwareErrorState(f.Key, f.Value.Count, f.Value.Last)
        {
            ByLetter = f.Key == HardwareErrorKind.Disk ? byLetter : new Dictionary<string, int>(),
        }).ToList();
    });

    public static uint MicrocodeRevision() => Try("the CPU's microcode", () =>
    {
        using var key = Registry.LocalMachine.OpenSubKey(@"HARDWARE\DESCRIPTION\System\CentralProcessor\0");
        return ParseMicrocode(key?.GetValue("Update Revision") as byte[]);
    });

    /// <summary>Four bytes on newer Windows; eight on older, with the revision in the upper four.</summary>
    internal static uint ParseMicrocode(byte[]? value)
    {
        if (value is not { Length: >= 4 }) return 0;
        uint low = BitConverter.ToUInt32(value, 0);
        uint high = value.Length >= 8 ? BitConverter.ToUInt32(value, 4) : 0;
        return high != 0 ? high : low;
    }

    public static IReadOnlyList<string>? ActiveAntivirus() => Try<IReadOnlyList<string>>("the antivirus programs", () =>
    {
        var active = new List<string>();
        using var searcher = new ManagementObjectSearcher(@"root\SecurityCenter2", "SELECT displayName, productState FROM AntiVirusProduct");
        using var found = searcher.Get();
        foreach (ManagementBaseObject product in found)
        {
            using (product)
            {
                if (product["displayName"] is string name && product["productState"] is uint state && IsAntivirusOn(state) && !active.Contains(name)) active.Add(name);
            }
        }
        return active;
    });

    /// <summary>Security Center's state: the fourth hex digit from the right is 1 while the program protects the PC, and something else while it is off or paused.</summary>
    internal static bool IsAntivirusOn(uint state) => (state & 0xF000) == 0x1000;

    /// <summary>Null on a PC that starts in legacy BIOS mode, which has no Secure Boot to read.</summary>
    public static bool? SecureBootOn() => Try<bool?>("Secure Boot", () =>
    {
        using var key = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Control\SecureBoot\State");
        return key?.GetValue("UEFISecureBootEnabled") is int on ? on == 1 : null;
    });

    /// <summary>Windows Security's controlled folder access in block mode (1), from its setting or a policy; null when unreadable.</summary>
    public static bool? ControlledFolderAccessOn() => Try<bool?>("controlled folder access", () =>
    {
        const string path = @"SOFTWARE\Microsoft\Windows Defender\Windows Defender Exploit Guard\Controlled Folder Access";
        using var policy = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Policies\Microsoft\Windows Defender\Windows Defender Exploit Guard\Controlled Folder Access");
        using var key = Registry.LocalMachine.OpenSubKey(path);
        object? value = policy?.GetValue("EnableControlledFolderAccess") ?? key?.GetValue("EnableControlledFolderAccess");
        return value is int mode ? mode == 1 : key != null ? false : null;
    });

    [System.Runtime.InteropServices.DllImport("tbs.dll")]
    [System.Runtime.InteropServices.DefaultDllImportSearchPaths(System.Runtime.InteropServices.DllImportSearchPath.System32)]
    private static extern uint Tbsi_GetDeviceInfo(uint size, byte[] info);

    /// <summary>True when Windows sees a TPM 2.0, false when it sees none or an older one; null when it can't tell. No admin needed.</summary>
    public static bool? Tpm2Present() => Try<bool?>("the TPM", () =>
    {
        var info = new byte[16]; // TPM_DEVICE_INFO: structVersion, tpmVersion, interface type, revision
        uint result = Tbsi_GetDeviceInfo((uint)info.Length, info);
        const uint TpmNotFound = 0x8028400F;
        if (result == TpmNotFound) return false;
        return result == 0 ? BitConverter.ToUInt32(info, 4) == 2 : null;
    });

    public static bool? RestartWaiting() => Try<bool?>("whether a restart is waiting", () =>
    {
        using var key = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\WindowsUpdate\Auto Update\RebootRequired");
        return key != null;
    });

    public static DateTime? BiosDate() => Try<DateTime?>("the BIOS date", () =>
    {
        using var key = Registry.LocalMachine.OpenSubKey(@"HARDWARE\DESCRIPTION\System\BIOS");
        return DateTime.TryParseExact(key?.GetValue("BIOSReleaseDate") as string, "MM/dd/yyyy", CultureInfo.InvariantCulture, DateTimeStyles.None, out var date) ? date : null;
    });

    /// <summary>
    /// The adapter internet traffic leaves by. Windows picks the route when a UDP socket is given an address, and nothing is
    /// sent: 192.0.2.1 is reserved for documentation and belongs to no one.
    /// </summary>
    public static ConnectionKind Connection() => Try("the connection", () =>
    {
        using var socket = new Socket(AddressFamily.InterNetwork, SocketType.Dgram, ProtocolType.Udp);
        socket.Connect(new IPEndPoint(IPAddress.Parse("192.0.2.1"), 9));
        if (socket.LocalEndPoint is not IPEndPoint route) return ConnectionKind.Unknown;
        var adapter = NetworkInterface.GetAllNetworkInterfaces().FirstOrDefault(n => n.GetIPProperties().UnicastAddresses.Any(a => a.Address.Equals(route.Address)));
        return adapter == null ? ConnectionKind.Unknown : KindOf(adapter.NetworkInterfaceType, adapter.Description);
    });

    private static readonly string[] VpnWords = ["VPN", "WireGuard", "Wintun", "TAP-Windows", "TAP-Win32", "NordLynx", "Mullvad", "Tailscale", "ZeroTier", "AnyConnect"];

    internal static ConnectionKind KindOf(NetworkInterfaceType type, string description) =>
        type is NetworkInterfaceType.Ppp or NetworkInterfaceType.Tunnel || VpnWords.Any(w => description.Contains(w, StringComparison.OrdinalIgnoreCase)) ? ConnectionKind.Vpn
        : type == NetworkInterfaceType.Wireless80211 ? ConnectionKind.WiFi
        : type is NetworkInterfaceType.Ethernet or NetworkInterfaceType.GigabitEthernet ? ConnectionKind.Wired
        : ConnectionKind.Unknown;

    /// <summary>Process names of lighting, sound-effect and cloud apps, and how the card names them.</summary>
    internal static readonly (string Process, string Name)[] BackgroundApps =
    [
        ("iCUE", "Corsair iCUE"), ("ArmouryCrate", "Armoury Crate"), ("ArmouryCrate.Service", "Armoury Crate"), ("LightingService", "ASUS Aura"),
        ("RazerAppEngine", "Razer Synapse"), ("Razer Synapse 3", "Razer Synapse"), ("lghub_agent", "Logitech G HUB"), ("SteelSeriesGG", "SteelSeries GG"),
        ("SignalRgb", "SignalRGB"), ("OpenRGB", "OpenRGB"), ("LEDKeeper2", "MSI Mystic Light"), ("NZXT CAM", "NZXT CAM"),
        ("NahimicService", "Nahimic"), ("nahimicSvc64", "Nahimic"), ("SonicStudio3", "Sonic Studio"),
        ("OneDrive", "OneDrive"), ("Dropbox", "Dropbox"), ("GoogleDriveFS", "Google Drive"),
    ];

    /// <summary>The tools that read a graphics card's sensors while a game plays.</summary>
    internal static readonly (string Process, string Name)[] SensorTools =
    [
        ("MSIAfterburner", "MSI Afterburner"), ("HWiNFO64", "HWiNFO"), ("HWiNFO32", "HWiNFO"), ("HWiNFO", "HWiNFO"),
    ];

    /// <summary>The names of every running process, for the two lists above; null when Windows wouldn't list them.</summary>
    public static IReadOnlySet<string>? RunningProcesses() => Try<IReadOnlySet<string>>("the running apps", () =>
    {
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var process in Process.GetProcesses())
        {
            using (process)
            {
                try { names.Add(process.ProcessName); }
                catch (InvalidOperationException) { /* it exited between the listing and this read */ }
            }
        }
        return names;
    });

    internal static IReadOnlyList<string>? NamesOf((string Process, string Name)[] list, IReadOnlySet<string>? running) =>
        running == null ? null : list.Where(a => running.Contains(a.Process)).Select(a => a.Name).Distinct().ToList();

    public static bool DocumentsInOneDrive() => IsInOneDrive(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments));

    internal static bool IsInOneDrive(string path) =>
        path.Split('\\', '/').Any(part => part.Equals("OneDrive", StringComparison.OrdinalIgnoreCase) || part.StartsWith("OneDrive - ", StringComparison.OrdinalIgnoreCase));

    /// <summary>"Enable G-SYNC globally" on the NVIDIA driver's Global profile: 0 is off, 1 full screen, 2 full screen and windowed.</summary>
    internal const uint GSyncSettingId = 0x1194F158;

    public static bool? GSyncOn(IDrsBackend backend) => Try<bool?>("the G-Sync setting", () =>
        new NvidiaGlobalSetting(backend, GSyncSettingId).Read().Value is uint value ? value != 0 : null);
}
