using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using TrayTrigger.Models;
using TrayTrigger.Services;

namespace TrayTrigger.ViewModels;

/// <summary>The Showcase strip's last tile on All Games in Fullscreen mode: it opens every game as a grid.</summary>
public sealed class ShowcaseGridTile(ICommand open)
{
    public string Label => "Show as grid";
    public ICommand OpenCommand { get; } = open;
}

/// <summary>
/// The Library's Showcase view: the selected game's banner over the theme's picture, its name, facts and Play, and a
/// strip of posters along the bottom.
/// <para>
/// The strip is every game the header shows, in the header's sort, the same in Desktop mode and Fullscreen mode. On All
/// Games in Fullscreen mode a tile after them opens them as a grid.
/// </para>
/// </summary>
public sealed class ShowcaseViewModel : ViewModelBase
{
    private readonly LibraryViewModel _library;
    private readonly Func<GameEntry, Task<string?>>? _fetchBanner;
    private readonly Dispatcher _dispatcher;
    private bool _rebuildQueued;
    private readonly ShowcaseGridTile _gridTile;

    /// <param name="fetchBanner">Looks for a game's banner online, as Game Details does, when none is on disk yet; null for none.</param>
    public ShowcaseViewModel(LibraryViewModel library, Func<GameEntry, Task<string?>>? fetchBanner = null)
    {
        _library = library;
        _fetchBanner = fetchBanner;
        _dispatcher = Dispatcher.CurrentDispatcher;
        ((INotifyCollectionChanged)library.FilteredGames).CollectionChanged += (_, _) => QueueRebuild();
        OpenGridCommand = new RelayCommand(() => OpenGridRequested?.Invoke());
        _gridTile = new ShowcaseGridTile(OpenGridCommand);
        PlayCommand = new RelayCommand(() => { Playing?.Invoke(); if (Current?.LaunchCommand.CanExecute(null) == true) Current.LaunchCommand.Execute(null); }, () => Current != null);
        DetailsCommand = new RelayCommand(() => Current?.ViewDetailsCommand.Execute(null), () => Current != null);
        QueueRebuild();
    }

    /// <summary>The strip: <see cref="GameCardViewModel"/>s, and on All Games in Fullscreen mode a <see cref="ShowcaseGridTile"/> last.</summary>
    public ObservableCollection<object> Strip { get; } = new();

    /// <summary>
    /// The Showcase is the view on screen (the Library page keeps this up to date). The strip is kept either way, so LT/RT
    /// in Game Details' side panel go along it only while it shows. The banner is read (and looked for online) only while
    /// it shows, and read again when the Showcase comes back.
    /// </summary>
    public bool IsShown
    {
        get => _isShown;
        set
        {
            if (_isShown == value) return;
            _isShown = value;
            if (value) LoadBannerAsync(_current).LogFailures("Showcase");
        }
    }
    private bool _isShown;

    /// <summary>Fullscreen mode's "Show as grid" tile was chosen.</summary>
    public event Action? OpenGridRequested;

    public ICommand OpenGridCommand { get; }
    public ICommand PlayCommand { get; }

    /// <summary>The banner's Play was pressed, before the game starts: the Library drops its selection, or a card wouldn't launch.</summary>
    internal Action? Playing { get; set; }
    public ICommand DetailsCommand { get; }

    private bool _isFullScreen;
    /// <summary>Set by the window as Fullscreen mode comes and goes: All Games' grid tile follows it.</summary>
    public bool IsFullScreen
    {
        get => _isFullScreen;
        set
        {
            if (!SetProperty(ref _isFullScreen, value)) return;
            QueueRebuild();
        }
    }

    private GameCardViewModel? _current;
    /// <summary>The game the banner and name are for: the strip's focused poster, else its first game.</summary>
    public GameCardViewModel? Current
    {
        get => _current;
        set
        {
            var before = _current;
            if (!SetProperty(ref _current, value)) return;
            if (before != null)
            {
                before.IsShowcaseCurrent = false;
                before.PropertyChanged -= OnCurrentChanged;
            }
            if (value != null)
            {
                value.IsShowcaseCurrent = true;
                value.PropertyChanged += OnCurrentChanged;
            }
            OnPropertyChanged(nameof(HasCurrent));
            OnPropertyChanged(nameof(MetaLine));
            OnPropertyChanged(nameof(FactsLine));
            (PlayCommand as RelayCommand)?.RaiseCanExecuteChanged();
            (DetailsCommand as RelayCommand)?.RaiseCanExecuteChanged();
            if (_isShown) LoadBannerAsync(value).LogFailures("Showcase");
            else
            {
                // Not on screen: the last game's banner goes, so it doesn't flash up before this one's is read.
                _bannerRequest++;
                Banner = null;
            }
        }
    }

    public bool HasCurrent => _current != null;

    /// <summary>The picked game changed (played, its category or store edited): its lines follow, as a tool showcase's do.</summary>
    private void OnCurrentChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (!ReferenceEquals(sender, _current) || e.PropertyName == nameof(GameCardViewModel.IsShowcaseCurrent)) return;
        OnPropertyChanged(nameof(MetaLine));
        OnPropertyChanged(nameof(FactsLine));
    }

    /// <summary>
    /// Game Details closed on <paramref name="card"/>: a banner chosen there shows now, as a tool showcase shows a new icon.
    /// A banner file written again reads again (the cache knows it by its time).
    /// </summary>
    public void RefreshBanner(GameCardViewModel card)
    {
        if (_isShown && ReferenceEquals(card, _current)) LoadBannerAsync(card).LogFailures("Showcase");
    }

    /// <summary>Where the game comes from and its categories: "Steam · Action · RPG".</summary>
    public string MetaLine
    {
        get
        {
            if (_current is not { } card) return string.Empty;
            var parts = new List<string> { card.Game.PlatformLabel };
            parts.AddRange(LibraryConstants.CategoriesOf(card.Game).Where(c => !string.Equals(c, LibraryConstants.Uncategorized, StringComparison.OrdinalIgnoreCase)));
            return string.Join(" · ", parts.Where(p => !string.IsNullOrWhiteSpace(p)));
        }
    }

    /// <summary>"53h 34m played · Last played Oct 11, 2026", or only "Never played".</summary>
    public string FactsLine
    {
        get
        {
            if (_current is not { } card) return string.Empty;
            if (!card.Game.LastPlayed.HasValue) return "Never played";
            string last = "Last played " + LowerFirstWord(card.Game.LastPlayedDisplay);
            return card.Game.CumulativePlaytimeMinutes > 0 ? $"{GameEntry.FormatPlaytime(card.Game.CumulativePlaytimeMinutes)} played · {last}" : last;
        }
    }

    private static string LowerFirstWord(string text) =>
        text.StartsWith("Today", StringComparison.Ordinal) || text.StartsWith("Yesterday", StringComparison.Ordinal)
            ? char.ToLowerInvariant(text[0]) + text[1..] : text;

    private string _stripLabel = string.Empty;
    /// <summary>Over the strip: the tab and how many games it has.</summary>
    public string StripLabel
    {
        get => _stripLabel;
        private set => SetProperty(ref _stripLabel, value);
    }

    // ---- The strip ----

    private void QueueRebuild()
    {
        if (_rebuildQueued) return;
        _rebuildQueued = true;
        _dispatcher.BeginInvoke(DispatcherPriority.DataBind, () =>
        {
            _rebuildQueued = false;
            Rebuild();
        });
    }

    /// <summary>Fills the strip again from what the Library shows. Keeps the current game when it is still there.</summary>
    internal void Rebuild()
    {
        var shown = _library.FilteredGames.Cast<GameCardViewModel>().ToList();
        bool allGames = string.Equals(_library.SelectedCategory, LibraryConstants.AllCategory, StringComparison.OrdinalIgnoreCase)
            && string.IsNullOrEmpty(_library.SelectedCollection);

        var wanted = new List<object>(shown);
        if (_isFullScreen && allGames && shown.Count > 0) wanted.Add(_gridTile);
        if (!wanted.SequenceEqual(Strip))
        {
            Strip.Clear();
            foreach (var item in wanted) Strip.Add(item);
        }

        string tab = allGames ? "All Games"
            : !string.IsNullOrEmpty(_library.SelectedCollection) ? _library.SelectedCollection
            : _library.SelectedCategory;
        StripLabel = $"{tab} ({shown.Count})";

        if (_current == null || !shown.Contains(_current)) Current = shown.FirstOrDefault();
    }

    // ---- The banner ----

    private ImageSource? _banner;
    /// <summary>The current game's wide banner, as Game Details shows it; null while there is none, and the poster stands in.</summary>
    public ImageSource? Banner
    {
        get => _banner;
        private set
        {
            if (!SetProperty(ref _banner, value)) return;
            OnPropertyChanged(nameof(HasBanner));
        }
    }

    public bool HasBanner => _banner != null;

    // The last few banners, so moving back along the strip doesn't read them again. Each is decoded at 1920 wide: ~4.7 MB.
    private const int BannerCacheSize = 8;
    private readonly LinkedList<(string Path, DateTime Stamp, ImageSource Image)> _bannerCache = new();
    private int _bannerRequest;

    private async Task LoadBannerAsync(GameCardViewModel? card)
    {
        int request = ++_bannerRequest;
        if (card == null)
        {
            Banner = null;
            return;
        }
        try
        {
            string? path = BannerPathFor(card.Game);
            if (path == null)
            {
                Banner = null;
                if (_fetchBanner == null) return;
                // None kept yet: looked for as Game Details looks, once the game has stayed selected a moment.
                await Task.Delay(500);
                if (request != _bannerRequest) return;
                path = await _fetchBanner(card.Game);
                if (path == null || request != _bannerRequest) return;
            }
            DateTime stamp = File.GetLastWriteTimeUtc(path);
            for (var node = _bannerCache.First; node != null; node = node.Next)
            {
                if (node.Value.Path != path || node.Value.Stamp != stamp) continue;
                _bannerCache.Remove(node);
                _bannerCache.AddFirst(node);
                Banner = node.Value.Image;
                return;
            }
            // A short wait, so running along the strip doesn't read every banner it passes.
            await Task.Delay(120);
            if (request != _bannerRequest) return;
            // As sharp as the screen it's on: a 4K TV gets the full 3840 banner, a 1080p screen 1920 (and less memory each).
            int sharpest = ScreenPixelWidth();
            var image = await Task.Run(() => IconExtractorService.LoadBitmapSafely(path, GameDetailsViewModel.HeroDecodeWidth(path, sharpest)));
            if (request != _bannerRequest) return;
            // One kept from before Steam's 3840 banners were fetched: that one replaces it in the background, for next time.
            HeroArtService.Shared.SharpenKept(card.Game);
            if (image != null)
            {
                _bannerCache.AddFirst((path, stamp, image));
                // A 3840 banner is four times the memory of a 1920 one: fewer are kept.
                while (_bannerCache.Count > (sharpest > 1920 ? BannerCacheSize / 2 : BannerCacheSize)) _bannerCache.RemoveLast();
            }
            Banner = image;
        }
        catch (Exception ex)
        {
            LoggingService.Warn("Showcase", $"Could not show the banner for '{card.Name}': {ex.Message}");
            if (request == _bannerRequest) Banner = null;
        }
    }

    private bool _bannersReleased;

    /// <summary>
    /// Lets go of the banner showing and those kept, while a game plays: on a 4K screen each is about 19 MB.
    /// <see cref="RestoreBanner"/> reads the current one again.
    /// </summary>
    public (int Count, long Bytes) ReleaseBanners()
    {
        var images = _bannerCache.Select(b => b.Image).Append(_banner).OfType<System.Windows.Media.Imaging.BitmapSource>().Distinct().ToList();
        _bannerRequest++; // one still loading is dropped
        _bannerCache.Clear();
        Banner = null;
        _bannersReleased = true;
        return (images.Count, images.Sum(i => (long)i.PixelWidth * i.PixelHeight * 4));
    }

    /// <summary>Reads the current game's banner again after <see cref="ReleaseBanners"/>; nothing when they weren't.
    /// Done when the banner shows (or there is none).</summary>
    public Task RestoreBanner()
    {
        if (!_bannersReleased) return Task.CompletedTask;
        _bannersReleased = false;
        if (!_isShown) return Task.CompletedTask; // read when the Showcase shows
        var load = LoadBannerAsync(_current);
        load.LogFailures("Showcase");
        return load;
    }

    /// <summary>How wide, in pixels, the banner can show: the main window or the main screen, between 1920 and 3840.</summary>
    private static int ScreenPixelWidth()
    {
        try
        {
            if (System.Windows.Application.Current?.MainWindow is not { } main) return 1920;
            double scale = System.Windows.Media.VisualTreeHelper.GetDpi(main).DpiScaleX;
            // The window itself (in Fullscreen mode, the TV it fills), or the main screen, whichever is wider.
            double widest = Math.Max(main.ActualWidth, System.Windows.SystemParameters.PrimaryScreenWidth) * scale;
            return (int)Math.Clamp(Math.Round(widest), 1920, GameDetailsViewModel.MaxHeroDecodeWidth);
        }
        catch (Exception ex)
        {
            LoggingService.Swallowed("Showcase", ex, "measuring the screen for the banner");
            return 1920;
        }
    }

    /// <summary>The banner already on disk for a game: the one chosen for it, else the one kept. Nothing is fetched here.</summary>
    internal static string? BannerPathFor(GameEntry game) =>
        HeroArtService.CustomPath(game) ?? HeroArtService.Shared.CachedPath(game.SteamAppId, game.Id);
}
