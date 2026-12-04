using System;
using System.Net.Http;

namespace TrayTrigger.Services;

/// <summary>
/// The one way the Steam, SteamGridDB, RAWG, hero art, media and NVIDIA lookups get an HttpClient, so every client has
/// the same connection pooling, response cap and timeout policy. UpdateService keeps its own client: it streams a
/// large installer and sends GitHub's headers.
/// </summary>
internal static class MetadataHttpLimits
{
    /// <summary>32 MB: several times the largest 2x poster, far below anything that hurts.</summary>
    public const long MaxResponseBytes = 32L * 1024 * 1024;

    /// <summary>
    /// The backstop for a client whose calls set their own shorter timeouts (a 5 s JSON call, a 30 s image): no request
    /// on it runs longer than this, even one that forgot its own. Longer than any per-call timeout, so it never cuts one short.
    /// </summary>
    public static readonly TimeSpan MaxRequestTime = TimeSpan.FromSeconds(60);

    /// <summary>
    /// A client for one service, held in a static field. <paramref name="timeout"/> caps every request on it; leave it out
    /// when the calls apply their own per-request timeouts, and <see cref="MaxRequestTime"/> is the cap.
    /// </summary>
    public static HttpClient CreateClient(TimeSpan? timeout = null) => new(new SocketsHttpHandler
    {
        PooledConnectionLifetime = TimeSpan.FromMinutes(15),
        EnableMultipleHttp2Connections = true
    })
    {
        // Everything these calls fetch is buffered in memory. JSON is kilobytes and a poster a few
        // megabytes, so a response past this is a broken or hostile server, not a bigger image.
        MaxResponseContentBufferSize = MaxResponseBytes,
        Timeout = timeout ?? MaxRequestTime
    };
}
