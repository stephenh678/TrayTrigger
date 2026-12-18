using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using TrayTrigger.Models;
using TrayTrigger.Services;

namespace TrayTrigger.Views;

public partial class UpdateDialog : Window
{
    private readonly GitHubReleaseInfo _release;
    private CancellationTokenSource? _downloadCts;

    public UpdateDialog(GitHubReleaseInfo release)
    {
        InitializeComponent();
        WindowThemeService.PrepareForFirstShow(this);

        _release = release;

        CurrentVersionText.Text = UpdateService.CurrentVersionDisplay;
        NewVersionText.Text = release.TagName;
        if (release.Prerelease)
        {
            LatestBadge.Visibility = Visibility.Collapsed;
            PrereleaseBadge.Visibility = Visibility.Visible;
        }
        HeadingText.Text = $"TrayTrigger {release.TagName.TrimStart('v', 'V')} is ready";

        string body = release.Body;
        if (string.IsNullOrWhiteSpace(body))
        {
            ReleaseNotesText.Text = "No detailed release notes provided for this version. Visit GitHub for commit details.";
            ShowFullNotes();
            FullNotesLink.Visibility = Visibility.Collapsed;
        }
        else
        {
            ReleaseNotesText.Text = StripMarkdown(body.Trim());
            var titles = ReleaseNoteTitles(body);
            if (titles.Count == 0)
            {
                // Notes written without bold titles: show them in full, as before.
                ShowFullNotes();
                FullNotesLink.Visibility = Visibility.Collapsed;
            }
            else
            {
                WhatsNewText.Text = string.Join("\n", titles.Take(ShownTitles).Select(t => "•  " + t));
                int more = titles.Count - ShownTitles;
                if (more > 0)
                {
                    MoreCountText.Text = $"...and {more} more";
                    MoreCountText.Visibility = Visibility.Visible;
                }
            }
        }

        var installer = release.InstallerAsset;
        var zip = release.ZipAsset;

        if (installer != null)
        {
            string sizeStr = !string.IsNullOrEmpty(installer.FormattedSize) ? $" ({installer.FormattedSize})" : string.Empty;
            InstallBtn.Content = $"Download & Install{sizeStr}";
        }
        else if (zip != null)
        {
            string sizeStr = !string.IsNullOrEmpty(zip.FormattedSize) ? $" ({zip.FormattedSize})" : string.Empty;
            InstallBtn.Content = $"Download ZIP{sizeStr}";
        }
        else
        {
            InstallBtn.Content = "Open Release on GitHub";
        }

        Loaded += (s, e) =>
        {
            WindowThemeService.CenterOverOwner(this);
            Activate();
            InstallBtn.Focus();
        };

        Closed += (s, e) =>
        {
            _downloadCts?.Cancel();
            _downloadCts?.Dispose();
            _downloadCts = null;
        };
    }

    /// <summary>How many of the release's headline titles the dialog lists before "...and N more".</summary>
    internal const int ShownTitles = 6;

    /// <summary>
    /// The headline of each release-note bullet ("- **Media tab in Game Details** - ..." gives "Media tab in Game Details"),
    /// in order, from the Highlights the release workflow copies out of CHANGELOG. The collapsible "All changes" commit list
    /// after them is left out.
    /// </summary>
    internal static List<string> ReleaseNoteTitles(string body)
    {
        var titles = new List<string>();
        foreach (var raw in body.Replace("\r\n", "\n").Split('\n'))
        {
            if (raw.Contains("<details", StringComparison.OrdinalIgnoreCase)) break;
            var m = System.Text.RegularExpressions.Regex.Match(raw, @"^\s*[-*]\s+\*\*(.+?)\*\*");
            if (m.Success) titles.Add(m.Groups[1].Value.Trim());
        }
        return titles;
    }

    /// <summary>Full release notes: all the text in the box, in place of the list of titles.</summary>
    private void ShowFullNotes()
    {
        WhatsNewText.Visibility = Visibility.Collapsed;
        MoreCountText.Visibility = Visibility.Collapsed;
        FullNotesScroller.Visibility = Visibility.Visible;
    }

    private void OnFullNotesClick(object sender, RoutedEventArgs e)
    {
        ShowFullNotes();
        FullNotesLink.Visibility = Visibility.Collapsed;
        FullNotesScroller.Focus();
    }

    /// <summary>
    /// GitHub release bodies are Markdown but the notes box is plain text, so drop the markers
    /// that would otherwise show literally ("### Highlights:", "**bold**", "- item"), and the
    /// collapsible "All changes" wrapper the release workflow adds (&lt;details&gt;/&lt;summary&gt;).
    /// </summary>
    internal static string StripMarkdown(string body)
    {
        var lines = body.Replace("\r\n", "\n").Split('\n');
        for (int i = 0; i < lines.Length; i++)
        {
            string l = System.Text.RegularExpressions.Regex.Replace(lines[i], @"</?(details|summary)\b[^>]*>", "").TrimEnd();
            l = System.Text.RegularExpressions.Regex.Replace(l, @"^\s*#{1,6}\s*", "");
            l = System.Text.RegularExpressions.Regex.Replace(l, @"^\s*[-*]\s+", "• ");
            lines[i] = l.Replace("**", "").Replace("`", "");
        }
        return string.Join("\n", lines);
    }

    private void OnViewOnGitHubClick(object sender, RoutedEventArgs e)
    {
        // Through the https-only helper: the URL comes from the GitHub API response, not from code.
        string url = IsHttps(_release.HtmlUrl) ? _release.HtmlUrl! : "https://github.com";
        HelpCommands.OpenUrl.Execute(url);
    }

    private static bool IsHttps(string? url) =>
        !string.IsNullOrWhiteSpace(url) && url.StartsWith("https://", StringComparison.OrdinalIgnoreCase);

    public bool WasRemindLaterClicked { get; private set; }

    private void OnRemindLaterClick(object sender, RoutedEventArgs e)
    {
        WasRemindLaterClicked = true;
        Close();
    }

    /// <summary>The line above the download bar; a failure is in the problem colour, as on the pages' status lines.</summary>
    private void ShowProgress(string text, bool problem = false)
    {
        ProgressStatusText.Text = text;
        if (problem) ProgressStatusText.SetResourceReference(TextBlock.ForegroundProperty, "BrushDanger");
        else ProgressStatusText.ClearValue(TextBlock.ForegroundProperty);
    }

    private async void OnInstallClick(object sender, RoutedEventArgs e)
    {
        var installer = _release.InstallerAsset;
        if (installer == null)
        {
            var zip = _release.ZipAsset;
            if (zip != null && IsHttps(zip.BrowserDownloadUrl))
            {
                HelpCommands.OpenUrl.Execute(zip.BrowserDownloadUrl);
            }
            else
            {
                OnViewOnGitHubClick(sender, e);
            }
            Close();
            return;
        }

        InstallBtn.IsEnabled = false;
        RemindLaterBtn.IsEnabled = false;
        ProgressContainer.Visibility = Visibility.Visible;
        ShowProgress($"Downloading {installer.Name}...");
        DownloadProgressBar.Value = 0;
        ProgressPercentText.Text = "0%";

        _downloadCts?.Dispose();
        _downloadCts = new CancellationTokenSource();
        var token = _downloadCts.Token;

        var progress = new Progress<double>(pct =>
        {
            int percentInt = (int)(pct * 100);
            DownloadProgressBar.Value = percentInt;
            ProgressPercentText.Text = $"{percentInt}%";
        });

        try
        {
            string downloadedPath = await UpdateService.Instance.DownloadAssetAsync(
                installer,
                _release.ChecksumsAsset,
                progress,
                token,
                _release.ChecksumsSignatureAsset,
                _release.TagName);

            ShowProgress("Launching installer...");
            ProgressPercentText.Text = "100%";
            DownloadProgressBar.Value = 100;

            // Closing the dialog in this moment cancels: the installer doesn't start behind a dialog that is gone.
            await Task.Delay(400, token);

            UpdateService.LaunchInstallerAndExit(downloadedPath);
        }
        catch (OperationCanceledException)
        {
            // The user cancelled the download.
            ShowProgress("Download cancelled.");
            InstallBtn.IsEnabled = true;
            RemindLaterBtn.IsEnabled = true;
        }
        catch (UpdateVerificationException ex)
        {
            // Not a flaky connection: the file on GitHub doesn't match what the release
            // published, so don't offer a retry - point at the release page instead.
            LoggingService.Error("UpdateDialog", "Update installer failed verification", ex);
            ShowProgress("Couldn't verify the download, so it was discarded. Use \"View on GitHub\" to download it yourself.", problem: true);
            InstallBtn.Visibility = Visibility.Collapsed;
            RemindLaterBtn.IsEnabled = true;
        }
        catch (Exception ex)
        {
            LoggingService.Error("UpdateDialog", "Failed to download update installer", ex);
            ShowProgress("Couldn't download the update. Check your internet connection and try again.", problem: true);
            InstallBtn.Content = "Retry Download";
            InstallBtn.IsEnabled = true;
            RemindLaterBtn.IsEnabled = true;
        }
    }

    /// <returns>True if the user clicked "Remind Later" (as opposed to installing or otherwise
    /// dismissing the dialog), so the caller can persist a snooze.</returns>
    public static bool ShowUpdateDialog(Window? owner, GitHubReleaseInfo release)
    {
        var activeOwner = owner ?? WindowHelper.ActiveOwner();
        var dialog = new UpdateDialog(release);

        if (activeOwner != null)
        {
            dialog.Owner = activeOwner;
        }

        dialog.ShowDialog();
        return dialog.WasRemindLaterClicked;
    }
}
