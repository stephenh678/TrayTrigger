using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Input;
using H.NotifyIcon;
using System.Runtime.InteropServices;
using TrayTrigger.Models;
using TrayTrigger.Services;
using TrayTrigger.ViewModels;
using TrayTrigger.Views;

namespace TrayTrigger;

public partial class App : Application
{
    private const string MutexName = "TrayTrigger_SingleInstance_Mutex";
    private const string EventName = "TrayTrigger_ShowWindow_Event";

    private static Mutex? _singleInstanceMutex;
    private static EventWaitHandle? _showWindowEvent;
    // "--fullscreen" (or the older "--couch") from a second copy: the running one opens Fullscreen mode (the show event only shows the window).
    private const string FullScreenEventName = "TrayTrigger_FullScreenLibrary_Event";
    private static EventWaitHandle? _fullScreenEvent;

    /// <summary>"--fullscreen", or "--couch", its name before 2.2.0, which old shortcuts still use.</summary>
    internal static bool AsksForFullScreenLibrary(string[] args) =>
        args.Any(a => a.Equals("--fullscreen", StringComparison.OrdinalIgnoreCase) || a.Equals("--couch", StringComparison.OrdinalIgnoreCase));

    private const int MaxDispatcherExceptionsPerWindow = 3;
    private static readonly TimeSpan DispatcherExceptionWindow = TimeSpan.FromSeconds(30);
    private int _dispatcherExceptionCount;
    private DateTime _dispatcherExceptionWindowStart = DateTime.MinValue;

    private StorageService _storageService = null!;
    private ShortcutService _shortcutService = null!;
    private IconExtractorService _iconExtractorService = null!;
    private SteamScannerService _steamScannerService = null!;
    private GogScannerService _gogScannerService = null!;
    private EaScannerService _eaScannerService = null!;
    private EpicScannerService _epicScannerService = null!;
    private UbisoftScannerService _ubisoftScannerService = null!;
    private XboxScannerService _xboxScannerService = null!;
    private BattleNetScannerService _battleNetScannerService = null!;
    private RockstarScannerService _rockstarScannerService = null!;
    private AmazonScannerService _amazonScannerService = null!;
    private PerformanceProfileService _performanceProfileService = null!;
    private ProcessLauncherService _launcherService = null!;
    private GameScriptService? _gameScriptService;
    private HotkeyManager _hotkeyManager = null!;
    private StartupManager _startupManager = null!;
    private TrayPromotionService _trayPromotionService = null!;
    private MainViewModel _mainViewModel = null!;
    private readonly FootprintMeter _footprint = new();
    private WhilePlaying _whilePlaying = null!;

    /// <summary>Lets go of every poster and Showcase banner, and the theme's picture, while a game plays (<see cref="WhilePlaying"/>): how many, and their size.</summary>
    private (int Pictures, long Bytes) ReleasePictures()
    {
        // The startup load still decoding (TrayTrigger started with the game): what it applies after this goes too.
        var load = _mainViewModel.Library.HeavyStateLoad;
        if (!load.IsCompleted)
            _ = load.ContinueWith(_ => Dispatcher.BeginInvoke(() =>
            {
                if (!_whilePlaying.PicturesAway) return;
                var (count, _) = ReleasePictures();
                LoggingService.Verbose("WhilePlaying", $"Let go of {count} more {(count == 1 ? "picture" : "pictures")} the startup load had shown meanwhile.");
            }), TaskScheduler.Default);
        var (bytes, _) = PictureMemory();
        int released = 0;
        foreach (var card in _mainViewModel.Library.Games)
            if (card.ReleaseCover()) released++;
        bytes -= PictureMemory().Bytes;
        var banners = _mainViewModel.Library.Showcase.ReleaseBanners();
        released += banners.Count;
        bytes += banners.Bytes;
        if (TrayTrigger.Services.Theming.ThemeBackgroundState.Instance.Image is { } picture)
        {
            released++;
            bytes += (long)picture.PixelWidth * picture.PixelHeight * 4;
        }
        TrayTrigger.Services.Theming.ThemeService.Instance.PictureAway = true;
        GiveBackMemorySoon();
        return (released, bytes);
    }

    /// <summary>How long after the pictures go their memory is given back: WPF has let go of them by then, and a quick look at TrayTrigger costs nothing.</summary>
    private static readonly TimeSpan GiveBackDelay = TimeSpan.FromSeconds(5);
    private int _giveBack;

    /// <summary>
    /// Hands the memory of the pictures let go of, and all else TrayTrigger isn't using, back to Windows, once, off the window's thread. Not when they are back
    /// by then; letting go of them again starts the wait over, so switching to and fro never piles these up.
    /// </summary>
    private void GiveBackMemorySoon()
    {
        int turn = Interlocked.Increment(ref _giveBack);
        _ = Task.Run(async () =>
        {
            await Task.Delay(GiveBackDelay);
            if (turn != Volatile.Read(ref _giveBack) || !_whilePlaying.PicturesAway) return;
            // The pixels are the decoder's, outside .NET's own memory: freed as the pictures' objects are finalized, so the
            // first collection has to have finished (not a background one) before the wait.
            GC.Collect();
            GC.WaitForPendingFinalizers();
            // Aggressive: .NET also gives back the memory it keeps for later, 10 to 20 MB, in under 20 ms.
            GC.Collect(2, GCCollectionMode.Aggressive, blocking: true, compacting: true);
            // Last, so what .NET let go of isn't read back in. Not when the player came back to TrayTrigger meanwhile.
            if (turn == Volatile.Read(ref _giveBack) && _whilePlaying.PicturesAway) WhilePlaying.HandBackUnusedMemory();
        });
    }

    /// <summary>Reads the theme's picture, the posters and the Showcase banner again, the posters off the window's thread.</summary>
    private Task RestorePicturesAsync()
    {
        TrayTrigger.Services.Theming.ThemeService.Instance.PictureAway = false;
        // Started in the tray and never opened: the posters still wait for the window, game or not.
        if (_mainViewModel.Library.PostersHeld) return _mainViewModel.Library.Showcase.RestoreBanner();
        var banner = _mainViewModel.Library.Showcase.RestoreBanner();
        return Task.WhenAll(_mainViewModel.Library.Games.ToList().Select(card => card.RestoreCoverAsync()).Append(banner));
    }

    /// <summary>One of TrayTrigger's windows is in front. Its tray menu is a popup, not a window, so it doesn't count.</summary>
    private bool WindowInFront() => FrontWindow.Find() != null;

    /// <summary>
    /// Whether any of the main window can be seen, so its pictures stay: TrayTrigger is in front, or the window is the top
    /// one at some of 25 points spread over it (on a second screen, or beside another program's window). Windows passes
    /// over click-through overlays, such as the one that dims other screens, and a window on another virtual desktop.
    /// </summary>
    private bool LibraryInView()
    {
        if (_mainWindow is not { IsVisible: true } main || main.WindowState == WindowState.Minimized) return false;
        if (WindowInFront()) return true;
        IntPtr handle = new System.Windows.Interop.WindowInteropHelper(main).Handle;
        using var physical = new PhysicalPixels();
        if (!GetWindowRect(handle, out NativeRect at)) return false;
        for (int point = 0; point < 25; point++)
        {
            // The middle of each cell of a 5 by 5 grid.
            int x = at.Left + (at.Right - at.Left) * (2 * (point % 5) + 1) / 10;
            int y = at.Top + (at.Bottom - at.Top) * (2 * (point / 5) + 1) / 10;
            if (WindowFromPoint(new System.Drawing.Point(x, y)) == handle) return true;
        }
        return false;
    }

    [DllImport("user32.dll")] private static extern IntPtr WindowFromPoint(System.Drawing.Point point);

    /// <summary>The decoded posters' and icons' size in memory (4 bytes a pixel), and how many posters. UI thread.</summary>
    private (long Bytes, int Posters) PictureMemory()
    {
        long bytes = 0;
        int posters = 0;
        foreach (var card in _mainViewModel.Library.Games)
        {
            if (card.CoverImage is { } cover) { bytes += (long)cover.PixelWidth * cover.PixelHeight * 4; posters++; }
            if (card.IconImage is { } icon) bytes += (long)icon.PixelWidth * icon.PixelHeight * 4;
        }
        return (bytes, posters);
    }
    // Kept so the timer it owns lives as long as the app.
    private GamepadNavigator? _gamepadNavigator;
    private ControllerBatteryWatch? _controllerBattery;

    private TaskbarIcon? _trayIcon;

    /// <summary>The tray tooltip while nothing is playing.</summary>
    private const string DefaultTrayToolTip = "TrayTrigger - Game Launcher";
    /// <summary>The shell truncates a tray tooltip past this; do it ourselves so it ends cleanly.</summary>
    private const int MaxTrayToolTipLength = 127;
    /// <summary>Re-writes the tooltip's elapsed time while a game is running; stopped when none is.</summary>
    private System.Windows.Threading.DispatcherTimer? _trayToolTipTimer;

    /// <summary>Checks whether an automatic backup is due: shortly after start, then once a day.</summary>
    private System.Windows.Threading.DispatcherTimer? _autoBackupTimer;

    private const int SM_CXSMICON = 49;
    private const int SM_CYSMICON = 50;

    [DllImport("user32.dll")]
    private static extern int GetSystemMetrics(int nIndex);
    private MainWindow? _mainWindow;
    // Read by the single-instance listener thread as well as the UI thread.
    private volatile bool _isShuttingDown = false;
    /// <summary>Set by the first shutdown save (see <see cref="SaveSettingsOnShutdown"/>), so the
    /// paths that follow it - OnExit, the ProcessExit fallback - do not write the same file again.</summary>
    private volatile bool _settingsSavedOnExit;
    /// <summary>Process exit code for <see cref="ExitApplication"/>: non-zero when the release
    /// screenshot could not be written, so a script refreshing the site image can tell.</summary>
    private int _exitCode;
    /// <summary>Set by the release screenshot: that run resizes the window for the capture and may
    /// share settings.json with a running instance, so nothing it holds is written back.</summary>
    private volatile bool _skipSettingsSaveOnExit;
    private Action<string> _logger = _ => { };

    public App()
    {
        ShutdownMode = ShutdownMode.OnExplicitShutdown;
        // Before anything else can fail: a crash from here on is written to crash.log and the person is told.
        CrashReport.Install();
    }

    protected override void OnStartup(StartupEventArgs e)
    {
        CrashReport.Quiet = IsUnattendedRun(e.Args);
        try
        {
            StartApp(e);
        }
        catch (Exception ex)
        {
            string? file = CrashReport.Write("startup", ex);
            LoggingService.Error("App", "TrayTrigger failed while starting.", ex);

            // With the tray icon up the app is usable: the dispatcher handler below logs this one and says so, as it always did.
            if (_trayIcon != null) throw;

            // No tray icon means no window and no way back into the app, so a process left running would only be a hidden
            // instance that the next launch hands over to. Say what happened, and end it.
            CrashReport.Show(atStart: true, file);
            _isShuttingDown = true;
            Shutdown(1);
            Environment.Exit(1);
        }
    }

    /// <summary>
    /// A run nobody is watching, which must not wait on a message box: a capture or a test (the screenshot and test switches), or the
    /// uninstaller's call that puts the DLSS overrides back.
    /// </summary>
    internal static bool IsUnattendedRun(string[] args) =>
        IsReleaseScreenshotRequest(args) || args.Any(a =>
            a.StartsWith("--screenshot", StringComparison.OrdinalIgnoreCase) || a.StartsWith("-screenshot", StringComparison.OrdinalIgnoreCase) ||
            a.StartsWith("--test", StringComparison.OrdinalIgnoreCase) || a.StartsWith("-test", StringComparison.OrdinalIgnoreCase) ||
            a.Equals("--restore-dlss", StringComparison.OrdinalIgnoreCase) ||
            a.Equals(ElevatedHelper.Switch, StringComparison.Ordinal));

    /// <summary>The theme, text size and font, before any window exists. A command-line choice (a capture or a test) wins over the setting and is not saved.</summary>
    private static void ApplyStartupAppearance(AppSettings startupSettings, string[] args)
    {
        // Before any window exists, so the first frame already has the chosen colors. "--theme <id>" (a
        // capture or a test) wins over the setting and is not saved.
        TrayTrigger.Services.Theming.ThemeService.Instance.ShowBackground = startupSettings.ShowThemeBackground;
        // The text size: the one in Settings, unless the theme sets its own. "--text-scale <percent>" (a capture) wins over both and is not saved.
        TrayTrigger.Services.AppTypography.SystemPercent = Math.Clamp(startupSettings.TextSizePercent,
            TrayTrigger.Services.AppTypography.MinScalePercent, TrayTrigger.Services.AppTypography.MaxScalePercent);
        int scaleArg = Array.FindIndex(args, a => a.Equals("--text-scale", StringComparison.OrdinalIgnoreCase));
        if (scaleArg >= 0 && scaleArg + 1 < args.Length
            && double.TryParse(args[scaleArg + 1], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out double scalePercent))
            TrayTrigger.Services.AppTypography.OverrideScale = scalePercent / 100.0;
        // The font: the one in Settings. "--font <name>" (a capture) wins over it and is not saved.
        TrayTrigger.Services.AppFonts.SystemName = TrayTrigger.Services.AppFonts.Find(startupSettings.FontName) ?? string.Empty;
        int fontArg = Array.FindIndex(args, a => a.Equals("--font", StringComparison.OrdinalIgnoreCase));
        if (fontArg >= 0 && fontArg + 1 < args.Length) TrayTrigger.Services.AppFonts.OverrideName = args[fontArg + 1];
        int themeArg = Array.FindIndex(args, a => a.Equals("--theme", StringComparison.OrdinalIgnoreCase));
        TrayTrigger.Services.Theming.ThemeService.Instance.Apply(
            themeArg >= 0 && themeArg + 1 < args.Length ? args[themeArg + 1] : startupSettings.ThemeId);
    }

    /// <summary>The last-resort save on process exit, the exit log line, and what an unhandled exception on the UI thread does.</summary>
    private void HookProcessLifetime()
    {
        AppDomain.CurrentDomain.ProcessExit += (s, args) =>
        {
            try
            {
                // Last-resort save, for a shutdown that never ran ExitApplication (killed from
                // Task Manager, a Windows log-off). When the normal exit path did run it has
                // already written the same object moments earlier, so repeating it here is a
                // second full encrypt-and-replace of settings.json for no gain.
                SaveSettingsOnShutdown("App.ProcessExit");
            }
            catch (Exception ex)
            {
                LoggingService.Warn("App", $"Failed to save settings during ProcessExit: {ex.Message}");
            }
            LoggingService.Info("App", "ProcessExit triggered and finished.");
        };

        Exit += (s, args) =>
        {
            LoggingService.Info("App", $"Application.Exit triggered! Code={args.ApplicationExitCode}");
        };

        // A task nobody awaited, whose failure would otherwise go unseen (TaskLogging.LogFailures covers the known ones).
        TaskScheduler.UnobservedTaskException += (s, args) =>
        {
            LoggingService.Error("App", "A background task failed and nothing was waiting for it", args.Exception);
            args.SetObserved();
        };

        // A link, folder or Windows page the user asked for that Windows wouldn't open is said, not only logged.
        ShellOpen.ShowFailure = what => Dispatcher.Invoke(() =>
            DialogHost.Current.ShowWarning(WindowHelper.ActiveOwner(), "Couldn't Open It", $"Couldn't open {what}.",
                "Windows didn't open it: nothing may be set up to open it, or it was blocked. The log has the details."));

        DispatcherUnhandledException += (s, args) =>
        {
            LoggingService.Error("App", $"FATAL Dispatcher Exception: {args.Exception}");

            var now = DateTime.UtcNow;
            if (now - _dispatcherExceptionWindowStart > DispatcherExceptionWindow)
            {
                _dispatcherExceptionWindowStart = now;
                _dispatcherExceptionCount = 0;
            }
            _dispatcherExceptionCount++;

            if (_dispatcherExceptionCount > MaxDispatcherExceptionsPerWindow)
            {
                // Repeated exceptions in a short window mean the app is likely in a
                // corrupted state rather than hitting one isolated fluke - shut down
                // cleanly (saving settings) instead of continuing to run broken.
                LoggingService.Error("App", "Too many unhandled exceptions in a short window; exiting instead of continuing in a possibly corrupted state.");
                // Notify before ExitApplication() disposes the tray icon.
                ShowTrayNotification("TrayTrigger", "Too many errors occurred; TrayTrigger is closing. Check the log for details.");
                args.Handled = true;
                ExitApplication();
                return;
            }

            // Keep the tray app alive after an isolated exception rather than letting WPF
            // terminate the process - but a silently swallowed exception is invisible to the
            // user, so it goes in Activity & History, whose notification says so once no game is
            // running. Without the history (very early in startup) the old toast stands in.
            if (ActivityService.Current != null)
            {
                ActivityService.Add(ActivityLevel.Problem, "Something went wrong inside TrayTrigger; it's still running",
                    detail: $"{args.Exception.GetType().Name}: {args.Exception.Message}. Show in Log has the details.",
                    groupKey: $"app.error|{args.Exception.GetType().Name}");
            }
            else
            {
                ShowTrayNotification("TrayTrigger", "An error was logged. The app is still running; the log has the details.");
            }
            args.Handled = true;
        };
    }

    /// <summary>
    /// TrayTrigger out of the game's way while it plays (<see cref="WhilePlaying"/>), what it used meanwhile (a line in
    /// debug.log at the game's end), and the full-screen Library's return after the game.
    /// </summary>
    private void WireWhilePlaying()
    {
        _whilePlaying = new WhilePlaying(ReleasePictures, RestorePicturesAsync, WhilePlaying.SetEfficiencyMode, WindowInFront, LibraryInView);
        // Runs only while a game does.
        var look = new System.Windows.Threading.DispatcherTimer { Interval = WhilePlaying.LookInterval };
        look.Tick += (_, _) => _whilePlaying.Look();
        Activated += (_, _) =>
        {
            _whilePlaying.CameToFront();
            // Once the switch is complete: Windows sends this before the window coming forward is the active one.
            Dispatcher.BeginInvoke(_whilePlaying.Look);
        };
        Deactivated += (_, _) =>
        {
            _whilePlaying.WentBehind();
            if (!look.IsEnabled) return;
            look.Stop();    // a whole interval from now
            look.Start();
        };
        // Through the dispatcher, in order, so an end never arrives before its start. The pictures go before the
        // footprint's first reading, so that shows what TrayTrigger holds while the game plays.
        _launcherService.SessionGameStarted += s => Dispatcher.BeginInvoke(() =>
        {
            _whilePlaying.GameStarted(s);
            look.IsEnabled = _whilePlaying.IsPlaying;
            var (bytes, posters) = PictureMemory();
            _footprint.Start(s, s.Game.Name, bytes, posters);
        });
        _launcherService.SessionEnded += s => Dispatcher.BeginInvoke(() =>
        {
            _footprint.End(s);
            _whilePlaying.SessionEnded(s);
            look.IsEnabled = _whilePlaying.IsPlaying;
        });
        // Subscribed after the handler above, so its item is always queued first: the pictures are already coming back
        // (Restored) when this one, at a lower priority, looks.
        _launcherService.SessionEnded += _ => Dispatcher.BeginInvoke(ReturnAfterPicturesAsync, System.Windows.Threading.DispatcherPriority.Background);
    }

    /// <summary>The launch popup and the tools that start with a game or close for it, hooked to the launcher's session events.</summary>
    private void WireLaunchPopupAndCompanionTools()
    {
        // The launch popup: what a game hotkey or tray-menu launch shows while the window is out of
        // sight. The launcher raises its events on background threads.
        _launchPopup = new LaunchPopupCoordinator(
            isEnabled: () => _mainViewModel?.Settings.ShowLaunchPopup == true,
            // "Minimize to system tray when launching a game" hides the window right after the
            // launch, so the in-window notice would vanish with it: the popup is used instead.
            showWhileAppInFront: () => _mainViewModel?.Settings is { } s && (s.ShowLaunchPopupOnEveryLaunch || s.MinimizeOnGameLaunch),
            isAppInFront: IsAppInFront,
            isWaitingForGame: id => _launcherService?.IsWaitingForGame(id) == true,
            showMainWindow: ShowMainWindow,
            iconFor: GetLaunchTargetIcon,
            view: new LaunchPopupHost());
        _mainViewModel.Library.LaunchPopup = _launchPopup;
        _mainViewModel.Tools.LaunchPopup = _launchPopup;

        // Stutter Check runs once, a few seconds after startup and off the UI thread, so the System
        // page opens with a verdict rather than an empty card. Not while a game is running.
        _ = RunStutterCheckAfterStartupAsync();
        _launcherService.SessionStarted += s => Dispatcher.BeginInvoke(() => _launchPopup?.OnSessionStarted(s.GameId, s.PlatformLabel));
        // Smart Search closes as a game starts, so its models aren't in memory while you play.
        _launcherService.SessionStarted += _ => Dispatcher.BeginInvoke(() => _mainWindow?.CloseAskForGame());
        _launcherService.SessionGameStarted += s => Dispatcher.BeginInvoke(() => _launchPopup?.OnGameStarted(s.GameId));
        _launcherService.SessionEnded += s => Dispatcher.BeginInvoke(() => _launchPopup?.OnSessionEnded(s.GameId));

        // Tools that start with games or close for them (Edit Tool). The popup is updated before the
        // tool starts or closes, not queued, so it already names the tool when Windows' administrator
        // prompt dims the screen; the timeout keeps a busy UI thread from holding up the launch.
        var companionTools = new CompanionToolService(
            tools: () => _mainViewModel?.Tools.ToolsSnapshot ?? [],
            isEnabled: () => _mainViewModel?.Settings.EnableTools == true);
        companionTools.Starting += (game, tool) =>
            Dispatcher.Invoke(() => _launchPopup?.OnStartingTool(game.Id, tool?.Name),
                System.Windows.Threading.DispatcherPriority.Send, CancellationToken.None, TimeSpan.FromSeconds(2));
        companionTools.Closing += (game, tool) =>
            Dispatcher.Invoke(() => _launchPopup?.OnClosingTool(game.Id, tool?.Name),
                System.Windows.Threading.DispatcherPriority.Send, CancellationToken.None, TimeSpan.FromSeconds(2));
        // A pre-launch script's "TT:" line, in the popup while the game waits. Queued: the script's
        // output thread mustn't wait on the UI, and a line a moment late is no loss.
        _gameScriptService!.Said += (game, text) => Dispatcher.BeginInvoke(() => _launchPopup?.OnScriptSaid(game.Id, text));
        companionTools.Started += tool => Dispatcher.BeginInvoke(() => _mainViewModel?.Tools.RecordUsed(tool.Id));
        companionTools.StartFailed += message => Dispatcher.BeginInvoke(() =>
        {
            if (_mainViewModel != null) _mainViewModel.Library.StatusMessage = message;
        });
        companionTools.ClosingAsAdministrator += (tool, asking) =>
        {
            if (asking)
            {
                Dispatcher.Invoke(() => _launchPopup?.ShowClosing(new LaunchTarget(tool.Id, tool.Name)),
                    System.Windows.Threading.DispatcherPriority.Send, CancellationToken.None, TimeSpan.FromSeconds(2));
            }
            else
            {
                Dispatcher.BeginInvoke(() => _launchPopup?.EndClosing(tool.Id));
            }
        };
        _launcherService.CompanionTools = companionTools;
        // A note that arrives after a game's Played row was written goes onto that row.
        LaunchRecord.LateNote = _launcherService.NoteOnPlayedRow;
    }

    private void StartApp(StartupEventArgs e)
    {
        ShutdownMode = ShutdownMode.OnExplicitShutdown;
        base.OnStartup(e);

        LoggingService.EnsureLogFileExists();
        _storageService = new StorageService();
        // Started by RestartApplication: the TrayTrigger that started this one still holds the
        // single-instance mutex, and is still writing its settings on the way out.
        WaitForPreviousInstanceToExit(e.Args);
        AppSettings startupSettings;
        try
        {
            startupSettings = _storageService.LoadSettings();
            LoggingService.Initialize(startupSettings.VerboseLoggingEnabled);
        }
        catch
        {
            startupSettings = new AppSettings();
            LoggingService.Initialize(false);
        }
        void Log(string msg) => LoggingService.Info("App", msg);
        _logger = Log;

        TrayTrigger.Views.ComboBoxWheelGuard.Register();

        ApplyStartupAppearance(startupSettings, e.Args);

        // Drop installers left in %TEMP% by earlier in-app updates (off the UI thread: it's
        // file I/O against a folder that may hold several 50 MB files).
        _ = Task.Run(UpdateService.CleanupDownloadedInstallers);

        HookProcessLifetime();

        Log("Application starting...");

        // The uninstaller's last call: the override lives in NVIDIA's driver, not in TrayTrigger,
        // so removing the program would otherwise leave every game's setting behind for good.
        if (e.Args.Any(a => a.Equals("--restore-dlss", StringComparison.OrdinalIgnoreCase)))
        {
            RestoreDlssOverridesAndExit();
            return;
        }

        // The elevated step of a Performance Profile, started under the one administrator prompt: this same program run
        // again with administrator rights to make the changes the NVIDIA driver won't take from a normal process (and
        // to import the registry changes in the same prompt), then it exits. It never gets as far as a window or the
        // single-instance check. See ElevatedHelper.
        if (e.Args.Any(a => a.Equals(ElevatedHelper.Switch, StringComparison.Ordinal)))
        {
            Shutdown(ElevatedHelper.RunAsHelper(e.Args));
            return;
        }

#if DEBUG
        ProcessDevArguments(e);
        if (_isShuttingDown) return;
#endif

        // Single-instance check
        // "--screenshot <file>" works in every build (see App.Screenshot.cs); the rest of the
        // capture and test modes are Debug-only. A screenshot run skips the single-instance
        // check so it can be taken while the real app is running.
        bool isScreenshot = IsReleaseScreenshotRequest(e.Args);
#if DEBUG
        isScreenshot = isScreenshot || e.Args.Any(a => a.StartsWith("--screenshot", StringComparison.OrdinalIgnoreCase) ||
                                       a.StartsWith("-screenshot", StringComparison.OrdinalIgnoreCase) ||
                                       a.StartsWith("--test", StringComparison.OrdinalIgnoreCase) ||
                                       a.StartsWith("-test", StringComparison.OrdinalIgnoreCase));
#endif
        if (!isScreenshot)
        {
            try
            {
                _singleInstanceMutex = new Mutex(true, MutexName, out bool isFirstInstance);
                Log($"Single instance check: isFirstInstance={isFirstInstance}");
                if (!isFirstInstance)
                {
                    try
                    {
                        // "--play <game>" goes to the running copy as a request and leaves its window alone; anything
                        // else is the usual "bring your window forward".
                        var playRequest = PlayRequest.FromArguments(e.Args);
                        if (playRequest != null)
                        {
                            bool sent = PlayRequestChannel.TrySend(playRequest, TimeSpan.FromSeconds(10));
                            Log(sent ? "Sent the play request to the existing instance." : "No existing instance took the play request.");
                        }
                        // A copy from before the full-screen Library has no such event: it gets the usual show below.
                        else if (AsksForFullScreenLibrary(e.Args) && EventWaitHandle.TryOpenExisting(FullScreenEventName, out var fullScreen))
                        {
                            using (fullScreen) fullScreen.Set();
                            Log("Asked the existing instance for Fullscreen mode.");
                        }
                        else
                        {
                            using var evt = EventWaitHandle.OpenExisting(EventName);
                            evt.Set();
                            Log("Signaled existing instance.");
                        }
                    }
                    catch (Exception ex)
                    {
                        Log($"Could not signal existing instance: {ex.Message}");
                    }

                    Shutdown();
                    Environment.Exit(0);
                    return;
                }
            }
            catch (Exception ex)
            {
                Log($"Mutex error: {ex}");
            }

            // A restore unpacked by the last run goes in place now: this is the only instance, and
            // nothing has read the library yet. The settings read above were the old ones.
            if (BackupService.HasPendingRestore(_storageService.BaseDirectory))
            {
                _restoreResult = new BackupService(_storageService).ApplyPendingRestore();
                startupSettings = _storageService.LoadSettings();
                LoggingService.Initialize(startupSettings.VerboseLoggingEnabled);
                // The appearance was set from the settings before the restore; the restored theme, font and text size show now, not after another restart.
                ApplyStartupAppearance(startupSettings, e.Args);
            }
        }

        // Setup background listener for wake-up events
        if (!isScreenshot)
        {
            try
            {
                _showWindowEvent = new EventWaitHandle(false, EventResetMode.AutoReset, EventName);
                _fullScreenEvent = new EventWaitHandle(false, EventResetMode.AutoReset, FullScreenEventName);
                var wakeUps = new WaitHandle[] { _showWindowEvent, _fullScreenEvent };
                var listenerThread = new Thread(() =>
                {
                    while (!_isShuttingDown)
                    {
                        try
                        {
                            int which = WaitHandle.WaitAny(wakeUps);
                            if (_isShuttingDown) break;
                            if (which == 1) Dispatcher.Invoke(OpenFullScreenLibrary);
                            else Dispatcher.Invoke(ShowMainWindow);
                        }
                        catch (Exception ex) when (_isShuttingDown || ex is ObjectDisposedException or TaskCanceledException or OperationCanceledException)
                        {
                            // A second launch while this one closes: the handles or the dispatcher are already gone. Nothing to show.
                            break;
                        }
                    }
                })
                {
                    IsBackground = true
                };
                listenerThread.Start();
                Log("Event listener thread started.");
            }
            catch (Exception ex)
            {
                Log($"Could not initialize ShowWindow event listener: {ex.Message}");
            }
            StartPlayChannel();
        }

        // Check command-line arguments. "--play" starts quietly in the tray: the game is the point, not the window.
        var startupPlayRequest = isScreenshot ? null : PlayRequest.FromArguments(e.Args);
        bool startMinimized = isScreenshot || startupPlayRequest != null || e.Args.Any(a => a.Equals("--minimized", StringComparison.OrdinalIgnoreCase) ||
                                                              a.Equals("-minimized", StringComparison.OrdinalIgnoreCase));
        Log($"startMinimized={startMinimized}");

        // Initialize Core Services
        Log("Initializing Services...");
        _shortcutService = new ShortcutService();
        _iconExtractorService = new IconExtractorService(_storageService);
        _steamScannerService = new SteamScannerService();
        _gogScannerService = new GogScannerService();
        _eaScannerService = new EaScannerService();
        _epicScannerService = new EpicScannerService();
        _ubisoftScannerService = new UbisoftScannerService();
        _xboxScannerService = new XboxScannerService();
        _battleNetScannerService = new BattleNetScannerService();
        _rockstarScannerService = new RockstarScannerService();
        _amazonScannerService = new AmazonScannerService();
        // Same live-settings provider as _gameScriptService below, rather than the convenience
        // constructor's () => storageService.LoadSettings(): that re-read and re-decrypted
        // settings.json from disk on every profile apply and restore - twice per game launch, on
        // the launch hot path - and used the on-disk copy, so a toggle not yet flushed was
        // ignored. Falls back to startupSettings for the window before the ViewModel exists.
        // Activity & History, before anything that records into it (crash recovery, resuming a
        // suspended game). A capture run reads the history but writes none of it.
        ActivityService.Current = new ActivityService(_storageService.BaseDirectory, readOnly: isScreenshot,
            retentionDays: () => (_mainViewModel?.Settings ?? startupSettings).ActivityRetentionDays);
        // Play Stats' sessions, before anything can end a session (resuming a suspended game). A capture run writes none.
        PlaySessionLog.Current = new PlaySessionLog(_storageService.BaseDirectory, readOnly: isScreenshot);
        // Once: the plays Activity & History still remembers, so Play Stats doesn't start empty.
        if (!isScreenshot)
        {
            try { PlaySessionLog.Current.AddFromActivityOnce(ActivityService.Current.Entries); }
            catch (Exception ex) { LoggingService.Swallowed("PlayStats", ex, "adding plays from Activity & History"); }
        }
        if (!isScreenshot) NoteVersionChange(startupSettings);
        _performanceProfileService = new PerformanceProfileService(
            _storageService,
            () => _mainViewModel?.Settings ?? startupSettings,
            new WindowsTweakBackend(),
            new NvApiDrsBackend())
        {
            // A Steam game's program, remembered from its last session, counts only inside its install folder.
            SteamInstallDirLookup = _steamScannerService.FindInstallDirForAppId
        };
        // A screenshot run skips the single-instance check, so the snapshot on disk may belong to
        // a game the real instance is running right now - not a crash to recover from.
        if (!isScreenshot)
        {
            _performanceProfileService.RecoverFromCrashIfNeeded();
            DisplayModeService.Shared.RecoverIfNeeded();
            foreach (var audio in AudioOutputService.Both) audio.RecoverIfNeeded();
            // An Ultimate plan made before 1.5.1 still unparks every core on a dual-CCD Ryzen X3D;
            // a plan left on all the time may not be applied again for months. Returns at once elsewhere.
            _ = Task.Run(SystemTweaksService.KeepX3dCoreParkingInExistingPlans);
            // A trailer playing when TrayTrigger last ended left its stream cache and page: nothing of trailers is kept.
            _ = Task.Run(() => TrailerPage.RemoveLeftovers());
        }
        // The Settings "Enable game scripts" switch is enforced here, not just in the edit dialog.
        _gameScriptService = new GameScriptService(
            () => (_mainViewModel?.Settings ?? startupSettings).EnableGameScripts,
            () => (_mainViewModel?.Settings ?? startupSettings).ScriptDefaults);
        _launcherService = new ProcessLauncherService(_storageService, _performanceProfileService, _gameScriptService, _steamScannerService, _gogScannerService, _eaScannerService, _epicScannerService, _ubisoftScannerService, _xboxScannerService, _battleNetScannerService, _rockstarScannerService, _amazonScannerService);
        // A game left frozen by Suspend when TrayTrigger last stopped without exiting has nothing
        // else that will ever resume it. Same screenshot-run exception as the profile recovery.
        if (!isScreenshot)
        {
            _launcherService.ResumeLeftSuspended();
        }
        _hotkeyManager = new HotkeyManager();
        _startupManager = new StartupManager();
        _startupManager.ReconcilePath();
        _trayPromotionService = new TrayPromotionService();
        TrayPromotionService.CleanStaleRegistrations();

        // Initialize ViewModel & MainWindow
        Log("Initializing ViewModel...");
        // Counts real sessions only, for the status bar's hotkey hint; saved with the
        // rest of the settings on exit.
        if (!isScreenshot) startupSettings.SessionsStarted++;
        // One-time changes this release makes to an existing settings file. Not for a capture run,
        // which must not write settings.json.
        if (!isScreenshot && startupSettings.ApplyOneTimeUpgrades())
            _storageService.SaveSettings(startupSettings);

        // The dialogs that can be resized open at the size they were last left at.
        TrayTrigger.Services.WindowSizeMemory.Configure(() => _mainViewModel?.Settings ?? startupSettings, s => { if (!_skipSettingsSaveOnExit) _storageService.SaveSettings(s); });
        _mainViewModel = new MainViewModel(
            _storageService,
            startupSettings,
            _shortcutService,
            _iconExtractorService,
            _steamScannerService,
            _gogScannerService,
            _eaScannerService,
            _epicScannerService,
            _ubisoftScannerService,
            _xboxScannerService,
            _battleNetScannerService,
            _launcherService,
            _hotkeyManager,
            _startupManager,
            _trayPromotionService,
            rockstarScannerService: _rockstarScannerService,
            amazonScannerService: _amazonScannerService,
            holdPosters: startMinimized && !isScreenshot);
        _mainViewModel.SystemVM.WindowInView = LibraryInView;
        // About > This Install shows what a profile couldn't put back yet.
        _mainViewModel.PutBackWaiting = () => _performanceProfileService.CheckPutBacks().Items;

        // The Run key is the truth for "Start with Windows" - the installer writes it when the
        // user ticks the task, Task Manager's Startup tab can disable it, and a fresh install
        // therefore starts with a settings.json that says false while Windows is in fact set to
        // launch us. Reconciling only when the Settings page opened left that stored value stale
        // until the user happened to go there.
        _mainViewModel.SettingsVM.ReconcileStartWithWindows();

        // The examples and README land in the scripts folder once the feature is on, and a stale
        // one is replaced with this build's copy, so a correction to an example reaches a folder
        // that already exists. The user's own scripts are not bundled
        // names and are never touched. After the library and tools load, so an example this build
        // no longer ships is kept while anything still runs it. Off the UI thread: file I/O.
        if (startupSettings.EnableGameScripts)
        {
            var scriptLibrary = new ScriptLibraryService(_storageService.BaseDirectory);
            // A capture run's library is not the user's, so it must not decide what is unused.
            var scriptsInUse = isScreenshot ? null : ScriptPathsInUse(_mainViewModel, startupSettings);
            _ = Task.Run(() => scriptLibrary.EnsureInstalled(scriptsInUse));
        }

        // Settings > Controls "Use a game controller in the Library": reads nothing while it is off. Not in a
        // capture or test run, where a controller on the desk would move what is being checked.
        if (!isScreenshot)
        {
            _gamepadNavigator = new GamepadNavigator(_mainViewModel);
            StartControllerBatteryWatch();
        }

        // Constructing MainWindow initializes WPF's D3D render stack (GPU driver DLLs load
        // immediately) even if it's never shown, so skip it when starting minimized to the tray -
        // ShowMainWindow() constructs it lazily on first use. Screenshot mode still needs it up
        // front since the dev args processed below operate on _mainWindow directly.
        if (!startMinimized || isScreenshot)
        {
            Log("Initializing MainWindow...");
            // A capture or test run must not stop on the Welcome / migration / metadata prompts,
            // nor let those prompts write settings.json (see _skipSettingsSaveOnExit).
            _mainWindow = new MainWindow(_mainViewModel) { SuppressOneTimePrompts = isScreenshot };
            MainWindow = _mainWindow;
        }

#if DEBUG
        ProcessDevArguments(e);
        if (_isShuttingDown) return;
#endif
        if (TryHandleReleaseScreenshot(e.Args)) return;

        // Global Hotkey Trigger
        _hotkeyManager.ManageHotkeyTriggered += OnManageHotkeyTriggered;
        _hotkeyManager.TrayMenuHotkeyTriggered += OnTrayMenuHotkeyTriggered;
        _hotkeyManager.SuspendHotkeyTriggered += OnSuspendHotkeyTriggered;
        _hotkeyManager.LastPlayedHotkeyTriggered += OnLastPlayedHotkeyTriggered;

        // Auto-refresh tray menu when games change
        _mainViewModel.LibraryUpdated += UpdateTrayContextMenu;
        // The "Now Playing" tray section follows the launcher's session registry directly.
        _launcherService.SessionStarted += _ => { UpdateTrayContextMenu(); UpdateTrayToolTip(); };
        // Without this the tray stays on the text SessionStarted painted - "Starting <game> via
        // Steam" - for as long as the game runs, because nothing else re-reads GameStarted.
        _launcherService.SessionGameStarted += _ => { UpdateTrayContextMenu(); UpdateTrayToolTip(); };
        _launcherService.SessionEnded += _ => { UpdateTrayContextMenu(); UpdateTrayToolTip(); };
        WireWhilePlaying();
        _launcherService.SessionSuspendChanged += _ => { UpdateTrayContextMenu(); UpdateTrayToolTip(); };
        _launcherService.SessionClosedChanged += _ => { UpdateTrayContextMenu(); UpdateTrayToolTip(); };

        WireLaunchPopupAndCompanionTools();

        // "Keep game launchers minimized when launching a game" (Settings > Launching > Launching Games).
        _launcherService.KeepLaunchersMinimized = () => _mainViewModel?.Settings.KeepLaunchersMinimized == true;
        // The pre-launch DLSS reapply can mark a game conflicted, and the in-session observer
        // records what loaded; both must survive a restart. Marshalled to the UI thread because
        // the observer runs on a timer and saving walks the library collection.
        _launcherService.PersistLibrary = () =>
            Dispatcher.Invoke(() => _mainViewModel?.Library.SaveGamesOnly());

        // Windows shutdown / sign-out: WPF raises SessionEnding instead of going through the tray
        // Exit path, so without this a running game's Performance Profile (power plan, MMCSS,
        // HDR) simply stayed applied until the next TrayTrigger start. Anything that would need
        // a UAC prompt is skipped here (nobody can answer it during shutdown) and finished by the
        // crash-recovery snapshot on the next start.
        SessionEnding += (s, args) =>
        {
            LoggingService.Info("App", $"Windows session ending ({args.ReasonSessionEnding}); restoring active Performance Profile state.");
            // Closing, as ExitApplication would say: no prompt opens and no timer starts more work during a sign-out.
            _isShuttingDown = true;
            _trayToolTipTimer?.Stop();
            _autoBackupTimer?.Stop();
            try
            {
                _launcherService?.ResumeAllOnShutdown();
                _performanceProfileService?.RestoreActiveSessionOnShutdown(skipElevated: true);
                DisplayModeService.Shared.ReleaseAll();
                CursorLockService.Shared.ReleaseAll();
                ScreenDimService.Shared.ReleaseAll();
                foreach (var audio in AudioOutputService.Both) audio.ReleaseAll();
                _gameScriptService?.RunPendingPostExitScriptsOnShutdown();
                _launcherService?.RecordPlaytimeOnShutdown();
                FinalizePendingRemovalOnShutdown();
                SaveSettingsOnShutdown("App.SessionEnding");
                // WPF answers the session-end query by calling Shutdown(), which closes this window
                // with Closing's Cancel ignored. Without this the close ran the title-bar-X path:
                // hide, mark the tray-hide notice as seen, save settings again and show a "still
                // running" balloon - during a log-off.
                _mainWindow?.MarkExplicitExit();
            }
            catch (Exception ex)
            {
                LoggingService.Warn("App", $"Restore during session end failed: {ex.Message}");
            }
        };
        _mainViewModel.RequestExitApplication += RequestExit;
        _mainViewModel.SettingsVM.RequestRestart += RestartApplication;
        _mainViewModel.RequestTrayNotification += (title, message) => ShowTrayNotification(title, message);

        // Setup Taskbar Tray Icon
        Log("Initializing Tray Icon...");
        InitializeTrayIcon();
        InitializeActivityNotifications();
        if (!isScreenshot) StartAutoBackupChecks();

        // Explorer only re-reads an icon's NotifyIconSettings entry when the icon is registered,
        // so a freshly written "always show" flag takes effect only after the icon is re-added.
        _trayPromotionService.PromotionApplied += ReAddTrayIcon;

        // Apply "Always show in tray" if configured. Windows creates the icon's settings entry a
        // moment after the icon first appears, so on a first run (or after an update moved the
        // exe) the first attempt lands before the entry exists: retry over the first seconds.
        if (_mainViewModel.Settings.AlwaysShowTrayIcon)
        {
            ApplyTrayPromotionWithRetry(attempt: 0);
        }

        // Show window if not started with --minimized
        if (!isScreenshot) NotePutBackWaitingAtStart(windowWillShow: !startMinimized);
        if (!startMinimized)
        {
            Log("Showing MainWindow...");
            ShowMainWindow();
            // "--fullscreen" or "--couch": straight into Fullscreen mode (a shortcut for a TV or a handheld).
            if (!isScreenshot && AsksForFullScreenLibrary(e.Args))
                _mainViewModel.IsFullScreenLibrary = true;
        }

        if (_restoreResult != null)
        {
            var result = _restoreResult;
            _restoreResult = null;
            Dispatcher.BeginInvoke(() => ShowRestoreResult(result), System.Windows.Threading.DispatcherPriority.ApplicationIdle);
        }

        // This copy was started by "--play": the library is loaded and the tray is up, so play the game once the UI is idle.
        if (startupPlayRequest != null)
        {
            Dispatcher.BeginInvoke(() => HandlePlayRequest(startupPlayRequest), System.Windows.Threading.DispatcherPriority.ApplicationIdle);
        }

        Log("OnStartup completed successfully.");
    }

    private void StartAutoBackupChecks()
    {
        var settingsVm = _mainViewModel.SettingsVM;
        // A moment after start, so the backup doesn't compete with the library loading; then once a day.
        _autoBackupTimer = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(45) };
        _autoBackupTimer.Tick += (_, _) =>
        {
            _autoBackupTimer!.Interval = TimeSpan.FromHours(24);
            settingsVm.RunAutoBackupIfDue();
        };
        _autoBackupTimer.Start();
        // A backup that waited for a game is taken when the last one exits.
        _launcherService.SessionEnded += _ => Dispatcher.BeginInvoke(() => settingsVm.RunAutoBackupIfDue(), System.Windows.Threading.DispatcherPriority.ApplicationIdle);
    }

    /// <summary>Every script path something could run: each game's, the defaults, and each tool's
    /// target. Read on the UI thread, which owns the library and tools collections.</summary>
    private static List<string> ScriptPathsInUse(MainViewModel vm, AppSettings settings)
    {
        var paths = new List<string>
        {
            settings.ScriptDefaults.PreLaunchScriptPath,
            settings.ScriptDefaults.PostExitScriptPath,
        };
        foreach (var card in vm.Library.Games)
        {
            paths.Add(card.Game.PreLaunchScriptPath);
            paths.Add(card.Game.PostExitScriptPath);
        }
        foreach (var tool in vm.Tools.ToolsSnapshot) paths.Add(tool.TargetPath);
        return paths;
    }

    /// <summary>The full-screen Library, from the tray, "--fullscreen" or "--couch": on, and the window in front.</summary>
    public void OpenFullScreenLibrary()
    {
        if (_mainViewModel == null) return;
        ShowMainWindow();
        _mainViewModel.IsFullScreenLibrary = true;
    }

    /// <summary>
    /// The pictures are read again before the full-screen Library comes back, so it never shows without them; a second
    /// at most, so a large library can't hold it up.
    /// </summary>
    private async void ReturnAfterPicturesAsync()
    {
        try
        {
            await Task.WhenAny(_whilePlaying.Restored, Task.Delay(TimeSpan.FromSeconds(1)));
            ReturnToFullScreenLibraryAfterGame();
        }
        catch (Exception ex)
        {
            LoggingService.Warn("App", $"Bringing the full-screen Library back after the game failed: {ex.Message}");
        }
    }

    /// <summary>
    /// A game has ended: in the full-screen Library, once no game is left running, TrayTrigger comes back to the front
    /// full screen (it hid in the tray when the game started), so the TV never shows the desktop.
    /// </summary>
    private void ReturnToFullScreenLibraryAfterGame()
    {
        if (!StillReturningToFullScreen()) return;
        ShowMainWindow();
        LoggingService.Info("App", "Game ended: the full-screen Library is brought to the front");
        // Putting the game's settings back closes its launcher and tools over the next few seconds, and the launch
        // notice shows and closes; each window that closes hands the front to another one (a console, Explorer),
        // with the taskbar over the Library. So for 15 seconds, whenever the Library itself isn't in front, it is brought
        // back, past Windows' focus lock. Not over Game Details or a prompt of TrayTrigger's own; the launch notice,
        // though one of its windows, doesn't count (it was taken as "TrayTrigger is in front" and the Library lost out).
        int looks = 0;
        var settle = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        settle.Tick += (_, _) =>
        {
            if (++looks > 15 || !StillReturningToFullScreen() || _mainWindow == null)
            {
                settle.Stop();
                return;
            }
            var handle = new System.Windows.Interop.WindowInteropHelper(_mainWindow).Handle;
            var front = ProcessLauncherService.ForegroundWindow();
            if (handle == IntPtr.Zero || front == handle) return;
            if (FrontWindow.Find() is { } own && own != _mainWindow && own is not Views.LaunchPopupWindow) return;
            string was = ProcessLauncherService.ProgramOf(front);
            ProcessLauncherService.ActivateWindow(handle);
            LoggingService.Verbose("App", $"The full-screen Library was brought back to the front after the game ({was} was in front; now {ProcessLauncherService.ProgramOf(ProcessLauncherService.ForegroundWindow())})");
        };
        settle.Start();
    }

    /// <summary>Still in the full-screen Library with no game running: coming back to the front is still wanted.</summary>
    private bool StillReturningToFullScreen() =>
        !_isShuttingDown && _mainViewModel?.IsFullScreenLibrary == true && !(_launcherService?.GetActiveSessions().Count > 0);

    public void OpenSection(NavSection section)
    {
        if (_mainViewModel != null)
        {
            _mainViewModel.CurrentSection = section;
        }
        ShowMainWindow();
    }

    public void ShowMainWindow()
    {
        if (_isShuttingDown) return;
        ShowPutBackPromptIfPending();

        try
        {
            // After a start in the tray: read while the window is built.
            _mainViewModel.Library.ShowPostersAsync().LogFailures("Library");
            if (_mainWindow == null)
            {
                _mainWindow = new MainWindow(_mainViewModel);
                MainWindow = _mainWindow;
            }

            if (_mainWindow.WindowState == WindowState.Minimized)
            {
                _mainWindow.WindowState = WindowState.Normal;
            }

            // The window is cloaked until a painted frame is on screen - on the first show by
            // PrepareForFirstShow, and when it comes back from the tray (it hides rather than
            // closes) by ShowCloaked, so neither shows a white box. The activation dance waits
            // until then so it doesn't compete with the paint.
            var window = _mainWindow;
            WindowThemeService.ShowCloaked(window, () =>
            {
                if (_isShuttingDown || !window.IsVisible) return;
                window.Activate();
                window.Topmost = true;
                window.Topmost = false;
                window.Focus();
                // Opened from the tray menu mid-game, TrayTrigger can be the active program already, and then no Activated comes.
                _whilePlaying?.Look();
                // Coming back to a window left on Activity & History: what's on it has now been seen.
                if (_mainViewModel?.IsActivityView == true) _mainViewModel.ActivityVM.MarkViewed();
                // And to one left on Tools: a tool uninstalled while TrayTrigger sat in the tray is marked now.
                if (_mainViewModel?.IsToolsView == true) _mainViewModel.Tools.RecheckMissingInBackground().LogFailures("Tools");
            });
        }
        catch (Exception ex)
        {
            LoggingService.Error("App", $"Exception in ShowMainWindow: {ex.Message}", ex);
            try
            {
                // Close the failed window first: until it closes it is still subscribed to the view
                // model's dialog requests, and every request would open a dialog from both windows.
                if (_mainWindow is { } failed)
                {
                    try { failed.MarkExplicitExit(); failed.Close(); }
                    catch (Exception closeEx) { LoggingService.Verbose("App", $"Closing the failed MainWindow threw: {closeEx.Message}"); }
                }
                _mainWindow = new MainWindow(_mainViewModel);
                MainWindow = _mainWindow;
                _mainWindow.Show();
                _mainWindow.Activate();
            }
            catch (Exception ex2)
            {
                LoggingService.Error("App", $"Fatal exception recreating MainWindow: {ex2.Message}", ex2);
            }
        }
    }

    /// <summary>
    /// The first Stutter Check: a few seconds in, once the window is idle, and not while a game is
    /// running. Nothing awaits it, so a failure is logged here or it would vanish.
    /// </summary>
    private async System.Threading.Tasks.Task RunStutterCheckAfterStartupAsync()
    {
        try
        {
            await System.Threading.Tasks.Task.Delay(TimeSpan.FromSeconds(8));
            if (_isShuttingDown || _mainViewModel == null) return;
            // Let whatever the window is drawing finish first.
            await Dispatcher.InvokeAsync(() => { }, System.Windows.Threading.DispatcherPriority.ApplicationIdle);
            if (_isShuttingDown) return;
            bool gameRunning = _launcherService.GetActiveSessions().Count > 0;
            await _mainViewModel.SystemVM.RunStutterCheckIfDueAsync(gameRunning, atStartup: true);
        }
        catch (Exception ex)
        {
            LoggingService.Warn("StutterCheck", $"The startup check didn't run: {ex.Message}");
        }
    }

    /// <summary>
    /// The global "manage" hotkey (default Ctrl+Alt+G) is meant as a jump-to-library shortcut,
    /// not just a raise/hide toggle - so unlike the tray icon's left-click (plain ToggleMainWindow),
    /// it also switches to the Library section.
    /// </summary>
    private void OnManageHotkeyTriggered()
    {
        _mainViewModel.CurrentSection = NavSection.Library;
        ToggleMainWindow();
    }

    /// <summary>
    /// Close Game from the tray's Now Playing submenu. Off the UI thread, since it waits for the
    /// game to quit; the window may be hidden, so a game that didn't close says so in a notification.
    /// </summary>
    private void CloseGameFromTray(string gameId, string gameName)
    {
        Task.Run(() =>
        {
            var result = _launcherService.CloseGameNow(gameId);
            if (result is ProcessLauncherService.CloseGameResult.StillRunning or ProcessLauncherService.CloseGameResult.CouldNotAsk)
            {
                Dispatcher.BeginInvoke(() => ShowTrayNotification("TrayTrigger", LibraryViewModel.DescribeCloseGame(result, gameName)));
            }
        });
    }

    public void ToggleMainWindow()
    {
        if (_mainWindow == null)
        {
            ShowMainWindow();
            return;
        }

        if (FrontWindow.Find() == _mainWindow)
        {
            _mainWindow.Hide();
        }
        else
        {
            ShowMainWindow();
        }
    }

    public void ExitApplication()
    {
        if (_isShuttingDown) return;
        _isShuttingDown = true;

        try
        {
            // First: a game left frozen would stay frozen, with no tray icon left to resume it.
            _launcherService?.ResumeAllOnShutdown();
            _performanceProfileService?.RestoreActiveSessionOnShutdown();
            DisplayModeService.Shared.ReleaseAll();
            CursorLockService.Shared.ReleaseAll();
            ScreenDimService.Shared.ReleaseAll();
            foreach (var audio in AudioOutputService.Both) audio.ReleaseAll();
            _gameScriptService?.RunPendingPostExitScriptsOnShutdown();
            _launcherService?.RecordPlaytimeOnShutdown();
            FinalizePendingRemovalOnShutdown();

            // The view and the window placement go back before they are saved (the full-screen Library changes both).
            try
            {
                if (_mainViewModel?.IsFullScreenLibrary == true) _mainViewModel.IsFullScreenLibrary = false;
            }
            catch (Exception ex)
            {
                LoggingService.Swallowed("App", ex, "leaving the full-screen Library on exit");
            }
            SaveSettingsOnShutdown("App.ExitApplication");

            _trayToolTipTimer?.Stop();
            _trayToolTipTimer = null;
            _hotkeyManager?.Dispose();
            _playChannel?.Dispose();
            _launchPopup?.Dispose();
            _trayIcon?.Dispose();

            if (_mainWindow != null)
            {
                _mainWindow.MarkExplicitExit();
                _mainWindow.Close();
            }

            try
            {
                _singleInstanceMutex?.ReleaseMutex();
            }
            catch (Exception ex)
            {
                LoggingService.Verbose("App", $"ReleaseMutex on shutdown failed (usually benign): {ex.Message}");
            }

            _singleInstanceMutex?.Dispose();
            _showWindowEvent?.Dispose();
            _fullScreenEvent?.Dispose();
        }
        catch (Exception ex)
        {
            LoggingService.Error("App", $"Error during shutdown: {ex.Message}", ex);
        }
        finally
        {
            Shutdown(_exitCode);
            Environment.Exit(_exitCode);
        }
    }

    /// <summary>
    /// Headless: no window, no tray icon, no single-instance check. Reads the library, puts every
    /// DLSS Override back, saves, and exits. Never throws - an uninstall must not stall on it.
    /// </summary>
    private void RestoreDlssOverridesAndExit()
    {
        try
        {
            var storage = new StorageService();
            var games = storage.LoadGames();
            var result = new DlssOverrideService().RestoreAll(games);
            if (result.Games > 0) storage.SaveGames(games);
            LoggingService.Info("App", $"--restore-dlss: {result.Games} game(s) had the DLSS Override on, {result.Failed} could not be put back.");
        }
        catch (Exception ex)
        {
            LoggingService.Warn("App", $"--restore-dlss failed: {ex.Message}");
        }
        Shutdown(0);
    }

    /// <summary>
    /// A game removed in the last 6 seconds is still inside its undo window, which lives only in
    /// memory - finish its cleanup (cached art, Steam/RAWG details) before the process goes away.
    /// Isolated so a failure here can't skip the settings save or profile restore around it.
    /// </summary>
    private void FinalizePendingRemovalOnShutdown()
    {
        try
        {
            _mainViewModel?.FinalizePendingRemoval();
        }
        catch (Exception ex)
        {
            LoggingService.Warn("App", $"Failed to finish a pending game or tool removal during shutdown: {ex.Message}");
        }
    }

    /// <summary>
    /// The one settings write of a shutdown. Every exit path ends here - the tray Exit, a Windows
    /// log-off, WPF's Exit and the ProcessExit fallback - and the first to run wins: the ones after
    /// it would only encrypt and replace settings.json again with the same object. The release
    /// screenshot never writes (<see cref="_skipSettingsSaveOnExit"/>): its window was resized for
    /// the capture and its settings may be shared with a running instance.
    /// </summary>
    private void SaveSettingsOnShutdown(string source)
    {
        if (_skipSettingsSaveOnExit || _settingsSavedOnExit || _mainViewModel == null || _storageService == null)
        {
            LoggingService.Verbose("App", $"{source}: settings already saved (or not to be saved); skipping.");
            return;
        }

        _storageService.SaveSettings(_mainViewModel.Settings, source: source);
        _settingsSavedOnExit = true;
        LoggingService.Info("App", $"Settings saved during shutdown ({source}).");
    }

    protected override void OnExit(ExitEventArgs e)
    {
        LoggingService.Info("App", $"OnExit called. ExitCode={e.ApplicationExitCode}");
        FinalizePendingRemovalOnShutdown();
        try
        {
            SaveSettingsOnShutdown("App.OnExit");
        }
        catch (Exception ex)
        {
            LoggingService.Warn("App", $"Failed to save settings during OnExit: {ex.Message}");
        }
        _hotkeyManager?.Dispose();
        _launchPopup?.Dispose();
        _trayIcon?.Dispose();
        base.OnExit(e);
    }
}
