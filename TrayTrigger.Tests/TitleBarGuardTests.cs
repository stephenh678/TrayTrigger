using System.IO;
using System.Text.RegularExpressions;
using Xunit;
using static TrayTrigger.Tests.SourceTree;

namespace TrayTrigger.Tests;

/// <summary>
/// Every window with a Windows title bar draws it in the theme's colours, never the white system one. That takes one
/// call in its constructor, <c>WindowThemeService.PrepareForFirstShow(this)</c>, which also keeps it hidden until it has
/// painted. A chromeless window (WindowStyle="None") has no title bar and is left out.
/// </summary>
public class TitleBarGuardTests
{
    private static readonly Regex WindowClass = new(@"partial class (\w+)\s*:\s*Window\b");

    [Fact]
    public void EveryWindowWithATitleBar_TakesTheThemesColours()
    {
        var offenders = new List<string>();
        foreach (var code in Sources("*.xaml.cs"))
        {
            var match = WindowClass.Match(Read(code));
            if (!match.Success) continue;
            var xaml = code[..^3];
            if (File.Exists(Path.Combine(Root, xaml)) && Read(xaml).Contains("WindowStyle=\"None\"")) continue;
            if (!Read(code).Contains("WindowThemeService.PrepareForFirstShow(this)")) offenders.Add($"{code}  ({match.Groups[1].Value})");
        }
        Assert.True(offenders.Count == 0,
            "Call WindowThemeService.PrepareForFirstShow(this) after InitializeComponent(), or the title bar shows white:\n" + string.Join('\n', offenders));
    }

    [Fact]
    public void TheGuardSeesEveryWindow()
    {
        var windows = Sources("*.xaml.cs").Count(f => WindowClass.IsMatch(Read(f)));
        Assert.True(windows >= 20, $"Only {windows} windows found; the guard's pattern no longer matches how windows are declared.");
    }
}
