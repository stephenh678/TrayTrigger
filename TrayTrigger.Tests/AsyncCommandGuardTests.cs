using System.Text.RegularExpressions;
using Xunit;
using static TrayTrigger.Tests.SourceTree;

namespace TrayTrigger.Tests;

/// <summary>
/// A command that runs async work is an AsyncRelayCommand, which awaits it, logs what it throws and requeries the
/// button afterwards. A RelayCommand that discards the task (<c>() =&gt; _ = DoAsync()</c>) loses any exception
/// unseen, and an <c>async</c> lambda in a RelayCommand is an async void that takes the app down.
/// </summary>
public class AsyncCommandGuardTests
{
    [Fact]
    public void AsyncWork_RunsThroughAsyncRelayCommand()
    {
        var files = Sources("*.cs").Where(f => f.StartsWith("ViewModels/") || f.StartsWith("Views/"));
        var offenders = Offenders(files, new Regex(@"new RelayCommand(<[^>]+>)?\(\s*(\(\)|\w+)\s*=>\s*(_\s*=\s*\w[\w.]*Async\(|async\b)|new RelayCommand(<[^>]+>)?\(\s*async\b"));

        Assert.True(offenders.Count == 0,
            "Use new AsyncRelayCommand(DoAsync, canExecute) (ViewModels/RelayCommand.cs). Found:\n" + string.Join('\n', offenders));
    }
}
