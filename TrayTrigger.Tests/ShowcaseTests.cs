using System.IO;
using TrayTrigger.ViewModels;
using Xunit;

namespace TrayTrigger.Tests;

/// <summary>The Library's Showcase view: which games its strip shows, and the view setting that picks it.</summary>
public class ShowcaseTests
{
    [Fact]
    public void ARunningGame_ShowsPlaying_AboveItsNameAndOnItsStripPoster()
    {
        // As its card does in every other Library view.
        string xaml = TrayTrigger.Tests.SourceTree.Read(@"Views\LibraryView.xaml");
        Assert.Contains("Binding Library.Showcase.Current.IsPlaying", xaml);
        Assert.Contains("Text=\"{Binding Library.Showcase.Current.PlayingTagText}\"", xaml);
        int strip = xaml.IndexOf("x:Name=\"ShowcaseItems\"", StringComparison.Ordinal);
        int more = xaml.IndexOf("vm:ShowcaseMoreTile", strip, StringComparison.Ordinal);
        string tile = xaml[strip..more];
        Assert.Contains("<DataTrigger Binding=\"{Binding IsPlaying}\" Value=\"True\">", tile);
        Assert.Contains("Text=\"{Binding PlayingTagText}\"", tile);
        // Beside the chip in a DockPanel, so a long chip keeps to the room left in a narrow window.
        int row = xaml.LastIndexOf("<DockPanel", xaml.IndexOf("x:Name=\"ShowcaseMeta\"", StringComparison.Ordinal), StringComparison.Ordinal);
        Assert.Contains("<Border DockPanel.Dock=\"Left\"", xaml[row..xaml.IndexOf("x:Name=\"ShowcaseMeta\"", StringComparison.Ordinal)]);
        Assert.Contains("Binding Library.Showcase.Current.IsPlaying", xaml[row..xaml.IndexOf("x:Name=\"ShowcaseMeta\"", StringComparison.Ordinal)]);
    }

    private static readonly DateTime Now = new(2026, 12, 9, 12, 0, 0, DateTimeKind.Utc);

    private sealed record G(string Name, DateTime? Played);

    private static List<G> Games(int recent, int older, int never)
    {
        var list = new List<G>();
        for (int i = 0; i < recent; i++) list.Add(new($"r{i}", Now.AddDays(-1 - i)));
        for (int i = 0; i < older; i++) list.Add(new($"o{i}", Now.AddDays(-60 - i)));
        for (int i = 0; i < never; i++) list.Add(new($"n{i}", null));
        // The Library's own order (its sort) is not the played order.
        return list.OrderBy(g => g.Name, StringComparer.Ordinal).ToList();
    }

    private static (List<G> Shown, int LeftOut) Strip(List<G> games, bool fullScreen, bool cap) =>
        ShowcaseViewModel.StripFor(games, g => g.Played, recentFirst: fullScreen, cap: cap, Now);

    [Fact]
    public void InTheWindow_TheStripIsEveryGame_InTheLibrarysOrder()
    {
        var games = Games(recent: 3, older: 30, never: 5);
        var (shown, leftOut) = Strip(games, fullScreen: false, cap: false);
        Assert.Equal(games, shown);
        Assert.Equal(0, leftOut);
    }

    [Fact]
    public void InFullscreen_TheLastPlayedComeFirst_AndNeverPlayedKeepTheLibrarysOrderAtTheEnd()
    {
        var games = Games(recent: 2, older: 1, never: 2);
        var (shown, _) = Strip(games, fullScreen: true, cap: false);
        Assert.Equal(["r0", "r1", "o0", "n0", "n1"], shown.Select(g => g.Name));
    }

    [Fact]
    public void AllGamesInFullscreen_PlayedLately_TopsUpToTheMinimum_AndCountsTheRest()
    {
        var (shown, leftOut) = Strip(Games(recent: 3, older: 30, never: 5), fullScreen: true, cap: true);
        Assert.Equal(ShowcaseViewModel.MinRecent, shown.Count);
        Assert.Equal(38 - ShowcaseViewModel.MinRecent, leftOut);
        Assert.Equal(["r0", "r1", "r2"], shown.Take(3).Select(g => g.Name));
    }

    [Fact]
    public void AllGamesInFullscreen_ABusyMonth_ShowsAllPlayedLately_UpToTheMaximum()
    {
        Assert.Equal(15, Strip(Games(recent: 15, older: 30, never: 0), fullScreen: true, cap: true).Shown.Count);
        // Only days 1 to 30 count as lately; past the maximum the strip stops.
        var (shown, leftOut) = Strip(Games(recent: 29, older: 10, never: 0), fullScreen: true, cap: true);
        Assert.Equal(ShowcaseViewModel.MaxRecent, shown.Count);
        Assert.Equal(39 - ShowcaseViewModel.MaxRecent, leftOut);
    }

    [Fact]
    public void AllGamesInFullscreen_ASmallLibrary_LeavesNothingOut()
    {
        // A tile for a few more games is a worse way to reach them than the strip itself.
        var (shown, leftOut) = Strip(Games(recent: 1, older: 5, never: 5), fullScreen: true, cap: true);
        Assert.Equal(11, shown.Count);
        Assert.Equal(0, leftOut);
    }

    [Theory]
    [InlineData("Showcase", SettingsViewModel.ViewModeShowcase)]
    [InlineData("showcase", SettingsViewModel.ViewModeShowcase)]
    [InlineData("Extra Large", SettingsViewModel.ViewModeExtraLarge)]
    [InlineData("Details List", SettingsViewModel.ViewModeDetailsList)]
    [InlineData("", SettingsViewModel.ViewModePosterGrid)]
    public void TheViewSetting_KnowsShowcase(string saved, string expected) =>
        Assert.Equal(expected, SettingsViewModel.NormalizeViewMode(saved));

    [Fact]
    public void FullscreenMode_OpensInTheShowcase_AndItsGridGoesBack()
    {
        string source = File.ReadAllText(Path.Combine(RepoRoot(), "MainWindow.FullScreen.cs"));
        Assert.Contains("ShowViewModeFor(SettingsViewModel.ViewModeShowcase)", source);
        Assert.Contains("internal bool BackToShowcase()", source);
    }

    private static string RepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null && !File.Exists(Path.Combine(dir.FullName, "TrayTrigger.csproj"))) dir = dir.Parent;
        return dir?.FullName ?? throw new DirectoryNotFoundException("TrayTrigger.csproj");
    }
}
