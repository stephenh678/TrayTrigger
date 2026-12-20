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
        GlobalHitKind.Game or GlobalHitKind.Tool or GlobalHitKind.Note => hit.Target switch
        {
            // A note's line is kept as its game: it comes back as the game.
            ViewModels.GameCardViewModel g => new RecentSearchChoice { Kind = nameof(GlobalHitKind.Game), Key = g.Id, Title = hit.Title },
            ViewModels.ToolCardViewModel t => new RecentSearchChoice { Kind = hit.Kind.ToString(), Key = t.Id, Title = hit.Title },
            _ => null,
        },
        GlobalHitKind.Setting or GlobalHitKind.System or GlobalHitKind.About =>
            new RecentSearchChoice { Kind = hit.Kind.ToString(), Key = hit.Title, Title = hit.Title },
        GlobalHitKind.Help when hit.Target is string topicId => new RecentSearchChoice { Kind = hit.Kind.ToString(), Key = topicId, Title = hit.Title },
        // The page, whichever entry the row showed: it comes back as the page.
        GlobalHitKind.Activity => new RecentSearchChoice { Kind = hit.Kind.ToString(), Title = "Activity & History" },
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

    /// <summary>Takes one result off the list. Returns whether the list changed.</summary>
    internal static bool Remove(List<RecentSearchChoice> list, RecentSearchChoice choice) => list.RemoveAll(c => Same(c, choice)) > 0;

    /// <summary>
    /// The small x at the right of a recent row, in Search everything and Smart Search: takes that one off the list.
    /// The saved filters' x (FilterSavedGlyphButton), so it looks and acts like the app's other "remove this one".
    /// </summary>
    internal static System.Windows.Controls.Button ForgetButton(string title, Action forget)
    {
        var x = new System.Windows.Controls.Button
        {
            Content = Glyphs.Cancel,
            ToolTip = "Remove from recent searches",
            Focusable = false,
            VerticalAlignment = System.Windows.VerticalAlignment.Center,
            Margin = new System.Windows.Thickness(8, 0, 0, 0),
        };
        x.SetResourceReference(System.Windows.FrameworkElement.StyleProperty, "FilterSavedGlyphButton");
        x.SetResourceReference(System.Windows.Controls.Control.FontFamilyProperty, "IconFont");
        System.Windows.Automation.AutomationProperties.SetName(x, $"Remove {title} from recent searches");
        System.Windows.Controls.DockPanel.SetDock(x, System.Windows.Controls.Dock.Right);
        // Handled, so the row it sits in isn't chosen too.
        x.Click += (_, e) => { e.Handled = true; forget(); };
        return x;
    }
}
