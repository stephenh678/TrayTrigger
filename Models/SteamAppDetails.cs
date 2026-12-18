using System;
using System.Collections.Generic;
using System.Text.Json.Serialization;

namespace TrayTrigger.Models;

/// <summary>
/// Store details, review summary, requirements and latest news for a Steam App ID. Persisted to
/// <c>steam-cache.json</c> beside the poster cache (see <see cref="Services.SteamMetadataService"/>)
/// so Game Details opens instantly and offline; <see cref="FetchedUtc"/> drives the background
/// re-fetch under the "Refresh game info" setting.
/// </summary>
public class SteamAppDetails
{
    public string AppId { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string Developers { get; set; } = string.Empty;
    public string Publishers { get; set; } = string.Empty;
    public string ReleaseDate { get; set; } = string.Empty;
    public string ShortDescription { get; set; } = string.Empty;
    public string? HeaderImageUrl { get; set; }
    public string? CapsuleImageUrl { get; set; }
    public string? CoverImagePath { get; set; }
    [JsonIgnore]
    public string StoreUrl => !string.IsNullOrWhiteSpace(AppId) ? $"https://store.steampowered.com/app/{AppId}" : string.Empty;

    /// <summary>The developer's own site as Steam lists it; only an http or https address is kept.</summary>
    public string? Website { get; set; }

    public int? MetacriticScore { get; set; }
    public string? MetacriticUrl { get; set; }
    public string? ReviewSummary { get; set; }

    /// <summary>What a saved copy was fetched with. A copy older than <see cref="CurrentDataVersion"/> is missing something
    /// the page now shows, so it is fetched again the next time the page opens, once, whatever the refresh interval says
    /// (except Never). 1: before 1.7.6; 2: the review rating counted from Steam's histogram; 3: the screenshots and
    /// trailers on the Media tab; 4: each trailer's stream, so it plays in the trailer viewer; 5: Steam's player tags and
    /// the age rating (an older copy gets those two in a batch at startup, <see cref="Services.SteamMetadataService.CatchUpStoreItemsAsync"/>).</summary>
    public int DataVersion { get; set; }

    public const int CurrentDataVersion = 5;

    /// <summary>The first <see cref="DataVersion"/> with the Media tab's trailers and screenshots as it shows them: an older
    /// copy may lack them, so opening the tab asks Steam (a later version, for other things, doesn't).</summary>
    public const int MediaDataVersion = 4;

    /// <summary>Steam's store lookup has answered for this copy (tags and rating, if it has them), so the startup catch-up skips it.</summary>
    public bool StoreItemsChecked { get; set; }

    /// <summary>The tags Steam's players gave it, most used first ("Open World", "Story Rich", "Souls-like"); at most 20.</summary>
    public List<string> Tags { get; set; } = new();

    /// <summary>Steam's code for its ESRB rating ("m", "e10"); null when it has none. <see cref="Rating"/> reads it.</summary>
    public string? AgeRatingCode { get; set; }

    /// <summary>What the rating is for ("Blood and Gore", "Intense Violence"), in Steam's words.</summary>
    public List<string> ContentWarnings { get; set; } = new();

    [JsonIgnore]
    public AgeRating? Rating => AgeRating.FromSteamCode(AgeRatingCode);

    /// <summary>The store page's screenshots, in Steam's order, for Game Details' Media tab. Only Steam's own image servers' addresses are kept.</summary>
    public List<SteamScreenshot> Screenshots { get; set; } = new();

    /// <summary>The store page's trailers, in Steam's order: a name, a still and the stream the trailer page plays.</summary>
    public List<SteamTrailer> Trailers { get; set; } = new();
    public int? ReviewScorePercent { get; set; }

    public List<string> Genres { get; set; } = new();
    /// <summary>The genre used for auto-categorisation - <see cref="GenreRules.PrimaryOf"/>, the same
    /// rule RAWG uses (skips "Indie"). Empty when Steam lists none - nothing is invented, so RAWG's
    /// genre can fill the category instead (every caller guards on empty).</summary>
    [JsonIgnore]
    public string PrimaryGenre => GenreRules.PrimaryOf(Genres);

    public List<string> PlayModes { get; set; } = new();
    public string? PcRequirementsMin { get; set; }
    public string? PcRequirementsRec { get; set; }

    public List<SteamNewsItem> NewsItems { get; set; } = new();

    /// <summary>When this entry was fetched from Steam (UTC). Default for entries written before
    /// the disk cache existed, which the freshness rule treats as stale.</summary>
    public DateTime FetchedUtc { get; set; }
}

/// <summary>One store-page screenshot: a small copy for the grid and the full-size one for the viewer.</summary>
public class SteamScreenshot
{
    public string ThumbnailUrl { get; set; } = string.Empty;
    public string FullUrl { get; set; } = string.Empty;
}

/// <summary>One store-page trailer: its name, a still from it, and its stream.</summary>
public class SteamTrailer
{
    public string Name { get; set; } = string.Empty;
    public string ThumbnailUrl { get; set; } = string.Empty;

    /// <summary>
    /// The trailer's H.264 HLS stream (Steam's <c>hls_h264</c>), which the trailer page plays (<see cref="Services.TrailerPage"/>),
    /// in Game Details' trailer viewer or, without WebView2, in the browser. Empty when Steam lists none; the tile then opens the store page.
    /// </summary>
    public string StreamUrl { get; set; } = string.Empty;
}
