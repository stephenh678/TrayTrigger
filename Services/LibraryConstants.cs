using System;
using System.Collections.Generic;
using TrayTrigger.Models;

namespace TrayTrigger.Services;

/// <summary>
/// The category-name sentinels compared as string literals throughout the library UI/ViewModels
/// (the pseudo-categories "All" and "Favorites", and the "Uncategorized"/"Steam" default category
/// names). Centralized here so they can't drift out of sync between call sites.
/// </summary>
public static class LibraryConstants
{
    public const string AllCategory = "All";
    public const string FavoritesCategory = "Favorites";
    public const string HiddenCategory = "Hidden";
    public const string Uncategorized = "Uncategorized";
    public const string SteamCategory = "Steam";
    public const string GogCategory = "GOG";
    public const string EaCategory = "EA";
    public const string EpicCategory = "Epic";
    public const string UbisoftCategory = "Ubisoft";
    public const string XboxCategory = "Xbox";
    public const string BattleNetCategory = "Battle.net";
    public const string RockstarCategory = "Rockstar";
    public const string AmazonCategory = "Amazon";
    public const string ItchCategory = "itch.io";

    /// <summary>
    /// A game's categories in order: <see cref="GameEntry.Category"/> first (Uncategorized when it has none), then the
    /// extra ones the player added, each once. Uncategorized is never an extra.
    /// </summary>
    public static IReadOnlyList<string> CategoriesOf(GameEntry game) => CategoriesOf(game.Category, game.ExtraCategories);

    /// <summary>
    /// A first category and its extras, in order, each once: the first (Uncategorized when blank), then the extras,
    /// dropping repeats and Uncategorized. Shared by games and tools, which file the same way.
    /// </summary>
    public static IReadOnlyList<string> CategoriesOf(string? category, IEnumerable<string>? extras)
    {
        string first = NormalizeCategory(category);
        var list = new List<string> { first };
        foreach (var extra in extras ?? Array.Empty<string>())
        {
            string name = NormalizeCategory(extra);
            if (string.Equals(name, Uncategorized, StringComparison.OrdinalIgnoreCase)) continue;
            if (list.Exists(c => string.Equals(c, name, StringComparison.OrdinalIgnoreCase))) continue;
            list.Add(name);
        }
        return list;
    }

    /// <summary>The game is in <paramref name="category"/>: its first category or one of its extras.</summary>
    public static bool IsInCategory(GameEntry game, string category)
    {
        foreach (var c in CategoriesOf(game))
            if (string.Equals(c, category, StringComparison.OrdinalIgnoreCase)) return true;
        return false;
    }

    /// <summary>
    /// Sets a game's categories from a list in order: the first becomes <see cref="GameEntry.Category"/>, the rest its
    /// extras. An empty list (every chip removed) leaves it Uncategorized. Repeats and Uncategorized are dropped.
    /// </summary>
    public static void SetCategories(GameEntry game, IEnumerable<string> categories)
    {
        // A new list, never an edit in place: the library is read on other threads (as collections are).
        (game.Category, game.ExtraCategories) = SplitCategories(categories);
    }

    /// <summary>
    /// A list of categories in order as a first category and a new list of extras: repeats and Uncategorized dropped,
    /// and Uncategorized with no extras when none is left.
    /// </summary>
    public static (string First, List<string> Extras) SplitCategories(IEnumerable<string> categories)
    {
        var names = new List<string>();
        foreach (var c in categories)
        {
            string name = NormalizeCategory(c);
            if (string.Equals(name, Uncategorized, StringComparison.OrdinalIgnoreCase)) continue;
            if (names.Exists(n => string.Equals(n, name, StringComparison.OrdinalIgnoreCase))) continue;
            names.Add(name);
        }
        return (names.Count > 0 ? names[0] : Uncategorized,
            names.Count > 1 ? names.GetRange(1, names.Count - 1) : new List<string>());
    }

    /// <summary>True when metadata enrichment may overwrite <paramref name="game"/>'s category with a genre.</summary>
    public static bool IsEnrichableCategory(GameEntry game) => IsEnrichableCategory(game.Category, game);

    /// <summary>
    /// True when metadata enrichment may overwrite <paramref name="category"/> with a genre: it's still
    /// Uncategorized, or the placeholder of <paramref name="game"/>'s own platform ("GOG" on a GOG game) - not
    /// something the user picked. Only the game's own platform counts: a Local game filed under "Amazon" by hand,
    /// before Amazon Games had an integration, keeps the category, though "Amazon" is a placeholder for Amazon games.
    /// </summary>
    public static bool IsEnrichableCategory(string? category, GameEntry game)
        => string.IsNullOrWhiteSpace(category)
           || string.Equals(category, Uncategorized, StringComparison.OrdinalIgnoreCase)
           || string.Equals(category, PlatformCategoryFor(game), StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// The category to store for what a user typed or picked: trimmed, and <see cref="Uncategorized"/>
    /// when it is blank or one of the library views (All, Favorites, Hidden) - those are tabs, not
    /// categories, and a game filed under one of them had no tab of its own to appear in.
    /// </summary>
    public static string NormalizeCategory(string? category)
    {
        string trimmed = category?.Trim() ?? string.Empty;
        if (trimmed.Length == 0
            || string.Equals(trimmed, AllCategory, StringComparison.OrdinalIgnoreCase)
            || string.Equals(trimmed, FavoritesCategory, StringComparison.OrdinalIgnoreCase)
            || string.Equals(trimmed, HiddenCategory, StringComparison.OrdinalIgnoreCase))
        {
            return Uncategorized;
        }
        return trimmed;
    }

    /// <summary>The placeholder category an entry gets from its platform tag, or null for a Local game.</summary>
    public static string? PlatformCategoryFor(GameEntry game)
        => game.IsGogGame ? GogCategory
         : game.IsEaGame ? EaCategory
         : game.IsEpicGame ? EpicCategory
         : game.IsUbisoftGame ? UbisoftCategory
         : game.IsXboxGame ? XboxCategory
         : game.IsBattleNetGame ? BattleNetCategory
         : game.IsRockstarGame ? RockstarCategory
         : game.IsAmazonGame ? AmazonCategory
         : game.IsItchGame ? ItchCategory
         : game.HasSteamOverlay ? SteamCategory
         : null;
}
