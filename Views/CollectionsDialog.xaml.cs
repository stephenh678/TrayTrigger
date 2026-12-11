using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Windows;
using System.Windows.Input;
using TrayTrigger.Services;
using TrayTrigger.ViewModels;

namespace TrayTrigger.Views;

/// <summary>
/// Which collections a game (or the selected games) is in, or which ones a tool is limited to. Laid out like
/// Change Category: a box to pick or type, Add beside it, and what is in shows below as a chip per collection.
/// With <paramref name="validateNew"/> a new collection's name can be typed; without it only the existing
/// ones can be picked.
/// </summary>
public partial class CollectionsDialog : Window
{
    private readonly ObservableCollection<CollectionChoice> _choices;
    private readonly ObservableCollection<CollectionChoice> _chosen = new();
    private readonly ObservableCollection<string> _available = new();
    private readonly Func<string, string?>? _validateNew;
    private readonly string _emptyText;
    private readonly string _noneChosenText;

    /// <summary>
    /// Change Category for one game: its categories as chips (the first one first), the library's other categories in
    /// the box, and a new one typed and added. <see cref="Ticked"/> is the answer, in order: the first is the game's
    /// category, the rest its extras; none leaves it Uncategorized.
    /// </summary>
    public static CollectionsDialog ForCategories(string subject, IReadOnlyList<string> current, IEnumerable<string> known,
        Func<string, string?>? validateNew, (string Source, IReadOnlyList<string> Genres)? storeGenres = null, bool forTools = false)
    {
        bool Real(string c) => !string.Equals(c, LibraryConstants.Uncategorized, StringComparison.OrdinalIgnoreCase)
            && c is not (LibraryConstants.AllCategory or LibraryConstants.FavoritesCategory or LibraryConstants.HiddenCategory);
        var mine = current.Where(Real).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        var choices = mine.Select(c => new CollectionChoice(c, true))
            .Concat(known.Where(Real)
                .Where(k => !mine.Any(m => string.Equals(m, k, StringComparison.OrdinalIgnoreCase)))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .OrderBy(k => k, StringComparer.CurrentCultureIgnoreCase)
                .Select(k => new CollectionChoice(k, false)));
        var dialog = new CollectionsDialog("Change Category", $"Pick a category for {subject}, or type a new one, and press Add.",
            choices, validateNew,
            emptyText: "No categories yet. Type a name in the box above and press Add.",
            noneChosenText: "Uncategorized: add a category above, or leave it with none.",
            helpLabel: "About categories", removeChipName: "Remove this category");
        System.Windows.Automation.AutomationProperties.SetName(dialog.NameComboBox, "Category name");
        // A tool's categories are explained on the Tools page's Help, as the one-line Change Category's link does.
        if (forTools) dialog.LearnMoreButton.CommandParameter = "tools/overview";
        if (storeGenres is { } genres && genres.Genres.Count > 0)
        {
            dialog._storeGenres = genres.Genres;
            dialog.AddStoreGenresButton.Content = $"Add {genres.Source} Genres";
            System.Windows.Automation.AutomationProperties.SetName(dialog.AddStoreGenresButton,
                $"Add every genre {genres.Source} lists for this game as a category");
            dialog.Rebuild();
        }
        return dialog;
    }

    /// <summary>The store's genres for Add Steam Genres (Change Category only); empty hides the button.</summary>
    private IReadOnlyList<string> _storeGenres = Array.Empty<string>();

    /// <summary>
    /// Add Steam Genres: each genre the store lists becomes a chip, after the game's own categories, so its first
    /// category stays first. One already there is left as it is; a name refused as new (a collection's) is skipped.
    /// </summary>
    private void AddStoreGenres_Click(object sender, RoutedEventArgs e)
    {
        foreach (var genre in _storeGenres)
        {
            var same = _choices.FirstOrDefault(c => string.Equals(c.Name, genre, StringComparison.OrdinalIgnoreCase));
            if (same != null)
            {
                if (same.IsChecked != true) MoveToEndAndTick(same);
                continue;
            }
            if (_validateNew?.Invoke(genre) != null) continue;
            _choices.Add(new CollectionChoice(genre, false) { IsChecked = true });
        }
        ErrorTextBlock.Visibility = Visibility.Collapsed;
        Rebuild();
        NameComboBox.Focus();
    }

    /// <summary>An existing choice ticked by Add Steam Genres goes after the ones already chosen, in the store's order.</summary>
    private void MoveToEndAndTick(CollectionChoice choice)
    {
        _choices.Remove(choice);
        choice.IsChecked = true;
        _choices.Add(choice);
    }

    /// <summary>
    /// Opened from an editor (Edit Game, Edit Tool) whose own Save Changes writes the choice: the button reads Done,
    /// since pressing it only hands the choice back to the page, and a second "Save" would read as saving twice.
    /// </summary>
    public void ConfirmWithDone() => SaveButton.Content = "_Done";

    /// <summary>What each chip's x is read out as.</summary>
    public string RemoveChipName { get; }

    public CollectionsDialog(string heading, string prompt, IEnumerable<CollectionChoice> choices,
        Func<string, string?>? validateNew, string emptyText = "", string noneChosenText = "",
        string helpLabel = "About collections", string removeChipName = "Remove from this collection")
    {
        RemoveChipName = removeChipName;
        InitializeComponent();
        LearnMoreButton.Content = helpLabel;
        WindowThemeService.PrepareForFirstShow(this);

        Title = heading;
        HeadingTextBlock.Text = heading;
        PromptTextBlock.Text = prompt;
        Owner = WindowHelper.ActiveOwner();

        _choices = new ObservableCollection<CollectionChoice>(choices);
        _validateNew = validateNew;
        _emptyText = emptyText;
        _noneChosenText = noneChosenText;
        ChosenList.ItemsSource = _chosen;
        NameComboBox.ItemsSource = _available;
        // Picking only (the tool's limit): the names come from the list, nothing new can be typed.
        if (validateNew == null) NameComboBox.IsEditable = false;
        Rebuild();

        Loaded += (_, _) =>
        {
            WindowThemeService.CenterOverOwner(this);
            Activate();
            NameComboBox.Focus();
        };
    }

    /// <summary>Collections to put the games in: in the list now, and not before.</summary>
    public IReadOnlyList<string> ToAdd => _choices.Where(c => c.IsChecked == true && c.Initial != true).Select(c => c.Name).ToList();

    /// <summary>Collections to take the games out of: removed from the list, and in (or in for some) before.</summary>
    public IReadOnlyList<string> ToRemove => _choices.Where(c => c.IsChecked == false && c.Initial != false).Select(c => c.Name).ToList();

    /// <summary>Every collection left in the list (the tool picker's answer).</summary>
    public IReadOnlyList<string> Ticked => _choices.Where(c => c.IsChecked == true).Select(c => c.Name).ToList();

    /// <summary>The chips show what is in (or, for a selection, in for some); the box offers the rest.</summary>
    private void Rebuild()
    {
        _chosen.Clear();
        _available.Clear();
        foreach (var c in _choices)
        {
            if (c.IsChecked == false) _available.Add(c.Name);
            else _chosen.Add(c);
        }
        // No collections exist at all, or some do and none is chosen: two different things to say.
        string hint = _choices.Count == 0 ? _emptyText : _chosen.Count == 0 ? _noneChosenText : string.Empty;
        EmptyTextBlock.Text = hint;
        EmptyTextBlock.Visibility = hint.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
        // Add Steam Genres stays while a store genre it can add is still missing from the chips (one refused as a
        // name, such as a collection's, never counts, or the button would stay and do nothing).
        bool genreMissing = _storeGenres.Any(g =>
            !_chosen.Any(c => string.Equals(c.Name, g, StringComparison.OrdinalIgnoreCase))
            && (_choices.Any(c => string.Equals(c.Name, g, StringComparison.OrdinalIgnoreCase)) || _validateNew?.Invoke(g) == null));
        AddStoreGenresButton.Visibility = genreMissing ? Visibility.Visible : Visibility.Collapsed;
    }

    private void AddButton_Click(object sender, RoutedEventArgs e) => AddNewName();

    private void NameComboBox_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter || !NameComboBox.IsEditable) return;
        // Enter adds the typed name, rather than saving the dialog under it.
        e.Handled = true;
        AddNewName();
    }

    private void RemoveChip_Click(object sender, RoutedEventArgs e)
    {
        if (((FrameworkElement)sender).DataContext is not CollectionChoice choice) return;
        choice.IsChecked = false;
        Rebuild();
    }

    private void AddNewName()
    {
        string name = (NameComboBox.IsEditable ? NameComboBox.Text : NameComboBox.SelectedItem as string)?.Trim() ?? string.Empty;
        if (name.Length == 0) return;

        var same = _choices.FirstOrDefault(c => string.Equals(c.Name, name, StringComparison.OrdinalIgnoreCase));
        if (same != null)
        {
            same.IsChecked = true;
        }
        else
        {
            string? problem = _validateNew?.Invoke(name);
            if (problem != null)
            {
                ErrorTextBlock.Text = problem;
                ErrorTextBlock.Visibility = Visibility.Visible;
                return;
            }
            _choices.Add(new CollectionChoice(name, false) { IsChecked = true });
        }
        ErrorTextBlock.Visibility = Visibility.Collapsed;
        Rebuild();
        NameComboBox.SelectedItem = null;
        NameComboBox.Text = string.Empty;
    }

    private void SaveButton_Click(object sender, RoutedEventArgs e)
    {
        // A name typed, or picked from the box (the tool's limit, where nothing can be typed), but not added is still
        // meant: add it before saving.
        string pending = (NameComboBox.IsEditable ? NameComboBox.Text : NameComboBox.SelectedItem as string)?.Trim() ?? string.Empty;
        if (pending.Length > 0)
        {
            AddNewName();
            if (ErrorTextBlock.Visibility == Visibility.Visible) return;
        }
        DialogResult = true;
        Close();
    }

    private void CancelButton_Click(object sender, RoutedEventArgs e)
    {
        DialogResult = false;
        Close();
    }
}
