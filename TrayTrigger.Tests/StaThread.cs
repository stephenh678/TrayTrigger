using System.Runtime.ExceptionServices;
using System.Windows.Threading;

namespace TrayTrigger.Tests;

/// <summary>
/// Runs a test body on a fresh STA thread, for WPF objects that need one (windows, controls, a view model's
/// dispatcher), and rethrows anything it throws.
///
/// The thread shuts its Dispatcher down before it ends. Without that, WPF's hidden MediaContextNotificationWindow
/// outlived the thread, and when the test host closed Windows showed "MediaContextNotificationWindow: testhost.exe -
/// Fail Fast Exception" and the run could end "Test Run Aborted". Each test file used to carry its own copy of this
/// helper, none of which shut down.
/// </summary>
internal static class StaThread
{
    internal static void Run(Action body)
    {
        Exception? error = null;
        var thread = new Thread(() =>
        {
            try { body(); }
            catch (Exception ex) { error = ex; }
            finally
            {
                // Only a thread that made a Dispatcher has one; FromThread doesn't create one for a body that didn't.
                Dispatcher.FromThread(Thread.CurrentThread)?.InvokeShutdown();
            }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();
        if (error != null) ExceptionDispatchInfo.Capture(error).Throw();
    }
}
