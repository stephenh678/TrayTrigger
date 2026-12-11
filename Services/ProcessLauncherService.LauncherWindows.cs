using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using TrayTrigger.Models;

namespace TrayTrigger.Services;

/// <summary>
/// "Keep game launchers minimized when launching a game", for the clients with no quiet-start switch: the EA app,
/// Ubisoft Connect, the Rockstar Games Launcher and the Amazon Games app. Battle.net is left alone: its launch retries and
/// Play-tab fallback need its window, and it has its own minimize-to-tray setting. While a game they started
/// is starting, their windows are minimized as they appear.
/// </summary>
public partial class ProcessLauncherService
{
    /// <summary>How long after the launch the client's windows are watched for.</summary>
    internal static readonly TimeSpan LauncherMinimizeWindow = TimeSpan.FromSeconds(60);
    private static readonly TimeSpan LauncherMinimizePoll = TimeSpan.FromMilliseconds(250);

    /// <summary>
    /// Whether a launch minimizes its client's windows: the option is on, the game goes through one of these clients
    /// (not Steam, Epic or GOG, which start quietly, and not a game started straight from its exe), the client was not
    /// already open, and the game is not played without changes.
    /// </summary>
    internal static bool ShouldMinimizeLauncher(LaunchRoute route, bool keepMinimized, bool withoutChanges, bool clientWasRunning) =>
        keepMinimized && !withoutChanges && !clientWasRunning && route is
            LaunchRoute.EaClient or LaunchRoute.UbisoftClient or LaunchRoute.RockstarClient or LaunchRoute.AmazonClient;

    private void StartMinimizingLauncher(ActiveGameSession session)
    {
        if (!ShouldMinimizeLauncher(session.Route, ShouldKeepLaunchersMinimized, session.WithoutChanges, session.ClientWasRunning)) return;
        if (LaunchRouter.ClientPlatformFor(session.Route) is not { } platform) return;
        string label = LaunchRouter.PlatformLabelFor(session.Route);
        _ = Task.Run(() => MinimizeLauncherWindows(session, platform, label));
    }

    /// <summary>
    /// Minimizes each of the client's own windows once, as it shows, until the game is seen running, its session ends,
    /// or <see cref="LauncherMinimizeWindow"/> passes. A window is minimized once, so one the player brings back stays.
    /// Never hidden and never closed.
    /// </summary>
    private void MinimizeLauncherWindows(ActiveGameSession session, LauncherPlatform platform, string label)
    {
        try
        {
            var done = new HashSet<IntPtr>();
            var filter = LauncherClientCloser.ClientFilter(platform);
            var deadline = DateTime.UtcNow + LauncherMinimizeWindow;
            while (DateTime.UtcNow < deadline && !session.GameStarted && Volatile.Read(ref session.Finished) == 0)
            {
                foreach (string name in LauncherClientCloser.ClientProcessNames(platform))
                {
                    var processes = Process.GetProcessesByName(name);
                    try
                    {
                        foreach (var process in processes)
                        {
                            if (filter != null && !filter(process)) continue;
                            foreach (var hWnd in ProcessPathResolver.TopLevelWindows(process.Id))
                            {
                                // Owned windows (a tooltip, a dialog) go with their owner.
                                if (done.Contains(hWnd) || !NativeMethods.IsWindowVisible(hWnd) || IsIconic(hWnd) || GetWindow(hWnd, GW_OWNER) != IntPtr.Zero) continue;
                                if (!ShowWindowAsync(hWnd, SW_MINIMIZE)) continue;
                                done.Add(hWnd);
                                if (done.Count == 1)
                                {
                                    LaunchRecord.Note(session.GameId, LaunchRecord.Launch, $"minimized the {label} window while the game started");
                                    LoggingService.Info("Launcher", $"Minimized the {label} window while '{session.Game.Name}' started.");
                                }
                            }
                        }
                    }
                    finally { foreach (var p in processes) p.Dispose(); }
                }
                Thread.Sleep(LauncherMinimizePoll);
            }
        }
        catch (Exception ex)
        {
            LoggingService.Swallowed("Launcher", ex, $"minimizing the {label} window while a game starts");
        }
    }
}
