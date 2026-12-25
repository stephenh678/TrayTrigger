using System.Runtime.InteropServices;

namespace TrayTrigger.Services;

/// <summary>
/// TrayTrigger stepping out of a game's way, from the moment the game is running until the last one ends, with nothing
/// to switch on: while none of the Library can be seen, its posters and Showcase banners are let go of, so their memory
/// is the game's; while none of TrayTrigger's windows is in front, it runs in Windows' efficiency mode (EcoQoS: the
/// efficient cores and low clocks, its priority left as it is). A player tabbing out of the game to TrayTrigger has it
/// as usual, with its pictures, and both go again each time it goes behind the game. UI thread throughout.
/// </summary>
public sealed class WhilePlaying
{
    /// <summary>
    /// How often <see cref="Look"/> is called while a game runs, and how long after TrayTrigger goes behind the first
    /// time is, so a glance at Start, or Alt+Tab and back, lets go of nothing.
    /// </summary>
    internal static readonly TimeSpan LookInterval = TimeSpan.FromSeconds(2);

    private readonly Func<(int Pictures, long Bytes)> _release;
    private readonly Func<Task> _restore;
    private readonly Func<bool, bool> _efficiency;
    private readonly Func<bool> _inFront;
    private readonly Func<bool> _inView;
    private readonly HashSet<object> _playing = new();
    private bool _released;
    private bool _efficient;

    /// <param name="release">Lets go of the pictures: how many, and their size.</param>
    /// <param name="restore">Reads them again.</param>
    /// <param name="efficiency">Efficiency mode on or off for TrayTrigger itself; false when Windows refused it.</param>
    /// <param name="inFront">Whether one of TrayTrigger's windows is in front.</param>
    /// <param name="inView">Whether any of the Library can be seen, in front or not.</param>
    public WhilePlaying(Func<(int Pictures, long Bytes)> release, Func<Task> restore, Func<bool, bool> efficiency, Func<bool> inFront, Func<bool> inView)
    {
        _release = release;
        _restore = restore;
        _efficiency = efficiency;
        _inFront = inFront;
        _inView = inView;
    }

    public bool IsPlaying => _playing.Count > 0;

    /// <summary>The pictures are let go of for the game playing now (not yet read back).</summary>
    public bool PicturesAway => _released;

    /// <summary>The pictures coming back after the last game; done at once when there was nothing to bring back.</summary>
    public Task Restored { get; private set; } = Task.CompletedTask;

    /// <summary>A game is running (its session's own key).</summary>
    public void GameStarted(object session)
    {
        if (!_playing.Add(session) || _playing.Count > 1) return;
        // With TrayTrigger in front, nothing yet: it steps aside when it goes behind the game.
        if (_inFront())
        {
            LoggingService.Info("WhilePlaying", "A game is running with TrayTrigger in front: it stays as it is until it goes behind.");
            return;
        }
        string pictures = _inView() ? "; its pictures stay while the Library is in view" : Release();
        LoggingService.Info("WhilePlaying", $"A game is running: {EfficiencyNote(SetEfficient(true))}{pictures}.");
    }

    /// <summary>A session ended, the game reached or not. The last one puts everything back.</summary>
    public void SessionEnded(object session)
    {
        if (!_playing.Remove(session) || _playing.Count > 0) return;
        SetEfficient(false);
        Restore();
        LoggingService.Info("WhilePlaying", "The last game ended: TrayTrigger runs as usual, with its pictures.");
    }

    /// <summary>One of TrayTrigger's windows, or its tray menu, came to the front.</summary>
    public void CameToFront()
    {
        if (IsPlaying) SetEfficient(false);
    }

    /// <summary>Nothing of TrayTrigger's is in front any more.</summary>
    public void WentBehind()
    {
        if (IsPlaying) SetEfficient(true);
    }

    /// <summary>
    /// The pictures while a game runs: let go of once none of the Library can be seen, and read back once some of it can.
    /// Called every <see cref="LookInterval"/>, because Windows says when TrayTrigger loses the focus, not when the game
    /// then covers it; and at once when TrayTrigger comes to the front, so its pictures don't wait for the next time.
    /// </summary>
    public void Look()
    {
        if (!IsPlaying) return;
        bool inView = _inView();
        if (inView && _released)
        {
            LoggingService.Verbose("WhilePlaying", "The Library is in view again: its pictures come back.");
            Restore();
        }
        else if (!inView && !_released)
        {
            LoggingService.Info("WhilePlaying", $"The Library is out of sight while a game runs{Release()}.");
        }
    }

    private string Release()
    {
        _released = true;
        var (count, bytes) = _release();
        return count == 0 ? "" : $"; let go of {count} {(count == 1 ? "picture" : "pictures")}, {bytes / (1024.0 * 1024):0} MB";
    }

    private void Restore()
    {
        if (!_released) return;
        _released = false;
        Restored = _restore();
    }

    /// <summary>Null when it was already so; else whether Windows took it.</summary>
    private bool? SetEfficient(bool on)
    {
        if (_efficient == on) return null;
        _efficient = on;
        return _efficiency(on);
    }

    private static string EfficiencyNote(bool? took) =>
        took == false ? "Windows refused efficiency mode for TrayTrigger" : "TrayTrigger runs in efficiency mode";

    // --- Efficiency mode for TrayTrigger's own process ---

    [StructLayout(LayoutKind.Sequential)]
    private struct PowerThrottlingState
    {
        public uint Version, ControlMask, StateMask;
    }

    private const int ProcessPowerThrottling = 4;
    private const uint ExecutionSpeed = 0x1;
    private const uint IgnoreTimerResolution = 0x4;

    [DllImport("kernel32.dll", SetLastError = true)] [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetProcessInformation(IntPtr process, int informationClass, ref PowerThrottlingState information, uint size);

    [DllImport("kernel32.dll")] private static extern IntPtr GetCurrentProcess();

    /// <summary>
    /// On: EcoQoS for TrayTrigger, and its timer requests still honoured (Windows 11 otherwise ignores them from a process
    /// whose windows are all hidden, and TrayTrigger holds the 0.5 ms timer resolution for the game). Off: back to Windows'
    /// own choice. Windows 10 refuses the timer bit, so efficiency is asked for alone there.
    /// </summary>
    public static bool SetEfficiencyMode(bool on)
    {
        var tries = on
            ? new[] { (ExecutionSpeed | IgnoreTimerResolution, ExecutionSpeed), (ExecutionSpeed, ExecutionSpeed) }
            : new[] { (0u, 0u) };
        foreach (var (control, state) in tries)
        {
            var info = new PowerThrottlingState { Version = 1, ControlMask = control, StateMask = state };
            if (SetProcessInformation(GetCurrentProcess(), ProcessPowerThrottling, ref info, (uint)Marshal.SizeOf<PowerThrottlingState>()))
            {
                LoggingService.Verbose("WhilePlaying", $"Efficiency mode {(on ? "on" : "off")}.");
                return true;
            }
            LoggingService.Verbose("WhilePlaying", $"Efficiency mode {(on ? "on" : "off")}: SetProcessInformation(0x{control:X}, 0x{state:X}) failed (error {Marshal.GetLastWin32Error()}).");
        }
        return false;
    }

    // --- TrayTrigger's own memory in RAM ---

    [DllImport("kernel32.dll", SetLastError = true)] [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetProcessWorkingSetSize(IntPtr process, nint minimum, nint maximum);

    /// <summary>
    /// Takes TrayTrigger's memory out of RAM, for Windows to give to the game. Nothing is lost: what TrayTrigger goes on
    /// using comes straight back, and the rest when it is next needed. Once per time it steps aside, never repeatedly.
    /// </summary>
    public static bool HandBackUnusedMemory()
    {
        // -1 and -1: empty it now, with no limit set on what it may use after.
        bool done = SetProcessWorkingSetSize(GetCurrentProcess(), -1, -1);
        LoggingService.Verbose("WhilePlaying", done
            ? "Handed the memory TrayTrigger isn't using back to Windows."
            : $"Handing unused memory back: SetProcessWorkingSetSize failed (error {Marshal.GetLastWin32Error()}).");
        return done;
    }
}
