using System.Windows;
using System.Globalization;
using System.IO;
using TrayTrigger.Models;
using TrayTrigger.Services;
using TrayTrigger.ViewModels;
using Xunit;

namespace TrayTrigger.Tests;

/// <summary>Play Stats' sums (PlayStats) and the session record they are built from (PlaySessionLog).</summary>
public class PlayStatsTests : IDisposable
{
    private static readonly CultureInfo En = CultureInfo.GetCultureInfo("en-US");
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "tt-playstats-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        try { Directory.Delete(_dir, recursive: true); } catch { }
    }

    private static PlaySession Session(string id, DateTime startLocal, long minutes, string? name = null, double? wallMinutes = null) => new()
    {
        GameId = id,
        GameName = name ?? id,
        StartUtc = startLocal.ToUniversalTime(),
        EndUtc = startLocal.AddMinutes(wallMinutes ?? minutes).ToUniversalTime(),
        Minutes = minutes,
    };

    private static PlayStatsResult Month(IReadOnlyList<PlaySession> sessions, DateTime anchor, DateTime? now = null,
        IReadOnlyList<(string, string, long)>? library = null, PlayStatsRange range = PlayStatsRange.Month) =>
        PlayStats.Compute(sessions, range, anchor, now ?? new DateTime(2026, 11, 30, 20, 0, 0), DayOfWeek.Monday, libraryTotals: library, culture: En);

    [Fact]
    public void AMonth_AddsUpItsSessions_ByDayAndByGame()
    {
        var sessions = new[]
        {
            Session("elden", new DateTime(2026, 11, 2, 18, 0, 0), 120),
            Session("elden", new DateTime(2026, 11, 3, 18, 0, 0), 60),
            Session("hades", new DateTime(2026, 11, 3, 21, 0, 0), 45),
            Session("hades", new DateTime(2026, 10, 30, 21, 0, 0), 300), // October: not this month
        };

        var r = Month(sessions, new DateTime(2026, 11, 15), now: new DateTime(2026, 12, 5, 9, 0, 0));

        Assert.Equal("November 2026", r.PeriodLabel);
        Assert.Equal(225, r.TotalMinutes);
        Assert.Equal(2, r.DaysPlayed);
        Assert.Equal(30, r.DaysSoFar);
        Assert.Equal(3, r.SessionCount);
        Assert.Equal(75, r.AverageSessionMinutes);
        Assert.Equal(["elden", "hades"], r.Games.Select(g => g.GameId));
        Assert.Equal(2, r.Games[0].Sessions);
        Assert.Equal(30, r.Buckets.Count);
        Assert.Equal(105, r.Buckets[2].TotalMinutes, 3);
        Assert.Equal(300, r.PreviousTotalMinutes);
        Assert.Equal("October", r.PreviousLabel);
    }

    [Fact]
    public void AMonthStillGoing_IsComparedWithTheSameDaysOfTheMonthBefore()
    {
        var sessions = new[]
        {
            Session("elden", new DateTime(2026, 12, 1, 18, 0, 0), 60),
            Session("elden", new DateTime(2026, 11, 1, 18, 0, 0), 30),
            Session("elden", new DateTime(2026, 11, 2, 18, 0, 0), 20),
            Session("elden", new DateTime(2026, 11, 20, 18, 0, 0), 600), // after Nov 2: not compared
        };

        var r = Month(sessions, new DateTime(2026, 12, 2), now: new DateTime(2026, 12, 2, 9, 0, 0));

        Assert.Equal(50, r.PreviousTotalMinutes);
        Assert.Equal("Nov 1 – 2", r.PreviousLabel);
    }

    [Fact]
    public void APastWeek_IsComparedWithTheWeekBeforeIt_NamedByItsDates()
    {
        var sessions = new[]
        {
            Session("elden", new DateTime(2026, 11, 24, 18, 0, 0), 60),
            Session("elden", new DateTime(2026, 11, 17, 18, 0, 0), 40),
        };

        // Shown on Dec 2: "last week" would be Nov 23 - 29 itself, not the week it is compared with.
        var r = Month(sessions, new DateTime(2026, 11, 25), now: new DateTime(2026, 12, 2, 9, 0, 0), range: PlayStatsRange.Week);

        Assert.Equal(40, r.PreviousTotalMinutes);
        Assert.Equal("Nov 16 – 22", r.PreviousLabel);
    }

    [Fact]
    public void Streaks_AreDaysInARow_TheCurrentOneStillGoingFromYesterday()
    {
        var sessions = new[] { 3, 4, 5, 6, 10, 11, 12 }.Select(d => Session("elden", new DateTime(2026, 11, d, 18, 0, 0), 30)).ToArray();

        // Nov 13, nothing played yet today: the run to yesterday still counts.
        var going = Month(sessions, new DateTime(2026, 11, 13), now: new DateTime(2026, 11, 13, 9, 0, 0));
        Assert.Equal(4, going.LongestStreak);
        Assert.Equal(3, going.CurrentStreak);

        // A month that has ended has no current streak.
        var ended = Month(sessions, new DateTime(2026, 11, 13), now: new DateTime(2026, 12, 5, 9, 0, 0));
        Assert.Equal(4, ended.LongestStreak);
        Assert.Equal(0, ended.CurrentStreak);
    }

    [Fact]
    public void AStreak_CountsToday_AndStartsNoEarlierThanThePeriod()
    {
        // Played every day from Oct 30, today (Nov 2) included: November's run is its own two days.
        var sessions = new[] { new DateTime(2026, 10, 30), new DateTime(2026, 10, 31), new DateTime(2026, 11, 1), new DateTime(2026, 11, 2) }
            .Select(d => Session("elden", d.AddHours(18), 30)).ToArray();

        var r = Month(sessions, new DateTime(2026, 11, 2), now: new DateTime(2026, 11, 2, 20, 0, 0));

        Assert.Equal(2, r.LongestStreak);
        Assert.Equal(2, r.CurrentStreak);
    }

    [Fact]
    public void New_IsAGameFirstPlayedInThePeriod_ByTheLibrarysPlaytimeToo()
    {
        var sessions = new[]
        {
            Session("fresh", new DateTime(2026, 11, 10, 18, 0, 0), 60),
            Session("older", new DateTime(2026, 11, 10, 20, 0, 0), 60),   // had 5h before Play Stats began
            Session("again", new DateTime(2026, 10, 20, 18, 0, 0), 30),   // played in October
            Session("again", new DateTime(2026, 11, 11, 18, 0, 0), 30),
        };
        var library = new List<(string, string, long)> { ("fresh", "Fresh", 60), ("older", "Older", 360), ("again", "Again", 60) };

        var r = Month(sessions, new DateTime(2026, 11, 15), library: library);

        Assert.Equal(["fresh"], r.Games.Where(g => g.IsNew).Select(g => g.GameId));
        // October, when "again" was first played, though it was played again after it.
        Assert.Equal(["again"], Month(sessions, new DateTime(2026, 10, 15), library: library).Games.Where(g => g.IsNew).Select(g => g.GameId));
        Assert.DoesNotContain(Month(sessions, new DateTime(2026, 11, 15), library: library, range: PlayStatsRange.AllTime).Games, g => g.IsNew);
    }

    [Fact]
    public void AGameWhoseTimeRoundsToNothing_StillHasItsName()
    {
        // A minute across midnight: half of it in December, which rounds to none, so it isn't a top game; its bar still names it.
        var r = Month([Session("elden", new DateTime(2026, 11, 30, 23, 59, 30), 1, name: "Elden Ring")], new DateTime(2026, 12, 1),
            now: new DateTime(2026, 12, 2, 9, 0, 0));

        Assert.Empty(r.Games);
        Assert.Equal("Elden Ring", r.Names["elden"]);
    }

    [Fact]
    public void ACurrentMonth_CountsItsDaysOnlyToToday()
    {
        var r = Month([Session("elden", new DateTime(2026, 11, 2, 18, 0, 0), 30)], new DateTime(2026, 11, 2), now: new DateTime(2026, 11, 10, 9, 0, 0));
        Assert.Equal(10, r.DaysSoFar);
        Assert.True(r.Buckets[9].IsCurrent);
    }

    [Fact]
    public void ASessionPastMidnight_IsSplitBetweenTheTwoDays()
    {
        // 23:00 to 01:00, two hours on the clock, of which 90 minutes played (half an hour suspended).
        var r = Month([Session("elden", new DateTime(2026, 11, 4, 23, 0, 0), 90, wallMinutes: 120)], new DateTime(2026, 11, 4));

        Assert.Equal(45, r.Buckets[3].TotalMinutes, 3);
        Assert.Equal(45, r.Buckets[4].TotalMinutes, 3);
        Assert.Equal(90, r.TotalMinutes);
        Assert.Equal(2, r.DaysPlayed);
    }

    [Fact]
    public void AWeek_StartsOnTheCulturesFirstDay()
    {
        var thursday = new DateTime(2026, 11, 26);
        Assert.Equal(new DateTime(2026, 11, 23), PlayStats.PeriodOf(PlayStatsRange.Week, thursday, DayOfWeek.Monday).Start);
        Assert.Equal(new DateTime(2026, 11, 22), PlayStats.PeriodOf(PlayStatsRange.Week, thursday, DayOfWeek.Sunday).Start);
        Assert.Equal("Nov 23 – 29, 2026", PlayStats.LabelOf(PlayStatsRange.Week, new DateTime(2026, 11, 23), new DateTime(2026, 11, 30), En));
        Assert.Equal("Nov 30 – Dec 6, 2026", PlayStats.LabelOf(PlayStatsRange.Week, new DateTime(2026, 11, 30), new DateTime(2026, 12, 7), En));
    }

    [Fact]
    public void AYear_HasABarAMonth()
    {
        var r = Month([Session("elden", new DateTime(2026, 3, 1, 12, 0, 0), 60)], new DateTime(2026, 6, 1), range: PlayStatsRange.Year);
        Assert.Equal(12, r.Buckets.Count);
        Assert.Equal("Mar", r.Buckets[2].Label);
        Assert.Equal(60, r.Buckets[2].TotalMinutes, 3);
    }

    [Fact]
    public void AllTime_TakesTheLibrarysPlaytime_AndKeepsARemovedGamesRecordedTime()
    {
        var sessions = new[]
        {
            Session("elden", new DateTime(2026, 11, 2, 18, 0, 0), 60),
            Session("gone", new DateTime(2026, 11, 3, 18, 0, 0), 30, name: "Removed Game"),
        };
        // Elden Ring had 10 hours before Play Stats began; the library's figure includes the hour above.
        var library = new List<(string, string, long)> { ("elden", "Elden Ring", 660), ("unplayed", "Unplayed", 0) };

        var r = Month(sessions, new DateTime(2026, 11, 30), library: library, range: PlayStatsRange.AllTime);

        Assert.Equal(690, r.TotalMinutes);
        Assert.Equal(["Elden Ring", "Removed Game"], r.Games.Select(g => g.Name));
        Assert.Null(r.PreviousTotalMinutes);
        Assert.Equal("Nov", r.Buckets.Single().Label);
    }

    [Fact]
    public void NothingPlayed_IsAnEmptyPeriod_NotAnError()
    {
        var r = Month([], new DateTime(2026, 11, 15));
        Assert.Equal(0, r.TotalMinutes);
        Assert.Empty(r.Games);
        Assert.Null(r.Busiest);
        Assert.Equal(0, r.AverageSessionMinutes);
    }

    [Theory]
    [InlineData(0, 15)]
    [InlineData(50, 15)]
    [InlineData(100, 30)]
    [InlineData(200, 60)]
    [InlineData(245, 120)]
    [InlineData(600, 180)]
    public void TheGrid_HasAtMostFourLines(double max, double step) => Assert.Equal(step, PlayStatsViewModel.NiceStep(max));

    [Fact]
    public void OneGame_NarrowsThePage_AndTheFilterListsThePeriodsGamesFirst()
    {
        var log = new PlaySessionLog(_dir);
        DateTime Utc(int month, int day) => new DateTime(2026, month, day, 18, 0, 0).ToUniversalTime();
        log.Record("elden", "Elden Ring", Utc(11, 10), Utc(11, 10).AddMinutes(120), 120);
        log.Record("hades", "Hades", Utc(11, 11), Utc(11, 11).AddMinutes(45), 45);
        log.Record("hades", "Hades", Utc(10, 20), Utc(10, 20).AddMinutes(30), 30); // October: Hades only
        log.Record("tunic", "Tunic", Utc(10, 21), Utc(10, 21).AddMinutes(20), 20);  // October only
        var vm = new PlayStatsViewModel(log, () => [], _ => { }, () => new DateTime(2026, 11, 30, 20, 0, 0));
        vm.OnShown();

        Assert.Equal(["Played this month", "Not played this month"], vm.Filter.Groups.Select(g => g.Title));
        Assert.Equal(["elden", "hades"], vm.Filter.Groups[0].Options.Select(o => o.Key));
        Assert.Equal("2h 00m", vm.Filter.Groups[0].Options[0].Detail);
        Assert.Equal(["tunic"], vm.Filter.Groups[1].Options.Select(o => o.Key));
        Assert.True(vm.Filter.Groups[1].IsVisible); // one game is enough to show its group
        Assert.False(vm.Filter.CanSave);
        Assert.StartsWith("Counting since ", vm.Filter.ResultSummary);
        Assert.Equal("All games", vm.Filter.ActiveFilterSummary);
        Assert.Equal("2", vm.TotalHours);
        Assert.True(vm.ShowTopGames);

        // A tick in the flyout narrows the page to that game.
        vm.Filter.Groups[0].Options[1].IsChecked = true;
        Assert.True(vm.IsFiltered);
        Assert.True(vm.IsSingleGame);
        Assert.Equal("Hades", vm.Filter.ActiveFilterSummary);
        Assert.Equal("0", vm.TotalHours);
        Assert.Equal("45m", vm.TotalMinutesPart);
        Assert.False(vm.ShowTopGames);
        Assert.Equal("1h 15m", vm.TopGameTime); // all its playtime
        Assert.Equal("2", vm.TopGameSessionsValue);

        // Kept as the range changes; leaving the page goes back to all games.
        vm.Range = PlayStatsRange.AllTime;
        Assert.True(vm.IsFiltered);
        vm.OnShown();
        Assert.False(vm.IsFiltered);
        Assert.False(vm.Filter.HasActiveFilters);
    }

    [Fact]
    public void AThemeChangeOnAnotherThread_DoesNotWorkThePageOutThere()
    {
        // The theme is changed on whichever thread applies it, which in the tests is another test's. The page works
        // itself out on its own thread, as a recorded session does, so a pick in progress isn't rebuilt under it.
        var log = new PlaySessionLog(_dir);
        log.Record("hades", "Hades", new DateTime(2026, 11, 11, 18, 0, 0).ToUniversalTime(), new DateTime(2026, 11, 11, 18, 45, 0).ToUniversalTime(), 45);
        var vm = new PlayStatsViewModel(log, () => [], _ => { }, () => new DateTime(2026, 11, 30, 20, 0, 0));
        vm.OnShown();
        int ownThread = Environment.CurrentManagedThreadId;
        var foreign = new List<string?>();
        vm.PropertyChanged += (_, e) => { if (Environment.CurrentManagedThreadId != ownThread) lock (foreign) foreign.Add(e.PropertyName); };

        var other = new Thread(() => TrayTrigger.Services.Theming.ThemeState.Instance.Bump());
        other.Start();
        other.Join();

        Assert.Empty(foreign);
    }

    [Fact]
    public void SeveralGames_AddUp_AndKeepTopGames()
    {
        var log = new PlaySessionLog(_dir);
        DateTime Utc(int day) => new DateTime(2026, 11, day, 18, 0, 0).ToUniversalTime();
        log.Record("elden", "Elden Ring", Utc(10), Utc(10).AddMinutes(120), 120);
        log.Record("hades", "Hades", Utc(11), Utc(11).AddMinutes(45), 45);
        log.Record("tunic", "Tunic", Utc(12), Utc(12).AddMinutes(30), 30);
        var vm = new PlayStatsViewModel(log, () => [], _ => { }, () => new DateTime(2026, 11, 30, 20, 0, 0));
        vm.OnShown();

        vm.ShowGames("hades", "tunic");
        Assert.True(vm.IsFiltered);
        Assert.False(vm.IsSingleGame);
        Assert.Equal(2, vm.Filter.ActiveFilterCount);
        Assert.Equal("2 games", vm.Filter.ActiveFilterSummary);
        Assert.Equal("Time played · 2 games", vm.TimePlayedTitle);
        Assert.Equal("1", vm.TotalHours);
        Assert.Equal("15m", vm.TotalMinutesPart);
        Assert.True(vm.ShowTopGames);
        Assert.Equal(["Hades", "Tunic"], vm.TopGames.Select(g => g.Name));
        Assert.Equal("Hades", vm.TopGameName);
        Assert.Equal("of their time", vm.TopGameShareLabel);
        // Each keeps the colour all games gave it; none of them is Other.
        Assert.Equal(["BrushChart2", "BrushChart3"], vm.TopGames.Select(g => new[] { "BrushChart1", "BrushChart2", "BrushChart3", "BrushChartOther" }
            .First(k => AppPalette.Brush(k).ToString() == g.Swatch.ToString())));

        // A poster's click shows only that game.
        vm.TopGames[1].ShowOnlyCommand!.Execute(null);
        Assert.True(vm.IsSingleGame);
        Assert.Equal("Tunic", vm.TopGameName);
    }

    [Fact]
    public void AGamePickedInTheFirstPeriod_IsNotSentToADisabledPrevious()
    {
        var log = new PlaySessionLog(_dir);
        DateTime Utc(int month, int day) => new DateTime(2026, month, day, 18, 0, 0).ToUniversalTime();
        log.Record("tunic", "Tunic", Utc(10, 21), Utc(10, 21).AddMinutes(20), 20); // the first session: counting began in October
        log.Record("elden", "Elden Ring", Utc(11, 10), Utc(11, 10).AddMinutes(120), 120);
        var vm = new PlayStatsViewModel(log, () => [], _ => { }, () => new DateTime(2026, 11, 30, 20, 0, 0));
        vm.OnShown();

        // November has October before it.
        vm.ShowGame("tunic");
        Assert.True(vm.ShowEmptyPeriod);
        Assert.True(vm.CanGoPrevious);
        Assert.EndsWith("Use ‹ to look at an earlier month, or All Time.", vm.EmptyPeriodText);

        // October is the first month counted: ‹ is greyed out, so the page doesn't point at it.
        vm.PreviousCommand.Execute(null);
        vm.ShowGame("elden");
        Assert.True(vm.ShowEmptyPeriod);
        Assert.False(vm.CanGoPrevious);
        Assert.DoesNotContain("‹", vm.EmptyPeriodText);
        Assert.EndsWith("Choose All Time to see all its playtime.", vm.EmptyPeriodText);
    }

    [Fact]
    public void TheFilter_FindsAGameByName_AndKeepsTicksItHides()
    {
        var log = new PlaySessionLog(_dir);
        DateTime Utc(int day) => new DateTime(2026, 11, day, 18, 0, 0).ToUniversalTime();
        log.Record("elden", "Elden Ring", Utc(10), Utc(10).AddMinutes(120), 120);
        log.Record("hades", "Hades", Utc(11), Utc(11).AddMinutes(45), 45);
        var vm = new PlayStatsViewModel(log, () => [], _ => { }, () => new DateTime(2026, 11, 30, 20, 0, 0));
        vm.OnShown();
        vm.ShowGame("hades");

        vm.Filter.FindText = "eld";
        Assert.True(vm.Filter.Groups[0].Options.Single(o => o.Key == "elden").IsListed);
        Assert.False(vm.Filter.Groups[0].Options.Single(o => o.Key == "hades").IsListed);
        Assert.True(vm.IsSingleGame); // Hades is still ticked, though hidden

        vm.Filter.FindText = "zzz";
        Assert.True(vm.Filter.FindsNothing);
        Assert.False(vm.Filter.Groups[0].IsListed);

        // Closing the flyout empties the box.
        vm.Filter.IsOpen = true;
        vm.Filter.IsOpen = false;
        Assert.Equal(string.Empty, vm.Filter.FindText);
        Assert.True(vm.Filter.Groups[0].Options.All(o => o.IsListed));

        // Search and Game Details open a game's All Time.
        vm.ShowGameAllTime("elden");
        Assert.True(vm.IsAllTime);
        Assert.Equal("Elden Ring", vm.TopGameName);
        Assert.Contains(("elden", "Elden Ring"), vm.GamesWithPlay);
    }

    [Fact]
    public void TheWindowsSearch_LeavesHiddenGamesOutOfPlayStatsToo()
    {
        var log = new PlaySessionLog(_dir);
        var end = new DateTime(2026, 11, 30, 20, 0, 0, DateTimeKind.Utc);
        log.Record("elden", "Elden Ring", end.AddMinutes(-60), end, 60);
        log.Record("hades", "Hades", end.AddMinutes(-60), end, 60);
        log.Record("gone", "Removed Game", end.AddMinutes(-60), end, 60);
        GameCardViewModel Card(string id, string name, bool hidden) => new(
            new GameEntry { Id = id, Name = name, IsHidden = hidden, CumulativePlaytimeMinutes = 60 }, _ => { }, _ => { }, _ => { }, deferHeavyInit: true);
        var cards = new[] { Card("elden", "Elden Ring", false), Card("hades", "Hades", true) };
        var vm = new PlayStatsViewModel(log, () => cards, _ => { }, () => end);

        Assert.Equal(["elden", "gone"], vm.GamesWithPlay.Select(g => g.GameId).Order());
    }

    [Fact]
    public void TheLog_KeepsSessionsAcrossARestart()
    {
        var end = new DateTime(2026, 11, 30, 20, 0, 0, DateTimeKind.Utc);
        var log = new PlaySessionLog(_dir);
        log.Record("elden", "Elden Ring", end.AddMinutes(-70), end, 60);
        log.Record("hades", "Hades", default, end, 30);   // the shutdown path can lack a start
        log.Record("hades", "Hades", end, end, 0);        // under a minute: not a session

        var again = new PlaySessionLog(_dir);
        Assert.Equal(2, again.Sessions.Count);
        Assert.Equal(end.AddMinutes(-30), again.Sessions.Single(s => s.GameId == "hades").StartUtc);
        Assert.Equal(end.AddMinutes(-70), again.TrackingSinceUtc);
    }

    [Fact]
    public void AReadOnlyLog_WritesNothing()
    {
        var log = new PlaySessionLog(_dir, readOnly: true);
        log.Record("elden", "Elden Ring", DateTime.UtcNow.AddHours(-1), DateTime.UtcNow, 60);
        Assert.Single(log.Sessions);
        Assert.False(File.Exists(Path.Combine(_dir, PlaySessionLog.FileName)));
    }

    /// <summary>A Played row as the launcher writes it, so a change to its wording breaks these tests rather than the fill.</summary>
    private static ActivityEntry PlayedRow(string id, string name, DateTime endUtc, long minutes, DateTime? startUtc = null, string? tail = null)
    {
        var (text, detail) = ProcessLauncherService.DescribePlaySession(name, minutes, PerformanceProfileMode.Off, startUtc ?? default, endUtc);
        return new ActivityEntry
        {
            TimeUtc = endUtc, Level = ActivityLevel.Activity, Text = text + tail, Detail = detail, Subject = name, GroupKey = $"played|{id}",
        };
    }

    [Theory]
    [InlineData(45)]
    [InlineData(60)]
    [InlineData(80)]
    public void APlayedRow_GivesItsSession(long minutes)
    {
        var end = new DateTime(2026, 11, 20, 23, 0, 0, DateTimeKind.Utc);
        var s = PlaySessionLog.FromPlayedRow(PlayedRow("elden", "Elden Ring · GOTY", end, minutes, tail: " · still running when TrayTrigger closed"))!;

        Assert.Equal("elden", s.GameId);
        Assert.Equal("Elden Ring · GOTY", s.GameName);
        Assert.Equal(minutes, s.Minutes);
        Assert.Equal(end, s.EndUtc);
        Assert.Equal(end.AddMinutes(-minutes), s.StartUtc);
    }

    [Fact]
    public void APlayedRow_StartsWhenItsDetailSays_SuspendedTimeIncluded()
    {
        var end = new DateTime(2026, 11, 20, 23, 0, 0, DateTimeKind.Utc);
        // 30 minutes played over an hour and a half on the clock.
        var s = PlaySessionLog.FromPlayedRow(PlayedRow("elden", "Elden Ring", end, 30, startUtc: end.AddMinutes(-90)))!;
        Assert.Equal(end.AddMinutes(-90), s.StartUtc);
        Assert.Equal(30, s.Minutes);
    }

    [Fact]
    public void OtherRows_AndPlaysUnderAMinute_AreNotSessions()
    {
        var end = DateTime.UtcNow;
        Assert.Null(PlaySessionLog.FromPlayedRow(PlayedRow("elden", "Elden Ring", end, 0)));
        Assert.Null(PlaySessionLog.FromPlayedRow(new ActivityEntry { Text = "Played Elden Ring · 5m", GroupKey = "Activity|x" }));
    }

    [Fact]
    public void TheFillFromActivity_RunsOnce_AndSkipsPlaysAlreadyRecorded()
    {
        var end = new DateTime(2026, 11, 20, 23, 0, 0, DateTimeKind.Utc);
        var log = new PlaySessionLog(_dir);
        log.Record("hades", "Hades", end.AddDays(5).AddMinutes(-20), end.AddDays(5), 20);
        var rows = new[]
        {
            PlayedRow("elden", "Elden Ring", end, 60),
            PlayedRow("hades", "Hades", end.AddDays(5).AddSeconds(3), 20), // the same play, its row written just after
        };

        Assert.Equal(1, log.AddFromActivityOnce(rows));
        Assert.Equal(end.AddMinutes(-60), log.TrackingSinceUtc);

        var again = new PlaySessionLog(_dir);
        Assert.Equal(2, again.Sessions.Count);
        Assert.Equal(0, again.AddFromActivityOnce(rows));
        Assert.Equal(2, again.Sessions.Count);
    }

    [Fact]
    public void ALogHeldOpenAtStart_IsNotWrittenOver()
    {
        var end = new DateTime(2026, 11, 30, 20, 0, 0, DateTimeKind.Utc);
        new PlaySessionLog(_dir).Record("elden", "Elden Ring", end.AddMinutes(-60), end, 60);
        string path = Path.Combine(_dir, PlaySessionLog.FileName);
        string before = File.ReadAllText(path);

        PlaySessionLog log;
        using (new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.None))
            log = new PlaySessionLog(_dir); // another program has it open: not read, and not damaged either
        log.Record("hades", "Hades", end, end.AddMinutes(30), 30);

        Assert.Equal(before, File.ReadAllText(path));
        Assert.Equal("elden", new PlaySessionLog(_dir).Sessions.Single().GameId);
    }

    [Fact]
    public void AnUnreadableLog_StartsAfresh_AndKeepsTheBadCopy()
    {
        Directory.CreateDirectory(_dir);
        File.WriteAllText(Path.Combine(_dir, PlaySessionLog.FileName), "{ not json");
        var log = new PlaySessionLog(_dir);
        Assert.Empty(log.Sessions);
        Assert.True(File.Exists(Path.Combine(_dir, PlaySessionLog.FileName + ".unreadable")));
    }

    // --- When you play ---

    private static DateTime Nov(int day, int hour) => new(2026, 11, day, hour, 0, 0);

    [Fact]
    public void WhenYouPlay_NamesTheDaysAndTimeThatStandOut()
    {
        // Fridays and Saturdays in November 2026, 8 to 10 pm, plus a little on two weekdays.
        var sessions = new List<PlaySession>();
        foreach (int day in new[] { 6, 13, 20, 27, 7, 14, 21, 28 }) sessions.Add(Session("g", Nov(day, 20), 120));
        sessions.Add(Session("g", Nov(3, 19), 30));
        sessions.Add(Session("g", Nov(4, 19), 30));

        Assert.Equal("You play most on Fridays and Saturdays, usually in the evening (6 pm to midnight).", Month(sessions, Nov(15, 12)).WhenYouPlay);
    }

    [Fact]
    public void WhenYouPlay_SaysWeekends_ForSaturdayAndSunday()
    {
        var sessions = new List<PlaySession>();
        foreach (int day in new[] { 7, 14, 21, 28, 8, 15, 22, 29 }) sessions.Add(Session("g", Nov(day, 13), 90));
        sessions.Add(Session("g", Nov(3, 13), 20));
        sessions.Add(Session("g", Nov(5, 13), 20));

        Assert.Equal("You play most on weekends, usually in the afternoon (noon to 6 pm).", Month(sessions, Nov(15, 12)).WhenYouPlay);
    }

    [Fact]
    public void WhenYouPlay_LeavesOutWhatDoesNotStandOut()
    {
        // Every day of the week alike, always late at night.
        var night = Enumerable.Range(2, 14).Select(d => Session("g", Nov(d, 1), 60)).ToList();
        Assert.Equal("You play most late at night (midnight to 6 am), on no particular day.", Month(night, Nov(15, 12)).WhenYouPlay);

        // Every day alike, at every time of day: nothing to say.
        var even = Enumerable.Range(2, 14).SelectMany(d => new[] { 3, 9, 15, 21 }.Select(h => Session("g", Nov(d, h), 60))).ToList();
        Assert.Equal(string.Empty, Month(even, Nov(15, 12)).WhenYouPlay);
    }

    [Fact]
    public void TheHabits_AddUpByWeekday_QuarterOfTheDay_AndLength()
    {
        var sessions = new[]
        {
            Session("a", Nov(7, 23), 120),   // Saturday 11 pm to Sunday 1 am: half in the evening, half in the night
            Session("a", Nov(9, 9), 14),     // Monday morning
            Session("a", Nov(9, 13), 15),
            Session("a", Nov(10, 13), 59),
            Session("a", new DateTime(2026, 10, 5, 18, 0, 0), 40), // a Monday in the month before
        };

        var r = Month(sessions, Nov(15, 12), now: new DateTime(2026, 12, 5, 9, 0, 0));

        Assert.Equal([60, 29, 59, 0, 0, 0, 60], r.WeekdayMinutes.Select(m => Math.Round(m)));
        Assert.Equal([0, 40, 0, 0, 0, 0, 0], r.PreviousWeekdayMinutes.Select(m => Math.Round(m)));
        Assert.Equal([60, 14, 74, 60], r.QuarterMinutes.Select(m => Math.Round(m)));
        Assert.Equal([1, 1, 1, 0, 1], r.SessionLengths);
        Assert.Equal(120, r.LongestSessionMinutes);
        Assert.Equal(52, r.AverageDayMinutes); // 208 minutes over four days
        Assert.Equal(r.TotalMinutes, (long)Math.Round(r.WeekdayMinutes.Sum()));
        Assert.Equal(r.TotalMinutes, (long)Math.Round(r.QuarterMinutes.Sum()));
    }

    private static string RepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null && !File.Exists(Path.Combine(dir.FullName, "TrayTrigger.csproj"))) dir = dir.Parent;
        return dir?.FullName ?? throw new DirectoryNotFoundException("TrayTrigger.csproj");
    }

    private PlayStatsViewModel Page(DateTime now, params (string Id, DateTime Start, int Minutes)[] sessions)
    {
        var log = new PlaySessionLog(_dir);
        foreach (var (id, start, minutes) in sessions) log.Record(id, id, start.ToUniversalTime(), start.AddMinutes(minutes).ToUniversalTime(), minutes);
        var vm = new PlayStatsViewModel(log, () => [], _ => { }, () => now);
        vm.OnShown();
        return vm;
    }

    [Fact]
    public void TheHabitCharts_AlwaysHaveTheSameBars_AndLineUp()
    {
        var vm = Page(Nov(20, 20), ("a", Nov(7, 18), 90));
        Assert.Equal([7, 4, 5], vm.HabitCharts.Select(c => c.Bars.Count));
        Assert.All(vm.HabitCharts, c => Assert.Equal(PlayStatsViewModel.HabitChartHeight, c.Bars.Max(b => b.Height), 3));
        Assert.All(vm.HabitCharts, c => Assert.Single(c.Bars, b => b.IsTop));
        Assert.False(vm.HasHabitKey); // nothing in the month before to compare
        Assert.Equal("Longest 1h 30m", vm.HabitCharts[2].Detail);
        Assert.Equal("100%", vm.HabitCharts[1].Bars[3].ValueText);
    }

    [Fact]
    public void TheWeekdayBars_CarryTheMonthBefore_AsALine()
    {
        var vm = Page(Nov(20, 20), ("a", new DateTime(2026, 10, 3, 18, 0, 0), 120), ("a", Nov(7, 18), 60));
        var saturday = vm.HabitCharts[0].Bars.Single(b => b.HasPrevious);
        Assert.Equal(PlayStatsViewModel.HabitChartHeight, saturday.PreviousBottom!.Value, 3);
        Assert.Equal(PlayStatsViewModel.HabitChartHeight / 2, saturday.Height, 3);
        Assert.True(saturday.ValueMargin.Bottom > saturday.PreviousBottom); // the value sits over the line, not through it
        Assert.True(vm.HasHabitKey);
        Assert.All(vm.HabitCharts.Skip(1).SelectMany(c => c.Bars), b => Assert.False(b.HasPrevious));
    }

    [Fact]
    public void TheYear_HasASquareADay_AndSaysWhatItCannotCount()
    {
        var vm = Page(Nov(20, 20), ("a", new DateTime(2026, 9, 3, 18, 0, 0), 20), ("a", Nov(7, 18), 150));
        Assert.Empty(vm.YearCells); // a month has bars
        vm.Range = PlayStatsRange.Year;

        var days = vm.YearCells.Where(c => c.IsDay).ToList();
        Assert.Equal(365, days.Count);
        Assert.Equal(365, days.Select(c => (c.Column, c.Row)).Distinct().Count());
        Assert.All(days, c => { Assert.InRange(c.Row, 1, 7); Assert.InRange(c.Column, 0, TrayTrigger.Views.YearGridPanel.Weeks - 1); });
        int DayOf(int month, int day) => new DateTime(2026, month, day).DayOfYear - 1;
        Assert.True(days[DayOf(9, 2)].IsUncounted);
        Assert.Equal("Before Play Stats began", days[DayOf(9, 2)].Tip!.EmptyText);
        Assert.False(days[DayOf(9, 3)].IsUncounted);
        Assert.Equal(1, days[DayOf(9, 3)].Level);
        Assert.Equal(4, days[DayOf(11, 7)].Level);
        Assert.Equal(0, days[DayOf(11, 8)].Level);
        Assert.Equal("Not played", days[DayOf(11, 8)].Tip!.EmptyText);
        Assert.False(days[DayOf(11, 20)].IsUncounted); // today
        Assert.Equal("Still to come", days[DayOf(11, 21)].Tip!.EmptyText);
        Assert.Equal(12, vm.YearCells.Count(c => c.Row == 0));
        Assert.Equal(["20m", "2.5h"], vm.YearCells.Where(c => c.IsMonthTotal).Select(c => c.Text));
        Assert.EndsWith("or still to come", vm.UncountedText);
        Assert.StartsWith("Busiest day: ", vm.ChartSummary);
    }

    /// <summary>A screen reader hears what the tooltip says: a day still to come was read as "not played".</summary>
    [Fact]
    public void ABarWithNothing_IsReadAsItsTooltipSays()
    {
        var vm = Page(Nov(20, 20), ("a", Nov(7, 18), 60));
        Assert.EndsWith(": not played", vm.Bars[7].AccessibleName);
        Assert.EndsWith(": still to come", vm.Bars[20].AccessibleName);
    }

    /// <summary>All time turns to a bar per year after two years, and its heading has to follow.</summary>
    [Fact]
    public void AllTime_SaysYears_OnceItsBarsAreYears()
    {
        var recent = Page(Nov(20, 20), ("a", Nov(7, 18), 60));
        recent.Range = PlayStatsRange.AllTime;
        Assert.Equal("Month by Month", recent.ChartTitle);

        var old = Page(Nov(20, 20), ("a", new DateTime(2023, 5, 1, 18, 0, 0), 60), ("a", Nov(7, 18), 60));
        old.Range = PlayStatsRange.AllTime;
        Assert.Equal(4, old.Bars.Count);
        Assert.Equal("Year by Year", old.ChartTitle);
        Assert.StartsWith("Each year's play", old.ChartDescription);
    }

    [Fact]
    public void ALeapYearStartingOnTheWeeksLastDay_StillFitsTheYearsColumns()
    {
        // 2028 starts on a Saturday, the week's last day in the US.
        var before = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = En;
            var vm = Page(new DateTime(2028, 12, 31, 20, 0, 0), ("a", new DateTime(2028, 1, 1, 18, 0, 0), 30));
            vm.Range = PlayStatsRange.Year;
            Assert.Equal(TrayTrigger.Views.YearGridPanel.Weeks - 1, vm.YearCells.Max(c => c.Column));
            Assert.False(vm.HasUncounted);
        }
        finally { CultureInfo.CurrentCulture = before; }
    }

    [Theory]
    [InlineData(0, 31, HorizontalAlignment.Left)]
    [InlineData(3, 31, HorizontalAlignment.Left)]
    [InlineData(15, 31, HorizontalAlignment.Center)]
    [InlineData(30, 31, HorizontalAlignment.Right)]
    [InlineData(0, 12, HorizontalAlignment.Left)]
    [InlineData(11, 12, HorizontalAlignment.Right)]
    [InlineData(0, 7, HorizontalAlignment.Center)]
    public void TheBusiestLabel_StaysInsideTheChart(int at, int bars, HorizontalAlignment side) =>
        Assert.Equal(side, PlayStatsViewModel.BusiestSide(at, bars));

    [Fact]
    public void TheTallestBar_SaysItIsTheBusiest_AndDaysToComeAreDimmed()
    {
        var vm = Page(Nov(20, 20), ("a", Nov(7, 18), 60), ("a", Nov(8, 18), 180));
        Assert.Equal("Busiest: 3h 00m", Assert.Single(vm.Bars, b => b.IsBusiest).BusiestLabel);
        Assert.True(vm.Bars[7].IsBusiest);
        Assert.Equal(10, vm.Bars.Count(b => b.IsFuture));
        Assert.Equal("2h 00m on a day you play", vm.ChartSummary);
    }

    [Theory]
    [InlineData(45, "45m")]
    [InlineData(59.7, "1h")]
    [InlineData(372, "6.2h")]
    [InlineData(2300, "38h")]
    public void ATimeOverABar_IsShort(double minutes, string text) => Assert.Equal(text.Replace(".", CultureInfo.CurrentCulture.NumberFormat.NumberDecimalSeparator), PlayStatsViewModel.ShortDuration(minutes));

    /// <summary>
    /// The bars once spanned two rows of the chart's grid, which stretched the row holding the axis and the grid lines: every bar
    /// stood a label's height above the axis and read too long. They share one cell now.
    /// </summary>
    [Fact]
    public void TheChartsBars_ShareACellWithTheAxis()
    {
        string xaml = File.ReadAllText(Path.Combine(RepoRoot(), "Views", "PlayStatsView.xaml"));
        string chart = xaml[xaml.IndexOf("{Binding GridLines}", StringComparison.Ordinal)..xaml.IndexOf("{Binding YearCells}", StringComparison.Ordinal)];
        Assert.DoesNotContain("Grid.RowSpan", chart);
        Assert.Contains("VerticalAlignment=\"Top\" ItemsSource=\"{Binding Bars}\"", chart);
    }

    [Fact]
    public void WhenYouPlay_NeedsTenSessions()
    {
        var nine = Enumerable.Range(0, 9).Select(i => Session("g", Nov(6 + (i % 2) * 7 + (i / 2) % 2, 20), 120)).ToList();
        Assert.Equal(string.Empty, Month(nine, Nov(15, 12)).WhenYouPlay);
    }

    [Fact]
    public void WhenYouPlay_SpreadsASessionOverTheHoursItRan()
    {
        // 10 pm Friday to 4 am Saturday, six hours: two in Friday's evening, four in Saturday's late night.
        var sessions = Enumerable.Range(0, 10).Select(_ => Session("g", Nov(6, 22), 360)).ToList();
        Assert.Equal("You play most on Fridays and Saturdays, usually late at night (midnight to 6 am).", Month(sessions, Nov(15, 12)).WhenYouPlay);
    }
}
