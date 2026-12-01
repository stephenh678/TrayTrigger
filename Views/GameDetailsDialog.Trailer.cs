using System;
using System.ComponentModel;
using System.IO;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Input;
using System.Windows.Threading;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.Wpf;
using TrayTrigger.Services;
using TrayTrigger.ViewModels;

namespace TrayTrigger.Views;

/// <summary>
/// Game Details' trailer viewer: the trailer's own page (<see cref="TrailerPage"/>) shown in WebView2, the Edge engine
/// Windows has, inside the viewer over the page. The WebView2 is made when a trailer opens and disposed when the viewer
/// closes, so nothing of it runs otherwise, and no sound outlives it. It shows only TrayTrigger's own pages, from the
/// folder they are written to, under a host name of their own; anything else the page tries to open (its store link) goes
/// to the browser instead, and only when it is Steam's store. A PC without WebView2 plays trailers in the browser.
/// <para>Keys: the controller's reach the window's own key handler (GamepadNavigator sends them through WPF), as the
/// keyboard's do while focus is on the viewer's buttons; while it is in the video, the page sends Esc, Left and Right
/// here itself, and pauses on Space and Enter.</para>
/// </summary>
public partial class GameDetailsDialog
{
    /// <summary>The trailer pages' own host name: a name that is never a real site (.example is reserved).</summary>
    private const string TrailerHostName = "trailers.traytrigger.example";

    private static Task<CoreWebView2Environment>? _trailerEnvironment;

    /// <summary>Diagnostics only: a capture plays the trailer without its sound.</summary>
    internal static bool MuteTrailers { get; set; }
    private static bool? _canShowTrailers;
    private WebView2? _trailerView;
    private bool _trailerWindowClosed;

    /// <summary>What the window was before the trailer went full screen; null while it isn't.</summary>
    private (WindowState State, WindowStyle Style, ResizeMode Resize, Thickness Border, Thickness Margin, Size Size)? _trailerFullScreen;

    /// <summary>The window's size before full screen, when it closed full screen: the size to remember (<see cref="SizeToRemember"/>).</summary>
    private Size? _sizeBeforeClosedFullScreen;

    /// <summary>WebView2's disk cache while a trailer plays: the stream's chunks, all cleared when the viewer closes.</summary>
    private const long TrailerCacheCapBytes = 100L * 1024 * 1024;

    /// <summary>WebView2 is on this PC (Windows 11 has it; most Windows 10 PCs too). Asked once.</summary>
    internal static bool CanShowTrailers
    {
        get
        {
            if (_canShowTrailers is { } known) return known;
            try
            {
                _canShowTrailers = !string.IsNullOrEmpty(CoreWebView2Environment.GetAvailableBrowserVersionString());
            }
            catch (Exception ex) when (ex is WebView2RuntimeNotFoundException or DllNotFoundException or BadImageFormatException)
            {
                LoggingService.Info("SteamMedia", $"No WebView2 on this PC, so trailers play in the browser: {ex.Message}");
                _canShowTrailers = false;
            }
            return _canShowTrailers.Value;
        }
    }

    /// <summary>Called by the constructor.</summary>
    private void InitTrailerViewer()
    {
        _viewModel.CanShowTrailerViewer = () => CanShowTrailers;
        _viewModel.PropertyChanged += OnTrailerViewerChanged;
        Closed += (s, e) =>
        {
            _trailerWindowClosed = true;
            _viewModel.PropertyChanged -= OnTrailerViewerChanged;
            DisposeTrailerView();
        };
    }

    private void OnTrailerViewerChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(GameDetailsViewModel.TrailerPagePath))
        {
            _ = ShowTrailerPageAsync(_viewModel.TrailerPagePath);
        }
        else if (e.PropertyName == nameof(GameDetailsViewModel.IsTrailerViewerOpen))
        {
            if (!_viewModel.IsTrailerViewerOpen) DisposeTrailerView();
            Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(MoveFocusForTrailerViewer));
        }
    }

    /// <summary>Into the viewer on Next when it opens; back to the trailer's tile when it closes.</summary>
    private void MoveFocusForTrailerViewer()
    {
        if (_viewModel.IsTrailerViewerOpen)
        {
            TrailerNextButton.Focus();
            return;
        }
        if (_viewModel.TrailerTile is { } tile && FindTileButton(MediaScroll, tile) is { } button) button.Focus();
    }

    /// <summary>The viewer's keys while focus is on its buttons, or from the controller: Esc closes, Left and Right step, Space pauses.</summary>
    private bool HandleTrailerViewerKey(Key key)
    {
        switch (key)
        {
            // Full screen, Esc (or B) leaves full screen first, and Left and Right seek, as in any player.
            case Key.Escape when _trailerFullScreen != null:
                LeaveTrailerFullScreen();
                return true;
            case Key.Left when _trailerFullScreen != null:
                _ = _trailerView?.CoreWebView2?.ExecuteScriptAsync("window.seekBy && window.seekBy(-5)");
                return true;
            case Key.Right when _trailerFullScreen != null:
                _ = _trailerView?.CoreWebView2?.ExecuteScriptAsync("window.seekBy && window.seekBy(5)");
                return true;
            case Key.Escape:
                _viewModel.CloseTrailerViewerCommand.Execute(null);
                return true;
            case Key.Left:
                _viewModel.TrailerPreviousCommand.Execute(null);
                return true;
            case Key.Right:
                _viewModel.TrailerNextCommand.Execute(null);
                return true;
            case Key.F:
                if (_trailerFullScreen != null) LeaveTrailerFullScreen();
                // Not for a trailer that can't be played: there is nothing to fill the screen with.
                else if (_trailerView?.CoreWebView2 != null && !_viewModel.IsTrailerUnavailable) EnterTrailerFullScreen();
                return true;
            // Nothing plays while the trailer can't be played: Space presses the focused button (Open the Steam Store Page).
            case Key.Space when !_viewModel.IsTrailerUnavailable:
                _ = _trailerView?.CoreWebView2?.ExecuteScriptAsync("window.togglePause && window.togglePause()");
                return true;
            default:
                return false;
        }
    }

    /// <summary>A click on the dark around the trailer closes the viewer; a click on a button or the trailer doesn't.</summary>
    private void TrailerViewer_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        if (ReferenceEquals(e.OriginalSource, TrailerViewer)) _viewModel.CloseTrailerViewerCommand.Execute(null);
    }

    /// <summary>Shows a trailer's page; with none (closing, or a trailer that can't be played here), stops what was playing.</summary>
    private async Task ShowTrailerPageAsync(string? page)
    {
        try
        {
            if (page == null)
            {
                _trailerView?.CoreWebView2?.Navigate("about:blank");
                return;
            }
            var view = await EnsureTrailerViewAsync();
            // The page on show now, not necessarily this call's: the viewer may have stepped on while WebView2 started,
            // and that step's own call found WebView2 still starting and left the showing to this one.
            string? current = _viewModel.TrailerPagePath;
            if (view?.CoreWebView2 == null || current == null || !_viewModel.IsTrailerViewerOpen) return;
            view.CoreWebView2.Navigate($"https://{TrailerHostName}/{Uri.EscapeDataString(Path.GetFileName(current))}");
        }
        catch (Exception ex) when (ex is WebView2RuntimeNotFoundException or System.Runtime.InteropServices.COMException or InvalidOperationException
                                       or ObjectDisposedException or IOException or UnauthorizedAccessException)
        {
            // Closed (the viewer or the window) while WebView2 started, which disposes it under the start: nothing failed.
            if (_trailerWindowClosed || !_viewModel.IsTrailerViewerOpen || _trailerView == null) return;
            // WebView2 couldn't start: the trailer plays in the browser instead.
            LoggingService.Warn("SteamMedia", $"Couldn't show the trailer in Game Details, so it opens in the browser: {ex.Message}");
            _canShowTrailers = false;
            var tile = _viewModel.TrailerTile;
            _viewModel.CloseTrailerViewerCommand.Execute(null);
            if (tile != null) _viewModel.PlayTrailerCommand.Execute(tile);
        }
    }

    private async Task<WebView2?> EnsureTrailerViewAsync()
    {
        if (_trailerView?.CoreWebView2 != null) return _trailerView;
        if (_trailerView != null) return null; // still starting: its own start shows the newest page

        var environment = await (_trailerEnvironment ??= CoreWebView2Environment.CreateAsync(
            browserExecutableFolder: null,
            userDataFolder: TrailerPage.WebViewDataFolder,
            // The trailer starts with its sound, as the viewer is opened by pressing it. The cache is cleared when the
            // viewer closes (ClearTrailerCacheAsync); its cap only bounds what one long sitting can keep meanwhile.
            options: new CoreWebView2EnvironmentOptions($"--autoplay-policy=no-user-gesture-required --disk-cache-size={TrailerCacheCapBytes}")));
        // Closed while WebView2 started (the viewer, or the whole window), or another call (a step, or the viewer opened
        // again) has made the view meanwhile: that one shows the newest page, and a second view would never be disposed.
        if (_trailerWindowClosed || !_viewModel.IsTrailerViewerOpen || _trailerView != null) return null;

        // See-through, with the page's own background clear: the viewer's dark shows above and below the trailer, not black bars.
        var view = new WebView2 { DefaultBackgroundColor = System.Drawing.Color.Transparent };
        _trailerView = view;
        TrailerHost.Child = view;
        try
        {
            await view.EnsureCoreWebView2Async(environment);
        }
        catch (Exception) when (!ReferenceEquals(_trailerView, view))
        {
            // Closed while it started, which disposed it under the start, and maybe opened again since: this view's
            // failure isn't WebView2 failing, so it mustn't send the new viewer's trailers to the browser.
            return null;
        }
        if (!ReferenceEquals(_trailerView, view)) return null; // closed while it started

        var core = view.CoreWebView2;
        core.IsMuted = MuteTrailers;
        var settings = core.Settings;
        // Only TrayTrigger's own page is ever shown, so Microsoft's reputation check (SmartScreen) has nothing to check.
        settings.IsReputationCheckingRequired = false;
        settings.AreDevToolsEnabled = false;
        settings.AreDefaultContextMenusEnabled = false;
        settings.AreBrowserAcceleratorKeysEnabled = false;
        settings.IsStatusBarEnabled = false;
        settings.IsZoomControlEnabled = false;
        settings.IsGeneralAutofillEnabled = false;
        settings.IsPasswordAutosaveEnabled = false;
        core.SetVirtualHostNameToFolderMapping(TrailerHostName, TrailerPage.PageDirectory, CoreWebView2HostResourceAccessKind.Deny);
        core.NavigationStarting += OnTrailerNavigationStarting;
        core.NewWindowRequested += OnTrailerNewWindowRequested;
        core.WebMessageReceived += OnTrailerWebMessage;
        core.ContainsFullScreenElementChanged += OnTrailerFullScreenChanged;
        return view;
    }

    /// <summary>Diagnostics: F, as the keyboard or the controller's View sends it.</summary>
    internal void PressTrailerFullScreenKey() => HandleTrailerViewerKey(Key.F);

    /// <summary>Diagnostics: the trailer is full screen, as the page and the window see it.</summary>
    internal string TrailerFullScreenState =>
        $"page full screen {_trailerView?.CoreWebView2?.ContainsFullScreenElement}, window {WindowState}/{WindowStyle}, entered {_trailerFullScreen != null}";

    /// <summary>The trailer's own full-screen button (or a double-click on it): WebView2 only fills itself, so the window fills the screen.</summary>
    private void OnTrailerFullScreenChanged(object? sender, object e)
    {
        if (_trailerView?.CoreWebView2 is { } core && core.ContainsFullScreenElement) EnterTrailerFullScreen();
        else LeaveTrailerFullScreen();
    }

    /// <summary>
    /// The window, borderless and maximized, covers its screen and the taskbar; the viewer's buttons, caption and margins go,
    /// so the trailer is all there is. What the window was is kept to put back, as the full-screen Library does.
    /// </summary>
    private void EnterTrailerFullScreen()
    {
        if (_trailerFullScreen != null) return;
        _trailerFullScreen = (WindowState, WindowStyle, ResizeMode, BorderThickness, TrailerHost.Margin, new Size(ActualWidth, ActualHeight));
        TrailerCloseButton.Visibility = Visibility.Collapsed;
        TrailerPreviousButton.Visibility = Visibility.Collapsed;
        TrailerNextButton.Visibility = Visibility.Collapsed;
        TrailerCaptionPanel.Visibility = Visibility.Collapsed;
        TrailerHost.Margin = new Thickness(0); // the video's own black full-screen backdrop then covers the window
        // Normal first: a window already maximized with a title bar doesn't grow over the taskbar when its style changes.
        WindowState = WindowState.Normal;
        WindowStyle = WindowStyle.None;
        ResizeMode = ResizeMode.NoResize;
        BorderThickness = new Thickness(0);
        WindowState = WindowState.Maximized;
        _ = _trailerView?.CoreWebView2?.ExecuteScriptAsync("document.body.classList.add('full')");
        _trailerView?.Focus();
    }

    private void LeaveTrailerFullScreen()
    {
        if (_trailerFullScreen is not { } before) return;
        _trailerFullScreen = null;
        if (_trailerWindowClosed)
        {
            // Closing with the trailer full screen: nothing to put back, but the size remembered is the one from before.
            _sizeBeforeClosedFullScreen = before.Size;
            return;
        }
        // F, View, Esc or B while the video's own full screen is on leaves that too; the page's look goes back with it.
        _ = _trailerView?.CoreWebView2?.ExecuteScriptAsync(
            "document.body.classList.remove('full'); if (document.fullscreenElement) document.exitFullscreen();");
        WindowState = WindowState.Normal;
        WindowStyle = before.Style;
        ResizeMode = before.Resize;
        BorderThickness = before.Border;
        WindowState = before.State;
        TrailerHost.Margin = before.Margin;
        TrailerCloseButton.ClearValue(VisibilityProperty);
        TrailerPreviousButton.ClearValue(VisibilityProperty);
        TrailerNextButton.ClearValue(VisibilityProperty);
        TrailerCaptionPanel.ClearValue(VisibilityProperty);
    }

    /// <summary>Only the trailer pages (and the blank page that stops one) are shown here; Steam's store opens in the browser.</summary>
    private static void OnTrailerNavigationStarting(object? sender, CoreWebView2NavigationStartingEventArgs e)
    {
        if (IsTrailerPage(e.Uri) || e.Uri == "about:blank") return;
        e.Cancel = true;
        OpenStoreOutside(e.Uri);
    }

    private static void OnTrailerNewWindowRequested(object? sender, CoreWebView2NewWindowRequestedEventArgs e)
    {
        e.Handled = true;
        OpenStoreOutside(e.Uri);
    }

    private static bool IsTrailerPage(string uri) =>
        Uri.TryCreate(uri, UriKind.Absolute, out var u) && u.Scheme == Uri.UriSchemeHttps
        && string.Equals(u.Host, TrailerHostName, StringComparison.OrdinalIgnoreCase);

    private static void OpenStoreOutside(string uri)
    {
        if (uri.StartsWith("https://store.steampowered.com/", StringComparison.OrdinalIgnoreCase))
            ShellOpen.Open(uri, "SteamMedia", "the Steam store page");
    }

    /// <summary>A key the page sent while focus was in the video.</summary>
    private void OnTrailerWebMessage(object? sender, CoreWebView2WebMessageReceivedEventArgs e)
    {
        string? key;
        try { key = e.TryGetWebMessageAsString(); }
        catch (ArgumentException)
        {
            // Not a string: not one of ours.
            return;
        }
        switch (key)
        {
            case TrailerPage.KeyEscape: HandleTrailerViewerKey(Key.Escape); break;
            case TrailerPage.KeyPrevious: HandleTrailerViewerKey(Key.Left); break;
            case TrailerPage.KeyNext: HandleTrailerViewerKey(Key.Right); break;
            case TrailerPage.KeyFullScreen: HandleTrailerViewerKey(Key.F); break;
        }
    }

    /// <summary>
    /// Closing the viewer (or the window) puts the window back if the trailer was full screen, and leaves nothing of the
    /// trailers behind: WebView2's cache of the stream is cleared, then the WebView2 disposed, and the viewer's pages removed.
    /// </summary>
    private void DisposeTrailerView()
    {
        LeaveTrailerFullScreen();
        if (_trailerView == null) return;
        var view = _trailerView;
        _trailerView = null;
        TrailerHost.Child = null;
        _ = ClearCacheThenDisposeAsync(view);
        TrailerPage.RemoveViewerPages();
    }

    private static async Task ClearCacheThenDisposeAsync(WebView2 view)
    {
        try
        {
            if (view.CoreWebView2 is { } core)
            {
                core.Navigate("about:blank"); // stops the stream, and its sound, at once
                await core.Profile.ClearBrowsingDataAsync(CoreWebView2BrowsingDataKinds.DiskCache | CoreWebView2BrowsingDataKinds.CacheStorage);
            }
        }
        catch (Exception ex) when (ex is System.Runtime.InteropServices.COMException or InvalidOperationException or ObjectDisposedException)
        {
            // Already gone with its window: the next trailer's close clears what is left.
            LoggingService.Swallowed("SteamMedia", ex, "clearing the trailer viewer's cache");
        }
        finally
        {
            view.Dispose();
        }
    }
}
