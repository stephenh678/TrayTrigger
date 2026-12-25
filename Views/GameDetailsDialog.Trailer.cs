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
/// keyboard's do while focus is on the viewer's buttons; while it is in the video, the page sends Esc, Left, Right and F
/// here itself, and pauses on Space and Enter. Full screen is the viewers' shared one (GameDetailsDialog.MediaFullScreen.cs).</para>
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

    /// <summary>How often WebView2 has crashed since the viewer opened: once is started again, twice sends the trailer to the browser.</summary>
    private int _trailerCrashes;

    /// <summary>
    /// The trailer's WebView2 once it has started; null before, and after its browser process crashed (an overlay's hook
    /// can do that), when WebView2's own property throws instead.
    /// </summary>
    private CoreWebView2? TrailerCore => CoreOf(_trailerView);

    private static CoreWebView2? CoreOf(WebView2? view)
    {
        try { return view?.CoreWebView2; }
        catch (InvalidOperationException) { return null; } // crashed or disposed: OnTrailerProcessFailed deals with it
    }
    private bool _trailerWindowClosed;

    /// <summary>Full screen, a step to another trailer is under way: its page leaving the video's own full screen doesn't end the window's.</summary>
    private bool _trailerStepping;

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
        else if (e.PropertyName == nameof(GameDetailsViewModel.IsTrailerUnavailable))
        {
            UpdateTrailerFullScreenButton();
        }
    }

    /// <summary>
    /// Full Screen is for a trailer that plays, as F is: off while one can't be played here. Full screen it is Back to
    /// Window, whatever is shown. Focus on it moves to Next first, so the keys and the controller stay in the viewer.
    /// </summary>
    private void UpdateTrailerFullScreenButton()
    {
        bool enabled = IsMediaFullScreen(TrailerViewer) || !_viewModel.IsTrailerUnavailable;
        if (!enabled && TrailerFullScreenButton.IsKeyboardFocused) TrailerNextButton.Focus();
        TrailerFullScreenButton.IsEnabled = enabled;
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
            // Full screen, Esc (or B) leaves full screen first; Left and Right step to the other trailers there too.
            case Key.Escape when IsMediaFullScreen(TrailerViewer):
                LeaveTrailerFullScreen();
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
                if (IsMediaFullScreen(TrailerViewer)) LeaveTrailerFullScreen();
                // Not for a trailer that can't be played: there is nothing to fill the screen with.
                else if (TrailerCore != null && !_viewModel.IsTrailerUnavailable) EnterTrailerFullScreen();
                return true;
            // Nothing plays while the trailer can't be played: Space presses the focused button (Open the Steam Store Page).
            case Key.Space when !_viewModel.IsTrailerUnavailable:
                _ = TrailerCore?.ExecuteScriptAsync("window.togglePause && window.togglePause()");
                return true;
            default:
                return false;
        }
    }

    /// <summary>A click on the dark around the trailer closes the viewer (not in full screen); a click on a button or the trailer doesn't.</summary>
    private void TrailerViewer_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        if (ReferenceEquals(e.OriginalSource, TrailerViewer) && !IsMediaFullScreen(TrailerViewer)) _viewModel.CloseTrailerViewerCommand.Execute(null);
    }

    /// <summary>Shows a trailer's page; with none (closing, or a trailer that can't be played here), stops what was playing.</summary>
    private async Task ShowTrailerPageAsync(string? page)
    {
        try
        {
            // Full screen, the page going stays the window's full screen: the next trailer shows there.
            _trailerStepping = IsMediaFullScreen(TrailerViewer) && TrailerCore != null;
            if (page == null)
            {
                TrailerCore?.Navigate("about:blank");
                return;
            }
            var view = await EnsureTrailerViewAsync();
            // The page on show now, not necessarily this call's: the viewer may have stepped on while WebView2 started,
            // and that step's own call found WebView2 still starting and left the showing to this one.
            string? current = _viewModel.TrailerPagePath;
            if (CoreOf(view) is not { } core || current == null || !_viewModel.IsTrailerViewerOpen) return;
            core.Navigate($"https://{TrailerHostName}/{Uri.EscapeDataString(Path.GetFileName(current))}");
        }
        // NotImplementedException: this PC's WebView2 is older than something asked of it.
        catch (Exception ex) when (ex is WebView2RuntimeNotFoundException or System.Runtime.InteropServices.COMException or InvalidOperationException
                                       or ObjectDisposedException or NotImplementedException or IOException or UnauthorizedAccessException)
        {
            // Closed (the viewer or the window) while WebView2 started, which disposes it under the start: nothing failed.
            if (_trailerWindowClosed || !_viewModel.IsTrailerViewerOpen) return;
            PlayTrailerInBrowser(ex.Message);
        }
    }

    /// <summary>WebView2 couldn't start, or keeps crashing: this trailer, and the rest until TrayTrigger restarts, play in the browser instead.</summary>
    private void PlayTrailerInBrowser(string why)
    {
        LoggingService.Warn("SteamMedia", $"Couldn't show the trailer in Game Details, so it opens in the browser: {why}");
        _canShowTrailers = false;
        var tile = _viewModel.TrailerTile;
        _viewModel.CloseTrailerViewerCommand.Execute(null);
        if (tile != null) _viewModel.PlayTrailerCommand.Execute(tile);
    }

    /// <summary>
    /// One of WebView2's processes ended by itself. Without its browser process, or the one drawing the page, nothing plays:
    /// a fresh WebView2 shows the same trailer, once. WebView2 starts its other processes again itself.
    /// </summary>
    private void OnTrailerProcessFailed(WebView2 view, CoreWebView2ProcessFailedEventArgs e)
    {
        string what = DescribeTrailerCrash(e);
        bool browserGone = e.ProcessFailedKind == CoreWebView2ProcessFailedKind.BrowserProcessExited;
        if (!browserGone && e.ProcessFailedKind != CoreWebView2ProcessFailedKind.RenderProcessExited)
        {
            LoggingService.Verbose("SteamMedia", $"A process of the trailer viewer's WebView2 failed; it carries on: {what}.");
            return;
        }
        // Its environment goes with the browser process, whichever viewer is open by now.
        if (browserGone) _trailerEnvironment = null;
        // After WebView2's own handling of this: it mustn't be disposed inside its event.
        Dispatcher.BeginInvoke(() => ReplaceCrashedTrailerView(view, what));
    }

    /// <summary>What ended, for the log. A detail this PC's WebView2 is too old to have is left out.</summary>
    private static string DescribeTrailerCrash(CoreWebView2ProcessFailedEventArgs e)
    {
        string what = e.ProcessFailedKind.ToString();
        try
        {
            what += $", {e.Reason}, exit code 0x{e.ExitCode:X8}";
            if (!string.IsNullOrEmpty(e.FailureSourceModulePath)) what += $", in {e.FailureSourceModulePath}";
        }
        catch (NotImplementedException) { /* the log line does without it */ }
        return what;
    }

    /// <summary>A fresh WebView2 for the same trailer, the first time one crashes; the second time the browser plays it.</summary>
    private void ReplaceCrashedTrailerView(WebView2 view, string what)
    {
        if (!ReferenceEquals(_trailerView, view)) return; // closed meanwhile
        _trailerView = null;
        TrailerHost.Child = null;
        _trailerStepping = false;
        view.Dispose();
        if (++_trailerCrashes > 1)
        {
            PlayTrailerInBrowser($"WebView2 crashed again ({what})");
            // It isn't used again until TrayTrigger restarts, so what it kept of the trailers can go now.
            _ = Task.Run(() => TrailerPage.RemoveLeftovers());
            return;
        }
        LoggingService.Warn("SteamMedia", $"WebView2 crashed while showing a trailer, so it is started again: {what}.");
        // Focus in the video went with it, which would leave the keys and the controller with nothing to work.
        if (IsActive && !TrailerViewer.IsKeyboardFocusWithin) TrailerNextButton.Focus();
        _ = ShowTrailerPageAsync(_viewModel.TrailerPagePath);
    }

    private async Task<WebView2?> EnsureTrailerViewAsync()
    {
        if (TrailerCore != null) return _trailerView;
        if (_trailerView != null) return null; // still starting: its own start shows the newest page

        CoreWebView2Environment environment;
        try
        {
            environment = await (_trailerEnvironment ??= CoreWebView2Environment.CreateAsync(
            browserExecutableFolder: null,
            userDataFolder: TrailerPage.WebViewDataFolder,
            // The trailer starts with its sound, as the viewer is opened by pressing it. The cache is cleared when the
            // viewer closes (ClearTrailerCacheAsync); its cap only bounds what one long sitting can keep meanwhile.
            options: new CoreWebView2EnvironmentOptions($"--autoplay-policy=no-user-gesture-required --disk-cache-size={TrailerCacheCapBytes}")));
        }
        catch
        {
            // A start that failed once (while Edge updates, say) isn't kept: the next trailer tries WebView2 again.
            _trailerEnvironment = null;
            throw;
        }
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

        if (CoreOf(view) is not { } core)
        {
            // Crashed as it started, before anything here could hear of it.
            _trailerEnvironment = null;
            _ = Dispatcher.BeginInvoke(() => ReplaceCrashedTrailerView(view, "as it started"));
            return null;
        }
        core.ProcessFailed += (_, e) => OnTrailerProcessFailed(view, e);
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
        core.NavigationCompleted += OnTrailerNavigationCompleted;
        return view;
    }

    /// <summary>Diagnostics: F, as the keyboard or the controller's View sends it.</summary>
    internal void PressTrailerFullScreenKey() => HandleTrailerViewerKey(Key.F);

    /// <summary>Diagnostics: the browser process behind the trailer on show, 0 without one.</summary>
    internal int TrailerBrowserProcess => (int)(TrailerCore?.BrowserProcessId ?? 0);

    /// <summary>Diagnostics: runs a script in the trailer's page.</summary>
    internal Task<string> RunInTrailerAsync(string script) => TrailerCore?.ExecuteScriptAsync(script) ?? Task.FromResult("no page");

    /// <summary>Diagnostics: the trailer is full screen, as the page and the window see it.</summary>
    internal string TrailerFullScreenState =>
        $"page full screen {TrailerCore?.ContainsFullScreenElement}, window {WindowState}/{WindowStyle}, entered {IsMediaFullScreen(TrailerViewer)}";

    /// <summary>The trailer's own full-screen button (or a double-click on it): WebView2 only fills itself, so the window fills the screen.</summary>
    private void OnTrailerFullScreenChanged(object? sender, object e)
    {
        if (TrailerCore is { } core && core.ContainsFullScreenElement) EnterTrailerFullScreen();
        else if (!_trailerStepping) LeaveTrailerFullScreen();
    }

    /// <summary>The viewer's Full Screen button: F.</summary>
    private void OnTrailerFullScreenClick(object sender, RoutedEventArgs e) => HandleTrailerViewerKey(Key.F);

    /// <summary>A trailer's page has loaded: full screen, the stepped-to trailer is shown on black as the last one was.</summary>
    private void OnTrailerNavigationCompleted(object? sender, CoreWebView2NavigationCompletedEventArgs e)
    {
        _trailerStepping = false;
        if (IsMediaFullScreen(TrailerViewer)) _ = TrailerCore?.ExecuteScriptAsync("document.body.classList.add('full')");
    }

    /// <summary>The trailer fills the screen (the viewers' shared full screen), on black, between Previous and Next.</summary>
    private void EnterTrailerFullScreen()
    {
        if (_mediaFullScreen != null) return;
        EnterMediaFullScreen(TrailerViewerParts);
        _ = TrailerCore?.ExecuteScriptAsync("document.body.classList.add('full')");
        _trailerView?.Focus();
    }

    private void LeaveTrailerFullScreen()
    {
        if (!IsMediaFullScreen(TrailerViewer)) return;
        // F, View, Esc or B while the video's own full screen is on leaves that too; the page's look goes back with it.
        if (!_trailerWindowClosed)
            _ = TrailerCore?.ExecuteScriptAsync(
                "document.body.classList.remove('full'); if (document.fullscreenElement) document.exitFullscreen();");
        LeaveMediaFullScreen();
        // Back in the window on a trailer that can't be played here: Full Screen is off again.
        UpdateTrailerFullScreenButton();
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
    /// Closing the viewer (or the window) puts the window back if it was full screen, and leaves nothing of the
    /// trailers behind: WebView2's cache of the stream is cleared, then the WebView2 disposed, and the viewer's pages removed.
    /// </summary>
    private void DisposeTrailerView()
    {
        // The window closing puts back the screenshots' full screen too: only its size is kept.
        if (_trailerWindowClosed) LeaveMediaFullScreen();
        else LeaveTrailerFullScreen();
        _trailerStepping = false;
        _trailerCrashes = 0;
        var view = _trailerView;
        // The window closing with no trailer on show: there is nothing of one.
        if (view == null && _trailerWindowClosed && !_viewModel.IsTrailerViewerOpen) return;
        _trailerView = null;
        TrailerHost.Child = null;
        // There may be a page without a WebView2: the viewer can close while one starts, or after it crashed.
        if (view != null) _ = ClearCacheThenDisposeAsync(view);
        TrailerPage.RemoveViewerPages(_viewModel.TrailerPageDirectory);
    }

    private static async Task ClearCacheThenDisposeAsync(WebView2 view)
    {
        try
        {
            if (CoreOf(view) is { } core)
            {
                core.Navigate("about:blank"); // stops the stream, and its sound, at once
                await core.Profile.ClearBrowsingDataAsync(CoreWebView2BrowsingDataKinds.DiskCache | CoreWebView2BrowsingDataKinds.CacheStorage);
            }
        }
        catch (Exception ex) when (ex is System.Runtime.InteropServices.COMException or InvalidOperationException or ObjectDisposedException or NotImplementedException)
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
