using System;

namespace TrayTrigger.Models;

/// <summary>
/// An ESRB age rating as Game Details and Smart Search show it: the short mark ("M"), its full name ("Mature 17+")
/// and the youngest age it suits. Read from Steam's store rating code ("m", "e10") or RAWG's name ("Mature").
/// </summary>
public sealed record AgeRating(string Short, string Name, int Age)
{
    /// <summary>The ESRB ratings, youngest first. Rating Pending is left out: it says nothing about the game.</summary>
    private static readonly AgeRating[] Esrb =
    [
        new("E", "Everyone", 0),
        new("E10+", "Everyone 10+", 10),
        new("T", "Teen", 13),
        new("M", "Mature 17+", 17),
        new("AO", "Adults Only 18+", 18),
    ];

    /// <summary>Every ESRB rating, youngest first: the Library's Age rating filter offers each one some game has.</summary>
    public static System.Collections.Generic.IReadOnlyList<AgeRating> All => Esrb;

    /// <summary>Rated E or E10+: what "kid-friendly" means in Smart Search.</summary>
    public bool KidFriendly => Age <= 10;

    /// <summary>Steam's code for an ESRB rating ("e", "e10", "t", "m", "ao"); null for anything else, a pending rating included.</summary>
    public static AgeRating? FromSteamCode(string? code) => code?.Trim().ToLowerInvariant() switch
    {
        "e" => Esrb[0],
        "e10" or "e10+" => Esrb[1],
        "t" => Esrb[2],
        "m" => Esrb[3],
        "ao" => Esrb[4],
        _ => null,
    };

    /// <summary>RAWG's name for an ESRB rating ("Everyone 10+", "Mature"); null for an empty or pending one.</summary>
    public static AgeRating? FromName(string? name)
    {
        string n = name?.Trim() ?? string.Empty;
        if (n.Length == 0) return null;
        if (n.StartsWith("Everyone 10", StringComparison.OrdinalIgnoreCase)) return Esrb[1];
        if (n.StartsWith("Everyone", StringComparison.OrdinalIgnoreCase)) return Esrb[0];
        if (n.StartsWith("Teen", StringComparison.OrdinalIgnoreCase)) return Esrb[2];
        if (n.StartsWith("Mature", StringComparison.OrdinalIgnoreCase)) return Esrb[3];
        if (n.StartsWith("Adults", StringComparison.OrdinalIgnoreCase)) return Esrb[4];
        return null;
    }
}
