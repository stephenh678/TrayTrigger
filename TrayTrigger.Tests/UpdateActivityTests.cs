using System;
using System.IO;
using System.Linq;
using TrayTrigger.Models;
using TrayTrigger.Services;
using TrayTrigger.ViewModels;
using Xunit;

namespace TrayTrigger.Tests;

/// <summary>An update found is recorded in Activity &amp; History once per version, however it was announced.</summary>
[Collection(ActivityCurrentCollection.Name)]
public sealed class UpdateActivityTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "TrayTriggerTests", Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        try { Directory.Delete(_root, true); } catch (IOException) { }
    }

    [Fact]
    public void AnUpdateFound_IsRecordedOncePerVersion() => StaThread.Run(() =>
    {
        Directory.CreateDirectory(_root);
        var activity = new ActivityService(_root, readOnly: false);
        ActivityService.Current = activity;
        try
        {
            var settings = new AppSettings();
            var storage = new StorageService(Path.Combine(_root, "roaming"), Path.Combine(_root, "local"));
            var updates = new UpdateCoordinator(storage, settings);

            updates.RecordUpdateInActivity(new GitHubReleaseInfo { TagName = "v9.9.9" });
            updates.RecordUpdateInActivity(new GitHubReleaseInfo { TagName = "v9.9.9" }); // the next day's check
            updates.RecordUpdateInActivity(new GitHubReleaseInfo { TagName = "v9.9.10-beta.1", Prerelease = true });

            var rows = activity.Entries.Where(e => e.GroupKey.StartsWith("app.update-available|", StringComparison.Ordinal)).ToList();
            Assert.Equal(2, rows.Count);
            Assert.Contains(rows, e => e.Text == "TrayTrigger v9.9.9 is available" && e.Level == ActivityLevel.Activity);
            Assert.Contains(rows, e => e.Text == "TrayTrigger v9.9.10-beta.1 is available (pre-release)");
            Assert.Equal("v9.9.10-beta.1", settings.UpdateRecordedVersion);
        }
        finally
        {
            ActivityService.Current = null;
        }
    });
}
