using System;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Tasks;

namespace TrayTrigger.Services;

/// <summary>
/// Work started and not awaited (a load when a page opens, an import after a dialog, a refresh from a menu) logs its
/// failure instead of dropping it: <c>LoadDetailsAsync().LogFailures("GameDetails")</c>, never <c>_ = LoadDetailsAsync()</c>.
/// A discarded task's exception is otherwise never seen, and debug.log can't say what went wrong. A cancelled task is not
/// a failure. DiscardedTaskGuardTests holds it for view models.
/// </summary>
public static class TaskLogging
{
    public static void LogFailures(this Task task, string category, [CallerArgumentExpression(nameof(task))] string what = "")
    {
        if (task.IsCompletedSuccessfully) return;
        task.ContinueWith(
            t =>
            {
                var ex = t.Exception!;
                LoggingService.Error(category, $"{what} failed", ex.InnerExceptions.Count == 1 ? ex.InnerException : ex);
            },
            CancellationToken.None,
            TaskContinuationOptions.OnlyOnFaulted | TaskContinuationOptions.ExecuteSynchronously,
            TaskScheduler.Default);
    }
}
