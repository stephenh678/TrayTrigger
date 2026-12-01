using System;
using System.Collections.Generic;
using System.Linq;
using TrayTrigger.Models;

namespace TrayTrigger.Services;

/// <summary>
/// The genres a store lists for a game, from the details TrayTrigger already saved (Steam's first, then RAWG's), for
/// Change Category's Add Steam Genres button. Read from the disk cache only: no network request, so it works offline,
/// and a game that was never looked up has none.
/// </summary>
public static class StoreGenres
{
    /// <summary>The store's name and its genres for <paramref name="game"/>; null when nothing is saved for it.</summary>
    public static (string Source, IReadOnlyList<string> Genres)? For(GameEntry game)
    {
        if (!string.IsNullOrWhiteSpace(game.SteamAppId)
            && SteamMetadataService.TryGetCached(game.SteamAppId, out var steam)
            && Clean(steam?.Genres) is { Count: > 0 } steamGenres)
        {
            return ("Steam", steamGenres);
        }
        if (game.RawgId > 0 && RawgService.TryGetCached(game.RawgId, out var rawg) && Clean(rawg?.Genres) is { Count: > 0 } rawgGenres)
        {
            return ("RAWG", rawgGenres);
        }
        return null;
    }

    /// <summary>
    /// The genres once each, the one the automatic category would pick (<see cref="GenreRules.PrimaryOf"/>, Indie only
    /// when nothing else is listed) first: added to a game with no category, it becomes the first one, as a scan would.
    /// </summary>
    private static List<string> Clean(IEnumerable<string>? genres)
    {
        var list = (genres ?? Enumerable.Empty<string>())
            .Select(g => g?.Trim() ?? string.Empty)
            .Where(g => g.Length > 0)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
        string primary = GenreRules.PrimaryOf(list);
        if (primary.Length > 0 && list.Remove(primary)) list.Insert(0, primary);
        return list;
    }
}
