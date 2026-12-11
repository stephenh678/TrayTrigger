using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using TrayTrigger.Models;

namespace TrayTrigger.Services;

/// <summary>
/// The wide banner Game Details shows behind a game's name. Steam keeps one for most games
/// (<c>library_hero_2x.jpg</c> at 3840 wide for a 4K TV, else <c>library_hero.jpg</c> at 1920, on the same servers as the
/// library poster, so nothing new is contacted);
/// SteamGridDB, when the player has given it a key, fills in a game Steam has none for, and finds one
/// by name for a game with no Steam listing. Kept under <c>Heroes\</c> by Steam App ID, or by the
/// game's own id, so a game is asked at most once: a miss is remembered for a week.
/// </summary>
public sealed class HeroArtService
{
    /// <summary>Beside the poster cache. Anything here can be fetched again, so a backup leaves it out.</summary>
    public static readonly string HeroesDirectory = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "TrayTrigger", "Heroes");

    /// <summary>A game nothing was found for is not asked again for this long.</summary>
    internal static readonly TimeSpan RetryAfter = TimeSpan.FromDays(7);

    // A real banner is far wider than tall (Steam's is 1920x620); anything near square is some other picture.
    private const double MinAspect = 1.8;

    private static readonly HttpClient Http = MetadataHttpLimits.CreateClient();

    private static readonly TimeSpan DownloadTimeout = TimeSpan.FromSeconds(30);
    private static readonly SteamGridDbService GridDb = new();

    private readonly string _directory;

    public HeroArtService(string? directory = null) => _directory = directory ?? HeroesDirectory;

    /// <summary>One for the app: the banners it keeps are filed by game, not by window.</summary>
    public static readonly HeroArtService Shared = new();

    // Test seams: the three places a banner can come from.
    internal Func<string, CancellationToken, Task<byte[]?>> DownloadBytes { get; set; } = DownloadFromWebAsync;
    internal Func<string, string, CancellationToken, Task<byte[]?>> GridByAppId { get; set; } =
        (appId, key, ct) => GridDb.GetBestHeroBytesAsync(appId, key, ct);
    internal Func<string, string, CancellationToken, Task<NamedGridArt?>> GridByName { get; set; } =
        (name, key, ct) => GridDb.GetBestHeroBytesByNameAsync(name, key, ct);

    /// <summary>What a banner is filed under: the Steam App ID, else the game's own id. Null when neither can be a file name.</summary>
    internal static string? KeyFor(string? steamAppId, string gameId)
    {
        if (UrlProtocolHelper.IsValidSteamAppId(steamAppId)) return steamAppId!.Trim();
        return GameDataCleanup.IsSafeKey(gameId) ? gameId : null;
    }

    /// <summary>The banner already on disk for this game, or null.</summary>
    public string? CachedPath(string? steamAppId, string gameId)
    {
        string? key = KeyFor(steamAppId, gameId);
        if (key == null) return null;
        string path = Path.Combine(_directory, $"{key}.jpg");
        try
        {
            return File.Exists(path) && new FileInfo(path).Length > 1000 ? path : null;
        }
        catch (IOException)
        {
            // A file that cannot be read now is the same as no banner yet: it is fetched again.
            return null;
        }
    }

    /// <summary>The banner the player chose for this game, when its file is still there.</summary>
    public static string? CustomPath(GameEntry game) =>
        !string.IsNullOrWhiteSpace(game.HeroImagePath) && File.Exists(game.HeroImagePath) ? game.HeroImagePath : null;

    /// <summary>
    /// The banner for a game: the one the player chose, else from disk, else fetched and kept. Null when there is none, which is
    /// remembered so the next open does not ask again until <see cref="RetryAfter"/> has passed.
    /// </summary>
    /// <param name="steamAppId">The game's Steam App ID, or the one Steam matched it to by name.</param>
    /// <param name="steamGridDbApiKey">The player's SteamGridDB key, or null for Steam's banner only.</param>
    /// <param name="minSimilarity">How closely a SteamGridDB title found by name must resemble the game's.</param>
    public async Task<string?> GetHeroPathAsync(GameEntry game, string? steamAppId, string? steamGridDbApiKey, double minSimilarity, CancellationToken ct = default)
    {
        if (CustomPath(game) is { } custom) return custom;
        return await GetAutomaticPathAsync(game, steamAppId, steamGridDbApiKey, minSimilarity, ct).ConfigureAwait(false);
    }

    /// <summary>
    /// Forgets what was kept (and any note that none was found) and looks again, ignoring a banner the player chose:
    /// Edit Game's "Find again", which shows what Automatic would give.
    /// </summary>
    public async Task<string?> RefetchAsync(GameEntry game, string? steamAppId, string? steamGridDbApiKey, double minSimilarity, CancellationToken ct = default)
        => await GetAutomaticPathAsync(game, steamAppId, steamGridDbApiKey, minSimilarity, ct, ignoreKept: true).ConfigureAwait(false);

    /// <param name="ignoreKept">Look again whatever is kept or noted. What is kept stays until a new banner is in hand, so a look that fails (offline) loses nothing.</param>
    private async Task<string?> GetAutomaticPathAsync(GameEntry game, string? steamAppId, string? steamGridDbApiKey, double minSimilarity, CancellationToken ct, bool ignoreKept = false)
    {
        string? key = KeyFor(steamAppId, game.Id);
        if (key == null) return null;

        string miss = Path.Combine(_directory, $"{key}.none");
        bool hasKey = !string.IsNullOrWhiteSpace(steamGridDbApiKey);
        if (!ignoreKept)
        {
            if (CachedPath(steamAppId, game.Id) is { } cached)
            {
                QueueSharperSteamBanner(key, steamAppId, cached);
                return cached;
            }
            try
            {
                // A note made before there was a SteamGridDB key does not stand once there is one: that site may have what Steam has not.
                if (File.Exists(miss) && DateTime.UtcNow - File.GetLastWriteTimeUtc(miss) < RetryAfter && !(hasKey && !NoteWasMadeWithKey(miss))) return null;
            }
            catch (IOException)
            {
                // An unreadable note is the same as none.
            }
        }

        try
        {
            var found = await FetchAsync(game, steamAppId, steamGridDbApiKey, minSimilarity, ct).ConfigureAwait(false);
            if (found.Bytes is not { } bytes)
            {
                // Only an answer of "none" is remembered. A look that could not finish (offline, a server error) is asked again next time.
                if (!found.Incomplete) RememberMiss(miss, hasKey);
                return ignoreKept ? CachedPath(steamAppId, game.Id) : null;
            }

            string saved = await SteamMetadataService.WritePosterFileSafelyAsync(Path.Combine(_directory, $"{key}.jpg"), bytes, ct).ConfigureAwait(false);
            // Steam was asked for its 3840 banner first and this is the 1920 one: it has none, so it isn't asked again for a
            // while. Not when the ask for it didn't get an answer (a server that couldn't be reached): next time asks again.
            if (UrlProtocolHelper.IsValidSteamAppId(steamAppId) && !found.Incomplete && PixelWidth(bytes) <= RegularWidth) NoteNoSharpBanner(key);
            try { if (File.Exists(miss)) File.Delete(miss); } catch (IOException) { /* an old note beside a banner is harmless */ }
            return saved;
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            // The page was closed before the banner arrived; nothing is kept and nothing is noted as missing.
            return null;
        }
        catch (Exception ex)
        {
            LoggingService.Warn("HeroArt", $"Could not fetch the banner for '{game.Name}': {ex.Message}");
            return null;
        }
    }

    /// <summary>
    /// What a look found: the banner, or nothing; and whether a source could not be asked (so "nothing" is not yet an answer,
    /// and a 1920 banner found doesn't yet mean Steam has no 3840 one).
    /// </summary>
    private readonly record struct Found(byte[]? Bytes, bool Incomplete);

    private async Task<Found> FetchAsync(GameEntry game, string? steamAppId, string? gridKey, double minSimilarity, CancellationToken ct)
    {
        bool incomplete = false;

        // A source that cannot be reached is skipped, and the look is marked unfinished.
        async Task<T?> Ask<T>(Func<Task<T?>> source) where T : class
        {
            try { return await source().ConfigureAwait(false); }
            catch (Exception ex) when (ex is HttpRequestException or IOException or TaskCanceledException && !ct.IsCancellationRequested)
            {
                // Not an answer: the look is unfinished, and nothing is noted as missing.
                incomplete = true;
                return null;
            }
        }

        if (UrlProtocolHelper.IsValidSteamAppId(steamAppId))
        {
            string id = steamAppId!.Trim();
            // On each server, the 3840-wide banner first (sharp on a 4K TV), then the 1920 one most games also have.
            foreach (string host in SteamHosts(id))
            foreach (string file in new[] { SharpFile, "library_hero.jpg" })
            {
                // Incomplete when an ask before it went unanswered: the 3840 one may be there after all.
                if (UsableBanner(await Ask(() => DownloadBytes(host + file, ct)).ConfigureAwait(false)) is { } steam) return new Found(steam, incomplete);
            }

            if (!string.IsNullOrWhiteSpace(gridKey)
                && UsableBanner(await Ask(() => GridByAppId(id, gridKey, ct)).ConfigureAwait(false)) is { } byId)
                return new Found(byId, incomplete);
        }

        // A game Steam lists has its banner under its App ID; a name search is for a game with no listing, where a loose hit could be another title's art.
        if (!UrlProtocolHelper.IsValidSteamAppId(steamAppId)
            && !string.IsNullOrWhiteSpace(gridKey) && !string.IsNullOrWhiteSpace(game.Name)
            && await Ask(async () => (object?)await GridByName(game.Name, gridKey, ct).ConfigureAwait(false)).ConfigureAwait(false) is NamedGridArt named)
        {
            // The community search can hand back a loosely related game; a wrong banner is worse than none.
            if (SteamSearchService.CalculateSimilarity(game.Name, named.MatchedName) >= minSimilarity)
                return new Found(UsableBanner(named.Bytes), incomplete);
            LoggingService.Verbose("HeroArt", $"Rejected the SteamGridDB banner for '{game.Name}': matched '{named.MatchedName}', too dissimilar.");
        }

        return new Found(null, incomplete);
    }

    private const string SharpFile = "library_hero_2x.jpg";
    // Steam's regular banner is 1920 wide: a wider one is already its sharp one (3840), and is never asked for again.
    private const int RegularWidth = 1920;

    private static string[] SteamHosts(string id) =>
    [
        $"https://shared.fastly.steamstatic.com/store_item_assets/steam/apps/{id}/",
        $"https://cdn.akamai.steamstatic.com/steam/apps/{id}/",
        $"https://cdn.cloudflare.steamstatic.com/steam/apps/{id}/",
    ];

    private readonly HashSet<string> _sharpening = new();

    /// <summary>
    /// The Showcase has shown a game's kept banner: as when Game Details opens the game, one kept from before the 3840-wide
    /// ones were fetched is replaced by Steam's in the background. A banner the player chose is left as it is.
    /// </summary>
    public void SharpenKept(GameEntry game)
    {
        if (CustomPath(game) != null || KeyFor(game.SteamAppId, game.Id) is not { } key) return;
        if (CachedPath(game.SteamAppId, game.Id) is { } cached) QueueSharperSteamBanner(key, game.SteamAppId, cached);
    }

    /// <summary>
    /// A banner kept from before TrayTrigger asked for the 3840-wide one: in the background, Steam's 3840 banner replaces it,
    /// for the next time it shows. Once per game: a game Steam has none at 3840 for is noted, and asked again after
    /// <see cref="RetryAfter"/>. A banner the player chose is never touched (it isn't the kept one).
    /// </summary>
    private void QueueSharperSteamBanner(string key, string? steamAppId, string cached)
    {
        if (!UrlProtocolHelper.IsValidSteamAppId(steamAppId)) return;
        string note = Path.Combine(_directory, $"{key}.no2x");
        try
        {
            if (File.Exists(note) && DateTime.UtcNow - File.GetLastWriteTimeUtc(note) < RetryAfter) return;
        }
        catch (IOException)
        {
            // A note that can't be read now: left until the next look, rather than asking Steam on a guess.
            return;
        }
        lock (_sharpening) { if (!_sharpening.Add(key)) return; }
        _ = Task.Run(async () =>
        {
            try
            {
                if (PixelWidth(cached) > RegularWidth) return;
                bool answered = false;
                foreach (string host in SteamHosts(steamAppId!.Trim()))
                {
                    byte[]? bytes;
                    try { bytes = await DownloadBytes(host + SharpFile, CancellationToken.None).ConfigureAwait(false); }
                    catch (Exception ex) when (ex is HttpRequestException or IOException or TaskCanceledException)
                    {
                        // This server can't be reached: the next one is tried, and none reached is no answer.
                        continue;
                    }
                    answered = true;
                    if (UsableBanner(bytes) is { } sharp && PixelWidth(sharp) > RegularWidth)
                    {
                        await SteamMetadataService.WritePosterFileSafelyAsync(cached, sharp, CancellationToken.None).ConfigureAwait(false);
                        LoggingService.Verbose("HeroArt", $"Replaced the banner kept for App ID {steamAppId} with Steam's 3840-wide one.");
                        return;
                    }
                    break;
                }
                // Steam said it has none at 3840 (not just unreachable): not asked again for a while.
                if (answered) NoteNoSharpBanner(key);
            }
            catch (Exception ex)
            {
                LoggingService.Swallowed("HeroArt", ex, "replacing a kept banner with the 3840-wide one");
            }
            finally
            {
                lock (_sharpening) _sharpening.Remove(key);
            }
        });
    }

    private void NoteNoSharpBanner(string key)
    {
        try
        {
            Directory.CreateDirectory(_directory);
            File.WriteAllText(Path.Combine(_directory, $"{key}.no2x"), DateTime.UtcNow.ToString("O"));
        }
        catch (Exception ex)
        {
            LoggingService.Swallowed("HeroArt", ex, "noting that Steam has no 3840-wide banner");
        }
    }

    /// <summary>A picture's width in pixels, from its header; 0 when it can't be read.</summary>
    internal static int PixelWidth(string path)
    {
        try
        {
            using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            using var img = System.Drawing.Image.FromStream(stream, useEmbeddedColorManagement: false, validateImageData: false);
            return img.Width;
        }
        catch (Exception)
        {
            // Unreadable is "not the sharp one": the caller only asks Steam again, which is harmless.
            return 0;
        }
    }

    private static int PixelWidth(byte[] bytes)
    {
        try
        {
            using var ms = new MemoryStream(bytes);
            using var img = System.Drawing.Image.FromStream(ms, useEmbeddedColorManagement: false, validateImageData: false);
            return img.Width;
        }
        catch (Exception)
        {
            // Not a picture that can be measured: treated as not wider than 1920, so it never replaces a kept banner.
            return 0;
        }
    }

    /// <summary>The bytes when they are a real, wide picture; otherwise null.</summary>
    internal static byte[]? UsableBanner(byte[]? bytes)
    {
        if (bytes == null || bytes.Length <= 1000 || !SteamMetadataService.IsDecodableImage(bytes)) return null;
        try
        {
            using var ms = new MemoryStream(bytes);
            using var img = System.Drawing.Image.FromStream(ms);
            return img.Height > 0 && (double)img.Width / img.Height >= MinAspect ? bytes : null;
        }
        catch (Exception ex)
        {
            LoggingService.Swallowed("HeroArt", ex, "measuring a downloaded banner");
            return null;
        }
    }

    /// <summary>The note says whether the look that made it had a SteamGridDB key (its last line is "key"); an older note does not.</summary>
    private static bool NoteWasMadeWithKey(string path)
    {
        try { return File.ReadAllText(path).EndsWith("\nkey", StringComparison.Ordinal); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // A note that cannot be read stands: asking again is not worth a guess.
            return true;
        }
    }

    private void RememberMiss(string path, bool hadKey)
    {
        try
        {
            Directory.CreateDirectory(_directory);
            File.WriteAllText(path, DateTime.UtcNow.ToString("O") + (hadKey ? "\nkey" : "\nnokey"));
        }
        catch (Exception ex)
        {
            LoggingService.Swallowed("HeroArt", ex, "noting that no banner was found");
        }
    }

    private static async Task<byte[]?> DownloadFromWebAsync(string url, CancellationToken ct)
    {
        try
        {
            using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            cts.CancelAfter(DownloadTimeout);
            using var response = await Http.GetAsync(url, cts.Token).ConfigureAwait(false);
            if (response.IsSuccessStatusCode) return await response.Content.ReadAsByteArrayAsync(cts.Token).ConfigureAwait(false);
            // A server that is struggling has not said there is no banner; any other refusal (404) has.
            if ((int)response.StatusCode >= 500 || response.StatusCode == HttpStatusCode.TooManyRequests)
                throw new HttpRequestException($"HTTP {(int)response.StatusCode}");
            return null;
        }
        // Unreachable or timed out: not an answer. The caller notes the look as unfinished and tries the next address.
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            throw new HttpRequestException("The request timed out.");
        }
    }
}
