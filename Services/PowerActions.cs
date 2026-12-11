using System;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;

namespace TrayTrigger.Services;

public enum PowerAction { Sleep, Restart, ShutDown }

/// <summary>
/// The full-screen Library's Power menu: sleep, restart or shut down the PC, the way the Start menu does. Restart and
/// Shut Down are Windows' own (shutdown.exe), not forced: a program with unsaved work can still ask first.
/// </summary>
public static class PowerActions
{
    // BOOLEAN, one byte, in and out: the default four-byte BOOL would read the return's unset upper bytes.
    [DllImport("powrprof.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.U1)]
    private static extern bool SetSuspendState([MarshalAs(UnmanagedType.U1)] bool hibernate,
        [MarshalAs(UnmanagedType.U1)] bool forceCritical, [MarshalAs(UnmanagedType.U1)] bool disableWakeEvent);

    /// <summary>Does it. Replaced by tests, which must never sleep or shut down the PC running them.</summary>
    internal static Action<PowerAction> Run { get; set; } = Perform;

    private static void Perform(PowerAction action)
    {
        LoggingService.Info("Power", $"{action} from the full-screen Library");
        try
        {
            switch (action)
            {
                case PowerAction.Sleep:
                    if (!SetSuspendState(hibernate: false, forceCritical: false, disableWakeEvent: false))
                        LoggingService.Info("Power", $"Sleep was refused (error {Marshal.GetLastWin32Error()})");
                    break;
                case PowerAction.Restart:
                    Shutdown("/r /t 0");
                    break;
                case PowerAction.ShutDown:
                    Shutdown("/s /t 0");
                    break;
            }
        }
        catch (Exception ex)
        {
            LoggingService.Swallowed("Power", ex, $"{action} from the full-screen Library");
        }
    }

    private static void Shutdown(string arguments) =>
        Process.Start(new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "shutdown.exe"), arguments)
        {
            UseShellExecute = false,
            CreateNoWindow = true,
        })?.Dispose();
}
