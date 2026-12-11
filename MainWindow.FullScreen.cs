using System;
using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using TrayTrigger.Views;
using TrayTrigger.Services;
using TrayTrigger.Services.Theming;
using TrayTrigger.ViewModels;

namespace TrayTrigger;

/// <summary>
/// The full-screen Library (<see cref="MainViewModel.IsFullScreenLibrary"/>): the window fills the screen with no title
/// bar, the sidebar and the Library's header are hidden, the games show in the Showcase view (its strip's "All N games"
/// opens them as Extra Large posters, and Esc or B goes back), text is at least
/// <see cref="FullScreenTextScale"/>, and the controller is read. Everything is put back as it was when it is left:
/// the window's size and place, the view and the text size, none of which is saved while it is on (so TrayTrigger ended
/// meanwhile starts as it was).
/// </summary>
public partial class MainWindow
{
    /// <summary>The smallest text size in the full-screen Library: 130%, the largest every layout is checked clean at.</summary>
    internal const double FullScreenTextScale = 1.3;

    private (WindowState State, WindowStyle Style, ResizeMode Resize)? _beforeFullScreen;
    private (object Padding, object Spacing, object MaxHeight)? _menuLookBefore;

    /// <summary>Whether the window is in the full-screen Library: its placement is not recorded meanwhile.</summary>
    internal bool IsFullScreen => _beforeFullScreen != null;

    private void WireFullScreen()
    {
        _viewModel.PropertyChanged += OnFullScreenChanged;
        Closed += (_, _) => _viewModel.PropertyChanged -= OnFullScreenChanged;
        _viewModel.Library.Showcase.OpenGridRequested += ShowGridFromShowcase;

        // What was used last decides the hints along the bottom (CouchBarViewModel); handled too, so nothing that
        // takes the key or the click first hides it. Noted in the window too, as the controller is: the click or F11
        // that turns full screen on is what was used last when it comes on.
        AddHandler(PreviewKeyDownEvent, new KeyEventHandler((_, _) =>
        {
            if (!GamepadNavigator.IsSendingKey) CouchBarViewModel.Instance.NoteKeyboard();
        }), handledEventsToo: true);
        AddHandler(PreviewMouseMoveEvent, new MouseEventHandler(OnPointerMove), handledEventsToo: true);
        AddHandler(PreviewMouseDownEvent, new MouseButtonEventHandler((_, _) => CouchBarViewModel.Instance.NotePointer()), handledEventsToo: true);
        AddHandler(PreviewTouchDownEvent, new EventHandler<TouchEventArgs>((_, _) => CouchBarViewModel.Instance.NotePointer()), handledEventsToo: true);
        // Where focus is, for what the hints say. Menus and drop-downs are popups of their own, so any element counts.
        // A class handler stays for good, so it is added once for the app and asks the window that is full screen.
        if (!_couchFocusHandlerAdded)
        {
            _couchFocusHandlerAdded = true;
            EventManager.RegisterClassHandler(typeof(UIElement), Keyboard.GotKeyboardFocusEvent,
                new KeyboardFocusChangedEventHandler(OnAnyFocusChange), handledEventsToo: true);
        }
    }

    // The window in the full-screen Library, for the focus handler; null while none is.
    private static MainWindow? _couchWindow;
    private static bool _couchFocusHandlerAdded;
    private static KeyboardFocusChangedEventArgs? _lastFocusChange;

    private static void OnAnyFocusChange(object sender, KeyboardFocusChangedEventArgs e)
    {
        // Raised on each element along the focus change's route, with the same arguments: the first does the work.
        if (_couchWindow is not { } window || ReferenceEquals(e, _lastFocusChange)) return;
        _lastFocusChange = e;
        window.UpdateCouchContext(e.NewFocus as DependencyObject);
    }

    private Point? _lastMouse;

    /// <summary>
    /// The mouse really moved (more than a few pixels): the hints go. WPF also raises a move when the layout changes
    /// under a still pointer (the posters move as a tab changes), which mustn't hide the controller's hints.
    /// </summary>
    private void OnPointerMove(object sender, MouseEventArgs e)
    {
        var now = PointToScreen(e.GetPosition(this));
        if (_lastMouse is { } before && (Math.Abs(now.X - before.X) > 6 || Math.Abs(now.Y - before.Y) > 6))
        {
            CouchBarViewModel.Instance.NotePointer();
            FocusFollowsPointer(e.OriginalSource as DependencyObject);
        }
        if (_lastMouse is not { } was || Math.Abs(now.X - was.X) > 6 || Math.Abs(now.Y - was.Y) > 6) _lastMouse = now;
    }

    /// <summary>
    /// In Fullscreen mode a game (or an Apps-tab tool) has focus from the start, for the controller, and a focused poster
    /// looks pointed at. So the poster the mouse moves onto takes focus: only one looks pointed at, and the controller
    /// goes on from it. Only while focus is already on a poster (never out of the search box or a menu), and without
    /// scrolling: the poster is under the pointer already.
    /// </summary>
    private void FocusFollowsPointer(DependencyObject? source)
    {
        if (!_viewModel.IsFullScreenLibrary || source == null) return;
        var library = LibraryPage;
        if (!library.IsGameFocused(Keyboard.FocusedElement as DependencyObject)) return;
        if (library.CardOrToolPosterOf(source) is not { Focusable: true } poster || poster.IsKeyboardFocused) return;
        // Handled on the poster itself, before the ScrollViewer above it can scroll to it.
        RequestBringIntoViewEventHandler stay = (_, e) => e.Handled = true;
        poster.RequestBringIntoView += stay;
        try { poster.Focus(); }
        finally { poster.RequestBringIntoView -= stay; }
    }

    private void UpdateCouchContext(DependencyObject? focused)
    {
        CouchContext context = IsInMenuOrDropDown(focused) || IsInPopup(focused) ? CouchContext.Menu
            : (LibraryPage.IsInTopBar(focused) || LibraryPage.IsInShowcaseActions(focused)) && !LibraryPage.IsGameFocused(focused) ? CouchContext.TopBar
            : LibraryPage.IsToolFocused(focused) ? CouchContext.Tools
            : CouchContext.Games;
        CouchBarViewModel.Instance.SetContext(context);
    }

    /// <summary>In a popup over the window (the Filters list), where A ticks or presses and B closes, as in a menu. Not Game Details: a window.</summary>
    private static bool IsInPopup(DependencyObject? element) =>
        element != null && PresentationSource.FromDependencyObject(element)?.RootVisual is { } root && root is not Window;

    private static bool IsInMenuOrDropDown(DependencyObject? element)
    {
        for (var d = element; d != null; d = d is Visual ? VisualTreeHelper.GetParent(d) ?? LogicalTreeHelper.GetParent(d) : LogicalTreeHelper.GetParent(d))
            if (d is MenuItem or System.Windows.Controls.ContextMenu or ComboBoxItem || d is ComboBox { IsDropDownOpen: true }) return true;
        return false;
    }

    private void OnFullScreenChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName != nameof(MainViewModel.IsFullScreenLibrary)) return;
        if (_viewModel.IsFullScreenLibrary) EnterFullScreen();
        else LeaveFullScreen();
    }

    private void EnterFullScreen()
    {
        if (IsFullScreen) return;
        CaptureWindowPlacement(); // the window as it is, kept to go back to
        _beforeFullScreen = (WindowState == WindowState.Minimized ? WindowState.Normal : WindowState, WindowStyle, ResizeMode);

        // Shown, not saved: the saved view stays the user's own.
        _viewModel.SettingsVM.ShowViewModeFor(SettingsViewModel.ViewModeShowcase);
        _gridFromShowcase = false;
        AppTypography.FullScreenMinimumScale = FullScreenTextScale;
        AppTypography.ApplyForTheme(ThemeService.Instance.Active.TextSize);

        // With no frame, a maximized window covers the taskbar too. Maximized from Normal, so a window that was
        // already maximized (with its frame) is maximized again without it.
        if (WindowState != WindowState.Normal) WindowState = WindowState.Normal;
        WindowStyle = WindowStyle.None;
        ResizeMode = ResizeMode.NoResize;
        WindowState = WindowState.Maximized;
        LoggingService.Info("MainWindow", "Full-screen Library on");
        _lastMouse = null;
        _couchWindow = this;
        CouchBarViewModel.Instance.SetContext(CouchContext.Games);
        CouchBarViewModel.Instance.IsActive = true;

        // Menus: tighter rows, and as tall as the screen before they scroll (bigger text made the game menu taller
        // than the usual 640). Put back on leaving.
        var resources = Application.Current.Resources;
        _menuLookBefore = (resources["MenuItemPadding"], resources["MenuItemSpacing"], resources["MenuMaxHeight"]);
        resources["MenuItemPadding"] = new Thickness(10, 5, 10, 5);
        resources["MenuItemSpacing"] = new Thickness(0);

        // On a game, for the controller, once the bigger posters are laid out; and the menus' height from the screen's.
        Dispatcher.BeginInvoke(DispatcherPriority.Loaded, () =>
        {
            if (!IsFullScreen) return;
            resources["MenuMaxHeight"] = Math.Max(640, ActualHeight - 48);
            LibraryPage.FocusGames();
        });
    }

    // Fullscreen mode is showing the grid the Showcase strip's "All N games" opened.
    private bool _gridFromShowcase;

    /// <summary>The Showcase strip's "All N games", in Fullscreen mode: every game as Extra Large posters, in the Library's sort.</summary>
    private void ShowGridFromShowcase()
    {
        if (!IsFullScreen) return;
        _gridFromShowcase = true;
        _viewModel.SettingsVM.ShowViewModeFor(SettingsViewModel.ViewModeExtraLarge);
        Dispatcher.BeginInvoke(DispatcherPriority.Loaded, () => { if (IsFullScreen) LibraryPage.FocusGames(); });
    }

    /// <summary>
    /// Esc or B in the grid <see cref="ShowGridFromShowcase"/> opened: back to the Showcase, on the game the strip was on.
    /// False when that grid isn't showing (a view picked meanwhile is the user's own, and stays).
    /// </summary>
    internal bool BackToShowcase()
    {
        if (!IsFullScreen || !_gridFromShowcase) return false;
        _gridFromShowcase = false;
        if (_viewModel.SettingsVM.ShownViewMode != SettingsViewModel.ViewModeExtraLarge) return false;
        _viewModel.SettingsVM.ShowViewModeFor(SettingsViewModel.ViewModeShowcase);
        Dispatcher.BeginInvoke(DispatcherPriority.Loaded, () => { if (IsFullScreen) LibraryPage.FocusGames(); });
        return true;
    }

    private int _dimmedFor;

    /// <summary>Dims the Library behind a window shown over the full-screen Library (Game Details), until it closes.</summary>
    internal void DimWhileOpen(Window over)
    {
        _dimmedFor++;
        DialogDim.Visibility = Visibility.Visible;
        // Deferred, so the next game's panel (LT/RT) opening straight after keeps the dim on, with no flicker.
        over.Closed += (_, _) => Dispatcher.BeginInvoke(DispatcherPriority.Background, () =>
        {
            if (--_dimmedFor > 0) return;
            _dimmedFor = 0;
            DialogDim.BeginAnimation(OpacityProperty, null);
            DialogDim.Opacity = 1;
            DialogDim.Visibility = Visibility.Collapsed;
        });
    }

    /// <summary>
    /// A side panel (Game Details over the Library, Edit Tool over a tool showcase): the page dims behind it until it closes.
    /// With <paramref name="fadeIn"/> the dim starts clear, for the panel to fade it in as it slides (<see cref="FadeDim"/>).
    /// </summary>
    /// <param name="takesClickBeside">Whether a click on the Library beside the panel closes it now.</param>
    internal void PanelOpened(Window panel, bool fadeIn, Func<bool> takesClickBeside)
    {
        // The hints stay where they are, under the dim and the panel: hiding them would move the strip above them.
        DimWhileOpen(panel);
        CloseOnClickOutside(panel, takesClickBeside);
        DialogDim.BeginAnimation(OpacityProperty, null);
        // The panel fades it in as it starts to slide: the dim and the slide are one movement. One in place at once (LT/RT,
        // or with Windows' animations off) has it full at once, however far the panel before it had faded it.
        DialogDim.Opacity = fadeIn ? 0 : 1;
    }

    private const int WmSetCursor = 0x0020, WmLeftButtonDown = 0x0201, WmRightButtonDown = 0x0204;
    private const short HitError = -2;

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern bool IsWindowEnabled(IntPtr hwnd);

    /// <summary>
    /// A click on the Library beside the side panel closes it. The panel is modal, so the window under it gets no clicks;
    /// Windows still tells it of one (to beep and flash the panel), and that is taken as the click off the panel. Not
    /// while a prompt is up over the panel (Save changes?): the panel is waiting on it. A click the panel doesn't take yet
    /// (<paramref name="takesClick"/>: the second of the double-click that opened it) is let go quietly.
    /// </summary>
    private void CloseOnClickOutside(Window panel, Func<bool> takesClick)
    {
        if (System.Windows.Interop.HwndSource.FromHwnd(new System.Windows.Interop.WindowInteropHelper(this).Handle) is not { } source) return;
        IntPtr Hook(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
        {
            if (msg != WmSetCursor) return IntPtr.Zero;
            long bits = lParam.ToInt64();
            int mouse = (int)((bits >> 16) & 0xFFFF);
            if ((short)(bits & 0xFFFF) != HitError || mouse is not (WmLeftButtonDown or WmRightButtonDown)) return IntPtr.Zero;
            var panelHwnd = new System.Windows.Interop.WindowInteropHelper(panel).Handle;
            if (panelHwnd == IntPtr.Zero || !IsWindowEnabled(panelHwnd) || !panel.IsVisible) return IntPtr.Zero;
            handled = true; // no beep, no flash
            if (takesClick()) Dispatcher.BeginInvoke(new Action(() => { if (panel.IsVisible) panel.Close(); }));
            return new IntPtr(1);
        }
        source.AddHook(Hook);
        panel.Closed += (_, _) => source.RemoveHook(Hook);
    }

    /// <summary>Fades the dim in or out over <paramref name="ms"/>, in step with the side panel's slide.</summary>
    internal void FadeDim(bool toOn, double ms) =>
        DialogDim.BeginAnimation(OpacityProperty, new System.Windows.Media.Animation.DoubleAnimation(toOn ? 1 : 0, TimeSpan.FromMilliseconds(ms))
        {
            EasingFunction = new System.Windows.Media.Animation.CubicEase { EasingMode = toOn ? System.Windows.Media.Animation.EasingMode.EaseOut : System.Windows.Media.Animation.EasingMode.EaseIn },
        });

    private void LeaveFullScreen()
    {
        if (_beforeFullScreen is not { } before) return;
        WindowState = WindowState.Normal;
        WindowStyle = before.Style;
        ResizeMode = before.Resize;
        _beforeFullScreen = null;
        if (_couchWindow == this) _couchWindow = null;
        CouchBarViewModel.Instance.IsActive = false;
        WindowState = before.State;

        // The saved view shows again; one picked while full screen was saved as it was picked, and stays.
        _gridFromShowcase = false;
        _viewModel.SettingsVM.ShowViewModeFor(null);
        if (_menuLookBefore is { } menus)
        {
            var resources = Application.Current.Resources;
            resources["MenuItemPadding"] = menus.Padding;
            resources["MenuItemSpacing"] = menus.Spacing;
            resources["MenuMaxHeight"] = menus.MaxHeight;
            _menuLookBefore = null;
        }
        AppTypography.FullScreenMinimumScale = null;
        AppTypography.ApplyForTheme(ThemeService.Instance.Active.TextSize);
        LoggingService.Info("MainWindow", "Full-screen Library off");
    }
}
