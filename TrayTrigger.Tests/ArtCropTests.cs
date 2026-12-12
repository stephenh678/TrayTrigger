using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using TrayTrigger.Services;
using TrayTrigger.Views;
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

    private static BitmapSource Flat(int width, int height, Color colour)
    {
        var pixels = new byte[width * height * 4];
        for (int i = 0; i < pixels.Length; i += 4)
            (pixels[i], pixels[i + 1], pixels[i + 2], pixels[i + 3]) = (colour.B, colour.G, colour.R, colour.A);
        return BitmapSource.Create(width, height, 96, 96, colour.A == 255 ? PixelFormats.Bgr32 : PixelFormats.Bgra32, null, pixels, width * 4);
    }

    [Theory]
    [InlineData("photo.jpg", 255, ".jpg")]
    [InlineData("photo.png", 255, ".png")]
    [InlineData("photo.webp", 255, ".png")]
    [InlineData("really-a-png.jpg", 0, ".png")]   // a JPEG would make what is see-through black
    public void ACrop_IsNoWiderThanAsked_AndKeepsWhatIsSeeThrough(string name, byte alpha, string ext)
    {
        var picture = Flat(1600, 900, Color.FromArgb(alpha, 40, 40, 200));
        string saved = ArtCrop.Save(picture, new Rect(0, 0, 600, 900), name, maxWidth: 300);
        try
        {
            Assert.Equal(ext, Path.GetExtension(saved));
            Assert.True(ArtCrop.IsStaged(saved));
            var crop = IconExtractorService.LoadBitmapSafely(saved)!;
            Assert.Equal((300, 450), (crop.PixelWidth, crop.PixelHeight));
            var pixel = new byte[4];
            new FormatConvertedBitmap(crop, PixelFormats.Bgra32, null, 0).CopyPixels(new Int32Rect(150, 225, 1, 1), pixel, 4, 0);
            Assert.Equal(alpha, pixel[3]);
        }
        finally { File.Delete(saved); }
    }

    [Theory]
    [InlineData("Bgr24")]
    [InlineData("Gray8")]
    [InlineData("Cmyk32")]
    public void AJpeg_StaysOne(string format)
    {
        var pixels = new FormatConvertedBitmap(Flat(1600, 900, Colors.SteelBlue), (PixelFormat)typeof(PixelFormats).GetProperty(format)!.GetValue(null)!, null, 0);
        var encoder = new JpegBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(pixels));
        string path = Path.Combine(ArtCrop.StagingFolder(), $"{Guid.NewGuid():N}.jpg");
        string? saved = null;
        try
        {
            using (var file = File.Create(path)) encoder.Save(file);
            saved = ArtCrop.Save(IconExtractorService.LoadBitmapSafely(path)!, new Rect(0, 0, 600, 900), path, maxWidth: 1200);
            Assert.Equal(".jpg", Path.GetExtension(saved));
        }
        finally
        {
            File.Delete(path);
            if (saved != null) File.Delete(saved);
        }
    }

    [Fact]
    public void AStagedPicture_IsClearedOnAnotherDay_ButNeverWhileTheAppThatMadeItRuns()
    {
        var now = new DateTime(2026, 12, 12, 12, 0, 0, DateTimeKind.Utc);
        // TrayTrigger has run for five days.
        var started = now.AddDays(-5);
        Assert.True(ArtCrop.IsFinishedWith(now.AddDays(-6), now, started));
        Assert.False(ArtCrop.IsFinishedWith(now.AddDays(-4), now, started));
        // Started an hour ago: what was made just before that can be another TrayTrigger's, so it is given its day.
        Assert.False(ArtCrop.IsFinishedWith(now.AddHours(-2), now, now.AddHours(-1)));
    }

    [Fact]
    public void PlusAndMinus_Zoom_WhileTheSliderHasTheFocus() => StartupSmokeTests.WithAppResources(_ =>
    {
        var dialog = new CropArtDialog(Flat(1600, 900, Colors.SteelBlue), "photo.png", banner: false);
        var slider = (Slider)dialog.FindName("ZoomSlider");
        // A hidden window to say the keys came from: the crop window itself isn't shown.
        using var source = new HwndSource(new HwndSourceParameters("keys") { WindowStyle = 0 });
        void Press(Key key) => slider.RaiseEvent(new KeyEventArgs(Keyboard.PrimaryDevice, source, 0, key) { RoutedEvent = Keyboard.KeyDownEvent });

        Press(Key.OemPlus);
        Press(Key.Add);
        Assert.Equal(1.1, slider.Value, 3);
        Press(Key.OemMinus);
        Assert.Equal(1.05, slider.Value, 3);
        dialog.Close();
    });
}
