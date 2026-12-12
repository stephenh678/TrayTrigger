using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;

namespace TrayTrigger.Services;

/// <summary>
/// A still picture of the monitor a window is on, held over that monitor while the window changes underneath, then faded
/// away. The picture is only ever in memory, and only for the moment it is up. It swallows a click made meanwhile and
/// never takes the focus (<see cref="NativeOverlay"/>). Window thread only.
/// </summary>
internal sealed class ScreenPicture
{
    private const double FadeMs = 200;
    private const uint MONITOR_DEFAULTTONEAREST = 2, SRCCOPY = 0x00CC0020, CAPTUREBLT = 0x40000000;

    [StructLayout(LayoutKind.Sequential)] private struct Rect { public int Left, Top, Right, Bottom; }
    [StructLayout(LayoutKind.Sequential)] private struct MonitorInfo { public int Size; public Rect Monitor, Work; public uint Flags; }

    [DllImport("user32.dll")] private static extern IntPtr MonitorFromWindow(IntPtr hwnd, uint flags);
    [DllImport("user32.dll", EntryPoint = "GetMonitorInfoW")] [return: MarshalAs(UnmanagedType.Bool)] private static extern bool GetMonitorInfo(IntPtr monitor, ref MonitorInfo info);
    [DllImport("user32.dll")] private static extern IntPtr GetDC(IntPtr hwnd);
    [DllImport("user32.dll")] private static extern int ReleaseDC(IntPtr hwnd, IntPtr hdc);
    [DllImport("gdi32.dll")] private static extern IntPtr CreateCompatibleDC(IntPtr hdc);
    [DllImport("gdi32.dll")] [return: MarshalAs(UnmanagedType.Bool)] private static extern bool DeleteDC(IntPtr hdc);
    [DllImport("gdi32.dll")] private static extern IntPtr CreateCompatibleBitmap(IntPtr hdc, int width, int height);
    [DllImport("gdi32.dll")] private static extern IntPtr SelectObject(IntPtr hdc, IntPtr obj);
    [DllImport("gdi32.dll")] [return: MarshalAs(UnmanagedType.Bool)] private static extern bool DeleteObject(IntPtr obj);
    [DllImport("gdi32.dll")] [return: MarshalAs(UnmanagedType.Bool)] private static extern bool BitBlt(IntPtr to, int x, int y, int w, int h, IntPtr from, int fromX, int fromY, uint operation);

    private readonly Stopwatch _clock = new();
    private IntPtr _hwnd, _bitmap;
    private DispatcherTimer? _fallback;

    private ScreenPicture(IntPtr hwnd, IntPtr bitmap) => (_hwnd, _bitmap) = (hwnd, bitmap);

    /// <summary>Takes the picture and lays it over the monitor. Null if Windows refuses: the change then goes without one.</summary>
    public static ScreenPicture? Take(Window window)
    {
        IntPtr bitmap = IntPtr.Zero;
        try
        {
            ScreenRect area;
            using (new PhysicalPixels())
            {
                var info = new MonitorInfo { Size = Marshal.SizeOf<MonitorInfo>() };
                if (!GetMonitorInfo(MonitorFromWindow(new WindowInteropHelper(window).Handle, MONITOR_DEFAULTTONEAREST), ref info)) return null;
                area = new ScreenRect(info.Monitor.Left, info.Monitor.Top, info.Monitor.Right, info.Monitor.Bottom);
                bitmap = Copy(area);
            }
            if (bitmap == IntPtr.Zero) return null;

            IntPtr hwnd = NativeOverlay.Create(area, 255, picture: bitmap);
            if (hwnd != IntPtr.Zero) return new ScreenPicture(hwnd, bitmap);
        }
        catch (Exception ex)
        {
            LoggingService.Warn("ScreenPicture", $"No picture to fade from: {ex.Message}");
        }
        if (bitmap != IntPtr.Zero) DeleteObject(bitmap);
        return null;
    }

    private static IntPtr Copy(ScreenRect area)
    {
        int width = area.Right - area.Left, height = area.Bottom - area.Top;
        IntPtr screen = GetDC(IntPtr.Zero);
        if (screen == IntPtr.Zero) return IntPtr.Zero;
        IntPtr memory = CreateCompatibleDC(screen), bitmap = CreateCompatibleBitmap(screen, width, height);
        bool copied = false;
        if (memory != IntPtr.Zero && bitmap != IntPtr.Zero)
        {
            IntPtr previous = SelectObject(memory, bitmap);
            copied = BitBlt(memory, 0, 0, width, height, screen, area.Left, area.Top, SRCCOPY | CAPTUREBLT);
            SelectObject(memory, previous);
        }
        if (memory != IntPtr.Zero) DeleteDC(memory);
        ReleaseDC(IntPtr.Zero, screen);
        if (copied) return bitmap;
        if (bitmap != IntPtr.Zero) DeleteObject(bitmap);
        return IntPtr.Zero;
    }

    /// <summary>How solid the picture is <paramref name="ms"/> into the fade: 255 at the start, 0 at the end, slowing at both.</summary>
    internal static byte AlphaAt(double ms)
    {
        double t = Math.Clamp(ms / FadeMs, 0, 1);
        return (byte)Math.Round(255 * (1 - t * t * (3 - 2 * t)));
    }

    /// <summary>Fades the picture away to what is under it; with Windows' animation effects off, it just goes.</summary>
    public void FadeAway()
    {
        if (_hwnd == IntPtr.Zero || _clock.IsRunning) return;
        if (!SystemParameters.ClientAreaAnimation) { Close(); return; }
        _clock.Start();
        CompositionTarget.Rendering += OnFrame;
        // Never leave it up if frames stop coming (the screen locks, say).
        _fallback = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(FadeMs * 4) };
        _fallback.Tick += (_, _) => Close();
        _fallback.Start();
    }

    private void OnFrame(object? sender, EventArgs e)
    {
        double ms = _clock.Elapsed.TotalMilliseconds;
        if (ms >= FadeMs) Close();
        else NativeOverlay.SetAlpha(_hwnd, AlphaAt(ms));
    }

    public void Close()
    {
        if (_hwnd == IntPtr.Zero) return;
        CompositionTarget.Rendering -= OnFrame;
        _fallback?.Stop();
        NativeOverlay.Destroy(_hwnd);
        DeleteObject(_bitmap);
        _hwnd = _bitmap = IntPtr.Zero;
    }
}
