using System.Text.RegularExpressions;
using Xunit;
using static TrayTrigger.Tests.SourceTree;

namespace TrayTrigger.Tests;

/// <summary>
/// Work a view model starts and doesn't await logs its failure with <c>.LogFailures("Category")</c> (Services/TaskLogging.cs)
/// instead of being discarded with <c>_ = SomethingAsync()</c>, whose exception nobody would ever see. CONTRIBUTING.md, Logging.
/// </summary>
public class DiscardedTaskGuardTests
{
    [Fact]
    public void ViewModels_DoNotDiscardTasks()
    {
        var offenders = Offenders(Sources("*.cs").Where(f => f.StartsWith("ViewModels/")), new Regex(@"\b_ = [A-Za-z_][\w.?]*\("));
        Assert.True(offenders.Count == 0, "Use .LogFailures(\"Category\") instead of discarding the task. Found:\n" + string.Join('\n', offenders));
    }

    /// <summary>
    /// An <c>async void</c> method is the same fire-and-forget written another way, and the guard above can't see one that
    /// doesn't catch. Make it a Task and call it with .LogFailures. RelayCommand.Execute is the one ICommand demands.
    /// </summary>
    [Fact]
    public void ViewModels_HaveNoAsyncVoid()
    {
        var offenders = Offenders(Sources("*.cs").Where(f => f.StartsWith("ViewModels/") && f != "ViewModels/RelayCommand.cs"), new Regex(@"\basync void\b"));
        Assert.True(offenders.Count == 0, "Return a Task and call it with .LogFailures(\"Category\"). Found:\n" + string.Join('\n', offenders));
    }
}
