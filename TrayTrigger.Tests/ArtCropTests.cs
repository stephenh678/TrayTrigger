using TrayTrigger.Services;
using Xunit;

namespace TrayTrigger.Tests;

public class ArtCropTests
{
    [Fact]
    public void OnlyAPictureOfAnotherShape_NeedsCropping()
    {
        Assert.False(ArtCrop.NeedsCrop(600, 900, ArtCrop.PosterShape));
        Assert.True(ArtCrop.NeedsCrop(1920, 1080, ArtCrop.PosterShape));
        Assert.True(ArtCrop.NeedsCrop(1920, 1080, ArtCrop.BannerShape));
    }

    [Fact]
    public void TheFrame_IsTheLargestThatFits_AndStaysInThePicture()
    {
        var frame = ArtCrop.Frame(1200, 900, ArtCrop.PosterShape, 1, 5000, 450);
        Assert.Equal(600, frame.Width, 3);
        Assert.Equal(900, frame.Height, 3);
        Assert.Equal(600, frame.X, 3);
        Assert.Equal(0, frame.Y, 3);
    }

    [Fact]
    public void Zoom_MakesTheFrameSmaller()
    {
        var frame = ArtCrop.Frame(1200, 900, ArtCrop.PosterShape, 2, 600, 450);
        Assert.Equal(300, frame.Width, 3);
        Assert.Equal(450, frame.X, 3);
    }
}
