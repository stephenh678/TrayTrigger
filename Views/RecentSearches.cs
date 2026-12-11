using System;
using System.Collections.Generic;
using System.Linq;
using TrayTrigger.Models;

namespace TrayTrigger.Views;

/// <summary>
/// What Search everything (Ctrl+K) offers while its box is empty: the last few results chosen, newest first.
/// What is kept is the choice, not the words typed, so a game is found again by its id and a card by its
/// heading, and one that has since gone is left out. Pure list handling; the window turns the entries back into results.
/// </summary>
internal static class RecentSearches
{
    internal const int Max = 5;

    /// <summary>The entry a result is kept as, or null for one that isn't kept ("Show all N games matching" is a query, not a place).</summary>
    internal static RecentSearchChoice? ToChoice(GlobalHit hit) => hit.Kind switch
    {
        GlobalHitKind.Game or GlobalHitKind.Tool => hit.Target switch
        {
            ViewModels.GameCardViewModel g => new RecentSearchChoice { Kind = hit.Kind.ToString(), Key = g.Id, Title = hit.Title },
            ViewModels.ToolCardViewModel t => new RecentSearchChoice { Kind = hit.Kind.ToString(), Key = t.Id, Title = hit.Title },
            _ => null,
        },
        GlobalHitKind.Setting or GlobalHitKind.System or GlobalHitKind.About =>
            new RecentSearchChoice { Kind = hit.Kind.ToString(), Key = hit.Title, Title = hit.Title },
        GlobalHitKind.Activity => new RecentSearchChoice { Kind = hit.Kind.ToString(), Title = hit.Title },
        GlobalHitKind.PlayStats => new RecentSearchChoice { Kind = hit.Kind.ToString(), Key = hit.Target as string ?? string.Empty, Title = hit.Title },
        _ => null,
    };

    /// <summary>Puts a choice first. The same place chosen again moves up rather than being listed twice; the list is cut to <see cref="Max"/>. Returns whether the list changed.</summary>
    internal static bool Add(List<RecentSearchChoice> list, RecentSearchChoice choice)
    {
        if (list.Count > 0 && Same(list[0], choice)) return false;
        list.RemoveAll(c => Same(c, choice));
        list.Insert(0, choice);
        if (list.Count > Max) list.RemoveRange(Max, list.Count - Max);
        return true;
    }

    internal static bool Same(RecentSearchChoice a, RecentSearchChoice b) =>
        a.Kind == b.Kind && string.Equals(a.Key, b.Key, StringComparison.Ordinal);
}
