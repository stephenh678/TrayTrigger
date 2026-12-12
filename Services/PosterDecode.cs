using System;
using System.Runtime.InteropServices;

namespace TrayTrigger.Services;

/// <summary>
/// How wide, in pixels, to decode a game's poster: as wide as the largest card draws it on this screen (an Extra Large
/// card under the pointer, at Windows' scaling), at most 600, and at most 368 on a PC with 8 GB of memory or less. A poster
/// narrower than that is kept at its own size, and a picture wider than it is tall gets this as its height
/// (<see cref="IconExtractorService.LoadBitmapSafely"/>). The file on disk is never changed: only how many of its pixels
/// are kept in memory.
///
/// <para>TrayTrigger is system DPI aware, so it draws at one scaling, the one Windows had when TrayTrigger started, for
/// as long as it runs (Windows stretches the whole window on a screen scaled differently). That scaling is the only one
/// that matters here, and it can't change under TrayTrigger, so the width is worked out once.</para>
/// </summary>
public static class PosterDecode
{
    /// <summary>Sharp on the Poster Grid up to 200%: what every card used before, kept for PCs short of memory.</summary>
    internal const int LowMemory = 368;

    /// <summary>SteamGridDB's posters are 600 wide; Steam's 2x is 1200. Past 600 adds memory and little else.</summary>
    internal const int Full = 600;

    /// <summary>
    /// The widest a poster is drawn, at 100% scaling: an Extra Large card (240) with its art zoomed 8% under the pointer
    /// (Show details on hover; the card lift otherwise grows it 5%), rounded up. Every other place a card's poster shows
    /// (the Poster Grid, the Showcase strip, Play Stats) is smaller; the Showcase backdrop draws it blurred. It is enough
    /// as a wide picture's height too: the tallest tile such a picture has to fill is the Showcase strip's, 246.
    /// </summary>
    internal const int LargestCardWidth = 260;

    /// <summary>8 GB and less counts as short of memory.</summary>
    internal const long LowMemoryLimitKilobytes = 8L * 1024 * 1024;

    private static readonly Lazy<int> _width = new(() =>
    {
        double scale = SystemScale();
        int width = WidthFor(InstalledMemoryKilobytes(), scale);
        LoggingService.Verbose("Posters", scale > 0
            ? $"Posters load {width} wide, for {scale * 100:0}% scaling."
            : $"Posters load {width} wide (Windows' scaling unknown).");
        return width;
    });

    /// <summary>The decode width for a card's poster.</summary>
    public static int Width => _width.Value;

    /// <summary>
    /// The width for a PC with this much memory installed (0 when it can't be read) and this scaling (1 is 100%; 0 when
    /// it can't be read: the most the memory allows).
    /// </summary>
    internal static int WidthFor(long installedKilobytes, double scale)
    {
        int most = installedKilobytes > 0 && installedKilobytes <= LowMemoryLimitKilobytes ? LowMemory : Full;
        if (!(scale > 0) || double.IsInfinity(scale)) return most;
        return Math.Min(most, (int)Math.Ceiling(LargestCardWidth * scale));
    }

    /// <summary>Windows' scaling for the system, which TrayTrigger draws at (1 is 100%); 0 when unknown.</summary>
    private static double SystemScale()
    {
        try
        {
            uint dpi = GetDpiForSystem();
            return dpi > 0 ? dpi / 96.0 : 0;
        }
        catch (EntryPointNotFoundException)
        {
            return 0;   // before Windows 10 1607: the most the memory allows
        }
        catch (Exception ex)
        {
            LoggingService.Swallowed("Posters", ex, "reading Windows' scaling");
            return 0;
        }
    }

    /// <summary>The memory installed, in KB, as the PC's firmware reports it (an 8 GB PC is exactly 8 GB here); 0 when unknown.</summary>
    private static long InstalledMemoryKilobytes()
    {
        try
        {
            if (GetPhysicallyInstalledSystemMemory(out ulong kilobytes) && kilobytes > 0) return (long)kilobytes;
            // Some virtual machines report no firmware table: what Windows can use instead. That is a little under what
            // is installed, never over, so an 8 GB PC still reads as 8 GB or less.
            var status = new MemoryStatusEx { Length = (uint)Marshal.SizeOf<MemoryStatusEx>() };
            if (GlobalMemoryStatusEx(ref status) && status.TotalPhys > 0)
                return (long)(status.TotalPhys / 1024);
        }
        catch (Exception ex)
        {
            LoggingService.Swallowed("Posters", ex, "reading the memory installed");
        }
        return 0;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MemoryStatusEx
    {
        public uint Length, MemoryLoad;
        public ulong TotalPhys, AvailPhys, TotalPageFile, AvailPageFile, TotalVirtual, AvailVirtual, AvailExtendedVirtual;
    }

    [DllImport("user32.dll")] private static extern uint GetDpiForSystem();
    [DllImport("kernel32.dll")] [return: MarshalAs(UnmanagedType.Bool)] private static extern bool GetPhysicallyInstalledSystemMemory(out ulong totalKilobytes);
    [DllImport("kernel32.dll")] [return: MarshalAs(UnmanagedType.Bool)] private static extern bool GlobalMemoryStatusEx(ref MemoryStatusEx buffer);
}
