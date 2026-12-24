using System.Windows.Threading;

namespace TrayTrigger.Tests;

/// <summary>The shared UI thread runs one test's body at a time, even while that body lets the dispatcher run.</summary>
public class WpfTestHostTests
{
    /// <summary>
    /// A body that waits for an animation runs the dispatcher, which would also start any other test's body waiting there: the Light
    /// theme test then read Dark's color, from the resources another test had put on the shared Application.
    /// </summary>
    [Fact]
    public async Task ABodyThatRunsTheDispatcher_IsNotInterruptedByAnotherTestsBody()
    {
        bool otherRan = false, ranInBetween = false, asyncRan = false;
        Task? other = null, otherAsync = null;
        WpfTestHost.Run(() =>
        {
            other = Task.Run(() => WpfTestHost.Run(() => otherRan = true));
            otherAsync = Task.Run(() => WpfTestHost.RunAsync(() => { asyncRan = true; return Task.CompletedTask; }));
            var frame = new DispatcherFrame();
            var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(300) };
            timer.Tick += (_, _) => { timer.Stop(); frame.Continue = false; };
            timer.Start();
            Dispatcher.PushFrame(frame);
            ranInBetween = otherRan || asyncRan;
        });
        await other!;
        await otherAsync!;

        Assert.False(ranInBetween);
        Assert.True(otherRan && asyncRan);
    }

    [Fact]
    public void ABodyCanRunAnotherInsideIt()
    {
        bool ran = false;
        WpfTestHost.Run(() => WpfTestHost.Run(() => ran = true));
        Assert.True(ran);
    }
}
