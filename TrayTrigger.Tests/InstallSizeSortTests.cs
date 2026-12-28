using TrayTrigger.Models;
using TrayTrigger.Services;
using TrayTrigger.ViewModels;

namespace TrayTrigger.Tests;

/// <summary>
/// The saved install size behind the Library's Largest First sort: when a game's size is counted again, and that
/// the sort is offered. The count itself is <see cref="InstallSizeServiceTests"/>'.
/// </summary>
public class InstallSizeSortTests
{
    private const string Root = @"C:\Games\Game";
    private static readonly DateTime Now = new(2026, 11, 27, 12, 0, 0, DateTimeKind.Utc);

    [Fact]
    public void AGameNeverCounted_IsCounted()
    {
        Assert.True(InstallSizeService.NeedsCount(new GameEntry { Name = "New" }, Root, Now));
    }

    [Fact]
    public void ACountedGame_IsLeftAlone_UntilItIsPlayedOrTheCountIsOld()
    {
        var counted = new GameEntry { Name = "Game", InstallSizeBytes = 1_000, InstallSizeCountedUtc = Now.AddDays(-1), InstallSizeFolder = Root, LastPlayed = Now.AddDays(-2).ToLocalTime() };
        Assert.False(InstallSizeService.NeedsCount(counted, Root, Now));

        counted.LastPlayed = Now.AddHours(-1).ToLocalTime();
        Assert.True(InstallSizeService.NeedsCount(counted, Root, Now));

        var old = new GameEntry { Name = "Old", InstallSizeBytes = 1_000, InstallSizeCountedUtc = Now - InstallSizeService.RecountAfter - TimeSpan.FromMinutes(1), InstallSizeFolder = Root };
        Assert.True(InstallSizeService.NeedsCount(old, Root, Now));
    }

    [Fact]
    public void AGameWithNoFolder_IsRememberedAsCounted_NotTriedEachTime()
    {
        var noFolder = new GameEntry { Name = "Link" };
        InstallSizeService.Remember(noFolder, null, null, Now.AddHours(-3));
        Assert.False(InstallSizeService.NeedsCount(noFolder, null, Now));
    }

    [Fact]
    public void ASizeOfAnotherFolder_IsCountedAgain_ButNotWhileTheFolderIsAway()
    {
        var earlier = new GameEntry { Name = "Game", InstallSizeBytes = 1_000, InstallSizeCountedUtc = Now.AddHours(-1) };
        // Saved before the folder was.
        Assert.True(InstallSizeService.NeedsCount(earlier, Root, Now));

        InstallSizeService.Remember(earlier, Root, 500, Now);
        Assert.False(InstallSizeService.NeedsCount(earlier, Root, Now));
        Assert.True(InstallSizeService.NeedsCount(earlier, Root + @"\Inner", Now));
        // An unplugged drive: the saved size stays.
        Assert.False(InstallSizeService.NeedsCount(earlier, null, Now));
    }

    [Fact]
    public void TheLibrary_OffersLargestFirst()
    {
        Assert.Equal("Size on Disk", LibraryViewModel.SortLargestFirst);
    }

    [Fact]
    public void BackgroundMode_CanBeEnteredAndLeft_OnAThreadOfItsOwn()
    {
        Exception? error = null;
        var thread = new Thread(() =>
        {
            try { using (InstallSizeService.BackgroundIo()) { } }
            catch (Exception ex) { error = ex; }
        });
        thread.Start();
        thread.Join();
        Assert.Null(error);
    }
}
