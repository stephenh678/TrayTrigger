using System.IO;
using TrayTrigger.Models;
using TrayTrigger.Services;
using TrayTrigger.ViewModels;
using Xunit;

namespace TrayTrigger.Tests;

/// <summary>
/// Activity &amp; History as an inbox: a new entry has a dot on its row and counts on the bell until its row is clicked or
/// Mark All as Read is pressed. The bell counts things, not rows: a game's rows from one play are one.
/// </summary>
public class ActivityNewTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "TrayTriggerActivityNew_" + Guid.NewGuid().ToString("N"));
    private DateTime _now = new(2026, 11, 29, 20, 0, 0, DateTimeKind.Utc);

    public ActivityNewTests() => Directory.CreateDirectory(_dir);

    public void Dispose()
    {
        try { Directory.Delete(_dir, recursive: true); } catch { }
    }

    private ActivityService Service() => new(_dir, () => _now);

    [Fact]
    public void ANewEntry_IsNew_AndStaysNewAcrossARestart()
    {
        var service = Service();
        service.Record(ActivityLevel.Change, "Played Hades · 48m", subject: "Hades");
        Assert.Equal(1, service.NewCount);
        Assert.True(Assert.Single(ActivityService.Group(service.Entries)).IsNew);

        Assert.Equal(1, Service().NewCount);
    }

    [Fact]
    public void HistoryFromBeforeThisExisted_LoadsAsRead()
    {
        File.WriteAllText(Path.Combine(_dir, ActivityService.FileName),
            """{"LastViewedUtc":"2026-11-01T00:00:00Z","Entries":[{"Id":"a","TimeUtc":"2026-11-28T10:00:00Z","Level":1,"Text":"Played Hades","Subject":"Hades","GroupKey":"k"}]}""");
        var service = Service();
        Assert.Single(service.Entries);
        Assert.Equal(0, service.NewCount);
    }

    [Fact]
    public void AGamesRowsFromOnePlay_CountAsOne_AndTrayTriggersOwnRowsCountByRow()
    {
        var service = Service();
        service.Record(ActivityLevel.Change, "Played Elden Ring · 1h", subject: "Elden Ring");
        service.Record(ActivityLevel.Change, "Elden Ring: display 2560 × 1440 while it runs", subject: "Elden Ring");
        service.Record(ActivityLevel.Change, "Put back the display after Elden Ring", subject: "Elden Ring");
        service.Record(ActivityLevel.Activity, "Found 2 new games");
        service.Record(ActivityLevel.Activity, "Backed up your library");

        Assert.Equal(5, ActivityService.Group(service.Entries).Count(g => g.IsNew));
        Assert.Equal(3, service.NewCount);
    }

    [Fact]
    public void ClickingANewRow_ReadsIt_AndOnlyIt()
    {
        var service = Service();
        service.Record(ActivityLevel.Change, "Played Hades · 48m", subject: "Hades");
        service.Record(ActivityLevel.Activity, "Found 2 new games");
        var page = new ActivityViewModel(service);
        var hades = page.Groups.Single(g => g.Subject == "Hades");
        Assert.True(hades.IsNew);

        hades.ToggleCommand.Execute(null);

        Assert.False(page.Groups.Single(g => g.Subject == "Hades").IsNew);
        Assert.True(page.Groups.Single(g => g.Text == "Found 2 new games").IsNew);
        Assert.True(page.Groups.Single(g => g.Subject == "Hades").IsExpanded); // stays open after the page rebuilds
        Assert.Equal(1, page.NewCount);
        Assert.Equal("1 new", page.NewCountLabel);
    }

    [Fact]
    public void MarkAllAsRead_ReadsEverything_ButLeavesNeedsAttention()
    {
        var service = Service();
        service.Record(ActivityLevel.Problem, "Hades: the pre-launch script failed", subject: "Hades");
        service.Record(ActivityLevel.Activity, "Found 2 new games");
        service.SetState(new AttentionItem("profile.unrestored", "The power plan wasn't put back", "", "Put Back", () => { }, IsCritical: true));
        var page = new ActivityViewModel(service);
        Assert.True(page.HasNew);
        Assert.True(page.BellCountIsAlarm);

        Assert.True(page.MarkAllReadCommand.CanExecute(null));
        page.MarkAllReadCommand.Execute(null);

        Assert.False(page.HasNew);
        Assert.True(page.MarkAllReadCommand.CanExecute(null)); // never greyed out; another press does nothing
        page.MarkAllReadCommand.Execute(null);
        Assert.All(page.Groups, g => Assert.False(g.IsNew));
        Assert.Single(page.NeedsAttention);
        Assert.Equal(0, Service().NewCount); // saved
        // What is still waiting keeps the bell red, with its count.
        Assert.True(page.ShowBellCount);
        Assert.Equal("1", page.BellCountText);
        Assert.True(page.BellCountIsAlarm);
    }

    [Fact]
    public void TheBell_IsAccentForRoutineNews_RedForAProblem_AndCapsAt99()
    {
        var service = Service();
        service.Record(ActivityLevel.Change, "Played Hades · 48m", subject: "Hades");
        var page = new ActivityViewModel(service);
        Assert.True(page.ShowBellCount);
        Assert.Equal("1", page.BellCountText);
        Assert.False(page.BellCountIsAlarm);
        Assert.False(page.ShowBellDot);
        Assert.Equal("1 new", page.BellStatus);

        service.Record(ActivityLevel.Problem, "Discord wasn't started with Hades", subject: "Discord");
        Assert.True(page.BellCountIsAlarm);
        Assert.Equal("2", page.BellCountText);

        for (int i = 0; i < 120; i++) service.Record(ActivityLevel.Activity, $"Thing {i}");
        Assert.Equal("99+", page.BellCountText);
    }

    [Fact]
    public void ProblemsOnly_ShowsTheRedDot_NotACount_AndIsSaved()
    {
        var settings = new AppSettings();
        int saved = 0;
        var service = Service();
        service.Record(ActivityLevel.Change, "Played Hades · 48m", subject: "Hades");
        var page = new ActivityViewModel(service, settings: settings, saveSettings: () => saved++);
        Assert.Equal(ActivityViewModel.BellCountsAll, page.BellOption);

        page.BellOption = ActivityViewModel.BellProblemsOnly;

        Assert.False(settings.ActivityBellCountsAll);
        Assert.Equal(1, saved);
        Assert.False(page.ShowBellCount);
        Assert.False(page.ShowBellDot); // routine news only: nothing on the bell
        Assert.True(page.HasNew);        // the page still marks it

        service.Record(ActivityLevel.Problem, "Hades: the pre-launch script failed", subject: "Hades");
        Assert.True(page.ShowBellDot);
        Assert.False(page.ShowBellCount);
    }

    [Fact]
    public void ANewRow_SaysSoToAScreenReader()
    {
        var service = Service();
        service.Record(ActivityLevel.Problem, "x");
        var row = new ActivityViewModel(service).Groups.Single();
        Assert.Equal("Problem, new: x", row.AccessibleName);
    }
}
