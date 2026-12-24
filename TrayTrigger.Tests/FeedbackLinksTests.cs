using System.Text.RegularExpressions;
using TrayTrigger.Services;
using static TrayTrigger.Tests.SourceTree;

namespace TrayTrigger.Tests;

/// <summary>About's Get in touch card: the bug report link carries the two versions and nothing else, and its fields exist in the form.</summary>
public class FeedbackLinksTests
{
    [Fact]
    public void BugReport_FillsTheVersionAndWindows_AndNothingElse()
    {
        string url = FeedbackLinks.BugReport("2.1.1-beta.1", "Windows 11 Pro 25H2 (build 26200)");

        Assert.StartsWith("https://github.com/stephenh678/TrayTrigger/issues/new?template=bug_report.yml&", url);
        var query = new Uri(url).Query.TrimStart('?').Split('&').Select(p => p.Split('=')[0]).ToList();
        Assert.Equal(["template", "version", "windows-version"], query);
        Assert.Contains("version=2.1.1-beta.1", url);
        Assert.Contains("Windows%2011%20Pro%2025H2%20%28build%2026200%29", url);
    }

    [Fact]
    public void BugReport_NamesNoUserOrFolder()
    {
        string url = FeedbackLinks.BugReport();
        // The part after the ?: the repository's owner name in the address is not the user.
        string decoded = Uri.UnescapeDataString(url[url.IndexOf('?')..]);

        Assert.DoesNotContain(Environment.UserName, decoded, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(Environment.MachineName, decoded, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("\\", decoded);
        Assert.True(url.Length < 400, "The link stays short: GitHub refuses a very long one.");
    }

    [Fact]
    public void TheFormHasTheFieldsTheLinkFills()
    {
        string form = Read(".github/ISSUE_TEMPLATE/bug_report.yml");
        Assert.Matches(new Regex(@"^\s*id:\s*version\s*$", RegexOptions.Multiline), form);
        Assert.Matches(new Regex(@"^\s*id:\s*windows-version\s*$", RegexOptions.Multiline), form);
    }

    [Fact]
    public void TheCardsOtherLinks_PointAtFormsNotAtOneThread()
    {
        string about = Read("Views/AboutView.xaml");
        Assert.Contains("issues/new?template=feature_request.yml", about);
        Assert.True(System.IO.File.Exists(System.IO.Path.Combine(Root, ".github/ISSUE_TEMPLATE/feature_request.yml")));
        Assert.Contains("TrayTrigger/discussions/new?category=q-a", about);
    }
}
