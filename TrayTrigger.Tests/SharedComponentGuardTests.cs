using System.Text.RegularExpressions;
using Xunit;
using static TrayTrigger.Tests.SourceTree;

namespace TrayTrigger.Tests;

/// <summary>
/// Pieces that appear on several pages are one style each in App.xaml, not a copy per page: the floating toast
/// (FloatingToast), progress bars (MeterBar, LoadingBar, LoadingBarCompact) and a Details List's column header
/// (ListHeaderBar). docs/ui-card-standard.md lists them.
/// </summary>
public class SharedComponentGuardTests
{
    private static IEnumerable<string> Views() => Sources("*.xaml").Where(f => f != "App.xaml");

    [Fact]
    public void Toasts_UseFloatingToast()
    {
        // The launch popup is a window of its own over the game, laid out around its close button: not a page's toast.
        var offenders = Offenders(Views().Where(f => f != "Views/LaunchPopupWindow.xaml"),
            new Regex(@"BorderBrush=""\{DynamicResource BrushAccent\}"" BorderThickness=""1\.5"""));
        Assert.True(offenders.Count == 0, "Use Style=\"{StaticResource FloatingToast}\". Found:\n" + string.Join('\n', offenders));
    }

    [Fact]
    public void ProgressBars_HaveASharedStyle()
    {
        var offenders = Offenders(Views(), new Regex(@"<ProgressBar(?=[ >/])(?!.*\bStyle=)"))
            // A bar whose style is a nested Style BasedOn a shared one says so on its next lines.
            .Where(line => !NextLinesHaveBasedOnStyle(line))
            .ToList();
        Assert.True(offenders.Count == 0, "Give the bar Style=\"{StaticResource MeterBar}\", LoadingBar or LoadingBarCompact. Found:\n" + string.Join('\n', offenders));
    }

    [Fact]
    public void DetailsListHeaders_UseListHeaderBar()
    {
        var offenders = Offenders(Views(), new Regex(@"BorderThickness=""0,0,0,1"" Padding=""1[01],8"""));
        Assert.True(offenders.Count == 0, "Use Style=\"{StaticResource ListHeaderBar}\". Found:\n" + string.Join('\n', offenders));
    }

    private static bool NextLinesHaveBasedOnStyle(string offender)
    {
        // offender is "path:line  text"
        int colon = offender.IndexOf(':');
        int space = offender.IndexOf("  ", colon, StringComparison.Ordinal);
        string path = offender[..colon];
        int line = int.Parse(offender[(colon + 1)..space]);
        var lines = Read(path).Split('\n');
        return lines.Skip(line).Take(4).Any(l => l.Contains("<ProgressBar.Style>")) &&
               lines.Skip(line).Take(6).Any(l => Regex.IsMatch(l, @"BasedOn=""\{StaticResource (MeterBar|LoadingBar|LoadingBarCompact)\}"""));
    }
}
