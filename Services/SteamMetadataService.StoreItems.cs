using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using TrayTrigger.Models;

namespace TrayTrigger.Services;

/// <summary>
/// Steam's player tags and age rating. Neither is in the store's appdetails answer: both come from the store's own
/// item lookup (IStoreBrowseService/GetItems on api.steampowered.com, no key, up to 50 games a call), which gives tags
/// as numbers; their names come from IStoreService/GetTagList, kept beside the cache and read again once a month.
/// Valve uses both for its store and doesn't document them for other apps: if either stops answering, a game simply
/// has no tags or rating, and nothing else changes.
/// </summary>
public partial class SteamMetadataService
{
    /// <summary>How many games one store lookup asks about: Steam answers 50 at a time.</summary>
    internal const int StoreItemBatch = 50;

    /// <summary>The tags kept for a game; Game Details shows the first few that its other lines don't already say.</summary>
    internal const int MaxTags = 20;

    private static readonly TimeSpan TagNamesMaxAge = TimeSpan.FromDays(30);
    private static readonly SemaphoreSlim TagNamesGate = new(1, 1);
    private static Dictionary<int, string>? _tagNames;
    private static int _catchUpRunning;

    private static string TagNamesFilePath => Path.Combine(Path.GetDirectoryName(CacheFilePath) ?? string.Empty, "steam-tags.json");

    /// <summary>One game's tags and rating, as the store lookup gave them.</summary>
    internal sealed record StoreItem(List<string> Tags, string? AgeRatingCode, List<string> ContentWarnings);

    /// <summary>A game the store lookup doesn't know (delisted, or not a store app): asked once, as a found one is.</summary>
    private static StoreItem NotFound => new([], null, []);

    /// <summary>
    /// Adds Steam's tags and age rating to details just fetched. Non-fatal: when Steam doesn't answer, the saved copy's are
    /// kept (none for a game not saved before, which the startup catch-up then asks about).
    /// </summary>
    private static async Task FetchStoreItemAsync(string appId, SteamAppDetails details, CancellationToken ct)
    {
        var items = await FetchStoreItemsAsync([appId], ct).ConfigureAwait(false);
        if (items != null)
        {
            Apply(items.TryGetValue(appId, out var item) ? item : NotFound, details);
            return;
        }
        if (TryGetCached(appId, out var saved) && saved is { StoreItemsChecked: true })
            Apply(new StoreItem(saved.Tags, saved.AgeRatingCode, saved.ContentWarnings), details);
    }

    internal static void Apply(StoreItem item, SteamAppDetails details)
    {
        details.Tags = item.Tags;
        details.AgeRatingCode = item.AgeRatingCode;
        details.ContentWarnings = item.ContentWarnings;
        details.StoreItemsChecked = true;
    }

    /// <summary>
    /// Saved details from before tags and ratings get both now, 50 games a call, so Game Details and Smart Search have
    /// them without each game's page being opened. A copy at data version 4 is then up to date; an older one is still
    /// fetched in full when its page opens, for what else it lacks. Runs once at a time; skipped while "Refresh game info" is Never.
    /// </summary>
    public static async Task CatchUpStoreItemsAsync(IEnumerable<string> appIds, CancellationToken ct = default)
    {
        if (Interlocked.Exchange(ref _catchUpRunning, 1) == 1) return;
        try
        {
            var due = new List<SteamAppDetails>();
            foreach (var id in appIds.Where(i => !string.IsNullOrWhiteSpace(i)).Select(i => i.Trim()).Distinct(StringComparer.OrdinalIgnoreCase))
                if (TryGetCached(id, out var cached) && cached is { StoreItemsChecked: false }) due.Add(cached);
            if (due.Count == 0) return;

            int added = 0;
            foreach (var batch in due.Chunk(StoreItemBatch))
            {
                var items = await FetchStoreItemsAsync(batch.Select(d => d.AppId).ToList(), ct).ConfigureAwait(false);
                if (items == null) break; // Steam isn't answering: try again next start
                lock (CacheLock)
                {
                    foreach (var details in batch)
                    {
                        Apply(items.TryGetValue(details.AppId, out var item) ? item : NotFound, details);
                        if (details.DataVersion == 4) details.DataVersion = SteamAppDetails.CurrentDataVersion;
                        added++;
                    }
                    SaveCacheLocked();
                }
            }
            if (added > 0) LoggingService.Verbose("SteamMetadata", $"Added Steam's tags and age rating to {added} saved game(s).");
        }
        catch (Exception ex)
        {
            LoggingService.Verbose("SteamMetadata", $"Couldn't add Steam's tags and age ratings: {ex.Message}");
        }
        finally
        {
            Interlocked.Exchange(ref _catchUpRunning, 0);
        }
    }

    /// <summary>
    /// The store's tags and rating for up to 50 games, by App ID; a game Steam doesn't know isn't in it. Null when Steam
    /// didn't answer, or its tag names couldn't be had (every tag would be dropped as unknown and the games saved without).
    /// </summary>
    internal static async Task<Dictionary<string, StoreItem>?> FetchStoreItemsAsync(IReadOnlyList<string> appIds, CancellationToken ct)
    {
        var found = new Dictionary<string, StoreItem>(StringComparer.OrdinalIgnoreCase);
        var ids = appIds.Where(i => int.TryParse(i, out _)).Select(int.Parse).Take(StoreItemBatch).ToList();
        if (ids.Count == 0) return found;
        try
        {
            var names = await TagNamesAsync(ct).ConfigureAwait(false);
            if (names.Count == 0) return null;
            // ESRB ratings, as TrayTrigger's other Steam calls are for the US store.
            string input = JsonSerializer.Serialize(new
            {
                ids = ids.Select(id => new { appid = id }),
                context = new { language = "english", country_code = "US" },
                data_request = new { include_tag_count = MaxTags, include_ratings = true },
            });
            string url = "https://api.steampowered.com/IStoreBrowseService/GetItems/v1/?input_json=" + Uri.EscapeDataString(input);
            using var timeoutCts = LinkedTimeoutCts(ct, JsonCallTimeout);
            using var resp = await HttpClient.GetAsync(url, timeoutCts.Token).ConfigureAwait(false);
            if (!resp.IsSuccessStatusCode) return null;
            await using var stream = await resp.Content.ReadAsStreamAsync(timeoutCts.Token).ConfigureAwait(false);
            using var doc = await JsonDocument.ParseAsync(stream, cancellationToken: timeoutCts.Token).ConfigureAwait(false);
            if (!doc.RootElement.TryGetProperty("response", out _)) return null;
            foreach (var (appId, item) in ParseStoreItems(doc.RootElement, names)) found[appId] = item;
            return found;
        }
        catch (Exception ex)
        {
            LoggingService.Verbose("SteamMetadata", $"No tags or age rating from Steam: {ex.Message}");
            return null;
        }
    }

    /// <summary>Reads the store lookup's answer: each found game's tag names (most used first) and ESRB rating.</summary>
    internal static IEnumerable<(string AppId, StoreItem Item)> ParseStoreItems(JsonElement root, IReadOnlyDictionary<int, string> names)
    {
        if (!root.TryGetProperty("response", out var response) || !response.TryGetProperty("store_items", out var items)
            || items.ValueKind != JsonValueKind.Array) yield break;
        foreach (var item in items.EnumerateArray())
        {
            if (!item.TryGetProperty("appid", out var idProp) || !idProp.TryGetInt64(out long appId)) continue;
            if (item.TryGetProperty("success", out var ok) && ok.ValueKind == JsonValueKind.Number && ok.GetInt32() != 1) continue;

            var tags = new List<(string Name, long Weight)>();
            if (item.TryGetProperty("tags", out var tagArray) && tagArray.ValueKind == JsonValueKind.Array)
                foreach (var tag in tagArray.EnumerateArray())
                    if (tag.TryGetProperty("tagid", out var t) && t.TryGetInt32(out int tagId) && names.TryGetValue(tagId, out var name))
                        tags.Add((name, tag.TryGetProperty("weight", out var w) && w.TryGetInt64(out long weight) ? weight : 0));

            string? code = null;
            var warnings = new List<string>();
            if (item.TryGetProperty("game_rating", out var rating) && rating.ValueKind == JsonValueKind.Object
                && rating.TryGetProperty("rating", out var r) && r.ValueKind == JsonValueKind.String
                && AgeRating.FromSteamCode(r.GetString()) != null)
            {
                code = r.GetString()!.Trim().ToLowerInvariant();
                if (rating.TryGetProperty("descriptors", out var d) && d.ValueKind == JsonValueKind.Array)
                    warnings.AddRange(d.EnumerateArray().Where(x => x.ValueKind == JsonValueKind.String)
                        .Select(x => x.GetString()!.Trim()).Where(x => x.Length > 0));
            }

            yield return (appId.ToString(System.Globalization.CultureInfo.InvariantCulture),
                new StoreItem(tags.OrderByDescending(t => t.Weight).Select(t => t.Name).Take(MaxTags).ToList(), code, warnings));
        }
    }

    /// <summary>Steam's tag names by number: from the file beside the cache while it is under a month old, else from Steam.</summary>
    private static async Task<IReadOnlyDictionary<int, string>> TagNamesAsync(CancellationToken ct)
    {
        await TagNamesGate.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            if (_tagNames != null) return _tagNames;
            string path = TagNamesFilePath;
            Dictionary<int, string>? saved = null;
            try
            {
                if (File.Exists(path)) saved = JsonSerializer.Deserialize<Dictionary<int, string>>(File.ReadAllText(path));
            }
            catch (Exception ex) { LoggingService.Verbose("SteamMetadata", $"Steam's saved tag names couldn't be read: {ex.Message}"); }
            if (saved is { Count: > 0 } && DateTime.UtcNow - File.GetLastWriteTimeUtc(path) < TagNamesMaxAge) return _tagNames = saved;

            var fresh = await FetchTagNamesAsync(ct).ConfigureAwait(false);
            if (fresh.Count > 0)
            {
                try
                {
                    Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                    File.WriteAllText(path, JsonSerializer.Serialize(fresh));
                }
                catch (Exception ex) { LoggingService.Verbose("SteamMetadata", $"Steam's tag names couldn't be saved: {ex.Message}"); }
                return _tagNames = fresh;
            }
            // Steam didn't answer: an old list is better than none, and isn't kept, so it's asked for again next time.
            return saved ?? new Dictionary<int, string>();
        }
        finally
        {
            TagNamesGate.Release();
        }
    }

    private static async Task<Dictionary<int, string>> FetchTagNamesAsync(CancellationToken ct)
    {
        var names = new Dictionary<int, string>();
        try
        {
            using var timeoutCts = LinkedTimeoutCts(ct, JsonCallTimeout);
            using var resp = await HttpClient.GetAsync("https://api.steampowered.com/IStoreService/GetTagList/v1/?language=english", timeoutCts.Token).ConfigureAwait(false);
            if (!resp.IsSuccessStatusCode) return names;
            await using var stream = await resp.Content.ReadAsStreamAsync(timeoutCts.Token).ConfigureAwait(false);
            using var doc = await JsonDocument.ParseAsync(stream, cancellationToken: timeoutCts.Token).ConfigureAwait(false);
            if (doc.RootElement.TryGetProperty("response", out var response) && response.TryGetProperty("tags", out var tags) && tags.ValueKind == JsonValueKind.Array)
                foreach (var tag in tags.EnumerateArray())
                    if (tag.TryGetProperty("tagid", out var id) && id.TryGetInt32(out int tagId) && tag.TryGetProperty("name", out var n)
                        && n.GetString() is { Length: > 0 } name)
                        names[tagId] = name.Trim();
        }
        catch (Exception ex)
        {
            LoggingService.Verbose("SteamMetadata", $"No tag names from Steam: {ex.Message}");
        }
        return names;
    }
}
