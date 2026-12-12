using System;
using TrayTrigger.Services;
using Xunit;

namespace TrayTrigger.Tests;

/// <summary>The line FootprintMeter writes when a game ends.</summary>
public class FootprintMeterTests
{
    [Fact]
    public void Describe_GivesTimeCpuMemoryAndPictures()
    {
        const long MB = 1024 * 1024;
        var start = new DateTime(2026, 12, 11, 9, 0, 0, DateTimeKind.Utc);
        var s = new FootprintMeter.Session
        {
            Name = "Call of Duty", StartedUtc = start, StartCpu = TimeSpan.FromSeconds(100),
            StartWorkingSet = 400 * MB, StartPrivate = 380 * MB, PictureBytes = 250 * MB, Posters = 300,
            PeakWorkingSet = 430 * MB, PeakPrivate = 390 * MB, WorkingSetSum = 820.0 * MB, Samples = 2, PeakCpuPercent = 1.25,
        };

        string line = FootprintMeter.Describe(s, TimeSpan.FromSeconds(112), 410 * MB, start.AddMinutes(20));

        Assert.StartsWith("'Call of Duty' ran 0h20m: TrayTrigger used 12.0 s of processor time (1.00% of one core on average, 1.3% at most over 30 s).", line);
        Assert.Contains("Memory in RAM 400 MB at the start, 410 MB on average, 430 MB at most, 410 MB at the end; committed 380 MB at the start, 390 MB at most.", line);
        Assert.Contains("Game pictures held: 300 posters, 250 MB with the icons.", line);
    }

    [Fact]
    public void Describe_CountsWholeHours_PastADay()
    {
        var start = new DateTime(2026, 12, 11, 9, 0, 0, DateTimeKind.Utc);
        var s = new FootprintMeter.Session
        {
            Name = "Left running", StartedUtc = start, StartCpu = TimeSpan.Zero,
            StartWorkingSet = 1, StartPrivate = 1, PictureBytes = 0, Posters = 0, WorkingSetSum = 1, Samples = 1,
        };
        Assert.StartsWith("'Left running' ran 26h05m:", FootprintMeter.Describe(s, TimeSpan.Zero, 1, start.AddHours(26).AddMinutes(5)));
    }
}
