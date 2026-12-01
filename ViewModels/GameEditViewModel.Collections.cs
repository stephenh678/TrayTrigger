using System;
using System.Collections.Generic;
using System.Linq;
using TrayTrigger.Models;
using TrayTrigger.Services;

namespace TrayTrigger.ViewModels;

/// <summary>
/// Edit Game: the game's category and collections, shown as pills on Identity &amp; Library with a button
/// beside each that opens the same dialog as the Library's right-click menu. Both wait for Save.
/// </summary>
public partial class GameEditViewModel
{
    private List<string> _collections = new();
    private IReadOnlyList<string> _knownCollections = Array.Empty<string>();
    private Func<string, string?>? _validateNewCollection;
    private Action<GameEntry, IReadOnlyList<string>, IReadOnlyList<string>>? _applyCollections;

    /// <summary>The collections the game will be in once saved, in the order they were added.</summary>
    public IReadOnlyList<string> Collections
    {
        get => _collections;
        set
        {
            _collections = (value ?? Array.Empty<string>())
                .Select(c => c.Trim())
                .Where(c => c.Length > 0)
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();
            OnPropertyChanged();
            OnPropertyChanged(nameof(HasCollections));
            OnPropertyChanged(nameof(HasNoCollections));
        }
    }

    public bool HasCollections => _collections.Count > 0;
    public bool HasNoCollections => _collections.Count == 0;

    private List<string> _extraCategories = new();

    /// <summary>
    /// The game's categories in order, as the pills show them: <see cref="Category"/> first, then the extras added in
    /// Change Category. Empty while it has none (the Uncategorized pill shows instead).
    /// </summary>
    public IReadOnlyList<string> CategoryNames
    {
        get
        {
            var probe = new GameEntry { Category = Category, ExtraCategories = _extraCategories };
            return LibraryConstants.CategoriesOf(probe)
                .Where(c => !string.Equals(c, LibraryConstants.Uncategorized, StringComparison.OrdinalIgnoreCase))
                .ToList();
        }
    }

    /// <summary>No category at all: the row shows Uncategorized in the quiet style.</summary>
    public bool IsUncategorized => CategoryNames.Count == 0;

    /// <summary>Change Category's answer, in order: the first becomes <see cref="Category"/>, the rest the extras. Waits for Save.</summary>
    public void SetCategories(IReadOnlyList<string> categories)
    {
        var probe = new GameEntry();
        LibraryConstants.SetCategories(probe, categories);
        _extraCategories = probe.ExtraCategories;
        Category = probe.Category;
    }

    /// <summary>For <see cref="EditState"/>: the extra categories, whatever their case.</summary>
    private string ExtraCategoriesState() => string.Join("\u001f", _extraCategories.Select(c => c.ToUpperInvariant()));

    private Func<string, string?>? _validateNewCategory;

    /// <summary>A name typed in Change Category: what is wrong with it, or null when it can be used.</summary>
    public string? ValidateNewCategory(string name) => _validateNewCategory?.Invoke(name);

    /// <summary>A name typed in the Collections dialog: what is wrong with it, or null when it can be used.</summary>
    public string? ValidateNewCollection(string name) => _validateNewCollection?.Invoke(name);

    /// <summary>
    /// The rows for the Collections dialog: every collection in the library, plus any this game is in that
    /// the library doesn't know yet (one added here, not saved), ticked for the ones the game is in.
    /// </summary>
    public List<CollectionChoice> BuildCollectionChoices() =>
        _knownCollections.Concat(_collections)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderBy(n => n, StringComparer.CurrentCultureIgnoreCase)
            .Select(n => new CollectionChoice(n, _collections.Any(c => string.Equals(c, n, StringComparison.OrdinalIgnoreCase))))
            .ToList();

    private void InitCollections(GameEntry game, IReadOnlyList<string>? knownCollections, Func<string, string?>? validateNewCollection,
        Action<GameEntry, IReadOnlyList<string>, IReadOnlyList<string>>? applyCollections, Func<string, string?>? validateNewCategory)
    {
        _collections = (game.Collections ?? new List<string>()).ToList();
        _extraCategories = (game.ExtraCategories ?? new List<string>()).ToList();
        _validateNewCategory = validateNewCategory;
        _knownCollections = knownCollections ?? Array.Empty<string>();
        _validateNewCollection = validateNewCollection;
        _applyCollections = applyCollections;
    }

    /// <summary>For <see cref="EditState"/>: the collections as one comparable value, whatever their case or order.</summary>
    private string CollectionsState() =>
        string.Join("\u001f", _collections.Select(c => c.ToUpperInvariant()).OrderBy(c => c, StringComparer.Ordinal));

    /// <summary>
    /// Save: the collections added and taken away go to the library, which keeps its collection tabs and the
    /// tools limited to a collection in step. Without a library (a test, a capture) they are written onto the game.
    /// </summary>
    private void SaveCollections()
    {
        var before = SourceGame.Collections ?? new List<string>();
        var add = _collections.Where(n => !before.Any(b => string.Equals(b, n, StringComparison.OrdinalIgnoreCase))).ToList();
        var remove = before.Where(b => !_collections.Any(n => string.Equals(b, n, StringComparison.OrdinalIgnoreCase))).ToList();
        if (add.Count == 0 && remove.Count == 0) return;
        if (_applyCollections != null) _applyCollections(SourceGame, add, remove);
        // A new list, never an edit in place (see LibraryViewModel.ApplyCollections).
        else SourceGame.Collections = _collections.ToList();
    }
}
