using System;
using System.Collections.Generic;
using System.IO;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace TrayTrigger.Services;

/// <summary>
/// The pictures on Game Details' Media tab: a store page's screenshots and trailer stills, from Steam's own image servers
/// (the addresses <see cref="SteamMetadataService.ParseMedia"/> kept, the same servers as the poster and banner, so
/// nothing new is contacted). Nothing is fetched until the tab is opened. The small copies the grid shows are kept under
/// <c>Media\{SteamAppId}\</c>, so the tab opens at once the next time; a full-size screenshot is read for the viewer and
/// not kept. Anything here can be fetched again, so a backup leaves it out, and removing the game's last library entry
/// removes its folder (<see cref="GameDataCleanup"/>).
/// </summary>
public sealed class SteamMediaService
{
    /// <summary>Beside the poster and banner caches.</summary>
    public static readonly string MediaDirectory = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "TrayTrigger", "Media");

    private static readonly HttpClient Http = new(new SocketsHttpHandler
    {
        PooledConnectionLifetime = TimeSpan.FromMinutes(15),
        EnableMultipleHttp2Connections = true
    })
    {
        MaxResponseContentBufferSize = MetadataHttpLimits.MaxResponseBytes,
        Timeout = Timeout.InfiniteTimeSpan
    };

    private static readonly TimeSpan DownloadTimeout = TimeSpan.FromSeconds(30);

    // A page's eight stills and two trailers at once is plenty; the rest wait their turn.
    private readonly SemaphoreSlim _downloads = new(4, 4);
    private readonly string _directory;

    public SteamMediaService(string? directory = null) => _directory = directory ?? MediaDirectory;

    /// <summary>One for the app: what it keeps is filed by game, not by window.</summary>
    public static readonly SteamMediaService Shared = new();

    /// <summary>Test seam: where the bytes come from.</summary>
    internal Func<string, CancellationToken, Task<byte[]?>> DownloadBytes { get; set; } = DownloadFromWebAsync;

    /// <summary>Where a small copy is kept: the game's folder, a name made from the picture's address (its ?t= version left out). Null for an address or App ID that can't be one.</summary>
    internal string? CachePathFor(string appId, string url)
    {
        if (!UrlProtocolHelper.IsValidSteamAppId(appId) || !SteamMetadataService.IsSteamMediaUrl(url)) return null;
        string path = new Uri(url).AbsolutePath;
        string name = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(path)))[..20].ToLowerInvariant();
        return Path.Combine(_directory, appId.Trim(), name + ".jpg");
    }

    /// <summary>The small copy of a screenshot or trailer still on disk, fetched first when it isn't; null when it can't be had.</summary>
    public async Task<string?> GetThumbnailPathAsync(string appId, string url, CancellationToken ct = default)
    {
        string? path = CachePathFor(appId, url);
        if (path == null) return null;
        if (IsKept(path)) return path;

        byte[]? bytes = await FetchAsync(url, ct).ConfigureAwait(false);
        if (bytes == null) return null;
        try
        {
            return await SteamMetadataService.WritePosterFileSafelyAsync(path, bytes, ct).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            LoggingService.Swallowed("SteamMedia", ex, "keeping a screenshot's small copy");
            return null;
        }
    }

    /// <summary>A full-size screenshot for the viewer, not kept on disk; null when it can't be had.</summary>
    public Task<byte[]?> GetFullImageAsync(string url, CancellationToken ct = default) =>
        SteamMetadataService.IsSteamMediaUrl(url) ? FetchAsync(url, ct) : Task.FromResult<byte[]?>(null);

    /// <summary>Removes a game's kept pictures, for a game no library entry has any more.</summary>
    internal static void DeleteFor(string appId, string? directory = null)
    {
        if (!UrlProtocolHelper.IsValidSteamAppId(appId)) return;
        string folder = Path.Combine(directory ?? MediaDirectory, appId.Trim());
        try
        {
            if (Directory.Exists(folder)) Directory.Delete(folder, recursive: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            LoggingService.Swallowed("SteamMedia", ex, "removing a removed game's screenshots");
        }
    }

    /// <summary>
    /// Removes every game's kept pictures but those of <paramref name="linked"/>, the App IDs library entries have: the
    /// removed game's, and any kept for a listing no entry links to (shown without linking the game, or the one a Change
    /// Match moved it off). The trailer page's own folder isn't an App ID's and stays.
    /// </summary>
    internal static void DeleteAllBut(IReadOnlySet<string> linked, string? directory = null)
    {
        string root = directory ?? MediaDirectory;
        try
        {
            if (!Directory.Exists(root)) return;
            foreach (string folder in Directory.EnumerateDirectories(root))
            {
                string appId = Path.GetFileName(folder);
                if (UrlProtocolHelper.IsValidSteamAppId(appId) && !linked.Contains(appId)) DeleteFor(appId, root);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            LoggingService.Swallowed("SteamMedia", ex, "removing screenshots no game uses");
        }
    }

    private static bool IsKept(string path)
    {
        try { return File.Exists(path) && new FileInfo(path).Length > 1000; }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Unreadable reads as not kept: it is fetched again.
            return false;
        }
    }

    /// <summary>The picture's bytes when they are a real image; null otherwise, or when Steam can't be reached.</summary>
    private async Task<byte[]?> FetchAsync(string url, CancellationToken ct)
    {
        await _downloads.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            byte[]? bytes = await DownloadBytes(url, ct).ConfigureAwait(false);
            return bytes != null && bytes.Length > 1000 && SteamMetadataService.IsDecodableImage(bytes) ? bytes : null;
        }
        catch (Exception ex) when (ex is HttpRequestException or IOException || (ex is OperationCanceledException && !ct.IsCancellationRequested))
        {
            // Offline, or Steam slow to answer: the tile keeps its placeholder.
            LoggingService.Verbose("SteamMedia", $"Couldn't fetch {url}: {ex.Message}");
            return null;
        }
        finally
        {
            _downloads.Release();
        }
    }

    private static async Task<byte[]?> DownloadFromWebAsync(string url, CancellationToken ct)
    {
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        cts.CancelAfter(DownloadTimeout);
        using var response = await Http.GetAsync(url, cts.Token).ConfigureAwait(false);
        return response.IsSuccessStatusCode ? await response.Content.ReadAsByteArrayAsync(cts.Token).ConfigureAwait(false) : null;
    }
}
