using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using TrayTrigger.Services;
using TrayTrigger.ViewModels;

namespace TrayTrigger.Views;

/// <summary>Chooses the part of a picture a poster or banner shows (<see cref="ArtCrop"/>).</summary>
public partial class CropArtDialog : Window
{
    private const double StageWidth = 640, StageHeight = 380;

    private readonly BitmapSource _picture;
    private readonly string _path;
    private readonly double _shape;
    private readonly bool _banner;
    private readonly double _scale;
    // The frame's centre, in the picture's pixels.
    private Point _centre;
    private Vector _grab;
    private string? _result;

    internal CropArtDialog(BitmapSource picture, string path, bool banner)
    {
        InitializeComponent();
        WindowThemeService.PrepareForFirstShow(this);

        _picture = picture;
        _path = path;
        _banner = banner;
        _shape = banner ? ArtCrop.BannerShape : ArtCrop.PosterShape;
        Title = HeadingText.Text = banner ? "Adjust Banner Crop" : "Adjust Poster Crop";

        _scale = Math.Min(StageWidth / picture.PixelWidth, StageHeight / picture.PixelHeight);
        Stage.Width = Picture.Width = picture.PixelWidth * _scale;
        Stage.Height = Picture.Height = picture.PixelHeight * _scale;
        Picture.Source = picture;
        Reset();

        Loaded += (_, _) =>
        {
            WindowThemeService.CenterOverOwner(this);
            Activate();
            Stage.Focus();
        };
    }

    private Rect CurrentFrame => ArtCrop.Frame(_picture.PixelWidth, _picture.PixelHeight, _shape, ZoomSlider.Value, _centre.X, _centre.Y);

    // Where each shows a picture that was never cropped: a banner's top right (Game Details), a poster's middle.
    private void Reset()
    {
        _centre = _banner ? new Point(_picture.PixelWidth, 0) : new Point(_picture.PixelWidth / 2.0, _picture.PixelHeight / 2.0);
        ZoomSlider.Value = 1;
        Draw();
    }

    private void Draw()
    {
        var frame = CurrentFrame;
        _centre = new Point(frame.X + frame.Width / 2, frame.Y + frame.Height / 2);
        var shown = new Rect(frame.X * _scale, frame.Y * _scale, frame.Width * _scale, frame.Height * _scale);
        Canvas.SetLeft(FrameBox, shown.X);
        Canvas.SetTop(FrameBox, shown.Y);
        FrameBox.Width = shown.Width;
        FrameBox.Height = shown.Height;
        Shade.Data = new CombinedGeometry(GeometryCombineMode.Exclude, new RectangleGeometry(new Rect(0, 0, Stage.Width, Stage.Height)), new RectangleGeometry(shown));
    }

    private void OnStageDown(object sender, MouseButtonEventArgs e)
    {
        Stage.Focus();
        var at = e.GetPosition(Stage);
        var point = new Point(at.X / _scale, at.Y / _scale);
        // A press on the frame drags it from where it was taken hold of; one outside brings it there.
        _grab = CurrentFrame.Contains(point) ? _centre - point : default;
        Stage.CaptureMouse();
        MoveTo(point + _grab);
    }

    private void OnStageMove(object sender, MouseEventArgs e)
    {
        if (!Stage.IsMouseCaptured) return;
        var at = e.GetPosition(Stage);
        MoveTo(new Point(at.X / _scale, at.Y / _scale) + _grab);
    }

    private void OnStageUp(object sender, MouseButtonEventArgs e) => Stage.ReleaseMouseCapture();

    private void MoveTo(Point centre)
    {
        _centre = centre;
        Draw();
    }

    private void OnStageKey(object sender, KeyEventArgs e)
    {
        double step = 8 / _scale;
        switch (e.Key)
        {
            case Key.Left: MoveTo(new Point(_centre.X - step, _centre.Y)); break;
            case Key.Right: MoveTo(new Point(_centre.X + step, _centre.Y)); break;
            case Key.Up: MoveTo(new Point(_centre.X, _centre.Y - step)); break;
            case Key.Down: MoveTo(new Point(_centre.X, _centre.Y + step)); break;
            default: return;
        }
        e.Handled = true;
    }

    /// <summary>+ and - zoom whatever has the focus: the slider and the buttons take it from the picture.</summary>
    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (e.Handled) return;
        switch (e.Key)
        {
            case Key.Add or Key.OemPlus: ZoomSlider.Value += ZoomSlider.SmallChange; break;
            case Key.Subtract or Key.OemMinus: ZoomSlider.Value -= ZoomSlider.SmallChange; break;
            default: return;
        }
        e.Handled = true;
    }

    private void OnZoomChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (_picture != null) Draw();
    }

    private void OnResetClick(object sender, RoutedEventArgs e)
    {
        Reset();
        // Back to the picture, for the arrow keys.
        Stage.Focus();
    }

    private void OnUseClick(object sender, RoutedEventArgs e)
    {
        try
        {
            _result = ArtCrop.Save(_picture, CurrentFrame, _path, _banner ? 3840 : 1200);
            DialogResult = true;
        }
        catch (Exception ex)
        {
            LoggingService.Error("ArtCrop", $"Couldn't crop '{_path}'", ex);
            DialogHost.Current.ShowWarning(this, "Couldn't Crop the Picture", "That picture couldn't be cropped.", "The log has the details.");
        }
    }

    /// <summary>
    /// Asks which part of the picture at <paramref name="path"/> to keep. Returns the cropped file, or null when
    /// cancelled or the picture couldn't be read.
    /// </summary>
    /// <param name="owner">The window it was asked from; the main window when not given.</param>
    public static string? Show(string path, bool banner, Window? owner = null)
    {
        var picture = IconExtractorService.LoadBitmapSafely(path);
        if (picture == null) return null;
        var dialog = new CropArtDialog(picture, path, banner);
        if ((owner ?? WindowHelper.ActiveOwner()) is { } window) dialog.Owner = window;
        return dialog.ShowDialog() == true ? dialog._result : null;
    }
}
