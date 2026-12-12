using System;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;

namespace TrayTrigger.Views;

/// <summary>What a side panel tells its <see cref="SidePanelHost"/>.</summary>
/// <param name="DefaultWidth">The width it opens at in Fullscreen mode, and the most the Desktop window opens it at.</param>
/// <param name="MinWidth">Narrower and its content doesn't read.</param>
/// <param name="OpenInPlace">It follows LT/RT from the one before or after: already in place, with no slide.</param>
/// <param name="WaitUntilFilledIn">Until what it shows is in, so it doesn't fill in as it slides (kept short).</param>
/// <param name="FocusFirst">Puts focus on its first button (Play, Launch).</param>
/// <param name="SavedWidth">The width the Desktop window's panel was last dragged to, or null.</param>
/// <param name="SaveWidth">Keeps a width dragged to, for next time.</param>
/// <param name="TakesArrows">Something open in it takes the arrow keys itself (a viewer): Left doesn't close it then.</param>
/// <param name="ResizeName">What Narrator calls the edge that resizes it.</param>
internal sealed record SidePanelOptions(
    double DefaultWidth,
    double MinWidth,
    bool OpenInPlace,
    Func<Task> WaitUntilFilledIn,
    Action FocusFirst,
    Func<double?> SavedWidth,
    Action<double> SaveWidth,
    Func<bool> TakesArrows,
    string ResizeName);

/// <summary>A window shown as a side panel: Game Details, Edit Tool. The controller's LT/RT step it; Left at its edge closes it.</summary>
internal interface ISidePanel
{
    /// <summary>Shown as the side panel (not as a dialog).</summary>
    bool IsSidePanel { get; }

    /// <summary>Whether there is one before (-1) or after (1) to step to.</summary>
    bool CanStep(int direction);

    /// <summary>LT (-1) or RT (1): the one before or after, in place.</summary>
    void Step(int direction);

    void Close();
}

/// <summary>
/// A window as a side panel over Fullscreen mode or a Showcase view: it slides in from the right, the full height of the
/// page, with the page dimmed on the left. Left at its left edge, B, Esc or a click on the page beside it slides it away.
/// The Desktop window's panel drags wider or narrower by its left edge. Game Details and Edit Tool both use it, so they
/// open, close and move the same way.
/// </summary>
internal sealed class SidePanelHost
{
    private const double SlideMs = 340, SlideOutMs = 220;

    /// <summary>The side panel's width in Fullscreen mode, and the most it opens at in the Desktop window: Game Details' and Edit Tool's alike.</summary>
    internal const double PanelWidth = 960;

    private readonly Window _panel;
    private readonly MainWindow _over;
    private readonly SidePanelOptions _options;
    private double _maxPanelWidth;
    private double _panelEdge;
    private bool _slidOut;
    // The slide in has begun: until then the panel is in place but unseen, and closing it needs no slide.
    private bool _slideStarted;
    private bool _closed;
    // When it opened: a click beside it within the double-click time is the second click of the one that opened it.
    private readonly long _openedAt = Environment.TickCount64;
    // The sheet on the main window under the panel, for as long as it is open: its shadow and rim, and its offset. While it
    // slides, the panel's picture is on the sheet, and which slide it is (a slide out can take over from a slide in).
    private Grid? _sheet;
    private TranslateTransform? _shift;
    private System.Windows.Controls.Image? _picture;
    private int _slideRun;
    // Clipped away and cloaked (SetShown): waiting to slide in, or its picture sliding.
    private bool _hidden;
    // The inset, and the panel's size, in whole screen pixels: the window and its sheet line up exactly at any scale.
    private double _scale = 1;
    // The line round it, in whole screen pixels. The sheet draws it, and the window is cut to just inside it.
    private int _line = 1;

    // A floating sheet: in from the page's top, right and bottom, its corners rounded, with its shadow on the dimmed page.
    private const double Inset = 10, ShadowReach = 48;
    // Its corners (RadiusWindow), the one radius for the sheet, the window's region and the picture's clip.
    private readonly double _corner = TrayTrigger.Services.AppShapes.Radius("RadiusWindow").TopLeft;

    /// <summary>Sets <paramref name="panel"/> up as the side panel. Call it after the panel's own Closing handlers (a prompt to save).</summary>
    internal SidePanelHost(Window panel, MainWindow over, SidePanelOptions options)
    {
        _panel = panel;
        _over = over;
        _options = options;
        panel.WindowStyle = WindowStyle.None;
        panel.ResizeMode = ResizeMode.NoResize;
        panel.WindowStartupLocation = WindowStartupLocation.Manual;
        panel.ShowInTaskbar = false;
        panel.MinWidth = panel.MinHeight = 0;
        // Room for the line all round (Place sets how wide): the window is cut away there (SetShown), and the sheet's rim under it shows.
        panel.SetResourceReference(Window.BorderBrushProperty, "BrushBorderStrong");
        over.PanelOpened(panel, fadeIn: SlidesIn, takesClickBeside: TakesClickBeside);
        // Unseen until it slides in: it stays cloaked after its first frame, until SetShown(true) shows it.
        if (SlidesIn) TrayTrigger.Services.WindowThemeService.HoldCloak(panel);
        if (!over.IsFullScreen) AddResizeGrip();

        panel.SourceInitialized += (_, _) =>
        {
            Place();
            // Windows would paint each strip the slide uncovers white before the page is drawn on it: it is left to WPF.
            HwndSource.FromHwnd(new WindowInteropHelper(panel).Handle)?.AddHook(KeepBackgroundUnpainted);
            // The sheet draws its shadow and rim, sliding or not; Windows 11 adds none of its own to change as the window shows.
            TrayTrigger.Services.WindowThemeService.DrawNoFrame(panel);
            // Its sheet under it, off to the right while it waits to slide in.
            AddSheet(offstage: SlidesIn);
            // In place, but unseen, until it has drawn and filled in; then its picture glides in and the page behind dims with it.
            SetShown(!SlidesIn);
        };
        // Dragged wider or narrower, or full screen for a screenshot or trailer and back: its shape again, to suit.
        void Reshape()
        {
            if (!_hidden && new WindowInteropHelper(panel).Handle != IntPtr.Zero) SetShown(true);
        }
        panel.SizeChanged += (_, _) => Reshape();
        panel.StateChanged += (_, _) => Reshape();
        panel.ContentRendered += async (_, _) =>
        {
            options.FocusFirst();
            if (!SlidesIn) return;
            await WaitBrieflyAsync();
            // Closed, or closing, while it filled in: it was never seen, so it doesn't slide in.
            if (_closed || _slidOut) return;
            _slideStarted = true;
            _over.FadeDim(toOn: true, SlideMs);
            Slide(opening: true, () => { });
        };
        panel.Closing += (_, e) =>
        {
            if (e.Cancel || _slidOut || !Animates || panel.Dispatcher.HasShutdownStarted) return;
            _slidOut = true;
            // Still unseen (it was filling in), or full screen for a screenshot or trailer (a picture of that wouldn't fit
            // the sheet): it closes at once, with no slide.
            if ((SlidesIn && !_slideStarted) || panel.WindowState != WindowState.Normal) return;
            e.Cancel = true;
            _ = SlideOutAsync();
        };
        panel.Closed += (_, _) =>
        {
            _closed = true;
            RemoveSheet();
        };
        // Left with nothing further left (the panel's left edge): close, as B does. On a button or a link (which never use
        // Left themselves) before a scrolling page takes the key, as it would to scroll sideways; on anything else only when
        // nothing used the key. Not in a viewer, where Left steps back.
        panel.PreviewKeyDown += (_, e) =>
        {
            if (!IsLeftAlone(e) || Keyboard.FocusedElement is not (ButtonBase or Hyperlink) || options.TakesArrows()) return;
            var focused = (DependencyObject)Keyboard.FocusedElement;
            if (GamepadNavigator.GetTakesArrows(focused) || HasFocusableLeftOf(focused)) return;
            e.Handled = true;
            panel.Close();
        };
        panel.KeyDown += (_, e) =>
        {
            if (!IsLeftAlone(e) || (Keyboard.FocusedElement is DependencyObject focused && HasFocusableLeftOf(focused))) return;
            e.Handled = true;
            panel.Close();
        };
    }

    /// <summary>
    /// LT/RT: closes it at once for the one before or after. Not while it closes (B, then LT or RT), nor when there is none
    /// that way. <paramref name="request"/> notes the step; <paramref name="undo"/> takes it back if a prompt to save kept it open.
    /// </summary>
    internal void Step(bool canStep, Action request, Action undo)
    {
        if (_slidOut || _closed || !canStep) return;
        request();
        _slidOut = true;
        _panel.Close();
        if (_panel.IsLoaded && _panel.IsVisible)
        {
            undo();
            _slidOut = false;
        }
    }

    private static bool IsLeftAlone(KeyEventArgs e) => !e.Handled && e.Key == Key.Left && Keyboard.Modifiers == ModifierKeys.None;

    /// <summary>Something in the panel Left would move focus on to from <paramref name="focused"/>, a control or a link in text.</summary>
    private bool HasFocusableLeftOf(DependencyObject focused) =>
        GamepadNavigator.PredictFocus(focused, FocusNavigationDirection.Left) is { } next && next != _panel && Window.GetWindow(next) == _panel;

    /// <summary>
    /// A click on the page beside the panel closes it once the panel is on screen, but not the second click of a
    /// double-click that opened it (a click on the one already picked opens it on the first). Not while its picture
    /// stands in for it, sliding in or out: the panel's own window is clipped away then, so a click on the picture would
    /// land beside it.
    /// </summary>
    private bool TakesClickBeside() => (!SlidesIn || _slideStarted) && _picture == null && Environment.TickCount64 - _openedAt > GetDoubleClickTime();

    [DllImport("user32.dll")]
    private static extern uint GetDoubleClickTime();

    private const int WmEraseBackground = 0x0014;

    private static IntPtr KeepBackgroundUnpainted(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg != WmEraseBackground) return IntPtr.Zero;
        handled = true;
        return new IntPtr(1);
    }

    /// <summary>
    /// What it shows is in, or a moment has passed; then what arrived is laid out and drawn, for the picture that slides in
    /// (<see cref="Slide"/>), and the panel's own frame is on screen, still clipped away, ready to take over from the
    /// picture when it arrives.
    /// </summary>
    private async Task WaitBrieflyAsync()
    {
        var wait = _options.WaitUntilFilledIn();
        await Task.WhenAny(wait, Task.Delay(500));
        await _panel.Dispatcher.InvokeAsync(() => { }, System.Windows.Threading.DispatcherPriority.Background);
        if (!_closed) await NextFramesAsync();
    }

    /// <summary>
    /// Two frames on: what was just changed has been drawn and handed to the screen. Not a forced flush of WPF's render
    /// thread (MediaContext.CompleteRender), which, called while the dim and the slide animate, can leave WPF waiting
    /// for a frame that never comes: it draws nothing more, and the window looks hung. Never longer than 150 ms.
    /// </summary>
    private static Task NextFramesAsync()
    {
        var done = new TaskCompletionSource();
        int frames = 0;
        void OnRendering(object? sender, EventArgs e)
        {
            if (++frames < 2) return;
            CompositionTarget.Rendering -= OnRendering;
            done.TrySetResult();
        }
        CompositionTarget.Rendering += OnRendering;
        return Task.WhenAny(done.Task, Task.Delay(150)).ContinueWith(_ => CompositionTarget.Rendering -= OnRendering,
            TaskScheduler.FromCurrentSynchronizationContext());
    }

    /// <summary>Windows' animations are on: the panel slides out when it closes.</summary>
    private static bool Animates => SystemParameters.ClientAreaAnimation;

    /// <summary>It slides in: not when it follows LT/RT from the one before or after, which opens it already in place.</summary>
    private bool SlidesIn => Animates && !_options.OpenInPlace;

    /// <summary>
    /// The right of the window, the full height inside it less the sheet's inset all round: up to the panel's own width,
    /// and never more than 85% of the window.
    /// </summary>
    private void Place()
    {
        if (_over.Content is not FrameworkElement page) return;
        var source = PresentationSource.FromVisual(_over);
        var fromDevice = source?.CompositionTarget?.TransformFromDevice ?? Matrix.Identity;
        var topLeft = fromDevice.Transform(page.PointToScreen(new Point(0, 0)));
        _scale = VisualTreeHelper.GetDpi(_over).DpiScaleX;
        _line = LineAt(_scale);
        _panel.BorderThickness = new Thickness(_line / _scale);
        _maxPanelWidth = Math.Max(_options.MinWidth, Math.Round(page.ActualWidth * 0.85));
        // Fullscreen mode: up to the panel's own width. The Desktop window: half the window, or the width last dragged to.
        _panel.Width = Snap(_over.IsFullScreen
            ? Math.Min(_options.DefaultWidth, _maxPanelWidth)
            : Math.Clamp(_options.SavedWidth() ?? Math.Clamp(Math.Round(page.ActualWidth * 0.5), _options.MinWidth, _options.DefaultWidth), _options.MinWidth, _maxPanelWidth));
        _panel.Height = Math.Max(0, page.ActualHeight - 2 * SnappedInset);
        _panelEdge = topLeft.X + page.ActualWidth - SnappedInset;
        _panel.Left = _panelEdge - _panel.Width;
        _panel.Top = topLeft.Y + SnappedInset;
    }

    /// <summary>The nearest whole number of screen pixels, in DIPs.</summary>
    private double Snap(double dips) => Math.Round(dips * _scale) / _scale;

    private double SnappedInset => Snap(Inset);

    /// <summary>
    /// The Desktop window's panel: its left edge drags to make it wider or narrower, its right edge staying on the
    /// window's. The width is kept for next time.
    /// </summary>
    private void AddResizeGrip()
    {
        if (_panel.Content is not UIElement page) return;
        var grip = NewResizeGrip(_options.ResizeName);
        grip.DragDelta += (_, e) =>
        {
            double width = Snap(Math.Clamp(Math.Round(_panel.Width - e.HorizontalChange), _options.MinWidth, _maxPanelWidth));
            if (width == _panel.Width) return;
            _panel.Left = _panelEdge - width;
            _panel.Width = width;
            PositionSheet();
            _options.SaveWidth(width);
        };
        var host = new System.Windows.Controls.Grid();
        _panel.Content = null;
        host.Children.Add(page);
        host.Children.Add(grip);
        _panel.Content = host;
    }

    /// <summary>The panel's left edge as a drag handle: unseen, 6 wide, the left-right resize pointer over it.</summary>
    internal static Thumb NewResizeGrip(string name)
    {
        // The look is set up in full before it becomes the template: WPF locks a template's parts once it is in use.
        var look = new FrameworkElementFactory(typeof(System.Windows.Controls.Border));
        look.SetValue(System.Windows.Controls.Border.BackgroundProperty, Brushes.Transparent);
        var grip = new Thumb
        {
            Width = 6,
            HorizontalAlignment = HorizontalAlignment.Left,
            Cursor = Cursors.SizeWE,
            Focusable = false,
            Template = new System.Windows.Controls.ControlTemplate(typeof(Thumb)) { VisualTree = look },
        };
        System.Windows.Automation.AutomationProperties.SetName(grip, name);
        return grip;
    }

    /// <summary>
    /// The slide is drawn by the window underneath, not by the panel's own window: on its sheet, a picture of the panel
    /// glides in over the dimmed page on the main window's own animation clock, and the real panel, already drawn and in
    /// place but clipped away, appears over it once it has arrived. (Moving or re-clipping the panel's window each frame
    /// is choppy, and the strips it uncovers show white until its frame catches up.) The sheet's shadow stays under the
    /// panel while it is open. Closing, the picture takes the panel's place, the panel is clipped away, and the sheet
    /// glides out before the window closes. Closed while it slides in, it slides back out from where it had got to.
    /// </summary>
    private void Slide(bool opening, Action done)
    {
        if (_sheet == null || _shift == null) AddSheet(offstage: opening);
        var shift = _shift;
        if (_picture == null && Picture() is { } picture)
        {
            _picture = picture;
            // Over the rim, as the window is.
            _sheet!.Children.Add(picture);
        }
        if (_picture == null || shift == null)
        {
            // Nothing to slide: it is where it ends up at once.
            shift?.BeginAnimation(TranslateTransform.XProperty, null);
            if (shift != null) shift.X = opening ? 0 : Offstage;
            SetShown(opening);
            done();
            return;
        }
        int run = ++_slideRun;
        double offstage = Offstage;
        double from = shift.X, to = opening ? 0 : offstage;
        double ms = opening ? SlideMs : Math.Max(1, SlideOutMs * (to - from) / Math.Max(1, offstage));
        var glide = new DoubleAnimation(from, to, TimeSpan.FromMilliseconds(ms))
        {
            EasingFunction = opening ? new QuinticEase { EasingMode = EasingMode.EaseOut } : new CubicEase { EasingMode = EasingMode.EaseIn },
        };
        glide.Completed += async (_, _) =>
        {
            // Overtaken by a slide out: that one finishes.
            if (run != _slideRun) return;
            if (opening)
            {
                // The real panel over the picture, then the picture goes once the panel is on screen; the sheet's shadow stays.
                SetShown(true);
                await NextFramesAsync();
            }
            if (run != _slideRun) return;
            RemovePicture();
            done();
        };
        shift.BeginAnimation(TranslateTransform.XProperty, glide);
    }

    /// <summary>B, Esc, Left, a click beside it: the picture takes the panel's place, then glides out, and the window closes.</summary>
    private async Task SlideOutAsync()
    {
        _over.FadeDim(toOn: false, SlideOutMs);
        // Still sliding in, the panel is still clipped away and its picture turns back from where it is; otherwise a
        // picture takes the panel's place on its sheet first.
        if (_picture == null)
        {
            if (_sheet == null || Picture() is not { } picture)
            {
                _panel.Close();
                return;
            }
            _picture = picture;
            _sheet.Children.Add(picture);
            // On screen under the panel before the panel goes, so nothing shows through in between.
            await NextFramesAsync();
            // Closed another way meanwhile (B again goes straight through): it is gone, and its sheet with it.
            if (_closed) return;
        }
        // The panel away (it may just have appeared over the picture as the slide in finished), the picture in its place.
        SetShown(false);
        Slide(opening: false, () => _panel.Dispatcher.BeginInvoke(new Action(_panel.Close)));
    }

    /// <summary>Far enough right that the sheet, shadow and all, is past the page's edge.</summary>
    private double Offstage => _panel.Width + Inset + ShadowReach;

    /// <summary>
    /// The sheet under the panel on the main window, its size and place: a rounded surface casting the shadow, the line
    /// round it, which shows where the window's shape is cut away, and the panel's picture over them while it slides.
    /// </summary>
    private void AddSheet(bool offstage)
    {
        if (_sheet != null) return;
        var surface = new Border
        {
            Effect = new System.Windows.Media.Effects.DropShadowEffect { BlurRadius = 36, ShadowDepth = 8, Direction = 270, Opacity = 0.55 },
        };
        surface.SetResourceReference(Border.BackgroundProperty, "BrushSurface");
        surface.SetResourceReference(Border.CornerRadiusProperty, "RadiusWindow");
        // Its shadow drawn once and moved as a picture: a blur this size drawn again on every frame of the slide drops frames.
        var shadow = new Grid { CacheMode = new BitmapCache() };
        shadow.Children.Add(surface);
        var rim = new Border { BorderThickness = new Thickness(_line / _scale) };
        rim.SetResourceReference(Border.CornerRadiusProperty, "RadiusWindow");
        rim.SetResourceReference(Border.BorderBrushProperty, "BrushBorderStrong");
        _shift = new TranslateTransform(offstage ? Offstage : 0, 0);
        _sheet = new Grid { IsHitTestVisible = false, RenderTransform = _shift };
        _sheet.Children.Add(shadow);
        _sheet.Children.Add(rim);
        _over.PanelSlideLayer.Children.Add(_sheet);
        PositionSheet();
    }

    /// <summary>Where the panel is, in the page's own terms (the slide layer covers the page).</summary>
    private void PositionSheet()
    {
        if (_sheet == null || _over.Content is not FrameworkElement page) return;
        _sheet.Width = _panel.Width;
        _sheet.Height = _panel.Height;
        Canvas.SetLeft(_sheet, page.ActualWidth - SnappedInset - _panel.Width);
        Canvas.SetTop(_sheet, SnappedInset);
    }

    /// <summary>The panel as it looks now, as a picture the main window can move: its window's own size, pixels and shape.</summary>
    private System.Windows.Controls.Image? Picture()
    {
        if (VisualTreeHelper.GetChildrenCount(_panel) == 0 || VisualTreeHelper.GetChild(_panel, 0) is not Visual root) return null;
        double width = _panel.ActualWidth > 0 ? _panel.ActualWidth : _panel.Width, height = _panel.ActualHeight > 0 ? _panel.ActualHeight : _panel.Height;
        if (width <= 0 || height <= 0) return null;
        var dpi = VisualTreeHelper.GetDpi(_panel);
        var bitmap = new RenderTargetBitmap((int)Math.Ceiling(width * dpi.DpiScaleX), (int)Math.Ceiling(height * dpi.DpiScaleY),
            dpi.PixelsPerInchX, dpi.PixelsPerInchY, PixelFormats.Pbgra32);
        bitmap.Render(root);
        bitmap.Freeze();
        var toDevice = PresentationSource.FromVisual(_panel)?.CompositionTarget?.TransformToDevice ?? Matrix.Identity;
        return new System.Windows.Controls.Image
        {
            Source = bitmap, Width = width, Height = height, Stretch = Stretch.Fill, IsHitTestVisible = false,
            Clip = WindowShape(width, height, toDevice),
        };
    }

    /// <summary>The picture off the sheet: the real panel is on screen over it (or gone).</summary>
    private void RemovePicture()
    {
        if (_picture == null) return;
        _sheet?.Children.Remove(_picture);
        _picture = null;
    }

    /// <summary>The panel has closed: its sheet goes from the main window.</summary>
    private void RemoveSheet()
    {
        _shift?.BeginAnimation(TranslateTransform.XProperty, null);
        if (_sheet != null) _over.PanelSlideLayer.Children.Remove(_sheet);
        _sheet = null;
        _shift = null;
        _picture = null;
    }

    /// <summary>
    /// Shows the window, cut to just inside the sheet's rim (which shows round it, its curves smooth), or the whole of it while it is maximized (a screenshot or trailer full screen); or hides it, clipped away
    /// and cloaked.
    /// </summary>
    private void SetShown(bool shown)
    {
        var hwnd = new WindowInteropHelper(_panel).Handle;
        if (hwnd == IntPtr.Zero) return;
        if (!shown)
        {
            _hidden = true;
            TrayTrigger.Services.WindowThemeService.Cloak(_panel, hidden: true);
            // The system owns the region once it is set; it is not deleted here.
            SetWindowRgn(hwnd, CreateRectRgn(0, 0, 0, 0), true);
            return;
        }
        if (_panel.WindowState != WindowState.Normal)
        {
            SetWindowRgn(hwnd, IntPtr.Zero, true);
        }
        else
        {
            var toDevice = PresentationSource.FromVisual(_panel)?.CompositionTarget?.TransformToDevice ?? Matrix.Identity;
            double width = _panel.ActualWidth > 0 ? _panel.ActualWidth : _panel.Width, height = _panel.ActualHeight > 0 ? _panel.ActualHeight : _panel.Height;
            SetWindowRgn(hwnd, WindowRegion(width, height, toDevice), true);
        }
        if (!_hidden) return;
        _hidden = false;
        TrayTrigger.Services.WindowThemeService.Cloak(_panel, hidden: false);
    }

    /// <summary>The line's width in screen pixels at a display scale: a whole number, so it is as sharp as the window's edge beside it.</summary>
    internal static int LineAt(double scale) => Math.Max(1, (int)Math.Round(scale, MidpointRounding.AwayFromZero));

    /// <summary>The window's shape at this size, in screen pixels (<see cref="ShapeInside"/>).</summary>
    private IntPtr WindowRegion(double width, double height, Matrix toDevice)
    {
        int right = (int)Math.Round(width * toDevice.M11), bottom = (int)Math.Round(height * toDevice.M22);
        return ShapeInside(right, bottom, _corner * toDevice.M11, _line);
    }

    /// <summary>
    /// What is inside a rounded outline <paramref name="line"/> pixels wide, its corners following the outline's inner
    /// curve. Windows cuts a window in whole pixels, with no smoothing: cut along the outer curve instead, the window
    /// covers the outline at every corner and breaks it.
    /// </summary>
    internal static IntPtr ShapeInside(int width, int height, double corner, int line)
    {
        // A Border's corner radius is that of its line's middle: the inner curve is half the line less.
        int round = (int)Math.Round(2 * corner - line);
        // GDI leaves a rounded region's right and bottom edges out: one more each way reaches them. Not a square one's.
        return round > 0
            ? CreateRoundRectRgn(line, line, width - line + 1, height - line + 1, round, round)
            : CreateRectRgn(line, line, width - line, height - line);
    }

    /// <summary>
    /// The window's shape (<see cref="WindowRegion"/>), pixel for pixel, as a clip for its picture: the picture is cut
    /// exactly as the window is, so nothing at its corners changes as one takes over from the other.
    /// </summary>
    private Geometry WindowShape(double width, double height, Matrix toDevice)
    {
        var region = WindowRegion(width, height, toDevice);
        Geometry? shape = null;
        if (region != IntPtr.Zero)
        {
            try
            {
                shape = RegionGeometry(region, toDevice);
            }
            finally
            {
                DeleteObject(region);
            }
        }
        return shape ?? new RectangleGeometry(new Rect(0, 0, width, height));
    }

    /// <summary>A region's rectangles, from screen pixels to DIPs; null if Windows won't give them.</summary>
    private static Geometry? RegionGeometry(IntPtr region, Matrix toDevice)
    {
        uint size = GetRegionData(region, 0, IntPtr.Zero);
        if (size == 0) return null;
        var data = Marshal.AllocHGlobal((int)size);
        try
        {
            if (GetRegionData(region, size, data) == 0) return null;
            // RGNDATAHEADER: dwSize, iType, nCount, nRgnSize, rcBound; then nCount RECTs of left, top, right, bottom.
            int header = Marshal.ReadInt32(data, 0), count = Marshal.ReadInt32(data, 8);
            var shape = new GeometryGroup();
            for (int i = 0; i < count; i++)
            {
                int at = header + i * 16;
                int left = Marshal.ReadInt32(data, at), top = Marshal.ReadInt32(data, at + 4);
                int right = Marshal.ReadInt32(data, at + 8), bottom = Marshal.ReadInt32(data, at + 12);
                shape.Children.Add(new RectangleGeometry(new Rect(left / toDevice.M11, top / toDevice.M22,
                    (right - left) / toDevice.M11, (bottom - top) / toDevice.M22)));
            }
            shape.Freeze();
            return shape;
        }
        finally
        {
            Marshal.FreeHGlobal(data);
        }
    }

    [DllImport("gdi32.dll")]
    private static extern IntPtr CreateRectRgn(int left, int top, int right, int bottom);

    [DllImport("gdi32.dll")]
    private static extern IntPtr CreateRoundRectRgn(int left, int top, int right, int bottom, int width, int height);

    [DllImport("gdi32.dll")]
    private static extern uint GetRegionData(IntPtr region, uint count, IntPtr data);

    [DllImport("gdi32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool DeleteObject(IntPtr handle);

    [DllImport("user32.dll")]
    private static extern int SetWindowRgn(IntPtr hwnd, IntPtr region, bool redraw);
}
