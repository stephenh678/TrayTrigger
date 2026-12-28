using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;

namespace TrayTrigger.Services;

/// <summary>
/// Cheap, exception-free process identity lookups for the launcher's "is the game running?" and
/// "which process under this install folder is the game?" questions.
///
/// <see cref="Process.MainModule"/> opens the target with PROCESS_QUERY_INFORMATION | PROCESS_VM_READ,
/// which is denied for every elevated, protected, or anti-cheat-guarded process - i.e. for many
/// games and for dozens of system processes on any machine - and throws for each one. The old
/// fallback was a separate WMI query per failing process on every 2-second poll, which is dozens
/// of WMI round-trips per tick exactly while a game is compiling shaders. QueryFullProcessImageName
/// with PROCESS_QUERY_LIMITED_INFORMATION is allowed from a normal-integrity caller against an
/// elevated target and costs microseconds.
/// </summary>
public static partial class ProcessPathResolver
{
    private const uint PROCESS_QUERY_LIMITED_INFORMATION = 0x1000;

    [LibraryImport("kernel32.dll", SetLastError = true)]
    private static partial IntPtr OpenProcess(uint dwDesiredAccess, [MarshalAs(UnmanagedType.Bool)] bool bInheritHandle, uint dwProcessId);


    [LibraryImport("kernel32.dll", EntryPoint = "QueryFullProcessImageNameW", SetLastError = true, StringMarshalling = StringMarshalling.Utf16)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool QueryFullProcessImageName(IntPtr hProcess, uint dwFlags, [Out] char[] lpExeName, ref uint lpdwSize);

    /// <summary>Full image path of a process, or null if it has exited or is a protected
    /// (PPL/system) process that even limited-information queries cannot open.</summary>
    public static string? GetProcessPath(int pid)
    {
        IntPtr handle = IntPtr.Zero;
        try
        {
            handle = OpenProcess(PROCESS_QUERY_LIMITED_INFORMATION, false, (uint)pid);
            if (handle == IntPtr.Zero) return null;

            var buffer = new char[1024];
            uint size = (uint)buffer.Length;
            if (!QueryFullProcessImageName(handle, 0, buffer, ref size) || size == 0) return null;
            return new string(buffer, 0, (int)size);
        }
        catch
        {
            // Runs for every process on each two-second poll, and a protected process refusing is the normal case.
            return null;
        }
        finally
        {
            if (handle != IntPtr.Zero) NativeMethods.CloseHandle(handle);
        }
    }

    /// <summary>
    /// Executables that live inside a game's install folder but are never the game: crash
    /// reporters, anti-cheat bootstrappers/services, redistributable installers, and launcher-side
    /// helpers. Matching one of these as "the game" either makes a launch think the game is already
    /// running (a lingering crash handler) or ties the session's exit to the wrong process.
    /// Compared case-insensitively against the file name without extension.
    /// </summary>
    private static readonly HashSet<string> KnownHelperProcessNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "UnityCrashHandler64", "UnityCrashHandler32", "CrashReportClient", "CrashSender", "CrashSender1403",
        "crashpad_handler", "CrashHandler", "CrashReporter", "BsSndRpt64", "BsSndRpt",
        "EasyAntiCheat", "EasyAntiCheat_EOS", "EasyAntiCheat_Setup", "EasyAntiCheat_EOS_Setup",
        "BEService", "BEService_x64", "BEService_x86", "BattlEye",
        "vcredist_x64", "vcredist_x86", "VC_redist.x64", "VC_redist.x86", "vc_redist.x64", "vc_redist.x86",
        "dxsetup", "DXSETUP", "oalinst", "dotNetFx40_Full_x86_x64", "ndp48-x86-x64-allos-enu",
        "GalaxyCommunication", "GalaxyClientService", "EALaunchHelper", "EABackgroundService", "EAAntiCheat.GameServiceLauncher",
        "UbisoftGameLauncher", "UbisoftGameLauncher64", "upc", "uplay_bootstrapper", "SteamService", "steamerrorreporter", "steamerrorreporter64",
        "EOSOverlayRenderer-Win64-Shipping", "EOSOverlayRenderer-Win32-Shipping", "EpicOnlineServicesHost", "EpicWebHelper",
        "gameoverlayui", "GameBarPresenceWriter", "nvcontainer", "NVIDIA Share", "RzSynapse", "vconsole2", "vconsole",
        // Battle.net's error reporter and in-game web view, shipped inside every Blizzard install.
        "BlizzardError", "BlizzardBrowser",
        // Windows' own stub that every GDK (Game Pass) package registers as its entry point; it
        // spawns the real game exe and exits.
        "gamelaunchhelper",
        AntiCheatStarterName
    };

    /// <summary>
    /// Easy Anti-Cheat's starter, which many games are installed with as the program to run. It starts the game and,
    /// as games usually set it up, exits when the game's window appears: followed as the game, the session ended there
    /// and the profile was put back while the game was still loading (Gears of War: E-Day, 2026-12-28, crashed by it).
    /// </summary>
    private const string AntiCheatStarterName = "start_protected_game";

    /// <summary>Whether <paramref name="exePath"/> is an anti-cheat's starter: it starts the game, it is not the game.</summary>
    public static bool IsAntiCheatStarter(string? exePath) =>
        string.Equals(Path.GetFileNameWithoutExtension(exePath ?? string.Empty), AntiCheatStarterName, StringComparison.OrdinalIgnoreCase);

    public static bool IsKnownHelperProcess(string? exePath)
    {
        if (string.IsNullOrWhiteSpace(exePath)) return false;
        string name = Path.GetFileNameWithoutExtension(exePath);
        if (KnownHelperProcessNames.Contains(name)) return true;
        // Generic patterns: anything self-describing as a crash tool, an installer, or an uninstaller.
        return IsCrashTool(name)
            // Battle.net's Agent runs a game's update from a temporary "_bna_<number>_0.exe" inside
            // the install folder. Mistaken for the game, the session ended when the update did
            // (2026-11-12) and the game that started after it was never tracked.
            || name.StartsWith("_bna_", StringComparison.OrdinalIgnoreCase)
            || name.StartsWith("unins", StringComparison.OrdinalIgnoreCase)
            || name.EndsWith("setup", StringComparison.OrdinalIgnoreCase)
            || name.EndsWith("installer", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>What a crash tool does with the crash. "crash" on its own is not enough: Crashlands
    /// and every Crash Bandicoot exe contain it, and were being skipped as helpers.</summary>
    private static readonly string[] CrashToolWords = ["handler", "report", "sender", "pad", "dump", "upload", "helper", "monitor", "catcher"];

    private static bool IsCrashTool(string name)
    {
        if (!name.Contains("crash", StringComparison.OrdinalIgnoreCase)) return false;
        foreach (string word in CrashToolWords)
        {
            if (name.Contains(word, StringComparison.OrdinalIgnoreCase)) return true;
        }
        return false;
    }

    /// <summary>The file name of the executable a game is recorded with ("cod.exe"), or null when its
    /// launch target is not a program on disk (a store link, a shortcut, a script) or is a helper that starts the
    /// game: that one is never followed, so whatever it starts is taken as the game.</summary>
    public static string? RecordedExeName(string? executablePath)
    {
        if (string.IsNullOrWhiteSpace(executablePath) || executablePath.Contains("://", StringComparison.Ordinal)) return null;
        string name = Path.GetFileName(executablePath.Trim());
        return name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) && !IsKnownHelperProcess(name) ? name : null;
    }

    /// <summary>Whether the process image at <paramref name="processPath"/> is the game's recorded executable.</summary>
    public static bool IsRecordedExe(string? processPath, string? recordedExeName) =>
        !string.IsNullOrEmpty(recordedExeName)
        && string.Equals(Path.GetFileName(processPath ?? string.Empty), recordedExeName, StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// The process to take as the game out of <paramref name="candidates"/> (best first): the one that
    /// is the game's recorded executable when it is among them, else the best candidate. An updater, patcher or
    /// first-run tool that is not on the helper list can then never be chosen over the game itself.
    /// </summary>
    public static ProcessUnderDirectory PickGameProcess(IReadOnlyList<ProcessUnderDirectory> candidates, string? recordedExeName)
    {
        foreach (var candidate in candidates)
        {
            if (IsRecordedExe(candidate.Path, recordedExeName)) return candidate;
        }
        return candidates[0];
    }

    /// <summary>One running process whose image lives under a watched install folder.</summary>
    public readonly record struct ProcessUnderDirectory(int Pid, string Path, bool HasMainWindow, DateTime StartTime);

    /// <summary>
    /// Every non-helper process whose executable lives under <paramref name="normalizedDir"/>
    /// (already normalized with a trailing separator), best candidate first: a process that owns a
    /// visible main window wins over one that doesn't, and among equals the most recently started
    /// wins - a prelauncher that spawned the real game is older than the game it spawned.
    /// The returned entries are plain data; callers re-open a <see cref="Process"/> by PID.
    /// </summary>
    public static List<ProcessUnderDirectory> FindProcessesUnderDirectory(string normalizedDir, bool includeHelpers = false)
    {
        var results = new List<ProcessUnderDirectory>();

        // Everything found here may be closed or killed (Close Game, Force Close), so a folder
        // that holds Windows' own processes is never searched. A game pointed at System32 once
        // had Force Close kill csrss.exe and the like - a CRITICAL_PROCESS_DIED blue screen when
        // TrayTrigger ran as administrator.
        if (IsUnsafeProcessFolder(normalizedDir, out string why))
        {
            WarnUnsafeFolderOnce(normalizedDir, why);
            return results;
        }

        Process[] all;
        try { all = Process.GetProcesses(); }
        catch (Exception ex) { LoggingService.Swallowed("ProcessPathResolver", ex, "listing running processes"); return results; }

        int ownPid = Environment.ProcessId;
        int ownSession;
        try { using var self = Process.GetCurrentProcess(); ownSession = self.SessionId; }
        catch (Exception ex) { LoggingService.Swallowed("ProcessPathResolver", ex, "reading this session's id"); ownSession = -1; }

        foreach (var proc in all)
        {
            try
            {
                // Only the signed-in user's own processes: never TrayTrigger, never another
                // session's (session 0 is Windows' services), never one Windows marks critical.
                if (proc.Id == ownPid || proc.Id <= 4) continue;
                if (ownSession < 0 || proc.SessionId != ownSession) continue;
                string? path = GetProcessPath(proc.Id);
                if (path == null || !path.StartsWith(normalizedDir, StringComparison.OrdinalIgnoreCase)) continue;
                if (!includeHelpers && IsKnownHelperProcess(path)) continue;
                if (IsCriticalProcess(proc.Id)) continue;

                // Per process, per poll: either may have exited since it was listed.
                bool hasWindow = SafeProcess.MainWindow(proc) != IntPtr.Zero;
                DateTime start = SafeProcess.StartTime(proc);
                results.Add(new ProcessUnderDirectory(proc.Id, path, hasWindow, start));
            }
            catch
            {
                // Process vanished between enumeration and inspection - not a candidate.
            }
            finally
            {
                proc.Dispose();
            }
        }

        return results
            .OrderByDescending(r => r.HasMainWindow)
            .ThenByDescending(r => r.StartTime)
            .ToList();
    }

    [LibraryImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool IsProcessCritical(IntPtr hProcess, [MarshalAs(UnmanagedType.Bool)] out bool critical);

    /// <summary>True when Windows marks the process critical (killing it stops the machine), or when
    /// it can't be asked - a process that can't be opened is not one to act on either.</summary>
    private static bool IsCriticalProcess(int pid)
    {
        IntPtr handle = IntPtr.Zero;
        try
        {
            handle = OpenProcess(PROCESS_QUERY_LIMITED_INFORMATION, false, (uint)pid);
            if (handle == IntPtr.Zero) return true;
            return !IsProcessCritical(handle, out bool critical) || critical;
        }
        catch
        {
            // Per process, per poll: one that cannot be asked is treated as critical.
            return true;
        }
        finally
        {
            if (handle != IntPtr.Zero) NativeMethods.CloseHandle(handle);
        }
    }

    /// <summary>
    /// A folder whose processes TrayTrigger must never look for, close or kill as a game's: the
    /// Windows folder and anything under it, a drive root, and the top of Program Files,
    /// ProgramData, Users, a user's profile, its AppData folders, and the Desktop, Documents,
    /// Downloads and Public folders. The match below is by prefix, so a game sitting directly in
    /// Downloads would otherwise make Force Close end everything run from anywhere in Downloads.
    /// <paramref name="reason"/> says which, for the log.
    /// </summary>
    public static bool IsUnsafeProcessFolder(string? dir, out string reason)
    {
        reason = string.Empty;
        if (string.IsNullOrWhiteSpace(dir))
        {
            reason = "no folder";
            return true;
        }

        string normalized;
        try { normalized = NormalizeDirectory(Path.GetFullPath(dir)); }
        catch
        {
            // The reason goes back to the caller, which logs it.
            reason = "not a valid folder";
            return true;
        }

        string? root = Path.GetPathRoot(normalized);
        if (root == null || string.Equals(NormalizeDirectory(root), normalized, StringComparison.OrdinalIgnoreCase))
        {
            reason = "a drive root";
            return true;
        }

        if (WindowsFolder.Length > 0 && normalized.StartsWith(WindowsFolder, StringComparison.OrdinalIgnoreCase))
        {
            reason = "the Windows folder";
            return true;
        }

        if (UnsafeExactFolders.Value.Contains(normalized))
        {
            reason = "a system or profile folder";
            return true;
        }
        return false;
    }

    /// <summary>The folders refused as a game's own (not their subfolders), normalized. They don't
    /// change while TrayTrigger runs, and the check sits on the launcher's two-second polls.</summary>
    private static readonly Lazy<HashSet<string>> UnsafeExactFolders = new(() =>
    {
        string profile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        string publicDocuments = Environment.GetFolderPath(Environment.SpecialFolder.CommonDocuments);
        var folders = new[]
        {
            Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
            Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86),
            Environment.GetFolderPath(Environment.SpecialFolder.CommonProgramFiles),
            Environment.GetFolderPath(Environment.SpecialFolder.CommonProgramFilesX86),
            Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData),
            profile,
            string.IsNullOrEmpty(profile) ? string.Empty : Path.GetDirectoryName(profile.TrimEnd('\\')) ?? string.Empty,
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory),
            Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),
            string.IsNullOrEmpty(profile) ? string.Empty : Path.Combine(profile, "Downloads"),
            Environment.GetFolderPath(Environment.SpecialFolder.CommonDesktopDirectory),
            publicDocuments,
            string.IsNullOrEmpty(publicDocuments) ? string.Empty : Path.GetDirectoryName(publicDocuments.TrimEnd('\\')) ?? string.Empty,
        };
        return new HashSet<string>(
            folders.Where(f => !string.IsNullOrEmpty(f)).Select(NormalizeDirectory),
            StringComparer.OrdinalIgnoreCase);
    });

    private static readonly string WindowsFolder = Environment.GetFolderPath(Environment.SpecialFolder.Windows) is { Length: > 0 } windows
        ? NormalizeDirectory(windows)
        : string.Empty;

    private static readonly HashSet<string> _warnedUnsafeFolders = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Logs a refused folder once per run, not on every two-second poll.</summary>
    private static void WarnUnsafeFolderOnce(string dir, string why)
    {
        lock (_warnedUnsafeFolders)
        {
            if (!_warnedUnsafeFolders.Add(dir)) return;
        }
        LoggingService.Warn("ProcessPathResolver", $"Not looking for a game's processes in '{dir}': it is {why}, where Windows' own processes run.");
    }

    /// <summary>Best candidate under the directory as a live <see cref="Process"/>, or null.</summary>
    public static Process? FindBestProcessUnderDirectory(string normalizedDir)
    {
        foreach (var candidate in FindProcessesUnderDirectory(normalizedDir))
        {
            // One running as administrator, or guarded by an anti-cheat, counts as running. One that exited in the
            // meantime is passed over.
            if (ProcessLauncherService.OpenIfRunning(candidate.Pid) is { } proc) return proc;
        }
        return null;
    }

    /// <summary>
    /// Every running copy of the program at <paramref name="path"/>, matched by its real image path
    /// rather than its name - one running as administrator included, since its path can be read
    /// (see the class summary). The caller disposes what it gets back.
    /// </summary>
    public static List<Process> FindRunningCopies(string path)
    {
        Process[] candidates;
        try
        {
            candidates = Process.GetProcessesByName(Path.GetFileNameWithoutExtension(path));
        }
        catch (Exception ex)
        {
            LoggingService.Swallowed("ProcessPathResolver", ex, $"looking for running copies of '{path}'");
            return new List<Process>();
        }

        var matching = new List<Process>();
        foreach (var candidate in candidates)
        {
            if (IsSamePath(GetProcessPath(candidate.Id), path)) matching.Add(candidate);
            else candidate.Dispose();
        }
        return matching;
    }

    /// <summary>Every top-level window the process owns, shown or not.</summary>
    public static List<IntPtr> TopLevelWindows(int pid)
    {
        var windows = new List<IntPtr>();
        IntPtr window = IntPtr.Zero;
        while ((window = FindWindowEx(IntPtr.Zero, window, null, null)) != IntPtr.Zero)
        {
            NativeMethods.GetWindowThreadProcessId(window, out uint owner);
            if (owner == pid) windows.Add(window);
        }
        return windows;
    }

    /// <summary>
    /// The process has a top-level window that is shown - minimized counts. A game being played always
    /// has one; a service, crash reporter or tray helper running in the background doesn't.
    /// </summary>
    public static bool HasVisibleWindow(int pid) => TopLevelWindows(pid).Any(NativeMethods.IsWindowVisible);

    [LibraryImport("user32.dll", EntryPoint = "FindWindowExW", StringMarshalling = StringMarshalling.Utf16)]
    private static partial IntPtr FindWindowEx(IntPtr parent, IntPtr childAfter, string? className, string? windowName);



    private const int ProcessCommandLineInformation = 60;

    [LibraryImport("ntdll.dll")]
    private static partial int NtQueryInformationProcess(IntPtr processHandle, int informationClass, IntPtr information, int informationLength, out int returnLength);

    /// <summary>
    /// The command line a process was started with, or null when it can't be read. Asked for with
    /// PROCESS_QUERY_LIMITED_INFORMATION (ProcessCommandLineInformation, Windows 8.1 and later), so a
    /// program running as administrator can be read too.
    /// </summary>
    public static string? GetCommandLine(int pid)
    {
        IntPtr handle = OpenProcess(PROCESS_QUERY_LIMITED_INFORMATION, false, (uint)pid);
        if (handle == IntPtr.Zero) return null;
        IntPtr buffer = IntPtr.Zero;
        try
        {
            // The first call only says how big the answer is.
            NtQueryInformationProcess(handle, ProcessCommandLineInformation, IntPtr.Zero, 0, out int needed);
            if (needed <= 0) return null;
            buffer = Marshal.AllocHGlobal(needed);
            if (NtQueryInformationProcess(handle, ProcessCommandLineInformation, buffer, needed, out _) != 0) return null;

            // A UNICODE_STRING: a length in bytes, then (after padding) a pointer into the same buffer.
            int bytes = (ushort)Marshal.ReadInt16(buffer);
            IntPtr text = Marshal.ReadIntPtr(buffer, IntPtr.Size);
            return text == IntPtr.Zero ? null : Marshal.PtrToStringUni(text, bytes / 2);
        }
        catch (Exception ex)
        {
            LoggingService.Swallowed("ProcessPathResolver", ex, $"reading the command line of PID {pid}");
            return null;
        }
        finally
        {
            if (buffer != IntPtr.Zero) Marshal.FreeHGlobal(buffer);
            NativeMethods.CloseHandle(handle);
        }
    }

    /// <summary>What follows the program in a command line, whether the program is quoted or not.</summary>
    public static string ArgumentsOf(string commandLine)
    {
        string s = commandLine.TrimStart();
        int end;
        if (s.StartsWith('"'))
        {
            int close = s.IndexOf('"', 1);
            end = close < 0 ? s.Length : close + 1;
        }
        else
        {
            end = s.IndexOfAny([' ', '\t']);
            if (end < 0) end = s.Length;
        }
        return s[end..].Trim();
    }

    /// <summary>Two argument strings are the same when they differ only in case and in how much space separates the words.</summary>
    public static bool SameArguments(string? a, string? b) =>
        string.Equals(CollapseSpaces(a), CollapseSpaces(b), StringComparison.OrdinalIgnoreCase);

    private static string CollapseSpaces(string? s) =>
        string.Join(' ', (s ?? string.Empty).Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));

    /// <summary>Normalizes a folder for prefix matching: trailing separator, no trailing slashes before it.</summary>
    public static string NormalizeDirectory(string dir) => dir.TrimEnd('\\', '/') + Path.DirectorySeparatorChar;

    /// <summary>True if <paramref name="path"/> and <paramref name="expectedPath"/> name the same file.</summary>
    public static bool IsSamePath(string? path, string expectedPath)
    {
        if (string.IsNullOrEmpty(path)) return false;
        try
        {
            return string.Equals(Path.GetFullPath(path), Path.GetFullPath(expectedPath), StringComparison.OrdinalIgnoreCase);
        }
        catch
        {
            // An invalid path is compared as written.
            return string.Equals(path, expectedPath, StringComparison.OrdinalIgnoreCase);
        }
    }
}
