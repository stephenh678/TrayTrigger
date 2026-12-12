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

/// <summary>The Showcase strip's last tile in Fullscreen mode, when the strip leaves games out: it opens them all as a grid.</summary>
public sealed class ShowcaseMoreTile
{
    public ShowcaseMoreTile(int total, ICommand open)
    {
        Total = total;
        OpenCommand = open;
    }

    public int Total { get; }
    public string Label => $"All {Total} games";
    public ICommand OpenCommand { get; }
}

/// <summary>
/// The Library's Showcase view: the selected game's banner over the theme's picture, its name, facts and Play, and a
/// strip of posters along the bottom.
/// <para>
/// In the window the strip is every game the header shows, in the header's sort. In Fullscreen mode it is the games
/// most recently played first, and on All Games only those played lately (<see cref="StripFor{T}"/>), then a tile
/// that opens them all as a grid; the grid keeps the Library's sort.
/// </para>
/// </summary>
public sealed class ShowcaseViewModel : ViewModelBase
{
    /// <summary>All Games in Fullscreen mode: games played this many days back show in the strip...</summary>
    internal const int RecentDays = 30;
    /// <summary>...at least this many (topped up with the next most recent)...</summary>
    internal const int MinRecent = 8;
    /// <summary>...and at most this many.</summary>
    internal const int MaxRecent = 20;

    private readonly LibraryViewModel _library;
    private readonly Func<GameEntry, Task<string?>>? _fetchBanner;
    private readonly Dispatcher _dispatcher;
    private bool _rebuildQueued;
    private bool _startOver;

    /// <param name="fetchBanner">Looks for a game's banner online, as Game Details does, when none is on disk yet; null for none.</param>
    public ShowcaseViewModel(LibraryViewModel library, Func<GameEntry, Task<string?>>? fetchBanner = null)
    {
        _library = library;
        _fetchBanner = fetchBanner;
        _dispatcher = Dispatcher.CurrentDispatcher;
        ((INotifyCollectionChanged)library.FilteredGames).CollectionChanged += (_, _) => QueueRebuild();
        OpenGridCommand = new RelayCommand(() => OpenGridRequested?.Invoke());
        PlayCommand = new RelayCommand(() => { if (Current?.LaunchCommand.CanExecute(null) == true) Current.LaunchCommand.Execute(null); }, () => Current != null);
        DetailsCommand = new RelayCommand(() => Current?.ViewDetailsCommand.Execute(null), () => Current != null);
        QueueRebuild();
    }

    /// <summary>The strip: <see cref="GameCardViewModel"/>s, and in Fullscreen mode perhaps a <see cref="ShowcaseMoreTile"/> last.</summary>
    public ObservableCollection<object> Strip { get; } = new();

    /// <summary>
    /// The Showcase is the view on screen (the Library page keeps this up to date). The strip is kept either way, so LT/RT
    /// in Game Details' side panel go along it only while it shows.
    /// </summary>
    public bool IsShown { get; set; }

    /// <summary>Fullscreen mode's "All N games" tile was chosen.</summary>
    public event Action? OpenGridRequested;

    public ICommand OpenGridCommand { get; }
    public ICommand PlayCommand { get; }
    public ICommand DetailsCommand { get; }

    private bool _isFullScreen;
    /// <summary>Set by the window as Fullscreen mode comes and goes: the strip's order and length follow it.</summary>
    public bool IsFullScreen
    {
        get => _isFullScreen;
        set
        {
            if (!SetProperty(ref _isFullScreen, value)) return;
            // Fullscreen mode starts on the game played last; the window, on the first in its sort.
            _startOver = true;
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
            LoadBannerAsync(value).LogFailures("Showcase");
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
        if (ReferenceEquals(card, _current)) LoadBannerAsync(card).LogFailures("Showcase");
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
    /// <summary>Over the strip: the tab and how many games it has, and in Fullscreen mode that they are the recent ones.</summary>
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
        var (games, rest) = StripFor(shown, c => c.Game.LastPlayed, recentFirst: _isFullScreen, cap: _isFullScreen && allGames, DateTime.UtcNow);

        var wanted = new List<object>(games);
        if (rest > 0) wanted.Add(new ShowcaseMoreTile(shown.Count, OpenGridCommand));
        if (!SameItems(wanted))
        {
            Strip.Clear();
            foreach (var item in wanted) Strip.Add(item);
        }

        string tab = allGames ? "All Games"
            : !string.IsNullOrEmpty(_library.SelectedCollection) ? _library.SelectedCollection
            : _library.SelectedCategory;
        StripLabel = rest > 0 ? $"{tab} · Played lately ({games.Count})" : $"{tab} ({shown.Count})";

        if (_startOver || _current == null || !games.Contains(_current)) Current = games.FirstOrDefault();
        _startOver = false;
    }

    private bool SameItems(List<object> wanted)
    {
        if (wanted.Count != Strip.Count) return false;
        for (int i = 0; i < wanted.Count; i++)
        {
            if (wanted[i] is ShowcaseMoreTile more && Strip[i] is ShowcaseMoreTile was) { if (more.Total != was.Total) return false; }
            else if (!ReferenceEquals(wanted[i], Strip[i])) return false;
        }
        return true;
    }

    /// <summary>
    /// What the strip shows from <paramref name="inSortOrder"/>, and how many it leaves out. In the window: all of them,
    /// in that order. In Fullscreen mode: most recently played first (never played last, in that order). With
    /// <paramref name="cap"/>, only those played within <see cref="RecentDays"/> days, but at least <see cref="MinRecent"/>
    /// and at most <see cref="MaxRecent"/>; nothing is left out when that would leave out none or only a few.
    /// </summary>
    internal static (List<T> Shown, int LeftOut) StripFor<T>(IReadOnlyList<T> inSortOrder, Func<T, DateTime?> lastPlayed, bool recentFirst, bool cap, DateTime nowUtc)
    {
        if (!recentFirst) return (inSortOrder.ToList(), 0);
        // A stable sort: games never played, or played at the same moment, keep the Library's order.
        var recent = inSortOrder
            .Select((item, index) => (item, index, when: lastPlayed(item)))
            .OrderByDescending(x => x.when.HasValue)
            .ThenByDescending(x => x.when ?? DateTime.MinValue)
            .ThenBy(x => x.index)
            .Select(x => x.item)
            .ToList();
        if (!cap) return (recent, 0);

        DateTime since = nowUtc.AddDays(-RecentDays);
        int lately = inSortOrder.Count(i => lastPlayed(i) is { } w && ToUtc(w) >= since);
        int take = Math.Clamp(lately, MinRecent, MaxRecent);
        // A tile for two or three more games is a worse way to reach them than the strip itself.
        if (recent.Count <= take + 3) return (recent, 0);
        return (recent.Take(take).ToList(), recent.Count - take);
    }

    private static DateTime ToUtc(DateTime when) => when.Kind == DateTimeKind.Local ? when.ToUniversalTime() : when;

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
