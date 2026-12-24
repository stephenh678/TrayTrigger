using System;
using System.Linq;
using System.Windows;

namespace TrayTrigger.Services;

/// <summary>
/// Which of TrayTrigger's windows is really in front. <see cref="Window.IsActive"/> alone doesn't say: it is about
/// TrayTrigger's own windows, so one hidden to the tray, or behind a game, while another program is in front can stay active.
/// </summary>
internal static class FrontWindow
{
    /// <summary>The window in front, or null when it is another program's, or TrayTrigger is in the tray or minimized.</summary>
    internal static Window? Find() => IsThisProgramInFront() ? FindActive() : null;

    /// <summary>TrayTrigger's active window that is on screen, whichever program is in front.</summary>
    internal static Window? FindActive() => Application.Current?.Windows.OfType<Window>().FirstOrDefault(IsActiveOnScreen);

    internal static bool IsActiveOnScreen(Window window) =>
        window.IsActive && window.IsVisible && window.WindowState != WindowState.Minimized;

    /// <summary>The window in front is TrayTrigger's: one of its windows, or its tray menu. Also while Windows is between two windows and names none.</summary>
    internal static bool IsThisProgramInFront()
    {
        IntPtr front = ProcessLauncherService.ForegroundWindow();
        if (front == IntPtr.Zero) return true;
        NativeMethods.GetWindowThreadProcessId(front, out uint program);
        return program == (uint)Environment.ProcessId;
    }
}
