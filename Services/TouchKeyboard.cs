using System;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Threading;

namespace TrayTrigger.Services;

/// <summary>
/// Windows' own touch keyboard, shown for the full-screen Library's search box when the controller's Y (Triangle)
/// puts the cursor there, so a search can be typed from the couch. Only shown, never typed into: what is typed goes to
/// the box as from any keyboard. If it can't be shown (no touch keyboard on this Windows, a policy), nothing happens
/// beyond a line in the log, and the box still has the cursor for a real keyboard.
/// </summary>
public static class TouchKeyboard
{
    // ITipInvocation: the touch keyboard's own toggle, from TabTip.exe's broker.
    [ComImport, Guid("37c994e7-432b-4834-a2f7-dce1f13b834b"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface ITipInvocation
    {
        void Toggle(IntPtr hwnd);
    }

    // IFrameworkInputPane: where the touch keyboard is on screen, empty while it is hidden (Windows 8 and later).
    [ComImport, Guid("5752238B-24F0-495A-82F1-2FD593056796"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IFrameworkInputPane
    {
        void Advise(IntPtr window, IntPtr handler, out int cookie);
        void AdviseWithHWND(IntPtr hwnd, IntPtr handler, out int cookie);
        void Unadvise(int cookie);
        void Location(out Rect rect);
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Rect { public int Left, Top, Right, Bottom; }

    private static readonly Guid TipInvocationClass = new("4ce576fa-83dc-4F88-951c-9d0782b4e376");
    private static readonly Guid FrameworkInputPaneClass = new("D5120AA3-46BA-44C5-822D-CA8092C1FC72");

    [DllImport("user32.dll")]
    private static extern IntPtr GetDesktopWindow();

    /// <summary>Whether the touch keyboard is on screen; false when that can't be told.</summary>
    public static bool IsShown()
    {
        object? pane = null;
        try
        {
            pane = Activator.CreateInstance(Type.GetTypeFromCLSID(FrameworkInputPaneClass, throwOnError: true)!);
            ((IFrameworkInputPane)pane!).Location(out var rect);
            return rect.Right - rect.Left > 0 && rect.Bottom - rect.Top > 0;
        }
        catch (Exception ex)
        {
            LoggingService.Swallowed("TouchKeyboard", ex, "asking whether the touch keyboard is shown");
            return false;
        }
        finally
        {
            if (pane != null && Marshal.IsComObject(pane)) Marshal.ReleaseComObject(pane);
        }
    }

    // TabTip.exe was just started and its broker isn't up yet: the toggle is tried again until it is.
    private static DispatcherTimer? _waiting;

    /// <summary>
    /// Shows the touch keyboard. True when this showed it (or will, once TabTip.exe has started); false when it was
    /// already on screen or can't be shown.
    /// </summary>
    public static bool Show()
    {
        StopWaiting();
        if (IsShown()) return false;
        try
        {
            // Its broker runs with TabTip.exe; started once if it isn't running yet.
            if (Process.GetProcessesByName("TabTip").Length == 0)
            {
                string tabTip = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonProgramFiles),
                    "microsoft shared", "ink", "TabTip.exe");
                if (!File.Exists(tabTip))
                {
                    LoggingService.Info("TouchKeyboard", "No touch keyboard on this PC (TabTip.exe not found)");
                    return false;
                }
                Process.Start(new ProcessStartInfo(tabTip) { UseShellExecute = true })?.Dispose();
                ToggleOnceStarted();
                return true;
            }
            Toggle();
            return true;
        }
        catch (Exception ex)
        {
            LoggingService.Swallowed("TouchKeyboard", ex, "showing the touch keyboard");
            return false;
        }
    }

    /// <summary>
    /// The broker is there only once TabTip.exe has started (until then the toggle's class isn't registered), so it is
    /// tried every 150 ms for three seconds, without holding up the window meanwhile. Starting it may show it already.
    /// </summary>
    private static void ToggleOnceStarted()
    {
        int tries = 0;
        var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(150) };
        timer.Tick += (_, _) =>
        {
            try
            {
                if (!IsShown()) Toggle();
                StopWaiting();
            }
            catch (COMException) when (++tries < 20)
            {
                // Not up yet: the next tick tries again.
            }
            catch (Exception ex)
            {
                StopWaiting();
                LoggingService.Swallowed("TouchKeyboard", ex, "showing the touch keyboard once TabTip.exe started");
            }
        };
        _waiting = timer;
        timer.Start();
    }

    private static void StopWaiting()
    {
        _waiting?.Stop();
        _waiting = null;
    }

    /// <summary>Hides the touch keyboard if it is on screen, and stops one still waiting to be shown.</summary>
    public static void Hide()
    {
        StopWaiting();
        if (!IsShown()) return;
        try
        {
            Toggle();
        }
        catch (Exception ex)
        {
            LoggingService.Swallowed("TouchKeyboard", ex, "hiding the touch keyboard");
        }
    }

    private static void Toggle()
    {
        object? tip = Activator.CreateInstance(Type.GetTypeFromCLSID(TipInvocationClass, throwOnError: true)!);
        try
        {
            ((ITipInvocation)tip!).Toggle(GetDesktopWindow());
        }
        finally
        {
            if (tip != null && Marshal.IsComObject(tip)) Marshal.ReleaseComObject(tip);
        }
    }
}
