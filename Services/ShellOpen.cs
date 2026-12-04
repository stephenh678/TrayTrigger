using System;
using System.Diagnostics;

namespace TrayTrigger.Services;

/// <summary>
/// Hands a link, a file, a folder or a Windows page (ms-settings:, windowsdefender:, steam:) to the shell, the one
/// way the app does it: the process handle is disposed, and a failure is logged naming what was being opened, told
/// to the user (<see cref="ShowFailure"/>), then reported as false instead of thrown. Launching a game or a tool is
/// not this: ProcessLauncherService and ToolLauncherService need the process they start.
/// </summary>
internal static class ShellOpen
{
    /// <summary>
    /// Tells the user that something they asked to open didn't open, given <c>what</c> ("the data folder"). App sets it
    /// to a "Couldn't Open It" message box; unset (tests), a failure is only logged.
    /// </summary>
    internal static Action<string>? ShowFailure { get; set; }

    /// <summary>
    /// Opens <paramref name="target"/> with whatever Windows has for it, or with its <paramref name="verb"/> (such as
    /// "edit"), passing <paramref name="arguments"/> when given. <paramref name="what"/> is said to the user as
    /// "Couldn't open {what}.", so it is in their words ("the data folder", "the Steam store page"); the log line adds
    /// the target. A failure is an error the user is told about, except with <paramref name="quiet"/>: a first try that
    /// has a fallback after it is expected to fail on some PCs, so it is only a verbose log line and the caller goes on.
    /// </summary>
    public static bool Open(string target, string category, string what, string? verb = null, string? arguments = null, bool quiet = false) =>
        Start(new ProcessStartInfo(target, arguments ?? string.Empty) { UseShellExecute = true, Verb = verb ?? string.Empty }, category, what, quiet);

    /// <summary>Opens Explorer on the folder holding <paramref name="filePath"/>, with the file selected.</summary>
    public static bool Reveal(string filePath, string category, string what) =>
        Start(new ProcessStartInfo(SystemExecutables.Explorer, $"/select,\"{filePath}\"") { UseShellExecute = true }, category, what, quiet: false);

    /// <summary>
    /// Opens Explorer on <paramref name="folder"/>, or on a shell: location such as shell:AppsFolder. A folder path is
    /// quoted, so spaces and commas in it stay one path; a shell: location goes as it is, the way Explorer documents it.
    /// </summary>
    public static bool OpenFolder(string folder, string category, string what) =>
        Start(new ProcessStartInfo(SystemExecutables.Explorer, ExplorerTarget(folder)) { UseShellExecute = true }, category, what, quiet: false);

    internal static string ExplorerTarget(string folder) =>
        folder.StartsWith("shell:", StringComparison.OrdinalIgnoreCase) ? folder : $"\"{folder}\"";

    private static bool Start(ProcessStartInfo info, string category, string what, bool quiet)
    {
        try
        {
            using var _ = Process.Start(info);
            return true;
        }
        catch (Exception ex)
        {
            string target = string.IsNullOrEmpty(info.Arguments) ? info.FileName : $"{info.FileName} {info.Arguments}";
            string message = $"Couldn't open {what} ({target}): {ex.Message}";
            if (quiet)
            {
                LoggingService.Verbose(category, message);
            }
            else
            {
                LoggingService.Error(category, message);
                ShowFailure?.Invoke(what);
            }
            return false;
        }
    }
}
