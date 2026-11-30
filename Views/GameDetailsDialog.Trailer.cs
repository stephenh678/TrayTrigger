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

    /// <summary>WebView2's own files: its cache, beside TrayTrigger's other local data.</summary>
    private static readonly string WebViewDataFolder = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "TrayTrigger", "WebView2");

    private static Task<CoreWebView2Environment>? _trailerEnvironment;

    /// <summary>Diagnostics only: a capture plays the trailer without its sound.</summary>
    internal static bool MuteTrailers { get; set; }
    private static bool? _canShowTrailers;
    private WebView2? _trailerView;
    private bool _trailerWindowClosed;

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
            case Key.Escape:
                _viewModel.CloseTrailerViewerCommand.Execute(null);
                return true;
            case Key.Left:
                _viewModel.TrailerPreviousCommand.Execute(null);
                return true;
            case Key.Right:
                _viewModel.TrailerNextCommand.Execute(null);
                return true;
            case Key.Space:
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
            userDataFolder: WebViewDataFolder,
            // The trailer starts with its sound, as the viewer is opened by pressing it.
            options: new CoreWebView2EnvironmentOptions("--autoplay-policy=no-user-gesture-required")));
        if (!_viewModel.IsTrailerViewerOpen) return null;

        // See-through, with the page's own background clear: the viewer's dark shows above and below the trailer, not black bars.
        var view = new WebView2 { DefaultBackgroundColor = System.Drawing.Color.Transparent };
        _trailerView = view;
        TrailerHost.Child = view;
        await view.EnsureCoreWebView2Async(environment);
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
        return view;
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
        }
    }

    private void DisposeTrailerView()
    {
        if (_trailerView == null) return;
        var view = _trailerView;
        _trailerView = null;
        TrailerHost.Child = null;
        view.Dispose();
    }
}
