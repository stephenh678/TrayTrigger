using System;
using System.Globalization;
using System.IO;
using System.Net;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace TrayTrigger.Services;

/// <summary>
/// The page that plays one Steam trailer. Steam has no link to a single trailer (its store page plays its own featured
/// one) and lists no plain video file any more, only streams, so a small page is written beside the Media tab's cache
/// holding the trailer's name and its H.264 HLS stream, played by hls.js (bundled, Apache-2.0, written beside the page
/// with its licence). Steam's video servers (video.akamai.steamstatic.com) let any page fetch the stream.
/// <para>Game Details' trailer viewer shows the page in WebView2 (<see cref="Write"/> with <c>embedded</c>): no title
/// (the viewer has its caption), and the keys the viewer uses (Esc, Left, Right) sent to it. Without WebView2 the page
/// opens in the player's own browser instead (<see cref="Open"/>), with the browser's own controls, full screen and
/// volume. Either way, if the stream won't play the page offers the store page.</para>
/// </summary>
public static class TrailerPage
{
    /// <summary>Beside the Media tab's pictures. Written again as needed, so a cleared cache costs nothing.</summary>
    public static readonly string PageDirectory = Path.Combine(SteamMediaService.MediaDirectory, "Player");

    private const string PlayerFile = "hls.min.js";
    private const string LicenceFile = "hls.js-LICENSE.txt";

    /// <summary>What a key the viewer uses is sent as, from the page to the viewer (WebView2's web message).</summary>
    public const string KeyEscape = "Escape", KeyPrevious = "ArrowLeft", KeyNext = "ArrowRight", KeyFullScreen = "f";

    /// <summary>Test seam: opens the written page. The real one is the default browser, through ShellOpen.</summary>
    internal static Func<string, bool> OpenPage { get; set; } = path => ShellOpen.Open(path, "SteamMedia", "the trailer page", quiet: true);

    /// <summary>
    /// Writes the trailer's page and opens it in the browser. False, and nothing opened, for a stream that isn't on
    /// Steam's own servers or a page that couldn't be written; the caller then opens the store page instead.
    /// </summary>
    public static bool Open(string streamUrl, string trailerName, string gameName, string? storeUrl, string? directory = null)
    {
        RemoveOldBrowserPages(directory);
        return Write(streamUrl, trailerName, gameName, storeUrl, embedded: false, directory) is { } page && OpenPage(page);
    }

    /// <summary>The trailer viewer's WebView2 files (its cache of the stream while one plays), beside TrayTrigger's other local data.</summary>
    public static readonly string WebViewDataFolder = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "TrayTrigger", "WebView2");

    /// <summary>
    /// At startup, before any trailer can play: what trailers left when TrayTrigger ended while one played (closed, ended
    /// from Task Manager, a crash, Windows shutting down), which the viewer's close would otherwise have cleared:
    /// WebView2's own files (nothing in them is needed again: it makes them afresh), the viewer's pages, and the pages
    /// opened in the browser more than a day ago. First instance only: another copy's trailer may be playing.
    /// </summary>
    public static void RemoveLeftovers(string? webViewDataFolder = null, string? directory = null)
    {
        string webView = webViewDataFolder ?? WebViewDataFolder;
        try
        {
            if (Directory.Exists(webView)) Directory.Delete(webView, recursive: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // A WebView2 process from the copy that just closed may still hold a file: the viewer's next close clears it.
            LoggingService.Swallowed("SteamMedia", ex, "removing what the trailer viewer left");
        }
        RemoveViewerPages(directory);
        RemoveOldBrowserPages(directory);
    }

    /// <summary>How long a page opened in the browser is kept: long enough for the browser to have read it, and for a reload.</summary>
    internal static readonly TimeSpan BrowserPageKept = TimeSpan.FromDays(1);

    /// <summary>The viewer's pages, once it closes: each is written again when its trailer next plays.</summary>
    public static void RemoveViewerPages(string? directory = null) => RemovePages(directory, "viewer-*.html", TimeSpan.Zero);

    /// <summary>Pages opened in the browser more than <see cref="BrowserPageKept"/> ago.</summary>
    internal static void RemoveOldBrowserPages(string? directory = null) => RemovePages(directory, "trailer-*.html", BrowserPageKept);

    private static void RemovePages(string? directory, string pattern, TimeSpan olderThan)
    {
        string folder = directory ?? PageDirectory;
        try
        {
            if (!Directory.Exists(folder)) return;
            foreach (string page in Directory.EnumerateFiles(folder, pattern))
            {
                if (DateTime.UtcNow - File.GetLastWriteTimeUtc(page) >= olderThan) File.Delete(page);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            LoggingService.Swallowed("SteamMedia", ex, "removing old trailer pages");
        }
    }

    /// <summary>
    /// Writes the trailer's page, with the player and its licence beside it, and returns its path; null for a stream that
    /// isn't on Steam's own servers or a page that couldn't be written. <paramref name="embedded"/> is the viewer's page.
    /// </summary>
    public static string? Write(string streamUrl, string trailerName, string gameName, string? storeUrl, bool embedded, string? directory = null)
    {
        if (!SteamMetadataService.IsSteamMediaUrl(streamUrl)) return null;
        string folder = directory ?? PageDirectory;
        try
        {
            Directory.CreateDirectory(folder);
            WriteBundled(folder, PlayerFile);
            WriteBundled(folder, LicenceFile);
            string page = Path.Combine(folder, PageName(streamUrl, embedded));
            File.WriteAllText(page, Html(streamUrl, trailerName, gameName, storeUrl, embedded), new UTF8Encoding(false));
            return page;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            LoggingService.Warn("SteamMedia", $"Couldn't write the trailer page for '{trailerName}': {ex.Message}");
            return null;
        }
    }

    /// <summary>One page per trailer (and per kind), named from its stream's address, so trailers opened one after the other each keep theirs.</summary>
    internal static string PageName(string streamUrl, bool embedded = false)
    {
        string path = new Uri(streamUrl).AbsolutePath;
        string hash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(path)))[..16].ToLowerInvariant();
        return (embedded ? "viewer-" : "trailer-") + hash + ".html";
    }

    /// <summary>
    /// The page: the trailer on the app's own background, the browser's controls, and a line offering the store page when
    /// the stream won't play. The browser's page has the trailer's and game's names as its title; the viewer's has none
    /// (the viewer shows them), starts playing at once, with sound, and sends Esc, Left and Right to the viewer (Space and
    /// Enter pause and resume here). Every value from Steam is encoded for where it goes (HTML text, or a JSON string in
    /// the script), and the store link is only ever Steam's store.
    /// </summary>
    internal static string Html(string streamUrl, string trailerName, string gameName, string? storeUrl, bool embedded = false)
    {
        string title = WebUtility.HtmlEncode(string.IsNullOrWhiteSpace(gameName) ? trailerName : $"{trailerName} · {gameName}");
        string src = JsonSerializer.Serialize(streamUrl);
        string store = storeUrl != null && storeUrl.StartsWith("https://store.steampowered.com/", StringComparison.OrdinalIgnoreCase)
            ? WebUtility.HtmlEncode(storeUrl)
            : string.Empty;
        string storeLink = store.Length > 0 ? $" <a href=\"{store}\">Open the Steam store page</a>, where it plays too." : string.Empty;
        string heading = embedded ? string.Empty : $"<h1>{title}</h1>";
        string background = embedded ? "transparent" : Css("BrushBackground");
        string keys = embedded
            ? $$"""
              // The viewer's keys go to the viewer, wherever focus is in the page; Space and Enter pause and resume here.
              const toViewer = new Set([{{JsonSerializer.Serialize(KeyEscape)}}, {{JsonSerializer.Serialize(KeyPrevious)}}, {{JsonSerializer.Serialize(KeyNext)}}]);
              // Full screen (the viewer's, or the video's own button), the arrows seek, as in any player.
              const isFull = () => document.fullscreenElement || document.body.classList.contains("full");
              document.addEventListener("keydown", (event) => {
                if (isFull() && (event.key === "ArrowLeft" || event.key === "ArrowRight")) {
                  event.preventDefault();
                  event.stopPropagation();
                  seekBy(event.key === "ArrowLeft" ? -5 : 5);
                } else if (document.fullscreenElement && event.key === "Escape") {
                  event.preventDefault();
                  event.stopPropagation();
                  document.exitFullscreen();
                } else if (event.key === "f" || event.key === "F") {
                  // Full screen is the viewer's to do: a page can't go full screen on a key sent from outside it.
                  event.preventDefault();
                  event.stopPropagation();
                  if (window.chrome && window.chrome.webview) window.chrome.webview.postMessage({{JsonSerializer.Serialize(KeyFullScreen)}});
                } else if (toViewer.has(event.key)) {
                  event.preventDefault();
                  event.stopPropagation();
                  if (window.chrome && window.chrome.webview) window.chrome.webview.postMessage(event.key);
                } else if (event.key === " " || event.key === "Enter") {
                  event.preventDefault();
                  event.stopPropagation();
                  togglePause();
                }
              }, true);
              """
            : string.Empty;

        return $$"""
            <!DOCTYPE html>
            <html lang="en">
            <head>
            <meta charset="utf-8">
            <title>{{title}}</title>
            <style>
              html, body { margin: 0; height: 100%; background: {{background}}; color: {{Css("BrushTextPrimary")}}; font-family: "Segoe UI", sans-serif; overflow: hidden; }
              body { display: flex; flex-direction: column; }
              h1 { font-size: 16px; font-weight: 600; margin: 12px 16px; }
              video { flex: 1; min-height: 0; width: 100%; background: {{background}}; outline: none; }
              p { margin: 12px 16px; color: {{Css("BrushTextSecondary")}}; }
              a { color: {{Css("BrushAccentText")}}; }
              /* The viewer full screen: the trailer on black, as a player's full screen is. */
              body.full, body.full video { background: black; }
            </style>
            </head>
            <body>
            {{heading}}
            <video id="trailer" controls playsinline></video>
            <p id="failed" hidden>This trailer couldn't be played here.{{storeLink}}</p>
            <script src="{{PlayerFile}}"></script>
            <script>
              const src = {{src}};
              const video = document.getElementById("trailer");
              const failed = () => { document.getElementById("failed").hidden = false; };
              // A browser may hold back sound until the page is clicked: then the controls' Play starts it.
              const play = () => video.play().catch(() => {});
              window.togglePause = () => { if (video.paused) play(); else video.pause(); };
              window.seekBy = (seconds) => { video.currentTime = Math.max(0, Math.min(video.duration || 0, video.currentTime + seconds)); };
              {{keys}}
              if (window.Hls && Hls.isSupported()) {
                const hls = new Hls();
                hls.on(Hls.Events.ERROR, (event, data) => { if (data.fatal) failed(); });
                hls.on(Hls.Events.MANIFEST_PARSED, play);
                hls.loadSource(src);
                hls.attachMedia(video);
              } else if (video.canPlayType("application/vnd.apple.mpegurl")) {
                video.src = src;
                video.addEventListener("error", failed);
                play();
              } else {
                failed();
              }
            </script>
            </body>
            </html>
            """;
    }

    /// <summary>A Colors.xaml color as CSS, so the page sits in the app's theme.</summary>
    private static string Css(string brushKey)
    {
        var c = AppPalette.ColorOf(brushKey);
        return string.Format(CultureInfo.InvariantCulture, "rgba({0},{1},{2},{3:0.###})", c.R, c.G, c.B, c.A / 255.0);
    }

    /// <summary>Writes a bundled file beside the page, unless the same one is already there.</summary>
    private static void WriteBundled(string folder, string name)
    {
        using var resource = Assembly.GetExecutingAssembly().GetManifestResourceStream("TrailerPage/" + name)
            ?? throw new IOException($"The bundled {name} is missing from TrayTrigger.");
        string path = Path.Combine(folder, name);
        if (File.Exists(path) && new FileInfo(path).Length == resource.Length) return;
        using var file = new FileStream(path, FileMode.Create, FileAccess.Write, FileShare.Read);
        resource.CopyTo(file);
    }
}
