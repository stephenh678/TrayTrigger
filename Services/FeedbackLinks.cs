using System;

namespace TrayTrigger.Services;

/// <summary>
/// The GitHub pages About's Get in touch card opens. The bug report is the one with something filled in: the
/// TrayTrigger version and the Windows version, in the two fields of the Bug Report form that ask for them
/// (<c>version</c> and <c>windows-version</c> in .github/ISSUE_TEMPLATE/bug_report.yml). Nothing else goes in the link: no
/// user name, folder, hardware, setting or log. It opens in the browser, where it can be read and changed before it is sent.
/// </summary>
internal static class FeedbackLinks
{
    private static string Repo => $"https://github.com/{UpdateService.Repository}";

    internal static string BugReport(string version, string windows) =>
        $"{Repo}/issues/new?template=bug_report.yml&version={Uri.EscapeDataString(version)}&windows-version={Uri.EscapeDataString(windows)}";

    internal static string BugReport() => BugReport(UpdateService.CurrentVersionDisplay.TrimStart('v'), DiagnosticReportService.WindowsSummary());
}
