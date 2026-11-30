using System.Collections.Generic;
using System.Linq;

namespace TrayTrigger.Services;

/// <summary>The small pieces of English the app's messages are built from, kept in one place so they read the same everywhere.</summary>
internal static class EnglishText
{
    /// <summary>"A", "A and B", "A, B and C"; empty for an empty list.</summary>
    public static string JoinList(IReadOnlyList<string> items) => items.Count switch
    {
        0 => string.Empty,
        1 => items[0],
        2 => $"{items[0]} and {items[1]}",
        _ => $"{string.Join(", ", items.Take(items.Count - 1))} and {items[^1]}",
    };

    /// <summary>"1 game", "3 games": a count and a noun that takes an s.</summary>
    public static string Count(int count, string noun) => count == 1 ? $"1 {noun}" : $"{count} {noun}s";
}
