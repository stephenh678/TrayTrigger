using System.Windows;
using System.Windows.Threading;

namespace TrayTrigger.Tests;

/// <summary>
/// A single STA thread with a running Dispatcher and a live <see cref="Application"/>, shared by
/// the whole test assembly.
///
/// View-model code that marshals to the UI thread goes through Application.Current.Dispatcher and
/// quietly does nothing when there is no Application - correct in the app, where no Application
/// means it is shutting down, but it silently turns a test of such a method into a test of
/// nothing. Running the body here gives that code a real dispatcher to find, and a CheckAccess()
/// that says yes, so the work happens inline on this thread.
///
/// One Application per process is the limit, so this is created once and every caller shares it.
/// </summary>
internal static class WpfTestHost
{
    private static readonly object Gate = new();
    private static Dispatcher? _dispatcher;

    /// <summary>
    /// One test's body at a time. The dispatcher alone doesn't promise that: a body that lets it run (waiting for an animation, or
    /// for idle) would start the next test's body in the middle of its own, on an Application it has changed for itself.
    /// </summary>
    private static readonly SemaphoreSlim Turn = new(1, 1);

    private static Dispatcher Dispatcher
    {
        get
        {
            lock (Gate)
            {
                if (_dispatcher != null) return _dispatcher;

                var ready = new ManualResetEventSlim();
                var thread = new Thread(() =>
                {
                    // Constructing it is the point - it sets Application.Current for the process.
                    _ = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
                    _dispatcher = Dispatcher.CurrentDispatcher;
                    ready.Set();
                    Dispatcher.Run();
                })
                {
                    IsBackground = true,
                    Name = "WpfTestHost",
                };
                thread.SetApartmentState(ApartmentState.STA);
                thread.Start();
                ready.Wait(TimeSpan.FromSeconds(10));

                // Shut it down when the test host closes, rather than leave WPF's windows on a thread that is simply
                // stopped: that is what made Windows show the testhost.exe Fail Fast Exception (see StaThread).
                var started = _dispatcher;
                if (started != null)
                {
                    AppDomain.CurrentDomain.ProcessExit += (_, _) =>
                    {
                        try
                        {
                            if (!started.HasShutdownStarted) started.Invoke(() => Application.Current?.Shutdown(), TimeSpan.FromSeconds(2));
                            started.InvokeShutdown();
                            thread.Join(TimeSpan.FromSeconds(2));
                        }
                        catch (Exception) { /* the process is ending either way */ }
                    };
                }

                return _dispatcher ?? throw new InvalidOperationException("WpfTestHost dispatcher never started.");
            }
        }
    }

    /// <summary>Runs the body on the shared UI thread, rethrowing anything it throws.</summary>
    internal static void Run(Action body)
    {
        var dispatcher = Dispatcher;
        // Called from a body, which has the turn already.
        if (dispatcher.CheckAccess()) { body(); return; }
        Turn.Wait();
        try { dispatcher.Invoke(body); }
        finally { Turn.Release(); }
    }

    /// <summary>
    /// The same for a body that awaits. Started on the UI thread and awaited from the test thread,
    /// so work that resumes on the dispatcher (ConfigureAwait(true), which is how the view models
    /// get back to the UI thread) has a running dispatcher to resume onto instead of deadlocking
    /// against a blocked one.
    /// </summary>
    internal static async Task RunAsync(Func<Task> body)
    {
        var dispatcher = Dispatcher;
        if (dispatcher.CheckAccess()) { await body(); return; }
        // Not back on the test's own thread to give up the turn: every one of those may be waiting for it.
        await Turn.WaitAsync().ConfigureAwait(false);
        try { await dispatcher.InvokeAsync(body).Task.Unwrap().ConfigureAwait(false); }
        finally { Turn.Release(); }
    }
}
