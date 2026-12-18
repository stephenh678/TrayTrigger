using System;
using System.Collections.Generic;
using System.Linq;
using TrayTrigger.Models;

namespace TrayTrigger.Services;

/// <summary>
/// What a game's store listing says about it, as Game Details shows it: Steam's player tags, genres, features (co-op,
/// controller support), developer, publisher and age rating, else RAWG's when the game has no Steam listing stored.
/// Read only from what is already stored on this PC, never fetched, so the Library's filter can read it for every game
/// on every keystroke. A game with neither has none, and says so (<see cref="None"/>).
/// </summary>
public sealed record StoreFacts(IReadOnlyList<string> Words, IReadOnlyList<string> PlayModes, AgeRating? Rating)
{
    public static StoreFacts None { get; } = new([], [], null);

    /// <summary>True when a store listing is stored for the game.</summary>
    public bool Known => !ReferenceEquals(this, None);

    public static StoreFacts For(GameEntry game)
    {
        if (game.SteamAppId is { Length: > 0 } appId && SteamMetadataService.TryGetCached(appId, out var steam) && steam != null)
        {
            var rating = steam.Rating;
            return new StoreFacts(
                [.. steam.Tags, .. steam.Genres, .. steam.PlayModes, steam.Developers, steam.Publishers, .. RatingWords(rating)],
                steam.PlayModes, rating);
        }
        if (game.RawgId > 0 && RawgService.TryGetCached(game.RawgId, out var rawg) && rawg != null)
        {
            var rating = AgeRating.FromName(rawg.EsrbRating);
            return new StoreFacts([.. rawg.Genres, .. rawg.PlayModes, rawg.Developer, rawg.Publisher, .. RatingWords(rating)], rawg.PlayModes, rating);
        }
        return None;
    }

    /// <summary>A rating as words: its name ("Mature 17+"), never its short mark, since "M" or "E" alone would match nearly every game.</summary>
    private static IEnumerable<string> RatingWords(AgeRating? rating) => rating == null ? [] : [rating.Name];

    /// <summary>
    /// The features the Library's Filters offer, each found in a listing's play modes by the same words Smart Search's
    /// "games with co-op" uses. Only those some game has are offered.
    /// </summary>
    public static readonly (string Key, string Label, string Needle)[] Features =
    [
        ("coop", "Co-op", "co-op"),
        ("multiplayer", "Multiplayer", "multi"),
        ("singleplayer", "Single-player", "single"),
        ("controller", "Controller support", "controller"),
        ("hdr", "HDR", "hdr"),
        ("cloud", "Steam Cloud", "cloud"),
        ("achievements", "Achievements", "achievement"),
    ];

    public bool HasFeature(string needle) => PlayModes.Any(m => m.Contains(needle, StringComparison.OrdinalIgnoreCase));
}
