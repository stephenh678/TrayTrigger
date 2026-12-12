using System;
using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace TrayTrigger.Services;

/// <summary>
/// Cropping a picture the player chose to a poster's or banner's shape. The cropped copy is what every view shows; the
/// uncropped one is kept beside it in Covers, to crop again.
/// </summary>
public static class ArtCrop
{
    /// <summary>A library card.</summary>
    public const double PosterShape = 600.0 / 900.0;

    /// <summary>Steam's hero banner.</summary>
    public const double BannerShape = 1920.0 / 620.0;

    /// <summary>Whether a picture of this size would be cut to fit <paramref name="shape"/> (width over height).</summary>
    public static bool NeedsCrop(int width, int height, double shape) =>
        width > 0 && height > 0 && Math.Abs((double)width / height / shape - 1) > 0.01;

    /// <summary>
    /// The part of a picture in the frame: the largest of the shape that fits, made smaller by <paramref name="zoom"/>
    /// (1 or more), centred as near (<paramref name="centreX"/>, <paramref name="centreY"/>) as the picture's edges allow.
    /// </summary>
    public static Rect Frame(double width, double height, double shape, double zoom, double centreX, double centreY)
    {
        double w = Math.Min(width, height * shape) / Math.Max(1, zoom);
        double h = w / shape;
        return new Rect(Math.Clamp(centreX - w / 2, 0, Math.Max(0, width - w)), Math.Clamp(centreY - h / 2, 0, Math.Max(0, height - h)), w, h);
    }

    private static string TempFolder => Path.Combine(Path.GetTempPath(), "TrayTriggerCrops");

    /// <summary>Writes <paramref name="frame"/> (in the picture's pixels) to a file of its own, no wider than <paramref name="maxWidth"/>.</summary>
    public static string Save(BitmapSource picture, Rect frame, string sourcePath, int maxWidth)
    {
        int x = Math.Clamp((int)Math.Round(frame.X), 0, picture.PixelWidth - 1);
        int y = Math.Clamp((int)Math.Round(frame.Y), 0, picture.PixelHeight - 1);
        var area = new Int32Rect(x, y,
            Math.Clamp((int)Math.Round(frame.Width), 1, picture.PixelWidth - x),
            Math.Clamp((int)Math.Round(frame.Height), 1, picture.PixelHeight - y));
        BitmapSource cropped = new CroppedBitmap(picture, area);
        if (area.Width > maxWidth)
        {
            double scale = (double)maxWidth / area.Width;
            cropped = new TransformedBitmap(cropped, new ScaleTransform(scale, scale));
        }

        bool jpeg = Path.GetExtension(sourcePath).ToLowerInvariant() is ".jpg" or ".jpeg";
        BitmapEncoder encoder = jpeg ? new JpegBitmapEncoder { QualityLevel = 95 } : new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(cropped));

        Directory.CreateDirectory(TempFolder);
        ClearOld();
        string path = Path.Combine(TempFolder, $"{Guid.NewGuid():N}{(jpeg ? ".jpg" : ".png")}");
        using var file = File.Create(path);
        encoder.Save(file);
        return path;
    }

    // Crops are copied into Covers on Save; what is left here from another day is finished with.
    private static void ClearOld()
    {
        foreach (string old in Directory.EnumerateFiles(TempFolder))
        {
            try
            {
                if (File.GetLastWriteTimeUtc(old) < DateTime.UtcNow.AddDays(-1)) File.Delete(old);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                LoggingService.Swallowed("ArtCrop", ex, "removing an old crop");
            }
        }
    }

    /// <summary>
    /// Keeps the uncropped picture in Covers as this game's ({Id}_{ticks}, which clean-up and backup know), and lets go
    /// of the one it replaces. <paramref name="source"/> null: there is no crop to go back from any more.
    /// </summary>
    public static string? KeepOriginal(string? source, string? previous, string coversDirectory, string gameId)
    {
        string? kept = null;
        if (source != null)
        {
            if (string.Equals(source, previous, StringComparison.OrdinalIgnoreCase)) return previous;
            try
            {
                Directory.CreateDirectory(coversDirectory);
                kept = Path.Combine(coversDirectory, $"{gameId}_{DateTime.UtcNow.Ticks}{Path.GetExtension(source)}");
                File.Copy(source, kept, overwrite: false);
            }
            catch (Exception ex)
            {
                LoggingService.Swallowed("ArtCrop", ex, "keeping the uncropped picture; it can be chosen again");
                kept = null;
            }
        }

        if (!string.IsNullOrWhiteSpace(previous) &&
            string.Equals(Path.GetDirectoryName(previous), Path.TrimEndingDirectorySeparator(coversDirectory), StringComparison.OrdinalIgnoreCase))
        {
            try { File.Delete(previous); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { LoggingService.Swallowed("ArtCrop", ex, "removing the uncropped picture this one replaced"); }
        }
        return kept;
    }
}
