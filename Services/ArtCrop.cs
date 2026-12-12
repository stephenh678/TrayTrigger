using System;
using System.IO;
using System.Linq;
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

    private static readonly string Staging = Path.Combine(Path.GetTempPath(), "TrayTriggerCrops");

    /// <summary>
    /// The folder where what Edit Game's Save copies into Covers waits: a crop, and a poster found by name. Made ready to
    /// write to, with what another day left there cleared.
    /// </summary>
    public static string StagingFolder()
    {
        Directory.CreateDirectory(Staging);
        ClearOld();
        return Staging;
    }

    /// <summary>Whether a picture waits in <see cref="StagingFolder"/>, so has to be copied to be kept.</summary>
    public static bool IsStaged(string path) => string.Equals(Path.GetDirectoryName(path), Staging, StringComparison.OrdinalIgnoreCase);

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

        // A JPEG stays one; it loads in one of these two formats. Another kind of picture under a .jpg name can have parts
        // you can see through, which a JPEG would turn black.
        bool jpeg = Path.GetExtension(sourcePath).ToLowerInvariant() is ".jpg" or ".jpeg"
            && (picture.Format == PixelFormats.Bgr32 || picture.Format == PixelFormats.Gray8);
        BitmapEncoder encoder = jpeg ? new JpegBitmapEncoder { QualityLevel = 95 } : new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(cropped));

        string path = Path.Combine(StagingFolder(), $"{Guid.NewGuid():N}{(jpeg ? ".jpg" : ".png")}");
        using var file = File.Create(path);
        encoder.Save(file);
        return path;
    }

    // Set before the first picture of this run is written there. A minute early, as a file's time can lag the clock.
    private static readonly DateTime ThisRunUtc = DateTime.UtcNow.AddMinutes(-1);

    /// <summary>
    /// Whether a staged picture written then is finished with. One left from another day is; but not one of this run's,
    /// however old, as TrayTrigger runs for days and Edit Game may still hold it unsaved.
    /// </summary>
    internal static bool IsFinishedWith(DateTime writtenUtc, DateTime nowUtc, DateTime thisRunUtc) =>
        writtenUtc < thisRunUtc && writtenUtc < nowUtc.AddDays(-1);

    private static void ClearOld()
    {
        foreach (string old in Directory.EnumerateFiles(Staging))
        {
            try
            {
                if (IsFinishedWith(File.GetLastWriteTimeUtc(old), DateTime.UtcNow, ThisRunUtc)) File.Delete(old);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                LoggingService.Swallowed("ArtCrop", ex, "removing an old crop");
            }
        }
    }

    /// <summary>
    /// Keeps the uncropped picture in Covers as this game's ({Id}_{ticks}, which clean-up and backup know). Called before
    /// the poster or banner is written, as the picture can be the very file about to be written over. The original it
    /// replaces is let go once that has worked (<see cref="LetGo"/>).
    /// </summary>
    /// <returns>
    /// Where it is kept: <paramref name="previous"/> when it is that one already. Null when <paramref name="source"/> is
    /// (there is no crop to go back from), or when it couldn't be copied.
    /// </returns>
    public static string? KeepOriginal(string? source, string? previous, string coversDirectory, string gameId)
    {
        if (source == null) return null;
        if (string.Equals(source, previous, StringComparison.OrdinalIgnoreCase)) return previous;
        try
        {
            Directory.CreateDirectory(coversDirectory);
            string kept = Path.Combine(coversDirectory, $"{gameId}_{DateTime.UtcNow.Ticks}{Path.GetExtension(source)}");
            File.Copy(source, kept, overwrite: false);
            return kept;
        }
        catch (Exception ex)
        {
            LoggingService.Swallowed("ArtCrop", ex, "keeping the uncropped picture; it can be chosen again");
            return null;
        }
    }

    /// <summary>
    /// Deletes a picture Covers held for a game that another has replaced. One outside Covers is the player's own file and
    /// is never touched, nor is one the game still uses (<paramref name="inUse"/>).
    /// </summary>
    public static void LetGo(string? path, string coversDirectory, params string?[] inUse)
    {
        if (string.IsNullOrWhiteSpace(path) || inUse.Contains(path, StringComparer.OrdinalIgnoreCase)
            || !string.Equals(Path.GetDirectoryName(path), Path.TrimEndingDirectorySeparator(coversDirectory), StringComparison.OrdinalIgnoreCase))
            return;
        try { File.Delete(path); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { LoggingService.Swallowed("ArtCrop", ex, "removing a picture another one replaced"); }
    }
}
