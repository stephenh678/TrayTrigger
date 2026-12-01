using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using TrayTrigger.Models;

namespace TrayTrigger.Services;

public partial class SteamMetadataService
{
    // No client-wide Timeout: it would apply to image downloads too (a 600x900 2x poster over a
    // slow connection needs much longer than a JSON API call does). Each call below applies its
    // own appropriately-sized per-request timeout via a linked CancellationTokenSource instead.
    private static readonly HttpClient HttpClient = new(new SocketsHttpHandler
    {
        PooledConnectionLifetime = TimeSpan.FromMinutes(15),
        EnableMultipleHttp2Connections = true
    })
    {
        // Everything these calls fetch is buffered in memory. JSON is kilobytes and a poster a few
        // megabytes, so a response past this is a broken or hostile server, not a bigger image.
        MaxResponseContentBufferSize = MetadataHttpLimits.MaxResponseBytes,
        Timeout = Timeout.InfiniteTimeSpan
    };

    private static readonly TimeSpan JsonCallTimeout = TimeSpan.FromSeconds(5);
    private static readonly TimeSpan ImageDownloadTimeout = TimeSpan.FromSeconds(30);

    private static CancellationTokenSource LinkedTimeoutCts(CancellationToken ct, TimeSpan timeout)
    {
        var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        cts.CancelAfter(timeout);
        return cts;
    }

    private static readonly ConcurrentDictionary<string, SemaphoreSlim> AppLocks = new(StringComparer.OrdinalIgnoreCase);
    private static readonly SteamGridDbService GridDbService = new();

    public static readonly string CoversDirectory = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "TrayTrigger", "Covers");

    public SteamMetadataService()
    {
        try
        {
            if (!Directory.Exists(CoversDirectory))
            {
                Directory.CreateDirectory(CoversDirectory);
            }

            // Migrate covers from legacy Documents\TrayTrigger\Covers if present
            string legacyCovers = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "TrayTrigger", "Covers");
            if (Directory.Exists(legacyCovers))
            {
                foreach (var file in Directory.GetFiles(legacyCovers))
                {
                    string dest = Path.Combine(CoversDirectory, Path.GetFileName(file));
                    if (!File.Exists(dest))
                    {
                        try { File.Copy(file, dest, overwrite: false); } catch (Exception ex) { LoggingService.Swallowed("SteamMetadata", ex, "carrying a cached file over from the old folder"); }
                    }
                }
            }
        }
        catch (Exception ex)
        {
            LoggingService.Warn("SteamMetadata", $"Error initializing covers dir: {ex.Message}");
        }
    }

    // ------------------------------------------------------------------ disk cache
    //
    // Details are persisted to steam-cache.json beside the poster cache, the same shape as
    // RawgService's rawg-cache.json, so Game Details opens instantly and offline and a restart
    // doesn't re-hit Steam for every game. Each entry carries FetchedUtc; the details window
    // decides via MetadataFreshness whether to re-fetch behind the cached copy. Only successful
    // lookups are stored - a transient failure must never be remembered as "no data".

    private static readonly string DefaultCacheFilePath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "TrayTrigger", "steam-cache.json");

    /// <summary>Beside <see cref="CoversDirectory"/>, so the cache folder holds everything fetched.</summary>
    public static string CacheFilePath { get; private set; } = DefaultCacheFilePath;

    private static readonly object CacheLock = new();
    private static Dictionary<string, SteamAppDetails>? _cache;

    /// <summary>Test seam: points the cache at another file (null restores the real one) and
    /// drops the in-memory copy so the next read loads from that file.</summary>
    internal static void UseCacheFileForTests(string? path)
    {
        lock (CacheLock)
        {
            CacheFilePath = path ?? DefaultCacheFilePath;
            _cache = null;
        }
    }

    /// <summary>Cached details for an App ID, from memory or the on-disk cache, without a network request.</summary>
    public static bool TryGetCached(string appId, out SteamAppDetails? details)
    {
        if (!string.IsNullOrWhiteSpace(appId))
        {
            lock (CacheLock)
            {
                if (LoadCacheLocked().TryGetValue(appId.Trim(), out var found))
                {
                    details = found;
                    return true;
                }
            }
        }
        details = null;
        return false;
    }

    private static void Store(SteamAppDetails details)
    {
        lock (CacheLock)
        {
            LoadCacheLocked()[details.AppId] = details;
            SaveCacheLocked();
        }
    }

    /// <summary>
    /// Removes a single AppId's cached details, so the next lookup re-runs the full fetch
    /// chain instead of returning a possibly-stale result (e.g. one whose CoverImagePath points
    /// at a poster file that was since deleted from disk, or a wrong match being replaced).
    /// </summary>
    public static void InvalidateCache(string appId)
    {
        if (string.IsNullOrWhiteSpace(appId))
            return;
        lock (CacheLock)
        {
            if (LoadCacheLocked().Remove(appId.Trim()))
                SaveCacheLocked();
        }
    }

    /// <summary>Batch form of <see cref="InvalidateCache(string)"/> for removing many games at
    /// once: the cache file is rewritten once, not per game. Returns how many entries were dropped.</summary>
    public static int InvalidateCache(IEnumerable<string> appIds)
    {
        var ids = appIds.Where(id => !string.IsNullOrWhiteSpace(id)).Select(id => id.Trim()).ToList();
        if (ids.Count == 0)
            return 0;
        lock (CacheLock)
        {
            var cache = LoadCacheLocked();
            int removed = ids.Count(cache.Remove);
            if (removed > 0)
                SaveCacheLocked();
            return removed;
        }
    }

    /// <summary>Drops every cached entry (Settings › Clear cached game info). Posters are kept.</summary>
    public static void ClearCache()
    {
        lock (CacheLock)
        {
            _cache = new Dictionary<string, SteamAppDetails>(StringComparer.OrdinalIgnoreCase);
            try
            {
                if (File.Exists(CacheFilePath))
                    File.Delete(CacheFilePath);
            }
            catch (Exception ex)
            {
                LoggingService.Warn("SteamMetadata", $"Could not delete Steam cache: {ex.Message}");
            }
        }
    }

    private static Dictionary<string, SteamAppDetails> LoadCacheLocked()
    {
        if (_cache != null)
            return _cache;

        try
        {
            if (File.Exists(CacheFilePath))
            {
                string json = File.ReadAllText(CacheFilePath);
                var loaded = JsonSerializer.Deserialize(json, AppJsonContext.Default.DictionaryStringSteamAppDetails);
                _cache = loaded != null
                    ? new Dictionary<string, SteamAppDetails>(loaded, StringComparer.OrdinalIgnoreCase)
                    : new Dictionary<string, SteamAppDetails>(StringComparer.OrdinalIgnoreCase);
                return _cache;
            }
        }
        catch (Exception ex)
        {
            LoggingService.Warn("SteamMetadata", $"Steam cache unreadable, starting fresh: {ex.Message}");
        }

        _cache = new Dictionary<string, SteamAppDetails>(StringComparer.OrdinalIgnoreCase);
        return _cache;
    }

    private static void SaveCacheLocked()
    {
        if (_cache == null)
            return;

        try
        {
            string? dir = Path.GetDirectoryName(CacheFilePath);
            if (!string.IsNullOrEmpty(dir))
                Directory.CreateDirectory(dir);

            string tmp = CacheFilePath + ".tmp";
            File.WriteAllText(tmp, JsonSerializer.Serialize(_cache, AppJsonContext.Default.DictionaryStringSteamAppDetails));
            File.Move(tmp, CacheFilePath, overwrite: true);
        }
        catch (Exception ex)
        {
            LoggingService.Warn("SteamMetadata", $"Could not save Steam cache: {ex.Message}");
        }
    }

    /// <param name="steamGridDbApiKey">
    /// Optional SteamGridDB API key. When provided, community-sourced vertical grid art is
    /// tried only after Steam's own official library art comes up empty, and before falling
    /// back to a composited banner/header image as a last resort.
    /// </param>
    /// <param name="forceRefresh">
    /// Bypasses the details cache and the on-disk "poster file already exists" check,
    /// re-running the full lookup/download chain even if a (possibly fallback-quality) result was
    /// already cached. Without this, a game that already has a cover - even one from the
    /// composited-banner fallback tier - is never revisited, so e.g. adding a SteamGridDB key
    /// later would never improve an already-imported game's poster.
    /// </param>
    /// <param name="onNoStoreData">
    /// Optional callback invoked with true when Steam responded successfully (HTTP 200) but
    /// explicitly reported no store data for this AppId (`"success": false` - a delisted or
    /// region-locked app), as opposed to a transport/network failure. Callers that want to show
    /// a different message for that case (rather than "check your internet connection") can pass
    /// this instead of the two outcomes being indistinguishable through the null return alone.
    /// </param>
    /// <param name="keepPoster">
    /// With <paramref name="forceRefresh"/>: fresh details, but the poster already saved is kept and nothing is downloaded
    /// for it (Refresh All Game Info, which leaves art to Refresh All Game Posters).
    /// </param>
    public async Task<SteamAppDetails?> GetAppDetailsAsync(string appId, string? steamGridDbApiKey = null, bool forceRefresh = false, CancellationToken cancellationToken = default, Action<bool>? onNoStoreData = null, bool keepPoster = false)
    {
        if (string.IsNullOrWhiteSpace(appId))
            return null;

        string trimmedId = appId.Trim();
        if (!forceRefresh && TryGetCached(trimmedId, out var cached) && !PosterSourceLedger.MayImprove(trimmedId, steamGridDbApiKey))
            return cached;

        // Serialize all fetch/poster-download work per AppId so two callers enriching
        // duplicate GameEntry objects for the same Steam game never race on the same
        // cached poster file (or issue duplicate network requests).
        var appLock = AppLocks.GetOrAdd(trimmedId, _ => new SemaphoreSlim(1, 1));
        await appLock.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            if (!forceRefresh && TryGetCached(trimmedId, out cached))
            {
                // The details are fine; only a banner poster cached before there was a SteamGridDB
                // key gets another look. DownloadAndCachePosterAsync keeps the banner if SteamGridDB
                // has nothing either.
                if (cached != null && PosterSourceLedger.MayImprove(trimmedId, steamGridDbApiKey))
                {
                    string? better = await DownloadAndCachePosterAsync(trimmedId, cached.HeaderImageUrl ?? cached.CapsuleImageUrl, steamGridDbApiKey, false, cancellationToken).ConfigureAwait(false);
                    if (!string.IsNullOrEmpty(better) && better != cached.CoverImagePath)
                    {
                        cached.CoverImagePath = better;
                        Store(cached);
                    }
                }
                return cached;
            }

            var details = new SteamAppDetails
            {
                AppId = trimmedId
            };

            try
            {
                // 1. Fetch Store AppDetails
                string appDetailsUrl = $"https://store.steampowered.com/api/appdetails?appids={trimmedId}&l=english";
                using var appDetailsTimeoutCts = LinkedTimeoutCts(cancellationToken, JsonCallTimeout);
                using var response = await HttpClient.GetAsync(appDetailsUrl, appDetailsTimeoutCts.Token).ConfigureAwait(false);
                if (response.IsSuccessStatusCode)
                {
                    await using var stream = await response.Content.ReadAsStreamAsync(appDetailsTimeoutCts.Token).ConfigureAwait(false);
                    using var doc = await JsonDocument.ParseAsync(stream, cancellationToken: appDetailsTimeoutCts.Token).ConfigureAwait(false);

                    if (doc.RootElement.TryGetProperty(trimmedId, out var appElement) &&
                        appElement.TryGetProperty("success", out var successProp) &&
                        successProp.GetBoolean() &&
                        appElement.TryGetProperty("data", out var data))
                    {
                        ParseAppDetailsData(data, details);
                    }
                    else if (doc.RootElement.TryGetProperty(trimmedId, out var noDataElement) &&
                        noDataElement.TryGetProperty("success", out var noDataSuccessProp) &&
                        !noDataSuccessProp.GetBoolean())
                    {
                        // A real Steam response explicitly saying "no store data for this AppId"
                        // (delisted/region-locked) - distinct from a transport/network failure.
                        onNoStoreData?.Invoke(true);
                    }
                }

                // 2. Fetch Reviews Summary
                await FetchReviewSummaryAsync(trimmedId, details, cancellationToken).ConfigureAwait(false);

                // 3. Fetch News / Patch Notes
                await FetchNewsItemsAsync(trimmedId, details, cancellationToken).ConfigureAwait(false);

                // 4. Download and cache Cover Image (Poster 600x900 or Header)
                string? cachedCover = keepPoster
                    ? KeptPosterPath(trimmedId)
                    : await DownloadAndCachePosterAsync(trimmedId, details.HeaderImageUrl ?? details.CapsuleImageUrl, steamGridDbApiKey, forceRefresh, cancellationToken).ConfigureAwait(false);
                details.CoverImagePath = cachedCover;

                // Only cache genuinely successful lookups. A transient failure or a
                // rate-limited/empty Steam response would otherwise be remembered as
                // "no data" for the rest of the process lifetime, permanently blocking
                // enrichment for this AppId until the app is restarted.
                if (!string.IsNullOrEmpty(details.Name))
                {
                    details.FetchedUtc = DateTime.UtcNow;
                    details.DataVersion = SteamAppDetails.CurrentDataVersion;
                    Store(details);
                    return details;
                }

                return null;
            }
            catch (Exception ex)
            {
                LoggingService.Warn("SteamMetadata", $"Error fetching details for AppId {trimmedId}: {ex.Message}");
                return details.Name.Length > 0 ? details : null;
            }
        }
        finally
        {
            appLock.Release();
        }
    }

    private static void ParseAppDetailsData(JsonElement data, SteamAppDetails details)
    {
        if (data.TryGetProperty("name", out var n))
            details.Name = n.GetString() ?? string.Empty;

        // Developers & Publishers
        if (data.TryGetProperty("developers", out var devs) && devs.ValueKind == JsonValueKind.Array)
        {
            var devList = new List<string>();
            foreach (var d in devs.EnumerateArray())
            {
                string? str = d.GetString();
                if (!string.IsNullOrWhiteSpace(str)) devList.Add(str.Trim());
            }
            details.Developers = string.Join(", ", devList);
        }

        if (data.TryGetProperty("publishers", out var pubs) && pubs.ValueKind == JsonValueKind.Array)
        {
            var pubList = new List<string>();
            foreach (var p in pubs.EnumerateArray())
            {
                string? str = p.GetString();
                if (!string.IsNullOrWhiteSpace(str)) pubList.Add(str.Trim());
            }
            details.Publishers = string.Join(", ", pubList);
        }

        // Release Date
        if (data.TryGetProperty("release_date", out var rd) && rd.TryGetProperty("date", out var rdd))
        {
            details.ReleaseDate = rdd.GetString() ?? string.Empty;
        }

        // Short Description
        if (data.TryGetProperty("short_description", out var sd))
        {
            details.ShortDescription = CleanHtmlText(sd.GetString() ?? string.Empty);
        }

        // The developer's own site: opened by a link on the page, so only a web address is kept.
        if (data.TryGetProperty("website", out var ws) && ws.ValueKind == JsonValueKind.String
            && Uri.TryCreate(ws.GetString(), UriKind.Absolute, out var siteUri)
            && (siteUri.Scheme == Uri.UriSchemeHttp || siteUri.Scheme == Uri.UriSchemeHttps))
        {
            details.Website = siteUri.AbsoluteUri;
        }

        // Images
        if (data.TryGetProperty("header_image", out var hi))
            details.HeaderImageUrl = hi.GetString();

        if (data.TryGetProperty("capsule_imagev5", out var civ5))
            details.CapsuleImageUrl = civ5.GetString();
        else if (data.TryGetProperty("capsule_image", out var ci))
            details.CapsuleImageUrl = ci.GetString();

        // Metacritic
        if (data.TryGetProperty("metacritic", out var mc))
        {
            if (mc.TryGetProperty("score", out var scoreProp) && scoreProp.TryGetInt32(out int score))
                details.MetacriticScore = score;
            if (mc.TryGetProperty("url", out var urlProp))
                details.MetacriticUrl = urlProp.GetString();
        }

        // Genres
        if (data.TryGetProperty("genres", out var genres) && genres.ValueKind == JsonValueKind.Array)
        {
            foreach (var g in genres.EnumerateArray())
            {
                if (g.TryGetProperty("description", out var desc))
                {
                    string? gName = desc.GetString();
                    if (!string.IsNullOrWhiteSpace(gName) && !details.Genres.Contains(gName))
                    {
                        details.Genres.Add(gName.Trim());
                    }
                }
            }
        }

        // Categories / Play Modes
        if (data.TryGetProperty("categories", out var cats) && cats.ValueKind == JsonValueKind.Array)
        {
            foreach (var c in cats.EnumerateArray())
            {
                if (c.TryGetProperty("description", out var cDesc))
                {
                    string? catName = cDesc.GetString();
                    if (IsRelevantPlayMode(catName) && !details.PlayModes.Contains(catName!))
                    {
                        details.PlayModes.Add(catName!);
                    }
                }
            }
        }

        // Controller support explicitly on root
        if (data.TryGetProperty("controller_support", out var cs))
        {
            string? csVal = cs.GetString();
            if (!string.IsNullOrWhiteSpace(csVal))
            {
                string badge = csVal.Equals("full", StringComparison.OrdinalIgnoreCase) ? "Full controller support" : "Partial controller support";
                if (!details.PlayModes.Contains(badge))
                    details.PlayModes.Insert(0, badge);
            }
        }

        ParseMedia(data, details);

        // PC Requirements
        if (data.TryGetProperty("pc_requirements", out var pcr) && pcr.ValueKind == JsonValueKind.Object)
        {
            if (pcr.TryGetProperty("minimum", out var minProp))
            {
                string minRaw = minProp.GetString() ?? string.Empty;
                details.PcRequirementsMin = CleanRequirementsHtml(minRaw, "Minimum:");
            }
            if (pcr.TryGetProperty("recommended", out var recProp))
            {
                string recRaw = recProp.GetString() ?? string.Empty;
                details.PcRequirementsRec = CleanRequirementsHtml(recRaw, "Recommended:");
            }
        }
    }

    /// <summary>
    /// The screenshots and trailers for Game Details' Media tab, from the same answer as the rest of the page. A trailer
    /// keeps its name, its still and its H.264 HLS stream (played by the trailer page, in the trailer viewer or the
    /// browser; Steam lists no plain video file any more). Anything not on Steam's own servers (<see cref="IsSteamMediaUrl"/>) is left out, so
    /// neither the tab nor the trailer page fetches from anywhere else; a stream that isn't is dropped, not the trailer.
    /// </summary>
    internal static void ParseMedia(JsonElement data, SteamAppDetails details)
    {
        details.Trailers.Clear();
        details.Screenshots.Clear();

        if (data.TryGetProperty("movies", out var movies) && movies.ValueKind == JsonValueKind.Array)
        {
            foreach (var movie in movies.EnumerateArray())
            {
                if (movie.ValueKind != JsonValueKind.Object) continue;
                string? still = StringOf(movie, "thumbnail");
                if (!IsSteamMediaUrl(still)) continue;
                string name = CleanHtmlText(StringOf(movie, "name") ?? string.Empty).Trim();
                string? stream = StringOf(movie, "hls_h264");
                details.Trailers.Add(new SteamTrailer
                {
                    Name = name.Length > 0 ? name : "Trailer",
                    ThumbnailUrl = still!,
                    StreamUrl = IsSteamMediaUrl(stream) ? stream! : string.Empty
                });
            }
        }

        if (data.TryGetProperty("screenshots", out var shots) && shots.ValueKind == JsonValueKind.Array)
        {
            foreach (var shot in shots.EnumerateArray())
            {
                if (shot.ValueKind != JsonValueKind.Object) continue;
                string? thumb = StringOf(shot, "path_thumbnail");
                string? full = StringOf(shot, "path_full");
                if (!IsSteamMediaUrl(thumb) || !IsSteamMediaUrl(full)) continue;
                details.Screenshots.Add(new SteamScreenshot { ThumbnailUrl = thumb!, FullUrl = full! });
            }
        }

        static string? StringOf(JsonElement e, string name) =>
            e.TryGetProperty(name, out var p) && p.ValueKind == JsonValueKind.String ? p.GetString() : null;
    }

    /// <summary>An https address on Steam's own servers (*.steamstatic.com), where every store screenshot, trailer still and trailer stream is.</summary>
    internal static bool IsSteamMediaUrl(string? url) =>
        Uri.TryCreate(url, UriKind.Absolute, out var uri)
        && uri.Scheme == Uri.UriSchemeHttps
        && uri.Host.EndsWith(".steamstatic.com", StringComparison.OrdinalIgnoreCase);

    /// <summary>Fewer reviews than this have no percentage worth showing: Steam itself says only how many there are.</summary>
    internal const int MinReviewsForPercent = 10;

    private static async Task FetchReviewSummaryAsync(string appId, SteamAppDetails details, CancellationToken ct)
    {
        try
        {
            // Steam stopped serving /appreviews (the page that carried its own "Very Positive" wording): it now
            // redirects to the store's front page. The histogram still counts the reviews, with no key, so the
            // page says how many are positive rather than a label this app would have to guess at.
            string url = $"https://store.steampowered.com/appreviewhistogram/{Uri.EscapeDataString(appId)}?l=english";
            using var timeoutCts = LinkedTimeoutCts(ct, JsonCallTimeout);
            using var resp = await HttpClient.GetAsync(url, timeoutCts.Token).ConfigureAwait(false);
            if (!resp.IsSuccessStatusCode) return;

            await using var stream = await resp.Content.ReadAsStreamAsync(timeoutCts.Token).ConfigureAwait(false);
            using var doc = await JsonDocument.ParseAsync(stream, cancellationToken: timeoutCts.Token).ConfigureAwait(false);
            ApplyReviewHistogram(doc.RootElement, details);
        }
        catch (Exception ex)
        {
            // Non-fatal: the page simply shows no rating. Logged, so a page Steam has moved is noticed.
            LoggingService.Verbose("SteamMetadata", $"No review counts for AppId {appId}: {ex.Message}");
        }
    }

    /// <summary>
    /// Adds up the positive and negative reviews in Steam's review histogram: "92% positive (14,280 reviews)", or just
    /// "N user reviews" while there are too few for a percentage. Leaves the details alone when there are none.
    /// </summary>
    internal static void ApplyReviewHistogram(JsonElement root, SteamAppDetails details)
    {
        if (!root.TryGetProperty("results", out var results) ||
            !results.TryGetProperty("rollups", out var rollups) ||
            rollups.ValueKind != JsonValueKind.Array)
        {
            return;
        }

        long up = 0, down = 0;
        foreach (var rollup in rollups.EnumerateArray())
        {
            if (rollup.TryGetProperty("recommendations_up", out var u) && u.TryGetInt64(out long upCount)) up += upCount;
            if (rollup.TryGetProperty("recommendations_down", out var d) && d.TryGetInt64(out long downCount)) down += downCount;
        }

        long total = up + down;
        if (total <= 0) return;
        if (total < MinReviewsForPercent)
        {
            details.ReviewSummary = total == 1 ? "1 user review" : $"{total:N0} user reviews";
            return;
        }

        int percent = (int)Math.Round(up * 100.0 / total);
        details.ReviewScorePercent = percent;
        details.ReviewSummary = $"{percent}% positive ({total:N0} reviews)";
    }

    private static async Task FetchNewsItemsAsync(string appId, SteamAppDetails details, CancellationToken ct)
    {
        try
        {
            // Restrict to the developer's own Steam Community announcements (patch notes,
            // official updates). Without the feeds filter the API also returns syndicated
            // third-party RSS (Rock Paper Shotgun, SteamDB, regional outlets like Gamemag.ru)
            // which is often not in English and isn't "the latest about the game" from the
            // developer. Unfiltered, the top 3 for a popular title can be all third-party.
            string url = $"https://api.steampowered.com/ISteamNews/GetNewsForApp/v0002/?appid={appId}&count=5&feeds=steam_community_announcements";
            using var timeoutCts = LinkedTimeoutCts(ct, JsonCallTimeout);
            using var resp = await HttpClient.GetAsync(url, timeoutCts.Token).ConfigureAwait(false);
            if (!resp.IsSuccessStatusCode) return;

            await using var stream = await resp.Content.ReadAsStreamAsync(timeoutCts.Token).ConfigureAwait(false);
            using var doc = await JsonDocument.ParseAsync(stream, cancellationToken: timeoutCts.Token).ConfigureAwait(false);

            if (doc.RootElement.TryGetProperty("appnews", out var an) &&
                an.TryGetProperty("newsitems", out var ni) &&
                ni.ValueKind == JsonValueKind.Array)
            {
                foreach (var item in ni.EnumerateArray())
                {
                    string title = item.TryGetProperty("title", out var t) ? t.GetString() ?? string.Empty : string.Empty;
                    string newsUrl = item.TryGetProperty("url", out var u) ? u.GetString() ?? string.Empty : string.Empty;
                    string author = item.TryGetProperty("author", out var a) ? a.GetString() ?? string.Empty : string.Empty;
                    long unixDate = item.TryGetProperty("date", out var d) && d.TryGetInt64(out long val) ? val : 0;
                    string rawContents = item.TryGetProperty("contents", out var c) ? c.GetString() ?? string.Empty : string.Empty;

                    // Steam marks developer-flagged patch notes with a "patchnotes" tag.
                    bool isPatchNotes = false;
                    if (item.TryGetProperty("tags", out var tags) && tags.ValueKind == JsonValueKind.Array)
                    {
                        foreach (var tag in tags.EnumerateArray())
                        {
                            if (tag.ValueKind == JsonValueKind.String &&
                                string.Equals(tag.GetString(), "patchnotes", StringComparison.OrdinalIgnoreCase))
                            {
                                isPatchNotes = true;
                                break;
                            }
                        }
                    }

                    DateTime dt = unixDate > 0 ? DateTimeOffset.FromUnixTimeSeconds(unixDate).LocalDateTime : DateTime.MinValue;
                    string snippet = CleanHtmlText(rawContents);
                    if (snippet.Length > 170)
                        snippet = snippet.Substring(0, 167).TrimEnd() + "...";

                    if (!string.IsNullOrWhiteSpace(title))
                    {
                        details.NewsItems.Add(new SteamNewsItem
                        {
                            Title = title.Trim(),
                            Url = newsUrl,
                            Author = author,
                            Date = dt,
                            Snippet = snippet,
                            IsPatchNotes = isPatchNotes
                        });
                    }
                }
            }
        }
        catch
        {
            // Non-fatal
        }
    }

    /// <summary>The poster already saved for an App ID, untouched: its file, or the one the saved details name; null when there is none.</summary>
    private static string? KeptPosterPath(string appId)
    {
        if (!UrlProtocolHelper.IsValidSteamAppId(appId)) return null;
        string localPath = Path.Combine(CoversDirectory, $"{appId}.jpg");
        if (File.Exists(localPath)) return localPath;
        return TryGetCached(appId, out var previous) ? previous?.CoverImagePath : null;
    }

    public async Task<string?> DownloadAndCachePosterAsync(string appId, string? fallbackUrl = null, string? steamGridDbApiKey = null, bool forceRefresh = false, CancellationToken ct = default)
    {
        // The App ID becomes a file name and part of a URL; games.json is user-editable.
        if (!UrlProtocolHelper.IsValidSteamAppId(appId)) return null;

        // The cached poster being looked at again, kept if the second look fails outright.
        string? keepOnFailure = null;
        try
        {
            string localPath = Path.Combine(CoversDirectory, $"{appId}.jpg");
            bool hasCached = File.Exists(localPath) && new FileInfo(localPath).Length > 1000;
            if (!forceRefresh && hasCached && !PosterSourceLedger.MayImprove(appId, steamGridDbApiKey))
            {
                return localPath;
            }
            // A cached banner, or a poster from before sources were recorded, with a SteamGridDB key
            // to try: tiers 1 and 2 below get one more look, and the banner stays if neither has art.
            bool upgradingCached = !forceRefresh && hasCached;
            if (upgradingCached)
            {
                keepOnFailure = localPath;
                LoggingService.Info("SteamMetadata", $"Cached poster for AppId {appId} may be a banner stand-in ({PosterSourceLedger.Get(appId)?.ToString() ?? "source unknown"}); checking Steam and SteamGridDB again.");
            }

            // 1. Steam's own official library art first - genuine vertical box art, no
            // processing needed.
            var officialUrls = new List<string>
            {
                $"https://shared.fastly.steamstatic.com/store_item_assets/steam/apps/{appId}/library_600x900_2x.jpg",
                $"https://shared.fastly.steamstatic.com/store_item_assets/steam/apps/{appId}/library_600x900.jpg",
                $"https://cdn.akamai.steamstatic.com/steam/apps/{appId}/library_600x900_2x.jpg",
                $"https://cdn.cloudflare.steamstatic.com/steam/apps/{appId}/library_600x900.jpg",
                $"https://steamcdn-a.akamaihd.net/steam/apps/{appId}/library_600x900.jpg"
            };

            string? officialSaved = await TryDownloadFromUrlsAsync(officialUrls, localPath, ct).ConfigureAwait(false);
            if (officialSaved != null)
            {
                PosterSourceLedger.Set(appId, PosterSource.Steam);
                return officialSaved;
            }

            // 2. Optional: community-sourced vertical art from SteamGridDB, tried only once
            // Steam's own official art comes up empty (e.g. a new/upcoming game).
            if (!string.IsNullOrWhiteSpace(steamGridDbApiKey))
            {
                byte[]? gridBytes = await GridDbService.GetBestVerticalGridBytesAsync(appId, steamGridDbApiKey, ct).ConfigureAwait(false);
                if (gridBytes != null && gridBytes.Length > 1000 && IsDecodableImage(gridBytes))
                {
                    byte[] processed = EnsureVerticalPoster(gridBytes);
                    string gridSaved = await WritePosterFileSafelyAsync(localPath, processed, ct).ConfigureAwait(false);
                    PosterSourceLedger.Set(appId, PosterSource.SteamGridDb);
                    if (upgradingCached)
                        LoggingService.Info("SteamMetadata", $"Replaced the cached poster for AppId {appId} with SteamGridDB poster art.");
                    return gridSaved;
                }
            }

            var bannerSource = string.IsNullOrWhiteSpace(steamGridDbApiKey) ? PosterSource.Banner : PosterSource.BannerAfterSteamGridDb;
            if (upgradingCached)
            {
                // Neither has a poster: the banner already on disk is as good as it gets.
                PosterSourceLedger.Set(appId, bannerSource);
                return localPath;
            }

            // 3. Last resort: whatever banner art Steam does have (hero image, then the
            // store page's header/capsule image), composited into a full vertical poster.
            var fallbackUrls = new List<string>
            {
                $"https://shared.fastly.steamstatic.com/store_item_assets/steam/apps/{appId}/library_hero.jpg",
                $"https://shared.fastly.steamstatic.com/store_item_assets/steam/apps/{appId}/header.jpg",
                $"https://cdn.akamai.steamstatic.com/steam/apps/{appId}/header.jpg"
            };

            if (!string.IsNullOrWhiteSpace(fallbackUrl) && !fallbackUrls.Contains(fallbackUrl))
            {
                fallbackUrls.Add(fallbackUrl);
            }

            string? fallbackSaved = await TryDownloadFromUrlsAsync(fallbackUrls, localPath, ct).ConfigureAwait(false);
            if (fallbackSaved != null)
            {
                PosterSourceLedger.Set(appId, bannerSource);
                return fallbackSaved;
            }
        }
        catch (Exception ex)
        {
            LoggingService.Warn("SteamMetadata", $"Error downloading cover for AppId {appId}: {ex.Message}");
        }

        return keepOnFailure;
    }

    /// <summary>
    /// Fetches SteamGridDB poster art by game NAME (for a game with no Steam App ID) and caches it
    /// as <c>{gameId}.jpg</c> - a stable key that isn't tied to a Steam App ID the game doesn't
    /// have. Art only: SteamGridDB carries no genre or description. Returns the cached path and the
    /// SteamGridDB title the art came from, or null. Applies no similarity guard itself - the
    /// caller inspects <c>MatchedName</c> and decides whether it's close enough to keep.
    /// </summary>
    public async Task<(string Path, string MatchedName)?> DownloadAndCacheGridArtByNameAsync(
        string gameId, string gameName, string steamGridDbApiKey, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(gameId) || string.IsNullOrWhiteSpace(gameName) || string.IsNullOrWhiteSpace(steamGridDbApiKey))
            return null;
        // The ID becomes a file name under Covers, so it must not be able to walk out of it.
        if (!GameDataCleanup.IsSafeKey(gameId)) return null;

        try
        {
            var art = await GridDbService.GetBestVerticalGridBytesByNameAsync(gameName, steamGridDbApiKey, ct).ConfigureAwait(false);
            if (art == null || art.Value.Bytes.Length <= 1000 || !IsDecodableImage(art.Value.Bytes))
                return null;

            string localPath = Path.Combine(CoversDirectory, $"{gameId}.jpg");
            byte[] processed = EnsureVerticalPoster(art.Value.Bytes);
            string saved = await WritePosterFileSafelyAsync(localPath, processed, ct).ConfigureAwait(false);
            return (saved, art.Value.MatchedName);
        }
        catch (Exception ex)
        {
            LoggingService.Warn("SteamMetadata", $"Error downloading name-based cover for '{gameName}': {ex.Message}");
            return null;
        }
    }

    /// <summary>
    /// Tries each candidate URL in order, saving the first response that decodes as a real
    /// image (processed into a vertical poster) to <paramref name="localPath"/>.
    /// Returns the absolute path written to, or null if all candidates failed.
    /// </summary>
    private static async Task<string?> TryDownloadFromUrlsAsync(List<string> urls, string localPath, CancellationToken ct)
    {
        foreach (var url in urls)
        {
            try
            {
                using var timeoutCts = LinkedTimeoutCts(ct, ImageDownloadTimeout);
                using var resp = await HttpClient.GetAsync(url, timeoutCts.Token).ConfigureAwait(false);
                if (resp.IsSuccessStatusCode)
                {
                    byte[] bytes = await resp.Content.ReadAsByteArrayAsync(timeoutCts.Token).ConfigureAwait(false);
                    if (bytes.Length > 1000 && IsDecodableImage(bytes))
                    {
                        byte[] verticalBytes = EnsureVerticalPoster(bytes);
                        return await WritePosterFileSafelyAsync(localPath, verticalBytes, ct).ConfigureAwait(false);
                    }
                }
            }
            catch
            {
                // Try next candidate
            }
        }

        return null;
    }

    /// <summary>
    /// Resiliently writes image bytes to disk with non-exclusive file sharing and retries,
    /// falling back to a unique timestamped filename if the target file is locked by an external process.
    /// </summary>
    public static async Task<string> WritePosterFileSafelyAsync(string localPath, byte[] bytes, CancellationToken ct = default)
    {
        string dir = Path.GetDirectoryName(localPath)!;
        if (!Directory.Exists(dir))
        {
            Directory.CreateDirectory(dir);
        }

        // Written beside the target and moved into place, so an interrupted write (app closed,
        // lookup cancelled) never leaves a truncated poster that the "file exists and is over
        // 1000 bytes" cache check would then keep serving.
        string tempPath = Path.Combine(dir, $"{Path.GetFileName(localPath)}.{Guid.NewGuid():N}.tmp");
        try
        {
            await File.WriteAllBytesAsync(tempPath, bytes, ct).ConfigureAwait(false);

            for (int attempt = 1; ; attempt++)
            {
                try
                {
                    File.Move(tempPath, localPath, overwrite: true);
                    return localPath;
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    // The file is held by something else: tried again, up to five times.
                    if (attempt == 5) break;
                }
                await Task.Delay(100, ct).ConfigureAwait(false);
            }

            // Target still locked by another process: keep the new art under a unique name.
            string altPath = Path.Combine(dir, $"{Path.GetFileNameWithoutExtension(localPath)}_{DateTime.UtcNow.Ticks}.jpg");
            File.Move(tempPath, altPath, overwrite: true);
            return altPath;
        }
        finally
        {
            try { if (File.Exists(tempPath)) File.Delete(tempPath); } catch { /* a stray temp file is harmless */ }
        }
    }

    private const int PosterWidth = 600;
    private const int PosterHeight = 900;

    /// <summary>
    /// Guards against caching a non-image response body (e.g. an HTML error/rate-limit page
    /// that happened to come back with a 200 status and exceed the byte-size check) as a poster.
    /// </summary>
    internal static bool IsDecodableImage(byte[] bytes)
    {
        try
        {
            using var ms = new MemoryStream(bytes);
            using var img = System.Drawing.Image.FromStream(ms);
            return img.Width > 0 && img.Height > 0;
        }
        catch (Exception ex)
        {
            LoggingService.Swallowed("SteamMetadata", ex, "checking a downloaded image");
            return false;
        }
    }

    public static byte[] EnsureVerticalPoster(byte[] inputBytes)
    {
        try
        {
            using var ms = new MemoryStream(inputBytes);
            using var src = System.Drawing.Image.FromStream(ms);

            double aspect = (double)src.Width / src.Height;
            // If it's already in vertical 2:3 proportion (aspect <= 0.85), it's genuine official
            // library art - retain original fidelity untouched.
            if (aspect <= 0.85)
            {
                return inputBytes;
            }

            // No native vertical art was available, so this is a horizontal banner (header,
            // capsule, or hero image). Rather than hard-cropping most of it away to fill a
            // 600x900 frame, composite a full 600x900 "poster" that always shows 100% of the
            // artwork: a blurred, zoomed copy fills the frame so there's never empty space,
            // with the complete, uncropped source letterboxed on top.
            return ComposeFallbackPoster(src);
        }
        catch (Exception ex)
        {
            LoggingService.Swallowed("SteamMetadata", ex, "composing the poster; the plain one is used");
            return inputBytes;
        }
    }

    private static byte[] ComposeFallbackPoster(System.Drawing.Image src)
    {
        using var bmp = new System.Drawing.Bitmap(PosterWidth, PosterHeight);
        using (var g = System.Drawing.Graphics.FromImage(bmp))
        {
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            g.SmoothingMode = SmoothingMode.HighQuality;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;

            // 1. Blurred, zoomed-to-fill background so the frame is never empty.
            using (var blurredBg = CreateBlurredCoverFill(src, PosterWidth, PosterHeight))
            {
                g.DrawImage(blurredBg, 0, 0, PosterWidth, PosterHeight);
            }

            // 2. Darken it so the crisp foreground reads clearly against it.
            using (var overlay = new SolidBrush(Color.FromArgb(140, 10, 10, 14)))
            {
                g.FillRectangle(overlay, 0, 0, PosterWidth, PosterHeight);
            }

            // 3. The complete, uncropped source image, letterboxed on top - every logo,
            //    character, and title survives, unlike a hard center-crop.
            double fitScale = Math.Min((double)PosterWidth / src.Width, (double)PosterHeight / src.Height);
            int fitW = Math.Max(1, (int)Math.Round(src.Width * fitScale));
            int fitH = Math.Max(1, (int)Math.Round(src.Height * fitScale));
            int fitX = (PosterWidth - fitW) / 2;
            int fitY = (PosterHeight - fitH) / 2;
            g.DrawImage(src, fitX, fitY, fitW, fitH);
        }

        using var outMs = new MemoryStream();
        bmp.Save(outMs, ImageFormat.Jpeg);
        return outMs.ToArray();
    }

    /// <summary>
    /// Produces a targetW x targetH bitmap: the source scaled + center-cropped to completely
    /// fill the frame (like CSS background-size:cover), then softened with a cheap
    /// downsample/upsample blur so it reads as ambient backdrop rather than a hard crop.
    /// </summary>
    private static System.Drawing.Bitmap CreateBlurredCoverFill(System.Drawing.Image src, int targetW, int targetH)
    {
        double coverScale = Math.Max((double)targetW / src.Width, (double)targetH / src.Height);
        int scaledW = Math.Max(1, (int)Math.Round(src.Width * coverScale));
        int scaledH = Math.Max(1, (int)Math.Round(src.Height * coverScale));
        int offsetX = (targetW - scaledW) / 2;
        int offsetY = (targetH - scaledH) / 2;

        using var covered = new System.Drawing.Bitmap(targetW, targetH);
        using (var g = System.Drawing.Graphics.FromImage(covered))
        {
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            g.DrawImage(src, offsetX, offsetY, scaledW, scaledH);
        }

        const int blurSampleWidth = 48;
        int blurSampleHeight = Math.Max(1, (int)Math.Round(blurSampleWidth * ((double)targetH / targetW)));

        using var tiny = new System.Drawing.Bitmap(blurSampleWidth, blurSampleHeight);
        using (var g = System.Drawing.Graphics.FromImage(tiny))
        {
            g.InterpolationMode = InterpolationMode.HighQualityBilinear;
            g.DrawImage(covered, 0, 0, blurSampleWidth, blurSampleHeight);
        }

        var blurred = new System.Drawing.Bitmap(targetW, targetH);
        using (var g = System.Drawing.Graphics.FromImage(blurred))
        {
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            g.DrawImage(tiny, 0, 0, targetW, targetH);
        }

        return blurred;
    }

    /// <summary>The Steam categories shown as tags in Game Details: how the game is played, and "HDR available",
    /// which helps with the game's HDR and Auto HDR choice (Auto HDR is for games without HDR of their own).</summary>
    internal static bool IsRelevantPlayMode(string? categoryName)
    {
        if (string.IsNullOrWhiteSpace(categoryName)) return false;
        string lower = categoryName.ToLowerInvariant();
        return lower is "single-player" or "multi-player" or "co-op" or "online co-op" or "lan co-op"
            or "pvp" or "online pvp" or "cross-platform multiplayer" or "full controller support"
            or "steam achievements" or "steam cloud" or "hdr available";
    }

    /// <summary>Steam's category for a game with HDR of its own.</summary>
    internal const string HdrAvailableTag = "HDR available";

    [GeneratedRegex(@"<[^>]+>")]
    private static partial Regex HtmlTagsRegex();

    // Steam announcement bodies use Steam-flavoured BBCode: [p], [br], [h1]-[h6], [b], [i],
    // [list]/[olist]/[*], [url=...], [img src="..."], [previewyoutube=...;full],
    // [dynamiclink href="..."], [table]/[tr]/[td], [spoiler], [code], [hr], [strike] and
    // more. Match any tag generically rather than whitelisting, so new tags don't leak
    // through as literal "[p][/p]" text in the snippet.
    [GeneratedRegex(@"\[/?[a-zA-Z][a-zA-Z0-9_]*(?:[=\s][^\]]*)?\]|\[/?\*\]")]
    private static partial Regex BbCodeRegex();

    // Legacy [img]https://...[/img] form carries the URL as inner text; drop it entirely.
    [GeneratedRegex(@"\[img\][^\[]*\[/img\]", RegexOptions.IgnoreCase)]
    private static partial Regex BbCodeImgBlockRegex();

    [GeneratedRegex(@"\s+")]
    private static partial Regex MultipleWhitespaceRegex();

    internal static string CleanHtmlText(string html)
    {
        if (string.IsNullOrWhiteSpace(html)) return string.Empty;

        // Strip HTML & BBCode
        string text = HtmlTagsRegex().Replace(html, " ");
        text = BbCodeImgBlockRegex().Replace(text, " ");
        text = BbCodeRegex().Replace(text, " ");
        text = WebUtility.HtmlDecode(text);
        text = MultipleWhitespaceRegex().Replace(text, " ").Trim();
        return text;
    }

    private static string CleanRequirementsHtml(string html, string prefixToRemove)
    {
        if (string.IsNullOrWhiteSpace(html)) return string.Empty;

        // Convert <li> to clean bullets
        string formatted = html.Replace("<li>", "\n• ").Replace("</li>", "");
        formatted = formatted.Replace("<br>", "\n").Replace("<br/>", "\n").Replace("<br />", "\n");
        formatted = HtmlTagsRegex().Replace(formatted, " ");
        formatted = WebUtility.HtmlDecode(formatted);

        // Remove prefix like "Minimum:" or "Recommended:"
        if (!string.IsNullOrWhiteSpace(prefixToRemove) && formatted.StartsWith(prefixToRemove, StringComparison.OrdinalIgnoreCase))
        {
            formatted = formatted.Substring(prefixToRemove.Length);
        }

        // Clean up blank lines
        var lines = formatted.Split('\n', StringSplitOptions.RemoveEmptyEntries);
        var cleanLines = new List<string>();
        foreach (var line in lines)
        {
            string t = MultipleWhitespaceRegex().Replace(line, " ").Trim();
            if (!string.IsNullOrWhiteSpace(t))
                cleanLines.Add(t);
        }

        return string.Join("\n", cleanLines).Trim();
    }
}
