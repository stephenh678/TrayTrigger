using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using TrayTrigger.Services;

namespace TrayTrigger.ViewModels;

/// <summary>One picture on the Media tab: a trailer's still or a screenshot, and its small copy once fetched.</summary>
public sealed class MediaTileViewModel : ViewModelBase
{
    private ImageSource? _thumbnail;

    public MediaTileViewModel(string label, string thumbnailUrl, string? fullUrl = null, int index = 0, string? streamUrl = null)
    {
        Label = label;
        ThumbnailUrl = thumbnailUrl;
        FullUrl = fullUrl;
        Index = index;
        StreamUrl = string.IsNullOrWhiteSpace(streamUrl) ? null : streamUrl;
    }

    /// <summary>A trailer's name, or "Screenshot 3 of 18": what the tile says, and what Narrator reads.</summary>
    public string Label { get; }
    public string ThumbnailUrl { get; }
    /// <summary>The full-size picture, for the viewer. Null for a trailer.</summary>
    public string? FullUrl { get; }
    /// <summary>A trailer's stream, which its page plays in the browser. Null for a screenshot, or a trailer Steam lists none for.</summary>
    public string? StreamUrl { get; }
    /// <summary>Its place among the screenshots, for the viewer.</summary>
    public int Index { get; }

    public ImageSource? Thumbnail
    {
        get => _thumbnail;
        set => SetProperty(ref _thumbnail, value);
    }
}

/// <summary>
/// Game Details' Media tab: the store page's trailers and screenshots, Steam only. A trailer plays in the trailer viewer over
/// the page (its own page, <see cref="TrailerPage"/>, shown in WebView2: Steam has no link to one trailer), or in the browser
/// where WebView2 isn't there; a screenshot opens in the screenshot viewer. The two viewers work alike. The tab shows only when Steam has some for the game, and fetches nothing
/// until it is opened: the first row of trailers and two rows of screenshots, the rest after their Show All.
/// </summary>
public partial class GameDetailsViewModel
{
    /// <summary>Screenshots shown before Show All: two rows of four.</summary>
    internal const int ScreenshotsShownFirst = 8;
    /// <summary>Trailers shown before Show All: one row, so a game with many still has its screenshots in view.</summary>
    internal const int TrailersShownFirst = 3;

    private string? _mediaLoadedFor;
    private bool _showAllScreenshots;
    private bool _showAllTrailers;
    private readonly List<MediaTileViewModel> _allScreenshots = new();
    private readonly List<MediaTileViewModel> _allTrailers = new();
    private bool _isViewerOpen;
    private int _viewerIndex;
    private int _viewerLoad;
    private ImageSource? _viewerImage;
    private bool _isViewerLoading;
    private ICommand? _showAllScreenshotsCommand;
    private ICommand? _showAllTrailersCommand;
    private ICommand? _playTrailerCommand;
    private ICommand? _openScreenshotCommand;
    private ICommand? _viewerPreviousCommand;
    private ICommand? _viewerNextCommand;
    private ICommand? _closeViewerCommand;

    /// <summary>Where the pictures come from. A seam for tests.</summary>
    internal SteamMediaService Media { get; set; } = SteamMediaService.Shared;

    public bool IsMediaTab => _selectedTab == GameDetailsTab.Media;

    /// <summary>The Steam App ID the media is for: the listing on show, when it has one.</summary>
    private string? MediaAppId => _details != null && UrlProtocolHelper.IsValidSteamAppId(_details.AppId) ? _details.AppId.Trim() : null;

    /// <summary>Steam has screenshots or trailers for the game: the Media tab is offered.</summary>
    public bool HasMedia => MediaAppId != null && (_details!.Screenshots.Count > 0 || _details.Trailers.Count > 0);

    /// <summary>The trailers on show: the first <see cref="TrailersShownFirst"/>, or all of them after Show All.</summary>
    public ObservableCollection<MediaTileViewModel> Trailers { get; } = new();

    /// <summary>The screenshots on show: the first <see cref="ScreenshotsShownFirst"/>, or all of them after Show All.</summary>
    public ObservableCollection<MediaTileViewModel> Screenshots { get; } = new();

    public bool HasTrailers => _allTrailers.Count > 0;
    public bool HasMoreTrailers => !_showAllTrailers && _allTrailers.Count > TrailersShownFirst;
    public string ShowAllTrailersLabel => $"Show All {_allTrailers.Count}";
    public bool HasScreenshots => _allScreenshots.Count > 0;
    public string ScreenshotsCaption => _allScreenshots.Count == 1 ? "1 from Steam" : $"{_allScreenshots.Count} from Steam";
    public bool HasMoreScreenshots => !_showAllScreenshots && _allScreenshots.Count > ScreenshotsShownFirst;
    public string ShowAllScreenshotsLabel => $"Show All {_allScreenshots.Count}";

    public ICommand ShowAllScreenshotsCommand => _showAllScreenshotsCommand ??= new RelayCommand(ShowAllScreenshots);
    public ICommand ShowAllTrailersCommand => _showAllTrailersCommand ??= new RelayCommand(ShowAllTrailers);
    /// <summary>A trailer's tile: plays it in the browser, or opens the store page when it has no stream or its page can't be written.</summary>
    public ICommand PlayTrailerCommand => _playTrailerCommand ??= new RelayCommand(p => { if (p is MediaTileViewModel tile) PlayTrailer(tile); });

    /// <summary>Test seam: the store page, when a trailer can't be played on its own page.</summary>
    internal Action<string>? OpenStorePageOverride { get; set; }
    /// <summary>A screenshot's tile: opens it in the viewer.</summary>
    public ICommand OpenScreenshotCommand => _openScreenshotCommand ??= new RelayCommand(p => { if (p is MediaTileViewModel tile) OpenViewer(tile); });
    public ICommand ViewerPreviousCommand => _viewerPreviousCommand ??= new RelayCommand(() => ShowViewerAt(_viewerIndex - 1));
    public ICommand ViewerNextCommand => _viewerNextCommand ??= new RelayCommand(() => ShowViewerAt(_viewerIndex + 1));
    public ICommand CloseViewerCommand => _closeViewerCommand ??= new RelayCommand(CloseViewer);

    /// <summary>A screenshot is open over the page. Esc, B or Close shuts it; the arrows (or the D-pad) step through.</summary>
    public bool IsViewerOpen
    {
        get => _isViewerOpen;
        private set => SetProperty(ref _isViewerOpen, value);
    }

    /// <summary>The screenshot in the viewer: its small copy at once, the full-size one when it arrives.</summary>
    public ImageSource? ViewerImage
    {
        get => _viewerImage;
        private set => SetProperty(ref _viewerImage, value);
    }

    /// <summary>The full-size picture is on its way.</summary>
    public bool IsViewerLoading
    {
        get => _isViewerLoading;
        private set => SetProperty(ref _isViewerLoading, value);
    }

    /// <summary>"3 of 18".</summary>
    public string ViewerCaption => _allScreenshots.Count == 0 ? string.Empty : $"{_viewerIndex + 1} of {_allScreenshots.Count}";

    /// <summary>The screenshot in the viewer, for the window to put focus back on its tile when the viewer closes.</summary>
    internal MediaTileViewModel? ViewerTile => _viewerIndex >= 0 && _viewerIndex < _allScreenshots.Count ? _allScreenshots[_viewerIndex] : null;

    /// <summary>
    /// The details on show changed: a different listing (a rematch) starts the tab again, and the tab is left for the
    /// Overview when the new one has nothing to show. Called by <see cref="Details"/>.
    /// </summary>
    private void OnMediaDetailsChanged()
    {
        if (_mediaLoadedFor != null && !string.Equals(_mediaLoadedFor, MediaAppId, StringComparison.Ordinal)) ResetMedia();
        OnPropertyChanged(nameof(HasMedia));
        if (!IsMediaTab) return;
        if (HasMedia) EnsureMediaLoaded();
        else SelectedTab = GameDetailsTab.Overview;
    }

    private void ResetMedia()
    {
        CloseViewer();
        CloseTrailerViewer();
        _mediaLoadedFor = null;
        _showAllScreenshots = false;
        _showAllTrailers = false;
        _allScreenshots.Clear();
        _allTrailers.Clear();
        Trailers.Clear();
        Screenshots.Clear();
        NotifyMediaLists();
    }

    /// <summary>Builds the tiles the first time the tab opens for this listing, and starts fetching what they show.</summary>
    private void EnsureMediaLoaded()
    {
        string? appId = MediaAppId;
        if (appId == null || _details == null || _mediaLoadedFor == appId) return;
        _mediaLoadedFor = appId;

        foreach (var trailer in _details.Trailers)
            _allTrailers.Add(new MediaTileViewModel(TrailerLabel(trailer.Name, _details.Name), trailer.ThumbnailUrl, streamUrl: trailer.StreamUrl));
        ShowTiles(Trailers, _allTrailers.Take(TrailersShownFirst));
        int count = _details.Screenshots.Count;
        for (int i = 0; i < count; i++)
        {
            var shot = _details.Screenshots[i];
            _allScreenshots.Add(new MediaTileViewModel($"Screenshot {i + 1} of {count}", shot.ThumbnailUrl, shot.FullUrl, i));
        }
        ShowTiles(Screenshots, _allScreenshots.Take(ScreenshotsShownFirst));
        NotifyMediaLists();
    }

    private void ShowAllScreenshots()
    {
        if (_showAllScreenshots) return;
        _showAllScreenshots = true;
        ShowTiles(Screenshots, _allScreenshots.Skip(Screenshots.Count));
        OnPropertyChanged(nameof(HasMoreScreenshots));
    }

    private void ShowAllTrailers()
    {
        if (_showAllTrailers) return;
        _showAllTrailers = true;
        ShowTiles(Trailers, _allTrailers.Skip(Trailers.Count));
        OnPropertyChanged(nameof(HasMoreTrailers));
    }

    /// <summary>Puts tiles on show and fetches their small copies, so a picture past the first rows is only fetched once it is shown.</summary>
    private void ShowTiles(ObservableCollection<MediaTileViewModel> shown, IEnumerable<MediaTileViewModel> tiles)
    {
        string? appId = _mediaLoadedFor;
        foreach (var tile in tiles.ToList())
        {
            shown.Add(tile);
            if (appId != null) _ = LoadThumbnailAsync(appId, tile);
        }
    }

    /// <summary>
    /// A trailer's name without the game's title in front of it ("The Blood of the Dawnwalker - Launch Trailer" reads
    /// "Launch Trailer"): every trailer repeats it, and the tile has room for only the part that differs. Left whole when
    /// what comes before the dash isn't the game's title.
    /// </summary>
    internal static string TrailerLabel(string name, string gameName)
    {
        foreach (string dash in new[] { " - ", " – ", " — ", " | ", ": " })
        {
            int at = name.IndexOf(dash, StringComparison.Ordinal);
            if (at <= 0) continue;
            string rest = name[(at + dash.Length)..].Trim();
            if (rest.Length > 0 && !string.IsNullOrWhiteSpace(gameName)
                && SteamSearchService.CalculateSimilarity(gameName, name[..at]) >= 0.75)
                return rest;
        }
        return name;
    }

    private void NotifyMediaLists()
    {
        OnPropertyChanged(nameof(HasTrailers));
        OnPropertyChanged(nameof(HasMoreTrailers));
        OnPropertyChanged(nameof(ShowAllTrailersLabel));
        OnPropertyChanged(nameof(HasScreenshots));
        OnPropertyChanged(nameof(ScreenshotsCaption));
        OnPropertyChanged(nameof(HasMoreScreenshots));
        OnPropertyChanged(nameof(ShowAllScreenshotsLabel));
    }

    private string TrailerGameName => string.IsNullOrWhiteSpace(Game.Name) ? _details?.Name ?? string.Empty : Game.Name;

    /// <summary>
    /// A trailer's tile: plays it in the trailer viewer when the window can show one (WebView2), else in the browser;
    /// the store page when it has no stream or its page can't be written.
    /// </summary>
    private void PlayTrailer(MediaTileViewModel tile)
    {
        if (tile.StreamUrl != null && CanShowTrailerViewer?.Invoke() == true && _allTrailers.Contains(tile))
        {
            IsTrailerViewerOpen = true;
            ShowTrailerAt(_allTrailers.IndexOf(tile));
            return;
        }
        if (tile.StreamUrl != null && TrailerPage.Open(tile.StreamUrl, tile.Label, TrailerGameName, StoreUrl)) return;
        OpenStorePage();
    }

    private void OpenStorePage()
    {
        if (OpenStorePageOverride != null) OpenStorePageOverride(StoreUrl);
        else OpenStorePageCommand.Execute(null);
    }

    // --- The trailer viewer: the screenshot viewer's twin, showing the trailer's page in WebView2 ---

    private bool _isTrailerViewerOpen;
    private int _trailerIndex;
    private string? _trailerPagePath;
    private ICommand? _trailerPreviousCommand;
    private ICommand? _trailerNextCommand;
    private ICommand? _closeTrailerViewerCommand;
    private ICommand? _trailerStorePageCommand;

    /// <summary>Set by the window: it can show the trailer viewer (WebView2 is on this PC). Unset, trailers play in the browser.</summary>
    internal Func<bool>? CanShowTrailerViewer { get; set; }

    /// <summary>Test seam: the directory the viewer's pages are written to.</summary>
    internal string? TrailerPageDirectory { get; set; }

    /// <summary>A trailer is playing over the page. Esc, B or Close shuts it; the arrows (or the D-pad) step through the trailers.</summary>
    public bool IsTrailerViewerOpen
    {
        get => _isTrailerViewerOpen;
        private set => SetProperty(ref _isTrailerViewerOpen, value);
    }

    /// <summary>The page the viewer shows: the trailer's own, beside its player. Null when it couldn't be written, or the trailer has no stream.</summary>
    public string? TrailerPagePath
    {
        get => _trailerPagePath;
        private set
        {
            if (SetProperty(ref _trailerPagePath, value)) OnPropertyChanged(nameof(IsTrailerUnavailable));
        }
    }

    /// <summary>The trailer in the viewer can't be played here: the viewer says so and offers the store page.</summary>
    public bool IsTrailerUnavailable => _isTrailerViewerOpen && _trailerPagePath == null;

    /// <summary>"2 of 6 · Launch Trailer".</summary>
    public string TrailerCaption => _allTrailers.Count == 0 ? string.Empty : $"{_trailerIndex + 1} of {_allTrailers.Count} · {_allTrailers[_trailerIndex].Label}";

    /// <summary>The trailer in the viewer, for the window to put focus back on its tile when the viewer closes.</summary>
    internal MediaTileViewModel? TrailerTile => _trailerIndex >= 0 && _trailerIndex < _allTrailers.Count ? _allTrailers[_trailerIndex] : null;

    public ICommand TrailerPreviousCommand => _trailerPreviousCommand ??= new RelayCommand(() => ShowTrailerAt(_trailerIndex - 1));
    public ICommand TrailerNextCommand => _trailerNextCommand ??= new RelayCommand(() => ShowTrailerAt(_trailerIndex + 1));
    public ICommand CloseTrailerViewerCommand => _closeTrailerViewerCommand ??= new RelayCommand(CloseTrailerViewer);
    /// <summary>The viewer's "Open the Steam store page", for a trailer that can't be played here.</summary>
    public ICommand TrailerStorePageCommand => _trailerStorePageCommand ??= new RelayCommand(OpenStorePage);

    /// <summary>Shows a trailer in the viewer, going round from the last to the first and back. Every trailer, not only the first row.</summary>
    private void ShowTrailerAt(int index)
    {
        int count = _allTrailers.Count;
        if (!_isTrailerViewerOpen || count == 0) return;
        _trailerIndex = ((index % count) + count) % count;
        var tile = _allTrailers[_trailerIndex];
        TrailerPagePath = tile.StreamUrl == null
            ? null
            : TrailerPage.Write(tile.StreamUrl, tile.Label, TrailerGameName, StoreUrl, embedded: true, TrailerPageDirectory);
        OnPropertyChanged(nameof(TrailerCaption));
        OnPropertyChanged(nameof(IsTrailerUnavailable));
    }

    private void CloseTrailerViewer()
    {
        if (!_isTrailerViewerOpen) return;
        IsTrailerViewerOpen = false;
        TrailerPagePath = null;
        OnPropertyChanged(nameof(IsTrailerUnavailable));
    }

    private async Task LoadThumbnailAsync(string appId, MediaTileViewModel tile)
    {
        try
        {
            string? path = await Media.GetThumbnailPathAsync(appId, tile.ThumbnailUrl, _backgroundWork.Token);
            if (path == null || _mediaLoadedFor != appId) return;
            tile.Thumbnail = IconExtractorService.LoadBitmapSafely(path, decodePixelWidth: 480);
        }
        catch (OperationCanceledException)
        {
            // The page closed while it was on its way.
        }
    }

    private void OpenViewer(MediaTileViewModel tile)
    {
        if (!_allScreenshots.Contains(tile)) return;
        IsViewerOpen = true;
        ShowViewerAt(tile.Index);
    }

    /// <summary>Shows a screenshot in the viewer, going round from the last to the first and back.</summary>
    private void ShowViewerAt(int index)
    {
        int count = _allScreenshots.Count;
        if (!_isViewerOpen || count == 0) return;
        _viewerIndex = ((index % count) + count) % count;
        var tile = _allScreenshots[_viewerIndex];
        ViewerImage = tile.Thumbnail;
        OnPropertyChanged(nameof(ViewerCaption));
        _ = LoadViewerImageAsync(tile, ++_viewerLoad);
    }

    private async Task LoadViewerImageAsync(MediaTileViewModel tile, int load)
    {
        if (tile.FullUrl == null) return;
        IsViewerLoading = true;
        try
        {
            byte[]? bytes = await Media.GetFullImageAsync(tile.FullUrl, _backgroundWork.Token);
            // Stepped on, or closed, while it came: the newer picture's load owns the viewer.
            if (load != _viewerLoad || !_isViewerOpen) return;
            if (bytes != null && DecodeScreenshot(bytes) is { } full) ViewerImage = full;
        }
        catch (OperationCanceledException)
        {
            // The page closed while it was on its way.
        }
        finally
        {
            if (load == _viewerLoad) IsViewerLoading = false;
        }
    }

    private void CloseViewer()
    {
        if (!_isViewerOpen) return;
        _viewerLoad++;
        IsViewerOpen = false;
        IsViewerLoading = false;
        ViewerImage = null;
    }

    /// <summary>A full-size screenshot, decoded no wider than the viewer needs.</summary>
    internal static BitmapImage? DecodeScreenshot(byte[] bytes)
    {
        try
        {
            using var stream = new MemoryStream(bytes);
            var image = new BitmapImage();
            image.BeginInit();
            image.CacheOption = BitmapCacheOption.OnLoad;
            image.DecodePixelWidth = 1600;
            image.StreamSource = stream;
            image.EndInit();
            image.Freeze();
            return image;
        }
        catch (Exception ex) when (ex is NotSupportedException or IOException or InvalidOperationException or ArgumentException)
        {
            LoggingService.Swallowed("SteamMedia", ex, "showing a full-size screenshot");
            return null;
        }
    }
}
