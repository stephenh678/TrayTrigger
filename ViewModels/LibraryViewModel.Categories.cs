using System;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Threading;
using Microsoft.Win32;
using TrayTrigger.Models;
using TrayTrigger.Services;
using TrayTrigger.Views;

namespace TrayTrigger.ViewModels;

/// <summary>The category tabs, sorting and the library filter.</summary>
public partial class LibraryViewModel
{
    public void RebuildCategories()
    {
        string previous = SelectedCategory;
        Categories.Clear();
        Categories.Add(LibraryConstants.AllCategory);
        Categories.Add(LibraryConstants.FavoritesCategory);

        // Excludes hidden games - a category only hidden games belong to would otherwise still
        // show as a tab (since FilterGameItem excludes hidden games from every non-Hidden tab),
        // leaving a clickable tab that always renders empty.
        var distinctCategories = Games
            .Where(g => !g.Game.IsHidden)
            .SelectMany(g => LibraryConstants.CategoriesOf(g.Game))
            .Where(c => !string.IsNullOrWhiteSpace(c) && c != LibraryConstants.AllCategory && c != LibraryConstants.FavoritesCategory && c != LibraryConstants.HiddenCategory)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderBy(c => c);

        foreach (var cat in distinctCategories)
        {
            Categories.Add(cat);
        }

        // Hidden is a filter, not a real category, so it's pinned last rather than sorted in
        // alphabetically among actual categories - same treatment as All/Favorites up front.
        if (Games.Any(g => g.Game.IsHidden))
        {
            Categories.Add(LibraryConstants.HiddenCategory);
        }

        // Categories are deduped case-insensitively above, so the kept spelling can differ from
        // the selected one ("RPG" vs "rpg"); match the same way.
        string? kept = Categories.FirstOrDefault(c => string.Equals(c, previous, StringComparison.OrdinalIgnoreCase));
        if (previous == AppsTab && ShowAppsTab) kept = AppsTab; // not a category: kept while its tab is there
        // With the category tabs turned off, a real category can't be picked, so one still selected
        // would filter the library with no tab to show or undo it.
        if (kept != null && kept != AppsTab && !_settings.ShowCategoryTabs && !IsViewTab(kept)) kept = null;
        if (kept != null)
        {
            _selectedCategory = kept;
        }
        else
        {
            _selectedCategory = LibraryConstants.AllCategory;
            _settings.LastCategoryFilter = LibraryConstants.AllCategory;
            FilteredGames.Refresh();
        }
        OnPropertyChanged(nameof(SelectedCategory));
        OnPropertyChanged(nameof(IsAppsTabSelected));

        RebuildCategoryTabs();
        RebuildCollectionTabs();
        // Same trigger points as the category tabs, and for the same reason: the Launcher options
        // only list launchers the library actually contains. The refresh afterwards is not
        // optional: this is where a launcher tick saved from the last run is re-applied (its
        // option did not exist until now), and where one whose launcher has left the library is
        // dropped. Either changes what should be on screen.
        Filter.RebuildLauncherOptions(Games);
        FilteredGames.Refresh();
        OnPropertyChanged(nameof(IsEmptyBecauseOfFilters));
    }

    public void RebuildCategoryTabs()
    {
        CategoryTabs.Clear();
        foreach (var cat in Categories)
        {
            // Settings > Launchers "Show category tabs" off: only the views (All, Favorites, Hidden) stay.
            if (!_settings.ShowCategoryTabs && !IsViewTab(cat)) continue;
            string display = cat == LibraryConstants.AllCategory ? "All Games" : cat == LibraryConstants.FavoritesCategory ? LibraryConstants.FavoritesCategory : cat;
            bool isSelected = string.Equals(cat, SelectedCategory, StringComparison.OrdinalIgnoreCase);
            CategoryTabs.Add(new CategoryTabItem(cat, display, isSelected, SelectCategoryTab));
        }
        // The full-screen Library's Apps tab comes last, after the game categories (and Hidden).
        if (ShowAppsTab) CategoryTabs.Add(new CategoryTabItem(AppsTab, "Apps", SelectedCategory == AppsTab, SelectCategoryTab));
    }

    /// <summary>All, Favorites or Hidden: a view of the library rather than a category a game belongs to.</summary>
    private static bool IsViewTab(string tab) => tab is LibraryConstants.AllCategory or LibraryConstants.FavoritesCategory or LibraryConstants.HiddenCategory;

    public void SelectCategoryTab(string category)
    {
        SelectedCategory = category;
    }

    /// <summary>The tab before (-1) or after (+1) the selected one, stopping at either end: a controller's LB and RB, Ctrl+Tab. False when there is none that way.</summary>
    public bool StepCategoryTab(int delta) => CategoryTabItem.Step(CategoryTabs, delta);

    /// <summary>Orders the list by the sort box's option and direction (see LibraryViewModel.Sorting).</summary>
    public void ApplySort()
    {
        ApplySortOrder();
        FilteredGames.Refresh();
    }

    private bool FilterGameItem(object obj) => obj is GameCardViewModel card && MatchesView(card, applyFlyout: true);

    /// <summary>
    /// What the flyout's total counts: the games the current tab and search would show, and how many of
    /// those survive its ticks.
    /// </summary>
    private (int Shown, int InView) CountForFilterSummary()
    {
        int shown = 0, inView = 0;
        foreach (var card in Games)
        {
            if (!MatchesView(card, applyFlyout: false)) continue;
            inView++;
            if (Filter.Matches(card)) shown++;
        }
        return (shown, inView);
    }

    private bool MatchesView(GameCardViewModel card, bool applyFlyout)
    {
        // The full-screen Apps tab shows tools, not games.
        if (SelectedCategory == AppsTab) return false;

        // "Hidden" is its own filter tab, like Favorites, rather than a separate toggle - a
        // hidden game only ever shows there, and every other tab (including All) excludes it.
        // The record itself is untouched either way, so scans never treat it as new.
        if (SelectedCategory == LibraryConstants.HiddenCategory)
        {
            if (!card.Game.IsHidden) return false;
        }
        else
        {
            if (card.Game.IsHidden) return false;

            // Category filter
            if (SelectedCategory == LibraryConstants.FavoritesCategory)
            {
                if (!card.Game.IsFavorite) return false;
            }
            else if (SelectedCategory != LibraryConstants.AllCategory &&
                !LibraryConstants.IsInCategory(card.Game, SelectedCategory))
            {
                return false;
            }
        }

        // Collection chip: narrows whichever category tab is selected, in either branch above.
        if (_selectedCollection.Length > 0 && !IsInCollection(card.Game, _selectedCollection)) return false;

        // Flyout filters: launcher, performance profile, per-entry state. AND'd with the tab and
        // the search box, so they narrow what those already chose rather than reaching past them.
        if (applyFlyout && !Filter.Matches(card)) return false;

        // Search text filter
        if (!string.IsNullOrWhiteSpace(SearchText))
        {
            // Every word in the name, a category, the path, or what its store listing says (player tags, genres, features,
            // developer, publisher, age rating), as every search matches (docs/search-standard.md).
            return _searchQuery.Matches(card.Name, SearchFieldsOf(card), _searchTypos);
        }

        return true;
    }

    /// <summary>What the filter box reads besides the name (which may also be typed as its initials): its categories, its
    /// program, its store's words, and the player's own note on it.</summary>
    private static string?[] SearchFieldsOf(GameCardViewModel card) =>
        [.. LibraryConstants.CategoriesOf(card.Game), card.Game.ExecutablePath, .. Services.StoreFacts.For(card.Game).Words, card.Game.AllNotesText];
}
