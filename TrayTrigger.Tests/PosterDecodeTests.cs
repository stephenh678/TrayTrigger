using System.Windows.Media;
using System.Windows.Media.Imaging;
using TrayTrigger.Services;
using Xunit;
using static TrayTrigger.Tests.SourceTree;

namespace TrayTrigger.Tests;

/// <summary>
/// A card's poster is decoded as wide as the largest card draws it at Windows' scaling, at most 600, at most 368 on a
/// PC with 8 GB of memory or less, and never stretched.
/// </summary>
public class PosterDecodeTests
{
    private const long GB = 1024L * 1024;   // in KB

    [Theory]
    [InlineData(4 * GB, 368)]
    [InlineData(8 * GB, 368)]       // 8 GB still counts as short of memory
    [InlineData(12 * GB, 600)]
    [InlineData(16 * GB, 600)]
    [InlineData(64 * GB, 600)]
    [InlineData(0, 600)]            // unknown: the full width
    public void AtHighScaling_TheWidthFollowsTheMemoryInstalled(long kilobytes, int expected) =>
        Assert.Equal(expected, PosterDecode.WidthFor(kilobytes, 3.0));

    [Theory]
    [InlineData(1.0, 260)]
    [InlineData(1.25, 325)]
    [InlineData(1.5, 390)]
    [InlineData(1.75, 455)]
    [InlineData(2.0, 520)]
    [InlineData(2.5, 600)]          // capped at 600
    [InlineData(0, 600)]            // scaling unknown: the most the memory allows
    public void TheWidthFollowsWindowsScaling(double scale, int expected) =>
        Assert.Equal(expected, PosterDecode.WidthFor(16 * GB, scale));

    [Theory]
    [InlineData(1.0, 260)]
    [InlineData(1.5, 368)]          // short of memory: never past 368
    [InlineData(0, 368)]
    public void OnAPCShortOfMemory_368IsTheMost(double scale, int expected) =>
        Assert.Equal(expected, PosterDecode.WidthFor(8 * GB, scale));

    [Fact]
    public void TheLargestCard_IsExtraLargeHovered()
    {
        // 260 covers an Extra Large card (240) with its art zoomed 8% (Show details on hover) or lifted 5%; if any of
        // these grows, the width must follow.
        string cards = Read(@"Views\LibraryView.Cards.xaml");
        Assert.Contains("<sys:Double x:Key=\"PosterCardWidthExtraLarge\">240</sys:Double>", cards);
        Assert.Contains("To=\"1.08\"", cards);
        Assert.Contains("RenderTransform.ScaleX\" To=\"1.05\"", Read("App.xaml"));
        Assert.True(PosterDecode.LargestCardWidth >= Math.Ceiling(240 * 1.08));
    }

    [Fact]
    public void WithoutTheFirmwareFigure_WhatWindowsCanUseIsComparedAsItIs()
    {
        // An 8 GB PC can use a little under 8 GB: nothing is added to it, so it still counts as 8 GB or less.
        string source = Read(@"Services\PosterDecode.cs");
        Assert.Contains("return (long)(status.TotalPhys / 1024);", source);
        Assert.Equal(368, PosterDecode.WidthFor(7_900_000, 0));
    }

    [Fact]
    public void CardsDecodeAtThatWidth_WithoutStretching()
    {
        string card = Read(@"ViewModels\GameCardViewModel.cs");
        Assert.DoesNotContain("decodePixelWidth: 368", card);
        Assert.Contains("decodePixelWidth: PosterDecode.Width, asPoster: true", card);
        // Every poster load goes through the one helper.
        Assert.DoesNotContain("LoadBitmapSafely(Game.CoverImagePath", card);
    }

    [Fact]
    public void APosterStillBeingReadBack_IsDroppedByTheNextRelease()
    {
        string card = Read(@"ViewModels\GameCardViewModel.cs");
        // A release while a read-back is under way counts as a release, and the read-back applies only if none came since.
        Assert.Contains("if (_coverImage == null && !_coverReleased) return false;", card);
        Assert.Contains("release != _coverReleases", card);
        // And one still waiting its turn isn't read at all.
        Assert.Contains("return release == Volatile.Read(ref _coverReleases) ? LoadCover(path) : null;", card);
    }

    [Theory]
    [InlineData(600, 900, 260, 390)]    // a poster: by its width
    [InlineData(200, 300, 200, 300)]    // smaller than asked: its own size
    [InlineData(1600, 900, 462, 260)]   // wider than tall: by its height, so it fills the Showcase's upright tile
    [InlineData(400, 200, 400, 200)]    // and its own size when that is smaller
    [InlineData(500, 500, 260, 260)]
    public void APoster_IsSizedByItsShorterSide_AndNeverStretched(int width, int height, int expectedWidth, int expectedHeight)
    {
        string path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), $"tt-poster-{Guid.NewGuid():N}.png");
        try
        {
            var pixels = BitmapSource.Create(width, height, 96, 96, PixelFormats.Gray8, null, new byte[width * height], width);
            var encoder = new PngBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(pixels));
            using (var file = System.IO.File.Create(path)) encoder.Save(file);

            var poster = IconExtractorService.LoadBitmapSafely(path, decodePixelWidth: 260, asPoster: true);
            Assert.NotNull(poster);
            Assert.Equal(expectedWidth, poster.PixelWidth);
            Assert.Equal(expectedHeight, poster.PixelHeight);
        }
        finally
        {
            System.IO.File.Delete(path);
        }
    }

    [Fact]
    public void AWidePicture_FillsTheShowcaseTile()
    {
        // Sized by its height, that height has to cover the tallest tile the strip draws.
        Assert.Contains("double most = ViewModel.IsFullScreenLibrary ? 246 : 198;", Read(@"Views\LibraryView.xaml.cs"));
        Assert.True(PosterDecode.LargestCardWidth >= 246);
    }
}
