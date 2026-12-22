using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Win32.SafeHandles;

namespace TrayTrigger.Services;

/// <summary>
/// Reads Sony controllers (DualShock 4, DualSense, DualSense Edge), which Windows shows only as a plain HID game
/// controller and not through XInput, unless Steam or DS4Windows is translating them. Their input reports are
/// read straight from the device, wired or Bluetooth, and turned into the same <see cref="PadState"/> as an Xbox
/// controller's: Cross is A, Circle B, Square X, Triangle Y, Options Start, Create/Share Back, L1/R1 the shoulders.
/// <para>
/// Reading is passive. Nothing is sent to the controller (its mode, lights and rumble are left alone), and other
/// programs, a game or Steam included, go on reading it as before. The device is held open only while
/// <see cref="Read"/> is being asked, and let go about a second after it stops (another window, a game, in front).
/// </para>
/// </summary>
public sealed class PlayStationReader
{
    private const ushort SonyVendorId = 0x054C;
    // 0x0BA0 is Sony's DualShock 4 USB wireless adapter, which reports even with no controller paired to it.
    private const ushort DualShock4Adapter = 0x0BA0;
    private static readonly ushort[] DualShock4 = { 0x05C4, 0x09CC, DualShock4Adapter };
    private static readonly ushort[] DualSense = { 0x0CE6, 0x0DF2 };
    // Looking for a controller walks every HID device, so it is done again only this often while none is found.
    private const long RescanMs = 2000;
    private const long LetGoAfterMs = 1000;
    private const int ReadTimeoutMs = 500;

    private readonly object _lock = new();
    private Device? _device;
    // Environment.TickCount64, not the wall clock: setting the clock back must not put off the next look.
    private long _nextScanMs;
    private long _lastAsked;
    private string? _announced;
    // From the last report that carried it; kept while the device is let go (nothing asking), cleared once the
    // controller is lost or can't be found.
    private PadBattery? _battery;

    private sealed class Device
    {
        public required FileStream Stream;
        public required ushort ProductId;
        public required bool Bluetooth;
        public required int ReportLength;
        // Null until the first report arrives: until then nothing is known of what is held, and a neutral reading
        // would let a button already held count as a new press.
        public PadState? State;
        /// <summary>The wireless adapter with no controller on it, which it is until a report says otherwise.</summary>
        public volatile bool Empty;
        public volatile bool Gone;
        public volatile bool Failed;
    }

    /// <summary>Whether a Sony controller was found and is still there, after a <see cref="Read"/>.</summary>
    public bool IsConnected
    {
        get
        {
            lock (_lock) return _device is { Gone: false, Empty: false };
        }
    }

    /// <summary>
    /// The controller's battery, from the reports read the last time it was open, or null when none is connected or
    /// its reports don't carry it (a controller over Bluetooth that no program has switched to full reports).
    /// </summary>
    public PadBattery? Battery
    {
        get
        {
            lock (_lock) return _battery;
        }
    }

    /// <summary>The first Sony controller's state, or null when none is connected.</summary>
    public PadState? Read()
    {
        long now = Environment.TickCount64;
        Interlocked.Exchange(ref _lastAsked, now);
        lock (_lock)
        {
            if (_device is { Gone: true } old)
            {
                // Let go while nothing asked: back at once. Lost (unplugged, out of range): on the next scan.
                if (!old.Failed) _nextScanMs = 0;
                _device = null;
            }
            if (_device == null)
            {
                if (now < _nextScanMs) return null;
                _nextScanMs = now + RescanMs;
                try
                {
                    _device = Open();
                }
                catch (Exception ex)
                {
                    // This runs on the UI thread, in the controller's timer: a device that can't be opened is passed
                    // over (and looked at again on the next scan), never an error that reaches the app.
                    LoggingService.Swallowed("Controller", ex, "looking for a PlayStation controller");
                    _device = null;
                }
                if (_device == null)
                {
                    _battery = null;
                    return null;
                }
                var device = _device;
                Task.Run(() => ReadLoop(device));
            }
            return _device.State;
        }
    }

    private async Task ReadLoop(Device device)
    {
        var buffer = new byte[device.ReportLength];
        // A timeout so a controller that goes quiet doesn't keep the device open once nothing asks. One source is
        // reused from report to report (a new one, with its own timer, 250 times a second is waste); it is replaced
        // only after it has fired.
        var timeout = new CancellationTokenSource();
        try
        {
            while (Environment.TickCount64 - Interlocked.Read(ref _lastAsked) < LetGoAfterMs)
            {
                int n;
                if (!timeout.TryReset())
                {
                    timeout.Dispose();
                    timeout = new CancellationTokenSource();
                }
                timeout.CancelAfter(ReadTimeoutMs);
                try
                {
                    n = await device.Stream.ReadAsync(buffer.AsMemory(), timeout.Token).ConfigureAwait(false);
                }
                catch (OperationCanceledException)
                {
                    // The half-second timeout: no report in that time (nothing moved), which is normal. Go round and look
                    // again whether anything still asks.
                    continue;
                }
                if (n == 0)
                {
                    device.Failed = true;
                    break;
                }
                if (Parse(buffer.AsSpan(0, n), device.ProductId, device.Bluetooth) is { } state)
                    lock (_lock)
                    {
                        device.State = state;
                        device.Empty = false;
                        if (ParseBattery(buffer.AsSpan(0, n), device.ProductId, device.Bluetooth) is { } battery) _battery = battery;
                    }
                // The wireless adapter with no controller on it: whatever was held when it dropped off is let go,
                // not left pressed (a stick that keeps scrolling).
                else if (IsAdapterWithoutController(buffer.AsSpan(0, n), device.ProductId))
                    lock (_lock)
                    {
                        device.State = null;
                        device.Empty = true;
                        _battery = null;
                    }
            }
        }
        catch (Exception ex)
        {
            // Unplugged, switched off or out of Bluetooth range (an IOException), or anything else: either way the
            // device is done with and looked for again on the next scan, not reopened on every reading.
            device.Failed = true;
            LoggingService.Swallowed("Controller", ex, "reading the PlayStation controller");
        }
        finally
        {
            timeout.Dispose();
            if (device.Failed)
                lock (_lock) _battery = null;
            device.Gone = true;
            device.Stream.Dispose();
        }
    }

    /// <summary>The wireless adapter sets bit 2 of byte 31 while no controller is connected to it: nothing to read.</summary>
    internal static bool IsAdapterWithoutController(ReadOnlySpan<byte> report, ushort productId) =>
        productId == DualShock4Adapter && report.Length > 31 && report[0] == 0x01 && (report[31] & 0x04) != 0;

    /// <summary>
    /// One input report as a <see cref="PadState"/>, or null for a report that carries no buttons. Internal for the
    /// tests. Layouts, by report ID (byte 0): DualShock 4 0x01 (USB, or Bluetooth before a program switches it to
    /// full reports) and DualSense 0x01 over Bluetooth have the sticks from byte 1 and the buttons from byte 5;
    /// DualSense 0x01 over USB has the buttons from byte 8; DualSense 0x31 and DualShock 4 0x11 are the full
    /// Bluetooth reports, one and two bytes further on.
    /// </summary>
    internal static PadState? Parse(ReadOnlySpan<byte> report, ushort productId, bool bluetooth)
    {
        if (report.Length < 1) return null;
        bool dualSense = Array.IndexOf(DualSense, productId) >= 0;
        (int sticks, int buttons) = (report[0], dualSense) switch
        {
            (0x01, true) => bluetooth ? (1, 5) : (1, 8),
            (0x31, true) => (2, 9),
            (0x01, false) => (1, 5),
            (0x11, false) => (3, 7),
            _ => (-1, -1),
        };
        if (sticks < 0 || report.Length < buttons + 2) return null;
        if (IsAdapterWithoutController(report, productId)) return null;

        byte face = report[buttons], more = report[buttons + 1];
        ushort pad = (face & 0x0F) switch // the D-pad is a hat: 0 is up, then clockwise, 8 is centred
        {
            0 => XInputReader.DPadUp,
            1 => XInputReader.DPadUp | XInputReader.DPadRight,
            2 => XInputReader.DPadRight,
            3 => XInputReader.DPadDown | XInputReader.DPadRight,
            4 => XInputReader.DPadDown,
            5 => XInputReader.DPadDown | XInputReader.DPadLeft,
            6 => XInputReader.DPadLeft,
            7 => XInputReader.DPadUp | XInputReader.DPadLeft,
            _ => 0,
        };
        if ((face & 0x10) != 0) pad |= XInputReader.X; // Square
        if ((face & 0x20) != 0) pad |= XInputReader.A; // Cross
        if ((face & 0x40) != 0) pad |= XInputReader.B; // Circle
        if ((face & 0x80) != 0) pad |= XInputReader.Y; // Triangle
        if ((more & 0x01) != 0) pad |= XInputReader.LeftShoulder;
        if ((more & 0x02) != 0) pad |= XInputReader.RightShoulder;
        if ((more & 0x04) != 0) pad |= XInputReader.LeftTrigger; // L2
        if ((more & 0x08) != 0) pad |= XInputReader.RightTrigger; // R2
        if ((more & 0x10) != 0) pad |= XInputReader.Back; // Create / Share
        if ((more & 0x20) != 0) pad |= XInputReader.Start; // Options

        // Sticks are 0..255 with 128 centred and down as 255; XInput's are signed with up positive.
        short lx = Axis(report[sticks] - 128), ly = Axis(128 - report[sticks + 1]);
        if (Math.Abs((int)lx) <= 8000 && Math.Abs((int)ly) <= 8000) lx = ly = 0;
        return new PadState(pad, lx, ly);
    }

    /// <summary>
    /// The battery in one input report, or null for a report without it. Internal for the tests. A DualSense keeps it
    /// in the status byte 45 bytes after the buttons (USB 0x01 and Bluetooth 0x31 alike): the low half is the level in
    /// tenths, the high half 0 on battery, 1 charging, 2 fully charged. A DualShock 4 keeps it 25 bytes after the
    /// buttons (USB 0x01 and Bluetooth 0x11): the low half is the level in tenths (up to 11 on the cable), bit 4 the
    /// cable. The short Bluetooth 0x01 reports, before a program switches the controller to full ones, carry none.
    /// </summary>
    internal static PadBattery? ParseBattery(ReadOnlySpan<byte> report, ushort productId, bool bluetooth)
    {
        if (report.Length < 1 || IsAdapterWithoutController(report, productId)) return null;
        bool dualSense = Array.IndexOf(DualSense, productId) >= 0;
        int at = (report[0], dualSense) switch
        {
            (0x01, true) => bluetooth ? -1 : 53,
            (0x31, true) => 54,
            (0x01, false) => bluetooth ? -1 : 30,
            (0x11, false) => 32,
            _ => -1,
        };
        if (at < 0 || report.Length <= at) return null;
        byte status = report[at];
        int tenths = status & 0x0F;
        if (dualSense)
        {
            int charge = status >> 4;
            if (charge > 2) return null; // an error state (too hot or cold, a fault): no level to show
            return new PadBattery(PadKind.PlayStation, charge == 2 ? PadBatteryLevel.Full : PadBattery.FromTenths(tenths), Charging: charge != 0);
        }
        bool cable = (status & 0x10) != 0;
        if (tenths > 11) return null;
        return new PadBattery(PadKind.PlayStation, PadBattery.FromTenths(Math.Min(tenths, 10)), Charging: cable && tenths < 11);
    }

    private static short Axis(int centred) => (short)Math.Clamp(centred * 256, short.MinValue, short.MaxValue);

    private Device? Open()
    {
        HidD_GetHidGuid(out var hidGuid);
        IntPtr set = SetupDiGetClassDevsW(ref hidGuid, IntPtr.Zero, IntPtr.Zero, DigcfPresent | DigcfDeviceInterface);
        if (set == new IntPtr(-1)) return null;
        try
        {
            for (int i = 0; ; i++)
            {
                var data = new SpDeviceInterfaceData { Size = Marshal.SizeOf<SpDeviceInterfaceData>() };
                if (!SetupDiEnumDeviceInterfaces(set, IntPtr.Zero, ref hidGuid, i, ref data)) return null;
                if (InterfacePath(set, ref data) is not { } path) continue;
                if (TryOpen(path) is { } device) return device;
            }
        }
        finally
        {
            SetupDiDestroyDeviceInfoList(set);
        }
    }

    private Device? TryOpen(string path)
    {
        ushort productId;
        int reportLength;
        // Opened first without read access, which never disturbs a device, to see whose it is.
        using (var probe = CreateFileW(path, 0, FileShareReadWrite, IntPtr.Zero, OpenExisting, 0, IntPtr.Zero))
        {
            if (probe.IsInvalid) return null;
            var attributes = new HiddAttributes { Size = Marshal.SizeOf<HiddAttributes>() };
            if (!HidD_GetAttributes(probe, ref attributes) || attributes.VendorId != SonyVendorId) return null;
            if (Array.IndexOf(DualShock4, attributes.ProductId) < 0 && Array.IndexOf(DualSense, attributes.ProductId) < 0) return null;
            if (!HidD_GetPreparsedData(probe, out var preparsed)) return null;
            try
            {
                if (HidP_GetCaps(preparsed, out var caps) != HidpStatusSuccess || caps.InputReportByteLength == 0) return null;
                productId = attributes.ProductId;
                reportLength = caps.InputReportByteLength;
            }
            finally
            {
                HidD_FreePreparsedData(preparsed);
            }
        }
        var handle = CreateFileW(path, GenericRead, FileShareReadWrite, IntPtr.Zero, OpenExisting, FileFlagOverlapped, IntPtr.Zero);
        if (handle.IsInvalid)
        {
            handle.Dispose();
            return null;
        }
        // HID over Bluetooth Classic shows up under its service class, 00001124-....
        bool bluetooth = path.Contains("00001124-0000-1000-8000-00805f9b34fb", StringComparison.OrdinalIgnoreCase);
        if (_announced != path)
        {
            _announced = path;
            LoggingService.Info("Controller", $"PlayStation controller found (product {productId:X4}, {(bluetooth ? "Bluetooth" : "USB")})");
        }
        FileStream stream;
        try
        {
            stream = new FileStream(handle, FileAccess.Read, 0, isAsync: true);
        }
        catch
        {
            handle.Dispose();
            throw;
        }
        return new Device { Stream = stream, ProductId = productId, Bluetooth = bluetooth, ReportLength = reportLength, Empty = productId == DualShock4Adapter };
    }

    private static string? InterfacePath(IntPtr set, ref SpDeviceInterfaceData data)
    {
        SetupDiGetDeviceInterfaceDetailW(set, ref data, IntPtr.Zero, 0, out int size, IntPtr.Zero);
        if (size <= 4) return null;
        IntPtr detail = Marshal.AllocHGlobal(size);
        try
        {
            // SP_DEVICE_INTERFACE_DETAIL_DATA_W's cbSize: a DWORD and one WCHAR, padded to 8 on 64-bit.
            Marshal.WriteInt32(detail, IntPtr.Size == 8 ? 8 : 6);
            if (!SetupDiGetDeviceInterfaceDetailW(set, ref data, detail, size, out _, IntPtr.Zero)) return null;
            return Marshal.PtrToStringUni(detail + 4);
        }
        finally
        {
            Marshal.FreeHGlobal(detail);
        }
    }

    private const int DigcfPresent = 0x02, DigcfDeviceInterface = 0x10;
    private const uint GenericRead = 0x80000000, FileShareReadWrite = 0x3, OpenExisting = 3, FileFlagOverlapped = 0x40000000;
    private const int HidpStatusSuccess = 0x00110000;

    [StructLayout(LayoutKind.Sequential)]
    private struct SpDeviceInterfaceData
    {
        public int Size;
        public Guid InterfaceClassGuid;
        public int Flags;
        public IntPtr Reserved;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct HiddAttributes
    {
        public int Size;
        public ushort VendorId, ProductId, VersionNumber;
    }

    // HIDP_CAPS is 32 USHORTs; only the report lengths at its start are read.
    [StructLayout(LayoutKind.Sequential, Size = 64)]
    private struct HidpCaps
    {
        public ushort Usage, UsagePage, InputReportByteLength, OutputReportByteLength, FeatureReportByteLength;
    }

    [DllImport("hid.dll")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern void HidD_GetHidGuid(out Guid hidGuid);

    [DllImport("hid.dll")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [return: MarshalAs(UnmanagedType.U1)]
    private static extern bool HidD_GetAttributes(SafeFileHandle device, ref HiddAttributes attributes);

    [DllImport("hid.dll")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [return: MarshalAs(UnmanagedType.U1)]
    private static extern bool HidD_GetPreparsedData(SafeFileHandle device, out IntPtr preparsed);

    [DllImport("hid.dll")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [return: MarshalAs(UnmanagedType.U1)]
    private static extern bool HidD_FreePreparsedData(IntPtr preparsed);

    [DllImport("hid.dll")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern int HidP_GetCaps(IntPtr preparsed, out HidpCaps caps);

    [DllImport("setupapi.dll", CharSet = CharSet.Unicode)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern IntPtr SetupDiGetClassDevsW(ref Guid classGuid, IntPtr enumerator, IntPtr parent, int flags);

    [DllImport("setupapi.dll")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetupDiEnumDeviceInterfaces(IntPtr set, IntPtr deviceInfo, ref Guid classGuid, int index, ref SpDeviceInterfaceData data);

    [DllImport("setupapi.dll", CharSet = CharSet.Unicode)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetupDiGetDeviceInterfaceDetailW(IntPtr set, ref SpDeviceInterfaceData data, IntPtr detail, int detailSize, out int requiredSize, IntPtr deviceInfo);

    [DllImport("setupapi.dll")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetupDiDestroyDeviceInfoList(IntPtr set);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern SafeFileHandle CreateFileW(string path, uint access, uint share, IntPtr security, uint creation, uint flags, IntPtr template);
}
