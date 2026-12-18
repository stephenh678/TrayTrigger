using System.Diagnostics;
using System.Threading;
using System.Threading.Tasks;

namespace TrayTrigger.Services;

/// <summary>
/// Runs a console tool and collects its output within a time limit. Both streams are read as the
/// tool writes, so a full pipe can't stall it, and the wait is what the limit measures: a tool that
/// hangs is killed at the limit instead of holding the caller.
/// </summary>
internal static class BoundedProcess
{
    internal readonly record struct Result(bool Completed, int ExitCode, string Output, string Error);

    public static Result? Run(ProcessStartInfo psi, int timeoutMs)
    {
        psi.RedirectStandardOutput = true;
        psi.RedirectStandardError = true;
        using var proc = Process.Start(psi);
        if (proc == null) return null;

        // Each stream gets a thread of its own: the pipe reads block, and on a busy thread pool (a full test run,
        // a startup scan) queued pool reads could miss the drain limit below and come back empty.
        var output = Task.Factory.StartNew(() => proc.StandardOutput.ReadToEnd(), CancellationToken.None, TaskCreationOptions.LongRunning, TaskScheduler.Default);
        var error = Task.Factory.StartNew(() => proc.StandardError.ReadToEnd(), CancellationToken.None, TaskCreationOptions.LongRunning, TaskScheduler.Default);
        if (!proc.WaitForExit(timeoutMs))
        {
            try { proc.Kill(entireProcessTree: true); } catch (Exception) { /* already gone */ }
            // The reads end when the streams close (the process gone, or disposed on return): their errors are expected, not news.
            Observe(output);
            Observe(error);
            return new Result(false, -1, string.Empty, string.Empty);
        }

        // The streams normally close with the process, but a grandchild it started can hold them open
        // (powershell leaving something running), so the read is bounded too rather than waiting for EOF.
        try { Task.WaitAll([output, error], DrainTimeoutMs); }
        catch (AggregateException ex) { LoggingService.Swallowed("BoundedProcess", ex, "reading a finished program's output"); }
        Observe(output);
        Observe(error);
        return new Result(true, proc.ExitCode,
            output.IsCompletedSuccessfully ? output.Result : string.Empty,
            error.IsCompletedSuccessfully ? error.Result : string.Empty);
    }

    /// <summary>Marks a read's failure as seen, so a stream closed under it doesn't surface later as an unobserved task error.</summary>
    private static void Observe(Task task) =>
        task.ContinueWith(t => _ = t.Exception, CancellationToken.None, TaskContinuationOptions.OnlyOnFaulted | TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default);

    /// <summary>How long to wait for the output after the process has exited.</summary>
    internal const int DrainTimeoutMs = 2000;
}
